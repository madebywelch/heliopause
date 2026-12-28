using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // Two players and the slings under the captain's ship. The guest hangs a box with his own hands, both
    // see the same, and he also sees it from his own ship. python3 run.py slings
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
                    var job=jobs[i]=CourierManifest.Offer(OceanWorld.World,(OceanWorld.World+1)%3,FreightKind.Dispatch);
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
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
