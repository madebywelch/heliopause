#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The Drover as part of the ship: its berth beside the trike, the cases on
    // its bed, its air and service line, a crash with it aboard, and the save.
    public static partial class VehicleChecks
    {
        static object Call(object on,string method,params object[] with) => on.GetType().GetMethod(method,Hidden).Invoke(on,with);

        // Stand somewhere, look at something, and read what the game offers.
        static string Look(Vector3 feet,Vector3 at)
        {
            game.GetComponent<CharacterController>().enabled=false;
            game.transform.position=feet;
            game.eyes.transform.position=feet+Vector3.up*1.62f;
            game.eyes.transform.LookAt(at);
            Physics.SyncTransforms();
            Call(game,"Focus");
            return game.Prompt;
        }

        static readonly string[] Ids={"e54520cabfe546078e1aa18c6cd51200","e54520cabfe546078e1aa18c6cd51201","e54520cabfe546078e1aa18c6cd51202"};

        static void Cases(params FreightStage[] stages)
        {
            var jobs=new Shipment[stages.Length];
            for(int i=0;i<jobs.Length;i++)
            {
                var job=jobs[i]=Shipment.EmptyBox();
                (job.Id,job.Slot,job.Stage,job.Carrier)=(Ids[i],i,stages[i],stages[i]==FreightStage.Carried?game.FreightPeer:-1);
                if(stages[i]==FreightStage.Strapped) job.Bed=2+i;
            }
            Require(game.Manifest.Restore(jobs,1200),"cases "+string.Join(", ",stages));
        }

        // The pilot fetches the next case. It keeps what the others have become.
        static void Fetch(int slot)
        {
            var jobs=game.Manifest.Snapshot();
            (jobs[slot].Stage,jobs[slot].Carrier)=(FreightStage.Carried,game.FreightPeer);
            Require(game.Manifest.Restore(jobs,1200),$"case {slot+1} in hand");
        }

        static IEnumerator Stowage()
        {
            // Suit, bottle and hose are only used where nobody can breathe.
            FoulAir.Set(game,true);
            Moor();
            yield return null;
            Require(game.Vehicles.Count==2 && game.Trike is { Docked:true, Serial:0 } && game.Drover is { Docked:true, Serial:1, Fitted:2 } &&
                !game.Trike.Crowded && !game.Drover.Crowded && game.Drover.Air==TrikeTether.Capacity,"a new Dray has the trike and the Drover in their berths, charged");
            rover=game.Drover;
            float gap=(game.Trike.Root.position.z-1.12f)-(rover.Root.position.z+1.285f);
            Note(gap>.61f,$"{1000*gap:F0} mm between them");
            Passage();
            Service();
            Straps();
            yield return Ride();
            yield return Crash();
            Air();
            yield return Saves();
            rover.Stow(0,0);
            rover.Stow(1,0);
            game.Trike.Tether.Restore(TrikeTether.Capacity);
            Cases();
            Moor();
            rover.Return();
            Require(bad==0,$"{bad} numbers out of bounds in the hold");
        }

        // The pilot's own capsule, pushed along like the game moves it.
        static void Passage()
        {
            var motor=game.GetComponent<CharacterController>();
            float Walk(params Vector2[] way)
            {
                motor.enabled=false;
                game.transform.position=new(way[0].x,.09f,way[0].y);
                motor.enabled=true;
                Physics.SyncTransforms();
                float off=0;
                for(int i=1;i<way.Length;i++)
                {
                    for(int k=0;k<600;k++)
                    {
                        var left=way[i]-new Vector2(game.transform.position.x,game.transform.position.z);
                        if(left.magnitude<.02f) break;
                        var step=Vector2.ClampMagnitude(left,.02f);
                        motor.Move(new Vector3(step.x,-.02f,step.y));
                    }
                    off=Mathf.Max(off,(way[i]-new Vector2(game.transform.position.x,game.transform.position.z)).magnitude);
                }
                return off;
            }
            var dockAt=game.Hull.Garage.Cells;
            float ramp=Walk(new(.45f,3.4f),new(.45f,-7.4f)),
                dock=Walk(new(.45f,3.4f),new(.45f,dockAt.z),new(-1.2f,dockAt.z)),
                back=Walk(new(-1.2f,dockAt.z),new(.45f,dockAt.z),new(.45f,-4.2f));
            Note(ramp<.03f && dock<.05f && back<.05f,$"a suited pilot walks from engineering to the ramp, between the vehicles to the fuel cell dock, and back to the Drover, off the line by {1000*ramp:F0} {1000*dock:F0} {1000*back:F0} mm");
            motor.enabled=false;
            var held=game.Cells.Ledger.At(CellPlace.Dock,game.FreightPeer,0);
            string cell=Look(new(-1.2f,.09f,dockAt.z),dockAt+CellDock.Facing*CellDock.Seat(held.Slot)), bay=Look(new(.3f,.09f,-4.2f),rover.Frame.Body.TransformPoint(rover.Spec.Cells[1].position));
            Note(cell.Contains("E   Release fuel cell") && bay.Contains("E   Release fuel cell") && bay.Contains("F   Drive"),$"E takes a cell from the dock behind it and from its own drawer: '{cell}', '{bay}'");
            string seat=Look(new(.3f,.09f,-4.2f),rover.Root.TransformPoint(.3f,.85f,-.25f));
            Note(seat.StartsWith("F   Drive Drover") && seat.Contains("R   Connect charger and O2"),$"at the seat: '{seat}'");
        }

        static void Service()
        {
            var trike=game.Trike;
            foreach(var v in new Vehicle[]{trike,rover}) { v.RestoreCharge(2); v.Tether.Restore(300); }
            string one=trike.ToggleService(), two=rover.ToggleService();
            Require(trike.Servicing && rover.Servicing && !rover.Mount(),$"both service lines connect at once, '{one}', '{two}'");
            for(int i=0;i<60*20;i++) { trike.TickService(1f/60); rover.TickService(1f/60); }
            Note(Mathf.Abs(rover.ChargeKWh-3.2f)<.01f && Mathf.Abs(trike.ChargeKWh-3.2f)<.01f && rover.Air>390 && trike.Air>390,
                $"in 20 s the Drover goes from 2 to {rover.ChargeKWh:F2} kWh and 300 to {rover.Air:F0} s of air, the trike to {trike.ChargeKWh:F2} and {trike.Air:F0}");
            trike.DisconnectService();
            rover.DisconnectService();
            foreach(var v in new Vehicle[]{trike,rover}) { v.RestoreCharge(Vehicle.BatteryKWh); v.Tether.Restore(TrikeTether.Capacity); }
        }

        // One pilot, one case at a time, two receivers.
        static void Straps()
        {
            var manifest=game.Manifest;
            Cases(FreightStage.Carried,FreightStage.Secured,FreightStage.Secured);
            Require(Outside(game,rover),"the Drover waits beside the ship");
            Vector3 Tail(float x) => rover.Root.TransformPoint(x,.09f,-1.75f);
            var bed=rover.Root.TransformPoint(0,.8f,-1.1f);
            string first=Look(Tail(0),bed);
            Require(first.Contains("E   Strap down") && first.Contains("F   Strap case to Drover and drive"),$"case in hand at the bed: '{first}'");
            Call(game,"Interact");
            Require(manifest[0].Stage==FreightStage.Strapped && manifest[0].Bed==3 && manifest.CarriedBy(game.FreightPeer)==null &&
                game.Mass.CargoKg==manifest[1].Kilograms+manifest[2].Kilograms,"E straps it to the nearest receiver. The ship does not weigh it yet");
            Fetch(1);
            Look(Tail(0),bed);
            Require(manifest.Act(game,1,FreightAction.Strap,game.FreightPeer,3)==false,"one receiver takes one case");
            game.Mount(rover);
            rover.ShowFreight();
            Require(rover.Riding && manifest[1].Stage==FreightStage.Strapped && manifest[1].Bed==2 && Mathf.Abs(rover.FreightKg-manifest[0].Kilograms-manifest[1].Kilograms)<.001f,
                $"F straps the second and takes the seat with {rover.FreightKg:F0} kg behind");
            Require(!manifest.Act(game,0,FreightAction.Unstrap,game.FreightPeer),"nobody unstraps a case under a driver");
            rover.ReleaseRider();
            typeof(Expedition).GetProperty("Seat").SetValue(game,Expedition.Station.Walking);
            Require(manifest[0].Stage==FreightStage.Strapped && manifest[1].Stage==FreightStage.Strapped && rover.Loaded,"both stay on the bed when the driver steps off");
            Fetch(2);
            string full=Look(Tail(0),bed);
            Require(full.StartsWith("Both receivers full") && !Try(()=>game.Mount(rover)),$"a third case finds no room: '{full}'");
            Cases(FreightStage.Strapped,FreightStage.Strapped);
            rover.ShowFreight();
            string off=Look(Tail(0),rover.Frame.Mounts[1].position);
            Require(off.Contains("E   Unstrap") && off.Contains("F   Drive"),$"empty hands at a strapped case: '{off}'");
            Call(game,"Interact");
            Require(manifest.CarriedBy(game.FreightPeer)==manifest[1] && manifest[1].Stage==FreightStage.Carried,"E lifts off the case in sight");
            Require(manifest.Act(game,1,FreightAction.Strap,game.FreightPeer,3),"and it goes back on");
            bool Try(Action act) { act(); return rover.Riding; }
        }

        // Driven for real with the game running, then stowed with its load.
        static IEnumerator Ride()
        {
            Cases(FreightStage.Strapped,FreightStage.Strapped);
            rover.ShowFreight();
            Look(rover.Root.TransformPoint(1.75f,.09f,0),rover.Root.TransformPoint(0,.7f,0));
            game.Mount(rover);
            Require(rover.Riding,"take the seat");
            Press();
            yield return null;
            yield return null;
            Press(Key.I);
            yield return null;
            var from=rover.Root.position;
            for(int i=0;i<60;i++) { Press(Key.W); yield return null; }
            var heard=new SortedSet<string>();
            foreach(var voice in rover.Root.GetComponentsInChildren<AudioSource>()) if(voice.clip && voice.volume>0) heard.Add(voice.clip.name);
            Note(heard.Contains("DroverLoad") && !heard.Contains("TrikeLoad") &&
                (heard.Contains("DroverTyreSoil") || heard.Contains("DroverTyreRock")),$"it speaks with its own voices: {string.Join(", ",heard)}");
            Press(Key.Tab);
            yield return null;
            Press();
            yield return null;
            bool life=rover.Scope.Active;
            var screen=rover.Frame.Body.Find("Drover instruments");
            Note(screen && screen.gameObject.activeInHierarchy && life,$"the display on the dash turns to LIFE, screen {(bool)screen}, powered {rover.Powered}, {rover.Guide}");
            Press(Key.Tab);
            yield return null;
            Press(Key.Space);
            for(int i=0;i<60;i++) yield return null;
            Note(!rover.Scope.Active && (rover.NavTarget-game.CargoRamp.Tip).magnitude<30,$"and back to NAV, which leads to the ship");
            float drift=0;
            for(int i=0;i<2;i++) drift=Mathf.Max(drift,Vector3.Distance(rover.Frame.Mounts[i].GetChild(0).position,rover.Frame.Mounts[i].position));
            Note(Vector3.Distance(from,rover.Root.position)>2 && drift<.001f && rover.Connected && rover.Air<TrikeTether.Capacity && game.Air>99.9f,
                $"{Vector3.Distance(from,rover.Root.position):F1} m with two cases down, {TrikeTether.Capacity-rover.Air:F1} s of its own air breathed");
            Press(Key.E);
            yield return null;
            Require(rover.Riding,"E does not throw the driver out");
            Press();
            yield return null;
            Press(Key.F);
            yield return null;
            Press();
            yield return null;
            Require(!rover.Riding && game.Seat==Expedition.Station.Walking,"F does");
            game.transform.position=new(0,.09f,-8);
            rover.Return();
            yield return null;
            yield return null;
            var manifest=game.Manifest;
            Require(rover.Docked && manifest[0].LoadedOnce && manifest[1].LoadedOnce && !manifest.Unsecured && manifest.SecuredCount==2 &&
                Mathf.Abs(game.Mass.CargoKg-manifest[0].Kilograms-manifest[1].Kilograms)<.01f,"in the hold its cases count as loaded, once each in the ship's mass");
        }

        // Three hard landings, the last one on the roof. The deck carries them
        // through all of it, so nothing may leave its place by a hair.
        static IEnumerator Crash()
        {
            game.Trike.Lashed=rover.Lashed=true;
            foreach(var (roll,pitch,speed) in new[]{(0f,0f,9f),(38f,14f,13f),(172f,-20f,13f)})
            {
                Moor();
                game.damage.Service();
                yield return null;
                var was=new List<(Transform part,Vector3 at,Quaternion facing)>();
                foreach(var v in game.Vehicles) was.Add((v.Root,v.Root.position,v.Root.rotation));
                for(int i=0;i<2;i++) was.Add((rover.Frame.Mounts[i].GetChild(0),Vector3.zero,rover.Frame.Mounts[i].GetChild(0).localRotation));
                Call(game,"Lift",true,false);
                Require(game.Hovering,"the ship lifts with the Drover loaded in the hold");
                for(int i=0;i<20;i++) yield return null;
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+14,new Vector3(4,-speed,6));
                game.StopTurn(game.Rotation*Quaternion.Euler(pitch,0,roll));
                float worst=0,lean=0,tilt=0,sag=0;
                int hits=0;
                for(int i=0;i<30*12 && !game.Lost;i++)
                {
                    yield return null;
                    hits=Mathf.Max(hits,game.Local.ImpactCount);
                    tilt=Mathf.Max(tilt,Vector3.Angle(game.Rotation*Vector3.up,Vector3.up));
                    for(int k=0;k<was.Count;k++)
                    {
                        var (part,at,facing)=was[k];
                        worst=Mathf.Max(worst,Vector3.Distance(k<2?part.position:part.localPosition,at)+.01f*Quaternion.Angle(k<2?part.rotation:part.localRotation,facing));
                    }
                    lean=Mathf.Max(lean,Mathf.Abs(Springs.Roll*Mathf.Rad2Deg));
                    sag=Mathf.Max(sag,Mathf.Abs(Springs.Heave));
                }
                Note(hits>0 && worst<.0005f && lean<12 && sag<.2f && rover.Docked && game.Trike.Docked && game.Manifest[0].Stage==FreightStage.Strapped,
                    $"crash at {speed:F0} m/s rolled {roll:F0} deg: {hits} impacts, ship tilts up to {tilt:F0} deg, vehicles and cases move {1000*worst:F2} mm on the deck, the Drover leans {lean:F1} deg and sinks {1000*sag:F0} mm on its springs, case at {game.Manifest[0].Condition:P0}");
            }
            game.Trike.Lashed=rover.Lashed=false;
            Moor();
            game.damage.Service();
            yield return null;
        }

        static void Air()
        {
            Require(Outside(game,rover),"beside the ship once more");
            rover.Tether.Restore(TrikeTether.Capacity);
            game.Trike.Park(rover.Root.TransformPoint(-2.6f,.3f,0),rover.Root.eulerAngles.y);
            Physics.SyncTransforms();
            // The ship lay on its back a moment ago, and the walker is still coming upright.
            void Stand(float x,float z) { FoulAir.Now(game); game.transform.position=rover.Root.TransformPoint(x,.09f,z); game.Feet.Reset(); Physics.SyncTransforms(); }
            Stand(1.5f,-.5f);
            float suit=game.SuitSeconds;
            for(int i=0;i<30;i++) game.LifeSupport(1f/30);
            Require(game.OnSuit && rover.Connected && !game.Trike.Connected && game.SuitSeconds==suit && game.AirLine==rover.Tether,"a walker beside its swivel breathes from its bottles");
            Stand(-1.4f,-.5f);
            for(int i=0;i<5;i++) game.LifeSupport(1f/30);
            Require(rover.Connected!=game.Trike.Connected,"between two vehicles only one hose is on the belt");
            Stand(14,0);
            game.LifeSupport(1f/30);
            Require(!rover.Connected && !game.Trike.Connected && game.SuitSeconds<suit,"12 m away the line lets go and the suit takes over");
            game.Trike.Return();
            rover.Return();
            Require(!game.Trike.Crowded && !rover.Crowded && rover.Docked,"both go back to their berths");
        }

        static IEnumerator Ballast()
        {
            var ledger=game.Manifest;
            string id=Ids[2];
            foreach(int receiver in new[]{2,3})
            {
                Cases(FreightStage.Carried);
                Require(ledger.Act(game,0,FreightAction.Strap,game.FreightPeer,receiver) &&
                    !ledger.AttachBed(game,id,27500) && ledger.Count==1 && ledger.StrappedTo(receiver)?.Id==Ids[0],
                    $"ballast leaves occupied receiver {receiver} alone");
            }
            Cases();
            Require(ledger.AttachBed(game,id,27500) && ledger.Count==1 && ledger.StrappedTo(2)==ledger.StrappedTo(3) &&
                ledger[0].Id==id && rover.FreightKg==27.5f && game.Mass.CargoKg==27.5f,
                "one 27.5 kg ballast case across both Drover receivers");
            // Allow the 350 ms clamp stroke and disposal of the previous cases.
            for(int i=0;i<15;i++) yield return null;
            var mounts=rover.Frame.Mounts;
            Require(mounts[0].childCount==1 && mounts[1].childCount==0 &&
                Vector3.Distance(mounts[0].GetChild(0).position,(mounts[0].position+mounts[1].position)*.5f)<.001f &&
                mounts[0].GetChild(0).TryGetComponent<KeeperBed>(out var twin) && twin.transform.localScale==Vector3.one &&
                (twin.GetComponent<MeshFilter>().sharedMesh.bounds.size-FreightCase.BedSize).magnitude<.003f &&
                rover.Frame.Body.Find("Bed straps").gameObject.activeSelf &&
                !rover.Frame.Body.Find("Straps 1").gameObject.activeSelf && !rover.Frame.Body.Find("Straps 2").gameObject.activeSelf,
                "the long belts alone close over one centred 460 by 360 by 560 mm case");
            var other=Shipment.EmptyBox();
            (other.Stage,other.Slot,other.Bed)=(FreightStage.Strapped,1,3);
            Require(!ledger.Restore(new[]{other,ledger[0]},0) && !ledger.Restore(new[]{ledger[0],other},0) &&
                !ledger.Act(game,0,FreightAction.Unstrap,game.FreightPeer) && !ledger.DetachBed(game,Ids[1]),
                "neither overlapping save order nor a single-case lift splits the bed");
            Require(game.Cargo.Hook(rover) && game.Cargo.Crane is DrayCrane crane && crane.Load==rover.Kilograms+27.5f &&
                !ledger.DetachBed(game,id) && rover.ToBerth(),"the crane lifts the whole Drover with ballast once");
            Journey.Save(game);
            var saved=new JourneyStore(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")).Latest;
            Cases();
            Require(saved!=null && saved.Valid() && saved.Cargo.Length==1 && ledger.RestoreSaved(saved) &&
                ledger.StrappedTo(2)?.Id==id && ledger.StrappedTo(3)?.Grams==27500 &&
                ledger.DetachBed(game,id) && ledger.Count==0 && !rover.Loaded && !ledger.DetachBed(game,id),
                "one saved ballast identity unloads once and frees both straps");
        }

        static IEnumerator Saves()
        {
            var trike=game.Trike;
            var ledger=game.Cells.Ledger;
            Journey.Start(game,404);
            yield return Ballast();
            Cases(FreightStage.Strapped,FreightStage.Strapped);
            // They have changed places since they were built.
            trike.Solid=rover.Solid=false;
            Vector3 there=new(-.45f,0,2.4f),here=new(-.85f,0,-3.9f);
            Require(rover.RestorePark(there,Quaternion.Euler(0,178,0)) && trike.RestorePark(here,Quaternion.Euler(0,184,0)),"the two swap places in the hold");
            trike.Solid=rover.Solid=true;
            rover.RestoreCharge(3.3f);
            rover.Tether.Restore(456);
            trike.Tether.Restore(789);
            Journey.Save(game);
            var store=new JourneyStore(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"));
            var dray=store.Latest;
            Require(dray!=null && dray.Valid() && dray.Hull==ShipType.Dray && dray.Trike.Parked && dray.Drover.Parked &&
                dray.Trike.Position==here && dray.Drover.Position==there &&
                dray.Cells.Length==6 && dray.Cargo.Length==2 && dray.Cargo[0].Bed==2 && dray.Cargo[1].Bed==3,
                "the saved Dray keeps both parking positions, six cells and both strapped cases");

            string text=JsonUtility.ToJson(dray);
            trike.Return();
            rover.Return();
            rover.RestoreCharge(1);
            rover.Tether.Restore(1);
            Cases();
            var saved=JsonUtility.FromJson<JourneyRecord>(text);
            Require(saved.Valid() && saved.Hull==game.Hull,"the parked vehicles belong to this hold");
            game.RestoreJourney(saved);
            Require(game.Manifest.Restore(saved.Cargo,saved.Credits),"cargo restored");
            yield return null;
            Require(Vector3.Distance(rover.Root.position,there)<.001f && Vector3.Distance(trike.Root.position,here)<.001f,
                $"restored Drover at {rover.Root.position:F4} expected {there:F4}, trike at {trike.Root.position:F4} expected {here:F4}");
            Require(Mathf.Abs(rover.ChargeKWh-3.3f)<.001f && rover.Air==456 && trike.Air==789 && ledger.All.Count==6,
                $"restored {rover.ChargeKWh} kWh, air {rover.Air} and {trike.Air}, {ledger.All.Count} cells");
            Require(rover.Loaded && rover.FreightKg==10,$"both cases back on the Drover, {rover.FreightKg} kg");

            // The Drover outside at the save, the trike in its berth.
            var astray=JsonUtility.FromJson<JourneyRecord>(text);
            astray.Drover.Parked=false;
            astray.Trike.Position=game.Hull.Garage.Start(rover.Spec).position;
            Require(astray.Valid(),"a journey saved with the Drover left outside");
            game.RestoreJourney(astray);
            Require(Vector3.Distance(rover.Root.position,game.Hull.Garage.Start(rover.Spec).position)<.001f && Vector3.Distance(trike.Root.position,game.Hull.Garage.Start(trike.Spec).position)<.001f &&
                !trike.Crowded && !rover.Crowded && rover.Loaded,"brings it back to its berth with its load, and the trike makes way");

            // As a build before the Drover wrote it.
            var before=JsonUtility.FromJson<JourneyRecord>(text);
            before.Cells=Array.FindAll(before.Cells,c=>c.Slot<2 || c.Place!=CellPlace.Bay);
            before.Cargo=Array.Empty<Shipment>();
            // Its record goes out whole, however deep it nests.
            string old=System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(before),
                "\"DroverAir\":[^,]*,|\"Drover\":\\{(?>[^{}]+|(?<deep>\\{)|(?<-deep>\\}))*(?(deep)(?!))\\},","");
            Require(!old.Contains("Drover"),"a save from before the Drover");
            var past=JsonUtility.FromJson<JourneyRecord>(old);
            Require(past.Valid() && !past.Drover.Present && past.Cells.Length==4,"still reads");
            ledger.Clear();
            game.Cells.Restore(past);
            game.Garage.Restore(past);
            typeof(Garage).GetField("issuedTo",Hidden).SetValue(game.Garage,int.MinValue); // As in a fresh scene.
            game.Garage.Tick();
            Require(rover.Docked && rover.Fitted==2 && rover.ChargeKWh==Vehicle.BatteryKWh && rover.Air==TrikeTether.Capacity && trike.Air==789 && ledger.All.Count==6 &&
                Vector3.Distance(trike.Root.position,game.Hull.Garage.Start(trike.Spec).position)<.001f,"and finds a charged Drover in the hold with the trike moved forward to make room");
        }
    }
}
#endif
