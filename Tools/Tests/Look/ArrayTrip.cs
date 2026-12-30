#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    public static partial class HomeViews
    {
        // HELIOPAUSE_SHIP=Dray HELIOPAUSE_LOOK_VIEWS=home-array-trip
        // Stage the passage between worlds. Keep the same cargo and ledger across the cut.
        static IEnumerator ArrayTrip()
        {
            const HomeKind array=HomeKind.SolarArray;
            game.Settings.music=0;
            Ledger.Provision(0,50000);
            place(new Vector3(5,0,-16),-32);
            yield return Settle(60);
            var cargo=game.Cargo;
            var crane=(DrayCrane)cargo.Crane;
            Require(VehicleChecks.Outside(game,game.Drover),"clear the Dray hold");
            var yard=Powered(0);
            var pack=new ItemStore(ItemStore.Pack);
            var stock=new ItemStore(ItemStore.Ship);
            var price=HomeCost.Of(array);
            Require(HomeLedger.Shift(pack,stock,price)==0,"supply the array bars");

            ushort Install(HomeSite home,Vector3 wish,float yaw,bool delivery)
            {
                Stand(Ground(home,wish+Vector3.forward*4)+Vector3.up*.05f);
                var no=HomeRefusal.None;
                for(int i=0;i<260;i++)
                {
                    float r=8*Mathf.Sqrt(i/260f), a=i*2.399963f;
                    var p=wish+new Vector3(Mathf.Sin(a)*r,0,Mathf.Cos(a)*r);
                    home.Plan(p,out double e,out double n);
                    if(!game.Home.Ground(OceanWorld.World,e,n,out float y)) continue;
                    var spot=new HomeFitting { Kind=array, Mount=HomeMount.Ground };
                    spot.Set(new Vector3(p.x,y-home.Anchor.Level,p.z),yaw);
                    var edit=new HomeEdit { Action=delivery?HomeAction.DeployArray:HomeAction.Place,
                        Site=home.Id, Revision=home.Revision, Kind=array, Spot=spot };
                    no=Ledger.Commit(edit,game.Home,out _,pack,stock);
                    if(no==HomeRefusal.None) return home.Fittings.Values.Single(f=>f.Kind==array).Id;
                }
                throw new InvalidOperationException($"Array placement failed: {no}");
            }
            void Change(HomeSite home,ushort id,HomeAction action)
            {
                var no=Ledger.Commit(new HomeEdit { Action=action, Site=home.Id, Revision=home.Revision,
                    Fitting=id, Found=array, State=home.Fittings[id].Folded && action==HomeAction.SetState?HomeFitting.On:(byte)0 },game.Home,out _);
                Require(no==HomeRefusal.None,$"{action} {no}");
            }
            int Paid() => Ledger.Stock(0)+yard.Stock+HomeLedger.Bars(pack,stock).Kg;
            int before=Paid();
            ushort load=Install(yard,new Vector3(1,0,-12),0,false);
            Change(yard,load,HomeAction.SetState);
            Require(Paid()==before-900 && yard.Fittings[load].Folded,"paid and folded on Vesper");

            void Ramp(bool open)
            {
                Require(game.ToggleCargoRamp(true),"operate ramp "+game.Message);
                for(int i=0;i<460;i++) game.CargoRamp.Tick(game,1f/60,open);
                cargo.Tick(game,1f/60);
                Require(open?game.CargoRamp.Open:game.CargoRamp.Safe,"ramp settled");
            }
            void Drive(Vector3 push,int ticks)
            {
                for(int i=0;i<ticks;i++)
                {
                    Physics.SyncTransforms();
                    crane.Push=push;
                    cargo.Tick(game,1f/60);
                }
            }
            void Hook(bool take)
            {
                Require(cargo.Hoist(ShipCargo.ArraySerial,take),$"hook {take} at {crane.Hook:F2}, load {crane.Case().position:F2}");
                game.sounds.Cargo(take);
            }
            void Camera(Vector3 eye,Vector3 at,float fov)
            {
                game.enabled=false;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye));
                game.eyes.fieldOfView=fov;
            }
            var lens=game.eyes.transform;
            var initial=(lens.localPosition,lens.localRotation,game.eyes.fieldOfView);
            void Live()
            {
                (lens.localPosition,lens.localRotation,game.eyes.fieldOfView)=initial;
                game.enabled=true;
            }
            Ramp(true);
            float empty=game.Mass.CargoKg;
            Change(yard,load,HomeAction.PackArray);
            Require(!yard.Fittings.ContainsKey(load) && Paid()==before-900 && game.Mass.CargoKg==empty+900,"one paid ramp load");
            var eye=cargo.Solar.Foot+cargo.Solar.Pose.rotation*ShipCargo.ArrayLift.Ring;
            crane.Settle(new CranePose { At=new Vector2(0,DrayCrane.Least.y),Drop=DrayCrane.Seat-eye.y });
            Camera(new Vector3(3.9f,.48f,-15.2f),new Vector3(0,.78f,-10.5f),49);
            yield return frames(24);
            yield return ArrayFilm("load",108,i=>{
                if(i<6) cargo.Tick(game,0);
                if(i==6) Hook(true);
                if(i>=6) Drive(i<46?Vector3.up:Vector3.forward,4);
            });
            // At 1.15 m/s the loaded trolley coasts another 0.6 m after release.
            for(int i=0;i<500 && crane.Pose.At.y< -1.8f;i++) Drive(Vector3.forward,1);
            Drive(default,210);
            Drive(Vector3.down,60);
            Hook(false);
            Drive(Vector3.up,45);
            Require(cargo.Solar.Where==SolarPallet.Place.Deck,"secured on deck");
            var foot=cargo.Solar.Foot;
            Camera(foot+new Vector3(1.25f,1.5f,-4),foot+Vector3.up*.85f,52);
            yield return frames(18);
            yield return ArrayFilm("deck",36,_=>cargo.Tick(game,0));
            Live();
            Stand(cabin);
            Ramp(false);
            typeof(Expedition).GetMethod("Lift",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{true,false});
            Require(game.Hovering,"lift with the array");
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+20,Vector3.down);
            yield return frames(12);
            var port=LandingSite.Current;
            var record=Journey.Portrait(game);
            record.Port=new Mooring { World=port.World,East=port.East,North=port.North,Deck=port.Deck,Pose=port.Pose };
            var file=Path.Combine(folder,"airborne");
            Require(new JourneyStore(file).Write(record),"write airborne journey");
            cargo.Solar=default;
            Drive(default,1);
            var saved=new JourneyStore(file).Latest;
            Require(saved?.Homes?.Sites?.Length==1,"read journey with departure yard");
            saved.Vessel.Restore(game);
            Drive(default,1);
            Require(game.Hovering && cargo.Solar.Where==SolarPallet.Place.Deck && cargo.Solar.Foot==foot &&
                game.Mass.CargoKg==empty+900,"airborne vessel reload with 900 kg");

            OceanWorld.World=2;
            var landing=LandingSite.Find(1);
            for(int i=0;i<1600;i++)
            {
                double t=i*SolarSystem.DayOf(2)/1600;
                var light=SolarSystem.Surface(2,landing.Latitude,landing.Longitude,landing.Deck,t);
                if(light.Direction.y is >.38f and <.6f && light.Visibility>.98f) { BinarySystem.Reset(t); break; }
            }
            game.Local.Park(landing);
            game.StopTurn(landing.Pose);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            place(new Vector3(5,0,-16),-32);
            yield return Settle(150);
            Require(game.FreightLanded && cargo.Solar.Where==SolarPallet.Place.Deck,"landed on Lumen with deck load");
            Ramp(true);
            for(int i=0;i<120 && crane.Hook.y>foot.y+ShipCargo.ArrayLift.Ring.y+.075f;i++) Drive(Vector3.down,1);
            Hook(true);
            Drive(Vector3.up,160);
            Drive(Vector3.back,620);
            Camera(new Vector3(-5,1,-18),new Vector3(0,1,-9),54);
            yield return frames(24);
            yield return ArrayFilm("arrival",120,i=>{
                if(i<70) Drive(Vector3.back,4);
                else if(i<100) Drive(default,7);
                else Drive(Vector3.down,9);
            });
            Hook(false);
            yield return ArrayFilm("ramp",24,_=>cargo.Tick(game,0));
            Live();
            var sun=game.Sun.Direction;
            float heading=Mathf.Repeat(Mathf.Round(Mathf.Atan2(sun.x,sun.z)*Mathf.Rad2Deg/15)*15+180,360);
            var site=Powered(heading,clear:false);
            var post=PostWay(site);
            Require(Stand(site,HomeKind.PowerPost,post,0,out _),"power post");
            int kg=site.StandingKg;
            ushort id=Install(site,new Vector3(1,0,-12),180,true);
            Change(site,id,HomeAction.SetState);
            Require(site.StandingKg==kg+900 && cargo.Solar.Where==SolarPallet.Place.None && site.Fittings[id].Folded,"one folded array in the Lumen yard");
            yield return Settle(40);
            site.Cable=new HomeCable { Carrier=-1, Ship=0, Lever=HomeLever.FromShip, Count=1 };
            game.Home.Of(site).Stale=true;
            yield return Settle(60);
            Require(site.Cable.Plugged && game.Home.ShipKW(0)>0,"ship charging the home");
            IEnumerator Board(string label)
            {
                Camera(World(site,new Vector3(3.83f,1.67f,-.16f)),World(site,new Vector3(4.45f,1.65f,-.3f)),42);
                Fill(site,4);
                do game.Board.Next(); while(game.Board.Page!=3);
                var field=typeof(HomeBoard).GetField("forecast",BindingFlags.Instance|BindingFlags.NonPublic);
                HomeForecast f=null;
                for(int i=0;i<160 && f?.Ready!=true;i++)
                {
                    yield return frames(1);
                    f=(HomeForecast)field.GetValue(game.Board);
                }
                yield return frames(6);
                Require(f!=null && f.Ready && Math.Abs(f.Stored-8)<.001,$"{label} stored {f?.Stored} low {f?.Low} short {f?.ShortAt} cause {f?.Cause}");
                yield return ArrayFilm(label,60);
                Live();
            }
            yield return Board("folded");
            var baseAt=site.Fittings[id].Position;
            Stand(Ground(site,baseAt+new Vector3(6,0,-12))+Vector3.up*.05f);
            yield return Aim(World(site,baseAt+Vector3.up*3.6f));
            yield return frames(24);
            Change(site,id,HomeAction.SetState);
            yield return ArrayFilm("unfold");
            Require(!site.Fittings[id].Folded && site.Power.Now.Sun>0 && site.Cable.Plugged,"open array generating");
            yield return Board("open");
            place(Port.Seat+Port.Facing*Vector3.forward*1.6f,0);
            yield return Settle(20);
            yield return Aim(Port.Seat);
            yield return ArrayFilm("unplug",48,i=>{
                if(i==16) Require(game.Home.Ask(site,CableAsk.Take)==HomeRefusal.None,"unplug at Dray port");
            });
            Stand(World(site,new Vector3(3.4f,.05f,-.7f)));
            yield return Aim(World(site,new Vector3(.9f,1.55f,4.2f)));
            yield return Settle(36);
            var flow=site.Power.Now;
            Require(!site.Cable.Plugged && game.Home.ShipKW(0)==0 && !site.Power.Dark && flow.Lights>0 && flow.Sun>0,
                $"unplugged {game.Home.ShipKW(0)} kW, sun {flow.Sun:F3}, lights {flow.Lights:F3}");
            yield return ArrayFilm("lit",60);
        }
    }
}
#endif
