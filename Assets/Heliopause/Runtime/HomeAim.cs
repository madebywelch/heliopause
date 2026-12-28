using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What somebody with a panel in hand means by a look. Plain mathematics over
    // the list of parts, so the checks run it without a scene and a frame that
    // has no collider stops the eye like a finished wall.
    internal static class HomeAim
    {
        internal const float Reach=12, Beam=1.9f, Keep=.15f;

        // One face that could be meant. A lower rank comes first, then the smaller measure.
        internal struct Choice
        {
            internal HomeSite Site;
            internal ushort Face;
            internal int Rank;
            internal float Off;
        }
        internal const int Here=0, Line=1, Through=2, Swap=3, Near=4, Other=5;
        const float Beside=.5f; // Metres from a line on the floor that still mean the line.

        // The first panel on a sight line, in the axes of its home. Steps lie
        // beside their address and are left to their collider, and a door that is ajar is
        // looked through. Whoever draws a room looks through standing steel as well, down to a floor.
        internal static bool Strike(IReadOnlyDictionary<ushort,HomePart> parts,HashSet<ushort> also,HashSet<ushort> ajar,Vector3 from,Vector3 way,ref float reach,out ushort key,bool through=false)
        {
            key=0;
            bool found=false;
            foreach(var p in parts.Values)
                if(p.Kind!=HomeKind.Steps && ajar?.Contains(p.Key)!=true && !(through && p.Framed && HomeShape.Slot(p.Key)!=HomeShape.Floor) && Meets(p.Key,from,way,ref reach)) { key=p.Key; found=true; }
            if(also!=null) foreach(ushort asked in also)
                if(!(through && HomeShape.Slot(asked)!=HomeShape.Floor) && Meets(asked,from,way,ref reach)) { key=asked; found=true; }
            return found;
        }

        static bool Meets(ushort key,Vector3 from,Vector3 way,ref float reach)
        {
            var at=HomeShape.Centre(key);
            int slot=HomeShape.Slot(key);
            bool floor=slot==HomeShape.Floor;
            var half=floor?new Vector3(1.5f,.125f,1.5f):slot==HomeShape.West?new Vector3(.055f,1.375f,1.56f):new Vector3(1.56f,1.375f,.055f);
            at.y+=floor?-.125f:1.375f;
            float near=0, far=reach;
            for(int i=0;i<3;i++)
            {
                float gap=at[i]-from[i];
                if(Abs(way[i])<1e-6f) { if(Abs(gap)>half[i]) return false; continue; }
                float a=(gap-half[i])/way[i], b=(gap+half[i])/way[i];
                near=Max(near,Min(a,b));
                far=Min(far,Max(a,b));
            }
            if(near>far || near<=0 || near>=reach) return false;
            reach=near;
            return true;
        }

        internal static bool Crosses(ushort face,Vector3 from,Vector3 way,float limit,out float along)
        {
            var at=HomeShape.Centre(face);
            int axis=HomeShape.Slot(face)==HomeShape.Floor?1:HomeShape.Slot(face)==HomeShape.West?0:2;
            along=float.PositiveInfinity;
            if(Abs(way[axis])<.001f) return false;
            along=(at[axis]-from[axis])/way[axis];
            var p=from+way*along-at;
            if(along<=0 || along>=limit) return false;
            return axis==1?Abs(p.x)<1.5f && Abs(p.z)<1.5f:Abs(axis==0?p.z:p.x)<1.5f && p.y is >0 and <HomeShape.Clear;
        }

        static bool Floored(IReadOnlyDictionary<ushort,HomePart> parts,HashSet<ushort> also,ushort floor) => parts.ContainsKey(floor) || also?.Contains(floor)==true;

        // An outer wall has a floor on one side of it, and a roof stands over one.
        // Everything else is only meant when nothing better is in sight.
        internal static bool Wanted(IReadOnlyDictionary<ushort,HomePart> parts,HashSet<ushort> also,HomeKind kind,ushort face)
        {
            if(!HomeShape.Level(kind))
                return (HomeShape.Beside(face,0,out var a) && Floored(parts,also,a))!=(HomeShape.Beside(face,1,out var b) && Floored(parts,also,b));
            if(HomeShape.Legged(kind)) return true;
            for(int s=HomeShape.Storey(face)-1;s>=0;s--)
                if(Floored(parts,also,HomeShape.Key(HomeShape.X(face),HomeShape.Z(face),s,HomeShape.Floor))) return true;
            return false;
        }

        // Faces that a part of this kind could take, from what stands there.
        internal static void Open(IReadOnlyDictionary<ushort,HomePart> parts,HomeKind kind,List<ushort> open,HashSet<ushort> listed)
        {
            open.Clear();
            listed.Clear();
            void Offer(ushort face) { if(HomeShape.Legal(face) && !parts.ContainsKey(face) && listed.Add(face)) open.Add(face); }
            bool level=HomeShape.Level(kind);
            foreach(var p in parts.Values)
            {
                int s=HomeShape.Storey(p.Key);
                if(HomeShape.Slot(p.Key)==HomeShape.Floor)
                {
                    // Nobody means a roof when they look past the edge of a ground deck.
                    if(level && !HomeShape.Legged(kind) && HomeShape.Legged(p.Kind) && s<=HomeShape.Ground) continue;
                    for(int side=0;side<4;side++)
                    {
                        if(!level) { Offer(HomeShape.Edge(p.Key,side,s)); continue; }
                        if(!HomeShape.Next(p.Key,side,out var next)) continue;
                        Offer(next);
                        // A deck may step down a slope or up a bank by one storey.
                        if(!HomeShape.Legged(kind)) continue;
                        if(s>0) Offer((ushort)(next-(1<<10)));
                        if(s+1<HomeShape.Storeys) Offer((ushort)(next+(1<<10)));
                    }
                    continue;
                }
                if(s+1>=HomeShape.Storeys || p.Kind==HomeKind.Steps) continue;
                if(!level) { Offer((ushort)(p.Key+(1<<10))); continue; }
                for(int side=0;side<2;side++) if(HomeShape.Beside(p.Key,side,out var floor)) Offer((ushort)(floor+(1<<10)));
            }
        }

        // A panel for another of its shape, or for another colour.
        internal static bool Swaps(in HomePart there,HomeKind kind,int colour) => HomeShape.Fits(kind,there.Key) && there.Kind!=HomeKind.Steps &&
            (there.Kind!=kind || HomeShape.Painted(kind) && there.Colour!=colour) &&
            (HomeShape.Upright(kind)?kind!=HomeKind.Steps:HomeShape.Fabric(there.Kind) || kind==HomeKind.Deck);

        // Already what the hand holds. A click there sets nothing, so a second one
        // on a new window makes no other window in the middle of the room.
        static bool Same(in HomePart there,HomeKind kind,int colour) => HomeShape.Upright(kind) && there.Kind==kind && (!HomeShape.Painted(kind) || there.Colour==colour);

        // The open edge that the look means when it ends on a floor close to one.
        static ushort? Edge(IReadOnlyDictionary<ushort,HomePart> parts,HashSet<ushort> also,ushort floor,Vector3 at,ushort? kept)
        {
            ushort? best=null;
            float near=Beside;
            for(int side=0;side<4;side++)
            {
                ushort edge=HomeShape.Edge(floor,side,HomeShape.Storey(floor));
                if(parts.ContainsKey(edge) || also?.Contains(edge)==true) continue;
                var line=HomeShape.Centre(edge);
                float gap=HomeShape.Slot(edge)==HomeShape.West?Abs(at.x-line.x):Abs(at.z-line.z);
                if(kept==edge) gap-=Keep;
                if(gap>=near) continue;
                near=gap;
                best=edge;
            }
            return best;
        }

        // Adds what this home offers. Stop is the first thing on the sight line, ends
        // says which panel of this home it was, and solid is where nobody sees any further. In a
        // held run nothing is changed that stands and nothing goes inside a room.
        internal static void Rank(HomeSite site,HomeKind kind,int colour,List<ushort> open,HashSet<ushort> also,Vector3 from,Vector3 way,
            float stop,float solid,ushort? ends,bool run,ushort? kept,List<Choice> into)
        {
            float limit=stop<=Reach?stop+.7f:Reach, sight=stop<=Reach?stop+.05f:Reach, depth=HomeShape.Level(kind) && !HomeShape.Legged(kind)?2.4f:1.2f;
            ushort? line=null;
            if(!run && ends is ushort on)
            {
                if(site.Parts.TryGetValue(on,out var had) && Same(had,kind,colour)) into.Add(new Choice { Site=site, Face=on, Rank=Here, Off=stop });
                if(way.y<0 && HomeShape.Slot(on)==HomeShape.Floor && HomeShape.Upright(kind) && kind!=HomeKind.Steps) line=Edge(site.Parts,also,on,from+way*stop,kept);
                if(line is ushort edge) into.Add(new Choice { Site=site, Face=edge, Rank=Line, Off=stop });
            }
            foreach(ushort face in open)
            {
                if(face==line || also?.Contains(face)==true) continue;
                var at=HomeShape.Centre(face);
                if(HomeShape.Slot(face)!=HomeShape.Floor) at.y+=1;
                var to=at-from;
                float along=Vector3.Dot(to,way);
                if(along<.4f || along>Reach) continue;
                bool wanted=Wanted(site.Parts,also,kind,face), through=Crosses(face,from,way,sight,out float plane);
                if(wanted && through) { into.Add(new Choice { Site=site, Face=face, Rank=Through, Off=plane }); continue; }
                // The sight line has to pass near the face, and of two in a row the nearer wins.
                float off=(to-way*along).magnitude+.05f*along;
                if(off>=Beam || along-(wanted?depth:1.2f)>=limit || !wanted && run) continue;
                if(kept==face) off-=Keep;
                into.Add(new Choice { Site=site, Face=face, Rank=wanted?Near:Other, Off=through?off-Beam:off });
            }
            if(!run && ends is ushort end && site.Parts.TryGetValue(end,out var there) && Swaps(there,kind,colour))
                into.Add(new Choice { Site=site, Face=end, Rank=Swap, Off=stop });
            if(run || ends==null) return;
            // Bare steel is seen through. What stands behind it is one step further, as far
            // as the first panel that has its skin.
            float skin=Min(solid+.05f,Reach);
            foreach(var p in site.Parts.Values) if(!p.Framed && p.Kind!=HomeKind.Steps) Meets(p.Key,from,way,ref skin);
            foreach(var p in site.Parts.Values)
            {
                float far=skin+.01f;
                if(p.Key!=ends && Swaps(p,kind,colour) && Meets(p.Key,from,way,ref far)) into.Add(new Choice { Site=site, Face=p.Key, Rank=Swap, Off=far });
            }
        }

        internal static int Compare(Choice a,Choice b) => a.Rank!=b.Rank?a.Rank.CompareTo(b.Rank):a.Off!=b.Off?a.Off.CompareTo(b.Off):a.Face.CompareTo(b.Face);
    }
}
