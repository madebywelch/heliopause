using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Transfer
    {
        // Preview the same candidate capture point as Begin. The actual point
        // is committed only when the lane opens and the drive engages.
        internal bool Insertion(int world,out double latitude,out double longitude)
        {
            bool valid=true;
            double3 radial;
            if(Active && arrival.World==world) radial=math.normalize(arrival.RelativePosition);
            else valid=Daylight(OceanWorld.World,world,BinarySystem.Time,out radial);
            latitude=math.asin(math.clamp(radial.x,-1,1));
            longitude=math.atan2(radial.z,radial.y);
            return valid;
        }
    }

    public sealed partial class StarMap : IDisposable
    {
        readonly StarPlot plot=new();
        readonly Rect close=new(1062,19,190,42), placesButton=new(536,19,132,42);
        int PathWorld=>FocusedWorld>=0?FocusedWorld:plot.Family;
        bool CompactPath=>placesOpen || FocusedWorld<0;
        Rect PathRow(int level)=>CompactPath?new(Left,16+level*52,208,48):new(Left+26,46+level*108,242,76);
        Rect systemPath=>PathRow(0);
        Rect worldPath=>PathRow(1);
        Rect groundPath=>PathRow(2);
        Rect PathBounds=>Rect.MinMaxRect(systemPath.x,systemPath.y,systemPath.xMax,
            GroundPathVisible?groundPath.yMax:PathWorld>=0?worldPath.yMax:systemPath.yMax);
        bool inspecting,placesOpen,expanded;
        bool Inspecting=>inspecting && !Naming && !plot.Local;
        // Leave a selected world on the right visible beside its card.
        float cardLeft=>FocusedWorld<0 && !placesOpen && plot.Tag(SelectedWorld).xMax>894?Left:906;
        Rect inspector=>new(cardLeft,144,348,set.y-144+(FocusedWorld>=0?138:94));
        Rect more=>new(cardLeft+23,set.y-52,302,40);
        Rect dismiss=>new(cardLeft+254,157,71,36);
        Rect set=>new(cardLeft+23,expanded?566:448,142,45);
        Rect jump=>new(cardLeft+175,set.y,150,45);
        readonly Color field=CabinLight.Hull, panel=CabinLight.Raised,
            rule=CabinLight.Rule, paper=CabinLight.Porcelain, muted=CabinLight.Rain,
            aqua=CabinLight.Sounding, gold=CabinLight.Cabin, warning=CabinLight.Flare;
        GUIStyle label;
        Expedition owner;
        bool aligning;
        Vector2 pointer,clickPoint;
        int clickWorld=-1;
        double clickTime;
        public bool Open => owner!=null;
        public int SelectedWorld { get; private set; }
        public float Zoom => plot.Zoom;
        public int FocusedWorld => plot.FocusedWorld;
        static float Scale => Mathf.Min(Screen.width/1280f,Instruments.WindowHeight/800f);
        internal static float ExtraWidth => Scale>0?Mathf.Max(0,Screen.width/Scale-1280):0;
        // Extend the chart and both bars to the left on wider displays.
        // Ship services retain their centred columns.
        float Left=>FreightOpen?28:28-ExtraWidth;
        Vector2 Origin => new((Screen.width-1280*Scale)*(FreightOpen?.5f:1),(Instruments.WindowHeight-800*Scale)*.5f);
        Vector2 Pixel(Vector2 point)
        {
            var p=Origin+point*Scale;
            return new(p.x,Screen.height-p.y);
        }
        Rect Pixels(Rect r) => new(Pixel(new Vector2(r.xMin,r.yMax)),r.size*Scale);
        public Vector2 WorldPixel(int world)=>Pixel(plot.Centre(world));
        public Rect WorldLabel(int world)=>Pixels(plot.Tag(world));
        internal Rect PlacesButton=>Pixels(placesButton);
        internal Rect SystemPathButton=>Pixels(systemPath);
        internal Rect WorldPathButton=>Pixels(worldPath);
        public Rect WaypointButton=>Pixels(SpotVisible?SpotAction(spotCard):set);
        public Rect JumpButton=>Pixels(SpotVisible?SpotAction(spotCard):jump);
        public Rect Services=>FreightOpen?repairButton:freight;
        public Rect ServicesButton=>Pixels(Services);
        static readonly Rect restock=new(920,650,300,44);
        internal Rect StockButton=>Pixels(restock);

        void ReturnToSystem()
        {
            plot.SystemView();
            clickWorld=-1;
            inspecting=expanded=false;
        }

        public void Close()
        {
            if(owner)
            {
                Commit(owner);
                owner.CrewPointer(false);
            }
            owner=null;
            FreightOpen=false;
            ClearConfirmation();
            aligning=false;
            clickWorld=-1;
            plot.Reset();
            plot.ReleaseFrame();
            if(contours) UnityEngine.Object.Destroy(contours);
            contours=null;
            view=default;
            roofline.Clear();
        }

        public void Dispose()
        {
            // The ship is already coming apart. A name half typed keeps the
            // suggestion that was saved with the place.
            Release();
            owner=null;
            Close();
            plot.Dispose();
            signs.Dispose();
            if(stockSign) UnityEngine.Object.Destroy(stockSign);
        }

        static bool LocalOrbit(Expedition game,int world) => world==OceanWorld.World && game.InOrbit &&
            !game.Route.InTransitSpace && game.Crew?.Visiting!=true;

        bool CanSet(Expedition game) => game.Crew?.Visiting!=true && (game.Route.CanSelect(SelectedWorld) ||
            LocalOrbit(game,SelectedWorld) && Guidance(SelectedWorld) is Landmark place && game.Route.CanHop(game.Path,place));

        bool CanJump(Expedition game)
        {
            if(!AtHelm(game)) return false;
            var route=game.Route;
            if(route.Active || route.Assisting) return true;
            return SelectedWorld==route.TargetWorld && game.damage.Integrity>0 && HelmPointer.Available(game);
        }

        void Select(Expedition game,int world)
        {
            ClearConfirmation();
            inspecting=true;
            if(world==SelectedWorld) return;
            expanded=false;
            SelectedWorld=world;
            game.SwitchSound(true);
        }

        void Inspect(Expedition game,int world)
        {
            // With a stick the second press on the same world is meant, however late.
            bool chosen=game.Hands.OnPad && Inspecting && SelectedWorld==world && (FocusedWorld<0 || (pointer-clickPoint).sqrMagnitude<=100);
            Select(game,world);
            if(FreightOpen) return;
            double now=Time.unscaledTimeAsDouble;
            bool repeated=chosen || clickWorld==world && now-clickTime<=.42 && (pointer-clickPoint).sqrMagnitude<=100;
            if((FocusedWorld<0 || FocusedWorld==world) && !repeated)
            {
                clickTime=now;
                clickWorld=world;
                clickPoint=pointer;
                return;
            }
            clickWorld=-1;
            Approach(game,world);
        }

        void Approach(Expedition game,int world)
        {
            if(!TrySurfacePin(world,out double lat,out double lon))
                ChartPosition(game,world,out lat,out lon);
            plot.Visit(world,pointer,lat,lon);
            inspecting=false;
            game.SwitchSound(true);
        }

        void Step(Expedition game,float wheel)
        {
            if(wheel==0 || !plot.Area.Contains(pointer)) return;
            int hit=plot.Hit(pointer);
            double lat=0,lon=0;
            if(hit>=0 && FocusedWorld<0 && wheel>0)
            {
                if(!TrySurfacePin(hit,out lat,out lon)) ChartPosition(game,hit,out lat,out lon);
                SelectedWorld=hit;
                inspecting=false;
            }
            plot.Scroll(hit,pointer,wheel,lat,lon);
        }

        void Out(Expedition game)
        {
            inspecting=false;
            plot.Back();
            clickWorld=-1;
            if(game.Hands.OnPad) game.Hands.Put(WorldPixel(SelectedWorld));
            game.SwitchSound(false);
        }

        static bool ChartPosition(Expedition game,int world,out double lat,out double lon)
        {
            lat=game.Latitude;
            lon=game.SurfaceAngle;
            return world==OceanWorld.World && !game.Route.InTransitSpace ||
                game.Route.Insertion(world,out lat,out lon);
        }

        public void SetCourse(Expedition game,int world)
        {
            ClearConfirmation();
            if((uint)world>=OceanWorld.WorldCount) return;
            if(FocusedWorld>=0 && world!=FocusedWorld) plot.Focus(-1);
            SelectedWorld=world;
            SetWaypoint(game);
        }

        void SetWaypoint(Expedition game)
        {
            if(!CanSet(game)) return;
            if(LocalOrbit(game,SelectedWorld) ? !game.Route.SelectHop(game.Path) : !game.Route.Select(SelectedWorld)) return;
            if(game.InOrbit) game.Route.Observe(game.Path,game.Attitude);
            else game.Route.Track(game.Latitude,game.SurfaceAngle,game.Altitude);
            game.CourseChosen();
            game.SwitchSound(true);
        }

        static bool CanDrop(Expedition game) => game.Crew?.Visiting!=true && game.Route.DestinationSet &&
            !game.Route.Active && !game.Route.Assisting;

        public void DropCourse(Expedition game)
        {
            if(!CanDrop(game)) return;
            game.Route.ClearDestination();
            game.SwitchSound(false);
        }

        // The suit keeps its own copy of the chart and shows it on the visor,
        // so the map opens anywhere. The world stays visible behind it.
        internal static bool CanShow(Expedition game) =>
            !game.Paused && !game.Lost && !game.AtTitle && !game.ChangingSeat && !game.Pack.Open &&
            game.Crew?.MenuOpen!=true && !game.damage.Surveying;

        // Warp and ship services need the ship's computer in front of you.
        internal static bool AtHelm(Expedition game) => game.Seat==Expedition.Station.Helm &&
            !game.ChangingSeat && game.Crew?.Visiting!=true && game.avionics.MapMount;

        bool suit;
        // Over the visor everything is glass. At the helm it is a solid screen.
        Color Glass(Color c,float alpha)
        {
            if(suit) c.a*=alpha;
            return c;
        }

        // Exercise the real chart pass under cover without keeping a screen-sized target.
        internal void PrepareChart(Expedition game)
        {
            if(Open) return;
            plot.Reset();
            plot.Calculate();
            plot.Draw(Scale,-1,game.Route.TargetWorld,game,rehearse:true);
        }

        internal void Show(Expedition game) => OpenChart(game,null);

        internal void OpenChart(Expedition game,int? articleWorld)
        {
            if(Open || !CanShow(game)) return;
            // The Almanac can open the chart from inside Quests.
            if(game.QuestsOpen) game.CloseQuests();
            owner=game;
            suit=!AtHelm(game);
            game.CrewPointer(true);
            SelectedWorld=game.Route.TargetWorld;
            plot.Reset();
            SizeLabels(game);
            plot.Calculate();
            // On foot the question is what lies around here.
            if(articleWorld is int destination)
            {
                // The system article requests the whole chart. A world article
                // only moves the camera, leaving the pilot's course alone.
                if(destination>=0)
                {
                    SelectedWorld=destination;
                    ChartPosition(game,destination,out double latitude,out double longitude);
                    plot.Focus(destination,latitude,longitude);
                }
            }
            else if(!AtHelm(game) && game.Standing(out int world,out double lat,out double lon))
            {
                SelectedWorld=world;
                plot.Focus(world,lat,lon);
            }
            selection=null;
            scroll=0;
            rolled=0;
            if(!articleWorld.HasValue && FocusedWorld>=0 && game.Outside && Inventory.OnFoot(game) && !game.InOrbit && !game.Walk.Floating)
                plot.OpenGround();
            plot.RememberOpening();
            bool direct=FocusedWorld>=0;
            placesOpen=direct;
            inspecting=expanded=false;
            plot.Calculate();
            game.Hands.Put(direct && OnGlobe(game,false,out var here)?Pixel(here):direct?Pixel(plot.Area.center):WorldPixel(SelectedWorld));
            game.SwitchSound(true);
        }

        public bool Handle(Expedition game,Hands k)
        {
            game.Route.Places=this;
            CheckSpotLanding(game);
            bool toggle=k.Down(Act.Map);
            if(!Open)
            {
                if(toggle) Show(game);
                else if(k.Down(Act.Mark) && CanShow(game)) Mark(game,false);
                return Open;
            }
            if(!CanShow(game))
            {
                Close();
                return false;
            }
            // Keep the chart alive during the turn. Return to the windscreen
            // when this request engages, but allow reopening the chart in warp.
            if(aligning && game.Route.Active)
            {
                Close();
                return true;
            }
            if(!game.Route.Assisting) aligning=false;
            suit=!AtHelm(game);
            if(suit && FreightOpen) { FreightOpen=false; ClearConfirmation(); }
            if(stocking && game.Manifest.CanRestock(game)!=null) stocking=false;
            bool click=k.Down(Act.Click);
            float wheel=0;
            if(k.Pointing && Scale>0)
            {
                var pos=k.Point;
                pointer=(new Vector2(pos.x,Screen.height-pos.y)-Origin)/Scale;
                wheel=k.Wheel;
            }
            if(rolled!=0 && (!k.Pointing || !k.OnPad || FreightOpen || !ScrollPlaces)) rolled=0;
            bool right=k.Down(Act.Edit) && !k.Held(Act.Click);
            // Letters belong to a place name. A touchpad tap can still close and keep it.
            if(!(toggle && k.OnPad) && Edit(game,k,click,right)) return true;
            bool escape=k.Down(Act.Menu);
            if(toggle || click && close.Contains(pointer))
            {
                Close();
                game.SwitchSound(false);
                return true;
            }
            if(escape && plot.Local && selection.HasValue)
            {
                selection=null;
                game.SwitchSound(false);
                return true;
            }
            if(escape && FreightOpen)
            {
                if(stocking || trading || repairPrice.HasValue) ClearConfirmation();
                else LeaveShip(game,false);
                return true;
            }
            if(escape && Inspecting)
            {
                inspecting=false;
                if(k.OnPad) k.Put(FocusedWorld>=0?Pixel(plot.Area.center):WorldPixel(SelectedWorld));
                return true;
            }
            if(escape && plot.CanBack)
            {
                Out(game);
                return true;
            }
            if(escape)
            {
                Close();
                game.SwitchSound(false);
                return true;
            }
            if(click && FreightInput(game))
            {
                clickWorld=-1;
                return true;
            }
            if(FreightOpen) return true;
            if(click && placesButton.Contains(pointer))
            {
                placesOpen=!placesOpen;
                game.SwitchSound(placesOpen);
                return true;
            }
            if(click && systemPath.Contains(pointer))
            {
                ReturnToSystem();
                game.SwitchSound(false);
                return true;
            }
            if(click && PathWorld>=0 && worldPath.Contains(pointer))
            {
                int world=PathWorld;
                if(FocusedWorld>=0) plot.GlobeView();
                else Approach(game,world);
                Select(game,world);
                return true;
            }
            if(click && GroundPathVisible && groundPath.Contains(pointer))
            {
                if(plot.Local) { selection=null; return true; }
                Select(game,FocusedWorld);
                return true;
            }
            bool overCard=!SpotVisible && Inspecting && inspector.Contains(pointer);
            if(click && overCard)
            {
                if(dismiss.Contains(pointer)) { inspecting=false; return true; }
                if(more.Contains(pointer)) { expanded=!expanded; return true; }
            }
            SizeLabels(game);
            plot.Tick(Time.unscaledDeltaTime,k.Held(Act.Time));
            plot.Calculate();
            if(k.Pointing)
            {
                bool overPath=PathBounds.Contains(pointer);
                if(overPath) click=right=false;
                if(SpotInput(game,click,right)) return true;
                if(Scale>0 && Places(game,k,click,right,ref wheel)) return true;
                bool covered=overPath || overCard || SpotVisible && spotCard.Contains(pointer) || HasChoice && followCard.Contains(pointer);
                if(covered) wheel=0;
                covered|=placesOpen && Board.Contains(pointer);
                Step(game,wheel);
                if(k.Spin!=Vector2.zero) plot.Drag(k.Spin/Mathf.Max(.01f,Scale)*new Vector2(-1,1));
                int hit=plot.Input(pointer,click && !covered,k.Held(Act.Click),k.Up(Act.Click));
                if(hit>=0 && !covered && !plot.Local)
                {
                    if(hit==FocusedWorld && plot.Surface(pointer,out double lat,out double lon))
                    {
                        // Reopening the marker must not shift its coordinates or cancel a hop.
                        bool onMark=hit==spotWorld && plot.ProjectSurface(spot.Latitude,spot.Longitude,out var mark) &&
                            (pointer-mark).sqrMagnitude<=36;
                        if(!onMark) ChooseSpot(game,hit,new Landmark { Name="Chosen spot",Latitude=lat,Longitude=lon });
                    }
                    Inspect(game,hit);
                }
                else if(wheel!=0 || k.Up(Act.Click) && plot.Area.Contains(pointer))
                    clickWorld=-1;
            }
            int along=(k.Down(Act.NextWorld)?1:0)-(k.Down(Act.PrevWorld)?1:0);
            if(along!=0)
            {
                int next=(SelectedWorld+along+OceanWorld.WorldCount)%OceanWorld.WorldCount;
                if(FocusedWorld>=0) Inspect(game,next);
                else
                {
                    if(plot.Family>=0 && StarPlot.Group(next)!=plot.Family) plot.Back();
                    Select(game,next);
                    k.Put(WorldPixel(next));
                }
            }
            if(click && overCard && set.Contains(pointer))
            {
                if(CanDrop(game) && SelectedWorld==game.Route.TargetWorld) DropCourse(game);
                else SetWaypoint(game);
            }
            if((k.Down(Act.Warp) || click && overCard && jump.Contains(pointer)) && CanJump(game))
            {
                // Mirror the windshield confirmation. Ignition and any lever
                // adjustment remain separate deliberate steps before warp.
                CommandWarp(game);
            }
            return true;
        }

        void CommandWarp(Expedition game)
        {
            bool dropping=game.Route.Active, cancel=game.Route.Assisting;
            game.pointer.Activate(game);
            aligning=game.Route.Assisting;
            if(game.Route.Active || dropping) Close();
            else game.SwitchSound(!cancel);
        }

        // Sample in the same chart pixels as Surface and ProjectSurface. A chart
        // belongs to one camera pose. Never slide old relief under a moving pin.
        const int Columns=96, Lines=54, Block=8, Stride=Columns+1;
        readonly float[] lighting=new float[Stride*(Lines+1)];
        readonly float[] heights=new float[Stride*(Lines+1)];
        readonly float[] depths=new float[Stride*(Lines+1)];
        Texture2D contours;
        int sampled,painted;
        float low,high,interval;
        double moved;
        (int world,uint seed,int terrain,double lat,double lon,double width,int cuts,int impacts,int felled) view;

        static float Graduations(float span)
        {
            float unit=Mathf.Pow(10,Mathf.Floor(Mathf.Log10(span)));
            return span>=5*unit?5*unit:span>=2*unit?2*unit:unit;
        }

        readonly Stand[] trees=new Stand[192];
        readonly Dictionary<HomeSite,float> roofline=new();
        FloraField forest;

        // Share light across cell edges. Use centred slopes inside the chart
        // and one-sided slopes at the rim, all in metres per grid step.
        void LightRelief()
        {
            for(int j=0;j<heights.Length;j++)
            {
                int col=j%Stride;
                int left=col==0?j:j-1,right=col==Columns?j:j+1;
                int top=j<Stride?j:j-Stride,bottom=j>=Lines*Stride?j:j+Stride;
                float dx=(heights[right]-heights[left])/(right-left);
                float dy=(heights[bottom]-heights[top])/((bottom-top)/Stride);
                lighting[j]=(dx+dy)/(Mathf.Sqrt(dx*dx+dy*dy)+.12f);
            }
        }

        void Relief(Expedition game,Rect area)
        {
            if(FocusedWorld!=OceanWorld.World || !plot.Surface(area.center,out double lat,out double lon)) return;
            if(!forest && game.weather) forest=game.weather.GetComponent<FloraField>();
            var next=(FocusedWorld,OceanWorld.Seed(FocusedWorld),ReliefMap.Revision,lat,lon,plot.GroundWidth,
                GroundLedger.Count,ImpactField.Version,forest?forest.Felled:0);
            if(view!=next)
            {
                view=next;
                sampled=painted=0;
                low=float.PositiveInfinity;
                high=float.NegativeInfinity;
                moved=Time.unscaledTimeAsDouble;
            }
            if(Time.unscaledTimeAsDouble-moved<.08) return;

            // Budget the expensive ground probes and raster separately. Once
            // complete, a stationary chart takes a single textured rectangle.
            if(sampled<heights.Length)
            {
                bool rivers=OceanWorld.RiverTree(FocusedWorld);
                double radius=OceanWorld.Radius;
                float step=(float)(view.width/Columns);
                double deadline=Time.realtimeSinceStartupAsDouble+.0008;
                do
                {
                    var point=area.position+new Vector2((sampled%Stride)*area.width/Columns,(sampled/Stride)*area.height/Lines);
                    if(!plot.Surface(point,out double a,out double b,false)) return;
                    double x=a*radius,z=b*radius;
                    float y=step<=OceanWorld.Spacing && OceanWorld.TryFloor(x,z,out float floor)?floor:OceanWorld.ChartHeight(x,z,step);
                    // Keep contours on the true floor. Interpolate signed depth
                    // across banks, retaining the zero shoreline on older terrain.
                    float depth=rivers?OceanWorld.Waterline(x,z)-OpenOcean.Draft-y:-y;
                    depths[sampled]=rivers && depth>0 && OceanWorld.DryPit(x,z)?0:depth;
                    heights[sampled++]=y;
                    low=Mathf.Min(low,y);
                    high=Mathf.Max(high,y);
                }
                while(sampled<heights.Length && (sampled%16!=0 || Time.realtimeSinceStartupAsDouble<deadline));
                if(sampled<heights.Length) return;
                if(plot.Local) LightRelief();
                interval=Graduations(Mathf.Max(.5f,(high-low)/7));
            }
            const int width=Columns*Block,height=Lines*Block;
            if(!contours)
                contours=new Texture2D(width,height,TextureFormat.RGBA32,false) { wrapMode=TextureWrapMode.Clamp };
            if(painted<height)
            {
                var data=contours.GetRawTextureData<Color32>();
                bool sea=OceanWorld.HasSea(FocusedWorld), local=plot.Local;
                double deadline=Time.realtimeSinceStartupAsDouble+.0008;
                do
                {
                    int row=painted/Block*Stride, offset=(height-1-painted)*width;
                    float v=(painted%Block+.5f)/Block;
                    for(int i=0;i<Columns;i++)
                    {
                        int j=row+i;
                        float lightLeft=Mathf.LerpUnclamped(lighting[j],lighting[j+Stride],v);
                        float lightRight=Mathf.LerpUnclamped(lighting[j+1],lighting[j+Stride+1],v);
                        float a=heights[j],b=heights[j+1],c=heights[j+Stride],d=heights[j+Stride+1];
                        float left=a+(c-a)*v,right=b+(d-b)*v,dx=right-left;
                        float near=Mathf.Lerp(depths[j],depths[j+Stride],v);
                        float far=Mathf.Lerp(depths[j+1],depths[j+Stride+1],v);
                        for(int x=0;x<Block;x++)
                        {
                            float u=(x+.5f)/Block,y=left+dx*u,dy=(c-a)*(1-u)+(d-b)*u;
                            float slope=Mathf.Max(.001f,Mathf.Sqrt(dx*dx+dy*dy));
                            float edge=Mathf.Abs(y-interval*Mathf.Round(y/interval))*Block/slope;
                            byte ink=slope<=.001f?(byte)0:(byte)(Mathf.Clamp01(.96f-edge)*91);
                            bool wet=sea && near+(far-near)*u>0;
                            if(local && !wet && ink==0)
                            {
                                // A light from the upper left brings out ridges.
                                float shade=Mathf.LerpUnclamped(lightLeft,lightRight,u);
                                data[offset++]=shade<0?new Color32(242,222,167,(byte)(-shade*55)):
                                    new Color32(8,23,21,(byte)(shade*104));
                                continue;
                            }
                            data[offset++]=wet?new Color32(31,101,123,119):
                                ink>0?new Color32(179,212,181,ink):
                                new Color32(8,23,21,(byte)Mathf.Clamp(55+36*(dx+dy)/slope,0,110));
                        }
                    }
                    painted++;
                }
                while(painted<height && Time.realtimeSinceStartupAsDouble<deadline);
                if(painted<height) return;
                // A small crown marks each nearby standing tree at its actual
                // root. Listen reads the live patches and omits felled trees.
                int count=forest && view.width<=850?forest.Listen(game.transform.position,320,trees):0;
                for(int i=0;i<count;i++)
                {
                    var tree=trees[i];
                    if(!plot.ProjectSurface(tree.East/OceanWorld.Radius,tree.North/OceanWorld.Radius,out var root)) continue;
                    var uv=Rect.PointToNormalized(area,root);
                    int x0=(int)(uv.x*width),y0=(int)((1-uv.y)*height);
                    int size=Mathf.Clamp(Mathf.RoundToInt((float)(tree.Height*.16*width/view.width)),2,7);
                    for(int y=-size;y<=size;y++)
                        for(int x=-size;x<=size;x++)
                        {
                            int d=x*x+y*y;
                            if(d>size*size || (uint)(x+x0)>=width || (uint)(y+y0)>=height) continue;
                            data[(y+y0)*width+x+x0]=d>(size-1)*(size-1)?new Color32(8,28,25,224):
                                y>x?new Color32(71,131,66,202):new Color32(12,53,34,209);
                        }
                }
                contours.Apply(false);
            }
            GUI.DrawTexture(area,contours);
        }

        internal void GroundChart(Expedition game)
        {
            roofline.Clear();
            if(FocusedWorld<0 || plot.GroundWidth>3000) return;
            Rect area=plot.Area;
            Relief(game,area);
            float metres=(float)(plot.GroundWidth/area.width);
            float step=Graduations(185*metres),bar=step/metres;
            double radius=OceanWorld.RadiusOf(FocusedWorld);
            var old=GUI.matrix;
            Span<uint> floors=stackalloc uint[HomeShape.Decks];
            foreach(var site in game.Home.Ledger.Sites)
            {
                if(site.Anchor.World!=FocusedWorld ||
                    !plot.ProjectSurface(site.Anchor.East/radius,site.Anchor.North/radius,out var origin,false)) continue;
                var nearest=new Vector2(Mathf.Clamp(origin.x,area.xMin,area.xMax),Mathf.Clamp(origin.y,area.yMin,area.yMax));
                if((origin-nearest).sqrMagnitude*metres*metres>140*140) continue;
                float top=area.yMax;
                Vector2 Corner(Vector2 p)
                {
                    site.Plan(new Vector3(p.x,0,p.y),out double e,out double n);
                    plot.ProjectSurface(e/radius,n/radius,out var point,false);
                    return point;
                }
                void Tile(Vector2 start,Vector2 across,Vector2 along,Color color,int nx=1,int nz=1)
                {
                    var a=Corner(start);
                    Grid(a,(Corner(across)-a)/nx,(Corner(along)-a)/nz,color,nx,nz);
                }
                void Grid(Vector2 a,Vector2 u,Vector2 v,Color color,int nx,int nz)
                {
                    var b=u*nx;
                    var c=v*nz;
                    var lo=a+Vector2.Min(b,Vector2.zero)+Vector2.Min(c,Vector2.zero);
                    var hi=a+Vector2.Max(b,Vector2.zero)+Vector2.Max(c,Vector2.zero);
                    if(lo.x>=area.xMax || lo.y>=area.yMax || hi.x<=area.x || hi.y<=area.y) return;
                    // A rotated GUI matrix also rotates the viewport clip. Split
                    // only grids on its edge and show complete cells there.
                    if(!area.Contains(lo) || !area.Contains(hi))
                    {
                        if(nx>=nz && nx>1)
                        {
                            int n=nx/2;
                            Grid(a,u,v,color,n,nz);
                            Grid(a+u*n,u,v,color,nx-n,nz);
                        }
                        else if(nz>1)
                        {
                            int n=nz/2;
                            Grid(a,u,v,color,nx,n);
                            Grid(a+v*n,u,v,color,nx,nz-n);
                        }
                        return;
                    }
                    top=Mathf.Min(top,lo.y);
                    GUI.matrix=old*new Matrix4x4(new(u.x,u.y,0,0),new(v.x,v.y,0,0),new(0,0,1,0),new(a.x,a.y,0,1));
                    Fill(new Rect(0,0,nx,nz),field);
                    Fill(new Rect(.05f,.05f,nx-.10f,nz-.10f),color);
                    for(int i=1;i<nx;i++) Fill(new Rect(i-.05f,0,.1f,nz),field);
                    for(int j=1;j<nz;j++) Fill(new Rect(0,j-.05f,nx,.1f),field);
                }
                // Count stacked decks once. Draw a rectangular floor as one
                // grid so a large room takes one draw per row and column.
                floors.Clear();
                foreach(var part in site.Parts.Values)
                    if(!part.Framed && HomeShape.Legged(part.Kind))
                        floors[HomeShape.Z(part.Key)]|=1u<<HomeShape.X(part.Key);
                for(int z=0;z<floors.Length;z++)
                    for(int x=0;floors[z]!=0;x++)
                    {
                        if((floors[z]&(1u<<x))==0) continue;
                        int right=x+1;
                        while((floors[z]&(1u<<right))!=0) right++;
                        uint strip=(1u<<right)-(1u<<x);
                        int end=z;
                        while(end<floors.Length && (floors[end]&strip)==strip) floors[end++]&=~strip;
                        var cell=HomeShape.Centre(HomeShape.Key(x,z,HomeShape.Ground,HomeShape.Floor));
                        var corner=new Vector2(cell.x,cell.z)-Vector2.one*(HomeShape.Cell/2);
                        Tile(corner,corner+Vector2.right*(HomeShape.Cell*(right-x)),corner+Vector2.up*(HomeShape.Cell*(end-z)),gold,right-x,end-z);
                    }
                foreach(var (key,pad) in site.Pads)
                    if(pad.Laid!=0 && site.Fittings.TryGetValue(key,out var fit))
                    {
                        if(pad.Full && pad.Shape==0)
                        {
                            const int n=PadWork.Row;
                            Tile(pad.PlateGrid(fit,0,0),pad.PlateGrid(fit,n,0),pad.PlateGrid(fit,0,n),aqua,n,n);
                            continue;
                        }
                        for(int i=0;i<PadWork.Plates;i++)
                            if(pad.Has(i))
                            {
                                int x=i%PadWork.Row,z=i/PadWork.Row;
                                Tile(pad.PlateGrid(fit,x,z),pad.PlateGrid(fit,x+1,z),pad.PlateGrid(fit,x,z+1),aqua);
                            }
                    }
                if(top<area.yMax) roofline[site]=top;
            }
            GUI.matrix=old;
            // The shared globe frame points north at the top of the chart.
            bool ready=FocusedWorld==OceanWorld.World && painted==Lines*Block;
            float legend=ready?142:0;
            var panel=new Rect(area.xMax-bar-100-legend,area.yMax-58,bar+84+legend,42);
            Instruments.VisorStrip(panel);
            float x0=panel.x+52,y0=panel.y+29;
            Text(new Rect(panel.x+7,panel.y+1,28,20),"N",13,aqua,TextAnchor.MiddleCenter,true);
            Fill(new Rect(panel.x+20,panel.y+20,2,14),aqua);
            for(int i=0;i<5;i++) Fill(new Rect(panel.x+20-i,panel.y+19+i,2+i*2,1),aqua);
            Text(new Rect(x0,panel.y+1,bar,23),$"{step:0.##} m",14,paper,TextAnchor.MiddleCenter);
            Fill(new Rect(x0,y0,bar,2),paper);
            for(int i=0;i<=2;i++) Fill(new Rect(x0+bar*.5f*i-1,y0-4,2,7),paper);
            if(ready)
            {
                Fill(new Rect(x0+bar+17,panel.y+8,1,26),rule);
                Text(new Rect(x0+bar+28,panel.y,legend,42),$"{interval:0.##} m contours",14,paper);
            }
        }

        void Fill(Rect rect,Color tint)
        {
            GUI.color=tint;
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        void Text(Rect r,string text,int size,Color tint,TextAnchor anchor=TextAnchor.MiddleLeft,bool bold=false)
        {
            label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            label.fontSize=size;
            label.alignment=anchor;
            label.normal.textColor=label.hover.textColor=tint;
            if(Hands.Signed(text)) PadSigns.Write(r,text,owner.Hands.Sony,tint,label);
            else GUI.Label(r,text,label);
        }

        void Button(Rect r,string text,bool enabled=true,bool primary=false,int size=16)
        {
            if(suit && r!=close) text=owner.Hands.Prompt(text);
            if(enabled)
            {
                var ink=Instruments.KitButtonFace(owner.Hands,r,primary);
                Text(r,text,size,ink,TextAnchor.MiddleCenter,primary);
                return;
            }
            Text(r,text,size,muted,TextAnchor.MiddleCenter);
        }

        public void Draw(Expedition game)
        {
            if(!Open || Scale<=0) return;
            var previous=GUI.matrix;
            var tint=GUI.color;
            GUI.matrix=Matrix4x4.TRS(Origin,Quaternion.identity,new Vector3(Scale,Scale,1));
            try
            {
                if(Event.current.type==EventType.Repaint)
                {
                    label??=new GUIStyle(GUIStyle.none) {font=Instruments.VisorType,richText=false,clipping=TextClipping.Clip};
                    var screen=new Rect(-Origin/Scale,new Vector2(Screen.width,Screen.height)/Scale);
                    // Keep just a trace of the cabin, even through a sunlit window.
                    bool cabin=suit && game.ObservedHull==ShipType.Swift && !game.Outside;
                    Fill(screen,Glass(field,cabin ? .94f : .45f));
                    float barLeft=FreightOpen?Left-10:526;
                    Instruments.WindowFrame(new Rect(barLeft,10,1262-barLeft,60));
                    FlightStatus(game);
                    if(!suit && !FreightOpen) Button(freight,"Ship");
                    Button(close,Naming && !game.Hands.OnPad?"Close":game.Hands.OnPad?
                        Hands.Sign(game.Settings.Physical(Ctx.Map,Btn.Touch))+"  Close map":game.Hands.Prompt("M   Close map"));
                    if(FreightOpen)
                    {
                        DrawShip(game,game.Mass);
                        if(game.Hands.OnPad && !game.Hands.Resting) DrawPointer();
                        return;
                    }
                    Button(placesButton,placesOpen?"Hide places":"Places",primary:placesOpen);
                    plot.Draw(Scale,Inspecting?SelectedWorld:-1,game.Route.TargetWorld,game,suit && !plot.Local ? .42f : 0);
                    DrawLabels(game);
                    DrawPlaces(game);
                    DrawPath(game.Hands);
                    if(spotWorld>=0 && spotWorld==FocusedWorld && !Naming) DrawSpot(game);
                    if(Inspecting && !SpotVisible) DrawInspector(game);
                    // What is chosen lights up by itself.
                    if(game.Hands.OnPad && !game.Hands.Resting) DrawPointer();
                }
            }
            finally { GUI.matrix=previous; GUI.color=tint; }
        }

        void DrawPointer()
        {
            for(int pass=0;pass<2;pass++)
            {
                float wide=pass==0?5:2, long_=pass==0?15:12;
                var ink=pass==0?CabinLight.Alpha(CabinLight.Recess,.90f):Color.white;
                Fill(new Rect(pointer.x-long_,pointer.y-wide/2,2*long_,wide),ink);
                Fill(new Rect(pointer.x-wide/2,pointer.y-long_,wide,2*long_),ink);
            }
        }

        bool GroundPathVisible=>FocusedWorld>=0 && plot.GroundWidth<=3000;

        void DrawPath(Hands hands)
        {
            int world=PathWorld;
            float radius=CompactPath?19:34;
            Vector2 Row(Rect row,string name,bool current)
            {
                hands.Offer(row);
                bool hover=hands.On(row);
                if(hover) Instruments.WindowRow(row,false,true);
                var caption=new Rect(row.x+row.height+12,row.y,row.width-row.height-12,row.height);
                int size=CompactPath?20:28;
                Text(new Rect(caption.x+1,caption.y+2,caption.width,caption.height),name,size,field);
                Text(caption,name,size,current?gold:hover?aqua:paper);
                return new Vector2(row.x+row.height*.5f,row.center.y);
            }
            void Circle(Vector2 c,float r,Color ink,float border=0) =>
                GUI.DrawTexture(new Rect(c.x-r,c.y-r,2*r,2*r),Texture2D.whiteTexture,
                    ScaleMode.StretchToFill,true,0,ink,border,r);
            void Connect(Vector2 from,Vector2 to) =>
                Fill(new Rect(from.x-1,from.y+radius+3,2,to.y-from.y-2*radius-6),muted);

            var star=Row(systemPath,"System",world<0);
            Circle(star,radius*.9f,paper,1);
            Circle(star,radius*.47f,paper,1);
            Circle(star,radius*.24f,gold);
            Circle(star+Vector2.right*radius*.9f,radius*.16f,paper);
            if(world<0) return;
            var planet=Row(worldPath,OceanWorld.Name(world),!GroundPathVisible);
            Connect(star,planet);
            plot.DrawPortrait(world,new Rect(planet.x-radius,planet.y-radius,2*radius,2*radius));
            if(!GroundPathVisible) return;
            var ground=Row(groundPath,"Ground",true);
            Connect(planet,ground);
            Circle(ground,radius*.65f,gold,2);
            Circle(ground,radius*.16f,gold);
            Fill(new Rect(ground.x-radius,ground.y-1,2*radius,2),gold);
        }

        void FlightStatus(Expedition game)
        {
            var route=game.Route;
            if(FreightOpen) Text(new Rect(Left,19,440,42),Fleet.Active.Plate+"    /    Ship",21,paper,bold:true);
            string mode=suit?game.Seat==Expedition.Station.Riding?"Riding":game.Walk.Floating?"Outside":game.Outside?"On foot":"Aboard":
                Fleet.Active.Plate;
            string where=route.Active?$"Warp to {route.Destination}    {Avionics.TimeLeft(route.SecondsLeft)}":
                route.Waiting?$"Waiting for {route.Destination}":route.Assisting?$"Aligning with {route.Destination}":
                OceanWorld.Name(OceanWorld.World)+(game.InOrbit?" orbit":"");
            var location=new Rect(682,14,290,28);
            Text(location,mode+"   /   "+where,16,aqua,TextAnchor.MiddleRight,true);
            Text(new Rect(682,40,290,22),"The world goes on",14,muted,TextAnchor.MiddleRight);
        }

        void SatelliteMark(Vector2 p,Color ink)
        {
            Fill(new Rect(p.x-11,p.y-6,22,12),field);
            Fill(new Rect(p.x-9,p.y-3,5,6),ink);
            Fill(new Rect(p.x-2,p.y-4,4,8),ink);
            Fill(new Rect(p.x+4,p.y-3,5,6),ink);
        }

        void DrawSatellite(Satellite satellite)
        {
            var path=satellite.Path;
            var area=plot.Area;
            var ink=satellite.Transmitting?gold:warning;
            // Sample the instantaneous conic from the current radius and angular momentum.
            var r=path.RelativePosition;
            var v=path.RelativeVelocity;
            var h=math.cross(r,v);
            double mu=OceanWorld.Mu(path.World);
            var radial=math.normalize(r);
            var along=math.normalizesafe(math.cross(h,radial));
            var eccentricity=math.cross(v,h)/mu-radial;
            double parameter=math.lengthsq(h)/mu;
            // Stop at entry or the escape asymptote. The far branch is not a return trip.
            double floor=OceanWorld.RadiusOf(path.World)+(OceanWorld.HasAir(path.World)?Squall.TopFor(path.World):0);
            var previous=new Vector2(-100000,-100000);
            for(int i=0;i<360;i++)
            {
                double angle=i*Math.PI/180;
                var direction=radial*Math.Cos(angle)+along*Math.Sin(angle);
                double radius=parameter/(1+math.dot(direction,eccentricity));
                if(!double.IsFinite(radius) || radius<floor) break;
                var point=plot.ProjectOrbit(direction*radius,out bool behind);
                if(!area.Contains(point) || (point-previous).sqrMagnitude<25) continue;
                previous=point;
                var dot=ink;
                dot.a=behind?.35f:.95f;
                Fill(new Rect(point.x-1,point.y-1,2,2),dot);
            }
        }

        static readonly int[] satelliteOffsets={0,-22,22,-44,44};

        void DrawSatelliteCard(Satellite satellite)
        {
            var area=plot.Area;
            var ink=satellite.Transmitting?gold:warning;
            var marker=plot.ProjectOrbit(satellite.PositionNow,out bool hidden);
            if(!float.IsFinite(marker.x) || !float.IsFinite(marker.y)) return;
            var delta=marker-area.center;
            float edge=Mathf.Max(Mathf.Abs(delta.x)/(area.width*.5f-14),Mathf.Abs(delta.y)/(area.height*.5f-10));
            if(edge>1) marker=area.center+delta/edge;
            var mark=new Rect(marker.x-11,marker.y-6,22,12);
            // An overhead pass can project onto the home icon or its name.
            // Keep both marks beside the home when two radios coincide.
            foreach(int offset in satelliteOffsets)
            {
                mark.center=marker+Vector2.up*offset;
                if(mark.y<area.y || mark.yMax>area.yMax || Overlaps(captions,mark)) continue;
                marker=mark.center;
                SatelliteMark(marker,ink);
                captions.Add(mark);
                break;
            }
            string where=edge>1?"Off chart":hidden?"Far side":"Altitude";
            // At planet scale a suit impact can move the orbit by less than a pixel.
            var (low,high)=satellite.Path.Apsides();
            string orbit=double.IsFinite(high)?$"Low {low*.001:N1}   High {high*.001:N1} km":$"Low {low*.001:N1} km   Escape";
            string detail=$"{where} {Range(satellite.Path.Altitude)}    {orbit}";
            var card=new Rect(Mathf.Clamp(marker.x-155,area.x+4,area.xMax-314),0,310,52);
            for(int step=0;;step++)
            {
                float offset=12+56*(step/2);
                if(offset>area.height) return;
                card.y=step%2==0?marker.y+offset:marker.y-offset-card.height;
                if(card.y<area.y || card.yMax>area.yMax || Overlaps(captions,card)) continue;
                break;
            }
            captions.Add(card);
            Instruments.VisorStrip(card);
            Text(new Rect(card.x,card.y+3,card.width,23),satellite.Readout,14,ink,TextAnchor.MiddleCenter,true);
            Text(new Rect(card.x,card.y+25,card.width,23),detail,13,paper,TextAnchor.MiddleCenter);
        }

        readonly int[] homes=new int[OceanWorld.WorldCount];

        void SizeLabels(Expedition game)
        {
            if(FocusedWorld>=0) return;
            Array.Clear(homes,0,homes.Length);
            foreach(var site in game.Home.Ledger.Sites)
                if(site.Standing && (uint)site.Anchor.World<homes.Length) homes[site.Anchor.World]++;
            for(int i=0;i<homes.Length;i++)
            {
                bool here=i==OceanWorld.World && !game.Route.InTransitSpace;
                bool followed=Guidance(i).HasValue;
                int lines=(here?1:0)+(homes[i]>0?1:0)+(followed?1:0);
                plot.TagSize(i,followed?184:lines>0?132:96,28+22*lines);
            }
        }

        void DrawLabels(Expedition game)
        {
            for(int i=0;i<OceanWorld.WorldCount;i++)
            {
                bool here=i==OceanWorld.World && !game.Route.InTransitSpace;
                bool target=game.Route.DestinationSet && i==game.Route.TargetWorld;
                var ink=here?aqua:target?gold:paper;
                var tag=plot.Tag(i);
                if(tag.width>0)
                {
                    bool selected=Inspecting && SelectedWorld==i;
                    game.Hands.Offer(tag);
                    Instruments.WindowRow(tag,selected,tag.Contains(pointer) || i==plot.Hover);
                    Text(new Rect(tag.x,tag.y,tag.width,28),OceanWorld.Name(i),15,ink,TextAnchor.MiddleCenter,true);
                    float y=tag.y+26;
                    void Note(string text,Color tint)
                    {
                        Text(new Rect(tag.x+4,y,tag.width-8,22),text,14,tint,TextAnchor.MiddleCenter);
                        y+=22;
                    }
                    if(here) Note("You are here",aqua);
                    if(homes[i]>0) Note(homes[i]==1?"Home":$"{homes[i]} homes",aqua);
                    if(Guidance(i) is Landmark place) Note("Following "+Fit(place.Label,94,14,false),gold);
                }
                foreach(var satellite in game.Satellites)
                {
                    if(satellite.Lost || satellite.Path.World!=i) continue;
                    if(FocusedWorld==i) DrawSatellite(satellite);
                    else
                    {
                        if(tag.width>0) SatelliteMark(new Vector2(tag.center.x,tag.yMax),gold);
                        break;
                    }
                }
            }
            Instruments.WindowFrame(new Rect(Left-10,730,1272-Left,60),bottom:true);
            int under=Naming?-1:RowAtPointer();
            bool pad=game.Hands.OnPad;
            char Sign(Btn b)=>Hands.Sign(game.Settings.Physical(Ctx.Map,b));
            string back=HasChoice || Inspecting || plot.CanBack?"Back":"Close";
            string zoom=ScrollPlaces?"":pad?$"{Sign(Btn.L2)} {Sign(Btn.R2)}  Zoom       ":"Wheel   Zoom       ";
            string guide=say!=null && Time.unscaledTime<sayUntil?say:
                Naming?game.Hands.Prompt("Place name     /     Enter to save"):
                !plot.Local && under>=0 && rows[under].Hint is string hint?game.Hands.Prompt(hint):
                pad?$"{Sign(Btn.Circle)}  {back}       {Hands.Sign(Btn.LS)}  Point       {Hands.Sign(Btn.RS)}  Turn       {zoom}{Sign(Btn.Cross)}  Choose       {Sign(Btn.Square)}  Edit"+(FocusedWorld<0?$"       Hold {Sign(Btn.Right)}  Look ahead":""):
                game.Hands.Prompt($"Esc   {back}       {zoom}Drag   Turn       Click   Choose       "+(FocusedWorld<0?$"Double-{Hands.LeftClick}   Zoom in       Hold T   Look ahead":"Right-click   Name a place"));
            Text(new Rect(Left+12,740,984-Left,40),guide,16,paper);
            string scale=FocusedWorld>=0?(plot.Zoom>40?$"{Range(plot.GroundWidth)} across":"15° grid"):
                plot.Family>=0?"True to scale":"Worlds enlarged";
            if(plot.Ahead>60) DrawAhead();
            Text(new Rect(998,740,240,40),scale,15,muted,TextAnchor.MiddleRight);
        }

        void DrawAhead()
        {
            var box=new Rect(plot.Area.xMax-196,100,180,46);
            Instruments.VisorStrip(box);
            Fill(new Rect(box.x,box.y,2,box.height),gold);
            Text(new Rect(box.x+12,box.y,160,46),$"In {Hours(plot.Ahead)}",21,gold,bold:true);
        }

        static string Hours(double seconds) => seconds<36000?$"{seconds/3600:0.0} hours":$"{seconds/3600:N0} hours";

        static string Coordinates(double latitude,double longitude) =>
            $"{Math.Abs(latitude)*Mathf.Rad2Deg:0.0}° {(latitude>=0?"N":"S")}    {Math.Abs(longitude)*Mathf.Rad2Deg:0.0}° {(longitude>=0?"E":"W")}";

        void DrawInspector(Expedition game)
        {
            float x=cardLeft;
            int world=SelectedWorld;
            var route=game.Route;
            bool home=world==OceanWorld.World && !route.InTransitSpace;
            bool target=route.DestinationSet && world==route.TargetWorld;
            bool clear=ChartPosition(game,world,out double latitude,out double longitude);
            bool guided=TrySurfacePin(world,out double markLat,out double markLon);
            if(guided) { latitude=markLat; longitude=markLon; clear=true; }
            bool sample=plot.Surface(pointer,out double sampleLat,out double sampleLon) && !Naming && !(guided && target) &&
                !inspector.Contains(pointer) && !(placesOpen && Board.Contains(pointer));
            if(sample) { latitude=sampleLat; longitude=sampleLon; }
            var air=game.weather.Airflow;
            var conditions=air.FrontOn(world,latitude,longitude);
            var atmo=WorldAtmosphere.Sample(world,0,conditions.Hazard.Severity(conditions.Storm));
            Instruments.WindowFrame(inspector);
            Text(new Rect(x+23,152,218,46),OceanWorld.Name(world),24,home?aqua:target?gold:paper,bold:true);
            Button(dismiss,"Hide",size:14);
            Fill(new Rect(x+23,201,302,1),rule);
            void Read(int y,string key,string value,Color color)
            {
                Text(new Rect(x+23,y,125,26),key,15,muted);
                Text(new Rect(x+149,y,176,26),value,16,color,TextAnchor.MiddleRight);
            }
            bool airy=OceanWorld.HasAir(world);
            int host=OceanWorld.Host(world);
            double epoch=BinarySystem.Time;
            Read(207,"Day length",$"{SolarSystem.DayOf(world)/3600:0} hours",paper);
            var (hot,cold)=WorldClimate.Range(world);
            string Warm(float c)=>game.Settings.Heat(c*1.8f+32);
            Read(231,"Day, night",$"{Warm(hot)}   {Warm(cold)}",paper);
            Read(255,"Size, gravity",$"{2*OceanWorld.RadiusOf(world)*.001:N0} km   {atmo.GroundGravity:0.00} m/s²",paper);
            Read(279,"Air",airy?$"{atmo.GroundPressureKPa:0} kPa   {atmo.OxygenPercent:0.0}% O2":"None",paper);
            string range=home && !route.Active?Avionics.SpaceRange(game.Altitude*.001):
                Avionics.SpaceRange(RangeKm(game,world));
            Read(303,home && !route.Active?"Altitude":"To orbit",range,paper);
            Fill(new Rect(x+23,332,302,1),rule);
            string forecast=guided?"Marked place":home?(route.Active?"Departure surface":"Surface below ship"):"Arrival forecast";
            if(sample) forecast=Coordinates(latitude,longitude);
            Text(new Rect(x+23,336,302,25),sample || clear?forecast:"Entry point in eclipse",16,sample || clear?aqua:gold,bold:true);
            string falls=SnowReading.Name(world,latitude,longitude).ToLowerInvariant();
            var now=WorldClimate.DayAt(world,latitude,longitude,world==OceanWorld.World && airy?Mathf.Max(0,OceanWorld.Height(latitude*OceanWorld.Radius,longitude*OceanWorld.Radius)):0,epoch);
            Text(new Rect(x+189,336,136,25),Warm(now.Now),16,now.Deadly?warning:paper,TextAnchor.MiddleRight,true);
            for(int i=0;i<(expanded?3:1);i++)
            {
                int minute=i==2?5:2*i;
                var f=i==0?conditions:air.FrontOn(world,latitude,longitude,minute*60);
                float y=360+22*i;
                Text(new Rect(x+23,y,66,25),i==0?"Now":$"+{minute} min",15,muted);
                Text(new Rect(x+89,y,80,25),$"{f.SurfaceWind.magnitude:0} m/s",15,paper);
                string reading=f.Warning.Length>0?f.Warning:airy?$"{f.Rain:0%} {falls}":"Vacuum";
                Text(new Rect(x+172,y,153,25),reading,15,f.Warning.Length>0?gold:paper,TextAnchor.MiddleRight,f.Warning.Length>0);
            }
            if(expanded)
            {
                // How long an open place can be walked on matters more than the view.
                double kills=now.UntilDeadly;
                if(now.Deadly) Read(428,"Deadly outside",double.IsInfinity(now.UntilSafe)?"always":$"for {Hours(now.UntilSafe)}",warning);
                else if(kills<now.Length) Read(428,"Deadly outside",$"in {Hours(kills)}",gold);
                else Read(428,"Visibility",Avionics.Visibility(conditions.Visibility).ToLowerInvariant(),paper);
                bool sunlit=now.Sunlit;
                double turn=sunlit?now.Sunset:now.Sunrise;
                if(guided && !sample)
                    Read(452,sunlit?"Day":"Night",$"{(sunlit?"Sunset":"Sunrise")} in {Hours(turn)}",sunlit?paper:gold);
                else Read(452,sunlit?"Sun sets":"Sun rises",$"in {Hours(turn)}",sunlit?paper:gold);
                int moon=OceanWorld.Moon(world);
                if(host>=0) Read(476,"Moon of",$"{OceanWorld.Name(host)}, {BinarySystem.Month(world)/3600:0} hours",aqua);
                else Read(476,"Moon",moon<0?"None":OceanWorld.Name(moon),aqua);
            }
            Button(more,expanded?"Less detail":"Weather and daylight",size:15);
            bool drop=target && CanDrop(game);
            bool canSet=CanSet(game);
            bool jumpable=CanJump(game);
            string homeHint=null;
            bool nearby=LocalOrbit(game,world) && guided && !route.Active && !route.Assisting && !canSet;
            if(!nearby && home && FocusedWorld==world && !FreightOpen && !Naming && !route.DestinationSet &&
                !route.Active && !route.Assisting && !canSet && !jumpable && !game.Manifest.Unsecured)
            {
                var guide=Guidance(world);
                if(temporary[world]!=null) homeHint="Follow the marker or press Stop";
                else if(guide?.Kind==PlaceKind.Home) homeHint="Follow the marker or Edit to stop";
                else if(!guide.HasValue && rows.Exists(r=>r.Home!=null && r.World==OceanWorld.World))
                    homeHint="Select a home to start guidance";
                if(homeHint!=null)
                    Text(new Rect(set.x,set.y,jump.xMax-set.x,set.height),temporary[world]!=null?"Temporary home route":
                        guide.HasValue?"Guiding you home":"Home guidance",16,aqua,TextAnchor.MiddleCenter,true);
            }
            if(homeHint==null)
            {
                Button(set,drop?"Drop waypoint":target?"Waypoint set":home && canSet?"Set course":"Set waypoint",drop || canSet && !target);
                Button(jump,jumpable?game.pointer.Command(game):"Warp",jumpable,true);
            }
            string hint=suit && target?"Take the helm to warp":route.Active?"In warp":route.Assisting?"Guidance active":
                game.Manifest.Unsecured?"A case is still in hand":
                homeHint!=null?homeHint:
                nearby?$"Fly direct within {Transfer.DirectRange(world)*.001:0} km":
                home && !target?(canSet?"Set course to the marked place":"Select another world"):!target?"":
                game.damage.Integrity<=0?"Drive locked":game.pointer.Hint(game,true);
            if(!string.IsNullOrEmpty(hint)) Text(new Rect(x+23,set.y+50,302,28),suit?game.Hands.Prompt(hint):hint,15,jumpable?aqua:target?gold:muted,TextAnchor.MiddleCenter);
            if(FocusedWorld>=0 && !FreightOpen && !Naming)
            {
                if(Guidance(FocusedWorld) is Landmark place)
                {
                    signs.Draw(new Vector2(x+32,editPin.center.y),20,place.Kind,Landmark.Tint(place.Kind),place.Name);
                    string far=home && !route.Active?Range(Away(game,place.Latitude,place.Longitude)):"";
                    Text(new Rect(x+49,editPin.y,124,36),Fit(place.Label,122,14,false),14,aqua);
                    Text(new Rect(x+174,editPin.y,69,36),far,13,muted,TextAnchor.MiddleRight);
                    Button(editPin,temporary[FocusedWorld]!=null?"Stop":"Edit");
                }
                else Text(new Rect(x+23,editPin.y,302,36),"Point at the surface for weather",15,muted,TextAnchor.MiddleCenter);
            }
        }

        internal static double RangeKm(Expedition game,int world)
        {
            double epoch=BinarySystem.Time;
            double lat=game.Latitude,lon=game.SurfaceAngle;
            var normal=new double3(Math.Sin(lat),Math.Cos(lat)*Math.Cos(lon),Math.Cos(lat)*Math.Sin(lon));
            var origin=game.Route.Active?game.Route.BarycentricPosition:game.InOrbit?game.Path.BarycentricPosition:
                BinarySystem.Centre(OceanWorld.World,epoch)+(OceanWorld.Radius+game.Altitude)*normal;
            var delta=BinarySystem.Centre(world,epoch)-origin;
            return math.max(0,math.length(delta)-OceanWorld.RadiusOf(world)-ProximityFlight.OrbitHeightOf(world))*.001;
        }
    }
}
