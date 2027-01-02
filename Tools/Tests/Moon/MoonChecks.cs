using System;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Checks of the moon that need internal types. flight-tests.sh copies
    // this file beside the runtime and RunChecks calls it.
    public static class MoonChecks
    {
        // Every message about a place on one world must mean the same to a
        // crew member who stands on any other.
        public static void Crew(Action<bool,string> Check)
        {
            int home=OceanWorld.World,wrong=0,read=0;
            const int margin=5000;
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                double size=OceanWorld.RadiusOf(world),east=size*Math.PI*.5-margin,north=size*Math.PI-margin;
                bool Same<T>(Func<T> there)
                {
                    OceanWorld.World=world;
                    var expected=there();
                    bool same=true;
                    for(int here=0;here<OceanWorld.WorldCount;here++)
                    {
                        OceanWorld.World=here;
                        read++;
                        if(!Equals(there(),expected)) { wrong++; same=false; }
                    }
                    return same;
                }
                byte[] Bytes(Action<BinaryWriter> write)
                {
                    using var stream=new MemoryStream();
                    using var writer=new BinaryWriter(stream);
                    write(writer);
                    return stream.ToArray();
                }
                static BinaryReader Reader(byte[] packet) => new(new MemoryStream(packet));

                // An animal of this world. Where none is native, every crew refuses the claim.
                int species=0;
                while(species<FaunaKinds.Count && !LifeNiche.Native(species,world)) species++;
                bool native=species<FaunaKinds.Count;
                var death=new CrewMortality.Record { world=world,seed=OceanWorld.Seed(world),stamp=100,cause=LifeCause.Hunter,wait=3 };
                death.body.normal=Vector3.up;
                death.body.pose=new FaunaContact { Dead=true,Species=native?species:0,Id=77,Herd=5,East=east,North=-north,Scale=1,AgeYears=5,LifespanYears=20,
                    Maturity=1,Direction=Vector2.up,Clearance=float.PositiveInfinity };
                var packet=Bytes(w=>CrewMortality.Write(w,death));
                bool Dead() => CrewMortality.Read(Reader(packet),out var r) && r.body.pose.East==east;
                Check(Dead()==native & Same(Dead) & Same(()=>CrewMortality.LongitudeDelta(world,2*north)),
                    $"a death near the edge of {OceanWorld.Name(world)} is {(native?"read":"refused")} alike from every world");

                var front=new CrewWeather { Start=50,World=world,Preset=WeatherPreset.Clear,East=east,North=north,Direction=Vector2.up };
                if(WeatherDebug.CountFor(world)>1)
                    Check(front.Valid(0,100) & Same(()=>front.Valid(0,100)),$"a weather front near the edge of {OceanWorld.Name(world)} is valid from every world");

                double spacing=CrewPlants.Change.SpacingFor(2);
                var cut=new CrewPlants.Change { kind=2,planet=world,seed=OceanWorld.Seed(world),x=(int)(east/spacing),z=(int)(north/spacing),clipped=.5f,renewal=1,time=100 };
                var ship=new CrewFrame { World=world,Rotation=Quaternion.identity };
                ship.Latitude=(cut.x+.5)*spacing/size;
                ship.Longitude=(cut.z+.5)*spacing/size;
                Check(cut.Valid() & Same(cut.Valid) & cut.Near(ship,ship) & Same(()=>cut.Near(ship,ship)),
                    $"a grazed plant near the edge of {OceanWorld.Name(world)} is valid and near its ship from every world");

                var school=new MarineField.Swimmer[MarineField.Capacity];
                school[0]=new MarineField.Swimmer { heading=Vector2.up,turn=1,homeX=east,homeZ=north,
                    contact=new MarineContact { Id=1,Group=1,East=east,North=north } };
                var swim=Bytes(w=>CrewMarine.Write(w,school,1));
                bool Swims() => CrewMarine.Read(Reader(swim),world,new MarineField.Swimmer[MarineField.Capacity],out int n) && n==1;
                Check(Swims() & Same(Swims),$"a school near the edge of {OceanWorld.Name(world)} reads the same from every world");

                var bike=new CrewTrikes.Pose { Position=new(40,0,40),Rotation=Quaternion.identity,Riding=true,Powered=true,Charge=1,
                    NavTarget=new Vector3(0,0,(float)(2*size)) };
                Check(bike.Valid() & Same(()=>bike.Valid()),$"a trike on {OceanWorld.Name(world)} may be bound for its far side, seen from every world");
            }
            OceanWorld.World=home;
            Check(wrong==0,$"{read} readings of crew messages agree between worlds");
        }

        // Vesper's tide is strong at the moon. The orbit in which a warp leaves
        // the ship must outlast any stay.
        public static void Capture(Action<bool,string> Check)
        {
            double clock=BinarySystem.Time,low=double.PositiveInfinity,high=0;
            try
            {
                for(int n=0;n<6;n++)
                {
                    BinarySystem.Reset(n*261443.0);
                    var level=DebrisField.Belts[1];
                    var radial=level.Apex*Math.Cos(n)+level.Along*Math.Sin(n);
                    var path=new Orbit(Math.Atan2(radial.z,radial.y),Math.Asin(radial.x),OceanWorld.PlanetCount);
                    path.CaptureCourse(math.cross(BinarySystem.Pole,radial));
                    for(int i=0;i<20*7880/60;i++)
                    {
                        path.Propagate(60,3);
                        low=Math.Min(low,path.Altitude);
                        high=Math.Max(high,path.Altitude);
                    }
                }
                Check(low>20e3 && high<90e3,$"twenty turns after six arrivals at the moon stay between {low*.001:F0} and {high*.001:F0} km");
            }
            finally { BinarySystem.Reset(clock); }
        }

        // Darwin CLOCK_THREAD_CPUTIME_ID, as in ReefChecks.
        [System.Runtime.InteropServices.DllImport("libSystem.dylib")]
        static extern ulong clock_gettime_nsec_np(int clock);
        static double ThreadMilliseconds() => clock_gettime_nsec_np(16)*1e-6;

        // The belt around the moon, flown with the calls the helm makes.
        public static void Belt(Expedition e,Action<bool,string> Check)
        {
            const int moon=OceanWorld.PlanetCount;
            var field=e.Debris;
            var belt=DebrisField.Belts[1];
            void Hold(bool on) => typeof(Expedition).GetProperty("Holding").SetValue(e,on);
            void Leave() { typeof(Expedition).GetProperty("InOrbit").SetValue(e,false); field.After(e); }
            Orbit Space(Orbit path)
            {
                typeof(Expedition).GetProperty("Path").SetValue(e,path);
                typeof(Expedition).GetProperty("InOrbit").SetValue(e,true);
                return path;
            }
            Orbit At(double3 p,Vector3? velocity=null)
            {
                var local=new ProximityFlight();
                double r=math.length(p);
                local.ManualEntry(Math.Asin(p.x/r),Math.Atan2(p.z,p.y),r-OceanWorld.Radius,
                    velocity??Vector3.back*(float)Math.Sqrt(BinarySystem.Mu(moon)/r));
                return Space(local.Exit());
            }
            // One tick at the helm, as Expedition flies it.
            void Tick(Vector3 input,float limit=ProximityFlight.Unlimited,float dt=1f/30)
            {
                field.Draw(e);
                field.Before(e);
                if(!field.Station(e,input,limit,dt,e.Mass,null,out _))
                    ProximityFlight.Fly(e.Path,e.Rotation,input,limit,e.Holding,dt);
                field.After(e);
            }
            try
            {
                BinarySystem.Reset();
                OceanWorld.World=moon;
                e.damage.Service();
                e.StopTurn(Quaternion.identity);
                typeof(Expedition).GetProperty("EngineSpool").SetValue(e,1f);

                // One of the great rocks with open space above it.
                DebrisField.Rock rock=default;
                double3 over=default;
                int least=int.MaxValue;
                for(int slot=0;slot<60;slot++)
                {
                    rock=DebrisField.Giant(belt,slot,0);
                    over=math.normalize(rock.position);
                    At(rock.position+over*(rock.radius+14));
                    field.Draw(e);
                    least=Math.Min(least,field.VisibleCount);
                    if(field.NearestRadius==rock.radius) break;
                }
                float size=rock.radius;
                var first=field.Nearest;
                field.Draw(e);
                Check(least>150 && field.NearestRadius==size && size>100 && field.Nearest==first,
                    $"moon belt shows at least {least} rocks and repeats one of {2*size:F0} m");

                // Workers shape the rocks. Budget only the main thread's work,
                // keeping elapsed time visible even when the Studio is busy.
                double bestPeak=double.PositiveInfinity,wallPeak=0;
                int frames=0;
                for(int n=0;n<4;n++)
                {
                    using var visit=new DebrisField();
                    var watch=new System.Diagnostics.Stopwatch();
                    double peak=0,elapsed=0;
                    int draws;
                    for(draws=0;draws<2000 && !visit.Shaped;draws++)
                    {
                        watch.Restart();
                        double start=ThreadMilliseconds();
                        visit.Draw(e);
                        peak=Math.Max(peak,ThreadMilliseconds()-start);
                        elapsed=Math.Max(elapsed,watch.Elapsed.TotalMilliseconds);
                        System.Threading.Thread.Sleep(4);
                    }
                    if(visit.Shaped && peak<bestPeak)
                    {
                        bestPeak=peak;
                        wallPeak=elapsed;
                        frames=draws;
                    }
                }
                Check(bestPeak<8,frames==0 ? "no first visit to the belt shaped every rock within 2000 frames" :
                    $"a first visit to the belt shapes every rock in {frames} frames, peak Draw {bestPeak:F1} ms main thread CPU (limit 8 ms), {wallPeak:F1} ms wall clock");

                // Drift past, then ask the ship to keep station.
                var path=At(rock.position+over*(size+260));
                field.Draw(e);
                path.Thrust(field.NearestVelocity+Vector3.right*24+Vector3.forward*31-path.LocalVelocity);
                Hold(true);
                for(int i=0;i<900;i++) Tick(Vector3.zero);
                field.Draw(e);
                Check(e.PilotSpeed<.2f,$"H beside a rock comes to {e.PilotSpeed:F3} m/s relative to it");
                Hold(false);

                // Aim the belly at the rock, descend with C and move with D
                // wherever the ground is refused.
                Check(e.GearDown,"gear is down over the great rocks");
                float hull=e.damage.Integrity,worst=0;
                int stood=0,refused=0;
                string stuck="";
                const int rocks=12;
                for(int n=0;n<rocks;n++)
                {
                    rock=DebrisField.Giant(belt,n*17,BinarySystem.Time);
                    e.StopTurn(Quaternion.identity);
                    path=At(rock.position+math.normalize(rock.position)*(rock.radius+12));
                    path.Thrust(path.Local(rock.velocity)-path.LocalVelocity);
                    field.Draw(e);
                    int aside=0,steep=0;
                    string last="no contact";
                    for(int i=0;i<30*400 && !field.Anchored;i++)
                    {
                        // Gear no longer turns the hull. Follow the curve while
                        // sliding so the next descent still points at the rock.
                        if(field.Great is Vector3 centre)
                        {
                            var turn=Quaternion.FromToRotation(e.Rotation*Vector3.down,centre);
                            e.StopTurn(Quaternion.RotateTowards(e.Rotation,turn*e.Rotation,14f/30));
                        }
                        // Told to move, a pilot backs off and slides along with the
                        // speed limit wound down.
                        if(aside>0) { aside--; Tick(aside>210?Vector3.up:Vector3.right,Expedition.LimitAt(0)); field.Refusal=null; continue; }
                        int rough=field.RoughTouches;
                        // C no longer flares. Brake below the rock's 2 m/s touchdown limit.
                        if(e.PilotSpeed>1.5f)
                        {
                            Hold(true);
                            Tick(Vector3.zero);
                            Hold(false);
                        }
                        else Tick(Vector3.down);
                        if(field.Refusal!=null) last=field.Refusal;
                        if(field.RoughTouches!=rough || field.Refusal!=null && ++steep%4==0) { refused++; aside=270; }
                        field.Refusal=null;
                    }
                    if(!field.Anchored)
                    {
                        field.Draw(e);
                        stuck+=FormattableString.Invariant($", rock {n*17} of {rock.radius:F0} m missed at {field.Clearance:F1} m and {e.PilotSpeed:F2} m/s, {last}, {steep} steep");
                        continue;
                    }
                    stood++;
                    for(int i=0;i<60;i++) { field.Before(e); e.Path.Advance(1f/30); field.After(e); }
                    rock=DebrisField.Giant(belt,field.Anchor,e.Path.Epoch);
                    var into=Quaternion.Inverse(DebrisField.Frame(e.Path)*rock.spin);
                    var at=into*e.Path.Local(e.Path.RelativePosition-rock.position);
                    foreach(var foot in LandingGear.Feet)
                    {
                        var p=at+into*(e.Rotation*foot);
                        worst=Mathf.Max(worst,Mathf.Abs(p.magnitude-rock.radius*OrbitalRocks.Radius(rock.id,p.normalized,rock.radius)));
                    }
                    if(n<rocks-1) Leave();
                }
                Check(stood>=rocks-1 && worst<.55f && e.damage.Integrity==hull,
                    $"C, H and D set the ship on {stood} of {rocks} great rocks, hull {hull:F2} to {e.damage.Integrity:F2}, {refused} rough spots refused, worst shoe {worst:F2} m off the ground{stuck}");
                if(field.Anchored)
                {
                    field.Draw(e);
                    float rest=field.Nearest.magnitude;
                    for(int i=0;i<600;i++) { field.Before(e); e.Path.Advance(.1); field.After(e); }
                    field.Draw(e);
                    Check(field.Anchored && Mathf.Abs(field.Nearest.magnitude-rest)<.05f,
                        $"an anchored ship rides the tumbling rock for a minute, {field.Nearest.magnitude-rest:F3} m drift");
                }
                Leave();

                // Arrive, H, C to the ground and Space back up never cross the
                // belt, whatever the hour and the place.
                e.StopTurn(Quaternion.identity);
                int touched=field.Impacts;
                float top=0;
                for(int n=0;n<60;n++)
                {
                    BinarySystem.Reset(n*7919.0);
                    path=Space(new Orbit(n*.7+.1,(n%5-2)*.3,moon));
                    Hold(true);
                    for(int i=0;i<30*30 && e.PilotSpeed>1;i++) Tick(Vector3.zero);
                    Hold(false);
                    for(int i=0;i<30*400 && path.Altitude>Squall.AtmosphereTop;i++) { Tick(Vector3.down); top=Mathf.Max(top,(float)path.Altitude); }
                    for(int i=0;i<30*400 && path.Altitude<44000;i++) { Tick(Vector3.up); top=Mathf.Max(top,(float)path.Altitude); }
                }
                Check(field.Impacts==touched && top<50000,$"60 landings and take-offs around the moon stay below its belt, highest {top*.001f:F1} km, no rock touched");

                // Climb on into the rocks. The drive takes up their speed first.
                int struck=0;
                float slowest=100,fastest=0;
                string race="";
                for(int n=0;n<30;n++)
                {
                    e.damage.Service();
                    BinarySystem.Reset(n*977.0);
                    path=At((belt.Apex*Math.Cos(n*.7+.1)+belt.Along*Math.Sin(n*.7+.1))*(OceanWorld.Radius+52e3),Vector3.up*100);
                    int before=field.Impacts;
                    for(int i=0;i<30*150 && path.Altitude<66000;i++)
                    {
                        Tick(Vector3.up);
                        if(path.Altitude is >58200 and <61800) fastest=Mathf.Max(fastest,e.PilotSpeed);
                    }
                    if(field.Impacts>before) struck++;
                    if(fastest>=160 && race.Length==0) race=FormattableString.Invariant($", first on climb {n} with the roof at {e.Rotation*Vector3.up:F2}");
                    slowest=Mathf.Min(slowest,e.damage.Integrity);
                }
                Check(slowest>30 && fastest<160,$"30 climbs from a standstill through the belt: {struck} touch a rock, at most {fastest:F0} m/s against them, hull never below {slowest:F0}%{race}");

                // The worst case, a rock met at orbital speed, is announced and survived.
                e.damage.Service();
                BinarySystem.Reset();
                rock=DebrisField.Giant(belt,3,0);
                path=At(rock.position,Vector3.zero);
                path.Separate(path.Local(math.normalize(rock.velocity))*(rock.radius+1500));
                field.Draw(e);
                float notice=field.Threat;
                touched=field.Impacts;
                for(int i=0;i<30*20 && field.Impacts==touched;i++) { field.Before(e); path.Advance(1f/30); field.After(e); }
                Check(notice is >1 and <12 && field.Impacts>touched && e.damage.Integrity>60,
                    $"a rock closing at orbital speed is announced {notice:F1} s ahead and leaves {e.damage.Integrity:F0}% of the hull");
                e.damage.Service();
                Leave();
            }
            finally
            {
                e.damage.Service();
                Hold(false);
                Leave();
            }
        }
    }
}
