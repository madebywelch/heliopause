using UnityEngine;
using static UnityEngine.Mathf;
using Kind=Heliopause.HullFinish.Kind;

namespace Heliopause
{
    // The small satellite: a freight case with a solar leaf on each long side and an aerial of
    // four steel tapes on the right end. Left and right are those of somebody facing its front (-Z).
    // Folded it is a case one can carry and hang by the grip. Opened, both leaves face the front
    // and swivel about the long axis of the case. The rest of the way to the sun the case must turn.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    sealed class SatelliteModel
    {
        const int Back=0,Frame=1,Cell=2,Latch=3,Silver=4,Wire=5,Brass=6,Tape=7;
        // Millimetres. The pin stands far enough out that a folded leaf clears the clasps.
        const float Wide=410,Tall=300,Root=34;
        static readonly Vector3 Pin=new(-246,-20,-143);
        static readonly Vector3 Barrel=new(232,180,0);
        static readonly Quaternion Up=Quaternion.Euler(-90,0,0),Across=Quaternion.Euler(0,90,0);
        static Material[] paints;
        static FreightCase.Stamp fittings=default,carrier=default,cells=default,blade=default;

        static FreightCase.Stamp midCase,midFittings,midCarrier,midCells,midBlade,farCase,farCells;

        internal const float MostTilt=90;
        internal readonly Transform Case;
        readonly Transform leftHinge,rightHinge,leftLeaf,rightLeaf;
        readonly Transform[] blades=new Transform[4];
        float left,right,aerial,tilt;

        // 0 folded, 1 open. Each is moved by its own hand.
        internal float Left { get=>left; set { left=Clamp01(value); Pose(); } }
        internal float Right { get=>right; set { right=Clamp01(value); Pose(); } }
        internal float Aerial { get=>aerial; set { aerial=Clamp01(value); Pose(); } }
        // Degrees, both leaves alike, positive lifts the cells towards the lid.
        internal float Tilt { get=>tilt; set { tilt=Clamp(value,-MostTilt,MostTilt); Pose(); } }

        static Material nitrogen;
        ParticleSystem gas;

        // Opposite corners vent in opposite directions. Mix the two diagonals
        // to turn about either leaf axis without a net push.
        internal void Puff(Vector3 impulse)
        {
            if(!gas)
            {
                if(!nitrogen) nitrogen=new Material(Resources.Load<Shader>("JetDust")) { name="Cold nitrogen" };
                var jets=new GameObject("Case jets");
                jets.transform.SetParent(Case,false);
                gas=jets.AddComponent<ParticleSystem>();
                gas.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=gas.main;
                main.playOnAwake=false;
                main.maxParticles=64;
                var shape=gas.shape;
                shape.enabled=false;
                var emission=gas.emission;
                emission.enabled=false;
                var size=gas.sizeOverLifetime;
                size.enabled=true;
                size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,.15f,1,1));
                var fade=gas.colorOverLifetime;
                fade.enabled=true;
                fade.color=new Gradient { alphaKeys=new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(0,1)} };
                jets.GetComponent<ParticleSystemRenderer>().sharedMaterial=nitrogen;
                gas.Play();
            }
            for(int diagonal=-1;diagonal<=1;diagonal+=2)
            {
                float torque=impulse.y-diagonal*impulse.x*(175f/133);
                if(Abs(torque)<.001f) continue;
                for(int side=-1;side<=1;side+=2)
                {
                    float z=side*Sign(torque);
                    for(int i=0;i<14;i++)
                    {
                        float t=i/13f;
                        gas.Emit(new ParticleSystem.EmitParams {
                            position=new Vector3(.175f*side,.133f*side*diagonal,.15f*z),
                            velocity=new Vector3(.2f*Sin(4*i),.2f*Cos(4*i),z*(.25f+1.7f*t)),
                            startSize=.12f+.14f*t, startLifetime=.24f+.12f*t,
                            startColor=new Color(t,0,1,.3f+.55f*Clamp01(Abs(torque)/3))
                        },1);
                    }
                }
            }
        }

        internal void SetDamage(bool left,bool right)
        {
            leftLeaf.gameObject.SetActive(!left);
            rightLeaf.gameObject.SetActive(!right);
        }

        // Where the cells of open leaves look, in the space the case stands in.
        internal Vector3 Normal => Case.rotation*new Vector3(0,Sin(tilt*Deg2Rad),-Cos(tilt*Deg2Rad));

        // The swivel that catches most of a sun in this direction.
        internal float TiltFor(Vector3 sun)
        {
            var s=Quaternion.Inverse(Case.rotation)*sun;
            return Clamp(Atan2(s.y,-s.z)*Rad2Deg,-MostTilt,MostTilt);
        }

        internal SatelliteModel(Transform parent)
        {
            if(!cells.Mesh) Make();
            Case=FreightCase.Build(parent);
            Case.name="Small satellite";
            fittings.Instance(Case);
            (leftHinge,leftLeaf)=Leaf(Pin);
            (rightHinge,rightLeaf)=Leaf(new(-Pin.x,Pin.y,-Pin.z));
            for(int i=0;i<4;i++)
            {
                blades[i]=blade.Instance(Case);
                blades[i].localPosition=(Barrel+new Vector3(0,0,-27+18*i))*.001f;
            }
            Pose();
            Detail();
        }

        // Only the middle level stays readable for the printer portrait.
        internal static (Mesh,Material[]) Portrait()
        {
            var satellite=new SatelliteModel(null);
            satellite.SetLeaves(1,1,0);
            var root=satellite.Case;
            root.gameObject.SetActive(false);
            var parts=new System.Collections.Generic.List<CombineInstance>();
            var surfaces=new System.Collections.Generic.List<Material>();
            foreach(var renderer in root.GetComponent<LODGroup>().GetLODs()[1].renderers)
            {
                var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                var transform=renderer.transform.localToWorldMatrix;
                for(int i=0;i<mesh.subMeshCount;i++)
                    parts.Add(new CombineInstance { mesh=mesh,subMeshIndex=i,transform=transform });
                surfaces.AddRange(renderer.sharedMaterials);
            }
            var whole=new Mesh { name="Satellite",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32 };
            whole.CombineMeshes(parts.ToArray(),false);
            Object.Destroy(root.gameObject);
            return (whole,surfaces.ToArray());
        }

        void Detail()
        {
            // Share the actual pivots so folding and sun tracking agree at every level.
            var near=Case.GetComponentsInChildren<Renderer>(true);
            Renderer Add(FreightCase.Stamp part,Transform pivot) => part.Instance(pivot).GetComponent<Renderer>();
            var middle=new[]{ Add(midCase,Case),Add(midFittings,Case),
                Add(midCarrier,leftHinge),Add(midCarrier,rightHinge),Add(midCells,leftLeaf),Add(midCells,rightLeaf),
                Add(midBlade,blades[0]),Add(midBlade,blades[1]),Add(midBlade,blades[2]),Add(midBlade,blades[3]) };
            var far=new[]{ Add(farCase,Case),Add(farCells,leftLeaf),Add(farCells,rightLeaf) };
            var group=Case.gameObject.AddComponent<LODGroup>();
            // Fixed open span even when folded. At desktop bias 2 and 1466 lines the
            // shoulders simplify at 176 pixels across. At 37 pixels a cell spans
            // two pixels. Drop the fine metalwork and sample one face per leaf
            // before individual cell edges start flashing.
            group.SetLODs(new[]{new LOD(.24f,near),new LOD(.05f,middle),new LOD(.00036f,far)});
            group.localReferencePoint=Vector3.zero;
            group.size=1.44f;
        }

        (Transform,Transform) Leaf(Vector3 pin)
        {
            var hinge=carrier.Instance(Case);
            hinge.localPosition=pin*.001f;
            return (hinge,cells.Instance(hinge));
        }

        // The right hinge also draws out the aerial on the hand-deployed kit.
        internal void SetLeaves(float a,float b,float angle)
        {
            if(left==a && right==b && tilt==angle && aerial==b) return;
            (left,right,tilt,aerial)=(a,b,angle,b);
            Pose();
        }

        void Pose()
        {
            // Both swing outward past the ends of the case. The left one is the same part upside down.
            var over=Quaternion.Euler(0,0,180);
            leftHinge.localRotation=Quaternion.Euler(0,180*(left-1),0)*over;
            rightHinge.localRotation=Quaternion.Euler(0,180*(right-1),0);
            // A leaf has room to swivel only once it stands clear of the case.
            leftLeaf.localRotation=Quaternion.Euler(-tilt*Clamp01(left*2-1),0,0);
            rightLeaf.localRotation=Quaternion.Euler(tilt*Clamp01(right*2-1),0,0);
            // The tapes hang down the end between the pads and swing out and up into a cross.
            for(int i=0;i<4;i++)
            {
                bool inner=i is 1 or 2;
                float swing=Deg2Rad*aerial*(inner?215:145), splay=Deg2Rad*aerial*(i<2?-30:30);
                var along=new Vector3(Sin(swing)*Cos(splay),-Cos(swing)*Cos(splay),Sin(splay));
                blades[i].localRotation=Quaternion.LookRotation(along,Vector3.Cross(along,Vector3.forward));
            }
        }

        static void Make()
        {
            Material Coat(string label,Kind kind,uint hex,float rough) =>
                HullFinish.Create(label,kind,HullFinish.Place.Case,HullFinish.Rgb(hex),HullFinish.Rgb(hex),0,rough,0);
            // The cells are silicon blue and not quite polished: a near black mirror stays black
            // in full sun unless the glint happens to hit the eye.
            paints=new[]{ Coat("Leaf backing",Kind.Composite,0x34383a,.6f), Coat("Leaf frame",Kind.Metal,0xaab2b4,.34f),
                FreightCase.Lens("Leaf cell",0x23468c,.66f,0), Coat("Leaf latch",Kind.Paint,0xe07230,.4f),
                Coat("Leaf silver",Kind.Metal,0xd8dad6,.3f), Coat("Leaf wire",Kind.Rubber,0x9c2a1c,.6f),
                Coat("Spring brass",Kind.Metal,0xc9a45a,.36f), Coat("Cloth tape",Kind.Cloth,0xc9c2ae,.9f) };
            var c=new FreightCasting();
            (fittings,carrier,cells,blade)=Parts(c);
            c.Coarse=true;
            FreightCase.CastBody(c);
            midCase=new FreightCase.Stamp("Satellite case",c,readable:true);
            (midFittings,midCarrier,midCells,midBlade)=Parts(c);

            // The dark shoes cover the ends of the bright shell. Keep the
            // reflection inside their centres so it stays clear of the leaves.
            c.Body(FreightCase.Shell,new(0,-41,0),380,254,232,32,10);
            c.Body(FreightCase.Alloy,new(0,133,0),154,86,42,14,5);
            for(int s=-1;s<=1;s+=2) c.Body(FreightCase.Alloy,new(188*s,130,0),40,100,222,8,4);
            farCase=new FreightCase.Stamp("Distant satellite",c);
            const float middle=Root+Wide/2;
            c.Body(Back,new(middle,0,1),Wide,Tall,8,5,1);
            // Preserve the exposed area of the array, leaving the lost seams and
            // silver strips as a dark border instead of widening the glint.
            c.Body(Cell,new(middle,0,-4),Cols*(CellWidth-2*Strip),Rows*CellHeight,3,5,.7f);
            farCells=new FreightCase.Stamp("Distant leaf",c,paints);
        }

        static (FreightCase.Stamp,FreightCase.Stamp,FreightCase.Stamp,FreightCase.Stamp) Parts(FreightCasting c)
        {
            Fittings(c);
            var fixedParts=new FreightCase.Stamp("Satellite fittings",c,paints,readable:c.Coarse);

            // Two knuckles and a wound spring on the pin, and the bearing the leaf swivels in.
            for(int s=-1;s<=1;s+=2) c.Body(Frame,new(0,50*s,0),15,15,36,7.5f,1.5f,Up);
            for(int k=-7;k<=7;k++) c.Body(Brass,new(0,k*3.4f,0),15.8f,15.8f,2.4f,7.9f,.8f,Up);
            c.Body(Frame,new(15,0,0),13,140,9,3,1.5f);
            c.Body(Back,new(24,0,0),26,26,8,13,1.5f,Across);
            c.Body(Silver,new(31,0,0),14,14,14,7,1,Across);
            var hinge=new FreightCase.Stamp("Satellite hinge",c,paints,readable:c.Coarse);

            LeafParts(c);
            var panel=new FreightCase.Stamp("Satellite leaf",c,paints,readable:c.Coarse);

            // Cut from a steel rule, with cloth tape round the sharp end.
            c.Body(Brass,new(0,0,151),13,1.2f,294,.6f,.2f);
            c.Body(Tape,new(0,0,298),15,2.4f,16,1.1f,.4f);
            return (fixedParts,hinge,panel,new FreightCase.Stamp("Satellite aerial",c,paints,readable:c.Coarse));
        }

        const int Cols=5,Rows=3;
        const float PitchX=(Wide-22)/Cols,PitchY=(Tall-22)/Rows;
        const float CellWidth=PitchX-4,CellHeight=PitchY-4,Strip=2.2f;

        // One leaf runs from the swivel at zero along +X, cells towards -Z.
        static void LeafParts(FreightCasting c)
        {
            const float middle=Root+Wide/2;
            c.Body(Back,new(middle,0,2),Wide-6,Tall-6,4,5,1);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Frame,new(middle,s*(Tall/2-4),0),9,12,Wide,2.5f,1,Across);
                c.Body(Frame,new(middle+s*(Wide/2-4),0,0),9,12,Tall-10,2.5f,1,Up);
                c.Body(Back,new(middle+s*Wide*.22f,0,7),12,7,Tall-12,2.5f,1,Up);
                for(int k=-1;k<=1;k+=2) c.Body(Silver,new(middle+s*(Wide/2-4),k*(Tall/2-4),-6.5f),6,6,3,3,1);
            }
            // The tab a glove pulls.
            c.Body(Latch,new(Root+Wide+10,0,0),26,58,5,8,2);
            c.Body(Back,new(Root+Wide+12,0,-3),9,34,2,4,.8f);
            for(int i=0;i<Cols;i++) for(int j=0;j<Rows;j++)
            {
                // Laid by hand: none is quite true to the next.
                float lean=.35f*Sin(i*5.1f+j*3.7f);
                var at=new Vector3(Root+11+PitchX*(i+.5f),(j-(Rows-1)*.5f)*PitchY,-2);
                var q=Quaternion.Euler(lean,lean*.8f,lean);
                c.Body(Cell,at,CellWidth,CellHeight,3,5,.7f,q);
                for(int b=-1;b<=1;b+=2) c.Body(Silver,at+new Vector3(b*PitchX*.22f,0,-1.8f),Strip,PitchY-3,.8f,.6f,.2f,q);
            }
        }

        // What stays with the case. The right side is the left one turned half round.
        static void Fittings(FreightCasting c)
        {
            for(int side=0;side<2;side++)
            {
                var turn=Quaternion.Euler(0,180*side,0);
                void Part(int mat,Vector3 at,float w,float h,float l,float r,float bevel,Quaternion q) =>
                    c.Body(mat,turn*at,w,h,l,r,bevel,turn*q);
                Part(Silver,Pin,8,8,212,4,1,Up);
                for(int s=-1;s<=1;s+=2)
                {
                    Part(Silver,new(175,133*s,131),27,27,24,13,2,Quaternion.identity);
                    Part(Wire,new(175,133*s,144),18,18,4,9,1,Quaternion.identity);
                    float y=Pin.y+88*s;
                    Part(Frame,new(Pin.x,Pin.y+106*s,Pin.z),14,14,6,7,1.5f,Up);
                    Part(Frame,new(Pin.x,y,Pin.z),15,15,26,7.5f,1.5f,Up);
                    // A strap carries the pin back to the corner pad, held by two bolts.
                    Part(Frame,new(-235,y,-100),10,26,104,3,1.5f,Quaternion.identity);
                    for(int k=0;k<2;k++) Part(Silver,new(-241,y,-62-30*k),10,10,4,5,1,Across);
                }
                // The block the tab of the folded leaf rests on.
                Part(Frame,new(213,Pin.y,-127),14,44,26,3,1.5f,Quaternion.identity);
                Lead(c,turn,new(Pin.x,84,Pin.z),new(-250,185,-150),new(-165,215,-165),new(-139,92,-62));
                Part(Back,new(-139,94,-62),18,18,12,9,2,Up);
            }
            // The aerial sits on the right rail, out of the way of the glove and the hook.
            c.Body(Back,new(206,184,0),44,10,78,3,1.5f);
            c.Body(Silver,Barrel,12,12,76,6,1);
            for(int k=-1;k<=1;k++) c.Body(Latch,Barrel+new Vector3(0,0,18*k),17,17,4,8.5f,1);
            Lead(c,Quaternion.identity,new(190,187,0),new(150,205,0),new(139,150,0),new(139,92,0));
            c.Body(Back,new(139,94,0),18,18,12,9,2,Up);
        }

        static void Lead(FreightCasting c,Quaternion turn,Vector3 a,Vector3 b,Vector3 d,Vector3 e)
        {
            var last=a;
            for(int i=1;i<=12;i++)
            {
                float t=i/12f,u=1-t;
                var next=u*u*u*a+3*u*u*t*b+3*u*t*t*d+t*t*t*e;
                c.Body(Wire,turn*((last+next)*.5f),5,5,(next-last).magnitude+2,2.5f,.6f,turn*Quaternion.LookRotation(next-last));
                last=next;
            }
        }

        // Goes with the freight case it is built on.
        internal static void Dispose()
        {
            midCase.Dispose();
            midFittings.Dispose();
            midCarrier.Dispose();
            midCells.Dispose();
            midBlade.Dispose();
            farCase.Dispose();
            farCells.Dispose();
            midCase=midFittings=midCarrier=midCells=midBlade=farCase=farCells=default;
            if(nitrogen) Object.Destroy(nitrogen);
            fittings.Dispose();
            carrier.Dispose();
            cells.Dispose();
            blade.Dispose();
            fittings=carrier=cells=blade=default;
            if(paints==null) return;
            foreach(var m in paints) Object.Destroy(m);
            paints=null;
        }
    }
}
