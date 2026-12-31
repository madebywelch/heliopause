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
        const float Eye=835, Away=2600, Outer=405, Radius=49, StarSize=27;
        static readonly float SystemScale=(float)(Outer/SolarSystem.MeanDistance(2));
        // Hours of the path behind a planet and behind a moon.
        const double Wake=24*3600, MoonWake=6*3600;
        const float PairLane=56, PairZoom=5.2f, PairSeconds=.75f;
        // The planet whose moon and ring are in the picture together.
        public int Family {get;private set;}=-1;
        int group=-1;       // The last family, while the camera is still on its way out
        float near, pairScale=1;
        float Near { get { float t=Mathf.Clamp01(near); return t*t*(3-2*t); } }
        public bool Moving => near>0 && near<1;
        public static int Group(int world)=>world<0?-1:OceanWorld.Host(world)>=0?OceanWorld.Host(world):OceanWorld.Moon(world)>=0?world:-1;
        bool Grown(int world)=>near>0 && Group(world)==group;
        // Of the chart alone, where all are too large, and at their true size beside the ring.
        static float Drawn(int world)=>Mathf.Max(8,24*(float)(OceanWorld.RadiusOf(world)/2_000_000));
        static double Gap(int world)=>BinarySystem.Distance(world,OceanWorld.Host(world));
        float Size(int world)=>Grown(world)
            ? Mathf.Lerp(Drawn(world),PairLane*(float)(OceanWorld.RadiusOf(world)/Gap(OceanWorld.Moon(group))),Near) : Drawn(world);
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
        public int FocusedWorld {get;private set;}=-1;
        readonly float[] tails=new float[Count+1];
        readonly Vector4[] lights=new Vector4[Count], shadows=new Vector4[Count];
        float systemZoom=1, globeZoom=1;
        public float Zoom=>FocusedWorld>=0?globeZoom:
            Mathf.Exp(Mathf.Lerp(Mathf.Log(systemZoom),Mathf.Log(PairZoom*pairScale),Near));
        public int Hover {get; private set;}=-1;
        public Vector2 Centre(int world)=>Project(bodies[world]);
        public Rect Tag(int world)=>tags[world];
        Vector3 right,up,toward;
        Vector2 angles,pan,start,last;
        Vector4 sun;
        double2 globeAngles;
        double3 globeRight,globeUp,globeNear;
        // At the centre of Vesper, about 25 cm per chart pixel at full zoom.
        const float GlobeLimit=32768;
        public double GroundWidth=>OceanWorld.RadiusOf(FocusedWorld)*(Eye-Radius)*Area.width/(Focal*Radius);
        int walkingWorld=-1;
        internal bool Local=>FocusedWorld>=0 && FocusedWorld==walkingWorld && GroundWidth<=3000;

        internal void OpenGround()
        {
            walkingWorld=FocusedWorld;
            // A constant ground scale keeps the same reach above and below
            // the player on wider screens. The sides reveal more land.
            globeZoom=Mathf.Clamp((float)(GroundWidth/Area.width/.38),1,GlobeLimit);
            Calculate();
        }

        Vector2 OpticalAxis
        {
            get
            {
                if(FocusedWorld>=0) return Area.center;
                if(near<=0) return Area.center+pan;
                var host=bodies[group];
                return Area.center+Vector2.Lerp(pan,-(Vector2)host*(Focal/host.z),Near);
            }
        }
        float Focal=>FocusedWorld<0?Zoom*Away:Zoom*Eye*Area.height*.39f/Radius;
        int picked=-1,pivot=-1;
        int beaconSide;
        bool dragging;
        Material material;
        RenderTexture frame;
        GUIStyle label;

        public void ReleaseFrame()
        {
            if(frame) { frame.Release(); Object.Destroy(frame); }
            frame=null;
        }

        public void Dispose()
        {
            ReleaseFrame();
            if(material) Object.Destroy(material);
            material=null;
        }

        public void Reset(bool keepWalking=false)
        {
            if(!keepWalking) walkingWorld=-1;
            angles=new(-57,24);
            Family=group=-1;
            near=0;
            Ahead=0;
            pan=Vector2.zero;
            FocusedWorld=-1;
            systemZoom=1;
            dragging=false;
            picked=Hover=pivot=-1;
            beaconSide=0;
            Array.Clear(side,0,side.Length);
        }

        // The globe has its own lens. Returning to the chart preserves the
        // original camera, including a pilot's manually zoomed orbit view.
        public void Focus(int world,double latitude=0,double longitude=0)
        {
            FocusedWorld=world;
            globeAngles=new(latitude,longitude);
            globeZoom=1;
            dragging=false;
            picked=Hover=-1;
            Calculate();
        }

        // Move the camera in until a planet, its moon and the ring fill the picture.
        public void Enter(int planet)
        {
            FocusedWorld=-1;
            if(group!=planet) near=0;
            Family=group=planet;
            pairScale=1;
            dragging=false;
            picked=Hover=-1;
        }

        // One step out: globe, planet with its moon, whole system.
        public void Back()
        {
            int from=FocusedWorld;
            dragging=false;
            picked=Hover=-1;
            if(from<0) { Family=-1; return; }
            FocusedWorld=-1;
            Family=Group(from);
            pairScale=1;
            if(Family>=0) (group,near)=(Family,1);
            Calculate();
        }

        // Nothing is left to zoom out of.
        public bool Widest=>FocusedWorld>=0?globeZoom<=.61f:Family>=0 && pairScale<=1.01f;
        // Nearer than the picture of the system or of the pair should come.
        public bool Closest=>FocusedWorld<0 && (Family>=0?pairScale>=2:systemZoom>=3);
        // The world that the wheel is on. The picture slides away under a cursor that
        // rests, so the next notch still means the same one.
        Vector2 notched;
        public int Sought(Vector2 cursor)=>pivot>=0 && Family<0 && (cursor-notched).sqrMagnitude<=16?pivot:Hit(cursor);

        // The camera on its way, and the clock of the chart. It runs ahead while the
        // key is held and falls back to the present when it is let go.
        public void Tick(float dt,bool run)
        {
            near=Mathf.MoveTowards(near,Family>=0?1:0,dt/PairSeconds);
            if(near<=0) group=Family;
            Ahead=run && FocusedWorld<0 ? Ahead+dt*Mathf.Lerp(5,16,(float)Ahead/120000)*3600 :
                Ahead<60 ? 0 : Ahead*Math.Exp(-6*dt);
        }

        // Bring a point to the centre without touching the zoom.
        public void Turn(double latitude,double longitude)
        {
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
            if(FocusedWorld>=0)
            {
                // In the shared planetary frame the north pole is +X. The
                // forward ray goes through the selected surface coordinate.
                double lat=globeAngles.x,lon=globeAngles.y;
                globeRight=new(0,-Math.Sin(lon),Math.Cos(lon));
                globeNear=new(Math.Sin(lat),Math.Cos(lat)*Math.Cos(lon),Math.Cos(lat)*Math.Sin(lon));
                globeUp=math.cross(globeNear,globeRight);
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
                Ring(i,from,arm,Axis(V(math.normalize(math.cross(turn,apart))))*reach);
                tails[i]=(float)(2*Math.PI*Math.Min(.8,(host<0?Wake:MoonWake)/period));
                var light=-math.normalize(centres[i]);
                lights[i]=new((float)light.x,(float)light.y,(float)light.z,1);
            }
            PlaceTags();
        }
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
                if(!Area.Contains(p)) continue;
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
            var offset=cursor-Area.center;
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

        void ZoomGlobe(Vector2 pointer,float wheel)
        {
            float next=Mathf.Clamp(globeZoom*Mathf.Exp(Mathf.Clamp(wheel,-1,1)*.22f),.6f,GlobeLimit);
            // Zooming back out keeps the centre fixed as the globe shrinks.
            if(next<=globeZoom || !Surface(pointer,out double lat,out double lon))
            {
                globeZoom=next;
                return;
            }
            globeZoom=next;
            if(!GlobeNormal(pointer,out var n)) return;

            // Undo the new ray's latitude and longitude offsets. North stays up.
            // In the meridian plane, sin(lat) = n.y*cos(tilt) + n.z*sin(tilt).
            double radius=Math.Cos(lat);
            double meridian=Math.Sqrt(Math.Max(0,radius*radius-n.x*n.x));
            double tilt=Math.Atan2(Math.Sin(lat),meridian)-Math.Atan2(n.y,n.z);
            double around=Math.Atan2(n.x,meridian);
            globeAngles=new(tilt,lon-around);
            Calculate();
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

        public int Input(Vector2 pointer,bool press,bool held,bool released,float wheel)
        {
            if(FocusedWorld>=0 && Area.Contains(pointer) && wheel!=0)
                ZoomGlobe(pointer,wheel);
            else if(Area.Contains(pointer) && wheel!=0 && Family>=0)
            {
                pairScale=Mathf.Clamp(pairScale*Mathf.Exp(Mathf.Clamp(wheel,-1,1)*.17f),1,2);
                PlaceTags();
            }
            else if(Area.Contains(pointer) && wheel!=0 && near<=0)
            {
                // Track the old lens first. Reading the focus through a new
                // focal length makes the surface drift away on each tick.
                float old=Zoom;
                int hit=Sought(pointer);
                notched=pointer;
                if(hit>=0 && wheel>0) pivot=hit;
                var focus=pivot>=0?Centre(pivot):pointer;
                systemZoom=Mathf.Clamp(Zoom*Mathf.Exp(Mathf.Clamp(wheel,-1,1)*.17f),1,8);
                if(Zoom==1)
                {
                    pivot=-1;
                    pan=Vector2.zero;
                }
                else if(Zoom<old) pan*=(Zoom-1)/(old-1);
                else if(pivot>=0)
                {
                    float weight=1-Mathf.Pow(old/Zoom,1.6f);
                    pan+=Vector2.Lerp(focus,Area.center,weight)-Centre(pivot);
                }
                else
                {
                    var anchor=pointer-Area.center;
                    pan=anchor+(pan-anchor)*(Zoom/old);
                }
                PlaceTags();
            }
            Hover=Hit(pointer);
            if(press)
            {
                dragging=Area.Contains(pointer);
                start=last=pointer;
                picked=Hover;
                if(FocusedWorld<0 && Zoom>1 && Hover>=0) pivot=Hover;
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
                delta*=Eye/(Focal*Radius);
                globeAngles.x=Math.Clamp(globeAngles.x+delta.y,-Math.PI*.5,Math.PI*.5);
                globeAngles.y=Math.IEEERemainder(globeAngles.y-delta.x,2*Math.PI);
                Calculate();
                return;
            }
            delta*=.28f/Mathf.Sqrt(Zoom);
            var focus=pivot>=0?Centre(pivot):default;
            angles=new(Mathf.Clamp(angles.x+delta.y,-88,88),Mathf.Repeat(angles.y+delta.x+180,360)-180);
            Calculate();
            if(pivot<0 || near>0) return;
            pan+=focus-Centre(pivot);
            PlaceTags();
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

        Rect ShipLabel(Vector2 p,bool hidden)
        {
            float h=hidden?21:13;
            for(int trial=0;trial<8;trial++)
            {
                int i=(trial+beaconSide)%8;
                float run=(i<4?106:185)*(i%2==0?1:-1);
                float rise=(i%4<2?-1:1)*39;
                var box=new Rect(Mathf.Round(p.x+run)-48,Mathf.Round(p.y+rise)-h,96,2*h);
                if(!Fits(box,Count,trial==0?1:5,-1)) continue;
                beaconSide=i;
                return box;
            }
            float dx=p.x>=Area.center.x?-1:1;
            return new Rect(Mathf.Clamp(p.x+88*dx-48,Area.x+1,Area.xMax-97),
                Mathf.Clamp(p.y-39-h,Area.y+1,Area.yMax-2*h-1),96,2*h);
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
            var tag=ShipLabel(marker,hidden);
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
            point=Area.center+new Vector2((float)(scale*math.dot(normal,globeRight)),(float)(-scale*math.dot(normal,globeUp)));
            return !clip || Area.Contains(point);
        }

        // See-through turns the space around the globes to glass, for a visor.
        public void Draw(float scale,int selected,int target,Expedition game,float seeThrough=0)
        {
            if(!material)
            {
                var shader=Resources.Load<Shader>("StarMap");
                if(!shader || !shader.isSupported) return;
                material=new Material(shader);
            }
            // The terrain and live cloud pass is expensive on Retina displays.
            float density=Mathf.Min(Mathf.Clamp(scale,1,2),2048f/Area.width);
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
