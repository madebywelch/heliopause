using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A charger and the one or two robots that belong to it. What they do is in their units,
    // where they are follows from that.
    internal sealed class RobotCrew
    {
        internal const int Many=2, None=-2, Home=-1; // Where the charger draws from. Zero and more is a ship.
        internal readonly ushort Id;
        internal ushort Pad;
        internal int Source=None;
        internal int Revision;                       // Rises with every word that the others need.
        internal RobotUnit[] Units { get; private set; }
        internal Vector2[] At { get; private set; }
        internal readonly (Vector2 push,float speed,float depth)[] Hit=new (Vector2,float,float)[Many];
        internal readonly float[] Yaw=new float[Many];
        internal readonly HashSet<(int,int)> Trodden=new();
        internal float Left=9, Asked;                // Seconds since one set out, and since the source was looked for.

        internal RobotCrew(ushort id,bool solo=false)
        {
            Id=id;
            Units=solo?new RobotUnit[]{ new() }:new RobotUnit[]{ new(), new() };
            At=new Vector2[Units.Length];
        }
        internal bool Solo => Units.Length==1;
        internal RobotUnit Mate(int i) => Solo?null:Units[1-i];
        // A second dock beside the first. The robot that is here keeps its work,
        // its load and its place, and the new one stands in its bay.
        internal void Expand(in HomeFitting charger)
        {
            if(!Solo) return;
            Units=new[]{ Units[0], new RobotUnit { Half=(byte)(1-Units[0].Half) } };
            At=new[]{ At[0], default };
            Stand(1,charger);
            Revision++;
        }
        internal bool Fitting => Units[0].Task==RobotTask.Frame || Mate(0)?.Task==RobotTask.Frame;
        internal bool Idle => !Units[0].Out && Mate(0)?.Out!=true;
        internal void Deliver(RobotUnit u,double paid)
        {
            if(!(paid>0)) return;
            int before=RoundToInt(u.Charge*250);
            u.Charge=Min(1,u.Charge+(float)(paid/RobotUnit.Room));
            // Guests see the same steps as the charge byte in RobotUnit.Write.
            if(RoundToInt(u.Charge*250)!=before) Revision++;
        }

        // A frame owns one rack. A pad still owns the whole pair.
        // Check the same combinations on dispatch, Continue and crew updates.
        internal bool CanFit(int i,ushort key)
        {
            if(Pad!=0) return false;
            if(Mate(i) is not RobotUnit other) return true;
            return other.Task switch
            {
                RobotTask.Parked=>true,
                RobotTask.Frame=>other.Frame.Key!=key,
                RobotTask.Home=>!other.Laden && !other.Charging && !other.Cheer && other.Way.Length>0,
                _=>false
            };
        }

        // Gives back the plates on the racks and ends the work.
        internal int Empty()
        {
            int n=0;
            foreach(var u in Units) if(u.Laden) { u.Laden=false; n++; }
            Pad=0;
            Revision++;
            return n;
        }

        internal const float ByArm=5.4f, ByHand=2.6f;
        internal void Raise(int i,bool byHand)
        {
            var u=Units[i];
            (u.Rising,u.Down,u.Help)=(true,0,false);
            if(byHand) u.Falls=0;
            Revision++;
        }
        internal static float Rise(RobotUnit u) => u.Falls==0?ByHand:ByArm;

        // Where a robot is by its timetable.
        internal void Stand(int i,in HomeFitting charger)
        {
            Scheduled(i,charger);
            Yaw[i]+=Units[i].Steer;
        }

        void Scheduled(int i,in HomeFitting charger)
        {
            var u=Units[i];
            if(!u.Out) { At[i]=RobotPlan.Bay(charger,i)+u.Slip; Yaw[i]=charger.Yaw*HomeFitting.Turn; return; }
            if(u.Legs.Count==0) { At[i]=u.From+u.Slip; Yaw[i]=u.FromYaw; return; }
            var leg=u.Legs[Min(u.Leg,u.Legs.Count-1)];
            float t=u.Leg>=u.Legs.Count?leg.Seconds:u.Time;
            (At[i],Yaw[i])=(leg.To+u.Slip,leg.Next);
            if(leg.Kind==RobotLeg.Sort.Move)
                At[i]=Vector2.Lerp(leg.From,leg.To,RobotPlan.Along(t,leg.Seconds,(leg.To-leg.From).magnitude,RobotPlan.Speed(leg,u.Laden),RobotPlan.Ease))+u.Slip;
            else if(leg.Kind==RobotLeg.Sort.Turn)
                Yaw[i]=Lerp(leg.Yaw,leg.Next,RobotPlan.Along(t,leg.Seconds,leg.Next-leg.Yaw,RobotPlan.Spin,RobotPlan.Soft));
        }

        internal byte[] Write()
        {
            using var bytes=new MemoryStream(96);
            using var w=new BinaryWriter(bytes);
            // No fitting has the number zero. In front it says that one robot
            // follows, and the bytes of a pair stay as they always were.
            if(Solo) w.Write((ushort)0);
            w.Write(Id); w.Write(Pad); w.Write(Source);
            foreach(var u in Units) u.Write(w);
            return bytes.ToArray();
        }
        internal static bool Read(BinaryReader r,out RobotCrew crew,bool strict=false)
        {
            ushort id=r.ReadUInt16();
            bool solo=id==0;
            crew=new RobotCrew(solo?r.ReadUInt16():id,solo) { Pad=r.ReadUInt16(), Source=r.ReadInt32() };
            if(crew.Id==0 || crew.Source<None) return false;
            foreach(var u in crew.Units) if(!u.Read(r,strict)) return false;
            for(int i=0;i<crew.Units.Length;i++)
                if(crew.Units[i].Task==RobotTask.Frame && !crew.CanFit(i,crew.Units[i].Frame.Key)) return false;
            return true;
        }
        internal bool MatchesFrames(HomeSite site)
        {
            foreach(var u in Units)
                if(u.Task==RobotTask.Frame && (!site.Parts.TryGetValue(u.Frame.Key,out var part) || !part.Alike(u.Frame))) return false;
            return true;
        }
        internal void Take(RobotCrew other)
        {
            (Pad,Source)=(other.Pad,other.Source);
            for(int i=0;i<Units.Length;i++)
            {
                var old=Units[i];
                var next=Units[i]=other.Units[i];
                next.Pace=old.Pace;
                // Face along the travel seen in successive receipts.
                if(old.Slip!=Vector2.zero && next.Slip!=Vector2.zero && old.Task==next.Task)
                {
                    var move=next.Slip-old.Slip;
                    next.Steer=next.Stands && move!=Vector2.zero?RobotPlan.RecoveryTurn(move,Yaw[i]-old.Steer):old.Steer;
                }
            }
        }
    }

    internal sealed partial class HomeSite
    {
        // Reserve half a join packet for the yard. The rest holds 22 KiB of
        // panels and fittings, up to one room per three panels, and headers.
        // Every charger can grow to two builders with full paths and frames.
        internal bool YardFits(HomeKind kind,int count)
        {
            const int pair=8+2*(20+4+4*RobotWay.Most);
            int pads=Pads.Count+(kind==HomeKind.Pad?count:0);
            int crews=Crews.Count+(kind==HomeKind.Charger?count:0);
            return pads*PadWork.Bytes+crews*pair<=32*1024;
        }
    }

    internal static class RobotCode
    {
        // Pads and crews of a home, the same bytes in the save and on the wire.
        // A paid order belongs to the site until a rack can take it.
        static bool Pair(RobotCrew c) => c.Fitting && c.Units[0].Out && c.Mate(0)?.Out==true;
        internal static bool Extended(HomeSite site)
        {
            if(site.Queued.HasValue) return true;
            foreach(var c in site.Crews.Values) if(Pair(c)) return true;
            return false;
        }

        // The order record requires the entire yard. A missing progress
        // record would make Yardwork rebuild a paid pad as an empty outline.
        static bool Layout(HomeSite site,Dictionary<ushort,RobotCrew> crews,ushort id,PadWork pad)
        {
            int chargers=0, pads=0;
            foreach(var (key,f) in site.Fittings)
            {
                if(f.Kind==HomeKind.Charger)
                {
                    if(key!=f.Id || pad!=null && key is 0 or >HomeShape.Fittings ||
                        !crews.TryGetValue(key,out var crew) || crew.Id!=key || crew.Solo!=f.Solo || crew.Pad!=0) return false;
                    chargers++;
                }
                if(f.Kind==HomeKind.Pad) pads++;
            }
            if(chargers==0 || chargers!=crews.Count || pads!=(pad==null?0:1)) return false;
            if(pad==null) return true;
            return site.Id!=0 && id is >0 and <=HomeShape.Fittings &&
                site.Fittings.TryGetValue(id,out var spot) && spot.Kind==HomeKind.Pad && spot.Id==id &&
                spot.State==pad.Shape && PadWork.Fits(pad.Shape,false,false) && pad.Full && pad.Sided &&
                pad.Side<4 && (pad.Shape!=PadWork.Edge || pad.Side%2==0) && pad.Seams<1u<<20 &&
                !pad.Grading && pad.Partner==0 && pad.Pile[0]==0 && pad.Pile[1]==0;
        }

        static bool Paid(HomeSite site,RobotCrew crew)
        {
            if(crew.Source<RobotCrew.None || !crew.MatchesFrames(site)) return false;
            foreach(var waiting in site.Orders)
                if(!waiting.Framed || !site.Parts.TryGetValue(waiting.Key,out var part) ||
                    part.Kind!=waiting.Kind || part.State!=waiting.State) return false;
            for(int i=0;i<crew.Units.Length;i++)
            {
                var u=crew.Units[i];
                if(u.Way.Length>RobotWay.Most || u.Out && (u.Way.Length==0 || u.Charging)) return false;
                if(u.Task==RobotTask.Frame)
                {
                    if(u.Cheer || !u.Frame.Framed || site.OrderIndex(u.Frame.Key)>=0 || !crew.CanFit(i,u.Frame.Key)) return false;
                }
                else if(u.Laden || u.Task is not (RobotTask.Parked or RobotTask.Home)) return false;
            }
            return true;
        }

        // Use the same check before paying and before saving. A finished pad
        // still needs its plate record, even once its robots have parked.
        internal static bool CanPair(HomeSite site,out ushort id,out PadWork pad)
        {
            id=0;
            pad=null;
            if(site.Pads.Count>1) return false;
            foreach(var entry in site.Pads)
            {
                (id,pad)=(entry.Key,entry.Value);
                if(pad==null) return false;
            }
            if(pad!=null)
                foreach(var crew in site.Crews.Values) if(!Paid(site,crew)) return false;
            return Layout(site,site.Crews,id,pad);
        }

        internal static byte[] Write(HomeSite site,Dictionary<ushort,int> seen=null)
        {
            if(!Extended(site)) return Legacy(site,seen);
            if(seen!=null || !CanPair(site,out ushort id,out var pad))
                throw new InvalidDataException("Invalid whole-yard order record");
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            if(pad!=null)
            {
                w.Write((byte)3);
                var data=new byte[PadWork.Bytes];
                pad.Write(data,id);
                w.Write(data);
            }
            w.Write((byte)2);
            // The enclosing site record gives the width. Keep old yards byte for byte.
            if(site.Id<=byte.MaxValue) w.Write((byte)site.Id);
            else w.Write(site.Id);
            // Old records wrote a Boolean here, already a count of zero or one.
            w.Write(checked((byte)site.Orders.Count));
            foreach(var part in site.Orders)
            {
                w.Write(part.Key);
                w.Write((byte)part.Kind);
                w.Write(part.State);
                w.Write((ushort)HomeShape.Due(part));
            }
            foreach(var c in site.Crews.Values) w.Write(c.Write());
            return bytes.ToArray();
        }

        static bool Order(HomeSite site,BinaryReader r,bool combined)
        {
            if(site.Pads.Count!=0 || site.Crews.Count!=0 || site.Queued.HasValue) return false;
            ushort id=0;
            PadWork pad=null;
            if(combined)
            {
                var data=r.ReadBytes(PadWork.Bytes);
                if(!PadWork.Read(data,out id,out pad) || !site.Fittings.TryGetValue(id,out var spot) ||
                    !pad.Bind(spot) || r.ReadByte()!=2) return false;
                // The legacy pad reader tolerates unused bits and clamps piles.
                var canonical=new byte[PadWork.Bytes];
                pad.Write(canonical,id);
                if(!data.AsSpan().SequenceEqual(canonical)) return false;
            }
            if((site.Id<=byte.MaxValue?r.ReadByte():r.ReadUInt16())!=site.Id) return false;
            int count=r.ReadByte();
            var queued=new List<HomePart>(count);
            var keys=new HashSet<ushort>();
            for(int n=0;n<count;n++)
            {
                var key=r.ReadUInt16();
                if(!keys.Add(key) || !site.Parts.TryGetValue(key,out var part) || !part.Framed ||
                    (byte)part.Kind!=r.ReadByte() || part.State!=r.ReadByte() ||
                    HomeShape.Due(part)!=r.ReadUInt16()) return false;
                queued.Add(part);
            }
            // Crews fill the rest of the record, one per charger even in old single-crew yards.
            var crews=new Dictionary<ushort,RobotCrew>();
            bool extended=count>0;
            while(r.BaseStream.Position<r.BaseStream.Length)
            {
                if(!RobotCrew.Read(r,out var c,combined) || !crews.TryAdd(c.Id,c) ||
                    !site.Fittings.TryGetValue(c.Id,out var charger) || charger.Kind!=HomeKind.Charger ||
                    !c.MatchesFrames(site) || !ValidTrips(c,charger,keys,combined)) return false;
                extended|=Pair(c);
            }
            if(!extended || !Layout(site,crews,id,pad)) return false;
            if(combined) site.Pads.Add(id,pad);
            foreach(var entry in crews) site.Crews.Add(entry.Key,entry.Value);
            site.Orders.AddRange(queued);
            site.Delay=HomeRefusal.Busy;
            return true;
        }

        static bool ValidTrips(RobotCrew c,HomeFitting charger,HashSet<ushort> keys,bool combined)
        {
            for(int i=0;i<c.Units.Length;i++)
            {
                var u=c.Units[i];
                if(u.Task==RobotTask.Parked) { if(u.Laden) return false; continue; }
                if(u.Task==RobotTask.Home) { if(u.Laden || u.Charging || u.Way.Length==0) return false; }
                else if(u.Task!=RobotTask.Frame || !keys.Add(u.Frame.Key)) return false;
                RobotPlan.Compile(u,i,charger,default,null);
                // Validate with the original decoded time at the edge of a leg.
                float time=combined?u.Time:(int)(u.Time*100)*.01f;
                if(u.Leg>=u.Legs.Count || time>u.Legs[u.Leg].Seconds+.01f) return false;
                bool laden=false;
                for(int j=0;j<u.Leg;j++)
                {
                    if(u.Legs[j].Kind==RobotLeg.Sort.Take) laden=true;
                    if(u.Legs[j].Kind==RobotLeg.Sort.Lay) laden=false;
                }
                // A hundredth of a second straddling the clamp is ambiguous.
                var now=u.Legs[u.Leg];
                if(now.Kind is RobotLeg.Sort.Take or RobotLeg.Sort.Lay)
                {
                    bool taking=now.Kind==RobotLeg.Sort.Take;
                    float edge=now.Seconds*(taking?RobotModel.Lifted:RobotModel.Laid);
                    if(time+.011f<edge && u.Laden==taking || time>edge+.001f && u.Laden!=taking) return false;
                }
                else if(u.Laden!=laden) return false;
            }
            return true;
        }

        static byte[] Legacy(HomeSite site,Dictionary<ushort,int> seen=null)
        {
            var pads=site.Pads;
            var crews=site.Crews;
            // A stock receipt uses the same format as a join. Include
            // only the changed crews and their current piles. Reading a
            // receipt replaces counts, so receiving it twice is harmless.
            if(seen!=null)
            {
                pads=new();
                crews=new();
                foreach(var (id,crew) in site.Crews)
                {
                    if(seen.TryGetValue(id,out int delivered) && delivered==crew.Revision) continue;
                    crews[id]=crew;
                    if(site.Pads.TryGetValue(crew.Pad,out var active)) pads[crew.Pad]=active;
                }
            }
            if(pads.Count+crews.Count==0) return Array.Empty<byte>();
            using var bytes=new MemoryStream(160);
            using var w=new BinaryWriter(bytes);
            var one=new byte[PadWork.Bytes];
            bool wide=pads.Count>byte.MaxValue;
            w.Write((byte)(wide?4:1));
            if(wide) w.Write((ushort)pads.Count);
            else w.Write((byte)pads.Count);
            foreach(var pair in pads) { pair.Value.Write(one,pair.Key); w.Write(one); }
            w.Write(checked((byte)crews.Count));
            foreach(var crew in crews.Values) w.Write(crew.Write());
            return bytes.ToArray();
        }

        // What does not fit the fittings of the home is left out and made anew.
        internal static bool Read(HomeSite site,byte[] bytes,bool network=false)
        {
            if(bytes==null || bytes.Length==0) return true;
            try
            {
                using var r=new BinaryReader(new MemoryStream(bytes,false));
                int version=r.ReadByte();
                if(version is 2 or 3) return Order(site,r,version==3);
                if(version is not (1 or 4)) return false;
                int pads=version==4?r.ReadUInt16():r.ReadByte();
                for(int n=pads;n>0;n--)
                {
                    if(!PadWork.Read(r.ReadBytes(PadWork.Bytes),out var id,out var pad)) return false;
                    if(!site.Fittings.TryGetValue(id,out var f) || f.Kind!=HomeKind.Pad) continue;
                    if(!pad.Bind(f)) return false;
                    if(site.Pads.TryGetValue(id,out var previous) && previous.Laid==pad.Laid) pad.Told=previous.Told;
                    site.Pads[id]=pad;
                }
                // Never resume one side of a broken or mismatched reservation.
                foreach(var (id,pad) in site.Pads)
                {
                    if(pad.Partner==0 || !site.Fittings.TryGetValue(id,out var first)) continue;
                    if(!site.Pads.TryGetValue(pad.Partner,out var mate) || mate.Partner!=id || mate.Pass!=pad.Pass ||
                        !site.Fittings.TryGetValue(pad.Partner,out var other)) return false;
                    if(id>pad.Partner) continue;
                    var far=HomeLedger.Following(first);
                    if(other.X!=far.X || other.Z!=far.Z || other.Yaw!=far.Yaw) return false;
                }
                bool solo=false, twice=false;
                for(int n=r.ReadByte();n>0;n--)
                {
                    if(!RobotCrew.Read(r,out var crew) || Pair(crew)) return false;
                    solo|=crew.Solo;
                    if(!site.Fittings.TryGetValue(crew.Id,out var f) || f.Kind!=HomeKind.Charger)
                    {
                        if(network || crew.Solo) return false;
                        continue;
                    }
                    if(crew.Solo!=f.Solo || !crew.MatchesFrames(site)) return false;
                    if(site.Crews.TryGetValue(crew.Id,out var had)) { twice=true; had.Take(crew); } else site.Crews[crew.Id]=crew;
                }
                // Only old pair saves tolerate repeated crews or trailing bytes.
                return !network && !solo || !twice && r.BaseStream.Position==r.BaseStream.Length;
            }
            catch(Exception e) when(e is EndOfStreamException or ArgumentException or IndexOutOfRangeException) { return false; }
        }
    }

    // Runs the robots of the homes near a pilot. The host decides, everybody else follows
    // the same timetable and is told when something has changed.
    internal sealed partial class HomeField
    {
        internal const float Blast=11, Rush=2;
        readonly List<(Vector3 at,float yaw,Vector2 half,float speed)> wheels=new();
        readonly List<Vector3> people=new();

        PadWork Job(HomeSite site,RobotCrew crew,out HomeFitting spot)
        {
            spot=default;
            return crew.Pad!=0 && site.Pads.TryGetValue(crew.Pad,out var pad) && site.Fittings.TryGetValue(crew.Pad,out spot)?pad:null;
        }

        // Every pilot on foot or on a saddle, and every vehicle, in the axes of the home.
        void Watchful(View v)
        {
            var site=v.Site;
            people.Clear();
            wheels.Clear();
            if(game.Outside && Feet(game.FreightPeer,site,out var mine)) people.Add(mine);
            void Wheel(VehicleSpec spec,Vector3 world,Quaternion turned,float speed)
            {
                Brush(v,world+turned*Vector3.up*spec.Shape.Lift,turned,spec.Shape.Half,turned*Vector3.forward*speed);
                var way=Into(site,world+turned*Vector3.forward)-Into(site,world);
                wheels.Add((Into(site,world+turned*new Vector3(spec.Shape.Center.x,0,spec.Shape.Center.z)),Atan2(way.x,way.z)*Rad2Deg,new Vector2(spec.Shape.Size.x,spec.Shape.Size.z)*.5f,speed));
            }
            if(game.Crew?.Visiting!=true)
            {
                if(!game.InOrbit) HullContact(v,game.Hull,Vector3.zero,Quaternion.identity,Quaternion.Inverse(game.Rotation)*game.Local.Velocity);
                foreach(var vehicle in game.Vehicles) if(vehicle.Available) Wheel(vehicle.Spec,vehicle.Root.position,vehicle.Root.rotation,vehicle.Speed);
            }
            if(game.Crew?.Active!=true) return;
            var trikes=game.Crew.Get<CrewTrikes>();
            foreach(var pilot in game.Crew.Pilots)
            {
                if(pilot.Peer==game.FreightPeer) continue;
                if(pilot.Frame.Outside && Feet(pilot.Peer,site,out var feet)) people.Add(feet);
                if(!game.Crew.DeckPose(pilot.Peer,out var deck,out var turn)) continue;
                if(!pilot.Frame.Orbit) HullContact(v,pilot.Hull,deck,turn,turn*Quaternion.Inverse(pilot.Frame.Rotation)*pilot.Frame.Velocity);
                for(int serial=0;serial<2;serial++)
                    if(trikes?.TryPose(pilot.Peer,serial,out var pose)==true && !pose.Left) Wheel(VehicleSpec.Of(pose.Kind),deck+turn*pose.Position,turn*pose.Rotation,pose.Speed);
            }
        }

        // The jets of a ship that hovers low over this spot.
        bool Blown(HomeSite site,Vector2 at,float ground)
        {
            bool Over(Vector3 ship) => ship.y-ground is >1.2f and <Blast && new Vector2(ship.x-at.x,ship.z-at.y).sqrMagnitude<7*7;
            if(!game.InOrbit && !Lying(game) && game.Crew?.Visiting!=true && Over(Into(site,Vector3.zero))) return true;
            if(game.Crew?.Active!=true) return false;
            foreach(var pilot in game.Crew.Pilots)
                if(pilot.Peer!=game.FreightPeer && !pilot.Frame.Landed && !pilot.Frame.Orbit && Aboard(pilot.Peer,site,Vector3.zero,out var ship) && Over(ship)) return true;
            return false;
        }

        // Height that a robot stands at, on the ground or on plates that lie there.
        float Floor(HomeSite site,Vector2 at,float otherwise=0)
        {
            foreach(var pair in site.Pads)
                if(pair.Value.Laid!=0 && site.Fittings.TryGetValue(pair.Key,out var f) && PadWork.At(pair.Value.In(f,at)) is >=0 and int plate && pair.Value.Has(plate)) return pair.Value.Face(f,at);
            return Under(site,new Vector3(at.x,0,at.y),out float y)?y:otherwise;
        }

        void Robots(View v,float dt)
        {
            var site=v.Site;
            if(site.Crews.Count+site.Pads.Count==0) { v.Yard?.Dispose(); v.Yard=null; return; }
            if(!(v.Distance<Working || Host && Attended(site) || v.Awake) || Host && !v.Awake && v.Unsafe) return;
            dt=Min(dt,.1f);
            if(site.Crews.Count>0)
            {
                Watchful(v);
                Builders(v,dt,false);
            }
            foreach(var crew in site.Crews.Values) Remind(site,crew);
            if(v.Awake && v.Root) Show(v,dt);
        }

        void Builders(View v,float dt,bool away)
        {
            var site=v.Site;
            int stock=site.Stock;
            if(Host)
            {
                if(!away && site.Queued!=null && (site.Rest-=dt)<=0) HomeLedger.Claim(site,this);
                // A later charger can pick up an earlier section. Settle all
                // assignments before anybody counts or takes the shared steel.
                foreach(var crew in site.Crews.Values)
                    if(site.Fittings.TryGetValue(crew.Id,out var bay)) Assign(v,crew,bay,dt,away);
                if(!away && (site.Ships.Count>0 || site.Has(HomeKind.Greenhouse))) Shipyard(v);
                if(!away) Ledger.Unload(site,this);
                int plates=away && !Ledger.Creative?site.Stock/(int)PadWork.PlateKg:Ledger.Plates(site,this);
                foreach(var crew in site.Crews.Values)
                    if(Job(site,crew,out _) is { Grading:false } pad) Stack(site,crew,pad,plates);
            }
            foreach(var crew in site.Crews.Values)
            {
                if(!site.Fittings.TryGetValue(crew.Id,out var charger)) continue;
                crew.Left+=dt;
                for(int i=0;i<crew.Units.Length;i++) Work(v,crew,charger,i,dt,away);
            }
            if(Host && site.Stock!=stock && game.Crew?.Active==true) game.Crew.Get<CrewHomes>().Racked(site);
        }

        // A paid ship needs no rack or pile. Let existing pad and frame jobs finish first.
        void Shipyard(View v)
        {
            var site=v.Site;
            foreach(var (id,f) in site.Fittings)
            {
                bool house=f.Kind==HomeKind.Greenhouse && f.State==Greenhouse.Frame;
                if(house && RobotCode.Extended(site)) continue;
                site.Ships.TryGetValue(id,out var order);
                if(!house && (order==null || !order.NeedsBuilder || !order.Supported(site,f))) continue;
                if(HomeShipOrder.Builder(site,id)!=null) continue;
                // Weld across the threshold, leaving the adjoining pad cells free.
                var offset=house?new Vector2(-.6f,-3-RobotModel.Ahead):new Vector2(RobotModel.Ahead,
                    RobotPlan.HullReverse(order.Stage)?11.4f:-11.4f);
                var start=new Vector2(f.Position.x,f.Position.z)+PadWork.Turned(offset,f.Yaw*HomeFitting.Turn);
                RobotCrew nearest=null;
                int index=0;
                float best=float.PositiveInfinity;
                foreach(var c in site.Crews.Values)
                {
                    if(c.Pad!=0 || c.Fitting || c.Left<2.6f || !site.Fittings.TryGetValue(c.Id,out var bay)) continue;
                    for(int i=0;i<c.Units.Length;i++)
                    {
                        var unit=c.Units[i];
                        if(unit.Out || unit.Laden || !unit.Stands || unit.Displaced || unit.Charge<RobotUnit.Ready) continue;
                        float distance=(RobotPlan.Bay(bay,i,RobotPlan.Front)-start).sqrMagnitude;
                        if(distance<best) (nearest,index,best)=(c,i,distance);
                    }
                }
                if(nearest==null) return;
                var charger=site.Fittings[nearest.Id];
                var u=nearest.Units[index];
                if(house)
                {
                    u.Begin(RobotTask.Greenhouse);
                    (u.Ship,u.Level,u.From,u.FromYaw)=(id,(byte)((f.Yaw+6)%24),RobotPlan.Bay(charger,index),charger.Yaw*HomeFitting.Turn);
                }
                else u.BeginHull(id,order.Stage,f.Yaw,RobotPlan.Bay(charger,index),charger.Yaw*HomeFitting.Turn);
                u.Way=Route(v,nearest.Id,u.From,RobotPlan.Bay(charger,index,RobotPlan.Front),start);
                u.Charging=u.Held=false;
                nearest.Left=0;
                nearest.Revision++;
                Touch();
            }
        }

        // Once, when the last crate is used up.
        void Remind(HomeSite site,RobotCrew crew)
        {
            if(Job(site,crew,out _) is not PadWork pad || pad.Full) return;
            if(pad.Pile[0]+pad.Pile[1]>0) { pad.Told=false; return; }
            if(pad.Told || pad.Count==0 || !crew.Idle || !MayBuild(game.FreightPeer,site.Owner)) return;
            pad.Told=true;
            int n=pad.Capacity-pad.Count;
            game.CrewNotice($"{(crew.Solo?"The robot waits":"The robots wait")} for {n} more crate{(n==1?"":"s")}");
        }

        bool CanSupply(int peer,int world,double east,double north)
        {
            if(!ShipNear(peer,world,east,north)) return false;
            if(peer==game.FreightPeer) return game.Crew?.Visiting!=true && game.Power.ServiceBudget>0;
            return game.Crew?.Pilot(peer) is CrewPilot pilot && pilot.Aboard==peer && pilot.Frame.Power>1;
        }

        internal static bool WiredCharger(HomeSite site,in HomeFitting charger,bool away)
        {
            var power=site.Power;
            return !power.Dark && (away?power.BankReady:power.Stored>.3 || power.Now.Sun+power.Now.Wind>.5) && Wired(site,charger);
        }

        internal static bool Wired(HomeSite site,in HomeFitting charger)
        {
            return site.Parts.Count>0 &&
                (site.Find(HomeKind.PowerPost,out var post) && (post.Position-charger.Position).magnitude<HomeLedger.Hose ||
                 site.Lead(charger.Position,out _)<=HomeLedger.Hose);
        }

        int Supply(HomeSite site,in HomeFitting charger,bool away)
        {
            if(WiredCharger(site,charger,away)) return RobotCrew.Home;
            if(away) return RobotCrew.None;
            site.Plan(charger.Position,out double e,out double n);
            if(CanSupply(site.Owner,site.Anchor.World,e,n)) return site.Owner;
            if(game.Crew?.Active==true) foreach(var pilot in game.Crew.Pilots) if(CanSupply(pilot.Peer,site.Anchor.World,e,n)) return pilot.Peer;
            return RobotCrew.None;
        }

        // Which pad is next and where the current comes from.
        void Assign(View v,RobotCrew crew,in HomeFitting charger,float dt,bool away)
        {
            var site=v.Site;
            if((crew.Asked-=dt)<=0 || away && crew.Source>=0 || crew.Source==RobotCrew.Home && site.Power.Dark)
            {
                crew.Asked=.5f;
                int source=Supply(site,charger,away);
                if(source!=crew.Source)
                {
                    foreach(var u in crew.Units) { u.Ticket=0; u.SocketSeconds=0; }
                    crew.Source=source;
                    crew.Revision++;
                }
            }
            var pad=Job(site,crew,out var spot);
            if(crew.Idle && (pad==null || pad.Full))
            {
                ushort next=0;
                foreach(var pair in site.Pads)
                {
                    if(pair.Value.Full || away && pair.Value.Grading || next!=0 && pair.Key>next || !site.Fittings.TryGetValue(pair.Key,out var f) || (f.Position-charger.Position).magnitude>HomeLedger.Hose) continue;
                    if(site.Available(crew,f)) next=pair.Key;
                }
                if(next!=crew.Pad)
                {
                    crew.Pad=next;
                    pad=Job(site,crew,out spot);
                    if(pad!=null)
                    {
                        Approach(v,crew,charger,spot,pad);
                        // The stacks press the grass down that they stand on.
                        if(!away) for(int i=0;i<18;i++) Flatten(site,crew,pad.Out(spot,RobotPlan.Stack(i/9)+new Vector2(i%3-1,i/3%3-1)*.6f),pad.Yaw(spot));
                    }
                    crew.Revision++;
                }
            }
        }

        static void Stack(HomeSite site,RobotCrew crew,PadWork pad,int plates)
        {
            Span<int> need=stackalloc int[2];
            for(int half=0;half<2;half++)
                for(int order=0;order<RobotPlan.Orders;order++)
                    if(pad.Needs(RobotPlan.Plate(half,order)) && !OnRack(crew,half,order)) need[half]++;
            int ready=Min(site.ForCrew(crew,plates),need[0]+need[1]);
            int left=Min(need[0],ready-Min(need[1],ready/2)), right=ready-left;
            if(pad.Pile[0]!=left || pad.Pile[1]!=right) { (pad.Pile[0],pad.Pile[1])=((byte)left,(byte)right); crew.Revision++; }
        }

        static bool OnRack(RobotCrew crew,int half,int order)
        {
            foreach(var u in crew.Units) if(u.Laden && u.Half==half && u.Order==order) return true;
            return false;
        }

        // The side of the pad that is nearest to the charger and has room, and who takes which half.
        void Approach(View v,RobotCrew crew,in HomeFitting charger,in HomeFitting spot,PadWork pad)
        {
            var from=new Vector2(charger.Position.x,charger.Position.z);
            if(!pad.Sided)
            {
                float best=float.PositiveInfinity;
                byte chosen=0;
                for(byte side=0;side<4;side++)
                {
                    if(pad.Shape==PadWork.Edge && side%2!=0) continue;
                    pad.Side=side;
                    float cost=(pad.Out(spot,new Vector2(0,RobotPlan.Apron))-from).magnitude;
                    foreach(var other in v.Site.Crews.Values)
                        if(other!=crew && RobotPlan.AcrossBay(v.Site.Fittings[other.Id],spot,pad)) cost+=500;
                    for(int half=0;half<2;half++)
                        foreach(var place in new[]{RobotPlan.Stack(half),RobotPlan.Stand(half),new Vector2(RobotPlan.Hand(half)*RobotPlan.Inner,RobotPlan.Apron)})
                            if(!Room(v,pad.Out(spot,place),pad.Yaw(spot))) cost+=60;
                    if(cost>=best) continue;
                    (best,chosen)=(cost,side);
                }
                pad.Side=chosen;
            }
            Vector2 a=RobotPlan.Bay(charger,0,RobotPlan.Front), b=RobotPlan.Bay(charger,1,RobotPlan.Front), left=pad.Out(spot,RobotPlan.Stand(0)), right=pad.Out(spot,RobotPlan.Stand(1));
            float Way(int half) => (a-(half==0?left:right)).magnitude+(crew.Solo?0:(b-(half==0?right:left)).magnitude);
            int first=Way(0)<=Way(1)?0:1;
            crew.Units[0].Half=(byte)first;
            if(crew.Mate(0) is RobotUnit mate) mate.Half=(byte)(1-first);
        }

        bool Room(View v,Vector2 at,float yaw)
        {
            var site=v.Site;
            if(!Under(site,new Vector3(at.x,0,at.y),out float y) || y+site.Anchor.Level<.2f) return false;
            foreach(var f in site.Fittings.Values)
            {
                if(f.Mount!=HomeMount.Ground) continue;
                var bulk=HomeShape.Bulk(f);
                if(RobotWay.Off(at,new Vector2(f.Position.x,f.Position.z),f.Yaw*HomeFitting.Turn,new Vector2(bulk.x,bulk.z))<(f.Kind==HomeKind.Pad?.1f:.9f)) return false;
            }
            foreach(var part in site.Parts.Values)
            {
                if(HomeShape.Slot(part.Key)!=HomeShape.Floor) continue;
                var c=HomeShape.Centre(part.Key);
                if(c.y-y<1.6f && RobotWay.Off(at,new Vector2(c.x,c.z),0,Vector2.one*1.5f)<.9f) return false;
            }
            site.Plan(new Vector3(at.x,0,at.y),out double e,out double n);
            return !v.Awake || !OceanWorld.OverlapsRock(e,n,.8f) && !Solidly(v,new Vector3(at.x,y,at.y),yaw,new Vector3(.8f,.45f,.8f),false,out _);
        }

        static int Wanted(PadWork pad,int half)
        {
            for(int order=0;order<RobotPlan.Orders;order++) if(pad.Needs(RobotPlan.Plate(half,order))) return order;
            return -1;
        }

        void Work(View v,RobotCrew crew,in HomeFitting charger,int i,float dt,bool away)
        {
            var site=v.Site;
            var u=crew.Units[i];
            var pad=Job(site,crew,out var spot);
            if(!u.Compiled) RobotPlan.Compile(u,i,charger,spot,pad);
            crew.Stand(i,charger);
            float ground=Host && !away?Floor(site,crew.At[i],charger.Position.y):0;
            if(Host && !away && u.Stands && Shove(v,crew,i,ground)) return;
            bool recovering=!u.Stands || u.Displaced;
            if(u.Charging && recovering) { u.Charging=false; if(Host) crew.Revision++; }
            if(u.Charge<=0 && (u.Out || recovering) && !(u.Rising && u.Falls==0))
            {
                if(!u.Stands && !u.Rising) u.Down=Min(2.2f,u.Down+dt);
                if(Host && (!u.Help || u.Rising))
                {
                    if(u.Rising) (u.Rising,u.Down)=(false,2.2f);
                    u.Help=true;
                    crew.Revision++;
                }
                u.Pace=0;
                return;
            }
            if(away && (u.Task==RobotTask.Blade || pad?.Grading==true)) return;
            if(recovering)
            {
                if(!away)
                {
                    if(!u.Stands) Lie(v,crew,i,ground,dt);
                    else Rejoin(v,crew,charger,i,dt);
                }
                return;
            }
            if(u.Falls>0 && (u.Down+=dt)>24) (u.Falls,u.Down)=(0,0);
            if(!u.Out)
            {
                if(!Host) return;
                bool charging=crew.Source!=RobotCrew.None && u.Charge<(u.Charging?1:.985f);
                if(charging!=u.Charging) { u.Charging=charging; crew.Revision++; }
                if(charging && !away && crew.Source>=0)
                {
                    site.Plan(charger.Position,out double east,out double north);
                    if(!CanSupply(crew.Source,site.Anchor.World,east,north)) crew.Asked=0;
                    else if(crew.Source==game.FreightPeer) crew.Deliver(u,game.Power.Give(u.Demand(dt)));
                    else game.Crew.Get<CrewHomes>().RequestCharge(site,crew,i,dt);
                }
                bool help=crew.Source==RobotCrew.None && u.Charge<RobotUnit.Ready;
                if(help!=u.Help) { u.Help=help; crew.Revision++; }
                if(pad?.Grading==true) { Grade(v,crew,charger,i,spot,pad,dt); return; }
                // Alone it lays both halves, one after the other.
                if(crew.Solo && pad!=null && pad.Pile[u.Half]==0 && pad.Pile[1-u.Half]>0) { u.Half=(byte)(1-u.Half); crew.Revision++; }
                if(pad==null || pad.Full || pad.Pile[u.Half]==0 || Wanted(pad,u.Half)<0 || u.Charge<(crew.Source==RobotCrew.None?RobotUnit.Low*1.5f:RobotUnit.Ready) || crew.Left<2.6f) return;
                // The other one is still rolling past the bay.
                var gone=crew.Mate(i);
                if(gone?.Out==true && gone.Task!=RobotTask.Plate && RobotWay.Gap(crew.At[1-i],RobotPlan.Bay(charger,i),RobotPlan.Bay(charger,i,RobotPlan.Front+.9f))<1.5f) return;
                Send(v,crew,charger,i,RobotTask.Out,RobotPlan.Bay(charger,i),charger.Yaw*HomeFitting.Turn,spot,pad);
                crew.Left=0;
                return;
            }
            bool keel=u.Task is RobotTask.Keel or RobotTask.Greenhouse;
            if(keel)
            {
                ushort id=u.Ship;
                bool house=u.Task==RobotTask.Greenhouse;
                site.Fittings.TryGetValue(id,out var fitting);
                site.Ships.TryGetValue(id,out var order);
                bool ordered=house?fitting.Kind==HomeKind.Greenhouse && fitting.State==Greenhouse.Frame:
                    order!=null && order.NeedsBuilder && order.Stage==u.HullStage;
                if(!ordered && !Host || ordered && !house && !order.Supported(site,fitting)) { u.Pace=0; return; }
                if(ordered && house && u.Leg>=u.Legs.Count && Trodden(site,fitting)) { u.Pace=0; return; }
                if(Host && (!ordered || u.Leg>=u.Legs.Count))
                {
                    u.Held=false;
                    if(ordered && !house && order.Stage<HomeShipOrder.Step.HalfSkin && u.Charge>=RobotPlan.HullReserve)
                    {
                        // Reverse at the last joint. Keep this builder and reset only its trip.
                        u.BeginHull(id,order.Stage+1,fitting.Yaw,crew.At[i]-u.Slip,crew.Yaw[i]);
                        u.Way=new[]{u.From};
                        crew.Revision++;
                    }
                    else Send(v,crew,charger,i,RobotTask.Home,crew.At[i]-u.Slip,crew.Yaw[i],spot,null);
                    if(ordered && house) Ledger.FinishGreenhouse(site,fitting);
                    else if(ordered) Ledger.FinishHullStage(site,id);
                    return;
                }
            }
            // Its pad has been taken up under its tracks.
            if(Host && !keel && pad==null && u.Task is not (RobotTask.Home or RobotTask.Frame)) { Send(v,crew,charger,i,RobotTask.Home,crew.At[i],crew.Yaw[i],spot,null); return; }
            if(Host && u.Task==RobotTask.Blade && u.Litres==0 && u.Push is { Done:true,Fresh:true,Volume:>0 })
            {
                u.Litres=(byte)RoundToInt(u.Push.Volume*1000);
                crew.Revision++;
            }
            // A second pilot can dig anywhere along the route. Let them
            // step clear, then withdraw before making an empty push.
            if(Host && u.Task==RobotTask.Blade && !u.Held && u.Push is { Done:true } push &&
                (!push.Fresh || push.Volume<=0) && BladeClear(v,crew,i,spot))
            {
                if(push.Fresh) Stage(v.Site,crew,spot,pad,PadWork.ByHand);
                Send(v,crew,charger,i,RobotTask.Home,crew.At[i]-u.Slip,crew.Yaw[i],spot,pad);
                return;
            }
            bool frame=u.Task==RobotTask.Frame;
            if(u.Leg>=u.Legs.Count)
            {
                if(Host && frame)
                {
                    if(!FrameClear(site,u.Frame))
                    {
                        if(!u.Held) { u.Held=true; crew.Revision++; }
                        return;
                    }
                    u.Held=false;
                    var part=u.Frame;
                    Send(v,crew,charger,i,RobotTask.Home,crew.At[i]-u.Slip,crew.Yaw[i],spot,null);
                    Ledger.FinishFrame(site,part);
                }
                else if(Host) Next(v,crew,charger,i,spot,pad);
                return;
            }
            var leg=u.Legs[u.Leg];
            if(!frame && !keel && leg.Kind==RobotLeg.Sort.Weld && u.Time<=0 && (pad==null || !RobotPlan.Joins(pad,leg.Seam))) { u.Leg++; return; }
            var other=crew.Mate(i);
            bool gated=leg.Gate && u.Time<=0 && other!=null && Between(other);
            if(Host && (u.Since-=dt)<=0)
            {
                u.Since=.1f;
                var way=u.Way;
                Look(v,crew,charger,i,leg,ground,spot,pad);
                if(way!=u.Way || !u.Compiled || !u.Out || u.Leg>=u.Legs.Count) return;
            }
            // The ground worker can take longer than the drive out. Guests
            // wait for the measured load too. Continue may precede that reply.
            if(u.Task==RobotTask.Blade && u.Litres==0 && (leg.Kind==RobotLeg.Sort.Blade || leg.Push))
            {
                if(Host && u.Push==null && GroundReady && BladeClear(v,crew,i,spot))
                {
                    if(SameRun(v,u,spot,pad,out var low,out var high))
                        u.Push=new BladePush(site,high,low,pad.Partner!=0 || pad.Shape==PadWork.Edge);
                    else Send(v,crew,charger,i,RobotTask.Home,crew.At[i]-u.Slip,crew.Yaw[i],spot,pad);
                }
                return;
            }
            u.Waits=gated || u.Held?u.Waits+dt:0;
            u.Pace=MoveTowards(u.Pace,gated || u.Held?0:1,dt*3);
            if(Host && !away && leg.Kind==RobotLeg.Sort.Move)
            {
                Flatten(site,crew,crew.At[i],crew.Yaw[i]);
                if(leg.Push && u.Litres>0 && !u.Held)
                    Flatten(site,crew,crew.At[i]+RobotPlan.Course(crew.Yaw[i])*(BladePush.Reach+.23f),crew.Yaw[i]);
            }
            if(gated) { u.Pace=0; return; }
            if((frame || keel) && u.Held) { u.Pace=0; return; }
            u.Advance(leg,dt,out float before,out float share);
            // Guests can run ahead of a receipt. Only the host transfers a
            // plate between the pile, the rack and the finished pad.
            if(Host && !keel && leg.Kind==RobotLeg.Sort.Take && before<RobotModel.Lifted && share>=RobotModel.Lifted && !u.Laden)
            {
                // Frame stock was reserved in full when the player ordered it.
                if(!frame)
                {
                    if(pad==null || pad.Pile[u.Half]==0 || !Ledger.Fetch(site,this)) { Send(v,crew,charger,i,RobotTask.Home,crew.At[i],crew.Yaw[i],spot,pad); return; }
                    pad.Pile[u.Half]--;
                    pad.Sided=true;
                }
                u.Laden=true;
                Touch();
                crew.Revision++;
            }
            if(Host && !keel && leg.Kind==RobotLeg.Sort.Lay && before<RobotModel.Laid && share>=RobotModel.Laid && u.Laden)
            {
                u.Laden=false;
                if(!frame) Ledger.Lay(site,crew.Pad,leg.Plate);
                crew.Revision++;
            }
            if(u.Time<leg.Seconds) return;
            if(leg.Kind==RobotLeg.Sort.Weld && pad!=null) pad.Seams|=1u<<leg.Seam;
            u.NextLeg(leg);
        }

        FloraField grass;
        // Its belts press down what grows there, once for each spot. The others hear of it like of a trike's ruts.
        void Flatten(HomeSite site,RobotCrew crew,Vector2 at,float yaw)
        {
            if(!crew.Trodden.Add((RoundToInt(at.x*2),RoundToInt(at.y*2)))) return;
            site.Plan(new Vector3(at.x,0,at.y),out double e,out double n);
            if(!grass) grass=game.weather.GetComponent<FloraField>();
            if(grass) grass.Belt(e,n,yaw+site.Anchor.Heading);
        }

        // From the gate until it is back in front of its own stack.
        static bool Between(RobotUnit u)
        {
            if(u.Task!=RobotTask.Plate) return false;
            int gate=u.Legs.FindIndex(l=>l.Gate);
            return gate>=0 && (u.Leg>gate || u.Leg==gate && u.Time>0) && u.Leg<u.Legs.Count;
        }

        // Host. The task is done, and this is the next one.
        void Next(View v,RobotCrew crew,in HomeFitting charger,int i,in HomeFitting spot,PadWork pad)
        {
            var u=crew.Units[i];
            var other=crew.Mate(i);
            if(u.Task==RobotTask.Blade) { Spread(v,crew,charger,i,spot,pad); return; }
            if(u.Task==RobotTask.Home)
            {
                u.Begin(RobotTask.Parked);
                crew.Revision++;
                Touch();
                return;
            }
            bool fit=u.Charge>RobotUnit.Low, open=pad!=null && !pad.Full;
            if(fit && open && Wanted(pad,u.Half) is >=0 and int order && pad.Pile[u.Half]>0)
            {
                u.Begin(RobotTask.Plate);
                (u.Order,u.Level)=((byte)order,pad.Pile[u.Half]);
                (u.From,u.FromYaw)=(crew.At[i]-u.Slip,crew.Yaw[i]);
                crew.Revision++;
                return;
            }
            // The other one lies on its side or is empty, so this one does its half too.
            if(fit && open && Wanted(pad,1-u.Half)>=0 && pad.Pile[1-u.Half]>0 &&
                (other==null || (!other.Stands || other.Help || !other.Out && other.Charge<RobotUnit.Ready) && !Between(other)))
            {
                u.Half=(byte)(1-u.Half);
                if(other!=null) other.Half=(byte)(1-u.Half);
                Send(v,crew,charger,i,RobotTask.Out,crew.At[i]-u.Slip,crew.Yaw[i],spot,pad);
                return;
            }
            bool cheer=pad!=null && Wanted(pad,u.Half)<0;
            Send(v,crew,charger,i,RobotTask.Home,crew.At[i]-u.Slip,crew.Yaw[i],spot,pad);
            u.Cheer=cheer;
        }

        // Host. On its way, from where it stands.
        void Send(View v,RobotCrew crew,in HomeFitting charger,int i,RobotTask task,Vector2 from,float yaw,in HomeFitting spot,PadWork pad)
        {
            var u=crew.Units[i];
            bool rolls=!u.Out;
            u.Begin(task);
            (u.From,u.FromYaw,u.Charging)=(from,yaw,false);
            var front=RobotPlan.Bay(charger,i,RobotPlan.Front);
            u.Way=task==RobotTask.Home || pad==null?Route(v,crew.Id,from,null,front):Route(v,crew.Id,from,rolls?front:null,pad.Out(spot,RobotPlan.Stand(u.Half)));
            // A plate that finds no place any more goes back to the crates.
            if(task==RobotTask.Home && u.Laden) { u.Laden=false; Ledger.Bring(v.Site,this,1); }
            crew.Revision++;
        }

        // The tube wall is terrain, so Solidly ignores it. The floor can
        // jump from the sill to the roof within the length of a track.
        bool TubeStep(HomeSite site,Vector2 at,Vector2 way,float left)
        {
            if(!LavaTubes.Grow(site.Anchor.World)) return false;
            site.Plan(new(at.x,0,at.y),out double east,out double north);
            // Half a crawler plus room to brake between looks.
            float reach=Min(left,1.2f);
            if(!LavaTubes.Around(site.Anchor.World,east,north,reach).active) return false;
            float last=Floor(site,at,float.NaN);
            for(int i=1;i<=4;i++)
            {
                float y=Floor(site,at+way*(reach*i/4),float.NaN);
                if(!(Abs(y-last)<=.35f)) return true;
                last=y;
            }
            return false;
        }

        // Host. Ten times a second: is anybody or anything in the way of the next metre?
        void Look(View v,RobotCrew crew,in HomeFitting charger,int i,in RobotLeg leg,float ground,in HomeFitting spot,PadWork pad)
        {
            var u=crew.Units[i];
            var at=crew.At[i];
            float share=leg.Seconds>0?u.Time/leg.Seconds:1;
            bool person=false, thing=false, peer=false;
            var way=(leg.To-leg.From).normalized;
            foreach(var p in people)
            {
                if(p.y-ground is <-1.6f or >2) continue;
                var q=new Vector2(p.x,p.z);
                person|=leg.Kind switch
                {
                    RobotLeg.Sort.Move=>RobotWay.Gap(q,at,at+way*Min(1.9f,(leg.To-at).magnitude+.9f))<.85f && Vector2.Dot(q-at,way)>-.3f,
                    RobotLeg.Sort.Turn=>(q-at).magnitude<(u.Laden?1.6f:1.15f),
                    RobotLeg.Sort.Take or RobotLeg.Sort.Lay=>share<.72f && RobotWay.Off(q,leg.Target,spot.Yaw*HomeFitting.Turn,Vector2.one*.75f)<.35f || share<.1f && (q-at).magnitude<.95f,
                    RobotLeg.Sort.Weld=>share<.1f && (q-leg.Target).magnitude<.6f,
                    _=>false
                };
            }
            // A vehicle or a case that stands where the plate goes.
            if(leg.Kind is RobotLeg.Sort.Lay && share<.1f && !person)
                thing=Solidly(v,new Vector3(leg.Target.x,ground,leg.Target.y),spot.Yaw*HomeFitting.Turn,new Vector3(.7f,.25f,.7f),true,out _);
            if(leg.Kind==RobotLeg.Sort.Move && !person)
            {
                float left=(leg.To-at).magnitude;
                if(left>.1f)
                {
                    var probe=at+way*(.80f+.5f*Min(.7f,left));
                    // A legal strip can rise more than .30 m above the approach.
                    // Its own laid plates support the tracks through the work lane.
                    ushort floor=u.Task==RobotTask.Plate?crew.Pad:(ushort)0;
                    var halfSize=new Vector3(RobotModel.Size.x*.5f,.31f,.5f*Min(.7f,left));
                    thing=Solidly(v,new Vector3(probe.x,ground,probe.y),RobotPlan.Bearing(way),halfSize,true,out _,floor,(crew.Id,i));
                }
                if(!thing) thing=TubeStep(v.Site,at,way,left);
                foreach(var (wheel,yaw,half,_) in wheels)
                    for(float d=.6f;d<Min(2.6f,left+1.3f) && wheel.y-ground is >-1.5f and <2;d+=.5f)
                        thing|=RobotWay.Off(at+way*d,new Vector2(wheel.x,wheel.z),yaw,half)<.55f && Vector2.Dot(new Vector2(wheel.x,wheel.z)-at,way)>0;
                peer=Companion(crew,i,way,left);
                thing|=peer;
                // Pairs from different bays can share an approach. Leave
                // room to brake, then use the ordinary detour if both stop.
                foreach(var other in v.Site.Crews.Values)
                {
                    if(other==crew) continue;
                    foreach(var there in other.At)
                    {
                        var to=there-at;
                        if(to.sqrMagnitude>10 || Vector2.Dot(to,way)<=.02f) continue;
                        if(RobotWay.Gap(there,at,at+way*Min(left,1))<RobotWay.Passing) thing=true;
                    }
                }
            }
            if(u.Task==RobotTask.Blade && (pad is { Partner:>0 } or { Shape:PadWork.Edge } || leg.Kind==RobotLeg.Sort.Blade || leg.Push))
                thing|=!BladeClear(v,crew,i,spot);
            // A fresh order can leave beside a returning builder, but
            // turning to take steel needs more room than the straight lane.
            if(u.Task==RobotTask.Frame && u.Leg==1 && leg.Kind==RobotLeg.Sort.Turn &&
                crew.Mate(i) is { Task:RobotTask.Home } back && back.Leg==back.Legs.Count-1 &&
                (crew.At[1-i]-at).sqrMagnitude<RobotWay.Passing*RobotWay.Passing)
                thing=true;
            if(u.Task==RobotTask.Frame && leg.Kind==RobotLeg.Sort.Weld) thing|=!FrameClear(v.Site,u.Frame);
            bool held=person || thing;
            if(held!=u.Held) { u.Held=held; crew.Revision++; }
            if(!held) { u.Retry=0; if(u.Help) { u.Help=false; crew.Revision++; } return; }
            if(peer && u.Task==RobotTask.Frame && u.Waits>=u.Retry && PassWithLoad(v,crew,charger,i,leg)) return;
            if(thing && u.Waits>=u.Retry && (u.Task==RobotTask.Out || u.Task==RobotTask.Home && u.Leg<u.Legs.Count-1))
            {
                var goal=u.Task==RobotTask.Home || pad==null?RobotPlan.Bay(charger,i,RobotPlan.Front):pad.Out(spot,RobotPlan.Stand(u.Half));
                if(Detour(v,crew,i,goal,peer)) return;
            }
            if(thing && u.Waits>12 && !u.Help) { u.Help=true; crew.Revision++; }
        }

        // The paired plate lanes have their own gate. Elsewhere leave both
        // bodies room to brake and turn, except when backing straight in.
        static bool Companion(RobotCrew crew,int i,Vector2 way,float left)
        {
            var u=crew.Units[i];
            var other=crew.Mate(i);
            if(other==null || u.Task==RobotTask.Plate && other.Task==RobotTask.Plate) return false;
            var at=crew.At[i];
            var beside=crew.At[1-i];
            float ahead=Vector2.Dot(beside-at,way);
            bool returning=u.Task==RobotTask.Home && other.Task==RobotTask.Home;
            // The bays fit parked tracks but not simultaneous turns to load or dock.
            bool leaving=u.Task==RobotTask.Frame && other.Task==RobotTask.Frame && u.Leg==0 && other.Leg==0;
            if(ahead<=.02f && !((returning || leaving) && i==1 && ahead>=-.02f && Vector2.Dot(way,other.Driving)>.9f)) return false;
            // A new frame can be ordered during the last reverse. Let the
            // returning robot finish beside the straight departure lane.
            bool docking=u.Task==RobotTask.Home && u.Leg==u.Legs.Count-1;
            // A recall before leaving the bay retraces the straight exit
            // before reversing. The other robot can dock in its own lane.
            bool retracing=returning && other.Leg==other.Legs.Count-2 && other.Stands &&
                !other.Displaced && Vector2.Dot(way,other.Driving)<-.999f;
            bool parallel=!other.Out || docking && (returning && other.Leg==other.Legs.Count-1 ||
                retracing || other.Task==RobotTask.Frame && other.Leg==0);
            return RobotWay.Gap(beside,at,at+way*Min(left,1.1f))<(parallel?1.05f:RobotWay.Passing);
        }

        // A loaded builder can meet its partner coming back for another skin
        // or withdrawing after the weld. Keep the pickup and the paid frame.
        bool PassWithLoad(View v,RobotCrew crew,in HomeFitting bay,int i,in RobotLeg leg)
        {
            var u=crew.Units[i];
            var other=crew.Mate(i);
            if(other==null || !u.Laden || u.Waits<1 || !other.Held || other.Laden ||
                other.Task is not (RobotTask.Frame or RobotTask.Home)) return false;
            u.Retry=u.Waits+3.5f;

            // Keep the first part of a new move long enough to compile as a
            // leg. Its first ten centimetres still use the same acceleration.
            var at=crew.At[i];
            bool starting=(at-leg.From).sqrMagnitude<.01f;
            if(starting) at=Vector2.MoveTowards(leg.From,leg.To,.25f);
            if(!ways.Find(at,u.Way[^1],p=>Passes(v,p,crew.Id),turns,crew.At[1-i])) return false;
            if(turns.Count==1 && (turns[0]-leg.To).sqrMagnitude<.0001f) return false;

            int take=u.Legs.FindLastIndex(u.Leg,l=>l.Kind==RobotLeg.Sort.Take);
            if(take<0) return false;
            int load=u.Legs[take].Plate;
            turns.Insert(0,at);
            for(int j=u.Leg-1;j>take;j--)
                if(u.Legs[j].Kind==RobotLeg.Sort.Move) turns.Insert(0,u.Legs[j].To);
            if(turns.Count>RobotWay.Most) return false;

            // FrameTrip also reverses this path between loads. Locate the
            // same pickup in the rebuilt timetable before moving the clock.
            var previous=u.Way;
            u.Way=turns.ToArray();
            RobotPlan.Compile(u,i,bay,default,null);
            int start=u.Legs.FindIndex(l=>l.Kind==RobotLeg.Sort.Take && l.Plate==load);
            for(int j=start+1;start>=0 && j<u.Legs.Count && u.Legs[j].Kind!=RobotLeg.Sort.Lay;j++)
            {
                var step=u.Legs[j];
                if(step.Kind!=RobotLeg.Sort.Move || (step.To-at).sqrMagnitude>.0001f ||
                    (step.From-leg.From).sqrMagnitude>.0001f) continue;
                u.Leg=(byte)(starting?j:j+1);
                if(!starting) u.Time=0;
                u.Held=u.Help=false;
                u.Waits=u.Retry=u.Pace=u.Since=0;
                crew.Revision++;
                return true;
            }
            u.Way=previous;
            RobotPlan.Compile(u,i,bay,default,null);
            return false;
        }

        // Host only. Let the second builder try first, then the first if
        // both still stand. Neither should chase a moving detour.
        bool Detour(View v,RobotCrew crew,int i,Vector2 goal,bool peer)
        {
            var u=crew.Units[i];
            var other=crew.Mate(i);
            bool mobile=other!=null && other.Out && other.Charge>0 && other.Stands;
            if(peer && mobile && !other.Held) return false;
            if(u.Waits<(peer?(i==1?.5f:1f):3.5f)) return false;
            u.Retry=u.Waits+3.5f;
            var at=crew.At[i];
            Vector2? beside=other==null?null:crew.At[1-i];
            RobotWay.Free free=p=>Passes(v,p,crew.Id);
            if(!ways.Find(at,goal,free,turns,beside))
            {
                if(!peer || !mobile || other.Task is not (RobotTask.Out or RobotTask.Home) ||
                    Vector2.Dot(u.Driving,other.Driving)>=-.5f || !ways.PullOver(at,goal,beside.Value,u.Driving,free,turns)) return false;
            }
            // Keep the order, load and charge. Only the host-authored
            // route changes, in the same corners used by saves and guests.
            u.Begin(u.Task);
            (u.From,u.FromYaw,u.Way,u.Held)=(at-u.Slip,crew.Yaw[i],turns.ToArray(),false);
            crew.Revision++;
            return true;
        }

        // From the middle line of a robot, nose to tail, to the hull of a vehicle.
        static float Beside(RobotCrew crew,int i,Vector3 wheel,float yaw,Vector2 half)
        {
            float best=float.PositiveInfinity;
            var axis=RobotPlan.Course(crew.Yaw[i]);
            for(int k=-1;k<2;k++) best=Min(best,RobotWay.Off(crew.At[i]+axis*(.5f*k),new Vector2(wheel.x,wheel.z),yaw,half));
            return best;
        }

        // A driver can already have stopped or bounced off the builder by the time
        // the yard ticks. Keep the strongest closing speed of the drive substeps.
        internal void Bump(Collider other,Vector3 centre,Quaternion turn,Vector3 half,Vector3 velocity)
        {
            if(Host && Robotic(other,out var v,out var which) && v!=null && v.Site.Crews.TryGetValue(which.charger,out var crew))
                Contact(v,crew,which.robot,other,centre,turn,half,velocity);
        }

        // A crew mate's vehicle has no local driver. Check its swept shape and
        // the sections of each ship against the same box that the driver meets.
        void Brush(View v,Vector3 centre,Quaternion turn,Vector3 half,Vector3 velocity)
        {
            if(!Host || v.Yard==null || velocity.sqrMagnitude<.0001f) return;
            float reach=half.magnitude+1.25f;
            foreach(var pair in v.Yard.Solid)
            {
                if(!v.Site.Crews.TryGetValue(pair.Key,out var crew)) continue;
                for(int i=0;i<Min(crew.Units.Length,pair.Value.Length);i++)
                {
                    var body=pair.Value[i];
                    if(body && body.enabled && (body.transform.position-centre).sqrMagnitude<=reach*reach)
                        Contact(v,crew,i,body,centre,turn,half,velocity);
                }
            }
        }

        BoxCollider bumper;
        void Contact(View v,RobotCrew crew,int i,Collider body,Vector3 centre,Quaternion turn,Vector3 half,Vector3 velocity)
        {
            if(!crew.Units[i].Stands) return;
            if(!bumper)
            {
                bumper=new GameObject("Builder clearance").AddComponent<BoxCollider>();
                bumper.transform.SetParent(Root,false);
                bumper.enabled=false;
            }
            bumper.size=half*2;
            if(!HullSweep.Inside(bumper,centre,turn,body,out var outward,out float depth)) return;
            float speed=-Vector3.Dot(velocity,outward);
            var n=v.Root.InverseTransformDirection(-outward);
            var push=new Vector2(n.x,n.z);
            if(speed<0 || push.sqrMagnitude<.01f || speed<.01f && depth<.001f) return;
            ref var hit=ref crew.Hit[i];
            if(speed>hit.speed || speed==hit.speed && depth>hit.depth)
                hit=(push.normalized,speed,depth/push.magnitude);
        }

        void HullContact(View v,ShipType ship,Vector3 deck,Quaternion turn,Vector3 velocity)
        {
            if(!Host || v.Yard==null || velocity.sqrMagnitude<.0001f) return;
            void Sections(ReadOnlySpan<Bounds> parts)
            {
                foreach(var b in parts)
                    if(b.extents.y>.03f) Brush(v,deck+turn*b.center,turn,b.extents,velocity);
            }
            Sections(ship==ShipType.Surveyor?HullSweep.Hull:ship.Form.Hull);
            Sections(ship==ShipType.Surveyor?HullSweep.Fairings:ship.Form.Fairings);
        }

        // A push follows the ground. Stop short of a drop or a second solid,
        // but let a builder already in contact move out of the first one.
        float Clearance(View v,RobotCrew crew,int i,float ground,Vector2 push,float far)
        {
            if(v.Yard==null || !v.Yard.Solid.TryGetValue(crew.Id,out var pair) || pair[i] is not BoxCollider body) return 0;
            v.Yard.Models.TryGetValue(crew.Id,out var robots);
            var pose=body.transform.rotation;
            var from=body.transform.position;
            var slip=crew.Units[i].Slip;
            float free=0;
            while(free<far)
            {
                float d=Min(free+.08f,far);
                var delta=Offset(slip+push*d)-slip;
                var at=crew.At[i]+delta;
                float y=Floor(v.Site,at,float.NaN);
                if(!float.IsFinite(y) || y+v.Site.Anchor.Level<.2f || Abs(y-ground)>.18f) break;
                var move=v.Root.TransformVector(new Vector3(delta.x,y-ground,delta.y));
                int count=Physics.OverlapBoxNonAlloc(from+move+pose*body.center,body.size*.5f,around,pose,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(count==around.Length) break;
                for(int k=0;k<count;k++)
                {
                    var other=around[k];
                    if(other==body || robots?[i].Arm(other)==true || other is MeshCollider && other.name=="Ocean island" || RobotYard.Floors.Contains(other)) continue;
                    if(HullSweep.Inside(body,from+move,pose,other,out _,out float after) &&
                        (!HullSweep.Inside(body,from,pose,other,out _,out float before) || after>=before)) return free;
                }
                free=d;
            }
            return free;
        }

        bool Shove(View v,RobotCrew crew,int i,float ground)
        {
            var u=crew.Units[i];
            var (push,speed,depth)=crew.Hit[i];
            crew.Hit[i]=default;
            bool blast=push==Vector2.zero;
            if(blast)
            {
                if(u.Falls>=3 || !Blown(v.Site,crew.At[i],ground)) return false;
                push=RobotPlan.Course(crew.Yaw[i]+90);
            }
            bool tip=blast || speed>=Rush;
            float far=blast?.15f:tip?.35f:Min(.35f,Max(depth+.025f,.04f+speed*.08f));
            far=Clearance(v,crew,i,ground,push,far);
            if(tip) Topple(crew,i,push,far);
            else if(!Displace(crew,i,push*far)) return false;
            return true;
        }

        // Check and apply the same offset, on the two centimetre grid of the crew record.
        static Vector2 Offset(Vector2 p) =>
            new Vector2(Clamp(RoundToInt(p.x*50),-120,120),Clamp(RoundToInt(p.y*50),-120,120))/50;

        static bool Displace(RobotCrew crew,int i,Vector2 delta)
        {
            if(delta==Vector2.zero) return false;
            var u=crew.Units[i];
            var next=Offset(u.Slip+delta);
            if(next==u.Slip) return false;
            crew.At[i]+=next-u.Slip;
            u.Slip=next;
            (u.Corner,u.Obstacle)=(null,null);
            (u.Pace,u.Charging)=(0,false);
            crew.Revision++;
            return true;
        }

        static void Topple(RobotCrew crew,int i,Vector2 push,float far)
        {
            var u=crew.Units[i];
            // Over the track on the far side.
            u.Fallen=Vector2.Dot(push,RobotPlan.Course(crew.Yaw[i]+90))>=0?90:-90;
            (u.Down,u.Rising,u.Pace,u.Charging)=(0,false,0,false);
            u.Falls++;
            if(!Displace(crew,i,push*far)) crew.Revision++;
        }

        // A recovery may start on a plate or on bare ground. Check both
        // tracks, including the far end of each, before moving the arm or body.
        string RecoveryBlock(View v,RobotCrew crew,int i,Vector2 at,float yaw,bool turning)
        {
            var site=v.Site;
            float y=Floor(site,at,float.NaN);
            if(!float.IsFinite(y) || y+site.Anchor.Level<.2f) return "No firm ground";
            bool Supported(Vector2 offset)
            {
                float h=Floor(site,at+PadWork.Turned(offset,yaw),float.NaN);
                return float.IsFinite(h) && h+site.Anchor.Level>=.2f && Abs(h-y)<=.3f;
            }
            for(int j=0;j<4;j++)
                if(!Supported(new(j<2?-.4f:.4f,j%2==0?-.6f:.6f))) return "No firm ground";
            var half=turning?Vector2.one*.9f:new Vector2(.48f,.76f);
            var u=crew.Units[i];
            if(!u.Stands)
            {
                var hand=RobotModel.Brace(u.Fallen);
                if(!Supported(new(hand.x,hand.z))) return "No firm ground";
                // Include the arm and the side it rolls through.
                float extend=(Abs(hand.x)-half.x)*.5f;
                at+=RobotPlan.Course(yaw+90)*(Sign(hand.x)*extend);
                half.x+=extend;
            }
            foreach(var p in people)
                if(Abs(p.y-y)<2 && RobotWay.Off(new(p.x,p.z),at,yaw,half)<.35f) return "Step clear";
            foreach(var (wheel,angle,size,_) in wheels)
                if(Abs(wheel.y-y)<2 && HomeShape.Crossed(at,yaw,half,new(wheel.x,wheel.z),angle,size)) return "Move the vehicle";
            foreach(var other in site.Crews.Values)
                for(int r=0;r<other.Units.Length;r++)
                    if((other!=crew || r!=i) && HomeShape.Crossed(at,yaw,half,other.At[r],other.Yaw[r],new(.475f,.76f))) return "Waiting for another robot";
            if(Solidly(v,new(at.x,y,at.y),yaw,new(half.x,.5f,half.y),true,out _,crew.Pad)) return "Path blocked";
            return null;
        }

        static void Halt(RobotCrew crew,RobotUnit u,string reason,bool aligning=false)
        {
            bool help=reason!=null, held=aligning || help;
            if(u.Held!=held || u.Help!=help) crew.Revision++;
            (u.Held,u.Help,u.Obstacle,u.Pace)=(held,help,reason,0);
        }

        // Keep the paid leg and its clock intact. Slip is the actual offset
        // sent to guests. Rejoin that leg (or the socket) under track power.
        void Rejoin(View v,RobotCrew crew,in HomeFitting charger,int i,float dt)
        {
            var u=crew.Units[i];
            u.Pace=0;
            if(!Host || !v.Awake || !v.Root) return;
            if(u.Obstacle!=null && (u.Since-=dt)>0) return;
            var at=crew.At[i];
            var goal=at-u.Slip;
            float home=crew.Yaw[i]-u.Steer;
            if(u.Corner==null && u.Slip!=Vector2.zero)
            {
                // Come back square to the contacts. Turning between two
                // occupied bays can catch the other robot's tracks.
                var target=goal;
                var right=RobotPlan.Course(home+90);
                float across=Vector2.Dot(u.Slip,right);
                bool side=Abs(across)>.001f;
                var socket=RobotPlan.Bay(charger,i);
                var gate=RobotPlan.Bay(charger,i,RobotPlan.Front);
                if(side && RobotWay.Gap(goal,socket,gate)<.02f && Abs(Vector2.Dot(gate-socket,right))<.01f)
                {
                    target=gate;
                    if(Abs(across)<.45f && Vector2.Dot(target-at,RobotPlan.Course(home))>.02f)
                    {
                        target+=right*across;
                        side=false;
                    }
                }
                bool Free(Vector2 p)
                {
                    var off=p-goal;
                    return Abs(off.x)<=2.4f && Abs(off.y)<=2.4f && RecoveryBlock(v,crew,i,p,home,side && p!=target && p!=at)==null;
                }
                var reason=RecoveryBlock(v,crew,i,at,crew.Yaw[i],false)??RecoveryBlock(v,crew,i,goal,home,false);
                if(reason!=null || !ways.Find(at,target,Free,turns,strict:true))
                {
                    Halt(crew,u,reason??"Path blocked");
                    u.Since=.5f;
                    return;
                }
                u.Corner=turns[0];
            }
            Vector2 move=(u.Corner??goal)-at;
            float steer=MoveTowardsAngle(u.Steer,RobotPlan.RecoveryTurn(move,home),RobotPlan.Spin*dt);
            bool turn=Abs(DeltaAngle(u.Steer,steer))>.05f;
            var next=turn?at:Vector2.MoveTowards(at,u.Corner??goal,RobotPlan.Laden*dt);
            var blocked=RecoveryBlock(v,crew,i,next,home+steer,false);
            if(blocked!=null)
            {
                Halt(crew,u,blocked);
                u.Corner=null;
                u.Since=.5f;
                return;
            }
            // The last centimetres round to zero on the wire. Hold the
            // guest's leg until the tracks line up with it again.
            Halt(crew,u,null,(next-goal).sqrMagnitude<.001f && steer!=0);
            u.Charge=Max(0,u.Charge-RobotUnit.DriveKW*dt/3600/RobotUnit.Room);
            (u.Steer,u.Slip)=(steer,next-goal);
            if(next==u.Corner) u.Corner=null;
            u.Since=0;
            if(!turn || !u.Displaced) crew.Revision++;
        }

        void Lie(View v,RobotCrew crew,int i,float ground,float dt)
        {
            var u=crew.Units[i];
            u.Corner=null;
            if(!u.Rising) u.Down+=dt;
            if(!v.Awake || !v.Root || !u.Rising && u.Down<2.2f) return;
            if(Host)
            {
                if(u.Obstacle!=null && (u.Since-=dt)>0) return;
                var reason=Blown(v.Site,crew.At[i],ground)?"Jet blast":RecoveryBlock(v,crew,i,crew.At[i],crew.Yaw[i],false);
                Halt(crew,u,reason);
                if(reason!=null) { u.Since=.5f; return; }
                if(!u.Rising) { crew.Raise(i,false); return; }
            }
            if(!u.Rising || u.Held) return;
            if(u.Falls!=0) u.Charge=Max(0,u.Charge-RobotUnit.ArmKW*dt/3600/RobotUnit.Room);
            if((u.Down+=dt)<RobotCrew.Rise(u)) return;
            (u.Fallen,u.Rising,u.Down,u.Since)=(0,false,0,0);
            if(Host) crew.Revision++;
        }

        // The robot that a collider belongs to.
        internal bool Robotic(Collider other,out View view,out (ushort charger,int robot) which)
        {
            foreach(var v in order)
                if(v.Yard!=null) foreach(var pair in v.Yard.Solid)
                    for(int i=0;i<pair.Value.Length;i++)
                        if(pair.Value[i]==other || v.Yard.Models.TryGetValue(pair.Key,out var models) && models[i].Arm(other))
                        {
                            (view,which)=(v,(pair.Key,i));
                            return true;
                        }
            (view,which)=(null,default);
            foreach(var v in order) if(v.Yard!=null && v.Yard.Piles.Contains(other)) return true;
            return false;
        }

        // What the eye on a robot reads, and whether a hand can do something.
        internal string About(View v,ushort charger,int robot,out bool lift)
        {
            lift=false;
            if(!v.Site.Crews.TryGetValue(charger,out var crew)) return null;
            var u=crew.Units[robot];
            string charge=$"{100*u.Charge:0}%";
            if(u.Obstacle!=null) return "Robot    "+u.Obstacle;
            if(!u.Stands)
            {
                lift=!u.Rising;
                return lift?"E   Set it on its tracks":"Robot    Gets up";
            }
            if((u.Out || u.Displaced) && u.Charge<=0) return "Robot    Battery empty";
            if(u.Displaced) return $"Robot    {charge}    "+(u.Help?"Path blocked":u.Out?"Returning to work":"Returning to charger");
            if(u.Help) return !u.Out?$"Robot    {charge}    No power at the charger":"Robot    Something stands in its way";
            if(u.Held && u.Waits>.6f) return $"Robot    {charge}    Waits until the way is clear";
            if(!u.Out) return u.Charging?$"Robot    {charge}    Charging":$"Robot    {charge}    "+Short(v.Site,crew);
            if(u.Task==RobotTask.Greenhouse) return $"Robot    {charge}    Greenhouse";
            if(u.Task==RobotTask.Keel) return $"Robot    {charge}    Dray hull";
            if(u.Task==RobotTask.Frame) return $"Robot    {charge}    {HomeShape.Name(u.Frame.Kind)}    {u.FrameWork}";
            return $"Robot    {charge}    "+(u.Task==RobotTask.Home?"On its way back":u.Task==RobotTask.Blade?"Levelling the pad":u.Laden?"Brings a plate":"At work");
        }

        static string Short(HomeSite site,RobotCrew crew) => crew.Pad!=0 && site.Pads.TryGetValue(crew.Pad,out var pad) && !pad.Full && pad.Pile[0]+pad.Pile[1]==0?
            pad.Grading?BladeNote(pad):$"Waits for {pad.Capacity-pad.Count} crates":"Ready";

        static string BladeNote(PadWork pad) => pad.Pass==PadWork.ByHand?"Finish the grade with the soil hose":"Grading    Keep the pad clear";

        internal string About(View v,in HomeFitting f)
        {
            var site=v.Site;
            if(f.Kind==HomeKind.Pad && site.Pads.TryGetValue(f.Id,out var pad))
            {
                if(pad.Full) return null;
                if(pad.Grading) return BladeNote(pad);
                bool served=false;
                foreach(var c in site.Crews.Values) served|=c.Pad==f.Id;
                int lacking=pad.Capacity-pad.Count-pad.Pile[0]-pad.Pile[1];
                foreach(var c in site.Crews.Values) if(c.Pad==f.Id) foreach(var u in c.Units) if(u.Laden) lacking--;
                return $"{pad.Count} of {pad.Capacity} plates{(!served?"    No robot here yet":lacking>0?$"    {lacking} crates missing":"")}";
            }
            if(f.Kind!=HomeKind.Charger || !site.Crews.TryGetValue(f.Id,out var crew)) return null;
            string from=crew.Source==RobotCrew.None?"No power. Needs a home with power or a ship within 60 m":crew.Source==RobotCrew.Home?"Power from the home":"Power from the ship";
            string charge=$"{100*crew.Units[0].Charge:0}%"+(crew.Mate(0) is RobotUnit mate?$"  {100*mate.Charge:0}%":"");
            return $"{charge}    {from}";
        }

        internal bool Right(View v,ushort charger,int robot)
        {
            var no=Submit(new HomeEdit { Action=HomeAction.Lift, Site=v.Site.Id, Revision=v.Site.Revision, Fitting=charger, Key=(ushort)robot });
            if(no!=HomeRefusal.None) game.CrewNotice(HomeLedger.Explain(no));
            return no==HomeRefusal.None;
        }
    }
}
