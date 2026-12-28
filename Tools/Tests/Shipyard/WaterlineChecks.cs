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
            const int Skin=30;
            const float Metal=-.5f, Gap=2*HullVolume.Cell;
            void Sample(Vector3 p,float clearance)
            {
                data.Add(new(p.x,p.y,p.z,1));
                expected.Add(clearance);
            }
            // The survey knows the hull to one cell, so the sea must begin somewhere within one.
            var shores=new List<(int first,Vector3 at,Vector3 away)>();
            void Shore(Vector3 p,Vector3 n)
            {
                shores.Add((data.Count,p,n));
                for(int i=2;i<=5;i++) Sample(p+n*(.2f*i*HullVolume.Cell),float.NegativeInfinity);
            }
            // The perimeter must stay out of the shading range, even under a crest.
            var hull=new Bounds();
            foreach(var part in ship.Parts) if(WeatherShell.Pressure(part)) hull.Encapsulate(part.Bounds);
            foreach(int side in new[]{-1,1}) Sample(new(side*(hull.max.x+1.3f),0,0),1.1f);
            Sample(new(0,0,hull.max.z+1.3f),1.1f);
            Sample(KestrelHelm.Seat+KestrelHelm.Eye,-1);
            if(ship.Type==ShipType.Sounder)
            {
                Sample(new(0,.31f,14),-1);
                Sample(new(0,.47f,14),0);
                Sample(new(1.26f,.9f,12.75f),0);
                // Vertical intersections of the shipped stem and wheelhouse.
                // A crest may wash over the deck and under the visor. The
                // metal under it may never disappear into the surrounding water.
                foreach(var (x,z,deck,visor) in new[]{
                    (1.60f,13.00f,.158f,2.246f),
                    (2.25f,12.48f,.182f,2.245f),
                    (2.75f,11.85f,.202f,2.200f)})
                foreach(int side in new[]{-1,1})
                {
                    Sample(new(side*x,deck-.06f,z),Metal);
                    for(float y=deck+.08f;y<visor-.15f;y+=.025f)
                        Sample(new(side*x,y,z),0);
                }
            }

            int count=0,flanks=0,foredeck=0;
            foreach(var part in ship.Parts)
            {
                bool stem=ship.Type==ShipType.Sounder && part.Name=="Lower shell / Sounder / stem";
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
                        // Metal hides the water in it, so a thin lip may be off by one cell.
                        Sample(p-n*.04f,Metal);
                        Shore(p,n);
                        continue;
                    }
                    if(p.z<1.31f || p.y<.225f || p.y>2.06f) continue;
                    // Outside it may be off by a cell, but the room behind a pane has to stay dry.
                    Sample(p-n*.04f,-1);
                    Shore(p,n);
                    count++;
                }
            }
            Require(count>1000,"front glazing survey");
            Require(ship.Type!=ShipType.Sounder || flanks>1000 && foredeck>500,"Sounder stem survey");

            var solid=new GameObject("Hull for contact").transform;
            foreach(var part in ship.Parts)
            {
                var piece=new GameObject(part.Name){layer=Skin};
                piece.transform.SetParent(solid,false);
                piece.AddComponent<MeshCollider>().sharedMesh=part.Mesh;
            }
            Physics.SyncTransforms();
            var ocean=new GameObject("Waterline probe",typeof(MeshFilter),typeof(MeshRenderer));
            var surface=ocean.GetComponent<MeshRenderer>();
            surface.sharedMaterial=new Material(Shader.Find("Heliopause/Breakers"));
            var decks=new DeckWater(surface,surface.sharedMaterial);
            decks.Board(ship.Type.Name,() => HullVolume.Of(ship));
            decks.Run(Vector3.zero,new SeaState(),0);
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
                Require(Shader.GetGlobalFloat("_HullCount")==1,"hull volume bound");
                while(data.Count<width*rows) data.Add(Color.clear);
                samples.SetPixels(data.ToArray());
                samples.Apply(false,true);
                Graphics.Blit(samples,target,material);
                var read=AsyncGPUReadback.Request(target,0);
                read.WaitForCompletion();
                Require(!read.hasError,"GPU waterline readback");
                var actual=read.GetData<float>();
                int covered=0;
                foreach(var (i,at,away) in shores)
                {
                    float open=Mathf.Max(Mathf.Max(actual[i],actual[i+1]),Mathf.Max(actual[i+2],actual[i+3]));
                    if(open>=0) continue;
                    // The survey fills gaps narrower than 0.3 m, such as those between pane and arch.
                    if(Physics.CheckSphere(at+away*(Gap+.015f),Gap,1<<Skin)) { covered++; continue; }
                    throw new InvalidOperationException($"{ship.name} keeps the sea more than a cell away at {at:F4}, {open:F4}");
                }
                Require(covered<shores.Count/20,$"{covered} of {shores.Count} panes covered by other metal");
                for(int i=0;i<expected.Count;i++)
                {
                    float d=actual[i];
                    if(float.IsNegativeInfinity(expected[i])) continue;
                    if(!float.IsFinite(d) || (expected[i]==Metal?d>=HullVolume.Cell:expected[i]<0?d>=0:d<expected[i]))
                        throw new InvalidOperationException($"{ship.name} waterline at {data[i]:F4} returned {d:F4}, "+
                            (expected[i]<0?"expected dry hull":$"expected open water beyond {expected[i]} m"));
                }
                Debug.Log($"PASS {ship.name} waterline on {count} glazing, {flanks} stem and {foredeck} deck triangles, {covered} behind other metal, unshaded perimeter");
            }
            finally
            {
                RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(target);
                decks.Dispose();
                Object.DestroyImmediate(solid.gameObject);
                Object.DestroyImmediate(samples);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(surface.sharedMaterial);
                Object.DestroyImmediate(ocean);
            }
        }
    }
}
#endif
