#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // Seals holes with keys and mouse and films it. HELIOPAUSE_LOOK_VIEWS=
    // dig-trial-foam-small-large-gasket-pane-space-ground-blow-save, any of them.
    static partial class FoamTrial
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static Expedition game;
        static readonly HashSet<Key> held=new();
        static bool left;
        static float yaw, pitch, filmed;
        static string strip="";
        static int film;
        static void Say(FormattableString text) => Debug.Log("LOOK foam "+FormattableString.Invariant(text));
        static void Set(string name,object value) => typeof(Expedition).GetProperty(name).SetValue(game,value);
        static void Field(string name,object value) => typeof(Expedition).GetField(name,Any).SetValue(game,value);
        static object Field(string name) => typeof(Expedition).GetField(name,Any).GetValue(game);

        static void Send()
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(held.ToArray()));
            var state=new MouseState { position=new Vector2(960,540) };
            InputSystem.QueueStateEvent(Mouse.current,left?state.WithButton(MouseButton.Left):state);
            InputSystem.Update();
        }

        static void Film(string name=null)
        {
            var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
            var target=(RenderTexture)type.GetField("m_TargetTexture",Any).GetValue(Resources.FindObjectsOfTypeAll(type)[0]);
            if(!target) return;
            var copy=RenderTexture.GetTemporary(1920,1080,0,RenderTextureFormat.ARGB32);
            var prior=RenderTexture.active;
            Graphics.Blit(target,copy,new Vector2(1,-1),Vector2.up);
            RenderTexture.active=copy;
            var pixels=new Texture2D(1920,1080,TextureFormat.RGB24,false);
            pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);
            File.WriteAllBytes(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK"),name!=null?$"{strip}-{name}.png":$"{strip}-{film++:000}.png"),pixels.EncodeToJPG(90));
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
            UnityEngine.Object.Destroy(pixels);
        }

        static IEnumerator Play(float seconds,float every=0,Func<float,Vector3> look=null)
        {
            float start=Time.time;
            while(Time.time-start<seconds)
            {
                if(look!=null) Face(look(Time.time-start));
                if(game.Walk.Floating!=true) { Field("yaw",yaw); Field("pitch",pitch); }
                Send();
                foreach(var o in Resources.FindObjectsOfTypeAll(Type.GetType("UnityEditor.GameView,UnityEditor"))) ((EditorWindow)o).Repaint();
                yield return null;
                if(every>0 && Time.time-filmed>=every-.001f) { filmed=Time.time; Film(); }
            }
        }

        static void Face(Vector3 at)
        {
            var way=(at-game.eyes.transform.position).normalized;
            yaw=Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg;
            pitch=-Mathf.Asin(way.y)*Mathf.Rad2Deg;
        }

        static void Stand(Vector3 feet)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=feet;
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        static IEnumerator Take()
        {
            if(game.Pack.Held==Inventory.Tool.Foam) yield break;
            held.Add(Key.Digit6);
            yield return Play(.1f);
            held.Clear();
            yield return Play(.6f);
            Say($"in hand {game.Pack.Held}, {game.Tools.Current}, context {game.Hands.Context}, level {game.Foam.Level:F2}");
        }

        static void Orbit(float side)
        {
            var sun=SolarSystem.AtWorld(0,BinarySystem.Time).PlanetDirection;
            var up=Vector3.Slerp(sun,Vector3.Cross(sun,Vector3.right).normalized,side);
            OceanWorld.World=0;
            game.Local.ManualEntry(Math.Asin(up.x),Math.Atan2(up.z,up.y),145000,Vector3.zero);
            Set("InOrbit",true);
            Set("Path",new Orbit(Math.Atan2(up.z,up.y),Math.Asin(up.x),0));
            game.StopTurn(Quaternion.identity);
        }

        internal static IEnumerator Run(Expedition expedition,string wanted)
        {
            game=expedition;
            game.Pack.Store.Add(Inventory.Tool.Foam,5);
            if(Mouse.current==null) InputSystem.AddDevice<Mouse>().MakeCurrent();
            game.GetComponent<Instruments>().enabled=true;
            ShaderUtil.allowAsyncCompilation=false;
            float capture=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            bool ship=wanted.Contains("small") || wanted.Contains("large") || wanted.Contains("gasket") || wanted.Contains("pane") || wanted.Contains("blow") || wanted.Contains("save") || wanted.Contains("space") || wanted.Contains("pad");
            if(wanted.Contains("use")) yield return Use(wanted);
            if(wanted.Contains("shelter")) yield return Shelter();
            if(wanted.Contains("undercut")) yield return Undercut();
            if(wanted.Contains("ground")) yield return Ground();
            if(wanted.Contains("bluehull")) yield return Blue(false);
            if(wanted.Contains("bluedark")) yield return Blue(true);
            if(ship)
            {
                Orbit(.35f);
                yield return Play(1);
                foreach(string kind in new[]{ "small","large","gasket","pane" })
                    if(wanted.Contains(kind)) yield return Hole(kind);
                if(wanted.Contains("blow")) yield return Blow();
                if(wanted.Contains("save")) yield return Saved();
                if(wanted.Contains("space")) yield return Space();
                if(wanted.Contains("pad")) yield return Pad();
            }
            Time.captureDeltaTime=capture;
        }

        static void Hit(string kind)
        {
            bool dray=Fleet.Active==ShipType.Dray;
            if(kind=="gasket") { game.damage.RackHatch(); return; }
            float speed=kind switch { "small"=>32, "large"=>66, _=>30 };
            if(kind=="pane")
            {
                for(float z=3;z<11;z+=.7f)
                for(float x=4.6f;x>1.6f;x-=.4f)
                    if(game.damage.ProjectPane(new(x,1.3f,z),Vector3.left,out var glass)) { game.damage.Contact(glass,Vector3.left,speed,0); if(game.damage.LeakCount>0) return; }
                return;
            }
            foreach(var at in dray ? new Vector3[]{ new(2.75f,1.35f,1.2f),new(2.7f,1.2f,-2.6f),new(2.6f,1.5f,4) } : kind=="small" ? new Vector3[]{ new(4.34f,1.05f,-1.2f),new(4.3f,1.1f,1) } : new Vector3[]{ new(-4.2f,1.0f,-2.6f),new(-4.3f,1.1f,-1),new(-4.3f,1.1f,1),new(4.2f,.9f,3) })
            {
                game.damage.Contact(at,Vector3.left*Mathf.Sign(at.x),speed,0);
                if(game.damage.LeakCount>0) return;
            }
        }

        static IEnumerator Settle()
        {
            for(int i=0;i<400 && !game.damage.skin.Settled;i++) yield return Play(.03f);
        }

        static IEnumerator Hole(string kind)
        {
            game.damage.Service();
            game.Foam.Scrub();
            foreach(int i in Enumerable.Range(0,Inventory.SlotCount)) if(game.Pack.Store.Slots[i].Item==Inventory.Tool.Foam) game.Pack.Store.Slots[i].Charge=0;
            yield return Play(.3f);
            strip="foam-"+kind;
            film=0;
            Hit(kind);
            yield return Settle();
            yield return Play(.3f);
            var mouths=game.damage.Mouths;
            Say($"{kind}: {mouths.Count} mouths, fault '{game.damage.Fault}', integrity {game.damage.Integrity:F0}");
            if(mouths.Count==0) yield break;
            var m=mouths[0];
            Say($"{kind}: outer {m.Hole.Point:F2} inner {m.Inner:F3} front {m.Front} into {m.Into:F2} size {m.Hole.Size:F2} cells {m.Cells.Length} need {m.Need:F2}");
            var feet=m.Inner+Vector3.ProjectOnPlane(m.Into,Vector3.up).normalized*1.15f;
            feet.y=game.Hull==ShipType.Dray && feet.z>8.5f ? 1.45f : .05f;
            Stand(feet);
            yield return Play(.2f,0,_=>m.Inner);
            yield return Take();
            Physics.Raycast(game.eyes.transform.position,game.eyes.transform.forward,out var wall,4);
            Say($"{kind}: standing {game.transform.position:F2}, wall {wall.point:F2} of {(wall.collider?wall.collider.name:"nothing")}, room {game.AirRoom} {game.damage.Pressure:F0} kPa gain {game.damage.LeakGain:F2}");
            Film("a-open");
            var center=m.Inner;
            left=true;
            float began=Time.time, shut=-1;
            while(Time.time-began<9 && shut<0)
            {
                float t=Time.time-began;
                // The hand follows the tear, or circles a little over the hole.
                var at=kind=="gasket" ? center+m.Along*(.95f*Mathf.Sin(t*2.2f-1.57f)) : center+.03f*new Vector3(0,Mathf.Sin(t*2),Mathf.Cos(t*2.6f));
                yield return Play(.034f,.2f,_=>at);
                if(game.damage.LeakCount==0) shut=Time.time-began;
            }
            left=false;
            Say($"{kind}: shut after {shut:F2} s of spray, front {m.Front}, open {string.Join(" ",m.Fill.Select(f=>f.ToString("F2")))}, level {game.Foam.Level:F2}, {game.Foam.All.Count} lumps with {game.Foam.All.Sum(c=>c.Blobs.Count)} blobs, leaks {game.damage.LeakCount} gain {game.damage.LeakGain:F2}");
            yield return Play(2.4f,.4f,_=>center);
            Film("b-swollen");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var big=game.Foam.All.OrderByDescending(c=>c.Blobs.Count).First();
            big.Rest();
            big.Skin(true);
            double skinned=watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            using(var probe=new WallProbe(game.Model,m.Inner,m.Into,m.Cells))
            {
                double begun=watch.Elapsed.TotalMilliseconds;
                probe.Take();
                Say($"{kind}: skin of {big.Blobs.Count} blobs {skinned:F2} ms whole, probe {begun:F2} ms to start and {watch.Elapsed.TotalMilliseconds:F2} ms whole");
            }
            watch.Restart();
            game.damage.Restitch();
            Say($"{kind}: restitch {watch.Elapsed.TotalMilliseconds:F2} ms");
            Say($"{kind}: room {game.damage.Pressure:F0} kPa, pumping {game.Pumping}");
            // Closer, without the hand, then from outside.
            held.Add(Key.Digit6); yield return Play(.1f); held.Clear();
            yield return Play(.4f,0,_=>center);
            yield return Look("c-near",center+m.Into*.55f+Vector3.up*.12f+Vector3.Cross(Vector3.up,m.Into)*.2f,center,46);
            var away=-m.Hole.Normal;
            yield return Look("d-outside",m.Hole.Point+away*1.1f+Vector3.up*.35f+Vector3.Cross(Vector3.up,away)*.55f,m.Hole.Point,46);
            foreach(float share in new[]{ .10f,.3f,.55f,.75f,.88f,.97f,1.01f })
            {
                foreach(var c in game.Foam.All) c.Age=share*FoamClump.Dry;
                yield return Play(share>.9f?1.6f:.7f,0,_=>center);
                yield return Settle();
                yield return Look($"e-{Mathf.RoundToInt(share*100):000}",center+m.Into*.55f+Vector3.up*.12f+Vector3.Cross(Vector3.up,m.Into)*.2f,center,46);
                if(share is .55f or 1.01f) yield return Look($"f-{Mathf.RoundToInt(share*100):000}-outside",m.Hole.Point+away*1.1f+Vector3.up*.35f+Vector3.Cross(Vector3.up,away)*.55f,m.Hole.Point,46);
            }
            yield return Play(.3f,0,_=>center);
            Film("g-done");
        }

        static IEnumerator Look(string name,Vector3 eye,Vector3 at,float fov)
        {
            // Time goes on for the foam, the pilot stands still.
            var cam=game.eyes.transform;
            var was=(cam.position,cam.rotation,game.eyes.fieldOfView);
            game.enabled=false;
            for(int i=0;i<14;i++)
            {
                cam.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye));
                game.eyes.fieldOfView=fov;
                foreach(var c in game.Foam.All) if(c.Ship==FoamClump.Mine) c.Show(true,c.At,Quaternion.identity,!c.Outer);
                yield return null;
            }
            Film(name);
            cam.SetPositionAndRotation(was.position,was.rotation);
            game.eyes.fieldOfView=was.fieldOfView;
            game.enabled=true;
        }

        static IEnumerator Blow()
        {
            if(game.Foam.All.Count==0 || !game.Foam.All.Any(c=>c.Seal.Any)) yield return Hole("small");
            foreach(var c in game.Foam.All) c.Age=100;
            foreach(var c in game.Foam.All.ToArray()) if(c.Blobs.Count==0) c.Add(Vector3.zero,.05f);
            var seal=game.Foam.All.First(c=>c.Seal.Any).Seal;
            int before=game.damage.LeakCount;
            game.damage.Contact(seal.Source+Vector3.up*.2f,Vector3.left*Mathf.Sign(seal.Source.x),12,0);
            Say($"blow: leaks {before} to {game.damage.LeakCount}, lumps {game.Foam.All.Count}");
            yield return Settle();
        }

        static IEnumerator Saved()
        {
            yield return Hole("small");
            game.damage.Service();
            Hit("small");
            yield return Settle();
            var m=game.damage.Mouths[0];
            for(int i=0;i<40 && game.damage.LeakCount>0;i++) game.Foam.Take(FoamClump.Mine,new FoamYard.Drop { At=m.Inner, Normal=m.Into, Seconds=.06f });
            var state=Journey.Portrait(game);
            string json=JsonUtility.ToJson(state);
            var back=JsonUtility.FromJson<JourneyRecord>(json);
            Say($"save: leaks {game.damage.LeakCount}, lumps {game.Foam.All.Count}, text {state.Foam.Length}, same {back.Foam==state.Foam}, patched {back.Strikes.Count(s=>s.Patched)} of {back.Strikes.Length}, valid pack {Inventory.ValidPack(back)}");
            game.damage.Service();
            Say($"save: after a service {game.Foam.All.Count} lumps, {game.damage.LeakCount} leaks");
            game.damage.Restore(back);
            game.Foam.Restore(back.Foam);
            yield return Play(.5f);
            Say($"save: hull read back, leaks {game.damage.LeakCount}, integrity {game.damage.Integrity:F0}");
            foreach(var c in game.Foam.All) c.Age=700;
            yield return Play(.3f);
            string welded=game.Foam.Capture();
            game.Foam.Restore(welded);
            Say($"save: welds kept {game.Foam.All.Count(c=>c.Seal.Any && !c.Foamy)}, text {welded.Length}");
            game.Foam.Restore(back.Foam);
            Say($"save: read back {game.Foam.All.Count} lumps, {game.Foam.All.Sum(c=>c.Blobs.Count)} blobs, sealed {game.Foam.All.Count(c=>c.Seal.Any)}, again {game.Foam.Capture()==back.Foam}");
        }

        static IEnumerator Tap(Key key,int frames=2)
        {
            held.Add(key);
            yield return Play(frames/30f);
            held.Clear();
            yield return Play(.4f);
        }

        // A folded shelter from the pack, set up beside the ship and foamed from inside.
        static IEnumerator Shelter()
        {
            strip="foam-shelter";
            film=0;
            Transform home=null;
            for(int k=0;k<10 && !home;k++)
            {
                float a=k*.63f;
                var feet=new Vector3(26*Mathf.Cos(a),0,26*Mathf.Sin(a));
                if(!Physics.Raycast(feet+Vector3.up*30,Vector3.down,out var ground,80)) continue;
                Stand(ground.point+Vector3.up*.1f);
                yaw=90-a*Mathf.Rad2Deg; pitch=20;
                yield return Play(.8f);
                yield return Tap(Key.Digit5);
                yield return Play(.6f);
                left=true; yield return Play(.1f); left=false;
                yield return Play(9);
                var root=GameObject.Find("Homes");
                if(root && root.transform.childCount>0 && game.Home.Ledger.Sites.Count>0) home=root.transform.GetChild(0);
                else if(game.Pack.Held==Inventory.Tool.Kit) yield return Tap(Key.Digit5);
            }
            Say($"shelter: {(home?"stands":"did not come up")}, parts {(game.Home.Ledger.Sites.Count>0?game.Home.Ledger.Sites[0].Parts.Count:0)}");
            if(!home) yield break;
            var rooms=game.Home.Ledger.Sites[0].Rooms;
            home=game.Home.Of(game.Home.Ledger.Sites[0]).Root;
            var middle=home.TransformPoint(HomeShape.Centre(rooms[0].Cells[0]))+Vector3.up*.12f;
            Stand(middle);
            yield return Play(1);
            var wall=home.TransformDirection(Vector3.right);
            if(Physics.Raycast(game.eyes.transform.position,wall,out var hit,5)) Say($"shelter: wall {hit.collider.name} at {hit.distance:F2}, indoors {game.Home.Indoors}, rooms {rooms.Count}");
            var at=hit.point+Vector3.down*.25f;
            yield return Play(.3f,0,_=>at);
            yield return Take();
            Film("a-before");
            left=true;
            yield return Play(1.8f,.2f,t=>at+home.TransformDirection(Vector3.forward)*(.25f*t-.2f));
            left=false;
            yield return Play(2.4f,.6f,_=>at);
            Film("b-after");
            Say($"shelter: {string.Join(" ",game.Foam.All.Select(c=>$"[ship {c.Ship} blobs {c.Blobs.Count}]"))}");
            foreach(float share in new[]{ .3f,.6f,.85f,1.01f })
            {
                foreach(var c in game.Foam.All) c.Age=share*FoamClump.Dry;
                yield return Play(1.2f,0,_=>at);
                Film($"c-{Mathf.RoundToInt(share*100):000}");
            }
        }

        // The same with a controller: R1 to the can, R2 held.
        static IEnumerator Pad()
        {
            game.damage.Service();
            Stand(new Vector3(.4f,.05f,1.2f));
            Hit("small");
            yield return Settle();
            yield return Play(.3f);
            var at=game.damage.Mouths[0].Inner;
            var pad=InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
            void Push(GamepadState state) { InputSystem.QueueStateEvent(pad,state); InputSystem.Update(); }
            for(int i=0;i<8 && game.Pack.Held!=Inventory.Tool.Foam;i++)
            {
                Push(new GamepadState().WithButton(GamepadButton.RightShoulder));
                yield return null; yield return null;
                Push(new GamepadState());
                for(int k=0;k<6;k++) yield return null;
            }
            Say($"pad: in hand {game.Pack.Held}, on pad {game.Hands.OnPad}");
            float began=Time.time;
            while(Time.time-began<5 && game.damage.LeakCount>0)
            {
                Face(at);
                Field("yaw",yaw); Field("pitch",pitch);
                Push(new GamepadState { rightTrigger=1 });
                yield return null;
            }
            Push(new GamepadState());
            Say($"pad: leaks {game.damage.LeakCount} after {Time.time-began:F2} s, level {game.Foam.Level:F2}");
            InputSystem.RemoveDevice(pad);
        }

        // Adrift beside the hull, first at nothing and then at the skin.
        static IEnumerator Space()
        {
            strip="foam-space";
            film=0;
            bool dray=game.Hull==ShipType.Dray;
            Stand(new Vector3(dray?5.2f:7.4f,1.2f,2));
            yield return Play(.5f);
            Say($"space: floating {game.Walk.Floating} outside {game.Outside} at {game.transform.position:F2} prompt '{game.Prompt}'");
            yield return Take();
            var look=typeof(Spacewalk).GetMethod("Look",Any);
            IEnumerator Turn(Vector3 to,float seconds,float every)
            {
                float until=Time.time+seconds;
                while(Time.time<until)
                {
                    var view=game.eyes.transform.rotation;
                    var way=Quaternion.Inverse(view)*(to-game.eyes.transform.position).normalized;
                    look.Invoke(game.Walk,new object[]{ Vector2.ClampMagnitude(new Vector2(Mathf.Atan2(way.x,way.z),Mathf.Asin(way.y))*Mathf.Rad2Deg*.2f,6) });
                    yield return Play(.034f,every);
                }
            }
            yield return Turn(new Vector3(9,2.2f,14),1.6f,0);
            left=true;
            yield return Turn(new Vector3(9,2.2f,14),1.2f,.2f);
            left=false;
            yield return Turn(new Vector3(9,2.2f,14),1.2f,.4f);
            var skin=new Vector3(dray?2.6f:4.2f,1.2f,2.4f);
            yield return Turn(skin,1.5f,0);
            left=true;
            yield return Turn(skin,1.5f,.3f);
            left=false;
            yield return Turn(skin,2,.5f);
            Say($"space: at {game.transform.position:F2} {string.Join(" ",game.Foam.All.Select(c=>$"[ship {c.Ship} outer {c.Outer} cold {c.Cold} blobs {c.Blobs.Count} at {c.At:F2}]"))}");
            Film("b-after");
        }

        // dig-trial-foam-undercut. A shallow cut leaves the new floor within
        // the reach of the long ray used to find a ship's outer plating.
        static IEnumerator Undercut()
        {
            yield return Play(1);
            GroundWrecks.game=game;
            var yard=game.Foam;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            RaycastHit Floor(Vector3 at)
            {
                if(!Physics.Raycast(at+up*8,-up,out var hit,30) || !GroundBed.Terrain(hit.collider))
                    throw new InvalidOperationException($"Expected bare ground at {at}, found {hit.collider}");
                return hit;
            }
            FoamClump Spray(Vector3 at)
            {
                var hit=Floor(at);
                yard.Take(FoamClump.Planet,new FoamYard.Drop { At=hit.point, Normal=hit.normal, Seconds=.08f, Outer=true },hit.collider);
                return yard.All.Last();
            }
            var lump=Spray(Vector3.right*12);
            var hard=Spray(Vector3.right*12.45f);
            hard.Age=65;
            var beside=Spray(Vector3.right*15);
            var hull=new Vector3(2,1,1);
            yard.Take(FoamClump.Mine,new FoamYard.Drop { At=hull, Normal=Vector3.right, Seconds=.08f, Outer=true });
            yard.Set(new FoamSeal { Any=true, Hole=HullDamage.Hole(hull,Vector3.right,HullDamage.Pane.None,false),
                Inner=hull-Vector3.right*.3f, Into=Vector3.left, Wide=.1f });
            yield return Play(.5f);
            if(!hard.Solid) throw new InvalidOperationException("The hardened lump has no collider");
            var hardStart=hard.At;
            var saved=yard.Capture();
            var start=lump.At;
            var other=beside.At;
            var p=game.Rotation*start;
            float volume=GroundWrecks.Dig(GroundWrecks.East+p.x,game.Local.Position.y+p.y-.15,GroundWrecks.North+p.z,.8f);
            yield return GroundWrecks.Settle();
            yield return Play(1.5f);
            var floor=Floor(start).point;
            float depth=Vector3.Dot(start-floor,up);
            float drop=Vector3.Dot(start-lump.At,up);
            float hardDrop=Vector3.Dot(hardStart-hard.At,up);
            float shift=(beside.At-other).magnitude;
            bool seals=yard.All.Count(c=>c.Ship==FoamClump.Mine && c.Seal.Any)==2;
            Say($"undercut volume {volume:F3} depth {depth:F3} drop {drop:F3} hard {hardDrop:F3} loose {lump.Loose} neighbour {shift:F3} seals {seals}");
            bool settled=volume>0 && depth is >.3f and <1.3f && Mathf.Abs(depth-drop)<.08f && !lump.Loose && lump.Foamy &&
                hardDrop>.3f && !hard.Loose && hard.Foamy && shift<.01f && !beside.Loose && seals;
            // Restore the same foam from before the cut over the new floor.
            yard.Restore(saved);
            yield return Play(1.5f);
            var restored=yard.All.First(c=>c.Ship==FoamClump.Planet);
            float after=Vector3.Dot(start-restored.At,up);
            Say($"undercut restored drop {after:F3} loose {restored.Loose}");
            if(!settled || restored.Loose || Mathf.Abs(depth-after)>.08f)
                throw new InvalidOperationException("Foam failed to settle on the cut or disturbed intact contacts");
        }

        static IEnumerator Ground()
        {
            strip="foam-ground";
            film=0;
            // At the outside of the ship, on her skin and on the ground beside her.
            var side=game.Hull==ShipType.Dray ? new Vector3(5.2f,0,1) : new Vector3(6.4f,0,1.5f);
            if(Physics.Raycast(side+Vector3.up*3,Vector3.down,out var floor,12)) side=floor.point;
            Stand(side+Vector3.up*.1f);
            yaw=-90; pitch=0;
            yield return Play(1);
            yield return Take();
            Film("a-hand");
            left=true;
            yield return Play(1.6f,.2f,t=>game.transform.position+new Vector3(-3,1.35f+.12f*Mathf.Sin(t*3),-.2f+.25f*t));
            yield return Play(.8f,.2f,t=>game.transform.position+new Vector3(-1.3f,0,.4f));
            left=false;
            yield return Play(3,.5f);
            Say($"ground: {string.Join(" ",game.Foam.All.Select(c=>$"[ship {c.Ship} outer {c.Outer} blobs {c.Blobs.Count} at {c.At:F2}]"))}");
            Film("b-after");
        }

        // dig-trial-foam-bluehull by day at her side, dig-trial-foam-bluedark in the cabin with
        // its lamps off. The first press of a new can, wet, dry, crumbling, then saves.
        static IEnumerator Blue(bool dark)
        {
            strip=dark?"blue-dark":"blue-day";
            typeof(Instruments).GetProperty("ShowFps").SetValue(game.GetComponent<Instruments>(),false);
            film=0;
            Vector3 at;
            if(dark)
            {
                game.systems.Toggle("Cabin");
                Stand(new Vector3(0,.05f,-2));
                yaw=90; pitch=0;
                yield return Play(1);
                Physics.Raycast(game.eyes.transform.position,Vector3.right,out var wall,8);
                at=wall.point;
                Stand(new Vector3(Mathf.Max(0,at.x-1.5f),.05f,-2));
            }
            else
            {
                var side=game.Hull==ShipType.Dray ? new Vector3(5.2f,0,1) : new Vector3(6.4f,0,1.5f);
                if(Physics.Raycast(side+Vector3.up*3,Vector3.down,out var floor,12)) side=floor.point;
                Stand(side+Vector3.up*.1f);
                at=side+new Vector3(-3,1.75f,0);
            }
            yield return Play(.5f,0,_=>at);
            yield return Take();
            left=true;
            yield return Play(1.2f,0,t=>at+new Vector3(0,.15f*Mathf.Sin(t*3),.3f*t-.2f));
            Film("a-jet");
            yield return Play(.6f,0,t=>at+new Vector3(0,-.1f,.2f-.4f*t));
            left=false;
            yield return Play(1.2f,0,_=>at);
            Film("b-fresh");
            Say($"blue: tints {string.Join(" ",game.Foam.All.Select(c=>c.Tint).Distinct())}, {game.Foam.All.Count} lumps");
            if(game.Foam.All.Count==0 || game.Foam.All.Any(c=>c.Tint!=FoamTint.Blue)) throw new Exception("A new can does not spray blue");
            foreach(var c in game.Foam.All) c.Age=.5f*FoamClump.Dry;
            yield return Play(1,0,_=>at);
            Film("c-dry");
            foreach(var c in game.Foam.All) c.Age=.78f*FoamClump.Dry;
            yield return Play(3.2f,.8f,_=>at);
            Film("d-chips");
            string kept=game.Foam.Capture();
            game.Foam.Restore(kept);
            bool blue=game.Foam.All.Count>0 && game.Foam.All.All(c=>c.Tint==FoamTint.Blue);
            // A save from before the colours ends at the reserve.
            var bytes=Convert.FromBase64String(kept);
            game.Foam.Restore(Convert.ToBase64String(bytes,0,bytes.Length-bytes[1]));
            bool cream=game.Foam.All.Count>0 && game.Foam.All.All(c=>c.Tint==FoamTint.Cream);
            Say($"blue: read back blue {blue}, old save cream {cream}");
            if(!blue || !cream) throw new Exception("A save changed the colour of its foam");
            yield return Play(1,0,_=>at);
            Film("e-old-save");
        }
    }
}
#endif
