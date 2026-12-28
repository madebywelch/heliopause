using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // One blind of a hull with a plan. The bar slides along the wall and the cloth
    // hangs on it, so its weave travels with the bar and is taken up at the roll.
    sealed class RollerBlind : MonoBehaviour
    {
        // How far the bar stays below the axle, and the full stroke in about a second.
        const float Roll=.04f, Speed=1.1f, Push=6;

        readonly List<(Mesh mesh,Vector3[] rest)> sheets=new();
        ShipRig rig;
        ShipPlan.Body bar, cloth;
        BoxCollider reach;
        float length, up, speed, drawn;
        int known;
        bool lifting, held=true;

        // One bit that every pull flips, for the crew's requests. The way it goes
        // follows from where the blind is.
        internal bool Pulls {get;private set;}
        // 0 is rolled up, 1 is drawn all the way down.
        internal float Progress {get;private set;}
        internal bool Moving => !held;
        internal BoxCollider Reach => reach;
        internal string Prompt => Moving ? "Stop the blind" : Rises ? "Roll the blind up" : "Pull the blind down";
        // At an end there is one way to go. Anywhere between it turns back.
        bool Rises => Progress>.99f || Progress>.01f && !lifting;

        internal static List<RollerBlind> Fit(ShipRig rig)
        {
            var found=new List<RollerBlind>();
            foreach(var body in rig.Plan.bodies)
            {
                if(body.role!="blind") continue;
                var cloth=Array.Find(rig.Plan.bodies,b=>b.role=="cloth" && b.toward==body.name);
                if(cloth==null) throw new InvalidOperationException("No cloth on "+body.name);
                var blind=rig.Body(cloth.name).gameObject.AddComponent<RollerBlind>();
                (blind.rig,blind.bar,blind.cloth)=(rig,body,cloth);
                blind.length=(cloth.point-cloth.pivot).magnitude;
                blind.up=Roll-blind.length;
                blind.Progress=blind.up/(blind.up-body.max);
                found.Add(blind);
            }
            return found;
        }

        // Something to aim at, from the roll down to the bar. It stops nobody.
        internal void Offer(float width)
        {
            reach=new GameObject(bar.name+" front").AddComponent<BoxCollider>();
            reach.isTrigger=true;
            reach.transform.SetParent(rig.Body(bar.parent),false);
            reach.transform.SetLocalPositionAndRotation(cloth.pivot,Quaternion.FromToRotation(Vector3.down,bar.axis));
            reach.size=new(.08f,0,width);
            Shape();
        }

        void Shape()
        {
            if(!reach) return;
            float tall=length+drawn+.06f;
            reach.center=new(0,.03f-.5f*tall,0);
            reach.size=new(reach.size.x,tall,reach.size.z);
        }

        internal void Pull()
        {
            Pulls=!Pulls;
            if(held) lifting=Rises;
            held=!held;
        }

        internal void Tick(float dt)
        {
            if(held && speed==0) return;
            float way=lifting ? Progress : 1-Progress;
            float want=held ? 0 : (lifting ? -1 : 1)*Mathf.Min(Speed,Mathf.Sqrt(2*Push*way));
            speed=Mathf.MoveTowards(speed,want,Push*dt);
            float next=Mathf.Clamp01(Progress+speed*dt);
            if(!held && (lifting ? next : 1-next)<.004f)
            {
                next=lifting ? 0 : 1;
                held=true;
                speed=0;
            }
            Pose(next);
        }

        // What a save or the captain of this ship says. A crew hears each pull.
        internal bool Follow(bool pulls,float progress,bool boarding)
        {
            bool pulled=!boarding && Pulls!=pulls;
            Pulls=pulls;
            speed=0;
            held=boarding || Mathf.Abs(progress-Progress)<.005f;
            if(boarding) lifting=false;
            else if(!held) lifting=progress<Progress;
            if(progress!=Progress) Pose(boarding ? progress : Mathf.MoveTowards(Progress,progress,Time.deltaTime*Speed));
            return pulled;
        }

        internal void Pose(float progress)
        {
            Gather();
            if(progress==Progress) return;
            Progress=progress;
            drawn=Mathf.Lerp(up,bar.max,progress);
            rig.Slide(bar.name,drawn);
            transform.localPosition=bar.axis*drawn;
            foreach(var (mesh,rest) in sheets) Hem(mesh,rest);
            Shape();
        }

        // Another level of the ship hangs its own cloth here when it is first drawn.
        void Gather()
        {
            if(known==transform.childCount) return;
            for(;known<transform.childCount;known++)
            {
                if(!transform.GetChild(known).TryGetComponent<MeshFilter>(out var filter)) continue;
                var mesh=Instantiate(filter.sharedMesh);
                filter.sharedMesh=mesh;
                var rest=mesh.vertices;
                sheets.Add((mesh,rest));
                Hem(mesh,rest);
            }
        }

        void Hem(Mesh mesh,Vector3[] rest)
        {
            var points=(Vector3[])rest.Clone();
            for(int i=0;i<points.Length;i++)
                if(Vector3.Dot(points[i]-cloth.pivot,bar.axis)<.5f*length) points[i]-=bar.axis*drawn;
            mesh.vertices=points;
            mesh.RecalculateBounds();
        }

        void OnDestroy()
        {
            foreach(var (mesh,_) in sheets) if(mesh) Destroy(mesh);
        }
    }
}
