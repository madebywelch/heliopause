using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The gathered clouds against clouds marched without any shortcut, at the
    // same moment, while the eye stands, turns, walks, drives and flies.
    // march-fair-still, march-storm and march each run what they name. Each view
    // saves the frame, truth over live, and truth, live and error side by side.
    public static partial class LookViews
    {
        const int Marches=8; // of every pixel in the reference
        static Material reference;

        static CloudMarch Marcher() => (CloudMarch)typeof(Weather).GetField("clouds",Instance).GetValue(game.weather);

        static Vector4[] Read(RenderTexture image)
        {
            var request=AsyncGPUReadback.Request(image,0,TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            return request.GetData<Vector4>().ToArray();
        }

        // Call this before anything moves on from the frame just drawn.
        static (Vector4[] gathered,Vector4[] truth) Compare()
        {
            int width=game.eyes.pixelWidth, height=game.eyes.pixelHeight;
            var march=Marcher();
            var images=(RTHandle[])typeof(CloudMarch).GetField("history",Instance).GetValue(march);
            int frame=(int)typeof(CloudMarch).GetField("frame",Instance).GetValue(march);
            reference??=new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Editor/CloudReference.shader"));
            var target=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGBFloat);
            using var commands=new CommandBuffer();
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(false,true,Color.clear);
            commands.SetGlobalVector("_WorldSpaceCameraPos",game.eyes.transform.position);
            commands.SetGlobalMatrix("_ReferenceView",(GL.GetGPUProjectionMatrix(game.eyes.projectionMatrix,true)*game.eyes.worldToCameraMatrix).inverse);
            float angle=2*Mathf.Tan(game.eyes.fieldOfView*Mathf.Deg2Rad*.5f)/((height+1)/2);
            for(int i=0;i<Marches;i++)
            {
                commands.SetGlobalVector("_ReferencePass",new Vector4((i+.5f)/Marches,1f/Marches,angle,0));
                commands.DrawProcedural(Matrix4x4.identity,reference,0,MeshTopology.Triangles,3);
            }
            Graphics.ExecuteCommandBuffer(commands);
            var truth=Read(target);
            Graphics.Blit(images[(frame+1)%2].rt,target); // filtered as the sky filters it
            var gathered=Read(target);
            RenderTexture.ReleaseTemporary(target);
            return (gathered,truth);
        }

        // As it stands before a plain blue sky, on a screen.
        static Vector3 Seen(Vector4 cloud)
        {
            var c=new Vector3(cloud.x,cloud.y,cloud.z)+cloud.w*new Vector3(.10f,.21f,.42f);
            return new Vector3(Mathf.Sqrt(c.x/(1+c.x)),Mathf.Sqrt(c.y/(1+c.y)),Mathf.Sqrt(c.z/(1+c.z)));
        }

        static void Picture(string label,int width,int height,Func<int,int,Color> paint)
        {
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            for(int y=0;y<height;y++) for(int x=0;x<width;x++) image.SetPixel(x,y,paint(x,y));
            File.WriteAllBytes(Path.Combine(Folder,label+".png"),image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
        }

        // In 8 bit steps of the screen: error over the whole sky and along the
        // edges, share of the edge contrast kept, and how much the error itself
        // changes from one frame to the next, which is what flickers.
        static void Judge(string label,(Vector4[] gathered,Vector4[] truth) a,(Vector4[] gathered,Vector4[] truth) b)
        {
            int width=game.eyes.pixelWidth, height=game.eyes.pixelHeight, n=width*height;
            var live=new Vector3[n]; var truth=new Vector3[n]; var error=new float[n];
            double all=0, edge=0, flicker=0, crossed=0, kept=0, contrast=0;
            int count=0, edges=0;
            for(int i=0;i<n;i++) { live[i]=Seen(b.gathered[i]); truth[i]=Seen(b.truth[i]); error[i]=b.truth[i].w<0 ? -1 : live[i].y-truth[i].y; }
            const int gap=4;
            for(int y=gap;y<height-gap;y++) for(int x=gap;x<width-gap;x++)
            {
                int i=y*width+x;
                if(b.truth[i].w<0 || b.truth[i-gap*width].w<0 || b.truth[i+gap*width].w<0) continue;
                float e=live[i].y-truth[i].y;
                all+=e*e; count++;
                float was=a.truth[i].w<0 ? 0 : Seen(a.gathered[i]).y-Seen(a.truth[i]).y;
                flicker+=(e-was)*(e-was);
                float tx=truth[i+gap].y-truth[i-gap].y, ty=truth[i+gap*width].y-truth[i-gap*width].y, slope=tx*tx+ty*ty;
                if(slope<.0025f) continue;
                float gx=live[i+gap].y-live[i-gap].y, gy=live[i+gap*width].y-live[i-gap*width].y;
                edge+=e*e; edges++;
                kept+=gx*tx+gy*ty; contrast+=slope; crossed+=gx*gx+gy*gy;
            }
            double Steps(double sum,int number) => 255*Math.Sqrt(sum/Math.Max(1,number));
            // What a perfect image of half the size would still lose.
            double best=0; int m=0;
            for(int y=2;y<height-4;y+=2) for(int x=2;x<width-4;x+=2)
            {
                float Block(int u,int v) => (truth[v*width+u].y+truth[v*width+u+1].y+truth[(v+1)*width+u].y+truth[(v+1)*width+u+1].y)*.25f;
                if(b.truth[(y-2)*width+x].w<0 || b.truth[(y-2)*width+x-2].w<0 || b.truth[(y-2)*width+x+2].w<0) continue;
                float up=(9*Block(x,y)+3*Block(x-2,y)+3*Block(x,y-2)+Block(x-2,y-2))/16-truth[y*width+x].y;
                best+=up*up; m++;
            }
            Debug.Log(FormattableString.Invariant($"LOOK MARCH {label} ceiling {Steps(best,m):F2} sky {Steps(all,count):F2} edge {Steps(edge,edges):F2} flicker {Steps(flicker,count):F2} edge contrast {kept/Math.Max(1e-9,contrast):F3} stray {Math.Sqrt(Math.Max(0,crossed/Math.Max(1e-9,contrast)-Math.Pow(kept/Math.Max(1e-9,contrast),2))):F3} edges {100f*edges/Math.Max(1,count):F1}%"));
            // Storms and flight close by hide more behind each other than a frame can march.
            // Before the strides were mended these stood at 11 to 16, and at 18 to 27.
            // Just after a quick turn few samples are in yet.
            double limit=label.Contains("storm") || label.Contains("fly") ? 14 : label.EndsWith("stop") ? 12 : 10;
            if(Steps(edge,edges)>limit) Debug.LogError($"LOOK {label} cloud edges stray {Steps(edge,edges):F1} steps from the truth, {limit} at most");
            // The worst part of the sky at full size: truth, live, and four times the difference.
            const int w=640, h=720;
            int left=0, low=0; double worst=-1;
            for(int y=0;y+h<=height;y+=h/6) for(int x=0;x+w<=width;x+=w/4)
            {
                double sum=0;
                for(int v=0;v<h;v+=4) for(int u=0;u<w;u+=4) { float e=error[(y+v)*width+x+u]; if(b.truth[(y+v)*width+x+u].w>=0) sum+=e*e; }
                if(sum>worst) { worst=sum; left=x; low=y; }
            }
            Color Paint(Vector3 c) => new(c.x,c.y,c.z);
            Picture(label+"-crop",3*w,h,(x,y)=>
            {
                int i=(low+y)*width+left+x%w;
                return b.truth[i].w<0 ? Color.black : x<w ? Paint(truth[i]) : x<2*w ? Paint(live[i]) : Color.white*(.5f+4*error[i]);
            });
            Picture(label+"-whole",width/2,height,(x,y)=>
            {
                int i=(y%(height/2))*2*width+x*2;
                return b.truth[i].w<0 ? Color.black : Paint(y<height/2 ? live[i] : truth[i]);
            });
        }

        static IEnumerator March(string weather,Lookout at,double altitude,float up,float pitch,(string name,float speed,float climb,float turn)[] moves,
            WeatherPreset storm=WeatherPreset.Live,float distance=0)
        {
            bool Asked(string name) => Array.Exists(Only.Split(','),s=>name.StartsWith(s,StringComparison.Ordinal));
            var level=Quaternion.identity;
            bool stood=false;
            foreach(var move in moves)
            {
                string label=$"march-{weather}-{move.name}";
                if(!Asked(label)) continue;
                float heading=at.Bearing, rise=pitch*Mathf.Deg2Rad;
                void Pose(int i)
                {
                    float way=move.speed*i/60;
                    var p=Along(at.Latitude,at.Angle,heading,way);
                    game.Local.ManualEntry(p.latitude,p.angle,altitude+move.climb*i/60,Vector3.zero);
                    game.weather.Simulate(game,1f/60);
                    level=Quaternion.Inverse(game.Rotation);
                    float bearing=heading+move.turn*i/60*Mathf.Deg2Rad;
                    game.eyes.transform.SetPositionAndRotation(level*(Vector3.up*up),
                        level*Quaternion.LookRotation(new Vector3(Mathf.Sin(bearing)*Mathf.Cos(rise),Mathf.Sin(rise),Mathf.Cos(bearing)*Mathf.Cos(rise))));
                }
                if(!stood)
                {
                    stood=true;
                    game.enabled=false;
                    BinarySystem.Reset(at.Epoch);
                    game.Local.ManualEntry(at.Latitude,at.Angle,altitude,Vector3.zero);
                    game.weather.Airflow.Seek(SkyClock,(float)altitude,OceanWorld.Point(at.Latitude,at.Angle));
                    if(storm!=WeatherPreset.Live) Raise(at,storm,distance);
                    game.eyes.fieldOfView=60;
                    for(int i=0;i<90;i++) { Pose(0); yield return Frames(1); }
                    // A sky still compiling is drawn in plain teal.
                    while(ShaderUtil.anythingCompiling) yield return Frames(1);
                }
                for(int i=0;i<40;i++) { Pose(0); yield return Frames(1); }
                const int Last=90;
                (Vector4[],Vector4[]) before=default;
                for(int i=1;i<=Last;i++)
                {
                    // After a quick turn the eye rests for a quarter of a second.
                    Pose(move.name=="stop" ? Math.Min(i,Last-15) : i);
                    yield return Frames(1);
                    if(i==Last-1) before=Compare();
                }
                Judge(label,before,Compare());
                Save(label);
            }
        }

        static IEnumerator Marched()
        {
            var ground=new[]{ ("still",0f,0f,0f),("turn",0f,0f,12f),("spin",0f,0f,120f),("stop",0f,0f,120f),("walk",2f,0f,0f),("drive",15f,0f,0f) };
            var fair=Scout("fair-cumulus",.45f,.75f,120,(a,b,c)=>Height(a,b) is >1 and <60 && Forecast(a,b,18000,f=>f.Storm is >.04f and <.40f));
            float deck=game.weather.Airflow.Front(fair.Latitude,fair.Angle).CloudBase;
            yield return March("fair",fair,Height(fair.Latitude,fair.Angle)+3,14,33,ground);
            yield return March("under",fair,deck-350,30,33,new[]{ ("fly",80f,0f,0f) });
            yield return March("through",fair,deck-60,30,33,new[]{ ("fly",80f,25f,0f) });
            var open=Scout("cirrus",.5f,.8f,100,(a,b,c)=>Height(a,b) is >1 and <60 && Forecast(a,b,30000,f=>f.Coverage<.02f));
            yield return March("ice",open,Height(open.Latitude,open.Angle)+3,14,40,new[]{ ("still",0f,0f,0f) });
            // A low sun lights the ice and every rim from the side.
            var low=Scout("march-dusk",.06f,.11f,60,(a,b,c)=>Height(a,b) is >1 and <60 && Forecast(a,b,18000,f=>f.Storm is >.04f and <.40f));
            yield return March("dusk",low,Height(low.Latitude,low.Angle)+3,14,20,new[]{ ("still",0f,0f,0f) });
            var grey=Scout("overcast",.4f,.75f,60,(a,b,c)=>Height(a,b)>3 && Sees(a,b,c,h=>h>1,200,700) && Forecast(a,b,6000,f=>f.Storm is >.34f and <.72f));
            yield return March("overcast",grey,Height(grey.Latitude,grey.Angle)+3,16,33,ground);
            var front=Scout("storm-front",.35f,.7f,95,(a,b,c)=>Leeward(a,b,c,180) && Height(a,b) is >4 and <40 && Forecast(a,b,40000,f=>f.Storm<.44f));
            yield return March("storm",front,Height(front.Latitude,front.Angle)+3,9,33,ground,WeatherPreset.Squall,16500);
        }
    }
}
