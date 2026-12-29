using UnityEngine;

namespace Heliopause
{
    // A standing trunk has no place inside a hull. The sweep meets a tree from
    // outside and lets a slow blow bend it. Whatever its tapered tip slides past is
    // no longer in the way of a box cast, so she settled round it and it stood
    // between frame and engine arms. This looks at the ship as she is, on her way
    // down, parked, or loaded from a save.
    sealed class HullTimber
    {
        const float Deep=.05f;
        // A stem yields at once above 6 m/s, see FloraTrunk.Strike.
        const float Snap=6.2f;
        const int Ways=24;
        // How far a log may slide, in metres.
        static readonly float[] Slides={.9f,1.5f,2.2f,3};
        Collider[] near=new Collider[256];
        BoxCollider probe;
        LandingGear gear;
        Renderer[][] legs;
        float delay;

        // Colliders lie in the frame of the hull, as it stood when the step began.
        internal void Clear(Expedition game,Quaternion pose,float dt)
        {
            if(game.InOrbit || game.Crew is { Visiting:true } || (delay-=dt)>0) return;
            delay=game.Local.Active ? .1f : .5f;
            Physics.SyncTransforms();
            int count;
            while((count=Physics.OverlapSphereNonAlloc(Vector3.zero,Fleet.Active.Reach,near,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==near.Length)
                near=new Collider[2*count];
            var up=Quaternion.Inverse(pose)*Vector3.up;
            for(int i=0;i<count;i++)
            {
                if(near[i] is not MeshCollider || !near[i].TryGetComponent<FloraTrunk>(out var trunk)) continue;
                // What lies on the ground carries her like a boulder.
                if(Vector3.Dot(trunk.transform.up,up)<.7f || !Within(game,trunk)) continue;
                Lay(game,trunk,pose);
            }
        }

        // Hit at the root, it slides before it lies down. The harder, the farther, so
        // one that stood where a shoe comes down gets out from under it.
        internal void Lay(Expedition game,FloraTrunk trunk,Quaternion pose)
        {
            var way=Clearest(trunk,Quaternion.Inverse(pose)*Vector3.up,out float run);
            // The slide that FloraField.Fell makes of a blow at the root, turned round.
            float blow=(1+trunk.MassRatio)*Mathf.Sqrt(3*Orbit.GravityAt(game.Altitude)*run)/.88f;
            trunk.Strike(-way,Mathf.Max(Snap,blow),trunk.transform.position,Vector3.zero);
        }

        bool Within(Expedition game,FloraTrunk trunk)
        {
            if(!probe)
            {
                probe=new GameObject("Hull timber probe").AddComponent<BoxCollider>();
                probe.enabled=false;
                probe.transform.SetParent(game.damage.transform,false);
                gear=game.damage.skin.GetComponent<LandingGear>();
                legs=new Renderer[4][];
                for(int i=0;i<4;i++) legs[i]=System.Array.ConvertAll(gear.Parts(i),part=>part.GetComponent<Renderer>());
            }
            bool inside=false;
            void Check(Bounds box)
            {
                if(inside || !box.Intersects(trunk.shape.bounds)) return;
                probe.size=box.size;
                inside=HullSweep.Inside(probe,box.center,Quaternion.identity,trunk.shape,out _,out float depth) && depth>Deep;
            }
            foreach(var box in HullSweep.Hull) Check(box);
            foreach(var box in HullSweep.Fairings) Check(box);
            for(int i=0;i<4;i++)
            {
                if(!game.damage.LegIntact(i)) continue;
                foreach(var part in legs[i])
                    if(part.enabled && part.gameObject.activeInHierarchy) Check(part.bounds);
            }
            return inside;
        }

        // Where the log will lie clear of her shoes and of the low parts of her hull,
        // once she stands. Away from her middle when nothing else decides.
        static Vector3 Clearest(FloraTrunk trunk,Vector3 up,out float run)
        {
            var root=trunk.transform.position;
            float length=trunk.shape.sharedMesh.bounds.size.y*trunk.transform.localScale.y;
            float ground=LandingGear.Feet[0].y;
            var shoe=Fleet.Active.Shoe.Half;
            float clear=Mathf.Max(shoe.x,shoe.y)+.35f;
            bool OnShoe(Vector3 p)
            {
                foreach(var foot in LandingGear.Feet)
                    if((p.x-foot.x)*(p.x-foot.x)+(p.z-foot.z)*(p.z-foot.z)<clear*clear) return true;
                return false;
            }
            run=Slides[0];
            var outward=Vector3.ProjectOnPlane(root,up).normalized;
            var best=Vector3.forward;
            float least=float.PositiveInfinity;
            foreach(float slide in Slides)
            for(int k=0;k<Ways;k++)
            {
                var way=Vector3.ProjectOnPlane(Quaternion.Euler(0,k*360f/Ways,0)*Vector3.forward,up).normalized;
                float cost=.4f*slide-.5f*Vector3.Dot(way,outward);
                for(float s=0;s<=length;s+=.5f)
                {
                    var p=root+way*(slide+s);
                    p.y=ground+.3f;
                    if(OnShoe(p)) cost+=4;
                    foreach(var box in HullSweep.Hull) if(box.SqrDistance(p)<.09f) { cost+=1; break; }
                }
                if(cost<least) (least,best,run)=(cost,way,slide);
            }
            return best;
        }
    }
}
