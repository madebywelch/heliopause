using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class HomeSite
    {
        internal readonly List<HomePart> Orders=new();
        internal HomePart? Queued => Orders.Count==0?null:Orders[0];

        internal int OrderIndex(ushort key)
        {
            for(int i=0;i<Orders.Count;i++) if(Orders[i].Key==key) return i;
            return -1;
        }

        // Why no robot takes an order now. Delay holds for the whole yard,
        // Barred for one face, until that face is tried again.
        internal HomeRefusal Delay;
        internal readonly Dictionary<ushort,HomeRefusal> Barred=new();
        internal int Trying;
        internal float Rest;
        internal bool Dozing; // Server only. Nobody is near and no time spent here could start an order.
        internal bool Reserved(ushort key) => OrderIndex(key)>=0 || WorkingOn(key)!=null;

        internal RobotUnit WorkingOn(ushort key)
        {
            foreach(var crew in Crews.Values)
                foreach(var u in crew.Units)
                    if(u.Task==RobotTask.Frame && u.Frame.Key==key) return u;
            return null;
        }
    }

    internal sealed partial class HomeLedger
    {
        // One deliberate order for one face. The steel is paid out of the
        // caller's reach now, so leaving a ship nearby cannot buy another part.
        HomeRefusal Order(HomeSite site,in HomeEdit edit,IHomeWorld world,ref int carried,ref HomeCost? bars)
        {
            if(edit.Revision!=site.Revision || !site.Parts.TryGetValue(edit.Key,out var frame) || !frame.Framed ||
                frame.Kind!=edit.Found || frame.State!=edit.FoundState || edit.State>1) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,HomeShape.Centre(frame.Key))) return HomeRefusal.Reach;
            var working=site.WorkingOn(frame.Key);
            var due=HomeCost.Due(frame);
            int kg=bars.HasValue?due.Blocks:due.Kg;
            int queued=site.OrderIndex(frame.Key);
            if(edit.State==1)
            {
                if(working==null && queued<0) return HomeRefusal.Changed;
                if(Strips(site,edit.Peer,world) is var no && no!=HomeRefusal.None) return no;
                if(queued>=0)
                {
                    var refund=Pay(site,edit.Peer,-kg,world,ref carried);
                    if(refund==HomeRefusal.None)
                    {
                        Withdraw(site,queued);
                        if(bars.HasValue) bars=bars.Value+due;
                    }
                    return refund;
                }
            }
            else
            {
                if(working!=null || queued>=0) return HomeRefusal.Busy;
                if(!Creative && Within(edit.Peer,site,world)+carried<kg) return HomeRefusal.Stock;
                if(bars is HomeCost have && due.Short(have) is var lacks && lacks!=HomeRefusal.None) return lacks;
            }
            var why=world.Worker(site,frame.Key,working,out var crew,out int i,out var route);
            if(why==HomeRefusal.Busy && working==null && site.Orders.Count<byte.MaxValue &&
                RobotCode.CanPair(site,out _,out _))
            {
                foreach(var c in site.Crews.Values)
                    if(c.Pad!=0 || !System.Array.TrueForAll(c.Units,u=>u.Task==RobotTask.Frame)) return why;
                if(!world.CanReserve(site)) return HomeRefusal.Busy;
                var paid=Pay(site,edit.Peer,kg,world,ref carried);
                if(paid==HomeRefusal.None)
                {
                    site.Orders.Add(frame);
                    site.Delay=why;
                    if(bars.HasValue) bars=bars.Value-due;
                }
                return paid;
            }
            if(why!=HomeRefusal.None) return why;
            if(working==null && !world.CanReserve(site))
                return HomeRefusal.Busy;
            why=Pay(site,edit.Peer,working==null?kg:-kg,world,ref carried);
            if(why!=HomeRefusal.None) return why;
            if(bars.HasValue) bars=working==null?bars.Value-due:bars.Value+due;
            Dispatch(site,frame,crew,i,route,working!=null);
            return HomeRefusal.None;
        }

        static void Withdraw(HomeSite site,int order)
        {
            site.Barred.Remove(site.Orders[order].Key);
            site.Orders.RemoveAt(order);
            site.Trying=0;
        }

        // One face a call, because a search without a way is the longest one.
        // A face that is barred lets the next one try. All others keep their order.
        internal static void Claim(HomeSite site,IHomeWorld world)
        {
            if(site.Orders.Count==0) return;
            if(site.Trying>=site.Orders.Count) site.Trying=0;
            int order=site.Trying;
            var frame=site.Orders[order];
            void Bar(HomeRefusal why)
            {
                site.Barred[frame.Key]=why;
                if(++site.Trying<site.Orders.Count) return;
                site.Trying=0;
                site.Rest=.5f;
            }
            if(!site.Parts.TryGetValue(frame.Key,out var part) || part.Kind!=frame.Kind || part.State!=frame.State ||
                site.WorkingOn(frame.Key)!=null) { Bar(HomeRefusal.Changed); return; }
            var why=world.Worker(site,frame.Key,null,out var crew,out int i,out var route);
            if(why==HomeRefusal.Lane) { Bar(why); return; }
            site.Delay=why;
            if(why!=HomeRefusal.None) { site.Trying=0; return; }
            Withdraw(site,order);
            Dispatch(site,frame,crew,i,route,false);
        }

        // Edits, deliveries and digging need a pilot, who wakes the home. The slow
        // look finds what changes without one, like a parked ship that is gone.
        internal const float Doze=30;
        internal static void Seek(HomeSite site,IHomeWorld world,float dt)
        {
            if(!site.Queued.HasValue || (site.Rest-=dt)>0) return;
            Claim(site,world);
            // Every face gets its turn before the next pause.
            if(site.Dozing && site.Trying==0) site.Rest=Doze;
        }

        internal static void Dispatch(HomeSite site,HomePart frame,RobotCrew crew,int i,Vector2[] route,bool recall)
        {
            var charger=site.Fittings[crew.Id];
            var u=crew.Units[i];
            if(!recall)
            {
                u.Begin(RobotTask.Frame);
                (u.Frame,u.From,u.FromYaw)=(frame,RobotPlan.Bay(charger,i),charger.Yaw*HomeFitting.Turn);
                crew.Left=0;
            }
            else
            {
                // The full order has already gone back, including its rack.
                u.Begin(RobotTask.Home);
                (u.From,u.FromYaw,u.Laden)=(crew.At[i]-u.Slip,crew.Yaw[i]-u.Steer,false);
            }
            u.Way=route;
            u.Charging=u.Held=false;
            crew.Revision++;
        }

        // The bearing stays put. This is the same face change, air and
        // unfolding seen on a hand closure, with the weight already paid.
        internal void FinishFrame(HomeSite site,in HomePart frame)
        {
            var now=new HomePart(frame.Key,frame.Kind,(byte)(frame.State&~HomePart.Frame));
            site.Parts[now.Key]=now;
            site.Revision++;
            Settle(site);
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Set, Key=now.Key, Kind=now.Kind, State=now.State,
                Faces=new[]{(frame,now)} });
        }
    }

    internal static partial class RobotPlan
    {
        internal static Vector2 SupplyPoint(in HomeFitting charger,int robot) =>
            Bay(charger,robot,Front)+Course(charger.Yaw*HomeFitting.Turn+Hand(robot)*90)*RobotModel.Ahead;

        // The 2.75 m panel swings through the place where the machine welded it.
        internal const float Withdraw=1.55f;

        // Feed the folding skin from the outside edge of the frame. A wall
        // takes one load. A door, window, roof or deck takes a second trip.
        static void FrameTrip(Track t,RobotUnit u,int robot,in HomeFitting charger)
        {
            var lead=Bay(charger,robot,Front);
            var supply=SupplyPoint(charger,robot);
            var centre=HomeShape.Centre(u.Frame.Key);
            var last=Point(u.Way[u.Way.Length-1]);
            var yaw=Round(Bearing(new Vector2(centre.x,centre.z)-last)/90)*90;
            var stock=last+Course(yaw)*RobotModel.Ahead;
            void Drive(Vector2 p)
            {
                p=Point(p);
                if((p-t.At).sqrMagnitude<.0025f) return;
                t.Turn(Bearing(p-t.At));
                t.Move(p);
            }
            t.Move(lead);
            int loads=CeilToInt(HomeShape.Due(u.Frame)/PadWork.PlateKg);
            for(int n=0;n<loads;n++)
            {
                if(n>0)
                {
                    for(int j=u.Way.Length-2;j>=0;j--) Drive(u.Way[j]);
                    Drive(lead);
                }
                t.Turn(Bearing(supply-lead));
                t.Do(RobotLeg.Sort.Take,Take,supply,plate:loads-n);
                t.Laden=true;
                foreach(var p in u.Way) Drive(p);
                t.Turn(yaw);
                t.Do(RobotLeg.Sort.Lay,Lay,stock,plate:n+1);
                t.Laden=false;
            }
            var edge=Course(yaw+90)*.60f;
            t.Do(RobotLeg.Sort.Weld,Weld,stock-edge,stock+edge,loads);
            if(HomeShape.Upright(u.Frame.Kind)) t.Move(last-Course(yaw)*Withdraw);
        }
    }

    internal sealed partial class HomeField
    {
        public bool CanReserve(HomeSite site)
        {
            var record=Journey.ForOrders(game); // Settles distant yards before measuring them.
            // Each paid pair can still detour. Count only absent corners on
            // existing jobs. Their pad, if any, is already in both snapshots.
            const int allowance=128, room=2*RobotWay.Most*4+allowance;
            int packet=room, save=room;
            foreach(var home in Ledger.Sites)
            {
                // The snapshot includes paid faces. Each may still close a room.
                int rooms=home.Orders.Count*HomeCode.RoomBytes;
                save+=rooms;
                if(home==site) packet+=rooms;
                if(home==site && home.Crews.Count==1) continue;
                foreach(var crew in home.Crews.Values)
                {
                    if(crew.Idle && !home.Queued.HasValue) continue;
                    int growth=0;
                    foreach(var u in crew.Units)
                        if(u.Out || home.Queued.HasValue) growth+=4*(RobotWay.Most-u.Way.Length);
                    if(home==site) packet+=growth+(crew.Fitting?HomeCode.RoomBytes:0);
                    // Allow for charge, clocks and newly closed rooms. Each
                    // site's Works is padded to its own Base64 boundary.
                    save+=3*((growth+allowance+2)/3);
                }
            }
            return CrewHomes.Encode(site,default,null,null,true).Length+packet<=CrewSession.HomeBytes &&
                JourneyStore.RoomForOrders(record,save);
        }

        // A room can have an open frame high above the ground. The robot
        // never drives through the floor to get to it, or through a wall.
        public HomeRefusal Worker(HomeSite site,ushort key,RobotUnit recall,out RobotCrew crew,out int i,out Vector2[] way)
        {
            (crew,i,way)=(null,0,null);
            var v=Of(site);
            if(v==null || !v.Awake) return HomeRefusal.Reach;
            return ChooseWorker(site,key,recall,ways,turns,(at,id)=>Passes(v,at,id),
                (id,from,to)=>Route(v,id,from,null,to),out crew,out i,out way);
        }

        internal static HomeRefusal ChooseWorker(HomeSite site,ushort key,RobotUnit recall,RobotWay ways,List<Vector2> turns,
            System.Func<Vector2,ushort,bool> passes,System.Func<ushort,Vector2,Vector2,Vector2[]> home,
            out RobotCrew crew,out int i,out Vector2[] way,bool preview=false)
        {
            (crew,i,way)=(null,0,null);
            if(recall!=null)
            {
                foreach(var c in site.Crews.Values)
                {
                    int r=System.Array.IndexOf(c.Units,recall);
                    if(r<0) continue;
                    var bay=site.Fittings[c.Id];
                    c.Stand(r,bay);
                    var back=home(c.Id,c.At[r]-recall.Slip,RobotPlan.Bay(bay,r,RobotPlan.Front));
                    if(back==null) return HomeRefusal.Lane;
                    (crew,i,way)=(c,r,back);
                    return HomeRefusal.None;
                }
                return HomeRefusal.Changed;
            }
            var p=HomeShape.Centre(key);
            var centre=new Vector2(p.x,p.z);
            var slot=HomeShape.Slot(key);
            var no=HomeRefusal.Busy;
            float best=float.PositiveInfinity;
            foreach(var c in site.Crews.Values)
            {
                if(!site.Fittings.TryGetValue(c.Id,out var bay)) continue;
                for(int r=0;r<c.Units.Length;r++)
                {
                    var u=c.Units[r];
                    if(u.Out && !preview || !u.Stands || u.Displaced || !c.CanFit(r,key)) continue;
                    if(!c.Idle && !RobotCode.CanPair(site,out _,out _)) continue;
                    if(u.Charging) { if(no==HomeRefusal.Busy) no=HomeRefusal.Power; continue; }
                    if(u.Charge<RobotUnit.Ready) { if(no==HomeRefusal.Busy) no=HomeRefusal.Power; continue; }
                    no=HomeRefusal.Lane;
                    var lead=RobotPlan.Bay(bay,r,RobotPlan.Front);
                    if((lead-centre).sqrMagnitude>HomeLedger.Hose*HomeLedger.Hose ||
                        !passes(lead,c.Id) || !passes(RobotPlan.SupplyPoint(bay,r),c.Id)) continue;
                    for(int edge=0;edge<4;edge++)
                    {
                        if(slot!=HomeShape.Floor && (edge%2==0)!=(slot==HomeShape.South)) continue;
                        var axis=RobotPlan.Course(edge*90);
                        var stock=centre+axis*(.97f+(slot==HomeShape.Floor?HomeShape.Cell/2:0));
                        var stand=stock+axis*RobotModel.Ahead;
                        if((lead-stand).sqrMagnitude>=best || !passes(stock,c.Id) || !passes(stand,c.Id)) continue;
                        if(slot!=HomeShape.Floor && (!passes(stand+axis*RobotPlan.Withdraw,c.Id) ||
                            !passes(stand+axis*(RobotPlan.Withdraw/2),c.Id))) continue;
                        if(!ways.Find(lead,stand,at=>passes(at,c.Id),turns)) continue;
                        (crew,i,way,best)=(c,r,turns.ToArray(),(lead-stand).sqrMagnitude);
                    }
                }
            }
            return crew!=null?HomeRefusal.None:no;
        }

        internal static bool InSwing(in Block block,in HomePart part,Vector3 feet)
        {
            var p=Quaternion.Inverse(block.Turn)*(feet-block.Centre);
            if(p.y>=block.Half.y+.04f || p.y+1.85f<=-block.Half.y || Abs(p.x)>=block.Half.x+.35f) return false;
            if(Abs(p.z)<block.Half.z+.35f) return true;
            float outwards=part.Is(HomePart.Flipped)?p.z:-p.z;
            return HomeShape.Upright(part.Kind) && outwards>0 && outwards<HomeShape.Clear+.35f;
        }

        // No closing through a pilot, even one whose boots only the host
        // knows about. The last instant of welding repeats the check.
        bool FrameClear(HomeSite site,in HomePart part)
        {
            if(!site.Parts.TryGetValue(part.Key,out var now) || !part.Alike(now)) return false;
            var block=Bounds(part.Key,part.Kind);
            foreach(var feet in people) if(InSwing(block,part,feet)) return false;
            return Blocked(site,part.Key,part.Kind)==HomeRefusal.None;
        }
    }
}
