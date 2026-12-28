using UnityEngine;
using System;
using System.Collections.Generic;

namespace Heliopause
{
    // The outer hull is a continuous loft. Project the actual ship-space
    // triangles onto the deck once, retaining both ends of each vertical
    // crossing. The same section then excludes rain, dust and leaves. The sea has
    // HullVolume, which also knows what lies under an overhang.
    internal static class WeatherShell
    {
        const int Width = 512;
        internal const float Scale = 32;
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
        internal static void Gate(SternGate gate)
        {
            if(gate is not CargoRamp ramp)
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

        public static Texture2D Build(KestrelModel model)
        {
            // Keep the original 31.25 mm samples on every vessel.
            var type=model.Type;
            int length=type.ShellRows;
            var sections = new Vector2[Width*length];
            Array.Fill(sections,new Vector2(6,-3));
            if(type.Plan!=null)
            {
                Rooms(sections,length,ShipPlan.Load(type.Plan));
                return Map(type,sections,length);
            }
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            foreach(var part in model.Parts)
            {
                if(!Pressure(part)) continue;
                part.Mesh.GetVertices(vertices);
                part.Mesh.GetTriangles(indices,0);
                for(int i=0;i<indices.Count;i+=3)
                    Project(sections,length, vertices[indices[i]], vertices[indices[i+1]], vertices[indices[i+2]]);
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
            return Map(type,sections,length);
        }

        // The walls, decks and roofs around the air of a hull with a plan. Its
        // open frame sheds rain through the ordinary contacts.
        static void Rooms(Vector2[] sections,int length,ShipPlan plan)
        {
            foreach(var solid in plan.colliders)
            {
                if(solid.shape!="box" || solid.body is not ("" or "Cab") || !Encloses(solid.name)) continue;
                var half=solid.size*.5f;
                Vector3 Corner(int i) => solid.center+solid.rotation*new Vector3((i&1)==0?-half.x:half.x,(i&2)==0?-half.y:half.y,(i&4)==0?-half.z:half.z);
                for(int axis=0;axis<3;axis++)
                {
                    int u=1<<axis, v=1<<(axis+1)%3, w=1<<(axis+2)%3;
                    for(int side=0;side<=w;side+=w)
                    {
                        Project(sections,length,Corner(side),Corner(side|u),Corner(side|u|v));
                        Project(sections,length,Corner(side),Corner(side|u|v),Corner(side|v));
                    }
                }
            }
        }

        static bool Encloses(string name)
        {
            foreach(string part in new[]{ "Hold deck","Hold wall","Hold ceiling","Lock deck","Lock wall","Stern header",
                "Crew deck","Cab deck","Cab lower","Cab side","Cab upper","Cab corner","Cab front","Cab roof","Cab nose",
                "Cell lower","Cell side","Cell upper","Cell roof" })
                if(name.StartsWith(part,StringComparison.Ordinal)) return true;
            return false;
        }

        static Texture2D Map(ShipType type,Vector2[] sections,int length)
        {
            var texture=new Texture2D(Width,length,TextureFormat.RGFloat,false,true)
            {
                name=type.Name+" pressure shell", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
            };
            texture.SetPixelData(sections,0);
            texture.Apply(false,true);
            return texture;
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
