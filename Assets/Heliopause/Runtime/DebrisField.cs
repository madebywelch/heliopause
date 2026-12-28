using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Rubble in true circular orbits. Seed and shared time place every rock,
    // so all machines agree on them without sending any. Neighbouring orbits
    // shear apart at their own rates. A knock moves the ship, never the rock.
    public sealed class DebrisField : IDisposable
    {
        const double Tau=2*Math.PI;

        internal sealed class Belt
        {
            internal int World,Groups,Lanes;
            internal double Height,Pitch,Spread;
            internal double3 Apex,Along,Pole;
            // Fragments hundreds of metres long, each alone on its stretch
            // of the middle orbit and turning slowly enough to set down on.
            internal int Giants;
        }

        const double Diagonal=.7071067811865476;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly double3 Level=math.normalize(math.cross(BinarySystem.Pole,new double3(1,0,0)));
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal static readonly Belt[] Belts=
        {
            // Ochre's inclined stream. The central 700 m gap leaves a survey
            // orbit clear.
            Inclined(1,112000,10660,4,700,2800,new(.5,Math.Sqrt(.375),Math.Sqrt(.375)),new(0,-Diagonal,Diagonal)),
            // Against the moon's own motion, where the tide of its planet
            // disturbs an orbit least. In the plane of the capture orbit but
            // 15 km above it, so that arriving, landing and leaving all stay
            // below the rocks and only a pilot who climbs to them meets one.
            // The rocks keep to circles. A ship adrift beside them feels the
            // tide and is ten metres off after a minute.
            Inclined(OceanWorld.PlanetCount,60000,3800,5,560,2300,Level,math.cross(BinarySystem.Pole,Level),210)
        };

        static Belt Inclined(int world,double height,int groups,int lanes,double pitch,double spread,double3 apex,double3 along,int giants=0) =>
            new() { World=world,Height=height,Groups=groups,Lanes=lanes,Pitch=pitch,Spread=spread,Apex=apex,Along=along,
                Pole=math.cross(apex,along),Giants=giants };

        // Everything needed to stand on one rock at any time.
        internal struct Rock
        {
            internal int id;
            internal float radius;
            internal double3 position,velocity;
            internal Quaternion spin;
        }

        // The drive works in the frame of the stream within this distance of
        // its outermost rocks, room enough to match them from a standstill.
        const double Margin=2600;
        // A blow in the belt costs at most a third of the hull. Survival is
        // for later. While the game is being tried out a mistake must not
        // end the flight.
        internal const float HardestBlow=29;
        const float Sight=26000;
        const string Rough="GROUND TOO ROUGH   /   MOVE ASIDE";

        readonly OrbitalRocks rocks=new();
        Orbit tracked;
        double3 start;
        double epoch;
        Rock near;
        int anchor=-1;
        // Where the ship stands on the rock, and where it was at contact. The
        // struts take up the difference in the first second.
        Vector3 seat,contact;
        Quaternion stance,arrival;
        double landed;
        float clipping;
        public int VisibleCount {get;private set;}
        public int Impacts {get;private set;}
        public Vector3 Nearest {get;private set;}
        public Vector3 NearestVelocity {get;private set;}
        public float NearestRadius {get;private set;}
        // Seated on one of the giants. The ship then keeps the rock's own
        // orbit and turn, so its ordinary pose is all a crew has to share.
        public bool Anchored => anchor>=0;
        internal int Anchor => anchor;
        public bool Inside {get;private set;}
        // Speed that counts as rest while the ship is among the rocks.
        public Vector3? Traffic {get;private set;}
        // Clear distance to the surface of the nearest rock, along the line
        // to its centre, and seconds until one strikes on the present course.
        public float Clearance {get;private set;}
        public float Threat {get;private set;}
        // For the marker: the closest part of the stream from outside, and
        // from inside the closest rock large enough to land on.
        public Vector3? Beacon {get;private set;}
        public Vector3? Great {get;private set;}
        // Why the last touch did not become a landing.
        public string Refusal {get; internal set;}

        public void Dispose() => rocks.Dispose();
        internal bool Shaped => rocks.Complete;

        static Belt Here(Expedition game,double reach=9000)
        {
            if(!game.InOrbit || game.Route.Active || game.Path is not { } path) return null;
            foreach(var belt in Belts)
                if(path.World==belt.World && Math.Abs(path.Altitude-belt.Height)<reach &&
                    Math.Abs(math.dot(path.RelativePosition,belt.Pole))<reach+200) return belt;
            return null;
        }

        static bool Among(Belt belt,Orbit path) =>
            Math.Abs(path.Altitude-belt.Height)<.5*belt.Pitch*(belt.Lanes-1)+Margin &&
            Math.Abs(math.dot(path.RelativePosition,belt.Pole))<.5*belt.Spread+Margin;

        static double3 Stream(Belt belt,double3 position)
        {
            double r=math.length(position);
            return math.normalize(math.cross(belt.Pole,position))*Math.Sqrt(BinarySystem.Mu(belt.World)/r);
        }

        static double Radius(Belt belt) => OceanWorld.RadiusOf(belt.World)+belt.Height;

        public void Before(Expedition game)
        {
            tracked=Here(game)!=null && game.Warp==1 && !game.Route.Assisting ? game.Path : null;
            if(tracked==null) return;
            start=tracked.RelativePosition;
            epoch=tracked.Epoch;
        }

        public void After(Expedition game)
        {
            if(anchor>=0) { Ride(game); return; }
            var belt=Here(game);
            if(tracked==null || tracked!=game.Path || belt==null || game.Warp!=1) return;
            double dt=tracked.Epoch-epoch;
            tracked=null;
            if(dt>0 && dt<=1) Visit(game,belt,(float)dt);
        }

        public void Draw(Expedition game)
        {
            VisibleCount=0;
            Nearest=NearestVelocity=default;
            NearestRadius=Clearance=Threat=0;
            Traffic=Beacon=Great=null;
            // The great rocks stand out beyond the usual reach of the lens.
            var belt=Here(game,Sight);
            if(belt is not { Giants: >0 }) belt=Here(game);
            Inside=belt!=null && belt==Here(game);
            if(clipping==0) clipping=game.eyes.farClipPlane;
            float reach=belt?.Giants>0?30000:clipping;
            if(game.eyes.farClipPlane!=reach) game.eyes.farClipPlane=reach;
            if(belt==null) return;
            rocks.Prepare(belt.Giants>0);
            rocks.Begin();
            Threat=float.PositiveInfinity;
            Visit(game,belt,0);
            if(!float.IsFinite(Threat)) Threat=0;
            rocks.Draw();
            var path=game.Path;
            var ship=path.RelativePosition;
            if(NearestRadius>0)
            {
                var toward=Quaternion.Inverse(Frame(path)*near.spin)*-Nearest;
                Clearance=Mathf.Max(0,Nearest.magnitude-NearestRadius*OrbitalRocks.Radius(near.id,toward.normalized,NearestRadius));
            }
            if(belt.Giants>0 && Under(game,belt,29000,out _,out var great,out _,out _)) Great=path.Local(great.position-ship);
            if(Among(belt,path)) Traffic=NearestRadius>0 && Clearance<2500 ? NearestVelocity : path.Local(Stream(belt,ship));
            else
            {
                var level=math.normalizesafe(ship-belt.Pole*math.dot(ship,belt.Pole),belt.Apex);
                Beacon=path.Local(level*Radius(belt)-ship);
            }
        }

        internal static Rock Giant(Belt belt,int slot,double epoch)
        {
            slot=(slot%belt.Giants+belt.Giants)%belt.Giants;
            uint seed=OceanWorld.SiteSeed(belt.World,-7,slot);
            double r=Radius(belt),rate=Math.Sqrt(BinarySystem.Mu(belt.World)/(r*r*r));
            double f=rate*(epoch%(Tau/rate))+Tau/belt.Giants*(slot+.5*((seed>>10&255)/255.0-.5));
            var rock=Place(belt,r,rate,f,((seed>>18&1023)/1023.0-.5)*.5*belt.Spread/r);
            rock.id=unchecked((int)seed);
            rock.radius=105+165*(seed&1023)/1023f*((seed&1023)/1023f);
            rock.spin=Quaternion.Euler(seed%360,(seed>>8)%360,(float)((seed>>16)%360+epoch*.018%360));
            return rock;
        }

        static Rock Place(Belt belt,double r,double rate,double f,double inclination)
        {
            double3 axis=belt.Apex*Math.Cos(inclination)+belt.Pole*Math.Sin(inclination);
            double c=Math.Cos(f),s=Math.Sin(f);
            return new Rock { position=(axis*c+belt.Along*s)*r,velocity=(belt.Along*c-axis*s)*(r*rate) };
        }

        internal static Quaternion Frame(Orbit path) =>
            Quaternion.LookRotation(path.Local(new double3(0,0,1)),path.Local(new double3(0,1,0)));

        void Visit(Expedition game,Belt belt,float dt)
        {
            bool draw=dt==0;
            var path=game.Path;
            double3 ship=path.RelativePosition;
            var rotation=game.Rotation;
            var inverse=Quaternion.Inverse(rotation);
            var frame=inverse*Frame(path);
            Vector3 Transform(double3 v) => frame*new Vector3((float)v.x,(float)v.y,(float)v.z);
            double span=draw ? 7400 : math.length(ship-start)+dt*1500+110;
            double bearing=Math.Atan2(math.dot(ship,belt.Along),math.dot(ship,belt.Apex));
            var motion=draw ? Vector3.zero : Transform(ship-start);
            var pace=inverse*path.LocalVelocity;
            var hit=new Contact { time=1 };
            int struck=-1;
            float nearest=float.PositiveInfinity;

            bool Meet(in Rock rock,double reach)
            {
                double3 relative=rock.position-ship;
                double range=math.lengthsq(relative);
                if(range>reach*reach) return false;
                Vector3 centre=Transform(relative),velocity=Transform(rock.velocity);
                var spin=frame*rock.spin;
                if(!draw) return hit.Sweep(rock.id,centre,motion-velocity*dt,spin,rock.radius);
                rocks.Add(rock.id,centre,spin,rock.radius);
                VisibleCount++;
                var closing=velocity-pace;
                float speed=closing.magnitude;
                if(speed>12)
                {
                    float until=-Vector3.Dot(centre,closing)/(speed*speed);
                    if(until>0 && until<12 && until<Threat &&
                        (centre+closing*until).magnitude<rock.radius+30) Threat=until;
                }
                float clearance=(float)Math.Sqrt(range)-rock.radius;
                if(clearance>=nearest) return false;
                nearest=clearance;
                near=rock;
                Nearest=rotation*centre;
                NearestVelocity=rotation*velocity;
                NearestRadius=rock.radius;
                return false;
            }

            for(int lane=0;lane<belt.Lanes;lane++)
            {
                double r=Radius(belt)+belt.Pitch*(lane-.5*(belt.Lanes-1));
                if(Math.Abs(math.length(ship)-r)>span) continue;
                double rate=Math.Sqrt(BinarySystem.Mu(belt.World)/(r*r*r));
                double phase=rate*(path.Epoch%(Tau/rate));
                double pitch=Tau/belt.Groups;
                int closest=(int)Math.Round((bearing-phase)/pitch);
                int reach=(int)Math.Ceiling(span/(pitch*r))+1;
                // Index only nearby groups. Wrapped integer IDs survive both
                // the longitude seam and full revolutions of each stream.
                for(int i=closest-reach;i<=closest+reach;i++)
                {
                    int slot=(i%belt.Groups+belt.Groups)%belt.Groups;
                    uint group=OceanWorld.SiteSeed(belt.World,lane,slot);
                    double centre=phase+pitch*i+(group%271-135.0)/r;
                    for(int j=-5;j<=5;j++)
                    {
                        int id=unchecked((int)OceanWorld.SiteSeed(belt.World,(int)group,j));
                        uint seed=(uint)id;
                        int n=Math.Abs(j);
                        float radius=(j==0?92 : n==1?27 : n==2?15 : 8)*(.27f+.73f*(seed&1023)/1023);
                        double f=centre+(j==0?0:Math.Sign(j)*(84+n*46+(seed>>10&31)*(n==1?.1:.38))/r);
                        var rock=Place(belt,r,rate,f,((seed>>16)/65535.0-.5)*belt.Spread/r);
                        rock.id=id;
                        rock.radius=radius;
                        rock.spin=Quaternion.Euler(seed%360,(seed>>8)%360,
                            (float)(((seed>>16)%360+path.Epoch*(.24+5/radius))%360));
                        if(Meet(rock,span)) struck=-1;
                    }
                }
            }
            if(belt.Giants>0)
            {
                double r=Radius(belt),rate=Math.Sqrt(BinarySystem.Mu(belt.World)/(r*r*r));
                int closest=(int)Math.Round((bearing-rate*(path.Epoch%(Tau/rate)))*belt.Giants/Tau);
                for(int i=closest-3;i<=closest+3;i++)
                    if(Meet(Giant(belt,i,path.Epoch),draw?29000:span+280)) struck=(i%belt.Giants+belt.Giants)%belt.Giants;
            }
            if(draw) return;
            // The shoes hang below the sweep of the hull and reach first.
            if(belt.Giants>0 && Touch(game,belt)) return;
            if(hit.time>=1) return;
            var normal=rotation*hit.normal;
            float closing=hit.compression/dt;
            game.Local.Contacts.Add(game,"Orbital rock",rotation*hit.point,closing);
            path.Separate(normal*(hit.compression*(1-hit.time)+.04f));
            path.Thrust(normal*(closing*1.16f));
            game.damage.Contact(hit.point,hit.normal,Mathf.Min(closing,HardestBlow),0);
            Impacts++;
            // The belly met a boulder or a ridge before the shoes met ground.
            if(struck>=0 && closing<4 && game.GearDown) Refusal=Rough;
        }

        // Ground of one rock below the four shoes, seen along the struts.
        internal struct Footing
        {
            internal Vector3 normal,middle;  // In the frame of the rock
            internal float drop;             // Least fall of a shoe to the ground
            internal float uneven;           // How far each shoe is off the plane through them
        }

        static bool Stand(in Rock rock,Vector3 at,Quaternion pose,out Footing ground)
        {
            ground=new Footing { drop=float.PositiveInfinity };
            var down=pose*Vector3.down;
            Span<Vector3> shoe=stackalloc Vector3[4];
            for(int i=0;i<4;i++)
            {
                var foot=at+pose*LandingGear.Feet[i];
                // Follow the fall line down with secant steps.
                float t=0,over=0,last=0,step=0;
                for(int k=0;k<12;k++)
                {
                    var p=foot+down*t;
                    float range=p.magnitude;
                    if(!(range>1)) return false;
                    over=range-rock.radius*OrbitalRocks.Radius(rock.id,p/range,rock.radius);
                    if(Mathf.Abs(over)<.02f) break;
                    float fall=k==0 ? -Vector3.Dot(down,p)/range : (last-over)/step;
                    last=over;
                    step=Mathf.Clamp(over/Mathf.Clamp(fall,.35f,1.6f),-12,12);
                    t+=step;
                }
                if(Mathf.Abs(over)>.1f || Mathf.Abs(t)>120) return false;
                shoe[i]=foot+down*t;
                ground.drop=Mathf.Min(ground.drop,t);
                ground.middle+=shoe[i]*.25f;
            }
            ground.normal=Vector3.Cross(shoe[0]-shoe[3],shoe[1]-shoe[2]).normalized;
            if(Vector3.Dot(ground.normal,down)>0) ground.normal=-ground.normal;
            ground.uneven=.5f*Mathf.Abs(Vector3.Dot(shoe[0]-shoe[1],ground.normal));
            return true;
        }

        // The great rock under the ship and the ship's pose in its frame.
        static bool Under(Expedition game,Belt belt,float reach,out int slot,out Rock rock,out Vector3 at,out Quaternion pose)
        {
            var path=game.Path;
            var ship=path.RelativePosition;
            double r=Radius(belt),rate=Math.Sqrt(BinarySystem.Mu(belt.World)/(r*r*r));
            double bearing=Math.Atan2(math.dot(ship,belt.Along),math.dot(ship,belt.Apex));
            slot=(int)Math.Round((bearing-rate*(path.Epoch%(Tau/rate)))*belt.Giants/Tau);
            slot=(slot%belt.Giants+belt.Giants)%belt.Giants;
            rock=default;
            at=default;
            pose=default;
            double best=double.PositiveInfinity;
            int centre=slot;
            for(int i=centre-1;i<=centre+1;i++)
            {
                var other=Giant(belt,i,path.Epoch);
                double range=math.distance(other.position,ship)-other.radius;
                if(range>=best) continue;
                (best,rock,slot)=(range,other,(i%belt.Giants+belt.Giants)%belt.Giants);
            }
            if(best>reach) return false;
            var into=Quaternion.Inverse(Frame(path)*rock.spin);
            at=into*path.Local(ship-rock.position);
            pose=into*game.Rotation;
            return true;
        }

        // Set down only where all four shoes find ground they can stand on
        // and the hull clears it. Anywhere else the ship is pushed off again.
        bool Touch(Expedition game,Belt belt)
        {
            if(!game.GearDown || game.damage.LegsIntact<4 || !Under(game,belt,40,out int slot,out var rock,out var at,out var pose)) return false;
            var path=game.Path;
            var drift=path.LocalVelocity-path.Local(rock.velocity);
            if(drift.sqrMagnitude>16 || !Stand(rock,at,pose,out var ground) || ground.drop>0) return false;
            var outward=Frame(path)*rock.spin*ground.normal;
            var level=Quaternion.FromToRotation(pose*Vector3.up,ground.normal)*pose;
            Vector3 feet=default;
            for(int i=0;i<4;i++) feet+=LandingGear.Feet[i]*.25f;
            var rest=ground.middle-level*feet;
            Refusal=Quaternion.Angle(pose,level)>22 ? "TOO STEEP   /   LINING UP" :
                !Stand(rock,rest,level,out var final) || final.uneven>.3f || !Clear(rock,rest,level) ? Rough :
                drift.magnitude>=2 ? "TOO FAST   /   TOUCH DOWN BELOW 2" : null;
            if(Refusal!=null)
            {
                float inward=-Vector3.Dot(drift,outward);
                path.Separate(outward*(.03f-ground.drop));
                if(inward>0) path.Thrust(outward*(inward+.6f));
                return true;
            }
            (arrival,stance)=(pose,level);
            (contact,seat)=(at,rest);
            landed=path.Epoch;
            anchor=slot;
            Ride(game);
            return true;
        }

        // How fast the rocks beside the ship go round their world, if it goes with them.
        internal double3? Stream(Expedition game)
        {
            var rock=near;
            if(anchor>=0 && Here(game) is { Giants: >0 } belt) rock=Giant(belt,anchor,game.Path.Epoch);
            else if(Traffic is not { } rest || NearestRadius<=0 || (game.Path.LocalVelocity-rest).sqrMagnitude>20*20) return null;
            return math.cross(rock.position,rock.velocity)/math.lengthsq(rock.position);
        }

        internal void Capture(ref FlightRecord flight)
        {
            if(!Anchored) return;
            (flight.Moored,flight.Rock,flight.Seat,flight.Stance)=(true,anchor,seat,stance.normalized);
        }

        // Back on the rock, wherever that has gone.
        internal void Restore(Expedition game,in FlightRecord flight)
        {
            anchor=-1;
            if(!flight.Moored || Here(game) is not { Giants: >0 } belt) return;
            anchor=flight.Rock%belt.Giants;
            contact=seat=flight.Seat;
            arrival=stance=flight.Stance;
            landed=double.NegativeInfinity;
            Ride(game);
        }

        static bool Clear(in Rock rock,Vector3 at,Quaternion pose)
        {
            static bool Over(in Rock rock,Vector3 at,Quaternion pose,ReadOnlySpan<Bounds> hull)
            {
                foreach(var part in hull)
                for(int i=0;i<4;i++)
                {
                    var p=at+pose*new Vector3((i&1)==0?part.min.x:part.max.x,part.min.y,(i&2)==0?part.min.z:part.max.z);
                    if(p.magnitude<rock.radius*OrbitalRocks.Radius(rock.id,p.normalized,rock.radius)) return false;
                }
                return true;
            }
            return Over(rock,at,pose,HullSweep.Hull) && Over(rock,at,pose,HullSweep.Fairings);
        }

        // Turn the hull square to the ground below while the gear is down, as
        // the ship does over a planet. A rock has no up for the pilot to find.
        void LineUp(Expedition game,Belt belt,float dt)
        {
            if(!game.GearDown || Clearance>45 || !Under(game,belt,60,out _,out var rock,out var at,out var pose)) return;
            // A shoe out past the edge finds nothing. Then square up to the
            // rock as a whole.
            var up=Stand(rock,at,pose,out var ground) ? ground.normal : at.normalized;
            var turn=Quaternion.FromToRotation(game.Rotation*Vector3.up,Frame(game.Path)*rock.spin*up);
            float angle=Quaternion.Angle(Quaternion.identity,turn);
            if(angle>.05f) game.StopTurn(Quaternion.Slerp(Quaternion.identity,turn,Mathf.Min(1-Mathf.Exp(-dt*1.5f),14*dt/angle))*game.Rotation);
        }

        // The struts dig in and from here the rock carries the ship.
        void Ride(Expedition game)
        {
            var belt=Here(game);
            bool leave=game.Powered && game.FlightInput.y>0;
            if(belt==null || belt.Giants==0 || leave || game.Warp!=1 || game.Route.Active || game.Route.Assisting)
            {
                if(leave) { game.Path.Separate(game.Rotation*Vector3.up*.06f); game.Path.Thrust(game.Rotation*Vector3.up*1.6f); }
                anchor=-1;
                return;
            }
            var rock=Giant(belt,anchor,game.Path.Epoch);
            float ease=Mathf.SmoothStep(0,1,(float)(game.Path.Epoch-landed));
            var arm=rock.spin*Vector3.Lerp(contact,seat,ease);
            var turn=Vector3.Cross(rock.spin*Vector3.forward*(.018f*Mathf.Deg2Rad),arm);
            game.Path.Moor(rock.position+new double3(arm.x,arm.y,arm.z),rock.velocity+new double3(turn.x,turn.y,turn.z));
            game.StopTurn(Frame(game.Path)*rock.spin*Quaternion.Slerp(arrival,stance,ease));
        }

        // Among the rocks the drive works against them instead of the ground
        // far below, and up is where the roof points. H then parks beside one.
        // A pilot who only climbs or sinks into the stream is carried along
        // with it. One who races across keeps the ordinary controls.
        internal bool Station(Expedition game,Vector3 input,float limit,float dt,ShipMass mass,double? shared,out float turn)
        {
            turn=0;
            if(anchor>=0 || Traffic is not { } rest || limit<=0 || !game.Holding && input.sqrMagnitude==0 || !(dt>0)) return false;
            var path=game.Path;
            var drift=path.LocalVelocity-rest;
            var tilt=Quaternion.FromToRotation(Vector3.up,game.Rotation*Vector3.up);
            var level=Quaternion.Inverse(tilt);
            var slip=level*drift;
            slip.y=0;
            // Room for a ship that stands over the moon, or climbs from there
            // under full lift. Faster means it is only passing through.
            bool lift=input.y!=0 && input.x==0 && input.z==0;
            float pace=lift ? 1200 : 420;
            if(!game.Holding && drift.sqrMagnitude>pace*pace) return false;
            float room=NearestRadius>0 ? Clearance : 2500;
            float height=Mathf.Min(.8f*room,.5f*OceanWorld.ContactHeight);
            // Over open ground lift may outrun every other axis. Rocks are met roof first.
            if(input.y>0) height=Mathf.Min(height,25+.4f*height);
            var thrust=ProximityFlight.Thrust(level*game.Rotation,input,limit,game.Holding,level*drift,Vector3.zero,
                height,0,dt,Vector3.zero,game.EngineSpool,mass.AccelerationScale*game.BoostGain,mass.DragScale,game.Boosting);
            if(lift)
                thrust-=Vector3.ClampMagnitude(slip*2,330*mass.AccelerationScale)*DriveResponse.Pressure(game.EngineSpool);
            thrust=tilt*thrust;
            var from=path.RelativePosition;
            path.Thrust(thrust*(dt*.5f));
            path.Propagate(dt,.5,shared);
            path.Thrust(thrust*(dt*.5f));
            turn=path.CourseChange(from);
            if(drift.sqrMagnitude<20*20 && game.Torque.sqrMagnitude<.0001f && Here(game) is { Giants: >0 } belt) LineUp(game,belt,dt);
            return true;
        }

        struct Contact
        {
            public Vector3 point,normal;
            public float compression,time;

            // Sweep overlapping hull sections through the moving rock. A
            // radial mesh sample refines the first crossing of its bounds.
            public bool Sweep(int id,Vector3 rock,Vector3 travel,Quaternion spin,float radius)
            {
                float squared=travel.sqrMagnitude;
                bool struck=false;
                if(squared<1e-10f) return false;
                var fairings=HullSweep.Fairings;
                for(int i=0;i<6+fairings.Length;i++)
                {
                    var centre=new Vector3(0,1.22f,5.15f-2.3f*i);
                    float hull=i==0?1.78f:2;
                    if(i>=6)
                    {
                        var station=fairings[i-6];
                        centre=station.center;
                        hull=station.extents.magnitude*.68f;
                    }
                    Vector3 from=centre-rock-travel;
                    float t=Mathf.Clamp01(-Vector3.Dot(from,travel)/squared);
                    float extent=radius+hull;
                    float distance=(from+t*travel).sqrMagnitude;
                    if(distance>extent*extent) continue;
                    var inverse=Quaternion.Inverse(spin);
                    float near=Mathf.Max(0,t-extent/Mathf.Sqrt(squared));
                    float far=t;
                    bool found=false;
                    for(int k=0;k<10;k++)
                    {
                        float probe=k==0?t:(near+far)*.5f;
                        var delta=from+travel*probe;
                        float support=hull+radius*OrbitalRocks.Radius(id,inverse*delta.normalized,radius);
                        if(delta.sqrMagnitude>support*support)
                        {
                            if(k==0) break;
                            near=probe;
                        }
                        else { far=probe; found=true; }
                    }
                    if(!found || far>=time) continue;
                    var direction=(from+far*travel).normalized;
                    float closing=-Vector3.Dot(direction,travel);
                    if(closing<=0) continue;
                    normal=direction;
                    point=centre-normal*hull;
                    compression=closing;
                    time=far;
                    struck=true;
                }
                return struck;
            }
        }
    }
}
