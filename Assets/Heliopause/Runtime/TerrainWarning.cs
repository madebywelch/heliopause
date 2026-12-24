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
        public AudioSource Voice { get; }
        public float Seconds { get; private set; }
        public bool Urgent { get; private set; }
        public string Text => Urgent ? "PULL UP" : Seconds>0 ? "TERRAIN" : "";
        float scan, repeat;
        bool lastUrgent;

        public TerrainWarning(Expedition owner)
        {
            game=owner;
            terrain=Resources.Load<AudioClip>("Warnings/Terrain");
            pullUp=Resources.Load<AudioClip>("Warnings/PullUp");
            Voice=owner.gameObject.AddComponent<AudioSource>();
            Voice.playOnAwake=false;
            Voice.spatialBlend=0;
        }

        void Clear()
        {
            Seconds=0;
            Urgent=false;
            if(Voice.isPlaying) Voice.Stop();
        }

        public void Tick(float dt)
        {
            if(game.Paused || AudioListener.pause || !(dt>0) || !float.IsFinite(dt)) return;
            repeat-=dt;
            var flight=game.Local;
            if(game.Lost || !game.Power.Live || game.InOrbit || game.Route.Active || !flight.Active ||
                flight.Lifting || flight.HullRest || flight.Tumbling || flight.Offshore && flight.Clearance<=0 ||
                game.Holding && game.EngineOn && flight.Velocity.sqrMagnitude<.09f)
            {
                scan=0;
                if(Seconds>0) Clear();
                return;
            }
            scan-=dt;
            if(scan<=0)
            {
                scan=.15f;
                float speed=flight.Velocity.magnitude;
                float brake=ProximityFlight.BrakeDistance(speed)/Mathf.Max(1,speed);
                Seconds=Predict(Mathf.Min(12,6+brake));
                if(Seconds<=0) { Clear(); return; }
                Urgent=Seconds<=1.6f+brake+(Urgent?.45f:0);
            }

            Voice.volume=game.Settings.cues;
            if(Seconds<=0 || Voice.volume<=0 || repeat>0 && (!Urgent || lastUrgent)) return;
            // A new pull-up can interrupt a caution but never stack two calls.
            // Without the urgent clip, repeat the terrain call. No caution
            // recording means text only until an actual pull-up is needed.
            var clip=Urgent && pullUp ? pullUp : terrain;
            if(!clip) return;
            if(Voice.isPlaying)
            {
                if(!Urgent || lastUrgent || Voice.clip==clip) return;
                Voice.Stop();
            }
            Voice.clip=clip;
            Voice.Play();
            lastUrgent=Urgent;
            repeat=Urgent?3:8;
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
            // The aft engines have a wider beam than the pressure hull.
            for(int i=0;i<2;i++)
            {
                var centre=i==0 ? new Vector3(0,1.1f,-.35f) : new Vector3(0,1.2f,-6.25f);
                var extent=i==0 ? new Vector3(2.1f,1.65f,6.6f) : new Vector3(3.6f,1.4f,1.8f);
                int n=Physics.BoxCastNonAlloc(inverse*start+centre,extent,direction,hits,
                    Quaternion.identity,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int j=0;j<n;j++)
                {
                    var hit=hits[j];
                    if(hit.collider is not MeshCollider || hit.distance<=0 || hit.distance>=first) continue;
                    float closing=-Vector3.Dot(direction,hit.normal)*distance/elapsed;
                    if(closing>HullDamage.GearLimit) first=hit.distance;
                }
            }
            return float.IsFinite(first)?elapsed*first/distance:0;
        }

        float Predict(float horizon)
        {
            var flight=game.Local;
            var v=flight.Velocity;
            float height=flight.Position.y;
            float power=game.EngineOn?game.Throttle:0;
            var pose=game.Rotation;
            // Surface relief is capped at 150 m. Exclude high passes unless
            // a powered dive or a ballistic descent can reach the surface.
            var input=game.FlightInput;
            bool dive=power>=.2f && (input.y<0 || input.y==0 && (pose*input).y<0);
            if(!dive && height>220 && height+(v.y-.5f*Orbit.GravityAt(height)*horizon)*horizon>220) return 0;
            var inverse=Quaternion.Inverse(pose);
            float depth=HullSweep.Depth(inverse*Vector3.up,game);
            bool onGear=game.GearDown && game.damage.LegsIntact>=3 && (pose*Vector3.up).y>.82f;
            var wind=game.weather.Airflow.Wind;
            double east=flight.Latitude*OceanWorld.Radius, north=flight.Longitude*OceanWorld.Radius;
            var offset=Vector3.zero;
            var start=offset;
            float last=0;
            bool synced=false;
            float deck=height-flight.Clearance;
            const float step=.2f;
            for(int i=1;i*step<=horizon;i++)
            {
                float t=i*step, y=height+offset.y;
                float air=Squall.DensityAt(Mathf.Max(0,y));
                var g=Vector3.down*Orbit.GravityAt(y);
                var trim=game.Holding ? -ProximityFlight.Drag(wind,air) : Vector3.zero;
                float h=Mathf.Max(0,y-deck*(1-Mathf.InverseLerp(252,420,y)));
                var thrust=ProximityFlight.Thrust(pose,input,power,game.Holding,v,g,h,air,step,trim);
                var dv=(g+thrust+ProximityFlight.Drag(wind-v,air))*step;
                // Above the local contact band, altitude follows the sphere.
                if(y>420) dv.y+=(v.x*v.x+v.z*v.z)*step/((float)OceanWorld.Radius+y);
                offset+=(v+dv*.5f)*step;
                v+=dv;
                y=height+offset.y;
                if(y>200) { last=t; start=offset; continue; }

                double x=east+offset.x, z=north+offset.z;
                float water=OceanWorld.Waterline(x,z);
                if(!OceanWorld.TryFloor(x,z,out float floor)) floor=OceanWorld.ChartHeight(x,z);
                bool sea=floor<water-OpenOcean.Draft;
                if(sea && flight.Offshore && height<9)
                    water=Mathf.Lerp(flight.WaveHeight,water,t*.5f);
                deck=sea ? water : floor+depth;
                bool contact=y<=deck;
                if(height<OceanWorld.LocalRange && (i%4==0 || contact || t+step>horizon))
                {
                    if(!synced) { Physics.SyncTransforms(); synced=true; }
                    float hit=Obstacle(start,offset-start,t-last,inverse);
                    if(hit>0) return last+hit;
                    last=t;
                    start=offset;
                }
                if(!contact) continue;
                if(sea) return -v.y>HullDamage.WaterLimit?t:0;
                if(onGear && -v.y<=HullDamage.GearLimit && v.x*v.x+v.z*v.z<1) return 0;
                return t;
            }
            return 0;
        }
    }
}
