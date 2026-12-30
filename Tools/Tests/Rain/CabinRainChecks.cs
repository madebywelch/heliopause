using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Counts the rain a pilot could see inside a closed ship. Every part of the
    // ship and every pressure pane is drawn first, into depth alone, in all six
    // directions from an eye in each room. Whatever rain still shows in front
    // of that is in the room. Compiled beside the game by Look/render.sh.
    // cabin-rain runs all weathers, cabin-rain-gust+squall only those.
    [DefaultExecutionOrder(31000)] // After RainContact has placed the drops of this frame.
    public sealed class CabinRainChecks : MonoBehaviour
    {
        const int Face=512, Room=480, Warm=40;
        const float Faint=.004f; // Below this no display shows it against the dark ceiling.
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        static readonly Quaternion[] Sides=
        {
            Quaternion.identity, Quaternion.Euler(0,90,0), Quaternion.Euler(0,180,0), Quaternion.Euler(0,-90,0),
            Quaternion.Euler(-90,0,0), Quaternion.Euler(90,0,0)
        };
        static readonly (string name,Vector3 eye)[] Cutter=
        {
            ("galley",new(-.5857f,1.65f,2.5435f)), ("galley aft",new(.5f,1.65f,.6f)), ("lounge",new(0,1.62f,5)),
            ("bridge",new(0,1.6f,7.4f)), ("lock",new(.5f,1.62f,-2.6f)), ("engineering",new(0,1.6f,-6.2f))
        };
        static readonly (string name,Vector3 eye)[] Survey=
        {
            ("galley",new(-.16f,1.59f,-.96f)), ("bridge",new(0,1.5f,2.6f)), ("berth",new(.4f,1.59f,.9f)),
            ("lock",new(.5f,1.59f,-3.3f)), ("engineering",new(0,1.5f,-5.3f))
        };
        static readonly (string name,Vector3 eye)[] Hauler=
        {
            ("bridge",new(0,3,13)), ("lock",new(0,1.62f,6.5f)), ("hold",new(.6f,1.62f,-2))
        };
        (string name,Vector3 eye)[] Rooms => !game.Model ? Survey : game.Hull==ShipType.Dray ? Hauler : Cutter;
        static readonly string[] Skies={"owner","gust","turning","squall","afloat","flying","hitch"};

        Expedition game;
        RainContact rain;
        ParticleSystem streaks;
        ParticleSystem[] drops;
        delegate void RainStep(Expedition game,Vector3 wind,Quaternion inverse,float amount,bool roofed,float dt);
        RainStep fall;
        RenderTexture near, far;
        Material solid;
        Camera lens;
        CommandBuffer draw;
        readonly List<Renderer> ship=new();
        readonly List<Mesh> baked=new();
        ParticleSystem.Particle[] view=new ParticleSystem.Particle[40000];
        string sky, room;
        int step, seen, pixels, wet, chinks, streaked, told;
        float brightest;
        readonly Dictionary<string,int> kinds=new();
        bool counting, photograph;
        string caught;

        public static IEnumerator Run(Expedition game,string only,Func<int,IEnumerator> frames,Action<string> save)
        {
            var check=game.weather.gameObject.AddComponent<CabinRainChecks>();
            yield return check.Prepare(game,frames);
            foreach(string sky in Skies)
                if(only=="cabin-rain" || only.Substring(11).Split('+').Contains(sky)) yield return check.Watch(sky,save);
            game.enabled=true;
        }

        IEnumerator Prepare(Expedition expedition,Func<int,IEnumerator> frames)
        {
            game=expedition;
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            string folder=Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE")??"","Tools/Tests/Rain");
            if(game.Model && game.Hull==ShipType.Dray && File.Exists(Path.Combine(folder,"Journey.sav")))
            {
                game.RestoreJourney(new JourneyStore(folder).Latest);
                Debug.Log($"LOOK cabin-rain loaded the save, {OceanWorld.Name(OceanWorld.World)} {game.Latitude:F6} {game.SurfaceAngle:F6}");
            }
            yield return frames(200);
            game.enabled=false;
            Clock();
            rain=game.weather.Contact;
            fall=(RainStep)typeof(Weather).GetMethod("Rain",Hidden).CreateDelegate(typeof(RainStep),game.weather);
            fall(game,Vector3.right,Quaternion.identity,1,roofed:false,dt:.016f);
            rain=game.weather.Contact;
            streaks=rain.GetComponent<ParticleSystem>();
            drops=GameObject.Find("Rain catchment").GetComponentsInChildren<ParticleSystem>(true);
            foreach(var _ in drops) baked.Add(new Mesh());
            solid=new Material(Shader.Find("Hidden/Internal-Colored"));
            solid.SetInt("_Cull",0);
            solid.SetInt("_ZWrite",1);
            solid.SetInt("_SrcBlend",0);
            solid.SetInt("_DstBlend",1);
            near=new RenderTexture(4*Face,2*Face,32,RenderTextureFormat.RFloat){useMipMap=true,autoGenerateMips=false};
            far=new RenderTexture(4*Face,2*Face,32,RenderTextureFormat.RFloat){useMipMap=true,autoGenerateMips=false};
            lens=new GameObject("Rain lens").AddComponent<Camera>();
            lens.enabled=false;
            lens.fieldOfView=90;
            lens.nearClipPlane=.03f;
            lens.targetTexture=new RenderTexture(Face,Face,0);
            draw=new CommandBuffer{name="Cabin rain"};
            foreach(var part in FindObjectsByType<MeshRenderer>())
            {
                if(!part.enabled || part.name=="Ocean island" || part.bounds.size.x>60 || part.GetComponent<TextMesh>()) continue;
                if(part.sharedMaterial && part.sharedMaterial.renderQueue>=2900 && !part.sharedMaterial.name.StartsWith("K / silica laminate") && !Hatch(part)
                    && part.name!="WindowFront" && part.name!="WindowSide") continue;
                if(part.bounds.SqrDistance(Vector3.up)<20*20) ship.Add(part);
            }
            if(game.Model) foreach(var (name,eye) in Rooms) Section(name,eye);
        }

        // Its portholes are ordinary glass, but rain behind them is outdoors.
        bool Hatch(Renderer part) => game.Model && game.Model.Parts.Any(p=>p.Renderer==part && p.Path.StartsWith("Kestrel/Boarding",StringComparison.Ordinal));

        // The skin and the lining over a room, from the deck up.
        void Section(string name,Vector3 eye)
        {
            var found=new List<(float y,string part)>();
            foreach(var part in game.Model.Parts)
            {
                var pose=part.Transform.localToWorldMatrix;
                if(!part.Renderer.gameObject.activeInHierarchy || !part.Renderer.bounds.IntersectRay(new Ray(eye,Vector3.up))) continue;
                var v=part.Mesh.vertices;
                var t=part.Mesh.triangles;
                for(int i=0;i<t.Length;i+=3)
                {
                    Vector3 a=pose.MultiplyPoint3x4(v[t[i]])-eye,b=pose.MultiplyPoint3x4(v[t[i+1]])-eye,c=pose.MultiplyPoint3x4(v[t[i+2]])-eye;
                    float u=b.x*c.z-b.z*c.x,w=c.x*a.z-c.z*a.x,q=a.x*b.z-a.z*b.x,sum=u+w+q;
                    if(sum==0 || u*sum<0 || w*sum<0 || q*sum<0) continue;
                    float y=(a.y*u+b.y*w+c.y*q)/sum;
                    if(y>0) found.Add((eye.y+y,$"{part.Name}{(WeatherShell.Pressure(part)?" *":"")}"));
                }
            }
            Debug.Log($"LOOK cabin-rain over {name}: "+string.Join(", ",found.OrderBy(f=>f.y).Select(f=>$"{f.y:F3} {f.part}")));
        }

        // Shot 0018 of the owner, build 0042, in the rain on Lumen beside the galley.
        const int Lumen=2;
        const float Hour=58353.82421875f;
        void Clock()
        {
            BinarySystem.Reset(721.8223272906616);
            game.weather.Airflow.Seek(Hour,game.Altitude,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            game.weather.Simulate(game,1e-4f);
        }

        IEnumerator Watch(string weather,Action<string> save)
        {
            sky=weather;
            photograph=sky=="owner";
            game.eyes.enabled=photograph;
            var random=new System.Random(41);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            int total=0, hits=0;
            if(sky=="owner") Clock();
            foreach(var (name,eye) in Rooms)
            {
                room=name;
                Depth(eye);
                seen=wet=chinks=streaked=0;
                brightest=0;
                kinds.Clear();
                for(step=-Warm;step<Room;step++)
                {
                    float dt=sky=="hitch" ? Mathf.Lerp(.008f,.1f,(float)(random.NextDouble()*random.NextDouble())) : 1f/60;
                    Time.captureDeltaTime=dt;
                    game.eyes.transform.SetPositionAndRotation(eye,new Quaternion(.0329f,.9479f,.1043f,-.2992f));
                    game.eyes.fieldOfView=64;
                    // His shower lasts a minute. The other airs go on from room to room.
                    Blow((step+Warm)/60f+(sky=="owner" ? 0 : total*.13f),dt);
                    counting=step>=0;
                    yield return null;
                    if(caught==null) continue;
                    save(caught);
                    caught=null;
                }
                counting=false;
                if(sky=="owner" && total==0) save("cabin-rain-owner");
                total+=Room;
                hits+=wet;
                Debug.Log(FormattableString.Invariant($"LOOK cabin-rain {sky} {name}: rain in {wet} of {Room} frames, {seen} pixels, {brightest:F3} at best, streaks in {streaked}, outdoors through a chink in {chinks}. ")+
                    string.Join(", ",kinds.Select(k=>$"{k.Value} {k.Key}")));
            }
            Debug.Log(FormattableString.Invariant($"LOOK cabin-rain {sky}: rain inside in {hits} of {total} frames, {clock.Elapsed.TotalSeconds:F0} s"));
        }

        // Air past the ship, in the frame of the ground, and how the ship lies in it.
        void Blow(float t,float dt)
        {
            var level=game.Rotation;
            Vector3 Wind(float speed,float bearing) => Quaternion.Euler(0,bearing,0)*Vector3.forward*speed;
            var here=game.weather.Airflow.FrontOn(Lumen,.8541418950070151,1.8607158952353815,Hour+t-game.weather.Airflow.Seconds);
            var (wind,pose,amount)=sky switch
            {
                "owner" => (here.Wind,new Quaternion(-.00912f,-.34796f,.03013f,.93698f),here.Rain),
                "gust" or "hitch" => (Wind(15+11*Mathf.Sin(1.9f*t)+4*Mathf.Sin(7.3f*t),40+35*Mathf.Sin(.41f*t)),level,.6f),
                "turning" => (Wind(18,24*t),level,.6f),
                "squall" => (Wind(33,17*t)+Vector3.down*(6+6*Mathf.Sin(t)),level,1f),
                "afloat" => (Wind(15,11*t),Quaternion.Euler(12*Mathf.Sin(.9f*t),0,25*Mathf.Sin(1.25f*t)),.8f),
                _ => (Quaternion.Euler(0,20*t,0)*new Vector3(0,-18*Mathf.Sin(.5f*t),-55-50*Mathf.Sin(.31f*t)),
                    Quaternion.Euler(0,20*t,0)*Quaternion.Euler(25*Mathf.Sin(.5f*t),0,65*Mathf.Sin(.37f*t)),.8f)
            };
            if(step==0) Debug.Log(FormattableString.Invariant($"LOOK cabin-rain {sky} {room}: wind {wind:F1} rain {amount:F2}"));
            fall(game,wind,Quaternion.Inverse(pose),amount,roofed:false,dt:dt);
        }

        void Side(int i,Vector3 eye)
        {
            var turn=Sides[i];
            lens.transform.SetPositionAndRotation(eye,turn);
            draw.SetViewport(new Rect(i%4*Face,i/4*Face,Face,Face));
            draw.SetViewProjectionMatrices(lens.worldToCameraMatrix,lens.projectionMatrix);
            draw.SetGlobalVector("_WorldSpaceCameraPos",eye);
        }

        void Depth(Vector3 eye)
        {
            foreach(var target in new[]{near,far})
            {
                draw.Clear();
                draw.SetRenderTarget(target);
                draw.ClearRenderTarget(true,true,Color.clear);
                for(int i=0;i<Sides.Length;i++)
                {
                    Side(i,eye);
                    foreach(var part in ship)
                        if(part && part.gameObject.activeInHierarchy)
                            for(int s=0;s<part.sharedMaterials.Length;s++) draw.DrawRenderer(part,solid,s,0);
                }
                Graphics.ExecuteCommandBuffer(draw);
            }
        }

        const ParticleSystemBakeMeshOptions World=ParticleSystemBakeMeshOptions.BakePosition|ParticleSystemBakeMeshOptions.BakeRotationAndScale;

        float[] Look(RenderTexture target,Action<int> face,bool bare=false)
        {
            draw.Clear();
            draw.SetRenderTarget(target);
            draw.ClearRenderTarget(bare,true,Color.clear);
            Graphics.ExecuteCommandBuffer(draw);
            for(int i=0;i<Sides.Length;i++)
            {
                draw.Clear();
                draw.SetRenderTarget(target);
                Side(i,game.eyes.transform.position);
                face(i);
                Graphics.ExecuteCommandBuffer(draw);
            }
            target.GenerateMips();
            // One texel a side is left, the mean of it.
            var read=AsyncGPUReadback.Request(target,9);
            read.WaitForCompletion();
            return read.GetData<float>().ToArray();
        }

        void LateUpdate()
        {
            if(!counting) return;
            void Runoff(int i)
            {
                for(int k=0;k<drops.Length;k++)
                {
                    if(drops[k].particleCount==0) continue;
                    var renderer=drops[k].GetComponent<ParticleSystemRenderer>();
                    renderer.BakeMesh(baked[k],lens,World);
                    draw.DrawMesh(baked[k],Matrix4x4.identity,renderer.sharedMaterial,0,0);
                }
            }
            if(Look(near,Runoff).Any(m=>m>0)) Tell(near);
            // Bake the fall for one side a frame. There are twenty thousand of them.
            var skyward=new Mesh();
            void Fall(int i)
            {
                if(i!=step%6 && step<Room-1) return;
                var renderer=streaks.GetComponent<ParticleSystemRenderer>();
                renderer.BakeMesh(skyward,lens,World);
                draw.DrawMesh(skyward,Matrix4x4.identity,renderer.sharedMaterial,0,0);
            }
            if(Look(far,Fall).Any(m=>m>0)) Tell(far);
            if(step==Room-1)
            {
                // Without the ship in the way the same eye must see plenty of both.
                float drips=Look(near,Runoff,true).Sum(), falling=Look(far,Fall,true).Sum();
                Debug.Log(FormattableString.Invariant($"LOOK cabin-rain {sky} {room}: around the bare eye {drips*1e4f:F2} of runoff and {falling*1e4f:F2} of streaks"));
                if(drips<=0 || falling<=0) Debug.LogError("LOOK cabin-rain cannot see the rain it counts");
            }
            Destroy(skyward);
        }

        void Tell(RenderTexture target)
        {
            var read=AsyncGPUReadback.Request(target,0);
            read.WaitForCompletion();
            var lit=read.GetData<float>();
            int count=0, best=0;
            for(int i=0;i<lit.Length;i++)
            {
                if(lit[i]>Faint) count++;
                if(lit[i]>lit[best]) best=i;
            }
            if(count==0) return;
            pixels=count;
            seen+=count;
            brightest=Mathf.Max(brightest,lit[best]);
            int x=best%(4*Face), y=best/(4*Face), side=y/Face*4+x/Face;
            var eye=game.eyes.transform.position;
            float u=(x%Face+.5f)/Face*2-1, v=(y%Face+.5f)/Face*2-1;
            var ray=Sides[side]*new Vector3(u,v,1).normalized;
            if(target==far) { streaked++; Note(ray,"streak",default); return; }
            var (kind,drop)=Nearest(eye,ray);
            // With the outer skin between them the eye looks out through a chink
            // between two parts of the ship, and the drop is where it belongs.
            bool outdoors=Crossed(eye,drop.position);
            if(outdoors) { chinks++; kind+=" outside"; }
            else wet++;
            Note(ray,kind,drop);
            if(outdoors) return;
            if(!photograph || Vector3.Dot(ray,game.eyes.transform.forward)<.75f && step<Room/2) return;
            game.eyes.transform.rotation=Quaternion.LookRotation(ray);
            caught="cabin-rain-caught-"+told;
            if(told>=6) photograph=false;
        }

        bool Crossed(Vector3 eye,Vector3 drop)
        {
            bool backs=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            var found=Physics.RaycastAll(eye,drop-eye,(drop-eye).magnitude,1<<2,QueryTriggerInteraction.Ignore);
            Physics.queriesHitBackfaces=backs;
            return Array.Exists(found,h=>!h.collider.name.EndsWith("liner",StringComparison.Ordinal));
        }

        (string,ParticleSystem.Particle) Nearest(Vector3 eye,Vector3 ray)
        {
            string kind="?";
            ParticleSystem.Particle drop=default;
            float best=float.MaxValue;
            foreach(var system in drops)
            {
                int n=system.GetParticles(view);
                float stretch=system.GetComponent<ParticleSystemRenderer>().velocityScale;
                for(int i=0;i<n;i++)
                    for(float s=0;s<=1;s+=.25f)
                    {
                        var p=view[i].position-view[i].velocity*(s*stretch)-eye;
                        float miss=Vector3.Cross(p,ray).sqrMagnitude/Mathf.Max(.0001f,p.sqrMagnitude);
                        // Of those within a few pixels the closest one is in the room.
                        if(miss<3e-5f) miss=1e-9f*p.sqrMagnitude;
                        if(Vector3.Dot(p,ray)<0 || miss>=best) continue;
                        best=miss;
                        drop=view[i];
                        kind=system.name;
                    }
            }
            if(kind!="Spray and runoff") return (kind,drop);
            kind="film";
            var sprays=(Array)typeof(RainContact).GetField("sprays",Hidden).GetValue(rain);
            int count=(int)typeof(RainContact).GetField("sprayCount",Hidden).GetValue(rain);
            for(int i=0;i<count;i++)
            {
                var d=sprays.GetValue(i);
                if(((Vector3)d.GetType().GetField("point").GetValue(d)-drop.position).sqrMagnitude<1e-4f)
                    kind=(bool)d.GetType().GetField("drip").GetValue(d) ? "drip" : "splash";
            }
            return (kind,drop);
        }

        void Note(Vector3 ray,string kind,ParticleSystem.Particle drop)
        {
            kinds[kind]=kinds.GetValueOrDefault(kind)+1;
            if(told++<14 || kinds[kind]<=4) Debug.Log(FormattableString.Invariant(
                $"LOOK cabin-rain {sky} {room} step {step}: {kind} towards {ray:F2} at {drop.position:F3} going {drop.velocity:F2}, {drop.remainingLifetime:F2} s left, {pixels} pixels"));
        }
    }
}
