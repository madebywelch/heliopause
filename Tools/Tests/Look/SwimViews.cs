using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // Ground in motion. A still cannot show terrain that creeps, breathes or
    // boils under a flying ship, so this flies 60 frames at 60 a second over
    // each kind of ground, carries every frame back to an earlier one by the
    // known motion of the camera, and measures what did not move with the ground.
    public static partial class LookViews
    {
        const int SwimFrames=60, SwimLag=6, SwimBlock=24;

        sealed class Leg
        {
            public string name;
            public int world;
            public string cover;
            public float above, speed;
            public Lookout at;
        }

        struct Swim
        {
            public float slide, worst, boil, moving; // Median and 90th percentile drift, share that lost its pattern, share that moved
            public float spark; // Change of light that no drift explains, in steps of 255, 90th percentile
            public int blocks;
        }

        // Where the ship and the camera on it were in one frame.
        struct Pose
        {
            public double east, north;
            public float height;
            public Quaternion attitude;
            public Matrix4x4 toCamera;

            public static Pose Now() => new() { east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius,
                height=game.Local.Position.y, attitude=game.Rotation, toCamera=game.eyes.worldToCameraMatrix };
        }

        sealed class SceneDepth : ScriptableRenderPass
        {
            public float[] depth;
            int width, height;
            public bool wanted;
            readonly Material copy;

            public SceneDepth()
            {
                renderPassEvent=RenderPassEvent.AfterRenderingTransparents;
                copy=new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Editor/SwimDepth.shader"));
            }

            sealed class Data { public TextureHandle texture; public Material copy; public SceneDepth owner; }

            // The scene can be drawn smaller than the window it is enlarged for.
            void Keep(float[] drawn)
            {
                int w=game.eyes.pixelWidth, h=game.eyes.pixelHeight;
                depth=new float[w*h];
                for(int y=0;y<h;y++) for(int x=0;x<w;x++)
                    depth[y*w+x]=drawn[y*height/h*width+x*width/w];
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                var size=graph.GetTextureDesc(resources.activeDepthTexture);
                var flat=graph.CreateTexture(new TextureDesc(size.width,size.height) { format=GraphicsFormat.R32_SFloat, name="Swim depth" });
                using(var builder=graph.AddRasterRenderPass<Data>("Swim depth",out var data))
                {
                    data.texture=resources.activeDepthTexture;
                    data.copy=copy;
                    builder.UseTexture(data.texture);
                    builder.SetRenderAttachment(flat,0);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (Data d,RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd,d.texture,new Vector4(1,1,0,0),d.copy,0));
                }
                using(var builder=graph.AddUnsafePass<Data>("Read swim depth",out var data))
                {
                    data.texture=flat;
                    data.owner=this;
                    (width,height)=(size.width,size.height);
                    builder.UseTexture(flat);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (Data d,UnsafeGraphContext context) =>
                    {
                        var owner=d.owner;
                        context.cmd.RequestAsyncReadback((Texture)d.texture,0,done => owner.Keep(done.GetData<float>().ToArray()));
                    });
                }
            }
        }

        static byte[] Grab(out int width,out int height)
        {
            var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
            var rt=(RenderTexture)type.GetField("m_TargetTexture",Instance).GetValue(view);
            (width,height)=(rt.width,rt.height);
            var prior=RenderTexture.active;
            var copy=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(rt,copy,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(rt,copy);
            RenderTexture.active=copy;
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,width,height),0,0);
            var bytes=image.GetRawTextureData();
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
            UnityEngine.Object.Destroy(image);
            return bytes;
        }

        static void Png(string name,byte[] rgb,int width,int height)
        {
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            image.LoadRawTextureData(rgb);
            image.Apply();
            File.WriteAllBytes(Path.Combine(Folder,name+".png"),image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
        }

        // Brightness as the eye gets it, with the last grain of the pixel grid
        // taken off, since carrying a picture over by part of a pixel does too.
        static float[] Tone(byte[] rgb,int w,int h)
        {
            var raw=new float[w*h];
            var soft=new float[w*h];
            Parallel.For(0,h,y=>
            {
                for(int i=y*w;i<y*w+w;i++) raw[i]=(.30f*rgb[3*i]+.59f*rgb[3*i+1]+.11f*rgb[3*i+2])/255;
            });
            Parallel.For(1,h-1,y=>
            {
                for(int x=1;x<w-1;x++)
                {
                    int i=y*w+x;
                    soft[i]=.25f*raw[i]+.125f*(raw[i-1]+raw[i+1]+raw[i-w]+raw[i+w])
                        +.0625f*(raw[i-w-1]+raw[i-w+1]+raw[i+w-1]+raw[i+w+1]);
                }
            });
            return soft;
        }

        static float Fetch(float[] image,int w,float x,float y)
        {
            int i=(int)x, j=(int)y;
            float u=x-i, v=y-j;
            int n=j*w+i;
            return (image[n]*(1-u)+image[n+1]*u)*(1-v)+(image[n+w]*(1-u)+image[n+w+1]*u)*v;
        }

        // Where each pixel of one frame has to be in a later one. Ground that has
        // no depth of its own belongs to the globe behind the terrain.
        static (float[] x,float[] y) Carry(float[] depth,int w,int h,Pose start,Pose end,float hull)
        {
            var eyes=game.eyes;
            var project=eyes.projectionMatrix;
            var to=end.toCamera*Matrix4x4.Rotate(Quaternion.Inverse(end.attitude));
            var from=Matrix4x4.Rotate(start.attitude)*start.toCamera.inverse;
            var move=new Vector3((float)(end.east-start.east),end.height-start.height,(float)(end.north-start.north));
            var eye=from.MultiplyPoint3x4(Vector3.zero);
            float eyeHeight=start.height+eye.y;
            float near=eyes.nearClipPlane, far=eyes.farClipPlane, px=project.m00, py=project.m11;
            const float globe=2*1700000f;
            var mapX=new float[w*h];
            var mapY=new float[w*h];
            Parallel.For(0,h,row=>
            {
                for(int column=0;column<w;column++)
                {
                    int n=row*w+column;
                    var ray=new Vector3((2*(column+.5f)/w-1)/px,(2*(row+.5f)/h-1)/py,-1);
                    float z=depth[n], reach;
                    if(z>1e-7f) reach=near*far/(near+z*(far-near));
                    else
                    {
                        // Drop of the ray below the eye against the curve of the globe,
                        // first to the datum, then to the land or sea that lies there.
                        var d=from.MultiplyVector(ray);
                        float a=(d.x*d.x+d.z*d.z)/globe, level=0;
                        reach=-1;
                        for(int turn=0;turn<3;turn++)
                        {
                            float drop=eyeHeight-level, root=d.y*d.y-4*a*drop;
                            if(d.y>=0 || drop<=0 || root<0) { reach=-1; break; }
                            reach=2*drop/(-d.y+Mathf.Sqrt(root));
                            if(turn<2) level=Mathf.Max(0,OceanWorld.Height(start.east+eye.x+d.x*reach,start.north+eye.z+d.z*reach,48));
                        }
                        if(reach<0) { mapX[n]=-1; continue; }
                    }
                    if(reach<hull) { mapX[n]=-1; continue; }
                    var p=from.MultiplyPoint3x4(ray*reach);
                    var q=p-move;
                    q.y+=(p.x*p.x+p.z*p.z-q.x*q.x-q.z*q.z)/globe;
                    q=to.MultiplyPoint3x4(q);
                    if(q.z>-near) { mapX[n]=-1; continue; }
                    mapX[n]=(px*q.x/-q.z*.5f+.5f)*w-.5f;
                    mapY[n]=(py*q.y/-q.z*.5f+.5f)*h-.5f;
                }
            });
            return (mapX,mapY);
        }

        static float[] Half(float[] a,int w,int h)
        {
            var b=new float[(w/2)*(h/2)];
            for(int y=0;y<h/2;y++) for(int x=0;x<w/2;x++)
            {
                int i=2*y*w+2*x;
                b[y*(w/2)+x]=.25f*(a[i]+a[i+1]+a[i+w]+a[i+w+1]);
            }
            return b;
        }

        // Finds the shift that lays one patch over the other, coarse to fine, and
        // how alike the two are once it is taken out.
        static bool Match(float[][] still,float[][] moved,int w,int cx,int cy,out Vector2 shift,out float alike,out float spark)
        {
            shift=Vector2.zero;
            alike=spark=0;
            for(int level=2;level>=0;level--)
            {
                int lw=w>>level, x0=cx>>level, y0=cy>>level, r=level==2 ? 8 : level==1 ? 12 : 16;
                var a=still[level];
                var b=moved[level];
                int lh=a.Length/lw;
                if(x0<r+2 || y0<r+2 || x0>lw-r-3 || y0>lh-r-3) return false;
                shift*=level==2 ? 1 : 2;
                for(int turn=0;turn<6;turn++)
                {
                    if(Mathf.Abs(shift.x)>r*.75f || Mathf.Abs(shift.y)>r*.75f) return false;
                    if(x0-r+shift.x<1 || y0-r+shift.y<1 || x0+r+shift.x>lw-3 || y0+r+shift.y>lh-3) return false;
                    double sa=0,sb=0,saa=0,sbb=0,sab=0;
                    int count=0;
                    for(int y=-r;y<=r;y++) for(int x=-r;x<=r;x++)
                    {
                        float p=a[(y0+y)*lw+x0+x], q=Fetch(b,lw,x0+x+shift.x,y0+y+shift.y);
                        if(q<0 || float.IsNaN(q)) return false;
                        sa+=p; sb+=q; saa+=p*p; sbb+=q*q; sab+=p*q; count++;
                    }
                    double va=saa/count-sa/count*sa/count, vb=sbb/count-sb/count*sb/count;
                    if(va<2.5e-5 || vb<1e-6) return false; // Nothing there to follow
                    float gain=(float)Math.Sqrt(va/vb), ma=(float)(sa/count), mb=(float)(sb/count);
                    alike=(float)((sab/count-sa/count*sb/count)/Math.Sqrt(va*vb));
                    spark=(float)(255*Math.Sqrt(va*Math.Max(0,1-alike*alike)));
                    double xx=0,xy=0,yy=0,tx=0,ty=0;
                    for(int y=-r;y<=r;y++) for(int x=-r;x<=r;x++)
                    {
                        int n=(y0+y)*lw+x0+x;
                        float gx=.5f*(a[n+1]-a[n-1]), gy=.5f*(a[n+lw]-a[n-lw]);
                        float e=a[n]-ma-gain*(Fetch(b,lw,x0+x+shift.x,y0+y+shift.y)-mb);
                        xx+=gx*gx; xy+=gx*gy; yy+=gy*gy; tx+=gx*e; ty+=gy*e;
                    }
                    double det=xx*yy-xy*xy, trace=xx+yy;
                    if(det<.02*trace*trace) return false; // A lone edge slides along itself unseen
                    var step=new Vector2((float)((yy*tx-xy*ty)/det),(float)((xx*ty-xy*tx)/det));
                    shift+=Vector2.ClampMagnitude(step,2);
                    if(step.sqrMagnitude<1e-4f) break;
                }
            }
            return true;
        }

        static float Quantile(List<float> values,float q)
        {
            if(values.Count==0) return 0;
            values.Sort();
            return values[Mathf.Min(values.Count-1,(int)(values.Count*q))];
        }

        // Green holds still, red creeps by three pixels or more in a tenth of a
        // second. White has changed so much that nothing is left to follow.
        static void Paint(byte[] picture,int w,int h,int cx,int cy,float slide,bool lost,Vector2 shift)
        {
            float t=Mathf.Clamp01(slide/3);
            var tint=lost ? Color.white : t<.5f ? Color.Lerp(new(.05f,.45f,.12f),new(1,.85f,.1f),2*t) : Color.Lerp(new(1,.85f,.1f),new(1,.08f,.02f),2*t-1);
            for(int y=cy-SwimBlock/2;y<cy+SwimBlock/2;y++) for(int x=cx-SwimBlock/2;x<cx+SwimBlock/2;x++)
            {
                if(x<0 || y<0 || x>=w || y>=h) continue;
                int n=3*(y*w+x);
                for(int c=0;c<3;c++) picture[n+c]=(byte)Mathf.Clamp(.45f*picture[n+c]+.55f*255*tint[c],0,255);
            }
            // Eight times as long as the drift itself.
            for(int i=0;i<=24 && !lost;i++)
            {
                int x=cx+(int)(shift.x*i/3), y=cy+(int)(shift.y*i/3);
                if(x<0 || y<0 || x>=w || y>=h) break;
                int n=3*(y*w+x);
                picture[n]=picture[n+1]=picture[n+2]=0;
            }
        }

        static Swim Measure(byte[] first,byte[] later,float[] depth,int w,int h,Pose start,Pose end,float hull,byte[] map)
        {
            var (x,y)=Carry(depth,w,h,start,end,hull);
            float[] a=Tone(first,w,h), b=Tone(later,w,h), carried=new float[w*h];
            Parallel.For(0,w*h,n => carried[n]=x[n]<1 || y[n]<1 || x[n]>w-3 || y[n]>h-3 ? -1000 : Fetch(b,w,x[n],y[n]));
            var still=new[]{a,Half(a,w,h),null};
            var moved=new[]{carried,Half(carried,w,h),null};
            still[2]=Half(still[1],w/2,h/2);
            moved[2]=Half(moved[1],w/2,h/2);
            int columns=w/SwimBlock, rows=h/SwimBlock;
            var found=new (bool ok,Vector2 shift,float alike,float spark)[columns*rows];
            Parallel.For(0,found.Length,i=>
            {
                int cx=(i%columns)*SwimBlock+SwimBlock/2, cy=(i/columns)*SwimBlock+SwimBlock/2;
                // Leave out silhouettes, where near and far share a patch.
                float least=float.MaxValue, most=0;
                for(int k=0;k<9;k++)
                {
                    int px=Mathf.Clamp(cx+(k%3-1)*14,0,w-1), py=Mathf.Clamp(cy+(k/3-1)*14,0,h-1), n=py*w+px;
                    if(x[n]<0) return;
                    float z=Mathf.Max(depth[n],1e-9f);
                    least=Mathf.Min(least,z);
                    most=Mathf.Max(most,z);
                }
                if(most>2.2f*least && least>1e-7f) return;
                bool ok=Match(still,moved,w,cx,cy,out var shift,out float alike,out float spark);
                found[i]=(ok,shift,alike,spark);
            });
            var slides=new List<float>();
            var sparks=new List<float>();
            int lost=0;
            for(int i=0;i<found.Length;i++)
            {
                if(!found[i].ok) continue;
                sparks.Add(found[i].spark);
                bool gone=found[i].alike<.6f;
                float d=found[i].shift.magnitude;
                if(gone) lost++; else slides.Add(d);
                if(map!=null) Paint(map,w,h,(i%columns)*SwimBlock+SwimBlock/2,(i/columns)*SwimBlock+SwimBlock/2,d,gone,found[i].shift);
            }
            int all=lost+slides.Count, loose=lost+slides.Count(d => d>1);
            return new Swim { spark=Quantile(sparks,.9f), slide=Quantile(slides,.5f), worst=Quantile(slides,.9f), boil=lost/(float)Mathf.Max(1,all), moving=loose/(float)Mathf.Max(1,all), blocks=all };
        }

        static bool Covers(string cover,double latitude,double angle,float bearing)
        {
            double R=OceanWorld.Radius;
            foreach(int d in new[]{0,150,400,900,1800})
            {
                double east=latitude*R+d*Math.Sin(bearing), north=angle*R+d*Math.Cos(bearing);
                float h=OceanWorld.Height(east,north);
                if(cover=="sea") { if(h>-14) return false; continue; }
                if(h<2) return false;
                var normal=new Vector3(OceanWorld.Height(east-4,north)-OceanWorld.Height(east+4,north),8,
                    OceanWorld.Height(east,north-4)-OceanWorld.Height(east,north+4)).normalized;
                var life=Habitat.Sample(east,north,h,normal);
                if(!(cover switch
                {
                    "grass" => life.Region.Meadow>.5f && life.Zone.Frost+life.Zone.Heat<.3f,
                    "forest" => life.Region.Woodland>.55f && life.Zone.Frost+life.Zone.Heat<.3f && h<44,
                    "sand" => life.Sand>.6f || life.Zone.Heat>.6f && OceanWorld.World!=1,
                    "rock" => life.Region.Heath>.5f && life.Zone.Frost+life.Zone.Heat<.4f && h>14,
                    "snow" => life.Zone.Frost>.65f,
                    _ => false
                })) return false;
            }
            return true;
        }

        // Half of a globe lies more than 30 degrees from its equator.
        static bool Scout(Leg leg)
        {
            uint seed=2166136261;
            foreach(char c in OceanWorld.Name(leg.world)+leg.cover) seed=(seed^c)*16777619;
            var random=new System.Random((int)(seed&0x7fffffff));
            for(int i=0;i<600000;i++)
            {
                double side=random.Next(2)*2-1;
                var at=new Lookout { Latitude=side*(.42+.2*random.NextDouble()), Angle=(random.NextDouble()-.5)*2*Math.PI,
                    Epoch=random.NextDouble()*SolarSystem.Period };
                var star=SolarSystem.Surface(leg.world,at.Latitude,at.Angle,0,at.Epoch);
                if(star.Direction.y<.35f || star.Direction.y>.75f || star.Visibility<.99f) continue;
                at.Bearing=Mathf.Atan2(star.Direction.x,star.Direction.z)-1.4f;
                // Not along one axis of the grid.
                if(Mathf.Abs(Mathf.Sin(2*at.Bearing))<.6f || !Covers(leg.cover,at.Latitude,at.Angle,at.Bearing)) continue;
                leg.at=at;
                return true;
            }
            return false;
        }

        static readonly List<Renderer> hidden=new();
        static Pose shown; // As the last picture was drawn

        // Only the ground is measured. The ship would cover it.
        static void HideShip(bool hide)
        {
            foreach(var r in hidden) if(r) r.forceRenderingOff=false;
            hidden.Clear();
            if(!hide) return;
            foreach(var r in UnityEngine.Object.FindObjectsByType<Renderer>())
            {
                var shader=r.sharedMaterial ? r.sharedMaterial.shader.name : "";
                if(r.forceRenderingOff || shader.Contains("Basalt") || shader.Contains("Regional") || shader.Contains("Highland") || shader.Contains("Flora") || shader.Contains("Dune") ||
                    shader.Contains("Breakers") || shader.Contains("Ocean")) continue;
                r.forceRenderingOff=true;
                hidden.Add(r);
            }
        }

        // From an eye without a ship, so that only the ground is in the picture, or
        // from the helm or the outside view of a ship that really flies.
        static IEnumerator Fly(Leg leg,string label,string seat,int[] scale,bool film)
        {
            double R=OceanWorld.Radius;
            var heading=new Vector3(Mathf.Sin(leg.at.Bearing),0,Mathf.Cos(leg.at.Bearing));
            var velocity=heading*leg.speed;
            var step=velocity/60;
            bool free=seat=="free";
            // The dust that a low flight raised has to settle before the next one.
            int approach=free ? 110 : 360;
            double east=leg.at.Latitude*R-step.x*approach, north=leg.at.Angle*R-step.z*approach;
            // Clear the highest ground on the way, and measure from the mean.
            float top=0, mean=0;
            for(int i=0;i<40;i++)
            {
                float rise=Mathf.Max(0,OceanWorld.Height(east+step.x*i*5,north+step.z*i*5));
                top=Mathf.Max(top,rise);
                mean+=rise/40;
            }
            float altitude=(leg.above<100 ? top : mean)+leg.above;
            BinarySystem.Reset(leg.at.Epoch);
            game.enabled=!free;
            if(game.Exterior!=(seat=="chase")) yield return Tap(Key.V);
            game.StopTurn(free ? Quaternion.identity : Quaternion.LookRotation(heading));
            game.Local.ManualEntry(east/R,north/R,altitude,velocity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            if(free)
            {
                game.eyes.transform.SetPositionAndRotation(heading*(leg.speed>0 ? 80 : 0),Quaternion.LookRotation(
                    heading*Mathf.Cos(.21f)+Vector3.down*Mathf.Sin(.21f)));
                game.eyes.fieldOfView=60;
            }
            else if(!game.Cruising) yield return Tap(Key.Z);
            var pass=new SceneDepth();
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            RenderScale.Apply(asset,scale[^1]*.01f);
            int drawn=0;
            void Begin(ScriptableRenderContext context,Camera camera)
            {
                if(camera!=game.eyes) return;
                drawn++;
                shown=Pose.Now();
                // Clouds drift on their own between the eye and the ground.
                Shader.SetGlobalVector("_CloudSpan",Vector4.zero);
                if(pass.wanted) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
            }
            void Advance()
            {
                if(!free) return;
                east+=step.x;
                north+=step.z;
                game.Local.ManualEntry(east/R,north/R,altitude,velocity);
                game.weather.Simulate(game,1f/60);
            }
            RenderPipelineManager.beginCameraRendering+=Begin;
            for(int i=0;i<approach;i++) { Advance(); if(i%20==0) HideShip(free); yield return Frames(1); }
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            var frames=new byte[SwimFrames][];
            var poses=new Pose[SwimFrames];
            var depths=new Dictionary<int,float[]>();
            int w=0,h=0;
            drawn=0;
            for(int k=0;k<SwimFrames;k++)
            {
                Advance();
                // Two scales take turns, so that every pair of frames spans a change.
                if(k%10==3) RenderScale.Apply(asset,scale[k/10%scale.Length]*.01f);
                pass.wanted=k%10==0 && k+SwimLag<SwimFrames;
                pass.depth=null;
                yield return Frames(1);
                frames[k]=Grab(out w,out h);
                poses[k]=shown;
                if(!pass.wanted) continue;
                AsyncGPUReadback.WaitAllRequests();
                if(pass.depth==null) throw new InvalidOperationException("No depth arrived for frame "+k);
                depths[k]=pass.depth;
            }
            RenderPipelineManager.beginCameraRendering-=Begin;
            RenderScale.Apply(asset,1);
            if(drawn!=SwimFrames) Debug.LogError($"LOOK FAILED {label} drew {drawn} frames in {SwimFrames} steps");
            var sum=new Swim();
            byte[] map=null;
            float instant=0, hull=free ? 0 : 90;
            foreach(var (k,depth) in depths)
            {
                var picture=k==20 ? (byte[])frames[k].Clone() : null;
                var one=Measure(frames[k],frames[k+SwimLag],depth,w,h,poses[k],poses[k+SwimLag],hull,picture);
                var next=Measure(frames[k],frames[k+1],depth,w,h,poses[k],poses[k+1],hull,null);
                instant+=next.slide/depths.Count;
                sum.spark+=next.spark/depths.Count;
                sum.slide+=one.slide/depths.Count;
                sum.worst+=one.worst/depths.Count;
                sum.boil+=one.boil/depths.Count;
                sum.moving+=one.moving/depths.Count;
                sum.blocks+=one.blocks/depths.Count;
                if(picture!=null) map=picture;
            }
            Png(label+"-map",map,w,h);
            for(int k=film ? 0 : 20;k<(film ? SwimFrames : 39);k+=film ? 1 : SwimLag) Png($"{label}-{k:D2}",frames[k],w,h);
            var end=poses[SwimFrames-1];
            Debug.Log(FormattableString.Invariant($"LOOK SWIM {label} slide={sum.slide:F3} worst={sum.worst:F3} boil={sum.boil:F3} step={instant:F3} moving={sum.moving:F3} spark={sum.spark:F2} blocks={sum.blocks} lat={leg.at.Latitude:F3} bearing={leg.at.Bearing*Mathf.Rad2Deg:F0} altitude={end.height:F0} mean={mean:F0} speed={game.Local.Velocity.magnitude:F0} cover={game.weather.Airflow.Coverage:F2} fog={RenderSettings.fogDensity:F6}"));
            // Every world failed these in build 0039, with two to ten times as much.
            // Waves, leaves and the shade of a cloud move by themselves, so the
            // sea is judged from high enough to look past them and low enough to
            // see it through the haze, whose smooth shade gives nothing to follow.
            // A picture with little to follow is not judged at all.
            float limit=leg.cover=="sea" ? leg.above is >100 and <1000 ? .35f : 99 : leg.above<100 ? .5f : leg.above<1000 ? .25f : .6f;
            if(sum.blocks>600) Expect(sum.slide<limit,FormattableString.Invariant($"{label} creeps {sum.slide:F2} pixels in a tenth of a second, limit {limit:F2}"));
        }

        static IEnumerator Swimming()
        {
            // swim:vesper+rime:grass+snow:low+still:free+chase:88+100-77:film  Any part may be
            // left out. The numbers are percent of the window that RenderScale draws.
            var parts=Only.Split(':');
            string[] Part(int i,params string[] all) => parts.Length>i && parts[i]!="" ? parts[i].Split('+') : all;
            bool film=parts.Length>6; // Keeps all 60 pictures instead of four
            var worlds=Part(1,"vesper","ochre","lumen","rime");
            var covers=Part(2,"grass","forest","sand","rock","snow","sea");
            var heights=Part(3,"low","medium","high");
            var seats=Part(4,"free");
            var scales=Part(5,"100");
            deadline+=3000;
            if(seats.Any(seat => seat!="free"))
            {
                typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
                yield return Frames(30);
                yield return Tap(Key.I);
                yield return Frames(300);
            }
            Time.captureDeltaTime=1f/60;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant();
                if(!worlds.Contains(name)) continue;
                OceanWorld.World=world;
                foreach(string cover in covers)
                {
                    var leg=new Leg { world=world, cover=cover };
                    if(!Scout(leg)) { Debug.Log($"LOOK SWIM {name} has no {cover} to fly over"); continue; }
                    foreach(string height in heights)
                    {
                        (leg.above,leg.speed)=height switch { "low" => (14f,140f), "medium" => (260f,600f), "still" => (2f,0f), _ => (2300f,2200f) };
                        foreach(string seat in seats)
                        foreach(string scale in scales)
                            yield return Fly(leg,$"{name}-{cover}-{height}"+(seat=="free" ? "" : "-"+seat)+(scale=="100" ? "" : "-at"+scale),seat,Array.ConvertAll(scale.Split('-'),int.Parse),film);
                    }
                }
            }
        }
    }
}
