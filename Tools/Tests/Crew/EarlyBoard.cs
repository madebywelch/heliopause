using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        internal bool CutCircuit;
        partial void BeforeCircuitSend(int peer,ref bool drop)
        {
            if(!CutCircuit) return;
            CutCircuit=false;
            drop=true;
            if(IsHost)
            {
                if(game.systems.IsOn("Reading")) throw new InvalidOperationException("Guest switch did not apply");
                game.systems.Toggle("Reading");
            }
            link.Disconnect(core.members[peer].Socket,"Dropped circuit message");
        }

        internal JourneyRecord ParkedForTest => own;
        internal JourneyRecord SavedForTest => notes?.Latest;
    }

    public sealed partial class TwoPilots
    {
        static readonly string BoardingPhase=Environment.GetEnvironmentVariable("CREW_EARLYBOARD");
        static bool BoardingRun=>BoardingPhase is "save" or "resume";
        const uint VisitingHerd=9u<<19|2050u<<7|1;

        static bool VisitingWorld()
        {
            if(!LifeLedger.Dead(VisitingHerd,0,60)) return false;
            foreach(var mark in GroundLog.Order)
                if(mark.Crash && mark.World==0 && mark.Stroke.depth==1.5f &&
                    ImpactField.Sample(0,mark.Stroke.east,mark.Stroke.north)<-1) return true;
            return false;
        }

        void ChangeWorldAboard()
        {
            Verify(crew.Visiting && crew.IsHost,"the visiting pilot is the session's world owner");
            var (x,z)=FreePlace(Find(host).Frame,3);
            var scar=new GroundStroke(GroundStroke.Op.Scar,0,x,z,1.5f,4,Vector2.right,0);
            Verify(ImpactField.Lay(0,scar)==ImpactField.Laid.Done,"a crater committed after boarding");
            var death=LifeLedger.Compose(VisitingHerd,FaunaKinds.Sailback,0,60,LifeClock.Now,LifeCause.People);
            Verify(LifeLedger.Valid(death) && LifeLedger.Add(death),"a new wildlife record committed after boarding");
            LifeLedger.Judge(VisitingHerd,-1);
            crew.Get<CrewMortality>().Share(death);
        }

        IEnumerator CircuitReturn()
        {
            // Put a reachable switch in the hold on both decks.
            var target=new Vector3(.7f,1.5f,-1.5f);
            game.systems.AddFixture("Reading",target,Vector3.one*.25f);
            if(!IsHost)
            {
                Place(new Vector3(0,.09f,-1.5f));
                yield return AimControl(target);
                yield return Wait("guest reaches reading switch",()=>game.systems.Target(game.eyes.transform.position,game.eyes.transform.forward)=="Reading");
            }
            foreach(bool applied in new[]{false,true})
            {
                crew.CutCircuit=IsHost==applied;
                yield return Sync("cut-ready-"+applied);
                if(!IsHost)
                {
                    crew.CabinControl(true);
                    yield return Wait("switch connection interrupted",()=>crew.Returning);
                    yield return Wait("guest learns switch outcome",()=>!crew.Returning && crew.Unanswered==0 &&
                        crew.Status.Contains(applied?"accepted":"never received"),15);
                }
                yield return Sync("cut-returned-"+applied);
                Verify(!crew.CutCircuit && game.systems.IsOn("Reading"),"captain's final switch position stands");
            }
        }

        IEnumerator EarlyBoard()
        {
            const int iceX=79795,iceZ=529023;
            bool first=BoardingPhase=="save";
            host=0;
            guest=1;
            int visitor=first?host:guest, captain=first?guest:host;
            bool passenger=IsHost==first;
            int ownWater=IsHost?123:87;
            double began=now;
            yield return Connect(continuing:IsHost && !first);
            yield return Wait("two compatible landed captains",()=>!game.Boarding && crew.Pilots.Length==2 &&
                Find(host)?.Frame.Landed==true && Find(guest)?.Frame.Landed==true && !crew.Visiting,60);
            JourneyRecord ReadSave()=>Journey.Shelf(Role+(IsHost?".Host":".Guest"))?.Latest;
            var field=game.weather.GetComponent<FloraField>();
            if(first)
                Verify(crew.ParkedForTest==null && ReadSave()==null,"no previous crew flight before boarding");
            else
            {
                yield return Wait("separate ships survived restart",()=>game.systems.Water.Fresh==ownWater &&
                    field.PlumesForCrew(iceX,iceZ)==1);
                var old=ReadSave();
                yield return Wait("the host restored the crater and herd history for both pilots",VisitingWorld);
                Verify(IsHost ? old.Ground==GroundLog.Capture() && LifeLedger.Trust(VisitingHerd)<-.9f :
                    string.IsNullOrEmpty(old.Ground) && string.IsNullOrEmpty(old.Life),
                    "only the host owns the restarted terrain and wildlife");
                Verify(old?.Tanks.Fresh==ownWater && old.Stay.Aboard==(IsHost?guest:-1),
                    "first save retained the correct deck and tanks");
                // Deliberately leave an older portrait in the background writer.
                crew.Keep();
                ownWater+=4;
            }
            var previous=crew.ParkedForTest;
            Verify(!crew.Can(CrewAction.Board,Other),"stranger cannot board");
            crew.Act(CrewAction.Board,Other);
            Verify(!crew.Visiting && ReferenceEquals(previous,crew.ParkedForTest),"a refused visit leaves the parked record alone");
            game.systems.RestoreWater(new WaterState{Fresh=ownWater,Grey=160-ownWater});
            // CrewSnapshots withholds another ship's updated tank levels
            // until boarding. Verify each owner here and the shared deck below.
            yield return Wait("own distinct supply in the departure frame",()=>crew.Me.Frame.Water.Fresh==ownWater);
            var berth=Heliopause.Place.Of(crew.Me.Frame);
            yield return Sync("ready");
            if(IsHost) Act(CrewAction.Invite,guest);
            yield return Wait("invitation",()=>Find(guest).InvitedBy==host);
            yield return Sync("invited");
            if(!IsHost) Act(CrewAction.Accept,host);
            yield return Wait("one party",()=>Find(guest).Leader==host);
            yield return Sync("accepted");
            if(passenger)
            {
                if(first) Verify(crew.ParkedForTest==null && now-began<20,
                    $"boarding before any autosave at {now-began:F2} seconds");
                Act(CrewAction.Board,captain);
            }
            yield return Wait("matching deck and live water",()=>Find(visitor).Aboard==captain &&
                crew.Visiting==passenger && game.systems.Water.Fresh==(first?87:127));
            var parked=crew.ParkedForTest;
            string parkedGround=parked?.Ground, parkedLife=parked?.Life;
            if(first && IsHost) ChangeWorldAboard();
            yield return Wait("shared crater and herd history while visiting",VisitingWorld);
            if(IsHost) crew.Get<CrewPlants>().Strip(OceanWorld.Seed(2),iceX,iceZ,(byte)(first?1:2));
            yield return Wait("change to shared world after boarding",()=>field.PlumesForCrew(iceX,iceZ)==(first?1:3));
            if(!first)
            {
                yield return CircuitReturn();
                if(passenger)
                {
                    yield return Wait("automatic save during a full visit",()=>crew.SavedForTest is { } saved &&
                        saved.Stay.Aboard==host && saved.Tanks.Fresh==ownWater,35);
                    // The host turns this one down, for the visitor stands indoors.
                    var terrain=crew.Get<CrewTerrain>();
                    uint asked=terrain.Submitted;
                    double east=game.Latitude*OceanWorld.Radius+2, north=game.SurfaceAngle*OceanWorld.Radius;
                    Verify(GroundLedger.Submit(new GroundChange(GroundKind.Dig,east,OceanWorld.Height(east,north)-.2,north,default,.8f)) &&
                        terrain.Submitted==asked+1,"a visitor's dig in the soil reaches the host");
                    Verify(!terrain.Propose(0,new GroundStroke(GroundStroke.Op.Scar,0,east,north,1,2,Vector2.right,0)) &&
                        terrain.Submitted==asked+1,"a visitor's parked hull leaves no mark");
                    Verify(previous.Tanks.Fresh==87 && previous.Stay.Aboard==-1,
                        "old queued portrait was never edited in place");
                    Act(CrewAction.Return,guest);
                }
                yield return Wait("visitor back aboard the correct parked ship",()=>Find(guest).Aboard==guest &&
                    !crew.Visiting && game.systems.Water.Fresh==ownWater,40);
            }
            yield return Sync("leave");
            string ground=null,life=null;
            if(IsHost)
            {
                Verify(crew.Visiting==first,"depart from the intended deck");
                ground=GroundLog.Capture();
                life=LifeLedger.Save();
                if(first)
                {
                    crew.Keep();
                    Verify(ReferenceEquals(ground,crew.ParkedForTest.Ground) &&
                        ReferenceEquals(ground,GroundLog.Capture()) && crew.ParkedForTest.Life==life,
                        "queued save reuses unchanged terrain and includes the current ledger");
                    Verify(!ReferenceEquals(parked,crew.ParkedForTest) && parked.Ground==parkedGround &&
                        parked.Life==parkedLife && parked.Tanks.Fresh==ownWater &&
                        ground!=parkedGround && life!=parkedLife,"new world history leaves the parked hull immutable");
                }
                crew.Disconnect();
            }
            yield return Title();
            var flight=ReadSave();
            Verify(flight!=null,$"crew save exists after departure from {(first?"visitor":"own")} deck");
            Verify(flight.Stay.Aboard==(first&&IsHost?guest:-1) && flight.Tanks.Fresh==ownWater &&
                flight.Hull==game.Hull,"parked ship retained its own supplies and identity");
            var path=flight.Now.Course.Path;
            double radius=OceanWorld.RadiusOf(path.World);
            var saved=new Place(path.World,path.Latitude*radius,path.Angle*radius,path.Altitude);
            float offset=Heliopause.Place.Distance(berth,saved);
            Verify(offset<1,$"saved position within {offset:F3} m of the original berth");
            Verify(string.IsNullOrEmpty(flight.PlantDamage)!=IsHost,"only the host keeps world history");
            if(IsHost) Verify(flight.Ground==ground && flight.Life==life,
                $"saved session matches authority, terrain={flight.Ground==ground}, wildlife={flight.Life==life}");
            else Verify(string.IsNullOrEmpty(flight.Ground) && string.IsNullOrEmpty(flight.Life),
                "the guest owns neither terrain nor wildlife");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
