using System;
using System.Collections.Generic;
using UnityEngine;
using Condition=Heliopause.CellarerRoom.Condition;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The town seed and both channels travel together. Zero fitting means strapped.
    [Serializable]
    internal struct FounderCargo
    {
        // Two adults, one isolated pellet and three Panewort nuts.
        internal const int Grams=12000+2*400+10+3*12;
        internal PairLoad Load => bed.Load(town);
        internal const double HoldW=40, CapacityWh=320;
        // Missing in older saves means a full reserve. Only the host meters it.
        public double spentWh;
        [NonSerialized] internal float suppliedW;
        internal double Reserve => CapacityWh-spentWh;
        internal string Meter => KeeperCase.Status(Reserve,suppliedW,HoldW);
        public uint town;
        public FounderBed bed;
        public ushort site;
        public ushort fitting;
        // Channel order stays fixed when the case changes hands or beds.
        public string first,second;
        internal const int Letters=20;
        internal static string Tag(string raw)
        {
            string name=ChatText.Fit(raw);
            if(name.Length<=Letters) return name;
            return ChatText.Fit(name[..Letters]);
        }

        internal void CleanTags()
        {
            first=Tag(first);
            second=Tag(second);
        }

        // Old cases have no tray. Only a released pair owns a second fitting.
        public ushort tray;
        public double exposure;
        // Keep save and guest clocks in their original units. One Ochre day
        // of husbandry now passes in an hour of attended play.
        internal const double RationSeconds=49.7*3600;
        const double PlayHour=3600;
        internal int FeedMinutes => (int)Math.Ceiling(feedSeconds/RationSeconds*60);
        internal int BreadMinutes => (int)Math.Ceiling((PortionTime-breadSeconds)/PortionTime*60);
        public double feedSeconds;
        // Case id plus channel identifies each member for life. Channels 0 and 1
        // are the parents. Channel 2 stays below until grown. An old full
        // nursery (one ration) still holds a newly hatched young.
        internal const double GrownAt=11*RationSeconds, PortionTime=RationSeconds/4;
        public double broodSeconds,youngFeedSeconds,breadSeconds;
        internal bool Hatched => broodSeconds>=RationSeconds;
        internal bool Grown => broodSeconds==GrownAt;
        internal bool Bread => breadSeconds==PortionTime;
        internal bool ValidBread => breadSeconds is >=0 and <=PortionTime;
        internal bool Reserved => broodSeconds>0 || youngFeedSeconds>0;
        [NonSerialized] internal bool growing;

        // Both pans together pay for one dry gram per 45 g of skins.
        // A finished portion waits on the sand until collected.
        internal void Tend(double seconds)
        {
            if(!Awake || !attended || !growing || state!=Condition.Fine || !(seconds>0)) return;
            double work=Math.Min(seconds*RationSeconds/PlayHour,feedSeconds);
            feedSeconds-=work;
            double fed=Math.Min(work,youngFeedSeconds);
            if(fed==0) return;
            youngFeedSeconds-=fed;
            // Frame sums can fall just short when the last grain runs out.
            // Snap within a hundredth of a simulated second of each milestone.
            const double tolerance=.01;
            broodSeconds+=fed;
            if(!Hatched && broodSeconds>=RationSeconds-tolerance) broodSeconds=RationSeconds;
            if(broodSeconds>=GrownAt-tolerance) broodSeconds=GrownAt;
            breadSeconds+=fed*(PortionTime/RationSeconds);
            if(breadSeconds>=PortionTime-tolerance) breadSeconds=PortionTime;
        }

        internal bool TakeBread(ItemStore pack)
        {
            if(!Awake || !Bread || pack.Put(Inventory.Tool.Cellarbread,1,-1,Inventory.BeltSize)==0) return false;
            breadSeconds=0;
            return true;
        }

        internal bool Awake => tray!=0;
        internal const double Limit=KeeperVisit.Limit;
        [NonSerialized] internal KeeperVisit visit;
        [NonSerialized] internal double sample;
        internal Condition state { get=>visit.state; set=>visit.state=value; }
        internal bool attended => visit.present;
        // A restored colony is already settled.
        [NonSerialized] internal double? released;

        internal void Attend(bool present,double dt,Condition reading)
        {
            if(!present || !Awake) { visit.present=false; return; }
            visit.Attend(ref exposure,dt,reading);
        }

        internal bool Valid => bed.Valid(1) && bed.Matches(town) && bed.departing && bed.sealedBed!=Awake &&
            (fitting!=0 || site==0 && !Awake) && (!Awake || tray!=fitting) && exposure>=0 && exposure<=Limit;
    }

    public sealed partial class Expedition
    {
        internal readonly Dictionary<string,FounderCargo> FounderCases=new(StringComparer.OrdinalIgnoreCase);

        internal FounderCargo[] SaveCases()
        {
            var result=new FounderCargo[FounderCases.Count];
            FounderCases.Values.CopyTo(result,0);
            return result;
        }

        internal void RestoreCases(FounderCargo[] saved)
        {
            FounderCases.Clear();
            if(saved==null) return;
            foreach(var cargo in saved)
                if(cargo.Valid && cargo.exposure<FounderCargo.Limit)
                {
                    var restored=cargo;
                    restored.Load.Recover(ref restored.bed.claim);
                    restored.CleanTags();
                    if(!(cargo.spentWh is >=0 and <=FounderCargo.CapacityWh)) restored.spentWh=FounderCargo.CapacityWh;
                    if(!(cargo.feedSeconds is >=0 and <=FounderCargo.RationSeconds)) restored.feedSeconds=0;
                    if(!(cargo.youngFeedSeconds is >=0 and <=FounderCargo.RationSeconds)) restored.youngFeedSeconds=0;
                    if(!(cargo.broodSeconds is >=0 and <=FounderCargo.GrownAt)) restored.broodSeconds=0;
                    if(!cargo.ValidBread) restored.breadSeconds=0;
                    restored.visit=default;
                    restored.released=null;
                    FounderCases.TryAdd(restored.bed.id,restored);
                }
        }

        internal string FoundersAt(ushort site,ushort fitting)
        {
            foreach(var cargo in FounderCases.Values)
                if(cargo.fitting!=0 && cargo.site==site && (cargo.fitting==fitting || cargo.Awake && cargo.tray==fitting)) return cargo.bed.id;
            return null;
        }

        internal bool TendingBeds => Keeping && Crew is not {Active:true,IsHost:false} &&
            Crew?.Visiting!=true && Crew?.Returning!=true;

        internal void MeterBed(FounderCargo cargo,double hours,double wh)
        {
            double before=cargo.Reserve;
            cargo.spentWh=Math.Clamp(cargo.spentWh+FounderCargo.HoldW*hours-wh,0,FounderCargo.CapacityWh);
            cargo.suppliedW=(float)(wh/hours);
            FounderCases[cargo.bed.id]=cargo;
            if(before>0 && cargo.Reserve==0 || before>10 && cargo.Reserve<=10 || before>40 && cargo.Reserve<=40)
            {
                CrewNotice("Cellarers     "+cargo.Meter);
                if(sounds && cargo.Reserve>0) sounds.ReserveWarning(cargo.Reserve<=FounderCargo.HoldW/4);
            }
        }

        internal bool CanTag => Crew is not {Active:true,IsHost:false} && Crew?.Visiting!=true;

        internal void TagFounders(string id,ushort site,ushort fitting,string first,string second)
        {
            if(!CanTag || !FounderCases.TryGetValue(id,out var cargo) || cargo.fitting!=fitting ||
                fitting==0 || cargo.site!=site || FoundersAt(site,fitting)!=id)
            {
                CrewNotice("Check the Cellarer case at the sand bed");
                return;
            }
            cargo.first=FounderCargo.Tag(first);
            cargo.second=FounderCargo.Tag(second);
            FounderCases[id]=cargo;
            Crew?.Get<CrewTrays>()?.PublishCase(cargo);
            Manifest.Persist(this);
            SwitchSound(true);
        }

        static string PairName(FounderCargo pair) =>
            !string.IsNullOrEmpty(pair.first) && !string.IsNullOrEmpty(pair.second)?$"{pair.first} and {pair.second}":"Cellarers";

        internal bool AtPair => focus==Use.Home && homeView!=null && homeFitting!=0 &&
            FoundersAt(homeView.Site.Id,homeFitting)!=null;

        internal bool AtPairBed => AtPair || focus==Use.Home && homeView!=null && homeFitting!=0 &&
            LocalPair(homeView.Site,homeFitting,out _);

        internal string FounderLabel()
        {
            if(Board.TagLine is string draft) return draft;
            if(focus!=Use.Home || homeView==null || homeFitting==0 ||
                FoundersAt(homeView.Site.Id,homeFitting) is not string id) return null;
            var pair=FounderCases[id];
            string a=string.IsNullOrEmpty(pair.first)?"Unnamed":pair.first;
            string b=string.IsNullOrEmpty(pair.second)?"Unnamed":pair.second;
            return $"Cellarers    A   {a}     /     B   {b}"+(CanTag && !Build.Active?Hands.Say("      J   Name"):"");
        }

        string DroverIssue(bool loading)
        {
            if(Crew is {Active:true,IsHost:false} || Crew?.Visiting==true) return "Host moves the sealed case";
            if(!FreightLanded || Drover is not {Liftable:true} || (Drover.Root.position-transform.position).sqrMagnitude>60*60)
                return "Stop the driverless Drover within 60 m";
            if(World==Ochre && !Fauna.Colonies.ClearOfMouths(Drover.Root.position))
                return "Park the Drover 25 m clear of every mouth";
            if(loading && (Manifest.StrappedTo(VehicleBed.Receivers)!=null || Manifest.StrappedTo(VehicleBed.Receivers+1)!=null))
                return "Free both Drover straps";
            return null;
        }

        void StowFounders(LifeTown town,int mouth,string id,Vector3 point)
        {
            var net=Crew?.Get<CrewTrays>();
            Trays.TryGetValue(town.Seed,out var tray);
            var cargo=new FounderCargo {town=tray.town,bed=tray.founders};
            if(!Outside || Lost || World!=Ochre || net?.Busy(town.Seed)==true ||
                tray.door!=mouth+1 ||
                !tray.founders.sealedBed || tray.founders.id!=id || FounderCases.ContainsKey(id) ||
                (transform.position-point).sqrMagnitude>16 || DroverIssue(true)!=null ||
                !tray.Exchange(KeeperTray.Action.Recover,Pack.Store,false) ||
                !cargo.Load.Freight || !Manifest.AttachBed(this,id,cargo.Load.grams))
            {
                CrewNotice("Check the tray, pack space and both Drover straps");
                return;
            }
            // Synchronous host commit. No guest reservation can intervene here.
            tray.Exchange(KeeperTray.Action.Recover,Pack.Store,true);
            tray.door=tray.count=0;
            tray.founders=default;
            Trays[tray.town]=tray;
            FounderCases.Add(id,cargo);
            net?.Publish(tray);
            PersistCase(cargo);
        }

        void PersistCase(FounderCargo cargo)
        {
            Crew?.Get<CrewTrays>()?.PublishCase(cargo);
            Manifest.Persist(this);
            CrewNotice(cargo.fitting==0?"Cellarers secured on the Drover":"Cellarers in cold sleep on the sand bed");
        }

        string FounderAction(HomeSite site,ushort fitting,out FounderCargo cargo)
        {
            cargo=default;
            string id=FoundersAt(site.Id,fitting);
            bool loading=id!=null;
            if(!loading)
            {
                if(Manifest.StrappedTo(VehicleBed.Receivers) is not {Bridge:true} job) return null;
                id=job.Id;
            }
            if(!FounderCases.TryGetValue(id,out cargo) || !loading && cargo.fitting!=0) return null;
            if(cargo.Awake) return "";
            return DroverIssue(loading) ?? (loading?"R   Load sealed case":"R   Unload sealed case");
        }

        internal KeeperReading InspectFounders(HomeSite site,FounderCargo cargo,out ushort trayId)
        {
            trayId=0;
            if(!cargo.Valid) return new(Condition.Unsupported,CellarerRoom.Space);
            if(!cargo.Awake && cargo.Reserve<=0) return new(Condition.Unsupported,"Connect power to recover");
            return InspectSand(site,cargo,out trayId);
        }

        KeeperReading InspectSand(HomeSite site,FounderCargo cargo,out ushort trayId)
        {
            trayId=0;
            if(cargo.site!=site.Id || !site.Fittings.TryGetValue(cargo.fitting,out var bed) ||
                bed.Kind!=HomeKind.SandBed || !HomeShape.Host(bed,out var mouth))
                return new(Condition.Unsupported,CellarerRoom.Space);
            foreach(var other in FounderCases.Values)
                if(other.site==site.Id && other.bed.id!=cargo.bed.id &&
                    (other.fitting==bed.Id || other.tray==bed.Id))
                    return new(Condition.Unsupported,"Sand bed occupied");

            KeeperReading result=new(Condition.Unsupported,CellarerRoom.Space);
            foreach(var pan in site.Fittings.Values)
            {
                if(pan.Kind!=HomeKind.SandBed || pan.Id==bed.Id || cargo.Awake && pan.Id!=cargo.tray ||
                    !HomeShape.Host(pan,out var tray) || !CellarerRoom.Joined(site,mouth,tray) ||
                    FoundersAt(site.Id,pan.Id) is string owner && owner!=cargo.bed.id) continue;
                var readings=KeeperNursery.Measure(site,bed,pan);
                readings.StarterFed=cargo.feedSeconds>0;
                var reading=KeeperNursery.Read(site,mouth,tray,readings,celsius:Settings.celsius);
                result=new(reading.Pair,reading.Issue);
                if(!result.CanSettle()) continue;
                trayId=pan.Id;
                break;
            }
            return result;
        }

        (HomeSite site,FounderCargo cargo,ushort tray,int frame,bool local)? waking;

        bool LocalPair(HomeSite site,ushort fitting,out FounderCargo cargo)
        {
            cargo=default;
            if(!TendingBeds || Home.Here!=site || World!=Ochre || Fauna==null ||
                !Fauna.Colonies.LocalFounders(site,fitting,out var source)) return false;
            cargo=new FounderCargo {town=source.town,bed=source.founders,site=site.Id,fitting=fitting};
            return true;
        }

        void TendFounders(HomeSite site,FounderCargo cargo,ushort expectedTray=0,bool local=false)
        {
            if(Crew is {Active:true,IsHost:false} || Crew?.Visiting==true || Crew?.Returning==true || Home.Here!=site || !Keeping)
            {
                CrewNotice("The host must be inside this home");
                return;
            }
            if(!cargo.Awake && expectedTray==0)
            {
                // Input precedes Home.Tick. Commit after this frame's weather,
                // power and air, and never redirect a release to another pan.
                ushort tray;
                var preview=local?InspectSand(site,cargo,out tray):InspectFounders(site,cargo,out tray);
                if(!preview.CanSettle()) CrewNotice(preview.Issue);
                else waking=(site,cargo,tray,Time.frameCount,local);
                return;
            }
            if(ChangeSleep(site,ref cargo,expectedTray,local) is string issue) { CrewNotice(issue); return; }
            Crew?.Get<CrewTrays>()?.PublishCase(cargo);
            Manifest.Persist(this);
            CrewNotice(cargo.Awake?"Cellarers awake":"Cellarers back in cold sleep");
        }

        internal string ChangeSleep(HomeSite site,ref FounderCargo cargo,ushort expectedTray=0,bool local=false)
        {
            if(Crew is {Active:true,IsHost:false} || site.Id!=cargo.site) return "Check the Cellarer case";
            var net=Crew?.Get<CrewTrays>();
            if(local)
            {
                if(!LocalPair(site,cargo.fitting,out var nearby) || nearby.bed.id!=cargo.bed.id ||
                    nearby.town!=cargo.town || FounderCases.ContainsKey(cargo.bed.id) || net?.Busy(cargo.town)==true)
                    return "Check the nearby Cellarer tray";
                cargo=nearby;
            }
            else
            {
                if(!cargo.Valid || !FounderCases.TryGetValue(cargo.bed.id,out var current) ||
                    current.site!=site.Id || current.fitting!=cargo.fitting || current.tray!=cargo.tray)
                    return "Check the Cellarer case";
                cargo=current;
            }
            if(!cargo.Awake)
            {
                ushort tray;
                var reading=local?InspectSand(site,cargo,out tray):InspectFounders(site,cargo,out tray);
                if(!reading.CanSettle()) return reading.Issue;
                if(expectedTray!=0 && expectedTray!=tray) return "Check the adjoining sand bed";
                cargo.tray=tray;
                if(local)
                {
                    // The starter goes with the pair. Leave the folded tray at the mouth.
                    var source=Trays[cargo.town];
                    source.count--;
                    source.founders=default;
                    Trays[cargo.town]=source;
                    net?.Publish(source);
                }
            }
            else cargo.tray=0;
            cargo.bed.sealedBed=!cargo.Awake;
            cargo.released=cargo.Awake?BinarySystem.Time:null;
            cargo.visit=default;
            FounderCases[cargo.bed.id]=cargo;
            return null;
        }

        // The host who brought the case is the keeper. Here is resolved from the
        // pilot's feet after HomeYard has refreshed the air and power.
        readonly List<string> awakeCases=new();
        internal void AttendFounders(HomeSite here,float dt)
        {
            if(waking is {} request)
            {
                waking=null;
                if(request.frame==Time.frameCount && dt>0) TendFounders(request.site,request.cargo,request.tray,request.local);
            }
            if(Paused || !(dt>0)) return;
            awakeCases.Clear();
            foreach(var cargo in FounderCases.Values) if(cargo.Awake) awakeCases.Add(cargo.bed.id);
            foreach(string id in awakeCases)
            {
                var cargo=FounderCases[id];
                if(!Keeping || InOrbit || Crew?.Visiting==true || Crew?.Returning==true || here==null || here.Id!=cargo.site)
                {
                    if(cargo.attended)
                    {
                        cargo.Attend(false,0,default);
                        FounderCases[id]=cargo;
                    }
                    continue;
                }
                var prior=cargo;
                float step=Mathf.Min(dt,.1f);
                cargo.sample-=step;
                if(!cargo.attended || cargo.sample<=0 || cargo.growing && cargo.feedSeconds==0)
                {
                    // Heat can ruin the crop even while the pair shelters.
                    // The isolated pellet survives to start a fresh ration.
                    if((cargo.feedSeconds>0 || cargo.youngFeedSeconds>0) && here.Beds.TryGetValue(cargo.tray,out var pan) && pan.Room!=null && pan.TrayC>=38)
                    {
                        cargo.feedSeconds=cargo.youngFeedSeconds=0;
                        CrewNotice("Cellarbread overheated    Cool the tray and supply fresh skins",6);
                    }
                    var reading=InspectFounders(here,cargo,out _);
                    bool growing=reading.Suitable;
                    if(growing && cargo.feedSeconds==0)
                    {
                        growing=Home.Ledger.FeedStarter(here,ref cargo);
                        if(growing) CrewNotice($"Cellarers fed {KeeperSupply.Ration} g of skins to the starter");
                    }
                    if(growing && cargo.youngFeedSeconds==0)
                        Home.Ledger.FeedYoung(here,ref cargo);
                    if((!cargo.attended || reading.Pair!=cargo.state || cargo.growing && !growing) &&
                        reading.Warning(PairName(cargo),"Hold N for cold sleep",!cargo.attended,cargo.exposure) is string warning)
                        CrewNotice(warning,6);
                    cargo.growing=growing;
                    cargo.state=reading.Pair;
                    cargo.sample=.5;
                }
                cargo.Attend(true,step,cargo.state);
                cargo.Tend(step);
                if(!prior.Bread && cargo.Bread) CrewNotice("Cellarbread ready    R at the sand bed");
                if(!prior.Grown && cargo.Grown) CrewNotice("The young Cellarer has grown up",7);
                if(!prior.Hatched && cargo.Hatched) CrewNotice("One young Cellarer is sheltering below the sand",7);
                KeeperVisit.Notify(this,"Cellarers","Hold N for cold sleep",prior.exposure,cargo.exposure);
                if(cargo.exposure>=FounderCargo.Limit) FounderCases.Remove(id);
                else FounderCases[id]=cargo;
                bool feedChanged=prior.Hatched!=cargo.Hatched || prior.Grown!=cargo.Grown || prior.Bread!=cargo.Bread ||
                     (prior.youngFeedSeconds>0)!=(cargo.youngFeedSeconds>0) ||
                    prior.FeedMinutes!=cargo.FeedMinutes || prior.BreadMinutes!=cargo.BreadMinutes;
                if(feedChanged || prior.state!=cargo.state || (int)prior.exposure!=(int)cargo.exposure || prior.exposure>0 && cargo.exposure==0)
                    Crew?.Get<CrewTrays>()?.PublishCase(cargo);
                if(feedChanged || (int)(prior.exposure/60)!=(int)(cargo.exposure/60) || prior.exposure>0 && cargo.exposure==0) Home.Touch();
            }
        }

        int sandAim=-1,sandPress=-1;

        string FounderPrompt(HomeSite site,ushort fitting)
        {
            sandAim=Time.frameCount;
            string move=FounderAction(site,fitting,out var cargo);
            if(FoundersAt(site.Id,fitting)==null && LocalPair(site,fitting,out _))
                return "N   Settle nearby Cellarers awake    "+(move==null?"":move+"    ");
            if(move==null) return "";
            if(!cargo.Awake && TendingBeds) move=cargo.Meter+"    "+move;
            if(cargo.fitting!=0)
            {
                var reading=InspectFounders(site,cargo,out _);
                bool host=Crew is not {Active:true,IsHost:false} && Crew?.Visiting!=true;
                if(!cargo.Awake) return (cargo.Hatched?"Sealed family    ":"Sealed pair    ")+(reading.Issue ?? (host?"Hold N   Wake Cellarers":"Ready to wake"))+"    "+move+"    ";
                string status=reading.Status(cargo.exposure);
                int minutes=cargo.FeedMinutes;
                string garden=reading.Issue!=null?"Starter paused    "+reading.Issue:
                    minutes>0?$"Starter fed    {minutes/60} h {minutes%60:00} min left":"Starter ready";
                string nursery=cargo.Grown?"3 adults":cargo.Hatched?
                    $"Young below    {Math.Floor(100*(cargo.broodSeconds-FounderCargo.RationSeconds)/(FounderCargo.GrownAt-FounderCargo.RationSeconds))}% grown":
                    cargo.Reserved?$"Brood {Math.Floor(100*cargo.broodSeconds/FounderCargo.RationSeconds)}%":"Room for 1 young";
                bool hungry=cargo.youngFeedSeconds==0 && site.Fittings.TryGetValue(cargo.tray,out var pan) &&
                    KeeperSupply.Skins(pan)<KeeperSupply.Ration/2;
                if(hungry) nursery+="    Stock skins on second bed";
                string bread=cargo.Bread?"R   Take Cellarbread":
                    $"Cellarbread in {cargo.BreadMinutes} min"+(hungry || reading.Issue!=null?" (paused)":"");
                return bread+"    "+nursery+"    "+status+"    "+garden+(host?"    Hold N   Cold sleep":"")+"\n";
            }
            return move+"    ";
        }

        void TendSand(Hands keys)
        {
            if(homeView==null || !homeView.Site.Fittings.TryGetValue(homeFitting,out var sand) ||
                sand.Kind!=HomeKind.SandBed) return;
            var site=homeView.Site;
            if(keys.Down(Act.Service)) { MoveFounders(site,sand); return; }
            if(FoundersAt(site.Id,sand.Id) is not string id)
            {
                if(keys.Down(Act.PlantCase) && !PlantInGlove && LocalPair(site,sand.Id,out var cargo))
                    TendFounders(site,cargo,local:true);
                return;
            }
            if(keys.Down(Act.NamePair) && CanTag) Board.StartTags(site,FounderCases[id]);
            else if(keys.Down(Act.PlantCase) && !PlantInGlove)
            {
                if(!TendingBeds || Home.Here!=site) CrewNotice("The host must be inside this home");
                else sandPress=Time.frameCount;
            }
        }

        // Local input and crew requests run synchronously against the same case.
        internal HomeRefusal TakeBread(string id,ItemStore pack)
        {
            if(!FounderCases.TryGetValue(id,out var cargo) || !cargo.Awake || !cargo.Bread) return HomeRefusal.Changed;
            if(!cargo.TakeBread(pack)) return HomeRefusal.Pack;
            FounderCases[cargo.bed.id]=cargo;
            Crew?.Get<CrewTrays>()?.PublishCase(cargo);
            Home.Touch();
            return HomeRefusal.None;
        }

        internal void BreadResult(HomeRefusal no)
        {
            if(no==HomeRefusal.None)
            {
                Pack.Recount();
                SwitchSound(true);
                CrewNotice("Took 1 Cellarbread");
            }
            else CrewNotice(no switch
            {
                HomeRefusal.Changed=>"No surplus Cellarbread yet",
                HomeRefusal.Busy=>"Wait for the last request to finish",
                _=>HomeLedger.Explain(no)
            });
        }

        // Only a fresh interaction at this bed can start a hold. Recheck
        // the actual focus every frame, including after opening a menu.
        internal bool HoldSand(bool continuing,bool pressed,out FaunaField.PairReach reach)
        {
            reach=default;
            if(!pressed || (!continuing && sandPress!=Time.frameCount) || sandAim!=Time.frameCount ||
                focus!=Use.Home || homeView==null || homeView.Site!=Home.Here || !TendingBeds ||
                PlantInGlove || FoundersAt(homeView.Site.Id,homeFitting) is not string id) return false;
            var cargo=FounderCases[id];
            if(!cargo.bed.claim.Held) return false;
            reach=new FaunaField.PairReach(homeView.Site,homeFitting,cargo);
            return true;
        }

        internal void FinishSand(FaunaField.PairReach reach)
        {
            if(FounderCases.TryGetValue(reach.caseId,out var cargo)) TendFounders(reach.site,cargo);
        }

        internal bool MoveFounders(HomeSite site,HomeFitting sand)
        {
            if(sand.Kind!=HomeKind.SandBed || FounderAction(site,sand.Id,out var cargo)==null) return false;
            if(cargo.Awake)
            {
                if(!Keeping || Crew?.Returning==true || Home.Here!=site) CrewNotice("Stand inside this home");
                else if(!cargo.Bread) BreadResult(HomeRefusal.Changed);
                else if(Full || Home.Carried!=null || Pack.Open) CrewNotice("Free your hands first");
                else if(Crew is {Active:true,IsHost:false})
                {
                    var no=Home.Submit(new HomeEdit { Action=HomeAction.TakeBread, Site=site.Id,
                        Revision=site.Revision, Fitting=sand.Id, Kind=HomeKind.SandBed });
                    if(no!=HomeRefusal.None) BreadResult(no);
                }
                else if(!TendingBeds) CrewNotice("The host must be inside this home");
                else BreadResult(TakeBread(cargo.bed.id,Pack.Store));
                return true;
            }
            bool loading=cargo.fitting!=0;
            if(DroverIssue(loading) is string issue) { CrewNotice(issue); return true; }
            if(Full || Home.Carried!=null || Pack.Held!=Inventory.Tool.None || Pack.Open)
            {
                CrewNotice("Free your hands first");
                return true;
            }
            if(loading && cargo.Reserve<=0)
            {
                CrewNotice("Connect power to recover");
                return true;
            }
            if(!HomeShape.Host(sand,out _) || !(loading?Manifest.AttachBed(this,cargo.bed.id,cargo.Load.grams):
                Manifest.DetachBed(this,cargo.bed.id)))
            {
                CrewNotice("Check the sand bed and both Drover straps");
                return true;
            }
            cargo.suppliedW=0;
            cargo.site=loading?(byte)0:site.Id;
            cargo.fitting=loading?(ushort)0:sand.Id;
            FounderCases[cargo.bed.id]=cargo;
            PersistCase(cargo);
            return true;
        }
    }

    // Metres along the channel, including both inclines. The gasket adds
    // 5 mm of tread above the 314 mm wall. Each ramp ends on its own ripple.
    internal readonly struct CellarerPath
    {
        const float Start=.09f,Edge=.196f,Exit=.226f,Toe=.59f;
        internal const float Stop=.76f;
        readonly float side,crest,descent,sand;
        internal readonly Vector3 Floor,Inner,Outer,Landing;
        internal float Length=>sand+Stop-Toe;

        internal CellarerPath(float side)
        {
            this.side=side;
            float z=side*FreightCase.BedChannel;
            Floor=new(side*Start,FreightCase.BedFloor+.5f*FreightCase.BedSize.y,z);
            Inner=new(side*Edge,.319f,z);
            Outer=new(side*Exit,Inner.y,z);
            Landing=new(side*Toe,HomeSteel.BedRise(side*Toe,z,true),z);
            crest=Start+Vector3.Distance(Floor,Inner);
            descent=crest+Exit-Edge;
            sand=descent+Vector3.Distance(Outer,Landing);
        }

        internal Vector3 At(float d,float across=0)
        {
            if(d<=Start) return new(side*d,Floor.y,Floor.z+across);
            Vector3 p;
            if(d<crest) p=Vector3.Lerp(Floor,Inner,(d-Start)/(crest-Start));
            else if(d<descent) p=Vector3.Lerp(Inner,Outer,(d-crest)/(descent-crest));
            else if(d<sand) p=Vector3.Lerp(Outer,Landing,(d-descent)/(sand-descent));
            else
            {
                float x=side*(Toe+d-sand),z=Floor.z+across;
                return new(x,HomeSteel.BedRise(x,z,true),z);
            }
            p.z+=across;
            return p;
        }

        internal Vector3 Body(float d)
        {
            var p=At(d);
            // At the bottom the feet straddle two grades. Carry the belly
            // along the chord between them, clear of the inside of the bend.
            if(d>sand-.10f)
                p.y=Mathf.Max(p.y,.5f*(At(d-.10f).y+At(d+.10f).y));
            if(d>sand)
            {
                // The belly spans more than one ripple. Take up the change gradually.
                float high=Mathf.Max(At(d-.09f).y,At(d+.10f).y);
                p.y=Mathf.Lerp(p.y,Mathf.Max(p.y,high),Mathf.SmoothStep(0,1,(d-sand)/.14f));
            }
            return p;
        }

        internal Quaternion Facing(float d)
        {
            // Span the break in grade with the body while each foot follows the tread.
            float span=.07f+.03f*Mathf.SmoothStep(0,1,(.16f-Mathf.Abs(d-sand))/.06f);
            var forward=At(d+span)-At(d-span);
            return Quaternion.LookRotation(forward,Vector3.up);
        }
    }

    public sealed partial class FaunaField
    {
        const float CaseDelay=.9f,SeatDelay=.85f,ExitSpeed=.27f;
        internal static readonly float BothAtSand=CaseDelay+Mathf.Max(
            new CellarerPath(-1).Length/ExitSpeed,SeatDelay+new CellarerPath(1).Length/ExitSpeed);

        internal void DrawFounders(Matrix4x4 frame,FounderCargo cargo,float age,float cover)
        {
            if(!SystemInfo.supportsInstancing) return;
            models.Look(game.eyes);
            for(int seat=0;seat<2;seat++)
            {
                float side=seat==0?-1:1;
                var path=new CellarerPath(side);
                float t=age-CaseDelay-seat*SeatDelay;
                float distance=Mathf.Clamp(t*ExitSpeed,0,path.Length);
                float dig=t-path.Length/ExitSpeed;
                bool shelter=cover>0 || age>=BothAtSand && cargo.state!=Condition.Fine;
                var pose=new FaunaContact {
                    Species=FaunaKinds.Cellarer,Herd=cargo.town,Id=cargo.bed.Animal(cargo.town,seat),
                    Position=frame.MultiplyPoint3x4(path.Body(distance)),
                    Normal=frame.MultiplyVector(path.Facing(distance)*Vector3.up),Up=frame.MultiplyVector(Vector3.up),
                    Forward=frame.MultiplyVector(Vector3.right*side),
                    Scale=1,FullScale=1,Maturity=1,Vitality=1,Phase=distance*(2*Mathf.PI/.20f),
                    CaseTravel=side*distance,Rest=t<-.35f?1:0,
                    Act=shelter?FaunaAct.Lie:t<=0?FaunaAct.Guard:dig<0?FaunaAct.Walk:
                        dig<2.88f?FaunaAct.Dig:seat==0?FaunaAct.Stand:FaunaAct.Guard,
                    ActAge=cover>0?cover:shelter?1:Mathf.Max(0,dig)
                };
                models.Draw(in pose,true);
                if(dig>0) Colonies.DugSand(frame,side,Mathf.Min(1,dig/2.88f));
            }
            if(age>=BothAtSand)
            {
                const float z=-.64f;
                if(cargo.Grown)
                {
                    const float x=-.24f;
                    var up=frame.MultiplyVector(Vector3.up);
                    var grown=new FaunaContact {
                        Species=FaunaKinds.Cellarer,Herd=cargo.town,Id=cargo.bed.Animal(cargo.town,2),
                        Position=frame.MultiplyPoint3x4(new Vector3(x,HomeSteel.BedRise(x,z,true),z)),
                        Normal=up,Up=up,Forward=frame.MultiplyVector(Vector3.right),
                        Scale=1,FullScale=1,Maturity=1,Vitality=1,
                        Act=cover>0 || cargo.state!=Condition.Fine?FaunaAct.Lie:cargo.Bread?FaunaAct.Lick:FaunaAct.Guard,
                        ActAge=cover>0?cover:(float)(BinarySystem.Time%3600)
                    };
                    models.Draw(in grown,true);
                }
                if(cargo.Bread)
                {
                    var (mesh,finish)=game.Tools.Real(Inventory.Tool.Cellarbread);
                    var at=new Vector3(0,HomeSteel.BedRise(0,z,true)+.018f,z);
                    Graphics.RenderMesh(new RenderParams(finish[0]){layer=Sightlines.Landscape},mesh,0,
                        frame*Matrix4x4.TRS(at,Quaternion.identity,Vector3.one*.28f));
                }
            }
            models.Flush();
        }
    }

    internal sealed partial class ColonyField
    {
        Mesh homeRim;
        Material warmSand;

        static Vector3 BedMouth(float side)
        {
            float x=(CellarerPath.Stop+.16f)*side,z=FreightCase.BedChannel*side;
            return new Vector3(x,HomeSteel.BedRise(x,z,true)+.004f,z);
        }

        RenderParams BedSand()
        {
            if(!warmSand)
            {
                warmSand=new Material(Resources.Load<Shader>("Burrow")){hideFlags=HideFlags.HideAndDontSave};
                warmSand.SetFloat("_BurrowHeight",.004f);
                warmSand.SetVector(SoilId,new Vector4(.55f,.25f,.085f,1));
            }
            return new RenderParams(warmSand){layer=Sightlines.Landscape};
        }

        internal void DugSand(Matrix4x4 frame,float side,float progress)
        {
            if(!homeRim) homeRim=MouthRim();
            var centre=BedMouth(side);
            Graphics.RenderMesh(BedSand(),homeRim,0,
                frame*Matrix4x4.TRS(centre,Quaternion.identity,Vector3.one*(.72f*Mathf.Sqrt(progress))));
        }

        internal bool ClearOfMouths(Vector3 position)
        {
            if(lookedSeed!=Seed(Ochre)) return false;
            var p=game.Rotation*position;
            double east=game.Latitude*Radius+p.x,north=game.SurfaceAngle*Radius+p.z;
            foreach(var town in chimneys)
                foreach(var m in town.Mouths)
                    if(RangeSquared(m.East-east,m.North-north)<CellarerCrowd.Fear*CellarerCrowd.Fear) return false;
            return true;
        }

        // Local presentation only. A listener entering an already hot room
        // hears one complete warning, even if the keeper is away.
        sealed class Warning
        {
            internal string id;
            internal int frame;
            internal float cover,pulse=1;
            internal int seat;
            internal bool called;
        }
        readonly List<Warning> warnings=new();
        readonly Vector3[] pairMouths=new Vector3[2];
        CellarerAudio indoor;
        Warning indoorCaller;

        Mesh homeSeal;

        void Seals(Matrix4x4 frame,Warning warning)
        {
            if(!homeSeal)
            {
                homeSeal=Burrows.Lathe("Bed sand",new[]{0,.045f,.085f,.14f,.17f},
                    new[]{.05f,.068f,.064f,.027f,-.06f},(r,_)=>new Color(r==0?.4f:0,0,0,1),28,.04f);
            }
            var draw=BedSand();
            for(int i=0;i<2;i++)
            {
                float lift=warning.seat==i && warning.pulse<.18f?.024f*Mathf.Sin(Mathf.PI*warning.pulse/.18f):0;
                float y=Mathf.SmoothStep(-.14f,0,warning.cover/.42f)+lift;
                Graphics.RenderMesh(draw,homeSeal,0,frame*Matrix4x4.Translate(BedMouth(i==0?-1:1)+Vector3.up*y));
            }
        }

        float Shelter(HomeSite site,HomeFitting bed,FounderCargo cargo,Matrix4x4 frame)
        {
            var ear=game.eyes.transform.position;
            if((frame.GetPosition()-ear).sqrMagnitude>16*16 ||
                !site.Fittings.TryGetValue(cargo.tray,out var pan) || pan.Kind!=HomeKind.SandBed ||
                !HomeShape.Host(bed,out var mouth) || !HomeShape.Host(pan,out var tray) ||
                CellarerRoom.Air(site,mouth,tray) is not {} gas || !double.IsFinite(gas.Celsius) || !double.IsFinite(gas.Pressure)) return 0;

            Warning warning=null;
            foreach(var w in warnings)
                if(w.id==cargo.bed.id && w.frame>=Time.frameCount-1) { warning=w; break; }
            bool hot=gas.Celsius>CellarerRoom.Ceiling;
            if(warning==null)
            {
                if(!hot) return 0;
                warning=new Warning {id=cargo.bed.id};
                warnings.Add(warning);
            }
            float dt=game.Halted?0:Time.deltaTime;
            warning.pulse+=dt;
            warning.cover=Mathf.MoveTowards(warning.cover,hot || cargo.state!=Condition.Fine?.42f:0,dt);
            if(warning.cover>0) Seals(frame,warning);
            if(!hot)
            {
                warning.called=false;
                if(warning.cover>0) warning.frame=Time.frameCount;
                if(indoorCaller==warning) { indoor.Cancel(); indoorCaller=null; }
                return warning.cover;
            }
            warning.frame=Time.frameCount;
            if(warning.cover<.42f || dt<=0 || AudioListener.pause) return warning.cover;
            indoor??=new CellarerAudio(game.weather.transform);
            if(!warning.called && indoorCaller==null && indoor.Call(CellarerAudio.Signal.Heat,pairMouths))
            {
                indoorCaller=warning;
                warning.called=true;
            }
            if(indoorCaller==warning)
            {
                for(int i=0;i<2;i++)
                    pairMouths[i]=frame.MultiplyPoint3x4(BedMouth(i==0?-1:1));
                if(indoor.Play(dt,ear,game.Settings.nature,(float)(gas.Pressure/HomeAir.Standard),1,null))
                    (warning.seat,warning.pulse)=(indoor.HeatMouth,0);
                if(!indoor.Calling) indoorCaller=null;
            }
            return warning.cover;
        }

        internal void DrawHomeCases()
        {
            foreach(var cargo in game.FounderCases.Values)
            {
                if(cargo.fitting==0 || game.Home.Ledger.Find(cargo.site) is not {} site ||
                    game.Home.Of(site) is not {Awake:true,Distance:<80} view || !view.Root ||
                    !site.Fittings.TryGetValue(cargo.fitting,out var f) || f.Kind!=HomeKind.SandBed) continue;
                var frame=view.Root.localToWorldMatrix*Matrix4x4.TRS(f.Position+Vector3.up*.92f,f.Rotation,Vector3.one);
                var twin=DrawBed(frame,in cargo);
                if(cargo.Awake)
                {
                    float age=cargo.released is double start?(float)(BinarySystem.Time-start):8f;
                    twin.Open(age);
                    float cover=age>=FaunaField.BothAtSand?Shelter(site,f,cargo,frame):0;
                    field.DrawFounders(frame,cargo,age,cover);
                }
            }
            for(int i=warnings.Count-1;i>=0;i--)
                if(warnings[i].frame!=Time.frameCount)
                {
                    if(indoorCaller==warnings[i]) { indoor.Cancel(); indoorCaller=null; }
                    warnings.RemoveAt(i);
                }
        }
    }
}
