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
        const int Width = 512, Length = 1024;
        const float Scale = 32;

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

        public static Texture2D Build(KestrelModel model,OpenOcean ocean=null)
        {
            var sections = new Vector2[Width*Length];
            Array.Fill(sections,new Vector2(6,-3));
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            foreach(var part in model.Parts)
            {
                if(!Pressure(part)) continue;
                part.Mesh.GetVertices(vertices);
                part.Mesh.GetTriangles(indices,0);
                for(int i=0;i<indices.Count;i+=3)
                    Project(sections, vertices[indices[i]], vertices[indices[i+1]], vertices[indices[i+2]]);
            }
            // A recessed pair of lift wells interrupts the lower skin on
            // each side. Their pressure plates close above the duct mouths.
            for(int z=0;z<Length;z++)
            for(int x=0;x<Width;x++)
            {
                ref var span=ref sections[z*Width+x];
                if(span.y<=1 || span.x<0) continue;
                float e=Mathf.Abs((x+.5f-Width*.5f)/Scale), n=(z+.5f-Length*.5f)/Scale;
                bool fore=n>0;
                float dx=e-(fore?2f:2.2f), dz=n-(fore?5.2f:-7.1f);
                if(dx*dx+dz*dz<.60f*.60f) span.x=fore?-.97f:-.79f;
            }
            if(ocean) ocean.SetWaterline(sections,Width,Length,Scale);
            var texture=new Texture2D(Width,Length,TextureFormat.RGFloat,false,true)
            {
                name="Kestrel pressure shell", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
            };
            texture.SetPixelData(sections,0);
            texture.Apply(false,true);
            return texture;
        }

        static void Project(Vector2[] sections, Vector3 a, Vector3 b, Vector3 c)
        {
            b-=a;
            c-=a;
            float det=b.x*c.z-b.z*c.x;
            if(Mathf.Abs(det)<1e-10f) return;
            float x=(Width-1)*.5f+a.x*Scale, z=(Length-1)*.5f+a.z*Scale;
            int loX=Mathf.Max(0,Mathf.CeilToInt(x+Scale*Mathf.Min(0,Mathf.Min(b.x,c.x))));
            int hiX=Mathf.Min(Width-1,Mathf.FloorToInt(x+Scale*Mathf.Max(0,Mathf.Max(b.x,c.x))));
            int loZ=Mathf.Max(0,Mathf.CeilToInt(z+Scale*Mathf.Min(0,Mathf.Min(b.z,c.z))));
            int hiZ=Mathf.Min(Length-1,Mathf.FloorToInt(z+Scale*Mathf.Max(0,Mathf.Max(b.z,c.z))));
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
