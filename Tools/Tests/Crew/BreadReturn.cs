using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static readonly string BreadPhase=Environment.GetEnvironmentVariable("CREW_BREAD");
        static bool BreadRun=>BreadPhase is "save" or "resume";
        const string Founders="aadeddee12345678901234567890abcd";
        PairHistory Animals=>game.weather.GetComponent<FloraField>().pairs;
        int Portions=>game.Pack.Store.Holds(Inventory.Tool.Cellarbread);

        void BuildNursery()
        {
            var plot=Plot(0);
            plot.Level+=1;
            var flat=new Flat { Level=plot.Level-1.2f };
            Land.Provision(host,50000);
            HomeSite site=null;
            void Add(HomeKind kind,int x,int z,int side=0,bool flip=false)
            {
                var spot=new HomeFitting { Kind=kind, Mount=HomeMount.Floor };
                spot.Set(new Vector3(x*3,0,z*3),0);
                var edit=new HomeEdit { Action=HomeAction.Place, Kind=kind, Anchor=plot, Site=site?.Id??0,
                    Revision=site?.Revision??0, Key=HomeShape.Key(HomeShape.First+x,HomeShape.First+z,
                    HomeShape.Ground+(kind==HomeKind.Roof?1:0),side), State=flip?HomePart.Flipped:(byte)0, Spot=spot };
                var no=Land.Commit(edit,flat,out site);
                Verify(no==HomeRefusal.None,$"nursery {kind} at {x},{z}: {no}");
            }
            for(int x=0;x<2;x++) for(int z=0;z<2;z++) Add(HomeKind.Deck,x,z);
            for(int i=0;i<2;i++)
            {
                Add(HomeKind.Wall,0,i,1);
                Add(HomeKind.Wall,2,i,1,true);
                Add(i==0?HomeKind.Door:HomeKind.Wall,i,0,2);
                Add(HomeKind.Wall,i,2,2,true);
            }
            for(int x=0;x<2;x++) for(int z=0;z<2;z++) Add(HomeKind.Roof,x,z);
            Add(HomeKind.SandBed,0,1);
            Add(HomeKind.SandBed,1,1);
            var beds=site.Fittings.Values.OrderBy(f=>f.Position.x).ToArray();
            var bed=new FounderBed { id=Founders, departing=true, visits=2 };
            bed.Claim(97);
            game.FounderCases.Add(Founders,new FounderCargo { town=97,bed=bed,site=site.Id,
                fitting=beds[0].Id,tray=beds[1].Id,breadSeconds=FounderCargo.PortionTime,
                feedSeconds=1200,youngFeedSeconds=600,broodSeconds=FounderCargo.GrownAt });
            var pair=new SleepingPair { seed=OceanWorld.Seed(0),key=73,tips=486,awake=true };
            pair.claim=PairClaim.Take(pair.Id(0),pair.Id(1),crew,guest);
            Animals.SetSleepers(pair,guest);
            var hart=new PastureHart { seed=pair.seed,herd=33,scale=1,grams=375,claim=new PairClaim {first=87} };
            Verify(pair.Valid && hart.Take(Animals,crew,guest),"guest owns both meadow claims");
            crew.Get<CrewSleep>().Report();
            crew.Get<CrewSleep>().ReportHart();
        }

        void Release(HomeSite site,ref FounderCargo cargo)
        {
            // As in HabitatViews.CheckFounders, give the pair a warm, dark room.
            var gas=site.Beds[cargo.fitting].Room;
            gas.Pressure=94;
            gas.Oxygen=90;
            gas.Celsius=26;
            foreach(var pan in site.Beds.Values) pan.Restore(26,26,.18,.58);
            for(int i=0;i<24;i++)
            {
                site.Clock(i*SolarSystem.DayOf(site.Anchor.World)/24,0);
                if(new HomeSky(HomePower.Spot(site),site.Epoch,0).Star.Direction.y<-.15f) break;
            }
            var sand=site.Fittings[cargo.fitting];
            sand.State=64;
            site.Fittings[sand.Id]=sand;
            var issue=game.ChangeSleep(site,ref cargo);
            Verify(issue==null && cargo.Awake,"wake founders: "+issue);
            // Pause growth so the ration readings stay exact across both processes.
            sand.State=0;
            site.Fittings[sand.Id]=sand;
            crew.Get<CrewTrays>().PublishCase(cargo);
        }

        IEnumerator CheckNursery(string step,int total)
        {
            yield return Wait("animal records",()=>game.FounderCases.ContainsKey(Founders) &&
                Animals.Sleepers.key!=0 && Animals.hart.claim.Held && Animals.Keeper==guest,60);
            var pair=Animals.Sleepers;
            var hart=Animals.hart;
            var cargo=game.FounderCases.Values.Single();
            string owner=File.ReadAllText(Path.Combine(Run,"..","keeper"));
            Verify(pair.Valid && pair.awake && pair.key==73 && pair.seed==OceanWorld.Seed(0) &&
                pair.claim.owner==owner && pair.tips==486 && hart.Valid && hart.claim.owner==owner &&
                hart.claim.first==87 && hart.grams==375 && (!IsHost || crew.KeeperId(guest)==owner),"guest identities and food");
            Verify(cargo.Valid && cargo.Awake && cargo.town==97 && cargo.bed.claim.owner==Guid.Empty.ToString("N") &&
                cargo.feedSeconds==1200 && cargo.youngFeedSeconds==600 && cargo.Grown && cargo.breadSeconds==0 &&
                Land.Find(cargo.site) is {} site && site.Anchor.World==OceanWorld.Ochre &&
                site.Fittings[cargo.fitting].Kind==HomeKind.SandBed && site.Fittings[cargo.tray].Kind==HomeKind.SandBed,
                $"founders and empty bed, food {cargo.feedSeconds}/{cargo.youngFeedSeconds}, bread {cargo.breadSeconds}");
            string Count(string role)=>Path.Combine(Run,role+"-"+step);
            File.WriteAllText(Count(Role),Portions.ToString());
            yield return Sync(step);
            int captain=int.Parse(File.ReadAllText(Count("host")));
            int visitor=int.Parse(File.ReadAllText(Count("guest")));
            string winner=Path.Combine(Run,"..","captain");
            if(step=="race" && IsHost) File.WriteAllText(winner,captain.ToString());
            Verify(captain+visitor==total && (step=="race" || captain==int.Parse(File.ReadAllText(winner))),
                $"{step} host {captain}, guest {visitor}, ready 0");
        }

        IEnumerator BreadReturn()
        {
            (host,guest)=(0,1);
            bool resume=BreadPhase=="resume";
            yield return Connect(continuing:IsHost && resume);
            IEnumerator Arrive()
            {
                yield return Wait("both pilots restored",()=>crew.PilotRestored && !game.Boarding && Find(Other)?.Heard==true,90);
                Verify(crew.LocalPeer==(IsHost?host:guest),"same pilot");
            }
            yield return Arrive();
            if(!resume)
            {
                Verify(LandingSite.Level(new Mooring { World=OceanWorld.Ochre,East=IsHost?0:65 },out var port),"Ochre berth");
                game.SetDown(new Mooring { World=port.World,East=port.East,North=port.North,Deck=port.Deck,Pose=port.Pose });
                yield return Wait("Ochre on foot",()=>
                {
                    if(game.Seat!=Expedition.Station.Walking && !game.ChangingSeat) Hand("Interact");
                    return game.Seat==Expedition.Station.Walking && !game.ChangingSeat && game.Local.Settled && !game.Hovering;
                },90);
                yield return Sync("ochre");
                if(IsHost)
                {
                    File.WriteAllText(Path.Combine(Run,"..","keeper"),crew.KeeperId(guest));
                    BuildNursery();
                    var cargo=game.FounderCases[Founders];
                    Verify(game.ChangeSleep(Land.Find(cargo.site),ref cargo)==null && !cargo.Awake,"seal founders");
                    crew.Get<CrewTrays>().PublishCase(cargo);
                }
                yield return Wait("cold sleep",()=>game.FounderCases.TryGetValue(Founders,out var c) && !c.Awake &&
                    Land.Find(c.site)?.Beds.Count==2,60);
                var site=Land.Find(game.FounderCases[Founders].site);
                StandBy(site.Anchor,new Vector3(IsHost?2:0,.2f,.5f));
                yield return Wait("inside habitat",()=>game.Home.Here==site && (!IsHost ||
                    game.Home.AtBed(guest,site,site.Fittings[game.FounderCases[Founders].fitting])),60);
                yield return Sync("sealed");
                var crop=game.FounderCases[Founders];
                if(IsHost) Release(site,ref crop);
                for(int n=1;n<=2;n++)
                {
                    if(n==2 && IsHost)
                    {
                        crop=game.FounderCases[Founders];
                        crop.breadSeconds=FounderCargo.PortionTime;
                        game.FounderCases[Founders]=crop;
                        crew.Get<CrewTrays>().PublishCase(crop);
                    }
                    yield return Wait("one ready portion",()=>game.FounderCases[Founders] is { Awake:true,Bread:true });
                    yield return Sync("ready");
                    if(!IsHost)
                    {
                        var no=game.Home.Submit(new HomeEdit { Action=HomeAction.TakeBread, Site=site.Id,
                            Revision=site.Revision, Fitting=crop.fitting, Kind=HomeKind.SandBed });
                        Verify(no==HomeRefusal.None && crew.Get<CrewHomes>().Busy,"guest asked for bread");
                    }
                    else if(n==1)
                    {
                        var no=game.TakeBread(Founders,game.Pack.Store);
                        Verify(no is HomeRefusal.None or HomeRefusal.Changed,"host competes for bread");
                    }
                    yield return Wait("bread receipt",()=>!crew.Get<CrewHomes>().Busy && !game.FounderCases[Founders].Bread);
                    yield return CheckNursery(n==1?"race":"fresh",n);
                }
                if(IsHost) yield return Wait("guest left",()=>crew.Pilots.Length==1,90);
                else { crew.Disconnect(); yield return Title(); }
                yield return Sync("left");
                if(!IsHost) yield return Connect();
                yield return Arrive();
            }
            yield return CheckNursery(resume?"restart":"rejoin",2);
            yield return Sync("checked");
            if(!resume)
            {
                if(IsHost) crew.Disconnect();
                yield return Title();
                var saved=Journey.Shelf(Role+(IsHost?".Host":".Guest"))?.Latest;
                Verify(saved!=null && saved.Thimblebacks.Valid==IsHost && saved.Reedhart.Valid==IsHost &&
                    (saved.FounderCases?.Length??0)==(IsHost?1:0),"only the host saves the animals");
            }
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
