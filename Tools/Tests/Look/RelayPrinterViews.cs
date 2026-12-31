using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Swift in orbit. HELIOPAUSE_RELAY_PAD=1 uses the pad from release onward.
        // HELIOPAUSE_RELAY_FOLDED=1 waits for silence instead of the next morning.
        [LookView("relay-printer")]
        static IEnumerator RelayPrinter(Vector3 spot,Vector3 light) => PrintRelay(launch:false);

        [LookView("relay-flight")]
        static IEnumerator RelayFlight(Vector3 spot,Vector3 light) => PrintRelay(launch:false,flight:true);

        [LookView("relay-launch")]
        static IEnumerator RelayLaunch(Vector3 spot,Vector3 light) => PrintRelay(launch:true);

        [LookView("relay-sling")]
        static IEnumerator RelaySling(Vector3 spot,Vector3 light) => PrintRelay(launch:true,sling:true);

        static IEnumerator PrintRelay(bool launch,bool sling=false,bool flight=false)
        {
            void Require(bool ok,string step)
            {
                if(!ok) throw new System.InvalidOperationException($"relay {step} at {game.transform.position}, {game.Prompt}, cursor {game.Hands.Point}");
            }
            deadline+=4000;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            if(flight)
            {
                // Sun behind the pilot looking out from Swift's starboard hatch.
                Lit(20,145);
                game.StopTurn(Quaternion.Euler(0,180,0));
            }
            else if(!launch) Lit(48,121);
            int row=Print.Row(Inventory.Tool.Satellite)-1;
            foreach(var (what,count) in Print.Table[row].Cost)
                game.Pack.Store.Add(ItemStack.Of(Stuff.Item(what),count),Inventory.BeltSize);
            Stand(new Vector3(-.31f,.05f,.72f),270,14);
            yield return Frames(90);
            Look(game.Hull.Printer.Value.position+new Vector3(.25f,.21f,0));
            yield return Frames(15);
            Log($"relay {game.transform.position} {game.Prompt}");
            var pad=InputSystem.AddDevice<Gamepad>();
            void Send(GamepadState state)
            {
                InputSystem.QueueStateEvent(pad,state);
                InputSystem.Update();
            }
            IEnumerator Button(GamepadButton button)
            {
                Send(new GamepadState().WithButton(button));
                yield return Frames(2);
                if(button==GamepadButton.North)
                    yield return Until("leave chair",()=>game.ChangingSeat || game.Seat==Expedition.Station.Walking,300);
                Send(default);
                yield return Frames(3);
            }
            IEnumerator Hit(Key key,GamepadButton button) => sling ? Button(button) : Tap(key);
            IEnumerator Drive(string label,System.Func<bool> reached,int limit,Key key)
            {
                if(!sling) { yield return Until(label,reached,limit,key); yield break; }
                Send(key==Key.Space ? new GamepadState {rightTrigger=1} : new GamepadState {leftStick=Vector2.up});
                yield return Until(label,reached,limit);
                Send(default);
            }
            yield return Hit(Key.E,GamepadButton.West);
            yield return Frames(8);
            Require(game.Pack.Printer==game.Goods,"Swift printer opened");
            var rows=(List<int>)Get(hud,"prints");
            Log($"relay rows {rows.Count}, satellite {rows.IndexOf(row)}, affordable {game.Goods.Affords(Print.Table[row])}");
            Require(rows.Contains(row),"satellite listed");
            // Opening with Square already focuses the first row. After E the first pad input takes focus.
            if(!sling) yield return Button(GamepadButton.DpadUp);
            Log($"relay initial recipe cursor {game.Hands.Point}");
            for(int i=0;i<rows.IndexOf(row);i++) yield return Button(GamepadButton.DpadDown);
            yield return Button(GamepadButton.South);
            int selected=(int)Get(hud,"shipPrint");
            Log($"relay cursor {game.Hands.Point}, selected {selected} wanted {row}");
            Require(selected==row,"satellite selected");
            // A full page with more recipes has Earlier and Later above Print.
            if(rows.Count>7) yield return Button(GamepadButton.DpadDown);
            yield return Button(GamepadButton.DpadDown);
            yield return Button(GamepadButton.South);
            Require(game.Goods.State.Recipe==row+1,"printing satellite");
            yield return Button(GamepadButton.East);
            Require(!game.Pack.Open,"leave printer running");
            Time.captureDeltaTime=1f/15;
            yield return Until("printed satellite",()=>game.Goods.State.Finished,1500);
            yield return Frames(4);
            Log($"relay tray {game.Prompt}");
            yield return Hit(Key.E,GamepadButton.West);
            Require(game.Manifest.CarriedBy(game.FreightPeer) is { Relay:true } && !game.Pack.Open,"satellite in hand");
            Log($"relay printed and taken at {game.transform.position}");

            Time.captureDeltaTime=1f/30;
            Shipment cargo=null;
            if(launch)
            {
                Require(game.FreightLanded && OceanWorld.World==0,"landed on Vesper");
                var kit=game.Manifest.CarriedBy(game.FreightPeer);
                IEnumerator Use(Vector3 target)
                {
                    Look(target);
                    yield return Frames(6);
                    Log($"relay use {game.transform.position} {game.Prompt}");
                    yield return Hit(Key.E,GamepadButton.West);
                }
                if(sling)
                {
                    IEnumerator WalkTo(float x,float z)
                    {
                        var target=new Vector3(x,0,z);
                        Vector3 Offset()=>Vector3.Scale(target-game.transform.position,new Vector3(1,0,1));
                        for(int i=0;i<220 && Offset().magnitude>.14f;i++)
                        {
                            Face(Quaternion.LookRotation(Offset()).eulerAngles.y,0);
                            Send(new GamepadState {leftStick=Vector2.up});
                            yield return Frames(1);
                        }
                        Send(default);
                        yield return Frames(4);
                        Require(Offset().magnitude<.4f,$"walk to {target}");
                    }
                    IEnumerator Around(float side)
                    {
                        yield return WalkTo(4*side,0);
                        yield return WalkTo(4*side,6);
                        yield return WalkTo(-4*side,6);
                        yield return WalkTo(-4*side,0);
                    }
                    yield return WalkTo(.95f,0);
                    var hatch=new Vector3(1.78f,1.15f,0);
                    yield return Use(hatch);
                    yield return Until("ground hatch",()=>game.HatchAperture==1,180);
                    yield return Around(1);
                    Require(game.SlingPoint(out var point),"find sling");
                    yield return WalkTo(-3.25f,point.z);
                    yield return Use(point);
                    Require(kit.Stage==FreightStage.Slung,"in sling");
                    yield return Until("hauled",()=>kit.Haul>=1,600);
                    yield return Around(-1);
                    yield return WalkTo(3.3f,0);
                    if(!game.SideHatchOpen) yield return Use(hatch);
                    yield return Until("board",()=>game.HatchAperture==1,180);
                    yield return WalkTo(.95f,0);
                    if(game.SideHatchOpen) yield return Use(hatch);
                    yield return WalkTo(-.1f,.2f);
                }
                else
                {
                    yield return Use(new Vector3(0,0,-.65f));
                    Require(kit.Stage==FreightStage.Secured,"on deck");
                }
                var state=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
                Require(state.Now.Valid && game.Manifest.RestoreSaved(state),"load cargo");
                game.RestoreJourney(state,state.Now);
                yield return Frames(30);
                cargo=game.Manifest[kit.Slot];
                Require(cargo is { Relay:true } && cargo.Stage==kit.Stage && cargo.Id==kit.Id &&
                    (sling ? cargo.Bed==kit.Bed && cargo.Haul>=1 : cargo.Rest==kit.Rest),"same satellite aboard");
                Log($"relay restored {cargo.Stage} bed {cargo.Bed} at {cargo.Rest}");
                if(!game.Bay.Door.Open)
                {
                    yield return Use(KestrelHelm.Seat+Vector3.up*.7f);
                    yield return Until("helm door",()=>game.Bay.Door.Aperture==1,120);
                }
                Face(sling?0:12,0);
                yield return Drive("through helm door",()=>game.transform.position.z>1.45f,60,Key.W);
                Press();
                yield return Use(KestrelHelm.Seat+Vector3.up*.56f);
                yield return Until("seated",()=>game.Seat==Expedition.Station.Helm && !game.ChangingSeat,90);
                Require(game.Seat==Expedition.Station.Helm,"at helm");
                Time.captureDeltaTime=.1f;
                if(!game.EngineOn) yield return Hit(Key.I,GamepadButton.DpadLeft);
                yield return Until("engine",()=>game.EngineSpool>=1,400);
                yield return Drive("lift",()=>game.Hovering && game.Altitude>300,600,Key.Space);
                if(game.GearDown) yield return Hit(Key.L,GamepadButton.DpadUp);
                if(!sling) yield return Tap(Key.R);
                yield return Drive("climb",()=>game.InOrbit && game.Altitude>125000,3200,Key.Space);
                Log($"relay climb {game.Altitude} m {game.VerticalSpeed} m/s");
                Require(game.InOrbit,"above atmosphere");
                yield return Hit(Key.X,GamepadButton.East);
                yield return Until("braked",()=>game.PilotSpeed<5,800);
                Time.captureDeltaTime=1f/30;
                yield return Drive("low orbit",()=>game.Path.OrbitSafe && game.Path.Apsides().low>120000,1800,Key.W);
                Press();
                yield return Frames(6);
                var (low,high)=game.Path.Apsides();
                Log($"relay orbit {low:F0} to {high:F0} m at {game.PilotSpeed:F1} m/s, case {cargo.Rest}");
                Require(game.Path.OrbitSafe && high<300000,"low orbit");
                yield return Hit(Key.F,GamepadButton.North);
                yield return Until("standing",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat,120);
                if(!game.Bay.Door.Open)
                {
                    yield return Use(new Vector3(-.1f,1.2f,1.13f));
                    yield return Until("return door",()=>game.Bay.Door.Aperture==1,120);
                }
                Face(180,0);
                yield return Drive("back through door",()=>game.transform.position.z<.65f,90,Key.W);
                Press();
                if(!sling)
                {
                    yield return Use(cargo.Rest);
                    Require(game.Manifest.CarriedBy(game.FreightPeer)==cargo,"picked up after ascent");
                }
                Face(110,0);
            }
            else Face(120,0);
            yield return Drive("aisle",()=>game.transform.position.x>.85f,90,Key.W);
            Face(90,5);
            Press();
            yield return Frames(10);
            Log($"relay hatch {game.transform.position} {game.Prompt}");
            Require(game.transform.position.x>.85f,"cross aisle");
            yield return Hit(Key.E,GamepadButton.West);
            yield return Until("open Swift hatch",()=>game.HatchAperture>.99f,600);
            Require(game.HatchAperture>.99f,"open hatch");
            yield return Drive("outside",()=>game.Outside,120,Key.W);
            yield return Hit(Key.Space,GamepadButton.South);
            if(sling)
            {
                Require(game.Walk.Floating && Way>0,"on line");
                var latch=game.Cargo.Slings.Bay.Place(cargo.Bed);
                Log($"relay slung at {latch}");
                Time.captureDeltaTime=.1f;
                // Brake the push from the sill, dive clear of the gear, then cross under the belly.
                IEnumerator Jets(Vector3 goal)
                {
                    for(int i=0;i<300;i++)
                    {
                        var offset=goal-Suit;
                        if(offset.magnitude<.18f && Pace.magnitude<.15f) break;
                        var change=Vector3.ClampMagnitude(offset*.7f,1.3f)-Pace;
                        var local=Quaternion.Inverse(game.Walk.View)*change;
                        var thrust=new GamepadState {leftStick=Vector2.ClampMagnitude(new Vector2(local.x,local.z)*5,1)};
                        if(Mathf.Abs(local.y)>.05f) thrust=thrust.WithButton(local.y>0?GamepadButton.South:GamepadButton.West);
                        Send(thrust);
                        yield return Frames(1);
                    }
                    Send(default);
                    Note("under Swift");
                    Require(Vector3.Distance(goal,Suit)<.25f,$"jets to {goal}");
                }
                var below=latch+new Vector3(0,-2.4f,-.2f);
                yield return Jets(new Vector3(4.5f,below.y,below.z));
                yield return Jets(below);
                yield return Jets(latch+new Vector3(0,-1.19f,-.2f));
                Time.captureDeltaTime=1f/30;
                Send(new GamepadState().WithButton(GamepadButton.East));
                yield return Turn(()=>latch,60);
                Send(default);
                Require(game.SlingLatch()==cargo,"latch within reach");
                yield return Button(GamepadButton.LeftStick);
                Require(game.Manifest.CarriedBy(game.FreightPeer)==cargo && game.RelayHands!=null,"unlatched satellite in hand");
                Note("unlatched satellite");
                yield break;
            }
            yield return Until("clear of Swift",()=>game.RelayHands!=null && Way>10,240,Key.W);
            Press();
            Note("printed satellite");
            Require(game.RelayHands!=null,"on line");
            if(launch)
            {
                InputSystem.RemoveDevice(pad);
                yield break;
            }
            if(flight)
            {
                InputSystem.RemoveDevice(pad);
                var sun=SolarSystem.At(game.Path.BarycentricPosition,game.Path.Epoch).PlanetDirection;
                var away=Quaternion.Inverse(game.Rotation)*game.Path.Local(-sun);
                var aim=Vector3.RotateTowards(away,Vector3.down,16*Mathf.Deg2Rad,0);
                yield return Turn(()=>game.eyes.transform.position+aim,160,Key.LeftShift);
                Note($"release aim {aim} away {away}");
                yield return FilmRelay(flight:true);
                yield break;
            }
            yield return Turn(()=>new Vector3(1,-3,3),45,Key.LeftShift);
            bool sticks=System.Environment.GetEnvironmentVariable("HELIOPAUSE_RELAY_PAD")=="1";
            bool folded=System.Environment.GetEnvironmentVariable("HELIOPAUSE_RELAY_FOLDED")=="1";
            var site=PassCabin(game.Path,1);
            site.Clock(BinarySystem.Time,game.weather.Airflow.Seconds);
            bool Over(string name)=>game.RelayHands.Prediction?.Contains("Over "+name)==true;
            yield return Until("named pass",()=>Over(site.Name),90);
            const string pin="Ridge Camp";
            Require(game.Map.AddPlace(0,new Landmark { Latitude=site.Anchor.East/OceanWorld.Radius,
                Longitude=site.Anchor.North/OceanWorld.Radius, Name=pin })>=0,"named pin");
            yield return Until("renamed pass",()=>Over(pin),90);
            Require(Over(pin),"forecast uses pin");
            yield return FilmRelay(sticks?pad:null,folded:folded);
            var satellite=game.Satellites[0];
            Require(satellite.Home==site.Id && satellite.Packet.Matches(site),"first pass");
            IEnumerator HoldUntil(string step,System.Func<bool> done,int frames,Key key,GamepadState state)
            {
                if(sticks)
                {
                    InputSystem.QueueStateEvent(pad,state);
                    InputSystem.Update();
                }
                yield return Until(step,done,frames,sticks?System.Array.Empty<Key>():new[]{key});
                if(sticks)
                {
                    InputSystem.QueueStateEvent(pad,new GamepadState());
                    InputSystem.Update();
                }
                else Press();
            }
            yield return HoldUntil("back aboard Swift",()=>Phase is "Clipped" or "Aboard",900,Key.F,
                new GamepadState { leftTrigger=1 });
            Face(90,5);
            yield return Frames(12);
            Log($"relay back {Phase} {game.Prompt}");
            if(game.SideHatchOpen) yield return sticks?Button(GamepadButton.West):Tap(Key.E);
            yield return Until("hatch shut",()=>!game.SideHatchOpen,400);
            Require(!game.Outside && !game.SideHatchOpen,"aboard");
            Call(game,"SetStation",Expedition.Station.Helm);
            yield return Frames(30);
            if(!game.EngineOn) yield return sticks?Button(GamepadButton.DpadLeft):Tap(Key.I);
            yield return Until("drive ready",()=>game.DriveReady && !game.Starting,200);
            Log($"relay helm {game.Seat} drive {game.DriveReady}");
            float Range()=>game.Path.Local(satellite.PositionNow-game.Path.RelativePosition).magnitude;
            yield return HoldUntil("fly clear",()=>Range()>150,480,Key.W,new GamepadState { leftStick=Vector2.up });
            yield return Frames(15);
            Log($"relay {satellite.Readout} from Swift at {Range():F1} m");
            Require(Range() is >150 and <10000,"in marker range");
            Save("swift-satellite-mark");
            IEnumerator Map()=>sticks?Button(GamepadButton.Select):Tap(Key.M);
            IEnumerator Places()
            {
                yield return Map();
                yield return Frames(20);
                Require(game.Map.Open,"system map");
                var point=game.Map.RowPixels(0).center;
                if(sticks)
                {
                    game.Hands.Put(point);
                    yield return Frames(3);
                    yield return Button(GamepadButton.South);
                }
                else
                {
                    var mouse=new MouseState { position=point };
                    InputSystem.QueueStateEvent(Mouse.current,mouse);
                    InputSystem.Update();
                    yield return Frames(3);
                    InputSystem.QueueStateEvent(Mouse.current,mouse.WithButton(MouseButton.Left));
                    InputSystem.Update();
                    yield return Frames(1);
                    InputSystem.QueueStateEvent(Mouse.current,mouse);
                    InputSystem.Update();
                }
                yield return Frames(30);
                Log($"relay Places focus {game.Map.FocusedWorld} row {point} cursor {game.Hands.Point}");
                Require(game.Map.FocusedWorld==0 && game.Map.TrySurfacePin(0,out _,out _),"Vesper from the home row");
            }
            yield return Places();
            Save("swift-satellite-map");
            yield return Map();
            yield return Frames(10);

            game.Home.Settle();
            var journey=Journey.Portrait(game);
            // Look starts in flight without a last landing.
            var port=LandingSite.Current;
            journey.Port=new Mooring { World=port.World, East=port.East, North=port.North, Deck=port.Deck, Pose=port.Pose };
            var disk=new JourneyStore(Folder);
            Log($"relay save port {journey.Port.Valid} flight {journey.Now.Valid} schema {journey.SchemaForOrders()}");
            Require(disk.Write(journey),"save "+disk.Problem);
            var load=new JourneyStore(Folder);
            var read=load.Latest;
            Require(read!=null && read.Now.Present && game.Manifest.RestoreSaved(read),"load "+load.Problem);
            game.RestoreJourney(read,read.Now);
            var home=game.Home.Ledger.Find(site.Id);
            Require(home!=null && home.Standing && game.Map.HomeLabel(home)==pin,"restored named home");
            Require(game.Satellites.Count==1 && game.Satellites[0]!=satellite,"one restored satellite");
            var first=satellite.Packet.Epoch;
            var charge=satellite.Charge;
            satellite=game.Satellites[0];
            Log($"relay restored at {Range():F1} m, pass time error {satellite.Packet.Epoch-first} s");
            Require(satellite.Home==home.Id && satellite.Packet.Matches(home),"restored link");
            Require(System.Math.Abs(satellite.Packet.Epoch-first)<.001,"restored pass time");
            Require(satellite.Open==!folded && System.Math.Abs(satellite.Charge-charge)<.001 && Range()>150,
                "restored leaves, charge and separation");

            // Run the radio at its normal one-second cadence between rendered frames.
            double span=folded?3900:SolarSystem.Period;
            BinarySystem.Advance(span);
            game.Path.Propagate(span,3);
            satellite.Advance(BinarySystem.Time,(int)span+1,game.Home);
            yield return Frames(15);
            var packet=satellite.Packet;
            var night=packet.Night;
            Log($"relay {game.Map.HomeLabel(home)} {satellite.Readout} silent {satellite.SilentSeconds:F0}s pass +{packet.Epoch-first:F0}s night {night.First:F0} to {night.Last:F0} partial {night.Partial} hall {night.LowCelsius:F1}");
            yield return Places();
            Save(folded?"swift-satellite-silent":"swift-satellite-night");
            Require(!satellite.Lost && packet.Matches(home),"home report");
            if(folded) Require(!satellite.Transmitting && satellite.SilentSeconds>=300 &&
                packet.Epoch>first && packet.Epoch<BinarySystem.Time-satellite.SilentSeconds,"last pass retained");
            else Require(packet.Epoch>first && night.Recorded && !night.Partial && night.HasHall &&
                night.First>first && night.Last>night.First,"full night received");
            yield return Tap(Key.M);
            InputSystem.RemoveDevice(pad);
        }
    }
}
