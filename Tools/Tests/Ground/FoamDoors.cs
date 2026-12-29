#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    sealed partial class FoamYard
    {
        internal void CoatForTest(RaycastHit hit,Vector3 way) =>
            Land(hit.collider,hit.point,way,hit.normal,.075f,FoamTint.Cream,true);

        internal bool SupportedForTest(Vector3 at) =>
            Physics.CheckSphere(at,.045f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide) ||
            Drawn.Ready && Drawn.Touches(at,.03f,out _);
    }

    // Foam on everything that opens, wet and dry, three times each.
    static partial class FoamTrial
    {
        static int Coat(Vector3 from,Vector3 center,Vector3 a,Vector3 b,int across=11,int up=5)
        {
            int n=0;
            for(int i=0;i<across;i++)
            for(int j=0;j<up;j++)
            {
                var to=center+a*(2f*i/(across-1)-1)+b*(up>1?2f*j/(up-1)-1:0);
                var way=(to-from).normalized;
                if(!Physics.Raycast(from,way,out var hit,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.collider is CharacterController) continue;
                game.Foam.CoatForTest(hit,way);
                n++;
            }
            return n;
        }

        // Blobs that hang in the air, and what the lumps ride on.
        static string Report()
        {
            int loose=0, all=0;
            foreach(var c in game.Foam.All)
            {
                if(!c.Foamy) continue;
                for(int i=0;i<c.Blobs.Count;i++)
                {
                    all++;
                    var at=c.At+(c.Ship==FoamClump.Planet?c.Turn:c.Lean)*c.Foot(i);
                    if(!game.Foam.SupportedForTest(at)) loose++;
                }
            }
            return $"{game.Foam.All.Count} lumps {all} blobs, {loose} in the air, riding {string.Join(",",game.Foam.All.Where(c=>c.Riding && c.Carrier.Here).Select(c=>c.Carrier.Body.name).Distinct())}, falling {game.Foam.All.Count(c=>c.Loose)}, leaks {game.damage.LeakCount}";
        }

        static IEnumerator Try(string name,Vector3 feet,Vector3 center,Vector3 a,Vector3 b,Action toggle,float takes=1.8f)
        {
            foreach(bool dry in new[]{ false,true })
            {
                strip="door-"+game.Hull.Name.ToLowerInvariant()+"-"+name+(dry?"-dry":"-wet");
                game.Foam.Scrub();
                Stand(feet);
                yield return Play(.4f,0,_=>center);
                int n=Coat(game.eyes.transform.position,center,a,b);
                yield return Play(2.4f,0,_=>center);
                if(dry) { foreach(var c in game.Foam.All) c.Age=70; yield return Play(.6f,0,_=>center); }
                Say($"{strip}: {n} hits, before {Report()}");
                Film("0");
                for(int k=0;k<3;k++)
                {
                    toggle();
                    if(k==0) { yield return Play(.27f,0,_=>center); Film("1"); yield return Play(.3f,0,_=>center); Film("2"); yield return Play(takes-.57f,0,_=>center); Film("3"); Say($"{strip}: open {Report()}"); }
                    else yield return Play(takes,0,_=>center);
                    if(k==2) { yield return Play(1.2f,0,_=>center); Film("4"); Say($"{strip}: open the third time {Report()}"); }
                    toggle();
                    yield return Play(takes,0,_=>center);
                }
                Film("5");
                Say($"{strip}: shut {Report()}");
            }
        }

        static IEnumerator Moving(string wanted)
        {
            var up=Vector3.up*.28f;
            bool Only(string s) => !wanted.Contains("only") || wanted.Contains(s);
            void Hatch() => Field("open",!(bool)Field("open"));
            Field("doorsLocked",false);
            if(game.Hull==ShipType.Dray)
            {
                if(Only("crew")) yield return Try("crew",new(-1.15f,.05f,6.75f),new(-2.5f,1.25f,6.95f),Vector3.forward*.5f,up,Hatch,2.2f);
                if(Only("cell")) yield return Try("cell",new(.2f,.05f,6.3f),new(.45f,1.3f,7.75f),Vector3.right*.5f,up,() => game.Bay.Door.Toggle());
                if(Only("hold")) yield return Try("hold",new(.2f,.05f,6),new(.45f,1.3f,4.65f),Vector3.right*.5f,up,() => game.Bay.CargoDoor.Toggle());
                if(Only("toilet")) yield return Try("toilet",new(.35f,1.43f,10.6f),new(-.22f,2.5f,10.795f),Vector3.forward*.45f,up,() => game.joinery.SetWet(!game.joinery.WetOpen));
                if(Only("ramp")) yield return Try("ramp",new(.2f,.05f,-6.6f),new(0,.5f,-8.6f),Vector3.right*.7f,Vector3.up*.5f,() => game.ToggleCargoRamp(),9);
            }
            else if(game.Hull==ShipType.Turnstone)
            {
                if(Only("crew")) yield return Try("crew",new(1.35f,.05f,5.05f),new(2.5f,1.2f,5.05f),Vector3.forward*.55f,up,Hatch,2.2f);
                if(Only("shop")) yield return Try("shop",new(1.6f,.05f,4.92f),new(.39f,1.2f,4.92f),Vector3.forward*.5f,up,() => game.Bay.Door.Toggle());
                if(Only("pool")) yield return Try("pool",new(1.35f,.05f,5.3f),new(1.35f,1.2f,4.09f),Vector3.right*.45f,up,() => game.Bay.CargoDoor.Toggle());
                if(Only("toilet")) yield return Try("toilet",new(.5f,1.33f,9),new(1.09f,2.5f,7.87f),Vector3.right*.4f,up,() => game.joinery.SetWet(!game.joinery.WetOpen));
                yield break;
            }
            else
            {
                if(Only("crew")) yield return Try("crew",new(1.35f,.05f,-4),new(2.6f,1.2f,-3.75f),Vector3.forward*.5f,up,Hatch,2.2f);
                if(Only("cell")) yield return Try("cell",new(.1f,.05f,-4.5f),new(0,1.2f,-6),Vector3.right*.6f,up,() => game.Bay.Door.Toggle());
                if(Only("toilet")) yield return Try("wet",new(0,.05f,-3.3f),new(-1.28f,1.2f,-3.3f),Vector3.forward*.6f,up,() => game.joinery.SetWet(!game.joinery.WetOpen));
            }
            if(!Only("parts")) yield break;
            var parts=(Array)typeof(Joinery).GetField("parts",Any).GetValue(game.joinery);
            var type=parts.GetType().GetElementType();
            var turn=typeof(Joinery).GetMethod("SetOpen",Any);
            foreach(string name in game.Hull==ShipType.Dray ? wanted.Contains("few") ? new[]{ "Bench 8","Wardrobe 3","Table","Cab locker 1" } : new[]{ "Bench 2","Bench 8","Wardrobe 3","Galley 2","Table","Toilet blind","Bunk 2","Cab locker 1" } : new[]{ "Locker1","Boot1","Tall1","Cold0","Pan31","Side1" })
                foreach(var part in parts)
                {
                    var shape=(BoxCollider)type.GetField("shape").GetValue(part);
                    var blind=(RollerBlind)type.GetField("blind").GetValue(part);
                    if(!shape.name.StartsWith(name)) continue;
                    var box=shape.bounds;
                    Vector3 best=default; float room=0;
                    foreach(var way in new[]{ Vector3.left,Vector3.right,Vector3.forward,Vector3.back })
                    {
                        var face=box.center+Vector3.Scale(way,box.extents)+way*.03f;
                        float clear=Physics.SphereCast(face+way*.1f,.08f,way,out var wall,2,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?wall.distance:2;
                        if(clear>room) { room=clear; best=way; }
                    }
                    // Towards the aisle, and into the toilet for what is in there.
                    if(game.Hull==ShipType.Dray && box.center.z>8.5f) best=name=="Wardrobe 3" ? Vector3.forward : name=="Toilet blind" ? Vector3.right : box.center.x>0 ? Vector3.left : Vector3.right;
                    if(name=="Side1") best=Vector3.right;
                    if(game.Hull==ShipType.Dray && box.center.z>8.5f) room=Mathf.Min(room,.62f);
                    var feet=box.center+Vector3.Scale(best,box.extents)+best*Mathf.Clamp(room,.45f,.95f);
                    feet.y=game.Hull==ShipType.Dray && feet.z>8.5f ? 1.43f : .05f;
                    var side=Vector3.Cross(best,Vector3.up);
                    Say($"part {shape.name} at {box.center:F2} size {box.size:F2} faces {best} room {room:F2}");
                    yield return Try(shape.name.Replace(" ","").ToLowerInvariant(),feet,box.center+Vector3.Scale(best,box.extents),side*(Mathf.Abs(Vector3.Dot(side,box.extents))+.06f),Vector3.up*Mathf.Min(.25f,box.extents.y*.7f),
                        () => { if(blind) blind.Pull(); else turn.Invoke(game.joinery,new object[]{ part,!(bool)type.GetField("open").GetValue(part) }); });
                    break;
                }
        }

        // A box that is carried off, turned and then gone. And a torn gasket whose door is opened.
        static IEnumerator Lost()
        {
            strip="lost-"+game.Hull.Name.ToLowerInvariant();
            game.Foam.Scrub();
            bool dray=game.Hull==ShipType.Dray;
            var at=dray?new Vector3(-.6f,1.1f,5.6f):new Vector3(.6f,1.1f,-3);
            Stand(at+new Vector3(dray?1.3f:0,-1.05f,dray?.3f:-1.4f));
            var box=GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.position=at; box.transform.localScale=new(.5f,.5f,.5f);
            yield return Play(.5f,0,_=>at);
            Coat(game.eyes.transform.position,at,(dray?Vector3.forward:Vector3.right)*.3f,Vector3.up*.25f,7,5);
            yield return Play(2.4f,0,_=>at);
            Say($"lost: before {Report()}"); Film("0");
            for(int i=0;i<20;i++) { box.transform.position+=new Vector3(0,.012f,0); box.transform.rotation=Quaternion.Euler(0,4*i,2*i); yield return Play(.034f,0,_=>at); }
            Say($"lost: carried {Report()}"); Film("1");
            UnityEngine.Object.Destroy(box);
            yield return Play(.2f,0,_=>at+Vector3.down*.4f); Film("2"); Say($"lost: gone {Report()}");
            yield return Play(.3f,0,_=>at+Vector3.down*.8f); Film("3");
            yield return Play(1.4f,0,_=>at+Vector3.down); Film("4"); Say($"lost: down {Report()}");
            Orbit(.35f);
            yield return Play(1);
            foreach(bool dried in new[]{ true,false })            {
            game.damage.Service(); game.Foam.Scrub(); Charge(1); Field("open",false);
            yield return Play(2);
            Hit("gasket"); yield return Settle(); yield return Play(.3f);
            var m=game.damage.Mouths[0];
            var feet=m.Inner+Vector3.ProjectOnPlane(m.Into,Vector3.up).normalized*1.15f; feet.y=.05f;
            Stand(feet); yield return Take();
            var center=m.Inner; var along=m.Along; left=true;
            for(float t=0;t<8 && game.damage.LeakCount>0;t+=.034f) yield return Play(.034f,0,_=>center+along*(.95f*Mathf.Sin(t*2.2f-1.57f)));
            left=false; yield return Play(2.4f,0,_=>center);
            if(dried) { foreach(var c in game.Foam.All) c.Age=700; yield return Play(1); }
            Film(dried?"6":"5");
            Say($"gasket: {(dried?"welded":"wet")} shut {Report()}");
            Field("open",true); yield return Play(.2f); 
            Say($"gasket: after the door moved {Report()} fault '{game.damage.Fault}'");
            yield return Play(1.8f); Field("open",false); yield return Play(2);
            Say($"gasket: shut again {Report()} fault '{game.damage.Fault}' {game.damage.Pressure:F0} kPa"); Film(dried?"8":"7");
            }
        }

        // The socket on the air unit of a home.
        static IEnumerator HomeSocket()
        {
            var site=game.Home.Ledger.Sites[0];
            var middle=HomeShape.Centre(site.Rooms[0].Cells[0]);
            var spot=new HomeFitting { Kind=HomeKind.AirUnit, Mount=HomeMount.Floor };
            HomeRefusal no=HomeRefusal.None;
            foreach(var (x,z,yaw) in new[]{ (0f,1.15f,180f),(0f,-1.15f,0f),(1.15f,0f,270f),(-1.15f,0f,90f) })
            {
                spot.Set(middle+new Vector3(x,0,z),yaw);
                no=game.Home.Submit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=HomeKind.AirUnit, Spot=spot });
                if(no==HomeRefusal.None) break;
            }
            Say($"home: air unit {HomeLedger.Explain(no)}");
            yield return Play(3);
            var root=game.Home.Of(site).Root;
            strip="home-socket";
            var at=GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault(t=>t.name=="Foam socket" && t.IsChildOf(root));
            if(!at) { Say($"home: no socket"); yield break; }
            var from=at.position-at.forward*.85f+at.right*.1f;
            Stand(new Vector3(from.x,root.TransformPoint(middle).y+.1f,from.z));
            yield return Play(1,0,_=>at.position);
            Film("a");
            Charge(.2);
            game.Pack.Close(game);
            yield return Take();
            yield return Play(.6f,0,_=>at.position);
            Say($"home: '{game.Prompt}'");
            Film("b");
            held.Add(Key.E);
            yield return Play(3,0,_=>at.position);
            Film("c");
            Say($"home: '{game.Prompt}' level {game.Foam.Level:F2} ship {game.Foam.Filler.Reserve:F2}");
            held.Clear();
            yield return Play(.5f);
            yield return Look("d",root.TransformPoint(middle)+Vector3.up*1.7f-(at.position-root.TransformPoint(middle)).normalized*.9f,at.position,60);
        }

        // His picture: a shelter whose door was foamed.
        static IEnumerator Shed()
        {
            yield return Shelter();
            yield return HomeSocket();
            var site=game.Home.Ledger.Sites[0];
            var view=game.Home.Of(site);
            var door=view.Doors[0];
            var center=view.Root.TransformPoint(door.Pose.MultiplyPoint3x4(new Vector3(.15f,1.2f,0)));
            var outward=view.Root.TransformDirection(door.Pose.MultiplyVector(Vector3.forward));
            foreach(int side in new[]{ 1,-1 })
            {
                var feet=center+outward*(1.35f*side)-Vector3.up*1.1f;
                yield return Try("shelter"+(side>0?"-front":"-back"),feet,center,view.Root.TransformDirection(door.Pose.MultiplyVector(Vector3.right))*.65f,Vector3.up*.3f,() =>
                {
                    var part=site.Parts[door.Key];
                    game.Home.Submit(new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Key=door.Key, State=(byte)(part.State^HomePart.Open) });
                },1.5f);
            }
        }
    }
}
#endif
