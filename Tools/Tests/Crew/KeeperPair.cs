using System.Collections;
using System.IO;
using System.Linq;
using Change=Heliopause.CrewPlants.Change;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // Stage only the fern survey. The listener reconstructs both adults,
        // checks the pilot's ray and times the hold from the two live requests.
        internal void SurveyForCrew(CrewSleep sleep,ThimbleNest nest)
        {
            var prior=nests[0];
            nests[0]=nest;
            try { sleep.Request(nest.key,false,new PairReach(nest.key,0)); }
            finally { nests[0]=prior; }
        }
    }

    public sealed partial class TwoPilots
    {
        const int KeeperX=518732,KeeperZ=2811592;

        void PreparePasture()
        {
            Later(540);
            var plug=new Change {kind=Change.Sedge,seed=OceanWorld.Seed(0),caseId=1,revision=2,
                line=3*FloraField.LinesPerSpecies,size=1,clipped=1,carrier=-2,suitable=true};
            for(int i=0;i<4096;i++)
            {
                float radius=2*Mathf.Sqrt(i);
                plug.bedX=plug.x=(int)(KeeperX+radius*Mathf.Cos(i*2.4f))/FloraField.GrassSide;
                plug.bedZ=plug.z=(int)(KeeperZ+radius*Mathf.Sin(i*2.4f))/FloraField.GrassSide;
                plug.site=plug.bedSite=i%(FloraField.GrassRows*FloraField.GrassRows);
                FloraField.SedgePoint(plug.Bed,out var e,out var n);
                if(!OceanWorld.TryLand(0,e,n,out var y,out var normal) || normal.y<.985f || y<1.2f ||
                    OceanWorld.OverlapsRock(0,e,n,4)) continue;
                Verify(plug.Valid(),$"rooted pasture {e} {n} {y}");
                crew.Flora.sedges.Add(plug.Donor,plug);
                return;
            }
            Verify(false,"no pasture near bank");
        }

        IEnumerator ClaimHart()
        {
            var plug=crew.Flora.sedges.Values.Single();
            FloraField.SedgePoint(plug.Bed,out var e,out var n);
            var p=new FaunaContact {Herd=501,Species=FaunaKinds.Reedhart,East=e,North=n-1,
                Direction=Vector2.up,Travel=Vector2.up,Trust=.4f};
            while(!FaunaPopulation.Profile(ref p,LifeClock.Now) || p.Age!=FaunaAge.Adult)
                Verify(++p.Seat<FaunaPopulation.Seats(p.Species),"another herd seat");
            yield return StandAt(e,n-4);
            yield return new WaitForSeconds(.5f);
            yield return AimControl(Spot(e,n-1,.88f*p.Scale));
            yield return Wait("walker witnesses own herd",()=>crew.Authority(crew.LocalPeer,CrewWildlife.AuthorityRadius)==crew.LocalPeer);
            // Stage the calm adult as a normal wildlife report from the nearby pilot.
            var frame=new CrewWildlife.Frame {East=e,North=n,Ground=OceanWorld.Height(e,n-1),Herds=new[]{p.Herd},Count=1};
            var animal=new CrewWildlife.Sample {pose=p,ground=frame.Ground,slope=Vector3.up,guardian=255,quarry=255,partner=255};
            var home=new PastureHart {x=plug.bedX,z=plug.bedZ,site=plug.bedSite};
            home.claim.first=p.Id;
            var sleep=crew.Get<CrewSleep>();
            for(int i=0;i<16;i++)
            {
                using var bytes=new MemoryStream();
                using var w=new BinaryWriter(bytes);
                CrewWildlife.Head(w,0,plug.seed,LifeClock.Now,true,frame,1);
                animal.Write(w,0,frame);
                crew.Publish(crew.Get<CrewWildlife>(),crew.LocalPeer,bytes.ToArray(),-1);
                if(i==3) sleep.Request(p.Id,false,new FaunaField.PairReach(home));
                if(i==14) sleep.Request(p.Id,true);
                yield return new WaitForSeconds(.2f);
            }
            yield return Wait("claimed adult",()=>crew.LocalFlora.pairs.hart.claim.first==p.Id);
        }

        IEnumerator RaceForPair(bool first)
        {
            if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
            yield return Wait("keeper standing",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
            yield return Sync("standing");
            // MarshViews fern bank, with two adults and no brood.
            FloraField.SedgePoint(crew.Flora.sedges.Values.Single().Bed,out var x,out var z);
            LandingSite site=default;
            for(int i=0;i<72;i++)
            {
                float angle=(i*5+(first?35:0))*Mathf.Deg2Rad;
                double e=x+Mathf.Cos(angle)*68,n=z+Mathf.Sin(angle)*68;
                if(!OceanWorld.TryLand(0,e,n,out var deck,out var up) || deck+LandingGear.Feet[0].y<1 || up.y<.95f) continue;
                site=LandingSite.Recover(new Mooring { World=0,East=e,North=n,Deck=deck,Pose=Quaternion.identity },keepBerths:true);
                break;
            }
            Verify(site.Valid,$"marsh berth, bank height {OceanWorld.Height(x,z)}");
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            yield return null;
            yield return StandAt(x+(first?-.35:.35),z-1.15);
            yield return new WaitForSecondsRealtime(1);
            // The ship can rescue a walker before the far terrain finishes streaming.
            if(!game.Outside)
            {
                game.Local.Park(site);
                game.StopTurn(site.Pose);
                yield return StandAt(x+(first?-.35:.35),z-1.15);
                yield return new WaitForSecondsRealtime(.6f);
            }
            Verify(crew.Me.Frame.Outside,$"keeper outside {game.transform.position}");
            yield return Wait("still behind both adults",()=>crew.Me.Frame.Walking.sqrMagnitude<.0025f);
            yield return AimControl(Spot(x,z,.07f));
            yield return new WaitForSeconds(.3f);
            Verify(ThimbleNest.Provision(x,z-.24,3,10000,.35f,out var bank) && bank.Outing(LifeClock.Now,out _,out _),"daylit bank");
            bank.east=x;
            bank.north=z;
            bank.path=Vector2.up;
            // Start midway between trips while both look away from the pilot.
            yield return Sync("at-bank");
            string survey=Path.Combine(Run,"bank");
            if(first)
            {
                double t=LifeClock.Now;
                for(bank.key=1;bank.key<10000;bank.key++)
                    if(t-bank.Departure(t) is >30 and <55 && (t+LifeHash.Unit(bank.key,19)*8)%4 is >2.85 and <3.05) break;
                Verify(bank.key<10000,"quiet watch");
                File.WriteAllText(survey,bank.key.ToString());
            }
            yield return Sync("survey");
            bank.key=uint.Parse(File.ReadAllText(survey));
            var sleep=crew.Get<CrewSleep>();
            game.Fauna.SurveyForCrew(sleep,bank);
            yield return new WaitForSeconds(2.1f);
            sleep.Request(bank.key,true);
        }

        IEnumerator KeeperPair()
        {
            bool first=Role=="first";
            if(first) File.WriteAllText(Path.Combine(Run,"first.joined"),"");
            yield return Wait("both keepers landed",()=>crew.Pilots.Length==2 && !game.Boarding && crew.Me.Frame.Landed,90);
            FloraField Field()=>crew.LocalFlora;
            var berth=LandingSite.Current;
            yield return RaceForPair(first);
            yield return Wait("one awake pair",()=>Field().Sleepers.awake,12);
            var pair=Field().Sleepers;
            int winner=Field().Keeper;
            Verify(winner is 1 or 2 && pair.Valid && pair.claim.Held && pair.claim.first!=pair.claim.second,"one keeper owns both adults");
            if(crew.LocalPeer==winner) yield return ClaimHart();
            else
            {
                // Leave the winner as the only witness of the nearby herd.
                game.Local.Park(berth);
                game.StopTurn(berth.Pose);
            }
            yield return Wait("shared pasture",()=>Field().pairs.hart.Valid);
            var hart=Field().pairs.hart;
            Verify(hart.claim.owner==pair.claim.owner && hart.Bed==crew.Flora.sedges.Values.Single().Bed,"same keeper owns the grazing adult");
            yield return Sync("claimed");
            if(crew.LocalPeer!=winner)
            {
                yield return Wait("keeper away",()=>crew.Pilots.Length==1);
                yield return new WaitForSecondsRealtime(.5f);
                Verify(Field().Keeper==0 && Field().Sleepers.claim.Equals(pair.claim),"awake pair stays at bank without changing hands");
                File.WriteAllText(Path.Combine(Run,"away"),"");
            }
            else
            {
                crew.Disconnect();
                yield return Title();
                yield return Wait("departure seen",()=>File.Exists(Path.Combine(Run,"away")));
                yield return Connect();
                Verify(crew.LocalPeer==winner,"same keeper returned");
            }
            yield return Wait("both see returned keeper",()=>crew.Pilots.Length==2 && Field().Keeper==winner && Field().pairs.hart.claim.Held);
            var back=Field().Sleepers;
            Verify(back.awake && back.claim.Equals(pair.claim) && back.key==pair.key && back.bedEast==pair.bedEast &&
                back.bedNorth==pair.bedNorth && back.tips==pair.tips,"same adults, bank and food after rejoin");
            Verify(Field().pairs.hart.claim.Equals(hart.claim) && Field().pairs.hart.Bed==hart.Bed,"same adult and pasture after rejoin");
            yield return Sync("returned");
        }
    }
}
