using UnityEngine;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static void TrikePhysics()
        {
            // Use the production integration order, including the 0020
            // coast rule on both ignition states as a fixed reference.
            float Distance(float start,float gravity,bool powered,bool brake=false,bool previous=false)
            {
                float v=start,run=0;
                const float dt=.01f;
                for(int i=0;i<5000 && v!=0;i++)
                {
                    v=previous?Mathf.MoveTowards(v,0,3.3f*dt):
                        CargoTrike.Roll(v,0,gravity,false,dt,powered,brake);
                    run+=v*dt;
                }
                return v==0?run:float.NaN;
            }
            // Same bike on every world. At zero drive a grade must work
            // against uphill momentum, through rest, into downhill motion.
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                float g=(float)(OceanWorld.Mu(world)/(OceanWorld.RadiusOf(world)*OceanWorld.RadiusOf(world)));
                foreach(float start in new[]{2f,9f})
                {
                    float old=Distance(start,g,false,previous:true);
                    float on=Distance(start,g,true),off=Distance(start,g,false);
                    float stop=Distance(start,g,true,true);
                    // The tyres hold less below 1.6 m/s², which leaves Vesper as it was.
                    float grip=Mathf.Min(1,g/1.6f);
                    Require(stop>0 && stop<on && on*grip<old*.85f && off>old &&
                        Mathf.Abs(Distance(-start,g,true)+on)<.001f &&
                        CargoTrike.Roll(start,0,g,false,.01f,true)<start-.033f*grip,
                        $"{OceanWorld.Name(world)} from {start} m/s, 0020 {old:F2} m, motor {on:F2} m, " +
                        $"coast {off:F2} m, brake {stop:F2} m");
                }
                float down=.34f*g,load=.94f*g;
                float uphill=.75f,downhill=0,flat=2,metal=2,roadRun=0,deckRun=0;
                for(int i=0;i<400;i++)
                {
                    uphill=CargoTrike.Roll(uphill,-down,load,false,.01f);
                    downhill=CargoTrike.Roll(downhill,down,load,false,.01f);
                    flat=CargoTrike.Roll(flat,0,g,false,.01f);
                    metal=CargoTrike.Roll(metal,0,g,true,.01f);
                    roadRun+=flat*.01f;
                    deckRun+=metal*.01f;
                }
                Require(uphill<0 && downhill>0 && roadRun>0 && roadRun<deckRun && deckRun<8 &&
                    CargoTrike.Roll(.0001f,0,g,false,.01f)==0 &&
                    CargoTrike.Roll(.04f,0,g,false,.01f,true)>0 &&
                    CargoTrike.Roll(0,down,load,false,.01f,true)>0 &&
                    CargoTrike.Roll(0,down,load,false,.01f,true,true)==0 &&
                    CargoTrike.Roll(-2,-down,load,false,.01f)==-CargoTrike.Roll(2,down,load,false,.01f),
                    $"{OceanWorld.Name(world)} rollback and four seconds of coast, terrain {roadRun:F2} m, deck {deckRun:F2} m");
            }

            float Stop(float gravity) => Distance(9,gravity,true,true);
            Require(Mathf.Abs(Stop(1.92f)-Stop(1.80f))<.02f,"the brake is as good on Lumen as on Vesper");
            Require(Stop(.80f)/Stop(1.80f) is >1.6f and <2.1f,$"braking from 9 m/s takes {Stop(1.80f):F1} m on Vesper and {Stop(.80f):F1} m on Rime");

            // At a tilted seam the ray on the lower plate is already
            // displaced along the slope. The tyre must still sit on the lip.
            float worstGap=0;
            for(int degrees=0;degrees<=35;degrees++)
            {
                float a=degrees*Mathf.Deg2Rad;
                var axis=new Vector3(0,-Mathf.Sin(a),Mathf.Cos(a));
                float step=.041f/axis.z;
                float past=-step*axis.y;
                float rise=CargoRamp.EdgeRise(past,axis);
                worstGap=Mathf.Max(worstGap,Mathf.Abs(rise-step));
                worstGap=Mathf.Max(worstGap,Mathf.Abs(CargoRamp.EdgeRise(past+.17f,axis)));
            }
            Require(worstGap<.0001f,"continuous tyre contact across all 36 ramp grades");

            // One rear wheel crosses the step while the other still rides
            // the upper plate. Compare camera tilt to the old point contact.
            foreach(int hz in new[]{30,60,120})
            {
                float peak=0,previous=0;
                var seat=new CargoTrike.RiderSeat();
                for(int i=-hz/4;i<hz;i++)
                {
                    float past=2.55f*i/hz;
                    float drop=past<0?0:.041f-CargoRamp.EdgeRise(past,Vector3.forward);
                    float roll=drop/(2*TrikeModel.HalfTrack);
                    seat.Sample(new Vector3(0,-drop*.25f,past),new Vector3(roll,1,0).normalized,1f/hz);
                    peak=Mathf.Max(peak,Mathf.Abs(seat.Up.x-previous));
                    previous=seat.Up.x;
                }
                float oldStep=.041f/(2*TrikeModel.HalfTrack);
                Require(peak<oldStep*.31f && Mathf.Abs(previous-oldStep)<.0002f &&
                    Mathf.Abs(seat.Heave)<.0001f,
                    $"seat settles at {hz} Hz, peak roll step {peak*Mathf.Rad2Deg:F3} degrees");
            }
            Suspension();
        }

        // Pose the contact plane as SeatWheels does, over a road with one stone
        // in the port wheel's path.
        static void Roll(TrikeSprings springs,float along,float gravity,float dt)
        {
            Vector3 Contact(float x,float z)
            {
                float d=(along+z-4)/.35f;
                return new(x,x<0 && d*d<1 ? .06f*(1-d*d)*(1-d*d) : 0,along+z);
            }
            Vector3 nose=Contact(0,TrikeModel.HalfBase),left=Contact(-TrikeModel.HalfTrack,-TrikeModel.HalfBase),
                right=Contact(TrikeModel.HalfTrack,-TrikeModel.HalfBase),rear=(left+right)*.5f;
            springs.Follow((nose+rear)*.5f,Quaternion.LookRotation(nose-rear,Vector3.Cross(nose-rear,right-left)),
                Vector3.up,gravity,Vector3.zero,dt);
        }

        // Ride over a square kerb in frames of the given length, sliced as the
        // solver slices them. Returns the highest front wheel and body.
        static (float hop,float heave) Kerb(float height,float speed,float edge,System.Func<float> frame)
        {
            var springs=new TrikeSprings();
            springs.Carry(286,true,0);
            float along=0,hop=0,heave=-1;
            void Step(float dt)
            {
                along+=speed*dt;
                Vector3 Contact(float x,float z) => new(x,along+z>edge?height:0,along+z);
                Vector3 nose=Contact(0,TrikeModel.HalfBase),left=Contact(-TrikeModel.HalfTrack,-TrikeModel.HalfBase),
                    right=Contact(TrikeModel.HalfTrack,-TrikeModel.HalfBase),rear=(left+right)*.5f;
                springs.Follow((nose+rear)*.5f,Quaternion.LookRotation(nose-rear,Vector3.Cross(nose-rear,right-left)),
                    Vector3.up,1.5f,Vector3.zero,dt);
                hop=Mathf.Max(hop,springs.Front.Airborne);
                heave=Mathf.Max(heave,springs.Heave);
            }
            Step(.001f);
            for(float t=0;t<2.6f;)
            {
                float dt=frame();
                t+=dt;
                while(dt>0)
                {
                    float step=Mathf.Min(dt,.01f);
                    dt-=step;
                    Step(step);
                }
            }
            return (hop,heave);
        }

        static void Suspension()
        {
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                float g=(float)(OceanWorld.Mu(world)/(OceanWorld.RadiusOf(world)*OceanWorld.RadiusOf(world)));
                var springs=new TrikeSprings();
                Roll(springs,0,g,.01f);
                float bare=springs.Front.Compression;
                springs.Carry(286,true,60);
                for(int i=0;i<400;i++) Roll(springs,0,g,.01f);
                // The springs carry less than half as much on the moon.
                float light=Mathf.Min(1,g/.8f);
                Require(!springs.Moving && bare>.005f*light && springs.Front.Compression>bare+.003f*light &&
                    springs.Front.Compression<.3f*TrikeSprings.FrontTravel && springs.Left.Compression<.3f*TrikeSprings.RearTravel &&
                    Mathf.Abs(springs.Left.Compression-springs.Right.Compression)<.0005f && springs.Front.Squash>.001f*light,
                    $"{OceanWorld.Name(world)} trike settles from {1000*bare:F0} to {1000*springs.Front.Compression:F0} mm under rider and case");
                float held=springs.Heave;
                Roll(springs,0,g,0);
                Require(springs.Heave==held,"a paused trike holds its pose");
            }

            // Sample at a common time. Substeps make the frame rate irrelevant.
            float expected=float.NaN;
            foreach(int hz in new[]{20,30,60,140})
            {
                var springs=new TrikeSprings();
                springs.Carry(286,true,0);
                Roll(springs,0,1.5f,.01f);
                float port=0,starboard=0,along=0;
                for(int i=0;i<hz*17/10;i++)
                    for(float rest=1f/hz;rest>1e-6f;)
                    {
                        float step=Mathf.Min(rest,.01f);
                        rest-=step;
                        along+=3*step;
                        Roll(springs,along,1.5f,step);
                        port=Mathf.Max(port,springs.Left.Compression);
                        starboard=Mathf.Max(starboard,springs.Right.Compression);
                    }
                float now=springs.Left.Compression;
                if(float.IsNaN(expected)) expected=now;
                Require(port>starboard+.012f && port<=TrikeSprings.RearTravel && Mathf.Abs(now-expected)<.002f,
                    $"port wheel climbs the stone alone at {hz} Hz, {1000*port:F0} against {1000*starboard:F0} mm");
            }

            // The edge can fall in any slice of a frame, however short.
            foreach(float height in new[]{.055f,.08f,.10f})
            {
                float low=1,high=0,sink=1,rise=-1;
                void Note((float hop,float heave) seen)
                {
                    low=Mathf.Min(low,seen.hop); high=Mathf.Max(high,seen.hop);
                    sink=Mathf.Min(sink,seen.heave); rise=Mathf.Max(rise,seen.heave);
                }
                foreach(int hz in new[]{20,60,90,144})
                    for(int phase=0;phase<6;phase++) Note(Kerb(height,2.55f,3+phase*.011f,() => 1f/hz));
                var uneven=new System.Random(3);
                for(int run=0;run<30;run++)
                    Note(Kerb(height,2.55f,3+.1f*(float)uneven.NextDouble(),() => .0108f+.007f*(float)uneven.NextDouble()));
                Require(high-low<.008f && rise-sink<.006f && high<.09f,
                    $"{1000*height:F0} mm kerb lifts the front wheel {1000*low:F1} to {1000*high:F1} mm and the body {1000*sink:F1} to {1000*rise:F1} mm at any frame rate");
            }

            // A parked trike settles again when the ship leans under it.
            var parked=new TrikeSprings();
            var lean=Vector3.up;
            void Park(TrikeSprings springs,int frames)
            {
                for(int i=0;i<frames;i++) springs.Follow(Vector3.zero,Quaternion.identity,lean,1.5f,Vector3.zero,1f/60);
            }
            Park(parked,300);
            Require(!parked.Moving,"a parked trike sleeps");
            for(int i=1;i<=1200;i++)
            {
                lean=Quaternion.Euler(0,0,i*.01f)*Vector3.up;
                Park(parked,1);
            }
            Park(parked,300);
            var balanced=new TrikeSprings();
            Park(balanced,1);
            Require(!parked.Moving && parked.Right.Compression-parked.Left.Compression>.004f &&
                Mathf.Abs(parked.Left.Compression-balanced.Left.Compression)<.0005f &&
                Mathf.Abs(parked.Right.Compression-balanced.Right.Compression)<.0005f,
                $"a trike on a leaning deck settles to {1000*parked.Left.Compression:F1} and {1000*parked.Right.Compression:F1} mm");

            // Each wheel answers for its own ground, on the deck, the treads and the soil past the tip.
            var tip=CargoRamp.TipAt(1,17,out var tilt,out _);
            var across=CargoTrike.Soil(tip,Quaternion.LookRotation(CargoRamp.Hinge-tip),tip);
            Require(CargoTrike.Soil(new Vector3(TrikeModel.ParkX,TrikeModel.Deck,TrikeModel.Berth),Quaternion.identity,tip)==Vector3.zero &&
                CargoTrike.Soil(CargoRamp.Hinge+tilt*new Vector3(0,4,0),tilt*Quaternion.Euler(90,0,0),tip)==Vector3.zero &&
                across.x==0 && across.y==1 && across.z==1 &&
                CargoTrike.Soil(new Vector3(0,tip.y,tip.z+3),Quaternion.identity,CargoRamp.TipAt(0,0,out _,out _))==Vector3.one,
                "soil is judged under each wheel");

            var wild=new TrikeSprings();
            var random=new System.Random(7);
            bool sound=true;
            for(int i=0;i<4000;i++)
            {
                float Any() => random.Next(9)==0?float.NaN:(float)random.NextDouble()*4-2;
                wild.Follow(new Vector3(Any(),Any(),Any()),Quaternion.Euler(random.Next(-90,90),random.Next(360),0),Vector3.up,1.5f,new Vector3(Any(),1,0),Any()*.05f);
                sound&=wild.Front.Compression>=-.0001f && wild.Front.Compression<=TrikeSprings.FrontTravel+.0001f &&
                    float.IsFinite(wild.Heave+wild.Pitch+wild.Roll);
            }
            Require(sound,"suspension stays finite and inside its stroke");
        }
    }
}
