using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static string HeronRun => Environment.GetEnvironmentVariable("CREW_HERON");
        const string TestCaseId="3d113322445547778999aabbccddeeff";

        IEnumerator TakeFrame()
        {
            if(game.Seat!=Expedition.Station.Walking) Take(Expedition.Station.Walking);
            yield return Wait("standing",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
            Place(new Vector3(-.12f,2.47f,8.35f));
            yield return null;
            yield return AimControl(game.Cargo.Controller.Control);
            yield return Wait("offered the remote",()=>Offered().Contains("crane control"),6);
            yield return Tap(Key.E);
            yield return Wait("holding remote",()=>game.Craning,4);
            if(!game.CraneDriving && game.Settings.craneEyes) yield return Tap(Key.V);
            yield return Wait("driving",()=>game.CraneDriving,4);
        }
        IEnumerator HoistUntil(string label,Func<bool> reached,params Key[] chord)
        {
            stage=label;
            double until=now+12;
            while(!reached() && now<until)
            {
                KeyState(chord);
                yield return null;
            }
            KeyState();
            yield return null;
            var frame=game.Cargo.Controller;
            Debug.Log($"CREW FRAME {Role} {label} pose={frame.Pose.At:F4} drop={frame.Pose.Drop:F5} turn={frame.Pose.Turn:F3} "+
                $"status={crew.Status}, notice={game.Message}, blocked={game.FrameBlocked()}, {game.Prompt}, {game.Freight?[0]?.Stage} rev={game.Freight?[0]?.Revision}");
            Verify(reached(),label);
        }

        // Inspect the actual outside mesh, not the source plan or just the
        // ledger. Average the eight vertices around each end of every rope.
        void ObserveFrame(CranePose pose,Shipment caseOnFrame)
        {
            var source=(HeronModel)game.Model.Works;
            var plan=source.Plan;
            var root=GameObject.Find("Remote Heron").transform;
            var filter=Array.Find(root.GetComponentsInChildren<MeshFilter>(true),s=>s.name=="Hoist lines");
            Verify(filter && filter.sharedMesh!=source.LinesMesh,"independent moving lines");
            var vertices=filter.sharedMesh.vertices;
            float worst=0;
            for(int k=0;k<plan.lines.Length;k++)
            {
                var line=plan.lines[k];
                var block=filter.transform.parent.Find(line.below);
                Vector3 top=default,bottom=default;
                for(int i=0;i<8;i++)
                {
                    top+=vertices[16*k+2*i]/8;
                    bottom+=vertices[16*k+2*i+1]/8;
                }
                var want=filter.transform.InverseTransformPoint(block.TransformPoint(line.low));
                worst=Mathf.Max(worst,Mathf.Max(Vector3.Distance(line.top,top),Vector3.Distance(want,bottom)));
            }
            var expected=plan.load.roof+new Vector3(pose.At.x,-pose.Drop,pose.At.y);
            var frame=filter.transform.parent.Find("Hoist block/Lifting frame");
            Verify(frame && filter.transform.parent.name==plan.lines[0].above,"hoist block under cross slide");
            var at=root.InverseTransformPoint(frame.TransformPoint(plan.load.roof));
            var distance=Vector3.Distance(expected,at);
            var sling=frame.Find("Heron case sling");
            var item=root.Find("Heron cargo/Case "+caseOnFrame.Name);
            Verify(sling && sling.gameObject.activeInHierarchy && item && item.gameObject.activeInHierarchy,"external sling and parcel");
            var error=Vector3.Distance(item.localPosition,at-2.04f*Vector3.up);
            var angle=Quaternion.Angle(item.localRotation,Quaternion.AngleAxis(-pose.Turn,Vector3.up));
            Debug.Log($"CREW FRAME guest remote {pose.At:F4}, drop {pose.Drop:F5}, slew {pose.Turn:F3}, lines {plan.lines.Length}, ends {worst:F6}, frame {distance:F6}, parcel {error:F6}, angle {angle:F4}");
            Verify(worst<.0002f && distance<.001f && error<.001f && angle<.1f,
                "eight lines reach their seats and the case moves with the block");
            Verify(!source.Slung && source.Rig["lines"]==0 && game.Manifest.Count==0,
                "viewing a loaded ship leaves own ship empty and parked");
        }

        IEnumerator HeronPair()
        {
            bool fresh=HeronRun=="save";
            var previous=!fresh && IsHost ? Journey.Shelf(Role+".Host")?.Latest : null;
            yield return Connect(!fresh && IsHost);
            yield return Wait("both pilots",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,60);
            (host,guest)=(0,1);
            yield return Wait("both landed",()=>Find(host)?.Frame.Landed==true && Find(guest)?.Frame.Landed==true &&
                !game.Boarding && game.Local.Settled,32);
            Verify(game.Hull==ShipType.Heron && game.Cargo.Controller!=null,"Heron equipment");
            var frame=game.Cargo.Controller;
            var machine=(HeronModel)game.Model.Works;
            var view=crew.Get<CrewCrane>();
            if(IsHost && fresh)
            {
                yield return Wait("dry, powered, level and braked",()=>game.FrameBlocked()==null,10);
                Physics.SyncTransforms();
                Verify(Physics.Raycast(new Vector3(-.08f,1.4f,-2.05f),Vector3.down,out var hit,3,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && GroundBed.Terrain(hit.collider) &&
                    hit.normal.y>.985f,"flat ground under frame");
                Verify(game.Manifest.Box(host),"one box");
                var job=game.Manifest.CarriedBy(host);
                job.Id=TestCaseId;
                var spot=Perch.Capture(game,hit.point+hit.normal*LeftCases.Stoop,Quaternion.Euler(0,-16.3f,0));
                Verify(job.Take(ItemStack.Of(Inventory.Tool.Ore,10))==10 &&
                    game.Manifest.Act(game,0,FreightAction.SetDown,host,-1,spot,default),"ore on the ground");
                Verify(!game.Manifest.Act(game,0,FreightAction.Hook,host) && !game.Manifest.Act(game,0,FreightAction.Hook,guest),
                    "no lift without control");
                yield return TakeFrame();
                yield return HoistUntil("captain clamps",()=>game.Manifest.Hoisted!=null,Key.F);
                yield return HoistUntil("captain raises",()=>frame.Pose.Drop<=1.29f,Key.Space);
                yield return HoistUntil("captain turns",()=>frame.Pose.At.x<-.27f,Key.W,Key.A,Key.LeftArrow);
                Verify(frame.Pose.Drop>1 && frame.Pose.Turn>5 && frame.Pose.At.y>.10f,"load left at a distinct pose");
            }
            yield return Wait("single suspended ore box",()=>(IsHost ? game.Manifest : Find(host)?.Mirror)?.Hoisted?.Id==TestCaseId,30);
            yield return Sync("latched");
            yield return new WaitForSecondsRealtime(1.5f);
            var mirror=IsHost ? game.Manifest : Find(host).Mirror;
            Verify(mirror.Count==1 && mirror.Hoisted.Kilograms==35 && mirror.Hoisted.Filled==10,"one loaded 35 kg ore box");
            bool seen=view.Seen(host,out var other);
            if(IsHost)
            {
                Verify(machine.Slung && game.Cargo.Body(mirror[0]) && Mathf.Abs(game.Mass.CargoKg-35)<.001f,"host carries 35 kg once");
                if(fresh)
                {
                    crew.Keep(true);
                    previous=Journey.Shelf(Role+".Host")?.Latest;
                }
                var hook=previous.Vessel.Hook;
                var saved=new CranePose { Drop=hook.y,At=new(hook.x,hook.z),Turn=previous.Vessel.HookTurn };
                Debug.Log($"CREW FRAME host {HeronRun} pose {frame.Pose.At:F4}, drop {frame.Pose.Drop:F5}, slew {frame.Pose.Turn:F3}, drive={game.CraneDriving}, count={previous.Cargo.Length}, revision={mirror[0].Revision}");
                Verify(previous.Cargo.Length==1 && previous.Cargo[0].Id==TestCaseId && previous.Cargo[0].Revision==mirror[0].Revision &&
                    saved.Same(frame.Pose) && Mathf.Abs(saved.Turn)>5 && saved.Drop>1 && game.CraneDriving,"disk matches deployed frame and ore box");
            }
            else
            {
                Verify(seen && other.Drop>1 && other.At.x<-.26f && other.Turn>5,"remote pose arrived");
                ObserveFrame(other,mirror.Hoisted);
            }
            yield return Sync("kept");
            if(!fresh) yield return HeronVisit();
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        IEnumerator HeronVisit()
        {
            var frame=game.Cargo.Controller;
            var crewFrame=crew.Get<CrewCrane>();
            if(Find(host).Leader!=Find(guest).Leader)
            {
                if(IsHost) Act(CrewAction.Invite,guest);
                else
                {
                    yield return Wait("invited",()=>crew.Can(CrewAction.Accept,host));
                    Act(CrewAction.Accept,host);
                }
            }
            yield return Wait("party",()=>Find(host).Leader==Find(guest).Leader);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("aboard with same parcel",()=>Find(guest).Aboard==host && game.Freight?.Hoisted?.Id==TestCaseId);
            yield return Wait("guest sees captain's remote and frame",()=>IsHost || crewFrame.Driver(host)==host &&
                frame.Pose.Drop>1 && frame.Pose.At.x<-.26f && game.Cargo.Body(game.Freight.Hoisted));
            if(!IsHost)
            {
                Verify(game.Manifest.Count==0 && !game.Craning,"guest never inherits captain's parcel");
                Hand("TakeCrane");
                Verify(!game.Craning,"occupied remote refuses second user");
            }
            else Verify(!game.Manifest.Act(game,0,FreightAction.SetDown,guest),"observer cannot release");
            yield return Sync("exclusive");
            if(IsHost)
            {
                yield return Tap(Key.E);
                yield return Wait("captain returned remote",()=>!game.CraneInHand);
                Place(new Vector3(.68f,2.47f,8.65f));
            }
            else
            {
                yield return Wait("free control",()=>crewFrame.Driver(host)<0);
                yield return TakeFrame();
            }
            yield return Wait("visitor drives",()=>IsHost ? crewFrame.Driver(host)==guest : game.CraneDriving);
            yield return Sync("guest");
            if(!IsHost)
                yield return HoistUntil("guest translates and turns",()=>frame.Pose.At.x>.15f,Key.D,Key.RightArrow);
            yield return Wait("visitor's pose shared",()=>frame.Pose.At.x>.15f &&
                Vector3.Distance(game.Cargo.Body(game.Freight.Hoisted).localPosition,frame.Case().position)<.002f);
            yield return Sync("turned");
            if(!IsHost)
                yield return HoistUntil("guest lands the ore box",()=>game.Freight[0].Stage==FreightStage.Ground,Key.F);
            yield return Wait("one parcel on ground, free sling",()=>game.Freight[0].Stage==FreightStage.Ground &&
                !game.Cargo.Body(game.Freight[0]) && !((HeronModel)game.Model.Works).Slung,30);
            Verify(game.Freight.Count==1 && game.Freight[0].Id==TestCaseId && game.Mass.CargoKg==0 &&
                game.Freight[0].Spot.Locate(game,out var where) && where.position.x>.10f,"ground ownership and position");
            yield return Sync("released");
            if(!IsHost)
            {
                yield return HoistUntil("guest picks up again",()=>game.Freight.Hoisted!=null,Key.F);
                yield return HoistUntil("guest stows",()=>((HeronModel)game.Model.Works).Parked,Key.Space);
            }
            yield return Wait("exact stow seen by both",()=>game.Freight.Hoisted?.Id==TestCaseId &&
                ((HeronModel)game.Model.Works).Parked && Mathf.Abs(game.Mass.CargoKg-35)<.001f,35);
            yield return Sync("stowed");
            if(!IsHost)
            {
                yield return Tap(Key.E);
                yield return Wait("guest returns remote",()=>!game.CraneInHand);
                Act(CrewAction.Return,guest);
            }
            yield return Wait("ships separate",()=>Find(guest).Aboard==guest);
            if(!IsHost) yield return Wait("empty original ship",()=>game.Freight.Count==0 && !((HeronModel)game.Model.Works).Slung &&
                ((HeronModel)game.Model.Works).Parked);
            else Verify(game.Freight.Hoisted.Id==TestCaseId && game.Cargo.Body(game.Freight.Hoisted),"stowed ore box belongs to captain");
            yield return Sync("home");
        }
    }
}
