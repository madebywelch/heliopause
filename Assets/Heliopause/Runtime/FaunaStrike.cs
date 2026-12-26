using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // Keep identities for the session, but only a bounded set of local
        // poses. A herd's original patch can unload independently of a body.
        readonly HashSet<(int world,uint seed,uint id)> killed=new();
        readonly Remains[] remains=new Remains[Capacity];
        readonly Renderer[][] suspension=new Renderer[4][];
        double lastEast,lastNorth;
        float lastHeight;
        Quaternion lastInverse;
        bool tracked;

        internal struct Remains
        {
            public FaunaContact pose;
            public Vector2 slide;
            public Vector3 normal;
            public float ground,lift,rise,meat;
            public uint hunter;
        }

        public int DeathCount => killed.Count;
        public int CarcassCount { get; private set; }
        public ref readonly FaunaContact Carcass(int index)
        {
            if((uint)index>=(uint)CarcassCount) throw new System.ArgumentOutOfRangeException(nameof(index));
            return ref remains[index].pose;
        }
        bool WasKilled(uint id) => killed.Count!=0 && killed.Contains((world,seed,id));

        void StrikeAnimals(float dt)
        {
            for(int i=CarcassCount-1;i>=0;i--)
            {
                ref var body=ref remains[i];
                if(DistanceSq(body.pose.East-eyeX,body.pose.North-eyeZ)>(Range+8)*(Range+8))
                {
                    body=remains[--CarcassCount];
                    remains[CarcassCount]=default;
                }
                else Settle(ref body,dt);
            }

            // A landing may have stopped completely before this tick. Derive
            // the impact from the two physical poses, not final airspeed.
            if(tracked && game.Crew?.Visiting!=true)
            {
                var travel=-Relative(lastEast,lastNorth,lastHeight);
                float length=travel.sqrMagnitude;
                float angle=Quaternion.Angle(lastInverse,inverse);
                if(length>1e-8f || angle>.01f)
                {
                    for(int i=Count-1;i>=0;i--)
                    {
                        ref var a=ref animals[i];
                        var point=Relative(a.pose.East,a.pose.North,a.ground);
                        float nearest=length>0?Mathf.Clamp01(-Vector3.Dot(point,travel)/length):0;
                        if((point+travel*nearest).sqrMagnitude>12*12) continue;
                        var hit=Sweep(in a,point,travel,angle,dt);
                        if(hit.speed<.05f) continue;
                        var away=new Vector2(hit.normal.x,hit.normal.z).normalized;
                        if(away==Vector2.zero) away=Vector2.Dot(a.pose.Direction,Vector2.right)>=0?Vector2.right:Vector2.left;
                        if(hit.speed>=3.5f || hit.normal.y<-.55f && hit.speed>=2)
                            Collapse(i,away,hit,dt);
                        else
                        {
                            // A slow brush physically shoves the animal clear
                            // and alerts its family, even at idle throttle.
                            a.shove=away;
                            var step=away*(.035f+hit.speed*dt*(1-hit.time));
                            double x=a.pose.East+step.x,z=a.pose.North+step.y;
                            if(!Free(in a.pose,x,z,point.sqrMagnitude,out var y,out var up)) continue;
                            a.pose.East=x; a.pose.North=z; a.ground=y; a.slope=up;
                        }
                    }
                }
            }
            lastEast=east; lastNorth=north; lastHeight=height;
            lastInverse=inverse;
            tracked=game.Crew?.Visiting!=true;
        }

        struct Contact
        {
            public float speed,time;
            public Vector3 normal;
        }

        Contact Sweep(in Animal a,Vector3 point,Vector3 travel,float angle,float dt)
        {
            ref readonly var p=ref a.pose;
            var up=a.slope;
            var forward=Vector3.ProjectOnPlane(new Vector3(p.Direction.x,0,p.Direction.y),up).normalized;
            var right=Vector3.Cross(up,forward);
            bool low=p.BodyPlan==1;
            float rest=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.067f,1,p.Rest));
            float chest=p.Predator?.90f-.57f*rest-.18f*p.Vigilance:low?.75f-.535f*rest:.99f-.608f*rest;
            float alert=Mathf.Max(p.Alarm,p.Vigilance);
            float feed=p.Graze*(1-alert)*(1-rest);
            var neck=low?new Vector3(0,.807f,.643f):new Vector3(0,.84f,.42f);
            var muzzle=low?new Vector3(0,.85f,.942f):new Vector3(0,1.34f,1.13f);
            var head=neck+Quaternion.Euler((low?48:57)*feed-11*alert+17*rest,
                28*alert*p.Attention,0)*(muzzle-neck);
            head.y-=rest*(low?.535f:.608f);
            if(p.Predator)
                head=new Vector3(0,.88f-.44f*rest-.61f*feed-.18f*p.Vigilance,
                    1.39f+.2f*p.Pounce-.23f*feed);
            Contact result=default;
            // Trace torso, both shoulders and the articulated head through
            // the ship's frame. Subdivide turns to keep arc sag under 1 cm.
            int slices=Mathf.Max(1,Mathf.CeilToInt(angle/5));
            var from=lastInverse;
            for(int i=0;i<slices;i++)
            {
                var to=i+1==slices?inverse:Quaternion.Slerp(lastInverse,inverse,(i+1f)/slices);
                var start=from*(point+travel*(1f-i/(float)slices));
                var end=to*(point+travel*(1f-(i+1f)/slices));
                for(int j=0;j<4;j++)
                {
                    var arm=(j==3?right*head.x+up*head.y+forward*head.z:
                        up*chest+forward*(-.05f+(j-1)*.49f))*p.Scale;
                    float radius=(j==3?.18f:low?.245f:.355f)*p.Scale;
                    var origin=start+from*arm;
                    var step=end+to*arm-origin;
                    float distance=step.magnitude;
                    if(distance<.00001f) continue;
                    var ray=new Ray(origin,step/distance);
                    var part=Strike(ray,distance,radius);
                    float speed=part.speed*slices/dt;
                    if(speed<=result.speed) continue;
                    result.speed=speed;
                    result.time=(i+part.time)/slices;
                    result.normal=Quaternion.Inverse(Quaternion.Slerp(from,to,part.time))*part.normal;
                }
                from=to;
            }
            return result;
        }

        Contact Strike(Ray ray,float distance,float radius)
        {
            Contact best=default;
            foreach(var b in HullSweep.Hull) Cast(b);
            foreach(var b in HullSweep.Fairings) Cast(b);
            // Use the animated parts. A stowing, sheared or compressed foot
            // must not strike as though the gear were fully extended.
            for(int i=0;i<4;i++)
            {
                if(!game.damage.LegIntact(i)) continue;
                if(suspension[i]==null)
                {
                    var gear=game.damage.skin.GetComponent<LandingGear>();
                    if(!gear) continue;
                    suspension[i]=System.Array.ConvertAll(gear.Parts(i),part=>part.GetComponent<Renderer>());
                }
                foreach(var part in suspension[i])
                {
                    if(!part || !part.gameObject.activeInHierarchy) continue;
                    var b=part.bounds;
                    if(b.min.y<-.63f) Cast(b);
                }
            }
            return best;

            void Cast(Bounds b)
            {
                var broad=b;
                broad.Expand(2*radius);
                if(!broad.IntersectRay(ray,out float t) || t>distance) return;
                t=Mathf.Max(0,t);
                // The corners of an expanded box are outside the actual
                // sphere sweep. Advance toward the nearest feature instead.
                for(int i=0;i<5;i++)
                {
                    var center=ray.GetPoint(t);
                    var normal=center-b.ClosestPoint(center);
                    float length=normal.magnitude;
                    if(length<.00001f) return;
                    normal/=length;
                    float closing=-Vector3.Dot(normal,ray.direction);
                    if(closing<=.0001f) return;
                    if(length<=radius+.0005f)
                    {
                        if(closing*distance>best.speed)
                            best=new Contact{normal=normal,time=t/distance,speed=closing*distance};
                        return;
                    }
                    t+=(length-radius)/closing;
                    if(t>distance) return;
                }
            }
        }

        void Collapse(int index,Vector2 away,Contact hit,float dt,uint hunter=0)
        {
            ref var animal=ref animals[index];
            var p=animal.pose;
            var crew=game.Crew;
            var network=crew is {Active:true}?crew.Get<CrewMortality>():null;
            if(network?.Awaiting((world,seed,p.Id))==true) return;
            p.Dead=true;
            p.Clearance=float.PositiveInfinity;
            p.Scuffs=(Vector2[])p.Scuffs.Clone();
            float side=Mathf.Sqrt(Mathf.Max(0,1-hit.normal.y*hit.normal.y));
            var slide=away*(Mathf.Min(hit.speed*.61f,6.5f)*side)+p.Direction*(p.Speed*.18f);
            p.Impact=new Vector2(Vector2.Dot(slide,new Vector2(p.Direction.y,-p.Direction.x)),Vector2.Dot(slide,p.Direction));
            var body=new Remains{pose=p,ground=animal.ground,normal=animal.slope,slide=slide,
                // Limit the vertical impulse on low-gravity worlds so a
                // grazing strike cannot throw a body over the vehicle.
                rise=Mathf.Min(.28f*Orbit.GravityAt(animal.ground),.065f*hit.speed)*side};
            Settle(ref body,dt*(1-hit.time));
            if(hunter!=0)
            {
                body.hunter=hunter;
                body.meat=.64f+.34f*p.Scale;
            }
            network?.Report(world,seed,in body);
            // A guest can cross a streaming boundary while this is in flight.
            // Keep the animal live until the host commits its identity.
            if(crew is {Active:true,IsHost:false}) return;
            if(hunter!=0) PredationCount++;
            killed.Add((world,seed,p.Id));
            Detector.Forget(p.Id);
            game.Pack.Scanner.Forget(p.Id);
            if(CarcassCount==remains.Length)
                System.Array.Copy(remains,1,remains,0,--CarcassCount);
            remains[CarcassCount++]=body;
            Remove(index);
        }

        static void Settle(ref Remains body,float dt)
        {
            ref var p=ref body.pose;
            p.DeathTime=Mathf.Min(10,p.DeathTime+dt);
            if(body.lift>0 || body.rise>0)
            {
                float gravity=Orbit.GravityAt(body.ground);
                body.lift=Mathf.Max(0,body.lift+(body.rise-gravity*dt*.5f)*dt);
                body.rise-=gravity*dt;
            }
            if(body.slide.sqrMagnitude<.0004f) return;
            float drag=body.lift>0?2:7;
            float decay=Mathf.Exp(-drag*dt);
            var step=body.slide*((1-decay)/drag);
            double x=p.East+step.x,z=p.North+step.y;
            if(!TryFloor(x,z,out float y) || Mathf.Abs(y-body.ground)>.4f || OverlapsRock(x,z,.58f*p.Scale))
            {
                body.slide=default;
                return;
            }
            p.East=x; p.North=z; body.ground=y;
            body.slide*=decay;
            if(TryFloor(x-.45,z,out var left) && TryFloor(x+.45,z,out var right) &&
                TryFloor(x,z-.45,out var back) && TryFloor(x,z+.45,out var front))
                body.normal=new Vector3(left-right,.9f,back-front).normalized;
        }

        // Measure the room remaining above a trapped body in its own
        // support frame. A parked ship can be tilted on uneven terrain.
        static float Clearance(in FaunaContact p)
        {
            if(p.Position.sqrMagnitude>12*12) return float.PositiveInfinity;
            float nearest=float.PositiveInfinity;
            for(int i=-1;i<=1;i++)
            {
                var ray=new Ray(p.Position+p.Forward*(i*.58f*p.Scale),p.Normal);
                foreach(var b in HullSweep.Hull) Check(b,ray);
                foreach(var b in HullSweep.Fairings) Check(b,ray);
            }
            return nearest;

            void Check(Bounds bounds,Ray ray)
            {
                if(bounds.Contains(ray.origin)) nearest=.04f;
                else if(bounds.IntersectRay(ray,out float d))
                    nearest=Mathf.Min(nearest,Mathf.Max(.04f,d));
            }
        }

        void ShowCarcasses(bool draw,Vector3 camera,ref int detailed)
        {
            for(int i=0;i<CarcassCount;i++)
            {
                ref var body=ref remains[i];
                ref var p=ref body.pose;
                p.Position=inverse*Relative(p.East,p.North,body.ground+body.lift);
                p.Normal=inverse*body.normal;
                var forward=new Vector3(p.Direction.x,0,p.Direction.y);
                p.Forward=inverse*Vector3.ProjectOnPlane(forward,body.normal).normalized;
                // Retain deformation after the vehicle lifts off.
                p.Clearance=Mathf.Min(p.Clearance,Clearance(in p));
                if(!draw || (camera-p.Position).sqrMagnitude>Range*Range ||
                    !GeometryUtility.TestPlanesAABB(planes,new Bounds(p.Position+p.Normal*.55f,Vector3.one*4))) continue;
                bool near=(camera-p.Position).sqrMagnitude<54*54 && detailed<8;
                if(near) detailed++;
                models.Draw(in p,near);
                Rendered++;
            }
        }
    }
}
