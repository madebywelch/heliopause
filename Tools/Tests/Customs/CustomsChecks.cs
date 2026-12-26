using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;
using Result=Heliopause.CustomsSweep.Outcome;

namespace Heliopause
{
    public static class CustomsChecks
    {
        static void Expect(bool condition,string reason)
        {
            if(!condition) throw new InvalidOperationException("Customs: "+reason);
        }

        public static void Validate()
        {
            const float range=CustomsSweep.Range,scan=CustomsSweep.ScanSeconds,hold=CustomsSweep.HoldSeconds;
            var sweep=new CustomsSweep();
            sweep.Step(scan,range+1,true,true);
            sweep.Step(scan,range,false,true);
            sweep.Step(scan,float.NaN,true,true);
            sweep.Step(float.NaN,0,true,true);
            sweep.Step(-1,0,true,true);
            Expect(!sweep.Scanning && sweep.Scan==0 && sweep.Held==0,"invalid contact");
            sweep.Step(2,range,true,false);
            sweep.Step(.5f,range,false,false);
            Expect(!sweep.Scanning && Math.Abs(sweep.Scan*scan-1)<.001,"terrain masks contact");
            sweep.Step(1,range+1,true,false);
            Expect(sweep.Scan==0,"breaking range clears the fix");
            sweep.Step(hold-.1f,range,true,true);
            sweep.Step(.01f,range,true,false);
            Expect(sweep.Held==0,"release cancels surrender");
            Expect(sweep.Step(hold,range,true,true)==Result.Surrendered,"voluntary surrender");
            Expect(sweep.Step(scan*2,range,true,false)==Result.Pending,"completed surrender is final");

            foreach(int rate in new[]{5,30,60,144})
            {
                sweep=default;
                int frames=(int)(scan*rate);
                for(int i=1;i<frames;i++)
                    Expect(sweep.Step(1f/rate,range,true,false)==Result.Pending,"early seizure");
                Expect(sweep.Step(1f/rate,range,true,false)==Result.Seized,"scan duration depends on frame rate");
                Expect(sweep.Step(scan,range,true,false)==Result.Pending,"repeated seizure");
            }
            sweep=default;
            sweep.Step(scan-hold+.1f,range,true,false);
            Expect(sweep.Step(2,range,true,true)==Result.Seized,"late surrender on slow frame");
            sweep=default;
            sweep.Step(scan-hold,range,true,false);
            Expect(sweep.Step(2,range,true,true)==Result.Surrendered,"simultaneous surrender");

            // Both a full lock and a low, clear approach must be possible on
            // the same patrol. A west-side approach gets the longer opening.
            int threatened=0,sheltered=0;
            for(int i=0;i<Customs.PatrolSeconds;i++)
            {
                var craft=Customs.Patrol(i);
                craft.x+=FreightRoute.Apron;
                if(craft.sqrMagnitude<range*range) threatened++;
                else sheltered++;
                float window=Customs.LandingWindow(i);
                bool clear=craft.x*craft.x+craft.z*craft.z>range*range;
                Expect(clear==(window>0),"landing prediction disagrees with patrol position");
                Expect((window>0)!=(Customs.LandingWindow(i+Math.Abs(window)+.01)>0),
                    "landing countdown ends at the wrong phase");
            }
            Expect(threatened>scan && sheltered>scan,"no playable patrol window");
            Expect(Customs.Fine(null)==0 &&
                Customs.Fine(new Shipment{Kind=FreightKind.Trade,Fee=1234})==0 &&
                Customs.Fine(new Shipment{Kind=FreightKind.Contraband,Fee=1234})==308,
                "fine applies only to contraband");
        }

        // Dedicated muted Sounder run. The flight ends after this scenario.
        public static void Approach(Expedition game,Keyboard keys)
        {
            Expect(Application.isBatchMode && Sounder.Active && game.Seat==Expedition.Station.Helm,
                "requires a fresh Sounder at the helm");
            var ledger=game.Manifest;
            var scanner=game.Inspection;
            var site=LandingSite.Current;
            Shipment Case(int slot,int origin,int world,FreightKind kind)
            {
                var job=CourierManifest.Offer(origin,world,kind);
                job.Id=Guid.NewGuid().ToString("N");
                job.Slot=slot;
                job.Stage=FreightStage.Secured;
                job.LoadedOnce=true;
                job.DropEast=site.East+FreightRoute.Apron;
                job.DropNorth=site.North+110;
                job.PickupEast=site.East;
                job.PickupNorth=site.North;
                return job;
            }
            void Step(int frames)
            {
                for(int i=0;i<frames;i++) scanner.Tick(game,.125f);
            }
            void Reset(int wallet,bool safe=false)
            {
                var illegal=Case(0,1,0,FreightKind.Contraband);
                var dispatch=Case(1,2,0,FreightKind.Dispatch);
                var other=Case(2,0,1,FreightKind.Contraband);
                Expect(ledger.Restore(new[]{safe?null:illegal,dispatch,other},wallet,3,1),"restore manifest mixed");
            }
            Reset(5000);
            BinarySystem.Reset(Customs.PatrolSeconds/2);
            Step(100);
            Expect(!scanner.Scanning && ledger.Count==3 && ledger.Credits==5000,"customs in port no penalty");
            game.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+78,Vector3.zero);
            BinarySystem.Reset(0);
            Step(90);
            Expect(!scanner.Scanning && ledger.Count==3,"customs timed pass");
            BinarySystem.Reset(Customs.PatrolSeconds/2);
            Step(18);
            Expect(scanner.Scanning && scanner.Status.Length>0,"real vessel under scan "+scanner.Status);
            var drone=GameObject.Find("Customs / twin duct patrol");
            Expect(drone && drone.GetComponent<MeshRenderer>().enabled,"scanner missing from scene");
            var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(blocker.GetComponent<BoxCollider>());
            blocker.AddComponent<MeshCollider>();
            blocker.transform.position=drone.transform.position*.5f;
            blocker.transform.localScale=Vector3.one*16;
            Physics.SyncTransforms();
            Step(24);
            Expect(!scanner.Scanning,"customs real mesh blocker cleared lock");
            Object.DestroyImmediate(blocker);
            Step(40);
            ledger.Select(2);
            Step(31);
            Expect(ledger.Count==3,"seizure before full contact");
            Step(1);
            int expected=5000-Customs.Fine(CourierManifest.Offer(1,0,FreightKind.Contraband));
            Expect(ledger.Credits==expected && ledger[0]==null && ledger[1].Inspected && ledger[2]!=null,
                "seizure must preserve legal cargo and other destinations");
            Step(128);
            Expect(ledger.Credits==expected,"customs one debit per seizure");
            Reset(5000);
            InputSystem.QueueStateEvent(keys,new KeyboardState(Key.Y));
            InputSystem.Update();
            Step(12);
            InputSystem.QueueStateEvent(keys,new KeyboardState());
            InputSystem.Update();
            Expect(ledger.Credits==5000 && ledger[0]==null && ledger[1].Inspected && ledger[2]!=null,"real surrender no fine");
            Reset(4);
            Step(72);
            Expect(ledger.Credits==0 && ledger[0]==null,"insufficient funds fine capped");
            Reset(5000,true);
            Step(1);
            Expect(ledger[1].Inspected && ledger.Credits==5000 && !scanner.Scanning,"legal auto clear");
            Debug.Log("PASS customs mixed shipment, terrain, surrender, seizure and credits");
        }
    }
}
