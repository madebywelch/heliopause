using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // HELIOPAUSE_FREIGHT_TEST=left. The ship leaves without its trike and a case,
    // flies 5 km and to another planet, saves, loads and comes back for them.
    // The real loop and real keys, except that the long legs of the flight are cut.
    public static partial class FreightChecks
    {
        const System.Reflection.BindingFlags Inner=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
        static void Set(string name,object value) => typeof(Expedition).GetProperty(name).SetValue(game,value);

        static float Apart(in Perch a,in Perch b) => a.World!=b.World ? float.PositiveInfinity :
            new Vector3((float)(a.East-b.East),a.Level-b.Level,(float)Math.IEEERemainder(a.North-b.North,2*Math.PI*OceanWorld.Radius)).magnitude;

        // How far the lowest and the highest wheel are from the solid ground under them.
        static (float low,float high) Wheels(Vehicle v)
        {
            Physics.SyncTransforms();
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            float low=float.PositiveInfinity,high=float.NegativeInfinity;
            foreach(var w in v.Spec.Wheels)
            {
                var hub=v.Root.TransformPoint(w.X,0,w.Z);
                float gap=99;
                foreach(var hit in Physics.RaycastAll(hub+up*4,-up,40,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider is MeshCollider && hit.collider.name=="Ocean island") gap=Mathf.Min(gap,hit.distance-4);
                low=Mathf.Min(low,gap);
                high=Mathf.Max(high,gap);
            }
            return (low,high);
        }

        // Its place in the solid tile of ground under it, which knows nothing of any of this.
        static Vector3 Tile(Vehicle v)
        {
            Physics.SyncTransforms();
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            foreach(var hit in Physics.RaycastAll(v.Root.position+up*4,-up,40,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.collider is MeshCollider && hit.collider.name=="Ocean island") return hit.collider.transform.InverseTransformPoint(v.Root.position);
            return Vector3.positiveInfinity;
        }

        static string Ground(Vehicle v) { var (low,high)=Wheels(v); return $"wheels {1000*low:F0} to {1000*high:F0} mm above the ground"; }
        static bool Grounded(Vehicle v) { var (low,high)=Wheels(v); return low>-.06f && low<.03f && high<.25f; }

        static IEnumerator Climb(float height)
        {
            if(!game.EngineOn) yield return Tap(Key.I);
            for(int i=0;i<400 && !game.DriveReady;i++) yield return null;
            Input(default,Key.Space);
            for(int i=0;i<1200 && !(game.Hovering && game.Local.Clearance>height);i++) yield return null;
            Input();
            Require(game.Hovering && game.Local.Clearance>=height,$"the ship lifts off and climbs to {height:F0} m");
        }

        // The last metres down to a place, with the keys.
        static IEnumerator Settle(int world,double east,double north,Quaternion pose)
        {
            OceanWorld.World=world;
            Require(OceanWorld.TryLand(world,east,north,out float deck,out _),"ground below");
            LandingSite.Recover(new Mooring { World=world,East=east,North=north,Deck=deck,Pose=pose }); // Clear of trees and rocks.
            Set("InOrbit",false);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,deck+8,Vector3.zero);
            game.StopTurn(pose);
            yield return null;
            yield return null;
            Require(!game.InOrbit && game.Hovering,$"above the landing place, deck {deck:F2} m, embedded {game.Local.Embedded}, legs {game.damage.LegsIntact}");
            if(!game.GearDown) yield return Tap(Key.L);
            yield return new WaitForSeconds(2.5f);
            Input(default,Key.C);
            for(int i=0;i<300 && game.Hovering;i++) yield return null;
            Input();
            for(int i=0;i<60;i++) yield return null;
            Require(!game.Hovering && !game.Lost && game.FreightLanded,"down again");
        }

        // Through engineering to the hold, whose bulkhead may still be open.
        static IEnumerator ToHold()
        {
            if(!game.Bay.CargoDoor.Open) { yield return EnterHold(false); yield break; }
            yield return EnterEngineering();
            yield return Walk(0,-10.4f);
        }

        static void Sit()
        {
            typeof(Expedition).GetMethod("SetStation",Inner).Invoke(game,new object[]{Expedition.Station.Helm});
        }

        static void Stand(Vector3 feet)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=feet;
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        static Landmark? Stray(string name,out int world)
        {
            foreach(var (on,place,_) in game.Strays()) if(place.Name==name) { world=on; return place; }
            world=-1;
            return null;
        }

        static IEnumerator LeftBehind()
        {
            var trike=game.Trike;
            var ledger=game.Manifest;
            Require(ledger.Accept(game,1,FreightKind.Dispatch) && ledger.Accept(game,2,FreightKind.Trade),"two orders booked");
            var jobs=ledger.Snapshot();
            foreach(var j in jobs) if(j!=null) (j.Stage,j.LoadedOnce)=(FreightStage.Secured,true);
            Require(ledger.Restore(jobs,ledger.Credits,3),"both cases aboard");
            string parcel=ledger[0].Product;
            // HELIOPAUSE_LEFT=ground skips the voyage.
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_LEFT")!="ground") yield return Voyage(trike,ledger,parcel);
            yield return Terrains();
            yield return Written();
            yield return Winched();
            yield return WadingSea();
        }

        static IEnumerator Voyage(CargoTrike trike,CourierManifest ledger,string parcel)
        {

            // Out with a case, on foot.
            yield return EnterHold(false);
            yield return CycleRamp(true);
            yield return Walk(Lane,Fleet.Active.Bay(0).z);
            yield return Aim(Fleet.Active.Bay(0));
            yield return Tap(Key.E);
            Require(ledger.CarriedBy(0)?.Slot==0,"a case in hand");
            yield return DescendStern(false);
            float toe=game.CargoRamp.Tip.z;
            yield return Walk(5.5f,toe-3);
            yield return Aim(game.transform.position+new Vector3(1.1f,0,-.4f));
            Require(game.Prompt.Contains("E   Set down"),"the ground takes a case");
            yield return Tap(Key.E);
            Require(ledger[0].Stage==FreightStage.Ground && ledger.CarriedBy(0)==null && !ledger.Unsecured && game.Mass.CargoKg==ledger[1].Kilograms,"E sets it down, off the ship's weight");
            var box=ledger[0].Spot;
            yield return null;
            Require(box.Locate(game,out var lies) && CaseAt(lies.position,.05f),"and it is there to see");
            Capture("case-down");

            // Out with the trike, by its own wheels.
            yield return Walk(2.9f,toe-1);
            yield return ClimbStern(false);
            yield return Walk(.45f,trike.Root.position.z);
            yield return Aim(trike.Root.position+Vector3.up*.67f);
            yield return Tap(Key.F);
            yield return Tap(Key.I);
            Require(trike.Riding && trike.Powered,"on the trike");
            Input(default,Key.W);
            for(int i=0;i<300 && trike.Root.position.z>toe-9;i++) yield return null;
            Input(default,Key.Space);
            yield return new WaitForSeconds(1);
            yield return Tap(Key.F);
            Require(!trike.Riding && !trike.Docked && game.Outside,"parked outside, nine metres off the ramp");
            trike.RestoreCharge(3.21f);
            trike.Tether.Restore(456);
            yield return new WaitForSeconds(1);
            var spot=Perch.Capture(game,trike.Root.position,trike.Root.rotation);
            var tile=Tile(trike);
            var home=(world:OceanWorld.World,east:game.Latitude*OceanWorld.Radius,north:game.SurfaceAngle*OceanWorld.Radius,pose:game.Rotation);
            Capture("trike-parked-out");

            // Away, with the ramp still down. Its hose let go on the way in.
            Stand(new(0,.09f,5));
            yield return null;
            yield return null;
            float air=trike.Air;
            Require(air is >440 and <=456 && !trike.Connected,$"{air:F0} s of air left in it");
            Sit();
            yield return null;
            Require(game.RampRequested && game.CargoRamp.Open,"the ramp is still open");
            if(!game.EngineOn) yield return Tap(Key.I);
            for(int i=0;i<400 && !game.DriveReady;i++) yield return null;
            Input(default,Key.Space);
            yield return null;
            yield return null;
            string told=game.Message;
            Require(game.Hovering && trike.Left is Perch,$"nothing holds the ship back: '{told}'");
            Require(told.Contains("Left behind") && told.Contains("Trike") && told.Contains(parcel),"it says what stays");
            float drift=0;
            int seen=0;
            float slid=0;
            for(int i=0;i<200;i++)
            {
                yield return null;
                if(!trike.InView) continue;
                seen++;
                slid=Mathf.Max(slid,Vector3.Distance(Tile(trike),tile));
                drift=Mathf.Max(drift,Apart(spot,Perch.Capture(game,trike.Root.position,trike.Root.rotation)));
            }
            Require(seen>60 && drift<.02f && slid<.03f,$"it stands still under the climbing ship, off by {1000*drift:F1} mm and {1000*slid:F1} mm on its tile of ground over {seen} frames");
            Require(game.CargoRamp.Safe && !game.RampRequested,"the ramp has closed by itself");
            var from=(game.Latitude,game.SurfaceAngle);
            float Gone() => FreightRoute.Offset(OceanWorld.World,from.Latitude,from.SurfaceAngle,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius).magnitude;
            Input(default,Key.Space);
            for(int i=0;i<60;i++) yield return null;
            Input(default,Key.W);
            for(int i=0;i<4000 && Gone()<5000;i++) yield return null;
            Input();
            yield return null;
            Require(Gone()>=5000 && !trike.Root.gameObject.activeSelf && !trike.Available && !trike.Docked && trike.Left.Value.Same(spot) | Apart(trike.Left.Value,spot)<.02f,
                $"{Gone():F0} m away it is only a line in the record");
            Require(trike.ChargeKWh>3.2f && trike.Air==air && game.Mass.TrikeKg<trike.Kilograms+game.Drover.Kilograms,"with its charge and air, and the ship is lighter without it");

            // The chart.
            yield return Tap(Key.M);
            yield return null;
            Require(game.Map.Open && Stray("Trike",out int where) is Landmark mark && where==home.world && Stray(parcel,out _)!=null &&
                Expedition.Course(game,game.Latitude,game.SurfaceAngle,mark.Latitude,mark.Longitude).magnitude>4900,"the map lists the trike and the case where they stand");
            var rows=(IList)typeof(StarMap).GetField("rows",Inner).GetValue(game.Map);
            int line=-1;
            for(int i=0;i<rows.Count;i++) if(((Landmark)rows[i].GetType().GetField("Place",Inner).GetValue(rows[i])).Name=="Trike") line=i;
            Require(line>=0,"with a line of its own");
            yield return Click(game.Map.RowPixels(line).center);
            Require(game.Map.Followed(home.world) is >=0 and int pin && game.Map.Place(home.world,pin).Name=="Trike" &&
                game.Map.TrySurfacePin(home.world,out _,out _),"a click guides there");
            yield return Tap(Key.Escape);
            if(game.Map.Open) yield return Tap(Key.Escape);

            // To another planet, by warp.
            const int destination=1;
            game.Map.SetCourse(game,destination);
            yield return ReachOrbit(destination);
            yield return Tap(Key.J);
            Time.captureDeltaTime=.1f;
            for(int i=0;i<200 && !game.Route.Active;i++) yield return null;
            for(int i=0;i<1500 && game.Route.Active;i++) yield return null;
            Time.captureDeltaTime=Frame;
            Require(game.InOrbit && OceanWorld.World==destination,"across to Ochre");
            yield return Settle(destination,ledger[0].DropEast-FreightRoute.Apron,ledger[0].DropNorth,Quaternion.identity);
            Stray("Trike",out where);
            Require(!trike.Root.gameObject.activeSelf && where==home.world,"on Ochre the map still says "+OceanWorld.Name(home.world));

            // Saved there, and loaded.
            Journey.Save(game);
            var store=new JourneyStore(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"));
            var saved=store.Latest;
            Require(saved!=null && saved.Valid() && saved.Version==JourneyRecord.Schema && saved.Trike.Afield && !saved.Trike.Parked && saved.Trike.World==home.world &&
                saved.Port.World==destination && saved.Cargo[0].Stage==FreightStage.Ground,"the save knows both");
            string text=JsonUtility.ToJson(saved);
            trike.Return();
            trike.RestoreCharge(1);
            trike.Tether.Restore(1);
            var read=JsonUtility.FromJson<JourneyRecord>(text);
            Require(read.Valid() && ledger.Restore(read.Cargo,read.Credits,3,read.Focus),"cargo read back");
            game.RestoreJourney(read);
            for(int i=0;i<30;i++) yield return null;
            Require(trike.Left is Perch kept && Apart(kept,spot)<.02f && !trike.Root.gameObject.activeSelf && Mathf.Abs(trike.ChargeKWh-3.21f)<.001f && trike.Air==air &&
                game.Drover.Docked && ledger[0].Spot.Same(box),"and a loaded game has them where they were, a planet away");
            // As a build that knew nothing of this wrote it.
            var old=JsonUtility.FromJson<JourneyRecord>(text);
            old.Trike.Afield=false;
            old.Cargo=Array.Empty<Shipment>();
            game.RestoreJourney(old);
            Require(trike.Docked && trike.Left==null,"an older save that did not know has it in its berth");
            game.RestoreJourney(JsonUtility.FromJson<JourneyRecord>(text));
            yield return null;

            // Back again, and out to it on foot.
            yield return Settle(home.world,home.east,home.north,home.pose);
            yield return null;
            Require(trike.InView && trike.Available && Apart(trike.Left.Value,spot)<.02f && Vector3.Distance(Tile(trike),tile)<.03f && Grounded(trike),
                $"it stands where it stood, off by {1000*Apart(trike.Left.Value,spot):F1} mm and {1000*Vector3.Distance(Tile(trike),tile):F1} mm on its tile, {Ground(trike)}, the ship turned by {Quaternion.Angle(home.pose,game.Rotation):F1} deg");
            yield return LeaveHelm();
            yield return Tap(Key.V);
            Capture("came-back");
            yield return Tap(Key.V);
            yield return ToHold();
            yield return CycleRamp(true);
            yield return DescendStern(false);
            yield return Walk(trike.Root.position.x+1.3f,trike.Root.position.z+.4f);
            yield return Aim(trike.Root.position+trike.Root.up*.62f);
            Capture("found-again");
            Require(game.Prompt.Contains("Ride"),"the trike is ready to ride");
            yield return Tap(Key.F);
            Require(trike.Riding && trike.Left==null && game.Map.SurfacePinCount(home.world)==0,"mounted, and its mark on the map is gone");
            yield return Tap(Key.I);
            // Backwards, lined up on its berth with the steering keys.
            for(int i=0;i<700 && trike.Root.position.z< -16.36f;i++)
            {
                float over=trike.Root.position.x-TrikeModel.ParkX, turned=Mathf.DeltaAngle(180,trike.Root.eulerAngles.y), wanted=Mathf.Clamp(-over*16,-24,24);
                if(turned>wanted+1.2f) Input(default,Key.S,Key.D);
                else if(turned<wanted-1.2f) Input(default,Key.S,Key.A);
                else Input(default,Key.S);
                yield return null;
            }
            Input(default,Key.Space);
            yield return new WaitForSeconds(.6f);
            yield return Tap(Key.F);
            Require(trike.Docked && !trike.Riding,$"up the ramp and stowed as always at {trike.Root.position:F2}, {trike.Root.eulerAngles.y:F1} deg");
            yield return DescendStern(false);
            Require(ledger[0].Spot.Locate(game,out lies),"the case is here too");
            yield return Walk(lies.position.x-1.1f,lies.position.z+.4f);
            yield return Aim(lies.position);
            var sight=new Ray(game.eyes.transform.position,game.eyes.transform.forward);
            bool met=Physics.Raycast(sight,out var solid,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Require(game.Prompt.Contains("Pick up"),$"empty hands may take it, {Vector3.Distance(lies.position,sight.origin):F2} m away at {lies.position:F2}, seen from {sight.origin:F2}, {(met?solid.collider.name+" at "+solid.distance:"nothing solid")}");
            yield return Tap(Key.E);
            Require(ledger.CarriedBy(0)?.Slot==0 && game.Tools.Carrying,"back in hand");
            yield return ClimbStern(false);
            yield return Walk(Lane,Fleet.Active.Bay(0).z);
            yield return Aim(Fleet.Active.Bay(0));
            yield return Tap(Key.E);
            Require(ledger[0].Stage==FreightStage.Secured && ledger[0].Stowed,"and in its bay");
        }

        // Level ground beside the ship for a shelter.
        static bool Plot(out HomeAnchor anchor)
        {
            for(int i=0;i<700;i++)
            {
                float r=17+i%35, a=i*2.399963f;
                var draft=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World,East=game.Latitude*OceanWorld.Radius+Mathf.Sin(a)*r,
                    North=game.SurfaceAngle*OceanWorld.Radius+Mathf.Cos(a)*r,Heading=30 } };
                if(!HomeLedger.Relief(draft,HomeShape.Origin,game.Home,out float low,out float high) || low<.5f || high-low>1) continue;
                draft.Anchor.Level=high+.2f;
                if(!HomeLedger.Grounded(draft,HomeShape.Origin,game.Home) || game.Home.Blocked(draft,HomeShape.Origin,HomeKind.Deck)!=HomeRefusal.None) continue;
                anchor=draft.Anchor;
                return true;
            }
            anchor=default;
            return false;
        }

        // Slopes, sand, a shore and a home, with both vehicles.
        static IEnumerator Terrains()
        {
            var vehicles=new Vehicle[]{game.Trike,game.Drover};
            Sit();
            yield return null;
            if(game.RampRequested) Require(game.ToggleCargoRamp(),"close the stern");
            for(int i=0;i<160 && !game.CargoRamp.Safe;i++) yield return null;
            foreach(var (name,world) in new[]{("a hillside",0),("the shore",0),("sand",1),("ice",3),("a home",0)})
            {
                bool found=false;
                var spots=new Perch[2];
                for(uint seed=3;seed<43 && !found;seed++)
                {
                    LandingSite site;
                    OceanWorld.World=world;
                    if(world==0) site=LandingSite.Find(seed);
                    else
                    {
                        FreightRoute.Survey(world,game.weather.Airflow,out double x,out double z);
                        int a=(int)(x-FreightRoute.Apron), b=(int)z;
                        if(!LandingSite.Survey(world,a,b,OceanWorld.IntactHeight(world,a,b,0),out site,out _)) break;
                    }
                    site=LandingSite.Recover(new Mooring { World=site.World,East=site.East,North=site.North,Deck=site.Deck,Pose=site.Pose });
                    game.Local.Park(site);
                    game.StopTurn(site.Pose);
                    Sit();
                    for(int i=0;i<90;i++) yield return null;
                    foreach(var v in vehicles) v.Return();
                    var wall=Vector3.zero;
                    if(name=="a home")
                    {
                        if(!Plot(out var plot)) continue;
                        game.Home.Locate(new HomeSite { Anchor=plot },out wall,out var turn);
                        Stand(wall+turn*new Vector3(0,.35f,-3.4f));
                        yield return null;
                        var no=game.Home.Submit(new HomeEdit { Action=HomeAction.Bundle,Kind=HomeKind.FieldFloor,Key=HomeShape.Origin,Anchor=plot,Amount=2 });
                        Debug.Log($"A shelter for seed {seed}: {no}");
                        if(no!=HomeRefusal.None) continue;
                        for(int i=0;i<200;i++) yield return null;
                        Sit();
                    }
                    int n=0;
                    for(int i=0;i<900 && n<2;i++)
                    {
                        float a=i*2.39996f,r=11+.09f*i;
                        var p=name=="a home"?wall+new Vector3((3.4f+.004f*i)*Mathf.Cos(a),0,(3.4f+.004f*i)*Mathf.Sin(a)):new Vector3(r*Mathf.Cos(a),0,r*Mathf.Sin(a));
                        if(!vehicles[n].Park(p,40*i)) continue;
                        var at=Perch.Capture(game,vehicles[n].Root.position,vehicles[n].Root.rotation);
                        float lean=Vector3.Angle(at.Pose*Vector3.up,Vector3.up);
                        if(name=="a hillside" && lean<9 || name=="the shore" && at.Level is <.1f or >1.6f && name=="the shore") { vehicles[n].Return(); continue; }
                        n++;
                    }
                    found=n==2;
                }
                Require(found,"room for both vehicles on "+name);
                for(int i=0;i<90;i++) yield return null;
                for(int i=0;i<2;i++) spots[i]=Perch.Capture(game,vehicles[i].Root.position,vehicles[i].Root.rotation);
                var home=(east:game.Latitude*OceanWorld.Radius,north:game.SurfaceAngle*OceanWorld.Radius,pose:game.Rotation);
                yield return Climb(60);
                game.Local.ManualEntry(game.Latitude+9000/OceanWorld.Radius,game.SurfaceAngle,1500,Vector3.zero);
                for(int i=0;i<10;i++) yield return null;
                Require(!vehicles[0].Root.gameObject.activeSelf && !vehicles[1].Root.gameObject.activeSelf,"out of sight of "+name);
                Require(vehicles[0].Left!=null && vehicles[1].Left!=null,"both stayed");
                yield return Settle(world,home.east,home.north,home.pose);
                string report="";
                bool good=true;
                for(int i=0;i<2;i++)
                {
                    float off=vehicles[i].Left is Perch now?Apart(now,spots[i]):99, turn=vehicles[i].Left is Perch p?Quaternion.Angle(p.Pose,spots[i].Pose):99;
                    good&=off<.05f && turn<1 && Grounded(vehicles[i]) && vehicles[i].Available;
                    report+=$" {vehicles[i].Spec.Callsign} {1000*off:F0} mm and {turn:F2} deg off, leaning {Vector3.Angle(spots[i].Pose*Vector3.up,Vector3.up):F0} deg, {spots[i].Level:F1} m up, {Ground(vehicles[i])}.";
                }
                Require(good,"on "+name+report);
            }

            // A crater where it stood, made while nobody was near.
            var trike=game.Trike;
            var spot=trike.Left.Value;
            yield return Climb(60);
            var back=(east:game.Latitude*OceanWorld.Radius,north:game.SurfaceAngle*OceanWorld.Radius,pose:game.Rotation);
            game.Local.ManualEntry(game.Latitude+9000/OceanWorld.Radius,game.SurfaceAngle,1500,Vector3.zero);
            for(int i=0;i<10;i++) yield return null;
            OceanWorld.TryLand(spot.World,spot.East,spot.North,out float before,out _);
            for(int i=0;i<6;i++) ImpactField.Strike(spot.World,spot.East+1.5,spot.North+.5,new Vector3(4,-45,2),Vector3.up,1.2f,400000,false,false);
            OceanWorld.TryLand(spot.World,spot.East,spot.North,out float after,out _);
            yield return Settle(spot.World,back.east,back.north,back.pose);
            Require(Mathf.Abs(after-before)>.2f && trike.Available && Grounded(trike),$"the ground went {before-after:F1} m down while it was alone, and it went along: {Ground(trike)}");
            foreach(var v in vehicles) v.Return();
            yield return null;
            Require(!trike.Crowded && trike.Docked && game.Drover.Docked,"both home");
        }

        // The order of a case that stays behind, and the way out of it.
        static IEnumerator Written()
        {
            var ledger=game.Manifest;
            var jobs=ledger.Snapshot();
            (jobs[0].Stage,jobs[0].Carrier)=(FreightStage.Carried,0);
            Require(ledger.Restore(jobs,ledger.Credits,3) && ledger.Unsecured,"a case in hand");
            Stand(Quaternion.Inverse(game.Rotation)*new Vector3(16,0,0)+Vector3.up*.1f);
            yield return null;
            // Whoever holds it is outside when the ship goes. Only a crewmate could be, so ask directly.
            typeof(Expedition).GetMethod("CastOff",Inner).Invoke(game,null);
            Require(ledger[0].Stage==FreightStage.Ground && !ledger.Unsecured && ledger.CanCancel(game,0)==null,"it stays where its bearer stood");
            int credits=ledger.Credits;
            Require(ledger.Cancel(game,0) && ledger.Credits==credits && ledger[0]==null,"written off, the bay is free and nothing is paid back");
            Sit();
            yield return null;
        }

        static IEnumerator Winched()
        {
            var trike=game.Trike;
            var perch=new Perch { World=2,East=1000,North=2000,Level=30,Pose=Quaternion.identity };
            Require(trike.RestoreLeft(perch,false),"the trike stands on another planet");
            Require(game.CargoRamp.CanDeploy(game) && game.ToggleCargoRamp(),"open the stern");
            for(int i=0;i<160 && !game.CargoRamp.Open;i++) yield return null;
            Stand(new(1,.09f,-16.65f));
            typeof(Expedition).GetProperty("Seat").SetValue(game,Expedition.Station.Walking);
            yield return null;
            yield return Aim(CargoRamp.InsideButton);
            Require(game.Prompt.Contains("Have the Trike brought back"),"the ramp switch offers it: "+game.Prompt);
            yield return Tap(Key.R);
            Require(trike.Docked && trike.Left==null && trike.Root.gameObject.activeSelf && !trike.Crowded && Stray("Trike",out _)==null,"and R brings it to its berth");
        }
    }
}
