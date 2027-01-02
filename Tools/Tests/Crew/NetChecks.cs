using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        sealed class RosterSink : CrewHost.Output
        {
            internal int Waiting;
            internal readonly List<byte[]> Pages=new();
            public int Backlog(int socket) => Waiting;
            public void Send(int socket,ReadOnlySpan<byte> bytes) => Pages.Add(bytes.ToArray());
            public void Reject(int socket,string reason) => throw new InvalidOperationException(reason);
            public void Admit(int socket) { }
            public void Refuse(int socket,CrewRefusal reason,string build) { }
            public void Arrived(CrewPilot pilot,bool resumed) { }
            public void Interrupted(CrewPilot pilot) { }
            public void Leaving(int peer) { }
            public void Departed(CrewPilot pilot) { }
        }

        internal static void CheckRosterPacing(Action<bool,string> check)
        {
            var sink=new RosterSink();
            var host=new CrewHost(sink);
            var member=new CrewHost.Member(1);
            member.Roster.Front=true; // No weather panel in this check.
            host.members.Add(1,member);
            host.pilots.Add(1,1);
            var pilots=new CrewPilot[5];
            for(int i=0;i<pilots.Length;i++)
            {
                var pilot=pilots[i]=CrewHost.NewPilot(i,i,"Pilot "+i);
                pilot.Ship=ShipType.Swift.Id;
                pilot.Freight=new Shipment[CourierManifest.Limit];
                for(int j=0;j<pilot.Freight.Length;j++)
                {
                    var box=pilot.Freight[j]=Shipment.EmptyBox();
                    box.Slot=j;
                    box.Turn=Quaternion.identity;
                    box.Rest=new Vector3(j%4,0,j/4);
                    box.Condition=1;
                    box.Lumps=new ItemStack[4];
                    for(int k=0;k<4;k++) box.Lumps[k]=new ItemStack { Item=Inventory.Tool.Ore,Count=(byte)(k==3?5:20),Charge=2 };
                }
            }
            host.Pilots=pilots;
            var guest=new CrewSession(null);
            guest.Me=CrewHost.NewPilot(1,1,"Joining");
            guest.Me.Ship=ShipType.Swift.Id;
            guest.Pilots=new[]{guest.Me};
            void Exchange(bool changed) => host.ExchangeRoster(changed,default,Array.Empty<Vector2Int>());
            Exchange(true);
            check(sink.Pages.Count==1 && guest.ReadRoster(sink.Pages[0]) && !guest.heard && guest.Me.Name=="Joining",
                "the first page leaves the live roster alone");
            sink.Waiting=32768;
            pilots[4].Freight[0].Revision++;
            Exchange(true);
            check(sink.Pages.Count==1,"a busy socket holds the next page");
            sink.Waiting=0;
            for(int i=0;i<30 && member.Roster.Pending.Count!=0;i++)
            {
                member.Budget.Tick(i*.25,0,CrewBudget.Most);
                Exchange(false);
            }
            int bytes=0;
            bool original=false;
            for(int i=0;i<sink.Pages.Count;i++)
            {
                if(!guest.heard) bytes+=sink.Pages[i].Length;
                if(i!=0 && !guest.ReadRoster(sink.Pages[i])) throw new InvalidOperationException("Bad roster page");
                if(guest.heard && !original) original=guest.Find(4).Freight[0].Revision==0;
            }
            check(original && guest.Find(4).Freight[0].Revision==1 && bytes*301/pilots.Length>1024*1024,
                $"five full holds took {bytes} bytes and the revision followed the complete roster");
        }
    }

    // The networking primitives without a game around them.
    internal static class NetChecks
    {
        static Action<bool,string> verify;

        internal static void Run(Action<bool,string> check)
        {
            verify=check;
            Wire();
            Places();
            Ground();
            Golden(check);
            Snapshots();
            Requests();
            Seats();
            CrewSession.CheckRosterPacing(check);
            Probe();
            Playback();
            Lists();
            AnimalRoutes();
            Transitions();
            Kept();
            Shares();
            Spread(9);
            Spread(99);
            Adrift();
            Collisions();
            Fuzz();
            ChatChecks.Run(check);
        }

        static Quaternion Yaw(double turn) => new(0,(float)Math.Sin(turn*.5),0,(float)Math.Cos(turn*.5));
        static Quaternion Any(System.Random r)
        {
            double a=r.NextDouble()-.5,b=r.NextDouble()-.5,c=r.NextDouble()-.5,d=r.NextDouble()-.5;
            double n=1/Math.Sqrt(a*a+b*b+c*c+d*d);
            return new((float)(a*n),(float)(b*n),(float)(c*n),(float)(d*n));
        }

        // A parked, powered, fully supplied ship with its pilot at the helm.
        internal static CrewFrame Parked(int pilot,double east=1200,double north=-3400) => new()
        {
            World=0,Latitude=east/OceanWorld.RadiusOf(0),Longitude=north/OceanWorld.RadiusOf(0),Altitude=12.5,Epoch=10,
            Rotation=Quaternion.identity,Facing=Quaternion.identity,Heading=Quaternion.identity,Warp=1,Landed=true,Gear=true,
            Deck=pilot,Feet=new(.1f,.04f,2.5f),Power=100,Integrity=100,Water=WaterState.Full,
            Air=new() { Present=true,CabinPressure=101.3f,CabinOxygen=100,EngineeringPressure=101.3f,EngineeringOxygen=100,
                CargoPressure=101.3f,CargoOxygen=100,WetPressure=101.3f,WetOxygen=100 }
        };

        static CrewFrame Shaken(System.Random r,int pilot)
        {
            float F() => (float)r.NextDouble();
            bool B() => r.Next(2)==0;
            var f=Parked(pilot);
            f.World=r.Next(OceanWorld.WorldCount);
            f.Latitude=(r.NextDouble()-.5)*Math.PI; f.Longitude=(r.NextDouble()-.5)*2*Math.PI;
            f.Orbit=B();
            f.Altitude=f.Orbit?200000+r.NextDouble()*1e9:r.NextDouble()*60000;
            f.Landed=!f.Orbit && B(); f.Afloat=!f.Orbit && !f.Landed && B();
            f.Warp=B()?1:30;
            f.Rotation=Any(r); f.Facing=Any(r);
            f.Velocity=new Vector3(F()-.5f,F()-.5f,F()-.5f)*(B()?80:9000);
            f.Feet=new Vector3(F()-.5f,F()-.5f,F()-.5f)*30; f.Walking=new Vector3(F()-.5f,0,F()-.5f)*6;
            f.Pitch=(F()-.5f)*160; f.Drive=F(); f.Limiter=F(); f.Spool=F(); f.Output=F(); f.Draw=F()*9000;
            f.Door=F(); f.Ramp=F(); f.RampProgress=F(); f.RampSlope=F()*35; f.RampPitch=F()*82-68; f.RampExtension=F()*.989f;
            f.BayProgress=F(); f.CargoDoorProgress=F(); f.WetProgress=F();
            f.HatchOpen=B(); f.BayOpen=B(); f.WetOpen=B(); f.DoorsLocked=B(); f.Lights=B(); f.DeckLight=B(); f.RampBlocked=B();
            f.Water.Draw(r.NextDouble()*1800,true,true,true);
            f.Air.CabinPressure=F()*101.3f; f.Air.CabinOxygen=F()*f.Air.CabinPressure*.98f;
            f.Power=F()*100; f.Integrity=F()*100; f.ReactorOn=true; f.ReactorBoost=B(); f.ReactorHeat=F(); f.ReactorKW=F()*Reactor.RatedKW;
            f.Outside=B();
            f.Epoch=r.NextDouble()*1e7;
            f.Rail=r.Next(3);
            f.Floating=B();
            f.Gripping=f.Floating && f.Lights;
            if(f.Rail!=0) { f.Line=F()*32; f.Hauling=B(); }
            if(f.Outside) f.Stand(f,B());
            return f;
        }

        // From the vector part. The dot product cannot resolve small angles.
        internal static float Angle(Quaternion a,Quaternion b)
        {
            double x=(double)a.w*b.x-(double)a.x*b.w-(double)a.y*b.z+(double)a.z*b.y;
            double y=(double)a.w*b.y+(double)a.x*b.z-(double)a.y*b.w-(double)a.z*b.x;
            double z=(double)a.w*b.z-(double)a.x*b.y+(double)a.y*b.x-(double)a.z*b.w;
            return (float)(2*Math.Asin(Math.Min(1,Math.Sqrt(x*x+y*y+z*z))));
        }

        static void Wire()
        {
            var r=new System.Random(7);
            var w=CrewWire.Writer(256);
            var read=new CrewWire();
            float metres=0,turn=0;
            int ties=0;
            for(int n=0;n<4000;n++)
            {
                var f=Shaken(r,3);
                if(!CrewFrame.Valid(f)) throw new InvalidOperationException("fixture frame "+n);
                var back=new CrewFrame { Epoch=f.Epoch };
                for(int i=0;i<CrewFrame.Parts;i++)
                {
                    var copy=f;
                    CrewFrame.Walk((CrewFrame.Part)i,w.Write(),ref copy);
                    var first=w.Written.ToArray();
                    CrewFrame.Walk((CrewFrame.Part)i,read.Read(first),ref back);
                    if(!w.Ok || !read.Finished) throw new InvalidOperationException($"{(CrewFrame.Part)i} of frame {n} did not survive");
                    var again=back;
                    CrewFrame.Walk((CrewFrame.Part)i,w.Write(),ref again);
                    if(w.Written.SequenceEqual(first)) continue;
                    // Two attitude components can tie for largest, and rounding
                    // may pick the other. The turn itself must not wander.
                    var third=new CrewFrame();
                    CrewFrame.Walk((CrewFrame.Part)i,read.Read(w.Written.ToArray()),ref third);
                    if(i!=0 || Angle(third.Rotation,back.Rotation)>.00005f || ++ties>8)
                        throw new InvalidOperationException($"{(CrewFrame.Part)i} changed when relayed, frame {n}");
                }
                if(!CrewFrame.Valid(back)) throw new InvalidOperationException("rounded frame broke a rule, frame "+n);
                double reach=OceanWorld.RadiusOf(f.World)+f.Altitude;
                metres=Math.Max(metres,(float)(reach*Math.Max(Math.Abs(f.Latitude-back.Latitude),Math.Abs(f.Longitude-back.Longitude))));
                turn=Math.Max(turn,Angle(f.Rotation,back.Rotation));
                if(f.HatchOpen!=back.HatchOpen || f.Warp!=back.Warp || f.World!=back.World || f.Outside!=back.Outside ||
                    f.Grounded!=back.Grounded || f.Floating!=back.Floating || f.Gripping!=back.Gripping || f.Rail!=back.Rail || f.Hauling!=back.Hauling || Math.Abs(f.Line-back.Line)>.02f || Math.Abs(f.Altitude-back.Altitude)>.001 || (f.Velocity-back.Velocity).magnitude>.02f ||
                    Math.Abs(f.Water.Grey-back.Water.Grey)>.0002 || Math.Abs(f.Air.CabinOxygen-back.Air.CabinOxygen)>.03f ||
                    Math.Abs(f.Door-back.Door)>.0001f || f.RampBlocked!=back.RampBlocked)
                    throw new InvalidOperationException("a field moved, frame "+n);
            }
            verify(metres<.001f && turn<.00005f,$"4000 frames survive the wire within {metres*1000:F3} mm and {turn*1000:F3} mrad, and relay bit for bit but for {ties} attitude ties");

            var full=Parked(1);
            var rest=new CrewFrame();
            for(int i=0;i<CrewFrame.Parts;i++)
            {
                CrewFrame.Walk((CrewFrame.Part)i,w.Write(),ref full);
                CrewFrame.Walk((CrewFrame.Part)i,read.Read(w.Written.ToArray()),ref rest);
            }
            verify(rest.Velocity==Vector3.zero && rest.Air.CabinOxygen==100 && rest.Air.CabinPressure==101.3f &&
                rest.Water.Fresh==WaterState.FreshCapacity && rest.Water.Grey==0 && rest.Door==0 && rest.Power==100,
                "rest, full and shut arrive exactly");
            foreach(var spoil in new Func<CrewFrame,CrewFrame>[] {
                f=>{f.Altitude=double.NaN;return f;}, f=>{f.Latitude=2;return f;}, f=>{f.Rotation=default;return f;},
                f=>{f.Velocity.x=float.PositiveInfinity;return f;}, f=>{f.Velocity=Vector3.one*300000;return f;}, f=>{f.Warp=2;return f;},
                f=>{f.World=99;return f;}, f=>{f.Pitch=91;return f;}, f=>{f.Air.Leaks=16;return f;}, f=>{f.Door=1.01f;return f;} })
                if(CrewFrame.Valid(spoil(full))) throw new InvalidOperationException("accepted a spoiled frame");
            verify(CrewFrame.Valid(full),"ten kinds of spoiled frame have no encoding");
        }

        static void Places()
        {
            double radius=OceanWorld.RadiusOf(0);
            double turn=2*Math.PI*radius, other=2*Math.PI*OceanWorld.RadiusOf(1);
            var over=new Place(0,turn*.25+100,50,3);
            verify(Math.Abs(over.East-(turn*.25-100))<1e-6 && Math.Abs(Math.Abs(over.North)-(turn*.5-50))<1e-6 &&
                Math.Abs(new Place(1,0,other*.5+7,0).North-(7-other*.5))<1e-6 && Place.Valid(0,over.East,over.North),
                "walking over a pole or the date line still has an address");
            bool Refused(int world,double east,double level)
            {
                try { _=new Place(world,east,0,level); return false; } catch(ArgumentException) { return true; }
            }
            verify(Refused(-1,0,0) && Refused(OceanWorld.WorldCount,0,0) && Refused(0,double.NaN,0) && Refused(0,0,double.NaN) &&
                !Place.Valid(0,turn*.25+1,0) && Place.Valid(0,turn*.25+1,0,2) && !Place.Valid(0,0,double.NaN,1e9),
                "an address off the planet cannot be made");
            var r=new System.Random(11);
            double worst=0;
            for(int i=0;i<5000;i++)
            {
                int world=i%OceanWorld.WorldCount;
                turn=2*Math.PI*OceanWorld.RadiusOf(world);
                var start=new Place(world,(r.NextDouble()-.5)*turn*(i%7==0?.49999:.45),(r.NextDouble()-.5)*turn,r.NextDouble()*9000);
                var step=new Vector3((float)(r.NextDouble()-.5),(float)(r.NextDouble()-.5)*.2f,(float)(r.NextDouble()-.5))*(i%2==0?40:3000);
                if(!CrewCoordinates.Translate(start,start.Offset(step),out var back,out _)) throw new InvalidOperationException("lost a place");
                worst=Math.Max(worst,(back-step).magnitude/Math.Max(1,step.magnitude/1000));
            }
            verify(worst<.001,$"stepping out and measuring back agree within {worst*1000:F3} mm per km");

            // Terrain is laid out in east and north metres at every latitude.
            // A friend has to stand on the same metres, or they float beside a hill.
            double adrift=0;
            foreach(double latitude in new[]{0,.6045972,-1.3,1.55})
            foreach(double longitude in new[]{1.5646,Math.PI})
            foreach(float metres in new[]{60f,-400f})
            {
                var berth=Parked(1,latitude*radius,longitude*radius-30);
                var next=Parked(2,latitude*radius+20,longitude*radius-30+metres);
                if(!CrewCoordinates.Relative(berth,next,out var hull,out _) || !CrewCoordinates.Relative(berth,Place.Of(next),out var boots,out _)) throw new InvalidOperationException("lost a neighbour");
                var grid=new Vector2(20,metres);
                foreach(var met in new[]{hull,boots}) adrift=Math.Max(adrift,(new Vector2(met.x,met.z)-grid).magnitude);
            }
            verify(adrift<.06,$"a neighbour stands on the ground they landed on, within {adrift*1000:F0} mm at any latitude");
            double level=OceanWorld.Shape(0).Contact+(OceanWorld.LocalRange-OceanWorld.ContactHeight);
            var high=new Place(0,1.3*radius,0,level);
            verify(CrewCoordinates.Translate(high,new Place(0,high.East,400,high.Level),out var aloft,out _) &&
                Math.Abs(aloft.z-400*Math.Cos(1.3))<.2,$"ships above the terrain fly round the sphere, {aloft.z:F1} m apart");

            // The rule this exists for. The deck rocks and the walker does not.
            var ship=Parked(1);
            var walker=Parked(1);
            walker.Outside=true;
            walker.Feet=new(9,-2.1f,4);
            walker.Walking=new(1,0,2);
            walker.Stand(ship,false);
            var spot=walker.Spot;
            double drift=0;
            for(int i=0;i<200;i++)
            {
                var rocked=ship;
                double a=.03*Math.Sin(i*.4),b=.02*Math.Cos(i*.3);
                rocked.Rotation=new Quaternion((float)Math.Sin(a*.5),0,0,(float)Math.Cos(a*.5))*new Quaternion(0,0,(float)Math.Sin(b*.5),(float)Math.Cos(b*.5));
                rocked.Altitude+=.06*Math.Sin(i*.5);
                var seen=walker;
                seen.Settle(rocked);
                drift=Math.Max(drift,Place.Distance(Place.Of(rocked).Tread(rocked.Rotation*seen.Feet),spot));
            }
            verify(walker.Grounded && drift<.001,$"a walker beside a rocking ship stays within {drift*1000:F3} mm");
            walker.Stand(ship,true);
            verify(!walker.Grounded,"feet on the treads belong to the ship");
            Afar();
        }

        // Nothing about a person may depend on how far their ship is. Send a
        // walker over the wire from every distance a trike can reach, at the
        // equator and well off it, and ask everything a receiver asks.
        static void Afar()
        {
            var w=CrewWire.Writer(256);
            var read=new CrewWire();
            float worst=0;
            foreach(double north in new[]{-3400d,1200000d})
            foreach(double east in new[]{1200d,900000d})
            foreach(float metres in new[]{10f,1990f,2010f,2500f,40000f})
            {
                var ship=Parked(1,east,north);
                ship.Rotation=Yaw(.7);
                var walker=ship;
                walker.Outside=true;
                walker.Feet=new(metres*.6f,-2,metres*.8f);
                walker.Stand(ship,false);
                var sent=walker;
                CrewFrame.Body(w.Write(),ref sent);
                var seen=ship;
                CrewFrame.Body(read.Read(w.Written.ToArray()),ref seen);
                seen.Settle(ship);
                float moved=(seen.Feet-walker.Feet).magnitude;
                worst=Math.Max(worst,moved);

                // A friend stands beside them, out of a ship five kilometres further off.
                var other=Parked(2,east-3000,north-4000);
                var friend=other;
                friend.Outside=friend.Grounded=true;
                friend.Spot=seen.Spot.Tread(new(3,0,4));
                bool beside=seen.Stands(ship,out var here) && friend.Stands(other,out var there) && Math.Abs(Place.Distance(here,there)-5)<.01f &&
                    CrewCoordinates.Relative(other,here,out var a,out _) && CrewCoordinates.Relative(other,there,out var b,out _) && Math.Abs((a-b).magnitude-5)<.05f &&
                    // Both boots are at one height, on the ground of either ship.
                    Math.Abs(a.y-b.y)<.002f && Math.Abs(here.Level-(ship.Altitude-2))<.002;

                // A third ship comes to pick them up. And if they ride instead
                // of walk, the friend sees them in the same place.
                var taxi=Parked(3,here.East+20,here.North);
                taxi.Altitude=here.Level+2;
                bool comes=CrewCoordinates.Drawn(ship,taxi,out var hull,out _) && Math.Abs((hull-seen.Feet).magnitude-Math.Sqrt(404))<.1f;
                bool rides=CrewCoordinates.Drawn(other,ship,out var deck,out var axes);
                CrewCoordinates.Lay(other,ship,walker.Feet,ref deck,ref axes);
                rides&=CrewCoordinates.Relative(other,here,out var feet,out _) && (deck+axes*walker.Feet-feet).magnitude<.05f;
                if(!comes || !rides) throw new InvalidOperationException($"{metres} m from their ship a walker sees another land beside them {comes}, and is seen on a trike {rides}, {(deck+axes*walker.Feet-feet).magnitude} m off");

                // The host allows a tree felled at their feet, and none a kilometre away.
                var step=ship.Rotation*seen.Feet;
                const double spacing=FloraField.TreeSide/(double)FloraField.TreeRows;
                var tree=new CrewPlants.Change { x=(int)Math.Floor((east+step.x)/spacing),z=(int)Math.Floor((north+step.z)/spacing) };
                var distant=tree;
                distant.x+=(int)(1000/spacing);
                if(!walker.Grounded || !seen.Grounded || moved>.02f || !beside || !tree.Near(ship,seen) || distant.Near(ship,seen))
                    throw new InvalidOperationException($"a walker {metres} m from their ship at {east}, {north} came through {moved} m off, beside a friend {beside}, own tree {tree.Near(ship,seen)}, distant tree {distant.Near(ship,seen)}");
            }
            verify(true,$"a walker up to 40 km from their ship arrives within {worst*1000:F1} mm, beside their friend and the ship that comes for them, with their own trees in reach");
            var gone=Parked(1);
            gone.InTransfer=true;
            verify(!gone.Stands(gone,out _),"nobody in passage between planets stands anywhere");
        }

        static void Ground()
        {
            var ours=CrewGround.Survey();
            var theirs=(float[])ours.Clone();
            bool same=CrewGround.Compare(theirs,ours,out int differing,out _)==-1 && differing==0;
            theirs[70]+=.001f;
            bool near=CrewGround.Compare(theirs,ours,out differing,out float worst)==-1 && differing==1 && worst is >.0009f and <.0011f;
            theirs[CrewGround.Samples*2+5]+=.02f;
            bool far=CrewGround.Compare(theirs,ours,out _,out _)==2;
            theirs[3]=float.NaN;
            verify(same && near && far && CrewGround.Compare(theirs,ours,out _,out _)==0,
                "ground a millimetre apart is counted, two centimetres apart names the planet");
            int distinct=new HashSet<float>(ours).Count;
            verify(distinct>ours.Length*3/4,$"{distinct} different heights stand for {ours.Length} samples");
            Terrain(verify);
        }

        internal static void Terrain(Action<bool,string> check)
        {
            var survey=CrewGround.Survey();
            int prior=BinarySystem.GravityRevision;
            using(var session=new CrewSession(null)) JoinGravity(check,survey,session);
            check(BinarySystem.GravityRevision==prior,"leaving restores the previous gravity");
            Welcome(check,survey);
        }

        // Disposing a session needs the engine, so the caller owns it.
        static void JoinGravity(Action<bool,string> check,float[] survey,CrewSession session)
        {
            int prior=BinarySystem.GravityRevision;
            var writer=CrewWire.Writer(4096);
            var welcome=new CrewWelcome { Number=1,Dock=1,Seed=23,Berths=new Vector2Int[2],Ground=survey,GravityRevision=1-prior };
            CrewWelcome.Walk(writer.Write(),ref welcome);
            var read=new CrewWire().Read(writer.Written.ToArray());
            var guest=new CrewWelcome();
            CrewWelcome.Walk(read,ref guest);
            check(writer.Ok && read.Finished && guest.GravityRevision==1-prior &&
                session.UseGravity(guest.GravityRevision) && BinarySystem.GravityRevision==1-prior,
                "join adopts the host's gravity");
            check(session.UseGravity(guest.GravityRevision) && !session.UseGravity(prior) &&
                BinarySystem.GravityRevision==1-prior,"reconnect keeps the running field or refuses");
            var saved=new JourneyRecord { Seed=welcome.Seed,GravityRevision=prior };
            check(!CrewSession.GuestFlight(guest,saved,out _),"a saved ship cannot resume under different gravity");
        }

        static void Welcome(Action<bool,string> check,float[] survey)
        {
            var writer=CrewWire.Writer(4096);
            var welcome=new CrewWelcome { Number=1,Dock=1,Seed=23,Berths=new Vector2Int[2],Ground=survey };
            var saved=new JourneyRecord { Seed=welcome.Seed };
            welcome.GravityRevision=BinarySystem.CurrentGravity+1;
            CrewWelcome.Walk(writer.Write(),ref welcome);
            check(!writer.Ok,"an unknown gravity revision cannot be announced");
            saved.GravityRevision=welcome.GravityRevision=0;
            for(int revision=0;revision<=ReliefMap.Current;revision++)
            {
                welcome.Terrain=revision;
                CrewWelcome.Walk(writer.Write(),ref welcome);
                var read=new CrewWire().Read(writer.Written.ToArray());
                var guest=new CrewWelcome();
                CrewWelcome.Walk(read,ref guest);
                check(writer.Ok && read.Finished && guest.Terrain==revision && guest.Seed==welcome.Seed && guest.QuestPin==welcome.QuestPin &&
                    CrewGround.Compare(guest.Ground,welcome.Ground,out _,out _)==-1,$"the welcome carries terrain {revision} with the survey");
                saved.Terrain=revision;
                check(CrewSession.GuestFlight(guest,saved,out var same) && same==saved,"matching guest flight continues");
                saved.Terrain=revision==0 ? 1 : 0;
                check(!CrewSession.GuestFlight(guest,saved,out var wrong) && wrong==null,"a different terrain cannot reclaim that flight");
                guest.Seed++;
                check(CrewSession.GuestFlight(guest,saved,out var fresh) && fresh==null,"another session starts at the guest berth");
            }
            foreach(var pin in QuestBits.Route)
            {
                welcome.QuestPin=(int)pin;
                CrewWelcome.Walk(writer.Write(),ref welcome);
                var read=new CrewWire().Read(writer.Written.ToArray());
                var guest=new CrewWelcome();
                CrewWelcome.Walk(read,ref guest);
                check(writer.Ok && read.Finished && guest.QuestPin==(int)pin && CrewWelcome.StartingQuest((Quest)guest.QuestPin)==
                    (pin is Quest.Seat or Quest.Ridge or Quest.Nose || !QuestBits.Available(pin)?Quest.Iron:pin),$"fresh Swift guest joining at {pin}");
            }
            var door=CrewWire.Writer(CrewWelcome.Capacity);
            foreach(int count in new[]{104,304,4095})
            {
                welcome.Berths=new Vector2Int[count];
                welcome.Number=welcome.Dock=count-1;
                door.Write().Bits((byte)CrewHost.Kind.Welcome,8);
                CrewWelcome.Walk(door,ref welcome);
                var read=new CrewWire().Read(door.Written.ToArray(),1);
                var guest=new CrewWelcome();
                CrewWelcome.Walk(read,ref guest);
                check(door.Ok && read.Finished && door.Bytes==1306+6*count && guest.Dock==count-1 && guest.Berths.Length==count,
                    $"welcome carries {count} berths in {door.Bytes} bytes");
            }
            welcome.Terrain=ReliefMap.Current+1;
            CrewWelcome.Walk(writer.Write(),ref welcome);
            check(!writer.Ok,"an unknown terrain cannot be announced");
            welcome.Terrain=0;
            welcome.Dock=welcome.Berths.Length;
            CrewWelcome.Walk(writer.Write(),ref welcome);
            check(!writer.Ok,"the guest berth must exist before moving to the host's terrain");
        }

        // The wire as bytes. When a walk changes, raise the layout number next
        // to it and paste the new value. Never do only one of the two.
        internal static void Golden(Action<bool,string> verify)
        {
            static uint Hash(ReadOnlySpan<byte> bytes)
            {
                uint h=2166136261;
                foreach(byte b in bytes) h=unchecked((h^b)*16777619);
                return h;
            }
            var w=CrewWire.Writer(4096);
            var f=Parked(2);
            f.Outside=true;
            f.Feet=new(9,-2,4);
            var ground=f;
            ground.Stand(f,false);
            var adrift=f;
            adrift.Floating=adrift.Hauling=true;
            adrift.Rail=1;
            adrift.Line=12.5f;
            uint frame=0;
            foreach(var source in new[]{f,ground,adrift})
                for(int i=0;i<CrewFrame.Parts;i++)
                {
                    var copy=source;
                    CrewFrame.Walk((CrewFrame.Part)i,w.Write(),ref copy);
                    frame=unchecked(frame*31+Hash(w.Written));
                }
            uint request=0;
            foreach(CrewAsk what in Enum.GetValues(typeof(CrewAsk)))
            {
                var ask=new CrewRequest { Number=9,Actor=2,Ship=1,What=what,Body=f,Eye=new(.1f,1.6f,-.05f),Slot=1,Open=true,Seen=3,
                    Transfer=123,Stack=Stuff.Lump(Matter.Iron,.75f),Handling=FreightAction.Secure,Revision=4,Cargo=new Guid(1,2,3,4,5,6,7,8,9,10,11),Action=CrewAction.Board,Target=1 };
                CrewRequest.Walk(w.Write(),ref ask);
                request=unchecked(request*31+Hash(w.Written));
            }
            foreach(int retired in new[]{0,3,4})
            {
                var old=new CrewRequest { What=CrewAsk.Freight,Body=f,Handling=(FreightAction)retired };
                CrewRequest.Walk(w.Write(),ref old);
                verify(!w.Ok,$"retired freight action {retired} has no encoding");
            }
            const int freighter=2; // The freighter these golden bytes were first taken from. Only the encoding counts.
            var hello=new CrewHello { Build="0021",Protocol=77,Name="Rowan",Secret=new Guid(1,2,3,4,5,6,7,8,9,10,11),Ship=freighter };
            CrewHello.Head(w.Write(),ref hello);
            uint head=Hash(w.Written);
            CrewHello.Rest(w,ref hello);
            var welcome=new CrewWelcome { Number=1,Dock=2,Terrain=1,Seed=3,Epoch=4,Weather=5,Berths=new Vector2Int[4],Ground=new float[CrewGround.Samples*OceanWorld.WorldCount] };
            CrewWelcome.Walk(w.Write(),ref welcome);
            uint door=Hash(w.Written);
            string now=$"{CrewFrame.Layout}:{frame:x8} {CrewRequest.Layout}:{request:x8} {CrewWelcome.Layout}:{door:x8} head:{head:x8}";
            // Request 4: with setting a case down and lifting it, a freight action
            // takes one more bit. Build 0058 still called that 3.
            // Request 8: more circuits, valves, freight slots and actions since 4.
            // Secure, Hook and Unhook also carry the case position and rotation.
            // Request 9: an answer may be NotReceived and a guest can check on a
            // circuit request. The request itself is as in 8, so its hash stays.
            // Request 10: Lash and Unlash take freight actions to five bits.
            // Welcome 2: the number of landings is no longer four but sent along.
            // Frame 5 and welcome 3: a fifth world, and one that is wider.
            // Welcome 4: a returning flight retains its terrain revision.
            // Welcome 5 carries two bits for revisions 0 through 2.
            // Welcome 6 carries the sign of the weather offset.
            // Frame 6 carries five automatic door closers. Request 11 adds Habit before Party.
            // Frame 7 adds mass only to orbital hull keys. These samples are parked.
            // Request 12 adds the guest satellite throw.
            // Frame 8 sends the arrival bearing during crossings. These samples are parked.
            // Welcome 7 adds the host's Creative flag after Resumed.
            // Frame 9 uses the seat bit on the ground only for home chairs.
            // Welcome 8 uses three bits for terrain revisions 0 through 4, with 5 through 7 reserved.
            // Welcome 9 adds the graphite beside the first landing after Creative.
            // Welcome 10 adds standing schist on terrain 2 and 3 only.
            // Frame 10 adds a hand pose flag in the padding of these walking samples.
            // Welcome 11 appends the starting quest in three bits.
            // Welcome 12 uses a fourth bit in the padding for copper and oil.
            // Frame 11 widens home numbers for seated pilots. These samples are standing.
            // Welcome 13 uses another padding bit for gravity. Zero keeps the same bytes.
            // Welcome 14 widens the quest pin to five bits. The sample has zero gravity revision.
            // Request 13 adds a numbered transfer of an exact stack.
            // Frame 12 reserves zero tuck for waving. Idle hands stay the same.
            const string golden="12:066ee86d 13:a1ffb75b 14:4f3a3493 head:251fb4aa";
            verify(now==golden,$"wire layouts match their version numbers, {now}");

            // One record per pilot, and the way on from a whole pose.
            var seat=new CrewSession.CrewSeat { Dock=3,Ship=freighter,Leader=1,Aboard=2,InvitedBy=-1,Name="Rowan" };
            CrewSession.CrewSeat.Walk(w.Write(),ref seat);
            uint roster=Hash(w.Written);
            uint change=0;
            foreach(int way in new[]{0,1,2})
            {
                bool walks=way==1,drifts=way==2;
                var key=walks?ground:drifts?adrift:f;
                if(way==0) { key.Landed=false; key.Velocity=new(3,1,-20); }
                else if(walks) key.Stride=new(1,0,2);
                var next=key;
                next.Altitude+=.5; next.Latitude+=1e-6; next.Rotation=Yaw(.1);
                if(walks) { next.Spot=next.Spot.Offset(new(.4f,.1f,.7f)); next.Heading=Yaw(-.2); }
                if(drifts) { next.Feet+=new Vector3(.2f,.1f,0); next.Line=12.25f; }
                var part=way==0?CrewFrame.Part.Hull:CrewFrame.Part.Body;
                CrewChange.Walk(part,w.Write(),key,ref next,.25);
                change=unchecked(change*31+Hash(w.Written));
            }
            string added=$"{CrewSession.CrewSeat.Layout}:{roster:x8} {CrewChange.Layout}:{change:x8}";
            // The record says when a pilot has no line, so that another
            // machine takes over the animals around them.
            // Roster 3 drops the objective slot from cargo. The seat itself is unchanged.
            // Changes 2: somebody on the safety line is told in changes as well,
            // with how much of it is out. The third pose here is theirs.
            const string first="3:09854fc2 2:df5b541f";
            verify(added==first,$"roster records and changes match theirs, {added}");
            verify(CrewSession.Protocol!=0,$"protocol {CrewSession.Protocol:x8}");
        }

        // Somebody on the line in orbit, told in whole poses and in changes.
        static void Adrift()
        {
            var host=new CrewSnapshots();
            var guest=new CrewSnapshots();
            var down=new CrewSnapshots.Link(true);
            var up=new CrewSnapshots.Link(true);
            var seen=new CrewPilot { Peer=1 };
            var news=new List<CrewSnapshots.Update>();
            int large=0,small=int.MaxValue;
            for(int i=0;i<60;i++)
            {
                var f=Parked(1);
                f.Landed=false; f.Orbit=true; f.Altitude=400000; f.Epoch=100+i/15d;
                f.Outside=i>5;
                f.Floating=i is >5 and <50;
                f.Rail=i<50?1:0;
                f.Line=i<50?3+i*.1f:0;
                f.Hauling=i is >30 and <40;
                f.Gripping=i is >40 and <45;
                f.Feet=new(5+i*.05f,-1,2);
                host.Observe(1,f);
                var bytes=host.Write(down,f.Epoch,6).ToArray();
                if(i is >8 and <20) (large,small)=(Math.Max(large,bytes.Length),Math.Min(small,bytes.Length));
                if(guest.Read(up,bytes,id=>seen,news)!=CrewSnapshots.Result.Applied) throw new InvalidOperationException($"pose {i} on the line was refused");
                foreach(var update in news) { seen.Frame=update.Frame; seen.Heard=true; }
                host.Read(down,guest.Write(up,f.Epoch,6).ToArray(),id=>null,news);
                var s=seen.Frame;
                if(s.Floating!=f.Floating || s.Hauling!=f.Hauling || s.Gripping!=f.Gripping || s.Rail!=f.Rail || Math.Abs(s.Line-f.Line)>.02f || (s.Feet-f.Feet).magnitude>.01f)
                    throw new InvalidOperationException($"pose {i} on the line came through as {s.Floating} {s.Hauling} {s.Gripping} {s.Rail} {s.Line} {s.Feet}");
            }
            verify(small<large,$"a pilot on the safety line arrives with rail, line and grip, in {small} to {large} bytes");
        }

        internal sealed class Side
        {
            internal readonly CrewSnapshots Out=new();
            internal readonly CrewSnapshots.Link Link=new();
            internal readonly List<CrewSnapshots.Update> News=new();
        }

        static void Snapshots()
        {
            const byte tag=6;
            var host=new CrewSnapshots();
            var guest=new CrewSnapshots();
            var down=new CrewSnapshots.Link();
            var up=new CrewSnapshots.Link();
            var seen=new CrewPilot { Peer=0 };
            var news=new List<CrewSnapshots.Update>();
            CrewPilot Who(int id) => id==0?seen:null;
            CrewSnapshots.Result Take(byte[] packet)
            {
                var result=guest.Read(up,packet,Who,news);
                foreach(var update in news) { update.Pilot.Frame=update.Frame; update.Pilot.Heard=true; }
                return result;
            }
            var ship=Parked(0);
            host.Observe(0,ship);
            host.Observe(1,Parked(1));
            var first=host.Write(down,10,tag,1).ToArray();
            verify(first.Length is >0 and <200 && Take(first)==CrewSnapshots.Result.Applied && seen.Frame.Power==100,
                $"one parked ship arrives whole in {first.Length} bytes, and never the reader's own");
            verify(Take(first)==CrewSnapshots.Result.Ignored,"a repeated packet changes nothing");
            var ack=guest.Write(up,10,tag).ToArray();
            verify(ack.Length is >0 and <=5 && guest.Write(up,10,tag).Length==0,"an acknowledgement is sent once and costs no more than five bytes");
            verify(host.Read(down,ack,Who,news)==CrewSnapshots.Result.Applied && host.Write(down,11,tag,1).Length==0,
                "a parked ship that has been acknowledged sends nothing");

            // Lose one packet that carried a door and one that carried thrust.
            ship.Epoch=11; ship.HatchOpen=true; host.Observe(0,ship);
            host.Write(down,11,tag,1);
            ship.Epoch=11.1; ship.Lights=true; ship.Limiter=.5f; host.Observe(0,ship);
            host.Write(down,11.1,tag,1);
            ship.Epoch=11.2; ship.Pitch=20; host.Observe(0,ship);
            var third=host.Write(down,11.2,tag,1).ToArray();
            Take(third);
            verify(seen.Frame.HatchOpen && seen.Frame.Lights && seen.Frame.Limiter==.5f && seen.Frame.Pitch==20,
                "what two lost packets carried is in the third");

            int sent=0;
            for(int i=0;i<75;i++)
            {
                ship.Epoch=12+i/15d; ship.Pitch=i%60; host.Observe(0,ship);
                if(host.Write(down,ship.Epoch,tag,1).Length!=0) sent++;
            }
            verify(down.Stalled && sent<=CrewSnapshots.Window+5,$"a peer silent for 5 s was sent {sent} snapshots, not 75");
            host.Read(down,guest.Write(up,17,tag).ToArray(),Who,news);
            ship.Epoch=17.1; host.Observe(0,ship);
            Take(host.Write(down,17.1,tag,1).ToArray());
            verify(seen.Frame.Pitch==ship.Pitch && seen.Frame.HatchOpen,"it catches up from one current packet");

            // Part of a pilot this machine has only just been told about.
            var fresh=new CrewPilot();
            var reader=new CrewSnapshots.Link();
            ship.Pitch=1; ship.Epoch=17.2; host.Observe(0,ship);
            var part=host.Write(down,17.2,tag,1).ToArray();
            verify(new CrewSnapshots().Read(reader,part,id=>fresh,news)==CrewSnapshots.Result.Ignored && !reader.Owes && news.Count==0,
                "a partial first record is left unacknowledged, so the whole one follows");

            // An acknowledgement for a packet that left something out.
            var late=new CrewSnapshots.Link();
            host.Write(late,18,tag,0);
            host.Forget(0);
            host.Observe(0,ship);
            ship.Epoch=19; host.Observe(0,ship);
            var back=host.Write(down,19,tag,1).ToArray();
            verify(back.Length>first.Length-8,"a pilot who left and came back is sent whole again");

            ship.Rotation=default;
            int unfit=host.Unfit;
            host.Observe(0,ship);
            verify(host.Unfit==unfit+1 && host.Write(late,20,tag,-1).Length!=0,"a broken local frame is counted and never replaces a good one");
        }

        internal static void HoldMoves()
        {
            var w=CrewWire.Writer(256);
            var read=new CrewWire();
            var iron=Stuff.Lump(Matter.Iron,.75f);
            var move=new CrewRequest { Number=1, Actor=2, Ship=1, What=CrewAsk.Hold, Body=Parked(1),
                Transfer=123, Stack=iron, Slot=4, Open=true, Revision=9 };
            CrewRequest.Walk(w.Write(),ref move);
            var got=new CrewRequest();
            CrewRequest.Walk(read.Read(w.Written.ToArray()),ref got);
            verify(w.Ok && read.Finished && got.Transfer==123 && got.Stack.Equals(iron),
                $"ship hold request preserves grade in {w.Bytes} bytes");
            var hold=new ItemStore(ItemStore.Ship) { Revision=9 };
            hold.Slots[4]=iron;
            verify(CrewMakers.Transfer(hold,got) && hold.Empty,"first visitor takes the iron");
            got.Actor=3;
            verify(!CrewMakers.Transfer(hold,got),"second visitor cannot take the same iron");
            got.Open=false;
            got.Revision=hold.Revision;
            verify(CrewMakers.Transfer(hold,got) && hold.Slots[4].Equals(iron) && !CrewMakers.Transfer(hold,got),
                "a repeated deposit leaves one stack with its original grade");
            var saved=new JourneyRecord { Version=JourneyRecord.CrewShares };
            saved.Stay.Present=true;
            saved.Stay.PrinterSerial=123;
            saved.Stay.PrinterOrder=new CrewMakers.Order { Number=123, Ship=1, Pocket=2, Hold=iron };
            verify(saved.SchemaForOrders()==JourneyRecord.HoldOrders,"a disconnected deposit keeps its parcel");
            var pack=new ItemStore(ItemStore.Pack) { Reserved=2 };
            var refused=saved.Stay.PrinterOrder;
            verify(CrewMakers.Deliver(pack,ref refused,false) && pack.Slots[2].Equals(iron) &&
                !CrewMakers.Deliver(pack,ref refused,false),"a refused deposit is refunded once after reconnect");
            pack.Clear();
            pack.Reserved=2;
            verify(CrewMakers.Deliver(pack,ref saved.Stay.PrinterOrder,true) && pack.Empty,
                "an accepted deposit stays aboard after a lost reply");
            pack.Reserved=2;
            var pickup=new CrewMakers.Order { Number=124, Ship=1, Pocket=2, Hold=iron, Fetch=true };
            verify(CrewMakers.Deliver(pack,ref pickup,true) && pack.Slots[2].Equals(iron) &&
                !CrewMakers.Deliver(pack,ref pickup,true),"a delayed pickup arrives in its reserved pocket once");
            saved.Stay.LastHold=123;
            verify(saved.SchemaForOrders()==JourneyRecord.HoldOrders,"a settled pack remembers its transfer");
            saved.Stay.LastHold=0;
            verify(saved.SchemaForOrders()==JourneyRecord.PrinterOrders,"older printer saves keep their schema");
        }

        static void Requests()
        {
            var w=CrewWire.Writer(256);
            var read=new CrewWire();
            var body=Parked(1);
            var ask=new CrewRequest { Number=7,Actor=2,Ship=1,What=CrewAsk.Valve,Body=body,Eye=new(.05f,1.62f,.1f),Slot=3,Open=true,Seen=0x41 };
            CrewRequest.Walk(w.Write(),ref ask);
            var bytes=w.Written.ToArray();
            var got=new CrewRequest();
            CrewRequest.Walk(read.Read(bytes),ref got);
            verify(w.Ok && read.Finished && got.Fixture=="Shower" && got.Open && got.Seen==0x41 && (got.Body.Feet-body.Feet).magnitude<.002f &&
                bytes.Length<48,$"a request to use the shower takes {bytes.Length} bytes, body included");
            HoldMoves();
            bool Refused(CrewRequest q) { CrewRequest.Walk(w.Write(),ref q); return !w.Ok; }
            var far=ask; far.Eye.x=.5f;
            var high=ask; high.Eye.y=2.4f;
            var odd=ask; odd.Slot=40;
            verify(Refused(far) && Refused(high) && Refused(odd),"a head outside its suit or an unknown fixture cannot be sent");
            var allowance=new CrewRequest.Allowance();
            int taken=0;
            for(int i=0;i<200;i++) if(allowance.Take(100)) taken++;
            bool more=allowance.Take(101);
            verify(taken==40 && more,"forty requests at once, then twenty a second");
            foreach(CrewAnswer answer in Enum.GetValues(typeof(CrewAnswer)))
                if((answer is CrewAnswer.Pending or CrewAnswer.Done)!=(CrewRequest.Describe(answer)=="")) throw new InvalidOperationException("unexplained answer "+answer);
            verify(true,"every refusal has a sentence for the player");
        }

        // Whoever watches may fly another ship than the one the guest sits in.
        static void Seats()
        {
            var w=CrewWire.Writer(256);
            var read=new CrewWire();
            CrewFrame Heard(Vector3 feet)
            {
                var sent=Parked(1);
                (sent.Feet,sent.Seated)=(feet,true);
                CrewFrame.Walk(CrewFrame.Part.Body,w.Write(),ref sent);
                var got=Parked(1);
                CrewFrame.Walk(CrewFrame.Part.Body,read.Read(w.Written.ToArray()),ref got);
                return got;
            }
            foreach(var ship in ShipType.All)
            {
                if(ship.Deck is not { } deck) continue;
                int cushions=0;
                bool all=true;
                foreach(var seat in new[]{deck.LoungeAft,deck.LoungeFore,deck.Sill})
                {
                    if(!float.IsFinite(seat.x)) continue;
                    var guest=Heard(seat);
                    cushions++;
                    all&=guest.Seated && CrewSession.MaySit(guest,ship);
                    guest.Outside=true;
                    all&=!CrewSession.MaySit(guest,ship);
                }
                verify(cushions>0 && all && !CrewSession.MaySit(Heard(deck.Helm),ship),
                    $"every pilot sees a guest on the {cushions} cushions of a {ship.Name}, never at its helm");
            }
            verify(!CrewSession.MaySit(Heard(ShipType.Swift.Deck.LoungeAft),ShipType.Kestrel),"a cushion of another ship is no seat here");
        }

        // Two clocks that start 100 ms apart across a lopsided, jittery link.
        static void Probe()
        {
            foreach(double trip in new[]{.0,.05,.2,.4})
            {
                var random=new System.Random(3);
                var clock=new BinarySystem.CrewClock();
                var probe=new CrewProbe();
                clock.Start(1000-trip*.5,50);
                var answers=new Queue<(double sent,double epoch,double arrives)>();
                double worst=0,rate=0,previous=1000-trip*.5;
                for(int i=1;i<=60*60;i++)
                {
                    double now=50+i/60d,truth=1000+i/60d;
                    if(probe.Due(now))
                    {
                        double there=trip*.5+.03*random.NextDouble()*random.NextDouble(),back=trip*.5+.03*random.NextDouble()*random.NextDouble();
                        answers.Enqueue((now,truth+there,now+there+back));
                    }
                    if(answers.Count!=0 && answers.Peek().arrives<=now)
                    {
                        var a=answers.Dequeue();
                        probe.Answer(a.sent,a.arrives,a.epoch,0,0,clock,now);
                    }
                    double mine=clock.At(now);
                    rate=Math.Max(rate,Math.Abs((mine-previous)*60-1));
                    previous=mine;
                    if(i>10*60) worst=Math.Max(worst,Math.Abs(mine-truth));
                }
                verify(worst<.02 && rate<.1201,$"clocks agree within {worst*1000:F1} ms at {trip*1000:F0} ms round trip");
            }
        }

        // What is drawn between poses, 60 pictures a second over a link with 40
        // to 70 ms of delay. A ship flies a wide circle at 60 m/s and its pilot
        // walks a small one, at every rate the host may choose.
        static void Playback()
        {
            static CrewFrame Truth(double t,bool walks,double where)
            {
                var f=Parked(1,where);
                f.Epoch=t;
                double s=walks?t*.23:t*60/400;
                if(walks)
                {
                    f.Outside=true;
                    f.Feet=new((float)(12+4*Math.Cos(s)),-2,(float)(4*Math.Sin(s)));
                    f.Walking=new((float)(-.92*Math.Sin(s)),0,(float)(.92*Math.Cos(s)));
                    f.Facing=Yaw(-s);
                    f.Stand(f,false);
                    return f;
                }
                f.Landed=false;
                var middle=new Place(0,where,-3400,140);
                var at=middle.Offset(new((float)(400*Math.Cos(s)),0,(float)(400*Math.Sin(s))));
                CrewCoordinates.Translate(at,middle,out _,out var basis);
                (f.Latitude,f.Longitude,f.Altitude)=(at.Latitude,at.Longitude,at.Level);
                f.Velocity=basis*new Vector3((float)(-60*Math.Sin(s)),0,(float)(60*Math.Cos(s)));
                f.Rotation=basis*Yaw(-s);
                return f;
            }
            // Slowest and fastest second-by-second speed as a share of the true
            // one, the worst single step in metres and the largest lag in seconds.
            static (double slow,double quick,double jump,double lag) Fly(Func<double,double> gap,bool walks,double where=1200,double silentFrom=0,double silentFor=0)
            {
                var random=new System.Random(5);
                var ship=new CrewMotion();
                var feet=new CrewPath();
                var coming=new Queue<(double at,CrewFrame f)>();
                var last=Truth(1000,walks,where);
                double speed=walks?.92:60,due=1000,slow=1e9,quick=0,jump=0,lag=0,arrives=0;
                Place before=default;
                for(int i=0;i<60*40;i++)
                {
                    double t=1000+i/60d;
                    if(t>=due)
                    {
                        due+=gap(t);
                        arrives=Math.Max(arrives,t+.04+.03*random.NextDouble());
                        if(!(t>=silentFrom && t<silentFrom+silentFor)) coming.Enqueue((arrives,Truth(t,walks,where)));
                    }
                    while(coming.Count!=0 && coming.Peek().at<=t) last=coming.Dequeue().f;
                    Place here;
                    if(walks)
                    {
                        here=last.Spot;
                        var stride=last.Stride;
                        var heading=last.Heading;
                        feet.Sample(last.Epoch,ref here,ref stride,ref heading,false,t,true);
                    }
                    else here=Place.Of(ship.Sample(last,t,i==0,true));
                    if(i>8*60)
                    {
                        double step=Place.Distance(before,here);
                        slow=Math.Min(slow,step*60/speed);
                        quick=Math.Max(quick,step*60/speed);
                        jump=Math.Max(jump,step);
                        double behind=0;
                        while(behind<6 && Place.Distance(here,walks?Truth(t-behind,true,where).Spot:Place.Of(Truth(t-behind,false,where)))>speed*.03+.02) behind+=.01;
                        lag=Math.Max(lag,behind);
                    }
                    before=here;
                }
                return (slow,quick,jump,lag);
            }
            foreach(bool walks in new[]{false,true})
                foreach(var (hz,most) in new[]{ (15d,.25),(5,.45),(2,1),(1,1.6) })
                {
                    var (slow,quick,_,lag)=Fly(t=>1/hz,walks);
                    verify(slow>.75 && quick<1.35 && lag<most,$"{(walks?"a walker":"a ship")} drawn from {hz} poses a second moves at {slow*100:F0} to {quick*100:F0}% of its speed, at most {lag:F2} s behind");
                }
            var change=Fly(t=>t<1012?1/15d:t<1025?1:1/15d,false);
            verify(change.slow>.5 && change.quick<1.6,$"going from 15 poses a second to one and back stays between {change.slow*100:F0} and {change.quick*100:F0}% of the speed");
            var pole=Fly(t=>.2,false,Math.PI*.5*OceanWorld.RadiusOf(0)-399);
            verify(pole.slow>.6 && pole.quick<1.5,$"and over a pole between {pole.slow*100:F0} and {pole.quick*100:F0}%");
            var silent=Fly(t=>1/15d,false,1200,1015,2);
            verify(silent.jump<4,$"a silence of 2 s ends without a jump, the largest step is {silent.jump:F1} m where a normal one is 1.0");

            // A ship first seen long after it parked takes off without a lag.
            var riser=new CrewMotion();
            var pad=Parked(1);
            pad.Epoch=950;
            CrewFrame up=pad;
            double behindNow=0;
            for(int i=0;i<60*12;i++)
            {
                double t=1000+i/60d,s=Math.Max(0,t-1010);
                if(i%4==0 && s>0) { up=pad; up.Landed=false; up.Epoch=t-.05; up.Altitude=12.5+4*(s-.05); up.Velocity=Vector3.up*4; }
                var seen=riser.Sample(up,t,i==0,true);
                if(s>1) behindNow=Math.Max(behindNow,s-(seen.Altitude-12.5)/4);
            }
            verify(behindNow<.3,$"a ship that had been parked for a minute rises {behindNow:F2} s behind the truth");

            // Rest is exact, and a landed ship never drifts away from its place.
            var still=new CrewMotion();
            var parked=Parked(1);
            still.Sample(parked,50,true,true);
            CrewFrame drawn=default;
            for(int i=1;i<400;i++) drawn=still.Sample(parked,50+i/60d,false,true);
            verify(Place.Distance(Place.Of(drawn),Place.Of(parked))<1e-6 && drawn.Rotation==parked.Rotation,"a landed ship stays exactly where it stands");
        }

        // Same eight neighbours for listener zero. Add distant ships in pairs,
        // one on this planet and one on another. Time a shared survey and
        // every listener's sort separately from encoding 30 s of moving ships.
        // What a listener gets must not depend on which thread writes it, nor on
        // what the others write at the same moment. Two in three share a deck,
        // so the threads go through the same pilots in step, and everybody
        // keeps another pace, so they want different records of them.
        static void Shares()
        {
            const int count=96,threads=8;
            CrewSnapshots one=new(),many=new();
            var interest=new CrewInterest();
            var pilots=new CrewPilot[count];
            var links=new CrewSnapshots.Link[2,count];
            var lists=new CrewInterest.List[2,count];
            var pages=new byte[count][];
            var writers=new CrewSnapshots.Writer[threads];
            var sorters=new CrewInterest.Sorter[threads];
            for(int k=0;k<threads;k++) { writers[k]=new(); sorters[k]=new(); }
            for(int i=0;i<count;i++)
            {
                pilots[i]=new CrewPilot { Peer=i,Aboard=i%3==0?i:1,Heard=true };
                for(int k=0;k<2;k++) { links[k,i]=new(true); lists[k,i]=new(); }
            }
            bool same=true;
            for(int step=0;step<120;step++)
            {
                double t=10+step/15d;
                interest.Clear();
                foreach(var p in pilots)
                {
                    int i=p.Peer;
                    p.Frame=Parked(i,1000+3*i);
                    p.Frame.Epoch=t;
                    p.Frame.Door=i%3==0?(float)Math.Abs(Math.Sin(t+i)):0;
                    p.Frame.Feet=new Vector3((float)Math.Sin(t*(1+i%4)),0,(float)Math.Cos(t));
                    one.Observe(i,p.Frame,t);
                    many.Observe(i,p.Frame,t);
                }
                foreach(var p in pilots) interest.Add(p,pilots[p.Aboard]);
                interest.Ready();
                many.Ready(t);
                System.Threading.Tasks.Parallel.For(0,threads,k =>
                {
                    for(int i=k;i<count;i+=threads)
                    {
                        pages[i]=Array.Empty<byte>();
                        if((step+i)%(1+i%5)!=0) continue;
                        if(interest.Stale(lists[1,i],i,t)) interest.Make(lists[1,i],i,t,sorters[k]);
                        pages[i]=many.Write(writers[k],links[1,i],t,6,i,lists[1,i],6000).ToArray();
                    }
                });
                for(int i=0;i<count;i++)
                {
                    if((step+i)%(1+i%5)!=0) continue;
                    if(interest.Stale(lists[0,i],i,t)) interest.Make(lists[0,i],i,t);
                    same&=one.Write(links[0,i],t,6,i,lists[0,i],6000).SequenceEqual(pages[i]);
                    for(int k=0;k<2;k++) links[k,i].Acknowledge((ushort)(links[k,i].Next-1));
                }
            }
            verify(same,"eight threads write every listener the same bytes as one");
        }

        static void Spread(int count)
        {
            var pilots=new CrewPilot[count];
            var lists=new CrewInterest.List[count];
            for(int i=0;i<count;i++)
            {
                var f=Parked(i,i<9?1000+10*i:10000+3000*(i/2));
                if(i>=9) f.World=i%2;
                pilots[i]=new CrewPilot { Peer=i,Aboard=i,Heard=true,Frame=f };
                lists[i]=new();
            }
            var interest=new CrewInterest();
            void Round()
            {
                interest.Clear();
                foreach(var p in pilots) interest.Add(p,p);
                for(int i=0;i<count;i++) interest.Make(lists[i],i,10);
            }
            for(int i=0;i<50;i++) Round();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<1000;i++) Round();
            watch.Stop();
            var frames=new CrewSnapshots();
            var link=new CrewSnapshots.Link(true);
            int bytes=0;
            for(int tick=0;tick<450;tick++)
            {
                double now=10+tick/15d;
                foreach(var p in pilots)
                {
                    p.Frame.Epoch=now;
                    p.Frame.Altitude+=.01;
                    frames.Observe(p.Peer,p.Frame,now);
                }
                bytes+=frames.Write(link,now,1,0,lists[0]).Length;
                link.Acknowledge((ushort)(link.Next-1));
            }
            verify(lists[0].Pilots.Count==8 && frames.Unfit==0,"only eight neighbours enter the sort and all poses fit");
            Debug.Log($"CREW spread {count} sorted {lists[0].Pilots.Count} survey+sort {watch.Elapsed.TotalMilliseconds/count:F3} us/listener motion {bytes} B/30s");
        }

        static void Transitions()
        {
            var reader=new CrewPilot { Peer=1,Aboard=1,Heard=true,Frame=Parked(1) };
            var friend=new CrewPilot { Peer=2,Aboard=2,Heard=true,Frame=Parked(2) };
            var interest=new CrewInterest();
            var near=new CrewInterest.List();
            void Survey()
            {
                interest.Clear();
                interest.Add(reader,reader.Aboard==1?reader:friend);
                interest.Add(friend,friend);
            }
            var all=new List<CrewSnapshots.Interest>();
            friend.Frame.Altitude=reader.Frame.Altitude+2350;
            friend.Frame.Landed=false;
            friend.Frame.Velocity=new(0,-100,0);
            Survey();
            interest.Make(near,1,9);
            near.Gather(all);
            verify(near.Pilots.Count==0 && all.Count==1 && near.Distant(1)<1 && float.IsPositiveInfinity(all[0].Metres),
                "a ship descending into sight gets poses early without entering the local sort or gaining reach");
            friend.Frame.Velocity=Vector3.zero;
            Survey();
            interest.Make(near,1,9.5);
            verify(near.Distant(1)==5,"a stationary ship beyond sight keeps the map rate");
            friend.Frame=Parked(2);
            reader.Frame.Longitude=Math.PI-10/OceanWorld.RadiusOf(0);
            friend.Frame.Longitude=-reader.Frame.Longitude;
            friend.Frame.Outside=true;
            friend.Frame.Feet=new(0,0,6000);
            Survey();
            interest.Make(near,1,10);
            verify(near.Pilots.Count==1 && near.Pilots[0].Metres<21 && interest.Apart(1,2)>5000,
                "a distant walker's parked hull is visible across the longitude seam");
            reader.Frame.Longitude=friend.Frame.Longitude;
            reader.Frame.World=1;
            Survey();
            verify(interest.Stale(near,1,10),"changing planet invalidates the old neighbourhood immediately");
            interest.Make(near,1,10);
            verify(near.Pilots.Count==0,"the old planet leaves the local list");
            reader.Aboard=2;
            Survey();
            verify(interest.Stale(near,1,10),"boarding invalidates the old neighbourhood immediately");
            interest.Make(near,1,10);
            verify(near.Pilots.Count==1 && near.Pilots[0].Aboard && near.Pilots[0].Every==0,
                "boarding follows the captain even with a ship left on another planet");
        }

        static void AnimalRoutes()
        {
            const double radius=CrewWildlife.AuthorityRadius;
            var survey=new CrewInterest();
            var pilots=new List<CrewPilot>();
            CrewPilot Add(int id,double metres,int world=0,bool away=false)
            {
                var f=Parked(id,0,0);
                f.World=world;
                f.Longitude=(metres<0?Math.PI:-Math.PI)+metres/OceanWorld.RadiusOf(world);
                var p=new CrewPilot { Peer=id,Aboard=id,Heard=true,Frame=f,Away=away };
                pilots.Add(p);
                survey.Add(p,p);
                return p;
            }
            bool Matches()
            {
                var expected=new Dictionary<int,HashSet<int>>();
                foreach(var p in pilots) expected.Add(p.Peer,new());
                foreach(var p in pilots)
                {
                    int id=p.Peer,owner=survey.Down(id)?id:-1;
                    foreach(var q in pilots)
                        if(q.Peer<owner && survey.Down(q.Peer) && survey.Apart(id,q.Peer)<radius) owner=q.Peer;
                    if(survey.Lowest(id,radius)!=owner) return false;
                    if(owner>=0 && owner!=id) expected[owner].Add(id);
                }
                foreach(var pair in expected)
                {
                    if(survey.AnimalAudience(pair.Key)!=(pair.Value.Count>0)) return false;
                    int node=survey.AnimalFollowers(pair.Key);
                    while(node!=0) if(!pair.Value.Remove(survey.TakeFollower(ref node))) return false;
                    if(pair.Value.Count!=0) return false;
                }
                return true;
            }
            Add(9,270);
            Add(5,10);
            Add(2,-250);
            Add(1,10,1);
            Add(0,10,away:true);
            verify(Matches() && survey.AnimalAudience(2) && survey.AnimalAudience(5),
                "herd and school follow direct owners across the seam, including a forwarding pilot");
            var arrival=Add(3,260);
            verify(Matches() && !survey.AnimalAudience(5),"a late arrival changes the cached audience");
            arrival.Away=true;
            survey.Clear();
            foreach(var p in pilots) survey.Add(p,p);
            verify(Matches() && survey.AnimalAudience(5),"a fresh survey hands the audience back");
        // A link keeps its notes on distant pilots from one list to the next.
        // They must be what a count of everybody would give, while ships cross
        // the limit of sight, change planets, leave, and a link falls silent.
        }

        static void Kept()
        {
            const int count=40;
            var pilots=new List<CrewPilot>();
            var frames=new CrewSnapshots();
            var interest=new CrewInterest();
            var links=new CrewSnapshots.Link[count];
            var lists=new CrewInterest.List[count];
            for(int i=0;i<count;i++)
            {
                pilots.Add(new CrewPilot { Peer=i,Aboard=i,Heard=true });
                links[i]=new(true);
                lists[i]=new();
            }
            int wrong=0,soon=0;
            for(int step=0;step<300;step++)
            {
                double t=10+step/15d;
                if(step==150) { frames.Forget(7); pilots.RemoveAll(p=>p.Peer==7); }
                interest.Clear();
                foreach(var p in pilots)
                {
                    int i=p.Peer;
                    double way=(t-10)*.1*(1+i%4)+i;
                    p.Frame=Parked(i,2000+3000*(i/10)+20*(i%10)+(i%3==0?5000*Math.Sin(way):0));
                    p.Frame.Epoch=t;
                    if(i%3==0) { p.Frame.Landed=false; p.Frame.Velocity=new((float)(500*(1+i%4)*Math.Cos(way)),0,0); }
                    if(i%9==0) p.Frame.World=(step+i)/50%2;
                    frames.Observe(i,p.Frame,t);
                }
                foreach(var p in pilots) interest.Add(p,p);
                interest.Ready();
                foreach(var p in pilots)
                {
                    int i=p.Peer;
                    if(interest.Stale(lists[i],i,t)) interest.Make(lists[i],i,t);
                    if((step+i*7)%90<20) continue;
                    int version=links[i].Version;
                    frames.Write(links[i],t,6,i,lists[i]);
                    links[i].Acknowledge((ushort)(links[i].Next-1));
                    if(links[i].Version==version) continue;
                    for(int k=0;k<pilots.Count;k++)
                    {
                        float every=lists[i].Distant(k);
                        if(links[i].Rows[k].Every!=every) wrong++;
                        if(every>0 && every<1) soon++;
                    }
                }
            }
            verify(wrong==0 && soon>0,$"what a link keeps about distant pilots is what a new count gives, {wrong} wrong, {soon} on their way into sight");
        }

        // Who gets what, without a session around it.
        static void Lists()
        {
            var pilots=new List<CrewPilot>();
            void At(int peer,double east,bool walks,int world=0)
            {
                // Walkers have left their ships 500 m to the north.
                var f=Parked(peer,east,walks?-2900:-3400);
                f.World=world;
                if(walks) { f.Outside=true; f.Feet=new(0,-2,-500); f.Stand(f,false); }
                pilots.Add(new CrewPilot { Peer=peer,Aboard=peer,Heard=true,Frame=f });
            }
            At(0,1000,true);
            for(int i=1;i<=60;i++) At(i,1000+i*.5,true);
            At(70,1000+900,false); At(71,1000+60000,false); At(72,1000,false,1); At(73,1000+3000,false);
            pilots[^1].Aboard=0;
            var interest=new CrewInterest();
            foreach(var p in pilots) interest.Add(p,pilots.Find(d=>d.Peer==p.Aboard));
            var near=new CrewInterest.List();
            interest.Make(near,0,10);
            var all=new List<CrewSnapshots.Interest>();
            near.Gather(all);
            float Every(int peer) => all.Find(p=>p.Pilot==peer).Every;
            verify(all.Count==pilots.Count-1 && near.Pilots.Count==62 && near.Pilots[0].Pilot==73 && near.Pilots[1].Pilot==1 && Every(1)==0 && Every(20)>.1f && Every(20)<.2f &&
                Every(50)==.2f && Every(70)==.2f && Every(71)==5 && Every(72)==15,
                "whoever shares the deck comes first, then the nearest, and a friend on another planet costs a sample every 15 s");
            verify(interest.Lowest(40,180)==0 && interest.Lowest(71,180)==71 && double.IsPositiveInfinity(interest.Apart(0,72)) && Math.Abs(interest.Apart(0,10)-5)<.001,
                "distances and the lowest number nearby agree with where people stand");
            pilots[0].Away=true;
            interest.Clear();
            foreach(var p in pilots) interest.Add(p,pilots.Find(d=>d.Peer==p.Aboard));
            verify(interest.Lowest(40,180)==1 && Math.Abs(interest.Apart(0,10)-5)<.001,"whoever has lost the line for long runs nothing for the others and keeps their place");
            pilots[0].Away=false;

            // A fact waits until somebody is near enough, then comes once.
            var facts=new CrewFacts(new[]{ 0f,100f,2200f });
            var link=new CrewFacts.Link();
            foreach(var pilot in pilots) facts.Prepare(pilot.Peer);
            var sent=link.Packets;
            int room=1000;
            List<byte[]> Round(double now) { sent.Clear(); facts.Pick(link,near,now,room,all); return sent; }
            byte[] tool={1},hull={2},frost={3},far={4};
            facts.Keep(1,0,1,tool);
            facts.Keep(1,0,70,far);
            facts.Keep(2,~0,2,frost);
            verify(Round(10).Count==1 && sent[0]==tool,"a pilot who arrives late is told what is in reach, not what is out of it, nor an amendment without its whole");
            facts.Keep(2,0,2,hull);
            verify(Round(11).Count==1 && sent[0]==hull,"a whole that is newer than its amendment makes that unnecessary");
            facts.Keep(2,~0,2,frost);
            verify(Round(12).Count==1 && sent[0]==frost && Round(13).Count==0,"a later amendment follows it once");
            pilots.Find(p=>p.Peer==70).Frame.Latitude=(1000+50)/OceanWorld.RadiusOf(0);
            interest.Clear();
            foreach(var p in pilots) interest.Add(p,pilots.Find(d=>d.Peer==p.Aboard));
            interest.Make(near,0,14);
            verify(Round(14).Count==1 && sent[0]==far,"coming within reach brings the fact, however old");
            // Two vehicles of a pilot on another planet. One stands here without
            // its ship, then goes home, and is not left standing for anybody.
            byte[] hold={5},stray={6},home={7};
            facts.Keep(1,0,72,hold);
            facts.Keep(1,3,72,stray,true);
            bool stands=Round(15).Count==1 && sent[0]==stray;
            facts.Keep(1,3,72,home);
            verify(stands && Round(31).Count==1 && sent[0]==home && Round(47).Count==0,"a vehicle left behind is known to everybody until it is home again, and the others only near their ship");
            room=0;
            facts.Keep(1,0,3,tool);
            bool held=Round(50).Count==0;
            room=1000;
            verify(held && Round(51).Count==1,"a full line delays a fact and does not lose it");
            // The list still names them for a moment. The roster does not, and a
            // guest hangs up on a record about nobody.
            facts.Keep(1,0,3,tool);
            facts.Forget(3);
            verify(Round(52).Count==0,"nobody hears more about a pilot who has just left");

            pilots.Clear();
            interest.Clear();
            for(int i=0;i<200;i++) At(i,1000+i*.5,true);
            foreach(var p in pilots) interest.Add(p,p);
            near=new CrewInterest.List();
            interest.Make(near,0,53);
            verify(near.Pilots.Count==199 && near.Pilots.TrueForAll(p=>p.Every<=.2f),
                "all 199 other walkers on the square stay on the fast pose schedule with parked ships");

            // Ten friends join within five seconds, a tenth of a second of
            // work each. Later there really are too many.
            // Stated, because the setting needs an engine to read.
            CrewLimits.Upload=12.5e6;
            double work=.5,peak=0;
            for(int i=0;i<300;i++) peak=Math.Max(peak,work=CrewLimits.Learn(work,i%30==0?100:.5,1/60f));
            bool friends=CrewLimits.Admits(10,peak);
            for(int i=0;i<1200;i++) work=CrewLimits.Learn(work,6,1/60f);
            verify(friends && !CrewLimits.Admits(10,work),$"friends who join together do not fill the session, {peak:F2} ms, and a host at its limit says so");

            double floor=301*CrewBudget.Floor;
            verify(CrewLimits.Admits(301,work,floor,true) && !CrewLimits.Admits(301,work,floor-1,true) &&
                CrewLimits.Admits(301,11.99,floor,true) && !CrewLimits.Admits(301,12,floor,true) &&
                !CrewLimits.Admits(101,4,floor,false),"only a pilotless server gets 12 ms and every guest still needs the floor");
            verify(CrewTransport.MaxStrangers>=301,"301 simultaneous callers fit before admission");
            verify(CrewGear.Retained>=301,"a whole departing square fits in the host's gear history");

            // A line that takes less gets less, and recovers.
            var budget=new CrewBudget();
            for(int i=0;i<600;i++) { budget.Tick(i/15d,60000,1e9); budget.Spend(budget.Room); }
            double low=budget.Rate;
            for(int i=600;i<1200;i++) { budget.Tick(i/15d,0,1e9); budget.Spend(budget.Room); }
            verify(low==CrewBudget.Floor && budget.Rate==CrewBudget.Most,"a clogged line falls to the floor and climbs back when it clears");
        }

        // Two ships meet head on at 30 m/s, one flown by a guest. Count how many
        // of the possible phases between their send timers register the blow.
        static void Collisions()
        {
            static int Hits(double trip,double behind)
            {
                int hits=0;
                const double tick=1/15d;
                var turned=new Quaternion(0,1,0,0);
                for(int phase=0;phase<30;phase++)
                {
                    var pair=new CrewContacts.Pair();
                    var a=new CrewPilot { Frame=new CrewFrame { Rotation=Quaternion.identity,Warp=1,Velocity=Vector3.forward } };
                    var b=new CrewPilot { Peer=1,Aboard=1,Frame=new CrewFrame { Rotation=turned,Warp=1,Velocity=Vector3.back*30 } };
                    bool hit=false;
                    for(int i=0;i<75;i++)
                    {
                        double now=100+i*tick;
                        a.Frame.Epoch=now;
                        a.Frame.Longitude=(now-100)/OceanWorld.RadiusOf(0);
                        // The newest guest sample to have arrived by now.
                        double sampled=100+(Math.Floor((now-trip*.5-100)/tick-phase/30d)+phase/30d)*tick;
                        b.Frame.Epoch=sampled-behind;
                        b.Frame.Longitude=(90-30*(sampled-100))/OceanWorld.RadiusOf(0);
                        hit|=pair.Step(a,b,(float)tick,now,out _);
                    }
                    if(hit) hits++;
                }
                return hits;
            }
            verify(Hits(.15,.075)<30 && Hits(.15,0)==30 && Hits(.2,0)==30,
                $"at 150 ms round trip {Hits(.15,0)} of 30 collisions register, against {Hits(.15,.075)} with an uncorrected clock. At 200 ms {Hits(.2,0)}, at 250 ms {Hits(.25,0)}, at 300 ms {Hits(.3,0)}");
        }

        static void Fuzz()
        {
            var r=new System.Random(23);
            var host=new CrewSnapshots();
            for(int i=0;i<3;i++) host.Observe(i,Shaken(r,i));
            var pilots=new[]{new CrewPilot(),new CrewPilot { Peer=1 },new CrewPilot { Peer=2 }};
            var snapshot=host.Write(new CrewSnapshots.Link(),1e7,6).ToArray();
            // The same three a moment later, as changes from their last whole pose.
            var moving=new CrewSnapshots();
            var along=new CrewSnapshots.Link(true);
            byte[] onward=null;
            var eyes=new CrewSnapshots.Link(true);
            for(int step=0;step<3;step++)
            {
                for(int i=0;i<3;i++)
                {
                    var f=Parked(i,1200+step*4);
                    f.Landed=false; f.Velocity=new(60,0,0); f.Epoch=50+step/15d;
                    moving.Observe(i,f);
                }
                onward=moving.Write(along,50+step/15d,6).ToArray();
                if(step<2 && new CrewSnapshots().Read(eyes,onward,id=>new CrewPilot { Peer=id,Heard=true,Frame=Parked(id) },new List<CrewSnapshots.Update>())!=CrewSnapshots.Result.Applied)
                    throw new InvalidOperationException("fuzz fixture was refused");
            }
            if(onward.Length>3*40) throw new InvalidOperationException($"three changes take {onward.Length} bytes");
            var w=CrewWire.Writer(4096);
            byte[] Packed(Action<CrewWire> walk) { walk(w.Write()); return w.Written.ToArray(); }
            var ask=new CrewRequest { Number=7,Actor=2,Ship=1,What=CrewAsk.Valve,Body=Parked(1),Eye=new(0,1.6f,0) };
            var hello=new CrewHello { Build="0021",Name="Rowan",Secret=Guid.NewGuid() };
            var welcome=new CrewWelcome { Number=1,Dock=1,Berths=new Vector2Int[4],Ground=new float[CrewGround.Samples*OceanWorld.WorldCount] };
            var share=new CrewSession.CrewShare { Amount=5 };
            var samples=new (string name,byte[] good,Func<byte[],bool> read)[]
            {
                ("snapshot",snapshot,bytes=>
                {
                    var news=new List<CrewSnapshots.Update>();
                    if(new CrewSnapshots().Read(new CrewSnapshots.Link(),bytes,id=>id<3?pilots[id]:null,news)!=CrewSnapshots.Result.Applied) return false;
                    foreach(var update in news) if(!CrewFrame.Valid(update.Frame)) throw new InvalidOperationException("fuzz got an invalid frame through");
                    return true;
                }),
                ("change",onward,bytes=>
                {
                    var news=new List<CrewSnapshots.Update>();
                    var view=new CrewSnapshots.Link(true) { Heard=eyes.Heard,Hearing=true };
                    foreach(var entry in eyes.Keys) view.Keys.Add(entry.Key,(CrewSnapshots.Keep[])entry.Value.Clone());
                    if(new CrewSnapshots().Read(view,bytes,id=>id<3?new CrewPilot { Peer=id,Heard=true,Frame=Parked(id) }:null,news)!=CrewSnapshots.Result.Applied) return false;
                    foreach(var update in news) if(!CrewFrame.Valid(update.Frame)) throw new InvalidOperationException("fuzz got an invalid change through");
                    return true;
                }),
                ("seat",Packed(x=> { var q=new CrewSession.CrewSeat { Dock=3,Ship=1,Leader=1,Aboard=2,InvitedBy=-1,Name="Rowan" }; CrewSession.CrewSeat.Walk(x,ref q); }),
                    bytes=> { var q=new CrewSession.CrewSeat(); var x=new CrewWire().Read(bytes); CrewSession.CrewSeat.Walk(x,ref q); return x.Finished; }),
                ("request",Packed(x=>CrewRequest.Walk(x,ref ask)),bytes=> { var q=new CrewRequest(); var x=new CrewWire().Read(bytes); CrewRequest.Walk(x,ref q); return x.Finished; }),
                ("hello",Packed(x=> { CrewHello.Head(x,ref hello); CrewHello.Rest(x,ref hello); }),bytes=> { var q=new CrewHello(); var x=new CrewWire().Read(bytes); CrewHello.Head(x,ref q); CrewHello.Rest(x,ref q); return x.Finished; }),
                ("welcome",Packed(x=>CrewWelcome.Walk(x,ref welcome)),bytes=> { var q=new CrewWelcome(); var x=new CrewWire().Read(bytes); CrewWelcome.Walk(x,ref q); return x.Finished; }),
                ("legacy settlement",Packed(x=>CrewSession.CrewShare.Walk(x,ref share)),bytes=> { var q=new CrewSession.CrewShare(); var x=new CrewWire().Read(bytes); CrewSession.CrewShare.Walk(x,ref q); return x.Finished; }),
                ("tread",new CrewTracks.StrikeData{sole=new Place(1,2,3,4),axis=Vector3.forward}.Encode(),bytes=>CrewTracks.StrikeData.Read(Bin(bytes),out _)),
                ("gear",new byte[28],bytes=>CrewGear.State.Read(Bin(bytes),out _)),
                ("damage",CrewDamage.Encode(new CrewDamage.Snapshot{Revision=3}),bytes=>CrewDamage.Decode(Bin(bytes))!=null),
                ("death",new byte[160],bytes=>CrewMortality.Read(Bin(bytes),out _)),
                ("school",new byte[17+40],bytes=>CrewMarine.Read(Bin(bytes),0,new MarineField.Swimmer[MarineField.Capacity],out _)),
                ("trike",new byte[49],bytes=>CrewTrikes.Pose.Read(Bin(bytes),out _)),
            };
            static BinaryReader Bin(byte[] bytes) => new(new MemoryStream(bytes,false));
            int rounds=0,through=0;
            foreach(var (name,good,read) in samples)
            {
                for(int n=0;n<20000;n++,rounds++)
                {
                    var bytes=(byte[])good.Clone();
                    switch(n%4)
                    {
                        case 0: for(int k=r.Next(1,6);k>0;k--) bytes[r.Next(bytes.Length)]^=(byte)(1<<r.Next(8)); break;
                        case 1: Array.Resize(ref bytes,r.Next(bytes.Length+1)); break;
                        case 2: Array.Resize(ref bytes,bytes.Length+r.Next(1,40)); break;
                        default: r.NextBytes(bytes.AsSpan(r.Next(bytes.Length))); break;
                    }
                    try { if(read(bytes)) through++; }
                    // The replica dispatcher closes the link on these four.
                    catch(Exception e) when(e is IOException or ArgumentException or OverflowException or FormatException) { }
                    catch(Exception e) { throw new InvalidOperationException($"{name} threw {e.GetType().Name} on fuzzed input. {e.Message}"); }
                }
            }
            verify(true,$"{rounds} damaged messages of {samples.Length} kinds, {through} still legal, none escaped validation");
        }

        // Real sockets on loopback. Silence, garbage and a flood of strangers
        // must not keep a pilot out, and a refusal has to arrive.
        internal static void Sockets(int port,Action<bool,string> check)
        {
            verify=check;
            using var host=new CrewTransport();
            host.Host("127.0.0.1",port);
            CrewEvent Next(CrewTransport from,Func<CrewEvent,bool> want,string what,double limit=4)
            {
                double until=CrewTransport.Now+limit;
                while(CrewTransport.Now<until)
                {
                    if(from.TryRead(out var e)) { if(want(e)) return e; }
                    else Thread.Sleep(2);
                }
                throw new TimeoutException("Sockets waited for "+what);
            }
            Next(host,e=>e.Kind==CrewEventKind.Listening,"listening");
            var silent=new List<Socket>();
            Socket Open()
            {
                var s=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                s.Connect("127.0.0.1",port);
                silent.Add(s);
                return s;
            }
            try
            {
                for(int i=0;i<12;i++) Open();
                Open().Send(new byte[]{1,2,3,4,5,6,7,8});
                var half=Open();
                half.Send(new byte[]{0x48,0x4c});
                var huge=Open();
                huge.Send(new byte[]{0x48,0x4c,0x50,2,0x7f,0xff,0xff,0xff});
                // Friends who press Join in the same second, before the host
                // has read a word from any of them.
                var friends=new List<CrewTransport>();
                try
                {
                    for(int i=0;i<40;i++) { friends.Add(new CrewTransport()); friends[i].Join("127.0.0.1",port); }
                    foreach(var friend in friends) Next(friend,e=>e.Kind==CrewEventKind.Connected,"a friend among forty");
                    Thread.Sleep(100);
                    verify(!friends.Exists(f=>f.TryRead(out _)),"forty friends who join at once all get a place at the door");
                }
                finally { foreach(var friend in friends) friend.Dispose(); }
                using var guest=new CrewTransport();
                double begun=CrewTransport.Now;
                guest.Join("127.0.0.1",port);
                Next(guest,e=>e.Kind==CrewEventKind.Connected,"a place among strangers");
                double took=CrewTransport.Now-begun;
                guest.Send(0,new byte[]{42});
                var hello=Next(host,e=>e.Kind==CrewEventKind.Data && e.Payload.Length==1 && e.Payload[0]==42,"the greeting");
                host.Admit(hello.Link);
                for(int i=0;i<12;i++) Open();
                Thread.Sleep(150);
                guest.Send(0,new byte[]{43});
                Next(host,e=>e.Kind==CrewEventKind.Data && e.Payload[0]==43,"an admitted pilot after a second flood");
                verify(took<2,$"fifteen silent or broken strangers delayed a join by {took*1000:F0} ms, and cannot displace a pilot");
                var traffic=host.Traffic(hello.Link);
                verify(traffic.BytesIn==4+2*5 && traffic.FramesIn==2,$"traffic counts {traffic.BytesIn} B in {traffic.FramesIn} frames");
                for(int i=0;i<20;i++) guest.Send(0,new byte[4000]);
                host.Send(hello.Link,new byte[]{99});
                host.Dismiss(hello.Link);
                Next(guest,e=>e.Kind==CrewEventKind.Data && e.Payload[0]==99,"the reason for a dismissal");
                var end=Next(host,e=>e.Kind==CrewEventKind.Disconnected && e.Link==hello.Link,"the dismissal to finish",2.5);
                verify(end.Traffic.BytesOut>=4+5,"a dismissed peer reads why, even with its own bytes still in flight");
            }
            finally { foreach(var s in silent) s.Dispose(); }
        }
    }
}
