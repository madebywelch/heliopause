using UnityEngine;

namespace Heliopause
{
    // Metres in the local tangent frame. Weather transforms the surroundings by
    // the inverse pose, so the cabin remains a stable walking reference.
    public sealed partial class ProximityFlight
    {
        public static float OrbitHeight => OceanWorld.Shape(OceanWorld.World).Parking;
        internal static float OrbitHeightOf(int world) => OceanWorld.Shape(world).Parking;
        internal static float ContactBand => OceanWorld.ContactHeight;
        Orbit coast;
        public bool Active { get; private set; }
        // Keep sub-frame travel at orbital distances. Only convert to floats
        // when crossing into Unity's camera-relative transform or physics APIs.
        double east,altitudeMetres,north;
        public double Latitude => east/OceanWorld.Radius;
        public double Longitude => north/OceanWorld.Radius;
        public Vector3 Position => new((float)east,(float)altitudeMetres,(float)north);
        public Vector3 Velocity { get; private set; }
        public float CourseChange { get; private set; }
        public float Clearance { get; private set; }
        public float ContactSpeed { get; private set; }
        public float Impact { get; private set; }
        public float WaterImpact { get; private set; }
        internal bool HardLanding {get; private set;}
        public int ImpactCount { get; private set; }
        public HullContacts Contacts { get; }=new();
        public Vector3 AngularVelocity { get; private set; }
        public bool Tumbling { get; private set; }
        public bool Rotating => AngularVelocity.sqrMagnitude>1e-12f;
        public bool HullRest { get; private set; }
        Vector3 struck;
        float quietTime,crushDelay;
        public bool Offshore { get; private set; }
        readonly HullSweep hull=new();
        internal Bounds LegBounds(int i) => hull.LegBounds(i);
        readonly SeaState sea=new();
        Vector2 heel,heelRate,incline;
        public Quaternion SeaRotation => heel.sqrMagnitude==0 ? Quaternion.identity : Quaternion.Euler(heel.x,0,heel.y);
        public float WaveHeight { get; private set; }
        public Vector3 DriftVelocity { get; private set; }
        Vector3 slope,waterVelocity;
        float minimumDepth,waterOffset,heronDraft;
        float FloatLevel => WaveHeight-waterOffset;
        float elevation;
        int dugSeen, floorRevision, savedDigs;

        // The wreck already settled on these cuts. Their colliders can arrive
        // after the first flight tick, even in several batches.
        internal void ResumeGround() => (dugSeen,savedDigs)=(0,GroundLedger.Count);

        bool DugNearby()
        {
            if(savedDigs>0)
            {
                if((GroundLedger.Current?.shown??0)<savedDigs) return false;
                dugSeen=savedDigs;
                savedDigs=0;
            }
            return GroundLedger.Stirred(ref dugSeen,east,north,20);
        }

        public Vector3 GroundNormal => Offshore?Vector3.up:groundNormal;
        public Vector3 HoldJets { get; private set; }
        bool lifting,liftToHold,settling;
        internal bool Diving { get; private set; }
        // Hold height against a fixed datum so ballast doesn't chase each wave.
        float? heldHeight;
        internal void ToggleDepthHold() => heldHeight=heldHeight.HasValue ? null : Position.y;

        public bool Lifting => lifting;
        internal bool Settling => settling;
        // The legs carry weight on their way in or out, and so they take their time.
        internal bool Jacked { get; private set; }
        internal float JackPace => Jacked ? .15f : .45f;
        float liftStroke;
        internal float LiftPressure => Mathf.SmoothStep(0,1,liftStroke);
        Vector3 groundNormal=Vector3.up;

        public void Lift(bool toHold=false)
        {
            if(settling || Active) return;
            Seated=Bedded=Prone=false;
            liftStroke=0;
            heldHeight=null;
            Diving=false;
            liftToHold=toHold;
            lifting=Active=true;
        }

        bool awaitingDeck;
        // Terrain recovery runs before homes load. A raised floor can be above
        // the shoe probes, so verify the saved stance against the restored panels.
        internal bool ResumeDeck(in Mooring port,System.Collections.Generic.IReadOnlyList<HomeSite> sites)
        {
            if(port.Buried || port.World!=OceanWorld.World || port.Deck<altitudeMetres ||
                System.Math.Abs(east-port.East)>.001 || System.Math.Abs(north-port.North)>.001) return false;
            const float edge=HomeShape.Cell*.5f+.001f;
            foreach(var site in sites)
            {
                if(site.Anchor.World!=port.World) continue;
                int count=0;
                foreach(var foot in LandingGear.Feet)
                {
                    var offset=port.Pose*foot;
                    var p=site.Local(port.East+offset.x,port.North+offset.z);
                    bool paved=false;
                    foreach(var (id,pad) in site.Pads)
                    {
                        if(!pad.Full || pad.Grading) continue;
                        var fitting=site.Fittings[id];
                        var relative=pad.In(fitting,p);
                        var half=PadWork.Span(pad.Shape);
                        if(Mathf.Abs(relative.x)>half.x+.002f || Mathf.Abs(relative.y)>half.y+.002f) continue;
                        float travel=port.Deck+offset.y-site.Anchor.Level-pad.Face(fitting,p);
                        if(travel<LandingGear.LoadedStop || travel>LandingGear.UnloadedTravel) continue;
                        paved=true;
                        break;
                    }
                    if(paved) { count++; continue; }
                    foreach(var part in site.Parts.Values)
                    {
                        if(part.Framed || !HomeShape.Level(part.Kind)) continue;
                        var at=HomeShape.Centre(part.Key);
                        if(Mathf.Abs(p.x-at.x)>edge || Mathf.Abs(p.y-at.z)>edge) continue;
                        float travel=port.Deck+offset.y-site.Anchor.Level-at.y;
                        if(travel<LandingGear.LoadedStop || travel>LandingGear.UnloadedTravel) continue;
                        count++;
                        break;
                    }
                }
                if(count!=4) continue;
                awaitingDeck=true;
                altitudeMetres=port.Deck;
                groundNormal=port.Pose*Vector3.up;
                return true;
            }
            return false;
        }

        public void Park(LandingSite site)
        {
            Unearth();
            OceanWorld.World=site.World;
            ManualEntry(site.Latitude,site.Longitude,site.Deck,Vector3.zero);
            Active=false;
            Clearance=CourseChange=liftStroke=0;
            elevation=site.Deck;
            groundNormal=site.Normal;
        }

        public void ManualEntry(Orbit path)
        {
            OceanWorld.World=path.World;
            ManualEntry(path.Latitude,path.Angle,path.Altitude,path.LocalVelocity);
            coast=path;
        }

        public void ManualEntry(float altitude,double angle,float speed) =>
            ManualEntry(0,angle,altitude,new Vector3(0,-6,speed));

        public void ManualEntry(double latitude,double longitude,double altitude,Vector3 velocity)
        {
            coast=null;
            Unearth();
            ClearContact();
            ImpactCount=0;
            WaterImpact=Impact=ContactSpeed=0;
            HoldJets=Vector3.zero;
            awaitingDeck=false;
            savedDigs=0;
            altitudeMetres=altitude;
            east=latitude*OceanWorld.Radius;
            north=longitude*OceanWorld.Radius;
            Velocity=velocity;
            Clearance=(float)altitude;
            Offshore=false;
            WaveHeight=waterOffset=0;
            DriftVelocity=WaterJets=Vector3.zero;
            stranded=0;
            anchorEast=double.NaN;
            heel=heelRate=incline=Vector2.zero;
            Active=true;
            heldHeight=null;
            Diving=lifting=settling=false;
        }

        // Transfer ownership of the propagated orbit. Reconstructing it at
        // the previous frame time would lose the last step at the boundary.
        public Orbit Exit()
        {
            var path=coast ?? new Orbit(this);
            coast=null;
            ClearContact();
            HoldJets=Vector3.zero;
            Active=lifting=settling=Offshore=false;
            WaterImpact=0;
            Velocity=DriftVelocity=Vector3.zero;
            return path;
        }

        void Surface(Expedition game)
        {
            if(Position.y-OceanWorld.Shoulder(east,north)>ContactBand) { elevation=OceanWorld.Ground(east,north); return; }
            Offshore=!OceanWorld.TryLand(east,north,out elevation,out groundNormal);
            if(!Offshore) return;
            elevation=OceanWorld.Waterline(east,north);
            // A crater can open below sea level while dry shoulders still
            // support the hull. Test the whole footprint before handing the
            // wreck to buoyancy, using the same triangles as GroundContact.
            if(altitudeMetres>Mathf.Max(16,Fleet.Active.Reach) && !Tumbling) return;
            var pose=game.Rotation;
            float bed=float.NegativeInfinity;
            void Probe(Vector3 station)
            {
                var offset=pose*station;
                if(OceanWorld.TryFloor(east+offset.x,north+offset.z,out float y))
                    bed=Mathf.Max(bed,y);
            }
            foreach(var station in LandingSupport.Stations) Probe(station);
            if(game.GearDown)
                for(int i=0;i<4;i++)
                    if(game.damage.LegIntact(i)) Probe(LandingGear.Feet[i]);
            if(bed<elevation-OpenOcean.Draft) return;
            Offshore=false;
            elevation=bed-LandingGear.Feet[0].y;
            groundNormal=Vector3.up;
        }

        // Integrate displacement over the waterplane. A crest under the bow
        // creates pitch and one under the beam creates roll, at the same phase
        // and bearing as the mesh. Short ripples cancel across the hull.
        void Waterplane(Expedition game,Vector3 travel=default)
        {
            // Heron's origin is at her feet. Only the forward cab (2.12 to 4.80 m) floats.
            waterOffset=0;
            if(Fleet.Active==ShipType.Heron)
            {
                var centre=game.Rotation*new Vector3(0,3.46f,9.35f);
                travel+=centre;
                waterOffset=OpenOcean.Draft+centre.y-1.34f+heronDraft;
            }
            sea.Sample(east+travel.x,north+travel.z,game.weather.Airflow,game.weather.Airflow.SeaTime);
            var bearing=Quaternion.Euler(0,game.Attitude.x,0);
            float length=Fleet.Active.Waterplane.y;
            float beam=Fleet.Active.Waterplane.x;
            var f=bearing*new Vector3(0,0,length*.5f);
            var r=bearing*new Vector3(beam*.5f,0,0);
            minimumDepth=float.PositiveInfinity;
            float Sample(Vector3 point)
            {
                float level=sea.Surface(point,out float depth);
                minimumDepth=Mathf.Min(minimumDepth,depth);
                return level;
            }
            float fl=Sample(f-r), fr=Sample(f+r);
            float al=Sample(-f-r), ar=Sample(-f+r);
            float bow=Sample(f), stern=Sample(-f);
            float port=Sample(-r), starboard=Sample(r);
            WaveHeight=(fl+fr+al+ar+2*(bow+stern+port+starboard)+4*Sample(Vector3.zero))/16;
            float pitch=(al+ar-fl-fr+2*(stern-bow))/(4*length);
            float roll=(fr+ar-fl-al+2*(starboard-port))/(4*beam);
            incline=new Vector2(Mathf.Atan(pitch),Mathf.Atan(roll))*Mathf.Rad2Deg;
            slope=bearing*new Vector3(roll,0,-pitch);
        }

        float WaterMotion(Expedition game,float dt)
        {
            float previous=FloatLevel;
            Waterplane(game);
            float limit=3*SeaState.WaveRate;
            float rise=Mathf.Clamp((FloatLevel-previous)/dt,-limit,limit);
            var current=OceanCurrent.Sample(OceanWorld.World,Latitude,Longitude,game.weather.Airflow.SeaTime);
            // Leeway from the exposed cabin plus wave drift. A rising face
            // carries water downhill, a falling face carries it uphill. Both
            // move the hull in the direction of the travelling wave.
            float surface=1-Submerged(FloatLevel-Position.y);
            incline*=surface;
            var windage=game.weather.Airflow.SurfaceWind*(.029f*Squall.DensityAt(0));
            waterVelocity=current-Vector3.ClampMagnitude(slope*(.7f+1.5f*rise),.8f)*surface;
            DriftVelocity=waterVelocity+windage*surface;
            if(OceanWorld.World==PackIce.Rime && surface>0 &&
                PackIce.Braced(game.ObservedHull,east,north,game.Rotation,DriftVelocity)) DriftVelocity*=1-surface;
            return rise;
        }

        // Keep the angular momentum at liftoff and let the stabilizers
        // level the craft gradually. Roll responds faster than pitch.
        void RightingMoment(Vector2 target,float step)
        {
            heelRate.x+=((target.x-heel.x)*9-3.9f*heelRate.x)*step;
            heelRate.y+=((target.y-heel.y)*13-4.2f*heelRate.y)*step;
            heel+=heelRate*step;
        }

        // The waterplane acts like a spring near trim. Once the hull is
        // submerged it cannot displace additional water by going deeper.
        // A sealed hull displaces about 4.5 times its floating volume.
        // The same displaced volume supports the hull at either gravity.
        static float Buoyancy(float immersion,float gravity) =>
            Mathf.Clamp(immersion*9.6f*SeaState.GravityScale,-gravity,3.5f*gravity);
        static float Submerged(float immersion) => Mathf.SmoothStep(0,1,immersion/4);

        // HullSweep handles rock faces. Gentle beaches are support surfaces
        // instead, so check keel clearance against the same streamed triangles
        // used by the water shader.
        float Shoal(Expedition game,ref Vector3 move,ref Vector3 velocity)
        {
            float support=float.NegativeInfinity;
            var offset=move;
            var speed=velocity;
            var attitude=game.Rotation;
            bool afloat=settling || !Active;
            var up=Quaternion.Inverse(attitude)*Vector3.up;
            float reach=4.5f+7*Mathf.Abs(up.x)+18*Mathf.Abs(up.z);
            if(minimumDepth>reach+move.magnitude+Mathf.Max(0,sea.Mean-Position.y)) return support;
            float Bed(float x,float z)
            {
                double e=east+x,n=north+z;
                return OceanWorld.TryFloor(e,n,out float y) ? y : OceanWorld.ChartHeight(e,n);
            }
            void Keel(Vector3 point)
            {
                var p=attitude*point;
                float bed=Bed(p.x+offset.x,p.z+offset.z);
                float floor=bed-p.y;
                support=Mathf.Max(support,floor);
                // Only a floating hull keeps off the beach. One in the air passes
                // over it, at any height that leaves its keel clear of the bed.
                if(!afloat && floor<=altitudeMetres+offset.y) return;
                if(floor>altitudeMetres+offset.y)
                {
                    offset.y=(float)(floor-altitudeMetres);
                    speed.y=Mathf.Max(0,speed.y);
                }
                // Allow movement back into deeper water and along the beach.
                if(floor<sea.Mean-waterOffset || bed<=Bed(p.x,p.z)) return;
                var normal=new Vector3(Bed(p.x-.35f,p.z)-Bed(p.x+.35f,p.z),0,
                    Bed(p.x,p.z-.35f)-Bed(p.x,p.z+.35f)).normalized;
                Contacts.Add(game,"Sea bed",p,-Vector3.Dot(speed,normal));
                offset-=normal*Mathf.Min(0,Vector3.Dot(offset,normal));
                speed-=normal*Mathf.Min(0,Vector3.Dot(speed,normal));
            }
            if(up.y<.985f)
            {
                // A nose-first dive or inverted impact can put the bow,
                // canopy or engines below every upright keel sample.
                foreach(var station in LandingSupport.Stations) Keel(station);
            }
            else if(Kestrel.Active)
            {
                // Sample port, starboard and centre on each keel strip.
                foreach(var strip in KestrelHull.Underside)
                {
                    Keel(new(strip.min.x,strip.min.y,strip.center.z));
                    Keel(new(strip.center.x,strip.min.y,strip.center.z));
                    Keel(new(strip.max.x,strip.min.y,strip.center.z));
                }
            }
            else
            {
                Keel(new(0,-.63f,0));
                Keel(new(0,.06f,6.45f));
                for(int side=-1;side<=1;side+=2)
                {
                    Keel(new(side*2,-.63f,3.8f));
                    Keel(new(side*2,-.63f,-5.4f));
                    Keel(new(side*3.6f,-.24f,-6.7f));
                }
            }
            if(game.GearDown)
                for(int i=0;i<4;i++)
                    if(game.damage.LegIntact(i)) Keel(LandingGear.Feet[i]);
            move=offset;
            velocity=speed;
            return support;
        }

        // The hull slides ahead through water that stops it sideways. The first
        // figure of each pair is linear in slip, the second quadratic.
        const float WaterDrag=2.7f,BeamForm=.095f,KeelDrag=.22f,KeelForm=.085f;
        const float HeaveDamping=3.45f,HeaveDrag=.18f;
        // Push of the main drive, the retros and the side jets on a floating
        // hull in m/s². Drag holds them to 12 knots ahead, 7 astern and 5 abeam.
        const float WaterAhead=4.2f,WaterAstern=2,WaterAbeam=7;
        public bool Waterborne => Offshore && (!Active || settling);
        // Share of those jets that is firing, in the ship's own axes.
        public Vector3 WaterJets { get; private set; }
        // Where a held ship came to rest. Not a number until it has.
        double anchorEast=double.NaN,anchorNorth;
        float stranded,strandedCourse;
        Vector3 strandedKeys;
        // Driven ashore, the hull stops and the jets give up until the pilot
        // asks for something else.
        public bool Aground => Waterborne && stranded>1;

        // Returns the jets' acceleration in the ship's level axes.
        Vector3 Harbour(Expedition game,Vector3 input,Quaternion heading,float dt)
        {
            input.y=0;
            var want=game.Powered && !Aground ? input : Vector3.zero;
            if(!game.Powered || !game.Holding || input!=Vector3.zero) anchorEast=double.NaN;
            else
            {
                // Meet the drag of wind and current exactly, stop what is left
                // and return to the spot where the ship first came to rest.
                var inverse=Quaternion.Inverse(heading);
                var slip=inverse*(Velocity-DriftVelocity);
                if(double.IsNaN(anchorEast) && Velocity.x*Velocity.x+Velocity.z*Velocity.z<.25f)
                    (anchorEast,anchorNorth)=(east,north);
                var away=double.IsNaN(anchorEast) ? Vector3.zero : new Vector3((float)(east-anchorEast),0,(float)(north-anchorNorth));
                var over=inverse*(Velocity+Vector3.ClampMagnitude(.5f*away,1.5f));
                float abeam=slip.x*(WaterDrag+BeamForm*Mathf.Abs(slip.x))-1.2f*over.x;
                float ahead=slip.z*(KeelDrag+KeelForm*Mathf.Abs(slip.z))-1.2f*over.z;
                want=new(Mathf.Clamp(abeam/WaterAbeam,-1,1),0,Mathf.Clamp(ahead/(ahead>0?WaterAhead:WaterAstern),-1,1));
            }
            WaterJets=Vector3.MoveTowards(WaterJets,want,dt*4);
            float gain=DriveResponse.Pressure(game.EngineSpool)*game.BoostGain*(game.Powered?game.Mass.AccelerationScale:0);
            return new Vector3(WaterJets.x*WaterAbeam,0,WaterJets.z*(WaterJets.z>0?WaterAhead:WaterAstern))*gain;
        }

        // Solve du/dt = -a*u - b*|u|*u together with its displacement.
        // An explicit step at entry speed can reverse the velocity and
        // launch the hull back out of the water on a slow frame.
        static float DragDistance(ref float u,float a,float b,float dt)
        {
            double decay=System.Math.Exp(-a*dt);
            double factor=1+b*Mathf.Abs(u)*(1-decay)/a;
            u*=(float)(decay/factor);
            return Mathf.Sign(u)*(float)(System.Math.Log(factor)/b);
        }

        Vector3 WaterTravel(ref Vector3 v,float height,float dt,float previous,float rise,Quaternion heading,Vector3 push=default,bool sink=false)
        {
            var slip=Quaternion.Inverse(heading)*(new Vector3(v.x,0,v.z)-DriftVelocity)+push*(.5f*dt);
            var move=DriftVelocity*dt+heading*new Vector3(DragDistance(ref slip.x,WaterDrag,BeamForm,dt),0,
                DragDistance(ref slip.z,KeelDrag,KeelForm,dt));
            v=DriftVelocity+heading*(slip+push*(.5f*dt))+Vector3.up*v.y;
            float start=height;
            float gravity=Orbit.GravityAt(0);
            for(float left=dt;left>0;left-=1f/120)
            {
                float t=Mathf.Min(left,1f/120);
                float immersion=Mathf.Lerp(previous,FloatLevel,(dt-left+t)/dt)-height;
                // Ballast trims out buoyancy until the hull reaches the waves again.
                if(Diving)
                {
                    float targetSpeed=heldHeight is float target
                        ? Mathf.Clamp(2*(target-height),-1.5f,1.5f)
                        : sink ? -1.5f : 1.5f;
                    v.y=Mathf.MoveTowards(v.y,targetSpeed,3*t);
                    height+=v.y*t;
                    continue;
                }
                // Wave motion and surface damping fade as the hull sinks.
                // Drag opposes velocity relative to that moving water.
                float deep=Submerged(immersion);
                float water=.68f*rise*(1-deep);
                float kick=.5f*t*Buoyancy(immersion,gravity);
                float u=v.y-water+kick;
                // A bow resting on a shelf can leave the whole keel clear
                // as the ship rights. Let gravity bring it back to the sea.
                float wet=Immersed(-immersion);
                float damping=Mathf.Lerp(HeaveDamping,1.3f,deep)*SeaState.WaveRate;
                height+=water*t+(wet>.001f?DragDistance(ref u,damping*wet,HeaveDrag*wet,t):u*t);
                v.y=water+u+kick;
            }
            move.y=height-start;
            return move;
        }

        void Float(Expedition game,Vector3 input,float dt,Quaternion prior)
        {
            float previous=FloatLevel;
            var previousIncline=incline;
            float rise=WaterMotion(game,dt);
            var v=Velocity;
            var heading=Quaternion.Euler(0,game.Attitude.x,0);
            bool sink=!Active && input.y<0 && game.Hull==ShipType.Swift && game.Crew is { Active:false, Connecting:false };
            Diving=sink || heldHeight.HasValue || Diving && FloatLevel-Position.y>.25f;
            var move=WaterTravel(ref v,Position.y,dt,previous,rise,heading,Harbour(game,input,heading,dt),sink);
            for(float left=dt;left>0;left-=1f/120)
            {
                float t=Mathf.Min(left,1f/120);
                float phase=(dt-left+t)/dt;
                RightingMoment(Vector2.Lerp(previousIncline,incline,phase),t);
            }
            float bed=Shoal(game,ref move,ref v);
            Physics.SyncTransforms();
            crushDelay=Mathf.Max(0,crushDelay-dt);
            float collision=hull.Resolve(game,prior,ref v,ref move,dt);
            Impact=Mathf.Max(Impact,collision);
            east+=move.x;
            north+=move.z;
            altitudeMetres+=move.y;
            if(OceanWorld.World==PackIce.Rime && !GroundLog.Guest && Position.y is >= -2 and <= 1)
                PackIce.Break(game.ObservedHull,east,north,game.Rotation);
            float waterRest=Mathf.Max(FloatLevel,bed);
            Clearance=Mathf.Max(0,Position.y-waterRest);
            if(Tumbling)
            {
                AngularVelocity*=Mathf.Exp(-3*dt);
                if(AngularVelocity.sqrMagnitude<.001f) ClearContact();
            }
            // The ship floats once it rides level, even with way still on it.
            var horizontal=new Vector3(v.x,0,v.z);
            float restSpeed=bed>=FloatLevel ? 0 : rise;
            bool supported=bed<=FloatLevel || (game.Rotation*Vector3.up).y>.985f;
            if(supported && Mathf.Abs(Position.y-waterRest)<.36f && Mathf.Abs(v.y-restSpeed)<.95f &&
               (horizontal-DriftVelocity).sqrMagnitude<144)
                settling=Active=false;
            input.y=0;
            if(input==Vector3.zero || input!=strandedKeys || Mathf.Abs(Mathf.DeltaAngle(strandedCourse,game.Attitude.x))>20)
            {
                stranded=0;
                strandedKeys=input;
                strandedCourse=game.Attitude.x;
            }
            // Wind and surf may still push a stranded hull along the shore. Only
            // way in the direction of the keys counts.
            else if(!Aground) stranded=bed>=sea.Mean-waterOffset && Vector3.Dot(horizontal,heading*input.normalized)<.35f ? stranded+dt : 0;
            else if(bed<sea.Mean-waterOffset-.3f) stranded=0;
            Velocity=v;
        }

        // Static waterline to the lowest part of the keel, in metres.
        float Immersed(float gap) => Mathf.SmoothStep(1,0,gap/(heronDraft>0 ? heronDraft :
            (Kestrel.Active?Fleet.Active.Form.Keel:.63f)-OpenOcean.Draft));

        Vector3 Departure(Vector3 v,Vector3 acceleration,float lift,float weight,
            float gap,float rise,float spool,float step,Quaternion heading)
        {
            // Jet pressure builds before the vehicle clears its supports.
            // A cold drive takes longer to reach the same valve opening.
            liftStroke=Mathf.Min(1,liftStroke+step*Mathf.Lerp(.45f,1,spool)/.84f);
            float pressure=LiftPressure;
            acceleration.y-=lift*(1-pressure);
            if(Offshore)
            {
                float wet=Immersed(gap);
                // The hull must also accelerate displaced water. Release the
                // added mass, damping and righting moment as the keel emerges.
                float slip=v.y-.68f*rise;
                acceleration.y=Mathf.Lerp(acceleration.y,Buoyancy(-gap,weight)
                    -HeaveDamping*SeaState.WaveRate*slip-HeaveDrag*slip*Mathf.Abs(slip)+lift*pressure/(1+.65f*wet),wet);
                // The airborne solver already accounts for wind drag.
                var slide=Quaternion.Inverse(heading)*(waterVelocity-v);
                acceleration+=heading*new Vector3(wet*WaterDrag*slide.x,0,wet*KeelDrag*slide.z);
            }
            else
            {
                // The struts carry one ship weight at their loaded length.
                // A foot can push up but cannot pull the hull back down.
                float loaded=Mathf.Clamp01(1-gap/LandingGear.UnloadedTravel);
                acceleration.y+=loaded*Mathf.Max(0,weight-1.65f*v.y);
                acceleration.x*=1-loaded;
                acceleration.z*=1-loaded;
            }
            return acceleration;
        }

        // The drive's ram pressure schedule and the gust response at hover
        // are calibrated to these two reference loads.
        const float BowDrag=.000048f, BeamDrag=.00072f;

        static Vector3 TrimDrag(Vector3 relative,float density,Quaternion pose,float dragScale)
        {
            if(density<=0) return Vector3.zero;
            float speed=relative.magnitude;
            if(speed<=0) return Vector3.zero;
            // Only broadside flow sees the full beam and low-speed gust load.
            // A detached shock increases bow drag during fast entry.
            float nose=Mathf.Clamp01(-Vector3.Dot(relative,pose*Vector3.forward)/speed);
            float shock=Mathf.SmoothStep(0,1,Mathf.InverseLerp(850,1450,speed));
            float beam=Mathf.Max(Mathf.Min(.09f,speed*.009f),speed*BeamDrag);
            // Keep gusts perceptible even straight into the bow at hover.
            // Bound that contribution to 0.27 m/s² so it cannot arrest a fall.
            float bow=Mathf.Max(speed*BowDrag,Mathf.Min(.018f,.27f/speed));
            float rate=Mathf.Lerp(beam,bow,nose*nose*(1-.5f*shock));
            // Limit fractional velocity loss on the 0.2 s forecast step.
            return relative*Mathf.Min(2.5f,rate*density*dragScale);
        }

        internal static Vector3 Drag(Vector3 relative,float density,Quaternion pose,float dragScale,Vector3 wind=default)
        {
            if(density<=0) return Vector3.zero;
            // Keep the hover response even in strong gusts. Blend out as
            // the hull gets underway. All pressure uses air-relative speed.
            float travel=(relative-wind).magnitude;
            if(travel<=10) return TrimDrag(relative,density,pose,dragScale);
            float speed=relative.magnitude;
            if(speed<=0) return Vector3.zero;
            var ship=Fleet.Active;
            var size=ship.Size;
            if(size.y<=0) size=ShipType.Kestrel.Size; // Legacy Surveyor.
            var flow=Quaternion.Inverse(pose)*relative/speed;
            // NASA Glenn drag equation, a = rho v² Cd A / (2 m).
            // Effective Cd against bounding rectangles, interpolated by
            // squared direction cosines. A blunt stern sees the full load.
            float front=size.x*size.y;
            float bow=flow.z<0 ? .45f : .8f;
            float area=bow*front*flow.z*flow.z+
                .8f*size.z*(size.y*flow.x*flow.x+size.x*flow.y*flow.y);
            // Undo the reference area and mass in ShipMass.DragScale,
            // retaining payload and the extra area of open doors.
            float inverseMass=dragScale/(ShipType.Kestrel.ParkedKg*ship.Drag);
            float rate=.5f*1.225f*density*speed*area*inverseMass;
            var drag=relative*Mathf.Min(2.5f,rate);
            return travel>=40 ? drag : Vector3.Lerp(TrimDrag(relative,density,pose,dragScale),drag,
                Mathf.SmoothStep(0,1,(travel-10)/30));
        }

        // Show the jets balancing gravity and wind in the pilot's chosen attitude.
        void HoldThrust(Quaternion rotation,Vector3 correction,float gravity)
        {
            const float jetAcceleration=5; // m/s² at full demand
            var lift=Vector3.up*gravity;
            var residual=Quaternion.Inverse(rotation)*(lift+correction)-lift;
            HoldJets=Vector3.ClampMagnitude(residual/jetAcceleration,1);
        }

        // Precision controls follow clearance. The main drive can override
        // this curve at any height, including all the way to impact.
        const float PlanetCruise=3900, NearSpeed=19, Slope=.24f, Transition=900;
        // Nearly three times circular speed on a moon. The ground of a small
        // body falls away under a ship that cruises at a planet's pace.
        static bool OnMoon => OceanWorld.Parent(OceanWorld.World)>=0;
        static float Cruise => OnMoon ? Mathf.Min(PlanetCruise,2.9f*Mathf.Sqrt(Orbit.GravityAt(0)*(float)OceanWorld.Radius)) : PlanetCruise;
        // Following a tighter curve takes more of the drive. Leave a laden
        // ship as much to steer with around a small world.
        public static float TraverseSpeed => OnMoon ? 2.5f*Cruise :
            Mathf.Min(20000,Mathf.Sqrt(.55f*MaxAcceleration*(float)OceanWorld.Radius));
        internal static float DeepAltitude => OceanWorld.Shape(OceanWorld.World).Deep;
        // A limiter at this value leaves only the flight envelope in charge.
        public const float Unlimited=1e6f;
        static float SpeedLimit(float height)
        {
            float Cruise=ProximityFlight.Cruise;
            // Keep the orbital handling envelope close to the planets. Farther
            // out, reserve part of the available acceleration for course changes.
            const float deepCruise=220000;
            if(height>DeepAltitude)
                return Mathf.Min(deepCruise,Mathf.Sqrt(Cruise*Cruise+1.5f*MaxAcceleration*(height-DeepAltitude)));
            float low=NearSpeed+Slope*height;
            return low<=Transition ? Mathf.Min(Cruise,low) :
                Mathf.Min(Cruise,Mathf.Sqrt(Transition*(2*low-Transition)));
        }

        const float Response=3.1f, Maneuver=17, Gain=.79f, MaxAcceleration=430;

        // The curvature load depends on actual tangential speed, including
        // while braking, and vanishes in a vertical climb or dive.
        public static float TurnLoad(Vector3 velocity,float height) =>
            Mathf.Clamp01((velocity.x*velocity.x+velocity.z*velocity.z)/
                (((float)OceanWorld.Radius+height)*MaxAcceleration));

        static Vector3 Traverse(Vector3 target,float limit,float height)
        {
            // A limit beyond cruise opens the horizontal drive above the cloud
            // deck. Vertical control has its own drive.
            float level=Mathf.InverseLerp(.5f,.05234f,Mathf.Abs(target.normalized.y)); // 30° to 3°
            float thin=Mathf.InverseLerp(.06f,1,height/Squall.AtmosphereTop);
            float drive=Mathf.SmoothStep(0,1,Mathf.InverseLerp(Cruise,1.5f*Cruise,limit))*Mathf.SmoothStep(0,1,thin);
            float boost=drive*Mathf.SmoothStep(0,1,level);
            var flat=new Vector3(target.x,0,target.z);
            return Vector3.Lerp(target,flat.normalized*TraverseSpeed,boost);
        }

        // Integrate v/a(v) over the same three ranges as the H controller.
        // The cockpit shows the still-air estimate. Drag normally shortens it.
        public static float BrakeDistance(float speed,float accelerationScale=1)
        {
            const float trim=Maneuver/(Response-Gain), limit=(MaxAcceleration-Maneuver)/Gain;
            if(!(speed>0)) return 0;
            if(speed<=trim) return speed/(Response*accelerationScale);
            float v=Mathf.Min(speed,limit);
            float distance=trim/Response+(v-trim)/Gain-
                Maneuver/(Gain*Gain)*Mathf.Log((Maneuver+Gain*v)/(Maneuver+Gain*trim));
            return (distance+(speed-v)*(speed+v)/(2*MaxAcceleration))/accelerationScale;
        }

        public static float LevelBrakeDistance(float speed,float height,float accelerationScale=1)
        {
            float straight=BrakeDistance(speed,accelerationScale);
            if(speed<=0 || height<=ContactBand || SpeedLimit(height)>TraverseSpeed) return straight;
            // During level braking the tangential share of thrust is
            // sqrt(a² - (v²/r - g)²). Integrating v dv over it gives an
            // arcsine correction to the straight-line estimate.
            float radius=(float)OceanWorld.Radius+height;
            float acceleration=MaxAcceleration*accelerationScale;
            float gravity=Orbit.GravityAt(height)/acceleration;
            float load=Mathf.Min(.8f,speed*speed/(radius*acceleration));
            return straight+.5f*radius*(Mathf.Asin(load-gravity)+Mathf.Asin(gravity)-load);
        }

        const float EaseGain=.14f;
        static float Ease(float speed) => 8.5f+EaseGain*speed;

        // One second to react and a fifth for the line to refresh. Only a
        // pilot who still holds W gathers speed in that time.
        internal static float LevelApproachDistance(float speed,float height,float scale,bool push)
        {
            const float seconds=1.2f;
            float entry=push ? (Ease(speed)*Mathf.Exp(EaseGain*scale*seconds)-Ease(0))/EaseGain : speed;
            float travel=(speed+entry)*.5f*seconds;
            return travel+LevelBrakeDistance(entry,height,scale);
        }

        // Integrate full forward Ease in dense air. Include a margin for
        // panel refresh and crew updates before the mounts reach 60 kPa.
        internal static float GearCautionSpeed(float limit,float scale) =>
            (Ease(limit)*Mathf.Exp(-3.4f*EaseGain*scale)-Ease(0))/EaseGain;

        // At docking speeds the controller can arrest drift on all axes.
        // In a fast pass the pilot turns the hull first. The same transverse
        // impulse changes the flight path less as momentum increases.
        static Vector3 Steer(Vector3 target,Vector3 velocity,float acceleration,float response,bool reverse)
        {
            var request=(target-velocity)*response;
            if(target.sqrMagnitude<.0001f) return request;
            // S stops the ship on its line. Bending the course round to point
            // backwards threw it down or aside when the nose was a little off.
            if(reverse && Vector3.Dot(target,velocity)<0) return Vector3.ClampMagnitude(request,acceleration);
            float speed=velocity.magnitude;
            var heading=target.normalized;
            // A deliberate dive still needs steering to shed orbital drift.
            float turn=Mathf.SmoothStep(0,1,Mathf.InverseLerp(30,210,speed))*
                Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.98f,-.45f,heading.y));
            if(turn<=0) return request;
            var course=velocity/speed;
            float alignment=Vector3.Dot(course,heading);
            float drive=alignment>=0 ? Mathf.Clamp((target.magnitude-speed)*response,-acceleration,acceleration) : acceleration;
            var side=(heading-course*alignment)*(speed*response);
            var steering=course*(drive*alignment)+Vector3.ClampMagnitude(side,84);
            return Vector3.Lerp(Vector3.ClampMagnitude(request,acceleration),steering,turn);
        }

        static Vector3 Command(Quaternion rotation,Vector3 target,Vector3 velocity,Vector3 input,float acceleration,float dt,bool inAir)
        {
            float response=Mathf.Min(Response,1/dt);
            Vector3 request;
            if(input.y==0) request=Steer(target,velocity,acceleration,response,input.z<0);
            else
            {
                // Keep the lift valves independent of main and lateral demand.
                // Sharing a speed target disables the other axes at full lift.
                var level=new Vector3(velocity.x,0,velocity.z);
                var horizontal=new Vector3(target.x,0,target.z);
                float fast=Mathf.SmoothStep(0,1,Mathf.InverseLerp(20,180,level.magnitude));
                float rate=Mathf.Max(0,velocity.y*input.y);
                float lift=5.1f+.26f*rate+fast*(16+.18f*rate);

                // Keep orbital entry braking in vacuum. In air the lift jets leave the ground track alone.
                float dive=input.y<0 ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(35,180,rate)) : 0;
                float trim=Mathf.Lerp(Maneuver*(1-fast),acceleration*.6f,dive);
                request=horizontal.sqrMagnitude>0
                    ? Vector3.ClampMagnitude(Steer(horizontal,level,acceleration,response,input.z<0),acceleration)
                    : inAir ? Vector3.zero : -Vector3.ClampMagnitude(level*response,trim);
                float vertical=(target.y-velocity.y)*response;
                // Opposing thrust can arrest a climb or a fall.
                if(velocity.y*input.y<0) request.y=Mathf.Clamp(vertical,-acceleration,acceleration);
                else request.y=input.y>0 ? Mathf.Min(vertical,lift) : Mathf.Max(vertical,-Mathf.Lerp(lift,acceleration,dive));
                if(input.y<0) request.y*=-input.y;
            }
            if(input.x!=0)
            {
                // The lift keys are gravity-relative, so with one of them held a
                // banked ship slides level.
                Vector3 Axis(Vector3 local)
                {
                    var world=rotation*local;
                    if(input.y!=0) world.y=0;
                    return world.normalized;
                }
                // Bound the main drive before the side valve. A distant goal
                // left thousands ahead against a few to the side, and sharing
                // that out afterwards threw A with W to the right. Without W or S
                // the drive may only slow the ship.
                var nose=Axis(Vector3.forward);
                float ahead=Vector3.Dot(nose,request);
                float drive=input.z!=0 ? Mathf.Clamp(ahead,-acceleration,acceleration) :
                    Vector3.Dot(nose,velocity)>0 ? Mathf.Min(ahead,0) : Mathf.Max(ahead,0);
                request+=nose*(drive-ahead);
                // The hull must also stop sinking through its own floor. A share of
                // the drive hid that, and a raised nose with W and D went down.
                if(input.y==0)
                {
                    var top=rotation*Vector3.up;
                    float need=Mathf.Clamp(-Vector3.Dot(top,velocity)*response,-84,84), missing=need-Vector3.Dot(top,request);
                    if(need*missing>0) request+=top*missing;
                }
                var axis=Axis(Vector3.right);
                float lateral=Vector3.Dot(axis,request);
                float limit=Mathf.Min(84,4.4f+.18f*velocity.magnitude);
                if(Vector3.Dot(axis,velocity)*input.x<0) limit=Mathf.Max(limit,Mathf.Min(84,2*Ease(velocity.magnitude)));
                request+=axis*(Mathf.Clamp(lateral,-limit,limit)-lateral);
            }
            return request;
        }

        // The velocity that the held keys ask for.
        static Vector3 Goal(Quaternion rotation,Vector3 input,float limit,float height,bool boost,out float speed)
        {
            speed=SpeedLimit(height);
            // Lift has its own pace, slow enough by a pad to place the ship and
            // open above it. A limit set for level flight must not hold a climb
            // down. Descent has no flare.
            float climb=input.y<0 ? Mathf.Max(speed,Cruise) :
                boost ? Expedition.BoostSpeed*speed : Mathf.Min(speed,4+.6f*height);
            // Clearance bounds translation. Ahead, only the pilot's limit does,
            // so nearby ground never commands a retroburn.
            if(input.z>0) speed=Mathf.Max(speed,Cruise);
            var target=rotation*Vector3.ClampMagnitude(new Vector3(input.x,0,input.z),1)*Mathf.Min(limit,speed);
            if(input.z>0 && input.x==0 && limit>Cruise && speed<TraverseSpeed)
                target=Vector3.ClampMagnitude(Traverse(target,limit,height),limit);
            if(input.y!=0) target.y=input.y*climb;
            return target;
        }

        // How much of the drive the held keys can still use, from all of it far
        // below their goal to none once the hull is there.
        internal static float Effort(Quaternion rotation,Vector3 input,float limit,float height,bool boost,Vector3 velocity,bool steady=false)
        {
            var goal=steady ? rotation*input*limit : Goal(rotation,input,limit,height,boost,out _);
            float Along(Vector3 axis)
            {
                float wanted=Vector3.Dot(goal,axis);
                return Mathf.InverseLerp(0,.15f*Mathf.Abs(wanted)+5,wanted-Vector3.Dot(velocity,axis));
            }
            if(steady) return Along(rotation*input);
            return Mathf.Max(input.x!=0 ? Along(rotation*Vector3.right*input.x) : 0,
                input.y!=0 ? Along(Vector3.up*input.y) : 0,input.z!=0 ? Along(rotation*Vector3.forward*input.z) : 0);
        }

        internal static Vector3 Thrust(Quaternion rotation,Vector3 input,float limit,bool holding,
            Vector3 velocity,Vector3 gravity,float height,float air,float dt,Vector3 correction,float spool=1,
            float accelerationScale=1,float dragScale=1,bool boost=false,float lift=float.PositiveInfinity,bool softSink=false,bool steady=false,bool gearStowed=false,float? altitude=null)
        {
            if(limit<=0) return Vector3.zero;
            // At neutral in vacuum the pilot gets an unforced trajectory.
            // Only an explicit brake command cancels momentum there.
            float assist=holding || input.sqrMagnitude>0 ? 1 : Mathf.SmoothStep(0,1,air/.1f);
            assist*=DriveResponse.Pressure(spool);
            if(assist<=0) return Vector3.zero;

            // Reserve only the added weight. Steering, braking and the speed
            // gain of a loaded drive still use their original budgets.
            float reserve=float.IsFinite(lift) ? ShipMass.LiftReserve(altitude??height) : 0;
            gravity.y+=reserve;
            var target=Goal(rotation,input,limit,height,boost,out float speed);
            // Held velocity rotates with the hull. Manual lift instead follows
            // local gravity and a manual slide preserves orbital drift.
            if(steady)
            {
                target=rotation*input*limit;
                // Balance still-air drag within the same thrust budget.
                correction-=TrimDrag(-velocity,air,rotation,dragScale);
            }
            // Brake drift and follow the trigger within the normal thrust budget.
            if(softSink)
            {
                // Ease off above the 40 m gear warning. With legs down,
                // keep descending at touchdown speed instead of stopping.
                float sink=Mathf.Clamp((height-44)*.25f,gearStowed ? 0 : 1.8f,12);
                target=Vector3.up*(sink*input.y);
                input=Vector3.zero;
                holding=true;
            }
            // Close to the top of the envelope, overspeed carries through.
            float open=Mathf.InverseLerp(.9f,1,limit/speed);
            float acceleration=Mathf.Min(MaxAcceleration,Maneuver+Gain*velocity.magnitude);
            float horizontal=new Vector2(velocity.x,velocity.z).magnitude;
            float lateral=new Vector2(target.x,target.z).magnitude;
            bool followSurface=height>ContactBand && speed<=TraverseSpeed &&
                (horizontal>Cruise || lateral>Cruise || input.y!=0 || target.y==0 && horizontal>Mathf.Abs(velocity.y));
            if(followSurface)
            {
                // Respond to a dive immediately, but spend at most a fifth of
                // current clearance per nominal braking time until slowed.
                if(target.y<0 && input.y>=0)
                {
                    float approach=-.2f*height*MaxAcceleration/TraverseSpeed;
                    target.y=Mathf.Lerp(target.y,Mathf.Max(target.y,approach),
                        Mathf.InverseLerp(0,Cruise,horizontal-lateral));
                }
            }
            // Idle lift supports the hull without commanding a velocity.
            var request=steady ? Steer(target,velocity,acceleration,Mathf.Min(Response,1/dt),input.z<0)*accelerationScale :
                !holding && input==Vector3.zero ? Vector3.zero :
                Command(rotation,target,velocity,input,acceleration,dt,air>0)*accelerationScale;
            acceleration*=accelerationScale;
            var track=input.y==0 ? velocity : new Vector3(velocity.x,0,velocity.z);
            float ease=Ease(track.magnitude)*accelerationScale;
            // A limit below the present speed is a coast request in vacuum. Keep
            // the transverse steering and the separate curvature correction.
            if(!steady && input.z>0 && track.sqrMagnitude>.001f)
            {
                var course=track.normalized;
                var heading=(input.y==0 ? target : new Vector3(target.x,0,target.z)).normalized;
                if(!holding && air>.04f)
                {
                    // A distant limit asks for all the thrust ahead. Keep a share
                    // for the climb or slide left over from the last key.
                    var plane=input.y==0 ? request : new Vector3(request.x,0,request.z);
                    float ahead=Vector3.Dot(plane,heading);
                    var across=plane-heading*ahead;
                    var arrest=-Vector3.ClampMagnitude(Vector3.ProjectOnPlane(track,heading)*Response,ease);
                    var change=heading*Mathf.Min(0,.8f*acceleration-ahead);
                    // Drive along the old course can also point away from the nose. Left
                    // in, it sank a fast ship that was pulled up hard.
                    if(arrest.sqrMagnitude>across.sqrMagnitude || input.x==0 && Vector3.Dot(arrest,across)<0) change+=arrest-across;
                    request+=change*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,.45f,air));
                }
                float along=Vector3.Dot(request,course);
                float alignment=Vector3.Dot(course,heading);
                if(heading.y>-.45f)
                    request+=course*(DriveResponse.AlongTrack(along,alignment,air,holding,input.z)-along);
                // Carry overspeed through a straight powered pass. Preserve
                // braking authority when the pilot turns, reverses or holds.
                if(!holding && open>0 && alignment>.95f)
                    request-=course*(Mathf.Min(0,Vector3.Dot(request,course))*
                        open*Mathf.InverseLerp(.95f,1,alignment));
                // A limit wound down in flight sheds speed as gently as W gains it.
                along=Vector3.Dot(request,course);
                if(!holding && alignment>.95f && along<-ease) request-=course*(along+ease);
            }
            // Low over a moon or beside a rock there is ground to keep clear of,
            // air or not. Every planet still has a tenth of its air up there.
            float low=Mathf.Max(air/.1f,Mathf.InverseLerp(9000,8000,height));
            if(!steady && !holding && input.x!=0 && input.z==0 && low<1)
            {
                // In vacuum a slide adds speed along its own axis and leaves
                // the rest of an orbit alone.
                var axis=rotation*Vector3.right*input.x;
                var slide=axis*(Mathf.Clamp((Mathf.Min(limit,speed)-Vector3.Dot(velocity,axis))*Response,0,
                    Mathf.Min(84,4.4f+.18f*velocity.magnitude))*accelerationScale);
                if(input.y!=0) slide.y=request.y;
                request=Vector3.Lerp(slide,request,Mathf.SmoothStep(0,1,low));
            }
            Vector3 force;
            if(followSurface)
            {
                var demand=request+correction-gravity;
                // Reserve the inward thrust needed to follow the sphere first.
                // Steering and braking share the rest of the acceleration budget.
                float radial=Mathf.Clamp(demand.y-MaxAcceleration*TurnLoad(velocity,height),
                    -.8f*acceleration,.8f*acceleration);
                demand.y=0;
                demand=Vector3.ClampMagnitude(demand,Mathf.Sqrt(acceleration*acceleration-radial*radial));
                demand.y=radial;
                force=demand;
            }
            // Counter the load at rest. Relative drag still damps a moving
            // hull and wind correction shares the available braking thrust.
            else force=Vector3.ClampMagnitude(request+correction,acceleration)-gravity;

            if(input.z>0 && air>0 && !holding)
            {
                var axis=rotation*Vector3.forward;
                // With a lift key held the drive pushes level. Taking its excess off
                // along a raised nose pulled a ship that asked to climb down.
                if(input.y!=0) axis=new Vector3(axis.x,0,axis.z).normalized;
                // Reduce available forward drive under ram pressure. This can
                // close the thrust valve, but it cannot command retrothrust.
                float forward=Mathf.Max(0,Vector3.Dot(velocity,axis));
                float available=Mathf.Max(0,MaxAcceleration-(BeamDrag-BowDrag)*air*forward*forward);
                force-=axis*Mathf.Max(0,Vector3.Dot(force+gravity,axis)-available*accelerationScale);
                // Ease into forward flight without reducing braking, steering
                // or entry thrust. Allow drag compensation up to the existing
                // engine limit so terminal speed still depends on air density.
                float dense=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,.45f,air));
                float level=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.8f,.2f,Mathf.Abs(axis.y)));
                float along=Vector3.Dot(force+gravity+TrimDrag(-velocity,air,rotation,dragScale),axis);
                float most=Ease(velocity.magnitude)*accelerationScale;
                if(along>most && Vector3.Dot(velocity,axis)>=0)
                    force-=axis*((along-most)*dense*level);
            }
            // The lift engines hold only so much. A drive gathers thrust with its
            // speed, so an overloaded ship sinks but never drops like a stone.
            float climb=Mathf.Max(0,input.z*(rotation*Vector3.forward).y);
            // On the way up the engines of a ship that they barely hold have little left to gather.
            float gather=velocity.y>0 ? Mathf.Lerp(.1f,1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(2,8,lift))) : 1;
            force.y=Mathf.Min(force.y,lift+(Gain*velocity.magnitude*accelerationScale+climb*acceleration)*gather);
            // The drive has a ram pressure reserve above the steering
            // budget. Spend it only along a commanded course, never while
            // coasting or braking. Keep the calibrated net climb and cruise.
            if(air>0 && !holding && input.sqrMagnitude>0 && velocity.sqrMagnitude>100)
            {
                var course=target.normalized;
                float alignment=Mathf.Clamp01(Vector3.Dot(velocity.normalized,course));
                var extra=TrimDrag(-velocity,air,rotation,dragScale)-Drag(-velocity,air,rotation,dragScale);
                // Lift alone leaves the ground track to the wind. Drifting
                // with it must not cost the climb its reserve.
                if(input.x==0 && input.z==0) force+=course*Mathf.Max(0,Vector3.Dot(extra,course));
                else force+=extra*(alignment*alignment);
            }
            force.y+=reserve;
            return force*assist;
        }

        // One drive law on both sides of the atmosphere boundary. Inertial
        // propagation carries the full velocity vector between tangent frames.
        // With her pilot outside and nobody at the helm. A climb or a dive ends at less than
        // 14 m/s² and the course over ground at 6, a small part of what the cord takes, so
        // that a line holds through all of it. In space she only keeps her height.
        const float Rein=14, Glide=6;
        static Vector3 Mind(Vector3 velocity,Vector3 wind,Vector3 gravity,Vector3 drag,float air)
        {
            var over=new Vector3(velocity.x-wind.x,0,velocity.z-wind.z);
            var change=air>0 ? Vector3.ClampMagnitude(over*-.5f,Glide) : Vector3.zero;
            change.y=Mathf.Clamp(-.8f*velocity.y,-Rein,Rein);
            return change-gravity-drag;
        }

        public static float Fly(Orbit path,Quaternion rotation,Vector3 input,float limit,bool holding,
            float dt,Vector3 wind=default,double? epoch=null,float spool=1,float accelerationScale=1,float dragScale=1,
            bool boost=false,float lift=float.PositiveInfinity,bool minding=false,float datum=0,bool steady=false,bool softSink=false)
        {
            if(!(dt>0) || !float.IsFinite(dt)) return 0;
            // Centre the two impulses around the gravitational step. A single
            // kick would shift the landing point by half a frame of travel.
            void Kick(bool closing)
            {
                float height=Mathf.Max(0,(float)path.Altitude);
                float air=Squall.DensityAt(height);
                var v=path.LocalVelocity;
                var gravity=path.LocalGravity;
                // At the second sample the integrator has applied a full
                // step of gravity but only half of the support impulse.
                // Do not mistake the pending half for actual descent.
                if(closing && limit>0 && (holding || input.sqrMagnitude>0))
                    v-=(gravity+Vector3.up*(MaxAcceleration*TurnLoad(v,height)))*(dt*.5f*DriveResponse.Pressure(spool));
                var correction=holding ? -Drag(wind,air,rotation,dragScale,wind) : Vector3.zero;
                var thrust=minding ? Mind(v,wind,gravity,Drag(wind-v,air,rotation,dragScale,wind),air)*DriveResponse.Pressure(spool) :
                    Thrust(rotation,input,limit,holding,v,gravity,Mathf.Max(0,height-datum),air,dt,correction,spool,accelerationScale,dragScale,boost,lift,softSink,steady,altitude:height);
                path.Impulse(thrust*(dt*.5f),Drag(wind-v,air,rotation,dragScale,wind)*(dt*.5f));
            }
            int origin=path.World;
            var previous=path.RelativePosition;
            Kick(false);
            path.Propagate(dt,.5,epoch);
            float turn=path.World==origin ? path.CourseChange(previous) : 0;
            if(path.World!=origin) rotation=path.FrameChange*rotation;
            else if(turn!=0) rotation=Quaternion.AngleAxis(turn,Vector3.up)*rotation;
            Kick(true);
            return turn;
        }

        public void Tick(Expedition game,Vector3 input,float dt,Quaternion prior,ShipMass? load=null)
        {
            HardLanding=false;
            CourseChange=0;
            Impact=Mathf.MoveTowards(Impact,0,dt*2);
            if(dt<=0) return;
            // Extract stops sampling the crater at release. Ease the remaining
            // camera lift back to the hull even when flying from the chair.
            if(!Embedded && SurfaceRise>0)
            {
                SurfaceRise*=Mathf.Exp(-3*dt);
                if(SurfaceRise<.001f) SurfaceRise=0;
            }
            // Home.Tick publishes the first shell after this flight step.
            if(awaitingDeck)
            {
                awaitingDeck=false;
                if(!Active) return;
            }
            WaterImpact=Mathf.MoveTowards(WaterImpact,0,dt*.25f);
            HoldJets=Vector3.zero;
            hull.Timber.Clear(game,prior,dt);
            if(folds>0) Fold(game,dt);
            Jacked=game.Jacking && (Embedded ? Bearing(game)>1 : hull.Borne(game));
            if(Embedded)
            {
                if(Jacked && loose<0) Active=true;
                if(Active) Extract(game,input,dt,load??game.Mass);
                else
                {
                    give=Mathf.MoveTowards(give,0,dt*.08f);
                    Undermine(game,dt);
                }
                return;
            }
            var plane=Fleet.Active.Waterplane;
            heronDraft=Fleet.Active==ShipType.Heron ? (load??=game.Mass).Kilograms/(1000*plane.x*plane.y) : 0;
            if(Waterborne)
            {
                Float(game,input,dt,prior);
                return;
            }
            // Only H from rest asks for a takeoff into a hover. Braking during
            // a manual takeoff must stop the climb even below the gear.
            liftToHold&=lifting && game.Holding;
            if(liftToHold) input.y=1;
            float rise=0;
            var trim=Vector2.zero;
            if(lifting && Offshore)
            {
                // Preserve the wave's force and moment while the keel is still
                // displacing water. Reversing before release stays buoyant.
                if((!game.Powered || input.y<=0) && Position.y<=FloatLevel)
                {
                    Active=lifting=false;
                    Float(game,input,dt,prior);
                    return;
                }
                rise=WaterMotion(game,dt);
                trim=incline*Immersed(Position.y-FloatLevel);
            }
            if(heel.sqrMagnitude+heelRate.sqrMagnitude+trim.sqrMagnitude>0)
            {
                for(float left=dt;left>0;left-=1f/120)
                    RightingMoment(trim,Mathf.Min(left,1f/120));
                if(heel.sqrMagnitude+heelRate.sqrMagnitude<.000001f) heel=heelRate=Vector2.zero;
            }
            if(!lifting || !Offshore) DriftVelocity=Vector3.zero;
            var mass=load??game.Mass;
            hull.Carry(mass);
            bool woke=false;
            if(Bedded) Bedded=Undisturbed(game,mass,out woke);
            if(!Active)
            {
                if(!game.InOrbit)
                {
                    // Freight rolling aboard or across the deck, a lost leg or a hole dug beside
                    // it disturbs a ship that has already come to rest.
                    bool plates=Sprung && floorRevision!=RobotYard.FloorRevision;
                    floorRevision=RobotYard.FloorRevision;
                    bool dug=DugNearby(), shifted=plates || hull.SupportChanged(game) || dug || game.Jacking;
                    if(woke) (dug,bedFirm)=(false,true);
                    if(shifted || Reloaded(mass)) Seated=false;
                    if(shifted || Sprung && !Seated)
                    {
                        Physics.SyncTransforms();
                        Surface(game);
                        hull.FitLandingPlane(game,prior,elevation,ref groundNormal);
                        // New steel can start above a strut's travel stop. Seat the hull
                        // before applying spring pressure or the buried shoe launches it.
                        if(plates) altitudeMetres=System.Math.Max(altitudeMetres,hull.Floor(game,elevation,groundNormal));
                        // One that leans on boulders lies as still as one on its side.
                        if(woke) Prone=hull.Prone;
                        if(!Sprung && !HullRest && !Bedded && hull.Wedged(prior,out var held))
                        {
                            HullRest=true;
                            game.StopTurn(held*Quaternion.Inverse(SeaRotation));
                        }
                    }
                    // Somebody has dug the ground away. Fall as from any height.
                    float drop=dug ? Position.y-hull.Floor(game,elevation,groundNormal) : 0;
                    if(drop>.12f)
                    {
                        Active=true;
                        Clearance=drop;
                        Velocity=Vector3.zero;
                        return;
                    }
                    if(HullRest && Jacked)
                    {
                        ClearContact();
                        Active=Tumbling=toppling=true;
                        Velocity=Vector3.zero;
                        return;
                    }
                    if(Bedded && dug && Mathf.Abs(Position.y-hull.Floor(game,elevation,groundNormal))>.03f)
                    {
                        Bedded=false;
                        bedTime=bedCalm=0;
                    }
                    if(!Bedded && Ride(game,default,0,dt,prior,mass,default,default)) { crashing=Prone=false; return; }
                    // A wreck settles on what is left. Ease it both ways, as a
                    // step here would jolt everyone aboard. Only rock or soil
                    // against the bare hull may push it up at once.
                    Velocity=Vector3.zero;
                    float rest=hull.Floor(game,elevation,groundNormal);
                    double gap=rest-altitudeMetres;
                    Bed(game,mass,prior,(float)gap,dt);
                    // Once she lies firm nothing moves her but the next change below her.
                    // Rocks that are still to appear around a ship just loaded are none.
                    if(Bedded && bedFirm) { Clearance=0; return; }
                    bedFirm=Bedded && System.Math.Abs(gap)<.0002;
                    altitudeMetres+=System.Math.Abs(gap)<.0002 ? gap :
                        System.Math.Min(gap*(1-Mathf.Exp(-5*dt)),.5*dt);
                    altitudeMetres=System.Math.Max(altitudeMetres,Mathf.Min(rest,hull.Keel(game,elevation)));
                    Clearance=Mathf.Max(0,(float)(altitudeMetres-rest));
                }
                return;
            }
            float height=Position.y;
            float limit=game.SpeedCap;
            bool powered=limit>0;
            float accelerationScale=mass.AccelerationScale*game.BoostGain, dragScale=mass.DragScale;
            var wind=game.weather.Airflow.Wind;
            float air=Squall.DensityAt(height);
            var correction=Vector3.zero;
            if((game.Holding || game.SoftSink) && powered)
            {
                correction=-Drag(wind,air,game.Rotation,dragScale,wind);
                HoldThrust(game.Rotation,correction,Orbit.GravityAt(height));
            }
            // Anticipate nearby cliffs for collision. Flight controls follow the
            // broader terrain, so one peak cannot pump the throttle.
            float datum=OceanWorld.Broad(east,north), near=OceanWorld.Shoulder(east,north);
            if(height-near>ContactBand+(Velocity.magnitude+MaxAcceleration*dt)*dt)
            {
                coast??=new Orbit(this);
                CourseChange=Fly(coast,game.Rotation,input,limit,game.Holding,dt,wind,BinarySystem.Time,
                    game.EngineSpool,accelerationScale,dragScale,game.Boosting,mass.Lift,game.Minding,datum,game.Steady,game.SoftSink);
                east=coast.Latitude*OceanWorld.Radius;
                north=coast.Angle*OceanWorld.Radius;
                altitudeMetres=coast.Altitude;
                Clearance=(float)altitudeMetres-OceanWorld.Ground(east,north);
                Velocity=coast.LocalVelocity;
                AirborneSpin(game,Clearance,powered,air,Velocity,dt,dragScale);
                return;
            }

            coast=null;
            hull.Stir();
            Physics.SyncTransforms();
            Surface(game);
            // Loaded struts set the pose, so only the ground under them matters.
            if(!Offshore) hull.FitLandingPlane(game,prior,elevation,ref groundNormal,!Sprung);
            // A low trough alone must not terminate liftoff before the next crest.
            if(!powered || input.y<=0 || Clearance>=2.5f && (!Offshore || height-elevation>=2.5f))
                lifting=false;
            // Whoever touches the ground and asks for nothing else is let down on it. A
            // hull that the jets kept hovering on its own skin trembled there for ever.
            bool asked=lifting || game.Holding || input.y>0 || input.y==0 && input!=Vector3.zero;
            touch=Clearance>1 ? 0 : Mathf.Max(0,touch-dt);
            bool yielding=touch>0 && !asked;
            // Near the ground the hull stands in the boundary layer. The full free
            // stream would push a ship on its struts along faster than its shoes hold.
            var lee=Offshore ? wind : wind*Mathf.SmoothStep(.15f,1,Clearance/3);
            // A ship that its legs carry again has not crashed any further.
            if(Ride(game,input,limit,dt,prior,mass,lee,correction)) { crashing=false; return; }
            float leave=Mathf.InverseLerp(ContactBand*.6f,ContactBand,height-near);
            float relief=elevation*(1-leave)+datum*leave;
            float h=Mathf.Max(0,height-relief);
            var gravity=Orbit.Pull(Latitude,Longitude,height);
            // Close to the ground the ship follows a flat map. The curvature it
            // leaves out carries a fast pass clear of the hills.
            gravity.y+=(Velocity.x*Velocity.x+Velocity.z*Velocity.z)/((float)OceanWorld.Radius+height);
            if(Tumbling || touch>0) wind=lee;
            // A cut drive still has its jets. They keep a sliding ship on the ground.
            float press=asked || !game.DriveReady ? 0 : Jets*(input.y<0 ? 1 : .5f)*mass.AccelerationScale*DriveResponse.Pressure(game.EngineSpool);
            if(touch>0 && (!powered || yielding) && Velocity.x*Velocity.x+Velocity.z*Velocity.z>1) gravity.y-=press;
            var v=Velocity;
            var heading=Quaternion.Euler(0,game.Attitude.x,0);
            for(float left=dt;left>0;left-=1f/90)
            {
                float step=Mathf.Min(left,1f/90);
                var thrust=Thrust(game.Rotation,input,yielding ? 0 : limit,game.Holding,v,gravity,h,air,step,correction,
                    game.EngineSpool,accelerationScale,dragScale,game.Boosting,mass.Lift,game.SoftSink,game.Steady,game.SinkWaits,height);
                var acceleration=gravity+thrust+Drag(wind-v,air,game.Rotation,dragScale,wind);
                if(lifting)
                {
                    float gap=Offshore ? height-FloatLevel+rise*left : Clearance;
                    acceleration=Departure(v,acceleration,thrust.y,-gravity.y,
                        gap+v.y*(dt-left),rise,game.EngineSpool,step,heading);
                }
                v+=acceleration*step;
            }
            var drive=(v-Velocity)/dt;
            var ground=Velocity;
            if(Plough(game,ref ground,drive,mass,prior,dt))
            {
                Velocity=ground;
                if(Embedded) Velocity=Vector3.zero;
                return;
            }
            var move=(v+Velocity)*(.5f*dt);
            float entrySpeed=-1;
            if(Offshore && height+move.y<KestrelHull.FreightRadius)
            {
                Waterplane(game,move);
                elevation=FloatLevel;
                if(!lifting && v.y<=0 && height+move.y<=FloatLevel)
                {
                    // Split this frame at the waterline before sweeping the
                    // hull. Only the dry part travels at airborne speed.
                    float dry=move.y<0?Mathf.Clamp01((FloatLevel-height)/move.y):0;
                    move*=dry;
                    v=Vector3.Lerp(Velocity,v,dry);
                    PackIce.Strike(game.ObservedHull,east+move.x,north+move.z,game.Rotation,mass.Kilograms,ref v);
                    entrySpeed=Mathf.Max(0,-v.y);
                    DriftVelocity=OceanCurrent.Sample(OceanWorld.World,Latitude,Longitude,game.weather.Airflow.SeaTime);
                    move+=WaterTravel(ref v,height+move.y,dt*(1-dry),FloatLevel,0,heading);
                }
                if(lifting || v.y<=0 || entrySpeed>=0)
                {
                    // An inclined bow can reach a shallow bed before the
                    // ship's centre reaches the waterline.
                    float approach=-v.y;
                    float bed=Shoal(game,ref move,ref v);
                    elevation=Mathf.Max(FloatLevel,bed);
                    if(!lifting && entrySpeed<0 && height+move.y<=bed+.001f)
                        entrySpeed=approach;
                }
            }
            HullRest=false;
            crushDelay=Mathf.Max(0,crushDelay-dt);
            if(height-near<ContactBand || height-near+move.y<ContactBand)
            {
                float force=hull.Resolve(game,prior,ref v,ref move,dt);
                Impact=Mathf.Max(force,Impact);
                // Who comes down on a steep face leans on it with all the weight, so the
                // ship tips and slides. Held upright it hung there with C pressed.
                if(input.y<0 && hull.Leaning) Tumbling=true;
            }
            east+=move.x;
            north+=move.z;
            altitudeMetres+=move.y;
            Vector3 point=default,normal=Vector3.up;
            int section=0;
            float floor=Offshore ? elevation :
                hull.GroundContact(game,groundNormal,elevation,out point,out normal,out section);
            // Pressed into steep ground the hull keeps a speed that it cannot fly. What
            // counts there is whether it still gets anywhere.
            bool stuck=(input.y<0 || !powered || yielding) && move.sqrMagnitude<.16f*dt*dt && Quaternion.Angle(prior,game.Rotation)<7*dt;
            if(sag>0)
            {
                floor=Mathf.Max(floor-sag,Mathf.Min(floor,hull.Keel(game,elevation)));
                sag=sag<.0002f ? 0 : sag*Mathf.Exp(-4*dt);
            }
            floor-=plunge;
            bool touched=false;
            if(entrySpeed>=0 && altitudeMetres<=floor+.001f)
            {
                ClearContact();
                HoldJets=Vector3.zero;
                ContactSpeed=entrySpeed;
                WaterImpact=Mathf.InverseLerp(2,80,ContactSpeed);
                HardLanding|=ContactSpeed>HullDamage.WaterLimit;
                Contacts.Add(game,"Water",Vector3.zero,ContactSpeed);
                // Water gives, as it does for the cargo below.
                game.Hands.Bump(.55f*ContactSpeed);
                game.Manifest.Shock(.55f*ContactSpeed,Time.time);
                game.damage.Touchdown(ContactSpeed,Quaternion.Inverse(game.Rotation)*Vector3.up,game.GearDown,true);
                Impact=Mathf.Max(Impact,Mathf.Clamp01(ContactSpeed/9));
                lifting=false;
                WaterJets=Vector3.zero;
                if(game.splash) game.switches.Strike(game.splash,Mathf.Clamp(.11f+ContactSpeed/26,.11f,.9f)*game.Settings.nature);
                settling=true;
            }
            // The ground is about to give way, so nothing rests on it.
            else if(!Offshore && !Ploughing && altitudeMetres<=floor+(Tumbling?.003f:0))
            {
                // Sideways travel can put a crest below the hull even on
                // departure. Correct clearance without reversing upward motion.
                float penetration=Mathf.Max(0,(float)(floor-altitudeMetres));
                altitudeMetres=toppling && penetration>.02f ? altitudeMetres+Mathf.Min(penetration,(game.GearDown && !powered ? 1 : 2.5f)*dt) : System.Math.Max(altitudeMetres,floor);
                // During spool-up the feet still carry the ship. Tiny
                // downward spring velocities must not cancel a lift request.
                bool loading=lifting && (liftStroke<1 || game.Starting) && Clearance<LandingGear.UnloadedTravel;
                if(loading && v.y<=0 && v.y>=-HullDamage.GearLimit) v.y=0;
                else if(!(lifting && v.y>0))
                {
                    lifting=false;
                    touched=true;
                    SolidContact(game,point,normal,section,ref v,dt,penetration,stuck,asked);
                }
            }
            else
            {
                // Two steep faces can hold the hull between them above any floor. When
                // it no longer moves there with C pressed or the drive off, it lies there.
                float time=Tumbling && hull.Leaning && stuck ? quietTime+dt : 0;
                AirborneSpin(game,(float)altitudeMetres-floor,powered,air,v,dt,dragScale);
                quietTime=time;
                if(time>1.5f) Lie(ref v,(game.Rotation*Vector3.up).y<.82f);
            }
            if(Active) Furrow(game,ref v,drive,input,press,normal,mass,floor,touched,dt);
            else plunge=0;
            Velocity=v;
            Clearance=Mathf.Max(0,(float)altitudeMetres-floor);
        }

        // The fastest a blow may set the hull turning, in radians per second: 80 degrees.
        const float Whirl=1.4f;

        void AirborneSpin(Expedition game,float gap,bool powered,float air,Vector3 velocity,float dt,float dragScale)
        {
            // The wind at the centre already drives translation. Only the
            // difference in pressure between bow and stern adds torque.
            var weather=game.weather.Airflow;
            float strength=Kestrel.Active ? weather.Severity : weather.Hazard.Tornado;
            float exposure=strength*Mathf.InverseLerp(.5f,3,gap);
            if(exposure>.001f)
            {
                var arm=game.Rotation*new Vector3(0,0,.5f*Fleet.Active.Waterplane.y);
                Vector3 At(Vector3 delta) => Kestrel.Active ?
                    weather.Front((east+delta.x)/OceanWorld.Radius,(north+delta.z)/OceanWorld.Radius,
                        altitude:Position.y+delta.y).Wind :
                    OchreStorms.At(east+delta.x,north+delta.z,weather.Seconds).Wind;
                var fore=At(arm);
                var aft=At(-arm);
                var shear=(fore-aft)*(.5f*exposure)-Vector3.Cross(AngularVelocity,arm);
                var relative=weather.Wind-velocity;
                var force=(Drag(relative+shear,air,game.Rotation,dragScale,weather.Wind+shear)
                    -Drag(relative-shear,air,game.Rotation,dragScale,weather.Wind-shear))*.5f;
                AngularVelocity+=Spin(game.Rotation,arm,force)*dt;
            }
            if(!Tumbling)
            {
                if(!Rotating) return;
                float damping=game.Holding ? 2.8f : powered ? 1.7f : .8f;
                AngularVelocity=Vector3.ClampMagnitude(AngularVelocity*Mathf.Exp(-damping*dt),.24f);
                if(AngularVelocity.sqrMagnitude<1e-10f) AngularVelocity=Vector3.zero;
                return;
            }
            quietTime=0;
            // Flywheels on the battery catch a tumble within a few seconds, with the
            // drive dead and no air to brake it. A ship that whirls on for ever is
            // unplayable, and the flicker of ground and sky can harm people.
            AngularVelocity*=Mathf.Exp(-dt*(powered ? 1.8f : Mathf.Max(.5f,.1f*air)));
            if(AngularVelocity.sqrMagnitude<.0001f && gap>.4f) ClearContact();
        }

        void ClearContact()
        {
            Tumbling=HullRest=Bedded=Prone=false;
            touch=0;
            AngularVelocity=Vector3.zero;
            Unload();
            quietTime=crushDelay=0;
        }

        // Angular velocity is in radians per second in the local tangent frame.
        public Quaternion ContactTurn(float dt) => AngularVelocity.sqrMagnitude<1e-12f
            ? Quaternion.identity : Quaternion.AngleAxis(AngularVelocity.magnitude*Mathf.Rad2Deg*dt,AngularVelocity);

        // Principal moments per unit mass of the loaded vessel (m²). A lateral
        // blow rolls the narrow hull more readily than a bow strike pitches it.
        static Vector3 Spin(Quaternion rotation,Vector3 arm,Vector3 direction)
        {
            var torque=Quaternion.Inverse(rotation)*Vector3.Cross(arm,direction);
            // Kestrel distributes its mass over a 27 m hull with a wide
            // machinery deck. Keep the longer lever arms from over-rotating it.
            var inertia=Fleet.Active.Inertia;
            return rotation*new Vector3(torque.x/inertia.x,torque.y/inertia.y,torque.z/inertia.z);
        }

        // The lip of a fresh rut can brake the wreck and turn it, but the
        // loose material yields against the original supporting grade.
        Vector3 Substrate(Vector3 offset,Vector3 normal)
        {
            if(ImpactField.Count==0 || normal.y<=.45f) return normal;
            double x=east+offset.x,z=north+offset.z;
            if(!ImpactField.Intersects(x-1,z-1,x+1,z+1)) return normal;
            const int span=OceanWorld.Spacing;
            x=System.Math.Round(x/span)*span;
            z=System.Math.Round(z/span)*span;
            float left=OceanWorld.IntactHeight(x-span,z),right=OceanWorld.IntactHeight(x+span,z);
            float back=OceanWorld.IntactHeight(x,z-span),front=OceanWorld.IntactHeight(x,z+span);
            return new Vector3(left-right,2*span,back-front).normalized;
        }

        internal float Hit(Expedition game,Vector3 localPoint,Vector3 normal,int section,
            float hardness,ref Vector3 velocity,float dt,float closing=0,
            float stemMass=0,Quaternion? contactPose=null,Vector3? soil=null,float penetration=0,
            Vector3? loadCenter=null,bool rockFace=false)
        {
            var pose=contactPose??game.Rotation;
            // The load centre is midway between the fore and aft axles,
            // matching the static suspension balance in LandingSupport.
            var feet=LandingGear.Feet;
            var arm=pose*((loadCenter??localPoint)-new Vector3(0,Fleet.Active.Heart,(feet[0].z+feet[2].z)*.5f+Fleet.Active.Balance));
            var slip=velocity+Vector3.Cross(AngularVelocity,arm);
            // The sweep can include commanded attitude changes and geometric
            // overlap recovery. Only incoming momentum can drive the response.
            float incoming=Mathf.Max(0,-Vector3.Dot(slip,normal));
            float speed=Mathf.Max(closing,incoming);
            if(!(speed>0) || !float.IsFinite(speed)) return 0;
            // The terminal or an outcrop can intercept the ship before the
            // landing plane does. Don't let the drive keep pushing into it.
            // A yielding trunk and a rotation-only sweep carry no such load.
            if(stemMass==0 && incoming>HullDamage.GearLimit) HardLanding=true;
            float severity=speed*hardness;
            bool leg=section>=2 && section<=5 && game.damage.LegIntact(section-2);
            // Ignore repeated sweeps of one crumpling panel. A separate
            // strike on the opposite end or a shearing strut still counts.
            bool panel=(section==0 || section==HullDamage.OuterDoor) && severity>2 && (crushDelay<=0 || (struck-localPoint).sqrMagnitude>9);
            if(panel || leg && severity>HullDamage.ShearSpeed)
            {
                game.Manifest.Shock(severity,Time.time);
                game.damage.Contact(localPoint,Quaternion.Inverse(pose)*normal,severity,section);
                if(panel)
                {
                    struck=localPoint;
                    crushDelay=.22f;
                }
                ContactSpeed=speed;
                ImpactCount++;
            }
            // Perfectly inelastic contact. K maps an impulse to the resulting
            // point velocity, including the angular response of the hull.
            float mobility=1+(stemMass>0 ? 1/stemMass : 0);
            var spin=Spin(pose,arm,normal);
            var response=normal*mobility+Vector3.Cross(spin,arm);
            float kNormal=Vector3.Dot(normal,response);
            float impulse=incoming/kNormal;
            var tangent=Vector3.ProjectOnPlane(slip+response*impulse,normal);
            // A boulder can mark the soil at its foot. Its face still takes a
            // rigid impact, without the grip or damping of a yielding bed.
            bool yielding=soil.HasValue && !rockFace && normal.y>.45f;
            float slide=tangent.magnitude,friction=0;
            var direction=Vector3.zero;
            var twist=Vector3.zero;
            if(slide>.0001f && impulse>0)
            {
                // Solve both directions together. Independent friction would
                // change the normal speed again on any off-centre impact.
                direction=-tangent/slide;
                twist=Spin(pose,arm,direction);
                float cross=Vector3.Dot(response,direction);
                float coupling=cross/kNormal;
                float kTangent=mobility+Vector3.Dot(Vector3.Cross(twist,arm),direction);
                float grip=slide/(kTangent-cross*coupling);
                // What the ground adds when shoes and skin sink into it is in Furrow.
                float mu=yielding ? Rub : slide<.35f?.62f:.41f;
                friction=Mathf.Min(grip,mu*impulse/Mathf.Max(.001f,1+mu*coupling));
                impulse-=coupling*friction;
            }
            if((stemMass>0?impulse:speed)>HullDamage.GearLimit) Tumbling=true;
            if(leg && !game.damage.LegIntact(section-2) && impulse>HullDamage.ShearSpeed)
            {
                friction*=HullDamage.ShearSpeed/impulse;
                impulse=HullDamage.ShearSpeed;
            }
            var bed=normal;
            if(soil is Vector3 offset)
            {
                if(yielding) bed=Substrate(offset,normal);
                DisplaceSoil(offset,slip,normal,impulse,penetration,leg);
            }
            float separating=Mathf.Max(0,Vector3.Dot(velocity,bed));
            velocity+=normal*impulse;
            velocity+=direction*friction;
            var omega=AngularVelocity+spin*impulse+twist*friction;
            if(yielding)
            {
                // A deforming bed absorbs the return stroke as one end of
                // the wreck digs in. Preserve uphill travel and existing lift.
                float recoil=Vector3.Dot(velocity,bed)-separating;
                if(recoil>0) velocity-=bed*recoil;
                omega/=1+.055f*impulse;
            }
            AngularVelocity=Tumbling ? Vector3.ClampMagnitude(omega,Whirl)*Mathf.Exp(-.85f*dt) : Vector3.zero;
            return Mathf.Clamp01((stemMass>0?severity:speed)/12);
        }

        // Called only by the impulse solve. The sweep reports its point in
        // the pre-step frame and the floor reports it after translation.
        // Capture slip before restitution and friction change the skid heading.
        void DisplaceSoil(Vector3 offset,Vector3 slip,Vector3 normal,float impulse,float depth,bool gear)
        {
            float approach=-Vector3.Dot(slip,normal);
            // A slide leaves the ruts of Furrow. Only a blow makes a bowl.
            if(!(approach>HullDamage.ShearSpeed && impulse>0)) return;
            double x=east+offset.x,z=north+offset.z;
            // A cliff side high above the soil is a rigid impact only.
            if(!OceanWorld.TryGround(x,z,out float bed) || altitudeMetres+offset.y>bed+.45f) return;
            ImpactField.Strike(x,z,slip,normal,depth,impulse,gear);
        }

        void SolidContact(Expedition game,Vector3 point,Vector3 normal,int section,ref Vector3 v,float dt,float penetration,bool stuck,bool asked)
        {
            float approach=-Vector3.Dot(v,normal);
            // On her way up already.
            if(asked && approach<=0) return;
            bool first=touch<=0;
            touch=1;
            bool supported=normal.y>.88f;
            bool upright=Vector3.Dot(game.Rotation*Vector3.up,normal)>.82f;
            // Set down gently on whatever is lowest, feet, belly or the stump of a leg,
            // she needs no bounce. Lie leaves the rest of the way to her weight.
            // What is left of a harder blow ends the same way.
            var slide=Vector3.ProjectOnPlane(v,normal);
            bool scrapes=section==0 && approach<=5 && slide.sqrMagnitude>9;
            bool gentle=supported && upright && approach>=0 && (Tumbling ? !asked && approach<1 && slide.sqrMagnitude<1 && AngularVelocity.sqrMagnitude<.04f :
                approach<=HullDamage.GearLimit && slide.sqrMagnitude<36);
            // Shoes that arrive sliding or too fast for the struts. A leg that shears is a crash.
            if(first && Active && section>=2 && section<=5 && approach<=HullDamage.ShearSpeed) game.sounds.Touchdown(approach);
            if(gentle)
            {
                if(first)
                {
                    var bearing=hull.GroundBearing??point;
                    Contacts.Add(game,"Ground",game.Rotation*bearing,approach);
                    // A beached hull rocks on the ground all night, slower than this.
                    if(approach>=1) game.Hands.Bump(approach,scrapes);
                    if(section==0) game.damage.Scrape(bearing,Quaternion.Inverse(game.Rotation)*normal,approach);
                }
                ContactSpeed=approach;
                if(asked || slide.sqrMagnitude>=1)
                {
                    // Her skin drags over the ground until she stands still, see Furrow.
                    v=slide;
                    return;
                }
            }
            else
            {
                HardLanding|=approach>HullDamage.GearLimit;
                Tumbling=true;
                var bearing=hull.GroundBearing;
                Contacts.Add(game,"Ground",game.Rotation*(bearing??point),approach);
                if(approach>=1) game.Hands.Bump(approach,scrapes);
                Impact=Mathf.Max(Impact,Hit(game,bearing??point,normal,section,1,ref v,dt,
                    soil:game.Rotation*bearing,penetration:penetration,loadCenter:point));
                bool quiet=v.sqrMagnitude<.16f && AngularVelocity.sqrMagnitude<.0144f || stuck && !supported;
                quietTime=quiet?quietTime+dt:0;
                // A slope that is too steep to stand on can still hold a ship that lies on it.
                if(quietTime<(supported?.35f:1.5f)) return;
            }
            // Only lock a wreck on its side or roof. An upright vessel must
            // still settle onto the keel and surviving struts. Freezing the
            // first quiet pose leaves it balanced on one engine or one toe.
            Lie(ref v,!upright || !supported);
        }

        // How a ship lies that its legs do not carry. She settles for a moment and then
        // keeps still, since every look at the ground finds a slightly better place.
        internal bool Bedded { get; private set; }
        // The hull itself bears on the ground.
        internal bool Prone { get; private set; }
        const float SettleTime=3;
        // Seconds since the last touch while the ground is still close.
        float touch,bedTime,bedCalm,bedStall,bedLow,bedMass;
        int bedLegs=-1;
        bool bedFirm;
        Vector3 bedUp;

        // Freight, a lost leg or legs that come out move her once more. One that was
        // found lying here takes the state she is found in.
        bool Undisturbed(Expedition game,in ShipMass mass,out bool woke)
        {
            int legs=HullSweep.Supports(game);
            woke=bedLegs<0;
            if(woke) (bedLegs,bedMass)=(legs,mass.Kilograms);
            if(legs==bedLegs && Mathf.Abs(mass.Kilograms-bedMass)<=3 && !game.Jacking) return true;
            bedTime=bedCalm=0;
            bedFirm=false;
            return false;
        }

        void Bed(Expedition game,in ShipMass mass,Quaternion pose,float gap,float dt)
        {
            if(Bedded || HullRest) return;
            // The ground below her is measured anew at every angle, so she would rock
            // between two of them for ever. She has come to rest when her weight gets
            // no lower, or when she hardly turns, in radians per second.
            var up=pose*Vector3.up;
            float perch=hull.Perch;
            bool lower=bedTime==0 || perch<bedLow-.002f;
            if(lower) bedLow=perch;
            bedStall=lower ? 0 : bedStall+dt;
            bedCalm=(up-bedUp).magnitude<.007f*dt && Mathf.Abs(gap)<.01f ? bedCalm+dt : 0;
            bedUp=up;
            bedTime+=dt;
            Prone=hull.Prone;
            // The legs are still at work under her.
            if(game.Jacking) bedTime=bedCalm=bedStall=0;
            if(bedCalm<.25f && bedStall<.35f && bedTime<SettleTime) return;
            Bedded=true;
            (bedLegs,bedMass)=(HullSweep.Supports(game),mass.Kilograms);
            game.StopTurn(game.Rotation*Quaternion.Inverse(SeaRotation));
        }

        void Lie(ref Vector3 v,bool locked)
        {
            ClearContact();
            HoldJets=Vector3.zero;
            HullRest=Prone=locked;
            bedTime=bedCalm=0;
            bedFirm=false;
            Active=crashing=false;
            v=Vector3.zero;
        }
    }
}
