using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Holes that are closed by hand, one at a time. A hole is a few places that
    // each want their share of foam: one for a small puncture, five for a large
    // one or for a gasket that is torn along its length.
    public sealed partial class HullDamage
    {
        internal sealed class Mouth
        {
            internal Opening Hole;
            internal Vector3 Lining, Inner, Into, Along;
            internal float Need, Wide;
            internal Vector3[] Cells;       // Metres from the hole, along its plane
            internal float[] Fill;
            internal bool Told;
            internal bool Front;            // Furniture stands before it, and the air comes round that
            internal WallProbe Probe;
            internal Vector3 Shift;         // The side door has taken it along this far
            // From the middle of the hole to what is still open of it.
            internal Vector3 Leaking
            {
                get
                {
                    var sum=Vector3.zero;
                    float all=0;
                    for(int i=0;i<Cells.Length;i++)
                    {
                        float open=1-Mathf.Clamp01(Fill[i]/Need);
                        sum+=Cells[i]*open;
                        all+=open;
                    }
                    return all>.01f ? sum/all : Vector3.zero;
                }
            }
            internal void Settle()
            {
                if(Probe==null || !Probe.Done) return;
                var height=Probe.Take();
                Probe=null;
                int middle=Hole.Hatch || Hole.Gash.Any ? Cells.Length/2 : 0;
                float rise=height[middle];
                Front=rise>.14f;
                Inner+=Into*rise;
                for(int i=0;i<Cells.Length;i++) Cells[i]+=Into*Mathf.Clamp(height[i]-rise,-.06f,.06f);
            }
            // How much of the way out is blocked, from 0 to 1.
            internal float Choke
            {
                get
                {
                    float sum=0;
                    foreach(float f in Fill) sum+=Mathf.Clamp01(f/Need);
                    return sum/Fill.Length;
                }
            }
            internal bool Full => System.Array.TrueForAll(Fill,f=>f>=Need);
        }
        readonly List<Mouth> mouths=new();

        internal IReadOnlyList<Mouth> Mouths
        {
            get
            {
                for(int i=mouths.Count-1;i>=0;i--)
                {
                    var m=mouths[i];
                    if(openings.Exists(o=>Same(o,m.Hole)))
                    {
                        if(!Moved(m)) { m.Settle(); continue; }
                        m.Probe?.Dispose();
                        mouths[i]=Open(m.Hole);
                        continue;
                    }
                    m.Probe?.Dispose();
                    mouths.RemoveAt(i);
                }
                foreach(var hole in openings) if(!mouths.Exists(m=>Same(m.Hole,hole))) mouths.Add(Open(hole));
                foreach(var m in mouths) m.Shift=Carried(m.Hole);
                return mouths;
            }
        }
        // The lining bends a moment after the blow that made the hole.
        bool Moved(Mouth m) => m.Hole.Pane==Pane.None && System.Array.TrueForAll(m.Fill,f=>f==0) && (Within(m.Hole)-m.Lining).sqrMagnitude>.02f*.02f;
        Vector3 Within(in Opening hole) => PressureVent.Liner(ObservedHull,hole.Point,hole.Hatch,skin.Plating);
        static bool Same(in Opening a,in Opening b) => a.Point==b.Point && a.Pane==b.Pane && a.Hatch==b.Hatch;

        Mouth Open(in Opening hole)
        {
            bool glass=hole.Pane!=Pane.None;
            var inner=glass ? hole.Point : Within(hole);
            var into=glass ? hole.Normal : (inner-hole.Point).normalized;
            if(into.sqrMagnitude<.001f) into=hole.Normal;
            if(glass) into=Slope(hole,into);
            // The tear of a gasket runs the way the frost of the leak is drawn.
            var up=Vector3.ProjectOnPlane(Mathf.Abs(into.y)>.93f?Vector3.forward:Vector3.up,into).normalized;
            var m=new Mouth { Hole=hole, Lining=inner, Inner=inner, Into=into };
            if(hole.Hatch)
            {
                m.Need=.42f;
                m.Wide=.05f;
                m.Along=up*.26f;
                m.Cells=new Vector3[5];
                for(int i=0;i<5;i++) m.Cells[i]=up*(.10f*(i-2));
            }
            else if(hole.Gash.Any)
            {
                // A tear is filled from one end to the other, so a longer one takes longer.
                var along=Vector3.ProjectOnPlane(hole.Gash.Along,into);
                float half=along.magnitude;
                along=half>.001f ? along/half : up;
                m.Need=.9f;
                m.Wide=hole.Gash.Wide+.045f;
                m.Along=along*(half+.045f);
                m.Cells=new Vector3[Mathf.Clamp(Mathf.CeilToInt(2*half/.13f),1,9)];
                for(int i=0;i<m.Cells.Length;i++) m.Cells[i]=along*(half*((2*i+1f)/m.Cells.Length-1));
            }
            else
            {
                m.Need=.9f;
                m.Wide=.075f+.095f*hole.Size;
                m.Along=up*m.Wide;
                m.Cells=new Vector3[1+Mathf.RoundToInt(4*hole.Size)];
                var right=Vector3.Cross(up,into);
                float turn=6.28f*FoamClump.Hash(hole.Point);
                for(int i=1;i<m.Cells.Length;i++)
                {
                    float a=turn+(i-1)*2*Mathf.PI/(m.Cells.Length-1);
                    m.Cells[i]=(right*Mathf.Cos(a)+up*Mathf.Sin(a))*(.055f+.05f*hole.Size);
                }
            }
            m.Fill=new float[m.Cells.Length];
            var model=game && game.Crew?.Visiting==true ? game.Crew.Deck : game ? game.Model : null;
            if(!glass && model) m.Probe=new WallProbe(model,inner,into,m.Cells);
            return m;
        }

        internal Mouth MouthOf(in Opening hole)
        {
            foreach(var m in mouths) if(Same(m.Hole,hole)) return m;
            return null;
        }

        // The way a pane really faces, whatever way the blow came.
        Vector3 Slope(Opening hole,Vector3 inward)
        {
            var x=Vector3.ProjectOnPlane(Mathf.Abs(inward.y)>.9f?Vector3.forward:Vector3.up,inward).normalized;
            var y=Vector3.Cross(inward,x);
            Vector3 At(Vector3 aside) => ProjectPane(hole.Point+.07f*aside-.25f*inward,inward,out var p) ? p : hole.Point+.07f*aside;
            var n=Vector3.Cross(At(x)-At(-x),At(y)-At(-y)).normalized;
            return n==Vector3.zero ? inward : Vector3.Dot(n,inward)<0 ? -n : n;
        }

        // The air that leaves takes the foam along to a place that is still open,
        // around a door post or past what already sits there. Outside it blows
        // against the can, and only what is pressed on stays.
        internal Mouth Draw(Vector3 at,Vector3 way,bool inside,out int cell)
        {
            cell=-1;
            Mouth found=null;
            float nearest=float.PositiveInfinity;
            foreach(var m in Mouths)
            {
                float flow=VentFlow(m.Hole,out float delta), reach=!inside || delta<0 ? .18f : .27f+.13f*Mathf.Clamp01(flow);
                for(int i=0;i<m.Cells.Length;i++)
                {
                    // Foam spreads along a continuous tear once the nearest section fills.
                    if(m.Hole.Hatch && m.Fill[i]>=m.Need) continue;
                    var off=at-m.Shift-(inside?m.Inner:m.Hole.Point)-m.Cells[i];
                    // What stops foam and boots can stand well before what is seen.
                    off+=way*Mathf.Clamp(-Vector3.Dot(off,way),0,.9f);
                    // Frames and posts stand out from the wall that the hole is in.
                    float d=(off-.6f*Vector3.Dot(off,m.Into)*m.Into).magnitude;
                    if(d>reach || d>=nearest) continue;
                    nearest=d;
                    found=m;
                    cell=i;
                }
            }
            if(found!=null && found.Fill[cell]>=found.Need)
            {
                int start=cell;
                cell=-1;
                nearest=float.PositiveInfinity;
                for(int i=0;i<found.Cells.Length;i++)
                {
                    float d=(found.Cells[i]-found.Cells[start]).sqrMagnitude;
                    if(found.Fill[i]>=found.Need || d>=nearest) continue;
                    nearest=d;
                    cell=i;
                }
                if(cell<0) return null;
            }
            return found;
        }

        // Every machine counts the same foam. The owner of the hull decides.
        internal void Fill(Vector3 at,float seconds)
        {
            Mouth hit=null;
            int cell=0;
            float nearest=.13f;
            foreach(var m in Mouths)
                for(int i=0;i<m.Cells.Length;i++)
                {
                    var spot=at-m.Shift-m.Cells[i];
                    float d=Mathf.Min((spot-m.Inner).magnitude,(spot-m.Hole.Point).magnitude)+(m.Fill[i]>=m.Need?.08f:0);
                    if(d>=nearest) continue;
                    nearest=d;
                    hit=m;
                    cell=i;
                }
            Fill(hit,cell,seconds);
        }

        internal void Fill(Mouth hit,int cell,float seconds)
        {
            if(hit==null) return;
            hit.Fill[cell]+=seconds;
            if(guestHull || !hit.Full || hit.Told) return;
            hit.Told=true;
            Close(hit);
        }

        // A long scrape can evict a contact. Only offer a mend we can replay.
        static bool Tore(in StrikeRecord hit,in Opening hole) =>
            hit.Direct && hit.Rends && hit.Point==hole.Source;

        bool CanPlate(Mouth m) => !m.Hole.Hatch && m.Hole.Pane==Pane.None &&
            strikes.Exists(h=>!h.Patched && Tore(h,m.Hole));

        internal Mouth PlateTarget(Ray ray)
        {
            if(guestHull || game.Crew.Visiting || Debris || CanSeal) return null;
            Mouth target=null;
            float nearest=Expedition.HandReach;
            foreach(var m in Mouths)
            {
                var offset=(game.Outside ? m.Hole.Point : m.Inner)+m.Shift-ray.origin;
                float d=Vector3.Dot(offset,ray.direction);
                if(d<=0 || d>nearest || (offset-ray.direction*d).magnitude>m.Wide+.08f) continue;
                // The walking shell can stand well ahead of a crushed plate, as for foam.
                if(!CanPlate(m)) continue;
                if(d>.15f && Physics.Raycast(ray,out var wall,d-.15f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    !(game.Outside && wall.collider.name==WalkHull.Plating && d-wall.distance<=.9f)) continue;
                target=m;
                nearest=d;
            }
            return target;
        }

        internal bool FitPlate(Mouth m)
        {
            if(guestHull || game.Crew.Visiting || Debris || m==null || !mouths.Contains(m) ||
                !openings.Exists(o=>Same(o,m.Hole)) || !CanPlate(m) ||
                !game.Pack.Store.Take(Inventory.Tool.HullPlate)) return false;
            Close(m,true);
            Restitch();
            return true;
        }

        void Close(Mouth m,bool plate=false)
        {
            openings.RemoveAll(o=>Same(o,m.Hole));
            var source=m.Hole.Source;
            // A blow is mended when none of its holes is open any more.
            for(int i=0;i<strikes.Count;i++)
            {
                var hit=strikes[i];
                if(hit.Patched) continue;
                if(plate ? !Tore(hit,m.Hole) : !Caused(hit,m.Hole) || openings.Exists(o=>Caused(hit,o))) continue;
                hit.Patched=true;
                strikes[i]=hit;
            }
            Revision++;
            Recount();
            game.Foam.Set(new FoamSeal { Any=true, Source=source, Hole=m.Hole, Along=m.Along, Wide=m.Wide, Inner=m.Inner, Into=m.Into, Front=m.Front },plate);
            m.Probe?.Dispose();
            mouths.Remove(m);
        }
        static bool Caused(in StrikeRecord hit,in Opening hole) => (hit.Point-hole.Source).sqrMagnitude<.0064f;

        void Recount()
        {
            StrongestLeak=default;
            LeakRate=0;
            foreach(var hole in openings)
            {
                LeakRate=Mathf.Min(55,LeakRate+hole.Rate);
                if(hole.Rate>StrongestLeak.Rate) StrongestLeak=hole;
            }
            UpdateVent();
        }

        // Foam keeps the place of the hole that it closed, the blow keeps its size.
        Opening Again(in Opening hole)
        {
            foreach(var hit in strikes)
                if(!hole.Hatch && hit.Direct && hit.Rends && (hit.Torn || hole.Pane==Pane.None) && Caused(hit,hole))
                    return Hole(hole.Point,hole.Normal,hole.Pane,false,hole.Size,hole.Source,HullGash.Of(hit));
            return hole;
        }

        // Foam holds the air and no blow. What it closed is open again.
        void Loosen(in StrikeRecord hit)
        {
            if(guestHull || !game || game.Foam==null || hit.Speed<5 || hit.Slap) return;
            bool torn=false;
            while(game.Foam.Rip(hit.Point,.45f+1.3f*HullWound.Wreck(hit.Speed),out var seal))
            {
                var hole=Again(seal.Hole);
                torn|=!hole.Hatch && hole.Gash.Any;
                for(int i=0;i<strikes.Count;i++)
                {
                    var old=strikes[i];
                    if(!old.Patched || !Caused(old,seal.Hole)) continue;
                    old.Patched=false;
                    strikes[i]=old;
                }
                Breach(hole);
            }
            // The metal under old foam was whole again. Now the hole shows as well.
            if(torn) Restitch();
        }

        // The foam in the seal of a door is torn when the door opens.
        internal void Reopen(in FoamSeal seal)
        {
            if(guestHull) return;
            for(int i=0;i<strikes.Count;i++)
            {
                var old=strikes[i];
                if(!old.Patched || !Caused(old,seal.Hole)) continue;
                old.Patched=false;
                strikes[i]=old;
            }
            Breach(seal.Hole);
        }

        // The metal under a finished patch is whole again, but for its dents.
        internal void Restitch()
        {
            if(guestHull || Debris) return;
            skin.RestoreHull();
            forward?.Repair();
            observation?.Repair();
            foreach(var hit in strikes) Strike(hit,true);
            foreach(var frame in frames) Show(frame);
        }
    }
}
