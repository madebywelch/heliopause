using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.PocketbillFood;
using RootSite=System.ValueTuple<int,int,int>;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        readonly Dictionary<(int,int),PocketbillFlock> pocketbills=new();
        readonly List<(int,int)> departedBills=new();

        internal readonly List<FaunaContact> PocketbillEyes=new();

        // A call borrows a gap in the wild timetable. Only the invitation
        // belongs to the player, never a bird, a stone or a nut.
        internal struct BillCall
        {
            internal uint key;
            internal RootSite root;
            internal double start;
            internal const double Duration=6;
        }

        string BillSite(double x,double z,out PocketbillFlock flock,out RootSite root)
        {
            flock=null;
            root=default;
            double best=2*2;
            foreach(var candidate in pocketbills.Values)
                candidate.NearestShrub(x,z,ref best,ref flock,ref root);
            if(flock==null) return "Aim beside a Keepnut with a feeding stone";
            return flock.Available(root,LifeClock.Now);
        }

        internal int BillCalls(Span<BillCall> calls)
        {
            int count=0;
            foreach(var flock in pocketbills.Values)
                if(flock.call.key!=0) calls[count++]=flock.call;
            return count;
        }

        internal void FollowBills(ReadOnlySpan<BillCall> calls)
        {
            foreach(var flock in pocketbills.Values) flock.call=default;
            foreach(var call in calls)
                if(pocketbills.TryGetValue((call.root.Item1,call.root.Item2),out var flock))
                    flock.Follow(call);
        }

        void LeavePocketbills()
        {
            foreach(var flock in pocketbills.Values) flock.Dispose();
            pocketbills.Clear();
            PocketbillEyes.Clear();
        }

        void Pocketbills(double east,double north,bool draw)
        {
            PocketbillEyes.Clear();
            if(world!=0 || !KeepnutPair.Arrived || !flora)
            {
                if(pocketbills.Count!=0) LeavePocketbills();
                return;
            }
            if(!draw || game.OverGround>32) return;
            double now=LifeClock.Now;
            int year=(int)Math.Floor(LifeClock.Year(0,now));
            const int side=FloraField.ShrubSide;
            int x=(int)Math.Floor(east/side),z=(int)Math.Floor(north/side);
            departedBills.Clear();
            foreach(var patch in pocketbills.Keys)
                if(Math.Abs(patch.Item1-x)>1 || Math.Abs(patch.Item2-z)>1) departedBills.Add(patch);
            foreach(var patch in departedBills)
            {
                pocketbills[patch].Dispose();
                pocketbills.Remove(patch);
            }
            // A census, its harvest and a new flock cost about half a
            // millisecond a patch. Arrival, a reset or a new year asks for all
            // nine, so renew one a frame, nearest first. Until its turn a
            // standing flock keeps the crop it has.
            (int,int)? turn=null;
            double nearest=double.PositiveInfinity;
            for(int i=x-1;i<=x+1;i++)
            for(int j=z-1;j<=z+1;j++)
            {
                double dx=(i+.5)*side-east,dz=(j+.5)*side-north,d=dx*dx+dz*dz;
                if(d>=nearest || !Due(i,j,year)) continue;
                nearest=d;
                turn=(i,j);
            }
            for(int i=x-1;i<=x+1;i++)
            for(int j=z-1;j<=z+1;j++)
            {
                pocketbills.TryGetValue((i,j),out var flock);
                if(turn==(i,j) || !Ready(i,j))
                {
                    var crop=PocketbillFood.Crop(flora,i,j,year);
                    if(flock?.crop!=crop)
                    {
                        flock?.Dispose();
                        pocketbills.Remove((i,j));
                        if(crop==null || Birds(crop)==0) continue;
                        pocketbills[(i,j)]=flock=new PocketbillFlock(crop,game);
                    }
                }
                flock?.Sample(this,now);
            }
            // Every neighbour is in place before the first call, even across a patch edge.
            foreach(var flock in pocketbills.Values) flock.Listen(this,now);
            foreach(var flock in pocketbills.Values) flock.Draw(this,now);
        }

        // Never does the work itself: a crop is only read once it is cached.
        bool Due(int x,int z,int year)
        {
            if(!Ready(x,z)) return false;
            if(!flora.NutCropCached(x,z,year)) return true;
            var crop=flora.NutCrop(x,z,year);
            return pocketbills.TryGetValue((x,z),out var flock)?flock.crop!=crop:crop!=null && Birds(crop)>0;
        }

        bool BillSpots(in FaunaContact p,float ground,out Vector2 to)
        {
            to=default;
            float reach=FaunaTemper.Of(p.Species).Look;
            for(int i=0;i<cueCount;i++)
            {
                ref readonly var cue=ref cues[i];
                if(cue.Kind!=FaunaCueKind.Person) continue;
                to=To(in p,cue.East,cue.North);
                ref readonly var step=ref bearers[i];
                float d=to.magnitude;
                if(d>=reach*step.reach*FaunaSight.See(in p,to,step.stir)) continue;
                var watcher=new Animal{pose=p,ground=ground};
                if(InView(in watcher,in cue,d)) return true;
            }
            for(int i=0;i<Count;i++)
            {
                ref readonly var hunter=ref animals[i];
                if(!hunter.pose.Predator || hunter.pose.Dead) continue;
                to=Offset(in p,in hunter.pose);
                float d=to.magnitude;
                if(d<reach*FaunaSight.See(in p,to,Mathf.Clamp01(hunter.pose.Speed)) &&
                    Sight(in hunter,in p,ground,d)) return true;
            }
            return false;
        }

        sealed class PocketbillFlock : IDisposable
        {
            internal readonly KeepnutCrop crop;
            readonly FeedingStone stone;
            readonly GameObject bank=new("Pocketbill flock");
            readonly PocketbillAudio sounds;
            readonly HashSet<RootSite> shrubs=new();
            readonly List<Visit>[] routes;
            sealed class BirdState
            {
                internal FaunaContact pose;
                internal float ground;
                internal bool crack,tamp,called;
                internal Vector3 soil;
                internal int visit;
                internal double leave,arrive,resume=double.NegativeInfinity;
                internal double east,north;
                internal float lift;
                internal Vector2 cover;
            }
            readonly BirdState[] birds;
            internal BillCall call;
            internal void Follow(BillCall report)
            {
                if(shrubs.Contains(report.root)) call=report;
            }

            internal void NearestShrub(double x,double z,ref double best,ref PocketbillFlock flock,ref RootSite root)
            {
                foreach(var site in shrubs)
                {
                    FloraField.NutPoint(site,out double e,out double n);
                    double d=(e-x)*(e-x)+(n-z)*(n-z);
                    if(d>=best || !Stone(site,out _,out _,out _,out _)) continue;
                    best=d;
                    root=site;
                    flock=this;
                }
            }

            internal string Available(RootSite root,double now)
            {
                if(call.key!=0) return "Flock already called";
                FloraField.NutPoint(root,out double x,out double z);
                if(Hiding(x,z,now)) return "Flock sheltering from a hunt";
                for(int i=0;i<birds.Length;i++)
                {
                    if(now<birds[i].resume) return "Flock under cover";
                    if(!Free(routes[i],now)) return "Wait for the flock to finish its trip";
                }
                return null;
            }

            internal void Aim(Ray ray,ref float limit,ref uint key)
            {
                if(call.key==0) return;
                foreach(var b in birds)
                {
                    ref var a=ref b.pose;
                    if(!b.called || a.Scale==0 || LifeClock.Now<b.resume && LifeClock.Now>=b.arrive) continue;
                    var body=new Bounds(a.Position+a.Up*.065f,new Vector3(.18f,.14f,.18f));
                    if(!body.IntersectRay(ray,out float d) || d>limit) continue;
                    limit=d;
                    key=call.key;
                }
            }

            double previous=double.NaN;
            uint hunter;
            LifeEvent hunt;
            double until;

            // Derived once per crop for seeking from any clock, including a late join.
            // Only the crop decides which nuts were taken, buried or forgotten.
            readonly struct Visit
            {
                internal readonly RootSite root,target;
                internal readonly double start,leg,end;
                internal readonly bool store,recover;

                internal Visit(RootSite root,RootSite target,double start,bool store,bool recover=false)
                {
                    this.root=root;
                    this.target=target;
                    this.start=start;
                    this.store=store;
                    this.recover=recover;
                    leg=Crossing(store?Distance(root,target):StoneDistance);
                    end=start+(store?2*leg+Handling:Meal);
                }
            }

            internal PocketbillFlock(KeepnutCrop crop,Expedition game)
            {
                this.crop=crop;
                stone=new FeedingStone(game.weather.Rock);
                sounds=new PocketbillAudio(bank.transform);
                routes=new List<Visit>[Birds(crop)];
                birds=new BirdState[routes.Length];
                for(int i=0;i<routes.Length;i++)
                {
                    routes[i]=new();
                    birds[i]=new();
                }
                int meal=0,cache=0;
                var winter=new List<(int bird,KeepnutCrop.Cache cache)>();
                while(meal<crop.eaten.Count || cache<crop.buried.Count)
                {
                    bool store=cache<crop.buried.Count && (meal==crop.eaten.Count ||
                        crop.buried[cache].trip.when<crop.eaten[meal].when);
                    int bird=Carrier(meal,store,routes.Length);
                    var trip=store?crop.buried[cache].trip:crop.eaten[meal++];
                    shrubs.Add(trip.source);
                    var target=trip.source;
                    if(store)
                    {
                        var burial=crop.buried[cache++];
                        target=burial.final;
                        if(double.IsFinite(burial.recovered)) winter.Add((bird,burial));
                    }
                    routes[bird].Add(new Visit(trip.source,target,trip.when,store));
                }
                // Flora draws retrieval times independently. Leave time to
                // reach the next shrub if two draws for one bird overlap.
                int year=crop.eaten[0].year;
                double hard=LifeClock.At(0,year+LifeClock.Opening(LifeSeason.Hard));
                winter.Sort((a,b)=>a.cache.recovered.CompareTo(b.cache.recovered));
                // Reserve enough of Hard for all remaining round trips,
                // including the last return before the patch changes year.
                var remaining=new double[routes.Length];
                var home=new RootSite[routes.Length];
                for(int i=0;i<routes.Length;i++) home[i]=routes[i][routes[i].Count-1].root;
                foreach(var (bird,burial) in winter)
                {
                    var root=burial.trip.source;
                    remaining[bird]+=Crossing(Distance(home[bird],root))+
                        2*Crossing(Distance(root,burial.final))+Handling;
                    home[bird]=root;
                }
                foreach(var (bird,burial) in winter)
                {
                    var route=routes[bird];
                    var last=route[route.Count-1];
                    var root=burial.trip.source;
                    double crossing=Crossing(Distance(last.root,root));
                    double ready=Math.Max(hard,last.end)+crossing;
                    double latest=LifeClock.At(0,year+1)-remaining[bird]+crossing;
                    double outwards=Crossing(Distance(root,burial.final));
                    double start=Math.Max(ready,Math.Min(latest,burial.recovered-outwards-Handling));
                    route.Add(new Visit(root,burial.final,start,true,true));
                    remaining[bird]-=crossing+2*outwards+Handling;
                }
            }

            public void Dispose()
            {
                stone.Dispose();
                UnityEngine.Object.Destroy(bank);
            }

            static bool Floor(double x,double z,out float y,out Vector3 normal)
            {
                normal=Vector3.up;
                if(!OceanWorld.TryFloor(x,z,out y) || y<0 || Depth(x,z,y)>0 ||
                    OceanWorld.OverlapsRock(x,z,.16f) || LooseStone(x,z,.16f) ||
                    !OceanWorld.TryFloor(x+.1,z,out float e) || !OceanWorld.TryFloor(x,z+.1,out float n)) return false;
                normal=new Vector3(y-e,.1f,y-n).normalized;
                return normal.y>.73f;
            }

            static bool Stone(RootSite root,out double x,out double z,out float y,out Vector3 normal)
            {
                uint line=FloraField.NutPoint(root,out double e,out double n);
                x=e;
                z=n;
                if(!Floor(e,n,out y,out normal)) return false;
                float ground=y;
                for(int i=0;i<8;i++)
                {
                    var direction=Bearing(((line&7)+i)*Mathf.PI/4);
                    x=e+direction.x*StoneDistance;
                    z=n+direction.y*StoneDistance;
                    if(Floor(x,z,out y,out normal) && Math.Abs(y-ground)<.1f) return true;
                }
                return false;
            }

            bool Hiding(double x,double z,double now)
            {
                uint deme=LifeAtlas.DemeAt(x,z);
                if(hunter!=LifeAtlas.Key(deme,64) || now<previous || now>=until)
                {
                    // A cache can lie across the edge of a surveyed square. Stay
                    // under cover until the atlas gets there in its own slices.
                    if(!LifeAtlas.Ready(deme)) return true;
                    hunter=LifeAtlas.Key(deme,64);
                    until=LifeScript.Event(hunter,now,out hunt)?hunt.Start+hunt.Length:double.PositiveInfinity;
                }
                return Shelter(hunt,now,x,z);
            }

            internal void Sample(FaunaField field,double now)
            {
                if(call.key!=0 && (now>=call.start+BillCall.Duration || now<call.start-1)) call=default;
                foreach(var root in shrubs)
                {
                    if(!Stone(root,out double x,out double z,out float y,out var normal)) continue;
                    var at=field.inverse*field.Relative(x,z,y);
                    if((at-field.game.eyes.transform.position).sqrMagnitude>32*32) continue;
                    var turn=field.inverse*Quaternion.FromToRotation(Vector3.up,normal);
                    stone.Draw(Matrix4x4.TRS(at,turn,Vector3.one),crop,root,now);
                }
                for(int i=0;i<birds.Length;i++)
                {
                    var b=birds[i];
                    b.crack=b.tamp=false;
                    if(now<previous || now-previous>=.25) b.resume=double.NegativeInfinity;
                    if(now<b.resume) continue;
                    b.called=false;
                    b.pose=default;
                    Bird(field,i,now);
                    if(b.pose.Scale>0) PocketbillMotion.Look(ref b.pose,(float)(now%4096));
                }
            }

            internal void Listen(FaunaField field,double now)
            {
                if(now==previous) return;
                foreach(var b in birds)
                {
                    ref readonly var a=ref b.pose;
                    if(now<b.resume || a.Scale==0 || !field.BillSpots(in a,b.ground,out _)) continue;
                    if(now>previous && now-previous<.25) sounds.Alarm(field.game,a.Position);
                    foreach(var flock in field.pocketbills.Values) flock.Warn(field,in a,now);
                }
            }

            void Warn(FaunaField field,in FaunaContact caller,double now)
            {
                for(int i=0;i<birds.Length;i++)
                {
                    var b=birds[i];
                    var route=routes[i];
                    if(now<b.resume || b.visit==route.Count && !b.called) continue;
                    ref var a=ref b.pose;
                    if(a.Scale==0)
                    {
                        // Still under cover between trips. Do not emerge into a call.
                        var root=route[Math.Max(0,b.visit-1)].root;
                        FloraField.NutPoint(root,out double x,out double z);
                        if(To(in caller,x,z).magnitude<PocketbillAudio.CallRange)
                            b.resume=NextDeparture(route,b.visit,now+6);
                        continue;
                    }
                    float distance=Offset(in caller,in a).magnitude;
                    if(distance>=PocketbillAudio.CallRange) continue;
                    // Break off even a crossing. Return to the closest working shrub
                    // on whole hops, then wait under it through the next few meals.
                    var cover=new Vector2(float.PositiveInfinity,0);
                    foreach(var root in shrubs)
                    {
                        FloraField.NutPoint(root,out double x,out double z);
                        var to=To(in a,x,z);
                        if(to.sqrMagnitude<cover.sqrMagnitude && field.ClearRun(a.East,a.North,to,a.Scale,b.ground)) cover=to;
                    }
                    if(float.IsInfinity(cover.x)) continue;
                    b.cover=cover;
                    b.east=a.East;
                    b.north=a.North;
                    b.leave=now+.18+distance*.025;
                    b.arrive=b.leave+Crossing(cover.magnitude);
                    b.resume=b.visit==route.Count?b.arrive+6:NextDeparture(route,b.visit,b.arrive+6);
                    a.Alarm=1;
                    a.Act=FaunaAct.Watch;
                    a.Speed=0;
                    a.Nut=false;
                }
            }

            static double NextDeparture(List<Visit> route,int visit,double after)
            {
                while(visit<route.Count && route[visit].start<after) visit++;
                return visit<route.Count?route[visit].start:double.PositiveInfinity;
            }

            internal void Draw(FaunaField field,double now)
            {
                foreach(var b in birds)
                {
                    ref var a=ref b.pose;
                    if(a.Scale==0) continue;
                    if(now<b.resume)
                    {
                        if(now>=b.arrive) continue;
                        float t=now<=b.leave?0:(float)((now-b.leave)/(b.arrive-b.leave));
                        a.East=b.east+t*b.cover.x;
                        a.North=b.north+t*b.cover.y;
                        if(!Floor(a.East,a.North,out float y,out var normal) ||
                            !field.ClearRun(b.east,b.north,b.cover,a.Scale,y)) continue;
                        a.Position=field.inverse*field.Relative(a.East,a.North,y+b.lift*Mathf.Max(0,1-t*b.cover.magnitude/(float)StoneDistance));
                        a.Up=field.inverse*Vector3.up;
                        a.Normal=field.inverse*normal;
                        if(now>=b.leave)
                        {
                            a.Direction=a.Travel=b.cover.normalized;
                            a.Speed=b.cover.magnitude/(float)(b.arrive-b.leave);
                            a.Phase=2*Mathf.PI*(float)((now-b.leave)/PocketbillMotion.Period);
                            a.Act=FaunaAct.Free;
                            double beat=PocketbillMotion.Period;
                            if(a.Speed>0 && now-previous<.25 && Math.Floor((now-b.leave)/beat)>Math.Floor((previous-b.leave)/beat))
                                sounds.Hop(field.game,a.Position);
                        }
                        a.Forward=field.inverse*new Vector3(a.Direction.x,0,a.Direction.y);
                        PocketbillMotion.Look(ref a,(float)(now%4096));
                    }
                    else if(b.crack) sounds.Crack(field.game,a.Position);
                    else if(b.tamp) sounds.Tamp(field.game,b.soil);
                    field.PocketbillEyes.Add(a);
                    bool near=(a.Position-field.game.eyes.transform.position).sqrMagnitude<12*12;
                    field.models.Draw(in a,near,(float)(now%4096));
                    field.Rendered++;
                }
                previous=now;
            }

            static int NextVisit(List<Visit> route,double now)
            {
                int lo=0,hi=route.Count;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(route[mid].end<=now) lo=mid+1;
                    else hi=mid;
                }
                return lo;
            }

            static bool Free(List<Visit> route,double start)
            {
                int i=NextVisit(route,start);
                if(i==route.Count) return true;
                var next=route[i];
                double lead=(i==0 || route[i-1].root==next.root) ? .9 : Crossing(Distance(route[i-1].root,next.root));
                return start+BillCall.Duration<=next.start-lead;
            }

            void Bird(FaunaField field,int bird,double now)
            {
                var route=routes[bird];
                int lo=NextVisit(route,now);
                var state=birds[bird];
                state.visit=lo;
                bool called=call.key!=0 && now>=call.start && Free(route,call.start);
                if(!called && lo==route.Count) return;
                var visit=called?new Visit(call.root,call.root,call.start,false):route[lo];
                FloraField.NutPoint(visit.root,out double x,out double z);
                double age=now-visit.start;
                double toX,toZ,duration=visit.leg;
                bool between=age<0;
                // Look out from the shrub for one glance before a fresh trip.
                bool watch=between && age>=-.9 && (lo==0 || route[lo-1].root==visit.root);
                if(watch) { between=false; age=0; }
                if(between)
                {
                    if(lo==0 || age < -60) return; // even a diagonal takes less than a minute
                    var from=route[lo-1].root;
                    duration=Crossing(Distance(from,visit.root));
                    age+=duration;
                    if(age<0) return; // under the shrub between trips
                    (toX,toZ)=(x,z);
                    FloraField.NutPoint(from,out x,out z);
                }
                else if(visit.store) FloraField.NutPoint(visit.target,out toX,out toZ);
                else if(!Stone(visit.root,out toX,out toZ,out _,out _)) return;

                // Fan out from the same shrub. Only the first bird lands
                // on the stone. All return empty-billed before the next trip.
                if(called && bird!=0)
                {
                    double angle=Math.Atan2(toZ-z,toX-x)+2*Math.PI*bird/birds.Length;
                    toX=x+StoneDistance*Math.Cos(angle);
                    toZ=z+StoneDistance*Math.Sin(angle);
                }
                double work=called?BillCall.Duration-2*duration:visit.store?Handling:PocketbillMotion.Period;
                double handling=age-duration;
                bool back=!between && handling>=work;
                double moving=back?handling-work:age;
                double t=Math.Min(1,moving/duration);
                if(back) t=1-t;
                double e=x+(toX-x)*t,n=z+(toZ-z)*t;
                if(!Floor(e,n,out float y,out var normal) || Hiding(e,n,now)) return;
                float lift=!between && !visit.store && (!called || bird==0)?FeedingStone.Top*(float)t:0;
                float ground=y+lift;
                var at=field.inverse*field.Relative(e,n,ground);
                float range=(at-field.game.eyes.transform.position).sqrMagnitude;
                if(range>32*32) return;
                float size=FaunaModels.Build(FaunaKinds.Pocketbill).Size;
                var leg=new Vector2((float)(toX-x),(float)(toZ-z));
                if(!field.ClearRun(x,z,leg,size,y)) return;
                state.lift=lift;
                state.ground=ground;
                float distance=leg.magnitude;
                var dir=leg.normalized*(back?-1:1);
                var a=new FaunaContact {
                    Id=LifeHash.Of((uint)visit.root.Item1,(uint)visit.root.Item2,(uint)bird,741),
                    Species=FaunaKinds.Pocketbill,Scale=size,FullScale=size,Maturity=1,Vitality=1,
                    East=e,North=n,Position=at,Normal=field.inverse*normal,Up=field.inverse*Vector3.up,
                    Direction=dir,Travel=dir,Forward=field.inverse*new Vector3(dir.x,0,dir.y)
                };
                bool continuous=now>previous && now-previous<.25;
                const double dig=2.27;
                // Count contacts even if the last one fell just before takeoff.
                if(continuous && !between && visit.store && !visit.recover && handling>=dig)
                {
                    double pat=handling-dig;
                    double last=Math.Min(pat,Handling-dig);
                    if(Math.Floor(last*3+.5)>Math.Floor(Math.Max(0,pat-(now-previous))*3+.5) &&
                        Floor(toX,toZ,out float soil,out _))
                    {
                        state.tamp=true;
                        state.soil=field.inverse*field.Relative(toX,toZ,soil);
                    }
                }
                if(watch) a.Act=FaunaAct.Watch;
                else if(between || handling<0 || back)
                {
                    a.Speed=(float)(distance/duration);
                    a.Phase=2*Mathf.PI*(float)(moving/PocketbillMotion.Period);
                    a.Nut=!called && !between && (back==visit.recover);
                }
                else if(called) a.Act=FaunaAct.Watch;
                else if(!visit.store)
                {
                    a.Act=FaunaAct.Tamp;
                    a.ActAge=(float)handling;
                    double split=visit.start+Split;
                    a.Nut=now<split;
                    if(continuous && previous<split && now>=split) state.crack=true;
                }
                else if(visit.recover || handling<dig)
                {
                    a.Act=FaunaAct.Dig;
                    a.ActAge=(float)handling;
                    a.Nut=visit.recover?handling>=Handling-.5:handling<1.6;
                }
                else
                {
                    a.Act=FaunaAct.Tamp;
                    a.ActAge=(float)(handling-dig);
                }
                state.called=called;
                state.pose=a;
            }
        }
    }
}
