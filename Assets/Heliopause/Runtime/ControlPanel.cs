using System;
using UnityEngine;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // The one control for ramps and doors on every ship: a flat steel unit with a
    // button and a lamp above it, screwed to the frame beside the opening on both
    // faces of its wall. The lamp tells the state, so nothing is written on it.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    sealed class ControlPanel
    {
        const int Shut=6, Moving=9, Open=11;
        // The solid of a wall may stand a hand's breadth before its drawn face, so
        // the pads reach out as far as that.
        const float Reach=.11f;
        internal const float Front=Reach+.02f;
        // One mesh for all of them. FreightCase owns the paint and ends both together.
        static Stamp unit=default, lens=default;
        readonly Transform frame;
        readonly ShipPlan.Panel[] places;
        readonly MeshRenderer[] lamps;
        readonly BoxCollider[] pads;
        int shown=-1;

        internal ControlPanel(Transform frame,ShipPlan.Panel[] places,bool solid=true)
        {
            this.frame=frame;
            this.places=places;
            if(!unit.Mesh) Cast();
            lamps=new MeshRenderer[places.Length];
            pads=new BoxCollider[solid ? places.Length : 0];
            for(int i=0;i<places.Length;i++)
            {
                // The front looks along -Z, as on every stamp.
                var body=unit.Instance(frame);
                body.SetLocalPositionAndRotation(places[i].position,Quaternion.LookRotation(-places[i].normal));
                var lamp=lens.Instance(body);
                lamps[i]=lamp.GetComponent<MeshRenderer>();
                var near=body.gameObject.AddComponent<LODGroup>();
                near.SetLODs(new[]{ new LOD(.008f,new Renderer[]{ body.GetComponent<MeshRenderer>(),lamps[i] }) });
                near.RecalculateBounds();
                if(!solid) continue;
                // A little larger than the plate, or it takes a steady hand from a walk.
                pads[i]=body.gameObject.AddComponent<BoxCollider>();
                (pads[i].center,pads[i].size)=(new(0,0,-Reach*.5f),new(.19f,.25f,Reach));
            }
        }

        static void Cast()
        {
            var c=new FreightCasting();
            c.Body(Alloy,new(0,0,-9),126,190,18,16,4);
            c.Body(Ink,new(0,0,-18),104,168,4,11,1);
            c.Body(Steel,new(0,-26,-22),82,82,8,41,2);
            c.Body(Lock,new(0,-26,-28),64,64,14,32,4);
            c.Body(Steel,new(0,56,-20),72,24,4,8,1);
            for(int x=-1;x<=1;x+=2)
                for(int y=-1;y<=1;y+=2) c.Body(Steel,new(x*52,y*84,-19),9,9,4,4.5f,1);
            unit=new Stamp("Control panel",c);
            c=new FreightCasting();
            c.Body(Shut,new(0,56,-23),60,13,4,5,1);
            lens=new Stamp("Control panel lamp",c);
        }

        internal static void Dispose()
        {
            unit.Dispose();
            lens.Dispose();
            unit=lens=default;
        }

        internal bool Owns(Collider hit) => Array.IndexOf(pads,hit)>=0;

        // For whoever stands before one of them and looks at it.
        internal bool Aim(Ray ray,float reach)
        {
            foreach(var place in places)
            {
                var way=frame.TransformDirection(place.normal);
                var to=frame.TransformPoint(place.position)+way*Front-ray.origin;
                float along=Vector3.Dot(to,ray.direction);
                if(to.sqrMagnitude>reach*reach || along<=0 || Vector3.Dot(to,way)>=0 || (to-ray.direction*along).sqrMagnitude>.18f*.18f) continue;
                if(!Physics.Raycast(ray.origin,to.normalized,to.magnitude-.02f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        // From 0, shut, to 1, open.
        internal void Show(float stroke)
        {
            int next=stroke<=0 ? Shut : stroke>=1 ? Open : Moving;
            if(next==shown) return;
            shown=next;
            foreach(var lamp in lamps) lamp.sharedMaterial=Palette[next];
        }
    }
}
