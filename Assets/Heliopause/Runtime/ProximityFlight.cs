using UnityEngine;

namespace Heliopause
{
    // Surface coordinates in metres. The cabin stays fixed so the pilot can walk
    // while the terrain, ocean and sky move in the inverse reference frame.
    public sealed class ProximityFlight
    {
        public const float OrbitHeight=145000;
        public bool Active { get; private set; }
        public int Guidance { get; private set; }
        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }
        public float Clearance { get; private set; }
        public float ContactSpeed { get; private set; }
        public float Impact { get; private set; }
        public bool Offshore { get; private set; }
        readonly RaycastHit[] hits=new RaycastHit[32];
        // Spheres follow the actual bow taper, pressure cabin and stern.
        static readonly Vector4[] Body={
            new(0,.65f,6.24f,.92f),new(0,1.56f,4.54f,1.09f),
            new(-.96f,.84f,5.50f,.96f),new(.96f,.84f,5.50f,.96f),
            new(0,1.12f,3.7f,1.85f),new(0,1.12f,1.53f,1.93f),
            new(0,1.12f,-.76f,1.93f),new(0,1.12f,-3.31f,1.96f),
            new(0,1.12f,-5.47f,1.86f),new(0,1.12f,-6.7f,1.53f)
        };
        float nextImpact, elevation;
        bool lifting;
        public void Lift(int guidance)
        {
            lifting=!Active;
            Active=true;
            Guidance=guidance;
        }
        public void Descend(float altitude,bool water)
        {
            Position=Vector3.up*altitude;
            Velocity=Vector3.zero;
            Guidance=-1;
            Offshore=water;
            Clearance=altitude;
            Active=true;
            lifting=false;
        }
        public void Insert()
        {
            Active=false;
            Guidance=0;
            Velocity=Vector3.zero;
            Offshore=false;
        }

        public void Tick(Expedition game,Vector3 input,float dt)
        {
            Impact=Mathf.MoveTowards(Impact,0,dt*2);
            if(!Active || dt<=0) return;
            float height=Position.y;
            var q=game.Rotation;
            float power=game.EngineOn?game.Throttle:0;
            bool support=power>=.2f;
            if(input.y!=0 || !support) Guidance=0;
            if(!support || Clearance>=2.5f || input.y<0) lifting=false;
            // Off the mapped shelf the landing surface is open sea.
            if(!Offshore && (Position.x>22 || Position.x< -80 || Mathf.Abs(Position.z)>82)) Offshore=true;
            if(height>60 || Offshore) elevation=0;
            else if(game.weather.landscape.gameObject.activeInHierarchy)
            {
                var down=Quaternion.Inverse(q)*Vector3.down;
                var ray=new Ray(-down*5,down);
                int count=Physics.RaycastNonAlloc(ray,hits,70);
                float closest=70;
                for(int i=0;i<count;i++)
                {
                    var hit=hits[i];
                    if(hit.collider is not MeshCollider || hit.distance>=closest || hit.collider.name!="Tide pools") continue;
                    closest=hit.distance;
                    elevation=height+6.096f-hit.distance;
                }
            }
            float lever=input.y!=0?input.y:Guidance;
            if(lifting && lever==0) lever=1;
            var v=Velocity;
            // Low altitude controls are velocity commands with finite acceleration.
            // The high-altitude engine envelope expands as dynamic pressure falls.
            float h=Mathf.Max(0,height-elevation);
            float speed=Mathf.Min(4400,9+.42f*h);
            float maxAccel=Mathf.Min(650,10+h*.22f);
            float climb=lever*speed*power;
            if(lever<0)
            {
                float descent=Mathf.Min(3600,2.25f+.32f*h+power*14);
                if(Guidance<0) descent=Mathf.Min(descent,1.6f+h*.24f);
                climb=-descent;
            }
            Vector3 target=q*new Vector3(input.x,0,input.z)*(power*Mathf.Min(650,19+h*.06f));
            target.y+=climb;
            if(Guidance<0 && !Offshore && input.x==0 && input.z==0)
                target-=Vector3.ClampMagnitude(new Vector3(Position.x,0,Position.z)*.9f,8);
            float air=Mathf.Clamp01(1-height/6000);
            for(float left=dt;left>0;left-=1f/90)
            {
                float step=Mathf.Min(left,1f/90);
                if(support)
                {
                    var acceleration=Vector3.ClampMagnitude((target-v)*3.1f,maxAccel*(.7f+power));
                    v+=acceleration*step;
                }
                else v.y-=9.81f*step*(1-power*3);
                var relative=game.weather.Airflow.Wind-v;
                v+=relative*(Mathf.Min(.09f,relative.magnitude*.009f)*air*step);
            }
            Vector3 move=v*dt;
            if(!Offshore && height<120 && move.sqrMagnitude>1e-10f)
                Sweep(game,q,ref v,ref move);
            Vector3 p=Position+move;
            float floor=elevation-(game.GearDown && game.damage.LegsIntact>=3 || Offshore ? 0:.42f);
            float rate=Mathf.Max(0,-v.y);
            float skid=new Vector2(v.x,v.z).magnitude;
            var normal=Quaternion.Inverse(q)*Vector3.up;
            float bank=Vector3.Angle(normal,Vector3.up);
            ContactSpeed=Mathf.Sqrt(rate*rate+skid*skid*.36f)+(bank>20?Mathf.Min(11,bank*.14f):0);
            if(p.y<=floor && v.y<=0)
            {
                game.damage.Touchdown(ContactSpeed,normal,game.GearDown,Offshore);
                Impact=Mathf.Clamp01(rate/9);
                p.y=floor;
                v=Vector3.zero;
                Active=false;
                Guidance=0;
                lifting=false;
            }
            Position=p;
            Velocity=v;
            Clearance=Mathf.Max(0,p.y-floor);
        }

        void Sweep(Expedition game,Quaternion orientation,ref Vector3 velocity,ref Vector3 step)
        {
            var dir=Quaternion.Inverse(orientation)*step.normalized;
            float nearest=step.magnitude;
            int section=-1;
            RaycastHit contact=default;
            void SweepPart(Vector3 center,float radius,int id)
            {
                int n=Physics.SphereCastNonAlloc(center,radius,dir,hits,nearest+.025f);
                for(int j=0;j<n;j++)
                {
                    var h=hits[j];
                    if(h.collider is not MeshCollider || h.distance<=0 || h.distance>=nearest+.025f) continue;
                    if(h.collider.name=="Tide pools" && Vector3.Dot(orientation*h.normal,Vector3.up)>.83f) continue;
                    contact=h;
                    nearest=Mathf.Max(0,h.distance-.025f);
                    section=id;
                }
            }
            foreach(var b in Body) SweepPart(b,b.w,0);
            if(game.damage.DishIntact) SweepPart(new(0,3.54f,-2.73f),.57f,1);
            if(game.GearDown)
                for(int i=0;i<4;i++)
                    if(game.damage.LegIntact(i)) SweepPart(LandingGear.Feet[i]+Vector3.up*.28f,.37f,i+2);
            if(!contact.collider) return;
            Vector3 normal=orientation*contact.normal;
            float speed=-Vector3.Dot(velocity,normal);
            if(speed>1.8f && (Time.time>=nextImpact || section>0))
            {
                var point=contact.point-dir*nearest;
                float hardness=contact.collider.name=="Fractured basalt"?1.16f:contact.collider.name=="Tide pools"?.74f:1;
                game.damage.Contact(point,contact.normal,speed*hardness,section);
                nextImpact=Time.time+.22f;
                Impact=Mathf.Clamp01(speed/12);
            }
            step=step.normalized*nearest;
            velocity+=normal*Mathf.Max(0,1.23f*speed);
        }
    }
}
