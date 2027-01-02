using UnityEngine;

namespace Heliopause
{
    // Predict under the current pilot command, including braking and unpowered
    // falls. Never advance the live orbit or resolve contacts on the vessel.
    public sealed class TerrainWarning
    {
        readonly Expedition game;
        readonly AudioClip terrain, pullUp;
        readonly RaycastHit[] hits=new RaycastHit[64];
        readonly Bounds[] envelope=new Bounds[7];
        public AudioSource Voice { get; }
        public float Seconds { get; private set; }
        public bool Urgent { get; private set; }
        public bool Water { get; private set; }
        public Vector2 Contact { get; private set; }
        public string Text => Urgent ? "PULL UP" : Seconds>0 ? "TERRAIN" : "";
        internal bool Enabled => game.Crew?.Visiting==true ? visitingEnabled : game.Settings.terrainAlerts;
        bool visitingEnabled;
        int ship=-1;
        float scan, clearTime;
        bool cautioned, escalated;
        public int Calls { get; private set; }
        internal bool Calling => Voice.isPlaying && Voice.volume>0;

        public TerrainWarning(Expedition owner)
        {
            game=owner;
            // Keep the narrow bow and the broad aft drives separate. The
            // flight solver provides these sections for either airframe.
            foreach(var b in HullSweep.Hull) Include(b);
            foreach(var b in HullSweep.Fairings) Include(b);
            terrain=Resources.Load<AudioClip>("Warnings/Terrain");
            pullUp=Resources.Load<AudioClip>("Warnings/PullUp");
            Voice=owner.gameObject.AddComponent<AudioSource>();
            Voice.playOnAwake=false;
            Voice.spatialBlend=0;
            // The mixer drops the highest number first when it runs out of voices.
            Voice.priority=0;
        }

        void Include(Bounds b)
        {
            int i=b.center.z< -4?0:b.center.z>4?2:1;
            if(envelope[i].size==Vector3.zero) envelope[i]=b;
            else envelope[i].Encapsulate(b);
        }

        void Clear(bool finishCall=false)
        {
            Seconds=0;
            Urgent=Water=false;
            Contact=default;
            if(!finishCall && Voice.isPlaying) Voice.Stop();
        }

        public void Tick(float dt)
        {
            if(game.Halted || AudioListener.pause || !(dt>0) || !float.IsFinite(dt)) return;
            var crew=game.Crew;
            int aboard=crew?.Visiting==true ? crew.Me.Aboard : -1;
            if(ship!=aboard)
            {
                ship=aboard;
                Clear();
                scan=clearTime=0;
                cautioned=escalated=false;
            }
            // One terrain call per approach. A brief break between forecast
            // chords, or easing off the stick for a frame, is not a new risk.
            if(Seconds<=0)
            {
                clearTime+=dt;
                if(clearTime>=3) cautioned=escalated=false;
            }
            var flight=game.Local;
            if(ship>=0)
            {
                // Follow the pilot's forecast, never the guest's parked hull or preferences.
                var systems=crew.Get<CrewSystems>();
                if(systems==null || !systems.Terrain(ship,out visitingEnabled,out float seconds,
                    out bool urgent,out bool water,out Vector2 contact) || !visitingEnabled || seconds<=0)
                {
                    Clear();
                    return;
                }
                Seconds=seconds;
                Urgent=urgent;
                Water=water;
                Contact=contact;
                clearTime=0;
                Announce();
                return;
            }
            if(!Enabled || game.Lost || !game.Power.Live || game.InOrbit || game.Route.Active || !flight.Active ||
                flight.Lifting || flight.Sprung || flight.HullRest || flight.Tumbling || flight.Offshore && flight.Clearance<=0 ||
                game.Holding && game.DriveReady && flight.Velocity.sqrMagnitude<.09f)
            {
                scan=0;
                if(Seconds>0 || Voice.isPlaying) Clear();
                return;
            }
            // The automatic brake takes the panel within a few frames of
            // PULL UP. Clear the prediction but finish the spoken warning.
            if(game.SafeBraking)
            {
                scan=0;
                Voice.volume=game.Settings.warnings;
                if(Seconds>0) Clear(finishCall:true);
                return;
            }
            scan-=dt;
            if(scan<=0)
            {
                scan=.15f;
                float speed=flight.Velocity.magnitude;
                var mass=game.Mass;
                float brake=ProximityFlight.BrakeDistance(speed,mass.AccelerationScale)/Mathf.Max(1,speed);
                Seconds=Predict(Mathf.Min(10,5+brake),mass);
                if(Seconds<=0) { Clear(); return; }
                clearTime=0;
                Urgent=Seconds<=1.6f+brake+(Urgent?.45f:0);
            }

            Announce();
        }

        void Announce()
        {
            Voice.volume=game.Settings.warnings;
            if(Seconds<=0 || Voice.volume<=0 || escalated || cautioned && !Urgent) return;
            // A new pull-up can interrupt a caution but never stack two calls.
            var clip=Urgent && pullUp ? pullUp : terrain;
            if(!clip) return;
            if(Voice.isPlaying)
            {
                if(!Urgent || Voice.clip==clip) return;
                Voice.Stop();
            }
            Voice.clip=clip;
            Voice.Play();
            Calls++;
            cautioned=true;
            escalated=Urgent;
        }

        // The physics scene is in hull coordinates. Sweep short chords of
        // the forecast path for trees, outcrops and steep faces between
        // ground samples. Only mesh colliders participate in hull contact.
        float Obstacle(Vector3 start,Vector3 move,float elapsed,Quaternion inverse)
        {
            float distance=move.magnitude;
            if(distance<.01f) return 0;
            var direction=inverse*(move/distance);
            float first=float.PositiveInfinity;
            foreach(var bounds in envelope)
            {
                if(bounds.size==Vector3.zero) continue;
                int n=Physics.BoxCastNonAlloc(inverse*start+bounds.center,bounds.extents,direction,hits,
                    Quaternion.identity,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int j=0;j<n;j++)
                {
                    var hit=hits[j];
                    if(!HullSweep.Firm(hit.collider) || hit.distance<=0 || hit.distance>=first) continue;
                    float closing=-Vector3.Dot(direction,hit.normal)*distance/elapsed;
                    if(closing>HullDamage.GearLimit) first=hit.distance;
                }
            }
            return float.IsFinite(first)?elapsed*first/distance:0;
        }

        // Let the pilot keep the present command for a short reaction interval,
        // then fly the actual unboosted stop. A hazard on that path means the
        // next scan may already be too late. This never publishes a voice alert.
        float brakeScan;
        internal bool MustBrake(float dt)
        {
            if(game.Local.Velocity.sqrMagnitude<.25f) { brakeScan=0; return false; }
            brakeScan-=dt;
            if(brakeScan>0) return false;
            brakeScan=.08f;
            return Predict(10,game.Mass,true)>0;
        }

        float Predict(float horizon,ShipMass mass,bool stop=false)
        {
            float Hazard(float time,Vector3 position,bool water)
            {
                if(!stop)
                {
                    Water=water;
                    Contact=new(position.x,position.z);
                }
                return time;
            }
            var flight=game.Local;
            var v=flight.Velocity;
            float height=flight.Position.y;
            float limit=game.SpeedCap;
            float spool=game.EngineSpool;
            float accelerationScale=mass.AccelerationScale*game.BoostGain, dragScale=mass.DragScale;
            var pose=game.Rotation;
            // Surface relief is capped at the summit. Exclude high passes unless
            // a powered dive or a ballistic descent can reach the surface.
            var input=game.FlightInput;
            bool dive=limit>0 && (game.Steady ? (pose*input).y<0 : input.y<0 || input.y==0 && (pose*input).y<0);
            float clear=OceanWorld.Summit+70, band=OceanWorld.ContactHeight;
            if(!dive && height>clear && height+(v.y-.5f*Orbit.GravityAt(height)*horizon)*horizon>clear) return 0;
            var inverse=Quaternion.Inverse(pose);
            float depth=HullSweep.Depth(inverse*Vector3.up,game);
            // Let down at landing pace she may also come to rest on two legs or her belly.
            bool onGear=(game.SoftSink && !game.SinkWaits || game.GearDown && game.damage.LegsIntact>=3) && (pose*Vector3.up).y>.82f;
            var wind=game.weather.Airflow.Wind;
            double east=flight.Latitude*OceanWorld.Radius, north=flight.Longitude*OceanWorld.Radius;
            float near=OceanWorld.Shoulder(east,north), datum=OceanWorld.Broad(east,north);
            var offset=Vector3.zero;
            var start=offset;
            float last=0;
            bool synced=false;
            float deck=height-flight.Clearance;
            float step=stop?.1f:.2f;
            for(int i=1;i*step<=horizon;i++)
            {
                float t=i*step, y=height+offset.y;
                float air=Squall.DensityAt(Mathf.Max(0,y));
                var g=Vector3.down*Orbit.GravityAt(y);
                bool braking=stop && i>3;
                bool holding=braking || game.Holding || game.SoftSink;
                var trim=holding ? -ProximityFlight.Drag(wind,air,pose,dragScale,wind) : Vector3.zero;
                float leave=Mathf.InverseLerp(.6f*band,band,y-near);
                float h=Mathf.Max(0,y-(deck*(1-leave)+datum*leave));
                spool=DriveResponse.Step(spool,game.EngineOn,step);
                var thrust=ProximityFlight.Thrust(pose,braking?Vector3.zero:input,limit,holding,v,g,h,air,step,trim,spool,
                    braking?mass.AccelerationScale:accelerationScale,dragScale,!braking && game.Boosting,mass.Lift,!braking && game.SoftSink,!braking && game.Steady,game.SinkWaits,y);
                var dv=(g+thrust+ProximityFlight.Drag(wind-v,air,pose,dragScale,wind))*step;
                // Altitude follows the sphere at any height.
                dv.y+=(v.x*v.x+v.z*v.z)*step/((float)OceanWorld.Radius+y);
                offset+=(v+dv*.5f)*step;
                v+=dv;
                y=height+offset.y;
                if(y>clear-20) { last=t; start=offset; continue; }

                double x=east+offset.x, z=north+offset.z;
                float water=OceanWorld.Waterline(x,z);
                if(!OceanWorld.TryFloor(x,z,out float floor)) floor=OceanWorld.ChartHeight(x,z);
                bool sea=floor<water-OpenOcean.Draft && !OceanWorld.DryPit(x,z);
                if(sea && flight.Offshore && height<9)
                    water=Mathf.Lerp(flight.WaveHeight,water,t*.5f);
                deck=sea ? water : floor+depth;
                bool contact=y<=deck;
                if(height-near<OceanWorld.LocalRange && (i%4==0 || contact || t+step>horizon))
                {
                    if(!synced)
                    {
                        Physics.SyncTransforms();
                        // Only extend the stop forecast at speeds that can shear a leg.
                        bool legs=stop && Vector3.ProjectOnPlane(flight.Velocity,Vector3.up).sqrMagnitude>
                            HullDamage.ShearSpeed*HullDamage.ShearSpeed;
                        for(int j=0;j<4;j++)
                            envelope[3+j]=legs && game.damage.LegIntact(j) ? flight.LegBounds(j) : default;
                        synced=true;
                    }
                    float hit=Obstacle(start,offset-start,t-last,inverse);
                    if(hit>0) return Hazard(last+hit,Vector3.Lerp(start,offset,hit/(t-last)),false);
                    last=t;
                    start=offset;
                }
                if(!contact)
                {
                    if(braking && v.sqrMagnitude<.04f && i%4==0) return 0;
                    continue;
                }
                if(sea) return -v.y>HullDamage.WaterLimit?Hazard(t,offset,true):0;
                // TAWS landing configuration (FAA AC 25-23). Match the normal
                // and slip limits of ProximityFlight.SolidContact on bearing soil.
                if(onGear && OceanWorld.TryLand(x,z,out _,out var normal) && normal.y>.88f &&
                    Vector3.Dot(pose*Vector3.up,normal)>.82f &&
                    -Vector3.Dot(v,normal)<=HullDamage.GearLimit &&
                    Vector3.ProjectOnPlane(v,normal).sqrMagnitude<HullDamage.ShearSpeed*HullDamage.ShearSpeed)
                    return 0;
                return Hazard(t,offset,false);
            }
            return 0;
        }
    }
}
