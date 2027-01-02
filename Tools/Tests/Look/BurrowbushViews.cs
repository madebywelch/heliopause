using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The middle and far meshes change places at 86 to 110 m. One wild bush of
        // each lean at eye level, as stills on both sides and as a walk from 120 m
        // to 80 m and back.
        static IEnumerator BurrowbushChange(FloraField field)
        {
            int kind=Array.FindIndex(FloraGeometry.Trees,t=>t.Name=="Burrowbush");
            for(int pop=0;pop<FloraLineage.Populations;pop++)
            {
                var line=FloraLineage.For(0,0,0,pop).AsTree(kind);
                int Count(Mesh mesh)
                {
                    int count=mesh.triangles.Length/3;
                    UnityEngine.Object.Destroy(mesh);
                    return count;
                }
                Log($"Burrowbush lean {pop} triangles: middle {Count(FloraGeometry.Build(line,1))}, far {Count(FloraGeometry.Build(line,2))}");
                Log($"Burrowbush lean {pop} far log with its cover {Count(FloraGeometry.CutWillow(line,2,false).Finish())}, far stump {Count(FloraGeometry.CutWillow(line,2,true).Finish())}");
            }
            field.Refresh(true);
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float deck=game.Local.Position.y;
            var wood=field.Portraits(0,Vector3.zero,270);
            var eyes=game.eyes;
            for(int pop=0;pop<FloraLineage.Populations;pop++)
            {
                var bushes=field.Leaning(kind,pop);
                float best=float.NegativeInfinity;
                (Vector3 at,float tall,string name) bush=default;
                var way=Vector3.forward;
                float[] floors=null;
                foreach(var b in wood.Where(t=>t.name=="Burrowbush" && new Vector2(t.at.x,t.at.z).magnitude<150
                    && bushes.Any(p=>(p-new Vector2(t.at.x,t.at.z)).sqrMagnitude<.04f)))
                    for(int k=0;k<36;k++)
                    {
                        var d=Quaternion.AngleAxis(10*k,Vector3.up)*Vector3.forward;
                        // Ground heights every 5 m from the bush out to 120 m.
                        var floor=new float[25];
                        bool open=true;
                        for(int i=1;i<25 && open;i++)
                        {
                            open=Bare(east+b.at.x+5*i*d.x,north+b.at.z+5*i*d.z,out float soil);
                            floor[i]=soil-deck;
                        }
                        float middle=b.at.y+.45f*b.tall;
                        for(int i=16;i<25 && open;i++)
                            for(int j=2;j<i && open;j++)
                                open=floor[j]+.35f<Mathf.Lerp(middle,floor[i]+1.7f,(float)j/i);
                        if(!open) continue;
                        float clear=9;
                        foreach(var other in wood)
                        {
                            var offset=other.at-b.at;
                            float along=offset.x*d.x+offset.z*d.z;
                            if(along<3 || along>122) continue;
                            clear=Mathf.Min(clear,Mathf.Abs(offset.x*d.z-offset.z*d.x)-1.5f-3*(1-along/122));
                        }
                        // Sky behind the outline shows a loose spray best.
                        float score=clear+.6f*(middle-floor[20]);
                        if(clear>0 && score>best) (best,bush,way,floors)=(score,b,d,floor);
                    }
                if(floors==null)
                {
                    Log($"No open line to a Burrowbush of lean {pop}, {bushes.Count} in the field");
                    continue;
                }
                Log($"Burrowbush lean {pop} at {east+bush.at.x:F1},{north+bush.at.z:F1}, height {bush.tall:F1} m, way {way}, score {best:F1}");
                var heart=Place(east+bush.at.x,north+bush.at.z,deck+bush.at.y+.45f*bush.tall);
                Vector3 Eye(float range)
                {
                    int i=Mathf.Min(23,(int)(range/5));
                    float soil=Mathf.Lerp(floors[i],floors[i+1],range/5-i);
                    return Place(east+bush.at.x+range*way.x,north+bush.at.z+range*way.z,deck+soil+1.7f);
                }
                string label=$"burrowbush-{(pop==0 ? "a" : "b")}";
                // The same size in both stills, so only the mesh differs.
                foreach(int range in new[]{82,114})
                    yield return Still($"{label}-{range}m",Eye(range),heart,up,2*Mathf.Rad2Deg*Mathf.Atan(.85f*bush.tall/range));
                var home=(eyes.transform.localPosition,eyes.transform.localRotation,eyes.fieldOfView);
                eyes.fieldOfView=7;
                using(var film=File.Create(Path.Combine(Folder,label+".mjpeg")))
                    for(int frame=-12;frame<=80;frame++)
                    {
                        game.weather.Simulate(game,1f/60);
                        var eye=Eye(80+Mathf.Abs(40-Mathf.Max(0,frame)));
                        eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(heart-eye,up));
                        yield return Frames(1);
                        if(frame>=0) film.Write(Jpeg());
                    }
                (eyes.transform.localPosition,eyes.transform.localRotation,eyes.fieldOfView)=home;
            }
        }
    }
}
