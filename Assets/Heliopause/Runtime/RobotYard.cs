using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;
using Part=Heliopause.HomeParts.Part;

namespace Heliopause
{
    // What is seen and what is solid of the robots and pads of one home.
    internal sealed class RobotYard : IDisposable
    {
        internal sealed class Pad
        {
            internal MeshCollider Floor;
            internal readonly Mesh Surface=new() { name=PlateName };
            internal (int mask,Vector3 at,byte yaw,byte side,short lift,short leanX,short leanZ) FloorState;
            internal readonly BoxCollider[] Stacks=new BoxCollider[2];
            internal readonly float[] Lying=new float[2]; // Plates on each stack as they are seen.
            internal readonly float[] Base=new float[2];
            internal readonly SnowLoad[] Snow=new SnowLoad[PadWork.Plates+2]; // Since each plate lies there, the two stacks last.
            internal bool Met;
            internal Vector3 Centre;
            ushort paved;
            internal ushort Paved
            {
                get => paved;
                set { if(paved!=value) { paved=value; PavingRevision++; } }
            }
            internal Light Lines;
            internal int Drawn=-1;
            internal float Checked=-9, Level;
        }

        // Thin lines of light that follow the ground.
        internal sealed class Light : IDisposable
        {
            static Material glow;
            readonly GameObject body;
            readonly Mesh mesh;
            readonly List<Vector3> points=new();
            readonly List<Vector2> across=new();
            readonly List<Color> tints=new();
            readonly List<int> faces=new();
            const float Curtain=.42f;
            internal Transform At => body.transform;

            internal Light(string name,Transform parent)
            {
                body=new GameObject(name);
                body.transform.SetParent(parent,false);
                mesh=new Mesh { name=name };
                mesh.MarkDynamic();
                body.AddComponent<MeshFilter>().sharedMesh=mesh;
                var skin=body.AddComponent<MeshRenderer>();
                if(!glow) glow=new Material(Resources.Load<Shader>("Spark")) { name="Pad of light" };
                skin.sharedMaterial=glow;
                skin.shadowCastingMode=ShadowCastingMode.Off;
                skin.receiveShadows=false;
            }

            internal bool Lost => !body;
            internal bool Visible { set { if(body && body.activeSelf!=value) body.SetActive(value); } }
            internal void Clear() { points.Clear(); across.Clear(); tints.Clear(); faces.Clear(); }

            // Flat on the ground, and a low edge that stands up, so that it is seen from the side too.
            // Round the outside a faint curtain stands on it, as high as the grass that would hide it.
            internal void Line(Vector2 a,Vector2 b,float wide,float tall,Color tint,Func<Vector2,float> ground)
            {
                float length=(b-a).magnitude;
                if(length<.02f) return;
                int n=Max(1,CeilToInt(length/.25f));
                var side=new Vector2(b.y-a.y,a.x-b.x)/length*(wide/2);
                for(int fin=0;fin<(tall>0?3:1);fin++)
                {
                    int first=points.Count;
                    for(int i=0;i<=n;i++)
                    {
                        var p=Vector2.Lerp(a,b,i/(float)n);
                        float y=ground(p)+.03f;
                        if(fin==0) { points.Add(new(p.x-side.x,y,p.y-side.y)); points.Add(new(p.x+side.x,y,p.y+side.y)); }
                        else if(fin==1) { points.Add(new(p.x,y-tall*.4f,p.y)); points.Add(new(p.x,y+tall*.6f,p.y)); }
                        else { points.Add(new(p.x,y,p.y)); points.Add(new(p.x,y+Curtain,p.y)); }
                        across.Add(fin==2?new(.16f,.5f):new(.86f,0)); across.Add(new(fin==2?.16f:.86f,1));
                        tints.Add(tint); tints.Add(tint);
                        if(i==0) continue;
                        int k=first+2*i;
                        faces.AddRange(new[]{k-2,k-1,k,k,k-1,k+1});
                    }
                }
            }

            internal void Present()
            {
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetUVs(0,across);
                mesh.SetColors(tints);
                mesh.SetTriangles(faces,0);
            }

            public void Dispose()
            {
                if(body) Object.Destroy(body);
                if(mesh) Object.Destroy(mesh);
            }
        }

        readonly Transform root;
        internal readonly Dictionary<ushort,RobotModel[]> Models=new();
        internal readonly Dictionary<ushort,Collider[]> Solid=new();
        internal readonly Dictionary<ushort,Pad> Pads=new();
        internal readonly Dictionary<ushort,(HomeCord cord,int source,Vector3 from,Vector3 end)> Cords=new();
        internal readonly HashSet<Collider> Piles=new();
        readonly Dictionary<Collider,ushort> owners=new();
        // Where each was seen last, and how far that is from its place.
        internal readonly Dictionary<(ushort,int),(Vector2 at,Vector2 lag)> Seen=new();
        internal readonly List<HomeField.Piece> Skins=new();
        internal readonly List<(Matrix4x4 at,uint snow)> Slabs=new(); // Plates, and what has fallen on them.
        internal readonly List<Matrix4x4> Beads=new();                // Welds that have cooled.
        bool hidden;

        internal RobotYard(Transform root) => this.root=root;

        internal const string PlateName="Pad plate";
        // Plates that lie, of every home. What stands on one leaves no mark in the ground below.
        internal static readonly HashSet<Collider> Floors=new();
        // The collider can arrive during the lay animation, before Homes.Occupied sees the plate.
        internal static int PavingRevision { get; private set; }
        internal static int FloorRevision { get; private set; }

        const int Grid=PadWork.Row+1, Lower=Grid*Grid;
        // A power of two keeps the 60 m yard in small mesh coordinates without
        // rounding the plate dimensions. Large local values widen edge ray tests.
        const float MeshUnit=64;
        readonly Vector3[] corners=new Vector3[Lower*2];
        readonly List<int> triangles=new(PadWork.Plates*36);

        // Adjacent plates share vertices in the home's coordinates. Rounding a
        // separate transform for each can leave a ray-sized crack in solid steel.
        internal void Floor(Pad seen,int mask,in HomeFitting f,PadWork pad)
        {
            var state=(mask,f.Position,f.Yaw,pad.Side,pad.Lift,pad.LeanX,pad.LeanZ);
            if(seen.FloorState==state) return;
            seen.FloorState=state;
            var solid=seen.Floor;
            // Parked landing legs also have to notice a plate laid under them.
            if(solid.enabled || mask!=0) FloorRevision++;
            solid.enabled=false;
            // Keep the mesh bound while rebuilding. Clearing it can leave the enabled collider empty.
            if(mask==0) return;
            for(int i=0;i<Lower;i++)
            {
                var at=pad.PlateGrid(f,i%Grid,i/Grid);
                corners[i]=new Vector3(at.x,pad.Face(f,at),at.y)/MeshUnit;
                corners[i+Lower]=corners[i]+Vector3.down*(.24f/MeshUnit);
            }
            void Quad(int a,int b,int c,int d)
            {
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                triangles.Add(a); triangles.Add(c); triangles.Add(d);
            }
            triangles.Clear();
            bool Has(int i) => (mask>>i&1)!=0;
            for(int i=0;i<PadWork.Plates;i++)
            {
                if(!Has(i)) continue;
                int x=i%PadWork.Row, z=i/PadWork.Row, a=z*Grid+x, b=a+Grid, c=b+1, d=a+1;
                Quad(a,b,c,d);
                Quad(a+Lower,d+Lower,c+Lower,b+Lower);
                if(x==0 || !Has(i-1)) Quad(a,a+Lower,b+Lower,b);
                if(z==PadWork.Row-1 || !Has(i+PadWork.Row)) Quad(b,b+Lower,c+Lower,c);
                if(x==PadWork.Row-1 || !Has(i+1)) Quad(c,c+Lower,d+Lower,d);
                if(z==0 || !Has(i-PadWork.Row)) Quad(d,d+Lower,a+Lower,a);
            }
            seen.Surface.SetVertices(corners);
            seen.Surface.SetTriangles(triangles,0);
            solid.sharedMesh=seen.Surface;
            solid.enabled=true;
        }

        internal ushort? Of(Collider solid) => owners.TryGetValue(solid,out var id)?id:null;

        BoxCollider Box(string name,Vector3 size)
        {
            var body=new GameObject(name);
            body.transform.SetParent(root,false);
            var box=body.AddComponent<BoxCollider>();
            box.size=size;
            return box;
        }

        internal RobotModel[] Robots(ushort charger,int count,Expedition game)
        {
            if(Models.TryGetValue(charger,out var pair) && pair.Length==count) return pair;
            if(pair!=null && pair.Length>count) { Drop(charger); pair=null; }
            int first=pair?.Length??0;
            var solid=first==0?null:Solid[charger];
            Array.Resize(ref pair,count);
            Array.Resize(ref solid,count);
            for(int i=first;i<pair.Length;i++)
            {
                pair[i]=RobotModel.Build(root,game);
                solid[i]=pair[i].MakeSolid();
            }
            Solid[charger]=solid;
            return Models[charger]=pair;
        }

        internal Pad Of(ushort id)
        {
            if(Pads.TryGetValue(id,out var pad)) return pad;
            pad=new Pad();
            var body=new GameObject(PlateName);
            body.transform.SetParent(root,false);
            body.transform.localScale=Vector3.one*MeshUnit;
            pad.Floor=body.AddComponent<MeshCollider>();
            pad.Floor.enabled=false;
            owners[pad.Floor]=id;
            Floors.Add(pad.Floor);
            for(int i=0;i<2;i++)
            {
                pad.Stacks[i]=Box("Plates in a stack",new Vector3(PadWork.Plate,1,PadWork.Plate));
                pad.Stacks[i].enabled=false;
                Piles.Add(pad.Stacks[i]);
            }
            return Pads[id]=pad;
        }

        internal void Drop(ushort id)
        {
            if(Models.Remove(id,out var pair))
            {
                foreach(var robot in pair) robot.Dispose();
                Solid.Remove(id);
                for(int i=0;i<RobotCrew.Many;i++) Seen.Remove((id,i));
            }
            if(Cords.Remove(id,out var laid)) laid.cord.Dispose();
            if(!Pads.Remove(id,out var pad)) return;
            pad.Paved=0;
            owners.Remove(pad.Floor);
            Floors.Remove(pad.Floor);
            if(pad.Floor)
            {
                if(pad.Floor.enabled) FloorRevision++;
                pad.Floor.enabled=false;
                Object.Destroy(pad.Floor.gameObject);
            }
            Object.Destroy(pad.Surface);
            foreach(var box in pad.Stacks) { Piles.Remove(box); if(box) Object.Destroy(box.gameObject); }
            pad.Lines?.Dispose();
        }

        internal void Hide()
        {
            if(hidden) return;
            hidden=true;
            Skins.Clear();
            Slabs.Clear();
            Beads.Clear();
            foreach(var pair in Models.Values) foreach(var robot in pair) robot.Visible(false);
        }
        internal void Unhide()
        {
            if(!hidden) return;
            hidden=false;
            foreach(var pair in Models.Values) foreach(var robot in pair) robot.Visible(true);
        }

        public void Dispose()
        {
            foreach(var id in new List<ushort>(Models.Keys)) Drop(id);
            foreach(var id in new List<ushort>(Pads.Keys)) Drop(id);
            foreach(var id in new List<ushort>(Cords.Keys)) Drop(id);
        }
    }

    internal sealed partial class HomeField
    {
        internal static readonly Color Lamplight=new(1,.83f,.60f), Amber=new(1,.36f,.07f);
        readonly List<ushort> absent=new();

        void Show(View v,float dt)
        {
            var site=v.Site;
            var yard=v.Yard??=new RobotYard(v.Root);
            yard.Unhide();
            absent.Clear();
            foreach(var id in yard.Models.Keys) if(!site.Crews.ContainsKey(id)) absent.Add(id);
            foreach(var id in yard.Pads.Keys) if(!site.Pads.ContainsKey(id)) absent.Add(id);
            foreach(var id in absent)
            {
                if(yard.Pads.TryGetValue(id,out var old) && old.Paved!=0)
                {
                    if(!grass) grass=game.weather.GetComponent<FloraField>();
                    if(grass) grass.Paving(site,old.Centre,true);
                }
                yard.Drop(id);
            }
            if(yard.Skins.Count>0) v.Lively=true;
            yard.Skins.Clear();
            yard.Slabs.Clear();
            yard.Beads.Clear();
            foreach(var pair in site.Pads) if(site.Fittings.TryGetValue(pair.Key,out var f)) Plates(v,yard.Of(pair.Key),pair.Key,pair.Value,f,dt);
            foreach(var crew in site.Crews.Values)
            {
                if(!site.Fittings.TryGetValue(crew.Id,out var charger)) continue;
                var robots=yard.Robots(crew.Id,crew.Units.Length,game);
                var pad=Job(site,crew,out var spot);
                for(int i=0;i<crew.Units.Length;i++)
                {
                    var state=Pose(v,crew,charger,i,spot,pad,dt);
                    if(crew.Units[i].Task==RobotTask.Frame) FrameStock(v,crew.Units[i],ref state);
                    if(crew.Units[i].Task==RobotTask.Keel) HullStock(v,crew.Units[i],ref state);
                    robots[i].Show(state,dt);
                }
                Cable(v,crew,charger);
            }
        }

        // The order already owns the load. Show it through the turn without
        // putting a refundable pad plate on the robot's rack.
        void HullStock(View v,RobotUnit u,ref RobotState state)
        {
            if(u.HullStage==HomeShipOrder.Step.Plan || u.Leg>=u.Legs.Count || !u.Stands || u.Displaced) return;
            var leg=u.Legs[u.Leg];
            if(leg.Kind==RobotLeg.Sort.Turn && u.Leg>0 && u.Legs[u.Leg-1].Kind==RobotLeg.Sort.Take)
                state.Laden=true;
            if(state.Job is not (RobotJob.Take or RobotJob.Lay or RobotJob.Weld)) return;
            bool weld=state.Job==RobotJob.Weld;
            var point=weld?(leg.Target+leg.End)/2:leg.Target;
            float y=Floor(v.Site,point)+PadWork.Thick;
            state.Target=new Vector3(leg.Target.x,y,leg.Target.y);
            state.End=new Vector3(leg.End.x,y,leg.End.y);
            state.Turn=leg.Yaw;
            if(state.Job==RobotJob.Take && state.Share>=RobotModel.Lifted ||
                state.Job==RobotJob.Lay && state.Share<RobotModel.Laid) return;
            float width=weld?1-InverseLerp(RobotModel.Strike,RobotModel.Quench,state.Share):1;
            if(width>0) v.Yard.Slabs.Add((Matrix4x4.TRS(new Vector3(point.x,y,point.y),
                Quaternion.Euler(0,leg.Yaw,0),new Vector3(width,1,1)),SnowCoat.Loose(0)));
        }

        // Each load is visible in exactly one place, including while the
        // arm turns. The last weld feeds both loads into the swinging panel.
        void FrameStock(View v,RobotUnit u,ref RobotState state)
        {
            // Read the weld before the deliveries it consumes.
            float feed=0;
            for(int j=u.Legs.Count-1;j>=0;j--)
            {
                var leg=u.Legs[j];
                if(leg.Kind is not (RobotLeg.Sort.Take or RobotLeg.Sort.Lay or RobotLeg.Sort.Weld)) continue;
                bool take=leg.Kind==RobotLeg.Sort.Take, weld=leg.Kind==RobotLeg.Sort.Weld;
                var p=weld?(leg.Target+leg.End)/2:leg.Target;
                float y=Floor(v.Site,p)+PadWork.Thick*leg.Plate;
                if(j==u.Leg && state.Job is RobotJob.Take or RobotJob.Lay or RobotJob.Weld)
                {
                    state.Target=new Vector3(leg.Target.x,y,leg.Target.y);
                    state.End=new Vector3(leg.End.x,y,leg.End.y);
                    state.Turn=leg.Yaw;
                }
                if(weld && j<=u.Leg && HomeShape.Upright(u.Frame.Kind))
                {
                    if(state.Job==RobotJob.Weld)
                    {
                        // Weld the top rail, clear of the glass.
                        var rim=Quaternion.Euler(0,leg.Yaw,0)*new Vector3(0,.06f,-.52f);
                        state.Target+=rim;
                        state.End+=rim;
                        state.Panel=true;
                    }
                    feed=j<u.Leg?1:InverseLerp(RobotModel.Strike,RobotModel.Quench,u.Time/leg.Seconds);
                    if(feed>0) Fabricate(v,u,leg,feed,y);
                }
                bool passed=j<u.Leg || j==u.Leg && u.Time>=leg.Seconds*(take?RobotModel.Lifted:RobotModel.Laid);
                if(weld || take==passed || feed>=1) continue;
                var turn=Quaternion.Euler(0,leg.Yaw,0);
                var at=new Vector3(p.x,y,p.y)+turn*Vector3.right*(PadWork.Plate*.5f*feed);
                v.Yard.Slabs.Add((Matrix4x4.TRS(at,turn,new Vector3(1-feed,1,1)),SnowCoat.Loose(0)));
            }
        }

        // The torch feeds the skin across the stack. Keep its outer edge
        // short of the tracks until they back out of the swing.
        void Fabricate(View v,RobotUnit u,in RobotLeg seam,float feed,float height)
        {
            var part=u.Frame;
            var at=HomeShape.Centre(part.Key);
            var retreat=u.Legs[^1];
            float clear=u.Leg>=u.Legs.Count?1:u.Leg<u.Legs.Count-1?0:
                RobotPlan.Along(u.Time,retreat.Seconds,RobotPlan.Withdraw,RobotPlan.Back,RobotPlan.Ease);
            var stock=(seam.Target+seam.End)*.5f;
            float reach=Vector2.Distance(stock,new Vector2(at.x,at.z))+PadWork.Plate*.5f;
            float span=Lerp(reach/HomeShape.Clear,1,clear);
            var shift=Quaternion.Euler(0,seam.Yaw,0)*Vector3.left*(PadWork.Plate*.5f*(1-feed));
            shift.y=(height-PadWork.Thick-at.y)*(1-clear);
            var pose=Matrix4x4.Translate(shift)*Hinge(part,true,0)*Matrix4x4.TRS(at,Quaternion.Euler(0,HomeShape.Yaw(part),0),new Vector3(feed,span,1));
            v.Lively=true;
            void Skin(Part kind,Matrix4x4 matrix)
            {
                var box=HomeParts.Of(kind,0).bounds;
                v.Yard.Skins.Add(new Piece { Part=kind, Key=part.Key, Pose=matrix, Still=true,
                    Centre=matrix.MultiplyPoint3x4(box.center), Radius=box.extents.magnitude,
                    Shift=Dirt(part.Key*7+(int)kind,0,0), Room=new Vector4(0,0,0,1+(HomeParts.Clear(kind)?0:10*part.Colour)) });
            }
            Skin(HomeParts.Of(part.Kind),pose);
            if(part.Kind==HomeKind.Window) Skin(Part.Pane,pose);
            if(part.Kind==HomeKind.Door)
                for(int i=0;i<4;i++) Skin(i<2?Part.Leaf:Part.LeafGlass,pose*Leaf(i,0));
        }

        // Plates that lie, those that wait beside the pad and the lines of light where some are still to come.
        void Plates(View v,RobotYard.Pad seen,ushort id,PadWork pad,in HomeFitting f,float dt)
        {
            // A host mows each plate at delivery. A guest receives a mask
            // and a save can already have plates down on the first frame.
            if(seen.Paved!=pad.Laid)
            {
                seen.Centre=f.Position;
                if(!Host || seen.Paved==0)
                {
                    if(!grass) grass=game.weather.GetComponent<FloraField>();
                    if(grass) grass.Paving(v.Site,seen.Centre,(seen.Paved&~pad.Laid)!=0);
                }
                seen.Paved=pad.Laid;
            }
            int lies=pad.Laid;
            Span<int> pile=stackalloc int[2] { pad.Pile[0], pad.Pile[1] };
            foreach(var crew in v.Site.Crews.Values)
            {
                if(crew.Pad!=id) continue;
                foreach(var u in crew.Units)
                {
                    if(u.Task!=RobotTask.Plate || u.Leg>=u.Legs.Count) continue;
                    var leg=u.Legs[u.Leg];
                    float share=leg.Seconds>0?u.Time/leg.Seconds:1;
                    if(leg.Kind==RobotLeg.Sort.Take) pile[u.Half]=share<RobotModel.Lifted?u.Level:Min(pile[u.Half],u.Level-1);
                    if(leg.Kind==RobotLeg.Sort.Lay && share>=RobotModel.Laid) lies|=1<<leg.Plate;
                }
            }
            v.Yard.Floor(seen,lies,f,pad);
            var turn=pad.Pose(f);
            var sky=game.weather.Snow;
            // Plates that lay here before anybody came have lain in the snow all along.
            if(!seen.Met && sky is { Ready:true })
            {
                seen.Met=true;
                for(int i=0;i<PadWork.Plates;i++)
                {
                    if((lies>>i&1)==0) continue;
                    var at=pad.Place(f,i);
                    v.Site.Plan(at,out double east,out double north);
                    seen.Snow[i].Depth=Min(1,sky.On(east,north,Max(0,v.Site.Anchor.Level+at.y),Vector3.up).depth);
                }
            }
            uint Coat(ref SnowLoad load)
            {
                if(sky!=null && dt>0) load.Advance(dt,sky.Air.Fall,game.weather.Airflow.Wind.magnitude*.5f,sky.Air.Celsius,0);
                return SnowCoat.Loose(load.Depth);
            }
            for(int i=0;i<PadWork.Plates;i++)
            {
                bool there=(lies>>i&1)!=0;
                if(!there) { seen.Snow[i].Depth=0; continue; }
                var at=pad.Place(f,i);
                // A quarter turn from one to the next, or the same marks and the same snow would lie on each.
                v.Yard.Slabs.Add((Matrix4x4.TRS(at,turn*Quaternion.Euler(0,90*(i*7+i/4),0),Vector3.one),Coat(ref seen.Snow[i])));
            }
            for(int seam=0;seam<20;seam++)
            {
                if((pad.Seams>>seam&1)==0) continue;
                RobotPlan.Bead(seam,out var a,out var b);
                (a,b)=(pad.Out(f,a),pad.Out(f,b));
                Vector3 from=new(a.x,pad.Face(f,a),a.y), way=new Vector3(b.x,pad.Face(f,b),b.y)-from;
                v.Yard.Beads.Add(Matrix4x4.TRS(from,Quaternion.LookRotation(way,Vector3.up),new Vector3(1,1,way.magnitude)));
            }
            bool look=Time.time-seen.Checked>2;
            for(int half=0;half<2;half++)
            {
                var at=pad.Out(f,RobotPlan.Stack(half));
                if(look || seen.Base[half]==0) seen.Base[half]=Foot(v.Site,at,pad.Yaw(f),f.Position.y);
                ref var load=ref seen.Snow[PadWork.Plates+half];
                if(pile[half]<seen.Lying[half]) load.Depth=0;
                uint coat=Coat(ref load);
                float lying=seen.Lying[half]=pile[half]<seen.Lying[half]?pile[half]:MoveTowards(seen.Lying[half],pile[half],dt*7);
                for(int k=0;k<CeilToInt(lying-.001f);k++)
                {
                    // Each comes down on the one before.
                    float fall=Clamp01(k+1-lying);
                    var by=Askew(half,k);
                    v.Yard.Slabs.Add((Matrix4x4.TRS(new Vector3(at.x+by.x,seen.Base[half]+PadWork.Thick*(k+1)+.35f*fall*fall,at.y+by.y),Quaternion.Euler(0,f.Yaw*HomeFitting.Turn,0),Vector3.one),k+1>=lying?coat:SnowCoat.Loose(0)));
                }
                var box=seen.Stacks[half];
                if(box.enabled!=pile[half]>0)
                {
                    box.enabled=pile[half]>0;
                    if(box.enabled) Mow(v.Site,pad.Out(f,new Vector2(0,-1)),7);
                }
                if(pile[half]==0) continue;
                float tall=pile[half]*PadWork.Thick;
                box.size=new Vector3(PadWork.Plate,tall,PadWork.Plate);
                box.transform.SetLocalPositionAndRotation(new Vector3(at.x,seen.Base[half]+tall/2,at.y),Quaternion.Euler(0,f.Yaw*HomeFitting.Turn,0));
            }
            if(look) seen.Checked=Time.time;
            int drawn=lies<<4|pad.Shape<<2|pad.Side;
            if(lies==pad.Mask) { seen.Lines?.Dispose(); seen.Lines=null; seen.Drawn=drawn; return; }
            float level=0;
            if(look) for(int i=0;i<9;i++) { var p=pad.Out(f,new Vector2((i%3-1)*2.5f,(i/3-1)*2.5f)); if(Under(v.Site,new Vector3(p.x,0,p.y),out float h)) level+=h*(i+1); }
            bool moved=look && Abs(level-seen.Level)>.03f;
            if(moved) seen.Level=level;
            if(seen.Lines!=null && seen.Drawn==drawn && !moved) return;
            seen.Lines??=new RobotYard.Light("Outline of a pad",v.Root);
            seen.Drawn=drawn;
            seen.Lines.Clear();
            var fitting=f;
            float Ground(Vector2 p) => Under(v.Site,new Vector3(p.x,0,p.y),out float y)?y:fitting.Position.y;
            for(int line=0;line<=PadWork.Row;line++)
                for(int step=0;step<PadWork.Row;step++)
                    for(int across=0;across<2;across++)
                    {
                        // Only where on neither side a plate lies, or round the outside where the one within is missing.
                        int Bit(int l) => l is <0 or >=PadWork.Row?0:pad.Mask&1<<(across==0?l*PadWork.Row+step:step*PadWork.Row+l);
                        int left=Bit(line-1),right=Bit(line);
                        if((left|right)==0 || (lies&(left|right))!=0) continue;
                        float a=line*PadWork.Plate-PadWork.Half, b=step*PadWork.Plate-PadWork.Half;
                        bool edge=left==0 || right==0;
                        seen.Lines.Line(pad.Out(f,across==0?new(b,a):new(a,b)),pad.Out(f,across==0?new(b+PadWork.Plate,a):new(a,b+PadWork.Plate)),
                            edge?.07f:.035f,edge?.10f:0,Lamplight*(edge?.55f:.14f),Ground);
                    }
            seen.Lines.Present();
        }

        // Nobody piles plates to the millimetre, and so one sees that they are single ones.
        static Vector2 Askew(int half,int k) => new Vector2(Sin(k*2.4f+half*1.7f),Cos(k*3.9f+half))*.014f;

        // Where the lowest plate of a stack rests, on the highest ground under it.
        float Foot(HomeSite site,Vector2 at,float yaw,float otherwise)
        {
            float high=float.NegativeInfinity, sum=0;
            for(int i=0;i<5;i++)
            {
                var p=at+PadWork.Turned(i==4?default:new Vector2(i%2==0?-.6f:.6f,i<2?-.6f:.6f),yaw);
                float y=Floor(site,p,otherwise);
                high=Max(high,y);
                sum+=y/5;
            }
            return Lerp(sum,high,.6f)+.01f;
        }

        RobotState Pose(View v,RobotCrew crew,in HomeFitting charger,int i,in HomeFitting spot,PadWork pad,float dt)
        {
            var site=v.Site;
            var u=crew.Units[i];
            crew.Stand(i,charger);
            // A word from the host may move it by a hand's width. It rolls there and does not jump.
            var at=crew.At[i];
            if(v.Yard.Seen.TryGetValue((crew.Id,i),out var last))
            {
                var jump=at-last.at;
                float far=jump.magnitude;
                if(far>RobotPlan.Empty*1.4f*dt+.03f && far<4) last.lag-=jump;
                last.lag=u.Slip==Vector2.zero?last.lag*Exp(-2.5f*dt):Vector2.zero;
            }
            v.Yard.Seen[(crew.Id,i)]=(at,last.lag);
            at+=last.lag;
            bool charging=u.Charging && crew.Source!=RobotCrew.None && !u.Out && u.Stands && !u.Displaced;
            bool powered=u.Charge>0 || charging;
            var s=new RobotState { Position=new Vector3(at.x,Floor(site,at,charger.Position.y),at.y), Heading=crew.Yaw[i], Laden=u.Laden, Fallen=u.Fallen, Lamp=powered && game.Sun.Direction.y<.08f && (u.Out || !u.Stands) };
            s.Ring=!powered?RobotRing.Dark:u.Help || !u.Stands && !u.Rising?RobotRing.Help:!u.Out?charging?RobotRing.Charging:RobotRing.Resting:RobotRing.Working;
            if(!u.Stands)
            {
                if(!u.Rising) s.Fallen*=Over(u.Down);
                if(u.Rising) (s.Job,s.Share)=(RobotJob.Rise,Clamp01(u.Down/RobotCrew.Rise(u)));
                return s;
            }
            if(u.Displaced) { if(powered && !u.Help) s.Ring=RobotRing.Working; return s; }
            if(!u.Out) return s;
            var lies=spot;
            Vector3 Upon(Vector2 p) => new(p.x,pad!=null?pad.Face(lies,p):s.Position.y,p.y);
            var leg=u.Leg<u.Legs.Count?u.Legs[u.Leg]:default;
            s.Blade=leg.Push || leg.Kind==RobotLeg.Sort.Blade;
            if(s.Blade)
            {
                float portion=SmoothStep(0,1,Clamp01(u.Time/leg.Seconds));
                s.Litres=u.Litres*(leg.Push?1:u.Leg==u.Legs.Count-1?1-portion:portion);
            }
            // A stopped drive is still a drive. Looking up here sweeps the
            // arm across the pilot or partner the tracks are waiting for.
            if(u.Leg>=u.Legs.Count || leg.Kind is RobotLeg.Sort.Move or RobotLeg.Sort.Turn) return s;
            s.Share=leg.Seconds>0?Clamp01(u.Time/leg.Seconds):1;
            switch(leg.Kind)
            {
                case RobotLeg.Sort.Take:
                    s.Job=RobotJob.Take;
                    s.Turn=spot.Yaw*HomeFitting.Turn;
                    float foot=v.Yard.Pads.TryGetValue(crew.Pad,out var seen)?seen.Base[u.Half]:s.Position.y;
                    var by=Askew(u.Half,u.Level-1);
                    s.Target=new Vector3(leg.Target.x+by.x,foot+PadWork.Thick*u.Level,leg.Target.y+by.y);
                    break;
                case RobotLeg.Sort.Lay: (s.Job,s.Target,s.Turn)=(RobotJob.Lay,Upon(leg.Target),spot.Yaw*HomeFitting.Turn); break;
                case RobotLeg.Sort.Weld: (s.Job,s.Target,s.End)=(RobotJob.Weld,Upon(leg.Target),Upon(leg.End)); break;
                case RobotLeg.Sort.Blade: s.Job=RobotJob.Rest; break;
                case RobotLeg.Sort.Watch: (s.Job,s.Target)=(RobotJob.Watch,Upon(leg.Target)); break;
                default: s.Job=RobotJob.Shake; break;
            }
            return s;
        }

        // Half a second from its tracks to its side, and it bounces once.
        static float Over(float t) => t<.5f?t*t*4:1-.07f*Sin(PI*Clamp01((t-.5f)/.26f));

        // From the charger to the power post, to the nearest deck, or into the port of a ship.
        void Cable(View v,RobotCrew crew,in HomeFitting charger)
        {
            var site=v.Site;
            Vector3 end=default, way=Vector3.up;
            bool some=false;
            if(crew.Source==RobotCrew.Home)
            {
                if(site.Find(HomeKind.PowerPost,out var post) && (post.Position-charger.Position).magnitude<HomeLedger.Hose)
                    (end,way,some)=(post.Position+Vector3.up*.05f,(charger.Position-post.Position).normalized,true);
                else if(site.Lead(charger.Position,out var edge)<=HomeLedger.Hose)
                {
                    way=new Vector3(charger.Position.x-edge.x,0,charger.Position.z-edge.z).normalized;
                    (end,some)=(edge+Vector3.down*.15f+way*.05f,true);
                }
                if(some && end.y<charger.Position.y+.4f && way.y!=0) { way.y=0; way=way.normalized; end+=way*.24f; }
            }
            else if(crew.Source>=0 && Ported(crew.Source))
            {
                var port=Socket(crew.Source);
                some=Aboard(crew.Source,site,port.Contact,out end) && Aboard(crew.Source,site,port.Contact+port.Facing*Vector3.forward,out var beyond) && (way=(beyond-end).normalized)!=default;
            }
            if(v.Yard.Cords.TryGetValue(crew.Id,out var laid) && (laid.source!=crew.Source || !some || laid.from!=charger.Position || (laid.end-end).sqrMagnitude>.04f || laid.cord.Lost))
            {
                laid.cord.Dispose();
                v.Yard.Cords.Remove(crew.Id);
                laid=default;
            }
            if(!some || laid.cord!=null) return;
            var tail=charger.Position+charger.Rotation*new Vector3(0,.15f,-1.08f);
            var line=new List<Vector3>();
            HomeCord.Route(line,tail,charger.Rotation*Vector3.back,end,way,.014f,.35f,p=>Rest(site,p));
            var cord=new HomeCord("Robot charger cable",v.Root);
            cord.Add(line,.014f);
            cord.Present();
            v.Yard.Cords[crew.Id]=(cord,crew.Source,charger.Position,end);
        }

        // Nothing grows under a plate.
        static void Mow(HomeSite site,ushort id,int plate)
        {
            if(!site.Pads.TryGetValue(id,out var pad) || !site.Fittings.TryGetValue(id,out var f) || (uint)plate>=PadWork.Plates) return;
            Mow(site,pad.Out(f,PadWork.Middle(plate)),1.9f);
        }
        static void Mow(HomeSite site,Vector2 at,float reach)
        {
            site.Plan(new Vector3(at.x,0,at.y),out double e,out double n);
            Homes.Clear(site.Anchor.World,e,n,reach);
        }

        readonly Material[][] plain=new Material[3][];
        // Drawn with everything else of the homes, also while the game stands still.
        void Slabs(View v,in Matrix4x4 frame,Vector3 eye)
        {
            if(v.Yard==null) return;
            foreach(var (slab,snow) in v.Yard.Slabs)
            {
                var pose=frame*slab;
                float far=((Vector3)pose.GetColumn(3)-eye).magnitude;
                int level=far<9?0:far<34?1:2;
                var mesh=RobotModel.PlateMesh(level);
                plain[level]??=RobotModel.PlateCoats(level);
                var coats=plain[level];
                // Not as instances: the finish of a home would take the place of this coat.
                for(int i=0;i<coats.Length;i++)
                    Graphics.RenderMesh(new RenderParams(coats[i]) { shadowCastingMode=far<90?ShadowCastingMode.On:ShadowCastingMode.Off, receiveShadows=true, layer=Sightlines.Landscape, rendererShaderUserValue=snow },mesh,i,pose);
            }
            foreach(var bead in v.Yard.Beads)
            {
                var pose=frame*bead;
                if(((Vector3)pose.GetColumn(3)-eye).sqrMagnitude<14*14) Graphics.RenderMesh(new RenderParams(RobotKit.Coat(9)) { receiveShadows=true, layer=Sightlines.Landscape },RobotKit.Bead,0,pose);
            }
        }

        // The square that a hand is pulling, before anybody has let go of it.
        RobotYard.Light pulled;
        (HomeSite site,Vector2 from,Vector2 to,float yaw,bool no,HomeFitting anchor,PadWork pad) pulling;
        int pulledAt;
        (PadSurvey survey,int revision) outlined;
        void PositionLight(Vector3 at,Quaternion facing)
        {
            pulledAt=Time.frameCount;
            if(pulled==null || pulled.Lost) { pulled?.Dispose(); pulled=new RobotYard.Light("Square of light",Root); pulling=default; outlined=default; }
            pulled.At.SetLocalPositionAndRotation(at,facing);
            pulled.Visible=true;
        }

        internal void ShowSurvey(PadSurvey survey,Vector3 at,Quaternion facing)
        {
            PositionLight(at,facing);
            if(outlined==(survey,survey.Revision)) return;
            pulling=default;
            outlined=(survey,survey.Revision);
            pulled.Clear();
            survey.Trace(pulled);
            pulled.Present();
        }

        internal void Pull(HomeSite site,Vector2 from,Vector2 to,float yaw,bool no,HomeFitting anchor=default,PadWork pad=null)
        {
            Locate(site,out var at,out var facing);
            PositionLight(at,facing);
            outlined=default;
            var now=(site,from,to,yaw,no,anchor,pad);
            if(now.Equals(pulling)) return;
            pulling=now;
            pulled.Clear();
            var span=PadWork.Turned(to-from,-yaw);
            Vector2 At(float x,float z) => from+PadWork.Turned(new Vector2(Sign(span.x)*x,Sign(span.y)*z),yaw);
            float Ground(Vector2 p) => pad!=null?pad.Face(anchor,p):Under(site,new Vector3(p.x,0,p.y),out float y)?y:0;
            float w=Abs(span.x), d=Abs(span.y);
            var tint=no?Amber:Lamplight;
            foreach(var (a,b) in new[]{(At(0,0),At(w,0)),(At(w,0),At(w,d)),(At(w,d),At(0,d)),(At(0,d),At(0,0))}) pulled.Line(a,b,.07f,.10f,tint*.55f,Ground);
            for(float x=PadWork.Plate;x<w-.1f;x+=PadWork.Plate) pulled.Line(At(x,0),At(x,d),.035f,0,tint*.14f,Ground);
            for(float z=PadWork.Plate;z<d-.1f;z+=PadWork.Plate) pulled.Line(At(0,z),At(w,z),.035f,0,tint*.14f,Ground);
            pulled.Present();
        }
        internal void Unpulled() { if(pulled!=null && Time.frameCount>pulledAt+1) pulled.Visible=false; }
    }
}
