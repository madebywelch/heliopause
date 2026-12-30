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

        void LeavePocketbills()
        {
            foreach(var flock in pocketbills.Values) flock.Dispose();
            pocketbills.Clear();
        }

        void Pocketbills(double east,double north,bool draw)
        {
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
            for(int i=x-1;i<=x+1;i++)
            for(int j=z-1;j<=z+1;j++)
            {
                var crop=flora.NutCrop(i,j,year);
                pocketbills.TryGetValue((i,j),out var flock);
                if(flock?.crop!=crop)
                {
                    flock?.Dispose();
                    pocketbills.Remove((i,j));
                    if(crop==null || Birds(crop)==0) continue;
                    pocketbills[(i,j)]=flock=new PocketbillFlock(crop,game);
                }
                flock?.Draw(this,now);
            }
        }

        sealed class PocketbillFlock : IDisposable
        {
            internal readonly KeepnutCrop crop;
            readonly FeedingStone stone;
            readonly GameObject bank=new("Pocketbill flock");
            readonly PocketbillAudio sounds;
            readonly HashSet<RootSite> shrubs=new();
            readonly List<Visit>[] routes;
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
                for(int i=0;i<routes.Length;i++) routes[i]=new();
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
                if(!OceanWorld.TryFloor(x,z,out y) || y<0 || OceanWorld.OverlapsRock(x,z,.16f) ||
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
                    LifeAtlas.Survey(deme);
                    hunter=LifeAtlas.Key(deme,64);
                    until=LifeScript.Event(hunter,now,out hunt)?hunt.Start+hunt.Length:double.PositiveInfinity;
                }
                return Shelter(hunt,now,x,z);
            }

            internal void Draw(FaunaField field,double now)
            {
                foreach(var root in shrubs)
                {
                    if(!Stone(root,out double x,out double z,out float y,out var normal)) continue;
                    var at=field.inverse*field.Relative(x,z,y);
                    if((at-field.game.eyes.transform.position).sqrMagnitude>32*32) continue;
                    var turn=field.inverse*Quaternion.FromToRotation(Vector3.up,normal);
                    stone.Draw(Matrix4x4.TRS(at,turn,Vector3.one),crop,root,now);
                }
                for(int i=0;i<routes.Length;i++) Bird(field,i,now);
                previous=now;
            }

            void Bird(FaunaField field,int bird,double now)
            {
                var route=routes[bird];
                int lo=0,hi=route.Count;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(route[mid].end<=now) lo=mid+1;
                    else hi=mid;
                }
                if(lo==route.Count) return;
                var visit=route[lo];
                FloraField.NutPoint(visit.root,out double x,out double z);
                double age=now-visit.start;
                double toX,toZ,duration=visit.leg;
                bool between=age<0;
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

                double work=visit.store?Handling:PocketbillMotion.Period;
                double handling=age-duration;
                bool back=!between && handling>=work;
                double moving=back?handling-work:age;
                double t=Math.Min(1,moving/duration);
                if(back) t=1-t;
                double e=x+(toX-x)*t,n=z+(toZ-z)*t;
                if(!Floor(e,n,out float y,out var normal) || Hiding(e,n,now)) return;
                if(!between && !visit.store) y+=FeedingStone.Top*(float)t;
                var at=field.inverse*field.Relative(e,n,y);
                float range=(at-field.game.eyes.transform.position).sqrMagnitude;
                if(range>32*32) return;
                var dir=new Vector2((float)(toX-x),(float)(toZ-z));
                float distance=dir.magnitude;
                dir=dir.normalized*(back?-1:1);
                float size=FaunaModels.Build(FaunaKinds.Pocketbill).Size;
                var a=new FaunaContact {
                    Id=LifeHash.Of((uint)visit.root.Item1,(uint)visit.root.Item2,(uint)bird,741),
                    Species=FaunaKinds.Pocketbill,Scale=size,FullScale=size,Maturity=1,Vitality=1,
                    East=e,North=n,Position=at,Normal=field.inverse*normal,Up=field.inverse*Vector3.up,
                    Travel=dir,Forward=field.inverse*new Vector3(dir.x,0,dir.y)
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
                        sounds.Tamp(field.game,field.inverse*field.Relative(toX,toZ,soil));
                }
                if(between || handling<0 || back)
                {
                    a.Speed=(float)(distance/duration);
                    a.Phase=2*Mathf.PI*(float)(moving/PocketbillMotion.Period);
                    a.Nut=!between && (back==visit.recover);
                }
                else if(!visit.store)
                {
                    a.Act=FaunaAct.Tamp;
                    a.ActAge=(float)handling;
                    double split=visit.start+Split;
                    a.Nut=now<split;
                    if(continuous && previous<split && now>=split) sounds.Crack(field.game,at);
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
                field.models.Draw(in a,range<12*12,(float)(now%4096));
                field.Rendered++;
            }
        }
    }
}
