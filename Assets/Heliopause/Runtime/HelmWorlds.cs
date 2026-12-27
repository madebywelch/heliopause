using UnityEngine;

namespace Heliopause
{
    // Every other world the pilot can really see through the glass answers to
    // the pointer. It uses the discs of the drawn sky, so a mark can neither
    // miss its planet nor give away one behind the world below.
    public sealed partial class HelmPointer
    {
        // Below three units a disc is lost among the stars. A world wider than
        // Widest fills the pane, and in warp or under the dot it is scenery.
        const float SmallDisc=3, SmallMark=6, Near=30, Widest=32, WidestAhead=12;

        internal readonly struct Sighting
        {
            public readonly Vector2 Point;
            public readonly float Radius,Angle;
            public readonly bool Small;
            public bool Seen => Radius>0;
            internal Sighting(Vector2 point,float radius,float angle,bool small)
            {
                Point=point;
                Radius=radius;
                Angle=angle;
                Small=small;
            }
        }

        readonly Sighting[] sky=new Sighting[OceanWorld.WorldCount];
        readonly double[] ranges=new double[OceanWorld.WorldCount];
        internal Sighting Sky(int world) => sky[world];
        public int Seen { get; private set; }
        internal double RangeKm(int world) => ranges[world];
        // The world under the pointer, or under the dot, unless it is the
        // destination. That one has its own card.
        public int Pointed { get; private set; }=-1;
        public Rect PointedTag { get; private set; }
        int pointedSide=-1;
        // The helm has said once that worlds can be clicked.
        bool offered;
        // Only one card is ever drawn. Other marks keep clear of this.
        internal Rect Card => PointedTag.width>0 ? PointedTag :
            WarpButton.width>0 ? Rect.MinMaxRect(WarpButton.xMin,WarpButton.yMin,DestinationTag.xMax,DestinationTag.yMax) : DestinationTag;

        static float DiscAngle(int world) => Mathf.Asin(Mathf.Clamp01(FlightScenery.Disc(world).w))*Mathf.Rad2Deg;

        void Measure(Expedition game)
        {
            for(int i=0;i<ranges.Length;i++) ranges[i]=StarMap.RangeKm(game,i);
        }

        // At least a quarter of the disc's width shows past every nearer world.
        bool Exposed(int world)
        {
            float angle=DiscAngle(world);
            for(int i=0;i<ranges.Length;i++)
                if(i!=world && ranges[i]<ranges[world] &&
                    Vector3.Angle(FlightScenery.Disc(i),FlightScenery.Disc(world))+.5f*angle<DiscAngle(i)) return false;
            return true;
        }

        void Survey(Expedition game,Camera camera,float focal,float unit)
        {
            System.Array.Clear(sky,0,sky.Length);
            Seen=0;
            if(!game.InOrbit || game.Route.Active || game.Crew?.Visiting==true ||
                !game.Power.Live || !game.systems.IsOn("Instruments")) return;
            for(int i=0;i<sky.Length;i++)
            {
                if(i==OceanWorld.World && !game.Route.InTransitSpace || !Exposed(i)) continue;
                float angle=DiscAngle(i);
                var direction=Quaternion.Inverse(game.Rotation)*(Vector3)FlightScenery.Disc(i);
                float ahead=camera.transform.InverseTransformDirection(direction).z;
                if(ahead<=0 || angle>=Widest) continue;
                Vector2 point=camera.WorldToScreenPoint(camera.transform.position+direction*100);
                float disc=Disc(focal,angle,ahead);
                bool small=disc<SmallDisc*unit;
                if(small ? !glass.Marks(point,SmallMark*unit) : !glass.Shows(point,disc)) continue;
                sky[i]=new Sighting(point,small?SmallMark*unit:disc+Clearance*unit,angle,small);
                Seen++;
            }
        }

        // The corners stand this far outside the limb.
        const float Clearance=6;
        static float Disc(float focal,float angle,float ahead) => focal*Mathf.Tan(angle*Mathf.Deg2Rad)/(ahead*ahead);

        internal int Corners(Vector2 marker,float radius,float unit)
        {
            int visible=0;
            for(int i=0;i<4;i++)
            {
                var corner=new Vector2(i%2==0?-1:1,i<2?1:-1);
                if(glass.Marks(marker+corner*(radius-4*unit),7*unit)) visible|=1<<i;
            }
            return visible;
        }

        void Point(Expedition game,float unit,int prior,Rect held)
        {
            // An open action keeps its place even where it covers another world.
            if(Free && (DestinationTag.Contains(cursor) || WarpButton.Contains(cursor))) return;
            float best=float.PositiveInfinity;
            // With the action open only a direct hit counts, or the way from
            // the disc to its button would call up every neighbour.
            float reach=Free && !Selected ? Near*unit : 0;
            if(Free && prior>=0 && sky[prior].Seen && held.Contains(cursor)) Pointed=prior;
            else if(glass.Window(cursor))
                for(int i=0;i<sky.Length;i++)
                {
                    var s=sky[i];
                    if(!s.Seen || !Free && (s.Small || s.Angle>=WidestAhead)) continue;
                    float gap=(s.Point-cursor).magnitude-s.Radius;
                    if(gap>reach) continue;
                    // A moon in front of its planet is the one that was meant.
                    if(gap<=0) gap=(float)(ranges[i]*1e-9)-1;
                    if(gap>=best) continue;
                    best=gap;
                    Pointed=i;
                }
            if(Pointed>=0 && game.Route.DestinationSet && Pointed==game.Route.TargetWorld) Pointed=-1;
            if(Pointed!=prior) pointedSide=-1;
            if(Free && Pointed>=0 && glass.Label(sky[Pointed].Point,sky[Pointed].Radius,unit,sky,Pointed,ref pointedSide,out var tag))
                PointedTag=Face(tag,unit);
        }

        static Rect Face(Vector2 tag,float unit) => new(tag.x-84*unit,tag.y-5*unit,168*unit,44*unit);

        // The same order as Set waypoint on the map, so the screens, the save
        // and the crew all follow. The card then offers the warp.
        void Choose(Expedition game)
        {
            int world=Pointed;
            if(!game.Route.CanSelect(world)) return;
            offered=true;
            game.Map.SetCourse(game,world);
            // The card becomes the destination's without moving.
            displayedWorld=world;
            courseSide=pointedSide;
            Project(game);
            Selected=game.Route.DestinationSet && game.Route.TargetWorld==world;
            Project(game);
        }

        // Gravity and air at sea level, as on the map.
        internal string Describe(Expedition game,int world)
        {
            if(!game.Route.CanSelect(world)) return "J cancels guidance first";
            var ground=WorldAtmosphere.Sample(world,0,0);
            float air=ground.GroundPressureKPa;
            return $"{ground.GroundGravity:0.00} m/s²    "+(air<.05f ? "No air" : $"Air {air.ToString(air<10?"0.0":"0")} kPa");
        }
    }

    public sealed partial class Instruments
    {
        readonly float[] worldGlow=new float[OceanWorld.WorldCount];
        float seekGlow, cardGlow=1, skyDrawn;
        int cardWorld=-1;
        Vector2 cardLean;

        static Color Faded(Color color,float alpha)
        {
            color.a*=Mathf.Max(0,alpha);
            return color;
        }

        // Corner marks leave the actual body and its limb unobstructed.
        void Brackets(Vector2 pixel,float radius,int visible,Color color,float scale)
        {
            float cx=pixel.x/scale, cy=(Screen.height-pixel.y)/scale, r=radius/scale;
            float arm=Mathf.Min(10,r*.6f);
            for(int i=0;i<4;i++)
            {
                if((visible & (1<<i))==0) continue;
                float dx=i%2==0 ? -1 : 1, dy=i<2 ? -1 : 1;
                float px=cx+dx*r, py=cy+dy*r;
                Fill(px-(dx>0?arm-1:0),py,arm,1.5f,color);
                Fill(px,py-(dy>0?arm-1:0),1.5f,arm,color);
            }
        }

        void Card(Rect rect,string name,string range,string hint,Color accent,Color ink,float alpha,float scale)
        {
            float x=rect.x/scale, y=(Screen.height-rect.yMax)/scale, width=rect.width/scale;
            Fill(x,y,width,44,Faded(panel,alpha));
            Fill(x,y,2,44,Faded(accent,alpha));
            Text(x+10,y-2,name,14,Faded(frost,alpha),69);
            Text(x+79,y-2,range,13,Faded(accent,alpha),width-79);
            Text(x+10,y+17,hint,13,Faded(ink,alpha),width-10);
        }

        // Everything comes and goes over a fraction of a second. One card gives
        // way before the next appears, so two can never lie on each other.
        void SkyMarks(float scale)
        {
            var ptr=game.pointer;
            float now=Time.unscaledTime, step=Mathf.Clamp(now-skyDrawn,0,.1f)/.14f;
            skyDrawn=now;
            seekGlow=Mathf.MoveTowards(seekGlow,ptr.Free?1:0,step);
            for(int i=0;i<worldGlow.Length;i++)
            {
                var s=ptr.Sky(i);
                worldGlow[i]=s.Seen ? Mathf.MoveTowards(worldGlow[i],ptr.Pointed==i?1:0,step) : 0;
                if(!s.Seen || game.Route.DestinationSet && game.Route.TargetWorld==i) continue;
                // Holding Option alone shows what there is to click.
                float alpha=Mathf.Max(.75f*worldGlow[i],(s.Small?.36f:.24f)*seekGlow);
                if(alpha>0) Brackets(s.Point,s.Radius,ptr.Corners(s.Point,s.Radius,scale),Faded(water,alpha),scale);
            }
            int wanted=ptr.PointedTag.width>0 ? ptr.Pointed : -1;
            // A click turns the card into the destination's, in the same place.
            if(wanted<0 && cardWorld>=0 && game.Route.DestinationSet && game.Route.TargetWorld==cardWorld) cardWorld=-1;
            cardGlow=Mathf.MoveTowards(cardGlow,cardWorld==wanted?1:0,step);
            if(cardGlow<=0) cardWorld=wanted;
            if(cardWorld==wanted)
            {
                // Where an upright drives the card to another place, it comes up softly
                // there. Below zero it waits, so a fast turn does not make it blink.
                var lean=wanted<0 ? ptr.DestinationTag.center-ptr.Marker : ptr.PointedTag.center-ptr.Sky(wanted).Point;
                if((lean-cardLean).sqrMagnitude>1600*scale*scale) cardGlow=-1;
                cardLean=lean;
            }
            if(cardWorld<0 || cardWorld!=wanted) return;
            Card(ptr.PointedTag,OceanWorld.Name(wanted),Avionics.SpaceRange(ptr.RangeKm(wanted)),ptr.Describe(game,wanted),
                water,muted,cardGlow,scale);
        }
    }
}
