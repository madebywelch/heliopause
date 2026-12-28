using System;
using Unity.Mathematics;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A perspective camera in chart units. The ring round the star and its
    // three stations are to scale. The globes are enlarged for legibility, and
    // so is the path of the lighter partner of a pair, which would otherwise
    // run inside the larger globe.
    sealed class StarPlot : IDisposable
    {
        const int Count=OceanWorld.WorldCount;
        const float Eye=835, Separation=300, Radius=49, SystemScale=(float)(Separation/SolarSystem.Distance);
        // In proportion to one another. A satellite would be a speck.
        static float Size(int world)=>OceanWorld.Parent(world)>=0?15:Radius*(float)(OceanWorld.RadiusOf(world)/2_000_000);
        // Rime and Lumen fall round each other. Lumen is thirteen times heavier.
        static int Host(int world)=>world==3?2:OceanWorld.Parent(world);
        static float Lane(int world)=>Size(world)+Size(Host(world))+16;
        readonly Vector4[] bodies=new Vector4[Count], limits=new Vector4[Count+1];
        readonly Vector4[] rowX=new Vector4[Count+1],rowY=new Vector4[Count+1],rowW=new Vector4[Count+1];
        readonly Rect[] tags=new Rect[Count];
        readonly int[] side=new int[Count];
        public Rect Area {get;private set;}
        public int FocusedWorld {get;private set;}=-1;
        float systemZoom=1, globeZoom=1;
        public float Zoom=>FocusedWorld<0?systemZoom:globeZoom;
        public int Hover {get; private set;}=-1;
        public Vector2 Centre(int world)=>Project(bodies[world]);
        public Rect Tag(int world)=>tags[world];
        Vector3 right,up,toward;
        Vector2 angles,pan,start,last;
        Vector4 sun;
        Vector2 globeAngles;
        Vector2 OpticalAxis=>FocusedWorld<0?Area.center+pan:Area.center;
        float Focal=>Zoom*Eye*(FocusedWorld<0?1:Area.height*.39f/Radius);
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

        public void Reset()
        {
            angles=new(14,6);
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
            globeAngles=new((float)latitude,(float)longitude);
            globeZoom=1;
            dragging=false;
            picked=Hover=-1;
            Calculate();
        }

        // Bring a point to the centre without touching the zoom.
        public void Turn(double latitude,double longitude)
        {
            globeAngles=new((float)latitude,(float)longitude);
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
            Area=new(-extra,88,906+extra,588);
            if(FocusedWorld>=0)
            {
                // In the shared planetary frame the north pole is +X. The
                // forward ray goes through the selected surface coordinate.
                float lat=globeAngles.x,lon=globeAngles.y;
                right=new(0,-Mathf.Sin(lon),Mathf.Cos(lon));
                toward=new(Mathf.Sin(lat),Mathf.Cos(lat)*Mathf.Cos(lon),Mathf.Cos(lat)*Mathf.Sin(lon));
                up=Vector3.Cross(toward,right);
                bodies[FocusedWorld]=new(0,0,Eye,Radius);
                Array.Clear(tags,0,tags.Length);
                return;
            }
            double epoch=BinarySystem.Time;
            var place=Ephemeris.Places(epoch);
            var star=place[Ephemeris.Star];
            // Follow the stations round the star, so that the chart always
            // opens on the same picture.
            var z=V(math.normalize(math.cross(place[1]-star,place[2]-star)));
            var y=V(math.normalize(math.normalize(place[1]-star)+math.normalize(place[2]-star)));
            var x=Vector3.Cross(y,z);
            var rotation=Quaternion.Euler(angles.x,angles.y,0);
            Vector3 Basis(Vector3 axis)=>x*axis.x+y*axis.y+z*axis.z;
            right=Basis(rotation*Vector3.right);
            up=Basis(rotation*Vector3.up);
            toward=Basis(rotation*Vector3.forward);

            // The middle of the picture lies between the star and Vesper.
            var starCentre=new Vector3(0,0,Eye)-Axis(y)*178;
            sun=new(starCentre.x,starCentre.y,starCentre.z,39);
            for(int i=0;i<Count;i++)
            {
                int host=Host(i);
                if(host<0)
                {
                    var at=starCentre+Axis(V((place[i]-star)*SystemScale));
                    bodies[i]=new(at.x,at.y,at.z,Size(i));
                    limits[i]=default;
                    continue;
                }
                var from=(Vector3)bodies[host];
                var apart=place[i]-place[host];
                var moving=BinarySystem.Velocity(i,epoch)-BinarySystem.Velocity(host,epoch);
                var reach=Axis(V(math.normalize(apart)))*Lane(i);
                var ahead=Axis(V(math.normalize(moving-apart*(math.dot(moving,apart)/math.lengthsq(apart)))))*Lane(i);
                var partner=from+reach;
                bodies[i]=new(partner.x,partner.y,partner.z,Size(i));
                Ring(i,from,reach,ahead);
            }
            var radial=(Vector3)bodies[0]-starCentre;
            Ring(Count,starCentre,radial,Vector3.Cross(Axis(z),radial));
            PlaceTags();
        }

        // Inverse homography of the orbital plane. Its three rows turn a
        // camera ray back into (cos phase, sin phase, 1) up to a common scale.
        void Ring(int i,Vector3 root,Vector3 a,Vector3 b)
        {
            var u=Vector3.Cross(b,root);
            var v=Vector3.Cross(root,a);
            var w=Vector3.Cross(a,b);
            limits[i]=new(root.x,root.y,root.z,a.magnitude);
            var norm=1/(Eye*limits[i].w);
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

        void PlaceTags()
        {
            // Keep the last good anchor. Comparing the label against its own
            // tangent circle used to invert the side on sub-pixel motion.
            for(int i=0;i<Count;i++)
            {
                var p=Centre(i);
                float reach=Extent(bodies[i])+14;
                tags[i]=default;
                if(!Area.Contains(p)) continue;
                for(int trial=0;trial<4;trial++)
                {
                    int anchor=(side[i]+trial)%4;
                    var center=p+(anchor switch
                    {
                        0=>Vector2.up*(reach+14),
                        1=>Vector2.down*(reach+14),
                        2=>Vector2.right*(reach+48),
                        _=>Vector2.left*(reach+48)
                    });
                    var rect=new Rect(Mathf.Round(center.x)-48,Mathf.Round(center.y)-14,96,28);
                    if(!Fits(rect,i,trial==0?6:12,i)) continue;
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

        public bool Surface(Vector2 cursor,out double latitude,out double longitude)
        {
            latitude=longitude=0;
            if(FocusedWorld<0 || !Area.Contains(cursor)) return false;
            var ray=Ray(cursor);
            var body=bodies[FocusedWorld];
            float t=Entry(ray,body);
            if(!float.IsFinite(t)) return false;
            var n=(t*ray-(Vector3)body).normalized;
            var point=right*n.x-up*n.y-toward*n.z;
            latitude=Math.Asin(Math.Clamp(point.x,-1,1));
            longitude=Math.Atan2(point.z,point.y);
            return true;
        }

        public int Hit(Vector2 cursor)
        {
            if(!Area.Contains(cursor)) return -1;
            for(int i=0;i<Count;i++) if(tags[i].Contains(cursor)) return i;

            var ray=Ray(cursor);
            if(FocusedWorld>=0) return float.IsFinite(Entry(ray,bodies[FocusedWorld]))?FocusedWorld:-1;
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
                globeZoom=Mathf.Clamp(globeZoom*Mathf.Exp(Mathf.Clamp(wheel,-1,1)*.22f),.6f,40);
            else if(Area.Contains(pointer) && wheel!=0)
            {
                // Track the old lens first. Reading the focus through a new
                // focal length makes the surface drift away on each tick.
                float old=Zoom;
                int hit=Hit(pointer);
                if(hit>=0 && wheel>0) pivot=hit;
                var focus=pivot>=0?Centre(pivot):pointer;
                systemZoom=Mathf.Clamp(Zoom*Mathf.Exp(Mathf.Clamp(wheel,-1,1)*.17f),1,6);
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
                globeAngles.x=Mathf.Clamp(globeAngles.x+delta.y,-Mathf.PI*.5f,Mathf.PI*.5f);
                globeAngles.y=Mathf.Repeat(globeAngles.y-delta.x+Mathf.PI,2*Mathf.PI)-Mathf.PI;
                Calculate();
                return;
            }
            delta*=.28f/Mathf.Sqrt(Zoom);
            var focus=pivot>=0?Centre(pivot):default;
            angles=new(Mathf.Repeat(angles.x-delta.y+180,360)-180,Mathf.Repeat(angles.y-delta.x+180,360)-180);
            Calculate();
            if(pivot<0) return;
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
            int mate=home switch { 0=>4, 2=>3, 3=>2, 4=>0, _=>-1 };
            float gap=mate<0?0:(float)BinarySystem.Distance(home,mate);
            float stretch=mate<0?0:Lane(Math.Max(home,mate))/gap;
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

        // Inverse of Surface. Test against the camera, not the hemisphere
        // through the centre, so points at the far limb stay occluded.
        public bool ProjectSurface(double lat,double lon,out Vector2 point)
        {
            point=default;
            if(FocusedWorld<0) return false;
            var normal=Axis(V(new double3(Math.Sin(lat),Math.Cos(lat)*Math.Cos(lon),Math.Cos(lat)*Math.Sin(lon))));
            var position=(Vector3)bodies[FocusedWorld]+normal*Radius;
            if(Vector3.Dot(position,normal)>=0) return false;
            point=Project(position);
            return Area.Contains(point);
        }

        Vector4 Depot(Expedition game)
        {
            if(FocusedWorld<0) return default;
            var job=FreightRoute.ForWorld(game.Manifest,FocusedWorld);
            if(job==null) return default;
            StarMap.DepotPosition(job,out double lat,out double lon);
            if(!ProjectSurface(lat,lon,out var point)) return default;
            point-=Area.position;
            return new(point.x,point.y,1,job.PickupLeg?1:0);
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
            bool showShip=FocusedWorld<0 || FocusedWorld==OceanWorld.World &&
                !game.Route.InTransitSpace && (!game.Route.Active || game.Route.OrbitalHop);
            bool hidden=false;
            var tag=showShip?LocateShip(game,target,out hidden):default;
            material.SetFloat("_Globe",FocusedWorld);
            material.SetFloat("_SeeThrough",seeThrough);
            material.SetFloat("_ShowShip",showShip?1:0);
            material.SetVector("_Depot",Depot(game));
            material.SetVector("_PlotSize",Area.size);
            material.SetVector("_Lens",new(axis.x,axis.y,Focal,scale));
            material.SetVectorArray("_Bodies",bodies);
            material.SetVectorArray("_RingLimit",limits);
            material.SetVectorArray("_RingX",rowX);
            material.SetVectorArray("_RingY",rowY);
            material.SetVectorArray("_RingW",rowW);
            material.SetVector("_PlotStar",sun);
            material.SetVector("_PlotRight",right);
            material.SetVector("_PlotUp",up);
            material.SetVector("_PlotNear",toward);
            material.SetVector("_Selection",new Vector4(selected,Hover,OceanWorld.World,target));
            var saved=RenderTexture.active;
            Graphics.Blit(Texture2D.whiteTexture,frame,material);
            RenderTexture.active=saved;
            GUI.DrawTexture(Area,frame);
            if(!showShip) return;
            label??=new GUIStyle(GUIStyle.none) {font=game.avionics.Typeface,fontSize=14,alignment=TextAnchor.MiddleCenter};
            var tint=GUI.color;
            GUI.color=new Color(.006f,.035f,.036f,.90f);
            GUI.DrawTexture(tag,Texture2D.whiteTexture);
            GUI.color=tint;
            label.normal.textColor=label.hover.textColor=new Color(.48f,1,.88f);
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
