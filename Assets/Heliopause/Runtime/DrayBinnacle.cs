using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The model has the two pairs of screens of the hauler down by the sill,
    // below the view from the chair. Here each pair comes up beside the window
    // between the boots: glass, housing and the arm that carries it, in every
    // level of the model and in the plan that the live pages are mounted by.
    internal sealed class DrayBinnacle
    {
        // Where the inner screen of a pair stands, seen from the chair with the
        // head at rest: to the side, down, and metres from the eye.
        const float Across=.60f, Below=.31f, Reach=.875f;
        const float Tube=.02f, Bend=.04f;

        readonly struct Pose
        {
            readonly Vector3 at;
            internal readonly Quaternion Turn;
            internal Pose(Vector3 at,Quaternion turn) => (this.at,Turn)=(at,turn);
            internal Vector3 Out(Vector3 local) => at+Turn*local;
            internal Vector3 In(Vector3 point) => Quaternion.Inverse(Turn)*(point-at);
        }

        sealed class Pair
        {
            internal Pose Old, New;
            // The middle of the arm, bend for bend, before and after.
            internal Vector3[] Before, After;
            internal Quaternion[] Turn;
            internal Vector3 Place(Vector3 p) => New.Out(Old.In(p));
        }

        readonly Pair[] pairs=new Pair[2];

        internal DrayBinnacle(ShipPlan plan,Vector3 eye)
        {
            for(int i=0;i<2;i++)
            {
                string side=i==0 ? "port" : "starboard";
                ShipPlan.Screen Glass(int n) => plan.Find(plan.screens,s=>s.name==$"Screen {side} {n}",$"Screen {side} {n}");
                var (inner,outer)=i==0 ? (Glass(2),Glass(1)) : (Glass(1),Glass(2));
                var pair=pairs[i]=new Pair();
                var middle=(inner.center+outer.center)*.5f;
                pair.Old=new(middle,Quaternion.LookRotation(-inner.normal,inner.up));
                var offset=pair.Old.In(inner.center);
                var goal=eye+Quaternion.Euler(KestrelHelm.Pitch,0,0)*new Vector3(i==0 ? -Across : Across,-Below,1).normalized*Reach;
                // The pair faces the eye as a whole, and its inner screen is at the goal.
                var turn=Quaternion.identity;
                middle=goal;
                for(int n=0;n<12;n++)
                {
                    turn=Quaternion.LookRotation(middle-eye,Vector3.up);
                    middle=goal-turn*offset;
                }
                pair.New=new(middle,turn);
                // Out of the back of the housing, then down into the console.
                float way=i==0 ? -1 : 1;
                Vector3 back=new(0,-.102f,.0645f), foot=new(way*.70f,1.78f,14.885f), rise=foot+.06f*Vector3.forward;
                pair.Before=Fillet(pair.Old.Out(back),pair.Old.Out(back+.06f*Vector3.forward),rise,foot);
                pair.After=Fillet(pair.New.Out(back),pair.New.Out(back+.06f*Vector3.forward),rise,foot);
                pair.Turn=Follow(pair.Before,pair.After,pair.New.Turn*Quaternion.Inverse(pair.Old.Turn));
                foreach(var glass in new[]{inner,outer})
                {
                    glass.center=pair.Place(glass.center);
                    var by=pair.New.Turn*Quaternion.Inverse(pair.Old.Turn);
                    (glass.right,glass.up,glass.normal)=(by*glass.right,by*glass.up,by*glass.normal);
                }
            }
        }

        // The same arcs that the model builder bends its pipes in.
        static Vector3[] Fillet(params Vector3[] corners)
        {
            const int steps=8;
            var path=new List<Vector3>{ corners[0] };
            for(int i=1;i<corners.Length-1;i++)
            {
                Vector3 a=corners[i-1]-corners[i], c=corners[i+1]-corners[i];
                float half=Vector3.Angle(a,c)*.5f*Mathf.Deg2Rad;
                float cut=Mathf.Min(Bend/Mathf.Max(1e-4f,Mathf.Tan(half)),Mathf.Min(a.magnitude,c.magnitude)*.49f);
                a.Normalize();
                c.Normalize();
                var hub=corners[i]+(a+c).normalized*(cut/Mathf.Cos(half));
                Vector3 from=corners[i]+a*cut-hub, to=corners[i]+c*cut-hub;
                for(int n=0;n<=steps;n++) path.Add(hub+Vector3.Slerp(from,to,n/(float)steps));
            }
            path.Add(corners[^1]);
            return path.ToArray();
        }

        static Vector3 Along(Vector3[] path,int i) => (path[Mathf.Min(i+1,path.Length-1)]-path[Mathf.Max(i-1,0)]).normalized;

        // How far each spot of the arm turns, without a twist from one to the next.
        static Quaternion[] Follow(Vector3[] before,Vector3[] after,Quaternion first)
        {
            var turns=new Quaternion[before.Length];
            for(int i=0;i<turns.Length;i++)
            {
                turns[i]=Quaternion.FromToRotation(first*Along(before,i),Along(after,i))*first;
                first=turns[i];
            }
            return turns;
        }

        // Position and normal of every corner of a mesh of the cab, in turn. Any
        // thread may do it.
        internal void Move(Span<Vector3> corners)
        {
            foreach(var pair in pairs)
            {
                var by=pair.New.Turn*Quaternion.Inverse(pair.Old.Turn);
                for(int i=0;i<corners.Length;i+=2)
                {
                    var p=pair.Old.In(corners[i]);
                    // The whole arm is within a forearm of the housing.
                    if(p.sqrMagnitude>.2f) continue;
                    if(Housing(p))
                    {
                        corners[i]=pair.New.Out(p);
                        corners[i+1]=by*corners[i+1];
                    }
                    else Carry(pair,ref corners[i],ref corners[i+1]);
                }
            }
        }

        // The frames of the two screens, and the plate behind them. A corner of
        // the console comes within a finger of it and stays where it is.
        static bool Housing(Vector3 p) => p.z<.012f ? p.z>-.03f && Mathf.Abs(p.x)<.2745f && Mathf.Abs(p.y)<.1305f :
            p.z<.0635f && Mathf.Abs(p.x)<.2785f && p.y>-.171f && p.y<.1355f;

        static void Carry(Pair pair,ref Vector3 point,ref Vector3 normal)
        {
            float nearest=Tube*1.12f;
            int link=-1;
            float share=0;
            for(int i=0;i<pair.Before.Length-1;i++)
            {
                Vector3 a=pair.Before[i], d=pair.Before[i+1]-a;
                float t=Mathf.Clamp01(Vector3.Dot(point-a,d)/d.sqrMagnitude), away=(point-a-d*t).magnitude;
                if(away<nearest) (nearest,link,share)=(away,i,t);
            }
            if(link<0) return;
            var by=Quaternion.Slerp(pair.Turn[link],pair.Turn[link+1],share);
            point=Vector3.Lerp(pair.After[link],pair.After[link+1],share)+by*(point-Vector3.Lerp(pair.Before[link],pair.Before[link+1],share));
            normal=by*normal;
        }
    }
}
