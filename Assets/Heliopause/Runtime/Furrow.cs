using System;
using UnityEngine;

namespace Heliopause
{
    // A ship that slides over the ground digs in. Shoes and belly sink until the
    // ground carries the load on them, and the soil in front of what has sunk has to
    // be pushed aside. The strengths are those of GroundMatter, which GroundPlough
    // uses for hard crashes. Bare rock hardly gives way, so friction is all there.
    public sealed partial class ProximityFlight
    {
        // What the lift valves add when C presses her down, in m/s² of a Kestrel. Left
        // alone on the ground they press with half of it until she stands.
        const float Jets=5.1f;
        // Friction of shoes and torn skin on any ground.
        const float Rub=.7f;
        // Soil that is pushed aside also lifts what pushes it, by this share. The brake
        // can therefore never be more than the load divided by it.
        const float Rake=.35f;
        // The heap in front of a slow blade holds this many times the strength of the ground.
        const float Wedge=3.5f;
        // Metres of loose snow for a full cover, and its density.
        const float Powder=.2f, PowderDensity=150;
        const float Bite=.15f;       // Seconds to sink in.
        const float LegDepth=.7f;
        internal const float BellyDepth=.9f;
        // The most that a strut takes from ahead, in units of the parked load on it at 1 g.
        const float Snap=6;
        const float RutOpens=5, RutCloses=4; // m/s

        [Serializable]
        internal struct Rut { public double east,north; public float depth; public bool open; }
        // Port shoes, starboard shoes and belly.
        readonly Rut[] ruts=new Rut[3];
        // Depth of the four shoes and the belly, and the force on each per kilogram.
        readonly float[] sunk=new float[5], brake=new float[5];
        GroundMatter bed;
        int bedWorld=-1;
        double bedEast,bedNorth;
        float aloft=1;
        // How far she lies below the untouched ground while she slides.
        float plunge;

        internal bool Skidding => aloft<.3f;
        // How hard she ploughs, from 0 to 1, where, and the share of rock in it.
        internal float Furrowing { get; private set; }
        internal Vector3 FurrowMouth { get; private set; }
        internal float FurrowRock { get; private set; }
        internal float FurrowSnow { get; private set; }

        // A moving hull on the ground is neither parked nor waiting in a hover.
        // Keep its slip, the cut in progress and the hit that has just been charged.
        // The course already records its position, attitude and linear velocity.
        [Serializable]
        internal struct SkidRecord
        {
            public Vector3 Spin, Struck;
            public float Gap, Aloft, Touch, Plunge, Quiet, Crush;
            public float[] Sunk, Brake;
            public Rut[] Ruts;

            internal readonly bool Valid
            {
                get
                {
                    if(Sunk is not { Length:5 } || Brake is not { Length:5 } || Ruts is not { Length:3 } ||
                        !(Spin.sqrMagnitude<=Whirl*Whirl+.001f && Struck.sqrMagnitude<10000 &&
                          Gap is >=0 and <1 && Aloft is >=0 and <.3f && Touch is >=0 and <=1 &&
                          Plunge is >=0 and <=BellyDepth && Quiet is >=0 and <=1.5f && Crush is >=0 and <=.22f)) return false;
                    for(int i=0;i<5;i++)
                        if(!(Sunk[i] is >=0 and <=BellyDepth && Brake[i] is >=0 and <=MaxAcceleration)) return false;
                    foreach(var rut in Ruts)
                        if(!(Math.Abs(rut.east)<1e8 && Math.Abs(rut.north)<1e8 && rut.depth is >=0 and <=BellyDepth)) return false;
                    return true;
                }
            }
        }

        internal SkidRecord CaptureSkid()
        {
            if(!Skidding || Offshore || lifting || Ploughing || Clearance>=1 || !(Tumbling || touch>0 || Furrowing>0)) return default;
            return new SkidRecord
            {
                Spin=AngularVelocity, Struck=struck, Gap=Clearance, Aloft=aloft, Touch=touch, Plunge=plunge,
                Quiet=quietTime, Crush=crushDelay, Sunk=(float[])sunk.Clone(), Brake=(float[])brake.Clone(), Ruts=(Rut[])ruts.Clone()
            };
        }

        internal void RestoreSkid(in SkidRecord skid,bool tumble)
        {
            (Tumbling,AngularVelocity,Clearance)=(tumble,skid.Spin,skid.Gap);
            (struck,quietTime,crushDelay)=(skid.Struck,skid.Quiet,skid.Crush);
            (aloft,touch,plunge)=(skid.Aloft,skid.Touch,skid.Plunge);
            skid.Sunk.CopyTo(sunk,0);
            skid.Brake.CopyTo(brake,0);
            skid.Ruts.CopyTo(ruts,0);
        }

        void Furrow(Expedition game,ref Vector3 v,Vector3 drive,Vector3 input,float press,Vector3 normal,in ShipMass mass,float floor,bool touched,float dt)
        {
            // Rough ground lets go of her for a finger's breadth again and again.
            aloft=touched || altitudeMetres-floor<.04f ? 0 : aloft+dt;
            Furrowing=0;
            var slide=Vector3.ProjectOnPlane(v,normal);
            float speed=slide.magnitude;
            Span<float> share=stackalloc float[5];
            if(aloft>.12f || lifting || input.y>0 || Offshore || speed<.02f ||
                !hull.Loads(game,(float)(altitudeMetres-elevation)+plunge,share,out var belly))
            {
                // Over a dip or away. The rut ends where she left the ground.
                if(aloft>.3f || lifting) for(int k=0;k<ruts.Length;k++) ruts[k].open=false;
                Array.Clear(sunk,0,sunk.Length);
                Array.Clear(brake,0,brake.Length);
                plunge=Mathf.MoveTowards(plunge,0,dt);
                return;
            }
            var course=slide/speed;
            var pose=game.Rotation;
            var feet=LandingGear.Feet;
            var type=Fleet.Active;
            float gravity=Orbit.GravityAt(Position.y);
            // The ground bears her weight and the jets, unless the engines carry a part.
            float carried=Mathf.Clamp(-drive.y,0,gravity+press), load=press>0 ? gravity+press : carried;
            var middle=pose*(share[4]>.5f ? belly : new Vector3(0,feet[0].y,LandingSupport.Midships));
            Survey(middle);
            float soft=bed.strength/(1+speed/bed.slip), flow=bed.bulk*speed*speed;
            FurrowSnow=game.weather.Snow?.On(bedEast,bedNorth,Mathf.Max(0,Position.y+middle.y),normal,FurrowRock).depth ?? 0;
            float powder=Powder*(1-FurrowRock)*FurrowSnow*PowderDensity*speed*speed;
            var heart=new Vector3(0,type.Heart,LandingSupport.Midships+type.Balance);
            float total=0, deep=0, rate=1-Mathf.Exp(-dt/Bite);
            Vector3 push=default,turn=default;
            var mouth=Vector3.zero;
            for(int i=0;i<5;i++)
            {
                float depth=0, force=0, burden=share[i]*load*mass.Kilograms;
                var point=i<4 ? feet[i] : belly;
                if(burden>0)
                {
                    float width=i<4 ? 2*type.Shoe.Half.x : .6f*type.Waterplane.x;
                    float area=i<4 ? width*2*type.Shoe.Half.y : width*.1f*type.Waterplane.y;
                    // Shoes that run in the rut of those ahead find less in their way.
                    if(i is 2 or 3 && share[i-2]>0 && Mathf.Abs(Vector3.Dot(course,pose*Vector3.forward))>.97f) width*=.5f;
                    float Hold(float z) => Mathf.Min(1,2.5f*z)*soft+bed.gradient*z;
                    float low=0, high=i<4 ? LegDepth : BellyDepth;
                    for(int pass=0;pass<12;pass++)
                    {
                        depth=.5f*(low+high);
                        float hold=Hold(depth);
                        if(area*hold+Rake*width*depth*(Wedge*hold+flow)<burden) low=depth; else high=depth;
                    }
                    depth=sunk[i]+(depth-sunk[i])*rate;
                    force=Mathf.Min(burden/Rake,width*(depth*(Wedge*Hold(depth)+flow)+powder))/mass.Kilograms;
                }
                sunk[i]=depth;
                brake[i]+=(force-brake[i])*rate;
                force=brake[i];
                if(i<4 && force>Snap*.25f*9.81f && game.damage.LegIntact(i))
                {
                    game.damage.Contact(feet[i],Quaternion.Inverse(pose)*Vector3.up,HullDamage.ShearSpeed+1,i+2);
                    ImpactCount++;
                }
                // What the contact solve did not see of the load rubs as well.
                force+=Rub*share[i]*(Tumbling ? Mathf.Max(0,load-carried) : load);
                total+=force;
                deep+=share[i]*depth;
                // Each one is held back against its own way over the ground, so a ship
                // that swings round is stopped from swinging too.
                var arm=pose*(point-heart);
                var way=Vector3.ProjectOnPlane(v+Vector3.Cross(AngularVelocity,arm),normal);
                var back=-way/Mathf.Max(.3f,way.magnitude);
                push+=back*force;
                turn+=Spin(pose,arm,back)*force;
                mouth+=pose*point*force;
            }
            if(total<=0) return;
            // It can stop her and no more.
            float lost=Mathf.Max(0,-Vector3.Dot(push,course))*dt, spent=Mathf.Min(1,speed/Mathf.Max(1e-5f,lost))*dt;
            v+=push*spent;
            // Set down on level shoes or skin she keeps her attitude, see SolidContact.
            if(Tumbling)
            {
                var spin=AngularVelocity+turn*spent;
                // The belly bears along its length and does not turn on the spot.
                spin.y=Mathf.MoveTowards(spin.y,0,brake[4]*.2f*type.Waterplane.y/type.Inertia.y*dt);
                AngularVelocity=Vector3.ClampMagnitude(spin,Whirl);
            }
            FurrowMouth=mouth/total;
            Furrowing=Mathf.Clamp01(deep*8)*Mathf.InverseLerp(1,20,speed);
            // The cut below her comes at the end, and she lies in it at the same height.
            plunge=deep*Mathf.InverseLerp(1,RutCloses,speed);
            var ahead=new Vector2(course.x,course.z).normalized;
            for(int k=0;k<ruts.Length;k++)
            {
                int near=k<2 ? k+2 : 4, far=k<2 ? k : 4;
                if(share[near]<=0) near=far; else if(share[far]<=0) far=near;
                if(share[far]<=0) continue;
                Vector2 Flat(int i) { var p=pose*(i<4 ? feet[i] : belly); return new(p.x,p.z); }
                var (first,last)=(Flat(far),Flat(near));
                if(Vector2.Dot(first-last,ahead)<0) (first,last)=(last,first);
                float width=k<2 ? type.Shoe.Half.x : .3f*type.Waterplane.x;
                Trace(ref ruts[k],first+ahead*Mathf.Min(4,.5f*speed*speed*dt/Mathf.Max(1e-5f,lost)),last-ahead*(k<2 ? 1.5f : .15f*type.Waterplane.y),
                    Mathf.Max(sunk[near],sunk[far]),width,speed);
            }
        }

        // What the ground is made of here, asked every two metres.
        void Survey(Vector3 offset)
        {
            double x=east+offset.x,z=north+offset.z;
            int world=OceanWorld.World;
            if(world==bedWorld && Math.Abs(x-bedEast)+Math.Abs(z-bedNorth)<2) return;
            (bedWorld,bedEast,bedNorth)=(world,x,z);
            FurrowRock=OceanWorld.TryLand(x,z,out float deck,out var normal) ? GroundMatter.Bedrock(world,x,z,deck,normal) : 1;
            bed=GroundMatter.Mix(GroundMatter.Loose(world,x,z),GroundMatter.Rock,FurrowRock);
        }

        // Lay the rut behind her, and the last of it below her when she comes to rest.
        void Trace(ref Rut rut,Vector2 bow,Vector2 stern,float depth,float width,float speed)
        {
            bool ends=speed<RutCloses;
            if(!rut.open)
            {
                if(speed>RutOpens) rut=new Rut { east=east+stern.x,north=north+stern.y,open=true };
                return;
            }
            var at=ends ? bow : stern;
            var run=new Vector2((float)(east+at.x-rut.east),(float)ImpactField.Wrap(north+at.y-rut.north));
            float length=run.magnitude;
            if(!ends && length<Mathf.Max(4,.25f*speed)) return;
            float deep=Mathf.Max(depth,rut.depth);
            if(deep>.05f && length is >.5f and <80)
            {
                float radius=Mathf.Max(1.2f,width+.8f*deep), reach=1.2f+deep;
                float volume=1.2f*width*deep*length*bed.spoil;
                ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Furrow,OceanWorld.World,east+at.x,ImpactField.Wrap(north+at.y),deep,radius,
                    run/length,length,Mathf.Clamp(rut.depth/deep,.1f,1),GroundStroke.Heap(volume,radius,length,reach),reach));
            }
            rut=new Rut { east=east+at.x,north=north+at.y,depth=depth,open=!ends };
        }
    }
}
