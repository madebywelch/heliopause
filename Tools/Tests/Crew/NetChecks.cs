using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

namespace Heliopause
{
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
            Golden();
            Snapshots();
            Requests();
            Probe();
            Collisions();
            Fuzz();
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
            World=0,Latitude=east/OceanWorld.Radius,Longitude=north/OceanWorld.Radius,Altitude=12.5,Epoch=10,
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
                double reach=OceanWorld.Radius+f.Altitude;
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
            double turn=2*Math.PI*OceanWorld.Radius;
            var over=new Place(0,turn*.25+100,50,3);
            verify(Math.Abs(over.East-(turn*.25-100))<1e-6 && Math.Abs(Math.Abs(over.North)-(turn*.5-50))<1e-6 &&
                Math.Abs(new Place(1,0,turn*.5+7,0).North-(7-turn*.5))<1e-6 && Place.Valid(0,over.East,over.North),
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
                var start=new Place(i%4,(r.NextDouble()-.5)*turn*(i%7==0?.49999:.45),(r.NextDouble()-.5)*turn,r.NextDouble()*9000);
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
                var berth=Parked(1,latitude*OceanWorld.Radius,longitude*OceanWorld.Radius-30);
                var next=Parked(2,latitude*OceanWorld.Radius+20,longitude*OceanWorld.Radius-30+metres);
                if(!CrewCoordinates.Relative(berth,next,out var hull,out _) || !CrewCoordinates.Relative(berth,Place.Of(next),out var boots,out _)) throw new InvalidOperationException("lost a neighbour");
                var grid=new Vector2(20,metres);
                foreach(var met in new[]{hull,boots}) adrift=Math.Max(adrift,(new Vector2(met.x,met.z)-grid).magnitude);
            }
            verify(adrift<.06,$"a neighbour stands on the ground they landed on, within {adrift*1000:F0} mm at any latitude");
            var high=new Place(0,1.3*OceanWorld.Radius,0,OceanWorld.LocalRange);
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

                // The host allows a tree felled at their feet, and none a kilometre away.
                var step=ship.Rotation*seen.Feet;
                const double spacing=FloraField.TreeSide/(double)FloraField.TreeRows;
                var tree=new CrewPlants.Change { x=(int)Math.Floor((east+step.x)/spacing),z=(int)Math.Floor((north+step.z)/spacing) };
                var distant=tree;
                distant.x+=(int)(1000/spacing);
                if(!walker.Grounded || !seen.Grounded || moved>.02f || !beside || !tree.Near(ship,seen) || distant.Near(ship,seen))
                    throw new InvalidOperationException($"a walker {metres} m from their ship at {east}, {north} came through {moved} m off, beside a friend {beside}, own tree {tree.Near(ship,seen)}, distant tree {distant.Near(ship,seen)}");
            }
            verify(true,$"a walker up to 40 km from their ship arrives within {worst*1000:F1} mm, beside their friend, with their own trees in reach");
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
        }

        // The wire as bytes. When a walk changes, raise the layout number next
        // to it and paste the new value. Never do only one of the two.
        static void Golden()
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
                    Handling=FreightAction.Secure,Revision=4,Cargo=new Guid(1,2,3,4,5,6,7,8,9,10,11),Action=CrewAction.Board,Target=1 };
                CrewRequest.Walk(w.Write(),ref ask);
                request=unchecked(request*31+Hash(w.Written));
            }
            var hello=new CrewHello { Build="0021",Protocol=77,Name="Rowan",Secret=new Guid(1,2,3,4,5,6,7,8,9,10,11),Ship=ShipType.Sounder.Id };
            CrewHello.Head(w.Write(),ref hello);
            uint head=Hash(w.Written);
            CrewHello.Rest(w,ref hello);
            var welcome=new CrewWelcome { Number=1,Dock=2,Seed=3,Epoch=4,Weather=5,Berths=new Vector2Int[4],Ground=new float[CrewGround.Samples*OceanWorld.WorldCount] };
            CrewWelcome.Walk(w.Write(),ref welcome);
            uint door=Hash(w.Written);
            string now=$"{CrewFrame.Layout}:{frame:x8} {CrewRequest.Layout}:{request:x8} {CrewWelcome.Layout}:{door:x8} head:{head:x8}";
            const string golden="4:3472dc51 4:a4d5dce1 1:59da97d3 head:251fb4aa";
            verify(now==golden,$"wire layouts match their version numbers, {now}");
            verify(CrewSession.Protocol!=0,$"protocol {CrewSession.Protocol:x8}");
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
                        a.Frame.Longitude=(now-100)/OceanWorld.Radius;
                        // The newest guest sample to have arrived by now.
                        double sampled=100+(Math.Floor((now-trip*.5-100)/tick-phase/30d)+phase/30d)*tick;
                        b.Frame.Epoch=sampled-behind;
                        b.Frame.Longitude=(90-30*(sampled-100))/OceanWorld.Radius;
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
                ("request",Packed(x=>CrewRequest.Walk(x,ref ask)),bytes=> { var q=new CrewRequest(); var x=new CrewWire().Read(bytes); CrewRequest.Walk(x,ref q); return x.Finished; }),
                ("hello",Packed(x=> { CrewHello.Head(x,ref hello); CrewHello.Rest(x,ref hello); }),bytes=> { var q=new CrewHello(); var x=new CrewWire().Read(bytes); CrewHello.Head(x,ref q); CrewHello.Rest(x,ref q); return x.Finished; }),
                ("welcome",Packed(x=>CrewWelcome.Walk(x,ref welcome)),bytes=> { var q=new CrewWelcome(); var x=new CrewWire().Read(bytes); CrewWelcome.Walk(x,ref q); return x.Finished; }),
                ("share",Packed(x=>CrewSession.CrewShare.Walk(x,ref share)),bytes=> { var q=new CrewSession.CrewShare(); var x=new CrewWire().Read(bytes); CrewSession.CrewShare.Walk(x,ref q); return x.Finished; }),
                ("tread",new CrewTracks.StrikeData{sole=new Place(1,2,3,4),axis=Vector3.forward}.Encode(),bytes=>CrewTracks.StrikeData.Read(Bin(bytes),out _)),
                ("gear",new byte[28],bytes=>CrewGear.State.Read(Bin(bytes),out _)),
                ("damage",CrewDamage.Encode(new CrewDamage.Snapshot{Revision=3}),bytes=>CrewDamage.Decode(Bin(bytes))!=null),
                ("death",new byte[160],bytes=>CrewMortality.Read(Bin(bytes),out _)),
                ("school",new byte[78],bytes=>CrewMarine.Read(Bin(bytes),new MarineField.Swimmer[MarineField.Capacity],out _)),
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
