using System;
using Unity.Mathematics;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A perspective camera in chart units, looking down on the rings at a slant.
    // The star stands in the middle, and the rings of the planets are to scale.
    // Worlds are enlarged so that they can be seen, and so are the rings of the
    // moons, which would run inside the larger globes. Coming closer to a planet
    // with a moon takes both back to their true proportions.
    // The chart is drawn at any time to come, but only from circles.
    sealed class StarPlot : IDisposable
    {
        const int Count=OceanWorld.WorldCount;
        const float Away=2600, Outer=405, Radius=49, StarSize=27;
        static readonly float SystemScale=(float)(Outer/SolarSystem.MeanDistance(2));
        // Hours of the path behind a planet and behind a moon.
        const double Wake=24*3600, MoonWake=6*3600;
        // Travel is logarithmic. The pair and the whole globe are stops for
        // clicks and Back, never gates that consume a wheel or trigger event.
        const float PairLane=56, PairZoom=5.2f, Pair=1.65f, Globe=3.6f;
        const double MinimumWidth=200;
        int pivot=-1;
        float travel,goal;
        int group=>Group(pivot);
        public int Family=>travel>=Pair*.5f && FocusedWorld<0?group:-1;
        public int FocusedWorld=>travel>=Globe?pivot:-1;
        // Back stops at the opening level. Use the destination so a second
        // press during flight acts on the level we are already heading to.
        float opening;
        public void RememberOpening() => opening=goal>Globe?float.PositiveInfinity:goal;
        public bool CanBack=>goal>opening;
        float Near=>Mathf.SmoothStep(0,1,travel/Pair);
        float Approach=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(Pair,Globe,travel));
        static readonly int[] Moons=new int[Count];
        static StarPlot()
        {
            for(int i=0;i<Count;i++) Moons[i]=OceanWorld.Moon(i);
        }
        public static int Group(int world)=>world<0?-1:OceanWorld.Host(world)>=0?OceanWorld.Host(world):Moons[world]>=0?world:-1;
        bool Grown(int world)=>group>=0 && Group(world)==group;
        // Of the chart alone, where all are too large, and at their true size beside the ring.
        static float Drawn(int world)=>Mathf.Max(8,24*(float)(OceanWorld.RadiusOf(world)/2_000_000));
        static double Gap(int world)=>BinarySystem.Distance(world,OceanWorld.Host(world));
        float Size(int world)=>Grown(world)
            ? Mathf.Lerp(Drawn(world),PairLane*(float)(OceanWorld.RadiusOf(world)/Gap(Moons[group])),Near) : Drawn(world);
        float Lane(int world)
        {
            float wide=Drawn(world)+Drawn(OceanWorld.Host(world))+14;
            return Grown(world)?Mathf.Lerp(wide,PairLane,Near):wide;
        }
        // Seconds that the chart runs ahead of the game.
        public double Ahead {get;private set;}
        readonly Vector4[] bodies=new Vector4[Count], limits=new Vector4[Count+1];
        readonly Vector4[] rowX=new Vector4[Count+1],rowY=new Vector4[Count+1],rowW=new Vector4[Count+1];
        readonly Rect[] tags=new Rect[Count];
        readonly int[] side=new int[Count];
        public Rect Area {get;private set;}
        readonly float[] tails=new float[Count+1];
        readonly Vector4[] lights=new Vector4[Count], shadows=new Vector4[Count];
        float GlobeScale=>Mathf.Exp(travel-Globe);
        public float Zoom=>FocusedWorld>=0?GlobeScale:Focal/Away;
        public int Hover {get; private set;}=-1;
        public Vector2 Centre(int world)=>Project(bodies[world]);
        public Rect Tag(int world)=>tags[world];
        Vector3 right,up,toward;
        Vector2 angles,pan,start,last;
        Vector4 sun;
        double2 globeAngles;
        double3 globeRight,globeUp,globeNear;
        // Match the final chart ray exactly, including its perspective at
        // the limb. The globe uses a fixed radius in its own local units.
        float Eye=>Away*Radius/(group<0?Drawn(pivot):PairLane*(float)(OceanWorld.RadiusOf(pivot)/Gap(Moons[group])));
        float Disc=>Area.height*.39f;
        public double GroundWidth=>OceanWorld.RadiusOf(pivot)*(Eye-Radius)*Area.width/(Focal*Radius);
        float Limit=>Globe+(float)Math.Log(OceanWorld.RadiusOf(pivot)*(1-Radius/Eye)*Area.width/(Disc*MinimumWidth));
        Vector2 OpticalAxis=>Area.center+pan;
        float Focal=>travel<=Pair?Away*Mathf.Pow(PairZoom,travel/Pair):
            travel<Globe?Away*PairZoom*Mathf.Pow(Disc/(PairZoom*Size(pivot)),(travel-Pair)/(Globe-Pair)):
            GlobeScale*Eye*Disc/Radius;
        Vector2 anchor,departPan;
        float departAt;
        bool anchored;
        Vector2 flyFrom;
        float flyStart;
        int picked=-1;
        int walkingWorld=-1;
        internal bool Local=>FocusedWorld>=0 && FocusedWorld==walkingWorld && GroundWidth<=3000;

        internal void OpenGround()
        {
            walkingWorld=FocusedWorld;
            // A constant ground scale keeps the same reach above and below
            // the player on wider screens. The sides reveal more land.
            travel=goal=Mathf.Clamp(Globe+(float)Math.Log(GroundWidth/Area.width/.38),Globe,Limit);
            Calculate();
        }

        int beaconSide;
        bool dragging;
        Material material;
        RenderTexture frame,portrait;
        int portraitWorld=-1;
        GUIStyle label;

        public void ReleaseFrame()
        {
            if(frame) { frame.Release(); Object.Destroy(frame); }
            frame=null;
            if(portrait) { portrait.Release(); Object.Destroy(portrait); }
            portrait=null;
        }

        public void DrawPortrait(int world,Rect box)
        {
            if(!material) return;
            if(!portrait) portrait=new RenderTexture(96,96,0) { name="Chart planet" };
            if(portraitWorld!=world || !portrait.IsCreated())
            {
                var saved=RenderTexture.active;
                material.SetFloat("_Portrait",world+1);
                material.SetFloat("_GroundMap",0);
                material.SetVector("_Approach",Vector4.zero);
                Graphics.Blit(Texture2D.whiteTexture,portrait,material);
                material.SetFloat("_Portrait",0);
                RenderTexture.active=saved;
                portraitWorld=world;
            }
            GUI.DrawTexture(box,portrait);
        }

        public void Dispose()
        {
            ReleaseFrame();
            if(material) Object.Destroy(material);
            material=null;
        }

        public void Reset()
        {
            walkingWorld=-1;
            angles=new(-57,24);
            travel=goal=0;
            anchored=false;
            departPan=Vector2.zero;
            flyFrom=Vector2.zero;
            Ahead=0;
            pan=Vector2.zero;
            dragging=false;
            picked=Hover=pivot=-1;
            beaconSide=0;
            Array.Clear(side,0,side.Length);
        }

        public void Focus(int world,double latitude=0,double longitude=0)
        {
            Reset();
            if(world<0) return;
            pivot=world;
            travel=goal=Globe;
            Turn(latitude,longitude);
        }

        void Fly(float destination)
        {
            flyFrom=Vector2.zero;
            goal=destination;
            dragging=false;
            picked=Hover=-1;
        }

        public void SystemView() { zoomPoint=Area.center; Fly(0); }
        public void GlobeView() { zoomPoint=Area.center; Fly(Globe); }

        public void Back()
        {
            if(goal>Globe) GlobeView();
            else if(goal>Pair && group>=0) Fly(Pair);
            else SystemView();
        }

        // On a disc take the actual ray hit. A name outside the disc has
        // no surface ray, so it uses the pilot's place or the insertion point.
        void Aim(int world,Vector2 pointer,double lat,double lon,bool keep)
        {
            departPan=pan;
            departAt=travel;
            pivot=world;
            var body=bodies[world];
            var ray=Ray(pointer);
            float entry=Entry(ray,body);
            anchored=keep && !float.IsInfinity(entry);
            if(!float.IsInfinity(entry))
            {
                var n=ray*entry-(Vector3)body;
                var v=right*n.x-up*n.y-toward*n.z;
                lat=Math.Atan2(v.x,Math.Sqrt(v.y*v.y+v.z*v.z));
                lon=Math.Atan2(v.z,v.y);
            }
            globeAngles=new(lat,lon);
            anchor=pointer-Area.center;
        }

        public void Visit(int world,Vector2 pointer,double lat,double lon)
        {
            if(FocusedWorld>=0)
            {
                if(world!=pivot) { Focus(world,lat,lon); return; }
                if(!Surface(pointer,out lat,out lon)) return;
                zoomPoint=pointer;
                Fly(Mathf.Min(Limit,Mathf.Max(travel+1.6f,Limit-Mathf.Log(10))));
                flyFrom=pointer-Area.center;
                flyStart=travel;
                return;
            }
            Aim(world,pointer,lat,lon,false);
            Fly(group>=0 && travel<Pair-.01f?Pair:Globe);
        }

        public void Scroll(int world,Vector2 pointer,float wheel,double lat,double lon)
        {
            if(travel<=Pair && world>=0 && wheel>0 && (travel==0 || pivot==world || group>=0 && Group(world)==group))
            {
                if(pivot!=world || (anchor+Area.center-pointer).sqrMagnitude>1)
                    Aim(world,pointer,lat,lon,true);
            }
            if(pivot<0) return;
            if(flyFrom!=Vector2.zero || (goal-travel)*wheel<0) goal=travel;
            flyFrom=Vector2.zero;
            goal=Mathf.Clamp(goal+Mathf.Clamp(wheel,-3,3)*.34f,0,Limit);
            zoomPoint=pointer;
        }

        Vector2 zoomPoint;
        public void Tick(float dt,bool run)
        {
            if(travel!=goal)
            {
                float next=Mathf.MoveTowards(travel,goal,dt*Mathf.Clamp(Mathf.Abs(goal-travel)*12,2,5));
                if(travel>=Globe && next>=Globe) ZoomGlobe(zoomPoint,next);
                else
                {
                    if(travel>Globe) ZoomGlobe(zoomPoint,Globe);
                    travel=Mathf.Min(next,Globe);
                    if(travel==Globe) pan=anchored?anchor:Vector2.zero;
                    if(travel==0) { pivot=-1; anchored=false; pan=Vector2.zero; }
                }
            }
            Ahead=run && FocusedWorld<0 ? Ahead+dt*Mathf.Lerp(5,16,(float)Ahead/120000)*3600 :
                Ahead<60 ? 0 : Ahead*Math.Exp(-6*dt);
        }

        // Bring a point to the centre without touching the zoom.
        public void Turn(double latitude,double longitude)
        {
            anchored=false;
            departPan=Vector2.zero;
            pan=Vector2.zero;
            globeAngles=new(latitude,longitude);
            dragging=false;
            Calculate();
        }

        // Positive z points away from the eye. Use the same camera rays for
        // picking, planet shading, orbit traces and the position beacon.
        Vector3 Axis(Vector3 p)=>new(Vector3.Dot(right,p),-Vector3.Dot(up,p),-Vector3.Dot(toward,p));
        Vector2 Project(Vector3 p)=>OpticalAxis+(Vector2)p*(Focal/p.z);
        static Vector3 V(double3 v)=>new((float)v.x,(float)v.y,(float)v.z);

        public void Calculate()
        {
            float extra=StarMap.ExtraWidth;
            Area=new(-extra,80,1280+extra,640);
            double lat=globeAngles.x,lon=globeAngles.y;
            globeRight=new(0,-Math.Sin(lon),Math.Cos(lon));
            globeNear=new(Math.Sin(lat),Math.Cos(lat)*Math.Cos(lon),Math.Cos(lat)*Math.Sin(lon));
            globeUp=math.cross(globeNear,globeRight);
            if(FocusedWorld>=0)
            {
                right=V(globeRight);
                toward=V(globeNear);
                up=V(globeUp);
                bodies[FocusedWorld]=new(0,0,Eye,Radius);
                Array.Clear(tags,0,tags.Length);
                return;
            }
            double epoch=BinarySystem.Time;
            var place=Ephemeris.Places(epoch);
            var star=place[Ephemeris.Star];
            // The axes of the chart stand still, so that a world is seen to move.
            var z=V(BinarySystem.Pole);
            var y=Vector3.Cross(z,Vector3.right).normalized;
            var x=Vector3.Cross(y,z);
            var rotation=Quaternion.Euler(angles.x,0,0)*Quaternion.Euler(0,0,angles.y);
            Vector3 Basis(Vector3 axis)=>x*axis.x+y*axis.y+z*axis.z;
            var back=Quaternion.Inverse(rotation);
            right=Basis(back*Vector3.right);
            up=Basis(back*Vector3.up);
            toward=Basis(back*Vector3.forward);

            if(Approach>0)
            {
                var turnTo=Quaternion.Slerp(Quaternion.LookRotation(toward,up),
                    Quaternion.LookRotation(V(globeNear),V(globeUp)),Approach);
                right=turnTo*Vector3.right;
                up=turnTo*Vector3.up;
                toward=turnTo*Vector3.forward;
            }
            var starCentre=new Vector3(0,0,Away);
            sun=new(0,0,Away,StarSize);
            // Planets first, because their moons are placed beside them.
            for(int pass=0;pass<2;pass++) for(int i=0;i<Count;i++)
            {
                int host=OceanWorld.Host(i);
                if(host<0!=(pass==0)) continue;
                int about=host<0?Ephemeris.Star:host;
                var apart=place[i]-place[about];
                var turn=math.normalize(math.cross(apart,Ephemeris.Speed(i,epoch)-Ephemeris.Speed(about,epoch)));
                double period=host<0?SolarSystem.DayOf(i):BinarySystem.Month(i);
                math.sincos(2*Math.PI*(Ahead/period%1),out double sin,out double cos);
                apart=apart*cos+math.cross(turn,apart)*sin;
                centres[i]=host<0?apart:centres[host]+apart;
                var from=host<0?starCentre:(Vector3)bodies[host];
                float reach=host<0?(float)math.length(apart)*SystemScale:Lane(i);
                var arm=Axis(V(math.normalize(apart)))*reach;
                var at=from+arm;
                bodies[i]=new(at.x,at.y,at.z,Size(i));
                arms[i]=arm;
                tangents[i]=Axis(V(math.normalize(math.cross(turn,apart))))*reach;
                tails[i]=(float)(2*Math.PI*Math.Min(.8,(host<0?Wake:MoonWake)/period));
                var light=-math.normalize(centres[i]);
                lights[i]=new((float)light.x,(float)light.y,(float)light.z,1);
            }
            pan=Vector2.zero;
            if(pivot>=0)
            {
                // Translate the entire orbital frame before making the ring
                // matrices. At the join the selected centre is (0,0,Away).
                var shift=Vector3.Lerp(((Vector3)bodies[group<0?pivot:group]-starCentre)*Near,
                    (Vector3)bodies[pivot]-starCentre,Approach);
                starCentre-=shift;
                sun=new(starCentre.x,starCentre.y,starCentre.z,StarSize);
                for(int i=0;i<Count;i++) bodies[i]-=(Vector4)shift;
                if(anchored)
                {
                    var spot=(Vector3)bodies[pivot]+Axis(V(globeNear))*Size(pivot);
                    pan=anchor-(Vector2)spot*(Focal/spot.z);
                    // After a drag or a new target, ease the offset out over
                    // the last part of the return to the centred system.
                    if(travel<Pair)
                    {
                        var wide=(Vector3)bodies[pivot]+shift+Axis(V(globeNear))*Drawn(pivot);
                        int host=OceanWorld.Host(pivot);
                        if(host>=0) wide+=arms[pivot]*((Drawn(host)+Drawn(pivot)+14)/Lane(pivot)-1);
                        pan+=((Vector2)wide*(Away/wide.z)-anchor)*(1-Near);
                    }
                }
                else if(departAt>0)
                {
                    float t=travel<departAt?travel/departAt:(Globe-travel)/(Globe-departAt);
                    pan=departPan*Mathf.SmoothStep(0,1,t);
                }
            }
            for(int i=0;i<Count;i++)
            {
                int host=OceanWorld.Host(i);
                Ring(i,host<0?starCentre:(Vector3)bodies[host],arms[i],tangents[i]);
            }
            PlaceTags();
        }
        readonly Vector3[] arms=new Vector3[Count],tangents=new Vector3[Count];
        // From the star, in metres.
        readonly double3[] centres=new double3[Count];

        // Inverse homography of the orbital plane. Its three rows turn a
        // camera ray back into (cos phase, sin phase, 1) up to a common scale.
        void Ring(int i,Vector3 root,Vector3 a,Vector3 b)
        {
            var u=Vector3.Cross(b,root);
            var v=Vector3.Cross(root,a);
            var w=Vector3.Cross(a,b);
            limits[i]=new(root.x,root.y,root.z,a.magnitude);
            var norm=1/(Away*limits[i].w);
            rowX[i]=new(u.x*norm,u.y*norm,u.z*norm,a.z);
            rowY[i]=new(v.x*norm,v.y*norm,v.z*norm,b.z);
            rowW[i]=new(w.x*norm,w.y*norm,w.z*norm,root.z);
        }

        float Extent(Vector4 body)
        {
            float slope=((Vector2)body).magnitude/body.z;
            return Focal*body.w/body.z*Mathf.Sqrt(1+slope*slope);
        }

        static float Gap(Rect r,Vector2 p)
        {
            var delta=p-r.center;
            float dx=Mathf.Max(Mathf.Abs(delta.x)-r.width*.5f,0);
            float dy=Mathf.Max(Mathf.Abs(delta.y)-r.height*.5f,0);
            return Mathf.Sqrt(dx*dx+dy*dy);
        }

        bool Fits(Rect box,int prior,float gap,int omit)
        {
            if(!Area.Contains(box.min) || !Area.Contains(box.max)) return false;
            if(FocusedWorld>=0) return Gap(box,Area.center)>Extent(bodies[FocusedWorld])+gap;
            if(Gap(box,Project(sun))<Extent(sun)+gap) return false;
            for(int j=0;j<Count;j++)
            {
                if(j<prior && tags[j].Overlaps(box)) return false;
                if(j!=omit && Gap(box,Centre(j))<Extent(bodies[j])+gap) return false;
            }
            return true;
        }

        readonly Vector2[] tagSizes=new Vector2[Count];
        internal void TagSize(int world,float width,float height) => tagSizes[world]=new(width,height);

        void PlaceTags()
        {
            // Keep the last good anchor. Comparing the label against its own
            // tangent circle used to invert the side on sub-pixel motion.
            for(int i=0;i<Count;i++)
            {
                var p=Centre(i);
                float reach=Extent(bodies[i])+10;
                var half=Vector2.Max(new Vector2(48,14),tagSizes[i]*.5f);
                tags[i]=default;
                if(!Area.Contains(p) || Approach>.6f) continue;
                // Every world in the picture has its name. A last trial takes the
                // place below, whatever it covers.
                for(int trial=0;trial<9;trial++)
                {
                    int anchor=trial==8?0:(side[i]+trial)%8;
                    var center=p+(anchor switch
                    {
                        0=>Vector2.up*(reach+half.y),
                        1=>Vector2.down*(reach+half.y),
                        2=>Vector2.right*(reach+half.x),
                        3=>Vector2.left*(reach+half.x),
                        4=>new Vector2(half.x+.7f*reach,half.y+.7f*reach),
                        5=>new Vector2(-half.x-.7f*reach,half.y+.7f*reach),
                        6=>new Vector2(half.x+.7f*reach,-half.y-.7f*reach),
                        _=>new Vector2(-half.x-.7f*reach,-half.y-.7f*reach)
                    });
                    var rect=new Rect(Mathf.Round(center.x)-half.x,Mathf.Round(center.y)-half.y,2*half.x,2*half.y);
                    if(trial<8 && !Fits(rect,i,trial==0?2:6,i)) continue;
                    tags[i]=rect;
                    side[i]=anchor;
                    break;
                }
            }
        }

        static float Entry(Vector3 ray,Vector4 sphere)
        {
            float d=sphere.w*sphere.w-Vector3.Cross(ray,sphere).sqrMagnitude;
            return d<0?float.PositiveInfinity:Vector3.Dot(ray,sphere)-Mathf.Sqrt(d);
        }

        Vector3 Ray(Vector2 cursor)
        {
            var uv=(cursor-OpticalAxis)/Focal;
            return new Vector3(uv.x,uv.y,1).normalized;
        }

        // Unit surface normal in the globe frame (right, up, toward us).
        // Keep the chart in doubles until the final pixel, especially near a pole.
        bool GlobeNormal(Vector2 cursor,out double3 n)
        {
            var offset=cursor-OpticalAxis;
            var ray=math.normalize(new double3(offset.x,-offset.y,Focal));
            double chord=Radius*Radius-Eye*Eye*math.lengthsq(ray.xy);
            n=default;
            if(chord<0) return false;
            double distance=Eye*ray.z-Math.Sqrt(chord);
            n=new double3(ray.xy*distance,Eye-ray.z*distance)/Radius;
            return true;
        }

        public bool Surface(Vector2 cursor,out double latitude,out double longitude,bool clip=true)
        {
            latitude=longitude=0;
            if(FocusedWorld<0 || clip && !Area.Contains(cursor) || !GlobeNormal(cursor,out var n)) return false;
            var point=globeRight*n.x+globeUp*n.y+globeNear*n.z;
            latitude=Math.Atan2(point.x,math.length(point.yz));
            longitude=Math.Atan2(point.z,point.y);
            return true;
        }

        void ZoomGlobe(Vector2 pointer,float next)
        {
            bool hit=Surface(pointer,out double lat,out double lon);
            travel=next;
            pan=anchored?anchor*Mathf.SmoothStep(1,0,(travel-Globe)/1.6f):Vector2.zero;
            if(flyFrom!=Vector2.zero)
            {
                float t=Mathf.InverseLerp(flyStart,goal,next);
                pointer=zoomPoint=Area.center+flyFrom*Mathf.SmoothStep(1,0,t);
                if(t>=1) flyFrom=Vector2.zero;
            }
            if(!hit || !GlobeNormal(pointer,out var n)) return;

            // Undo the new ray's latitude and longitude offsets. North stays up.
            // In the meridian plane, sin(lat) = n.y*cos(tilt) + n.z*sin(tilt).
            double radius=Math.Cos(lat);
            double meridian=Math.Sqrt(Math.Max(0,radius*radius-n.x*n.x));
            double tilt=Math.Atan2(Math.Sin(lat),meridian)-Math.Atan2(n.y,n.z);
            double around=Math.Atan2(n.x,meridian);
            globeAngles=new(tilt,lon-around);
        }

        public int Hit(Vector2 cursor)
        {
            if(!Area.Contains(cursor)) return -1;
            for(int i=0;i<Count;i++) if(tags[i].Contains(cursor)) return i;

            if(FocusedWorld>=0) return GlobeNormal(cursor,out _)?FocusedWorld:-1;
            var ray=Ray(cursor);
            int hit=-1;
            float depth=float.PositiveInfinity;
            for(int i=0;i<=Count;i++)
            {
                float entry=Entry(ray,i==Count?sun:bodies[i]);
                if(entry>=depth) continue;
                depth=entry;
                hit=i==Count?-1:i;
            }
            return hit;
        }

        public int Input(Vector2 pointer,bool press,bool held,bool released)
        {
            Hover=Hit(pointer);
            if(press)
            {
                dragging=Area.Contains(pointer);
                start=last=pointer;
                picked=Hover;
            }
            if(dragging && (held || released) && (last!=start || (pointer-start).sqrMagnitude>16))
            {
                picked=-1;
                Drag(pointer-last);
                last=pointer;
                Hover=Hit(pointer);
            }
            if(!held) dragging=false;
            int result=released && picked==Hover?picked:-1;
            if(!held) picked=-1;
            return result;
        }

        // The hand turns the globe, or the whole system when no world is in front.
        internal void Drag(Vector2 delta)
        {
            if(FocusedWorld>=0)
            {
                goal=travel;
                flyFrom=Vector2.zero;
                delta*=Eye/(Focal*Radius);
                globeAngles.x=Math.Clamp(globeAngles.x+delta.y,-Math.PI*.5,Math.PI*.5);
                globeAngles.y=Math.IEEERemainder(globeAngles.y-delta.x,2*Math.PI);
                Calculate();
                return;
            }
            delta*=.28f/Mathf.Sqrt(Zoom);
            angles=new(Mathf.Clamp(angles.x+delta.y,-88,88),Mathf.Repeat(angles.y+delta.x+180,360)-180);
            Calculate();
        }

        // Preserve the true surface point and local orbital altitude on the
        // enlarged globe. During transfer interpolate between both local charts
        // by distance from their orbital shells, including the arrival turn.
        Vector3 Vessel(Expedition game,int target)
        {
            int home=OceanWorld.World;
            double time=BinarySystem.Time;
            var start=BinarySystem.Centre(home,time);
            var offset=game.Route.Active?game.Route.BarycentricPosition-start:
                game.InOrbit?game.Path.BarycentricPosition-start:
                (OceanWorld.RadiusOf(home)+game.Altitude)*new double3(Math.Sin(game.Latitude),
                    Math.Cos(game.Latitude)*Math.Cos(game.SurfaceAngle),Math.Cos(game.Latitude)*Math.Sin(game.SurfaceAngle));
            Vector3 Relative(int world,double3 p,float altitude)=>
                (Vector3)bodies[world]+Axis(V(math.normalizesafe(p)))*(bodies[world].w+altitude);
            float Local(int world)=>bodies[world].w/(float)OceanWorld.RadiusOf(world);
            float local=Local(home);
            // Out to the partner of a pair the chart is stretched.
            int moon=OceanWorld.Host(home)>=0?home:OceanWorld.Moon(home);
            float gap=moon<0?0:(float)Gap(moon);
            float stretch=moon<0?0:Lane(moon)/gap;
            if(!game.Route.Active || game.Route.OrbitalHop)
            {
                float altitude=(float)(math.length(offset)-OceanWorld.RadiusOf(home));
                float close=Mathf.Min(altitude,200000);
                float pair=Mathf.Clamp(altitude-close,0,gap);
                return Relative(home,offset,close*local+pair*stretch+(altitude-close-pair)*SystemScale);
            }
            var remaining=offset-BinarySystem.Separation(home,target,time);
            double Shell(int world)=>OceanWorld.RadiusOf(world)+ProximityFlight.OrbitHeightOf(world);
            double a=math.max(0,math.length(offset)-Shell(home)), b=math.max(0,math.length(remaining)-Shell(target));
            return Vector3.Lerp(Relative(home,offset,ProximityFlight.OrbitHeightOf(home)*local),
                Relative(target,remaining,ProximityFlight.OrbitHeightOf(target)*Local(target)),
                (float)(a/math.max(1,a+b)));
        }

        Rect ShipLabel(Vector2 p,bool hidden,Rect card)
        {
            float h=hidden?21:13;
            if(card.width>0)
                card=Rect.MinMaxRect(card.xMin-10,card.yMin-10,card.xMax+10,card.yMax+10);
            for(int trial=0;trial<8;trial++)
            {
                int i=(trial+beaconSide)%8;
                float run=(i<4?106:185)*(i%2==0?1:-1);
                float rise=(i%4<2?-1:1)*39;
                var box=new Rect(Mathf.Round(p.x+run)-48,Mathf.Round(p.y+rise)-h,96,2*h);
                if(card.width>0 && card.Overlaps(box) || !Fits(box,Count,trial==0?1:5,-1)) continue;
                beaconSide=i;
                return box;
            }
            float dx=p.x>=Area.center.x?-1:1;
            var tag=new Rect(Mathf.Clamp(p.x+88*dx-48,Area.x+1,Area.xMax-97),
                Mathf.Clamp(p.y-39-h,Area.y+1,Area.yMax-2*h-1),96,2*h);
            if(card.width==0 || !card.Overlaps(tag)) return tag;

            // At high zoom the globe fills the view. Keep the label on the
            // map and choose the free edge of the card nearest the ship.
            float best=float.PositiveInfinity;
            void TryEdge(float x,float y)
            {
                var box=new Rect(x,y,96,2*h);
                if(!Area.Contains(box.min) || !Area.Contains(box.max)) return;
                float distance=(box.center-p).sqrMagnitude;
                if(distance>=best) return;
                best=distance;
                tag=box;
            }
            var origin=tag.position;
            TryEdge(origin.x,card.yMin-tag.height);
            TryEdge(origin.x,card.yMax);
            TryEdge(card.xMin-tag.width,origin.y);
            TryEdge(card.xMax,origin.y);
            return tag;
        }

        // A hollow contact marks the far side. When another globe is being
        // examined, keep a bearing to the ship at the viewport boundary.
        Rect LocateShip(Expedition game,int target,out bool hidden)
        {
            Vector3 vessel=Vessel(game,target);
            var ray=vessel.normalized;
            float depth=vessel.magnitude-.2f;
            if(FocusedWorld>=0) hidden=Entry(ray,bodies[FocusedWorld])<depth;
            else
            {
                hidden=Entry(ray,sun)<depth;
                for(int i=0;i<Count;i++) hidden|=Entry(ray,bodies[i])<depth;
            }
            var marker=Project(vessel);
            var delta=marker-Area.center;
            float edge=Mathf.Max(Mathf.Abs(delta.x)/(Area.width*.5f-16),Mathf.Abs(delta.y)/(Area.height*.5f-16));
            if(edge>1)
            {
                marker=Area.center+delta/edge;
                hidden=false;
            }
            var tag=ShipLabel(marker,hidden,game.Map.VisibleSpotCard);
            var end=tag.center+Vector2.right*(tag.center.x>marker.x?-48:48);
            marker-=Area.position;
            end-=Area.position;
            material.SetVector("_Vessel",new(marker.x,marker.y,end.x,end.y));
            material.SetVector("_Bearing",edge>1?delta.normalized:Vector2.zero);
            material.SetFloat("_HiddenShip",hidden?1:0);
            return tag;
        }

        internal Vector2 ProjectOrbit(double3 position,out bool hidden)
        {
            var point=(Vector3)bodies[FocusedWorld]+Axis(V(position*(Radius/OceanWorld.RadiusOf(FocusedWorld))));
            hidden=Entry(point.normalized,bodies[FocusedWorld])<point.magnitude;
            return point.z>0?Project(point):new Vector2(float.NaN,float.NaN);
        }

        // Inverse of Surface. Test against the camera, not the hemisphere
        // through the centre, so points at the far limb stay occluded.
        public bool ProjectSurface(double lat,double lon,out Vector2 point,bool clip=true)
        {
            point=default;
            if(FocusedWorld<0) return false;
            var normal=new double3(Math.Sin(lat),Math.Cos(lat)*Math.Cos(lon),Math.Cos(lat)*Math.Sin(lon));
            double near=math.dot(normal,globeNear);
            if(near*Eye<=Radius) return false;
            double scale=(double)Focal*Radius/(Eye-near*Radius);
            point=OpticalAxis+new Vector2((float)(scale*math.dot(normal,globeRight)),(float)(-scale*math.dot(normal,globeUp)));
            return !clip || Area.Contains(point);
        }

        // See-through turns the space around the globes to glass, for a visor.
        public void Draw(float scale,int selected,int target,Expedition game,float seeThrough=0,bool rehearse=false)
        {
            if(!material)
            {
                var shader=Resources.Load<Shader>("StarMap");
                if(!shader || !shader.isSupported) return;
                material=new Material(shader);
            }
            // The terrain and live cloud pass is expensive on Retina displays.
            float density=rehearse?32f/Area.width:Mathf.Min(Mathf.Clamp(scale,1,2),2048f/Area.width);
            int width=Mathf.RoundToInt(Area.width*density);
            int height=Mathf.Max(1,Mathf.RoundToInt(Area.height*density));
            if(!frame || frame.width!=width || frame.height!=height)
            {
                ReleaseFrame();
                frame=new RenderTexture(width,height,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                    { name="System chart" };
            }
            var axis=OpticalAxis-Area.position;
            bool showShip=!Local && (FocusedWorld<0 || FocusedWorld==OceanWorld.World &&
                !game.Route.InTransitSpace && (!game.Route.Active || game.Route.OrbitalHop));
            bool hidden=false;
            var tag=showShip?LocateShip(game,target,out hidden):default;
            material.SetFloat("_Globe",FocusedWorld);
            material.SetVector("_Approach",new Vector4(pivot,Approach,0,0));
            material.SetFloat("_GroundMap",Local?1:0);
            material.SetFloat("_SeeThrough",seeThrough);
            material.SetFloat("_ShowShip",showShip?1:0);
            material.SetVector("_PlotSize",Area.size);
            material.SetVector("_Lens",new(axis.x,axis.y,Focal,scale));
            material.SetVectorArray("_Bodies",bodies);
            material.SetVectorArray("_RingLimit",limits);
            material.SetVectorArray("_RingX",rowX);
            material.SetVectorArray("_RingY",rowY);
            material.SetVectorArray("_RingW",rowW);
            material.SetFloatArray("_RingTail",tails);
            // Every world in full light, from where the star stands on the chart.
            if(FocusedWorld>=0)
            {
                Vector3 light=SolarSystem.AtWorld(FocusedWorld,BinarySystem.Time).PlanetDirection;
                lights[FocusedWorld]=new(light.x,light.y,light.z,1);
            }
            material.SetVectorArray("_Sun",lights);
            material.SetVectorArray("_Transit",FocusedWorld>=0?FlightScenery.Transits:shadows);
            material.SetVector("_PlotStar",sun);
            material.SetVector("_PlotRight",right);
            material.SetVector("_PlotUp",up);
            material.SetVector("_PlotNear",toward);
            material.SetVector("_Selection",new Vector4(selected,Hover,OceanWorld.World,target));
            var saved=RenderTexture.active;
            Graphics.Blit(Texture2D.whiteTexture,frame,material);
            RenderTexture.active=saved;
            if(rehearse) { ReleaseFrame(); return; }
            GUI.DrawTexture(Area,frame);
            game.Map.GroundChart(game);
            if(!showShip) return;
            label??=new GUIStyle(GUIStyle.none) {font=game.avionics.Typeface,fontSize=14,alignment=TextAnchor.MiddleCenter};
            var tint=GUI.color;
            GUI.color=CabinLight.Overlay;
            GUI.DrawTexture(tag,Texture2D.whiteTexture);
            GUI.color=tint;
            label.normal.textColor=label.hover.textColor=CabinLight.Sounding;
            if(hidden) tag.height=24;
            GUI.Label(tag,Fleet.Active.Plate,label);
            if(hidden)
            {
                label.fontSize=11;
                tag.y+=18;
                GUI.Label(tag,"FAR SIDE",label);
                label.fontSize=14;
            }
        }
    }
}
