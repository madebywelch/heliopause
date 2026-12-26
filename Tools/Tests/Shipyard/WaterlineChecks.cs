#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static partial class SounderChecks
    {
        // Run the same distance function used for clipping, foam and wake.
        // Testing the texture alone misses the box erroneously darkening water.
        static partial void CheckWaterline(KestrelModel ship)
        {
            var data=new List<Color>();
            var expected=new List<float>();
            void Sample(Vector3 p,float clearance)
            {
                data.Add(new(p.x,p.y,p.z,1));
                expected.Add(clearance);
            }
            float beam=ship.IsSounder?7.3f:6.1f;
            float nose=ship.IsSounder?15.7f:13.65f;
            foreach(int side in new[]{-1,1})
            {
                Sample(new(side*(beam+1.04f),0,0),2.3f);
                // Both sides of the diagonal projection's early-out must be
                // outside the shading range, even under a crest.
                for(int z=2;z<15;z++)
                {
                    Sample(new(side*4.99f,.4f,z),2.3f);
                    Sample(new(side*5.01f,.4f,z),2.3f);
                }
            }
            Sample(new(0,0,nose+1.04f),2.3f);
            Sample(KestrelHelm.Seat+KestrelHelm.Eye,-1);
            if(ship.IsSounder)
            {
                Sample(new(0,.31f,14),-1);
                Sample(new(0,.47f,14),0);
                Sample(new(1.26f,.9f,12.75f),0);
                // Vertical intersections of the shipped stem and wheelhouse.
                // A crest may wash over the deck and under the visor. Neither
                // solid surface may disappear into the surrounding water.
                foreach(var (x,z,deck,visor) in new[]{
                    (1.60f,13.00f,.158f,2.246f),
                    (2.25f,12.48f,.182f,2.245f),
                    (2.75f,11.85f,.202f,2.200f)})
                foreach(int side in new[]{-1,1})
                {
                    Sample(new(side*x,deck-.035f,z),-1);
                    for(float y=deck+.05f;y<visor-.05f;y+=.025f)
                        Sample(new(side*x,y,z),0);
                    Sample(new(side*x,visor+.05f,z),-1);
                }
            }

            int count=0,flanks=0,foredeck=0;
            foreach(var part in ship.Parts)
            {
                bool stem=ship.IsSounder && part.Name=="Lower shell / Sounder / stem";
                if(!stem && part.Material!="K / silica laminate") continue;
                var mesh=part.Mesh;
                var points=mesh.vertices;
                var normals=mesh.normals;
                var triangles=mesh.triangles;
                for(int i=0;i<triangles.Length;i+=3)
                {
                    int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                    var p=(points[a]+points[b]+points[c])/3;
                    var n=(normals[a]+normals[b]+normals[c]).normalized;
                    if(stem)
                    {
                        // Keep clear of the overlaps with the donor hull and
                        // the folded nose lip. Probe the steep enamel belt and
                        // exposed top independently on both sides of the skin.
                        if(p.z is >10 and <15.4f && p.y>-.4f && Mathf.Abs(n.y)<.45f) flanks++;
                        else if(p.z is >13.85f and <15.4f && n.y>.94f) foredeck++;
                        else continue;
                        Sample(p-n*.025f,-1);
                        Sample(p+n*.045f,0);
                        continue;
                    }
                    if(p.z<1.31f || p.y<.225f || p.y>2.06f) continue;
                    Sample(p-n*.01f,-1);
                    Sample(p+n*.025f,0);
                    count++;
                }
            }
            Require(count>1000,"front glazing survey");
            Require(!ship.IsSounder || flanks>1000 && foredeck>500,"Sounder stem survey");

            var ocean=new GameObject("Waterline probe").AddComponent<OpenOcean>();
            var pressure=WeatherShell.Build(ship,ocean);
            var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Runtime/Waterline.shader");
            Require(shader && shader.isSupported,"waterline shader");
            var material=new Material(shader);
            const int width=256;
            int rows=(data.Count+width-1)/width;
            var samples=new Texture2D(width,rows,TextureFormat.RGBAFloat,false,true);
            var target=RenderTexture.GetTemporary(width,rows,0,RenderTextureFormat.RFloat,RenderTextureReadWrite.Linear);
            var active=RenderTexture.active;
            try
            {
                Shader.SetGlobalTexture("_PressureShell",pressure);
                Shader.SetGlobalVector("_PressureScale",new Vector4(WeatherShell.Scale/pressure.width,
                    WeatherShell.Scale/pressure.height,0,0));
                Shader.SetGlobalFloat("_KestrelWeather",ship.IsSounder?2:1);
                Require(Shader.GetGlobalVector("_BowScale").x>0,"bow projection bound");
                while(data.Count<width*rows) data.Add(Color.clear);
                samples.SetPixels(data.ToArray());
                samples.Apply(false,true);
                Graphics.Blit(samples,target,material);
                var read=AsyncGPUReadback.Request(target,0);
                read.WaitForCompletion();
                Require(!read.hasError,"GPU waterline readback");
                var actual=read.GetData<float>();
                for(int i=0;i<expected.Count;i++)
                {
                    float d=actual[i];
                    if(!float.IsFinite(d) || (expected[i]<0?d>=0:d<expected[i]))
                        throw new InvalidOperationException($"{ship.name} waterline at {data[i]:F4} returned {d:F4}, "+
                            (expected[i]<0?"expected dry hull":$"expected open water beyond {expected[i]} m"));
                }
                Debug.Log($"PASS {ship.name} waterline on {count} glazing, {flanks} stem and {foredeck} deck triangles, unshaded perimeter");
            }
            finally
            {
                RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(target);
                var bow=Shader.GetGlobalTexture("_BowShell");
                Shader.SetGlobalTexture("_BowShell",null);
                Shader.SetGlobalTexture("_PressureShell",null);
                Shader.SetGlobalVector("_BowScale",Vector4.zero);
                Shader.SetGlobalFloat("_KestrelWeather",0);
                Object.DestroyImmediate(samples);
                Object.DestroyImmediate(pressure);
                Object.DestroyImmediate(bow);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(ocean.gameObject);
            }
        }
    }
}
#endif
