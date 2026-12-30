#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        internal static LandingSite BesideBore(int world,double x,double z) =>
            new(world,x,z,OceanWorld.IntactHeight(x,z)-LandingGear.Feet[0].y,Vector3.up);
    }

    // Digs a tunnel with the strokes of the hand tool and walks, runs and jumps
    // through it with real keys. Writes every frame and a strip of pictures.
    // Copied beside the runtime by run.py. This is a driver to look at, no suite.
    public sealed class MineWalk : MonoBehaviour
    {
        const BindingFlags Any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        const string Running="Heliopause.MineWalk";
        static float Frame=1f/60;
        static string Output => Environment.GetEnvironmentVariable("MINE_OUTPUT");
        static string Wanted => Environment.GetEnvironmentVariable("MINE_PARTS") ?? "";
        static bool Wants(string part) => Wanted=="" || Wanted.Split(',').Contains(part);

        Expedition game;
        Keyboard keys;
        Mouse mouse;
        EditorWindow view;
        readonly HashSet<Key> held=new();
        Vector2 look;
        Camera side;
        RenderTexture film;
        readonly StringBuilder log=new();
        string part="";
        float clock;
        double East => game.Latitude*OceanWorld.Radius;
        double North => game.SurfaceAngle*OceanWorld.Radius;
        Vector3 Ship(double x,float y,double z) => Quaternion.Inverse(game.Rotation)*new Vector3((float)(x-East),y-game.Local.Position.y,(float)(z-North));
        // East, height and north from the start of the tunnel.
        Vector3 Land(Vector3 p) { p=game.Rotation*p; return new((float)(East+p.x-ox),game.Local.Position.y+p.y-level,(float)(North+p.z-oz)); }
        static float Surface(double x,double z) => OceanWorld.TryFloor(x,z,out float y)?y:OceanWorld.Height(x,z);
        double ox, oz;
        float level;
        Vector3 At(Vector3 land) => Ship(ox+land.x,level+land.y,oz+land.z);

        public static void Begin()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            SessionState.SetBool(Running,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register() => EditorApplication.playModeStateChanged+=state=>
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
            SessionState.EraseBool(Running);
            var check=new GameObject("Mine walk").AddComponent<MineWalk>();
            DontDestroyOnLoad(check);
            check.StartCoroutine(check.Guard(check.Run()));
        };

        IEnumerator Guard(IEnumerator body)
        {
            var stack=new Stack<IEnumerator>();
            stack.Push(body);
            while(stack.Count>0)
            {
                object next;
                try
                {
                    if(!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    next=stack.Peek().Current;
                }
                catch(Exception error) { Debug.Log("MINE STOPPED "+part+" "+error); break; }
                if(next is IEnumerator inner) stack.Push(inner); else yield return next;
            }
            File.WriteAllText(Path.Combine(Output,"frames.csv"),log.ToString());
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }

        void Say(FormattableString s) => Debug.Log("MINE "+FormattableString.Invariant(s));

        object Step()
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(held.ToArray()));
            InputSystem.QueueStateEvent(mouse,new MouseState { delta=look/game.Settings.look });
            InputSystem.Update();
            look=Vector2.zero;
            view.Repaint();
            Write();
            clock+=Frame;
            return null;
        }
        IEnumerator Frames(int n) { for(int i=0;i<n;i++) yield return Step(); }

        void Write()
        {
            var feet=game.Feet;
            var p=Land(game.transform.position);
            var e=Land(game.eyes.transform.position);
            var up=game.transform.up;
            var normal=Physics.Raycast(game.transform.position+up*.4f,-up,out var hit,1.2f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? game.Rotation*hit.normal : Vector3.zero;
            log.Append(FormattableString.Invariant($"{part},{clock:F4},{p.x:F4},{p.y:F4},{p.z:F4},{e.x:F4},{e.y:F4},{e.z:F4},{(feet.Grounded?1:0)},{feet.VerticalSpeed:F3},{feet.Pace:F3},{(feet.Crouched?1:0)},{normal.y:F3},{(hit.collider?hit.distance-.4f:9):F3},{(feet.GravityWalk?1:0)},{feet.Jumps},{feet.Momentum.magnitude:F3},{(feet.Climbing?1:0)},{DugGround.Swaps}\n"));
        }

        Vector2 Turn(Vector3 direction)
        {
            var flat=Quaternion.Inverse(game.Feet.Facing(0));
            var now=Quaternion.LookRotation(flat*game.eyes.transform.forward).eulerAngles;
            var wanted=Quaternion.LookRotation(flat*direction).eulerAngles;
            return new(Mathf.DeltaAngle(now.y,wanted.y),Mathf.DeltaAngle(wanted.x,now.x));
        }

        void Put(Vector3 land,Vector3 toward)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=At(land);
            motor.enabled=true;
            Physics.SyncTransforms();
            var d=game.transform.InverseTransformDirection(At(toward)-At(land));
            var way=Quaternion.Inverse(game.Feet.Facing(0))*(At(toward)-At(land));
            typeof(Expedition).GetField("yaw",Any).SetValue(game,Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg);
            typeof(Expedition).GetField("pitch",Any).SetValue(game,0f);
            held.Clear();
        }

        int shots;
        void Shoot(string name,bool outside=false,Vector3 from=default,Vector3 to=default)
        {
            var eyes=game.eyes;
            if(!side)
            {
                side=new GameObject("Film").AddComponent<Camera>();
                side.enabled=false;
                film=new RenderTexture(960,540,24,RenderTextureFormat.ARGB32);
            }
            side.CopyFrom(eyes);
            side.targetTexture=film;
            side.nearClipPlane=.03f;
            if(outside) { side.transform.position=from; side.transform.rotation=Quaternion.LookRotation(to-from,game.Feet.Stance*Vector3.up); side.fieldOfView=60; }
            else side.transform.SetPositionAndRotation(eyes.transform.position,eyes.transform.rotation);
            Light lamp=null;
            if(outside)
            {
                var feet=typeof(Footing).GetMethod("ShowHelmet",Any); feet.Invoke(game.Feet,new object[]{true});
                lamp=new GameObject("Film light").AddComponent<Light>();
                lamp.type=LightType.Point; lamp.range=9; lamp.intensity=14; lamp.transform.position=from+Vector3.up*.3f;
            }
            side.Render();
            if(outside) { typeof(Footing).GetMethod("ShowHelmet",Any).Invoke(game.Feet,new object[]{false}); DestroyImmediate(lamp.gameObject); }
            var prior=RenderTexture.active;
            RenderTexture.active=film;
            var pixels=new Texture2D(film.width,film.height,TextureFormat.RGB24,false);
            pixels.ReadPixels(new Rect(0,0,film.width,film.height),0,0);
            File.WriteAllBytes(Path.Combine(Output,$"{part}-{++shots:000}-{name}.jpg"),pixels.EncodeToJPG(88));
            RenderTexture.active=prior;
            Destroy(pixels);
        }
        // From the side of the body, across the way it looks.
        void Side(string name,float away=2.6f)
        {
            var t=game.transform;
            var middle=t.position+t.up*.9f;
            var way=t.right;
            float room=Physics.SphereCast(middle,.15f,way,out var wall,away) ? wall.distance : away;
            float other=Physics.SphereCast(middle,.15f,-way,out wall,away) ? wall.distance : away;
            if(other>room) (way,room)=(-way,other);
            var back=-t.forward*(room<away?1.6f:.5f);
            if(Physics.SphereCast(middle,.12f,(way*room+back).normalized,out wall,(way*room+back).magnitude)) room=0;
            var at=room==0 ? middle+(way*0+back).normalized*0+(wall.point-middle)*.85f : middle+way*room+back;
            Shoot(name,true,at,middle);
        }

        // ------------------------------------------------------------- the mine

        readonly System.Random dice=new(7);
        float Any1(float spread) => ((float)dice.NextDouble()*2-1)*spread;
        void Bite(Vector3 a,Vector3 b,float radius=.8f)
        {
            GroundJudge.Now(OceanWorld.World,new GroundChange(GroundKind.Dig,ox+a.x,level+a.y,oz+a.z,(float3)(b-a),radius));
        }
        // As the tool of 0071 leaves it: bites of a hand that aims at the face,
        // one row for the legs and one for the head.
        IEnumerator Bore(Vector3 a,Vector3 b,float rough=.16f)
        {
            float length=(b-a).magnitude;
            int n=Mathf.CeilToInt(length/.9f);
            Vector3 low=a, high=a;
            for(int i=0;i<=n;i++)
            {
                var p=Vector3.Lerp(a,b,i/(float)n);
                var l=p+new Vector3(Any1(rough),.78f+Any1(rough*.7f),Any1(rough));
                var h=p+new Vector3(Any1(rough),1.32f+Any1(rough*.7f),Any1(rough));
                Bite(l,i==0?l:low);
                Bite(h,i==0?h:high);
                low=l; high=h;
                if(i%3==0) yield return Step();
            }
        }
        IEnumerator Settled()
        {
            for(int i=0;i<1500;i++) { yield return Step(); if(i>140 && DugGround.Laid) yield break; }
            Say($"the ground did not settle");
        }

        // Straight down at 15 degrees, level, a bend, then 30 degrees.
        Vector3[] path;
        Vector3[] pit;
        IEnumerator Dig()
        {
            Vector3 a=new(0,0,0), b=a+new Vector3(0,-14*Mathf.Tan(15*Mathf.Deg2Rad),14), c=b+Vector3.forward*6;
            var turned=Quaternion.Euler(0,60,0)*Vector3.forward;
            Vector3 d=c+turned*6, e=d+turned*7+Vector3.down*7*Mathf.Tan(30*Mathf.Deg2Rad), f=e+turned*4;
            path=new[]{a,b,c,d,e,f};
            for(int i=0;i<5;i++) yield return Bore(path[i],path[i+1]);
            // A room at the end, high enough to jump in.
            for(int i=0;i<6;i++) Bite(f+new Vector3(Any1(.9f),1.0f+.4f*(i%3),Any1(.9f)),f+turned*.8f+Vector3.up*1.1f,1.1f);
            // A pit with steep walls, 1.9 m deep.
            var q=new Vector3(-9,0,2);
            float top=Surface(ox+q.x,oz+q.z)-level;
            pit=new[]{new Vector3(q.x,top-1.9f,q.z),new Vector3(q.x,top,q.z)};
            for(int i=-1;i<=1;i++)
            for(int k=-1;k<=1;k++)
            for(int l=0;l<2;l++) Bite(new Vector3(q.x+i*.75f,top-1.1f+l*.8f,q.z+k*.75f),new Vector3(q.x+i*.75f,top-1.1f+l*.8f,q.z+k*.75f));
            // One low step, 0.9 m, in the open.
            yield return Settled();
        }

        // Follows the line of the tunnel as a pilot does, by looking at a place a little ahead.
        IEnumerator Follow(int from,int to,bool run,float wander=0,int film=0,Action<int> each=null,float limit=40)
        {
            int dir=to>from?1:-1, leg=from;
            float began=clock, stuck=0;
            int frame=0;
            var last=Land(game.transform.position);
            while(clock-began<limit)
            {
                var p=Land(game.transform.position);
                var goal=path[leg+dir];
                var way=goal-path[leg];
                way.y=0;
                float done=Vector3.Dot(p-path[leg],way.normalized);
                if(done>way.magnitude-.5f) { leg+=dir; if(leg==to) break; continue; }
                var ahead=path[leg]+way.normalized*Mathf.Min(way.magnitude,done+1.8f);
                ahead.y=p.y+1.4f;
                var toward=At(ahead)-At(new Vector3(p.x,p.y+1.62f,p.z));
                toward=Quaternion.AngleAxis(wander*Mathf.Sin((clock-began)*1.1f),game.transform.up)*toward;
                look=Vector2.ClampMagnitude(Turn(toward),7);
                held.Add(Key.W);
                if(run) held.Add(Key.LeftShift);
                each?.Invoke(frame);
                yield return Step();
                if(film>0 && frame%film==0) { if(frame/film%2==0) Shoot("eye"); else Side("side"); }
                frame++;
                stuck=(p-last).magnitude<.004f ? stuck+Frame : 0;
                if(stuck>1.5f) { Say($"{part} stuck at {p:F2} leg {leg}"); break; }
                last=p;
            }
            held.Clear();
            Say($"{part} took {clock-began:F1} s and ended at {Land(game.transform.position):F2}, leg {leg} of {to}");
            yield return Frames(20);
        }

        IEnumerator Jump(string name,float hold,float runup=0,int film=0,Vector3? from=null,Vector3? toward=null)
        {
            part=name;
            if(from is Vector3 a) { Put(a,toward.Value); yield return Frames(50); }
            if(runup>0) { held.Add(Key.W); held.Add(Key.LeftShift); yield return Frames(Mathf.CeilToInt(runup/Frame)); }
            var start=Land(game.transform.position);
            float floor=start.y, top=0, t=0, left=-1, land=-1, eye=Land(game.eyes.transform.position).y-start.y, dip=9;
            bool was=false;
            for(int i=0;i<330;i++)
            {
                if(t<hold) held.Add(Key.Space); else held.Remove(Key.Space);
                yield return Step();
                t+=Frame;
                var p=Land(game.transform.position);
                top=Mathf.Max(top,p.y-floor);
                if(left<0) dip=Mathf.Min(dip,Land(game.eyes.transform.position).y-p.y-eye);
                if(left<0 && !game.Feet.Grounded) left=t;
                if(left>0 && land<0 && game.Feet.Grounded) { land=t; was=true; if(runup>0) { held.Remove(Key.W); held.Remove(Key.LeftShift); } }
                if(film>0 && i%film==0 && (land<0 || t<land+.5f)) Side("side",3.2f);
                if(was && t>land+.7f) break;
            }
            held.Clear();
            var end=Land(game.transform.position);
            Say($"{name}: left the ground after {left:F2} s, {top:F2} m high, landed after {land:F2} s, {new Vector2(end.x-start.x,end.z-start.z).magnitude:F1} m on, knees {dip:F3}, jumps {game.Feet.Jumps}");
            yield return Frames(20);
        }

        // Out of the Dray by the crew door, a jump beside her, and in again.
        IEnumerator Go(float x,float z)
        {
            for(int i=0;i<700;i++)
            {
                var course=new Vector3(x-game.transform.position.x,0,z-game.transform.position.z);
                if(course.magnitude<.13f) break;
                look=Turn(course+Vector3.down*course.magnitude*.15f);
                held.Add(Key.W);
                yield return Step();
            }
            held.Clear();
            yield return Frames(4);
            Say($"asked for {x:F1}, {z:F1}, stands at {game.transform.position:F2}, outside {game.Outside}, grounded {game.Feet.Grounded}, gravity walk {game.Feet.GravityWalk}");
        }
        IEnumerator Use(Vector3 at)
        {
            for(int i=0;i<6;i++) { look=Turn(at-game.eyes.transform.position); yield return Step(); }
            Say($"prompt '{game.Prompt}' target '{game.Target}'");
            held.Add(Key.E); yield return Frames(2); held.Clear();
            yield return Frames(200);
        }
        IEnumerator Hop()
        {
            float from=game.transform.position.y, top=0;
            for(int i=0;i<200;i++) { if(i<9) held.Add(Key.Space); else held.Remove(Key.Space); yield return Step(); top=Mathf.Max(top,game.transform.position.y-from); }
            Say($"a hop of {top:F2} m, grounded {game.Feet.Grounded}, outside {game.Outside}");
        }
        void Set(Vector3 at)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=at;
            motor.enabled=true;
            Physics.SyncTransforms();
        }
        // The stair between lock and cell, and the ramp, down and up.
        IEnumerator Flight(string name,Vector3 from,Vector3 to,bool run)
        {
            part=name;
            Set(from);
            var ahead=Quaternion.Inverse(game.Feet.Facing(0))*(to-from);
            typeof(Expedition).GetField("yaw",Any).SetValue(game,Mathf.Atan2(ahead.x,ahead.z)*Mathf.Rad2Deg);
            typeof(Expedition).GetField("pitch",Any).SetValue(game,20f);
            if(ajar) for(int i=0;i<200;i++) { typeof(Expedition).GetField("open",Any).SetValue(game,true); yield return Step(); }
            yield return Frames(30);
            float least=99, top=0, went=0, air=0, held_=0;
            float full=new Vector2(to.x-from.x,to.z-from.z).magnitude;
            string where="";
            int slow=0;
            for(int i=0;i<900 && went<full-.15f;i++)
            {
                held.Add(Key.W);
                if(run) held.Add(Key.LeftShift);
                if(ajar) typeof(Expedition).GetField("open",Any).SetValue(game,true);
                yield return Step();
                var p=game.transform.position;
                went=Vector3.Dot(p-from,Vector3.ProjectOnPlane(to-from,Vector3.up).normalized);
                float pace=game.Feet.Pace;
                top=Mathf.Max(top,pace);
                if(went>.6f && went<full-.3f)
                {
                    if(pace<least) { least=pace; where=FormattableString.Invariant($"{p:F2}"); }
                    if(pace<.7f*top) slow++;
                    if(!game.Feet.Grounded) air++;
                }
                held_+=Frame;
            }
            held.Clear();
            Say($"{name}: {held_:F2} s for {went:F1} of {full:F1} m, top {top:F2}, least {least:F2} m/s at {where}, {slow} slow frames, {air} in the air, ended {game.transform.position:F2}");
            yield return Frames(20);
        }
        // Somebody holds the door.
        bool ajar;
        IEnumerator Stairs()
        {
            if(Kestrel.Active && Fleet.Active.Plan==null)
            {
                part="doors";
                Set(new Vector3(1.6f,.05f,KestrelWalk.Entrance));
                yield return Frames(20);
                yield return Use(new Vector3(3.2f,1.2f,KestrelWalk.Entrance));
                Say($"hatch {game.HatchAperture:F2} at {game.transform.position:F2}");
                ajar=true;
                foreach(float side in new[]{-.2f,0,.2f})
                foreach(bool run in new[]{false,true})
                {
                    Vector3 inside=new(1.4f,.02f,KestrelWalk.Entrance+side), outside=new(10,0,KestrelWalk.Entrance+side);
                    outside.y=game.Rotation==Quaternion.identity?0:0;
                    if(Physics.Raycast(outside+Vector3.up*2,Vector3.down,out var ground,9)) outside.y=ground.point.y+.02f;
                    yield return Flight($"kestrel-down{side:F1}{(run?"run":"walk")}",inside,outside,run);
                    yield return Flight($"kestrel-up{side:F1}{(run?"run":"walk")}",outside,inside,run);
                }
                yield break;
            }
            part="doors";
            yield return Go(0,6);
            yield return Use(new(.06f,1.3f,7.72f));
            Say($"door {game.Bay.Door.Aperture:F2}");
            for(float z=7.5f;z<9.8f;z+=.1f)
            {
                bool over=Physics.Raycast(new Vector3(.06f,1.75f,z),Vector3.up,out var roof,4), under=Physics.Raycast(new Vector3(.06f,1.75f,z),Vector3.down,out var floor,4);
                Say($"z {z:F1}: floor {(under?floor.point.y:-9):F2} {(under?floor.collider.name:"")}, roof {(over?roof.point.y:9):F2} {(over?roof.collider.name:"")}, room {(over&&under?roof.point.y-floor.point.y:9):F2}");
            }
            foreach(float x in new[]{-.25f,-.1f,.06f,.2f,.32f})
            foreach(bool run in new[]{false,true})
            {
                yield return Flight($"down{x:F2}{(run?"run":"walk")}",new(x,1.42f,10.9f),new(x,.02f,5.8f),run);
                yield return Flight($"up{x:F2}{(run?"run":"walk")}",new(x,.02f,5.8f),new(x,1.42f,10.9f),run);
            }
            yield return Flight("down-skew-run",new(.25f,1.42f,10.6f),new(-.3f,.02f,6.2f),true);
            yield return Flight("up-skew-run",new(-.35f,.02f,6.2f),new(.3f,1.42f,10.6f),true);
            // The crew stair outside.
            Set(new Vector3(-1.3f,.05f,6.5f));
            yield return Frames(20);
            yield return Use(new(-2.48f,1.2f,6.5f));
            Say($"hatch {game.HatchAperture:F2}");
            ajar=true;
            foreach(bool run in new[]{false,true})
            {
                yield return Flight($"crew-down{(run?"run":"walk")}",new(-.8f,.02f,6.5f),new(-6,-1.2f,6.5f),run);
                yield return Flight($"crew-up{(run?"run":"walk")}",new(-6,-1.2f,6.5f),new(-.8f,.02f,6.5f),run);
            }
        }
        IEnumerator Board()
        {
            part="board";
            Say($"ship {Fleet.Active.Name} at {game.transform.position:F2} outside {game.Outside}");
            yield return Go(0,6);
            yield return Go(-1.3f,6.5f);
            yield return Hop();
            yield return Use(new(-2.48f,1.2f,6.5f));
            Say($"hatch {game.HatchAperture:F2}");
            yield return Go(-4.7f,6.5f);
            Side("out");
            yield return Go(-8,8);
            yield return Hop();
            yield return Go(-4.7f,6.5f);
            if(game.HatchAperture<1) yield return Use(new(-2.5f,1.1f,6.5f));
            yield return Go(-1.3f,6.5f);
            yield return Hop();
        }

        void Bore()
        {
            var near=new List<Lode>();
            int world=OceanWorld.World;
            Strata.Near(world,East,North,4000,near);
            foreach(var body in near)
            {
                if(!Smelt.Uses(body.ore)) continue;
                float y=OceanWorld.IntactHeight(body.x,body.z);
                if(y<3 || !body.Holds(new float3(0,y-30-body.y,0),30)) continue;
                var at=new double3(body.x,y,body.z);
                var site=new Perch { World=world, East=body.x, North=body.z, Level=y, Radius=OceanWorld.Radius, Pose=Quaternion.identity };
                var spot=site;
                spot.North+=GroundKit.BoxSpot.z;
                spot.Level+=GroundKit.BoxSpot.y;
                var park=LandingSite.BesideBore(world,body.x-14,body.z);
                game.Local.Park(park);
                const int can=Inventory.BeltSize-2;
                var pack=game.Pack;
                pack.Store.Slots[can]=ItemStack.Of(Inventory.Tool.Canister);
                pack.Store.Slots[can].Charge=1;
                pack.Use(game,can);
                if(pack.Held!=Inventory.Tool.Canister) throw new Exception("canister not equipped");
                Shipment box=null;
                var power=game.Power;
                power.Tick(.25,0,false,0,0);
                void Step()
                {
                    game.Cutter.Tick(null,.1f);
                    game.Cutter.Tick(null,.15f);
                }
                Say($"target {body.ore} at {at} on {world}");
                GroundBore Drill(bool first)
                {
                    game.Cutter.Deploy(site);
                    var tripod=game.Cutter.Tripod;
                    var rig=tripod.Bore;
                    tripod.Cable();
                    if(!tripod.Connected || !rig.AddRod() || rig.AddRod()) throw new Exception("connection or rod");
                    double start=power.Charge;
                    if(first)
                    {
                        game.Cutter.Tick(null,.5f);
                        if(tripod.Status!=GroundBore.State.Dry) throw new Exception("dry: "+tripod.Status);
                        tripod.Pour();
                        Step();
                        if(tripod.Status!=GroundBore.State.Box || pack.Store.Slots[can].Charge!=0) throw new Exception($"missing box or pour: {tripod.Status}, {pack.Held}, {tripod.OilMl} mL");
                        if(!game.Manifest.Box(game.FreightPeer)) throw new Exception("no box");
                        box=game.Manifest.CarriedBy(game.FreightPeer);
                        if(!tripod.Align(ref spot)) throw new Exception("box alignment");
                        game.Manifest.Drop(box,spot);
                        if(tripod.Catch()!=box) throw new Exception("missed chute");
                        for(int i=0;i<Shipment.Most;i++) box.Take(Stuff.Lump(body.ore,.5f));
                        Step();
                        if(tripod.Status!=GroundBore.State.Box || power.Charge!=start || rig.Feed!=0) throw new Exception("full box");
                        box.Hold(new List<ItemStack>());
                        for(int i=0;i<5;i++) Step();
                        if(tripod.Status!=GroundBore.State.Dry || rig.Depth!=1 || tripod.OilMl>=WellState.Step) throw new Exception("oil cutoff");
                        Say($"oil ran dry at {rig.Depth} m, {tripod.OilMl:F3} mL left");
                        power.Tick(.1,0,false,0,0);
                        if(Math.Abs(power.Draw-GroundBore.KW)>.001) throw new Exception("ship meter "+power.Draw);
                        power.Tick(.9,0,false,0,0);
                        power.Tick(.1,0,false,0,0);
                        if(power.Draw!=0) throw new Exception("idle meter "+power.Draw);
                        pack.Store.Slots[can].Charge=ItemStack.OilCapacity;
                    }
                    tripod.Pour();
                    float initial=tripod.OilMl;
                    double charge=power.Charge;
                    if(first && (Math.Abs(initial-99)>.01 || pack.Store.Slots[can].Charge!=ItemStack.OilCapacity-82)) throw new Exception("oil balance "+initial);
                    pack.Stow();
                    bool lifted=false, resumed=false;
                    if(!first) game.Cutter.Tick(null,.5f);
                    for(int step=0;step<4000;step++)
                    {
                        if(rig.Depth==rig.Rods && rig.Depth<40 && !rig.AddRod()) throw new Exception("missing rod");
                        int before=box.Filled;
                        Step();
                        if(first && !resumed && tripod.Status==GroundBore.State.Sorting && box.Filled==0)
                        {
                            var save=new JourneyRecord { Tripod=game.Cutter.SaveTripod() };
                            pack.Capture(save);
                            string json=JsonUtility.ToJson(save);
                            var read=JsonUtility.FromJson<JourneyRecord>(json);
                            var restored=read.Tripod.Bore;
                            if(!read.Tripod.Valid || restored.Discharge!=save.Tripod.Bore.Discharge || restored.Depth!=rig.Depth ||
                                restored.Rods!=rig.Rods || restored.Contact!=rig.Contact || restored.Feed!=rig.Feed ||
                                Math.Abs(site.East-read.Tripod.Site.East)>1e-8 || Math.Abs(site.North-read.Tripod.Site.North)>1e-8)
                                throw new Exception("tripod save mismatch "+JsonUtility.ToJson(read.Tripod));
                            for(int i=0;i<restored.Cuttings.Length;i++)
                            {
                                var a=save.Tripod.Bore.Cuttings[i];
                                var b=restored.Cuttings[i];
                                if(Math.Abs(a.volume-b.volume)>1e-12 || Math.Abs(a.assay-b.assay)>1e-12)
                                    throw new Exception($"cuttings {i}: {a.volume:R}/{a.assay:R} became {b.volume:R}/{b.assay:R}");
                            }
                            game.Cutter.RestoreTripod(default);
                            pack.Restore(read);
                            game.Cutter.RestoreTripod(read.Tripod);
                            tripod=game.Cutter.Tripod;
                            rig=tripod.Bore;
                            if(!tripod.Connected || tripod.Catch()!=box || tripod.OilMl!=save.Tripod.Oil) throw new Exception("reload");
                            Say($"resumed sorting at {rig.Depth} m, {read.Tripod.Bore.Discharge} s, {tripod.OilMl} mL");
                            resumed=true;
                        }
                        if(box.Filled>before) Say($"depth {rig.Depth} m, {box.Filled*Stuff.LumpKg} kg at {initial-tripod.OilMl+1:F2} s");
                        if(first && !lifted && box.Filled>0)
                        {
                            int depth=rig.Depth, contents=box.Filled;
                            float oil=tripod.OilMl, feed=rig.Feed;
                            void Stopped()
                            {
                                double rest=power.Charge;
                                Step();
                                if(tripod.Status!=GroundBore.State.Off || rig.Depth!=depth || rig.Feed!=feed ||
                                    tripod.OilMl!=oil || box.Filled!=contents || power.Charge!=rest) throw new Exception("lost progress or spent while stopped");
                            }
                            double drained=power.Give(power.ServiceBudget);
                            Stopped();
                            if(!tripod.Connected) throw new Exception("unplugged on brownout");
                            power.Take(drained);
                            game.Local.Lift();
                            Stopped();
                            if(!game.Hovering || tripod.Connected) throw new Exception("cable held ship");
                            game.Local.Park(park);
                            Stopped();
                            tripod.Cable();
                            if(!tripod.Connected) throw new Exception("could not reconnect after landing");
                            lifted=true;
                            Say($"reserve and Swift lift stopped at {depth} m with {contents*Stuff.LumpKg} kg and {oil:F3} mL");
                            continue;
                        }
                        if(tripod.Status==GroundBore.State.Bottom && !rig.AddRod())
                        {
                            double used=initial-tripod.OilMl, kw=(charge-power.Charge)*3600/used;
                            if(Math.Abs(kw-GroundBore.KW)>.001 || first && (!lifted || !resumed)) throw new Exception("draw or lift "+kw);
                            Say($"{rig.Depth} m, {box.Filled*Stuff.LumpKg} kg, {kw:F3} kW, {used+(first?1:0):F3} mL used");
                            return rig;
                        }
                        if(tripod.Status is not (GroundBore.State.Feeding or GroundBore.State.Sorting))
                            throw new Exception(tripod.Status+" "+rig.Trouble);
                    }
                    throw new Exception("no bottom");
                }
                var first=Drill(true);
                int lumps=box.Filled;
                if(first.Depth!=40 || lumps==0 || !box.Packed) throw new Exception("no valid ore at depth");
                int records=GroundLog.Order.Count;
                pack.Use(game,can);
                Drill(false);
                Say($"second pass added {GroundLog.Order.Count-records} cuts");
                if(box.Filled!=lumps) throw new Exception("paid twice");
                Say($"PASS bore {lumps*Stuff.LumpKg} kg {box.Mostly}, second hole empty");
                return;
            }
            throw new Exception("no vein at 30 m");
        }

        IEnumerator Run()
        {
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            keys=InputSystem.AddDevice<Keyboard>(); keys.MakeCurrent();
            mouse=InputSystem.AddDevice<Mouse>(); mouse.MakeCurrent();
            QualitySettings.vSyncCount=0;
            if(float.TryParse(Environment.GetEnvironmentVariable("MINE_FPS"),out float fps)) Frame=1/fps;
            Time.captureDeltaTime=Frame;
            ShaderUtil.allowAsyncCompilation=false;
            view=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"),false,null,false);
            view.ShowTab();
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            part="start";
            yield return Frames(90);

            // A dry, fairly flat place away from the ship.
            float best=1e9f;
            for(int r=26;r<=70;r+=6)
            for(int k=0;k<16;k++)
            {
                double x=East+r*Math.Sin(k*Math.PI/8), z=North+r*Math.Cos(k*Math.PI/8);
                float y=Surface(x,z), bad=y<3?100:0;
                for(int i=-2;i<=5;i++) bad=Mathf.Max(bad,Mathf.Abs(Surface(x,z+i*5)-y),Mathf.Abs(Surface(x+i*3,z+18)-y),Mathf.Abs(Surface(x-9,z+i)-y));
                bad+=r*.01f;
                if(bad<best) (best,ox,oz,level)=(bad,x,z,y);
            }
            if(Wanted=="stairs") { yield return Stairs(); yield break; }
            if(Wanted=="board") { yield return Board(); yield break; }
            float gravity=Orbit.GravityAt(game.Altitude);
            Say($"world {OceanWorld.World} {OceanWorld.Name(OceanWorld.World)}, gravity {gravity:F2}, tilt {Vector3.Angle(game.Rotation*Vector3.up,Vector3.up):F2}, mine at {ox-East:F0}, {oz-North:F0} from the ship, {level:F1} m high, uneven by {best:F1}, style {game.Feet.Style}");
            Put(new Vector3(0,.3f,-3),new Vector3(0,.3f,5));
            yield return Frames(120);
            Say($"stands outside {game.Outside} grounded {game.Feet.Grounded} gravity walk {game.Feet.GravityWalk} at {Land(game.transform.position):F2}");
            if(Wanted=="bore")
            {
                const int slot=Inventory.BeltSize-1;
                game.Pack.Store.Slots[slot]=ItemStack.Of(Inventory.Tool.Tripod);
                game.Pack.Use(game,slot);
                yield return Frames(24);
                if(game.Tools.Current!=Inventory.Tool.Tripod) throw new Exception("folded kit missing");
                yield return Use(At(new(0,Surface(ox,oz-1.4)-level,-1.4f)));
                var deployed=game.Cutter.Tripod;
                if(deployed==null || !deployed.Site.Locate(game,out var pose)) throw new Exception("no deployment");
                yield return Use(pose.position+pose.rotation*Vector3.up*GroundKit.HeadHigh);
                if(deployed.Bore.Rods!=1 || deployed.Bore.Depth!=0) throw new Exception("rod or disconnected motor");
                yield return Use(pose.position);
                if(game.Cutter.Tripod!=null || game.Pack.Store.Holds(Inventory.Tool.Tripod)!=1) throw new Exception("fold");
                Say($"PASS tripod carry, set down, rod, fold on {game.Hull}");
                Bore();
                yield break;
            }
            if(Wants("jumps"))
            {
                Vector3 flat=new(3,.3f,-4), far=new(3,.3f,6);
                flat.y=Surface(ox+3,oz-4)-level+.05f;
                yield return Jump("jump-tap",.034f,0,0,flat,far);
                yield return Jump("jump",.15f,0,5,flat,far);
                yield return Jump("jump-hold",.6f,0,0,flat,far);
                yield return Jump("jump-run",.15f,1.5f,6,flat,far);
            }
            if(Wants("others"))
            {
                Vector3 flat=new(3,0,-4), far=new(3,.3f,6);
                flat.y=Surface(ox+3,oz-4)-level+.05f;
                game.Feet.Style=WalkStyle.Old;
                yield return Jump("old-jump",.15f,0,0,flat,far);
                game.Feet.Style=WalkStyle.Heavy;
                yield return Jump("heavy-jump",.15f,0,0,flat,far);
                game.Feet.Style=WalkStyle.New;
                // Space again shortly before the boots are down.
                part="early";
                Put(flat,far);
                yield return Frames(50);
                int jumps=game.Feet.Jumps;
                bool again=false;
                for(int i=0;i<330;i++)
                {
                    float gap=Physics.Raycast(game.transform.position+Vector3.up*.05f,Vector3.down,out var under,3)?under.distance-.05f:9;
                    bool now=i<9 || !again && i>30 && game.Feet.VerticalSpeed<-.5f && gap<.17f;
                    if(i>30 && now) again=true;
                    if(now) held.Add(Key.Space); else held.Remove(Key.Space);
                    yield return Step();
                }
                Say($"early: {game.Feet.Jumps-jumps} jumps for two presses");
                // A block of a metre and a quarter, as a wall of his house.
                foreach(float high in new[]{.8f,1.25f,1.9f,2.6f})
                {
                    var box=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    box.transform.SetPositionAndRotation(At(new Vector3(3,flat.y+high/2-.1f,-.5f)),Quaternion.Inverse(game.Rotation));
                    box.transform.localScale=new Vector3(3,high+.2f,3);
                    part="block-"+(int)(high*100);
                    Put(flat,far);
                    yield return Frames(50);
                    for(int i=0;i<230;i++)
                    {
                        if(Land(game.transform.position).z<.2f) held.Add(Key.W); else held.Remove(Key.W);
                        if(i is >55 and <68) held.Add(Key.Space); else held.Remove(Key.Space);
                        yield return Step();
                        if(high==1.25f && i>54 && i<150 && i%6==0) Side("side",3);
                    }
                    held.Clear();
                    Say($"{part}: ended {Land(game.transform.position).y-flat.y:F2} m up at {Land(game.transform.position):F2}");
                    Destroy(box);
                    yield return Frames(3);
                }
                // A stair of eight treads and a ramp of 30 degrees, as homes have them.
                var made=new List<GameObject>();
                GameObject Block(Vector3 at,Vector3 size,float lean)
                {
                    var box=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    box.transform.SetPositionAndRotation(At(at),Quaternion.Inverse(game.Rotation)*Quaternion.Euler(-lean,0,0));
                    box.transform.localScale=size;
                    made.Add(box);
                    return box;
                }
                for(int i=0;i<8;i++) Block(new Vector3(3,flat.y+.1f*(i+1)-.1f,1+.28f*i+.14f),new Vector3(1.4f,.2f*(i+1)+.2f,.28f),0);
                Block(new Vector3(3,flat.y+.7f,1+8*.28f+1.5f),new Vector3(1.4f,1.8f,3),0);
                float slope=30, rise=1.6f, run_=rise/Mathf.Tan(slope*Mathf.Deg2Rad);
                Block(new Vector3(6,flat.y+rise*.5f-.1f*Mathf.Cos(slope*Mathf.Deg2Rad),1+run_*.5f+.1f*Mathf.Sin(slope*Mathf.Deg2Rad)),new Vector3(1.4f,.2f,rise/Mathf.Sin(slope*Mathf.Deg2Rad)),slope);
                Block(new Vector3(6,flat.y+.7f,1+run_+1.5f),new Vector3(1.4f,1.8f,3),0);
                yield return Frames(5);
                foreach(bool run in new[]{false,true})
                {
                    string how=run?"run":"walk";
                    yield return Flight("home-stair-up-"+how,At(new Vector3(3,flat.y,-2)),At(new Vector3(3,flat.y+1.62f,5.6f)),run);
                    yield return Flight("home-stair-down-"+how,At(new Vector3(3,flat.y+1.64f,5.6f)),At(new Vector3(3,flat.y,-2)),run);
                    yield return Flight("home-ramp-up-"+how,At(new Vector3(6,flat.y,-2)),At(new Vector3(6,flat.y+1.62f,6)),run);
                    yield return Flight("home-ramp-down-"+how,At(new Vector3(6,flat.y+1.64f,6)),At(new Vector3(6,flat.y,-2)),run);
                }
                foreach(var box in made) Destroy(box);
                yield return Frames(3);
                // Aboard, on the deck.
                part="deck-jump";
                var motor=game.GetComponent<CharacterController>();
                motor.enabled=false;
                game.transform.position=new Vector3(.1f,.1f,9.9f);
                if(Kestrel.Active) game.transform.position=new Vector3(0,.1f,2.2f);
                motor.enabled=true;
                yield return Frames(40);
                Say($"aboard {!game.Outside} grounded {game.Feet.Grounded} at {game.transform.position:F2}");
                float deck=game.transform.position.y, top=0;
                for(int i=0;i<120;i++) { if(i<9) held.Add(Key.Space); else held.Remove(Key.Space); yield return Step(); top=Mathf.Max(top,game.transform.position.y-deck); if(i%6==0 && i<60) Side("side",1.6f); }
                Say($"deck-jump: {top:F2} m high, jumps {game.Feet.Jumps}, grounded {game.Feet.Grounded}");
            }
            part="dig";
            yield return Dig();
            Say($"dug {GroundLedger.Count} strokes, ground {DugGround.Peak:F2} ms worst");
            for(int i=0;i<path.Length;i++) Say($"path {i} {path[i]:F2} surface {Surface(ox+path[i].x,oz+path[i].z)-level:F2}");
            var steps=new (string name,int from,int to,bool run,float wander)[]{("walk-in",0,5,false,0),("walk-out",5,0,false,0),("run-in",0,5,true,0),("run-out",5,0,true,0),("wander-in",0,5,true,34),("wander-out",5,0,true,34)};
            foreach(var s in steps)
            {
                if(!Wants(s.name)) continue;
                part=s.name;
                Put(path[s.from]+Vector3.up*.35f,path[s.from+(s.to>s.from?1:-1)]+Vector3.up*.35f);
                yield return Frames(40);
                yield return Follow(s.from,s.to,s.run,s.wander,Wants("film")||Wanted==""?28:0);
            }
            if(Wants("minejump"))
            {
                var mid=Vector3.Lerp(path[1],path[2],.2f)+Vector3.up*.3f;
                yield return Jump("mine-jump",.15f,0,6,mid,path[2]+Vector3.up*.3f);
                yield return Jump("mine-jump-run",.15f,.6f,6,mid,path[2]+Vector3.up*.3f);
                var hill=Vector3.Lerp(path[3],path[4],.7f)+Vector3.up*.35f;
                yield return Jump("slope-jump-up",.15f,.5f,8,hill,path[3]+Vector3.up*.3f);
                yield return Jump("slope-jump-down",.15f,.5f,0,Vector3.Lerp(path[3],path[4],.2f)+Vector3.up*.35f,path[4]+Vector3.up*.3f);
                yield return Jump("room-jump",.4f,0,0,path[5]+Vector3.up*.4f,path[4]+Vector3.up*.4f);
            }
            if(Wants("pit"))
            {
                foreach(var (name,way) in new[]{("pit-out",new Vector3(1,0,.2f)),("pit-side",new Vector3(-.3f,0,1))})
                {
                    part=name;
                    Put(pit[0]+Vector3.up*.3f,pit[0]+way*4+Vector3.up*.3f);
                    yield return Frames(50);
                    Say($"{name}: in the pit at {Land(game.transform.position):F2}, rim at {pit[1].y:F2}");
                    for(int i=0;i<200;i++)
                    {
                        held.Add(Key.W);
                        if(i is >50 and <70) held.Add(Key.Space); else held.Remove(Key.Space);
                        yield return Step();
                        if(i>46 && i<150 && i%7==0) { if(i/7%2==0) Shoot("eye"); Side("side",3); }
                    }
                    held.Clear();
                    Say($"{name}: ended at {Land(game.transform.position):F2}");
                }
            }
            if(Wants("cost"))
            {
                Put(Vector3.Lerp(path[1],path[2],.5f)+Vector3.up*.3f,path[2]+Vector3.up*.3f);
                yield return Frames(40);
                var soil=(SoilMotor)typeof(Footing).GetField("soil",Any).GetValue(game.Feet);
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<2000;i++) { soil.Room(game.transform.forward*5,1.76f,true,1.2f); soil.Move(game.transform.forward*(i%2==0?.05f:-.05f),-.03f,true,1.8f,Frame); }
                Say($"one step on dug ground costs {watch.Elapsed.TotalMilliseconds/2000:F3} ms");
                watch.Restart();
                for(int i=0;i<2000;i++) Ledge.Find(game.transform.position,game.transform.up,game.transform.right,.38f,1.32f,.285f,1.2f,out _);
                Say($"one look for an edge costs {watch.Elapsed.TotalMilliseconds/2000:F3} ms");
            }
            if(Wants("cut"))
            {
                part="cut";
                var here=Vector3.Lerp(path[0],path[1],.5f)+Vector3.up*.35f;
                Put(here,path[1]+Vector3.up*.35f);
                yield return Frames(40);
                look=new(0,-85);
                yield return Frames(4);
                for(int i=0;i<260;i++) { held.Add(Key.G); yield return Step(); if(i%60==30) Side("side"); }
                held.Clear();
                yield return Frames(60);
                Say($"cut under the feet, ended at {Land(game.transform.position):F2}");
            }
        }
    }
}
#endif
