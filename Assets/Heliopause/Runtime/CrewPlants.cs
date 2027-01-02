using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Unity.Mathematics;
using static Heliopause.OceanWorld;
using static Heliopause.FloraField;

namespace Heliopause
{
    // A root's lattice address survives compaction, origin shifts and cell
    // reloads. The host orders impacts so two strikes produce only one log.
    internal sealed class CrewPlants : CrewReplica
    {
        internal struct Change
        {
            // Kind one is already a Wickwood fracture on the wire.
            internal const int Cushion=4, Sedge=5, Nuts=6, Bloom=7, Reed=8;
            internal double dawn;
            internal byte spent;
            internal bool pollinated;
            internal (uint,int,int,int) Crown => (seed,x,z,site);
            // Reed donors use (patch x, patch z, cell + ReedSlots), reserving
            // the first six sites for the mouth. bedX/Z are local decimetres.
            internal bool Margin => site>=ReedSlots;
            internal double ReedOriginX => Margin?x*(double)BedSide:ReedEast;
            internal double ReedOriginZ => Margin?z*(double)BedSide:ReedNorth;
            internal int cutYear,runnerYear;
            // x,z,site identify the donor forever. The bed stays reserved
            // in cold sleep as a recovery point if a guest leaves.
            internal const int Parked=-3;
            internal bool OffGround => carrier>=0 || carrier==Parked;
            internal bool Sealed => OffGround && !loose;
            // IDs run to MaxSedges. Shipped records have both high bits clear.
            const int Loose=1<<30, Injured=1<<29;
            internal bool loose,injured;
            internal int caseId,revision,keeper;
            internal double reserveWh;
            internal float suppliedW;
            internal KeeperCase.Spot spot;

            internal void RecoverPlant()
            {
                if(loose)
                {
                    carrier=-1;
                    loose=false;
                    revision++;
                    return;
                }
                carrier=Parked;
                keeper=-1;
                suppliedW=0;
                spot=new KeeperCase.Spot {deck=KeeperCase.Spot.Bed};
                revision++;
            }
            internal int bedX,bedZ,bedSite,carrier,line;
            internal bool suitable,composted,bloom;
            internal byte cuts;
            // Bit nine is above all 484 grass sites and fits in the ten bed bits.
            // A shrub keeps its paused ecology clock in the otherwise unused bite time.
            // A placed plant has no wild donor. In that address x holds its
            // stable key and z its heading in degrees. The bed is always real.
            internal const int ShrubTag=512, PlacedTag=1024;
            const int Removal=1<<15; // live host message only
            internal bool removed;
            internal bool Placed => kind==Sedge && site>=PlacedTag;
            internal uint Lineage => Placed?(uint)x:SedgePoint(Donor,out _,out _);
            internal bool Shrub => kind==Sedge && (site&ShrubTag)!=0;
            internal double ShrubClock(double now) => bitten+(Rooted(now)?now-time-RootSeconds:0);
            internal string Name => Shrub?"Keepnut":bloom?"Knotbloom":"Ribbon Sedge";
            internal Inventory.Tool Harvest => bloom?Inventory.Tool.Hay:Inventory.Tool.Cuttings;
            internal int CutsThisSeason(double now) =>
                Math.Floor(6*LifeClock.Year(0,now))==Math.Floor(6*LifeClock.Year(0,bitten))?cuts:0;
            // The 22 by 22 bed lattice fits below bit 10. Shipped beds
            // have zero deficit in the upper six bits of the bed site.
            const int BedBits=10;
            internal int deficit;
            internal float size;
            // Six spare bits in the soil byte store extra growth.
            // Round up so spreading never shortens shoots. Old records have zero extra growth.
            internal byte shoots;
            internal double bitten;
            internal (int,int,int) Donor => (x,z,site);
            internal (int,int,int) Bed => (bedX,bedZ,bedSite);
            internal bool Rooted(double now) => carrier==-2 && suitable && now>=time+RootSeconds;
            internal float Wilt(double now) => carrier==-2 && !suitable ? Mathf.SmoothStep(0,1,(float)(now-time)/RootSeconds) : 0;
            // The saved clipping level measures dry stock. Only the standing
            // plant draws fresh shoots before there is weight to take again.
            internal float Blades(double now,bool visible=false)
            {
                if(clipped>=1 || !Rooted(now)) return clipped;
                // Only daylight since the last bite or establishment counts.
                // Half a Vesper day of sun fills even a bare crown.
                double elapsed=now-Math.Max(bitten,time+RootSeconds);
                float start=visible && composted?Mathf.Lerp(clipped,1,shoots/63f):clipped;
                if(elapsed<=0) return start;
                if(elapsed>=SolarSystem.DayOf(0)) return 1;
                SedgePoint(Bed,out double e,out double n);
                double radius=RadiusOf(0);
                var day=WorldClimate.DayAt(0,e/radius,n/radius,0,now);
                double sinceSunset=day.Length-day.Sunset;
                double light=day.Sunlit
                    ? Math.Min(elapsed,day.Length-day.Sunrise)+Math.Max(0,elapsed-sinceSunset)
                    : Math.Min(day.Length*.5,Math.Max(0,elapsed-sinceSunset));
                // A third of a season of daylight restores a cut flower.
                if(bloom) return Mathf.Lerp(clipped,1,(float)(light*3/LifeClock.SeasonSeconds));
                if(!visible) return SedgeStock(clipped,light);
                // Moved roots feed fewer shoots than a wild stand. A bite stays to
                // be seen for a quarter of an hour of daylight.
                return Regrow(3,start,renewal,light/(composted?12:20));
            }
            internal int planet,x,z,kind,site;
            internal byte mask;
            internal uint seed;
            internal double time;
            internal TreeFall log;
            internal float clipped,renewal;

            internal (int,uint,int,int) Key => (planet,seed,x,z);

            internal static double SpacingFor(int kind,int world=-1) =>
                kind<=1?TreeSide/(double)RowsForTrees(world):kind is Cushion or Nuts?ShrubSide:kind==2?BedSide:GrassSide;

            internal bool Valid()
            {
                if(!(time is >=0 and <=1e10) || (uint)kind>Reed || kind==Cushion && planet!=2) return false;
                if(kind==Reed) return planet==0 && (uint)site<ReedSlots+BedRows*BedRows && carrier>=-2 &&
                    (Margin?Place.Valid(0,ReedOriginX,ReedOriginZ,12000):x==0 && z==0) &&
                    bedX is >=-400 and <=400 && bedZ is >=-400 and <=400 &&
                    revision is >=0 and <int.MaxValue && cutYear>=0 && runnerYear>=0;
                double spacing=Shrub?ShrubSide:SpacingFor(kind,planet);
                if(Placed)
                {
                    if(site!=(Shrub?PlacedTag+ShrubTag:PlacedTag) || x==0 || (uint)z>=360 || caseId<=0) return false;
                }
                else if(removed || !Place.Valid(planet,x*spacing,z*spacing,12000)) return false;
                if(kind==Bloom) return planet==0 && (uint)site<GrassRows*GrassRows &&
                    dawn>time && dawn<=time+2*SolarSystem.Period && spent is >=1 and <=Knotbloom.Patch.Whole;
                if(kind==Nuts) return planet==0 && (uint)site<ShrubRows*ShrubRows && time==Math.Floor(time) && time<=int.MaxValue;
                if(kind==Sedge) return (uint)deficit<=PaleAt && (!bloom || !composted && cuts<=2) && (!composted || suitable && carrier==-2) && planet==0 &&
                    (Shrub ? (Placed || (uint)(site-ShrubTag)<ShrubRows*ShrubRows) && (uint)(bedSite-ShrubTag)<ShrubRows*ShrubRows &&
                        !bloom && !composted && clipped==1 && line>=LinesPerSpecies && line<2*LinesPerSpecies :
                        (Placed || (uint)site<GrassRows*GrassRows) && (uint)bedSite<GrassRows*GrassRows &&
                        line>=3*LinesPerSpecies && line<4*LinesPerSpecies) &&
                    Place.Valid(0,bedX*spacing,bedZ*spacing,12000) && carrier>=Parked &&
                    reserveWh is >=0 and <=KeeperCase.CapacityWh && suppliedW is >=0 and <=KeeperCase.LeadW &&
                    caseId>=0 && revision is >=0 and <int.MaxValue &&
                    (carrier!=Parked || caseId>0 && spot.Valid) &&
                    size is >0 and <=6 &&
                    clipped is >=Stubble and <=1 && renewal is >=0 and <=1.5f && bitten is >=0 and <=1e10;
                if(kind==1) return planet==2 && mask!=0;
                if(planet==2 && kind==3 && clipped<FanBase) return false;
                if(kind!=0) return (uint)site<(kind==Cushion?ShrubRows*ShrubRows:kind==2?BedRows*BedRows:GrassRows*GrassRows) &&
                    clipped is >=Stubble and <=1 && renewal is >=0 and <=1.5f;
                return log!=null && log.axis.sqrMagnitude is >.99f and <1.01f &&
                    Math.Abs(log.axis.y)<.001f && Quaternion.Dot(log.initial,log.initial) is >.99f and <1.01f &&
                    log.limit is >=.32f and <=2.38f && log.displacement.sqrMagnitude<128*128 &&
                    log.slideTime is >0 and <=60 && log.spin is >=.54f and <=3.4f &&
                    log.gravity is >0 and <=200 && log.Scale is >0 and <=6;
            }

            internal bool WithinReach(in CrewFrame vessel,in CrewFrame pilot)
            {
                double east,north;
                if(kind==Nuts) NutPoint(Donor,out east,out north);
                else SedgePoint(Bed,out east,out north);
                return Reaches(vessel,pilot,east,north,kind==Nuts && pilot.Grounded);
            }

            internal static bool Reaches(in CrewFrame vessel,in CrewFrame pilot,double east,double north,bool useSpot=false)
            {
                if(vessel.World!=0 || vessel.Orbit || vessel.InTransfer || pilot.Lost || !pilot.Outside) return false;
                double radius=RadiusOf(0);
                // Grounded frames can arrive with deck-relative Feet zeroed.
                if(useSpot)
                {
                    if(pilot.Spot.World!=0) return false;
                    double e=east-pilot.Spot.East,n=Math.IEEERemainder(north-pilot.Spot.North,2*Math.PI*radius);
                    return e*e+n*n<36;
                }
                var feet=vessel.Rotation*pilot.Feet;
                double dx=east-vessel.Latitude*radius-feet.x;
                double dz=Math.IEEERemainder(north-vessel.Longitude*radius-feet.z,2*Math.PI*radius);
                return dx*dx+dz*dz<36;
            }

            internal bool Near(in CrewFrame vessel,in CrewFrame pilot)
            {
                if(vessel.World!=planet || vessel.Orbit || vessel.InTransfer || pilot.Lost) return false;
                var feet=pilot.Outside ? vessel.Rotation*pilot.Feet : Vector3.zero;
                double spacing=SpacingFor(kind,planet),size=RadiusOf(planet);
                double de=(x+.5)*spacing-vessel.Latitude*size-feet.x;
                double dn=Math.IEEERemainder((z+.5)*spacing-vessel.Longitude*size-feet.z,2*Math.PI*size);
                // Includes the 52 m contact ring, one pose interval and a
                // high speed sweep just before the ship was last sampled.
                return de*de+dn*dn<320*320;
            }

            internal void Write(BinaryWriter writer)
            {
                writer.Write((byte)kind);
                writer.Write((byte)planet);
                writer.Write(seed);
                writer.Write(x);
                writer.Write(z);
                writer.Write(time);
                if(kind==Reed)
                {
                    writer.Write((byte)site);
                    writer.Write(bedX); writer.Write(bedZ);
                    writer.Write(carrier); writer.Write(revision);
                    writer.Write(cutYear); writer.Write(runnerYear);
                    return;
                }
                if(kind==1) { writer.Write(mask); return; }
                if(kind!=0)
                {
                    writer.Write((ushort)(site | (removed?Removal:0)));
                    if(kind==Bloom)
                    {
                        writer.Write(dawn);
                        writer.Write((byte)(spent | (pollinated?128:0)));
                        return;
                    }
                    if(kind==Nuts) return;
                    writer.Write(clipped);
                    writer.Write(renewal);
                    if(kind==Sedge)
                    {
                        writer.Write(bedX); writer.Write(bedZ); writer.Write((ushort)(bedSite | (deficit<<BedBits)));
                        writer.Write(carrier);
                        // Older sedge lines have the high bit clear.
                        writer.Write((byte)(line | (bloom?128:0))); writer.Write(size);
                        // The original suitability byte was always zero or one.
                        writer.Write(bitten);
                        writer.Write((byte)(bloom?(cuts<<2) | (suitable?1:0):composted?3 | (shoots<<2):suitable?1:0));
                        writer.Write(caseId | (loose?Loose:0) | (injured?Injured:0));
                        writer.Write(revision);
                        spot.Write(writer);
                        writer.Write(reserveWh);
                        writer.Write(keeper);
                        writer.Write(suppliedW);
                    }
                    return;
                }
                writer.Write(log.axis.x); writer.Write(log.axis.y); writer.Write(log.axis.z);
                writer.Write(log.initial.x); writer.Write(log.initial.y);
                writer.Write(log.initial.z); writer.Write(log.initial.w);
                writer.Write(log.limit);
                writer.Write(log.displacement.x); writer.Write(log.displacement.y); writer.Write(log.displacement.z);
                writer.Write(log.slideTime); writer.Write(log.spin); writer.Write(log.gravity); writer.Write(log.Scale);
            }

            internal static Change Read(BinaryReader r,int format=FloraField.PlantFormat)
            {
                var c=new Change {kind=r.ReadByte(),planet=r.ReadByte(),seed=r.ReadUInt32(),
                    x=r.ReadInt32(),z=r.ReadInt32(),time=r.ReadDouble()};
                if(c.kind==0)
                    c.log=new TreeFall(new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),
                        new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),r.ReadSingle(),
                        new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),
                        r.ReadSingle(),r.ReadSingle(),r.ReadSingle()){Scale=r.ReadSingle()};
                else if(c.kind==Reed)
                {
                    c.site=r.ReadByte();
                    if(format>=9) { c.bedX=r.ReadInt32(); c.bedZ=r.ReadInt32(); }
                    else { c.bedX=c.x; c.bedZ=c.z; c.x=c.z=0; }
                    c.carrier=r.ReadInt32(); c.revision=r.ReadInt32();
                    c.cutYear=r.ReadInt32(); c.runnerYear=r.ReadInt32();
                }
                else if(c.kind==1) c.mask=r.ReadByte();
                else
                {
                    c.site=r.ReadUInt16();
                    if(c.kind==Bloom)
                    {
                        c.dawn=r.ReadDouble();
                        byte flags=r.ReadByte();
                        c.spent=(byte)(flags&127);
                        c.pollinated=flags>=128;
                        return c;
                    }
                    if(c.kind==Nuts) return c;
                    c.clipped=r.ReadSingle();
                    c.renewal=r.ReadSingle();
                    if(c.kind==Sedge)
                    {
                        c.removed=(c.site&Removal)!=0;
                        c.site&=~Removal;
                        c.bedX=r.ReadInt32(); c.bedZ=r.ReadInt32();
                        int packed=r.ReadUInt16();
                        c.bedSite=packed&((1<<BedBits)-1);
                        c.deficit=packed>>BedBits;
                        c.carrier=r.ReadInt32();
                        int tag=r.ReadByte();
                        c.bloom=(tag&128)!=0;
                        c.line=tag&127;
                        c.size=r.ReadSingle();
                        c.bitten=r.ReadDouble();
                        byte soil=r.ReadByte();
                        if(c.bloom)
                        {
                            c.suitable=(soil&1)!=0;
                            c.cuts=(byte)(soil>>2);
                            c.composted=(soil&2)!=0;
                        }
                        else
                        {
                            c.suitable=soil==1 || (soil&3)==3;
                            c.shoots=(byte)(soil>>2);
                            c.composted=soil>1;
                        }
                        if(format>=4)
                        {
                            int id=r.ReadInt32();
                            c.loose=(id&Loose)!=0;
                            c.injured=(id&Injured)!=0;
                            c.caseId=id&~(Loose|Injured);
                            c.revision=r.ReadInt32();
                            c.spot=KeeperCase.Spot.Read(r);
                        }
                        if(format>=7)
                        {
                            c.reserveWh=r.ReadDouble();
                            c.keeper=r.ReadInt32();
                            c.suppliedW=r.ReadSingle();
                        }
                        else if(c.Sealed) c.reserveWh=KeeperCase.CapacityWh;
                    }
                }
                return c;
            }
        }

        const int Batch=48;
        readonly Queue<Change> predicted=new();
        readonly FloraHistory history;
        readonly List<Change> outgoing=new();
        readonly Change[] incoming=new Change[Batch];
        readonly FloraField field;
        readonly ReedSurvey survey=new();
        readonly List<Change> powered=new();
        readonly HashSet<int> absent=new();
        readonly HashSet<(int,int,int)> meters=new();
        bool? attending;
        float meterTime;
        internal bool Keeping(int peer) => !absent.Contains(peer);
        internal void MeterChanged(in Change plug) => meters.Add(plug.Donor);

        // One meter per placement. A guest projects remaining room between host
        // snapshots so a full case cannot repeatedly buy the same last watt-hour.
        sealed class DeckMeter
        {
            internal int Revision;
            internal double GivenWh,ProjectedWh,Hours;
            internal double Window,Unpaid,Silence;
            internal bool Dirty;
        }
        readonly Dictionary<int,DeckMeter> leads=new();
        const byte Receipt=255;
        internal void Unplug(int id) => leads.Remove(id);

        DeckMeter Lead(in Change plug)
        {
            if(!leads.TryGetValue(plug.caseId,out var lead) || lead.Revision!=plug.revision)
                leads[plug.caseId]=lead=new DeckMeter {Revision=plug.revision,ProjectedWh=plug.reserveWh};
            return lead;
        }

        internal Change Load(Change plug)
        {
            var lead=Lead(plug);
            // Enough disagreement to outlive all in-flight receipts means
            // the host discarded credit. Follow its room again.
            if(Math.Abs(lead.ProjectedWh-plug.reserveWh)>KeeperCase.LeadW*WindowHours)
                lead.ProjectedWh=plug.reserveWh;
            plug.reserveWh=lead.ProjectedWh;
            return plug;
        }

        internal void Paid(in Change plug,double wh,double hours)
        {
            var lead=leads[plug.caseId];
            lead.ProjectedWh=plug.reserveWh;
            lead.GivenWh+=wh;
            lead.Hours+=hours;
            lead.Dirty=true;
        }

        void Report()
        {
            foreach(var pair in leads)
            {
                var lead=pair.Value;
                if(!lead.Dirty) continue;
                using var bytes=new MemoryStream();
                using var w=new BinaryWriter(bytes);
                w.Write((byte)0); w.Write(Receipt);
                w.Write(pair.Key); w.Write(lead.Revision);
                w.Write(lead.GivenWh); w.Write(lead.Hours);
                Send(bytes.ToArray(),0);
                lead.Dirty=false;
            }
        }

        bool Attending(int peer) => Keeping(peer) && Pilot(peer) is { Heard:true, Away:false } pilot && !pilot.Frame.Lost;

        bool OnDeck(in Change plug) => field ? field.OnDeck(plug) :
            Attending(plug.keeper) && Pilot(plug.keeper) is {} pilot && !pilot.Frame.Outside && pilot.Aboard==plug.spot.deck;

        void UpdateMeter(in Change old,in Change plug)
        {
            if(field) field.UpdateMeter(old,plug);
            else
            {
                history.sedges[plug.Donor]=plug;
                MeterChanged(plug);
            }
        }

        bool ParkedCase(int id,out Change plug)
        {
            if(field) return field.ParkedCase(id,out plug);
            return history.sedges.InCase(id,out plug) && plug.carrier==Change.Parked;
        }

        void ServerCases(double seconds)
        {
            powered.Clear();
            history.sedges.CollectMetered(powered);
            foreach(var plug in powered)
            {
                if(plug.carrier==Change.Parked) Drain(plug,seconds);
                else if(plug.reserveWh>0 && Attending(plug.carrier))
                {
                    var next=plug;
                    next.reserveWh=Math.Max(0,plug.reserveWh-KeeperCase.HoldW*seconds/3600);
                    UpdateMeter(plug,next);
                }
            }
        }

        // The host spends reserve immediately. Keep only two seconds of
        // attended time open for receipts, including hold at an empty shell.
        const double WindowHours=2d/3600;
        internal void Drain(Change plug,double seconds)
        {
            var lead=Lead(plug);
            var old=plug;
            if(OnDeck(plug))
            {
                double hold=KeeperCase.HoldW*seconds/3600;
                lead.Unpaid=Math.Clamp(lead.Unpaid+hold-plug.reserveWh,0,KeeperCase.HoldW*WindowHours);
                plug.reserveWh=Math.Max(0,plug.reserveWh-hold);
                lead.Window=Math.Min(WindowHours,lead.Window+seconds/3600);
                lead.Silence+=seconds;
                if(lead.Silence>=2) plug.suppliedW=0;
            }
            else
            {
                lead.Window=lead.Unpaid=0;
                plug.suppliedW=0;
            }
            if(plug.reserveWh!=old.reserveWh || plug.suppliedW!=old.suppliedW) UpdateMeter(old,plug);
        }

        Verdict Book(int source,BinaryReader r)
        {
            int id=r.ReadInt32(),revision=r.ReadInt32();
            double given=r.ReadDouble(),hours=r.ReadDouble();
            if(!(hours>0 && double.IsFinite(hours) && given>=0 && double.IsFinite(given))) return Verdict.Malformed;
            if(!ParkedCase(id,out var plug) || plug.spot.deck!=source || plug.revision!=revision ||
                !leads.TryGetValue(id,out var lead) || hours<=lead.Hours || given<lead.GivenWh) return Verdict.Ignored;
            double elapsed=hours-lead.Hours;
            double booked=Math.Min(elapsed,lead.Window);
            double wh=Math.Min(given-lead.GivenWh,KeeperCase.LeadW*booked);
            lead.Hours=hours;
            lead.GivenWh=given;
            lead.Window=Math.Max(0,lead.Window-elapsed);
            lead.Silence=0;
            if(!OnDeck(plug)) return Verdict.Ignored;
            var old=plug;
            plug.suppliedW=(float)(wh/elapsed);
            double hold=Math.Min(lead.Unpaid,KeeperCase.HoldW*booked);
            lead.Unpaid-=hold;
            plug.reserveWh=Math.Min(KeeperCase.CapacityWh,plug.reserveWh+Math.Max(0,wh-hold));
            UpdateMeter(old,plug);
            return Verdict.Applied;
        }

        int sample,received;
        Change[] replay;

        internal CrewPlants(CrewSession crew,Expedition game):base(crew,game)
        {
            history=crew.Flora;
            field=crew.LocalFlora;
        }

        // A join receives the complete FIFO. After that a guest keeps each
        // delivered log until the host evicts it, even after flying away.
        // This also covers the colliders at both the ship and the pilot.
        sealed class Woods
        {
            internal readonly HashSet<(int,uint,int,int)> known=new();
            internal bool joined=true,missing;
            internal Place? feet,hull;

            internal static bool Moved(Place? from,Place? to)
            {
                if(from is not Place a || to is not Place b) return from.HasValue!=to.HasValue;
                return a.World!=b.World || Math.Abs(a.East-b.East)>128 || Math.Abs(a.North-b.North)>128;
            }

            internal static bool InRange(in Change cut,Place? point)
            {
                if(point is not Place at || at.World!=cut.planet) return false;
                // Allow for travel between surveys, the displaced trunk and
                // the entire visible canopy before the 52 m collision ring.
                double step=Change.SpacingFor(0,cut.planet);
                double dx=(cut.x+.5)*step-at.East;
                if(Math.Abs(dx)>1024) return false;
                double dz=Math.IEEERemainder((cut.z+.5)*step-at.North,2*Math.PI*RadiusOf(at.World));
                return dx*dx+dz*dz<1024*1024;
            }
        }

        readonly Dictionary<int,Woods> woods=new();
        readonly List<(Change cut,int source)> falls=new();
        readonly List<Change> evictions=new(),delivery=new();
        const byte Evict=255;

        void PublishFalls()
        {
            foreach(var (peer,wood) in woods)
            {
                // Joined just took the final state, including any re-cut
                // of a root evicted during this same publication.
                if(wood.joined) { wood.joined=false; continue; }
                if(Pilot(peer) is not { Away:false } pilot) continue;
                foreach(var old in evictions)
                    if(wood.known.Remove(old.Key)) delivery.Add(old);
                if(delivery.Count!=0)
                {
                    using var stream=new MemoryStream();
                    using var writer=new BinaryWriter(stream);
                    writer.Write(Evict);
                    foreach(var old in delivery)
                    {
                        writer.Write((byte)old.planet);
                        writer.Write(old.seed);
                        writer.Write(old.x);
                        writer.Write(old.z);
                    }
                    Send(stream.ToArray(),peer);
                    delivery.Clear();
                }
                if(falls.Count==0 && wood.known.Count==history.confirmed.Count)
                {
                    wood.missing=false;
                    continue;
                }
                Place? feet=null,hull=null;
                if(pilot.Heard && Vessel(peer) is {} deck && pilot.Frame.Stands(deck.Frame,out var at))
                {
                    feet=at;
                    if(pilot.Frame.Outside) hull=Place.Of(deck.Frame);
                }
                foreach(var (cut,source) in falls)
                {
                    if(source!=peer && !Woods.InRange(cut,feet) && !Woods.InRange(cut,hull)) continue;
                    if(history.confirmed.TryGetValue(cut.Key,out var current) && current.log==cut.log &&
                        wood.known.Add(cut.Key)) delivery.Add(cut);
                }
                // New falls were checked above. Only survey older missing
                // roots when a listener has moved since the last survey.
                if(!wood.missing || Woods.Moved(wood.feet,feet) || Woods.Moved(wood.hull,hull))
                {
                    wood.feet=feet;
                    wood.hull=hull;
                    if(wood.missing && wood.known.Count<history.confirmed.Count)
                        foreach(var cut in history.Timber)
                            if((Woods.InRange(cut,feet) || Woods.InRange(cut,hull)) && wood.known.Add(cut.Key))
                                delivery.Add(cut);
                }
                wood.missing=wood.known.Count<history.confirmed.Count;
                SendChanges(delivery,peer);
                delivery.Clear();
            }
            evictions.Clear();
            falls.Clear();
        }

        // A partial FIFO cannot infer which root went out from its own
        // length. Remove by address before inserting any replacement logs.
        Verdict EvictLogs(BinaryReader reader)
        {
            long bytes=reader.BaseStream.Length-1;
            if(replay!=null || bytes<=0 || bytes%13!=0 || bytes>13*MaxLogs) return Verdict.Malformed;
            while(reader.BaseStream.Position<reader.BaseStream.Length)
            {
                var key=((int)reader.ReadByte(),reader.ReadUInt32(),reader.ReadInt32(),reader.ReadInt32());
                if(history.confirmed.Remove(key,out var old)) field.Forget(old);
            }
            for(int i=history.Timber.Count;i>0;i--)
            {
                var cut=history.Timber.Dequeue();
                if(history.confirmed.ContainsKey(cut.Key)) history.Timber.Enqueue(cut);
            }
            return Verdict.Applied;
        }

        internal void Fell(int planet,uint seed,int x,int z,TreeFall log)
        {
            var cut=new Change {planet=planet,seed=seed,x=x,z=z,log=log,time=Math.Max(double.Epsilon,BinarySystem.Time)};
            if(!cut.Valid() || history.confirmed.ContainsKey(cut.Key)) return;
            if(crew.IsHost) { Remember(cut); return; }
            field.ApplyFall(cut,BinarySystem.Time,true);
            predicted.Enqueue(cut);
            outgoing.Add(cut);
        }

        internal void Strip(uint seed,int x,int z,byte mask)
        {
            var cut=new Change {kind=1,planet=2,seed=seed,x=x,z=z,mask=mask,time=BinarySystem.Time};
            if(!cut.Valid() || crew.IsHost && !Strip(ref cut)) return;
            outgoing.Add(cut);
        }

        internal void Drink(Change change) => outgoing.Add(change);

        internal void Pick(Change request,int peer=0)
        {
            if(!crew.IsHost) { outgoing.Add(request); return; }
            if(!field || !field.Pick(request,out int count)) return;
            outgoing.Add(request);
            if(peer==0) field.BagNuts(count);
            else Send(new byte[]{(byte)count},peer);
        }

        internal void PublishPlant(Change plant)
        {
            if(crew.IsHost) outgoing.Add(plant);
        }

        internal void MoveSedge(Change move)
        {
            if(!crew.IsHost || field && field.AcceptSedge(ref move,crew.LocalPeer)) outgoing.Add(move);
        }

        // Zero marks a control record. Three bytes already start a snapshot.
        // Only the host cuts the bed and awards the bundle to the first hand.
        internal void TendSedge(Change move,bool spread)
        {
            if(!crew.IsHost)
            {
                using var bytes=new MemoryStream();
                using var writer=new BinaryWriter(bytes);
                writer.Write((byte)0);
                move.Write(writer);
                if(spread)
                {
                    if(!game.Pack.Store.Take(Inventory.Tool.Compost)) return;
                    writer.Write((byte)1);
                }
                Send(bytes.ToArray(),0);
            }
            else if(!field) return;
            else if(spread)
            {
                if(field.Spread(move,true,out var fed)) outgoing.Add(fed);
            }
            else if(field.Cut(move,out _))
            {
                outgoing.Add(field.sedges[move.Donor]);
                Gather(move.Harvest);
            }
        }

        internal void TendReed(Change move,ReedAction action)
        {
            if(crew.IsHost)
            {
                if(field && field.AcceptReed(ref move,action,crew.LocalPeer))
                {
                    outgoing.Add(move);
                    if(Harvest(action)) field.GatherReed();
                }
                return;
            }
            using var bytes=new MemoryStream();
            using var writer=new BinaryWriter(bytes);
            writer.Write((byte)0);
            move.Write(writer);
            writer.Write((byte)action);
            Send(bytes.ToArray(),0);
        }

        void Gather(Inventory.Tool item)
        {
            if(game.Pack.Store.Put(item,Bundle,-1,Inventory.BeltSize)<Bundle) game.CrewNotice("Pack full");
        }

        internal override void Left(int peer)
        {
            if(!crew.IsHost) return;
            woods.Remove(peer);
            absent.Remove(peer);
            foreach(var reading in deckReadings.Values) reading.Told.Remove(peer);
            ReturnRunners(history,peer,outgoing);
            var lost=new List<Change>();
            history.sedges.CollectWards(peer,lost);
            foreach(var item in lost)
            {
                var plug=item;
                if(plug.carrier==peer || plug.spot.deck==peer) plug.RecoverPlant();
                else { plug.keeper=-1; plug.suppliedW=0; }
                if(field) field.PutSedge(plug);
                else history.sedges[plug.Donor]=plug;
                outgoing.Add(plug);
            }
        }

        void Remember(in Change cut,int source=0)
        {
            if(!history.Remember(cut,out var expired)) return;
            if(crew.IsHost)
            {
                falls.Add((cut,source));
                if(expired.log!=null) evictions.Add(expired);
            }
            field?.ShowFall(cut,expired,BinarySystem.Time,replaying:replay!=null);
        }

        bool Strip(ref Change cut)
        {
            if(!history.Strip(ref cut,out var expired)) return false;
            field?.ShowStrip(cut,expired);
            return true;
        }

        // A socket may return without leaving the world. Keep the old
        // colliders until the entire replacement has made it over the wire.
        void ReplaceHistory()
        {
            field.ClearHistory();
            foreach(var change in replay)
            {
                if(change.seed!=Seed(change.planet)) continue;
                if(change.kind==0) Remember(change);
                else if(change.kind==Change.Bloom) field.RecordDrink(change);
                else if(change.kind==Change.Nuts) field.RememberTake(change);
                else if(change.kind==Change.Reed) field.reedBeds[change.Donor]=change;
                else if(change.kind==Change.Sedge) field.PutSedge(change);
                else
                {
                    var mask=change;
                    Strip(ref mask);
                }
            }
            replay=null;
        }

        // A guest simulating the herd sends a bite. Only the host publishes
        // the resulting reserve, even to guests outside the meadow.
        Change Authoritative(Change change) =>
            change.planet==0 && change.kind==3 &&
            field.sedgeBeds.TryGetValue((change.x,change.z,change.site),out var donor)
                ? field.sedges[donor] : change;

        // PresentReplicas calls Joined for the entire arriving group before Tick.
        // Share the encoded payloads only within that group. Send still queues
        // each peer's own ordered history behind their roster.
        readonly List<byte[]> joinPackets=new();
        readonly List<Change> carriedMeters=new();

        // After a private reading, remember who has that sample even if
        // charging stops. A later approach still needs one catch-up.
        sealed class DeckReading
        {
            internal Change Plug;
            internal readonly HashSet<int> Told=new();
            internal int World;
            internal double3 Hull;
        }
        readonly Dictionary<(int,int,int),DeckReading> deckReadings=new();
        readonly List<Change> readings=new();

        void SendDeckReadings()
        {
            if(deckReadings.Count==0) return;
            foreach(var reading in deckReadings.Values)
            {
                reading.World=-1;
                if(Pilot(reading.Plug.spot.deck) is not { Heard:true } ship || !CrewCoordinates.Valid(ship.Frame)) continue;
                reading.World=ship.Frame.World;
                reading.Hull=CrewInterest.Centred(Place.Of(ship.Frame));
            }
            foreach(var pilot in crew.Pilots)
            {
                int peer=pilot.Peer;
                if(peer<=0) continue;
                int world=-1;
                double3 feet=default;
                if(pilot.Heard && Pilot(pilot.Aboard) is {} vessel && pilot.Frame.Stands(vessel.Frame,out var at))
                {
                    world=at.World;
                    feet=CrewInterest.Centred(at);
                }
                readings.Clear();
                foreach(var reading in deckReadings.Values)
                {
                    ref var plug=ref reading.Plug;
                    int deck=plug.spot.deck;
                    // Receipts and warnings follow identities, even in transit.
                    // DrawCases reaches 100 m and a spot can be 50 m off centre.
                    if(peer!=deck && peer!=plug.keeper && pilot.Aboard!=deck &&
                        (world<0 || world!=reading.World || math.distancesq(feet,reading.Hull)>150*150)) continue;
                    if(reading.Told.Add(peer)) readings.Add(plug);
                }
                SendChanges(readings,peer);
            }
        }

        void SendChanges(List<Change> entries,int target,bool snapshot=false)
        {
            for(int start=0;start<entries.Count;start+=Batch)
            {
                using var stream=new MemoryStream();
                using var writer=new BinaryWriter(stream);
                int count=Math.Min(Batch,entries.Count-start);
                writer.Write((byte)count);
                for(int i=0;i<count;i++) entries[start+i].Write(writer);
                var packet=stream.ToArray();
                if(snapshot) joinPackets.Add(packet);
                Send(packet,target);
            }
        }

        internal override void Joined(int peer)
        {
            var wood=woods[peer]=new Woods();
            wood.known.UnionWith(history.confirmed.Keys);
            if(joinPackets.Count!=0)
            {
                foreach(var packet in joinPackets) Send(packet,peer);
                return;
            }
            var snapshot=history.Snapshot();
            snapshot.AddRange(history.sedges.Values);
            if(field)
            {
                field.PruneDrinks(BinarySystem.Time);
                snapshot.AddRange(field.drinks.Values);
            }
            snapshot.AddRange(history.takes.Values);
            snapshot.AddRange(history.reedBeds.Values);
            // Zero cannot be a batch. Follow it with the little-endian count
            // of durable entries. Browse and live events queue behind them.
            var header=new byte[]{0,(byte)snapshot.Count,(byte)(snapshot.Count>>8)};
            joinPackets.Add(header);
            Send(header,peer);
            field?.CollectBrowse(snapshot,true);
            SendChanges(snapshot,peer,true);
        }

        internal override void Tick(float dt,bool publish)
        {
            joinPackets.Clear();
            meterTime+=dt;
            if(!publish) return;
            if(!crew.IsHost && attending!=game.Keeping)
            {
                attending=game.Keeping;
                Send(new byte[]{0,(byte)(game.Keeping?1:0)},0);
            }
            if(!crew.IsHost && meterTime>=.25f)
            {
                meterTime=0;
                Report();
            }
            // A transfer replaces the entire reading, including its audience.
            if(deckReadings.Count!=0)
                foreach(var change in outgoing)
                    if(change.kind==Change.Sedge) deckReadings.Remove(change.Donor);
            bool sampleMeters=crew.IsHost && meterTime>=1;
            if(sampleMeters)
            {
                if(!field) ServerCases(meterTime);
                meterTime=0;
                foreach(var donor in meters)
                {
                    if(!history.sedges.TryGetValue(donor,out var current) || !current.Sealed) continue;
                    if(current.carrier==Change.Parked && current.spot.deck>=0 && current.reserveWh>0)
                    {
                        if(!deckReadings.TryGetValue(donor,out var reading))
                            deckReadings[donor]=reading=new DeckReading();
                        reading.Plug=current;
                        reading.Told.Clear();
                    }
                    else if(current.carrier>=0 && current.keeper==current.carrier && current.reserveWh>0)
                    {
                        if(current.carrier>0) carriedMeters.Add(current);
                    }
                    else
                    {
                        // Depletion reaches everyone and supersedes any catch-up.
                        deckReadings.Remove(donor);
                        outgoing.Add(current);
                    }
                }
                meters.Clear();
            }
            // Guest collisions release their collider immediately. Retire a
            // prediction if a transfer made its request stale at the host.
            while(predicted.TryPeek(out var cut) &&
                (history.confirmed.ContainsKey(cut.Key) || BinarySystem.Time-cut.time>3 || predicted.Count>MaxLogs))
            {
                predicted.Dequeue();
                if(!history.confirmed.ContainsKey(cut.Key)) field.Forget(cut);
            }
            if(crew.IsHost) PublishFalls();
            if(++sample>=3)
            {
                sample=0;
                field?.CollectBrowse(outgoing,false);
            }
            if(outgoing.Count!=0)
            {
                SendChanges(outgoing,crew.IsHost?-1:0);
                outgoing.Clear();
            }
            // A pickup or seal in this publication must precede its first reading.
            if(sampleMeters) SendDeckReadings();
            if(carriedMeters.Count==0) return;
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            foreach(var plug in carriedMeters)
            {
                stream.SetLength(0);
                writer.Write((byte)1);
                plug.Write(writer);
                Send(stream.ToArray(),plug.carrier);
            }
            carriedMeters.Clear();
        }

        internal static int Decode(BinaryReader reader,Change[] buffer)
        {
            int count=reader.ReadByte();
            if(count<1 || count>Batch || count>buffer.Length) return 0;
            for(int i=0;i<count;i++)
            {
                buffer[i]=Change.Read(reader);
                if(!buffer[i].Valid()) return 0;
            }
            return reader.BaseStream.Position==reader.BaseStream.Length ? count : 0;
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            if(crew.IsHost!=(source!=0)) return Verdict.Malformed;
            if(!crew.IsHost && reader.BaseStream.Length==1)
            {
                byte reply=reader.ReadByte();
                if(reply is 50 or 100) field.BagNuts(reply);
                else if(reply==0) Gather(Inventory.Tool.Cuttings);
                else if(reply==2) Gather(Inventory.Tool.Hay);
                else if(reply==3) field.GatherReed();
                else if(reply==1)
                {
                    if(game.Pack.Store.Put(Inventory.Tool.Compost,1,-1,Inventory.BeltSize)==0) game.CrewNotice("Pack full");
                    else game.CrewNotice("Bed changed. Compost returned");
                }
                else return Verdict.Malformed;
                return Verdict.Applied;
            }
            if(crew.IsHost && reader.BaseStream.Length==2)
            {
                if(reader.ReadByte()!=0) return Verdict.Malformed;
                byte active=reader.ReadByte();
                if(active==0) absent.Add(source);
                else if(active==1) absent.Remove(source);
                else return Verdict.Malformed;
                return Verdict.Applied;
            }
            if(crew.IsHost && reader.ReadByte()==0)
            {
                if(reader.BaseStream.Length==26 && reader.ReadByte()==Receipt) return Book(source,reader);
                reader.BaseStream.Position=1;
                var move=Change.Read(reader);
                if(move.kind==Change.Reed)
                {
                    if(!move.Valid() || reader.BaseStream.Length-reader.BaseStream.Position!=1) return Verdict.Malformed;
                    var action=(ReedAction)reader.ReadByte();
                    if(Vessel(source) is not {} boat || Pilot(source) is not {} gardener ||
                        move.seed!=Seed(0) || !(field ? field.AcceptReed(ref move,action,source,boat.Frame,gardener.Frame) :
                            AcceptReed(ref move,action,source,boat.Frame,gardener.Frame,Seed(0),BinarySystem.Time,history,move.Margin?null:survey.Roots())))
                        return Verdict.Ignored;
                    outgoing.Add(move);
                    if(Harvest(action)) Send(new byte[]{3},source);
                    return Verdict.Applied;
                }
                bool spread=reader.BaseStream.Position<reader.BaseStream.Length;
                if(spread && reader.ReadByte()!=1) return Verdict.Malformed;
                if(reader.BaseStream.Position!=reader.BaseStream.Length || !move.Valid() || move.kind!=Change.Sedge) return Verdict.Malformed;
                bool reachable=move.carrier==source && Vessel(source) is {} ship && Pilot(source) is {} hand &&
                    move.WithinReach(ship.Frame,hand.Frame) && Math.Abs(BinarySystem.Time-move.time)<=15;
                bool accepted=reachable && (field ?
                    (spread?field.Spread(move,false,out _):field.Cut(move,out _)) :
                    TendGarden(move,0,Seed(0),BinarySystem.Time,history,spread,out _));
                if(accepted) outgoing.Add(history.sedges[move.Donor]);
                if(spread)
                {
                    if(!accepted) Send(new byte[]{1},source);
                    return Verdict.Applied;
                }
                if(!accepted) return Verdict.Ignored;
                Send(new byte[]{move.bloom?(byte)2:(byte)0},source);
                return Verdict.Applied;
            }
            if(!crew.IsHost && reader.ReadByte()==Evict) return EvictLogs(reader);
            reader.BaseStream.Position=0;
            if(!crew.IsHost && reader.BaseStream.Length==3)
            {
                if(reader.ReadByte()!=0) return Verdict.Malformed;
                int total=reader.ReadUInt16();
                if(total>2*MaxLogs+MaxSedges+MaxTakes+MaxDrinks+MaxReeds) return Verdict.Malformed;
                received=0;
                replay=new Change[total];
                if(total==0) ReplaceHistory();
                return Verdict.Applied;
            }
            int count=Decode(reader,incoming);
            if(count==0) return Verdict.Malformed;
            var pilot=Pilot(source);
            var vessel=Vessel(source);
            if(crew.IsHost && (pilot==null || vessel==null)) return Verdict.Ignored;
            double now=BinarySystem.Time;
            for(int i=0;i<count;i++)
            {
                var change=incoming[i];
                if(replay!=null)
                {
                    if(change.kind>1 && change.kind!=Change.Sedge && change.kind!=Change.Nuts && change.kind!=Change.Bloom && change.kind!=Change.Reed) return Verdict.Malformed;
                    replay[received++]=change;
                    if(received==replay.Length) ReplaceHistory();
                    continue;
                }
                if(change.seed!=Seed(change.planet)) continue;
                if(change.kind==Change.Bloom)
                {
                    if(crew.IsHost) return Verdict.Malformed;
                    field.RecordDrink(change);
                    continue;
                }
                if(change.kind==Change.Nuts)
                {
                    if(!crew.IsHost) field.RememberTake(change);
                    else if(change.WithinReach(vessel.Frame,pilot.Frame)) Pick(change,source);
                    continue;
                }
                if(change.kind==Change.Reed)
                {
                    if(crew.IsHost) return Verdict.Malformed;
                    if(!field.reedBeds.TryGetValue(change.Donor,out var old) || change.revision>old.revision)
                    {
                        if(change.carrier==crew.LocalPeer && old.carrier!=crew.LocalPeer ||
                            change.carrier==-2 && old.carrier==crew.LocalPeer) field.RunnerNotice(change);
                        field.reedBeds[change.Donor]=change;
                    }
                    continue;
                }
                if(change.kind==Change.Sedge)
                {
                    if(change.removed)
                    {
                        if(crew.IsHost) return Verdict.Malformed;
                        field.ErasePlant(change);
                    }
                    else if(!crew.IsHost) field.PutSedge(change,live:true);
                    else if(change.time<=now+3 && change.time>=now-15 &&
                        TransferReach(change,vessel.Frame,pilot.Frame,pilot.Aboard,history) &&
                        AcceptSedge(ref change,source,0,Seed(0),now,history,field,
                            field?null:crew.Get<CrewSleep>())) outgoing.Add(change);
                    continue;
                }
                if(crew.IsHost)
                {
                    if(!change.Near(vessel.Frame,pilot.Frame) || change.time>now+3 || change.time<now-15) continue;
                    if(change.kind>=2 && Authority(source,CrewWildlife.AuthorityRadius)!=source) continue;
                }
                if(change.kind==0)
                {
                    if(history.confirmed.TryGetValue(change.Key,out var previous))
                    {
                        if(crew.IsHost) falls.Add((previous,source));
                        continue;
                    }
                    Remember(change,source);
                    continue;
                }
                else if(change.kind==1)
                {
                    if(!Strip(ref change)) continue;
                }
                else if(!field)
                {
                    if(ServerBite(change,history,out var grazed)) outgoing.Add(grazed);
                    continue;
                }
                else if(!field.ApplyBrowse(change,now)) continue;
                if(crew.IsHost) outgoing.Add(Authoritative(change));
            }
            return Verdict.Applied;
        }
    }

    public sealed partial class FloraField
    {
        internal void ApplyFall(in CrewPlants.Change c,double now,bool prediction=false,bool settled=false)
        {
            CrewPlants.Change expired=default;
            if(!prediction && !history.Remember(c,out expired)) return;
            ShowFall(c,expired,now,settled);
        }

        internal void ShowFall(in CrewPlants.Change c,in CrewPlants.Change expired,double now,bool settled=false,bool replaying=false)
        {
            if(expired.log!=null) Forget(expired);
            // Time zero denotes a settled log restored from a previous visit.
            c.log.FellAt=c.time;
            c.log.Start(settled || c.time==0 ? 60 : now-c.time);
            // Confirmation replaces the predicted pose, but shares its one chance to sound.
            c.log.CrackPending=!settled && !replaying && c.time>0 && c.planet==0 &&
                (!fallen.TryGetValue(c.Key,out var previous) || previous.CrackPending);
            fallen[c.Key]=c.log;
            RefreshTree(c);
        }

        internal void Forget(in CrewPlants.Change c)
        {
            if(fallen.Remove(c.Key)) RefreshTree(c);
        }

        void RefreshTree(in CrewPlants.Change c)
        {
            if(c.planet!=world || c.seed!=seed || !forest) return;
            if(c.kind!=1)
            {
                if(driftCave!=null) ClearDrift();
                treeLitter.Remove((c.x,c.z));
                litterPending=true;
            }
            int rows=layers[0].rows;
            int i=(int)Math.Floor(c.x/(double)rows),j=(int)Math.Floor(c.z/(double)rows);
            var patch=layers[0].At(i,j);
            if(patch.x!=i || patch.z!=j)
            {
                if(c.kind!=1) ForgetStand(i,j);
                return;
            }
            int site=c.x-i*rows+(c.z-j*rows)*rows;
            for(int n=0;n<patch.count;n++)
            {
                ref var tree=ref patch.plants[n];
                if(tree.site!=site) continue;
                if(c.kind==1)
                {
                    FollowPlumes(ref tree,patch,c.time);
                    return;
                }
                patch.cut=true;
                if(fallen.TryGetValue(c.Key,out var log))
                {
                    tree.scale=log.Scale;
                    tree.root.y=tree.ground-Burial(0)*tree.scale;
                    if(Solid(in tree) is FloraTrunk trunk)
                    {
                        trunk.shape.enabled=false;
                        trunk.transform.localScale=Vector3.one*tree.scale;
                    }
                }
                else Resize(ref tree,0);
                Record(patch,true);
                return;
            }
            // A guest can grow this patch before the host's history arrives. WoodEdge
            // then left out the root of an older log, so grow the patch once more.
            if(c.kind!=0 || !fallen.ContainsKey(c.Key)) return;
            Record(patch,false);
            Release(patch);
        }

        internal void CollectBrowse(List<CrewPlants.Change> entries,bool replay)
        {
            for(int i=0;i<occupied;i++)
            {
                ref var p=ref plots[i];
                if(p.clipped<=0 || (!replay && !p.changed)) continue;
                if(!replay) p.changed=false;
                // Only the host knows which neighbouring roots were loaded at the bite.
                // Joining guests already received every planted bed in the snapshot.
                if(p.planet==0 && Planted(in p.root,out var plug) && (game.Crew?.Active!=true || game.Crew.IsHost))
                {
                    if(!replay) entries.Add(plug);
                    continue;
                }
                if(Regrow(p.root.kind,p.clipped,p.renewal,game.EcologyTime-p.clippedAt,p.planet)>=1) continue;
                entries.Add(new CrewPlants.Change {planet=p.planet,seed=p.terrain,
                    x=p.root.x,z=p.root.z,kind=p.root.kind==1?CrewPlants.Change.Cushion:p.root.kind,site=p.root.site,time=p.clippedAt,
                    clipped=p.clipped,renewal=p.renewal});
            }
        }

        internal bool ApplyBrowse(in CrewPlants.Change c,double now)
        {
            int kind=c.kind==CrewPlants.Change.Cushion?1:c.kind;
            float remaining=Regrow(kind,c.clipped,c.renewal,now-c.time,c.planet);
            if(remaining>=1) return false;
            int slot=0;
            for(;slot<occupied;slot++)
            {
                ref var p=ref plots[slot];
                if(!p.Here(c.planet,c.seed) || p.root.kind!=kind || p.root.site!=c.site ||
                    p.root.x!=c.x || p.root.z!=c.z) continue;
                if(p.clipped>0 && (c.time<p.clippedAt || c.time==p.clippedAt && c.clipped>=p.clipped))
                    return false;
                break;
            }
            if(slot==plots.Length) return false;
            if(c.planet==0 && kind==3 && sedges.Count>0 && !BiteSedge(c.x,c.z,c.site,c.clipped,c.renewal,c.time)) return false;
            if(slot==occupied) occupied++;
            var layer=layers[kind];
            RootOffset(c.planet,kind,c.x,c.z,c.site,layer.rows,layer.side/(float)layer.rows,
                out _,out float u,out float v);
            if(Matted(c.planet,kind)) MatRoot(c.x,c.z,ref u,ref v,out _);
            ref var plot=ref plots[slot];
            plot=new Browse {planet=c.planet,terrain=c.seed,remaining=remaining,clipped=c.clipped,
                clippedAt=c.time,renewal=c.renewal,radius=1.05f,
                root=new Forage.Root {kind=kind,x=c.x,z=c.z,site=c.site,index=-1,
                    east=c.x*(double)layer.side+u,north=c.z*(double)layer.side+v}};
            if(!plot.Here(world,seed)) return true;
            var patch=layer.At(c.x,c.z);
            if(patch.x!=c.x || patch.z!=c.z) return true;
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                if(plant.site!=c.site) continue;
                plot.root.index=i;
                plant.remaining=remaining;
                Resize(ref plant,kind);
                break;
            }
            return true;
        }
    }
}
