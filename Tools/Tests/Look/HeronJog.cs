using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        // HELIOPAUSE_SHIP=Heron HELIOPAUSE_LOOK_VIEWS=heron-jog
        static IEnumerator HeronJog()
        {
            if(game.Model.Works is not HeronModel heron) throw new System.InvalidOperationException("Select Heron for the hoist check");
            var mode=System.Environment.GetEnvironmentVariable("HELIOPAUSE_LIFT_FILM");
            bool trip=mode=="trip", delivery=mode=="delivery";
            bool greenhouse=delivery || trip || mode=="greenhouse";
            bool film=greenhouse || System.Environment.GetEnvironmentVariable("HELIOPAUSE_LIFT_FILM")=="1";
            var rig=heron.Rig;
            var deck=game.Hull.Deck;
            bool Good(bool ok,string check)
            {
                if(ok) return true;
                failed=true;
                Debug.LogError($"LOOK Heron jog {check}, seat {game.Seat} prompt '{game.Prompt}' target '{game.Target}', payout {rig["lines"]:F3}, yaw {rig["slew"]:F2}, jaws {rig["jaws"]:F2}");
                return false;
            }

            IEnumerator Approach(bool crane)
            {
                Vector3 to=crane ? new(-.12f,2.47f,8.35f) : deck.HelmExit;
                for(int i=0;i<180;i++)
                {
                    var d=Vector3.ProjectOnPlane(to-game.transform.position,Vector3.up);
                    if(d.magnitude<.11f) break;
                    Face(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,8);
                    Press(Key.W);
                    yield return Frames(1);
                }
                Press();
                yield return Frames(9);
                for(int i=0;i<4;i++)
                {
                    Look(crane ? game.Cargo.Controller.Control : deck.Helm+Vector3.up*.95f);
                    yield return Frames(1);
                }
                yield return Tap(Key.E);
                yield return Frames(25);
                if(crane && game.Craning && !game.CraneDriving)
                {
                    yield return Tap(Key.V);
                    yield return Frames(18);
                }
            }

            IEnumerator Drive(float seconds,params Key[] keys)
            {
                for(int i=0;seconds>0 && i<600;i++)
                {
                    Press(keys);
                    yield return Frames(1);
                    seconds-=Time.deltaTime;
                }
                Press();
                yield return Frames(2);
            }

            HomeSite Destination(HomeAnchor anchor)
            {
                var home=new HomeSite { Id=2,Owner=game.FreightPeer,Revision=1,Anchor=anchor };
                void Add(ushort key,HomeKind kind) => home.Parts.Add(key,new HomePart(key,kind));
                HomeShape.Next(HomeShape.Origin,0,out var north);
                foreach(var cell in new[]{HomeShape.Origin,north})
                {
                    Add(cell,HomeKind.Deck);
                    Add((ushort)(cell+(1<<10)),HomeKind.Roof);
                    foreach(int side in new[]{1,3,cell==north?0:2}) Add(HomeShape.Edge(cell,side,HomeShape.Ground),HomeKind.Wall);
                }
                return home;
            }

            OceanWorld.World=2;
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            if(delivery)
            {
                float best=0;
                double day=0;
                for(int i=0;i<120;i++)
                {
                    double time=i*SolarSystem.DayOf(OceanWorld.World)/120;
                    var sun=SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,time);
                    float light=sun.Visibility*Vector3.Dot(sun.Direction,game.Rotation*new Vector3(.55f,.55f,-.63f));
                    if(sun.Direction.y>.2f && light>best) (day,best)=(time,light);
                }
                BinarySystem.Reset(day);
            }
            else if(greenhouse)
                for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/2000)
                {
                    var sun=SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,t);
                    if(sun.Direction.y<.25f || sun.Visibility<.99f) continue;
                    BinarySystem.Reset(t);
                    break;
                }
            yield return Frames(90);
            if(!Good(game.FreightLanded && heron.Parked && game.Power.Live && !game.EngineOn,"initial state")) yield break;
            yield return Approach(true);
            if(!Good(game.CraneDriving && game.CraneSeen && game.Hands.Context==Ctx.Crane,"taking crane control")) yield break;
            if(delivery)
            {
                var frame=(HeronCrane)game.Cargo.Controller;
                float emptyMass=game.Mass.CargoKg;
                var anchor=new HomeAnchor { World=OceanWorld.World, Heading=game.Rotation.eulerAngles.y,
                    East=game.Latitude*OceanWorld.Radius, North=game.SurfaceAngle*OceanWorld.Radius, Level=game.Local.Position.y };
                game.Cargo.House=new RoofLoad { Site=1, Anchor=anchor, State=Greenhouse.Closed };
                yield return Frames(60);
                // The aft pins almost meet, but the far pair miss until he turns.
                anchor.Heading=Mathf.Repeat(game.Rotation.eulerAngles.y+.49f,360);
                var offset=game.Rotation*(frame.RoofCentre-Vector3.right*.025f)+Vector3.up*(.42f-heron.Plan.load.roof.y)
                    -Quaternion.Euler(0,anchor.Heading,0)*new Vector3(3,0,1.5f);
                anchor.East=game.Latitude*OceanWorld.Radius+offset.x;
                anchor.North=game.SurfaceAngle*OceanWorld.Radius+offset.z;
                anchor.Level=game.Local.Position.y+offset.y;
                var home=Destination(anchor);
                var homes=game.Home.Ledger;
                homes.Adopt(home,game.Home);
                yield return Frames(40);
                Debug.Log($"LOOK delivery {game.Prompt} roof {frame.RoofCentre:F3} local {game.Home.Into(home,frame.RoofCentre):F4}");
                yield return Drive(.5f,Key.F);
                if(!Good(home.Revision==1 && rig["jaws"]==0 && rig["pins"]==1 && game.Prompt.Contains("Align"),"skewed delivery")) yield break;
                yield return Drive(.35f,Key.RightArrow);
                Debug.Log($"LOOK turned {game.Prompt}, yaw {frame.Pose.Turn}, local {game.Home.Into(home,frame.RoofCentre):F4}");
                var blocker=new GameObject("Occupied footprint");
                blocker.transform.position=frame.RoofCentre-Vector3.up*2;
                blocker.AddComponent<BoxCollider>();
                Physics.SyncTransforms();
                yield return Drive(.5f,Key.F);
                UnityEngine.Object.DestroyImmediate(blocker);
                if(!Good(home.Revision==1 && rig["jaws"]==0 && rig["pins"]==1 && game.Prompt.Contains("Clear the footprint") && game.Mass.CargoKg==emptyMass+5000,"occupied delivery")) yield break;
                yield return Frames(3);
                Debug.Log($"LOOK corrected {game.Prompt} turn {frame.Pose.Turn}");
                if(!Good(game.Prompt.Contains("Set down"),"manual alignment")) yield break;
                var skew=frame.Pose;
                skew.Turn=0;
                frame.Settle(skew);
                yield return FilmLift(delivery:true);
                var doors=game.Home.Of(home).Doors;
                if(!Good(home.Revision==2 && home.Stock==75 && home.Parts.Count==18 && home.Rooms.Count==2 &&
                    doors.Count==1 && game.Mass.CargoKg==emptyMass && rig["pins"]==0,"touchdown")) yield break;
                var door=doors[0];
                home.Air.Set(door.Inner,100,90);
                home.Air.Set(door.Outer,20,10);
                if(!Good(door.Inner!=door.Outer && door.Inner!=HomeAir.Outdoors && door.Outer!=HomeAir.Outdoors &&
                    homes.Commit(new HomeEdit { Site=home.Id,Peer=home.Owner,Key=door.Key,Action=HomeAction.SetState,
                        Revision=home.Revision,State=HomePart.Open },game.Home,out _)==HomeRefusal.None,"interior door")) yield break;
                yield return Drive(6,Key.Space);
                if(!Good(door.Aperture==1 && home.Air.Of(door.Outer).Pressure>20 && heron.Parked,"open passage and stow")) yield break;
                var copy=new HomeLedger();
                HomeRecord.Restore(HomeRecord.Capture(homes,home.Owner),copy,home.Owner,game.Home);
                var restored=copy.Find(home.Id);
                if(!Good(restored!=null && restored.Rooms.Count==2 && restored.Parts.Count==18 &&
                    restored.Parts[door.Key].Is(HomePart.Open) && restored.Stock==75,"reload delivery")) yield break;
                Debug.Log("LOOK delivery refused skew and obstacle, joined, 5000 kg off, 75 kg returned, open passage, stowed, restored");
                yield break;
            }
            var crane=(HeronCrane)game.Cargo.Controller;
            int peer=game.FreightPeer;
            HomeSite Source()
            {
                var padAt=game.Rotation*(crane.RoofCentre+new Vector3(1.6f,-heron.Plan.load.roof.y,0));
                var site=new HomeSite { Id=1, Owner=peer, Revision=1, Anchor=new HomeAnchor {
                    World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+padAt.x,
                    North=game.SurfaceAngle*OceanWorld.Radius+padAt.z, Level=game.Local.Position.y+padAt.y,
                    Heading=game.Rotation.eulerAngles.y } };
                site.Fittings.Add(1,new HomeFitting { Id=1,Kind=HomeKind.Pad,Mount=HomeMount.Ground });
                site.Pads.Add(1,new PadWork { Lift=100,Laid=ushort.MaxValue });
                var house=new HomeFitting { Id=2,Kind=HomeKind.Greenhouse,Mount=HomeMount.Ground,State=Greenhouse.Closed };
                house.Set(new(-1.5f,.1f,0),0);
                site.Fittings.Add(2,house);
                game.Home.Ledger.Adopt(site,game.Home);
                return site;
            }

            IEnumerator Trip()
            {
                var source=Source();
                var start=LandingSite.Current;
                // Pick level ground ahead, beyond the source's last visible tile.
                LandingSite field=default;
                for(int z=2140;z<5000 && !field.Valid;z+=8)
                for(int x=-240;x<=240;x+=8)
                {
                    int e=(int)start.East+x,n=(int)start.North+z;
                    float y=OceanWorld.Height(e,n);
                    if(y<3 || !LandingSite.Survey(OceanWorld.World,e,n,y,out var land,out float relief) ||
                        land.Normal.y<.99996f || relief>.09f) continue;
                    field=land;
                    break;
                }
                if(!Good(field.Valid,"no level field")) yield break;
                var roof=crane.RoofCentre;
                var home=Destination(new HomeAnchor { World=OceanWorld.World, East=field.East+roof.x-3,
                    North=field.North+roof.z-1.5f, Level=field.Deck+.42f });
                game.Home.Ledger.Adopt(home,game.Home);
                yield return Frames(60);
                float tare=game.Mass.CargoKg;
                yield return Drive(16,Key.F);
                yield return Drive(9,Key.Space);
                var load=game.Cargo.House;
                bool Loaded() => load.Equals(game.Cargo.House) && source.Fittings.Count==1 && source.Fittings.ContainsKey(1)
                    && game.Mass.CargoKg==tare+Greenhouse.LoadKg && rig["pins"]==1;
                Debug.Log($"LOOK trip pickup {source.Id} to {home.Id}, mass {tare} to {game.Mass.CargoKg}, field {field.East},{field.North} deck {field.Deck}");
                if(!Good(load.Site==source.Id && load.State==Greenhouse.Closed && Loaded() && heron.Parked,"pickup")) yield break;
                yield return Tap(Key.E);
                yield return Frames(18);
                yield return Approach(false);
                yield return Tap(Key.I);
                yield return Frames(90);
                if(!Good(game.EngineOn,"start")) yield break;
                Vector2 Gap() => FreightRoute.Offset(game,field.East,field.North);
                for(int i=0;i<450 && game.Local.Clearance<100;i++)
                {
                    Press(Key.Space);
                    yield return Frames(1);
                }
                Press();
                if(!Good(game.Hovering && Loaded(),"takeoff")) yield break;
                // Use the helm speed dial and pulse the translation keys near the edge.
                game.SetLimiter(Expedition.LimiterAt(90));
                // Finish the long slide before running up to cruise speed.
                for(int i=0;i<450 && Mathf.Abs(Gap().x)>25;i++)
                {
                    Press(Gap().x>0?Key.D:Key.A);
                    yield return Frames(1);
                }
                for(int i=0;i<3600 && game.Hovering;i++)
                {
                    var d=Gap();
                    var v=game.Local.Velocity;
                    float h=game.Local.Position.y-field.Deck;
                    if(i%150==0) Debug.Log($"LOOK trip gap {d:F2} height {h:F2} velocity {v:F2} heading {game.Rotation.eulerAngles:F2}");
                    if(!Good(Loaded(),"lost load in flight")) yield break;
                    if(d.y<170 && game.Limiter>0) game.SetLimiter(0);
                    var aim=d-new Vector2(v.x,v.z)*.32f;
                    float sink=Mathf.Clamp(h*.7f,1,16);
                    if(d.magnitude>150 && game.Local.Clearance<60) Press(Key.Space);
                    else if(d.y>18) Press(Key.W);
                    else if(Mathf.Abs(aim.x)>.08f) Press(aim.x>0?Key.D:Key.A);
                    else if(Mathf.Abs(aim.y)>.08f) Press(aim.y>0?Key.W:Key.S);
                    else if(v.y > -sink && Mathf.Abs(v.x)+Mathf.Abs(v.z)<.35f) Press(Key.C);
                    else Press();
                    yield return Frames(1);
                }
                Press();
                yield return Frames(60);
                Debug.Log($"LOOK trip landing gap {Gap():F3}, near {game.Home.Near.Count}, roof {game.Home.Into(home,crane.RoofCentre):F3}, landed {game.FreightLanded}, mass {game.Mass.CargoKg}");
                if(!Good(game.FreightLanded && Loaded() && game.Home.Near.Count==1 && game.Home.Near[0].Site==home,"landing")) yield break;
                if(game.EngineOn) yield return Tap(Key.I);
                yield return Frames(60);
                yield return Tap(Key.F);
                yield return Frames(25);
                yield return Approach(true);
                if(!Good(game.CraneDriving && Loaded(),"return to crane")) yield break;
                for(int i=0;i<450 && !game.Prompt.Contains("Set down");i++)
                {
                    var d=game.Home.Into(home,crane.RoofCentre)-new Vector3(3,0,1.5f);
                    if(Mathf.Abs(d.x)<.005f && Mathf.Abs(d.z)<.005f) break;
                    Press(Mathf.Abs(d.x)>Mathf.Abs(d.z)?(d.x>0?Key.A:Key.D):(d.z>0?Key.S:Key.W));
                    yield return Frames(1);
                }
                Press();
                yield return Frames(4);
                Debug.Log($"LOOK trip {game.Prompt} local {game.Home.Into(home,crane.RoofCentre):F3} source target {crane.RoofApproach}");
                if(!Good(!crane.RoofApproach && game.Prompt.Contains("Set down"),"destination pins")) yield break;
                yield return Drive(9,Key.F);
                var doors=game.Home.Of(home).Doors;
                if(!Good(home.Revision==2 && home.Rooms.Count==2 && home.Parts.Count==18 && home.Stock==75 &&
                    doors.Count==1 && source.Fittings.Count==1 && game.Cargo.House.State==0 &&
                    game.Mass.CargoKg==tare && rig["pins"]==0,"join")) yield break;
                var door=doors[0];
                if(!Good(door.Inner!=door.Outer && door.Inner!=HomeAir.Outdoors && door.Outer!=HomeAir.Outdoors &&
                    game.Home.Ledger.Commit(new HomeEdit { Site=home.Id,Peer=peer,Key=door.Key,Action=HomeAction.SetState,
                        Revision=home.Revision,State=HomePart.Open },game.Home,out _)==HomeRefusal.None,"door use")) yield break;
                yield return Drive(6,Key.Space);
                if(!Good(door.Aperture==1 && heron.Parked,"open passage")) yield break;
                Debug.Log($"LOOK trip OK pad only, {home.Rooms.Count} rooms, {home.Stock} kg returned, tare {tare}, door open");
            }

            if(trip)
            {
                yield return Trip();
                yield break;
            }
            yield return Drive(.25f,Key.LeftArrow);
            if(!Good(heron.Parked,"stowed slew interlock")) yield break;
            yield return Drive(.6f,Key.LeftCtrl);
            if(!Good(rig["jaws"]>0 && rig["jaws"]<1 && rig["lines"]==0,"paying out before release")) yield break;
            yield return Drive(4.4f,Key.LeftCtrl);
            if(!Good(rig["jaws"]==1 && rig["lines"]>1 && rig["pins"]==0,"lowering empty frame")) yield break;

            // The frame must stop short of a raised patch below the operator's view.
            var stop=new GameObject("Heron jog clearance check");
            try
            {
                float paid=rig["lines"];
                stop.transform.position=heron.transform.TransformPoint(heron.Plan.load.roof-Vector3.up*(paid+.20f));
                stop.AddComponent<BoxCollider>().size=new(.45f,.08f,.45f);
                Physics.SyncTransforms();
                yield return Drive(.5f,Key.LeftCtrl);
                float moved=rig["lines"]-paid;
                if(!Good(moved>0 && moved<=.061f,"clearance "+moved)) yield break;
            }
            finally { UnityEngine.Object.DestroyImmediate(stop); }

            yield return Drive(.7f,Key.A,Key.W,Key.RightArrow);
            float x=rig["trolley across"],z=rig["trolley along"],yaw=rig["slew"],down=rig["lines"];
            if(!Good(x<-.08f && z>.08f && yaw< -4,"bow-relative movement")) yield break;
            yield return Drive(.22f,Key.D,Key.S,Key.LeftArrow);
            if(!Good(rig["trolley across"]>x && rig["trolley along"]<z && rig["slew"]>yaw,"reverse controls")) yield break;
            // Drive the same channels through the real pad context, including both triggers.
            var pad=InputSystem.AddDevice<Gamepad>();
            void Push(GamepadState state)
            {
                InputSystem.QueueStateEvent(pad,state);
                InputSystem.Update();
            }
            try
            {
                x=rig["trolley across"];
                yaw=rig["slew"];
                for(int i=0;i<7;i++)
                {
                    Push(new GamepadState { leftStick=Vector2.left }.WithButton(GamepadButton.DpadRight));
                    yield return Frames(1);
                }
                if(!Good(rig["trolley across"]<x && rig["slew"]<yaw,"pad trolley and slew")) yield break;
                for(int i=0;i<5;i++) { Push(new GamepadState { leftTrigger=1 }); yield return Frames(1); }
                float lowered=rig["lines"];
                for(int i=0;i<5;i++) { Push(new GamepadState { rightTrigger=1 }); yield return Frames(1); }
                Push(default);
                yield return Frames(2);
                if(!Good(lowered>down && rig["lines"]<lowered,"pad payout and retrieval")) yield break;
                down=rig["lines"];
                // Return input to the keyboard before disconnecting the test pad.
                yield return Tap(Key.LeftShift);
            }
            finally { InputSystem.RemoveDevice(pad); }
            if(!film) yield return Settle("heron-jog");
            yield return Tap(Key.V);
            yield return Drive(.3f,Key.Space);
            if(!Good(!game.CraneDriving && game.Craning && rig["lines"]==down,"walk mode moved frame")) yield break;
            yield return Tap(Key.V);
            yield return Frames(14);
            yield return Tap(Key.E);
            yield return Frames(18);
            if(!Good(!game.CraneInHand && !game.CraneSeen,"returning control")) yield break;
            yield return Approach(false);
            if(!Good(game.Seat==Expedition.Station.Helm,"taking helm")) yield break;
            yield return Tap(Key.I);
            if(!Good(!game.EngineOn && game.Message.Contains("lifting frame"),"ignition interlock")) yield break;
            yield return Tap(Key.L);
            yield return Frames(12);
            if(!Good(game.GearDown && !game.Jacking && rig["lines"]==down,"gear interlock")) yield break;
            yield return Tap(Key.F);
            yield return Frames(25);
            yield return Approach(true);
            yield return Drive(8f,Key.Space);
            if(!Good(heron.Parked && rig["pins"]==0,"stow")) yield break;
            var ledger=game.Manifest;
            if(greenhouse)
            {
                var site=Source();
                var house=site.Fittings[2];
                yield return Frames(60);
                float tare=game.Mass.CargoKg;
                game.Home.Locate(site,out var origin,out var heading);
                Debug.Log($"LOOK greenhouse at {origin+heading*house.Position:F3}, frame {crane.RoofCentre:F3} up {heading*Vector3.up:F4}, prompt {game.Prompt}");
                yield return Drive(2.5f,Key.A);
                yield return Drive(.4f,Key.F);
                if(!Good(site.Fittings.Count==2 && game.Mass.CargoKg==tare && rig["pins"]==0,"missed roof")) yield break;
                yield return Drive(3,Key.Space);
                yield return Drive(2.1f,Key.F);
                yield return FilmLift(true);
                Debug.Log($"LOOK roof after trigger {game.Prompt}, {crane.RoofCentre:F3}, pins {rig["pins"]}, mass {game.Mass.CargoKg}");
                yield return Drive(9,Key.Space);
                if(!Good(site.Fittings.Count==1 && game.Mass.CargoKg==tare+5000 && rig["pins"]==1 && heron.Parked,"roof stow")) yield break;
                var saved=JsonUtility.ToJson(VesselRecord.Capture(game));
                game.Cargo.House=default;
                yield return Frames(3);
                JsonUtility.FromJson<VesselRecord>(saved).Restore(game);
                yield return Frames(8);
                if(!Good(game.Mass.CargoKg==tare+5000 && heron.Parked && site.Fittings.Count==1,"roof reload")) yield break;
                var obstacle=new GameObject("Occupied paving");
                obstacle.transform.position=crane.RoofCentre-Vector3.up*2;
                obstacle.AddComponent<BoxCollider>();
                Physics.SyncTransforms();
                yield return Drive(.5f,Key.F);
                UnityEngine.Object.DestroyImmediate(obstacle);
                if(!Good(site.Fittings.Count==1 && heron.Parked,"occupied pad")) yield break;
                yield return Drive(8,Key.F);
                if(!Good(site.Fittings.Count==2 && Greenhouse.Pickup(site,2,out _) && game.Mass.CargoKg==tare && rig["pins"]==0,"roof return")) yield break;
                yield return Drive(16,Key.F);
                if(!Good(heron.Parked && site.Fittings.Count==1 && game.Mass.CargoKg==tare+5000,"second lift")) yield break;
                yield return Tap(Key.E);
                yield return Frames(18);
                yield return Approach(false);
                yield return Tap(Key.I);
                yield return Frames(90);
                yield return Drive(5,Key.Space);
                if(!Good(game.EngineOn && game.Local.Clearance>5 && heron.Parked && game.Mass.CargoKg==tare+5000,"greenhouse flight")) yield break;
                Debug.Log($"LOOK greenhouse missed, lifted 5000 kg, restored, blocked, returned, lifted and flown {game.Local.Clearance:F1} m");
                yield break;
            }
            var target=crane.Case().position+new Vector3(.12f,0,-.11f);
            if(!Good(Physics.Raycast(target,Vector3.down,out var floor,4) && ledger.Box(peer),"ground and box")) yield break;
            var box=ledger.CarriedBy(peer);
            var spot=Perch.Capture(game,floor.point+floor.normal*LeftCases.Stoop,Quaternion.Euler(0,12,0));
            if(!Good(box.Take(ItemStack.Of(Inventory.Tool.Ore,10))==10 &&
                ledger.Act(game,box.Slot,FreightAction.SetDown,peer,-1,spot,default),"setting ore box down")) yield break;
            yield return Frames(12);
            float empty=game.Mass.CargoKg, rating=heron.Plan.load.kg;
            try
            {
                heron.Plan.load.kg=box.Kilograms-.1f;
                yield return Drive(.25f,Key.F);
                if(!Good(box.OnGround && heron.Parked && game.Prompt.Contains("heavy"),"overweight refusal")) yield break;
            }
            finally { heron.Plan.load.kg=rating; }
            if(!Good(!Expedition.FrameRated(box.Kilograms,rating,game.Hull.LoadKg,game.Hull.LoadKg),"ship rating")) yield break;

            // Follow the trigger from approach through contact and the first metre of lift.
            yield return Drive(7,Key.F);
            if(!Good(box.OnGround && rig["lines"]>1,"approach")) yield break;
            if(film) yield return FilmLift();
            else yield return Drive(103f/30,Key.F);
            if(!Good(ledger.Hoisted==box && game.Mass.CargoKg==empty+box.Kilograms && rig["pins"]==1,"taking weight")) yield break;
            yield return Drive(.8f,Key.A);
            var deployed=crane.Pose;
            string vessel=JsonUtility.ToJson(VesselRecord.Capture(game)), freight=JsonUtility.ToJson(box);
            if(!Good(ledger.Restore(System.Array.Empty<Shipment>(),ledger.Credits),"clear")) yield break;
            game.Cargo.Restore(default(CranePose));
            yield return Frames(3);
            if(!Good(heron.Parked && !heron.Slung && ledger.Restore(new[]{JsonUtility.FromJson<Shipment>(freight)},ledger.Credits),"restore box")) yield break;
            JsonUtility.FromJson<VesselRecord>(vessel).Restore(game);
            yield return Frames(5);
            box=ledger.Hoisted;
            if(!Good(box!=null && heron.Slung && deployed.Same(crane.Pose) && game.Mass.CargoKg==empty+box.Kilograms,"restore loaded frame")) yield break;
            var obstruction=new GameObject("Blocked set-down");
            try
            {
                obstruction.transform.position=crane.Case().position-Vector3.up*.32f;
                obstruction.AddComponent<BoxCollider>().size=new(.5f,.12f,.5f);
                Physics.SyncTransforms();
                yield return Drive(.5f,Key.F);
                if(!Good(ledger.Hoisted==box && deployed.Same(crane.Pose),"blocked release")) yield break;
                yield return Drive(.5f,Key.LeftCtrl);
                if(!Good(ledger.Hoisted==box && crane.Pose.Drop-deployed.Drop<.09f,"blocked descent")) yield break;
            }
            finally { UnityEngine.Object.DestroyImmediate(obstruction); }
            yield return Drive(5,Key.F);
            if(!Good(box.OnGround && game.Mass.CargoKg==empty && rig["pins"]==0 && box.Spot.Locate(game,out var landed) &&
                Mathf.Abs(landed.position.x-target.x)>.1f,"delivery")) yield break;
            yield return Drive(12,Key.F);
            if(!Good(ledger.Hoisted==box && heron.Parked && game.Mass.CargoKg==empty+box.Kilograms,"loaded stow")) yield break;
            Debug.Log($"LOOK Heron {box.Kilograms} kg carried, saved at {deployed.Drop:F3} m, {deployed.Turn:F2} degrees, blocked release and descent, delivered and retrieved");
            yield return Tap(Key.E);
            yield return Frames(18);
            yield return Approach(false);
            yield return Tap(Key.I);
            yield return Frames(90);
            yield return Drive(5,Key.Space);
            if(!Good(game.EngineOn && game.Local.Clearance>5 && ledger.Hoisted==box && heron.Parked,"liftoff")) yield break;
            Debug.Log($"LOOK Heron jog OK, {down:F2} m payout, trolley {x:F2} / {z:F2} m, {yaw:F1} degrees, ignition and gear blocked, stowed flight {game.Local.Clearance:F1} m");
        }

        static IEnumerator FilmLift(bool roof=false,bool delivery=false)
        {
            float dt=Time.captureDeltaTime, volume=AudioListener.volume;
            Time.captureDeltaTime=1f/30;
            using var film=File.Create(Path.Combine(Folder,"lift-film.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"lift-audio.txt")));
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            var outside=roof ? new RenderTexture(1280,720,24) : null;
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            try
            {
                Debug.Log($"LOOK lift audio {AudioSettings.outputSampleRate}");
                for(int i=0;i<(delivery?195:roof?315:103);i++)
                {
                    if(!delivery || i>=54) Press(Key.F);
                    else if(i>=24 && i<35) Press(Key.RightArrow);
                    else Press();
                    yield return Frames(1);
                    if(recording)
                    {
                        int count=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                        if(count>0 && AudioRenderer.Render(buffer))
                            foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    }
                    if(!roof) Grab(image);
                    else
                    {
                        var lens=game.eyes;
                        var prior=(lens.transform.position,lens.transform.rotation,lens.fieldOfView,lens.cullingMask,lens.nearClipPlane,RenderTexture.active);
                        var eye=new Vector3(4.1f,1.18f,-9.4f);
                        lens.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(new Vector3(0,2.44f,-2.1f)-eye));
                        lens.fieldOfView=43;
                        lens.nearClipPlane=1.25f;
                        lens.cullingMask=Physics.DefaultRaycastLayers & ~(1<<5);
                        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(lens,
                            new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination=outside });
                        RenderTexture.active=outside;
                        image.ReadPixels(new Rect(0,0,1280,720),0,0);
                        (lens.transform.position,lens.transform.rotation,lens.fieldOfView,lens.cullingMask,lens.nearClipPlane,RenderTexture.active)=prior;
                    }
                    var jpg=image.EncodeToJPG(90);
                    film.Write(jpg,0,jpg.Length);
                }
            }
            finally
            {
                Press();
                if(recording) AudioRenderer.Stop();
                AudioListener.volume=volume;
                Time.captureDeltaTime=dt;
                if(outside) UnityEngine.Object.Destroy(outside);
                UnityEngine.Object.Destroy(image);
            }
            yield return Frames(3);
        }
    }
}
