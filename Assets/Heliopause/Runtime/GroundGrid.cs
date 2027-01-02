using UnityEngine;

namespace Heliopause
{
    // The ground as the ship's scan sees it, drawn over the land beyond the glass by
    // ShipRadar.shader. A pulse leaves it behind for a while. Without one it comes only
    // when the pilot flies low and can hardly make out the ground.
    internal sealed partial class GroundGrid
    {
        internal const float Stays=15, Fades=3;
        const float Low=1000, Look=.25f;

        struct Ring
        {
            internal Place Origin;
            internal float Age, Descent, Travel, Reach;
            internal readonly bool Lit => Travel>0 && Age<Descent+Travel+Stays+Fades;
            internal readonly bool Running => Travel>0 && Age<Descent+Travel;
        }
        // The last pulse stays until the next one has passed over it.
        Ring now,last;
        bool withOre,blind;
        Vector2 track=Vector2.up;

        // Keep the stripes fixed on the land even if the pilot turns after scanning.
        void SetTrack(Expedition game)
        {
            var v=game.Local.Velocity;
            track=new Vector2(v.x,v.z);
            if(track.sqrMagnitude>=1) track.Normalize();
            else
            {
                float heading=TerrainChart.Heading(game)*Mathf.Deg2Rad;
                track=new Vector2(Mathf.Sin(heading),Mathf.Cos(heading));
            }
        }

        float wait,look,share;

        internal bool Blind => blind;
        // How far the pilot can make out the ground, in metres, as last measured.
        internal float Sight { get; private set; }=float.PositiveInfinity;
        internal bool Lit => share>0 || now.Lit || last.Lit;

        // One pulse for ore or animals and the ground, as far as that scan reaches.
        // The ore ring waits for its worker.
        internal bool Send(Expedition game,bool ore,float reach)
        {
            if(now.Running || game.InOrbit || !game.weather.TerrainReady || game.Local.Clearance>reach) return false;
            SetTrack(game);
            last=now;
            var origin=new Place(OceanWorld.World,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,game.Local.Position.y);
            var (descent,travel)=OreSweep.Pace(origin.Level-OceanWorld.Height(origin.East,origin.North),reach);
            now=new Ring { Origin=origin,Reach=reach,Descent=descent,Travel=travel };
            withOre=ore;
            return true;
        }

        internal void Tick(Expedition game,bool seen)
        {
            float dt=Time.deltaTime;
            if(now.Travel>0 && (game.InOrbit || game.Route.InTransitSpace || now.Origin.World!=OceanWorld.World)) now=last=default;
            var ore=game.weather.Minerals;
            if(now.Lit && !(withOre && now.Age==0 && ore.Running && !ore.Active)) now.Age+=dt;
            if(last.Lit) last.Age+=dt;

            bool low=seen && game.Hovering && !game.Local.Seated && game.Local.Clearance<(blind?1.1f:1)*Low;
            if(!low)
            {
                blind=false;
                wait=look=0;
            }
            else if((look-=dt)<=0)
            {
                look=Look;
                Sight=game.weather.Sight(game);
                // Two limits and some patience, or a gust of rain would switch it back and forth.
                float need=Mathf.Max(150,1.5f*game.Local.Clearance);
                bool change=blind?Sight>1.7f*need:Sight<need;
                wait=change?wait+Look:0;
                if(wait>=(blind?4:2)) (blind,wait)=(!blind,0);
            }
            if(blind && !Lit) SetTrack(game);
            share=seen?Mathf.MoveTowards(share,blind?1:0,dt/2):0;
            HoldGridForTiming();
        }

        partial void HoldGridForTiming();

        // Where the ship stands above the ring, how old it is and how long it runs.
        static Vector4 Place(Expedition game,in Ring ring)
        {
            if(!ring.Lit) return Vector4.zero;
            var at=Expedition.Course(game,game.Latitude,game.SurfaceAngle,ring.Origin.Latitude,ring.Origin.Longitude);
            return new Vector4(at.x,at.y,ring.Age-ring.Descent,ring.Travel);
        }

        internal void Readings(Expedition game,Material ink)
        {
            ink.SetVector("_Ring",Place(game,now));
            ink.SetVector("_LastRing",Place(game,last));
            double r=OceanWorld.Radius;
            // Project before wrapping so crossing a map tile cannot shift the lines.
            double along=(game.Latitude*track.x+game.SurfaceAngle*track.y)*r;
            ink.SetVector("_Track",new Vector4(track.x,track.y,(float)(along%4096),game.ObservedHull==ShipType.Swift?1:0));
            // The ore scan draws its own front.
            ink.SetVector("_Sweep",new Vector4(Mathf.Max(1,now.Reach),Mathf.Max(1,last.Reach),withOre?0:1,share));
            ink.SetFloat("_Below",OceanWorld.Height(game.Latitude*r,game.SurfaceAngle*r)-game.Local.Position.y);
        }

        // The same share as in the shader, for what is drawn as a whole.
        internal float Shown(Expedition game,Vector2 at)
        {
            float Swept(in Ring ring)
            {
                if(!ring.Lit) return 0;
                var place=Place(game,ring);
                float far=(at-(Vector2)place).magnitude/ring.Reach, since=place.z-place.w*Mathf.Sqrt(Mathf.Min(1,far));
                return far>1?0:Mathf.Clamp01(since/.35f)*(1-Mathf.SmoothStep(0,1,(since-Stays)/Fades));
            }
            return Mathf.Max(share*Mathf.InverseLerp(1100,800,at.magnitude),Mathf.Max(Swept(now),Swept(last)));
        }
    }

    public sealed partial class Avionics
    {
        internal readonly GroundGrid Ground=new();
        bool LandInSight => ScreensOn && ShowFlightTabs && !game.Exterior && !game.ChangingSeat && !game.Map.Open &&
            !game.AtTitle && !game.Lost && !game.CraneSeen;
        internal bool GroundSeen => Ground.Lit && LandInSight;

        internal void GroundReadings(Material ink)
        {
            double r=OceanWorld.Radius;
            bool feet=game.Local.Clearance<80;
            float slope=Vector3.Angle(game.Local.GroundNormal,Vector3.up);
            ink.SetFloat("_Caution",feet && chart!=null && TerrainChart.LandingCaution(slope,chart.DryPads(game))?1:0);
            ink.SetColor("_Dry",White);
            ink.SetColor("_Steep",Gold);
            ink.SetColor("_Water",TerrainChart.Shore);
            ink.SetColor("_Wave",Cyan);
            ink.SetMatrix("_Deck",Matrix4x4.Rotate(game.Rotation));
            // Keep the origin small enough to retain centimetres. Every pitch divides 4096.
            ink.SetVector("_Origin",new Vector4((float)(game.Latitude*r%4096),game.Local.Position.y,(float)(game.SurfaceAngle*r%4096),0));
            ink.SetVector("_Limits",new Vector4(Mathf.Cos(TerrainChart.MaxSlope*Mathf.Deg2Rad),
                OceanWorld.HasSea(OceanWorld.World)?OceanWorld.Waterline(game.Latitude*r,game.SurfaceAngle*r)-OpenOcean.Draft:-1e6f,
                game.Local.Clearance,game.WaterSite?1:0));
            Ground.Readings(game,ink);
        }
    }

    public sealed partial class Instruments
    {
        // A home stands on the grid as one outline around its walls and roof.
        void GridHomes(float w,float h)
        {
            if(Event.current.type!=EventType.Repaint || !game.avionics.GroundSeen) return;
            var pen=pulseMask?.Pen(w,h);
            if(!pen) return;
            lens=game.eyes.projectionMatrix*game.eyes.worldToCameraMatrix;
            lines.Clear();
            foreach(var site in game.Home.Ledger.Sites)
            {
                if(game.Home.Of(site) is not { Distance: <HomeField.Far } view || view.Blocks.Count==0) continue;
                game.Home.Locate(site,out var at,out var turn);
                var level=game.Rotation*at;
                float shown=game.avionics.Ground.Shown(game,new Vector2(level.x,level.z));
                if(shown<=0) continue;
                var box=new Bounds(view.Blocks[0].Centre,Vector3.zero);
                foreach(var block in view.Blocks)
                {
                    Vector3 x=block.Turn*Vector3.right*block.Half.x,y=block.Turn*Vector3.up*block.Half.y,z=block.Turn*Vector3.forward*block.Half.z;
                    box.Encapsulate(new Bounds(block.Centre,2*new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
                        Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z))));
                }
                int count=0;
                for(;count<8;count++)
                {
                    var corner=box.center+Vector3.Scale(box.extents,new Vector3((count&1)*2-1,(count&2)-1,(count&4)/2-1));
                    var p=Project(at+turn*corner);
                    if(p.w<.1f) break;
                    veinPixels[count]=new Vector2((1+p.x/p.w)*w*.5f,(1-p.y/p.w)*h*.5f);
                }
                if(count<8) continue;
                int n=PulseHull.Outline(veinPixels,count,contour);
                var tint=CabinLight.Cabin.gamma;
                tint.a=.7f*shown;
                for(int i=0;i<n;i++) lines.Add((contour[i],contour[(i+1)%n],tint,1.6f));
            }
            if(lines.Count>0) Plot(w,h,pen);
            lines.Clear();
        }
    }
}
