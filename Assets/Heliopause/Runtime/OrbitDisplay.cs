using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // The present orbit in its own plane, seen from the side where the ship
    // turns anticlockwise. The star lies to the right, so the picture stays
    // still while the ship runs round it.
    public readonly struct OrbitShape
    {
        readonly double p,mu,turn;
        public readonly double Eccentricity,Low,Ship;
        public readonly float StarHeight;
        public readonly bool Daylight;
        public readonly Vector2 Heading;

        // All three vectors are in the ship's east, up, north frame.
        public OrbitShape(double radius,Vector3 velocity,Vector3 star,double gravity)
        {
            var up=new double3(0,1,0);
            var v=new double3(velocity.x,velocity.y,velocity.z);
            var s=math.normalizesafe(new double3(star.x,star.y,star.z),up);
            // A vertical fall has no plane. Take the one through north.
            var side=v.x*v.x+v.z*v.z<1e-6?new double3(0,0,1):new double3(v.x,0,v.z);
            var normal=math.normalize(math.cross(up,side));
            StarHeight=(float)math.dot(s,normal);
            var flat=s-normal*math.dot(s,normal);
            turn=math.length(flat);
            var x=turn<.02?up:flat/turn;
            var y=math.cross(normal,x);
            var spin=math.cross(up*radius,v);
            mu=gravity;
            p=math.lengthsq(spin)/mu;
            var toLow=math.cross(v,spin)/mu-up;
            Eccentricity=math.length(toLow);
            Ship=Math.Atan2(y.y,x.y);
            Low=Eccentricity<1e-7?Ship:Math.Atan2(math.dot(toLow,y),math.dot(toLow,x));
            Daylight=s.y>0;
            Heading=((Vector2)new float2((float)math.dot(v,x),(float)math.dot(v,y))).normalized;
        }

        // Infinite in the directions an escaping ship never reaches.
        public double RadiusAt(double angle)
        {
            double d=1+Eccentricity*Math.Cos(angle-Low);
            return d>1e-9?p/d:double.PositiveInfinity;
        }

        bool Closed => Eccentricity<1-1e-9 && p>0;
        double Motion { get { double a=p/(1-Eccentricity*Eccentricity); return Math.Sqrt(mu/(a*a*a)); } }
        public double Period => Closed?2*Math.PI/Motion:double.PositiveInfinity;

        double Mean(double angle)
        {
            double half=(angle-Low)*.5;
            double e=2*Math.Atan2(Math.Sqrt(1-Eccentricity)*Math.Sin(half),Math.Sqrt(1+Eccentricity)*Math.Cos(half));
            return e-Eccentricity*Math.Sin(e);
        }

        // Seconds until the ship passes over this angle.
        public double Until(double angle)
        {
            if(!Closed) return double.PositiveInfinity;
            double m=(Mean(angle)-Mean(Ship))%(2*Math.PI);
            return (m<0?m+2*Math.PI:m)/Motion;
        }

        // The ground track crosses the edge of the day a quarter turn either
        // side of the star.
        public double UntilTerminator => turn<.02?double.PositiveInfinity:Until(Daylight?Math.PI/2:-Math.PI/2);

        public bool Shadowed(double angle,double radius,double planet)
        {
            double toward=radius*Math.Cos(angle)*turn;
            return toward<0 && radius*radius-toward*toward<planet*planet;
        }
    }

    public sealed partial class Avionics
    {
        static readonly Rect DropTab=new(163,-146,72,33);
        static readonly Vector2 OrbitView=new(-176,33), GroundView=new(176,33);
        const float ViewRadius=58;

        struct Stop
        {
            public string name;
            public Vector2 offset;
            public Color tint;
            public float rank;
            public bool chosen;
        }
        readonly Stop[] stops=new Stop[3];
        int stopCount;

        // Freight in hand comes first, then the followed place, then whatever
        // is nearest.
        void AddStop(string name,double east,double north,Color tint,bool chosen,float rank)
        {
            var offset=FreightRoute.Offset(game,east,north);
            for(int i=0;i<stopCount;i++)
                if(stops[i].name==name && (stops[i].offset-offset).sqrMagnitude<1) return;
            var stop=new Stop {name=name,offset=offset,tint=tint,chosen=chosen,rank=rank+offset.magnitude};
            int at=stopCount;
            while(at>0 && stops[at-1].rank>stop.rank) at--;
            if(at==stops.Length) return;
            stopCount=Mathf.Min(stopCount+1,stops.Length);
            for(int i=stopCount-1;i>at;i--) stops[i]=stops[i-1];
            stops[at]=stop;
        }

        void FindStops()
        {
            stopCount=0;
            const float later=1e9f;
            var manifest=game.Freight;
            for(int i=0;i<(manifest?.Capacity??0);i++)
            {
                var job=manifest[i];
                bool pickup=job?.Stage==FreightStage.Pickup;
                if(job?.NextWorld!=OceanWorld.World || !pickup && !job.Aboard) continue;
                bool focus=job==manifest.Focus;
                AddStop(pickup?"PICKUP":"DELIVERY",pickup?job.PickupLZEast:job.DropEast-FreightRoute.Apron,
                    pickup?job.PickupNorth:job.DropNorth,Gold,focus,focus?0:later);
            }
            int world=OceanWorld.World;
            double r=OceanWorld.Radius;
            bool any=game.Map.TrySurfacePin(world,out double followLat,out double followLon);
            if(any) AddStop(game.Map.FollowedName(world).ToUpperInvariant(),followLat*r,followLon*r,Cyan,true,later*.5f);
            for(int i=0;any && i<game.Map.SurfacePinCount(world);i++)
            {
                game.Map.TrySurfacePin(world,i,out double lat,out double lon);
                if(lat==followLat && lon==followLon) continue;
                AddStop(game.Map.PinName(world,i).ToUpperInvariant(),lat*r,lon*r,Cyan,false,later);
            }
            var site=LandingSite.Current;
            if(site.Valid) AddStop("LANDING SITE",site.East,site.North,White,false,later);
        }

        // One quiet line for a world picked on the map, with the way to drop it.
        void DestinationLine(Panel p,Color tint)
        {
            var route=game.Route;
            DestinationMark(p,new(-226,-129),tint);
            p.Text(-212,-135,route.Destination,19,White,false,78);
            if(!game.InOrbit)
                p.Text(-126,-135,$"CLIMB TO {Squall.AtmosphereTop*.001f:0} KM TO WARP",17,Muted,false,272);
            else
            {
                p.Text(-126,-135,SpaceRange(route.DistanceKm),17,White,false,102);
                if(route.Clear && route.Aligned) p.Text(-10,-135,"J   WARP",19,Cyan,false,160);
                else if(route.Clear) p.Text(-10,-135,$"{route.Error.x:R 0.0;L 0.0;0}°   {route.Error.y:UP 0.0;DN 0.0;0}°",19,tint,false,160);
                else
                {
                    string why=route.Eclipsed?"ECLIPSED":"BLOCKED";
                    p.Text(-10,-135,route.CanWait?$"{why} FOR {TimeLeft(route.WaitSeconds/game.Warp)}":why,17,tint,false,160);
                }
            }
            if(CanSurvey) Tab(p,DropTab,DropFocus,"DROP",false);
        }

        void DrawOrbit(Panel p,OrbitShape orbit,double low,double high,bool falling)
        {
            var c=OrbitView;
            double planet=OceanWorld.Radius;
            double ship=planet+game.Altitude;
            // To scale. A long ellipse or an escape is cut off at the rim.
            double far=Math.Max(ship,double.IsFinite(high) && high<5*planet?planet+high:Math.Max(1.45*ship,3*planet));
            float unit=(float)(52/far), disc=(float)planet*unit;
            const int rows=33;
            for(int half=0;half<2;half++)
            {
                var ink=half==0?new Color(.009f,.026f,.042f):new Color(.032f,.150f,.180f);
                for(int i=0;i<rows;i++)
                {
                    float a=Mathf.PI*i/(rows-1), w=disc*Mathf.Sin(a), y=c.y-disc*Mathf.Cos(a), edge=c.x-w*orbit.StarHeight;
                    p.ChartPoint(half==0?c.x-w:edge,y,ink,2,0,i);
                    p.ChartPoint(half==0?edge:c.x+w,y,ink,2,1,i);
                }
            }
            p.Circle(c,disc,1.2f,Muted);
            p.Circle(c+new Vector2(ViewRadius,0),1.5f,3,Gold);
            Vector2 At(double angle,double radius) =>
                c+new Vector2((float)Math.Cos(angle),(float)Math.Sin(angle))*((float)radius*unit);
            const int steps=96;
            for(int i=0;i<steps;i++)
            {
                double a=orbit.Ship+2*Math.PI*i/steps, b=a+2*Math.PI/steps;
                double from=orbit.RadiusAt(a), to=orbit.RadiusAt(b);
                if(Math.Min(from,to)<planet || Math.Max(from,to)>1.03*far)
                {
                    // An escape never comes round again. Show only what is ahead.
                    if(orbit.Eccentricity<1) continue;
                    if(i==0) p.Line(At(orbit.Ship,ship),At(orbit.Ship,ship)+orbit.Heading*15,2.2f,Cyan);
                    break;
                }
                p.Line(At(a,from),At(b,to),2.2f,orbit.Shadowed(a,from,planet)?Muted:Cyan);
            }
            if(falling)
            {
                // The way down ends here if nothing changes.
                double reach=(orbit.RadiusAt(orbit.Low+Math.PI/2)/planet-1)/orbit.Eccentricity;
                var hit=At(orbit.Low-Math.Acos(math.clamp(reach,-1,1)),planet);
                p.Line(hit+new Vector2(-4,-4),hit+new Vector2(4,4),2.5f,Gold);
                p.Line(hit+new Vector2(-4,4),hit+new Vector2(4,-4),2.5f,Gold);
            }
            else if(low>0 && high-low>.05*planet)
            {
                void Mark(double angle,double radius,string letter)
                {
                    var at=At(angle,radius);
                    p.Circle(at,1.5f,3,White);
                    at+=(c-at).normalized*11;
                    p.Text(at.x,at.y-5,letter,14,White,true);
                }
                Mark(orbit.Low,planet+low,"L");
                if(double.IsFinite(high) && planet+high<=far) Mark(orbit.Low+Math.PI,planet+high,"H");
            }
            var point=At(orbit.Ship,ship);
            var along=orbit.Heading==Vector2.zero?Vector2.up:orbit.Heading;
            var side=Vector2.Perpendicular(along)*6;
            for(int pass=0;pass<2;pass++)
            {
                float size=pass==0?7:3.5f;
                var ink=pass==0?CabinLight.Hull:White;
                p.Line(point-along*5+side,point+along*6,size,ink);
                p.Line(point-along*5-side,point+along*6,size,ink);
            }
        }

        // The ground below with the bow up, and the way the ship moves over it.
        void DrawGround(Panel p,float heading,bool deep)
        {
            var c=GroundView;
            var route=game.Route;
            if(deep)
            {
                p.Circle(c,46,2,Muted);
                Compass(p,c,46,heading);
            }
            else
            {
                chart.Draw(p,c,game,false,radius:ViewRadius);
                p.Circle(c,ViewRadius-1,1.5f,Muted);
            }
            var velocity=game.Path.LocalVelocity;
            var motion=TerrainChart.Relative(new(velocity.x,velocity.z),heading);
            if(motion.sqrMagnitude>1)
            {
                var d=motion.normalized;
                var side=Vector2.Perpendicular(d)*5;
                var tip=c+d*32;
                p.Line(c+d*11,tip,2.5f,Cyan);
                p.Line(tip-d*7+side,tip,2.5f,Cyan);
                p.Line(tip-d*7-side,tip,2.5f,Cyan);
            }
            if(!deep)
                for(int i=stopCount-1;i>=0;i--)
                {
                    var at=TerrainChart.Relative(stops[i].offset,heading)*(ViewRadius/chart.Range);
                    // Beyond the edge the arrows in the list are enough.
                    if(at.magnitude<ViewRadius-7) DestinationMark(p,c+at,stops[i].tint);
                }
            if(route.DestinationSet)
            {
                // A direction over the ground, not a projection of pitch.
                var aim=TerrainChart.Relative(new(route.Target.x,route.Target.z),heading);
                if(aim.sqrMagnitude>1e-8f)
                {
                    var at=c+aim.normalized*(deep?46:ViewRadius-1);
                    p.Circle(at,4.5f,9,CabinLight.Hull);
                    DestinationMark(p,at,route.Clear && route.Aligned?Cyan:Gold);
                }
            }
            if(!deep)
            {
                var label=c+Direction(-heading)*(ViewRadius-11);
                p.Bar(label.x-7,label.y,14,15,CabinLight.Hull);
                p.Text(label.x,label.y-5,"N",15,Cyan,true);
            }
            Bow(p,c);
        }

        void DrawStops(Panel p,float heading)
        {
            if(stopCount==0)
            {
                p.Text(-235,-60,"NO PLACES ON THIS WORLD",17,Muted,false,224);
                p.Text(-235,-83,"M   MARK ONE ON THE MAP",17,Muted,false,224);
                return;
            }
            for(int i=0;i<stopCount;i++)
            {
                float y=-60-23*i;
                var stop=stops[i];
                float range=stop.offset.magnitude;
                if(range>=1)
                {
                    // Points the way to turn, like the sign on the trike.
                    var d=TerrainChart.Relative(stop.offset,heading)/range;
                    var side=Vector2.Perpendicular(d)*5;
                    var at=new Vector2(-227,y+6);
                    p.Line(at-d*7,at+d*7,2.5f,stop.tint);
                    p.Line(at+d+side,at+d*7,2.5f,stop.tint);
                    p.Line(at+d-side,at+d*7,2.5f,stop.tint);
                }
                p.Text(-213,y,stop.name,17,stop.tint,false,92);
                p.Text(-114,y,range<1?"HERE":$"{Bearing(stop.offset):000}°",17,White,false,38);
                p.Text(-71,y,range>=100000?$"{range*.001f:N0} KM":Distance(range),17,White,false,61);
            }
        }

        (string text,Color tint) ComeDown(bool falling,bool deep)
        {
            var route=game.Route;
            float top=Squall.AtmosphereTop;
            if(game.Warp>1) return ("T   REAL TIME BEFORE YOU COME DOWN",Gold);
            if(!game.EngineOn) return ("I   START THE ENGINES TO COME DOWN",White);
            if(deep) return ($"NOSE DOWN AND THRUST TO RETURN TO {route.Origin}",White);
            if(falling) return (OceanWorld.HasAir(OceanWorld.World)?$"COMING DOWN   /   AIR FROM {top*.001f:0} KM   /   H BRAKES":
                "COMING DOWN   /   NO AIR   /   H BRAKES",Gold);
            if(route.OrbitalHop) return ("J   FOLLOW THE ORBIT TO THE DEPOT",Cyan);
            if(stopCount>0 && stops[0].chosen)
            {
                double range=stops[0].offset.magnitude, height=game.Altitude;
                // Only a place above the horizon can be flown to in a straight dive.
                if(range<Math.Acos(OceanWorld.Radius/(OceanWorld.Radius+height))*OceanWorld.Radius)
                    return ($"TO {stops[0].name}   TURN TO {Bearing(stops[0].offset):000}°   NOSE DOWN {Math.Atan2(height,range)*Mathf.Rad2Deg:0}°",White);
            }
            return ("TO LAND   NOSE DOWN AND THRUST   OR HOLD C",White);
        }

        void Orbital(Panel p)
        {
            var route=game.Route;
            var path=game.Path;
            bool deep=route.InTransitSpace,bound=route.DestinationSet;
            var (low,high)=path.Apsides();
            bool freight=FreightApproach(out _,out _,out var mark);
            bool leaving=!path.IsBound,grazing=low<Squall.AtmosphereTop;
            // A held ship sinks only when released. A rising one comes back later.
            bool falling=grazing && !game.Holding && game.VerticalSpeed<0;
            // Beside the name stands how the ship moves round this world. Only
            // the bottom line speaks of a destination.
            string state=route.Waiting?"WAIT 30X":route.Assisting?"ALIGNING":game.Warp>1?"TIME 30X":
                freight?mark:falling?"COMING DOWN":leaving?"LEAVING":!grazing?"IN ORBIT":game.Holding?"HOLDING":"RISING";
            NavigationHeader(p,state,game.Warp>1 || freight || leaving || falling);

            float heading=TerrainChart.Heading(game);
            var velocity=path.LocalVelocity;
            var orbit=new OrbitShape(OceanWorld.Radius+path.Altitude,velocity,game.Sun.Direction,BinarySystem.Mu(path.World));
            FindStops();
            DrawOrbit(p,orbit,low,high,low<0 && !(leaving && game.VerticalSpeed>0));
            DrawGround(p,heading,deep);

            void Metric(int column,int row,string key,string value,Color tint)
            {
                float x=column==0?-106:8, y=81-row*42;
                p.Text(x,y,key,15,Muted,false,98);
                p.Text(x,y-23,value,23,tint,false,98);
            }
            string Height(double metres) => metres>=1e8?SpaceRange(metres*.001):$"{metres*.001:N0} KM";
            Metric(0,0,"HEIGHT",Height(path.Altitude),White);
            Metric(1,0,"SPEED",$"{path.Speed*.001:0.00} KM/S",White);
            Metric(0,1,"LOWEST",leaving && game.VerticalSpeed>0?"BEHIND":low<0?"GROUND":Height(low),falling?Gold:White);
            Metric(1,1,"HIGHEST",leaving?"NONE":Height(high),leaving?Gold:White);
            Metric(0,2,"TIME ROUND",low<0 || leaving?"NONE":TimeLeft((float)orbit.Period),White);
            bool moving=velocity.x*velocity.x+velocity.z*velocity.z>1;
            Metric(1,2,"TRACK",moving?$"{Bearing(velocity.x,velocity.z):000}°":"HOLDING",Cyan);
            p.Bar(-235,-39,470,1.5f,Grid);
            p.Line(new(-1,-46),new(-1,-108),1.5f,Grid);

            if(deep)
            {
                p.Text(-235,-60,$"{route.Origin} IS STRAIGHT DOWN",17,White,false,226);
                float climb=velocity.y;
                p.Text(-235,-83,$"{(climb<0?"FALLING":"CLIMBING")}   {Mathf.Abs(climb)*.001f:0.00} KM/S",17,Cyan,false,226);
                // The star has a bearing and range, but no warp action. Show
                // distance to its visible surface, not the inaccessible centre.
                var sun=game.Sun;
                float flux=sun.Flux;
                var solar=flux>HullDamage.SolarLimit?Red:HullDamage.SolarHeat(flux)>0?Gold:White;
                p.Text(8,-60,"STAR",17,Muted);
                p.Text(90,-60,SpaceRange(Math.Max(0,sun.Distance-SolarSystem.Radius)*.001),17,solar,false,145);
                Steering(p,-83,Transfer.SteeringError(sun.Direction,game.Attitude),solar);
                p.Text(8,-106,"SOLAR FLUX",17,Muted);
                string value=flux>=1e6?$"{flux*.000001f:0.0} MW/m²":flux>=1e4?$"{flux*.001f:0.0} kW/m²":$"{flux:0} W/m²";
                p.Text(130,-106,value,17,solar,false,104);
            }
            else
            {
                DrawStops(p,heading);
                float ground=chart.Elevation(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,
                    game.PilotSpeed*game.Warp*Refresh);
                string below=$"HDG {Bearing(Direction(heading)):000}°   OVER {(ground<0 && OceanWorld.HasSea(OceanWorld.World)?"OCEAN":"LAND")}";
                if(freight)
                {
                    ApproachWeather(p);
                    p.Text(8,-106,below,17,White,false,226);
                }
                else
                {
                    p.Text(8,-60,below,17,White,false,226);
                    var light=SurfaceLight();
                    double edge=orbit.UntilTerminator;
                    if(light.label!="ECLIPSE" && !grazing && double.IsFinite(edge))
                        light.label=orbit.Daylight?$"DAY BELOW   DARK IN {TimeLeft((float)edge)}":$"NIGHT BELOW   LIGHT IN {TimeLeft((float)edge)}";
                    p.Text(8,-83,light.label,17,light.tint,false,226);
                    p.Text(8,-106,OceanWorld.HasAir(OceanWorld.World)?$"AIR STARTS AT {Squall.AtmosphereTop*.001f:0} KM":"NO AIR TO SLOW DOWN IN",17,White,false,226);
                }
            }
            p.Bar(-235,-114,470,1.5f,Grid);
            if(bound) { DestinationLine(p,route.Clear && route.Aligned?Cyan:Gold); return; }
            var advice=ComeDown(falling,deep);
            p.Text(0,-135,advice.text,18,advice.tint,true,466);
        }
    }
}
