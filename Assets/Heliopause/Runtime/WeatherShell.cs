using UnityEngine;
using System;
using System.Collections.Generic;

namespace Heliopause
{
    // The outer hull is a continuous loft. Project the actual ship-space
    // triangles onto the deck once, retaining both ends of each vertical
    // crossing. The same section then excludes rain, spray and ocean waves.
    internal static class WeatherShell
    {
        const int Width = 512;
        internal const float Scale = 32;
        internal const int BowRows = 160;
        internal const float Diagonal = .70710678f, BowZ = 5, BowY = 1;

        // Looking down merges Sounder's visor and its exposed foredeck into
        // a single solid column. A second projection normal to the wraparound
        // glass resolves both the steep front and the almost vertical sides.
        internal static Vector3 BowPoint(Vector3 p)
        {
            float x=Mathf.Abs(p.x);
            return new((p.z-x-BowZ)*Diagonal,(p.z+x)*Diagonal,p.y-BowY);
        }

        internal static bool Pressure(KestrelModel.Part part)
        {
            bool Named(string name) => part.Name.StartsWith(name,StringComparison.Ordinal);
            return part.Path switch
            {
                "Kestrel/Lower monocoque" => Named("Lower shell") || Named("Lift well / aperture")
                    || Named("Boarding box") || Named("Tail wedge"),
                "Kestrel/Upper aeroshell" => Named("Crown fairing") || Named("Topsides") || Named("Hatch crown"),
                "Kestrel/Observation glazing" => part.Material == "K / silica laminate",
                _ => false
            };
        }

        // The hull of the Surveyor as HullDistance in ShipVolume.hlsl draws it,
        // which already keeps the falling streaks out of the cabin.
        internal static float Barrel(Vector3 p)
        {
            float bow=Mathf.Clamp01((p.z-3.95f)*.32f), stern=Mathf.Clamp01((-p.z-5.75f)*.53f);
            float width=1.984f-bow*bow*(.84f+.73f*Mathf.Pow(bow,8))-.78f*stern;
            float keel=-.46f+.97f*bow+.56f*stern;
            float roof=2.69f-1.82f*Mathf.SmoothStep(0,1,bow/.99f)-.44f*stern;
            float radius=Mathf.Lerp(.54f,.13f,Mathf.Max(bow,stern));
            float x=Mathf.Abs(p.x)-width+radius, y=Mathf.Abs(p.y-.5f*(keel+roof))-.5f*(roof-keel)+radius;
            float hull=new Vector2(Mathf.Max(x,0),Mathf.Max(y,0)).magnitude+Mathf.Min(0,Mathf.Max(x,y))-radius;
            return Mathf.Max(hull,Mathf.Max(p.z-7.08f,-7.8f-p.z));
        }

        // Pose in the aft/up plane. The loading gate moves independently of
        // the fixed section map. Share its two axes across all weather passes.
        internal static void Gate(CargoRamp ramp)
        {
            if(ramp==null)
            {
                Shader.SetGlobalVector("_CargoDeck",Vector4.zero);
                return;
            }
            var lower=ramp.Tilt*Vector3.up;
            var upper=ramp.HoodTilt*Vector3.up;
            var pivot=CargoRamp.Hinge;
            Shader.SetGlobalVector("_CargoDeck",new Vector4(-lower.z,lower.y,ramp.RunLength,ramp.Aperture));
            Shader.SetGlobalVector("_CargoHood",new Vector4(-upper.z,upper.y,pivot.y,pivot.z));
        }

        public static Texture2D Build(KestrelModel model,OpenOcean ocean=null)
        {
            // Keep the original 31.25 mm samples on both vessels. The
            // freighter's ramp threshold sits beyond the cutter's last row.
            int length=model.IsSounder?1152:1024;
            var sections = new Vector2[Width*length];
            Array.Fill(sections,new Vector2(6,-3));
            var bow = ocean ? Section() : null;
            var deck = ocean && model.IsSounder ? Section() : null;
            var belt = deck!=null ? Section() : null;
            var roof = deck!=null ? Section() : null;
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            foreach(var part in model.Parts)
            {
                if(!Pressure(part)) continue;
                part.Mesh.GetVertices(vertices);
                part.Mesh.GetTriangles(indices,0);
                for(int i=0;i<indices.Count;i+=3)
                    Project(sections,length, vertices[indices[i]], vertices[indices[i+1]], vertices[indices[i+2]]);
                if(bow==null || part.Bounds.max.z<0) continue;
                bool stem=deck!=null && part.Name=="Lower shell / Sounder / stem";
                bool visor=roof!=null && part.Name=="Crown fairing / Sounder / wheelhouse";
                bool cabinRoof=deck!=null && part.Name=="Crown fairing";
                if(stem || visor || cabinRoof)
                {
                    // The gap below the visor continues over the sealed
                    // cabin roof. Its lower boundary follows both surfaces.
                    for(int i=0;i<indices.Count;i+=3)
                        Project(visor?roof:deck,BowRows,Plan(vertices[indices[i]]),
                            Plan(vertices[indices[i+1]]),Plan(vertices[indices[i+2]]));
                }
                else if(part.Name.Contains(" / Sounder /",StringComparison.Ordinal)) continue;
                for(int i=0;i<vertices.Count;i++) vertices[i]=BowPoint(vertices[i]);
                for(int i=0;i<indices.Count;i+=3)
                    Project(stem||visor?belt:bow,BowRows,vertices[indices[i]],vertices[indices[i+1]],vertices[indices[i+2]]);
            }
            // A recessed pair of lift wells interrupts the lower skin on
            // each side. Their pressure plates close above the duct mouths.
            for(int z=0;z<length;z++)
            for(int x=0;x<Width;x++)
            {
                ref var span=ref sections[z*Width+x];
                if(span.y<=1 || span.x<0) continue;
                float e=Mathf.Abs((x+.5f-Width*.5f)/Scale), n=(z+.5f-length*.5f)/Scale;
                bool fore=n>0;
                float dx=e-(fore?2f:2.2f), dz=n-(fore?5.2f:-7.1f);
                if(dx*dx+dz*dz<.60f*.60f) span.x=fore?-.97f:-.79f;
            }
            if(ocean) ocean.SetWaterline(sections,Width,length,Scale,Profile(bow,belt,deck,roof),model.IsSounder);
            var texture=new Texture2D(Width,length,TextureFormat.RGFloat,false,true)
            {
                name=model.IsSounder?"Sounder pressure shell":"Kestrel pressure shell", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
            };
            texture.SetPixelData(sections,0);
            texture.Apply(false,true);
            return texture;
        }

        static Vector3 Plan(Vector3 p) =>
            new(p.z-Width*.5f/Scale,p.y,Mathf.Abs(p.x)-BowRows*.5f/Scale);

        static Vector2[] Section()
        {
            var grid=new Vector2[Width*BowRows];
            Array.Fill(grid,new Vector2(6,-3));
            return grid;
        }

        // RG measures the outer skin and cabin along the diagonal, BA the
        // exposed deck and visor in plan. Both projections share a texture.
        static Vector4[] Profile(Vector2[] bow,Vector2[] belt,Vector2[] deck,Vector2[] roof)
        {
            var profile=new Vector4[bow.Length];
            for(int row=0;row<BowRows;row++)
            for(int col=0;col<Width;col++)
            {
                int i=row*Width+col;
                // Seal the centre seam and mounting gasket.
                float cabin=col>0 && bow[i].y<0 ? bow[i-1].y : bow[i].y;
                ref var pixel=ref profile[i];
                pixel.y=cabin+.01f;
                if(deck==null) continue;
                // Continue the forward tangent across the symmetry axis so
                // there is a finite clearance for foam ahead of the stem.
                pixel.x=belt[i].y+.006f;
                if(pixel.x<0 && col>0) pixel.x=Mathf.Max(pixel.x,profile[i-1].x-1/Scale);
                // The rolled lip flares out, then returns inboard. Carry its
                // widest crossing up to the deck, which clips it vertically.
                if(row>0 && row<=BowRows/2) pixel.x=Mathf.Max(pixel.x,profile[i-Width].x);
                float top=deck[i].y, underside=roof[i].x;
                // An empty cell beside a steep wall must not interpolate a
                // hole into it. Pad the vertical limits by one sample.
                bool extendTop=top<0, extendRoof=underside==6;
                if((extendTop || extendRoof) && col>0 && col<Width-1 && row<BowRows-1)
                    for(int r=Mathf.Max(0,row-1);r<=row+1;r++)
                    for(int c=col-1;c<=col+1;c++)
                    {
                        float adjacent=deck[r*Width+c].y;
                        if(extendTop && adjacent<BowY) top=Mathf.Max(top,adjacent);
                        if(extendRoof) underside=Mathf.Min(underside,roof[r*Width+c].x);
                    }
                // A sub-texel allowance seals the rolled edges. The open
                // span cannot cross the cabin sill or upper pressure shell.
                pixel.z=Mathf.Max(top,.1f)+.012f;
                pixel.w=Mathf.Min(underside,3.44f)-.012f;
                // Continue the deck falloff into open water. Keep the cabin
                // roof out of it so water can wrap around the glass.
                if(top<0)
                {
                    if(col>0 && profile[i-1].z<BowY) pixel.z=Mathf.Max(pixel.z,profile[i-1].z-1/Scale);
                    if(row>0 && profile[i-Width].z<BowY) pixel.z=Mathf.Max(pixel.z,profile[i-Width].z-1/Scale);
                }
            }
            return profile;
        }

        static void Project(Vector2[] sections,int length, Vector3 a, Vector3 b, Vector3 c)
        {
            b-=a;
            c-=a;
            float det=b.x*c.z-b.z*c.x;
            if(Mathf.Abs(det)<1e-10f) return;
            float x=(Width-1)*.5f+a.x*Scale, z=(length-1)*.5f+a.z*Scale;
            int loX=Mathf.Max(0,Mathf.CeilToInt(x+Scale*Mathf.Min(0,Mathf.Min(b.x,c.x))));
            int hiX=Mathf.Min(Width-1,Mathf.FloorToInt(x+Scale*Mathf.Max(0,Mathf.Max(b.x,c.x))));
            int loZ=Mathf.Max(0,Mathf.CeilToInt(z+Scale*Mathf.Min(0,Mathf.Min(b.z,c.z))));
            int hiZ=Mathf.Min(length-1,Mathf.FloorToInt(z+Scale*Mathf.Max(0,Mathf.Max(b.z,c.z))));
            float inverse=1/(Scale*det);
            for(int j=loZ;j<=hiZ;j++)
            for(int i=loX;i<=hiX;i++)
            {
                float u=((i-x)*c.z-(j-z)*c.x)*inverse;
                float v=((j-z)*b.x-(i-x)*b.z)*inverse;
                if(u<-.0001f || v<-.0001f || u+v>1.0001f) continue;
                float y=a.y+u*b.y+v*c.y;
                ref var s=ref sections[j*Width+i];
                s.x=Mathf.Min(s.x,y);
                s.y=Mathf.Max(s.y,y);
            }
        }
    }
}
