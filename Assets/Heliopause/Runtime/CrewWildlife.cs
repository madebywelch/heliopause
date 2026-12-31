using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A grazing group shares hunters, guards and calves. Replicate in arc
    // metres. Deck transforms and terrain foot placement stay local.
    internal sealed class CrewWildlife : CrewReplica
    {
        // Two players at one water see one herd, from either bank.
        internal const float AuthorityRadius=340,Fresh=.8f;
        const float Calm=.25f, Alarmed=.1f; // Seconds between two reports of a herd
        internal const int Bytes=48;        // For one animal
        const byte None=255, Unsaid=254;    // A companion that is nobody, or not in this packet
        internal const byte BankTag=254;
        const byte PastureTag=253,TownTag=252,CellarTag=251,HearthTag=249,RimeTag=244,RoostTag=248,FeedingTag=245,
            RayTag=243,BillTag=241,WickTag=207;
        internal const byte ShoreTag=247;
        bool reportingTowns,reportingShore,reportingHomes,reportingIce,reportingRoosts,reportingFeeding,
            reportingRays,reportingBills,reportingWicks;
        Sample[] incoming=new Sample[FaunaField.Capacity], current=new Sample[FaunaField.Capacity];
        int count,owner=-1,world=-1;
        float received,next,soon;
        bool fresh,reportingHart;
        internal bool Following { get; private set; }
        internal int Received { get; private set; }

        internal CrewWildlife(CrewSession crew,Expedition game):base(crew,game) {}

        // Everything in a packet is told from its first animal.
        internal struct Frame
        {
            internal double East,North,Sent;
            internal float Ground;
            internal uint[] Herds;
            internal int Count;
        }

        internal struct Sample
        {
            internal FaunaContact pose;
            internal Vector2 course;
            internal float ground,exposure;
            internal Vector3 slope;
            internal byte guardian,quarry,partner; // Places in the packet
            internal float restPhase,lane,escape,recovery,returnDelay,age,cooldown,left;
            internal bool hungry;
            internal LowmaneDung dung;

            static byte Unit(float v) => (byte)RoundToInt(255*Clamp01(v));
            static sbyte Signed(float v) => (sbyte)RoundToInt(127*Clamp(v,-1,1));
            static float Signed(BinaryReader r) => Max(-1,r.ReadSByte()/127f);
            static short Angle(Vector2 v) => (short)RoundToInt(Atan2(v.x,v.y)*(32767/PI));
            static Vector2 Direction(short a) => new(Sin(a*(PI/32767)),Cos(a*(PI/32767)));
            static sbyte Quarter(Vector2 v) => (sbyte)RoundToInt(Atan2(v.x,v.y)*(127/PI));
            static Vector2 Direction(sbyte a) => new(Sin(a*(PI/127)),Cos(a*(PI/127)));
            static short Scaled(double v,double unit) => (short)Math.Clamp(Math.Round(v/unit),-32767,32767);
            static byte Tick(float v,float unit) => (byte)Clamp(RoundToInt(v/unit),0,255);

            const byte ThimbleMeal=254, FanMeal=255;
            static string Meal(int world,int code) => code switch
            {
                0 => null,
                ThimbleMeal => new FaunaContact { Species=FaunaKinds.Thimbleback }.Name,
                FanMeal => "Thawfold",
                1 or 2 => FloraLineage.For(world,world==2?3-code:code+1,0).SpeciesName,
                _ => new FaunaContact { Species=code-3 }.Name
            };

            internal void Write(BinaryWriter w,int world,in Frame frame)
            {
                ref var p=ref pose;
                w.Write((byte)Array.IndexOf(frame.Herds,p.Herd,0,frame.Count));
                w.Write((byte)p.Species); w.Write(p.Seat); w.Write((byte)p.Rank); w.Write(p.Generation);
                w.Write(Scaled(p.East-frame.East,.02)); w.Write(Scaled(p.North-frame.North,.02)); w.Write(Scaled(ground-frame.Ground,.01));
                w.Write(Signed(slope.x)); w.Write(Signed(slope.z));
                w.Write(Angle(p.Direction)); w.Write(Quarter(p.Travel));
                w.Write((ushort)Clamp(RoundToInt(p.Speed*1000),0,65535)); w.Write((byte)(RoundToInt(p.Phase*(256/(2*PI)))&255));
                w.Write(Signed(p.TurnRate/8)); w.Write(Signed(p.Attention));
                w.Write(Unit(p.Alarm)); w.Write(Unit(p.Rest)); w.Write(Unit(p.Graze)); w.Write(Unit(p.Vigilance));
                w.Write(Unit(p.Hunger)); w.Write(Unit(p.Stamina)); w.Write(Unit(p.Predator?p.Pounce:p.Leap));
                w.Write((ushort)((p.Sentinel?1:0)|(p.Running?2:0)|(p.Watching?4:0)|(p.Regrouping?8:0)|
                    (p.Feeding?16:0)|(hungry?32:0)|(p.Waiting?64:0)|(int)p.Hunt<<7|(p.Dependents!=0?0x4000:0)|(p.Trust>=FaunaField.HartTrust?0x8000:0)));
                w.Write((byte)p.Act); w.Write((ushort)Clamp(RoundToInt(p.ActAge*20),0,65535));
                var focus=p.Feeding?p.Plant:p.Focus;
                w.Write(Scaled(focus.x,.01)); w.Write(Scaled(focus.y,.01));
                w.Write(quarry); w.Write(guardian); w.Write(partner);
                w.Write(Quarter(course)); w.Write(Unit(restPhase));
                if(p.Predator)
                {
                    w.Write((ushort)Clamp(RoundToInt(age*10),0,65535)); w.Write(Tick(cooldown,1)); w.Write(Tick(escape,.02f));
                }
                else if(p.Species==FaunaKinds.Ledgehorn)
                {
                    // Sink of the chest in metres and pitch of the leap in degrees.
                    w.Write(Scaled(p.Air.z,.001)); w.Write(Scaled(p.Air.w,.01));
                }
                else
                {
                    w.Write((sbyte)Clamp(RoundToInt(lane*2),-127,127)); w.Write(Tick(escape,.02f));
                    w.Write(Tick(recovery,.1f)); w.Write(Tick(returnDelay,.1f));
                }
                byte food=0;
                if(world==2 && p.FeedingOn==Meal(world,FanMeal)) food=FanMeal;
                else if(world==0 && p.FeedingOn==Meal(world,ThimbleMeal)) food=ThimbleMeal;
                else if(p.FeedingOn!=null)
                    for(byte i=1;i<3+FaunaKinds.Count;i++) if(Meal(world,i)==p.FeedingOn) { food=i; break; }
                w.Write(food);
                if(FaunaKinds.Released(p.Herd,p.Species,p.Seat)) w.Write(Unit(exposure));
                if(p.Species==FaunaKinds.Lowmane)
                {
                    w.Write(dung.grams);
                    w.Write((ushort)dung.swallowed);
                    w.Write((byte)dung.units);
                    if(dung.units==0) return;
                    w.Write(dung.east);
                    w.Write(dung.north);
                    w.Write((ushort)dung.seeds);
                    w.Write(dung.fade);
                    w.Write(dung.frozen);
                }
            }

            // Strange: well formed, but this machine works out a different
            // animal for that herd and age. Clocks can differ by one birth.
            internal bool Read(BinaryReader r,int world,double age,in Frame frame,ref bool strange)
            {
                this=default;
                ref var p=ref pose;
                int herd=r.ReadByte();
                if(herd>=frame.Count) return false;
                p.Herd=frame.Herds[herd]; p.Species=r.ReadByte();
                byte seat=p.Seat=r.ReadByte(); byte rank=r.ReadByte();
                ushort generation=r.ReadUInt16();
                if(p.Species>=FaunaKinds.Count || (!LifeNiche.Native(p.Species,world) && !FaunaKinds.Released(p.Herd,p.Species,seat)) || seat>=FaunaPopulation.Seats(p.Species) || rank>=FaunaPopulation.MaxFamily) return false;
                bool other=!FaunaPopulation.Profile(world,ref p,age) || p.Generation!=generation;
                strange|=other;
                p.Rank=rank;
                p.Generation=generation;
                p.Id=FaunaPopulation.Identity(world,p.Herd,seat,generation);
                p.East=frame.East+r.ReadInt16()*.02; p.North=frame.North+r.ReadInt16()*.02; ground=frame.Ground+r.ReadInt16()*.01f;
                float x=Signed(r),z=Signed(r);
                if(x*x+z*z>.75f) return false;
                slope=new(x,Sqrt(1-x*x-z*z),z);
                p.Direction=Direction(r.ReadInt16()); p.Travel=Direction(r.ReadSByte());
                p.Speed=r.ReadUInt16()*.001f; p.Phase=r.ReadByte()*(2*PI/256); p.TurnRate=8*Signed(r);
                if(p.Speed>.001f) (p.Side,p.Reverse)=(p.Travel.x,Max(0,-p.Travel.y));
                p.Attention=Signed(r);
                p.Alarm=r.ReadByte()/255f; p.Rest=r.ReadByte()/255f; p.Graze=r.ReadByte()/255f;
                p.Vigilance=r.ReadByte()/255f; p.Hunger=r.ReadByte()/255f; p.Stamina=r.ReadByte()/255f;
                float jump=r.ReadByte()/255f;
                if(p.Predator) p.Pounce=jump; else p.Leap=jump;
                ushort flags=r.ReadUInt16();
                p.Sentinel=(flags&1)!=0; p.Running=(flags&2)!=0; p.Watching=(flags&4)!=0;
                p.Regrouping=(flags&8)!=0; p.Feeding=(flags&16)!=0; hungry=(flags&32)!=0; p.Waiting=(flags&64)!=0;
                p.Turn=p.TurnRate/(p.Running?2.8f:1.75f);
                p.Hunt=(HuntPhase)((flags&0x3fff)>>7);
                p.Dependents=(byte)((flags>>14)&1);
                p.Trust=(flags&0x8000)!=0?FaunaField.HartTrust:0;
                p.Act=(FaunaAct)r.ReadByte(); p.ActAge=r.ReadUInt16()*.05f;
                p.Focus=new(r.ReadInt16()*.01f,r.ReadInt16()*.01f);
                quarry=r.ReadByte(); guardian=r.ReadByte(); partner=r.ReadByte();
                course=Direction(r.ReadSByte());
                restPhase=r.ReadByte()/255f;
                if(p.Predator)
                {
                    this.age=r.ReadUInt16()*.1f; cooldown=r.ReadByte(); escape=r.ReadByte()*.02f;
                }
                else if(p.Species==FaunaKinds.Ledgehorn) p.Air=new(0,0,r.ReadInt16()*.001f,r.ReadInt16()*.01f);
                else
                {
                    lane=r.ReadSByte()*.5f; escape=r.ReadByte()*.02f; recovery=r.ReadByte()*.1f; returnDelay=r.ReadByte()*.1f;
                    if(!(Abs(lane)<=FaunaField.Capacity && recovery<=20 && returnDelay<=16)) return false;
                }
                if(!(escape<=5)) return false;
                int food=r.ReadByte();
                if(food>=3+FaunaKinds.Count && !(world==2 && food==FanMeal) && !(world==0 && food==ThimbleMeal)) return false;
                if(p.Hunt>HuntPhase.Dragging || p.Act>FaunaAct.Roll || p.Feeding && p.Focus.sqrMagnitude>400 ||
                    !other && p.Sentinel && (p.Predator || p.Age is FaunaAge.Juvenile or FaunaAge.Adolescent)) return false;
                if(p.Feeding) (p.Plant,p.Focus)=(p.Focus,Vector2.zero);
                p.FeedingOn=Meal(world,food);
                if(FaunaKinds.Released(p.Herd,p.Species,seat)) exposure=r.ReadByte()/255f;
                if(p.Species==FaunaKinds.Lowmane)
                {
                    dung.grams=r.ReadSingle();
                    dung.swallowed=r.ReadUInt16();
                    dung.units=r.ReadByte();
                    if(!(dung.grams is >=0 and <=100000) || dung.units>100) return false;
                    if(dung.units>0)
                    {
                        dung.east=r.ReadDouble();
                        dung.north=r.ReadDouble();
                        dung.seeds=r.ReadUInt16();
                        dung.fade=r.ReadSingle();
                        dung.frozen=r.ReadBoolean();
                        if(!Place.Valid(2,dung.east,dung.north) || !(dung.fade is >=0 and <1)) return false;
                    }
                }
                p.Role=FaunaPopulation.Role(in p);
                return p.Speed<=40;
            }
        }

        internal static void Head(BinaryWriter w,int world,uint seed,double now,bool whole,in Frame frame,int count)
        {
            w.Write((byte)world); w.Write(seed); w.Write(now); w.Write(whole);
            w.Write(frame.East); w.Write(frame.North); w.Write(frame.Ground);
            w.Write((byte)frame.Count);
            for(int i=0;i<frame.Count;i++) w.Write(frame.Herds[i]);
            w.Write((byte)count);
        }

        internal static Verdict Decode(BinaryReader r,Sample[] samples,out int world,out uint seed,out bool whole,out Frame frame,out int count)
        {
            bool strange=false;
            world=r.ReadByte(); seed=r.ReadUInt32();
            double age=r.ReadDouble();
            byte full=r.ReadByte();
            whole=full==1;
            frame=new Frame{Sent=age,East=r.ReadDouble(),North=r.ReadDouble(),Ground=r.ReadSingle(),Count=r.ReadByte()};
            count=0;
            if((uint)world>=OceanWorld.WorldCount || full>1 || !(age is >=0 and <=1e10) || frame.Count>samples.Length ||
                !(Math.Abs(frame.East)<=1e9 && Math.Abs(frame.North)<=1e9 && frame.Ground is >=-100 and <=2000)) return Verdict.Malformed;
            frame.Herds=new uint[frame.Count];
            for(int i=0;i<frame.Count;i++) frame.Herds[i]=r.ReadUInt32();
            count=r.ReadByte();
            if(count>samples.Length) return Verdict.Malformed;
            for(int i=0;i<count;i++)
            {
                if(!samples[i].Read(r,world,age,in frame,ref strange)) return Verdict.Malformed;
                ref var s=ref samples[i];
                static bool Sound(byte place,int count) => place<count || place>=Unsaid;
                if(!Sound(s.quarry,count) || !Sound(s.guardian,count) || !Sound(s.partner,count)) return Verdict.Malformed;
                for(int j=0;j<i;j++)
                {
                    ref var other=ref samples[j].pose;
                    if(other.Id==s.pose.Id || other.Herd==s.pose.Herd &&
                        (other.Seat==s.pose.Seat || other.Species!=s.pose.Species)) return Verdict.Malformed;
                }
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            return strange ? Verdict.Ignored : Verdict.Applied;
        }

        // Only those whose animals this machine runs, and whoever comes near its
        // edge, so that a whole record is there by the time someone walks across it.
        internal const float Edge=50;
        internal static bool Runs(CrewSession crew,int listener,int source) =>
            crew.Authority(listener,AuthorityRadius)==source || crew.Authority(listener,AuthorityRadius+Edge)==source;
        internal override bool Wanted(int listener,int source) => Runs(crew,listener,source);

        // A host can be on another planet. Retain only trusted Reedharts,
        // replacing the named herds on partial reports just as Follow does.
        readonly List<(int peer,double sent,Sample animal)> harts=new();

        internal bool Hart(int peer,uint id,out Sample animal)
        {
            foreach(var report in harts)
                if(report.peer==peer && report.animal.pose.Id==id && Math.Abs(LifeClock.Now-report.sent)<Fresh)
                {
                    animal=report.animal;
                    return true;
                }
            animal=default;
            return false;
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            byte tag=reader.ReadByte();
            if(tag==RayTag)
            {
                if(source!=0 || crew.IsHost) return Verdict.Malformed;
                uint planet=reader.ReadUInt32();
                if(OceanWorld.World!=0 || planet!=OceanWorld.Seed(0) || game?.Fauna==null ||
                    crew.LocalPeer<0 || Authority(crew.LocalPeer,AuthorityRadius)!=source) return Verdict.Ignored;
                return game.Fauna.FollowPlacedRays(reader)?Verdict.Applied:Verdict.Malformed;
            }
            if(tag==BillTag)
            {
                if(source!=0 || crew.IsHost) return Verdict.Malformed;
                uint planet=reader.ReadUInt32();
                int n=reader.ReadByte();
                if(n>9) return Verdict.Malformed;
                Span<FaunaField.BillCall> calls=stackalloc FaunaField.BillCall[n];
                foreach(ref var call in calls)
                {
                    call.key=reader.ReadUInt32();
                    call.root=(reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32());
                    call.start=reader.ReadDouble();
                    if((call.key&127)!=117 || !double.IsFinite(call.start)) return Verdict.Malformed;
                }
                if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                if(OceanWorld.World!=0 || planet!=OceanWorld.Seed(0) || game?.Fauna==null ||
                    crew.LocalPeer<0 || Authority(crew.LocalPeer,AuthorityRadius)!=source) return Verdict.Ignored;
                game.Fauna.FollowBills(calls);
                return Verdict.Applied;
            }
            if(tag==WickTag)
            {
                if(source!=0 || crew.IsHost) return Verdict.Malformed;
                uint planet=reader.ReadUInt32();
                int n=reader.ReadByte();
                if(n>FaunaField.MaxWickNests || reader.BaseStream.Length-reader.BaseStream.Position!=21*n)
                    return Verdict.Malformed;
                if(OceanWorld.World!=0 || planet!=OceanWorld.Seed(0) || game?.Fauna==null ||
                    crew.LocalPeer<0 || Authority(crew.LocalPeer,AuthorityRadius)!=source) return Verdict.Ignored;
                var nests=game.Fauna.wickNests;
                for(int i=0;i<n;i++)
                {
                    if(i==nests.Count) nests.Add(new());
                    var nest=nests[i];
                    nest.key=reader.ReadUInt32();
                    nest.x=reader.ReadInt32();
                    nest.z=reader.ReadInt32();
                    nest.a=reader.ReadInt32();
                    nest.b=reader.ReadInt32();
                    nest.slot=reader.ReadByte();
                    if((nest.key&127)!=107 || nest.a==nest.b || nest.slot>=WickFlight.Slots)
                    {
                        nests.Clear();
                        return Verdict.Malformed;
                    }
                }
                nests.RemoveRange(n,nests.Count-n);
                game.Fauna.wickReport=Time.unscaledTime;
                return Verdict.Applied;
            }
            if(tag==FeedingTag)
            {
                if(source!=0 || crew.IsHost) return Verdict.Malformed;
                int feedingPlanet=reader.ReadByte();
                uint planet=reader.ReadUInt32();
                int n=reader.ReadByte();
                if((feedingPlanet!=0 && feedingPlanet!=OceanWorld.Ochre) || n>FaunaField.FeedingLimit) return Verdict.Malformed;
                Span<FaunaField.FeedingSite> beds=stackalloc FaunaField.FeedingSite[n];
                for(int i=0;i<n;i++)
                {
                    ref var bed=ref beds[i];
                    bed.key=reader.ReadUInt32();
                    bed.x=reader.ReadDouble();
                    bed.z=reader.ReadDouble();
                    if((bed.key&127)!=118 || !double.IsFinite(bed.x) || !double.IsFinite(bed.z)) return Verdict.Malformed;
                }
                if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                if(OceanWorld.World!=feedingPlanet || planet!=OceanWorld.Seed(feedingPlanet) || game?.Fauna==null ||
                    crew.LocalPeer<0 || Authority(crew.LocalPeer,AuthorityRadius)!=source) return Verdict.Ignored;
                game.Fauna.FollowFeedingSites(beds);
                return Verdict.Applied;
            }
            if(tag==ShoreTag)
            {
                if(source!=0 || crew.IsHost) return Verdict.Malformed;
                bool local=OceanWorld.World==0 && game?.Fauna!=null && crew.LocalPeer>=0 &&
                    Authority(crew.LocalPeer,AuthorityRadius)==source;
                return FaunaField.ReadShore(reader,local?game.Fauna:null);
            }
            if(tag==RimeTag)
            {
                if(source!=0 || crew.IsHost) return Verdict.Malformed;
                uint planet=reader.ReadUInt32();
                int n=reader.ReadByte();
                if(n>LifeFrost.Limit) return Verdict.Malformed;
                Span<LifeFrost.Addition> sites=stackalloc LifeFrost.Addition[n];
                for(int i=0;i<n;i++)
                {
                    uint key=reader.ReadUInt32(),mouth=reader.ReadUInt32();
                    int species=reader.ReadByte();
                    if((key&127)!=FaunaField.RimeSlot || !FaunaField.RimeAnimal(species)) return Verdict.Malformed;
                    sites[i]=new LifeFrost.Addition(key,mouth,species);
                }
                if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                if(OceanWorld.World!=LifeLake.Home || planet!=OceanWorld.Seed(LifeLake.Home) ||
                    crew.LocalPeer<0 || Authority(crew.LocalPeer,AuthorityRadius)!=source ||
                    game?.Fauna?.IceWildlife is not LifeFrost ice) return Verdict.Ignored;
                ice.FollowSites(sites);
                return Verdict.Applied;
            }
            if(tag is TownTag or CellarTag or HearthTag or RoostTag)
            {
                bool roost=tag==RoostTag;
                bool cellar=tag==CellarTag;
                if(source!=0 || crew.IsHost) return Verdict.Malformed;
                uint planet=reader.ReadUInt32();
                int n=reader.ReadByte();
                bool hearth=tag==HearthTag;
                if(n>(roost?KiteField.Colonies:hearth?2:ColonyField.Towns)) return Verdict.Malformed;
                Span<uint> keys=stackalloc uint[n];
                Span<LifeSite> sites=stackalloc LifeSite[n];
                for(int i=0;i<n;i++)
                {
                    keys[i]=reader.ReadUInt32();
                    sites[i]=new LifeSite{East=reader.ReadDouble(),North=reader.ReadDouble(),Heading=reader.ReadSingle()};
                    if(roost)
                    {
                        sites[i].Height=reader.ReadSingle();
                        if(!float.IsFinite(sites[i].Height) || keys[..i].IndexOf(keys[i])>=0) return Verdict.Malformed;
                    }
                    if(hearth)
                    {
                        int kind=reader.ReadByte();
                        if(kind>1 || keys[..i].IndexOf(keys[i])>=0) return Verdict.Malformed;
                        sites[i].Species=kind==1?FaunaKinds.Thatchcurl:FaunaField.Hearthkeeper;
                    }
                    if((keys[i]&127)!=(roost?KiteField.RoostSlot:hearth?FaunaField.HearthSlot:cellar?124u:126u) || !double.IsFinite(sites[i].East) || !double.IsFinite(sites[i].North) ||
                        !float.IsFinite(sites[i].Heading)) return Verdict.Malformed;
                }
                if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                int target=hearth?2:cellar?OceanWorld.Ochre:0;
                if(OceanWorld.World!=target || planet!=OceanWorld.Seed(target) || game?.Fauna==null ||
                    crew.LocalPeer<0 || Authority(crew.LocalPeer,AuthorityRadius)!=source) return Verdict.Ignored;
                if(hearth) game.Fauna.Hearths?.FollowHomes(keys,sites);
                else if(cellar) game.Fauna.Colonies.FollowCellars(keys,sites);
                else if(roost) game.Fauna.Kites.FollowRoosts(keys,sites,game.Fauna.EyeEast,game.Fauna.EyeNorth);
                else game.Fauna.FollowTowns(keys,sites);
                return Verdict.Applied;
            }
            if(tag==BankTag)
            {
                bool local=crew.LocalPeer>=0 && OceanWorld.World==0 && source==Authority(crew.LocalPeer,AuthorityRadius);
                return FaunaField.ReadBanks(reader,local?game.Fauna:null,LifeClock.Now,game==null?crew.Get<CrewSleep>():null,source);
            }
            if(tag==HearthField.AlarmTag)
            {
                var local=crew.LocalPeer>=0 && OceanWorld.HasKeepers(OceanWorld.World) && source==Authority(crew.LocalPeer,AuthorityRadius);
                return HearthField.ReadAlarms(reader,local?game.Fauna?.Hearths:null,game?.EcologyTime??LifeClock.Now);
            }
            // A short pasture report is never a replacement for a follower's herd.
            if(tag!=PastureTag) reader.BaseStream.Position--;
            var verdict=Decode(reader,incoming,out int body,out uint seed,out bool whole,out var frame,out int size);
            if(verdict!=Verdict.Applied) return verdict;
            if(crew.IsHost)
            {
                double time=LifeClock.Now;
                for(int i=harts.Count-1;i>=0;i--)
                {
                    var old=harts[i];
                    if(Math.Abs(time-old.sent)>=Fresh || old.peer==source &&
                        (whole || Array.IndexOf(frame.Herds,old.animal.pose.Herd)>=0)) harts.RemoveAt(i);
                }
                if(body==0 && seed==OceanWorld.Seed(0) && Math.Abs(time-frame.Sent)<Fresh)
                    for(int i=0;i<size;i++)
                        if(incoming[i].pose.Species==FaunaKinds.Reedhart && incoming[i].pose.Trust>=FaunaField.HartTrust)
                            harts.Add((source,frame.Sent,incoming[i]));
            }
            if(tag==PastureTag) return crew.IsHost?Verdict.Applied:Verdict.Ignored;
            if(crew.LocalPeer<0 || body!=OceanWorld.World || seed!=OceanWorld.Seed(body) ||
                source!=Authority(crew.LocalPeer,AuthorityRadius)) return Verdict.Ignored;
            float now=Time.unscaledTime;
            bool known=Following && owner==source && world==body;
            if(!whole && !known) return Verdict.Ignored; // Nothing to add it to
            Name(incoming,size,whole?null:current,count);
            float wait=whole?Calm:Alarmed;
            for(int i=0;i<size;i++) incoming[i].left=known?Clamp(now-received,.5f*wait,1.4f*wait):0;
            if(whole)
            {
                (current,incoming)=(incoming,current);
                count=size;
            }
            else
            {
                // The herds it names are told afresh. The rest are as they were.
                for(int i=count-1;i>=0;i--)
                    if(Array.IndexOf(frame.Herds,current[i].pose.Herd)>=0) current[i]=current[--count];
                for(int i=0;i<size && count<current.Length;i++) current[count++]=incoming[i];
            }
            received=now;
            owner=source;
            world=body;
            fresh=true;
            Received++;
            return Verdict.Applied;
        }

        // Places in one packet mean nothing in the next. Turn them into names.
        static void Name(Sample[] samples,int size,Sample[] before,int known)
        {
            for(int i=0;i<size;i++)
            {
                ref var s=ref samples[i];
                uint Of(byte place,uint old) => place<size?samples[place].pose.Id:place==Unsaid?old:0;
                FaunaContact last=default;
                if(before!=null) for(int j=0;j<known;j++) if(before[j].pose.Id==s.pose.Id) last=before[j].pose;
                s.pose.Quarry=Of(s.quarry,last.Quarry);
                s.pose.Partner=Of(s.partner,last.Partner);
                s.pose.Guardian=Of(s.guardian,last.Guardian);
            }
        }

        internal override void Tick(float dt,bool publish)
        {
            float now=Time.unscaledTime;
            if(!publish || crew.LocalPeer<0 || now<soon || game.Fauna==null ||
                game.InOrbit || game.Lost || game.Route.Active || game.OverGround>370) return;
            bool whole=now>=next;
            soon=now+Alarmed;
            if(whole) next=now+Calm;
            // A chain of three observers can span more than one radius. Its
            // middle pilot passes on the same herd without advancing new AI.
            // Each edge points at a lower peer ID, so cycles are impossible.
            bool audience=false;
            foreach(var pilot in crew.Pilots)
                if(pilot.Peer!=crew.LocalPeer && Authority(pilot.Peer,AuthorityRadius)==crew.LocalPeer)
                {
                    audience=true;
                    break;
                }
            // A lone walker still needs a witness on the listener. Send only
            // nearby Reedharts and only while a claim is within walking reach.
            if(!audience)
            {
                if(crew.IsHost || !whole || OceanWorld.World!=0 || Authority(crew.LocalPeer,AuthorityRadius)!=crew.LocalPeer) return;
                bool near=game.Fauna.NearHart();
                if(!near && !reportingHart) return;
                reportingHart=near;
                using var report=new MemoryStream();
                using var record=new BinaryWriter(report);
                record.Write(PastureTag);
                if(game.Fauna.WriteHerd(record,true,pasture:true)) Send(report.ToArray());
                return;
            }
            reportingHart=false;
            if(OceanWorld.HasKeepers(OceanWorld.World) && game.Fauna.Hearths is { Active:>0 } field)
            {
                using var sample=new MemoryStream(64);
                using var alarms=new BinaryWriter(sample);
                if(field.WriteAlarms(alarms,whole,game.EcologyTime)) Send(sample.ToArray());
            }
            using var stream=new MemoryStream(2560);
            using var writer=new BinaryWriter(stream);
            if(whole && crew.IsHost && crew.LocalPeer==0 && (OceanWorld.World==0 || OceanWorld.World==OceanWorld.Ochre))
            {
                var beds=game.Fauna.feeding;
                if(beds.Count>0 || reportingFeeding)
                {
                    writer.Write(FeedingTag);
                    writer.Write((byte)OceanWorld.World);
                    writer.Write(OceanWorld.Seed(OceanWorld.World));
                    writer.Write((byte)beds.Count);
                    foreach(var bed in beds)
                    {
                        writer.Write(bed.key);
                        writer.Write(bed.x);
                        writer.Write(bed.z);
                    }
                    Send(stream.ToArray());
                    stream.SetLength(0);
                    reportingFeeding=beds.Count>0;
                }
            }
            if(whole && crew.IsHost && crew.LocalPeer==0 && OceanWorld.World==LifeLake.Home &&
                game.Fauna.IceWildlife is LifeFrost ice && (ice.PlacedCount>0 || reportingIce))
            {
                writer.Write(RimeTag);
                writer.Write(OceanWorld.Seed(LifeLake.Home));
                ice.WriteSites(writer);
                Send(stream.ToArray());
                stream.SetLength(0);
                reportingIce=ice.PlacedCount>0;
            }
            if(whole && crew.IsHost && crew.LocalPeer==0 && OceanWorld.World==2 &&
                game.Fauna.Hearths is {} hearths && (reportingHomes || hearths.PlacedCount>0))
            {
                writer.Write(HearthTag);
                writer.Write(OceanWorld.Seed(2));
                writer.Write((byte)hearths.PlacedCount);
                for(int i=0;i<hearths.Active;i++)
                {
                    if(!hearths.Placement(i,out var aim)) continue;
                    writer.Write(hearths.Site(i).Seed);
                    writer.Write(aim.East);
                    writer.Write(aim.North);
                    writer.Write(aim.Heading);
                    writer.Write(aim.Species==FaunaKinds.Thatchcurl);
                }
                Send(stream.ToArray());
                stream.SetLength(0);
                reportingHomes=hearths.PlacedCount>0;
            }
            if(whole && crew.IsHost && crew.LocalPeer==0 && (OceanWorld.World==0 || OceanWorld.World==OceanWorld.Ochre))
            {
                if(OceanWorld.World==0 && game.Fauna.WriteShore(writer,ref reportingShore))
                {
                    Send(stream.ToArray());
                    stream.SetLength(0);
                }
                var towns=game.Fauna.Colonies;
                bool cellar=OceanWorld.World==OceanWorld.Ochre;
                int n=cellar?LifeTown.Placed.Count:0;
                if(!cellar) for(int i=0;i<towns.Count;i++) if(towns[i].placed) n++;
                if(n>0 || reportingTowns)
                {
                    writer.Write(cellar?CellarTag:TownTag);
                    writer.Write(OceanWorld.Seed(OceanWorld.World));
                    writer.Write((byte)n);
                    void Site(uint key,double east,double north,float heading)
                    {
                        writer.Write(key);
                        writer.Write(east);
                        writer.Write(north);
                        writer.Write(heading);
                    }
                    if(cellar)
                    {
                        foreach(var t in LifeTown.Placed) Site(t.Seed,t.East,t.North,t.Heading);
                    }
                    else for(int i=0;i<towns.Count;i++)
                    {
                        var t=towns[i];
                        if(t.placed) Site(t.key,t.east,t.north,t.heading);
                    }
                    Send(stream.ToArray());
                    stream.SetLength(0);
                    reportingTowns=n>0;
                }
            }
            if(whole && crew.IsHost && crew.LocalPeer==0 && OceanWorld.World==0)
            {
                if(game.Fauna.PlacedRayCount>0 || reportingRays)
                {
                    writer.Write(RayTag);
                    writer.Write(OceanWorld.Seed(0));
                    game.Fauna.WritePlacedRays(writer);
                    Send(stream.ToArray());
                    stream.SetLength(0);
                    reportingRays=game.Fauna.PlacedRayCount>0;
                }
                // One invitation per loaded shrub patch in the 3 by 3 ring.
                Span<FaunaField.BillCall> calls=stackalloc FaunaField.BillCall[9];
                int countBills=game.Fauna.BillCalls(calls);
                if(countBills>0 || reportingBills)
                {
                    writer.Write(BillTag);
                    writer.Write(OceanWorld.Seed(0));
                    writer.Write((byte)countBills);
                    foreach(var call in calls[..countBills])
                    {
                        writer.Write(call.key);
                        writer.Write(call.root.Item1);
                        writer.Write(call.root.Item2);
                        writer.Write(call.root.Item3);
                        writer.Write(call.start);
                    }
                    Send(stream.ToArray());
                    stream.SetLength(0);
                    reportingBills=countBills>0;
                }
                var nests=game.Fauna.wickNests;
                if(nests.Count>0 || reportingWicks)
                {
                    writer.Write(WickTag);
                    writer.Write(OceanWorld.Seed(0));
                    writer.Write((byte)nests.Count);
                    foreach(var nest in nests)
                    {
                        writer.Write(nest.key);
                        writer.Write(nest.x);
                        writer.Write(nest.z);
                        writer.Write(nest.a);
                        writer.Write(nest.b);
                        writer.Write((byte)nest.slot);
                    }
                    Send(stream.ToArray());
                    stream.SetLength(0);
                    reportingWicks=nests.Count>0;
                }
                Span<uint> keys=stackalloc uint[KiteField.Colonies];
                Span<LifeSite> sites=stackalloc LifeSite[KiteField.Colonies];
                int n=game.Fauna.Kites.PlacedRoosts(keys,sites);
                if(n>0 || reportingRoosts)
                {
                    writer.Write(RoostTag);
                    writer.Write(OceanWorld.Seed(0));
                    writer.Write((byte)n);
                    for(int i=0;i<n;i++)
                    {
                        writer.Write(keys[i]);
                        writer.Write(sites[i].East);
                        writer.Write(sites[i].North);
                        writer.Write(sites[i].Heading);
                        writer.Write(sites[i].Height);
                    }
                    Send(stream.ToArray());
                    stream.SetLength(0);
                    reportingRoosts=n>0;
                }
            }
            if(OceanWorld.World==0 && game.Fauna.WriteBanks(writer,whole,LifeClock.Now))
            {
                Send(stream.ToArray());
                stream.SetLength(0);
            }
            if(game.Fauna.WriteHerd(writer,whole)) Send(stream.ToArray());
        }

        internal bool Follow(FaunaField field,float dt)
        {
            Following=owner>=0 && world==OceanWorld.World && Time.unscaledTime-received<Fresh &&
                owner==Authority(crew.LocalPeer,AuthorityRadius);
            if(!Following) { owner=-1; return false; }
            field.FollowHerd(current,count,dt,fresh);
            fresh=false;
            return true;
        }

        internal override void Left(int peer)
        {
            harts.RemoveAll(report=>report.peer==peer);
            if(owner==peer) { owner=-1; Following=false; }
        }
    }

    public sealed partial class FaunaField
    {
        // The guest surveys its own plants. A fern cell or a downstream
        // reed slot plus the emergence time is enough to replay the animal.
        internal bool WriteShore(BinaryWriter writer,ref bool reporting)
        {
            if(shoreCount==0 && !reporting) return false;
            reporting=shoreCount>0;
            writer.Write(CrewWildlife.ShoreTag);
            writer.Write(seed);
            writer.Write((byte)shoreCount);
            for(int i=0;i<shoreCount;i++)
            {
                ref var s=ref shore[i];
                writer.Write(s.key);
                writer.Write(s.fern);
                if(s.fern!=0)
                {
                    writer.Write(s.cell.x);
                    writer.Write(s.cell.y);
                }
                else
                {
                    writer.Write(s.slot);
                    writer.Write(s.stem);
                    writer.Write(s.turn);
                    writer.Write(s.emerge);
                }
            }
            return true;
        }

        internal static Verdict ReadShore(BinaryReader reader,FaunaField field)
        {
            uint planet=reader.ReadUInt32();
            int count=reader.ReadByte();
            if(count>ShoreLimit) return Verdict.Malformed;
            Span<ShoreSite> sites=stackalloc ShoreSite[count];
            sites.Clear();
            for(int i=0;i<count;i++)
            {
                ref var s=ref sites[i];
                s.key=reader.ReadUInt32();
                if((s.key&127)!=ShoreSlot) return Verdict.Malformed;
                s.fern=reader.ReadUInt32();
                if(s.fern!=0)
                {
                    s.cell=new Vector2Int(reader.ReadInt32(),reader.ReadInt32());
                    if(!Heliopause.Place.Valid(0,(double)s.cell.x*FloraField.GrassSide,
                        (double)s.cell.y*FloraField.GrassSide,400)) return Verdict.Malformed;
                }
                else
                {
                    s.slot=reader.ReadByte();
                    s.stem=reader.ReadByte();
                    s.turn=reader.ReadSingle();
                    s.emerge=reader.ReadDouble();
                    if(s.slot<2 || s.slot>=FloraField.ReedSlots || s.stem>=CasesPerRoot ||
                        !float.IsFinite(s.turn) || !double.IsFinite(s.emerge)) return Verdict.Malformed;
                }
                for(int j=0;j<i;j++)
                    if(s.key==sites[j].key || (s.fern==0?s.slot==sites[j].slot:
                        sites[j].fern!=0 && sites[j].cell==s.cell)) return Verdict.Malformed;
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
            if(field==null || field.world!=0 || field.seed!=planet) return Verdict.Ignored;
            if(field.shoreCount!=count) field.surveyAt=0;
            for(int i=0;i<count;i++)
                if(field.shore[i].key!=sites[i].key) field.surveyAt=0;
            sites.CopyTo(field.shore);
            field.shoreCount=count;
            field.shoreReport=Time.unscaledTime+2;
            return Verdict.Applied;
        }

        double lastBankReport=-1;
        const byte NoSeat=2;

        // Nest seats are stable across surveys. The caller's original sighting
        // drives both paths, even if a guest missed the call or the bite.
        internal bool WriteBanks(BinaryWriter w,bool whole,double now)
        {
            if(world!=0 || seed!=OceanWorld.Seed(0)) return false;
            bool wrote=false;
            for(int i=0;i<banks;i++)
            {
                ref readonly var nest=ref nests[i];
                bool alarmed=warnings.TryGetValue(nest.key,out var alarm) && alarm.Covers(nest.Departure(now)) && alarm.seen<=now;
                if(!whole && !alarmed) continue;
                if(!wrote)
                {
                    w.Write(CrewWildlife.BankTag);
                    w.Write(seed);
                    w.Write(now);
                    wrote=true;
                }
                w.Write(nest.key);
                w.Write(taken.TryGetValue(nest.key,out byte caught)?caught:NoSeat);
                if(!alarmed) { w.Write(NoSeat); continue; }
                w.Write((byte)(alarm.caller==LifeHash.Of(nest.key,0)?0:1));
                w.Write(alarm.seen);
                w.Write(alarm.danger.x);
                w.Write(alarm.danger.y);
                w.Write(alarm.called);
            }
            return wrote;
        }

        internal static Verdict ReadBanks(BinaryReader r,FaunaField field,double now,CrewSleep sleep=null,int source=-1)
        {
            uint origin=r.ReadUInt32();
            double sent=r.ReadDouble();
            if(!(sent is >=0 and <=1e10)) return Verdict.Malformed;
            Span<uint> keys=stackalloc uint[BankCapacity];
            Span<byte> caught=stackalloc byte[BankCapacity];
            Span<ThimbleNest.Alarm> alarms=stackalloc ThimbleNest.Alarm[BankCapacity];
            alarms.Clear();
            int count=0;
            while(r.BaseStream.Position<r.BaseStream.Length)
            {
                if(count==keys.Length) return Verdict.Malformed;
                int i=count++;
                uint key=keys[i]=r.ReadUInt32();
                caught[i]=r.ReadByte();
                byte caller=r.ReadByte();
                if(keys[..i].IndexOf(key)>=0 || caught[i]>NoSeat || caller>NoSeat) return Verdict.Malformed;
                if(caller==NoSeat) continue;
                ref var alarm=ref alarms[i];
                alarm.caller=LifeHash.Of(key,caller);
                alarm.seen=r.ReadDouble();
                alarm.danger=new(r.ReadSingle(),r.ReadSingle());
                byte called=r.ReadByte();
                if(called>1 || !(alarm.seen>=0 && alarm.seen<=sent) ||
                    !(alarm.danger.sqrMagnitude<=ThimbleNest.Reach*ThimbleNest.Reach)) return Verdict.Malformed;
                alarm.called=called==1;
            }
            if(count==0) return Verdict.Malformed;
            if(Math.Abs(now-sent)>=CrewWildlife.Fresh) return Verdict.Ignored;
            if(sleep!=null && origin==OceanWorld.Seed(0))
                for(int i=0;i<count;i++)
                    if(caught[i]!=NoSeat || alarms[i].caller!=0) sleep.Alarm(source,keys[i]);
            if(field==null || field.world!=0 || field.seed!=origin || sent<=field.lastBankReport) return Verdict.Ignored;
            field.lastBankReport=sent;
            for(int k=0;k<field.banks;k++)
            {
                uint key=field.nests[k].key;
                int i=keys[..count].IndexOf(key);
                if(i<0) continue;
                if(caught[i]==NoSeat) field.taken.Remove(key);
                else field.taken[key]=caught[i];
                if(alarms[i].caller==0) field.warnings.Remove(key);
                else
                {
                    // The host vouches for the trip it sent this in, however old the sighting.
                    alarms[i].held=field.nests[k].Departure(sent);
                    field.warnings[key]=alarms[i];
                }
            }
            return Verdict.Applied;
        }

        struct Observer
        {
            public Vector3 hull,feet,velocity;
            public float avoid;
            public bool walking,crouched;
            public int peer;
        }

        Observer[] observers=new Observer[8];
        int visitors;

        void ObserveCrew()
        {
            visitors=0;
            var crew=game.Crew;
            if(crew==null || !crew.Active) return;
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || pilot.Frame.Lost) continue;
                var captain=crew.Pilot(pilot.Aboard);
                if(captain==null) continue;
                ref var frame=ref captain.Frame;
                if(frame.World!=world || frame.Orbit || frame.InTransfer || frame.Lost) continue;
                var hull=Relative(frame.Latitude*OceanWorld.Radius,frame.Longitude*OceanWorld.Radius,(float)frame.Altitude);
                // Beyond the reach of any animal here.
                if(hull.sqrMagnitude>1500*1500 && !pilot.Frame.Outside) continue;
                if(visitors==observers.Length) Array.Resize(ref observers,2*visitors);
                bool powered=frame.Output>.01f || frame.Velocity.sqrMagnitude>1;
                observers[visitors++]=new Observer {
                    peer=pilot.Peer,hull=hull,walking=pilot.Frame.Outside,feet=hull+frame.Rotation*pilot.Frame.Feet,
                    crouched=pilot.Frame.Crouched,
                    velocity=frame.Velocity,avoid=powered?12+42*frame.Output+Min(22,frame.Velocity.magnitude):0
                };
            }
        }

        readonly byte[] places=new byte[Capacity];
        readonly uint[] herds=new uint[Capacity];

        // Is this herd in a hurry? Then its guests want to hear more often.
        bool Stirred(uint group)
        {
            for(int i=0;i<Count;i++)
            {
                ref readonly var p=ref animals[i].pose;
                if(p.Herd==group && (p.Running || p.Alarm>.4f || p.Speed>2.5f || p.Leap>0 || p.Act is FaunaAct.Ring or FaunaAct.Clash or FaunaAct.Rear)) return true;
            }
            return false;
        }

        bool NearHart(in FaunaContact p) => p.Species==FaunaKinds.Reedhart && p.Trust>=HartTrust &&
            DistanceSq(p.East-eyeX,p.North-eyeZ)<12*12;

        internal bool NearHart()
        {
            if(world!=0 || !flora || flora.pairs.hart.claim.Held || flora.sedgeBeds.Count==0) return false;
            for(int i=0;i<Count;i++) if(NearHart(animals[i].pose)) return true;
            return false;
        }

        internal bool WriteHerd(BinaryWriter w,bool whole,bool pasture=false)
        {
            if(world!=OceanWorld.World || seed!=OceanWorld.Seed(world)) return false;
            double now=LifeClock.Now;
            int count=0,first=-1;
            var frame=new CrewWildlife.Frame{Herds=herds};
            Array.Fill(places,(byte)254);
            for(int i=0;i<Count;i++)
            {
                ref var p=ref animals[i].pose;
                if(pasture && !NearHart(p)) continue;
                // On a handoff the receiving clock may still be in a vacant
                // generation slot. Never send an ID from the wrong generation.
                var check=p;
                if(!FaunaPopulation.Profile(ref check,now) || check.Id!=p.Id) continue;
                bool named=Array.IndexOf(herds,p.Herd,0,frame.Count)>=0;
                if(!named && !whole && !Stirred(p.Herd)) continue;
                if(!named) herds[frame.Count++]=p.Herd;
                if(first<0) first=i;
                places[i]=(byte)count++;
            }
            if(!whole && count==0) return false;
            if(first>=0) (frame.East,frame.North,frame.Ground)=(animals[first].pose.East,animals[first].pose.North,animals[first].ground);
            byte Place(uint id)
            {
                int k=Live(id);
                return k<0?(byte)255:places[k];
            }
            CrewWildlife.Head(w,world,seed,now,whole,in frame,count);
            for(int i=0;i<Count;i++)
            {
                if(places[i]==254) continue;
                ref var a=ref animals[i];
                ref var p=ref a.pose;
                new CrewWildlife.Sample {
                    pose=p,dung=a.dung,exposure=a.exposure,ground=a.ground,slope=a.slope,course=p.Predator?a.hunt.escape:a.member.Course,
                    guardian=Place(a.member.Guardian),quarry=Place(p.Quarry),partner=Place(p.Partner),
                    restPhase=a.member.restPhase,lane=a.member.lane,
                    escape=p.Predator?a.hunt.fear:a.member.escape,recovery=a.member.recovery,
                    returnDelay=a.member.returnDelay,hungry=a.member.hungry,age=a.hunt.age,cooldown=a.hunt.cooldown
                }.Write(w,world,in frame);
            }
            return true;
        }

        static float BlendAngle(float from,float to,float t) =>
            from+Mathf.DeltaAngle(from*Rad2Deg,to*Rad2Deg)*Deg2Rad*t;

        internal void FollowHerd(CrewWildlife.Sample[] flock,int count,float dt,bool fresh)
        {
            if(fresh)
            {
                for(int i=Count-1;i>=0;i--)
                {
                    ref var a=ref animals[i];
                    int j=0;
                    while(j<count && flock[j].pose.Id!=a.pose.Id) j++;
                    if(j==count || Fallen(in a.pose))
                    {
                        Detector.Forget(a.pose.Id);
                        Remove(i);
                    }
                    else { a.forage.Reject(); a.trail.Clear(); }
                }
            }
            for(int i=0;i<count;i++)
            {
                ref var sample=ref flock[i];
                if(!fresh && sample.left<=0) continue;
                float t=sample.left>dt?dt/sample.left:1;
                sample.left=Mathf.Max(0,sample.left-dt);
                var p=sample.pose;
                if(Fallen(in p) || Claimed(p.Id)) continue;
                int index=Live(p.Id);
                if(index<0)
                {
                    if(Count==Capacity) continue;
                    index=Count;
                    Introduce(p,p.East,p.North,sample.ground,sample.slope,Atan2(p.Direction.x,p.Direction.y));
                }
                ref var a=ref animals[index];
                ref var old=ref a.pose;
                float blend=DistanceSq(old.East-p.East,old.North-p.North)>16?1:t;
                p.East+=(old.East-p.East)*(1-blend);
                p.North+=(old.North-p.North)*(1-blend);
                p.Speed=Lerp(old.Speed,p.Speed,blend);
                // A calf can cover more than half a stride between packets.
                // Always advance the stride, even as heading turns backwards.
                if(blend<1) p.Phase=Repeat(old.Phase+Repeat(p.Phase-old.Phase,Tau)*blend,Tau);
                p.Rest=Lerp(old.Rest,p.Rest,blend);
                p.Graze=Lerp(old.Graze,p.Graze,blend);
                p.Pounce=Lerp(old.Pounce,p.Pounce,blend);
                p.Leap=Lerp(old.Leap,p.Leap,blend);
                p.Air=Vector4.Lerp(old.Air,p.Air,blend);
                p.Focus=Vector2.Lerp(old.Focus,p.Focus,blend);
                // The act runs on between two reports, and starts afresh with a new one.
                p.ActAge=fresh?p.ActAge:old.ActAge+dt;
                if(p.Species!=FaunaKinds.Reedhart) p.Trust=LifeLedger.Trust(p.Herd);
                p.Scuffs=a.feet.offsets;
                p.FamilySize=old.FamilySize;
                a.heading=BlendAngle(a.heading,Atan2(p.Direction.x,p.Direction.y),blend);
                a.turn=p.TurnRate;
                p.Direction=Bearing(a.heading);
                a.ground=Lerp(a.ground,sample.ground,blend);
                a.slope=Vector3.Lerp(a.slope,sample.slope,blend).normalized;
                a.pose=p;
                a.dung=sample.dung;
                a.exposure=sample.exposure;

                // Preserve course, appetite, family bonds and velocity on
                // takeover. The new owner replans terrain paths locally.
                ref var mind=ref a.member;
                mind.Course=sample.course;
                mind.Guardian=p.Guardian;
                mind.Sentinel=p.Sentinel;
                mind.Appetite=p.Hunger;
                mind.Running=p.Running;
                mind.Feeding=p.Feeding;
                mind.Regrouping=p.Regrouping;
                mind.Watching=p.Watching;
                mind.Rest=p.Rest;
                mind.restPhase=sample.restPhase;
                mind.hungry=sample.hungry;
                mind.escape=sample.escape;
                mind.recovery=sample.recovery;
                mind.returnDelay=sample.returnDelay;
                mind.lane=sample.lane;
                mind.velocity=(Across(p.Direction)*p.Travel.x+p.Direction*p.Travel.y)*p.Speed;
                // A new owner takes up what can be done alone. A meeting is let go.
                if(fresh)
                {
                    bool alone=FaunaRules.Known(p.Act) && !FaunaRules.Rule(p.Act).Paired && p.Act!=FaunaAct.Ring;
                    (a.mind.act,a.mind.age,a.mind.partner,a.mind.stage,a.mind.placed)=(alone?p.Act:FaunaAct.Free,p.ActAge,0,0,false);
                }
                if(p.Predator)
                {
                    a.hunt.cooldown=sample.cooldown;
                    a.hunt.age=sample.age;
                    a.hunt.fear=sample.escape;
                    a.hunt.escape=sample.course;
                    // She holds a body that is no longer in any herd.
                    if(p.Quarry==0 && p.Hunt is HuntPhase.Feeding or HuntPhase.Dragging)
                        for(int k=0;k<CarcassCount;k++) if(remains[k].hunter==p.Id) a.pose.Quarry=remains[k].pose.Id;
                    int quarry=Live(p.Quarry);
                    if(quarry>=0)
                    {
                        a.hunt.x=animals[quarry].pose.East;
                        a.hunt.z=animals[quarry].pose.North;
                    }
                }
            }
        }
    }
}
