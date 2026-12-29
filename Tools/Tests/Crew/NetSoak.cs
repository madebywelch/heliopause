using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Heliopause
{
    // Many simulated pilots around one host, on virtual time and bad links. It
    // uses the game's own snapshots, clock and wire, and no scene. Traffic, host
    // time and garbage are measured. Every view must end exactly on the truth.
    internal static class NetSoak
    {
        sealed class Peer
        {
            internal int Number,Cuts;
            internal CrewPilot[] View;
            internal CrewFrame Mine;
            internal CrewSnapshots Out=new();
            // Each side of a connection keeps its own half.
            internal CrewSnapshots.Link Here,There;
            internal CrewInterest.List Near=new();
            internal readonly CrewBudget Budget=new();
            internal BadLink Up,Down;
            internal BinarySystem.CrewClock Clock=new();
            internal CrewProbe Probe=new();
            internal readonly Queue<(double sent,double epoch,double arrives)> Answers=new();
            internal double Skew;
        }

        // Where pilot k really is. A closed form, so an observer's error is
        // measured against the truth and not against another simulation.
        static CrewFrame Truth(int k,double t,bool still)
        {
            if(still) t=1e4;
            var f=NetChecks.Parked(k,2000+60*(k%8),-3000+60*(k/8));
            f.Epoch=t;
            double a=t*.23+k;
            switch(k%4)
            {
                case 0: // Parked, with someone walking about outside.
                    f.Outside=true;
                    f.Feet=new((float)(12+4*Math.Cos(a)),-2,(float)(4*Math.Sin(a)));
                    f.Walking=new((float)(-.92*Math.Sin(a)),0,(float)(.92*Math.Cos(a)));
                    // The ship settles a little on its struts.
                    f.Altitude+=.02*Math.Sin(t*1.3);
                    break;
                case 1: // Parked and quiet. A door every twenty seconds.
                    double door=t%20;
                    f.HatchOpen=door<10;
                    f.Door=(float)Math.Clamp(door<10?door/1.5:1-(door-10)/1.5,0,1);
                    break;
                case 2: // Low flight in a wide circle.
                    const double radius=400,speed=60;
                    double s=t*speed/radius+k;
                    f.Landed=false;
                    f.Latitude+=radius*Math.Cos(s)/OceanWorld.Radius;
                    f.Longitude+=radius*Math.Sin(s)/OceanWorld.Radius;
                    f.Altitude=140+20*Math.Sin(t*.4);
                    f.Velocity=new((float)(-speed*Math.Sin(s)),(float)(8*Math.Cos(t*.4)),(float)(speed*Math.Cos(s)));
                    f.Rotation=new(0,(float)Math.Sin(-s*.5),0,(float)Math.Cos(-s*.5));
                    f.Limiter=f.Drive=f.Output=(float)(.5+.3*Math.Sin(t));
                    f.Engine=true;
                    break;
                default: // Orbit.
                    double w=1700/(OceanWorld.Radius+250000);
                    f.Landed=false; f.Orbit=true; f.Gear=false;
                    f.Altitude=250000;
                    f.Latitude=.4*Math.Sin(t*w+k);
                    f.Longitude=Math.IEEERemainder(t*w*1.1+k,2*Math.PI);
                    f.Velocity=new((float)(1700*.4*Math.Cos(t*w+k)),0,(float)(1700*1.1*Math.Cos(f.Latitude)));
                    f.Engine=true;
                    f.Drive=f.Output=.2f;
                    break;
            }
            if(still) { f.Velocity=f.Walking=Vector3.zero; }
            if(f.Outside) f.Stand(f,false);
            return f;
        }

        // Everybody on one square, a crowd of walkers four square metres each
        // with some on trikes, their ships in a field around it. The first is a
        // ship that flies over.
        static CrewFrame Square(int k,double t,bool still)
        {
            if(still) t=1e4;
            double field=60+Math.Sqrt(k*41.0*41.0/Math.PI),turn=k*2.399963229728653;
            var f=NetChecks.Parked(k,2000+field*Math.Cos(turn),-3000+field*Math.Sin(turn));
            f.Epoch=t;
            if(k%50==7)
            {
                double s=t*50/300+k;
                f.Landed=false; f.Engine=true;
                f.Latitude=(2000+300*Math.Cos(s))/OceanWorld.Radius; f.Longitude=(-3000+300*Math.Sin(s))/OceanWorld.Radius; f.Altitude=90+k%7*10;
                if(!still) f.Velocity=new((float)(-50*Math.Sin(s)),0,(float)(50*Math.Cos(s)));
                f.Rotation=new(0,(float)Math.Sin(-s*.5),0,(float)Math.Cos(-s*.5));
                f.Drive=f.Output=(float)(.5+.3*Math.Sin(t));
                return f;
            }
            double r=Math.Sqrt(k*4/Math.PI),e=2000+r*Math.Cos(turn),n=-3000+r*Math.Sin(turn),yaw,speed;
            if(k%20==3) { double w=t*12/80+k; e=2000+80*Math.Cos(w); n=-3000+80*Math.Sin(w); yaw=-w; speed=12; }
            else if(k%7==1) { yaw=k; speed=0; }
            else { double w=t*.23+k; e+=4*Math.Cos(w); n+=4*Math.Sin(w); yaw=-w; speed=.92; }
            f.Outside=f.Grounded=true;
            f.Spot=new Place(0,e,n,10.5);
            f.Heading=new(0,(float)Math.Sin(yaw*.5),0,(float)Math.Cos(yaw*.5));
            f.Pitch=speed==0?0:(float)(5*Math.Sin(t*.5+k));
            if(!still) f.Stride=new((float)(speed*Math.Sin(yaw)),0,(float)(speed*Math.Cos(yaw)));
            f.Feet=Vector3.zero;
            return f;
        }

        internal static void Run(Action<string> print,string only="")
        {
            var tcp=new BadLink.Weather { Delay=.0005,Ordered=true };
            var home=new BadLink.Weather { Delay=.04,Jitter=.02,Loss=.01,Retry=.12,Ordered=true };
            var far=new BadLink.Weather { Delay=.1,Jitter=.04,Loss=.02,Retry=.25,Ordered=true };
            var datagram=new BadLink.Weather { Delay=.1,Jitter=.08,Loss=.1,Repeat=.05 };
            foreach(var (name,peers,weather,trouble) in new[]
            {
                ("lan-4",4,tcp,false),("home-4",4,home,true),("far-4",4,far,true),("datagram-4",4,datagram,true),
                ("reach-16",16,home,true),("reach-64",64,home,true),("square-10",10,home,true),("square-30",30,home,true),("square-100",100,home,true),("home-16",16,home,true),("datagram-16",16,datagram,true),("home-64",64,home,true),("square-300",300,home,true)
            })
                if(only=="" && peers<300 || only!="" && name.StartsWith(only,StringComparison.Ordinal)) One(print,name,peers,weather,trouble);
        }

        static void One(Action<string> print,string name,int count,BadLink.Weather weather,bool trouble)
        {
            const byte tag=6;
            bool square=name.StartsWith("square",StringComparison.Ordinal),reach=square || name.StartsWith("reach",StringComparison.Ordinal);
            CrewFrame Truth(int k,double t,bool still) => square ? Square(k,t,still) : NetSoak.Truth(k,t,still);
            var interest=new CrewInterest();
            double length=count>=100?40:120;
            const double begin=10000,frame=1/60d,interval=1/15d;
            var host=new CrewPilot[count];
            for(int i=0;i<count;i++) host[i]=new CrewPilot { Peer=i,Aboard=i };
            host[0].Frame=Truth(0,begin,false);
            var output=new CrewSnapshots();
            var peers=new Peer[count-1];
            var random=new System.Random(41);
            CrewPilot[] Nobody()
            {
                var view=new CrewPilot[count];
                for(int i=0;i<count;i++) view[i]=new CrewPilot { Peer=i,Aboard=i };
                return view;
            }
            for(int i=0;i<peers.Length;i++)
            {
                peers[i]=new Peer { Here=new(weather.Ordered),There=new(weather.Ordered),Number=i+1,View=Nobody(),Skew=(random.NextDouble()-.5)*3,
                    Up=new BadLink(100+i,weather),Down=new BadLink(500+i,weather) };
                peers[i].Clock.Start(begin-weather.Delay,begin+peers[i].Skew);
            }
            var news=new List<CrewSnapshots.Update>();
            var watch=new Stopwatch();
            var ages=new List<double>();
            var first=new List<double>();
            var rest=new List<double>();
            var clocks=new List<double>();
            double worstState=0,worstHitch=0,due=begin;
            int sends=0,malformed=0,ignored=0,cuts=0;
            long garbage=0,upBytes=0,downBytes=0,busiest=0;
            var second=new long[peers.Length];
            double mark=begin+1;
            double end=begin+length,close=end+12;
            for(double t=begin;t<close;t+=frame)
            {
                bool still=t>=end;
                if(still)
                {
                    // Calm the network and the pilots, then require agreement.
                    foreach(var p in peers) { p.Up.Now=p.Down.Now=new() { Delay=.02,Ordered=true }; p.Up.Down=p.Down.Down=false; }
                }
                else if(trouble)
                    foreach(var p in peers)
                    {
                        // Everyone loses the link completely now and then, and
                        // stalls for five seconds at some other time.
                        double phase=(t-begin+p.Number*7)%60;
                        p.Up.Down=p.Down.Down=false;
                        if(phase is >20 and <25)
                        {
                            if(weather.Ordered) { p.Up.Now.Delay=p.Down.Now.Delay=25-phase+weather.Delay; }
                            else p.Up.Down=p.Down.Down=true;
                        }
                        else p.Up.Now.Delay=p.Down.Now.Delay=weather.Delay;
                        int cut=(int)((t-begin+p.Number*11)/45);
                        if(cut==p.Cuts) continue;
                        p.Cuts=cut;
                        if(t-begin<1) continue;
                        // A dead socket and a new one. The number stays.
                        cuts++;
                        p.Up.Cut(); p.Down.Cut();
                        p.Here=new(weather.Ordered); p.There=new(weather.Ordered); p.Near=new();
                        p.Out=new();
                        p.View=Nobody();
                        output.Forget(p.Number);
                        host[p.Number]=new CrewPilot { Peer=p.Number,Aboard=p.Number };
                        foreach(var other in peers) if(other!=p) other.View[p.Number]=new CrewPilot { Peer=p.Number,Aboard=p.Number };
                    }

                foreach(var p in peers)
                {
                    double local=t+p.Skew;
                    if(p.Probe.Due(local))
                    {
                        double there=weather.Delay+weather.Jitter*random.NextDouble(),back=weather.Delay+weather.Jitter*random.NextDouble();
                        p.Answers.Enqueue((local,t+there,local+there+back));
                    }
                    while(p.Answers.Count!=0 && p.Answers.Peek().arrives<=local)
                    {
                        var a=p.Answers.Dequeue();
                        p.Probe.Answer(a.sent,a.arrives,a.epoch,0,0,p.Clock,local);
                    }
                    double mine=p.Clock.At(local);
                    if(t>begin+15 && !still) clocks.Add(Math.Abs(mine-t));
                    while(p.Down.Receive(t,out var packet))
                    {
                        var result=p.Out.Read(p.Here,packet,id=>id<count && id!=p.Number?p.View[id]:null,news);
                        if(result==CrewSnapshots.Result.Malformed) malformed++;
                        if(result==CrewSnapshots.Result.Ignored) ignored++;
                        foreach(var update in news)
                        {
                            var pilot=update.Pilot;
                            pilot.Frame=update.Frame;
                            pilot.Heard=true;
                            if(!still && t<end-6)
                            {
                                // Changes round to 4 mm for ships and 8 for feet.
                                // Rounding, relaying and merging together must
                                // give back what the owner saw at that instant.
                                var truth=Truth(pilot.Peer,update.Frame.Epoch,false);
                                double error=(update.Parts&1)!=0?Place.Distance(Place.Of(truth),Place.Of(update.Frame)):0;
                                if(update.Frame.Grounded && (update.Parts&8)!=0) error=Math.Max(error,Place.Distance(truth.Spot,update.Frame.Spot));
                                worstState=Math.Max(worstState,error);
                            }
                        }
                    }
                    if(!still && t>begin+15)
                        foreach(var pilot in p.View)
                            if(square)
                            {
                                if(p.Number%10!=1 || pilot.Peer==p.Number || !pilot.Heard || pilot.Peer%50!=7 && pilot.Peer%7==1) continue;
                                int rank=p.Near.Pilots.FindIndex(x=>x.Pilot==pilot.Peer);
                                (rank<0?rest:rank<CrewInterest.Nearest?first:rank<CrewInterest.Closest?ages:rest).Add(t-pilot.Frame.Epoch);
                            }
                            else if(pilot.Peer!=p.Number && pilot.Heard && pilot.Peer%4>=2)
                            {
                                double age=t-pilot.Frame.Epoch;
                                ages.Add(age);
                                // How far a held pose is from the truth now. This
                                // is what playback has to hide.
                                if(pilot.Peer%4==2) worstHitch=Math.Max(worstHitch,Math.Min(5,Math.Max(0,age))*60);
                            }
                }

                if(t<due) continue;
                due+=interval;
                foreach(var p in peers)
                {
                    p.Mine=Truth(p.Number,still?end:p.Clock.At(t+p.Skew),still);
                    p.Mine.Epoch=still?t:p.Mine.Epoch;
                    p.Out.Observe(p.Number,p.Mine);
                    var bytes=p.Out.Write(p.Here,Math.Max(0,p.Mine.Epoch),tag);
                    if(bytes.Length!=0) p.Up.Send(t,bytes);
                }
                long before=GC.GetAllocatedBytesForCurrentThread(),aside=0;
                watch.Start();
                foreach(var p in peers)
                    while(p.Up.Receive(t,out var packet))
                    {
                        var result=output.Read(p.There,packet,id=>id==p.Number?host[id]:null,news);
                        if(result==CrewSnapshots.Result.Malformed) malformed++;
                        if(result==CrewSnapshots.Result.Ignored) ignored++;
                        foreach(var update in news) { update.Pilot.Frame=update.Frame; update.Pilot.Heard=true; }
                    }
                host[0].Frame=Truth(0,still?end:t,still);
                host[0].Frame.Epoch=t;
                host[0].Heard=true;
                foreach(var pilot in host) if(pilot.Heard) output.Observe(pilot.Peer,pilot.Frame,t);
                if(reach) { interest.Clear(); foreach(var pilot in host) interest.Add(pilot,host[pilot.Aboard]); }
                foreach(var p in peers)
                {
                    if(reach && interest.Stale(p.Near,p.Number,t)) interest.Make(p.Near,p.Number,t);
                    p.Budget.Tick(t,0,double.PositiveInfinity);
                    var bytes=output.Write(p.There,t,tag,p.Number,reach?p.Near:null,reach?p.Budget.Room:CrewSnapshots.Budget);
                    p.Budget.Spend(bytes.Length+4);
                    if(bytes.Length==0) continue;
                    watch.Stop();
                    long copy=GC.GetAllocatedBytesForCurrentThread();
                    p.Down.Send(t,bytes);
                    aside+=GC.GetAllocatedBytesForCurrentThread()-copy;
                    second[p.Number-1]+=bytes.Length+4;
                    watch.Start();
                }
                watch.Stop();
                garbage+=GC.GetAllocatedBytesForCurrentThread()-before-aside;
                sends++;
                if(t>=mark)
                {
                    mark+=1;
                    for(int i=0;i<second.Length;i++) { busiest=Math.Max(busiest,second[i]); second[i]=0; }
                }
                if(t<end) { upBytes=downBytes=0; foreach(var p in peers) { upBytes+=p.Up.Bytes+4*p.Up.Packets; downBytes+=p.Down.Bytes+4*p.Down.Packets; } }
            }

            // Compare what every pilot sees with what the owner would send.
            var w=CrewWire.Writer(256);
            var x=CrewWire.Writer(256);
            int differ=0;
            foreach(var p in peers)
                for(int k=0;k<count;k++)
                {
                    if(k==p.Number) continue;
                    var truth=Truth(k,end,true);
                    var seen=p.View[k].Frame;
                    for(int i=0;i<CrewFrame.Parts;i++)
                    {
                        // Only people aboard hear about the cabin.
                        if(reach && (CrewFrame.Part)i is CrewFrame.Part.Cabin or CrewFrame.Part.Passage) continue;
                        CrewFrame.Walk((CrewFrame.Part)i,w.Write(),ref truth);
                        CrewFrame.Walk((CrewFrame.Part)i,x.Write(),ref seen);
                        if(w.Written.SequenceEqual(x.Written)) continue;
                        differ++;
                        print($"SOAK {name} pilot {p.Number} sees the {(CrewFrame.Part)i} of {k} differently, last heard {end-p.View[k].Frame.Epoch:F2} s before the end");
                    }
                }
            ages.Sort();
            first.Sort();
            rest.Sort();
            clocks.Sort();
            double At(List<double> list,double q) => list.Count==0?0:list[(int)Math.Min(list.Count-1,list.Count*q)];
            int guests=peers.Length;
            print(FormattableString.Invariant($"SOAK {name} pilots {count}, {length:F0} s, {cuts} reconnects. Per guest down {downBytes/length/guests/1000:F2} KB/s, busiest second {busiest/1000d:F2} KB, up {upBytes/length/guests/1000:F2} KB/s. Host up {downBytes/length/1000:F1} KB/s."));
            print(FormattableString.Invariant($"SOAK {name} host {watch.Elapsed.TotalMilliseconds/sends:F4} ms and {(garbage==0?"unmeasured":(garbage/sends)+" B")} garbage per send. State error {worstState*1000:F2} mm. Age of flying ships p50 {At(ages,.5)*1000:F0} p95 {At(ages,.95)*1000:F0} max {At(ages,1)*1000:F0} ms. Clock p95 {At(clocks,.95)*1000:F1} max {At(clocks,1)*1000:F1} ms. Ignored {ignored}, malformed {malformed}, parts that differ at the end {differ}."));
            if(square) print(FormattableString.Invariant($"SOAK {name} age of moving people, p50 and p95: nearest {CrewInterest.Nearest} {At(first,.5)*1000:F0} {At(first,.95)*1000:F0}, next {CrewInterest.Closest-CrewInterest.Nearest} {At(ages,.5)*1000:F0} {At(ages,.95)*1000:F0}, the rest {At(rest,.5)*1000:F0} {At(rest,.95)*1000:F0} ms"));
            // Ground truth is evaluated on the owner's clock, which can be a
            // few milliseconds from the host's. The error above excludes that.
            if(malformed!=0 || differ!=0) throw new InvalidOperationException($"{name} did not converge");
            if(worstState>.02) throw new InvalidOperationException($"{name} moved a pose by {worstState*1000:F1} mm");
        }
    }
}
