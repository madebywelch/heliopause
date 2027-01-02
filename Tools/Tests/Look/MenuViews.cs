using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // The picture behind the menu. menu-plate draws the ship at her berth between
    // the dunes, as Tools/Title/bake.sh asks. menu-scout looks for other berths.
    public static partial class LookViews
    {
        struct Pitch { public LandingSite Site; public float View, Score, Aside; public Vector3 Eye; }

        static Vector2 Along(float bearing) => new(Mathf.Sin(bearing*Mathf.Deg2Rad),Mathf.Cos(bearing*Mathf.Deg2Rad));

        // A calm place whose light comes from this many degrees to the right of the view.
        static List<Pitch> Berths(double east,double north,float spread,float sunRight,float high,int tests,int keep)
        {
            OceanWorld.World=1;
            var sand=Internal<Loose>(typeof(OceanWorld),"SandAt");
            var level=Internal<Level>(typeof(LandingSite),"Survey",typeof(int),typeof(int),typeof(int),typeof(float),
                typeof(LandingSite).MakeByRefType(),typeof(float).MakeByRefType());
            var star=SolarSystem.Surface(1,east/OceanWorld.Radius,north/OceanWorld.Radius,0,BinarySystem.Time).Direction;
            float sunAt=Mathf.Atan2(star.x,star.z)*Mathf.Rad2Deg, view=sunAt-sunRight;
            var found=new List<Pitch>();
            var random=new System.Random(7);
            int tested=0;
            for(int i=0;i<200000 && tested<tests;i++)
            {
                int x=(int)((east+(random.NextDouble()-.5)*2*spread)/4)*4, z=(int)((north+(random.NextDouble()-.5)*2*spread)/4)*4;
                if(sand(1,x,z).loose<.999f) continue;
                float y=OceanWorld.Height(x,z);
                if(y<6 || !level(1,x,z,y,out var site,out _)) continue;
                tested++;
                foreach(float away in new[]{46f,56})
                {
                    // The ship stands to the right of the middle.
                    var back=Along(view+8.5f);
                    double ex=x-back.x*away, ez=z-back.y*away;
                    float ground=OceanWorld.Height(ex,ez), eye=ground+2.6f;
                    if(ground-y is <-.6f or >7) continue;
                    // Nothing between the eye and the feet, and light on both.
                    bool open=true;
                    for(float r=4;r<away-6 && open;r+=2) open=OceanWorld.Height(ex+back.x*r,ez+back.y*r)<Mathf.Lerp(eye,y,r/away)-.15f;
                    if(!open || Skyline(sand,x,z,y+1,Along(sunAt)).angle>Mathf.Tan((high-3.5f)*Mathf.Deg2Rad)) continue;
                    float score=0, mean=0, square=0, dark=0;
                    int n=0, d=0;
                    for(float a=-27;a<=27;a+=3)
                    {
                        var way=Along(view+a);
                        var (angle,rock,_)=Skyline(sand,ex,ez,eye,way);
                        n++; mean+=angle; square+=angle*angle;
                        if(rock) score-=.02f;
                        if(angle>.13f) score-=8*(angle-.13f);
                        for(float r=14;r<500;r*=1.25f)
                        {
                            double px=ex+way.x*r, pz=ez+way.y*r;
                            float h=OceanWorld.Height(px,pz);
                            float sx=(float)(OceanWorld.Height(px+2,pz)-h)/2, sz=(float)(OceanWorld.Height(px,pz+2)-h)/2;
                            float lit=Vector3.Dot(new Vector3(-sx,1,-sz).normalized,star);
                            if(a<-6) { d++; if(lit<=.01f) dark++; }
                            else if(r<120 && lit<=0) score-=.01f;
                        }
                    }
                    mean/=n;
                    score+=9*Mathf.Clamp(mean,-.02f,.07f)+14*Mathf.Sqrt(Mathf.Max(0,square/n-mean*mean))+1.6f*Mathf.Min(.45f,dark/d)+.05f*Mathf.Clamp(ground-y,0,4);
                    found.Add(new Pitch{Site=site,View=view,Score=score,Aside=away,Eye=new Vector3((float)(ex-x),eye,(float)(ez-z))});
                }
            }
            found.Sort((a,b) => b.Score.CompareTo(a.Score));
            var chosen=new List<Pitch>();
            foreach(var one in found)
            {
                if(chosen.Exists(k => Math.Abs(k.Site.East-one.Site.East)+Math.Abs(k.Site.North-one.Site.North)<150)) continue;
                chosen.Add(one);
                if(chosen.Count==keep) break;
            }
            Debug.Log(FormattableString.Invariant($"LOOK menu {tested} places, {found.Count} usable, sun {Mathf.Asin(star.y)*Mathf.Rad2Deg:F1} at {sunAt:F0}"));
            return chosen;
        }

        // The berth that was found and what its picture is taken with. Metres away,
        // degrees to the side and the height of the star.
        const double BerthEast=-40620, BerthNorth=41196;
        const float BerthView=-241.7f+8.5f, BerthBow=-42;

        static IEnumerator Moor(float high)
        {
            game.enabled=true;
            Morning(1,BerthEast,BerthNorth,high);
            OceanWorld.World=1;
            var level=Internal<Level>(typeof(LandingSite),"Survey",typeof(int),typeof(int),typeof(int),typeof(float),
                typeof(LandingSite).MakeByRefType(),typeof(float).MakeByRefType());
            if(!level(1,(int)BerthEast,(int)BerthNorth,OceanWorld.Height(BerthEast,BerthNorth),out var site,out _)) throw new InvalidOperationException("The berth is gone.");
            game.Local.Park(site);
            game.StopTurn(site.Pose*Quaternion.Euler(0,BerthView+180-BerthBow,0));
            yield return Frames(20);
            if(!game.weather.DebugPanel.Set(game,Sky())) throw new InvalidOperationException("Weather unavailable");
            // Still air: an open sky, whatever the forecast says.
            RenderPipelineManager.beginCameraRendering-=Clear;
            RenderPipelineManager.beginCameraRendering+=Clear;
        }

        static void Clear(ScriptableRenderContext context,Camera camera) => Shader.SetGlobalVector("_CloudSpan",Vector4.zero);

        // Where the lens stands and where it looks, with the ship at this place of the picture.
        static (Vector3 eye,Vector3 look,Vector3 up) Lens(float away,float turned,float above,float fov,float aspect,Vector2 place)
        {
            var turn=Quaternion.Inverse(game.Rotation);
            float bearing=BerthView+turned, deck=game.Local.Position.y;
            var back=Along(bearing);
            double ex=BerthEast-back.x*away, ez=BerthNorth-back.y*away;
            var eye=new Vector3(-back.x*away,OceanWorld.Height(ex,ez)+above-deck,-back.y*away);
            float tan=Mathf.Tan(fov*.5f*Mathf.Deg2Rad), x=(2*place.x-1)*aspect*tan, y=(1-2*place.y)*tan;
            // Aimed over the sand and not over a deck, so every ship gets the same ground.
            float down=Mathf.Atan2(eye.y+deck-OceanWorld.Height(BerthEast,BerthNorth)-2.45f,away)*Mathf.Rad2Deg;
            var pose=Quaternion.Euler(down+Mathf.Atan(y)*Mathf.Rad2Deg,bearing-Mathf.Atan(x)*Mathf.Rad2Deg,0);
            Debug.Log(FormattableString.Invariant($"LOOK menu eye {eye:F2} over the deck, {eye.y+deck-OceanWorld.Height(BerthEast,BerthNorth):F2} over the sand, falls {pose.eulerAngles.x:F2} degrees"));
            return (turn*eye,turn*(pose*Vector3.forward),turn*Vector3.up);
        }

        // The rooms are lit for the evening. The floods outside would bleach the sand.
        static readonly List<(Light lamp,float power)> evening=new();
        static void Glow()
        {
            evening.Clear();
            if(game.systems.IsOn("Landing")) game.systems.Toggle("Landing");
            foreach(var lamp in UnityEngine.Object.FindObjectsByType<Light>())
            {
                if(!lamp.isActiveAndEnabled || lamp.type==LightType.Directional || lamp.range>9) continue;
                Debug.Log(FormattableString.Invariant($"LOOK lamp {lamp.name} {lamp.type} {lamp.intensity:F2} range {lamp.range:F1} at {lamp.transform.position:F1}"));
                // The ship sets her lamps anew in every frame.
                if(!lamp.name.Contains("orch")) evening.Add((lamp,lamp.intensity*(game.Hull.Plan!=null ? 3 : 10)));
            }
        }

        static void Hide(Vector3 eye)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=eye*1.08f-Vector3.up*2;
        }

        // One over the metres behind every pixel, as TitlePlate keeps it. A block of
        // it holds the nearest thing around, so the edge of the hull moves with her.
        sealed class PlateDepth : ScriptableRenderPass, IDisposable
        {
            readonly Material material=new(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Editor/MenuDepth.shader"));
            readonly RTHandle sheet;

            internal PlateDepth(int width,int height)
            {
                sheet=RTHandles.Alloc(width,height,GraphicsFormat.R32_SFloat,name:"Plate depth");
                material.SetFloat("_MenuNearest",TitlePlate.Nearest);
                renderPassEvent=RenderPassEvent.AfterRenderingTransparents;
                ConfigureInput(ScriptableRenderPassInput.Depth);
                RenderPipelineManager.beginCameraRendering+=Begin;
            }

            void Begin(ScriptableRenderContext context,Camera camera)
            {
                if(camera==game.eyes) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                var blit=new RenderGraphUtils.BlitMaterialParameters(resources.activeColorTexture,graph.ImportTexture(sheet),material,0);
                using var builder=graph.AddBlitPass(blit,passName:"Plate depth",returnBuilder:true);
                builder.UseTexture(resources.cameraDepthTexture,AccessFlags.Read);
            }

            // Sixteen bits, in the rows of a picture file.
            internal ushort[] Read()
            {
                var read=AsyncGPUReadback.Request(sheet.rt,0);
                read.WaitForCompletion();
                if(read.hasError) throw new InvalidOperationException("Cannot read the depth of the plate.");
                var near=read.GetData<float>();
                var steps=new ushort[near.Length];
                float most=0;
                for(int i=0;i<steps.Length;i++) { steps[i]=(ushort)Mathf.RoundToInt(Mathf.Clamp01(near[i])*65535); most=Mathf.Max(most,near[i]); }
                Debug.Log(FormattableString.Invariant($"LOOK plate nearest {TitlePlate.Nearest/most:F2} m, ship {TitlePlate.Nearest/near[(int)(.469f*sheet.rt.height)*sheet.rt.width+(int)(.665f*sheet.rt.width)]:F1} m"));
                return steps;
            }

            public void Dispose()
            {
                RenderPipelineManager.beginCameraRendering-=Begin;
                sheet.Release();
                UnityEngine.Object.Destroy(material);
            }
        }

        // An empty sky lies still for minutes. Its faint streaks go, and noise finer
        // than a step of the file keeps the long slopes free of edges.
        static void Even(Texture2D image,ushort[] depth)
        {
            int w=image.width, h=image.height;
            var pixels=image.GetPixels32();
            var weight=new float[w*h];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) weight[y*w+x]=depth[y/2*(w/2)+x/2]==0 ? 1 : 0;
            var sky=new Vector4[w*h];
            for(int i=0;i<sky.Length;i++) sky[i]=new Vector4(pixels[i].r,pixels[i].g,pixels[i].b,1)*weight[i];
            var line=new Vector4[Mathf.Max(w,h)+1];
            void Blur(int count,int length,int next,int step,int reach)
            {
                for(int n=0;n<count;n++)
                {
                    int from=n*next;
                    for(int i=0;i<length;i++) line[i+1]=line[i]+sky[from+i*step];
                    for(int i=0;i<length;i++)
                    {
                        int a=Mathf.Max(0,i-reach), b=Mathf.Min(length,i+reach+1);
                        sky[from+i*step]=weight[from+i*step]>0 ? (line[b]-line[a])/(b-a) : default;
                    }
                }
            }
            for(int pass=0;pass<3;pass++) { Blur(h,w,w,1,110); Blur(w,h,1,w,34); }
            var random=new System.Random(1);
            for(int i=0;i<sky.Length;i++)
            {
                if(weight[i]==0 || sky[i].w<1e-4f) continue;
                var c=sky[i]/sky[i].w;
                float grain=(float)random.NextDouble();
                pixels[i]=new Color32((byte)Mathf.Clamp(c.x+grain,0,255),(byte)Mathf.Clamp(c.y+grain,0,255),(byte)Mathf.Clamp(c.z+grain,0,255),255);
            }
            image.SetPixels32(pixels);
            image.Apply();
        }

        // Her feet stand in the sand. The game keeps their marks in full only for an eye
        // that is close, so the rims they pushed up are drawn here from the same record.
        static void Sink(Texture2D image,ushort[] depth)
        {
            int w=image.width, h=image.height, drawn=0;
            var pixels=image.GetPixels32();
            var marks=game.GetComponent<Footprints>().Heavy;
            var turn=Quaternion.Inverse(game.Rotation);
            var lens=game.eyes;
            var from=lens.transform.position;
            var up=turn*Vector3.up;
            var sun=game.Rotation*-RenderSettings.sun.transform.forward;
            float tan=Mathf.Tan(lens.fieldOfView*.5f*Mathf.Deg2Rad), aspect=(float)w/h;
            for(int m=0;m<=marks.Newest;m++)
            {
                if(!marks.Holds(m)) continue;
                var mark=marks.At(m);
                var middle=turn*new Vector3((float)(mark.east-game.Latitude*OceanWorld.Radius),mark.level-game.Local.Position.y,(float)(mark.north-game.SurfaceAngle*OceanWorld.Radius));
                var place=lens.WorldToViewportPoint(middle);
                float reach=mark.half.magnitude+1.2f, wide=reach/(2*tan*aspect*place.z)*w;
                Debug.Log(FormattableString.Invariant($"LOOK mark {m} at {middle:F2} half {mark.half:F2} corner {mark.corner:F2} yaw {mark.yaw*Mathf.Rad2Deg:F0} deep {mark.Deepest:F3} in the picture at {place:F3}"));
                float s=Mathf.Sin(mark.yaw), c=Mathf.Cos(mark.yaw);
                float Outside(float x,float z)
                {
                    float a=Mathf.Abs(c*x-s*z), b=Mathf.Abs(s*x+c*z), round=Mathf.Max(.12f,1.7f*mark.corner);
                    round=Mathf.Min(round,Mathf.Min(mark.half.x,mark.half.y));
                    var q=new Vector2(a-mark.half.x+round,b-mark.half.y+round);
                    return new Vector2(Mathf.Max(0,q.x),Mathf.Max(0,q.y)).magnitude+Mathf.Min(0,Mathf.Max(q.x,q.y))-round;
                }
                float Rim(float x,float z)
                {
                    float d=Outside(x,z), a=Mathf.Atan2(z,x), rough=.75f+.25f*Mathf.Sin(5*a+m)+.2f*Mathf.Sin(11*a+3*m);
                    return .06f*rough*Mathf.Exp(-Mathf.Pow((d-.20f)/.18f,2));
                }
                for(int y=Mathf.Max(0,(int)(place.y*h-wide));y<Mathf.Min(h,place.y*h+wide);y++)
                for(int x=Mathf.Max(0,(int)(place.x*w-wide));x<Mathf.Min(w,place.x*w+wide);x++)
                {
                    var ray=lens.transform.rotation*new Vector3((2*(x+.5f)/w-1)*tan*aspect,(2*(y+.5f)/h-1)*tan,1);
                    float t=Vector3.Dot(middle-from,up)/Vector3.Dot(ray,up), here=TitlePlate.Nearest*65535f/Mathf.Max(1,(int)depth[y/2*(w/2)+x/2]);
                    // Only where the sand itself is what the eye meets.
                    if(!(t>0) || Mathf.Abs(here-t)>.9f) continue;
                    var at=game.Rotation*(from+ray*t-middle);
                    float d=Outside(at.x,at.z);
                    if(d<-.02f || d>1) continue;
                    const float e=.03f;
                    float fall=(Rim(at.x+e,at.z)-Rim(at.x-e,at.z))/(2*e)*sun.x+(Rim(at.x,at.z+e)-Rim(at.x,at.z-e))/(2*e)*sun.z;
                    float light=Mathf.Clamp(1-fall/Mathf.Max(.12f,sun.y),.5f,1.5f);
                    // The plate keeps the sky off the sand right beside it.
                    light*=1-.5f*Mathf.Exp(-Mathf.Max(0,d)/.09f);
                    int i=y*w+x;
                    byte Lit(byte v) => (byte)Mathf.Clamp(Mathf.LinearToGammaSpace(Mathf.GammaToLinearSpace(v/255f)*light)*255+.5f,0,255);
                    pixels[i]=new Color32(Lit(pixels[i].r),Lit(pixels[i].g),Lit(pixels[i].b),255);
                    drawn++;
                }
            }
            Debug.Log($"LOOK marks {drawn} pixels");
            image.SetPixels32(pixels);
            image.Apply();
        }

        // The picture and its depth, at a half and a quarter of the size it is drawn at.
        static IEnumerator Plate()
        {
            int wide=game.eyes.pixelWidth, high=game.eyes.pixelHeight;
            if(wide!=7168 || high!=3872) throw new InvalidOperationException($"The plate is drawn at 7168x3872 and not at {wide}x{high}. Run Tools/Title/bake.sh.");
            using var depth=new PlateDepth(wide/4,high/4);
            yield return Frames(60);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Frames(30);
            // Plants and small parts thin out with their distance from the eye. For these
            // last frames it stands nearer to the ship until the camera draws.
            var lens=game.eyes.transform;
            var at=lens.position;
            void Return(ScriptableRenderContext context,List<Camera> cameras)
            {
                lens.position=at;
                foreach(var (lamp,power) in evening) lamp.intensity=power;
            }
            RenderPipelineManager.beginContextRendering+=Return;
            for(int i=0;i<8;i++) { lens.position=at.normalized*17; yield return Frames(1); }
            RenderPipelineManager.beginContextRendering-=Return;
            var drawn=GameViewTarget();
            var half=new RenderTexture(wide/2,high/2,0,GraphicsFormat.R8G8B8A8_SRGB);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(drawn,half,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(drawn,half);
            var prior=RenderTexture.active;
            RenderTexture.active=half;
            var image=new Texture2D(half.width,half.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,half.width,half.height),0,0);
            image.Apply();
            RenderTexture.active=prior;
            string name=game.Hull.Name;
            var steps=depth.Read();
            Even(image,steps);
            Sink(image,steps);
            File.WriteAllBytes(Path.Combine(Folder,name+".png"),image.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(Folder,name+"Depth.png"),ImageConversion.EncodeArrayToPNG(steps,GraphicsFormat.R16_UNorm,(uint)wide/4,(uint)high/4));
            half.Release();
        }

        static IEnumerator Menu()
        {
            deadline+=3000;
            Helmet(false);
            game.GetComponent<Instruments>().enabled=false;
            if(Only=="menu-plate")
            {
                yield return Moor(8);
                Glow();
                float fov=TitlePlate.Lens(game.Hull);
                var (eye,look,up)=Lens(TitlePlate.Berth,-14,1.8f,fov,TitlePlate.Aspect,TitlePlate.Aim(game.Hull));
                Hide(eye);
                yield return Frames(160);
                game.enabled=false;
                // Clear skies stop new snow. Hide what fell before dawn once the weather clock has stopped.
                Debug.Log($"LOOK menu snow {game.weather.Snow.Lying:F3} m before clearing the berth");
                SnowField.Hide();
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(look,up));
                game.eyes.fieldOfView=fov;
                yield return Plate();
                yield break;
            }
            const double east=-44000, north=40000;
            foreach(var (tag,right,high) in new[]{("back",55f,9f),("side",88f,8f),("front",118f,10f)})
            {
                if(!Only.Contains(tag) && Only!="menu-scout") continue;
                game.enabled=true;
                Morning(1,east,north,high);
                int k=0;
                foreach(var berth in Berths(east,north,5000,right,high,900,4))
                {
                    foreach(float bow in k==0 ? new[]{-42f,42} : new[]{-42f})
                    {
                        game.enabled=true;
                        game.Local.Park(berth.Site);
                        // The bow points past the eye, to its left or right.
                        float heading=berth.View+8.5f+180-bow;
                        game.StopTurn(berth.Site.Pose*Quaternion.Euler(0,heading,0));
                        yield return Frames(20);
                        if(!game.weather.DebugPanel.Set(game,Sky())) throw new InvalidOperationException("Weather unavailable");
                        var turn=Quaternion.Inverse(game.Rotation);
                        float deck=game.Local.Position.y;
                        var eye=turn*new Vector3(berth.Eye.x,berth.Eye.y-deck,berth.Eye.z);
                        var motor=game.GetComponent<CharacterController>();
                        motor.enabled=false;
                        game.transform.position=turn*new Vector3(berth.Eye.x*1.08f,berth.Eye.y-deck-2,berth.Eye.z*1.08f);
                        yield return Frames(110);
                        var way=Along(berth.View);
                        var look=turn*new Vector3(way.x,-.035f,way.y);
                        Debug.Log(FormattableString.Invariant($"LOOK menu-{tag}-{k}{(bow<0?"l":"r")} {berth.Site.East:F0},{berth.Site.North:F0} score {berth.Score:F2} away {berth.Aside:F0} view {berth.View:F1} eye {berth.Eye}"));
                        yield return Still($"menu-{tag}-{k}{(bow<0?"l":"r")}",eye,eye+look,turn*Vector3.up,30);
                        motor.enabled=true;
                    }
                    k++;
                }
            }
        }
    }
}
