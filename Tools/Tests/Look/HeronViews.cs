using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // HELIOPAUSE_SHIP=Heron HELIOPAUSE_LOOK_VIEWS=heron. Run before the outdoor views move the pilot.
        // Pick individual groups with heron-day,heron-cabin,heron-bunk,heron-rig,heron-lock,heron-flight.
        // Extras: heron-walk crosses the gangway in both directions. heron-kneel lowers the hull on its
        // legs. heron-extend also cuts a shallow trench under the gangway before raising the hull.
        // heron-light tries the room switches. heron-boards reads the three displays at the crane seat.
        // heron-peer takes the walk and checks a second ship from ashore, without a network session.
        // heron-low walks ashore after kneeling, heron-rain drives rain through an open lock.
        // heron-trip walks out and back and flies and lands, keeping only the exterior and cab views.
        static class HeronViews
        {
            static ChannelRig Rig => game.Model.Rig.Works;
            static Vector3 Feet => game.transform.position;
            static bool Trip => Only=="heron-trip";
            static bool Asked(string group) => Wanted("heron") || Wanted("heron-"+group) ||
                Trip && group is "cabin" or "bunk" or "flight";

            static bool Check(bool ok,string what)
            {
                if(ok) return true;
                failed=true;
                Debug.LogError($"LOOK Heron {what} at {Feet:F3}, seat {game.Seat}, room {game.AirRoom}, outside {game.Outside}, prompt '{game.Prompt}' / '{game.Target}'");
                return false;
            }

            internal static IEnumerator Run()
            {
                foreach(var group in Only.Split(','))
                    if(group is not ("heron" or "heron-trip" or "heron-day" or "heron-cabin" or "heron-bunk" or "heron-rig" or "heron-lock" or "heron-walk" or "heron-kneel" or "heron-extend" or "heron-flight" or "heron-light" or "heron-boards" or "heron-peer" or "heron-low" or "heron-rain"))
                        throw new ArgumentException("Unknown Heron view group "+group);
                if(game.Hull!=ShipType.Heron || game.Model?.Rig?.Works?.Plan is not HeronPlan)
                    throw new InvalidOperationException("Use HELIOPAUSE_SHIP=Heron with the Heron rig.");
                if(!Check(game.Seat==Expedition.Station.Walking && game.Feet.Grounded && !game.Outside && game.AirRoom==ShipAir.Room.Cabin &&
                    Vector3.Distance(Feet,game.Hull.Deck.Spawn)<.15f,"failed cabin spawn")) yield break;
                Debug.Log($"LOOK Heron spawn {Feet:F3}, pressure {game.Atmosphere.Pressure(ShipAir.Room.Cabin):F1} kPa");

                OceanWorld.World=2;
                game.Local.Park(LandingSite.Find(1));
                game.StopTurn(LandingSite.Current.Pose);
                // Keep the same footing and put the sun over the starboard bow.
                double daylight=0;
                float best=0;
                for(int i=0;i<120;i++)
                {
                    double time=i*SolarSystem.DayOf(2)/120;
                    var sun=SolarSystem.Surface(2,game.Latitude,game.SurfaceAngle,game.Local.Position.y,time);
                    float light=sun.Visibility*Vector3.Dot(sun.Direction,new(.65f,.48f,.59f));
                    if(light>best) (best,daylight)=(light,time);
                }
                BinarySystem.Reset(daylight);
                yield return Frames(90);
                if(!Check(OceanWorld.World==2 && game.FreightLanded && !game.Outside && game.Feet.Grounded,"failed to park on Lumen")) yield break;
                Debug.Log($"LOOK Heron on Lumen at {game.Local.Position:F2}, clock {daylight:F0}, sunlight {-RenderSettings.sun.transform.forward:F2}");
                if(Trip || Asked("day") || Wanted("heron-cabin"))
                {
                    yield return Outside("heron-parked",new(20,2.2f,23),new(0,3.3f,0),35);
                    yield return Outside("heron-bow",new(12,6.45f,25),new(.4f,3.8f,1.9f),32);
                    yield return Outside("heron-stern",new(22,9,-20),new(0,3.6f,-1.2f),34);
                }
                if(Asked("cabin"))
                {
                    yield return Walk(-.14f,7.93f);
                    Face(0,13);
                    yield return Frames(6);
                    yield return Still("heron-cabin",game.eyes.transform.position,new(-.1f,3.30f,11.4f),Vector3.up,68);
                    yield return Walk(-.08f,10.14f);
                    Face(217,18);
                    yield return Frames(6);
                    if(!Trip) yield return Still("heron-bench",game.eyes.transform.position,new(-1.12f,3.45f,8.39f),Vector3.up,70);
                }
                if(Asked("rig")) yield return Hoist();
                if(Wanted("heron-light")) yield return Lights();
                if(Asked("bunk")) yield return Rooms();
                if(Asked("bunk") || Wanted("heron-boards")) yield return Crane();
                bool ashore=Trip || Wanted("heron-walk") || Wanted("heron-peer");
                if(Wanted("heron-low"))
                {
                    yield return Lower();
                    ashore=true;
                }
                if(Asked("lock") || ashore || Wanted("heron-rain")) yield return Lock(ashore);
                if(Asked("flight") || Wanted("heron-kneel") || Wanted("heron-extend")) yield return Pilot();
            }

            static IEnumerator Outside(string label,Vector3 eye,Vector3 aim,float fov)
            {
                if(Trip && label!="heron-parked") yield break;
                game.Feet.ShowHelmet(true);
                try { yield return Still(label,eye,aim,Vector3.up,fov); }
                finally { game.Feet.ShowHelmet(game.Exterior); }
            }

            static IEnumerator Use(Vector3 where,string field=null)
            {
                for(int i=0;i<4;i++) { Look(where); yield return Frames(1); }
                var eye=game.eyes.transform;
                Physics.Raycast(eye.position,eye.forward,out var hit,3.1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                Debug.Log($"LOOK Heron E at {Feet:F2} toward {where:F2}, hit {hit.collider?.name}, '{game.Prompt}' / '{game.Target}'");
                Check(game.Prompt.Length>0 || !string.IsNullOrEmpty(game.Target),"no control in reach at "+where);
                if(field!=null && !Check(game.systems.Board.Target(new Ray(eye.position,eye.forward))==field,"missed "+field+" at "+where)) yield break;
                yield return Tap(Key.E);
            }

            // Steer the real controller. Stop short to leave room for the last stride.
            static IEnumerator Walk(float x,float z)
            {
                var to=new Vector3(x,0,z);
                for(int i=0;i<120;i++)
                {
                    var d=Vector3.ProjectOnPlane(to-Feet,Vector3.up);
                    // Shore pace is 2.65 m/s on the shallow gangway. Brake sooner than in the cab.
                    if(d.magnitude<(Wanted("heron-low") && game.Outside ? .32f : .11f)) break;
                    Face(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,8);
                    Press(Key.W);
                    yield return Frames(1);
                }
                Press();
                yield return Frames(15);
                Check(Vector3.ProjectOnPlane(to-Feet,Vector3.up).magnitude<.25f && game.Feet.Grounded,$"could not walk to ({x}, {z})");
            }

            static IEnumerator Lights()
            {
                // Aim at the jamb, independently of where the model put its switches.
                IEnumerator TryLamp(Vector3 at,string field,string circuit,int count)
                {
                    bool room=field==TouchBoard.Room;
                    if(!Check(game.systems.Board.On(field),field+" not live on boarding")) yield break;
                    int presses=room ? 3 : 2;
                    for(int i=1;i<=presses;i++)
                    {
                        yield return Use(at,field);
                        yield return Frames(8);
                        bool full=i==presses, night=room && i==2;
                        Check(game.systems.Board.On(field)==full && game.systems.IsOn("Night")==night,field+" switch, press "+i);
                        int seen=0;
                        foreach(var (light,fitting) in game.Model.Works.Lights)
                            if(fitting.circuit==circuit)
                            {
                                seen++;
                                Check(light && light.enabled==(full || night),field+" lamp, press "+i);
                            }
                        Check(seen==count,$"{field} has {seen} lamps, expected {count}");
                    }
                    Debug.Log($"LOOK Heron {field} at {at:F3}, {presses} presses, {count} fittings");
                }
                if(!Check(game.Power.Live && game.systems.Board!=null && !game.Exterior && game.Seat==Expedition.Station.Walking,"room switches need power and a free hand")) yield break;
                var first=Vector3.forward*(TouchPlate.Pitch*.5f);
                var cab=new Vector3(.46f,3.90f,9.24f);
                var store=new Vector3(.48f,3.90f,8.36f);
                var entry=new Vector3(1.25f,3.90f,10.46f);
                var plates=game.Model.Rig.Plan.touchPlates;
                bool Mounted(Vector3 at,Vector3 facing,int fields) => Array.Exists(plates,p=>
                    Vector3.Distance(p.center,at)<.001f && Vector3.Dot(p.normal,facing)>.999f && p.fields.Length==fields);
                if(!Check(plates is { Length:3 } && Mounted(cab,Vector3.left,2) && Mounted(store,Vector3.left,2) &&
                    Mounted(entry,Vector3.back,1),"expected two double switches in the aisle and one in the lock")) yield break;
                yield return Walk(-.27f,cab.z);
                yield return TryLamp(cab+first,TouchBoard.Room,"cab",4);
                yield return TryLamp(cab-first,"Chart","bench",3);
                yield return Walk(-.27f,store.z);
                yield return TryLamp(store+first,"Washroom","store",1);
                yield return TryLamp(store-first,"Reading","bunk",1);
                var inner=game.Model.Rig.Plan.Door("Lock door");
                yield return Walk(-.27f,inner.center.z);
                yield return Use(inner.center);
                yield return Frames(42);
                if(!Check(game.Bay.Door.Aperture==1,"could not reach lock switch")) yield break;
                yield return Walk(1.05f,inner.center.z);
                Check(game.AirRoom==ShipAir.Room.Engineering,"wrong side of lock switch");
                yield return TryLamp(entry,"Deck","lock",1);
                yield return Walk(-.27f,inner.center.z);
                yield return Use(inner.panels[0].position);
                yield return Frames(42);
                Check(game.Bay.Door.Aperture==0 && game.AirRoom==ShipAir.Room.Cabin,"return from lock switch");
            }

            static IEnumerator Rooms()
            {
                var aisle=game.Hull.Deck.BerthApproach;
                yield return Walk(aisle.x,aisle.z);
                var store=game.Model.Rig.Plan.Door("Store door");
                yield return Use(store.center);
                yield return Frames(42);
                if(Check(game.joinery.WetAperture==1 && Rig["store door"]==1,"store shut"))
                {
                    yield return Walk(-.12f,7.95f);
                    var shelf=new Vector3(1.055f,3.5f,7.805f);
                    Look(shelf);
                    yield return Frames(36);
                    Check(game.Prompt.Contains("Shelf"),"store open but suit closet out of reach");
                    Debug.Log($"LOOK Heron store '{game.Prompt}' / '{game.Target}'");
                    if(!Trip) yield return Still("heron-store",game.eyes.transform.position,shelf,Vector3.up,78);
                    yield return Walk(aisle.x,aisle.z);
                    yield return Use(store.panels[0].position);
                    yield return Frames(42);
                    Check(game.joinery.WetAperture==0 && Rig["store door"]==0,"store still open");
                }
                yield return Use(new(-.66f,3.85f,7.8f));
                yield return Frames(80);
                if(Check(game.Seat==Expedition.Station.Berth && !game.ChangingSeat && !game.Outside && game.AirRoom==ShipAir.Room.Cabin,"ladder to bunk"))
                {
                    if(!Trip) yield return Settle("heron-bunk");
                    yield return Tap(Key.E);
                    yield return Frames(80);
                    if(!Check(game.Seat==Expedition.Station.Walking && game.Feet.Grounded && Vector3.Distance(Feet,aisle)<.25f,"bunk exit")) yield break;
                }
            }

            static IEnumerator Crane()
            {
                yield return Walk(-.12f,7.95f);
                yield return Use(new(0,3,7.02f));
                yield return Frames(24);
                if(Check(game.Seat==Expedition.Station.Window && game.eyes.transform.forward.z<-.9f,"aft seat"))
                {
                    if(!Trip) yield return Settle("heron-crane");
                    if(Wanted("heron-boards")) yield return Boards();
                    yield return Tap(Key.E);
                    yield return Frames(24);
                    Check(game.Seat==Expedition.Station.Walking && game.Feet.Grounded,"aft seat exit");
                }
            }

            static IEnumerator Boards()
            {
                var rig=game.Model.Rig;
                if(!Check(!game.Exterior && game.systems.IsOn("Instruments") && game.Hull.Boards.Length==3,"expected three live crane screens")) yield break;
                foreach(var (name,page) in game.Hull.Boards)
                {
                    var glass=rig.Plan.Find(rig.Plan.screens,s=>s.name==name,name);
                    var panel=rig.Body(glass.body).Find(name);
                    if(!Check(panel && panel.gameObject.activeInHierarchy && panel.GetComponent<MeshRenderer>() is { enabled:true } &&
                        panel.GetComponent<MeshFilter>()?.sharedMesh is { vertexCount:>0 },"blank "+name)) continue;
                    var center=glass.center+glass.normal*.004f;
                    if(!Check(Vector3.Distance(center,panel.position)<.001f && Vector3.Dot(-panel.forward,glass.normal)>.999f,name+" displaced from glass")) continue;
                    for(int i=0;i<4;i++) { Look(center); yield return Frames(1); }
                    var eyes=game.eyes.transform;
                    Check(game.Seat==Expedition.Station.Window && Vector3.Dot(eyes.forward,(center-eyes.position).normalized)>.999f,"cannot look at "+name+" from seat");
                    float fov=2*Mathf.Rad2Deg*Mathf.Atan(Mathf.Max(glass.height,glass.width/game.eyes.aspect)*.65f/.35f);
                    yield return Still("heron-board-"+page,glass.center+.35f*glass.normal,glass.center,glass.up,fov);
                }
            }

            // Exercise the drawing's mechanical orders without claiming a load is attached.
            static IEnumerator Hoist()
            {
                IEnumerator Order(string name)
                {
                    Rig.Begin(name);
                    for(int i=0;i<240 && Rig.Working;i++) yield return Frames(1);
                    if(Check(!Rig.Working,"stuck on "+name))
                        Debug.Log($"LOOK Heron {name}, lines {Rig["lines"]:F2} m, trolley {Rig["trolley across"]:F2} m, pins {Rig["pins"]:F2}");
                }
                yield return Order("take");
                var block=Rig.At("Hoist block");
                var start=block.position;
                Check(Rig["lines"]==1 && Rig["jaws"]==1 && Rig.Send("trolley across",.35f,.35f) &&
                    Vector3.Distance(block.position,start+Vector3.right*.35f)<.001f,"trolley did not carry the block");
                yield return Outside("heron-trolley",new(6.2f,2.1f,.8f),new(.35f,4,-2.1f),51);
                yield return Order("lock");
                var pin=Rig.At("Pin 1");
                var held=pin.position;
                Check(Rig["pins"]==1,"pins unlocked");
                yield return Order("let go");
                Check(Rig["pins"]==0 && Vector3.Distance(pin.position,held+Vector3.up*.12f)<.001f,"pin did not release");
                yield return Order("stow");
                Check(Rig["lines"]==0 && Rig["jaws"]==0 && Rig["trolley across"]==0,"frame did not stow");
            }

            static IEnumerator Lower()
            {
                var deck=game.Hull.Deck;
                yield return Walk(deck.HelmExit.x,deck.HelmExit.z);
                yield return Use(deck.Helm+Vector3.up*.95f);
                yield return Frames(30);
                if(!Check(game.Seat==Expedition.Station.Helm,"taking helm to lower")) yield break;
                yield return Tap(Key.L);
                for(int i=0;i<510 && (game.GearDown || game.Jacking || !game.Local.Settled || !game.steps.Ready);i++) yield return Frames(1);
                Check(!game.GearDown && Rig["gangway"] is >=10 and <35,"did not kneel");
                yield return Tap(Key.F);
                yield return Frames(30);
                Check(game.Seat==Expedition.Station.Walking && !game.Outside,"leaving helm while kneeling");
            }

            static void Rain(bool open)
            {
                var rain=game.weather.Contact;
                bool active=rain.enabled;
                int wet=rain.IngressCount,deck=rain.DeckHits,drips=rain.SillDrips;
                rain.enabled=true;
                try
                {
                    rain.SetFlow(Vector3.down,new(-8,-15,0));
                    for(int i=0;i<36;i++) rain.SimulateDrops(1f/30);
                    wet=rain.IngressCount-wet;
                    deck=rain.DeckHits-deck;
                    drips=rain.SillDrips-drips;
                    Debug.Log($"LOOK Heron rain lock open {open}, ingress {wet}, deck {deck}, sill {drips}");
                    Check(open ? wet>0 && deck>0 : wet==0 && deck==0 && drips==0,"hatch rain");
                }
                finally { rain.enabled=active; }
            }

            static IEnumerator Lock(bool ashore)
            {
                var steps=game.steps;
                var inner=game.Model.Rig.Plan.Door("Lock door");
                var outer=game.Model.Rig.Plan.Door("Door");
                var bay=game.Bay.Door;
                var air=game.Atmosphere;
                yield return Walk(-.27f,inner.center.z);
                for(int i=0;i<420 && !steps.Ready;i++) yield return Frames(1);
                if(!Check(steps.Ready,"gangway not ready, "+steps.HatchHint)) yield break;
                yield return Tap(Key.B);
                for(int i=0;i<420 && !steps.Stowed;i++) yield return Frames(1);
                Check(steps.Stowed && Rig["gangway"]==-90 && Rig["gangway end"]==0,"gangway did not fold");
                yield return Outside("heron-folded",new(6.4f,2.3f,13.4f),new(1.78f,3.42f,9.7f),49);
                yield return Tap(Key.B);
                for(int i=0;i<420 && !steps.Ready;i++) yield return Frames(1);
                if(!Check(steps.Ready && Rig["gangway"] is >=10 and <=66 && Rig.Refusal("door",1)==null,"gangway deployment, "+steps.HatchHint)) yield break;
                Debug.Log($"LOOK Heron gangway {Rig["gangway"]:F2} degrees, {Rig["gangway end"]:F2} m extension, toe {steps.RampTip:F2}");

                yield return Use(inner.center);
                yield return Frames(42);
                if(!Check(bay.Aperture==1 && Rig["lock door"]==1,"inner door did not open")) yield break;
                if(!Trip) yield return Still("heron-lock",game.eyes.transform.position,new(1.28f,3.47f,9.75f),Vector3.up,83);
                yield return Walk(1.05f,inner.center.z);
                if(!Check(!game.Outside && game.AirRoom==ShipAir.Room.Engineering,"entering lock")) yield break;
                yield return Use(outer.center);
                yield return Frames(5);
                Check(!game.SideHatchOpen && Rig["door"]==0 && bay.Aperture==1,"outer opened with inner ajar");
                yield return Use(inner.panels[1].position);
                yield return Frames(42);
                if(!Check(bay.Aperture==0 && Rig["lock door"]==0,"inner did not seal")) yield break;
                float cabin=air.Pressure(ShipAir.Room.Cabin);
                yield return Use(outer.center);
                yield return Frames(65);
                if(!Check(game.HatchAperture==1 && Rig["door"]==1,"outer did not open")) yield break;
                yield return Use(inner.center);
                yield return Frames(8);
                Check(!bay.Open && bay.Aperture==0 && Rig["lock door"]==0 && game.HatchAperture==1,"inner opened with outer ajar");
                Check(air.Exposed(ShipAir.Room.Engineering) && !air.Exposed(ShipAir.Room.Cabin) &&
                    Mathf.Abs(cabin-air.Pressure(ShipAir.Room.Cabin))<.1f,"lock vented the cab");
                Debug.Log($"LOOK Heron hatch open, lock {air.Pressure(ShipAir.Room.Engineering):F1} kPa, cabin {air.Pressure(ShipAir.Room.Cabin):F1} kPa");
                if(Wanted("heron-rain")) Rain(true);
                yield return Outside("heron-gangway",new(5.65f,1.6f,13.5f),new(2.55f,2.24f,9.68f),59);
                if(ashore)
                {
                    var toe=steps.RampTip;
                    yield return Walk(toe.x+.4f,toe.z);
                    yield return Frames(48);
                    if(!Check(game.Outside && !game.SideHatchOpen,"failed to disembark and seal")) yield break;
                    Look(outer.center);
                    if(!Trip) yield return Settle("heron-ashore");
                    if(Wanted("heron-low")) yield return Walk(3.10f,toe.z);
                    if(Wanted("heron-peer")) Peer();
                    yield return Use(outer.center);
                    yield return Frames(65);
                    if(!Check(game.HatchAperture==1,"outer door from ashore")) yield break;
                    yield return Walk(1.05f,inner.center.z);
                }
                else yield return Use(outer.center);
                yield return Frames(65);
                if(!Check(!game.Outside && !game.SideHatchOpen && Rig["door"]==0 && !air.Exposed(ShipAir.Room.Engineering),"outer did not seal")) yield break;
                if(Wanted("heron-rain")) Rain(false);
                yield return Use(inner.center);
                yield return Frames(42);
                if(!Check(bay.Aperture==1,"inner did not reopen")) yield break;
                yield return Walk(-.27f,inner.center.z);
                yield return Use(inner.panels[0].position);
                yield return Frames(42);
                Check(bay.Aperture==0 && !game.Outside && game.AirRoom==ShipAir.Room.Cabin,"return to cabin");
            }

            static void Peer()
            {
                // Drive the same two halves of a received pose while the local walker stays put.
                using var peer=new CrewShip(game);
                var plan=game.Model.Rig.Plan;
                var stair=plan.stair;
                var at=game.eyes.transform.position;
                at.y=0;
                float home=Rig["gangway"];
                const float dt=1f/30;
                void Show(float metres,float ramp,float hatch=0,float inner=0)
                {
                    var frame=new CrewFrame { World=OceanWorld.World,Rotation=Quaternion.identity,Gear=true,Landed=true,
                        Door=hatch,BayProgress=inner,RampProgress=ramp,RampPitch=-stair.steepest,RampExtension=.989f };
                    peer.Show(at+Vector3.right*metres,frame.Rotation,frame.Gear,frame.Door,0,dt,
                        ramp:frame.RampProgress,rampPitch:frame.RampPitch,rampExtension:frame.RampExtension);
                    peer.Aft(3,frame,null,dt,null);
                }
                Show(36,0);
                var root=GameObject.Find("Remote Heron")?.transform;
                if(!Check(root && !peer.Stair && peer.Ladder==null,"unexpected remote hull or stair outside 35 m")) return;
                var bodies=root.Find("Bodies");
                var slope=bodies.Find(stair.body);
                var door=bodies.Find("Door");
                var inner=bodies.Find("Lock door");
                Check(Vector3.Dot(slope.right,Vector3.up)>.999f && door.localPosition==Vector3.zero && inner.localPosition==Vector3.zero,"remote hull did not arrive stowed and sealed");
                for(int i=1;i<=4;i++)
                {
                    var engine=bodies.Find("Engine "+i);
                    Check(engine && Quaternion.Angle(engine.localRotation,Rig.At(engine.name).localRotation)<.1f,"remote engine "+i+" did not arrive vertical");
                }
                foreach(string name in new[]{"Door","Lock door"})
                    foreach(var panel in plan.Door(name).panels)
                    {
                        int found=0;
                        foreach(Transform face in root)
                            if(face.name=="Touch plate" && Vector3.Distance(face.localPosition,panel.position)<.001f &&
                                Vector3.Dot(-face.forward,panel.normal)>.999f && face.GetComponent<MeshRenderer>().enabled) found++;
                        Check(found==1,$"remote {name} has {found} controls at {panel.position:F3}");
                    }
                Show(34,.5f);
                var deck=peer.Stair;
                if(!Check(deck && !deck.enabled,"remote stair must be insubstantial while moving")) return;
                for(int i=1;i<=2;i++)
                {
                    Show(34,1,1);
                    Check(peer.Stair==deck && deck.enabled && slope.GetComponentsInChildren<Collider>(true).Length==1 &&
                        Mathf.Abs(deck.size.x-stair.longest+.01f)<.001f && Mathf.Abs(2*deck.center.x-stair.longest+stair.length)<.001f,
                        "expected one extended stair on approach "+i);
                    Check(door.localPosition.z>1 && inner.localPosition==Vector3.zero,"remote outer door");
                    Show(34,1,0,1);
                    Check(door.localPosition==Vector3.zero && inner.localPosition.z>.69f,"remote inner door");
                    Show(36,1);
                    Check(!deck.enabled && inner.localPosition==Vector3.zero,"remote stair still solid or lock open beyond 35 m");
                }
                Check(Rig["gangway"]==home && Rig["door"]==0 && Rig["lock door"]==0,"visitor moved owner's rig");
                using var suit=new CrewSuit(game,3);
                foreach(bool seated in new[]{false,true})
                {
                    suit.Show(root.position+game.Hull.Deck.Helm,Quaternion.identity,0,Vector3.zero,seated,false,dt,game.Hull.Deck.Helm,true);
                    string path=seated ? "Seated suit/PilotHelmet" : "Walking suit/SuitHelmet";
                    var helmet=GameObject.Find("Crew 3/"+path)?.GetComponent<MeshRenderer>();
                    Check(helmet && helmet.enabled && helmet.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.On,"hidden remote "+path);
                }
                Debug.Log($"LOOK Heron peer at 36/34/36/34/36 m, stair {deck.size.x:F2} m, hatch, lock and cloned helmets");
            }

            static IEnumerator Kneel()
            {
                IEnumerator Legs(bool down)
                {
                    yield return Tap(Key.L);
                    bool Ready() => game.GearDown==down && !game.Jacking && game.Local.Settled && game.steps.Ready;
                    for(int i=0;i<510 && !Ready();i++) yield return Frames(1);
                    Check(Ready(),"landing gear did not settle, "+game.steps.HatchHint);
                    Debug.Log($"LOOK Heron gear down {game.GearDown}, height {game.Local.Position.y:F2}, gangway {Rig["gangway"]:F2} degrees, extension {Rig["gangway end"]:F2} m, toe {game.steps.RampTip:F2}");
                }
                float height=game.Local.Position.y;
                var foot=game.Local.Position+game.Rotation*game.steps.RampTip;
                yield return Legs(false);
                Check(height-game.Local.Position.y>1 && Rig["gangway"] is >=10 and <35,"gangway did not follow kneeling hull");
                foreach(var leg in game.Model.Rig.Plan.legs) Check(Rig["leg "+leg.name]>.99f,leg.name+" did not kneel");
                yield return Outside("heron-kneeling",new(8.1f,2.8f,15.1f),new(2,3,9.72f),49);
                if(Wanted("heron-extend"))
                {
                    var cut=GroundJudge.Now(OceanWorld.World,new GroundChange(GroundKind.Dig,foot.x+.15,foot.y+.35,foot.z-.5,new(0,0,1),1.25f,0,true));
                    yield return Frames(15);
                    for(int i=0;i<300 && !GroundDigest.Ready;i++) yield return Frames(1);
                    Check(cut.Volume>0 && GroundDigest.Ready,"trench at toe, "+cut.refusal);
                }
                yield return Legs(true);
                Check(Mathf.Abs(game.Local.Position.y-height)<.25f && Rig["gangway"]>40,"hull did not stand again");
                if(Wanted("heron-extend"))
                {
                    Check(Rig["gangway"]>=65.9f && Rig["gangway end"]>.1f && !game.steps.Fallback,"second gangway section failed to reach ground");
                    yield return Outside("heron-extended",new(5.5f,1.6f,14.1f),new(2.6f,1.45f,9.7f),55);
                }
            }

            static IEnumerator Pilot()
            {
                var deck=game.Hull.Deck;
                yield return Walk(deck.HelmExit.x,deck.HelmExit.z);
                yield return Use(deck.Helm+Vector3.up*.95f);
                yield return Frames(30);
                if(!Check(game.Seat==Expedition.Station.Helm && Vector3.Distance(game.eyes.transform.position,deck.Helm+deck.Eye)<.12f,"taking helm")) yield break;
                if(!Trip) yield return Settle("heron-helm");
                yield return Tap(Key.F);
                yield return Frames(25);
                if(!Check(game.Seat==Expedition.Station.Walking && game.Feet.Grounded && !game.Outside,"leaving helm")) yield break;
                yield return Use(deck.Helm+Vector3.up*.95f);
                yield return Frames(24);
                yield return Tap(Key.V);
                yield return Frames(10);
                var helmet=game.pilot.Find("PilotHelmet").GetComponent<MeshRenderer>();
                Check(game.Exterior && helmet.gameObject.activeInHierarchy && helmet.enabled &&
                    helmet.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.On,"external view missing pilot helmet");
                if(Wanted("heron-kneel") || Wanted("heron-extend")) yield return Kneel();
                if(!Asked("flight")) yield break;
                yield return Tap(Key.I);
                yield return Frames(88);
                if(!Check(game.Powered && !game.Starting,"ignition")) yield break;
                for(int i=0;i<300 && game.Local.Clearance<40;i++) { Press(Key.Space); yield return Frames(1); }
                Press();
                if(!Check(game.Hovering && game.Local.Clearance>=40,"did not clear ground")) yield break;
                for(int i=1;i<=4;i++) Check(Mathf.Abs(Rig["engine "+i]-90)<.1f,"engine "+i+" did not lift");
                if(game.GearDown) yield return Tap(Key.L);
                for(int i=0;i<120;i++) { Press(Key.Space); yield return Frames(1); }
                for(int i=0;i<80;i++) { Press(Key.W); yield return Frames(1); }
                Press();
                Check(!game.GearDown && game.steps.Stowed && Rig["gangway"]==-90 && game.PilotSpeed>1 && !game.Lost,"gear, stairs or thrust in flight");
                var engines=((HeronPlan)Rig.Plan).engines;
                for(int i=0;i<engines.Length;i++)
                {
                    var engine=engines[i];
                    float angle=Rig[engine.channel];
                    Check(angle>=engine.leastInFlight && angle<90,engine.channel+" did not swing, angle "+angle);
                    var bell=Rig.At(engine.bell);
                    var mouth=bell.TransformPoint(engine.pivot+Vector3.back*engine.mouth);
                    Check(game.weather.exhaust.GetOutlet(4+i,out var origin,out var axis,out float strength) &&
                        Vector3.Distance(mouth,origin)<.04f && Vector3.Dot(axis,-bell.forward)>.999f,
                        $"{engine.channel} exhaust at {origin:F2}, expected {mouth:F2}, pressure {strength:F2}");
                    Check(Rig["leg "+engine.name]>.99f,engine.name+" leg extended in flight");
                }
                Debug.Log($"LOOK Heron speed {game.PilotSpeed:F1} m/s, clearance {game.Local.Clearance:F1} m, fore {Rig["engine 1"]:F1}, aft {Rig["engine 3"]:F1}");
                yield return Outside("heron-flight",new(-19,12,21),new(0,3.6f,0),37);
                yield return Outside("heron-aloft",new(15,-3,-22),new(0,4,-1),39);
                if(!Trip) yield break;
                yield return Tap(Key.L);
                yield return Frames(60);
                Press(Key.C);
                for(int i=0;i<1200 && game.Hovering;i++) yield return Frames(1);
                Press();
                yield return Frames(60);
                Check(game.FreightLanded && game.GearDown && !game.Lost,"touchdown");
                Debug.Log($"LOOK Heron landed {game.FreightLanded}, clearance {game.Local.Clearance:F2} m");
            }
        }
    }
}
