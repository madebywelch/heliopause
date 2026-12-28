using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Homes from before the worlds had sizes of their own stand on ground that
    // has another shape now. They move whole, together with the homes beside
    // them, to the nearest ground that carries every deck and is dry in the yard.
    internal sealed class HomeMove
    {
        internal delegate void Carry(int world,ref double east,ref double north);
        // The nearest level clearing, on the next island if need be.
        internal delegate bool Shore(int world,ref double east,ref double north);
        // One street, and how far from a home things still belong to it.
        const double Street=150, Yard=500;

        internal readonly struct Shift
        {
            internal readonly int World;
            internal readonly double East, North, NewEast, NewNorth; // Before and after
            internal Shift(int world,double east,double north,double newEast,double newNorth) =>
                (World,East,North,NewEast,NewNorth)=(world,east,north,newEast,newNorth);
        }

        internal readonly List<Shift> Shifts=new();
        readonly List<HomeSite> standing=new();
        // What must stay clear, and how far a part has to keep from it.
        readonly List<(int world,double east,double north,float room)> taken=new();
        readonly Dictionary<(int,int,int),float> heights=new();

        internal void Keep(int world,double east,double north,float room) => taken.Add((world,east,north,room));

        // The surface of the contact mesh, as OceanWorld.TryLand has it. A search
        // asks for the same corners again and again.
        internal float Ground(int world,double east,double north)
        {
            const int step=OceanWorld.Spacing;
            int i=(int)Math.Floor(east/step), k=(int)Math.Floor(north/step);
            float At(int x,int z)
            {
                if(!heights.TryGetValue((world,x,z),out float y)) heights[(world,x,z)]=y=OceanWorld.IntactHeight(world,x*(double)step,z*(double)step,0);
                return y;
            }
            float u=(float)(east/step-i), v=(float)(north/step-k), right=At(i+1,k), top=At(i,k+1);
            if(u+v<=1) { float origin=At(i,k); return origin+u*(right-origin)+v*(top-origin); }
            float end=At(i+1,k+1);
            return end+(u-1)*(end-top)+(v-1)*(end-right);
        }

        // Within a yard's reach of a home its shift counts, elsewhere nothing here does.
        internal bool Follow(int world,ref double east,ref double north,double former,double nearer)
        {
            double best=Math.Min(Yard,nearer);
            Shift? with=null;
            foreach(var s in Shifts)
            {
                double x=east-s.East, z=Math.IEEERemainder(north-s.North,former), d=Math.Sqrt(x*x+z*z);
                if(s.World!=world || d>=best) continue;
                (best,with)=(d,s);
            }
            if(with is not Shift found) return false;
            (east,north)=(found.NewEast+east-found.East,found.NewNorth+Math.IEEERemainder(north-found.North,former));
            return true;
        }

        internal bool Covered(int world,double east,double north,float margin)
        {
            foreach(var site in standing) if(site.Anchor.World==world && site.Covers(east,north,margin)) return true;
            return false;
        }

        internal void Move(HomeRecord.SiteRecord[] sites,Mooring was,Mooring ship,Carry carry,Shore shore,double former)
        {
            if(sites==null) return;
            bool Placed(in HomeAnchor a) => (uint)a.World<OceanWorld.WorldCount && Math.Abs(a.East)<=former*.25+100 && Math.Abs(a.North)<=former*.5+.01;
            var done=new bool[sites.Length];
            for(int first=0;first<sites.Length;first++)
            {
                if(done[first] || !Placed(sites[first].Anchor)) continue;
                var street=new List<int> { first };
                done[first]=true;
                for(int k=0;k<street.Count;k++)
                    for(int j=0;j<sites.Length;j++)
                    {
                        var (a,b)=(sites[street[k]].Anchor,sites[j].Anchor);
                        if(done[j] || !Placed(b) || a.World!=b.World) continue;
                        double x=b.East-a.East, z=Math.IEEERemainder(b.North-a.North,former);
                        if(x*x+z*z>Street*Street) continue;
                        done[j]=true;
                        street.Add(j);
                    }
                Move(sites,street,was,ship,carry,shore,former);
            }
        }

        void Move(HomeRecord.SiteRecord[] sites,List<int> street,Mooring was,Mooring ship,Carry carry,Shore shore,double former)
        {
            var lead=sites[street[0]].Anchor;
            int world=lead.World;
            double size=OceanWorld.RadiusOf(world), turn=2*Math.PI*size, east=lead.East, north=lead.North;
            carry(world,ref east,ref north);
            var before=new List<HomeAnchor>();
            var homes=new Dictionary<int,HomeSite>();
            // Each floor and each part in the yard. One that stood close to the ship
            // may stand as close again, and no closer.
            var parts=new List<(HomeSite home,Vector3 at,float room)>();
            // A house on a hill does not go down to the beach.
            float dry=3;
            foreach(int i in street)
            {
                ref var saved=ref sites[i];
                var old=saved.Anchor;
                before.Add(old);
                saved.Anchor.East=east+old.East-lead.East;
                saved.Anchor.North=Math.IEEERemainder(north+Math.IEEERemainder(old.North-lead.North,former),turn);
                saved.Radius=size;
                // One that this build cannot read goes along at its old level.
                if(!HomeRecord.Read(saved,0,out var home)) continue;
                home.Survey();
                homes.Add(i,home);
                dry=Mathf.Clamp(old.Level-1,.25f,dry);
                double a=old.Heading*Math.PI/180, c=Math.Cos(a), s=Math.Sin(a);
                void Part(Vector3 p)
                {
                    double x=old.East+p.x*c+p.z*s-was.East, z=Math.IEEERemainder(old.North-p.x*s+p.z*c-was.North,former);
                    parts.Add((home,p,was.World==world?Mathf.Min(45,(float)Math.Sqrt(x*x+z*z)-.5f):0));
                }
                foreach(var p in home.Parts.Values) if(HomeShape.Slot(p.Key)==HomeShape.Floor) Part(HomeShape.Centre(p.Key));
                foreach(var f in home.Fittings.Values) if(f.Mount==HomeMount.Ground) Part(f.Position);
            }
            bool Free(double e,double n,float room)
            {
                bool Near(double x,double z,float reach) => (x-=e)*x+(z=Math.IEEERemainder(z-n,turn))*z<reach*reach;
                if(Ground(world,e,n)<dry || ship.World==world && room>0 && Near(ship.East,ship.North,room)) return false;
                foreach(var t in taken) if(t.world==world && Near(t.east,t.north,t.room)) return false;
                return true;
            }
            void Set(double x,double z)
            {
                foreach(var (i,home) in homes)
                    (home.Anchor.East,home.Anchor.North)=(sites[i].Anchor.East+x,Math.IEEERemainder(sites[i].Anchor.North+z,turn));
            }
            (int misses,double x,double z) best=(int.MaxValue,0,0);
            // On a spiral out to 600 metres. Without a perfect place the best one does.
            void Search(double fromEast,double fromNorth)
            {
                for(int k=0;k<22500 && best.misses>0 && homes.Count>0;k++)
                {
                    double range=4*Math.Sqrt(k), angle=k*2.39996323, x=fromEast+range*Math.Cos(angle), z=fromNorth+range*Math.Sin(angle);
                    Set(x,z);
                    int misses=0;
                    foreach(var (home,at,room) in parts)
                    {
                        home.Plan(at,out double e,out double n);
                        if(!Free(e,n,room)) misses+=100;
                        if(misses>=best.misses) break;
                    }
                    foreach(var home in homes.Values) if(misses<best.misses) misses+=Seat(home,dry,out _);
                    if(misses<best.misses) best=(misses,x,z);
                }
            }
            Search(0,0);
            // What was a shore can be open sea now.
            double dryEast=east, dryNorth=north;
            if(best.misses>0 && shore(world,ref dryEast,ref dryNorth)) Search(dryEast-east,Math.IEEERemainder(dryNorth-north,turn));
            Set(best.x,best.z);
            for(int k=0;k<street.Count;k++)
            {
                ref var saved=ref sites[street[k]];
                saved.Anchor.East+=best.x;
                saved.Anchor.North=Math.IEEERemainder(saved.Anchor.North+best.z,turn);
                Shifts.Add(new Shift(world,before[k].East,before[k].North,saved.Anchor.East,saved.Anchor.North));
                Keep(world,saved.Anchor.East,saved.Anchor.North,60);
                if(!homes.TryGetValue(street[k],out var home)) continue;
                Seat(home,dry,out home.Anchor.Level);
                // The yard goes up and down with its own ground.
                foreach(ushort id in new List<ushort>(home.Fittings.Keys))
                {
                    var f=home.Fittings[id];
                    if(f.Mount!=HomeMount.Ground) continue;
                    home.Plan(f.Position,out double e,out double n);
                    f.Y=(short)Mathf.RoundToInt((Ground(world,e,n)-home.Anchor.Level)/HomeFitting.Step);
                    home.Fittings[id]=f;
                }
                saved.Anchor=home.Anchor;
                saved.Fittings=Convert.ToBase64String(HomeCode.Fittings(home));
                standing.Add(home);
            }
        }

        // The lowest level that carries the most decks, and how many it leaves
        // without ground.
        int Seat(HomeSite home,float dry,out float level)
        {
            spans.Clear();
            int decks=HomeLedger.Spans(home,(int world,double e,double n,out float y) => { y=Ground(world,e,n); return y>=dry; },spans), most=-1;
            level=Ground(home.Anchor.World,home.Anchor.East,home.Anchor.North)+.4f;
            foreach(var s in spans)
            {
                float l=s.low+.01f;
                int held=HomeLedger.Held(spans,l);
                if(held>most || held==most && l<level) (most,level)=(held,l);
            }
            return decks-Math.Max(0,most);
        }
        readonly List<(float low,float high)> spans=new();
    }
}
