using System;
using System.Collections.Generic;
using System.IO;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // What has been pressed out of a clump: a box with round edges, in the axes
    // of the clump. A capsule is a box that is nothing but round.
    internal struct FoamDent
    {
        internal Vector3 At, Half;
        internal Quaternion Turn;
        internal float Round;
        internal bool Sole;     // A boot. It leaves its tread

        internal static FoamDent Capsule(Vector3 a,Vector3 b,float r)
        {
            var way=b-a;
            float length=way.magnitude;
            return new() { At=.5f*(a+b), Half=new(r,r+.5f*length,r), Round=r, Turn=length>1e-4f ? Quaternion.FromToRotation(Vector3.up,way) : Quaternion.identity };
        }

        internal readonly float Distance(Vector3 p)
        {
            var q=Quaternion.Inverse(Turn)*(p-At);
            var b=new Vector3(Abs(q.x)-Half.x+Round,Abs(q.y)-Half.y+Round,Abs(q.z)-Half.z+Round);
            return Vector3.Max(b,Vector3.zero).magnitude+Min(Max(b.x,Max(b.y,b.z)),0)-Round;
        }

        internal readonly FoamDent Into(Vector3 at,Quaternion back)
        {
            var d=this;
            d.At=back*(At-at);
            d.Turn=(back*Turn).normalized;
            return d;
        }

        // The same thing a little further on makes the old mark longer.
        internal bool Grow(in FoamDent next)
        {
            if(Sole!=next.Sole || Abs(Round-next.Round)>.002f || Quaternion.Angle(Turn,next.Turn)>2.5f) return false;
            var off=Quaternion.Inverse(Turn)*(next.At-At);
            int axis=-1;
            for(int i=0;i<3;i++)
            {
                if(Abs(off[i])<.003f && Abs(Half[i]-next.Half[i])<.003f) continue;
                if(axis>=0) return false;
                axis=i;
            }
            if(axis<0) return true;
            float low=Min(-Half[axis],off[axis]-next.Half[axis]), high=Max(Half[axis],off[axis]+next.Half[axis]);
            if(high-low>2*(Half[axis]+next.Half[axis])-.01f) return false;
            var shift=Vector3.zero;
            shift[axis]=.5f*(low+high);
            At+=Turn*shift;
            Half[axis]=.5f*(high-low);
            return true;
        }

        internal readonly void Write(BinaryWriter w)
        {
            for(int i=0;i<3;i++) w.Write((short)Clamp(RoundToInt(At[i]*5000),-32000,32000));
            for(int i=0;i<4;i++) w.Write((short)RoundToInt(Turn[i]*32000));
            for(int i=0;i<3;i++) w.Write((ushort)Clamp(RoundToInt(Half[i]*10000),1,65000));
            w.Write((ushort)Clamp(RoundToInt(Round*10000),0,65000));
            w.Write(Sole);
        }
        internal static bool Read(BinaryReader r,out FoamDent d)
        {
            d=new FoamDent { At=new Vector3(r.ReadInt16(),r.ReadInt16(),r.ReadInt16())/5000 };
            d.Turn=new Quaternion(r.ReadInt16()/32000f,r.ReadInt16()/32000f,r.ReadInt16()/32000f,r.ReadInt16()/32000f);
            d.Half=new Vector3(r.ReadUInt16(),r.ReadUInt16(),r.ReadUInt16())/10000;
            d.Round=r.ReadUInt16()/10000f;
            d.Sole=r.ReadBoolean();
            if(!(Quaternion.Dot(d.Turn,d.Turn) is >.9f and <1.1f)) return false;
            d.Turn.Normalize();
            return true;
        }
    }

    internal sealed partial class FoamClump
    {
        internal const int MostDents=56;
        internal readonly List<FoamDent> Dents=new();
        // Boxes and doors round it, and how they stood when it was last looked at.
        internal readonly Dictionary<EntityId,(Vector3 at,Quaternion turn)> Around=new();
        internal bool Scanned;
        // Those that reached into it from the start.
        internal readonly HashSet<EntityId> Kin=new();
        internal readonly HashSet<int> Walls=new();
        internal float Stirred=-9;
        // Out of the surface it sticks to. On a floor boots stand on it when it is hard. On a
        // wall it stops a body and no glance.
        internal Vector3 Up=Vector3.up;
        bool Level => Up.y>.6f;
        // Metres that stay on that surface, whatever goes over it.
        internal const float Film=.012f;
        // How high the middle of each lump sits over it.
        readonly List<float> stands=new();
        internal Vector3 LastAt;
        internal Quaternion LastTurn;

        // Skin over it, dry enough to carry somebody.
        internal bool Firm => Foamy && Age>(Cold?5:60);
        internal bool Solid => shell && shell.enabled;
        MeshCollider shell;
        internal static readonly HashSet<EntityId> Shells=new();
        JobHandle baking;
        bool cooking, uncooked=true, rush;

        // Whole reach of the lumps, in its own axes.
        internal Bounds Reach
        {
            get
            {
                if(reachOf==Blobs.Count) return reach;
                reachOf=Blobs.Count;
                reach=new Bounds();
                for(int i=0;i<Blobs.Count;i++)
                {
                    var b=Blobs[i];
                    var one=new Bounds(new Vector3(b.x,b.y,b.z),Vector3.one*(2.3f*b.w+.02f));
                    if(i==0) reach=one; else reach.Encapsulate(one);
                }
                return reach;
            }
        }
        Bounds reach;
        int reachOf=-1;

        // How deep the thickest lump reaches into a shape. Below zero it is clear.
        internal bool Meets(in FoamDent d)
        {
            foreach(var b in Blobs) if(d.Distance(new Vector3(b.x,b.y,b.z))<1.3f*b.w+.012f) return true;
            return false;
        }

        // Something is where the foam was. False when that is nothing new.
        internal bool Press(FoamDent d,float slack)
        {
            if(Covered(d,slack)) return false;
            stale=rush=uncooked=true;
            for(int i=Dents.Count-1;i>=0 && i>Dents.Count-9;i--)
            {
                var had=Dents[i];
                if(!had.Grow(d)) continue;
                Dents[i]=had;
                return true;
            }
            if(Dents.Count>=MostDents) Settle();
            Dents.Add(d);
            return true;
        }

        bool Covered(in FoamDent d,float slack)
        {
            // Corners, faces and the middle of the new shape, each inside an old one.
            for(int x=-1;x<=1;x++)
            for(int y=-1;y<=1;y++)
            for(int z=-1;z<=1;z++)
            {
                var corner=new Vector3(x,y,z);
                var p=Vector3.Scale(corner,d.Half-Vector3.one*d.Round);
                p=d.At+d.Turn*(p+(corner==Vector3.zero?Vector3.zero:corner.normalized*d.Round));
                bool inside=false;
                for(int i=Dents.Count-1;i>=0 && !inside;i--) inside=Dents[i].Distance(p)<=slack;
                if(!inside) return false;
            }
            return true;
        }

        // Too many marks. Lumps that are gone go for good, and marks without a lump with them.
        void Settle()
        {
            for(int i=Blobs.Count-1;i>=0;i--)
            {
                var b=Blobs[i];
                foreach(var d in Dents)
                    if(d.Distance(new Vector3(b.x,b.y,b.z))<-.5f*b.w) { Take(i); break; }
            }
            reachOf=-1;
            Dents.RemoveAll(d=>!Meets(d));
            if(Dents.Count>=MostDents) Dents.RemoveAt(0);
        }

        [BurstCompile]
        struct Cook : IJob
        {
            internal EntityId mesh;
            public void Execute() => Physics.BakeMesh(mesh,false);
        }

        // A body of its own once it has hardened. Clear says that nobody stands in it.
        internal void Harden(bool clear)
        {
            bool firm=Firm && Age<.72f*Dry;
            if(!firm)
            {
                if(Solid) shell.enabled=false;
                return;
            }
            if(cooking)
            {
                if(!baking.IsCompleted || !clear) return;
                baking.Complete();
                cooking=false;
                if(!shell)
                {
                    var go=new GameObject("Hard foam") { hideFlags=HideFlags.DontSave, layer=Level?0:2 };
                    go.transform.SetParent(body.transform,false);
                    shell=go.AddComponent<MeshCollider>();
                    shell.cookingOptions=MeshColliderCookingOptions.CookForFasterSimulation|MeshColliderCookingOptions.EnableMeshCleaning|
                        MeshColliderCookingOptions.WeldColocatedVertices|MeshColliderCookingOptions.UseFastMidphase;
                    Shells.Add(shell.GetEntityId());
                }
                shell.enabled=true;
                shell.sharedMesh=null;
                shell.sharedMesh=skin;
                return;
            }
            if(!uncooked || busy || stale || Growing || !skin || skin.vertexCount<8) return;
            uncooked=false;
            cooking=true;
            baking=new Cook { mesh=skin.GetEntityId() }.Schedule();
        }

        void Fell()
        {
            if(cooking) { baking.Complete(); cooking=false; }
            if(shell) Shells.Remove(shell.GetEntityId());
        }

        internal Vector3 Middle => body ? body.transform.position : At;
    }

    // Boots, knees, doors and cases that go through foam.
    internal sealed partial class FoamYard
    {
        const float Near=2.2f;
        readonly Collider[] touching=new Collider[32];
        readonly FoamDent[] limbs=new FoamDent[5];
        readonly Matrix4x4[] into=new Matrix4x4[5];
        readonly Vector4[] span=new Vector4[5];
        int limbCount, turnOf;
        AudioSource crunch;
        AudioClip step, crack;
        float quiet;
        static readonly int IntoId=Shader.PropertyToID("_FoamInto"), SpanId=Shader.PropertyToID("_FoamSpan"), CountId=Shader.PropertyToID("_FoamBodies");

        // Metres of foam that stay under a boot at this point, for whoever sets a foot down.
        // Hard foam on a floor is met by rays like the floor itself and is not counted here.
        internal float Depth(Vector3 at)
        {
            foreach(var c in clumps)
            {
                if(!c.Foamy || c.Solid || (c.Middle-at).sqrMagnitude>1 || !World(c,out var place,out var turn)) continue;
                var p=Quaternion.Inverse(turn)*(at-place);
                foreach(var b in c.Blobs) if((new Vector3(b.x,b.y,b.z)-p).sqrMagnitude<1.2f*b.w*b.w) return FoamClump.Film;
            }
            return 0;
        }

        // The shapes of the pilot, where he is drawn.
        void Limbs()
        {
            limbCount=0;
            if(game.Exterior || game.Seat!=Expedition.Station.Walking) return;
            var body=game.transform;
            var up=game.Feet.Stance*Vector3.up;
            var feet=body.position;
            for(int side=0;side<2;side++)
            {
                if(!game.Feet.TryLeg(side==0,out var knee,out var sole)) continue;
                var toe=game.Feet.Toe(side==0);
                var stand=Quaternion.LookRotation(toe,knee-sole);
                const float tall=.075f;
                limbs[limbCount++]=new FoamDent { At=sole+stand*new Vector3(0,tall,.044f), Half=new(.070f,tall,.172f), Round=.022f, Turn=stand, Sole=true };
                limbs[limbCount++]=FoamDent.Capsule(sole+stand*new Vector3(0,.16f,0),knee,.088f);
            }
            float height=player.height;
            const float wide=.27f;
            limbs[limbCount++]=FoamDent.Capsule(feet+up*(.42f+wide),feet+up*Max(.43f+wide,height-.12f),wide);
        }

        void Tread()
        {
            Limbs();
            for(int i=0;i<limbCount;i++)
            {
                var d=limbs[i];
                into[i]=Matrix4x4.TRS(d.At,d.Turn,Vector3.one).inverse;
                span[i]=new Vector4(d.Half.x,d.Half.y,d.Half.z,d.Round);
            }
            bool any=false;
            var here=game.transform.position;
            foreach(var c in clumps)
            {
                if(!c.Foamy) continue;
                if((c.Middle-here).sqrMagnitude>Near*Near || !World(c,out var at,out var turn)) continue;
                any=true;
                if(c.Solid) continue;
                var back=Quaternion.Inverse(turn);
                bool boot=false;
                for(int i=0;i<limbCount;i++)
                {
                    var d=limbs[i].Into(at,back);
                    if(!c.Meets(d)) continue;
                    bool sole=limbs[i].Sole;
                    // Marked a little wider, so that not every breath leaves a new one.
                    d.Half+=Vector3.one*(sole?.004f:.014f);
                    d.Round+=sole?.004f:.014f;
                    if(sole) d.At+=d.Turn*new Vector3(0,.004f,0);
                    if(c.Press(d,sole?.003f:.004f) && sole) boot=true;
                }
                if(boot) Squeeze(at);
            }
            // The skin follows some frames later. Until then the shader keeps the foam off the suit.
            Shader.SetGlobalInteger(CountId,any?limbCount:0);
            if(!any) return;
            Shader.SetGlobalMatrixArray(IntoId,into);
            Shader.SetGlobalVectorArray(SpanId,span);
        }

        void Squeeze(Vector3 at)
        {
            if(Time.time<quiet) return;
            quiet=Time.time+.34f;
            Sound(step,at,.16f,.9f+.3f*(float)random.NextDouble());
        }

        void Sound(AudioClip clip,Vector3 at,float loud,float pitch)
        {
            crunch.transform.position=at;
            crunch.pitch=pitch;
            crunch.PlayOneShot(clip,loud*game.Settings.cues);
        }

        // Doors, cases and wheels. Only what moves counts, the wall it hangs on does not.
        void Meet(FoamClump c,int index,Vector3 at,Quaternion turn)
        {
            if(!c.Foamy || c.Ship!=Deck && c.Ship!=FoamClump.Planet) return;
            bool inside=Inside(c);
            if(Drawn.Moved.Count>0 && (inside || c.Outer && c.Ship==Deck && game.steps && game.steps.OuterLeaf)) Brush(c,at,turn);
            if(c.Age-c.Stirred>1.5f && c.Scanned && (index+turnOf)%6!=0) return;
            var reach=c.Reach;
            int n=Physics.OverlapBoxNonAlloc(at+turn*reach.center,reach.extents,touching,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            var back=Quaternion.Inverse(turn);
            for(int i=0;i<n;i++)
            {
                var what=touching[i];
                var id=what.GetEntityId();
                if(what==player || FoamClump.Shells.Contains(id) || inside && Drawn.Covers(what)) continue;
                // The walls of a home are one mesh. They are known as boxes as well.
                if(c.Riding && what is MeshCollider { convex:false }) { if(c.Stirred==c.Age) Homes(c,what,at,turn); continue; }
                new FoamHold(what.transform,what as BoxCollider).Pose(out var place,out var lies);
                (Vector3 at,Quaternion turn) now=(back*(place-at),back*lies);
                bool known=c.Around.TryGetValue(id,out var was);
                bool moved=known && ((was.at-now.at).sqrMagnitude>9e-6f || Quaternion.Angle(was.turn,now.turn)>.2f);
                if(!known || moved) c.Around[id]=now;
                if(!moved && (known || !c.Scanned || !what.attachedRigidbody)) continue;
                c.Stirred=c.Age;
                if(c.Riding && c.Kin.Contains(id)) continue;
                // It is a frame or two further on before the new skin is there.
                // What rides itself is only cut by what it really meets.
                var lead=moved && !c.Riding && Quaternion.Angle(was.turn,now.turn)<.2f ? 2*(now.at-was.at) : Vector3.zero;
                if(lead.sqrMagnitude>.04f) lead=Vector3.zero;
                // Its box may stand off the middle of its object, and that is in the pose already.
                if(!Shape(what,now.at,now.turn,lead,out var d) || !c.Meets(d)) continue;
                if(c.Solid && (what.attachedRigidbody is { isKinematic:false } || what is CapsuleCollider or CharacterController)) continue;
                Cut(c,d,at,turn);
            }
            if(!c.Scanned && c.Riding) Kindred(c);
            c.Scanned=true;
        }

        void Cut(FoamClump c,in FoamDent d,Vector3 at,Quaternion turn)
        {
            scraped.Clear();
            c.Scrape(d,scraped);
            Spill(c,at,turn);
            if(!c.Press(d,.004f)) return;
            if(!c.Wet) Crunch(c,at);
            else Squeeze(at);
        }

        void Homes(FoamClump c,Collider shell,Vector3 at,Quaternion turn,bool rest=false)
        {
            var back=Quaternion.Inverse(turn);
            foreach(var view in game.Home.Near)
            {
                if(view.Shell!=shell || !view.Root) continue;
                var root=view.Root;
                foreach(var block in view.Blocks)
                {
                    var middle=root.TransformPoint(block.Centre);
                    if((middle-at).sqrMagnitude>9) continue;
                    var d=new FoamDent { At=middle, Half=block.Half, Turn=root.rotation*block.Turn }.Into(at,back);
                    if(!c.Meets(d)) continue;
                    int name=block.Key<<16 | block.Fitting;
                    if(rest) { if(c.Beside(d)) c.Walls.Add(name); }
                    else if(!c.Walls.Contains(name)) Cut(c,d,at,turn);
                }
                return;
            }
        }

        static bool Shape(Collider what,Vector3 at,Quaternion turn,Vector3 lead,out FoamDent d)
        {
            var size=what.transform.lossyScale;
            d=default;
            switch(what)
            {
                case BoxCollider box:
                    d=new FoamDent { At=at, Half=.5f*Vector3.Scale(box.size,size), Turn=turn };
                    break;
                case SphereCollider ball:
                    d=FoamDent.Capsule(at+turn*Vector3.Scale(ball.center,size),at+turn*Vector3.Scale(ball.center,size),ball.radius*Abs(size.x));
                    break;
                case CapsuleCollider rod:
                {
                    var axis=turn*(rod.direction==0?Vector3.right:rod.direction==1?Vector3.up:Vector3.forward);
                    var middle=at+turn*Vector3.Scale(rod.center,size);
                    float half=Max(0,.5f*rod.height*Abs(size.y)-rod.radius*Abs(size.x));
                    d=FoamDent.Capsule(middle-axis*half,middle+axis*half,rod.radius*Abs(size.x));
                    break;
                }
                case CharacterController other:
                {
                    var middle=at+turn*other.center;
                    var axis=turn*Vector3.up*Max(0,.5f*other.height-other.radius);
                    d=FoamDent.Capsule(middle-axis,middle+axis,other.radius);
                    break;
                }
                case MeshCollider mesh when mesh.sharedMesh:
                {
                    // A leaf of a door is nearly a box. Anything else is no case for this.
                    var b=mesh.sharedMesh.bounds;
                    d=new FoamDent { At=at+turn*Vector3.Scale(b.center,size), Half=Vector3.Scale(b.extents,size), Turn=turn };
                    if(Min(d.Half.x,Min(d.Half.y,d.Half.z))>.12f) return false;
                    break;
                }
                default: return false;
            }
            d.Half=new(Abs(d.Half.x)+.004f,Abs(d.Half.y)+.004f,Abs(d.Half.z)+.004f);
            if(Max(d.Half.x,Max(d.Half.y,d.Half.z))>4) return false;
            var way=Quaternion.Inverse(d.Turn)*lead;
            for(int i=0;i<3;i++) d.Half[i]+=.5f*Abs(way[i]);
            d.At+=.5f*lead;
            return true;
        }

        void Crunch(FoamClump c,Vector3 at)
        {
            for(int i=0;i<3;i++) Shed(c,.9f);
            if(Time.time<quiet) return;
            quiet=Time.time+.16f;
            Sound(crack,at,.34f,.85f+.35f*(float)random.NextDouble());
        }

        bool Clear(FoamClump c,Vector3 at,Quaternion turn)
        {
            var back=Quaternion.Inverse(turn);
            var feet=back*(game.transform.position-at);
            var head=back*(game.transform.position+game.transform.up*player.height-at);
            float r=player.radius+.05f;
            var reach=c.Reach;
            for(int i=0;i<=6;i++) if(reach.SqrDistance(Vector3.Lerp(feet,head,i/6f))<r*r) return false;
            return true;
        }

        void Voices(Func<string,float,AudioSource> voice)
        {
            crunch=voice("Foam underfoot",18);
            float low=0;
            step=CrashPlume.Synthesize("Foam underfoot",.32f,(white,t)=>
            {
                low+=.16f*(white-low);
                float f=Clamp01(1-t/.32f);
                return 1.5f*low*f*f*Clamp01(t*60)*(.55f+.45f*Sin(2*PI*(31+40*t)*t));
            });
            float held=0, snap=0;
            crack=CrashPlume.Synthesize("Dry foam breaks",.42f,(white,t)=>
            {
                // Many small fractures, fewer and fewer of them.
                if(Abs(white)>.985f-.10f*Clamp01(1-t/.3f)) snap=white;
                snap*=.90f;
                held+=.42f*(snap-held);
                return .9f*held*Clamp01(1-t/.42f);
            });
        }
    }
}
