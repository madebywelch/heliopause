using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Only the live pair reserves the case. Peer numbers never persist.
    [Serializable]
    internal struct SleepingPair
    {
        public uint seed,key;
        public int tips;
        public double east,north;
        public bool awake;
        public double bedEast,bedNorth,exposure;
        public float heading;
        internal const int Limit=4*3600;
        internal readonly bool Valid => key!=0 && tips>=0 && Place.Valid(0,east,north,12) &&
            exposure is >=0 and <=Limit && float.IsFinite(heading) && Place.Valid(0,bedEast,bedNorth,12);
        internal readonly bool From(uint terrain,uint bank) => key!=0 && seed==terrain && key==bank;
        internal readonly uint Id(int seat) => LifeHash.Seeded(seed,key,(uint)seat);
    }

    internal sealed class PairHistory
    {
        internal SleepingPair Sleepers { get; private set; }
        internal int Keeper { get; private set; }
        internal readonly HashSet<long> spentBanks=new();
        static long Donor(uint seed,uint key) => ((long)seed<<32)|key;
        internal bool EmptyBank(uint seed,uint key) => Sleepers.From(seed,key) || spentBanks.Contains(Donor(seed,key));

        // Keep the host's hand free to recover a guest's case on departure.
        internal bool CaseBusy(int peer) => Sleepers.key!=0 && (peer==0 || Keeper==peer);

        // Old journeys and live host updates can both contain the fatal reading.
        internal void SetSleepers(SleepingPair pair,int peer)
        {
            if(pair.key!=0 && pair.exposure>=SleepingPair.Limit)
            {
                spentBanks.Add(Donor(pair.seed,pair.key));
                pair=default;
            }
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
        internal static bool HasSedge(FloraHistory history,int peer) => Carrying(history,peer);
        internal bool CarryingPair(int peer) => Sleepers.key!=0 && !Sleepers.awake && Keeper==peer;
        internal bool PairInHand => CarryingPair(Gardener);
        bool CaseBusy(int peer) => pairs.CaseBusy(peer) ||
            peer==0 && LifeLedger.Foldrays is {Cased:true};
    }

    public sealed partial class FaunaField
    {
        internal void FillCase(KeeperCase carrier,SleepingPair pair) => carrier.Show(pair,models.Thimblebacks);
        internal FaunaRig SleepingCellarers => models.Sleeping(FaunaKinds.Cellarer);
        internal float SleepProgress { get; private set; }
        uint holding;
        string founderHold;
        Vector3 stopped;
        int lastHold=-1;

        int rayReturn=-1;
        bool cradle;

        bool AtCradle(Ray ray,out string hint)
        {
            hint=null;
            if(LifeLedger.Foldrays is not {Gathering:true} family || !twoRations ||
                BinarySystem.Time>=surveyRays || !FoldrayFamily.Here || !MeadowPair.Arrived ||
                game.Crew is {Active:true,IsHost:false} || !flora || flora.Sleepers.key!=0 ||
                flora.CarriedSedge(0,out _) || !game.Outside || !game.Keeping) return false;
            var (_,e,n)=FoldrayFamily.Bank;
            var lip=inverse*Relative(e,n,IntactHeight(e,n)+FoldrayNest.Lip.y);
            float along=Vector3.Dot(lip-ray.origin,ray.direction);
            if((game.transform.position-lip).sqrMagnitude>1.5f*1.5f || along<=0 ||
                (ray.GetPoint(along)-lip).sqrMagnitude>.12f*.12f ||
                Physics.Linecast(ray.origin,lip,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            hint=family.Visits<2?$"Hold E   Keep the cradle still for returning Foldrays     {family.Visits}/2 feeds":
                family.Flying?"Foldrays     Wait for the last return":"Hold E   Put six Foldrays into cold sleep";
            return true;
        }

        bool HoldCradle(bool held,float dt,Ray ray,Vector3 feet)
        {
            if(!held || dt<=0 || game.Feet.Momentum.sqrMagnitude>.0025f || !AtCradle(ray,out _))
            {
                if(!cradle) return false;
                cradle=false;
                SleepProgress=0;
                return true;
            }
            var family=LifeLedger.Foldrays;
            if(!cradle)
            {
                stopped=feet;
                cradle=true;
                SleepProgress=0;
                return true;
            }
            if(family.Visits<2)
            {
                if(rayReturn==Time.frameCount && family.Feed())
                {
                    rayReturn=-1;
                    game.Crew?.Get<CrewFoldray>()?.Share();
                }
                return true;
            }
            if(family.Flying) { SleepProgress=0; return true; }
            SleepProgress+=Mathf.Min(.1f,dt)*.5f;
            if(SleepProgress<1) return true;
            // Reserve a full wild night for both groups. The shutter must
            // recheck its own interval when the keeper gets there.
            if(family.Seal())
            {
                game.Crew?.Get<CrewFoldray>()?.Share();
                game.CrewNotice($"Six Foldrays in cold sleep     {family.HandCase.pearls} pearls");
                released=false;
            }
            cradle=false;
            SleepProgress=0;
            return true;
        }

        internal bool AimPair(Ray ray,out string hint)
        {
            hint=null;
            if(world!=0 || !flora || flora.InHand(out _) || flora.CarriedSedge(0,out _)) return false;
            if(LifeLedger.Foldrays is {Cased:true}) return false;
            if(AtCradle(ray,out hint)) return true;
            if(flora.Sleepers.key!=0)
                return AimKept(ray,game.transform.position,game.Crew?.Active==true?game.Crew.LocalPeer:0,out _,out hint);
            for(int i=0;i<banks;i++)
            {
                if(!AtLip(i,ray,game.transform.position,out bool ready)) continue;
                hint=nests[i].brood?"Thimblebacks     Young in the nest":
                    ready?"Hold E   Put both Thimblebacks into cold sleep":"Thimblebacks     Wait behind both until they settle";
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
            if(along<=0 || (ray.GetPoint(along)-lip).sqrMagnitude>.14f*.14f || Blocked(lip)) return false;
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
            if(World!=0 || world!=0 || !flora || LifeLedger.Foldrays is {Cased:true} ||
                flora.CarriedSedge(0,out _) || flora.CarriedSedge(peer,out _)) return false;
            if(flora.Sleepers.key!=0)
            {
                if(key!=0 && key!=flora.Sleepers.key || !AimKept(ray,feet,peer,out var bed,out _) || bed.key==0) return false;
                if(key==0) destination=bed;
                if(destination.awake!=bed.awake || destination.key!=bed.key ||
                    DistanceSq(destination.bedEast-bed.bedEast,destination.bedNorth-bed.bedNorth)>.01f) return false;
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

        // Called after Gather, so a call or departure on the final frame wins.
        internal void HoldPair(bool held,float dt)
        {
            var crew=game.Crew;
            var net=crew?.Get<CrewSleep>();
            net?.CheckGuest();
            AttendPair(dt,net);
            if(!held) released=true;
            if(!released) return;
            if(!held && !cradle && holding==0 && founderHold==null) return;
            bool guest=crew?.Active==true && !crew.IsHost;
            var eye=game.eyes.transform;
            var feet=game.transform.position;
            int frame=Time.frameCount;
            if((cradle || holding!=0 || founderHold!=null) && (lastHold!=frame-1 || (feet-stopped).sqrMagnitude>.0001f))
                held=false;
            lastHold=frame;
            if(holding==0 && founderHold==null && HoldCradle(held,dt,new Ray(eye.position,eye.forward),feet)) return;
            if(held && dt>0 && World==Ochre && !guest && holding==0 && Colonies.ReachFounders(founderHold,out var tray))
            {
                if(founderHold==null)
                {
                    stopped=feet;
                    founderHold=tray.founders.id;
                }
                SleepProgress+=Mathf.Min(.1f,dt)*.5f;
                if(SleepProgress<1) return;
                Colonies.SealFounders(tray);
                released=false;
                founderHold=null;
                SleepProgress=0;
                return;
            }
            if(founderHold!=null)
            {
                founderHold=null;
                SleepProgress=0;
                return;
            }
            if(!held || dt<=0 || game.Feet.Momentum.sqrMagnitude>.0025f ||
                !ReadyPair(holding,new Ray(eye.position,eye.forward),feet,guest?crew.LocalPeer:0,out int bank))
            {
                if(guest && holding!=0) net?.Request(0,false);
                holding=0;
                SleepProgress=0;
                return;
            }
            if(holding==0)
            {
                stopped=feet;
                holding=bank==Kept?flora.Sleepers.key:nests[bank].key;
                if(guest) net?.Request(holding,false,bank);
            }
            SleepProgress+=Mathf.Min(.1f,dt)*.5f;
            if(SleepProgress<1) return;
            if(guest) net?.Request(holding,true);
            else Seal(bank,0);
            released=false;
            SleepProgress=0;
            holding=0;
        }

        // Only the observer has loaded plants and colliders. ReadyPair checks
        // them every frame and sends a cancellation if any check stops passing.
        internal void WriteReach(BinaryWriter w,int bank)
        {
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

        internal void Seal(int bank,int peer)
        {
            if(bank==Kept)
            {
                destination.exposure=flora.Sleepers.exposure;
                flora.SetSleepers(destination,peer);
                attended=destination.awake;
                grace=0;
                game.Crew?.Get<CrewSleep>()?.Report();
                return;
            }
            ref readonly var nest=ref nests[bank];
            missedTips.TryGetValue(nest.key,out var missed);
            var pair=new SleepingPair{seed=seed,key=nest.key,east=nest.east,north=nest.north,
                tips=nest.Reserve(LifeClock.Now,missed)};
            flora.SetSleepers(pair,peer);
            pairPoses[2*bank]=pairPoses[2*bank+1]=default;
            game.Crew?.Get<CrewSleep>()?.Report();
        }
    }

    // One open cradle. A guest asks to begin, then to latch. During the
    // hold the host checks the replicated walker against its own live bank.
    internal sealed class CrewSleep : CrewReplica
    {
        enum Action : byte { Begin, Latch, Suffering, Good, Coping }
        const int Header=5, Bed=Header+17, Bank=Header+48;
        readonly PairHistory field;
        uint target;
        int keeper;
        float began;
        bool latch;
        Vector3 stopped;

        internal CrewSleep(CrewSession crew,Expedition game):base(crew,game) =>
            field=game?.weather.GetComponent<FloraField>().pairs??new PairHistory();

        internal void Request(uint key,bool finish,int bank=-1)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write(key);
            w.Write((byte)(finish?Action.Latch:Action.Begin));
            if(bank!=-1) game.Fauna.WriteReach(w,bank);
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
            return bytes.ToArray();
        }

        internal void Report(int peer=-1) => Send(Packet(field.Sleepers,field.Keeper),peer);
        internal bool CaseBusy(int peer) => field.CaseBusy(peer);
        internal bool Reaching(int peer,uint key) => target==key && keeper==peer;

        // Replay history only on join. The ordered log carries subsequent deaths
        // as the final pair reading, before the next capture.
        internal IEnumerable<byte[]> Snapshot()
        {
            yield return new byte[8];
            foreach(long donor in field.spentBanks) yield return BitConverter.GetBytes(donor);
            yield return Packet(field.Sleepers,field.Keeper);
        }

        internal override void Joined(int peer)
        {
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
                    !next.From(Seed(0),key) || next.awake==(wake==1) ||
                    next.awake && (east!=next.bedEast || north!=next.bedNorth)) return false;
                next.awake=wake==1;
                next.bedEast=east;
                next.bedNorth=north;
                return true;
            }
            east=r.ReadDouble();
            north=r.ReadDouble();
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
            if(LifeLedger.Foldrays is {Cased:true} || FloraField.HasSedge(crew.Flora,0) ||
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
            if(field.Keeper!=peer || !field.Sleepers.From(next.seed,next.key) || field.Sleepers.awake==next.awake ||
                !TryLand(0,east,north,out float deck,out var normal)) return false;
            float y=deck+LandingGear.Feet[0].y;
            var lip=Vector3.up*(y+(next.awake?0:.05f));
            float along=Vector3.Dot(lip-ray.origin,ray.direction);
            float radius=next.awake?.1f:.32f;
            if(along<=0 || (feet-lip).sqrMagnitude>2.25f || (ray.GetPoint(along)-lip).sqrMagnitude>radius*radius) return false;
            if(!next.awake) return true;
            if(along>2.45f || normal.y<.88f || y+OpenOcean.Draft<Waterline(east,north)+.1f ||
                OverlapsRock(east,north,.2f)) return false;
            if(start) next.heading=Mathf.Atan2(-ray.direction.x,-ray.direction.z);
            return true;
        }

        // Only the keeper can sample the loaded shelter. The listener counts
        // time between consecutive readings while that walker is at the bed.
        float due,lastReading=float.NegativeInfinity,grace;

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
            if(dt>2) { grace=300; return Verdict.Applied; }
            grace=Mathf.Max(0,grace-dt);
            FaunaField.Exposure(ref pair,dt,climate==Action.Suffering && grace==0,climate==Action.Good);
            if(pair.exposure==field.Sleepers.exposure) return Verdict.Applied;
            field.SetSleepers(pair,peer);
            if(pair.exposure>=SleepingPair.Limit) ReportLoss(pair);
            else Report();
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
            if(field.Sleepers.key==0 || field.Keeper!=0) return;
            foreach(var pilot in crew.Pilots)
            {
                if(!pilot.Heard || pilot.Away || pilot.Frame.Lost || FloraField.HasSedge(crew.Flora,pilot.Peer)) continue;
                field.SetSleepers(field.Sleepers,pilot.Peer);
                Report();
                break;
            }
        }

        bool Ready(int peer,uint key,bool start,out int bank)
        {
            bank=-1;
            if(Pilot(peer) is not {} pilot || !pilot.Heard || pilot.Away ||
                Vessel(peer) is not {} vessel || vessel.Frame.World!=0 ||
                vessel.Frame.Orbit || vessel.Frame.InTransfer || !pilot.Frame.Outside || pilot.Frame.Lost ||
                pilot.Frame.Seated || pilot.Frame.Floating || pilot.Frame.Walking.sqrMagnitude>.0025f) return false;
            ref var ship=ref vessel.Frame;
            ref var body=ref pilot.Frame;
            var turn=game==null?Quaternion.identity:Quaternion.Inverse(game.Rotation);
            var feet=game==null?AtBank(ship,body.Feet,east,north):Feet(ship,body.Feet);
            if(start) stopped=feet;
            if((feet-stopped).sqrMagnitude>.0004f) return false;
            var eye=feet+turn*ship.Rotation*body.Facing*(body.Crouched?new Vector3(0,1.06f,.175f):new Vector3(0,1.62f,.11f));
            var aim=turn*ship.Rotation*body.Facing*Quaternion.Euler(body.Pitch,0,0)*Vector3.forward;
            if(game==null) return ReadyServer(peer,new Ray(eye,aim),feet,start);
            return game.Fauna.ReadyPair(start?0:key,new Ray(eye,aim),feet,peer,out bank) && game.Fauna.PairKey(bank)==key;
        }

        internal void CheckGuest()
        {
            if(target==0) return;
            float elapsed=Time.time-began;
            if(elapsed>4 || !Ready(keeper,target,false,out int bank)) target=0;
            else if(latch && elapsed>=2)
            {
                target=0;
                if(game!=null) game.Fauna.Seal(bank,keeper);
                else
                {
                    if(nest.key!=0) next.tips=nest.Reserve(LifeClock.Now,missed);
                    else next.exposure=field.Sleepers.exposure;
                    lastReading=Time.time;
                    grace=0;
                    field.SetSleepers(next,keeper);
                    Report();
                }
            }
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost)
            {
                if(source<=0 || r.BaseStream.Length is not (Header or Bed or Bank)) return Verdict.Malformed;
                uint key=r.ReadUInt32();
                var action=(Action)r.ReadByte();
                if(action>Action.Coping) return Verdict.Malformed;
                bool survey=action==Action.Begin && key!=0;
                if(survey==(r.BaseStream.Length==Header)) return Verdict.Malformed;
                if(action>=Action.Suffering) return Attend(source,key,action);
                // Scene hosts measure their own bank. A rival's request must
                // also be consumed without overwriting the active survey.
                if(game!=null || target!=0 && keeper!=source) r.BaseStream.Position=r.BaseStream.Length;
                if(target!=0 && keeper!=source) return Verdict.Ignored;
                if(action==Action.Begin)
                {
                    target=0;
                    latch=false;
                    if(key!=0 && game==null && !ReadReach(r,source,key)) return Verdict.Ignored;
                    if(key!=0 && Ready(source,key,true,out _)) (keeper,target,began)=(source,key,Time.time);
                    return Verdict.Applied;
                }
                float elapsed=Time.time-began;
                if(key==0 || key!=target || elapsed<1.8f || elapsed>4) return Verdict.Ignored;
                latch=true;
                return Verdict.Applied;
            }
            if(source!=0) return Verdict.Malformed;
            if(r.BaseStream.Length==8)
            {
                long donor=r.ReadInt64();
                if(donor==0) field.spentBanks.Clear();
                else if((uint)donor==0) return Verdict.Malformed;
                else field.spentBanks.Add(donor);
                return Verdict.Applied;
            }
            if(r.BaseStream.Length!=61) return Verdict.Malformed;
            int peer=r.ReadInt32();
            var pair=new SleepingPair{seed=r.ReadUInt32(),key=r.ReadUInt32(),tips=r.ReadInt32(),east=r.ReadDouble(),north=r.ReadDouble()};
            byte awake=r.ReadByte();
            pair.awake=awake==1;
            pair.bedEast=r.ReadDouble();
            pair.bedNorth=r.ReadDouble();
            pair.heading=r.ReadSingle();
            pair.exposure=r.ReadDouble();
            if(peer<0 || awake>1 || (pair.key!=0 || pair.awake) && !pair.Valid) return Verdict.Malformed;
            field.SetSleepers(pair,peer);
            return Verdict.Applied;
        }
    }
}
