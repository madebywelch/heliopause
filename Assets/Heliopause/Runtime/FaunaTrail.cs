using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // Resolve short detours in metres, never in the rotating ship frame.
        // A retained route belongs to the animal; scratch search space is
        // shared and has a fixed per-frame expansion budget.
        const int Reach=5, Fine=14, Width=Fine*2+1, Cells=Width*Width, Center=Cells/2;
        const float Step=1.1f;
        readonly int[] queue=new int[Cells],parent=new int[Cells],depth=new int[Cells];
        int searches;

        sealed class Trail
        {
            public readonly Vector2[] points=new Vector2[Cells];
            public double east,north;
            public Vector2 desired;
            public int count;
            public float retry,check,tolerance;
            public bool alarm,pivot;
            public float avoid;
            public Vector2 block;
            public double originX,originZ;
            public float duration;
            public int attempt;

            // Measure net displacement, not footsteps. A runner can travel
            // several metres while circling the same pair of obstacles.
            public void Progress(in FaunaContact p,float dt)
            {
                if(!p.Running && !p.Regrouping) { duration=0; attempt=0; return; }
                if(duration==0 || DistanceSq(p.East-originX,p.North-originZ)>2.25f)
                {
                    originX=p.East;
                    originZ=p.North;
                    duration=0;
                    attempt=0;
                }
                duration+=dt;
                if(duration<(p.Running?1.55f:2.4f)) return;
                duration=.001f;
                attempt++;
                Clear();
            }

            public void Clear()
            {
                count=0;
                retry=check=avoid=0;
                pivot=false;
            }
        }

        bool Passage(in FaunaContact p,Vector2 step,float clearance)
        {
            return Free(in p,p.East+step.x,p.North+step.y,clearance,out _,out _);
        }

        bool Plan(in FaunaContact p,Trail trail,Vector2 goal,float clearance)
        {
            Vector2 ahead=goal.normalized,side=new(ahead.y,-ahead.x);
            if((p.Id&1)!=0) side=-side;
            // Change the grid orientation and spacing after a failed escape.
            // A narrow, diagonal gap can lie between all eight first edges.
            bool escape=trail.attempt>0;
            float stride=Step;
            int radius=escape?Fine:Reach;
            if(escape)
            {
                float turn=(trail.attempt-1)*Mathf.PI*.125f;
                ahead=Bearing(turn);
                side=new Vector2(ahead.y,-ahead.x);
                stride=.24f;
            }
            Vector2 Point(int i) => ((i%Width-Fine)*side+(i/Width-Fine)*ahead)*stride;
            Array.Clear(parent,0,Cells);
            queue[0]=Center;
            int count=1,best=Center;
            parent[Center]=-1;
            depth[Center]=0;
            float score=float.MaxValue;
            // The assigned formation slot itself may lie inside a rock.
            // Route toward the herd and reassess spacing after each step.
            Vector2 target=p.Regrouping?goal.normalized*(Reach*Step):
                Vector2.ClampMagnitude(goal,Reach*Step);
            for(int head=0;head<count;head++)
            {
                int from=queue[head];
                for(int r=1;r>=-1;r--)
                for(int k=0;k<3;k++)
                {
                    int c=k==0?0:k==1?1:-1;
                    int x=from%Width+c,z=from/Width+r;
                    if(Math.Abs(x-Fine)>radius || Math.Abs(z-Fine)>radius) continue;
                    int i=z*Width+x;
                    if(parent[i]!=0) continue;
                    var point=Point(i);
                    if(from==Center && trail.avoid>0 && Vector2.Dot(point.normalized,trail.block)>.88f) continue;
                    if(!Passage(in p,point,clearance))
                    {
                        parent[i]=-1;
                        continue;
                    }
                    // A clear destination alone cannot prove a clear crossing.
                    if(from==Center && !Passage(in p,point*.08f,clearance)) continue;
                    if(!Passage(in p,(Point(from)+point)*.5f,clearance)) continue;
                    parent[i]=from+1;
                    depth[i]=depth[from]+1;
                    queue[count++]=i;
                    // Fleeing laterally still increases separation when a
                    // cliff blocks the shortest escape directly ahead.
                    float cost=(point-target).sqrMagnitude+.24f*depth[i];
                    bool boundary=Math.Abs(x-Fine)==radius || Math.Abs(z-Fine)==radius;
                    if(escape)
                        cost=.12f*depth[i]-point.sqrMagnitude-.4f*Vector2.Dot(point,target)-(boundary?45:0);
                    else if(trail.alarm)
                    {
                        cost-=.88f*point.sqrMagnitude;
                        // A cul-de-sac may demand moving away from the goal
                        // before the animal can open distance from a threat.
                        if(boundary) cost-=130;
                    }
                    if(cost>=score) continue;
                    score=cost;
                    best=i;
                }
            }
            if(best==Center || !escape && !trail.alarm && score>=target.sqrMagnitude) return false;
            trail.pivot=true;
            trail.tolerance=escape?.008f:.18f;
            trail.east=p.East;
            trail.north=p.North;
            trail.desired=goal.normalized;
            trail.count=0;
            for(int i=best;i!=Center;i=parent[i]-1) trail.points[trail.count++]=Point(i);
            Detours++;
            return true;
        }

        Vector2 Navigate(ref Animal a,Vector2 goal,float dt,float clearance)
        {
            var trail=a.trail;
            ref var p=ref a.pose;
            trail.Progress(in p,dt);
            if(trail.alarm!=a.member.Running || goal.sqrMagnitude<.001f ||
                trail.count>0 && trail.attempt==0 && Vector2.Dot(trail.desired,goal)<0)
                trail.Clear();
            trail.alarm=a.member.Running;
            if(goal.sqrMagnitude<.001f) return Vector2.zero;
            trail.avoid-=dt;
            if((trail.retry-=dt)>0) return Vector2.zero;
            if(trail.count==0)
            {
                if((trail.check-=dt)>0) return goal;
                trail.check=.20f;
                float distance=Mathf.Min(goal.magnitude,1.5f+.32f*p.Speed);
                bool open=trail.attempt==0 && trail.avoid<=0 && Passage(in p,goal.normalized*.08f,clearance);
                for(float d=distance;open && d>.05f;d-=.85f)
                {
                    if(Passage(in p,goal.normalized*d,clearance)) continue;
                    open=false;
                    break;
                }
                if(open) return goal;
                if(searches==0)
                {
                    trail.check=0;
                    return Vector2.zero;
                }
                searches--;
                if(!Plan(in p,trail,goal,clearance))
                {
                    trail.retry=.32f;
                    if(!trail.alarm) a.forage.Reject();
                    return Vector2.zero;
                }
            }
            var delta=new Vector2((float)(p.East-trail.east),(float)(p.North-trail.north));
            while(trail.count>0)
            {
                var step=trail.points[trail.count-1]-delta;
                if(step.sqrMagnitude>trail.tolerance) return step;
                trail.count--;
            }
            trail.check=0;
            return goal;
        }
    }
}
