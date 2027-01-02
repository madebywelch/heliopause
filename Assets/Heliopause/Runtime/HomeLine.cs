using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The shortest way for a cable round the walls that stand by its post, in
    // plan. Doors count as open, since a cable goes over the sill.
    internal sealed class HomeWay
    {
        internal Func<Vector3,float> CableFloor;
        const int Knees=80;
        const float Off=.2f;
        readonly List<(Vector2 a,Vector2 b)> walls=new(), faces=new();
        readonly List<Vector2> knees=new();
        readonly List<float> far=new();
        readonly List<int> prior=new();
        readonly List<bool> done=new();
        (int revision,Vector3 from) known=(-1,default);
        Vector2 from;

        internal void Plan(HomeSite site,Vector3 outlet)
        {
            if(known==(site.Revision,outlet)) return;
            known=(site.Revision,outlet);
            from=new(outlet.x,outlet.z);
            walls.Clear();
            faces.Clear();
            knees.Clear();
            far.Clear();
            prior.Clear();
            done.Clear();
            var ends=new Dictionary<(int,int),List<Vector2>>();
            void Wall(Vector2 a,Vector2 b)
            {
                walls.Add((a,b));
                void End(Vector2 at,Vector2 way)
                {
                    var key=(RoundToInt(at.x*10),RoundToInt(at.y*10));
                    if(!ends.TryGetValue(key,out var list)) ends[key]=list=new();
                    list.Add(way);
                }
                var along=(b-a).normalized;
                End(a,along);
                End(b,-along);
            }
            foreach(var p in site.Parts.Values)
            {
                if(HomeShape.Slot(p.Key)==HomeShape.Floor || !HomeShape.Upright(p.Kind) || p.Kind==HomeKind.Steps) continue;
                var c=HomeShape.Centre(p.Key);
                if(c.y<outlet.y-2 || c.y>outlet.y+2) continue;
                var at=new Vector2(c.x,c.z);
                if((at-from).magnitude>HomeCable.Length+2) continue;
                var along=HomeShape.Slot(p.Key)==HomeShape.West?Vector2.up:Vector2.right;
                faces.Add((at-along*1.5f,at+along*1.5f));
                if(HomeShape.Doorway(p.Kind)) { Wall(at-along*1.5f,at-along*.5f); Wall(at+along*.5f,at+along*1.5f); }
                else Wall(at-along*1.5f,at+along*1.5f);
            }
            foreach(var (key,ways) in ends)
            {
                var at=new Vector2(key.Item1,key.Item2)*.1f;
                if(ways.Count==1)
                {
                    var side=new Vector2(ways[0].y,-ways[0].x);
                    knees.Add(at-ways[0]*Off+side*Off);
                    knees.Add(at-ways[0]*Off-side*Off);
                }
                // Straight runs, tees and crossings have no corner to go round.
                else if(ways.Count==2 && Abs(Vector2.Dot(ways[0],ways[1]))<.5f) knees.Add(at-(ways[0]+ways[1])*Off);
            }
            Solve(HomeCable.Length+4);
        }

        // Fixed wiring can pass through a wall. Keep the opening, stairs
        // and standing equipment clear instead, using the same corner search.
        internal void BeginFixed(Vector3 start)
        {
            from=new(start.x,start.z);
            walls.Clear();
            faces.Clear();
            knees.Clear();
            far.Clear();
            prior.Clear();
            done.Clear();
        }

        internal void Avoid(Vector3 centre,Vector3 right,Vector3 ahead)
        {
            var c=new Vector2(centre.x,centre.z);
            var x=new Vector2(right.x,right.z);
            var z=new Vector2(ahead.x,ahead.z);
            var a=c-x-z;
            var b=c+x-z;
            var d=c-x+z;
            var e=c+x+z;
            walls.Add((a,b));
            walls.Add((b,e));
            walls.Add((e,d));
            walls.Add((d,a));
            // Keep each turn just beyond both faces.
            var dx=x.normalized*.035f;
            var dz=z.normalized*.035f;
            knees.Add(a-dx-dz);
            knees.Add(b+dx-dz);
            knees.Add(e+dx+dz);
            knees.Add(d-dx+dz);
        }

        internal void FixedTo(Vector3 end,List<Vector3> corners)
        {
            corners.Clear();
            if(Clear(from,new Vector2(end.x,end.z))) return;
            Solve(float.PositiveInfinity);
            To(end,corners);
        }

        void Solve(float limit)
        {
            if(knees.Count>Knees)
            {
                knees.Sort((a,b)=>(a-from).sqrMagnitude.CompareTo((b-from).sqrMagnitude));
                knees.RemoveRange(Knees,knees.Count-Knees);
            }
            foreach(var k in knees)
            {
                far.Add(Clear(from,k)?(k-from).magnitude:float.PositiveInfinity);
                prior.Add(-1);
                done.Add(false);
            }
            while(true)
            {
                int next=-1;
                for(int i=0;i<far.Count;i++) if(!done[i] && far[i]<limit && (next<0 || far[i]<far[next])) next=i;
                if(next<0) break;
                done[next]=true;
                for(int i=0;i<far.Count;i++)
                {
                    float d=far[next]+(knees[i]-knees[next]).magnitude;
                    if(!done[i] && d<far[i] && Clear(knees[next],knees[i])) { far[i]=d; prior[i]=next; }
                }
            }
        }

        bool Clear(Vector2 p,Vector2 q)
        {
            static float Side(Vector2 a,Vector2 b,Vector2 c) => (b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
            foreach(var (a,b) in walls)
                if(Side(p,q,a)*Side(p,q,b)<0 && Side(a,b,p)*Side(a,b,q)<0) return false;
            return true;
        }

        // Slack stays on the side of a wall that its line runs on, and off
        // the sill of a door that the line only passes.
        internal Vector3 Hold(Vector3 p,Vector3 line)
        {
            foreach(var (a,b) in faces)
            {
                var along=(b-a).normalized;
                var off=new Vector2(along.y,-along.x);
                var q=new Vector2(p.x,p.z)-a;
                // It fades out past the end, so that the cable eases back.
                float u=Vector2.Dot(q,along), past=Max(-u,u-(b-a).magnitude)-Off;
                if(past>=1) continue;
                float d=Vector2.Dot(new Vector2(line.x,line.z)-a,off), side=Sign(d);
                float push=Min(Abs(d),Off)-side*Vector2.Dot(q,off);
                if(push<=0) continue;
                push*=1-SmoothStep(0,1,past);
                p.x+=off.x*side*push;
                p.z+=off.y*side*push;
            }
            return p;
        }

        // Length in plan, and the corners on the way from the post.
        internal float To(Vector3 end,List<Vector3> corners)
        {
            corners.Clear();
            var to=new Vector2(end.x,end.z);
            float best=(to-from).magnitude;
            if(walls.Count==0 || Clear(from,to)) return best;
            int last=-1;
            float least=float.PositiveInfinity;
            for(int i=0;i<knees.Count;i++)
            {
                float d=far[i]+(to-knees[i]).magnitude;
                if(d<least && Clear(knees[i],to)) (least,last)=(d,i);
            }
            // Shut in on all sides. Nothing better than the bee's line.
            if(last<0) return best;
            for(int i=last;i>=0;i=prior[i]) corners.Insert(0,new Vector3(knees[i].x,0,knees[i].y));
            return least;
        }
    }

    internal sealed partial class HomeField
    {
        // The end of the cable is soft over this much.
        const float Give=.3f;
        const float Boot=.0225f; // Radius of the cable.
        readonly List<Vector3> corners=new();
        readonly List<float> level=new();

        // How far the cable has to go for somebody who stands there, and where
        // it comes to them from.
        bool Drawn(HomeSite site,Vector3 feet,out float length,out Vector3 last)
        {
            length=0;
            last=default;
            if(Of(site) is not View v || !site.CableOutlet(out var post)) return false;
            var from=Outlet(post);
            v.Way.Plan(site,from);
            var hand=feet+Vector3.up;
            float plan=v.Way.To(hand,corners);
            length=new Vector2(plan,hand.y-from.y).magnitude;
            last=corners.Count>0?corners[^1]+Vector3.up*Lerp(from.y,hand.y,.8f):from;
            return true;
        }
        static float Strain(float length) => SmoothStep(0,1,InverseLerp(HomeCable.Length-.7f,HomeCable.Length-.05f,length));

        // The boots of whoever carries it, held at its end. A step outward dies
        // within the give. A runner is pulled back a little, once.
        float snub, hanging;
        internal bool Restrain(HomeSite site,Vector3 feet,Vector3 up,bool stands,ref Vector3 step,ref Vector3 momentum,ref float climb,float dt)
        {
            if(!Drawn(site,Into(site,feet),out float length,out var last)) return false;
            float left=HomeCable.Length-length;
            if(left>.9f) snub=0;
            if(left>3) { hanging=0; return false; }
            Locate(site,out var at,out var facing);
            var toward=(at+facing*last-feet-up).normalized;
            // Nobody holds a falling body by one hand, or hangs on it for long.
            hanging=!stands && left<.15f && Vector3.Dot(toward,up)>.4f?hanging+dt:0;
            if(left<Give && climb<-7 || hanging>1.4f)
            {
                hanging=snub=0;
                Ask(site,CableAsk.Stow,0,HomeLedger.LetGo);
                return false;
            }
            var flat=Vector3.ProjectOnPlane(toward,up);
            float level=flat.magnitude, most=Max(0,left)/.11f;
            float outward=-Vector3.Dot(step/dt+up*climb,toward);
            float excess=outward-most+(left<-.02f?Min(1.5f,-4*left):0);
            bool pulled=false;
            if(excess>0)
            {
                if(outward>2.9f) snub=Max(snub,outward);
                if(!stands) climb+=Vector3.Dot(toward,up)*excess;
                if(level>.2f)
                {
                    var back=flat/level;
                    step+=back*(excess*dt*(stands?1/level:level));
                    momentum+=back*Max(0,-Vector3.Dot(momentum,back)-most);
                }
            }
            if(snub>0 && left<.07f && level>.2f)
            {
                momentum+=flat/level*Min(2.2f,.5f*snub);
                snub=0;
                pulled=true;
            }
            return pulled;
        }

        // The arm that holds the plug goes with the pull, but stays an arm. What
        // comes from behind goes past the right hip.
        static Vector3 Arm(Vector3 look,Vector3 toward)
        {
            float a=Vector3.SignedAngle(look,Vector3.ProjectOnPlane(toward,upright),upright);
            a=a>=-35?Min(a,85):a>=-70?-35:Lerp(-35,85,InverseLerp(-70,-130,a));
            return Quaternion.AngleAxis(a,upright)*look;
        }

        // The plug on the ground.
        internal bool AimPlug(Ray ray,float reach,out View view)
        {
            view=null;
            foreach(var v in order)
            {
                if(!v.Awake || !v.Root || v.Distance>70) break;
                if(!v.Site.Cable.Lies || !End(v.Site,out var at,out var way,out _)) continue;
                var middle=v.Root.TransformPoint(at)-ray.origin;
                float d=Vector3.Dot(middle,ray.direction);
                if(d<=0 || d>reach || (middle-ray.direction*d).sqrMagnitude>.2f*.2f) continue;
                // The aim tolerance may cross the floor beside the plug, never a wall in front of it.
                if(Physics.Raycast(ray.origin,middle,middle.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                view=v;
                return true;
            }
            return false;
        }

        // The heavy cable between the post and a port, a glove or the ground.
        void Cable(View v)
        {
            var site=v.Site;
            Vector3 to=default, arrive=Vector3.up;
            HomeFitting post=default;
            bool near=v.Distance<Solid && site.CableOutlet(out post);
            if(!site.Cable.Free) v.Wound=-1;
            else if(v.Wound>=0) { Wind(v,near,post); return; }
            if(!near || site.Cable.Free || !End(site,out to,out arrive,out _))
            {
                if(v.Cord!=null) v.Cord.Visible=false;
                v.Laid=default;
                v.Taut=false;
                return;
            }
            var from=Outlet(post);
            v.Cord??=new HomeCord("Ship cable",v.Root);
            v.Cord.Visible=true;
            float length=0;
            bool held=site.Cable.Carrier>=0 && Feet(site.Cable.Carrier,site,out var feet) && Drawn(site,feet,out length,out _);
            // The last two metres take the slack out of it.
            float tight=held?SmoothStep(0,1,InverseLerp(HomeCable.Length-2,HomeCable.Length-.1f,length)):0;
            if(held) Tauten(v,to,length);
            float step=held?tight>0?.002f:.03f:.004f;
            if(tight<.9f && v.Laid.floor==RobotYard.FloorRevision && v.Laid.plugged==site.Cable.Plugged &&
                (v.Laid.from-from).sqrMagnitude<step*step && (v.Laid.to-to).sqrMagnitude<step*step) return;
            v.Laid=(from,to,site.Cable.Plugged,RobotYard.FloorRevision);
            v.Way.Plan(site,from);
            float span=v.Way.To(to,corners);
            v.Line.Clear();
            v.Line.Add(from);
            v.Line.AddRange(corners);
            v.Line.Add(to);
            float shiver=tight<.9f?0:(.0025f+.007f*Exp(-3*(Time.time-v.Tautened)))*Sin(Time.time*47);
            Lay(v,post,arrive,Clamp((HomeCable.Length-span)*.05f,0,Min(.8f,span*.09f)),tight,shiver);
        }

        // Create the closure only once per view, even when a taut line shivers every frame.
        Func<Vector3,float> FloorFor(View v) => p=>Rest(v.Site,p);

        void Lay(View v,in HomeFitting post,Vector3 arrive,float slack,float tight,float shiver)
        {
            // The plug in a shelter stands level, the boot of a post points down.
            var leave=post.Rotation*new Vector3(0,post.Kind==HomeKind.FieldDoor?0:-.35f,1).normalized;
            // Only a run passing the near jamb needs guiding. Test the first leg
            // so a cable going round the back follows the correct side of the wall.
            var socket=v.Line[0];
            var right=post.Rotation*Vector3.right;
            bool clipped=post.Kind==HomeKind.FieldDoor && Vector3.Dot(v.Line[1]-socket,right)>.4f &&
                Flat(v.Line[^1]-socket)>1.2f;
            if(clipped)
            {
                // The jamb centre is 544 mm from the door centre. Start the free
                // span below the lower clip, with room for the bend onto the ground.
                v.Line[0]=socket+post.Rotation*new Vector3(.356f,-.77f,-.14f);
                leave=Vector3.down;
            }
            HomeCord.Haul(path,v.Line,leave,arrive,Boot,slack,tight,shiver,v.Way.CableFloor??=FloorFor(v),v.Way);
            v.Line[0]=socket;
            level.Clear();
            foreach(var p in path) level.Add(p.y);
            // A shelter uses the same haul as a post. Keep the relaxed
            // line on top of the deck and treads even on a high foundation.
            if(tight==0) ClearSurfaces(v,path,Boot,v.Line[0].y);
            OverSteel(v.Site);
            HomeCord.Ease(path,level);
            // The last few centimetres wind straight into the reel.
            if(v.Wound>=0 && (path[^1]-path[0]).sqrMagnitude<.36f)
                path.RemoveRange(1,path.Count-2);
            else HomeCord.RoundBends(path,leave,arrive);
            v.Cord.Clear();
            v.Cord.Add(path,Boot);
            if(clipped) DoorLead(v.Cord,socket,path[0],right,post.Rotation*Vector3.forward);
            v.Cord.Present();
        }

        // Two rubber saddles and the short fixed lead share the cable mesh.
        void DoorLead(HomeCord cord,Vector3 socket,Vector3 foot,Vector3 right,Vector3 outwards)
        {
            var top=foot+Vector3.up*.52f;
            var a=socket+outwards*.22f;
            var b=top+Vector3.up*.22f;
            path.Clear();
            path.Add(socket);
            for(int i=1;i<=12;i++)
            {
                float t=i/12f, u=1-t;
                path.Add(u*u*u*socket+3*u*u*t*a+3*u*t*t*b+t*t*t*top);
            }
            path.Add(foot);
            cord.Add(path,Boot);
            void Clip(Vector3 at)
            {
                path.Clear();
                const float radius=.033f;
                path.Add(at-right*radius-outwards*.055f);
                for(int i=0;i<=6;i++)
                {
                    float angle=i*PI/6;
                    path.Add(at+radius*(Sin(angle)*outwards-Cos(angle)*right));
                }
                path.Add(at+right*radius-outwards*.055f);
                cord.Add(path,.013f);
            }
            Clip(top-Vector3.up*.065f);
            Clip(foot+Vector3.up*.065f);
        }

        // The lead can cross another home's pad. Test whole spans, not just the
        // rings of the tube: one end can lie off a plate while the span cuts it.
        void OverSteel(HomeSite from)
        {
            foreach(var v in views.Values)
            {
                var site=v.Site;
                if(!v.Awake || v.Yard==null || site.Pads.Count==0 || site.Anchor.World!=from.Anchor.World) continue;
                var origin=site.Local(from.Anchor.East,from.Anchor.North);
                float yaw=from.Anchor.Heading-site.Anchor.Heading, rise=site.Anchor.Level-from.Anchor.Level;
                Vector2 At(Vector3 p) => origin+PadWork.Turned(new Vector2(p.x,p.z),yaw);
                foreach(var (id,pad) in site.Pads)
                {
                    if(!v.Yard.Pads.TryGetValue(id,out var floor) || !site.Fittings.TryGetValue(id,out var f)) continue;
                    int mask=floor.FloorState.mask;
                    if(mask==0) continue;
                    // Clear the whole rubber jacket and the raised heads of the fasteners.
                    void Raise(int index,Vector2 p)
                    {
                        var ring=path[index];
                        ring.y=Max(ring.y,rise+pad.Face(f,p)+Boot+.0025f);
                        path[index]=ring;
                    }
                    var a=At(path[1]);
                    var start=pad.In(f,a);
                    for(int i=2;i<path.Count-1;i++)
                    {
                        var b=At(path[i]);
                        var end=pad.In(f,b);
                        var low=Vector2.Min(start,end)-Vector2.one*Boot;
                        var high=Vector2.Max(start,end)+Vector2.one*Boot;
                        if(low.x<=PadWork.Half && low.y<=PadWork.Half && high.x>=-PadWork.Half && high.y>=-PadWork.Half)
                        {
                            int Cell(float x) => Clamp(FloorToInt((x+PadWork.Half)/PadWork.Plate),0,PadWork.Row-1);
                            for(int z=Cell(low.y);z<=Cell(high.y);z++)
                            for(int x=Cell(low.x);x<=Cell(high.x);x++)
                            {
                                if((mask&1<<(z*PadWork.Row+x))==0) continue;
                                Raise(i-1,a);
                                Raise(i,b);
                            }
                        }
                        (a,start)=(b,end);
                    }
                }
            }
        }

        // The reel meets its stop, once for each time the cable runs out.
        void Tauten(View v,Vector3 hand,float length)
        {
            float left=HomeCable.Length-length;
            if(left>.9f) v.Taut=false;
            if(v.Taut || left>.12f) return;
            v.Taut=true;
            v.Tautened=Time.time;
            var at=v.Root.TransformPoint(hand);
            Cue(setting.Next(),at,VesselAudio.Answer);
        }

        // Stowed at the post. The cable runs in over the ground and brings its plug.
        void Wind(View v,bool near,in HomeFitting post)
        {
            float total=0;
            for(int i=1;i<v.Line.Count;i++) total+=Flat(v.Line[i]-v.Line[i-1]);
            float t=(Time.time-v.Wound)/Clamp(total/9,.4f,3.4f);
            if(!near || t>=1 || v.Cord==null || v.Line.Count<2)
            {
                if(v.Cord!=null) v.Cord.Visible=false;
                v.Wound=-1;
                v.Laid=default;
                // The plug is drawn in its holster again.
                v.Stale=true;
                if(near) Cue(setting.Next(),v.Root.TransformPoint(Outlet(post)),.4f);
                return;
            }
            // It starts slowly under its own weight.
            float rest=total*(1-t*t*(2-t));
            while(v.Line.Count>2 && total-Flat(v.Line[^1]-v.Line[^2])>=rest) { total-=Flat(v.Line[^1]-v.Line[^2]); v.Line.RemoveAt(v.Line.Count-1); }
            var kept=v.Line[^1];
            var before=v.Line[^2];
            float part=Flat(kept-before);
            var tip=Vector3.Lerp(before,kept,part>.01f?Clamp01((rest-(total-part))/part):0);
            var outlet=Outlet(post);
            float climb=Clamp01(1-rest/1.2f);
            tip.y=Lerp(Rest(v.Site,tip+Vector3.up*.4f)+.075f,outlet.y,climb*climb);
            var way=new Vector3(before.x-tip.x,0,before.z-tip.z);
            way=way.sqrMagnitude>1e-4f?way.normalized:-(post.Rotation*Vector3.forward);
            v.Tip=(tip,way);
            v.Line[^1]=tip;
            v.Cord.Visible=true;
            Lay(v,post,way,Min(.25f,rest*.03f),0,0);
            v.Line[^1]=kept;
        }
        static float Flat(Vector3 v) => new Vector2(v.x,v.z).magnitude;
    }
}
