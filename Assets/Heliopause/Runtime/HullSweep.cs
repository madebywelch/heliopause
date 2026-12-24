using UnityEngine;

namespace Heliopause
{
    // Sweep from the previous physics pose, including the arc described by each
    // end of the ship during a turn. The site moves only after this query.
    public sealed class HullSweep
    {
        readonly RaycastHit[] hits=new RaycastHit[64];
        readonly Collider[] contacts=new Collider[32];
        BoxCollider probe;
        float nextImpact;

        public float Resolve(Expedition game,Quaternion prior,ref Vector3 velocity,ref Vector3 move,float dt)
        {
            var inverse=Quaternion.Inverse(prior);
            var turn=inverse*game.Rotation;
            var translation=inverse*move;
            float angle=Quaternion.Angle(Quaternion.identity,turn);
            if(angle<.001f && translation.sqrMagnitude<1e-12f) return 0;
            int steps=Mathf.Max(1,Mathf.CeilToInt(angle/1.25f));
            float limit=1,closing=0;
            int part=-1;
            Vector3 point=default,normal=default;
            float hardness=1;
            if(!probe)
            {
                probe=new GameObject("Hull clearance probe").AddComponent<BoxCollider>();
                probe.enabled=false;
                probe.transform.SetParent(game.damage.transform,false);
            }

            void Check(Vector3 center,Vector3 size,int id)
            {
                Vector3 half=size*.5f;
                for(int i=0;i<steps && i/(float)steps<=limit;i++)
                {
                    float t=i/(float)steps;
                    var from=Quaternion.Slerp(Quaternion.identity,turn,t);
                    var to=Quaternion.Slerp(Quaternion.identity,turn,t+1f/steps);
                    var start=translation*t+from*center;
                    var delta=translation/steps+to*center-from*center;
                    float travel=delta.magnitude;
                    var way=delta.normalized;
                    bool Grade(Collider c,Vector3 n) => (c.name=="Tide pools" || c.name=="Ocean island")
                        && Vector3.Dot(prior*n,Vector3.up)>.74f;
                    void Hit(Collider c,float when,Vector3 p,Vector3 n,float speed)
                    {
                        if(when>limit || speed<=0 || Grade(c,n)) return;
                        limit=when;
                        part=id;
                        normal=n;
                        point=p;
                        closing=speed;
                        hardness=c.name=="Fractured basalt"?1.16f:c.name=="Tide pools"?.74f:1;
                    }
                    if(travel>.000001f)
                    {
                        int n=Physics.BoxCastNonAlloc(start,half,way,hits,from,travel+.018f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                        for(int j=0;j<n;j++)
                        {
                            var hit=hits[j];
                            if(hit.collider is not MeshCollider || hit.distance<=0) continue;
                            float fraction=Mathf.Clamp01((hit.distance-.018f)/travel);
                            Hit(hit.collider,t+fraction/steps,hit.point,hit.normal,-Vector3.Dot(delta,hit.normal)*steps/dt);
                        }
                    }
                    // Casts ignore initial overlaps and do not rotate the box.
                    // Test the end pose explicitly so even a pure roll is bounded.
                    int count=Physics.OverlapBoxNonAlloc(start+delta,half,contacts,to,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                    for(int j=0;j<count;j++)
                    {
                        if(contacts[j] is not MeshCollider mesh) continue;
                        probe.size=size;
                        if(!Physics.ComputePenetration(probe,start+delta,to,mesh,mesh.transform.position,mesh.transform.rotation,
                            out var outwards,out float depth) || depth<.0001f || Grade(mesh,outwards)) continue;
                        bool wasTouching=Physics.ComputePenetration(probe,start,from,mesh,mesh.transform.position,mesh.transform.rotation,
                            out _,out float previous);
                        float extra=depth-(wasTouching?previous:0);
                        if(extra<=.00001f) continue;
                        var n=Quaternion.Inverse(to)*outwards;
                        var p=start+delta-to*Vector3.Scale(half,new Vector3(Mathf.Sign(n.x),Mathf.Sign(n.y),Mathf.Sign(n.z)));
                        if(part<0 || limit>t+1f/steps) Hit(mesh,t,p,outwards,extra*steps/dt);
                    }
                }
            }

            Check(new(0,1.12f,-.8f),new(4.1f,3.48f,9.28f),0);
            Check(new(0,1.12f,-5.86f),new(4.04f,3.38f,2.86f),0);
            Check(new(0,1.05f,-7.62f),new(2.76f,2.34f,2.26f),0);
            Check(new(0,1.09f,4.61f),new(3.83f,3.12f,1.71f),0);
            Check(new(0,.77f,5.91f),new(3.36f,2.04f,1.12f),0);
            Check(new(0,.71f,6.68f),new(2.64f,1.43f,.86f),0);
            if(game.damage.DishIntact) Check(new(0,3.43f,-2.73f),new(1.4f,1,1.12f),1);
            if(game.GearDown)
                for(int i=0;i<4;i++)
                    if(game.damage.LegIntact(i)) Check(LandingGear.Feet[i]+Vector3.up*.24f,new(.55f,.52f,1.24f),i+2);
            if(part<0) return 0;

            var pose=Quaternion.Slerp(Quaternion.identity,turn,limit);
            if(closing>1.8f && (Time.time>=nextImpact || part>0))
            {
                var local=Quaternion.Inverse(pose);
                game.damage.Contact(local*(point-translation*limit),local*normal,closing*hardness,part);
                nextImpact=Time.time+.3f;
            }
            if(angle>.001f) game.StopTurn(prior*pose);
            move*=limit;
            var world=prior*normal;
            velocity-=world*(1.18f*Mathf.Min(0,Vector3.Dot(velocity,world)));
            return Mathf.Clamp01(closing/12);
        }
    }
}
