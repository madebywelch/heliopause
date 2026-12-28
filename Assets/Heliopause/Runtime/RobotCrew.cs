using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A charger and the two robots that belong to it. What they do is in their units,
    // where they are follows from that.
    internal sealed class RobotCrew
    {
        internal const int Many=2, None=-2, Home=-1; // Where the charger draws from. Zero and more is a ship.
        internal readonly ushort Id;
        internal ushort Pad;
        internal int Source=None;
        internal int Revision;                       // Rises with every word that the others need.
        internal readonly RobotUnit[] Units={ new(), new() };
        internal readonly Vector2[] At=new Vector2[Many];
        internal readonly float[] Yaw=new float[Many];
        internal readonly HashSet<(int,int)> Trodden=new();
        internal float Left=9, Asked;                // Seconds since one set out, and since the source was looked for.

        internal RobotCrew(ushort id) => Id=id;
        internal bool Fitting => Units[0].Task==RobotTask.Frame || Units[1].Task==RobotTask.Frame;
        internal bool Idle => !Units[0].Out && !Units[1].Out;
        internal int Drawing { get { int n=0; foreach(var u in Units) if(!u.Out && u.Charging) n++; return n; } }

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
            w.Write(Id); w.Write(Pad); w.Write(Source);
            foreach(var u in Units) u.Write(w);
            return bytes.ToArray();
        }
        internal static bool Read(BinaryReader r,out RobotCrew crew)
        {
            crew=new RobotCrew(r.ReadUInt16()) { Pad=r.ReadUInt16(), Source=r.ReadInt32() };
            if(crew.Id==0 || crew.Source<None) return false;
            foreach(var u in crew.Units) if(!u.Read(r)) return false;
            if(crew.Fitting && (crew.Pad!=0 || crew.Units[0].Out && crew.Units[1].Out)) return false;
            return true;
        }
        internal void Take(RobotCrew other)
        {
            (Pad,Source)=(other.Pad,other.Source);
            for(int i=0;i<Many;i++)
            {
                float pace=Units[i].Pace;
                Units[i]=other.Units[i];
                Units[i].Pace=pace;
            }
        }
    }

    internal static class RobotCode
    {
        // Pads and crews of a home, the same bytes in the save and on the wire.
        internal static byte[] Write(HomeSite site,Dictionary<ushort,int> seen=null)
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
            w.Write((byte)1);
            w.Write((byte)pads.Count);
            foreach(var pair in pads) { pair.Value.Write(one,pair.Key); w.Write(one); }
            w.Write((byte)crews.Count);
            foreach(var crew in crews.Values) w.Write(crew.Write());
            return bytes.ToArray();
        }

        // What does not fit the fittings of the home is left out and made anew.
        internal static bool Read(HomeSite site,byte[] bytes)
        {
            if(bytes==null || bytes.Length==0) return true;
            try
            {
                using var r=new BinaryReader(new MemoryStream(bytes,false));
                if(r.ReadByte()!=1) return false;
                for(int n=r.ReadByte();n>0;n--)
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
                for(int n=r.ReadByte();n>0;n--)
                {
                    if(!RobotCrew.Read(r,out var crew)) return false;
                    if(!site.Fittings.TryGetValue(crew.Id,out var f) || f.Kind!=HomeKind.Charger) continue;
                    foreach(var u in crew.Units)
                        if(u.Task==RobotTask.Frame && (!site.Parts.TryGetValue(u.Frame.Key,out var part) || !part.Alike(u.Frame))) return false;
                    if(site.Crews.TryGetValue(crew.Id,out var had)) had.Take(crew); else site.Crews[crew.Id]=crew;
                }
                return true;
            }
            catch(Exception e) when(e is EndOfStreamException or ArgumentException or IndexOutOfRangeException) { return false; }
        }
    }

    // Runs the robots of the homes near a pilot. The host decides, everybody else follows
    // the same timetable and is told when something has changed.
    internal sealed partial class HomeField
    {
        internal const float Blast=11, Rush=2;
        readonly Dictionary<(int peer,int serial),float> rush=new();
        readonly List<(Vector3 at,float yaw,Vector2 half,float speed)> wheels=new();
        readonly List<Vector3> people=new();

        PadWork Job(HomeSite site,RobotCrew crew,out HomeFitting spot)
        {
            spot=default;
            return crew.Pad!=0 && site.Pads.TryGetValue(crew.Pad,out var pad) && site.Fittings.TryGetValue(crew.Pad,out spot)?pad:null;
        }

        // Every pilot on foot or on a saddle, and every vehicle, in the axes of the home.
        void Watchful(HomeSite site,float dt)
        {
            people.Clear();
            wheels.Clear();
            if(game.Outside && Feet(game.FreightPeer,site,out var mine)) people.Add(mine);
            void Wheel(int peer,int serial,VehicleSpec spec,Vector3 world,Quaternion turned,float speed)
            {
                rush.TryGetValue((peer,serial),out float had);
                rush[(peer,serial)]=had=Max(Abs(speed),had-5*dt);
                var way=Into(site,world+turned*Vector3.forward)-Into(site,world);
                wheels.Add((Into(site,world+turned*new Vector3(spec.Shape.Center.x,0,spec.Shape.Center.z)),Atan2(way.x,way.z)*Rad2Deg,new Vector2(spec.Shape.Size.x,spec.Shape.Size.z)*.5f,had));
            }
            if(game.Crew?.Visiting!=true) foreach(var vehicle in game.Vehicles) if(vehicle.Available) Wheel(game.FreightPeer,vehicle.Serial,vehicle.Spec,vehicle.Root.position,vehicle.Root.rotation,vehicle.Speed);
            if(game.Crew?.Active!=true) return;
            var trikes=game.Crew.Get<CrewTrikes>();
            foreach(var pilot in game.Crew.Pilots)
            {
                if(pilot.Peer==game.FreightPeer) continue;
                if(pilot.Frame.Outside && Feet(pilot.Peer,site,out var feet)) people.Add(feet);
                if(!game.Crew.DeckPose(pilot.Peer,out var deck,out var turn)) continue;
                for(int serial=0;serial<2;serial++)
                    if(trikes?.TryPose(pilot.Peer,serial,out var pose)==true && !pose.Left) Wheel(pilot.Peer,serial,VehicleSpec.Of(pose.Kind),deck+turn*pose.Position,turn*pose.Rotation,pose.Speed);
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
                Watchful(site,dt);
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
                // A later charger can pick up an earlier section. Settle all
                // assignments before anybody counts or takes the shared steel.
                foreach(var crew in site.Crews.Values)
                    if(site.Fittings.TryGetValue(crew.Id,out var bay)) Assign(v,crew,bay,dt,away);
                if(!away) Ledger.Unload(site,this);
                int plates=away?site.Stock/(int)PadWork.PlateKg:Ledger.Plates(site,this);
                foreach(var crew in site.Crews.Values)
                    if(Job(site,crew,out _) is { Grading:false } pad) Stack(site,crew,pad,plates);
            }
            foreach(var crew in site.Crews.Values)
            {
                if(!site.Fittings.TryGetValue(crew.Id,out var charger)) continue;
                if(!away) Bill(site,crew,dt);
                crew.Left+=dt;
                for(int i=0;i<RobotCrew.Many;i++) Work(v,crew,charger,i,dt,away);
            }
            if(Host && site.Stock!=stock && game.Crew?.Active==true) game.Crew.Get<CrewHomes>().Racked(site);
        }

        // Once, when the last crate is used up.
        void Remind(HomeSite site,RobotCrew crew)
        {
            if(Job(site,crew,out _) is not PadWork pad || pad.Full) return;
            if(pad.Pile[0]+pad.Pile[1]>0) { pad.Told=false; return; }
            if(pad.Told || pad.Count==0 || !crew.Idle || !MayBuild(game.FreightPeer,site.Owner)) return;
            pad.Told=true;
            int n=pad.Capacity-pad.Count;
            game.CrewNotice($"The robots wait for {n} more crate{(n==1?"":"s")}");
        }

        // The ship that a charger hangs on pays for it on its own machine.
        void Bill(HomeSite site,RobotCrew crew,float dt)
        {
            if(crew.Source!=game.FreightPeer || crew.Drawing==0 || game.Crew?.Visiting==true) return;
            game.Power.Give(crew.Drawing*RobotUnit.FillKW*dt/3600);
        }

        int Supply(HomeSite site,in HomeFitting charger,bool away)
        {
            var power=site.Power;
            if(site.Parts.Count>0 && !power.Dark && (away?power.BankReady:power.Stored>.3 || power.Now.Sun+power.Now.Wind>.5) &&
                (site.Find(HomeKind.PowerPost,out var post) && (post.Position-charger.Position).magnitude<HomeLedger.Hose ||
                 site.Lead(charger.Position,out _)<=HomeLedger.Hose)) return RobotCrew.Home;
            if(away) return RobotCrew.None;
            site.Plan(charger.Position,out double e,out double n);
            if(ShipNear(site.Owner,site.Anchor.World,e,n)) return site.Owner;
            if(game.Crew?.Active==true) foreach(var pilot in game.Crew.Pilots) if(ShipNear(pilot.Peer,site.Anchor.World,e,n)) return pilot.Peer;
            return RobotCrew.None;
        }

        // Which pad is next and where the current comes from.
        void Assign(View v,RobotCrew crew,in HomeFitting charger,float dt,bool away)
        {
            var site=v.Site;
            if((crew.Asked-=dt)<=0 || away && crew.Source>=0)
            {
                crew.Asked=.5f;
                int source=Supply(site,charger,away);
                if(source!=crew.Source) { crew.Source=source; crew.Revision++; }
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
            float Way(int half) => (a-(half==0?left:right)).magnitude+(b-(half==0?right:left)).magnitude;
            int first=Way(0)<=Way(1)?0:1;
            (crew.Units[0].Half,crew.Units[1].Half)=((byte)first,(byte)(1-first));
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
            if(Host && !away && u.Stands) Shove(site,crew,i,ground);
            if(u.Out && u.Charge<=0)
            {
                if(Host && !u.Help) { u.Help=true; crew.Revision++; }
                u.Pace=0;
                return;
            }
            if(!away && v.Sky.Gale && u.Out) { u.Pace=0; return; }
            if(away && (u.Task==RobotTask.Blade || pad?.Grading==true)) return;
            if(!u.Stands) { Lie(site,crew,i,ground,dt,away); return; }
            if(u.Falls>0 && (u.Down+=dt)>24) (u.Falls,u.Down)=(0,0);
            u.Slip=Vector2.MoveTowards(u.Slip,Vector2.zero,dt*.2f*(u.Out?u.Pace:1));
            if(!u.Out)
            {
                bool charging=crew.Source!=RobotCrew.None && u.Charge<(u.Charging?1:.985f);
                if(Host && charging!=u.Charging) { u.Charging=charging; crew.Revision++; }
                if(u.Charging && !away) u.Charge=Min(1,u.Charge+RobotUnit.FillKW*dt/3600/RobotUnit.Room);
                if(!Host) return;
                bool help=crew.Source==RobotCrew.None && u.Charge<RobotUnit.Ready;
                if(help!=u.Help) { u.Help=help; crew.Revision++; }
                if(!away && v.Sky.Gale) return;
                if(pad?.Grading==true) { Grade(v,crew,charger,i,spot,pad,dt); return; }
                if(pad==null || pad.Full || pad.Pile[u.Half]==0 || Wanted(pad,u.Half)<0 || u.Charge<(crew.Source==RobotCrew.None?RobotUnit.Low*1.5f:RobotUnit.Ready) || crew.Left<2.6f) return;
                // The other one is still rolling past the bay.
                var gone=crew.Units[1-i];
                if(gone.Out && gone.Task!=RobotTask.Plate && RobotWay.Gap(crew.At[1-i],RobotPlan.Bay(charger,i),RobotPlan.Bay(charger,i,RobotPlan.Front+.9f))<1.5f) return;
                Send(v,crew,charger,i,RobotTask.Out,RobotPlan.Bay(charger,i),charger.Yaw*HomeFitting.Turn,spot,pad);
                crew.Left=0;
                return;
            }
            // Its pad has been taken up under its tracks.
            if(Host && pad==null && u.Task is not (RobotTask.Home or RobotTask.Frame)) { Send(v,crew,charger,i,RobotTask.Home,crew.At[i],crew.Yaw[i],spot,null); return; }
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
            if(!frame && leg.Kind==RobotLeg.Sort.Weld && u.Time<=0 && (pad==null || !RobotPlan.Joins(pad,leg.Seam))) { u.Leg++; return; }
            var other=crew.Units[1-i];
            bool gated=leg.Gate && u.Time<=0 && Between(other);
            if(Host && (u.Since-=dt)<=0) { u.Since=.1f; Look(v,crew,charger,i,leg,ground,spot,pad); if(!u.Compiled || !u.Out || u.Leg>=u.Legs.Count) return; }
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
            if(frame && u.Held) { u.Pace=0; return; }
            float before=leg.Seconds>0?u.Time/leg.Seconds:0;
            float kw=leg.Push?RobotUnit.ArmKW:leg.Kind switch
            {
                RobotLeg.Sort.Weld=>RobotUnit.TorchKW,
                RobotLeg.Sort.Take or RobotLeg.Sort.Lay or RobotLeg.Sort.Blade=>RobotUnit.ArmKW,
                _=>RobotUnit.DriveKW
            };
            u.Time+=dt*u.Pace;
            u.Charge=Max(0,u.Charge-kw*u.Pace*dt/3600/RobotUnit.Room);
            float share=leg.Seconds>0?Min(1,u.Time/leg.Seconds):1;
            // Guests can run ahead of a receipt. Only the host transfers a
            // plate between the pile, the rack and the finished pad.
            if(Host && leg.Kind==RobotLeg.Sort.Take && before<RobotModel.Lifted && share>=RobotModel.Lifted && !u.Laden)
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
            if(Host && leg.Kind==RobotLeg.Sort.Lay && before<RobotModel.Laid && share>=RobotModel.Laid && u.Laden)
            {
                u.Laden=false;
                if(!frame) Ledger.Lay(site,crew.Pad,leg.Plate);
                crew.Revision++;
            }
            if(u.Time<leg.Seconds) return;
            if(leg.Kind==RobotLeg.Sort.Weld && pad!=null) pad.Seams|=1u<<leg.Seam;
            // What is left of this frame belongs to the next stretch, unless that has to wait.
            u.Time-=leg.Seconds;
            u.Leg++;
            if(u.Leg<u.Legs.Count && (u.Legs[u.Leg].Gate || u.Legs[u.Leg].Kind==RobotLeg.Sort.Weld)) u.Time=0;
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
            var other=crew.Units[1-i];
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
            if(fit && open && Wanted(pad,1-u.Half)>=0 && pad.Pile[1-u.Half]>0 && (!other.Stands || other.Help || !other.Out && other.Charge<RobotUnit.Ready) && !Between(other))
            {
                (u.Half,other.Half)=(other.Half,u.Half);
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
                    thing=Solidly(v,new Vector3(probe.x,ground,probe.y),RobotPlan.Bearing(way),new Vector3(.5f,.22f,.5f*Min(.7f,left)),true,out _,floor);
                }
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
            if(u.Task==RobotTask.Frame && leg.Kind==RobotLeg.Sort.Weld) thing|=!FrameClear(v.Site,u.Frame);
            bool held=person || thing;
            if(held!=u.Held) { u.Held=held; crew.Revision++; }
            if(!held) { u.Retry=0; if(u.Help) { u.Help=false; crew.Revision++; } return; }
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
            var other=crew.Units[1-i];
            if(u.Task==RobotTask.Plate && other.Task==RobotTask.Plate) return false;
            var at=crew.At[i];
            var beside=crew.At[1-i];
            float ahead=Vector2.Dot(beside-at,way);
            bool returning=u.Task==RobotTask.Home && other.Task==RobotTask.Home;
            // Break an exact tie on the way back. The bays are too close
            // for two simultaneous U-turns, although parked tracks fit.
            if(ahead<=.02f && !(returning && i==1 && ahead>=-.02f && Vector2.Dot(way,other.Driving)>.9f)) return false;
            bool parallel=!other.Out || returning && u.Leg==u.Legs.Count-1 && other.Leg==other.Legs.Count-1;
            return RobotWay.Gap(beside,at,at+way*Min(left,1.1f))<(parallel?1.05f:RobotWay.Passing);
        }

        // Host only. Let the second builder try first, then the first if
        // both still stand. Neither should chase a moving detour.
        bool Detour(View v,RobotCrew crew,int i,Vector2 goal,bool peer)
        {
            var u=crew.Units[i];
            var other=crew.Units[1-i];
            bool mobile=other.Out && other.Charge>0 && other.Stands;
            if(peer && mobile && !other.Held) return false;
            if(u.Waits<(peer?(i==1?.5f:1f):3.5f)) return false;
            u.Retry=u.Waits+3.5f;
            var at=crew.At[i];
            var beside=crew.At[1-i];
            RobotWay.Free free=p=>Passes(v,p,crew.Id);
            if(!ways.Find(at,goal,free,turns,beside))
            {
                if(!peer || !mobile || other.Task is not (RobotTask.Out or RobotTask.Home) ||
                    Vector2.Dot(u.Driving,other.Driving)>=-.5f || !ways.PullOver(at,goal,beside,u.Driving,free,turns)) return false;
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

        // Host. A vehicle at speed or the jets of a ship throw it over.
        void Shove(HomeSite site,RobotCrew crew,int i,float ground)
        {
            var u=crew.Units[i];
            var at=crew.At[i];
            foreach(var (wheel,yaw,half,speed) in wheels)
            {
                var gap=at-new Vector2(wheel.x,wheel.z);
                if(speed<Rush || wheel.y-ground is <-1.5f or >2 || Beside(crew,i,wheel,yaw,half)>.75f) continue;
                Topple(crew,i,gap.normalized,.35f);
                return;
            }
            if(u.Falls<3 && Blown(site,at,ground)) Topple(crew,i,RobotPlan.Course(crew.Yaw[i]+90),.15f);
        }

        static void Topple(RobotCrew crew,int i,Vector2 push,float far)
        {
            var u=crew.Units[i];
            // Over the track on the far side.
            u.Fallen=Vector2.Dot(push,RobotPlan.Course(crew.Yaw[i]+90))>=0?90:-90;
            (u.Down,u.Rising,u.Pace,u.Charging)=(0,false,0,false);
            u.Falls++;
            u.Slip=Vector2.ClampMagnitude(u.Slip+push*far,1);
            crew.Revision++;
        }

        void Lie(HomeSite site,RobotCrew crew,int i,float ground,float dt,bool away)
        {
            var u=crew.Units[i];
            u.Down+=dt;
            if(u.Rising)
            {
                if(u.Down<RobotCrew.Rise(u)) return;
                (u.Fallen,u.Rising,u.Down)=(0,false,0);
                if(Host) crew.Revision++;
                return;
            }
            if(!Host || u.Help || u.Down<2.2f) return;
            foreach(var (wheel,yaw,half,_) in wheels) if(Beside(crew,i,wheel,yaw,half)<.8f && Abs(wheel.y-ground)<2) return;
            if(!away && Blown(site,crew.At[i],ground)) return;
            // Twice in half a minute, and it waits for a hand.
            if(u.Falls<2) crew.Raise(i,false);
            else { u.Help=true; crew.Revision++; }
        }

        // The robot that a collider belongs to.
        internal bool Robotic(Collider other,out View view,out (ushort charger,int robot) which)
        {
            foreach(var v in order)
                if(v.Yard!=null) foreach(var pair in v.Yard.Solid)
                    for(int i=0;i<RobotCrew.Many;i++)
                        if(pair.Value[i]==other) { (view,which)=(v,(pair.Key,i)); return true; }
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
            if(!u.Stands)
            {
                lift=!u.Rising;
                return lift?"E   Set it on its tracks":"Robot    Gets up";
            }
            if(u.Out && u.Charge<=0) return "Robot    Battery empty";
            if(u.Help) return !u.Out?$"Robot    {charge}    No power at the charger":"Robot    Something stands in its way";
            if(v.Sky.Gale && u.Out) return $"Robot    {charge}    Sheltering from the storm";
            if(u.Held && u.Waits>.6f) return $"Robot    {charge}    Waits until the way is clear";
            if(!u.Out) return u.Charging?$"Robot    {charge}    Charging":$"Robot    {charge}    "+Short(v.Site,crew);
            if(u.Task==RobotTask.Frame) return $"Robot    {charge}    {HomeShape.Name(u.Frame.Kind)}    {u.FrameWork}";
            return $"Robot    {charge}    "+(u.Task==RobotTask.Home?"On its way back":u.Task==RobotTask.Blade?"Levelling the pad":u.Laden?"Brings a plate":"At work");
        }

        static string Short(HomeSite site,RobotCrew crew) => crew.Pad!=0 && site.Pads.TryGetValue(crew.Pad,out var pad) && !pad.Full && pad.Pile[0]+pad.Pile[1]==0?
            pad.Grading?BladeNote(pad):$"Waits for {pad.Capacity-pad.Count} crates":"Ready";

        static string BladeNote(PadWork pad) => pad.Pass==PadWork.ByHand?"Finish the grade with the earth mover":"Grading    Keep the pad clear";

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
                return $"{pad.Count} of {pad.Capacity} plates{(!served?"    No robots here yet":lacking>0?$"    {lacking} crates missing":"")}";
            }
            if(f.Kind!=HomeKind.Charger || !site.Crews.TryGetValue(f.Id,out var crew)) return null;
            string from=crew.Source==RobotCrew.None?"No power. Needs a home with power or a ship within 60 m":crew.Source==RobotCrew.Home?"Power from the home":"Power from the ship";
            return $"{100*crew.Units[0].Charge:0}%  {100*crew.Units[1].Charge:0}%    {from}";
        }

        internal bool Right(View v,ushort charger,int robot)
        {
            var no=Submit(new HomeEdit { Action=HomeAction.Lift, Site=v.Site.Id, Revision=v.Site.Revision, Fitting=charger, Key=(ushort)robot });
            if(no!=HomeRefusal.None) game.CrewNotice(HomeLedger.Explain(no));
            return no==HomeRefusal.None;
        }
    }
}
