using UnityEngine;

namespace Heliopause
{
    public sealed partial class CargoRamp
    {
        readonly Collider[] terrain=new Collider[48];
        readonly RaycastHit[] surfaces=new RaycastHit[24];

        bool Touching(float slope,bool soil=true)
        {
            var tilt=Quaternion.Euler(-90-slope,0,0);
            for(int i=4;i>=0;i--)
            {
                // The outer shell stays on the first panel. Nested treads
                // step down by 41 mm at each slide, including contact.
                float depth=i==0?.344f:.038f;
                var mid=Hinge+tilt*new Vector3(0,(PanelStart+PanelEnd)*.5f+i*Stroke,-i*Step-depth*.5f);
                if(Obstruction(mid,new(HalfSpan(i),(PanelEnd-PanelStart)*.5f,depth*.5f),tilt,soil)) return true;
            }
            return soil && Buried(tilt);
        }

        // The ground is a skin, not a solid. A slide wholly beneath it touches
        // nothing, so look for soil overhead along the treads.
        bool Buried(Quaternion tilt)
        {
            for(int i=1;i<=4;i++)
            {
                var tread=Hinge+tilt*new Vector3(0,Run*i*.25f,-i*Step);
                int count=Physics.RaycastNonAlloc(Root.TransformPoint(tread+Vector3.up*9),-Root.up,surfaces,9,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int j=0;j<count;j++) if(GroundBed.Terrain(surfaces[j].collider)) return true;
            }
            return false;
        }

        bool Obstruction(Vector3 center,Vector3 half,Quaternion rotation,bool soil=true)
        {
            int count=Physics.OverlapBoxNonAlloc(Root.TransformPoint(center),half,terrain,
                Root.rotation*rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(!terrain[i].transform.IsChildOf(Root) && (soil || !GroundBed.Terrain(terrain[i]))) return true;
            return count==terrain.Length;
        }

        bool Footing(Vector3 tip)
        {
            // A single high outcrop under the side of a slide can fool a
            // single centre ray. Require a walkable step off the toe too.
            var ray=new Ray(Root.TransformPoint(tip+Vector3.up*.12f),-Root.up);
            int count=Physics.RaycastNonAlloc(ray,surfaces,.33f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(surfaces[i].collider is MeshCollider && Vector3.Dot(Root.up,surfaces[i].normal)>.74f) return true;
            return false;
        }

        // False when the toe hangs or lands on ground too steep to step onto.
        internal bool Footed { get; private set; }

        // A wreck rests at any angle, and the crew must still get out. Only
        // something solid in the way stops the gate. Soil never does.
        internal bool Fit(out float slope,bool flight=false)
        {
            slope=0;
            Footed=false;
            Physics.SyncTransforms();
            // Clear the door arc, then the horizontal slide path before
            // lowering the whole assembly onto the first supporting triangle.
            if(Obstruction(Hinge+new Vector3(0,2.43f,-.54f),new(2,.66f,.47f),Quaternion.identity,false)
                || Obstruction(Hinge+new Vector3(0,.93f,-1.08f),new(2,1,1),Quaternion.identity,false)
                || Touching(0,false)) return false;
            // In flight the slides extend level with the deck. Only a
            // landed vessel can lower the toe until it touches terrain.
            if(flight) return true;
            // With the stern down in the soil the slides point uphill.
            float lower=Touching(0) ? Highest : 0, upper=Touching(0) ? 0 : Lowest;
            if(Touching(lower)) { slope=lower; return true; }
            if(!Touching(upper)) { slope=upper; return true; }
            for(int i=0;i<14;i++)
            {
                float test=(lower+upper)*.5f;
                if(Touching(test)) upper=test;
                else lower=test;
            }
            slope=lower;
            var toe=Hinge+Quaternion.Euler(-90-lower,0,0)*new Vector3(0,Run,-4*Step);
            Footed=Footing(toe) && Footing(toe+Vector3.back*.12f);
            return true;
        }
    }
}
