using System;
using UnityEngine;

namespace Heliopause
{
    // The ship stays at Unity's origin. Integrate a released strut on the
    // planet's terrain grid and convert to the current deck frame only to draw.
    sealed class ShearedGear : IDisposable
    {
        readonly int world=OceanWorld.World;
        readonly Transform root;
        readonly Bounds[] sections;
        double east,north;
        float height;
        Vector3 velocity,spin;
        Quaternion rotation;
        bool justReleased;

        internal ShearedGear(Expedition game,Transform[] parts,Vector3 impulse,bool airborne)
        {
            root=new GameObject("Sheared "+parts[0].name).transform;
            sections=new Bounds[parts.Length];
            for(int i=0;i<parts.Length;i++)
                sections[i]=parts[i].GetComponent<MeshRenderer>().bounds;
            var bounds=sections[0];
            for(int i=1;i<sections.Length;i++) bounds.Encapsulate(sections[i]);
            var center=bounds.center;
            root.position=center;
            for(int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                var source=part.GetComponent<MeshRenderer>();
                sections[i].center-=center;
                // Copy only the visible geometry. A collider in the stationary
                // cabin frame would become an invisible step for the pilot.
                var copy=new GameObject(part.name);
                copy.transform.SetParent(root,false);
                copy.transform.SetPositionAndRotation(part.position,part.rotation);
                copy.transform.localScale=part.lossyScale;
                copy.AddComponent<MeshFilter>().sharedMesh=part.GetComponent<MeshFilter>().sharedMesh;
                var renderer=copy.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=game.damage.Finishes(source);
                renderer.enabled=source.enabled;
            }
            rotation=game.Rotation;
            var offset=rotation*center;
            east=game.Latitude*OceanWorld.Radius+offset.x;
            north=game.SurfaceAngle*OceanWorld.Radius+offset.z;
            height=game.Local.Position.y+offset.y;
            float side=Mathf.Sign(center.x);
            velocity=game.Local.Velocity+Vector3.Cross(game.Local.AngularVelocity,offset);
            velocity+=rotation*(impulse*2.4f+Vector3.right*(side*3.5f));
            spin=game.Local.AngularVelocity+rotation*new Vector3(2.4f,-side,3*side);
            // Air loads are evaluated after the ship has finished its step.
            justReleased=airborne;
        }

        internal bool Advance(Expedition game,float dt)
        {
            if(!game || world!=OceanWorld.World || game.InOrbit || game.Route.Active) return false;
            if(!justReleased && dt>0 && float.IsFinite(dt))
                for(float left=dt;left>0;left-=1f/60)
                    Step(game.weather.Airflow.Wind,Mathf.Min(left,1f/60));
            justReleased=false;

            double dz=Math.IEEERemainder(north-game.SurfaceAngle*OceanWorld.Radius,2*Math.PI*OceanWorld.Radius);
            var delta=new Vector3((float)(east-game.Latitude*OceanWorld.Radius),
                height-game.Local.Position.y,(float)dz);
            if(!(delta.sqrMagnitude<OceanWorld.LocalRange*OceanWorld.LocalRange) || height< -10) return false;
            var inverse=Quaternion.Inverse(game.Rotation);
            root.SetPositionAndRotation(inverse*delta,inverse*rotation);
            return true;
        }

        void Step(Vector3 wind,float dt)
        {
            if(velocity==Vector3.zero && spin==Vector3.zero) return;
            // Quadratic drag on a tumbling 43 kg assembly, effective CdA 0.55 m².
            var relative=velocity-wind;
            float drag=.5f*1.225f*.55f/43*Squall.DensityAt(height)*relative.magnitude*dt;
            velocity-=relative*(drag/(1+drag));
            velocity+=Orbit.Pull(east/OceanWorld.Radius,north/OceanWorld.Radius,height)*dt;
            east+=velocity.x*dt;
            north+=velocity.z*dt;
            height+=velocity.y*dt;
            if(spin.sqrMagnitude>0)
                rotation=Quaternion.AngleAxis(spin.magnitude*Mathf.Rad2Deg*dt,spin)*rotation;
            if(height-OceanWorld.Shoulder(east,north)>OceanWorld.LocalRange || !OceanWorld.TryGround(east,north,out float floor)) return;

            // Project each rigid section onto local up so a side or the end
            // of the shock can come to rest as the strut rolls.
            var up=Quaternion.Inverse(rotation)*Vector3.up;
            var extent=new Vector3(Mathf.Abs(up.x),Mathf.Abs(up.y),Mathf.Abs(up.z));
            float bottom=float.PositiveInfinity;
            foreach(var b in sections)
                bottom=Mathf.Min(bottom,Vector3.Dot(up,b.center)-Vector3.Dot(extent,b.extents));
            if(height+bottom>floor) return;
            height=floor-bottom;
            velocity.y=Mathf.Max(0,velocity.y);
            velocity=Vector3.MoveTowards(velocity,Vector3.zero,12*dt);
            spin=Vector3.MoveTowards(spin,Vector3.zero,10*dt);
        }

        public void Dispose()
        {
            if(!root) return;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
