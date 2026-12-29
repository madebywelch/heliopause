using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // Two players and the slings under the captain's ship. The guest hangs a box with his own hands, both
    // see the same, and he also sees it from his own ship. CREW_PILLOW=1 python3 run.py slings adds the tank.
    public sealed partial class TwoPilots
    {
        static bool Slinging=>Environment.GetEnvironmentVariable("CREW_SLINGS")=="1";

        static int Hanging(CourierManifest m)
        {
            int n=0;
            for(int i=0;i<m.Capacity;i++) if(m[i] is { Stage:FreightStage.Slung, Leaving:false, Haul:>=1 }) n++;
            return n;
        }
        static int Standing(CourierManifest m)
        {
            int n=0;
            for(int i=0;i<m.Capacity;i++) if(m[i]?.Stage==FreightStage.Ground) n++;
            return n;
        }
        static int Drawn(Transform slings)
        {
            int n=0;
            if(slings) foreach(Transform part in slings) if(part.name.StartsWith("Slung")) n++;
            return n;
        }

        // In a window the test's keyboard does not reach the walker, so what he sees and what E does are
        // asked for directly. Everything after that goes over the wire like any press of a key.
        void Hand(string what) => typeof(Expedition).GetMethod(what,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,null);
        string Offered() { Hand("Focus"); return game.Prompt; }

        IEnumerator PairOfSlings()
        {
            // It runs in windows, where the game sets the volume itself.
            AudioListener.pause=true;
            crew.Shelf=Role+".";
            crew.OpenMenu();
            crew.Name=IsHost ? Captain : Visitor;
            crew.Address="127.0.0.1";
            if(IsHost) crew.Host(); else crew.Join();
            yield return Wait("connected",()=>crew.Active && !game.AtTitle && crew.Me!=null,60);
            if(crew.MenuOpen) crew.CloseMenu();
            if(IsHost) System.IO.File.WriteAllText(System.IO.Path.Combine(Run,"listening"),"");
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,60);
            (host,guest)=(0,1);
            Verify(game.Hull.Slings!=null,"her plan has slings");
            yield return Wait("both landed",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            var bay=game.Hull.Slings;
            float side=bay.Side;
            if(IsHost)
            {
                var jobs=new Shipment[4];
                for(int i=0;i<4;i++)
                {
                    var job=jobs[i]=CourierManifest.CargoFixture.Sample(OceanWorld.World,(OceanWorld.World+1)%3,FreightKind.Dispatch);
                    (job.Id,job.Slot,job.LoadedOnce,job.Stage)=(Guid.NewGuid().ToString("N"),i,true,FreightStage.Ground);
                    job.Spot=game.Ashore(new Pose(new Vector3(side*(bay.Flank+.6f),0,bay.Row(i)),Quaternion.Euler(0,90,0)));
                }
                Verify(game.Manifest.Restore(jobs,1000,0),"four boxes beside the captain's ship");
                Act(CrewAction.Invite,guest);
            }
            else
            {
                yield return Wait("invited",()=>crew.Can(CrewAction.Accept,host));
                Act(CrewAction.Accept,host);
            }
            yield return Wait("one party",()=>Find(host).Leader==Find(guest).Leader);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("guest aboard",()=>Find(guest).Aboard==host && (IsHost || game.Freight.Count==4 && game.FreightLanded));
            yield return Sync("aboard");
            if(!IsHost)
            {
                yield return Wait("he has slings on this deck",()=>game.Cargo.Slings!=null);
                Verify(game.Freight[1].Spot.Locate(game,out var box),"the second box is here");
                Place(box.position+new Vector3(side*1.2f,.02f,0));
                yield return null;
                yield return AimControl(box.position);
                yield return Wait("a box to pick up",()=>Offered().Contains("Pick up"),10);
                Hand("Interact");
                yield return Wait("box in his hands",()=>game.Freight.CarriedBy(guest)!=null);
                yield return AimControl(new Vector3(side*(bay.Flank-.6f),bay.Rim,bay.Row(1)));
                yield return Wait("the slings offer to take it",()=>Offered().Contains("Hang it in the slings"),10);
                Hand("Interact");
            }
            yield return Wait("one box hangs for both",()=>Hanging(game.Freight)==1 && Drawn(GameObject.Find(game.ObservedHull.Name+" cargo/Slings")?.transform)==1,60);
            yield return Sync("one");
            if(!IsHost)
            {
                Place(new Vector3(side*(bay.Flank+2.2f),.02f+bay.Ground,bay.Row(2)));
                yield return null;
                yield return AimControl(new Vector3(side*(bay.Flank-.3f),bay.Rim+.35f,bay.Row(2)));
                yield return Wait("the rest is offered",()=>Offered().Contains("Take in"),10);
                Hand("Interact");
            }
            yield return Wait("all four hang for both",()=>Hanging(game.Freight)==4 && Standing(game.Freight)==0,60);
            yield return Sync("four");
            if(!IsHost) Act(CrewAction.Return,guest);
            yield return Wait("guest back on his own ship",()=>Find(guest).Aboard==guest);
            if(!IsHost)
                yield return Wait("he sees four below the other ship",()=>Drawn(GameObject.Find("Remote "+Find(host).Hull.Name+"/Slings")?.transform)==4);
            yield return Sync("seen");
            if(IsHost) Verify(game.Cargo.Slings.All(-1),"the captain lets them down");
            yield return Wait("four stand on the ground for both",()=>Standing(IsHost ? game.Manifest : Find(host).Mirror)==4,40);
            yield return Sync("down");
            if(Environment.GetEnvironmentVariable("CREW_PILLOW")=="1") yield return PairWithTank();
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        IEnumerator PairWithTank()
        {
            if(IsHost)
            {
                Verify(game.Hull==ShipType.Swift && OceanWorld.World==0,"Swift landed on Vesper");
                Verify(game.Manifest.Restore(Array.Empty<Shipment>(),1000),"previous freight cleared");
                var slings=game.Cargo.Slings;
                Pose at=default;
                yield return Wait("clear ground for the tank",()=>slings.Hung==0 && !slings.Moving && slings.PillowSpot(out at));
                var tank=CourierManifest.CargoFixture.Sample(OceanWorld.World,OchreStorms.World,FreightKind.Pillow);
                tank.Id=Guid.NewGuid().ToString("N");
                tank.Grams=Pillow.Batch(Pillow.Kind(tank.Origin));
                tank.Stage=FreightStage.Ground;
                tank.Spot=Perch.Capture(game,at.position,at.rotation);
                Verify(game.Manifest.Restore(new[]{tank},1000),"sealed oil tank beside the captain's ship");
            }
            yield return Sync("tank-issued");
            if(!IsHost)
            {
                yield return Wait("ready to board again",()=>crew.Can(CrewAction.Board,host));
                Act(CrewAction.Board,host);
            }
            yield return Wait("both see the tank beside Swift",()=>Find(guest).Aboard==host && game.FreightLanded &&
                game.Cargo.Slings!=null && game.Freight.Count==1 && game.Freight[0] is { Kind:FreightKind.Pillow, Stage:FreightStage.Ground });
            string id=game.Freight[0].Id;
            Verify(game.Freight[0].Grams==498000 && game.Mass.CargoKg==0,"sealed tank on the ground adds no mass");
            yield return Sync("tank-ready");
            if(!IsHost) yield return PressTankPlate("slings in","Hoist pillow tank");
            yield return Wait("guest hoisted the tank for both",()=>Hanging(game.Freight)==1 && game.Cargo.Slings.PillowLoad?.Id==id,40);
            Verify(game.Freight[0] is { LoadedOnce:true, Carrier:-1, Grams:498000 } && game.Mass.CargoKg==503,
                "Swift carries 498 kg of oil and the 5 kg wrap");
            yield return Sync("tank-up");
            if(!IsHost) yield return PressTankPlate("slings out","Lower pillow tank");
            yield return Wait("guest lowered the tank for both",()=>game.Freight[0] is { Stage:FreightStage.Ground, LoadedOnce:true } &&
                game.Cargo.Slings.PillowLoad==null,40);
            var down=game.Freight[0];
            Verify(down.Id==id && down.Grams==498000 && down.Spot.Locate(game,out _) && game.Mass.CargoKg==0,
                "the same sealed tank stands ashore and Swift is unladen");
            yield return Sync("tank-down");
        }

        IEnumerator PressTankPlate(string field,string prompt)
        {
            var plate=Array.Find(crew.Deck.Rig.Plan.touchPlates,p=>Array.IndexOf(p.fields,field)>=0);
            Verify(plate!=null,"hatch plate for "+field);
            var at=plate.center+Vector3.Cross(plate.normal,plate.up).normalized*(plate.fields[0]==field ? -.036f : .036f);
            Place(new Vector3(at.x+plate.normal.x*1.15f,game.ObservedHull.Slings.Ground+.02f,at.z+.25f));
            yield return Wait("guest outside at the hatch",()=>game.Outside && Find(guest).Frame.Outside);
            yield return AimControl(at);
            yield return Wait("plate offers "+prompt,()=>Offered().Contains(prompt),10);
            Hand("Interact");
        }
    }
}
