using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The ratchet strap over a case that somebody has lashed to the rails in the floor of
    // the Dray. The manifest knows only that it is lashed. Everything else follows from where
    // the cases stand. In ship axes, like everything in ShipCargo.
    //
    // The web is drawn tight over a cut through the cases themselves, so it lies on what is
    // there. It goes across the ship from rail to rail. Over a case that stands on the rail at
    // the wall it goes along her, with both hooks in that rail. A vehicle carries no strap:
    // it goes to another rail, or along the one under the case.
    sealed class CaseLash
    {
        // Tools/Blender/dray/hold.py, hold_deck: the rails, and the pockets between their rungs.
        internal static readonly float[] Rails={ -2.075f,-.36f,.72f,2.075f };
        internal const float Aft=-8.38f, Fore=4.49f;
        const float First=-8.288f, Pitch=.1f;
        const int Pockets=128;
        internal const float Half=.024f, Thick=.0034f;
        // The middle of the highest case that a strap still goes over.
        const float Top=1.6f;
        // Of a hook: half its room along a pocket, from the middle of the slot to the steel it
        // pulls on, the same at a rung, the height of its pin, and from there to the web.
        const float Slide=.025f, Lip=.0095f, Rung=.033f;
        internal const float Pin=.020f, Shank=.046f;
        // What a hook keeps clear of a case, and how far along a rail it may be from it.
        const float Clear=.035f, Far=1.5f;
        // From the pin of its hook to the middle of the ratchet.
        internal const float Ratchet=.150f;

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static Material web;
        internal static Material Web { get { if(!web) Cast(); return web; } }
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static FreightCase.Stamp claw, shank, ratchet;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Dictionary<Mesh,(Vector3[] points,int[] faces)> shapes=new();

        readonly GameObject band;
        readonly Mesh mesh;
        internal sealed class Fittings
        {
            internal readonly Transform[] Claws=new Transform[2], Shanks=new Transform[2];
            internal readonly Transform Lever;

            internal Fittings(Transform parent)
            {
                if(!web) Cast();
                for(int i=0;i<2;i++) (Claws[i],Shanks[i])=(claw.Instance(parent),shank.Instance(parent));
                Lever=ratchet.Instance(parent);
            }
        }

        readonly Fittings fittings;
        readonly List<Transform> near=new();
        readonly List<(Pose at,Vector2 half)> wheels=new();
        readonly List<Vector2> cut=new(), path=new();
        int laid;

        internal static bool Reaches(ShipType ship,in Pose at) => ship==ShipType.Dray &&
            at.position.z-Half>Aft && at.position.z+Half<Fore && Abs(at.position.x)<2.4f && at.position.y>0 && at.position.y<Top;

        internal CaseLash(Transform frame)
        {
            mesh=new Mesh { name="Case lashing" };
            band=new GameObject(mesh.name);
            band.transform.SetParent(frame,false);
            band.AddComponent<MeshFilter>().sharedMesh=mesh;
            band.AddComponent<MeshRenderer>().sharedMaterial=Web;
            fittings=new Fittings(band.transform);
        }

        // Millimetres. X is the breadth of the web, Y away from the case.
        static void Cast()
        {
            Material Paint(string name,HullFinish.Kind kind,uint hex,float rough) =>
                HullFinish.Create(name,kind,HullFinish.Place.Case,HullFinish.Rgb(hex),HullFinish.Rgb(hex),0,rough,0);
            web=Paint("Lashing webbing",HullFinish.Kind.Cloth,0xd8661f,.85f);
            const int Steel=0, Grip=1, Web=2;
            var paints=new[]{ Paint("Lashing steel",HullFinish.Kind.Metal,0xbac3c5,.34f),Paint("Lashing grip",HullFinish.Kind.Rubber,0x23282b,.6f),web };
            var across=Quaternion.Euler(0,90,0);
            var c=new FreightCasting();
            // Down into the slot, with its toe towards the case, and up to the pin.
            c.Body(Steel,new(0,3,0),22,30,9,3,1.5f);
            c.Body(Steel,new(0,-7.5f,8),22,7,12,2.5f,1);
            c.Body(Steel,new(0,Pin*1000,0),15,15,30,7.5f,1.5f,across);
            claw=new FreightCase.Stamp("Lashing hook",c,paints);
            // From the pin a neck, then a bow as broad as the web, which is sewn round its bar.
            c.Body(Steel,new(0,0,13),26,6,20,2.5f,1.2f);
            c.Body(Steel,new(0,0,25),62,6,9,2.5f,1.2f);
            for(int s=-1;s<=1;s+=2) c.Body(Steel,new(28.5f*s,0,37),5,6,26,2.2f,1);
            c.Body(Steel,new(0,0,Shank*1000),7,7,62,3.5f,1,across);
            c.Body(Web,new(0,0,Shank*1000),13,13,48,6.5f,.8f,across);
            c.Body(Web,new(0,3.6f,65),48,3.4f,36,1.6f,.8f);
            shank=new FreightCase.Stamp("Lashing bow",c,paints);
            // Two cheeks with a bolt for the short end and a spindle that winds up the long one.
            // Z towards the hook. The handle lies shut over it.
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Steel,new(29*s,12,4),3,26,124,1.4f,.8f);
                for(int k=0;k<4;k++) c.Body(Steel,new(33*s,17,-26),30,30,3,1.5f,.8f,across*Quaternion.Euler(0,0,k*22.5f));
                c.Body(Steel,new(37*s,22,20),3,18,116,1.4f,.8f);
            }
            c.Body(Steel,new(0,9,50),9,9,66,4.5f,1,across);
            c.Body(Web,new(0,9,50),16,16,48,8,.8f,across);
            c.Body(Web,new(0,17,-26),29,29,48,14.5f,.8f,across);
            c.Body(Steel,new(0,17,-26),13,13,84,6.5f,1.5f,across);
            c.Body(Steel,new(0,27,4),54,4,16,1.6f,1);
            c.Body(Steel,new(0,30,38),72,3,34,1.4f,.8f);
            c.Body(Grip,new(0,27,74),19,19,80,9.5f,3,across);
            ratchet=new FreightCase.Stamp("Lashing ratchet",c,paints);
        }

        // Over this case, among all that stand in the hold. Nothing hides it.
        internal void Show(Transform at,List<Transform> standing,List<(VehicleSpec spec,Pose at)> parked)
        {
            if(band.activeSelf!=(bool)at) band.SetActive(at);
            if(!at) return;
            near.Clear();
            int key=Mark(at);
            foreach(var other in standing)
            {
                if(other==at) continue;
                var off=other.localPosition-at.localPosition;
                if(Min(Abs(off.x),Abs(off.z))>.4f || Max(Abs(off.x),Abs(off.z))>3) continue;
                // What stands on top of it presses on the strap and does not carry it.
                if(off.y>.2f && new Vector2(off.x,off.z).sqrMagnitude<.09f) continue;
                near.Add(other);
                key=key*31+Mark(other);
            }
            wheels.Clear();
            foreach(var (spec,place) in parked)
            {
                if(Abs(place.position.z-at.localPosition.z)>Far+spec.Shape.BayEnd+.1f) continue;
                wheels.Add((place,new Vector2(spec.Shape.Bay,spec.Shape.BayEnd)));
                key=(key*31+place.position.GetHashCode())*31+place.rotation.GetHashCode();
            }
            if(key==laid) return;
            laid=key;
            Lay(at);
        }

        static int Mark(Transform at)
        {
            int mark=at.localPosition.GetHashCode()*31+at.localRotation.GetHashCode();
            foreach(var (shape,place) in Shapes(at)) mark=(mark*31+shape.GetHashCode())*31+place.GetHashCode();
            return mark;
        }

        // The case or the box, and the ore in it. Lamps and scratches are not readable.
        static List<(Mesh shape,Vector3 place)> Shapes(Transform at)
        {
            parts.Clear();
            if(at.TryGetComponent<MeshFilter>(out var own)) parts.Add((own.sharedMesh,Vector3.zero));
            for(int i=0;i<at.childCount;i++)
            {
                var child=at.GetChild(i);
                if(child.gameObject.activeSelf && child.TryGetComponent<MeshFilter>(out var part) && part.sharedMesh.isReadable) parts.Add((part.sharedMesh,child.localPosition));
            }
            return parts;
        }
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly List<(Mesh shape,Vector3 place)> parts=new();

        internal void Dispose()
        {
            if(band) { band.SetActive(false); Object.Destroy(band); }
            Object.Destroy(mesh);
        }

        // Where a strap runs: along which axis, its two pins on that axis, and how far to
        // the side of it the hooks and the web on the case are.
        struct Line
        {
            internal Vector3 Along;
            internal float From, To, Hooks, Web;
            internal readonly Vector3 Side => Vector3.Cross(Along,Vector3.up);
            internal readonly Vector3 At(float u,float y,float w) => Along*u+Vector3.up*y+Side*w;
        }

        void Lay(Transform at)
        {
            if(!Across(at,out var line) && !Lengthwise(at,out line)) line=Short(at);
            bool under=Threads(at,line);
            Draw(at,line,under);
            // A higher neighbour lifts the web, and then it goes over the grip as well.
            if(under && Height(Vector3.Dot(at.localPosition,line.Along))>at.localPosition.y+.14f) Draw(at,line,false);
            Weave(line);
        }

        static float Pocket(int i) => First+Pitch*Clamp(i,0,Pockets-1);

        internal static float AtRung(float z,float pull) => Pocket(RoundToInt((z-First)/Pitch))+pull*Rung;

        // From the next free rail on one side to the next on the other. Where the web can also
        // go under the grip a little to the side, it does.
        bool Across(Transform at,out Line best)
        {
            best=default;
            var p=at.localPosition;
            int middle=RoundToInt((p.z-First)/Pitch);
            float least=float.PositiveInfinity;
            for(int i=middle-1;i<=middle+1;i++)
            {
                float z=Clamp(p.z,Pocket(i)-Slide,Pocket(i)+Slide), off=Abs(z-p.z);
                if(off>.08f) continue;
                int port=-1, starboard=-1;
                for(int r=0;r<Rails.Length;r++)
                {
                    if(!Free(at,new Vector2(Rails[r],z),Vector2.up)) continue;
                    if(Rails[r]<p.x) port=r;
                    else if(starboard<0) starboard=r;
                }
                if(port<0 || starboard<0) continue;
                var line=new Line { Along=Vector3.right, From=Rails[port]+Lip, To=Rails[starboard]-Lip, Hooks=z, Web=z };
                float cost=off+(Threads(at,line) ? 0 : .06f);
                if(cost<least) (least,best)=(cost,line);
            }
            return least<float.PositiveInfinity;
        }

        // Fore and aft over a case that stands on a rail, or against the one at the wall.
        bool Lengthwise(Transform at,out Line line)
        {
            line=default;
            var p=at.localPosition;
            float rail=Rails[0];
            foreach(float x in Rails) if(Abs(x-p.x)<Abs(rail-p.x)) rail=x;
            var (low,high)=Extent(at,Vector3.right);
            if(rail<low-.05f || rail>high+.05f) return false;
            float web=Clamp(rail,low+.03f,high-.03f);
            float aft=float.NaN, fore=float.NaN;
            int middle=RoundToInt((p.z-First)/Pitch);
            for(int k=0;k<=Far/Pitch;k++)
            {
                if(float.IsNaN(aft) && middle-k>=0 && Pocket(middle-k)+Rung<p.z && Free(at,new Vector2(rail,Pocket(middle-k)+Rung),Vector2.right)) aft=Pocket(middle-k)+Rung;
                if(float.IsNaN(fore) && middle+k<Pockets && Pocket(middle+k)-Rung>p.z && Free(at,new Vector2(rail,Pocket(middle+k)-Rung),Vector2.right)) fore=Pocket(middle+k)-Rung;
            }
            if(float.IsNaN(aft) || float.IsNaN(fore)) return false;
            line=new Line { Along=Vector3.forward, From=aft, To=fore, Hooks=-rail, Web=-web };
            return true;
        }

        // In a corner no rail is free on one side. There it goes straight down beside the case.
        Line Short(Transform at)
        {
            float x=at.localPosition.x, z=at.localPosition.z;
            var (low,high)=Extent(at,Vector3.right);
            var (port,starboard)=(low-.03f,high+.03f);
            float pocket=Pocket(RoundToInt((z-First)/Pitch));
            z=Clamp(z,pocket-Slide,pocket+Slide);
            for(int i=0;i<Rails.Length;i++) if(Rails[i]<low-Clear && !Parked(at,new Vector2(Rails[i],z))) port=Rails[i]+Lip;
            for(int i=Rails.Length-1;i>=0;i--) if(Rails[i]>high+Clear && !Parked(at,new Vector2(Rails[i],z))) starboard=Rails[i]-Lip;
            return new Line { Along=Vector3.right, From=port, To=starboard, Hooks=z, Web=z };
        }

        static (float low,float high) Extent(Transform at,Vector3 along)
        {
            var half=FreightCase.Size*.5f;
            var q=at.localRotation;
            float reach=Abs(Vector3.Dot(q*Vector3.right,along))*half.x+Abs(Vector3.Dot(q*Vector3.up,along))*half.y+Abs(Vector3.Dot(q*Vector3.forward,along))*half.z;
            float middle=Vector3.Dot(at.localPosition,along);
            return (middle-reach,middle+reach);
        }

        // Whether nothing stands where the hook goes in, over the breadth of the web, and no
        // vehicle on the way there.
        bool Free(Transform at,Vector2 spot,Vector2 broad)
        {
            if(Parked(at,spot)) return false;
            for(int k=-1;k<=1;k++)
            {
                var p=spot+broad*(k*.03f);
                if(Covers(at,p)) return false;
                foreach(var other in near) if(Covers(other,p)) return false;
            }
            return true;
        }

        // Whether a vehicle stands on the hook or anywhere between it and the case.
        bool Parked(Transform at,Vector2 spot)
        {
            foreach(var (place,half) in wheels)
            {
                Vector2 Beside(float x,float z)
                {
                    var off=Quaternion.Inverse(place.rotation)*new Vector3(x-place.position.x,0,z-place.position.z);
                    return new Vector2(off.x,off.z);
                }
                var from=Beside(at.localPosition.x,at.localPosition.z);
                var way=Beside(spot.x,spot.y)-from;
                float enter=0, leave=1;
                for(int k=0;k<2 && enter<=leave;k++)
                {
                    float room=half[k]+Clear;
                    if(Abs(way[k])<1e-5f) { if(Abs(from[k])>=room) leave=-1; continue; }
                    float a=(-room-from[k])/way[k], b=(room-from[k])/way[k];
                    (enter,leave)=(Max(enter,Min(a,b)),Min(leave,Max(a,b)));
                }
                if(enter<=leave) return true;
            }
            return false;
        }

        static bool Covers(Transform at,Vector2 spot)
        {
            var off=Quaternion.Inverse(at.localRotation)*(new Vector3(spot.x,at.localPosition.y,spot.y)-at.localPosition);
            var half=FreightCase.Size*.5f;
            return Abs(off.x)<half.x+Clear && Abs(off.y)<half.y+Clear && Abs(off.z)<half.z+Clear;
        }

        // Whether the web fits on the lid between the uprights of the grip and past the rails at the ends.
        static bool Threads(Transform at,Line line)
        {
            if((at.localRotation*Vector3.up).y<.97f) return false;
            float Off(float x,float z) => Vector3.Dot(at.localPosition+at.localRotation*new Vector3(x,0,z),line.Side)-line.Web;
            float turn=Off(1,0)>Off(-1,0) ? 1 : -1;
            for(int s=-1;s<=1;s+=2)
                for(int k=-1;k<=1;k+=2)
                    if(turn*s*Off(.0625f*s,.0235f*k)<Half || turn*s*Off(.168f*s,.111f*k)<Half) return false;
            return true;
        }

        // --- The cut ---

        // The upper side of everything between the two pins, from one to the other.
        void Draw(Transform at,in Line line,bool under)
        {
            cut.Clear();
            Slice(at,line,under);
            foreach(var other in near) Slice(other,line,false);
            var (from,to)=(new Vector2(line.From,Pin),new Vector2(line.To,Pin));
            cut.RemoveAll(p=>p.x<=from.x || p.x>=to.x || p.y<Pin);
            cut.Sort((a,b)=>a.x!=b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            cut.Add(to);
            path.Clear();
            path.Add(from);
            foreach(var p in cut)
            {
                while(path.Count>1 && Cross(path[^1]-path[^2],p-path[^1])>=0) path.RemoveAt(path.Count-1);
                path.Add(p);
            }
            for(int i=path.Count-2;i>0;i--) if((path[i]-path[i+1]).sqrMagnitude<2.25e-6f) path.RemoveAt(i);
        }

        static float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;

        float Height(float u)
        {
            for(int i=1;i<path.Count;i++) if(path[i].x>=u) return Lerp(path[i-1].y,path[i].y,InverseLerp(path[i-1].x,path[i].x,u));
            return 0;
        }

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static Vector3[] placed=new Vector3[0];

        // Every edge of a case that lies under the web or crosses one of its borders.
        void Slice(Transform at,in Line line,bool under)
        {
            // The grip begins above this, and a full box ends below it.
            const float Hand=.140f;
            foreach(var (shape,place) in Shapes(at))
            {
                if(!shapes.TryGetValue(shape,out var body)) shapes[shape]=body=(shape.vertices,shape.triangles);
                var (points,faces)=body;
                if(placed.Length<points.Length) placed=new Vector3[points.Length];
                for(int i=0;i<points.Length;i++)
                {
                    var p=at.localPosition+at.localRotation*(place+points[i]);
                    placed[i]=new Vector3(Vector3.Dot(p,line.Along),p.y,Vector3.Dot(p,line.Side)-line.Web);
                }
                for(int i=0;i<faces.Length;i+=3)
                {
                    int ia=faces[i], ib=faces[i+1], ic=faces[i+2];
                    Vector3 a=placed[ia], b=placed[ib], c=placed[ic];
                    if(a.z>Half && b.z>Half && c.z>Half || a.z<-Half && b.z<-Half && c.z<-Half) continue;
                    if(under && place.y+Min(points[ia].y,Min(points[ib].y,points[ic].y))>Hand) continue;
                    Edge(a,b);
                    Edge(b,c);
                    Edge(c,a);
                }
            }
        }

        void Edge(Vector3 a,Vector3 b)
        {
            if(Abs(a.z)<=Half) cut.Add(a);
            for(int s=-1;s<=1;s+=2)
                if((a.z-s*Half)*(b.z-s*Half)<0) cut.Add(Vector3.Lerp(a,b,(s*Half-a.z)/(b.z-a.z)));
        }

        // --- What is drawn ---

        static Vector2 Out(Vector2 a,Vector2 b) => new Vector2(a.y-b.y,b.x-a.x).normalized;

        void Weave(Line line)
        {
            Fit(0,line,path[0],path[1]);
            Fit(1,line,path[^1],path[^2]);
            // On the longer of the two ends, where a hand gets at it.
            bool first=(path[1]-path[0]).sqrMagnitude>(path[^2]-path[^1]).sqrMagnitude;
            var (pin,up)=first ? (path[0],path[1]) : (path[^1],path[^2]);
            float run=(up-pin).magnitude, share=Min(Ratchet/run,.6f);
            Set(fittings.Lever,line,pin,up,Vector2.Lerp(pin,up,share),share,true);
            // The web itself ends at the bars of the two bows.
            (path[0],path[^1])=(Vector2.MoveTowards(path[0],path[1],Shank),Vector2.MoveTowards(path[^1],path[^2],Shank));

            int n=path.Count;
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new List<int>();
            const float Edge=.001f;
            // Round its section, with the long edges broken.
            var section=new Vector2[]{ new(-Half+Edge,0),new(-Half,Edge),new(-Half,Thick-Edge),new(-Half+Edge,Thick),new(Half-Edge,Thick),new(Half,Thick-Edge),new(Half,Edge),new(Half-Edge,0) };
            var sides=new Vector2[n];
            for(int i=1;i<n;i++) sides[i]=Out(path[i-1],path[i]);
            float Run(int i) => i>0 && i<n ? (path[i]-path[i-1]).magnitude : 0;
            // The long flat runs stay flat, only the short pieces round an edge are shaded as a bend.
            Vector2 Shade(int i,int run)
            {
                if(i==0 || i==n-1) return sides[run];
                const float Flat=.015f;
                float a=Run(i), b=Run(i+1);
                if(a>Flat && b>Flat) return sides[run];
                return a>Flat ? sides[i] : b>Flat ? sides[i+1] : (sides[i]+sides[i+1]).normalized;
            }
            Vector3 Corner(int i,Vector2 s)
            {
                var before=sides[Max(i,1)];
                var middle=(before+sides[Min(i+1,n-1)]).normalized;
                // A hair above what it lies on.
                var p=path[i]+middle*((s.y+.0005f)/Max(.5f,Vector2.Dot(middle,before)));
                // Between a bow and the case it may run a little aslant.
                return line.At(p.x,p.y,(i==0 || i==n-1 ? line.Hooks : line.Web)+s.x);
            }
            for(int i=1;i<n;i++)
                for(int k=0;k<section.Length;k++)
                {
                    Vector2 s=section[k], t=section[(k+1)%section.Length], way=(t-s).normalized;
                    int at=points.Count;
                    for(int e=0;e<2;e++)
                    {
                        var shade=Shade(i-1+e,i);
                        var normal=line.Side*-way.y+line.At(shade.x,shade.y,0)*way.x;
                        points.Add(Corner(i-1+e,s)); points.Add(Corner(i-1+e,t));
                        normals.Add(normal); normals.Add(normal);
                    }
                    bool front=Vector3.Dot(Vector3.Cross(points[at+1]-points[at],points[at+2]-points[at]),normals[at])>0;
                    foreach(int f in front ? new[]{ 0,1,2,2,1,3 } : new[]{ 0,2,1,2,3,1 }) faces.Add(at+f);
                }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,new Vector2[points.Count]);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();
        }

        // The hook stands in the slot, the bow on its pin follows the web.
        void Fit(int end,in Line line,Vector2 pin,Vector2 up)
        {
            fittings.Claws[end].SetLocalPositionAndRotation(line.At(pin.x,0,line.Hooks),Quaternion.LookRotation(line.Along*(end==0 ? 1 : -1),Vector3.up));
            Set(fittings.Shanks[end],line,pin,up,pin,0,false);
        }

        // On the web between a pin and the case, with Z up the web or down to the pin.
        static void Set(Transform part,in Line line,Vector2 pin,Vector2 up,Vector2 at,float share,bool down)
        {
            var away=Out(pin,up);
            if(away.y<0) away=-away;
            at+=away*(Thick*.5f);
            var way=line.At(up.x,up.y,line.Web)-line.At(pin.x,pin.y,line.Hooks);
            part.SetLocalPositionAndRotation(line.At(at.x,at.y,Lerp(line.Hooks,line.Web,share)),Quaternion.LookRotation(down ? -way : way,line.At(away.x,away.y,0)));
        }
    }
}
