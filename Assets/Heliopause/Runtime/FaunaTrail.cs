using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // One waypoint per family, retained in absolute terrain coordinates.
        // Members fan out alongside it rather than chasing the leader's tail.
        struct Corridor
        {
            public double x,z;
            public Vector2 forward;
            public float remaining,score;
            public int next;
            public Vector2 course,prior,chosen;
        }

        static Vector2 Across(Vector2 direction) => new(direction.y,-direction.x);

        static Vector2 Lane(in Animal a)
        {
            var forward=a.path.forward;
            var side=Across(forward);
            float lane=Vector2.Dot(a.member.Formation,Across(a.member.Course));
            var delta=new Vector2((float)(a.path.x-a.pose.East),(float)(a.path.z-a.pose.North));
            float adjust=Vector2.Dot(delta,side)+lane;
            float separation=Vector2.Dot(a.member.Goal,Across(a.member.Course));
            return forward*10+side*Mathf.Clamp(.5f*adjust+.35f*separation,-3.5f,3.5f);
        }

        void PlotFamilies(float dt)
        {
            for(int i=0;i<Count;i++)
            {
                ref var lead=ref animals[i];
                if(!lead.pose.Running || lead.pose.Predator) { lead.path=default; continue; }
                uint family=lead.pose.Herd;
                int n=0;
                double x=0,z=0;
                var path=lead.path;
                for(int j=0;j<Count;j++)
                {
                    ref var other=ref animals[j];
                    if(other.pose.Herd!=family) continue;
                    if(j<i && other.pose.Running) { n=0; break; }
                    if(other.path.remaining>path.remaining) path=other.path;
                    x+=other.pose.East;
                    z+=other.pose.North;
                    n++;
                }
                if(n==0) continue;
                x/=n;
                z/=n;
                path.remaining-=dt;
                var course=lead.member.Course;
                if(path.next>0 || path.remaining<=0 || DistanceSq(path.x-x,path.z-z)<8*8 ||
                    Vector2.Dot(course,path.forward)<-.15f)
                    path=Pick(family,course,path,x,z);
                for(int j=i;j<Count;j++)
                    if(animals[j].pose.Herd==family && animals[j].pose.Running) animals[j].path=path;
            }
        }

        Corridor Pick(uint family,Vector2 course,Corridor path,double x,double z)
        {
            // Prefer routes wide enough for the entire group. Points on
            // successive cross-sections use actual slope, rocks and trees.
            if(path.next==0)
            {
                path.course=course;
                path.prior=path.forward;
                path.score=float.NegativeInfinity;
            }
            course=path.course;
            int end=Math.Min(11,path.next+3);
            for(int k=path.next;k<end;k++)
            {
                float angle=(k%2==0?-1:1)*((k+1)/2)*.34f;
                var dir=course*Mathf.Cos(angle)+Across(course)*Mathf.Sin(angle);
                var right=Across(dir);
                float score=7*Vector2.Dot(dir,course)+4*Vector2.Dot(dir,path.prior);
                int least=5,total=0,members=0;
                for(int j=0;j<Count;j++)
                {
                    ref var a=ref animals[j];
                    if(a.pose.Herd!=family) continue;
                    var delta=new Vector2((float)(a.pose.East-x),(float)(a.pose.North-z));
                    float lane=Vector2.Dot(a.member.Formation,Across(course));
                    int reaches=0;
                    for(int s=1;s<=5;s++)
                    {
                        var desired=right*(lane-Vector2.Dot(delta,right));
                        var step=dir*(s*3.5f)+Vector2.ClampMagnitude(desired,s*1.3f);
                        double px=a.pose.East+step.x,pz=a.pose.North+step.y;
                        if(!Support(px,pz,in FaunaTemper.Of(a.pose.Species).Foot,out float ground,out _) || Blocked(px,pz,ground,a.pose.Scale)) break;
                        reaches++;
                    }
                    members++;
                    total+=reaches;
                    least=Math.Min(least,reaches);
                }
                score+=total*2.5f/members+least*1.35f;
                if(score<=path.score) continue;
                path.score=score;
                path.chosen=dir;
            }
            // Run down the best clear lane so far while the wider turns are checked.
            path.next=end<11?end:0;
            path.forward=path.chosen;
            path.x=x+path.forward.x*18;
            path.z=z+path.forward.y*18;
            path.remaining=2.25f;
            return path;
        }

        // Resolve short detours in metres, never in the rotating ship frame.
        // Keep the frontier with the animal while other walkers take their turns.
        const int Reach=5, Fine=14, Width=Fine*2+1, Cells=Width*Width, Center=Cells/2;
        const float Step=1.1f;
        sealed class Search
        {
            public readonly int[] queue=new int[Cells],parent=new int[Cells],depth=new int[Cells];
            public int head,count,best,bypass;
            public float score;
            public Vector2 goal;
        }
        int searches;

        sealed class Trail
        {
            public Search search;
            public bool planning;
            public readonly Vector2[] points=new Vector2[Cells];
            public double east,north;
            public Vector2 desired;
            public int count;
            public float retry,check,tolerance;
            public bool alarm,pivot,braking;
            public float avoid;
            public Vector2 block;
            public double originX,originZ;
            public float duration;
            public int attempt;

            // Measure net displacement, not footsteps. A runner can travel
            // several metres while circling the same pair of obstacles.
            public void Progress(in FaunaContact p,bool wants,float dt)
            {
                if(planning && wants) return;
                if(!wants || !p.Running && !p.Regrouping && p.Act!=FaunaAct.Walk) { duration=0; attempt=0; return; }
                if(braking || pivot && count>0 && Mathf.Abs(p.TurnRate)>.1f) return;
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
                planning=pivot=braking=false;
            }
        }

        bool Passage(in FaunaContact p,Vector2 step,float clearance)
        {
            return Free(in p,p.East+step.x,p.North+step.y,clearance,out _,out _,planning:true);
        }

        // Beside a trunk the grid's first viable edge may point back into
        // danger. Check straight escape lines first, favouring a short turn
        // on the side the animal is already facing.
        bool Bypass(in FaunaContact p,Trail trail,Vector2 ahead,Vector2 side,float clearance)
        {
            if(Vector2.Dot(side,p.Direction)<0) side=-side;
            var search=trail.search;
            int end=Math.Min(12,search.bypass+3);
            while(search.bypass<end)
            {
                int k=search.bypass++;
                float angle=((k&1)==0?1:-1)*(1+k/2)*(Mathf.PI/12);
                var dir=Mathf.Cos(angle)*ahead+Mathf.Sin(angle)*side;
                if(Vector2.Dot(dir,p.Alert)<-.16f || trail.avoid>0 && Vector2.Dot(dir,trail.block)>.88f ||
                    !Passage(in p,dir*.012f,clearance) || !Passage(in p,dir*.10f,clearance)) continue;
                int step=1;
                for(;step<=16;step++) if(!Passage(in p,dir*(step*.30f),clearance)) break;
                if(step<=16) continue;
                trail.pivot=true;
                trail.east=p.East;
                trail.north=p.North;
                trail.desired=ahead;
                trail.tolerance=.18f;
                trail.points[0]=dir*4.8f;
                trail.count=1;
                Detours++;
                return true;
            }
            return false;
        }

        bool Plan(in FaunaContact p,Trail trail,Vector2 goal,float clearance)
        {
            var search=trail.search??=new Search();
            var queue=search.queue;
            var parent=search.parent;
            var depth=search.depth;
            if(!trail.planning)
            {
                search.goal=goal;
                search.bypass=trail.alarm && !p.Predator && trail.attempt==0?0:12;
                search.head=0;
                search.count=1;
                search.best=Center;
                search.score=float.MaxValue;
                Array.Clear(parent,0,Cells);
                queue[0]=Center;
                parent[Center]=-1;
                depth[Center]=0;
            }
            goal=search.goal;
            trail.planning=false;
            Vector2 ahead=goal.normalized,side=new(ahead.y,-ahead.x);
            if(search.bypass<12)
            {
                if(Bypass(in p,trail,ahead,side,clearance)) return true;
                trail.planning=true;
                return false;
            }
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
            int count=search.count,best=search.best;
            float score=search.score;
            // The assigned formation slot itself may lie inside a rock.
            // Route toward the herd and reassess spacing after each step.
            Vector2 target=p.Regrouping?goal.normalized*(Reach*Step):
                Vector2.ClampMagnitude(goal,Reach*Step);
            int head=search.head,endHead=head+48;
            for(;head<count && head<endHead;head++)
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
                    if(from==Center && (!Passage(in p,point*.01f,clearance) || !Passage(in p,point*.14f,clearance))) continue;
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
            if(head<count)
            {
                search.head=head;
                search.count=count;
                search.best=best;
                search.score=score;
                trail.planning=true;
                return false;
            }
            if(best==Center || !escape && !trail.alarm && score>=target.sqrMagnitude) return false;
            trail.pivot=true;
            trail.tolerance=escape?.008f:.18f;
            trail.east=p.East;
            trail.north=p.North;
            trail.desired=goal.normalized;
            trail.count=0;
            for(int i=best;i!=Center;i=parent[i]-1) trail.points[trail.count++]=Point(i);
            // Skip intermediate grid corners only when the full swept
            // segment stays walkable. This avoids stair-stepping diagonals.
            int corners=0,shortcuts=48;
            var start=Vector2.zero;
            for(int i=trail.count-1;i>=0;)
            {
                int end=i;
                for(int j=i-1;j>=0 && shortcuts>0;j--)
                {
                    var segment=trail.points[j]-start;
                    if(segment.sqrMagnitude>16) break;
                    if(corners==0)
                    {
                        var direction=segment.normalized;
                        if(trail.avoid>0 && Vector2.Dot(direction,trail.block)>.88f ||
                            !Passage(in p,direction*.01f,clearance) || !Passage(in p,direction*.10f,clearance)) break;
                    }
                    int n=Mathf.CeilToInt(segment.magnitude/(escape?.12f:.32f));
                    if(n+1>shortcuts) break;
                    shortcuts-=n+1;
                    bool clear=true;
                    for(int k=1;k<n;k++)
                    {
                        if(Passage(in p,start+segment*(k/(float)n),clearance)) continue;
                        clear=false;
                        break;
                    }
                    if(!clear) break;
                    end=j;
                }
                start=trail.points[end];
                trail.points[trail.count-1-corners++]=start;
                i=end-1;
            }
            Array.Copy(trail.points,trail.count-corners,trail.points,0,corners);
            trail.count=corners;
            Detours++;
            return true;
        }

        Vector2 Navigate(ref Animal a,Vector2 goal,float dt,float clearance)
        {
            var trail=a.trail;
            ref var p=ref a.pose;
            trail.Progress(in p,goal.sqrMagnitude>.001f,dt);
            if(trail.alarm!=a.member.Running || goal.sqrMagnitude<.001f ||
                trail.count>0 && trail.attempt==0 && Vector2.Dot(trail.desired,goal)<0)
                trail.Clear();
            trail.alarm=a.member.Running;
            if(goal.sqrMagnitude<.001f) return Vector2.zero;
            trail.avoid-=dt;
            if(trail.braking && p.Speed>.12f) return Vector2.zero;
            trail.braking=false;
            if((trail.retry-=dt)>0) return Vector2.zero;
            if(trail.count==0)
            {
                if(!trail.planning && (trail.check-=dt)>0) return goal;
                trail.check=.20f;
                float distance=Mathf.Min(goal.magnitude,1.5f+.32f*p.Speed);
                bool open=!trail.planning && trail.attempt==0 && trail.avoid<=0 && Passage(in p,goal.normalized*.012f,clearance);
                for(float d=distance;open && d>.05f;d-=.85f)
                {
                    if(Passage(in p,goal.normalized*d,clearance)) continue;
                    open=false;
                    break;
                }
                if(open) return goal;
                // A sprint can carry an animal more than a metre while it
                // brakes. Plan from the planted feet, or a clear detour
                // starts inside the obstacle by the time the turn ends.
                if(p.Speed>.12f)
                {
                    trail.braking=true;
                    trail.check=0;
                    return Vector2.zero;
                }
                if(searches==0)
                {
                    trail.check=0;
                    return Vector2.zero;
                }
                searches--;
                if(!Plan(in p,trail,goal,clearance))
                {
                    if(trail.planning) return Vector2.zero;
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
