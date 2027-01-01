using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Seats identify the same adults before and after a journey. The host
    // owns legacy pairs. A guest's connection number is only a live handle.
    [Serializable]
    internal struct PairClaim
    {
        public uint first,second;
        public string owner;
        internal bool Held => !string.IsNullOrEmpty(owner);
        internal bool Matches(uint a,uint b) => Held
            ? first==a && second==b && Guid.TryParseExact(owner,"N",out _)
            : first==0 && second==0;

        internal static PairClaim Take(uint a,uint b,CrewSession crew=null,int peer=0) =>
            new() {first=a,second=b,owner=peer==0?Guid.Empty.ToString("N"):crew.KeeperId(peer)};

        internal const int Bytes=25;
        internal void Write(BinaryWriter w)
        {
            w.Write(Held);
            w.Write(first);
            w.Write(second);
            w.Write((Held?Guid.ParseExact(owner,"N"):Guid.Empty).ToByteArray());
        }

        internal static PairClaim Read(BinaryReader r)
        {
            bool held=r.ReadBoolean();
            uint a=r.ReadUInt32(),b=r.ReadUInt32();
            var id=new Guid(r.ReadBytes(16));
            return new PairClaim {first=a,second=b,owner=held?id.ToString("N"):null};
        }
    }

    internal sealed partial class CrewHost
    {
        // Derive a public keeper label from the host's existing per-pilot
        // identity. Never put the login identity itself in saves or packets.
        internal string KeeperId(int peer)
        {
            foreach(var entry in known)
                if(entry.Value==peer)
                {
                    using var hash=System.Security.Cryptography.SHA256.Create();
                    var bytes=hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes("keeper/"+entry.Key));
                    return new Guid(bytes.AsSpan(0,16)).ToString("N");
                }
            return null;
        }
    }

    public sealed partial class CrewSession
    {
        internal string KeeperId(int peer) => core.KeeperId(peer);
    }

    // Only the live pair reserves the case. Peer numbers never persist.
    [Serializable]
    internal struct SleepingPair
    {
        public uint seed,key;
        public PairClaim claim;
        public int tips;
        // Zero in older journeys means the original two Thimblebacks.
        public int foldrays;
        internal readonly bool Family => foldrays!=0;
        internal readonly string Name => Family?"Foldrays":"Thimblebacks";
        internal readonly (int x,int z) Origin => FoldrayFamily.Cell(east,north);
        internal readonly string Cargo => Family?$"{foldrays} Foldrays in cold sleep":$"Two Thimblebacks in cold sleep     {tips} sedge tips";
        public double east,north;
        public bool awake;
        public double bedEast,bedNorth,exposure,feedingSeconds;
        public float heading;

        // A provisioned bank supplies 12 fallen tips an hour. About 20 g
        // dry in 24 tips, with the undigested quarter all at one nest.
        internal const int FeedingTime=2*3600;
        internal readonly int PelletMinutes => (int)Math.Ceiling((FeedingTime-feedingSeconds)/60);

        internal void Feed(double dt,Expedition game,CrewSession crew)
        {
            feedingSeconds+=dt;
            if(feedingSeconds<FeedingTime) return;
            var lip=new Place(0,bedEast+.45*Math.Sin(heading),bedNorth+.45*Math.Cos(heading),0);
            var pat=new DungPat{east=lip.East,north=lip.North,units=1,pellets=true};
            if(TryGround(lip.East,lip.North,out float y) && y+OpenOcean.Draft>Waterline(lip.East,lip.North) &&
                (crew?.Get<CrewDung>() is {} net?net.LeavePellets(pat):game && game.LeaveDung(pat)))
                feedingSeconds-=FeedingTime;
            else feedingSeconds=FeedingTime-5;
        }

        internal const int Limit=KeeperVisit.Limit;
        internal readonly bool Valid => key!=0 && (foldrays==0 || foldrays is >=2 and <=6 && key==FoldrayFamily.Key(Origin)) && claim.Matches(Id(0),Id(1)) && tips>=0 && Place.Valid(0,east,north,12) &&
            feedingSeconds is >=0 and <FeedingTime && exposure is >=0 and <=Limit && float.IsFinite(heading) && Place.Valid(0,bedEast,bedNorth,12);
        internal readonly PairLoad Load => new(Family?FaunaKinds.Foldray:FaunaKinds.Thimbleback,KeeperCase.HandGrams,
            claim.Held?claim.first:Id(0),claim.Held?claim.second:Id(1),Family?foldrays:2);
        internal readonly bool InHand => key!=0 && !awake && !Load.Freight;
        internal readonly bool From(uint terrain,uint bank) => key!=0 && seed==terrain && key==bank;
        internal readonly uint Id(int seat) => Family?FoldrayFamily.Identity(Origin,seat):LifeHash.Seeded(seed,key,(uint)seat);

        internal void Claim(in ThimbleNest nest,CrewSession crew,int peer)
        {
            claim=PairClaim.Take(Id(0),Id(1),crew,peer);
            awake=true;
            bedEast=east;
            bedNorth=north;
            heading=Family?0:Mathf.Atan2(nest.path.x,nest.path.y);
        }
    }

    internal sealed class PairHistory
    {
        internal PastureHart hart;
        internal SleepingPair Sleepers { get; private set; }
        internal int Keeper { get; private set; }
        internal readonly HashSet<long> spentBanks=new();
        static long Donor(uint seed,uint key) => ((long)seed<<32)|key;
        internal bool Spent(uint seed,uint key) => spentBanks.Contains(Donor(seed,key));
        internal bool EmptyBank(uint seed,uint key) => !Sleepers.Family && Sleepers.From(seed,key) || Spent(seed,key);

        // Keep the host's hand free to recover a guest's case on departure.
        internal bool CaseBusy(int peer) => Sleepers.InHand && (peer==0 || Keeper==peer);

        // Old journeys and live host updates can both contain the fatal reading.
        internal void SetSleepers(SleepingPair pair,int peer)
        {
            if(pair.key!=0 && pair.exposure>=SleepingPair.Limit)
            {
                spentBanks.Add(Donor(pair.seed,pair.key));
                pair=default;
            }
            if(pair.key!=0 && !pair.claim.Held) pair.Load.Recover(ref pair.claim);
            LifeLedger.keptMeadow=pair.Family?pair.Origin:null;
            (Sleepers,Keeper)=(pair,pair.key==0?0:peer);
        }
    }

    public sealed partial class FloraField
    {
        internal readonly PairHistory pairs=new();
        internal SleepingPair Sleepers => pairs.Sleepers;
        internal int Keeper => pairs.Keeper;
        internal HashSet<long> spentBanks => pairs.spentBanks;
        internal bool EmptyBank(uint seed,uint key) => pairs.EmptyBank(seed,key);
        internal void SetSleepers(SleepingPair pair,int peer) => pairs.SetSleepers(pair,peer);
        internal static bool HasSedge(FloraHistory history,int peer) => history.sedges.Carrying(peer);
        internal bool CarryingPair(int peer) => Sleepers.InHand && Keeper==peer;
        internal bool PairInHand => CarryingPair(Gardener);
        bool CaseBusy(int peer) => pairs.CaseBusy(peer);
    }

    public sealed partial class FaunaField
    {
        internal FaunaRig SleepingRig(PairLoad load) => models.Sleeping(load.species);
        internal void FillCase(KeeperCase carrier,SleepingPair pair)
        {
            var load=pair.Load;
            carrier.Show(load,SleepingRig(load));
        }
        internal const float PairSeconds=2;
        float lastPairWork;
        internal float SleepProgress { get; private set; }
        internal readonly struct PairReach
        {
            internal readonly uint key;
            internal readonly int bank;
            internal readonly KeeperTray tray;
            internal readonly PastureHart home;
            internal PairReach(PastureHart home):this() => (key,bank,tray,this.home)=(home.claim.first,Pasture,default,home);
            internal readonly HomeSite site;
            internal readonly string caseId;
            readonly ushort fitting,pan;
            internal PairReach(HomeSite site,ushort fitting,FounderCargo cargo):this()
            {
                this.site=site;
                this.fitting=fitting;
                pan=cargo.tray;
                caseId=cargo.bed.id;
                key=fitting; // Local holds use the nonzero fitting, never a network town key.
                bank=-1;
            }
            internal PairReach(uint key,int bank):this() => (this.key,this.bank,tray)=(key,bank,default);
            internal PairReach(KeeperTray tray):this() => (key,bank,this.tray)=(tray.town,-1,tray);
            internal readonly FoldrayFamily family;
            internal PairReach(FoldrayFamily family):this(FoldrayFamily.Key(family.cell),RayBank) => this.family=family;
            internal bool AtBed => bank==Kept;
            internal bool AtTray => tray.founders.id!=null;
            internal bool Same(PairReach other) => key==other.key && family?.cell==other.family?.cell && AtBed==other.AtBed &&
                site==other.site && caseId==other.caseId && fitting==other.fitting && pan==other.pan &&
                home.Bed==other.home.Bed && home.claim.first==other.home.claim.first &&
                tray.founders.id==other.tray.founders.id && tray.founders.claim.Held==other.tray.founders.claim.Held;
        }
        PairReach heldPair;
        uint holding => heldPair.key;
        Vector3 stopped;
        int lastHold=-1;

        internal bool AimPair(Ray ray,out string hint) => AimPair(ray,out hint,out _);

        internal bool AimPair(Ray ray,out string hint,out string animal)
        {
            animal="Thimbleback";
            hint=null;
            if(world!=0 || !flora || flora.InHand(out _) || flora.CarriedSedge(0,out _)) return false;
            if(AtHart(ray,game.transform.position,game.Crew?.Active==true?game.Crew.LocalPeer:0,out _,out hint)) { animal="Reedhart"; return true; }
            if(flora.Sleepers.key!=0)
                return AimKept(ray,game.transform.position,game.Crew?.Active==true?game.Crew.LocalPeer:0,out _,out hint);
            if(AtFamily(ray,game.transform.position,out var family))
            {
                hint=family.Flying?"Foldrays     Wait for the family to return":"Hold E   Claim Foldray family";
                return true;
            }
            for(int i=0;i<banks;i++)
            {
                if(!AtLip(i,ray,game.transform.position,out bool ready)) continue;
                hint=nests[i].brood?"Thimblebacks     Young in the nest":
                    ready?"Hold E   Claim both Thimblebacks":"Thimblebacks     Wait behind both until they settle";
                return true;
            }
            return false;
        }

        bool AtLip(int i,Ray ray,Vector3 feet,out bool ready)
        {
            ready=false;
            ref readonly var nest=ref nests[i];
            ref readonly var a=ref pairPoses[2*i];
            ref readonly var b=ref pairPoses[2*i+1];
            if(a.Id==0 || b.Id==0 || flora.EmptyBank(seed,nest.key) || warnings.ContainsKey(nest.key) || a.Exposed || b.Exposed) return false;
            return AtLip(ray,feet,a,b,BankPosition(a),BankPosition(b),game.Rotation,true,nest.brood,out ready);
        }

        internal static bool AtLip(Ray ray,Vector3 feet,FaunaContact a,FaunaContact b,Vector3 left,Vector3 right,
            Quaternion rotation,bool scene,bool brood,out bool ready)
        {
            ready=false;
            var up=Quaternion.Inverse(rotation)*Vector3.up;
            bool Blocked(Vector3 point) => scene &&
                Physics.Linecast(ray.origin,point,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if((feet-left).sqrMagnitude>2.25f || (feet-right).sqrMagnitude>2.25f) return false;
            var lip=(left+right)*.5f+up*.045f;
            float along=Vector3.Dot(lip-ray.origin,ray.direction);
            if(along<=0 || along>Expedition.HandReach || (ray.GetPoint(along)-lip).sqrMagnitude>.14f*.14f || Blocked(lip)) return false;
            ready=!brood && Settled(a,left) && Settled(b,right);
            return true;

            bool Settled(in FaunaContact p,Vector3 at)
            {
                if(p.Dependents!=0 || p.Act!=FaunaAct.Watch || p.Speed!=0 || p.Gaze.Facing==Vector2.zero ||
                    p.ActAge<ThimbleNest.SettledAge) return false;
                var to=rotation*(feet-at);
                return FaunaSight.See(p,new Vector2(to.x,to.z),1)==0 &&
                    !Blocked(at+up*.045f);
            }
        }

        internal bool ReadyPair(uint key,Ray ray,Vector3 feet,int peer,out int bank)
        {
            bank=-1;
            if(World!=0 || world!=0 || !flora ||
                flora.CarriedSedge(0,out _) || flora.CarriedSedge(peer,out _)) return false;
            if(flora.Sleepers.key!=0)
            {
                if(key!=0 && key!=flora.Sleepers.key || !AimKept(ray,feet,peer,out var bed,out _,key!=0) || bed.key==0) return false;
                if(key==0) destination=bed;
                if(destination.awake!=bed.awake || destination.key!=bed.key) return false;
                bank=Kept;
                return true;
            }
            for(int i=0;i<banks;i++)
                if((key==0 || key==nests[i].key) && AtLip(i,ray,feet,out bool ready) && ready)
                {
                    bank=i;
                    return true;
                }
            return false;
        }

        internal bool ReachPair(uint key,Ray ray,Vector3 feet,int peer,out PairReach reach,bool beginning=false)
        {
            reach=default;
            if(World==Ochre)
            {
                if(!Colonies.ReachFounders(ray,feet,peer,beginning,out var tray)) return false;
                reach=new PairReach(tray);
            }
            else
            {
                if(AtHart(ray,feet,peer,out var home,out _))
                {
                    reach=new PairReach(home);
                    return reach.key!=0 && (key==0 || key==reach.key);
                }
                if(World==0 && world==0 && flora && flora.Sleepers.key==0 && AtFamily(ray,feet,out var family))
                {
                    if(family.Flying || flora.CarriedSedge(0,out _) || flora.CarriedSedge(peer,out _)) return false;
                    reach=new PairReach(family);
                    return key==0 || key==reach.key;
                }
                if(!ReadyPair(key,ray,feet,peer,out int bank)) return false;
                reach=new PairReach(PairKey(bank),bank);
            }
            return reach.key!=0 && (key==0 || key==reach.key);
        }

        // Called after Gather, so a call or departure on the final frame wins.
        internal void HoldPair(bool held,float dt)
        {
            var crew=game.Crew;
            var net=crew?.Get<CrewSleep>();
            net?.CheckGuest();
            AttendPair(dt,net);
            // Losing focus between the claim and the transport prompt is
            // not a release. Require a fresh press before putting either pair to sleep.
            bool pressed=game.Hands.Held(Act.Use) || game.Hands.Held(Act.Click);
            bool bedPressed=game.Hands.Held(Act.PlantCase);
            if(!released && !held && !pressed && !bedPressed) released=true;
            if(!released) return;
            bool atSand=heldPair.site!=null;
            bool sand=game.HoldSand(atSand,bedPressed,out var reach);
            held=sand || held && !atSand;
            if(!held && holding==0) return;
            bool guest=crew?.Active==true && !crew.IsHost;
            var eye=game.eyes.transform;
            var ray=new Ray(eye.position,eye.forward);
            var feet=game.transform.position;
            int frame=Time.frameCount;
            bool moved=holding!=0 && (lastHold!=frame-1 || (feet-stopped).sqrMagnitude>.0001f);
            lastHold=frame;
            bool paused=!held && !pressed && !bedPressed && !atSand && game.AimingAtPair &&
                Hands.CanResume(SleepProgress*PairSeconds,lastPairWork);
            if(moved || (!held && !paused) || dt<=0 || game.Feet.Momentum.sqrMagnitude>.0025f ||
                !sand && !ReachPair(holding,ray,feet,guest?crew.LocalPeer:0,out reach) ||
                holding!=0 && !heldPair.Same(reach))
            {
                if(holding!=0)
                {
                    if(guest) net?.Request(0,false);
                    released=!pressed && !bedPressed;
                }
                heldPair=default;
                SleepProgress=0;
                return;
            }
            if(paused) return;
            lastPairWork=Time.time;
            if(holding==0)
            {
                stopped=feet;
                heldPair=reach;
                if(guest) net?.Request(holding,false,reach);
            }
            SleepProgress+=Mathf.Min(.1f,dt)/PairSeconds;
            if(SleepProgress<1) return;
            if(sand) game.FinishSand(reach);
            else if(guest) net?.Request(holding,true);
            else Keep(reach,0);
            released=false;
            SleepProgress=0;
            heldPair=default;
        }

        internal void WriteReach(BinaryWriter w,PairReach reach)
        {
            int bank=reach.bank;
            if(bank==RayBank)
            {
                w.Write(reach.family.E);
                w.Write(reach.family.N);
                w.Write(reach.family.size);
                return;
            }
            if(bank==Pasture)
            {
                w.Write(reach.home.x);
                w.Write(reach.home.z);
                w.Write(reach.home.site);
                return;
            }
            if(reach.AtTray)
            {
                w.Write(Guid.ParseExact(reach.tray.founders.id,"N").ToByteArray());
                return;
            }
            if(bank==Kept)
            {
                w.Write(destination.awake);
                w.Write(destination.bedEast);
                w.Write(destination.bedNorth);
                return;
            }
            ref readonly var nest=ref nests[bank];
            w.Write(nest.east);
            w.Write(nest.north);
            w.Write(nest.path.x);
            w.Write(nest.path.y);
            w.Write(nest.ground);
            w.Write(nest.rain);
            w.Write(nest.tips);
            missedTips.TryGetValue(nest.key,out var missed);
            w.Write(missed.trip);
            w.Write(missed.count);
        }

        internal void Keep(PairReach reach,int peer)
        {
            int bank=reach.bank;
            if(reach.AtTray)
            {
                Colonies.KeepFounders(reach.tray,peer);
                return;
            }
            if(bank==Pasture) { KeepHart(reach.home,peer); return; }
            if(bank==Kept)
            {
                destination.exposure=flora.Sleepers.exposure;
                destination.feedingSeconds=flora.Sleepers.feedingSeconds;
                flora.SetSleepers(destination,peer);
                visit=new KeeperVisit {present=destination.awake};
                game.Crew?.Get<CrewSleep>()?.Report();
                return;
            }
            SleepingPair pair;
            ThimbleNest nest=default;
            if(reach.family is {} family)
            {
                LifeLedger.Remember(family);
                game.Crew?.Get<CrewFoldray>()?.Share(family);
                pair=new SleepingPair {seed=seed,key=reach.key,east=family.E,north=family.N,foldrays=family.size};
            }
            else
            {
                nest=nests[bank];
                missedTips.TryGetValue(nest.key,out var missed);
                pair=new SleepingPair {seed=seed,key=nest.key,east=nest.east,north=nest.north,
                    tips=nest.Reserve(LifeClock.Now,missed)};
                pairPoses[2*bank]=pairPoses[2*bank+1]=default;
            }
            pair.Claim(nest,game.Crew,peer);
            visit=default;
            flora.SetSleepers(pair,peer);
            game.Crew?.Get<CrewSleep>()?.Report();
        }
    }

    // One open cradle. A guest asks to begin, then to latch. During the
    // hold the host checks the replicated walker against its own live bank.
    internal sealed class CrewSleep : CrewReplica
    {
        enum Action : byte { Begin, Latch, Suffering, Good, Coping }
        const int Header=5, Family=Header+20, Meadow=Header+12, Tray=Header+16, Bed=Header+17, Bank=Header+48;
        readonly PairHistory field;
        uint target;
        string founder;
        bool kept,meadow;
        PastureHart bed;
        int witness;
        int keeper;
        float began;
        bool latch;
        Vector3 stopped;

        internal CrewSleep(CrewSession crew,Expedition game):base(crew,game) =>
            field=game?.weather.GetComponent<FloraField>().pairs??new PairHistory();

        internal void Request(uint key,bool finish,FaunaField.PairReach reach=default)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write(key);
            w.Write((byte)(finish?Action.Latch:Action.Begin));
            if(reach.key!=0) game.Fauna.WriteReach(w,reach);
            Send(bytes.ToArray(),0);
        }

        internal static byte[] Packet(SleepingPair pair,int peer)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write(peer);
            w.Write(pair.seed);
            w.Write(pair.key);
            w.Write(pair.tips);
            w.Write(pair.east);
            w.Write(pair.north);
            w.Write(pair.awake);
            w.Write(pair.bedEast);
            w.Write(pair.bedNorth);
            w.Write(pair.heading);
            w.Write(pair.exposure);
            w.Write(pair.feedingSeconds);
            pair.claim.Write(w);
            if(pair.Family) w.Write(pair.foldrays);
            return bytes.ToArray();
        }

        internal void ReportHart() => Send(field.hart.Packet());
        internal void Report(int peer=-1) => Send(Packet(field.Sleepers,field.Keeper),peer);
        internal bool CaseBusy(int peer) => field.CaseBusy(peer);
        internal bool Reaching(int peer,uint key) => target==key && keeper==peer;

        // Replay history only on join. The ordered log carries subsequent deaths
        // as the final pair reading, before the next capture.
        internal IEnumerable<byte[]> Snapshot()
        {
            yield return new byte[8];
            if(field.hart.claim.Held) yield return field.hart.Packet();
            foreach(long donor in field.spentBanks) yield return BitConverter.GetBytes(donor);
            yield return Packet(field.Sleepers,field.Keeper);
        }

        internal override void Joined(int peer)
        {
            if(field.Keeper==0 && field.Sleepers.awake && field.Sleepers.claim.owner==crew.KeeperId(peer))
            {
                field.SetSleepers(field.Sleepers,peer);
                Report();
            }
            foreach(var record in Snapshot()) Send(record,peer);
        }

        internal void ReportLoss(SleepingPair pair) => Send(Packet(pair,0));
        internal override void Left(int peer)
        {
            if(keeper==peer) target=0;
            if(!crew.IsHost || field.Keeper!=peer) return;
            lastReading=float.NegativeInfinity;
            field.SetSleepers(field.Sleepers,0);
            Report();
        }

        internal bool Present(int peer,Vector3 bed)
        {
            if(Pilot(peer) is not {} pilot || !pilot.Heard || pilot.Away || pilot.Frame.Lost ||
                Vessel(peer) is not {} vessel || vessel.Frame.World!=0 || vessel.Frame.Orbit || vessel.Frame.InTransfer ||
                !pilot.Frame.Outside) return false;
            return (Feet(vessel.Frame,pilot.Frame.Feet)-bed).sqrMagnitude<=16*16;
        }

        Vector3 Feet(in CrewFrame ship,Vector3 feet)
        {
            var delta=new Vector3((float)((ship.Latitude-game.Latitude)*Radius),(float)(ship.Altitude-game.Local.Position.y),
                (float)(Math.IEEERemainder(ship.Longitude-game.SurfaceAngle,2*Math.PI)*Radius));
            return Quaternion.Inverse(game.Rotation)*(delta+ship.Rotation*feet);
        }

        ThimbleNest nest;
        (double trip,int count) missed;
        SleepingPair next;
        double east,north;

        bool ReadReach(BinaryReader r,int peer,uint key)
        {
            nest=default;
            next=field.Sleepers;
            if(r.BaseStream.Length==Bed)
            {
                byte wake=r.ReadByte();
                east=r.ReadDouble();
                north=r.ReadDouble();
                if(wake>1 || !Place.Valid(0,east,north,12) || field.Keeper!=peer ||
                    !next.From(Seed(0),key) || !next.awake && wake==0 ||
                    wake==0 && (east!=next.bedEast || north!=next.bedNorth)) return false;
                next.awake=wake==1;
                next.bedEast=east;
                next.bedNorth=north;
                return true;
            }
            east=r.ReadDouble();
            north=r.ReadDouble();
            if(r.BaseStream.Length==Family)
            {
                int count=r.ReadInt32();
                if(next.key!=0 || field.EmptyBank(Seed(0),key) || !Place.Valid(0,east,north,12)) return false;
                var cell=FoldrayFamily.Cell(east,north);
                if(key!=FoldrayFamily.Key(cell) || count is <2 or >6) return false;
                var saved=FoldrayFamily.Saved(cell);
                if(cell==FoldrayFamily.OldBank && (!FoldrayFamily.Here || saved==null ||
                    east!=FoldrayFamily.East || north!=FoldrayFamily.North)) return false;
                if(count!=(saved?.size ?? FloraField.FoldrayMeadow(cell.x,cell.z).size)) return false;
                next=new SleepingPair{seed=Seed(0),key=key,east=east,north=north,foldrays=count};
                return true;
            }
            var path=new Vector2(r.ReadSingle(),r.ReadSingle());
            float ground=r.ReadSingle(),rain=r.ReadSingle();
            int tips=r.ReadInt32();
            missed=(r.ReadDouble(),r.ReadInt32());
            if(next.key!=0 || field.EmptyBank(Seed(0),key) || !Place.Valid(0,east,north,12) ||
                !(path.sqrMagnitude is >.3f and <1.6f) || !(ground is >=1.2f and <=12) ||
                !float.IsFinite(rain) || tips<0 || !double.IsFinite(missed.trip) || missed.count<0) return false;
            var fern=.24f*path.normalized;
            if(!ThimbleNest.Provision(east-fern.x,north-fern.y,ground,tips,rain,out nest) || nest.brood) return false;
            (nest.key,nest.east,nest.north,nest.path)=(key,east,north,path);
            next=new SleepingPair{seed=Seed(0),key=key,east=east,north=north};
            return true;
        }

        // Metres relative to the bank. Keep the subtraction in double precision
        // until the last step so moving two centimetres is visible at the seam.
        static Vector3 AtBank(in CrewFrame ship,Vector3 feet,double x,double z)
        {
            double radius=RadiusOf(0);
            var offset=ship.Rotation*feet;
            return new Vector3((float)(ship.Latitude*radius+offset.x-x),(float)(ship.Altitude+offset.y),
                (float)Math.IEEERemainder(ship.Longitude*radius+offset.z-z,2*Math.PI*radius));
        }

        bool ReadyServer(int peer,Ray ray,Vector3 feet,bool start)
        {
            if(FloraField.HasSedge(crew.Flora,0) ||
                FloraField.HasSedge(crew.Flora,peer)) return false;
            if(nest.key!=0)
            {
                double now=LifeClock.Now;
                if(field.Sleepers.key!=0 || field.EmptyBank(next.seed,next.key) ||
                    !nest.Pose(now,0,out var a,analytical:true) || !nest.Pose(now,1,out var b,analytical:true) ||
                    a.Exposed || b.Exposed) return false;
                Vector3 PointAt(in FaunaContact p) => new((float)(p.East-east),p.Position.y,(float)(p.North-north));
                return FaunaField.AtLip(ray,feet,a,b,PointAt(a),PointAt(b),Quaternion.identity,false,nest.brood,out bool ready) && ready;
            }
            if(next.Family && !kept)
            {
                if(field.Sleepers.key!=0 || !TryGround(east,north,out float level) ||
                    FoldrayFamily.Saved(next.Origin)?.Flying==true) return false;
                var mouth=Vector3.up*(level+FoldrayNest.Lip.y);
                float distance=Vector3.Dot(mouth-ray.origin,ray.direction);
                return distance>0 && distance<=Expedition.HandReach && (feet-mouth).sqrMagnitude<=2.25f &&
                    (ray.GetPoint(distance)-mouth).sqrMagnitude<=.14f*.14f;
            }
            if(field.Keeper!=peer || !field.Sleepers.From(next.seed,next.key) || !field.Sleepers.awake && !next.awake ||
                !TryLand(0,east,north,out float deck,out var normal)) return false;
            float y=deck+LandingGear.Feet[0].y;
            var lip=Vector3.up*(y+(next.awake?0:.05f));
            float along=Vector3.Dot(lip-ray.origin,ray.direction);
            float radius=next.awake?.1f:.32f;
            if(along<=0 || along>Expedition.HandReach || (feet-lip).sqrMagnitude>2.25f || (ray.GetPoint(along)-lip).sqrMagnitude>radius*radius) return false;
            if(!next.awake) return true;
            if(field.Sleepers.awake)
            {
                var pair=field.Sleepers;
                if(!TryGround(pair.bedEast,pair.bedNorth,out float ground)) return false;
                var from=new Vector3((float)(pair.bedEast-east),ground+.05f,(float)ImpactField.Wrap(0,pair.bedNorth-north));
                if((feet-from).sqrMagnitude>2.25f) return false;
            }
            if(normal.y<.88f || y+OpenOcean.Draft<Waterline(east,north)+.1f ||
                OverlapsRock(east,north,.2f)) return false;
            if(start) next.heading=Mathf.Atan2(-ray.direction.x,-ray.direction.z);
            return true;
        }

        // Only the keeper can sample the loaded shelter. The listener counts
        // time between consecutive readings while that walker is at the bed.
        float due,lastReading=float.NegativeInfinity;
        KeeperVisit visit;

        internal void Climate(uint key,bool suffers,bool fine)
        {
            if(Time.time<due) return;
            due=Time.time+1;
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write(key);
            w.Write((byte)(suffers?Action.Suffering:fine?Action.Good:Action.Coping));
            Send(bytes.ToArray(),0);
        }

        Verdict Attend(int peer,uint key,Action climate)
        {
            var pair=field.Sleepers;
            if(game!=null || field.Keeper!=peer || !pair.awake || pair.key!=key ||
                Pilot(peer) is not {} pilot || !pilot.Heard || pilot.Away || pilot.Frame.Lost || !pilot.Frame.Outside ||
                Vessel(peer) is not {} vessel || vessel.Frame.World!=0 || vessel.Frame.Orbit || vessel.Frame.InTransfer ||
                !TryGround(pair.bedEast,pair.bedNorth,out float y) ||
                (AtBank(vessel.Frame,pilot.Frame.Feet,pair.bedEast,pair.bedNorth)-Vector3.up*y).sqrMagnitude>16*16)
                return Verdict.Ignored;
            float dt=Time.time-lastReading;
            lastReading=Time.time;
            if(dt>2) { visit=default; return Verdict.Applied; }
            visit.Attend(ref pair.exposure,dt,climate==Action.Suffering?CellarerRoom.Condition.Suffers:
                climate==Action.Good?CellarerRoom.Condition.Fine:CellarerRoom.Condition.Copes);
            if(!pair.Family && climate==Action.Good && dt>0) pair.Feed(dt,null,crew);
            bool report=pair.PelletMinutes!=field.Sleepers.PelletMinutes || pair.exposure!=field.Sleepers.exposure;
            if(!report && pair.feedingSeconds==field.Sleepers.feedingSeconds) return Verdict.Applied;
            field.SetSleepers(pair,peer);
            if(pair.exposure>=SleepingPair.Limit) ReportLoss(pair);
            else if(report) Report();
            return Verdict.Applied;
        }

        internal void Alarm(int source,uint key)
        {
            if(target==key && nest.key==key && source==Authority(keeper,CrewWildlife.AuthorityRadius)) target=0;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(game!=null) return;
            CheckGuest();
            // Peer zero has no hands on a listener. Recover a departed keeper's
            // case on the first free pilot, including after an empty session.
            if(!field.Sleepers.InHand || field.Keeper!=0) return;
            foreach(var pilot in crew.Pilots)
            {
                if(!pilot.Heard || pilot.Away || pilot.Frame.Lost || FloraField.HasSedge(crew.Flora,pilot.Peer)) continue;
                field.SetSleepers(field.Sleepers,pilot.Peer);
                Report();
                break;
            }
        }

        bool ReadyHart(int peer,uint key,Ray ray,Vector3 feet,out FaunaField.PairReach reach)
        {
            reach=default;
            if(field.hart.claim.Held || field.Sleepers.InHand ||
                FloraField.HasSedge(crew.Flora,0) || FloraField.HasSedge(crew.Flora,peer) ||
                !crew.Get<CrewWildlife>().Hart(witness,key,out var sample)) return false;
            foreach(var plug in crew.Flora.sedges.Values)
            {
                if(plug.Bed!=bed.Bed || plug.seed!=Seed(0) || plug.bloom || plug.Shrub || !plug.Rooted(LifeClock.Now)) continue;
                var home=bed;
                if(!FaunaField.RemoteHart(sample,ray,feet,east,north,latch,ref home)) return false;
                reach=new FaunaField.PairReach(home);
                return true;
            }
            return false;
        }

        bool Ready(int peer,uint key,bool start,out FaunaField.PairReach reach)
        {
            reach=default;
            if(Pilot(peer) is not {} pilot || !pilot.Heard || pilot.Away ||
                Vessel(peer) is not {} vessel || vessel.Frame.World!=(founder==null?0:Ochre) ||
                vessel.Frame.Orbit || vessel.Frame.InTransfer || !pilot.Frame.Outside || pilot.Frame.Lost ||
                pilot.Frame.Seated || pilot.Frame.Floating || pilot.Frame.Walking.sqrMagnitude>.0025f) return false;
            ref var ship=ref vessel.Frame;
            ref var body=ref pilot.Frame;
            if(meadow && (witness<0 || witness!=Authority(peer,CrewWildlife.AuthorityRadius))) return false;
            bool remote=meadow && witness!=crew.LocalPeer;
            bool absolute=game==null || remote;
            var turn=absolute?Quaternion.identity:Quaternion.Inverse(game.Rotation);
            var feet=absolute?AtBank(ship,body.Feet,east,north):Feet(ship,body.Feet);
            if(start) stopped=feet;
            if((feet-stopped).sqrMagnitude>.0004f) return false;
            var eye=feet+turn*ship.Rotation*body.Facing*(body.Crouched?new Vector3(0,1.06f,.175f):new Vector3(0,1.62f,.11f));
            var aim=turn*ship.Rotation*body.Facing*Quaternion.Euler(body.Pitch,0,0)*Vector3.forward;
            if(remote) return ReadyHart(peer,key,new Ray(eye,aim),feet,out reach);
            if(game==null) return ReadyServer(peer,new Ray(eye,aim),feet,start);
            return game.Fauna.ReachPair(start?0:key,new Ray(eye,aim),feet,peer,out reach,start) &&
                reach.key==key && meadow==(reach.home.claim.first!=0) && (!meadow || reach.home.Bed==bed.Bed) && reach.tray.founders.id==founder && reach.AtBed==kept;
        }

        internal void CheckGuest()
        {
            if(target==0) return;
            float elapsed=Time.time-began;
            if(elapsed>4 || !Ready(keeper,target,false,out var reach)) target=0;
            else if(latch && elapsed>=2)
            {
                target=0;
                if(meadow)
                {
                    if(reach.home.Take(field,crew,keeper)) ReportHart();
                }
                else if(game!=null) game.Fauna.Keep(reach,keeper);
                else
                {
                    if(nest.key!=0)
                    {
                        next.tips=nest.Reserve(LifeClock.Now,missed);
                        next.Claim(nest,crew,keeper);
                    }
                    else if(next.Family && !kept)
                    {
                        next.Claim(default,crew,keeper);
                        if(FoldrayFamily.Saved(next.Origin)==null)
                            LifeLedger.Remember(new FoldrayFamily {cell=next.Origin,size=next.foldrays});
                    }
                    else
                    {
                        next.exposure=field.Sleepers.exposure;
                        next.feedingSeconds=field.Sleepers.feedingSeconds;
                    }
                    lastReading=Time.time;
                    visit=new KeeperVisit {present=nest.key==0 && next.awake};
                    field.SetSleepers(next,keeper);
                    Report();
                }
            }
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost)
            {
                if(source<=0 || r.BaseStream.Length is not (Header or Family or Bed or Bank or Tray or Meadow)) return Verdict.Malformed;
                uint key=r.ReadUInt32();
                var action=(Action)r.ReadByte();
                if(action>Action.Coping) return Verdict.Malformed;
                bool survey=action==Action.Begin && key!=0;
                if(survey==(r.BaseStream.Length==Header)) return Verdict.Malformed;
                if(action>=Action.Suffering) return Attend(source,key,action);
                // Scene hosts measure their own bank. A rival's request must
                // also be consumed without overwriting the active survey.
                if(target!=0 && keeper!=source)
                {
                    r.BaseStream.Position=r.BaseStream.Length;
                    return Verdict.Ignored;
                }
                if(action==Action.Begin)
                {
                    target=0;
                    latch=false;
                    kept=r.BaseStream.Length==Bed;
                    meadow=r.BaseStream.Length==Meadow;
                    if(meadow)
                    {
                        bed=new PastureHart{x=r.ReadInt32(),z=r.ReadInt32(),site=r.ReadInt32()};
                        if(!bed.ValidBed) return Verdict.Malformed;
                        FloraField.SedgePoint(bed.Bed,out east,out north);
                        witness=Authority(source,CrewWildlife.AuthorityRadius);
                        nest=default;
                    }
                    founder=r.BaseStream.Length==Tray?new Guid(r.ReadBytes(16)).ToString("N"):null;
                    if(game!=null) r.BaseStream.Position=r.BaseStream.Length;
                    else if(founder!=null || !meadow && key!=0 && !ReadReach(r,source,key)) return Verdict.Ignored;
                    if(key!=0 && crew.KeeperId(source)!=null && Ready(source,key,true,out _)) (keeper,target,began)=(source,key,Time.time);
                    return Verdict.Applied;
                }
                float elapsed=Time.time-began;
                if(key==0 || key!=target || elapsed<1.8f || elapsed>4) return Verdict.Ignored;
                latch=true;
                return Verdict.Applied;
            }
            if(source!=0) return Verdict.Malformed;
            if(r.BaseStream.Length==PastureHart.Bytes)
            {
                var home=PastureHart.Read(r);
                if(!home.Valid) return Verdict.Malformed;
                field.hart=home;
                return Verdict.Applied;
            }
            if(r.BaseStream.Length==8)
            {
                long donor=r.ReadInt64();
                if(donor==0) { field.spentBanks.Clear(); field.hart=default; }
                else if((uint)donor==0) return Verdict.Malformed;
                else field.spentBanks.Add(donor);
                return Verdict.Applied;
            }
            if(r.BaseStream.Length!=69+PairClaim.Bytes && r.BaseStream.Length!=73+PairClaim.Bytes) return Verdict.Malformed;
            int peer=r.ReadInt32();
            var pair=new SleepingPair{seed=r.ReadUInt32(),key=r.ReadUInt32(),tips=r.ReadInt32(),east=r.ReadDouble(),north=r.ReadDouble()};
            byte awake=r.ReadByte();
            pair.awake=awake==1;
            pair.bedEast=r.ReadDouble();
            pair.bedNorth=r.ReadDouble();
            pair.heading=r.ReadSingle();
            pair.exposure=r.ReadDouble();
            pair.feedingSeconds=r.ReadDouble();
            pair.claim=PairClaim.Read(r);
            if(r.BaseStream.Position<r.BaseStream.Length) pair.foldrays=r.ReadInt32();
            if(peer<0 || awake>1 || (pair.key!=0 || pair.awake) && !pair.Valid) return Verdict.Malformed;
            field.SetSleepers(pair,peer);
            return Verdict.Applied;
        }
    }
}
