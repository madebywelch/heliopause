using System;
using UnityEngine;

namespace Heliopause
{
    // One lasting injury to the hull, in ship metres. Everything the crew can
    // see of it follows from these few numbers, so every pilot sees the same.
    internal readonly struct HullWound
    {
        internal enum Kind : byte { Blow, Slap, Frame, Eaten }

        internal readonly Kind kind;
        internal readonly Vector3 point,inward,way;
        internal readonly float speed,wreck,radius,depth,drag,heat,seed;
        internal readonly Color32 dust;
        internal readonly bool torn,mended,pane; // pane: it hit a window, and went through if torn
        internal readonly HullGash gash;         // of a torn one

        internal const float Belt=1.55f;
        internal const float Crazing=5; // m/s at which a window cracks
        internal static float Station(Vector3 anchor,HullWalls walls) => Mathf.Clamp(anchor.z,walls.Aft,walls.Fore);

        // Crumpling at the contact starts above the 2 m/s elastic limit and is
        // complete at 10 m/s. Above that whole frames give way, up to a wreck.
        internal static float Dent(float speed) => Mathf.Clamp01((speed*speed-4)/96);
        internal static float Wreck(float speed) => Mathf.Sqrt(Mathf.Clamp01((speed*speed-100)/2400));

        HullWound(Kind kind,Vector3 point,Vector3 inward,Vector3 slide,float speed,int ground,bool torn,bool mended,in HullGash gash=default,bool pane=false)
        {
            this.gash=gash; this.pane=pane;
            this.kind=kind; this.point=point; this.inward=inward; this.speed=speed; this.torn=torn; this.mended=mended;
            wreck=kind==Kind.Blow ? Wreck(speed) : 1;
            radius=kind switch { Kind.Blow=>.36f+1.02f*Dent(speed)+1.75f*wreck, Kind.Frame=>Belt, Kind.Slap=>3.4f, _=>2.3f };
            depth=kind switch { Kind.Blow=>.024f+.30f*Dent(speed)+.80f*wreck, Kind.Frame=>.58f, Kind.Slap=>.10f*Mathf.InverseLerp(5,30,speed), _=>.10f };
            slide-=inward*Vector3.Dot(slide,inward);
            float run=slide.magnitude;
            way=run>.05f ? slide/run : Vector3.zero;
            drag=Mathf.Clamp01(run/14);
            // Only metal that is dragged through the ground at speed is scorched.
            heat=kind==Kind.Blow && ground>0 ? Mathf.InverseLerp(30,130,run+speed) : 0;
            seed=Mathf.Abs(point.x*3.1f+point.y*7.7f+point.z*1.9f)%6.283f;
            dust=Ground.Tint(ground);
        }

        internal static HullWound Blow(Vector3 point,Vector3 inward,Vector3 slide,float speed,int ground,bool torn,bool mended,in HullGash gash=default,bool pane=false) =>
            new(Kind.Blow,point,inward,slide,speed,ground,torn,mended,gash,pane);
        // Water loads every plate at once. It dishes them between the frames.
        internal static HullWound Slap(Vector3 point,Vector3 inward,float speed) =>
            new(Kind.Slap,point,inward,Vector3.zero,speed,0,false,false);
        internal static HullWound Failure(Vector3 anchor,bool eroded,bool braced,HullWalls walls)
        {
            var at=new Vector3(anchor.x,anchor.y,Station(anchor,walls));
            var axis=new Vector3(0,walls.Axis(at.z),at.z);
            var inward=axis-at;
            inward=inward.sqrMagnitude>.01f ? inward.normalized : Vector3.down;
            return new(eroded ? Kind.Eaten : Kind.Frame,at,inward,Vector3.zero,0,0,false,braced);
        }

        internal float Reach => kind==Kind.Frame ? 9 : radius*(1+.7f*drag);

        internal bool Near(Vector3 p) => kind==Kind.Frame ? Mathf.Abs(p.z-point.z)<Belt+.3f : (p-point).sqrMagnitude<Reach*Reach;
        internal bool Near(in Bounds b) => kind==Kind.Frame ? b.min.z<point.z+Belt+.3f && b.max.z>point.z-Belt-.3f :
            b.SqrDistance(point)<Reach*Reach;

        // Soil that stays on the metal, as linear colours. The number travels
        // with the strike.
        internal static class Ground
        {
            internal const int Limit=4;
            internal static Color32 Tint(int kind) => kind switch
            {
                1 => new Color32(38,38,37,255),    // crushed rock
                2 => new Color32(21,17,12,255),    // topsoil
                3 => new Color32(58,43,28,255),  // sand
                4 => new Color32(178,190,204,255), // snow
                _ => default
            };

            internal static int Under(Expedition game)
            {
                if(!game || game.InOrbit || game.Local.Offshore) return 0;
                double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
                int world=OceanWorld.World;
                if(!OceanWorld.TryLand(world,east,north,out float height,out var normal) || game.Local.Position.y>height+19) return 0;
                if(GroundMatter.Bedrock(world,east,north,height,normal)>.5f || !OceanWorld.HasAir(world)) return 1; // Regolith is crushed rock.
                return world==3 ? 4 : GroundMatter.Sandy(world,east,north) ? 3 : 2;
            }
        }

        internal struct Wear
        {
            internal float crush,scrape,eaten,soil,burnt;
            internal Color32 dust;
            internal Vector3 way;
        }

        static float Smooth(float a,float b,float x)
        {
            x=Mathf.Clamp01((x-a)/(b-a));
            return x*x*(3-2*x);
        }

        // Flat facets that meet in sharp creases, as thin plate folds.
        static float Wave(float t)
        {
            t-=Mathf.Floor(t);
            return 4*Mathf.Abs(t-.5f)-1;
        }
        internal static float Fold(Vector3 p,float seed) =>
            .42f*Wave(p.z*.83f+p.y*.47f-p.x*.31f+seed)+.34f*Wave(p.y*1.17f-p.z*.72f+p.x*.55f+seed*2.3f)+
            .24f*Wave(p.x*1.31f+p.z*1.24f+p.y*1.05f-seed*1.7f);

        // Skin hangs between the frames and stringers behind it. The spacing is
        // a third of the plate joints that HullSurface.hlsl draws.
        internal static float Frames(float z) => z*.74f+.16f*Mathf.Sin(z*1.13f);
        static float Rib(Vector3 p)
        {
            float f=Frames(p.z)*3;
            float ring=Mathf.Abs(f-Mathf.Round(f))/(2.22f+.54f*Mathf.Cos(p.z*1.13f));
            float s=p.y*1.9f+p.x*.35f;
            float rail=Mathf.Abs(s-Mathf.Round(s))/1.9f;
            return Mathf.Max(1-ring/.085f,.7f*(1-rail/.075f));
        }

        // Metres that a point on the rest skin moves, and how it is marked.
        internal static Vector3 Move(Vector3 p,ReadOnlySpan<HullWound> wounds,HullWalls walls,out Wear wear)
        {
            wear=default;
            Vector3 sum=Vector3.zero,pressed=Vector3.zero,proud=Vector3.zero;
            float room=-1,frame=0,crater=0;
            foreach(var w in wounds)
            {
                if(!w.Near(p)) continue;
                if(room<0)
                {
                    frame=walls.Openings(p);
                    if(frame<=.01f) return Vector3.zero;
                    room=Mathf.Max(.001f,walls.Clearance(p)-.03f);
                }
                if(w.kind==Kind.Blow)
                {
                    w.Press(p,ref pressed,ref wear);
                    if(w.torn) crater=Mathf.Max(crater,w.Crater(p,walls));
                }
                else if(w.kind==Kind.Frame) w.Buckle(p,walls.Axis(p.z),ref sum,ref proud,ref wear);
                else if(w.kind==Kind.Slap) sum+=w.inward*(w.depth*(1-Smooth(.5f,1,(p-w.point).magnitude/w.radius))*(1-Mathf.Max(0,Rib(p))));
                else w.Rot(p,ref sum,ref wear);
            }
            if(room<0) return Vector3.zero;
            sum+=pressed;
            // Folds pile up against the liner but never pass it. The clearance
            // is a distance, so this holds for any direction of travel.
            float edge=Mathf.Clamp01(frame/.12f);
            wear.crush=Mathf.Clamp01(wear.crush)*edge;
            wear.eaten=Mathf.Clamp01(wear.eaten)*edge;
            float length=sum.magnitude,limit=.88f*room;
            if(length>1e-5f) sum*=limit*(float)Math.Tanh(length/limit)/length;
            // Where it went through, the skin is driven right up to the lining.
            if(crater>0)
            {
                var gap=walls.Inside(p+sum)-(p+sum);
                float left=Mathf.Min(crater,gap.magnitude-.03f);
                if(left>0) sum+=gap.normalized*(left*Smooth(0,.12f,frame));
            }
            // What stands proud stands away from the rooms, whichever way they lie.
            var into=walls.Inside(p)-p;
            float toward=Vector3.Dot(proud,into);
            if(toward>0) proud-=into*(toward/into.sqrMagnitude);
            return sum+proud*Smooth(0,.30f,frame);
        }

        // Metres that a blow which went through drives the skin on. All sheets go as far as
        // the one that was hit, so that none of them cuts into the next.
        float Crater(Vector3 p,HullWalls walls)
        {
            // All along the tear, or its ends would hang in the skin that still stands.
            float half=gash.Along.magnitude, run=half>0 ? Vector3.Dot(p-point,gash.Along)/half : 0;
            var foot=point+(half>0 ? gash.Along/half*Mathf.Clamp(run,-half,half) : Vector3.zero);
            float near=1-Smooth(.07f,.34f,(p-foot).magnitude);
            if(near<=0) return 0;
            float limit=.88f*Mathf.Max(.001f,walls.Clearance(point)-.03f);
            float gap=(walls.Inside(point)-point).magnitude-limit*(float)Math.Tanh(depth/limit);
            return near*Mathf.Max(0,.65f*gap-.04f);
        }

        // The sliding cover clears the hull by only 5 mm. Keep the crease
        // inside that gap even after repeated blows, and leave its guides alone.
        internal static Vector3 Door(Vector3 p,ReadOnlySpan<HullWound> blows,out Wear wear)
        {
            wear=default;
            float depth=0;
            foreach(var hit in blows)
            {
                float radius=.12f+.26f*Dent(hit.speed);
                float r=(p-hit.point).magnitude/radius;
                if(r>=1) continue;
                float crush=Dent(hit.speed)*(1-Smooth(.12f,1,r));
                wear.crush=Mathf.Max(wear.crush,crush);
                wear.scrape=Mathf.Max(wear.scrape,crush);
                wear.way=hit.way;
                depth=Mathf.Max(depth,crush*(.003f+.001f*Fold(p,hit.seed)));
            }
            return Vector3.left*depth;
        }

        // The painted sheet of a side door that can tear. Its inner face lies 65 mm behind
        // and stays flat, and HullPuncture tells the two apart half way, so the sheet stops
        // well before that. Rim and window frame hold, or the door would no longer shut.
        // Plates that lie on each other move as one, for the depth asks only where on the door.
        internal static Vector3 Leaf(Vector3 p,ReadOnlySpan<HullWound> blows,out Wear wear)
        {
            const float Most=.036f;
            wear=default;
            float free=Smooth(0,.12f,VanWalls.LeafFree(p)), depth=0;
            foreach(var hit in blows)
            {
                if(hit.pane) continue;
                var flat=p-hit.point;
                flat.x=0;
                if(hit.drag>0) flat-=hit.way*(Vector3.Dot(flat,hit.way)*(1-1/(1+.7f*hit.drag)));
                float force=Dent(hit.speed), r=flat.magnitude/(.17f+.25f*force);
                if(r>=1) continue;
                float ring=Mathf.Clamp01(4.4f*r*(1-r)), fold=Fold(p*2.6f,hit.seed), push=1-Smooth(.12f,1,r);
                // Torn, the metal gave way before it came in far.
                depth=Mathf.Max(depth,Most*(hit.torn ? .4f : 1)*Mathf.Sqrt(force)*Mathf.Clamp01(push+.24f*ring*fold));
                wear.crush=Mathf.Max(wear.crush,force*Mathf.Clamp01(.62f*push+.20f*ring*(1+fold)));
                float scrape=hit.way==Vector3.zero ? 0 : push*Mathf.Clamp01(.15f+hit.drag)*Mathf.Clamp01(hit.speed/9);
                if(scrape>wear.scrape) { wear.scrape=scrape; wear.way=hit.way; }
                float soil=hit.dust.a==0 ? 0 : (1-Smooth(.35f,1,r))*Mathf.Clamp01(hit.speed/16);
                if(soil>wear.soil) { wear.soil=soil; wear.dust=hit.dust; }
                wear.burnt=Mathf.Max(wear.burnt,hit.heat*push);
            }
            wear.crush*=free;
            return Vector3.left*(depth*free);
        }

        void Press(Vector3 p,ref Vector3 sum,ref Wear wear)
        {
            var d=p-point;
            float along=Vector3.Dot(d,inward);
            var flat=d-inward*along;
            if(drag>0) flat-=way*(Vector3.Dot(flat,way)*(1-1/(1+.7f*drag)));
            float r=flat.magnitude/radius, deep=Mathf.Abs(along)/radius;
            if(r>=1 || deep>=1) return;
            float hold=1-Smooth(.45f,1,deep);
            // The ground is a face, not a point. Whatever stands proud of it is
            // driven back to it, so a rounded bow goes flat.
            float push=depth*(1-Smooth(.10f,.88f,r))*hold-Mathf.Max(along,-.3f*radius)*hold;
            push=.5f*(push+Mathf.Sqrt(push*push+.0012f))*hold*(1-Smooth(.86f,1,r));
            float ring=Mathf.Clamp01(4.4f*r*(1-r)), fold=Fold(p,seed);
            float amount=push+Mathf.Min(.17f,.34f*depth)*ring*hold*fold;
            float rib=Mathf.Max(0,Rib(p));
            amount-=Mathf.Min(.45f*amount,(.022f+.075f*wreck)*rib*hold*(1-Smooth(.7f,1,r)));
            // Metal that an earlier blow drove in is no longer in the way. The next
            // one from that side only packs it tighter. Contacts keep their order.
            float grown=amount<=0 ? amount : Mathf.Max(.15f*amount,amount-Mathf.Max(0,Vector3.Dot(sum,inward)));
            sum+=inward*grown+way*(.24f*drag*push*(amount>1e-4f ? grown/amount : 1));

            float crush=Mathf.Clamp01(1.15f*push)+.42f*(Dent(speed)*.4f+wreck)*ring*hold*(.6f+.4f*fold);
            wear.crush=Mathf.Max(wear.crush,crush);
            float patch=Smooth(.01f,.10f,push)*(1-Smooth(.55f,1,r));
            float scrape=patch*Mathf.Clamp01(.15f+drag)*Mathf.Clamp01(speed/9)*(way==Vector3.zero?0:1);
            if(scrape>wear.scrape) { wear.scrape=scrape; wear.way=way; }
            float soil=dust.a==0 ? 0 : (1-Smooth(.35f,1,r))*hold*Mathf.Clamp01(speed/16);
            if(soil>wear.soil) { wear.soil=soil; wear.dust=dust; }
            wear.burnt=Mathf.Max(wear.burnt,heat*hold*(1-Smooth(.45f,1,r)));
        }

        // Metres forward of the crease, which wanders as it goes round.
        float Past(Vector3 p,float turn) => p.z-point.z-.16f*Mathf.Sin(2*turn+seed)-.10f*Wave(turn*.95f+seed);

        // The sheet parts along stretches of the crease.
        internal bool Parted(Vector3 p,HullWalls walls)
        {
            if(kind!=Kind.Frame || mended) return false;
            float dz=Past(p,Mathf.Atan2(p.y-walls.Axis(p.z),p.x));
            return Mathf.Abs(dz+.03f)<.10f*(.35f+Fold(p*1.3f,seed*1.9f));
        }

        // The skin round a broken frame folds like a crushed can. One half of
        // the hull is driven under the other, so a step runs right round it. The
        // upper lap stands proud, where the lining leaves no room behind.
        void Buckle(Vector3 p,float axis,ref Vector3 sum,ref Vector3 proud,ref Wear wear)
        {
            var arm=new Vector2(p.x,p.y-axis);
            float reach=arm.magnitude;
            if(reach<.05f) return;
            arm/=reach;
            float turn=Mathf.Atan2(arm.y,arm.x),dz=Past(p,turn);
            float r=Mathf.Abs(dz)/Belt;
            if(r>=1) return;
            float side=.74f+.26f*Mathf.Clamp01(-(arm.x*inward.x+arm.y*inward.y)*1.2f);
            float fall=(1-r)*(1-r);
            float swell=Mathf.Max(0,1-Mathf.Abs(r-.58f)/.30f);
            float amount=side*(depth*fall-.085f*swell*swell);
            float cross=.12f*(1-r)*side*Wave(dz*.9f+turn*1.05f+seed)*Wave(dz*.9f-turn*1.05f);
            amount+=cross;
            var outward=new Vector3(arm.x,arm.y,0);
            sum-=outward*(dz<0 ? amount : .35f*amount);
            proud+=outward*Mathf.Max(0,-cross);
            if(dz>0) proud+=outward*(side*.42f*Smooth(0,.10f,dz)*(1-r)*(1+.45f*Fold(p*1.7f,seed)));
            wear.crush=Mathf.Max(wear.crush,side*Mathf.Min(1,1.9f*(1-r)));
        }

        void Rot(Vector3 p,ref Vector3 sum,ref Wear wear)
        {
            float r=(p-point).magnitude/radius;
            if(r>=1) return;
            float eaten=(1-Smooth(.25f,1,r))*(1+.35f*Fold(p*1.9f,seed));
            sum+=inward*(depth*(1-Smooth(0,.8f,r))*(1-.7f*Mathf.Max(0,Rib(p))));
            wear.eaten=Mathf.Max(wear.eaten,eaten);
        }
    }
}
