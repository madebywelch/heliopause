using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;
using math=Unity.Mathematics.math;

namespace Heliopause
{
    // Each layer has its own bounded, reusable grid. Sites are addressed by
    // integer cell coordinates rather than by generation order or camera pose.
    [DefaultExecutionOrder(100)]
    public sealed partial class FloraField : MonoBehaviour
    {
        public Expedition game;
        public Material leaves;
        public int Count(int species) => layers[species].visible;
        public int Crossing(int species) => layers[species].crossing;
        public int GrownPatches { get; private set; }
        public int Felled => fallen.Count;
        public int PrewarmedMeshes { get; private set; }

        public FloraLineage Lineage(FloraTrunk tree)
        {
            if(tree && tree.field==this && tree.isActiveAndEnabled && tree.shape)
                return lines[tree.line];
            throw new ArgumentException("Expected an active trunk from this field.",nameof(tree));
        }

        struct Specimen
        {
            public Vector3 root;
            public Vector2 brush;
            public Quaternion rotation;
            public float scale,adultScale,ground,water,humus,remaining,thaw;
            public uint lineageSite;
            public readonly float CrownScale => scale*(1-ecology.LeafLoss);
            // Snow is the share of a cap on a cushion, and metres over the root of moss.
            public float warmth,fruit,snow;
            // Raintripe contracts as a whole after a bite. The free channel
            // carries its opening instead, just as it carries thaw for moss.
            public readonly Vector4 Life(int kind,float mutation)
            {
                if(bloom) return Knotbloom.Life(fruit,mutation,thaw,warmth,remaining);
                if(shrub!=0) return Keepnut.Life(fruit,warmth,mutation);
                // A hard dome cannot be trampled. The spare fraction of
                // the injury word carries the thickness of its snow cap.
                if(ecology.Role==FloraRole.Cushion) return new(warmth,mutation+.5f*snow,thaw,remaining<.9f?9:fruit+1);
                // The same fraction carries the missing fan tip on Lumen.
                if(ecology.Role==FloraRole.PeatFormer) mutation+=.5f*(1-remaining);
                if(transplanted && !harm.Dead) mutation+=.5f*fruit;
                float amount=kind==0 ? thaw-ecology.LeafLoss+2*plumes+(frozen?512:0) :
                    ecology.Role==FloraRole.PeatFormer || kind==2 && ecology.Role==FloraRole.GrazerFood ? thaw : remaining;
                // The second thaw interval marks tall bank shoots in Flora.shader.
                return new(ecology.Age,mutation,bank?2+amount:amount,ecology.Growth);
            }
            public FloraEcology ecology;
            public FloraHarm harm;
            public int line, site;
            public bool bloom,redArch;
            public byte drawn,shrub,flowerForm;
            // Keep the original lineage for understory ecology and tread.
            public readonly int Model => redArch ? ArchModel : shrub!=0 ? FirstKeepnut+shrub-1 :
                bloom ? KnotFirst+flowerForm : line;
            // See FloraShy.cs. The moments are seconds of the shared clock.
            public bool shy,meltOnly,frozen,bank;
            // See FloraCover.cs. How much of it soil hides, and whether that lasts.
            public bool buried,doomed,transplanted,unsupported;
            public float cover;
            public byte plumes;
            public double felt,until;
            // One more than its index in trunks. Workers cannot hold objects.
            public int solid;
        }

        sealed class Patch
        {
            public int x=int.MinValue,z,count,nutYear;
            public List<PipereedBed.Clump> margin;
            public bool partialTrees;
            public bool recovering,disturbed,submitted,cut,trodden,shy,refill,covering,nursing,flowers,paintFlowers;
            public float born,cover,litter,low,high;
            public Vector2 dirtyMin,dirtyMax;
            public double nextGrowth,dawn;
            public Raintripe.Film rain,melt;
            public Wickwood.Canopy wick;
            public int first;
            public Layer layer;
            public Span<Specimen> plants => layer.soil.plants.AsSpan().Slice(first,layer.rows*layer.rows);
        }

        sealed class Layer
        {
            public readonly int side, rows, width;
            public readonly float near, mid, far;
            public readonly Patch[] patches;
            public int visible,crossing;
            // Patches of this ring that stand, and those whose ground lies ready.
            public int settled,bare;
            public Soil soil;
            public Layer(int species,int side,int rows,float near,float mid)
            {
                this.side=side;
                this.rows=rows;
                this.near=near;
                this.mid=mid;
                far=species==4?FloraFungi.Range:FloraGeometry.Range(species);
                width=2*Mathf.CeilToInt(far/side)+3;
                patches=new Patch[width*width];
                for(int i=0;i<patches.Length;i++) patches[i]=new Patch{layer=this,first=i*rows*rows};
            }

            public Patch At(int x,int z) => patches[(z%width+width)%width*width+(x%width+width)%width];
        }

        sealed class Batch
        {
            static readonly int Coverage=Shader.PropertyToID("_PlantCoverage");
            static readonly int Life=Shader.PropertyToID("_PlantLife");
            static readonly int Grazers=Shader.PropertyToID("_PlantGrazers");
            readonly Vector4[] weights,grazers,life;
            readonly Matrix4x4[] poses;
            readonly MaterialPropertyBlock properties=new();
            int count;
            public Mesh mesh;
            Vector3[] points;
            int[] faces;
            Bounds bounds;
            Bounds[] blocks;
            List<Vector4> folds, buds, spears;
            const int Block=3*64;

            public void ClearMesh()
            {
                if(mesh) Destroy(mesh);
                mesh=null;
                points=null;
                faces=null;
                blocks=null;
                folds=buds=spears=null;
            }

            // A batch shares one indexed surface among all its instances.
            // Resolve only rays passing the local bounds. Leaves are two-sided.
            public bool Hit(Ray ray,float scale,ref float nearest,float curl,byte broken,float leafLoss,float age,bool any=false)
            {
                if(!mesh) return false;
                if(points==null)
                {
                    if(!mesh.bounds.IntersectRay(ray)) return false;
                    points=mesh.vertices;
                    faces=mesh.triangles;
                    if(curl>=0) mesh.GetUVs(2,folds=new List<Vector4>(points.Length));
                    mesh.GetUVs(1,spears=new List<Vector4>(points.Length));
                    if(spears.Count==0 || !FloraGeometry.Spears(spears[^1])) spears=null;
                    // Geometry is emitted in shoot order. Group adjacent
                    // triangles to skip whole boughs on a trunk scan.
                    blocks=new Bounds[(faces.Length+Block-1)/Block];
                    bounds=new Bounds(points[0],Vector3.zero);
                    for(int i=0;i<blocks.Length;i++)
                    {
                        int begin=i*Block, end=Math.Min(faces.Length,begin+Block);
                        var box=new Bounds(points[faces[begin]],Vector3.zero);
                        for(int t=begin;t<end;t++)
                        {
                            int v=faces[t];
                            box.Encapsulate(points[v]);
                            if(folds!=null) box.Encapsulate(points[v]+(Vector3)folds[v]);
                        }
                        // Young blades swing through most of the plant.
                        if(spears!=null) box=mesh.bounds;
                        blocks[i]=box;
                        bounds.Encapsulate(box);
                    }
                }
                if(!bounds.IntersectRay(ray,out float entry) || entry*scale>nearest) return false;
                if(leafLoss>0 && buds==null) mesh.GetUVs(3,buds=new List<Vector4>(points.Length));
                // The scanner must follow the rolled lip. The boxes above
                // cover every intermediate pose without rebuilding the mesh.
                Vector3 Vertex(int i) => spears!=null?FloraGeometry.Raise(points[i],spears[i],age):folds==null?points[i]:points[i]+curl*(Vector3)folds[i];
                bool hit=false;
                var direction=ray.direction;
                for(int b=0;b<blocks.Length;b++)
                {
                    if(!blocks[b].IntersectRay(ray,out float d) || d*scale>nearest) continue;
                    int start=b*Block, end=Math.Min(faces.Length,start+Block);
                    for(int i=start;i<end;i+=3)
                    {
                        if(broken!=0 && (broken & (int)folds[faces[i]].w)!=0) continue;
                        // Same bud order as Unfurl. Negative values are wood.
                        if(leafLoss>0)
                        {
                            float bud=buds[faces[i]].w;
                            if(bud>0 && 5*(1-leafLoss)<=4*(bud-Mathf.Floor(bud))) continue;
                        }
                        var a=Vertex(faces[i]);
                        var ab=Vertex(faces[i+1])-a;
                        var ac=Vertex(faces[i+2])-a;
                        var cross=Vector3.Cross(direction,ac);
                        float determinant=Vector3.Dot(ab,cross);
                        if(Mathf.Abs(determinant)<1e-9f) continue;
                        var offset=ray.origin-a;
                        float u=Vector3.Dot(offset,cross)/determinant;
                        if(u<0 || u>1) continue;
                        var q=Vector3.Cross(offset,ab);
                        float v=Vector3.Dot(direction,q)/determinant;
                        if(v<0 || u+v>1) continue;
                        float distance=Vector3.Dot(ac,q)*scale/determinant;
                        if(distance<=0 || distance>=nearest) continue;
                        if(any) return true;
                        nearest=distance;
                        hit=true;
                    }
                }
                return hit;
            }
            public Batch(int species,Vector4[] grazers)
            {
                this.grazers=grazers;
                weights=new Vector4[species==3?500:species==2?256:128];
                life=new Vector4[weights.Length];
                poses=new Matrix4x4[weights.Length];
            }
            // One by one, for the few plants in a helmet reflection.
            public void Add(Matrix4x4 pose,float weight,Vector2 brush,Vector4 state,RenderParams parameters)
            {
                weights[count]=new Vector4(weight,0,brush.x,brush.y);
                life[count]=state;
                poses[count++]=pose;
                if(count==poses.Length) Flush(parameters);
            }
            public void Flush(RenderParams parameters)
            {
                if(count==0) return;
                properties.SetVectorArray(Coverage,weights);
                properties.SetVectorArray(Life,life);
                parameters.matProps=properties;
                if(SystemInfo.supportsInstancing) Graphics.RenderMeshInstanced(parameters,mesh,0,poses,count);
                count=0;
            }
            public void Draw(RenderParams parameters,NativeArray<Matrix4x4> all,NativeArray<Vector4> cover,NativeArray<Vector4> state,int first,int total)
            {
                parameters.matProps=properties;
                for(int end=first+total;first<end;first+=weights.Length)
                {
                    int n=Math.Min(weights.Length,end-first);
                    NativeArray<Vector4>.Copy(cover,first,weights,0,n);
                    NativeArray<Vector4>.Copy(state,first,life,0,n);
                    properties.SetVectorArray(Coverage,weights);
                    properties.SetVectorArray(Life,life);
                    for(int i=0;i<n;i++)
                    {
                        if(weights[i].y<=0) continue;
                        properties.SetVectorArray(Grazers,grazers);
                        break;
                    }
                    if(SystemInfo.supportsInstancing) Graphics.RenderMeshInstanced(parameters,mesh,0,all,n,first);
                }
            }
        }

        internal const int TreeSide=64,TreeRows=7,ShrubSide=32,ShrubRows=8,BedSide=16,BedRows=11,GrassSide=8,GrassRows=22;
        internal static int RowsForTrees(int planet) =>
            planet==0 && ReliefMap.SurfaceRevision==4 ? 2*TreeRows : TreeRows;

        // Four possible roots per old cell. A continuous field across patch
        // seams leaves half on average, from sunlit gaps to full thickets.
        // Cull before ground and ore probes, including in the landing survey.
        static bool InGrove(double east,double north,uint site,out float density)
        {
            double radius=RadiusOf(0);
            var point=PointOn(0,east/radius,north/radius);
            float cover=Noise(point*.043f+new Vector3(31,17,53));
            density=Mathf.InverseLerp(.31f,.69f,cover);
            return OceanWorld.Hash(site^0x87bc129du)<density;
        }

        // Neighbours share the same opening. Let the fringe grow shorter
        // after testing full root support, leaving the dense stands tall.
        static float GroveScale(float density)
        {
            return Mathf.SmoothStep(.56f,1,Mathf.InverseLerp(.48f,.95f,density));
        }

        // Across several crowns, damp deep soil carries the stand farther
        // than a steep bank or waterlogged ground. Only thin existing roots.
        static bool WoodEdge(Vector3 point,in Habitat h,in FloraLineage line,uint site)
        {
            float cover=Noise(RotateBand(point)*.019f+new Vector3(13,71,37));
            float ground=.40f*(h.Soil-.62f)+.55f*(h.Moisture-.65f)
                -2.5f*(1-h.Up)-.22f*h.Wetland;
            float stand=Mathf.InverseLerp(.31f,.47f,cover+ground);
            return OceanWorld.Hash(site^0xd12c4a79u)<stand || FloraEcology.Pioneer(in line,site);
        }

        // Give each sedge its own horizon. E[r²] over 19..41 m matches the
        // previous 27.2..34 m, keeping the average number of drawn roots.
        // The existing 13 x 13 patch window reaches at least 48 m on each side.
        const float SedgeInner=19, SedgeOuter=41;
        bool Meadow(int species) => species==3 && Highland(world);

        readonly Layer[] layers={
            new(0,TreeSide,TreeRows,35,100),new(1,ShrubSide,ShrubRows,18,50),new(2,BedSide,BedRows,12,30),new(3,GrassSide,GrassRows,8,17),
            new(4,8,4,6,14)
        };
        internal const int LinesPerSpecies=FloraLineage.Varieties*FloraLineage.Populations;
        readonly FloraLineage[] lines=new FloraLineage[LineCount];
        readonly Vector3[] basins=new Vector3[BaseLines/FloraLineage.Populations];
        static int KnotFirst => LineCount+3;
        static int FirstKeepnut => KnotFirst+Knotbloom.Forms;
        static int ArchModel => FirstKeepnut+Keepnut.Forms;
        static int Models => ArchModel+1;
        readonly Batch[] batches=new Batch[Models*3];
        internal const int GrazerLimit=8, PoseStride=9;
        readonly Vector4[] grazers=new Vector4[GrazerLimit*PoseStride];
        readonly Vector3[] grazingSites=new Vector3[GrazerLimit];
        int herd;
        readonly Soil[] soils=new Soil[5];
        readonly List<FloraTrunk> trunks=new();
        readonly (float score,int x,int z,bool partialTrees)[] pending=new (float,int,int,bool)[8];
        const float VerticalTreeScale=.56f;
        bool firstView;
        readonly bool[] approaching=new bool[Models];
        readonly Mesh[] stems=new Mesh[LineCount];
        readonly Mesh[] willowStumps=new Mesh[LineCount];
        readonly Mesh[] willowLogs=new Mesh[LineCount];
        readonly Mesh[] rootedWillows=new Mesh[LineCount];
        readonly Stack<int> unused=new();
        readonly Dictionary<(int world,uint seed,int x,int z),TreeFall> fallen=new();
        readonly List<Vector3> bark=new(96);
        readonly Vector3[] supports=new Vector3[12];
        readonly RaycastHit[] groundHits=new RaycastHit[16];
        readonly FloraWind windResponse=new();
        readonly FloraPress pressure=new();

        internal void Step(Vector3 sole,Vector3 forward,bool remote,bool running)
        {
            pressure.Step(game,sole,forward);
            var at=game.Rotation*sole;
            Tremor.Feel(game.Latitude*Radius+at.x,game.SurfaceAngle*Radius+at.z,running?Tremor.Run:Tremor.Step);
            Tread(sole,forward,remote);
        }
        Texture2D canopy;
        byte[] crowns;
        bool changed;
        int span;
        Transform forest;
        int world=-1;
        int reservationEpoch;
        uint seed;
        int terrain;
        RenderParams nearParams,farParams;
        double east,north;
        float height;
        // The old diagonal cone is useful for the shadow casters around the
        // camera. Beyond them, reject crowns outside either screen dimension.
        public readonly struct PlantView
        {
            internal readonly Vector3 cone;
            readonly Vector3 axis,right,up;
            readonly Vector2 slope,pad;

            internal PlantView(Quaternion facing,float fov,float aspect) : this(facing,Sightlines.Full(fov,aspect).High) { }

            // Half extents of the view as tangents.
            internal PlantView(Quaternion facing,Vector2 reach,Vector3 casters=default)
            {
                float x=reach.x, y=reach.y;
                float diagonal=Mathf.Sqrt(1+x*x+y*y);
                axis=facing*Vector3.forward*diagonal;
                cone=casters==default ? axis : casters;
                right=facing*Vector3.right;
                up=facing*Vector3.up;
                slope=new(x/diagonal,y/diagonal);
                pad=new(Mathf.Sqrt(1+x*x),Mathf.Sqrt(1+y*y));
            }

            PlantView(Vector3 casters) : this() => cone=casters;

            // The same shadows, with crowns drawn only through a smaller window.
            internal PlantView Through(Quaternion facing,Vector2 reach) => new(facing,reach,cone);
            // The same shadows and no crowns at all.
            internal PlantView Casters() => new(cone);

            public bool Visible(Vector3 delta,float square,float margin,float shadowRangeSquared)
            {
                float bound=Vector3.Dot(delta,cone)+margin;
                if(bound<0 || bound*bound<square) return false;
                if(square<shadowRangeSquared) return true;
                if(axis==Vector3.zero) return false;
                float depth=Vector3.Dot(delta,axis);
                return Mathf.Abs(Vector3.Dot(delta,right))<=depth*slope.x+margin*pad.x &&
                    Mathf.Abs(Vector3.Dot(delta,up))<=depth*slope.y+margin*pad.y;
            }
        }
        PlantView view;
        // Nothing outside shows from a closed compartment, or lights it.
        bool shut;
        readonly Plane[] cavePlanes=new Plane[6];
        internal bool CullInTubes=true;
        internal bool BehindRock { get; private set; }

        public static float Moisture(double east,double north) =>
            Habitat.Rainfall(Point(east/Radius,north/Radius));

        public int Population(int species)
        {
            int total=0;
            foreach(var patch in layers[species].patches) total+=patch.count;
            return total;
        }

        public Habitat At(FloraTrunk tree)
        {
            if(!tree || tree.field!=this || !tree.isActiveAndEnabled)
                throw new ArgumentException("Expected an active trunk from this field.",nameof(tree));
            var layer=layers[0];
            int i=(int)Math.Floor(tree.x/(double)layer.rows),j=(int)Math.Floor(tree.z/(double)layer.rows);
            var patch=layer.At(i,j);
            for(int k=0;k<patch.count;k++)
            {
                ref var stem=ref patch.plants[k];
                if(Solid(in stem)!=tree) continue;
                double e=i*(double)layer.side+stem.root.x,b=j*(double)layer.side+stem.root.z;
                if(Ground(e,b,0,out var y,out var normal)) return Habitat.Sample(e,b,y,normal);
            }
            throw new InvalidOperationException("The trunk has no loaded support.");
        }

        void Initialise()
        {
            forest=new GameObject("Vegetation contacts").transform;
            InitialiseCanopy();
            InitialisePlants();
        }

        void InitialiseCanopy()
        {
            span=layers[0].width*layers[0].rows;
            treeSpan=StandWidth*layers[0].rows;
            crowns=new byte[treeSpan*treeSpan];
            kinds=new byte[crowns.Length];
            kindMap=new Texture2D(treeSpan,treeSpan,TextureFormat.R8,false,true) {
                name="Tree kinds",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Repeat
            };
            canopy=new Texture2D(treeSpan,treeSpan,TextureFormat.R8,false,true) {
                name="Tree sites",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Repeat
            };
            InitialiseLee();
            changed=true;
        }

        void InitialisePlants()
        {
            nearParams=new RenderParams(leaves){shadowCastingMode=ShadowCastingMode.On,receiveShadows=true,
                lightProbeUsage=LightProbeUsage.Off,layer=Scenery};
            farParams=nearParams;
            farParams.shadowCastingMode=ShadowCastingMode.Off;
            for(int i=0;i<batches.Length;i++) batches[i]=new Batch(i>=ArchModel*3?2:i>=FirstKeepnut*3?1:i>=KnotFirst*3?3:i>=LineCount*3?4:i>=BaseLines*3?0:i/(3*LinesPerSpecies),grazers);
            hooves=new(GrazerLimit,Allocator.Persistent);
            for(int i=0;i<layers.Length;i++)
            {
                // Trees share the global line numbers. Flowers and shrubs pack tightly after their hosts.
                int models=i switch { 0=>LineCount, 1=>LinesPerSpecies+Keepnut.Forms, 2=>LinesPerSpecies+1, 3=>LinesPerSpecies+Knotbloom.Forms, 4=>3, _=>LinesPerSpecies };
                layers[i].soil=soils[i]=new Soil(i,layers[i].patches.Length+(i is 0 or 1 or 3?1:0),layers[i].rows*layers[i].rows,models);
            }
        }

        void ResetSites()
        {
            ClearDrift();
            ClearTreeLitter();
            nutStands.Clear();
            reservationEpoch=LandingSite.ReservationEpoch;
            pressure.Reset();
            Array.Clear(crowns,0,crowns.Length);
            Array.Clear(kinds,0,kinds.Length);
            stands.Clear();
            Array.Clear(bulk,0,bulk.Length);
            bulkChanged=true;
            firstView=true;
            changed=true;
            foreach(var layer in layers)
                foreach(var patch in layer.patches) Release(patch);
            DisturbHeath(0,0,float.PositiveInfinity);
        }

        void ResetWorld()
        {
            ResetSites();
            Array.Clear(approaching,0,approaching.Length);
            PrewarmedMeshes=0;
            ClearLitterMeshes();
            ClearCards();
            foreach(var batch in cutWillows) batch?.ClearMesh();
            foreach(var mesh in willowStumps) if(mesh) Destroy(mesh);
            foreach(var mesh in willowLogs) if(mesh) Destroy(mesh);
            foreach(var batch in batches) batch.ClearMesh();
            foreach(var mesh in stems) if(mesh) Destroy(mesh);
            foreach(var mesh in rootedWillows) if(mesh) Destroy(mesh);
            Array.Clear(stems,0,stems.Length);
            Array.Clear(willowStumps,0,willowStumps.Length);
            Array.Clear(willowLogs,0,willowLogs.Length);
            Array.Clear(cutsReady,0,cutsReady.Length);
            Array.Clear(rootedWillows,0,rootedWillows.Length);
            Array.Clear(seedlings,0,seedlings.Length);
            foreach(var layer in layers) layer.settled=layer.bare=0;
            ClearBrooms();
            ClearBeds();
            ClearReeds();
            silverEast=double.NaN;
            ClearHeath();
            int rows=RowsForTrees(World);
            if(layers[0].rows!=rows)
            {
                // Release the old contacts above before replacing their storage.
                DisposeLee();
                Destroy(canopy);
                Destroy(kindMap);
                soils[0].Dispose();
                var trees=layers[0]=new Layer(0,TreeSide,rows,35,100);
                trees.soil=soils[0]=new Soil(0,trees.patches.Length+1,rows*rows,LineCount);
                InitialiseCanopy();
            }
            world=World;
            seed=Seed(world);
            terrain=ReliefMap.Revision;
            Array.Clear(bodies,0,bodies.Length);
            shreds.Clear();
            rolling=false;
            for(int i=0;i<BaseLines;i++)
                lines[i]=FloraLineage.FromSeed(world,seed,i/LinesPerSpecies,
                    i%LinesPerSpecies/FloraLineage.Populations,i%FloraLineage.Populations);
            for(int i=BaseLines;i<lines.Length;i++)
                lines[i]=lines[i%FloraLineage.Populations].AsTree(1+(i-BaseLines)/FloraLineage.Populations);
            MeasureMats();
            for(int i=0;i<basins.Length;i++)
            {
                basins[i]=Basin(lines[i*FloraLineage.Populations].VarietySeed);
            }
        }

        void Release(Patch patch)
        {
            for(int i=0;i<patch.count;i++) Retire(ref patch.plants[i]);
            patch.paintFlowers|=patch.flowers;
            patch.count=0;
            patch.x=int.MinValue;
        }

        FloraTrunk Solid(in Specimen plant) => plant.solid==0 ? null : trunks[plant.solid-1];

        void Retire(ref Specimen plant)
        {
            if(plant.solid==0) return;
            var trunk=Solid(in plant);
            if(trunk.stump) trunk.stump.gameObject.SetActive(false);
            trunk.gameObject.SetActive(false);
            unused.Push(plant.solid);
            plant.solid=0;
        }

        static float Draw(ref uint state)
        {
            state^=state<<13;
            state^=state>>17;
            state^=state<<5;
            return (state>>8)*(1f/16777216);
        }

        static Vector3 Basin(uint h) => new(h&1023,(h>>10)&1023,h>>20);

        static int FamilyPopulation(Vector3 point,Vector3 offset,float individual)
        {
            float basin=Noise(RotateBand(point)*.009f+offset);
            return basin+.16f*(individual-.5f)<.5f?0:1;
        }

        // Related stands span patch seams. Only their borders mix freely.
        int Line(int species,int variant,Vector3 point,float individual)
        {
            int family=species*FloraLineage.Varieties+variant;
            return Population(family,point,individual,basins[family]);
        }

        static int Population(int family,Vector3 point,float individual,Vector3 offset)
        {
            return family*FloraLineage.Populations+FamilyPopulation(point,offset,individual);
        }

        int Slot(int value) => (value%span+span)%span;

        // One byte per candidate in the same ring as the tree patches. Zero
        // requests the analytic fallback, one marks an empty or felled site,
        // two to four identify standing trees. Their size rides above that in
        // twentieths, for the shade they paint on the ground beyond the shadow
        // map. Upload only when the ring or a crown changes.
        void Record(Patch patch,bool loaded)
        {
            int n=layers[0].rows;
            int x=patch.x*n,z=patch.z*n;
            if(patch!=surveyPatch) Sail(patch,loaded);
            if(world==0)
            {
                // Keep the last live roots as they leave the collision ring.
                if(!loaded) return;
                CacheStand(patch);
            }
            int origin=TreeSlot(z)*treeSpan+TreeSlot(x);
            for(int row=0;row<n;row++)
            {
                int start=origin+row*treeSpan;
                Array.Fill(crowns,(byte)(loaded?1:0),start,n);
                Array.Clear(kinds,start,n);
            }
            if(loaded)
                for(int i=0;i<patch.count;i++)
                {
                    ref var tree=ref patch.plants[i];
                    if(tree.CrownScale<.025f || Fallen(patch,layers[0],tree.site)) continue;
                    int at=origin+tree.site%n+tree.site/n*treeSpan;
                    kinds[at]=(byte)lines[tree.line].TreeKind;
                    crowns[at]=(byte)(2+lines[tree.line].Variant+8*Mathf.Clamp(Mathf.RoundToInt(tree.CrownScale*20),1,31));
                }
            changed=true;
        }

        // Scouring and relief are independent. A raised bank can cancel a
        // second gouge in elevation without restoring the displaced plants.
        internal static bool Scoured(double x,double z)
        {
            return GroundLedger.Disturbed(x,z) || Struck(x,z);
        }

        // By a hull, which leaves nothing under the ground either.
        static bool Struck(double x,double z) => Struck(World,x,z);

        static bool Struck(int planet,double x,double z)
        {
            float amount=ImpactField.Intensity(planet,x,z);
            return amount>.02f || amount>0 && Mathf.Abs(ImpactField.Sample(planet,x,z))>.01f;
        }

        const float TreeBurial=.17f;
        float Burial(int species) =>
            world==2 && species is 1 or 2?0:
            species==0?TreeBurial:species==1?.068f:species==4?.020f:.032f;

        bool LostSupport(int x,int z,double east,double north)
        {
            if(!fallen.TryGetValue((world,seed,x,z),out var log)) return false;
            var shift=log.Displacement;
            return Scoured(east+shift.x,north+shift.z);
        }

        // The tree whose stem or rooted stump comes closest to a body of this reach, from the
        // record of the forest. Trunks are solid only near a player, and whoever
        // walks further out has to go round them as well.
        public bool Stem(double x,double z,float reach,out double stemX,out double stemZ,float girth=.5f)
        {
            stemX=stemZ=0;
            float nearest=float.PositiveInfinity;
            var layer=layers[0];
            float edge=reach+girth*1.8f*MaxTrunkRatio; // Up to 1.34 * 1.14 * 1.16 in woodland.
            int west=(int)Math.Floor((x-edge)/layer.side), right=(int)Math.Floor((x+edge)/layer.side);
            int south=(int)Math.Floor((z-edge)/layer.side), top=(int)Math.Floor((z+edge)/layer.side);
            for(int j=south;j<=top;j++)
            for(int i=west;i<=right;i++)
            {
                var patch=layer.At(i,j);
                if(patch.x!=i || patch.z!=j) continue;
                for(int k=0;k<patch.count;k++)
                {
                    ref readonly var tree=ref patch.plants[k];
                    double tx=i*(double)layer.side+tree.root.x, tz=j*(double)layer.side+tree.root.z;
                    float gap=(float)Math.Sqrt((tx-x)*(tx-x)+(tz-z)*(tz-z))-girth*tree.scale*(lines[tree.line].Tree.Trunk/.5f);
                    if(gap>=reach || gap>=nearest || world!=0 && Fallen(patch,layer,tree.site)) continue;
                    nearest=gap;
                    (stemX,stemZ)=(tx,tz);
                }
            }
            return nearest<reach;
        }

        bool Fallen(Patch patch,Layer layer,int site) => fallen.Count!=0 &&
            fallen.ContainsKey((world,seed,patch.x*layer.rows+site%layer.rows,patch.z*layer.rows+site/layer.rows));

        readonly List<GroundStroke> strokes=new();

        // A crash can register multiple cuts in one physics sweep. Flag
        // touched patches here, and retire their colliders only after the
        // sweep, when the terrain has published its replacement surface.
        void Impact(int planet,double x,double z,float radius)
        {
            // The tiles of a rut are told again when they stand.
            if(world!=planet || ImpactField.Slumping || ImpactField.Trailing) return;
            Tremor.Feel(x,z,radius+9,true);
            // Published radii include the full run behind the ship. Narrow a
            // surface furrow to its banks, keeping the full notice for digs,
            // replacement strokes and ambiguous hits at the same point.
            if(float.IsFinite(radius) && planet==World)
            {
                ImpactField.Gather(x,z,strokes);
                GroundStroke? hit=null;
                foreach(var stroke in strokes)
                {
                    if(stroke.east!=x || stroke.north!=z || stroke.Extent!=radius) continue;
                    if(hit.HasValue || stroke.op!=GroundStroke.Op.Furrow) { hit=null; break; }
                    hit=stroke;
                }
                if(hit is GroundStroke rut && !GroundLedger.Opened(planet,x,z,radius))
                {
                    // Same capsule bounds as GroundStroke.Rasterize.
                    var half=rut.axis*(rut.length*.5f);
                    Disturb(x-half.x,z-half.y,rut.radius+rut.reach,false,new Vector2(Mathf.Abs(half.x),Mathf.Abs(half.y)));
                    return;
                }
            }
            Disturb(x,z,radius,false);
        }

        void Disturb(double x,double z,float radius,bool refill,Vector2 run=default)
        {
            if(driftCave!=null && math.distance(driftCave.tube.Local(x,0,z).xz,driftCave.tube.hole.xz)<=radius+run.magnitude+25) ClearDrift();
            DisturbHeath(x,z,radius+run.magnitude);
            DisturbLitter(x,z,radius+run.magnitude);
            DisturbStands(x,z,radius+run.magnitude);
            for(int species=refill?1:0;species<layers.Length;species++)
            {
                var layer=layers[species];
                // A fallen tree can rest away from its root. Low plants
                // follow the vertices of the one metre ImpactPatch triangles.
                float half=layer.side*.5f;
                var reach=run+Vector2.one*(radius+(species==0?Mathf.Max(16,MaxCrownReach):1.5f));
                if(species==1) DisturbNuts(x,z,reach);
                foreach(var patch in layer.patches)
                {
                    if(patch.x==int.MinValue) continue;
                    if(float.IsPositiveInfinity(radius))
                    {
                        if(species==0) Record(patch,false);
                        Release(patch);
                        continue;
                    }
                    double dx=x-(patch.x+.5)*layer.side;
                    if(Math.Abs(dx)>half+reach.x) continue;
                    double dz=Math.IEEERemainder(z-(patch.z+.5)*layer.side,2*Math.PI*Radius);
                    if(Math.Abs(dz)>half+reach.y) continue;
                    if(refill) { patch.refill=true; continue; }
                    // Several skids may publish before the next Stream.
                    var centre=new Vector2((float)dx+half,(float)dz+half);
                    patch.dirtyMin=patch.disturbed?Vector2.Min(patch.dirtyMin,centre-reach):centre-reach;
                    patch.dirtyMax=patch.disturbed?Vector2.Max(patch.dirtyMax,centre+reach):centre+reach;
                    patch.disturbed=true;
                }
            }
        }

        // Only installed plates count. A tuft has several spreading tillers
        // and a mat has runners. Let both grow shorter as they reach steel,
        // leaving room for the outer shoots to bend in a gust.
        internal static float RimScale(int world,double east,double north,int species,float scale)
        {
            if(species<2 || Homes.Ledger==null) return scale;
            var sites=Homes.Ledger.Sites;
            float reach=species switch { 2=>1.1f, 3=>.65f, _=>.5f };
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                if(site.Anchor.World!=world || site.Pads.Count==0 || Math.Abs(east-site.Anchor.East)>140) continue;
                float gap=site.Paved(site.Local(east,north));
                scale=Mathf.Min(scale,Mathf.Max(0,gap-.02f)/reach);
            }
            return scale;
        }

        // A saved or remote pad can arrive whole. When it comes up, sow
        // low cover again from the same seeds and browsing records as a load.
        internal void Paving(HomeSite site,Vector3 centre,bool lifted)
        {
            if(site.Anchor.World!=world) return;
            site.Plan(centre,out double x,out double z);
            Disturb(x,z,PadWork.Half*Mathf.Sqrt(2)+.5f,lifted);
        }

        void Reground(Patch patch,Layer layer,int species)
        {
            patch.paintFlowers|=patch.flowers;
            patch.disturbed=false;
            int prior=patch.count;
            for(int i=prior-1;i>=0;i--)
            {
                ref var plant=ref patch.plants[i];
                if(plant.root.x<patch.dirtyMin.x || plant.root.x>patch.dirtyMax.x ||
                    plant.root.z<patch.dirtyMin.y || plant.root.z>patch.dirtyMax.y) continue;
                double x=patch.x*(double)layer.side+plant.root.x,z=patch.z*(double)layer.side+plant.root.z;
                bool gone=Scoured(x,z) || Homes.Overgrown(world,x,z,species);
                // Fresh soil covers low plants. They go once they are out of sight.
                if(gone && species!=0 && plant.cover<1 && Covered(x,z,plant.ground) && !Homes.Overgrown(world,x,z,species))
                {
                    plant.buried=plant.doomed=true;
                    patch.covering=true;
                    continue;
                }
                // In an opened square the turf that is left has not moved.
                if(!gone && (species==0 || !GroundLedger.Open(x,z)) && TryFloor(x,z,out var floor))
                {
                    if(species==0)
                    {
                        int n=layer.rows;
                        gone=plant.line>=BaseLines && Crowded(lines[plant.line].Tree,x,z,plant.adultScale)
                            || LostSupport(patch.x*n+plant.site%n,patch.z*n+plant.site/n,x,z)
                            || !RootZone(x,z,floor,plant.scale);
                    }
                    plant.ground=floor;
                    float limit=RimScale(world,x,z,species,plant.adultScale);
                    if(limit<plant.adultScale)
                    {
                        plant.adultScale=limit;
                        Resize(ref plant,species);
                    }
                    else Seat(ref plant,species);
                }
                if(!gone) continue;
                Retire(ref plant);
                plant=patch.plants[--patch.count];
                patch.plants[patch.count]=default;
            }
            if(species==0 && prior!=patch.count) Record(patch,true);
            if((species is 2 or 3 || world==2 && species==1) && prior!=patch.count) RestoreBrowse(patch,species);
            Measure(patch);
        }

        const float TreeRockClearance=.54f;

        static bool Ground(double x,double z,int species,out float y,out Vector3 normal)
        {
            bool lichen=World==2 && species==2;
            return RootBed(x,z,species,lichen,-1,out y,out normal) &&
                !OverlapsRock(x,z,species==0?TreeRockClearance:lichen?Raintripe.Reach:.16f) &&
                (World!=0 || species!=3 || !OverlapsLooseStone(x,z,.16f));
        }

        static bool RootBed(double x,double z,int species,bool lichen,int survey,out float y,out Vector3 normal) =>
            CachedFloor(x,z,out y,out normal,survey) && y>=-.03f &&
            normal.y>(species==0?.92f:species==4 || lichen?.53f:.73f);

        // Negative survey uses the published triangle. The listener samples
        // the same split by world, without consulting any scene probes.
        static bool FloorAt(int survey,double x,double z,out float y)
        {
            if(survey<0) return TryFloor(x,z,out y);
            bool land=OceanWorld.TryLand(survey,x,z,out float deck,out _);
            y=deck+LandingGear.Feet[0].y;
            return land;
        }

        static bool CachedFloor(double x,double z,out float y,out Vector3 normal,int survey=-1)
        {
            // One-sided samples stay inside the same published terrain
            // cell, even if its neighbour has not finished streaming.
            normal=Vector3.up;
            float X=x/Spacing-Math.Floor(x/Spacing)<.5?.2f:-.2f;
            float Z=z/Spacing-Math.Floor(z/Spacing)<.5?.2f:-.2f;
            if(!FloorAt(survey,x,z,out y) || !FloorAt(survey,x+X,z,out float along) ||
                !FloorAt(survey,x,z+Z,out float across)) return false;
            normal=new Vector3((y-along)/X,1,(y-across)/Z).normalized;
            return true;
        }

        // A flat cap between cliff faces cannot support a mature tree.
        // Probe across the drip line once when the patch grows.
        static bool RootZone(double east,double north,float bed,float scale,int survey=-1)
        {
            int planet=survey<0?World:survey;
            float reach=Mathf.Clamp(3.4f*scale,2.8f,4);
            int deep=0;
            bool bank=false;
            float hollow=0;
            for(int i=-1;i<=1;i++)
            for(int j=-1;j<=1;j++)
            {
                if(i==0 && j==0) continue;
                float step=i*j==0?reach:reach*.70710678f;
                double x=east+i*step,z=north+j*step;
                if(!CachedFloor(x,z,out float y,out var normal,survey) || ImpactField.Intensity(planet,x,z)>.25f ||
                    Mathf.Abs(y-bed)>.40f*reach || normal.y<.90f) return false;
                var pocket=Habitat.Sample(planet,x,z,y,normal);
                if(!pocket.Suitable(3) || pocket.Rock>.60f) return false;
                // Accept a continuous damp bank up to the planting grade,
                // never a lip over a drop. Keep all eight support probes.
                if(Mathf.Abs(y-bed)>.28f*reach)
                {
                    if(!Habitat.SlopeBands(planet) || Mathf.Abs(y-bed)>reach*pocket.BankGrade) return false;
                    bank=true;
                }
                if(pocket.Suitable(0)) deep++;
                hollow+=y-bed;
            }
            // Reject even a shallow convex crest. Lumen's weak gravity
            // makes a wind-blown root pad the first thing to let go.
            return deep>=6 && (!bank || hollow>=0) && (planet!=2 || hollow>.08f);
        }

        // Match the rendered 4 m triangle as well as the exact planting
        // point. A thin soil pocket can disappear between coarse vertices.
        // The stream waits for an 8 m margin, including the normal samples.
        static bool VertexCover(int survey,double x,double z,out Vector4 cover)
        {
            cover=default;
            if(!FloorAt(survey,x,z,out var y) || !FloorAt(survey,x-Spacing,z,out var left) ||
                !FloorAt(survey,x+Spacing,z,out var right) || !FloorAt(survey,x,z-Spacing,out var back) ||
                !FloorAt(survey,x,z+Spacing,out var front)) return false;
            var normal=new Vector3(left-right,2*Spacing,back-front).normalized;
            cover=Habitat.Sample(survey<0?World:survey,x,z,y,normal).Cover;
            return true;
        }

        static bool VisibleRoot(double east,double north,bool lichen=false,int survey=-1)
        {
            double x=Math.Floor(east/Spacing)*Spacing,z=Math.Floor(north/Spacing)*Spacing;
            float u=(float)((east-x)/Spacing),v=(float)((north-z)/Spacing);
            bool upper=u+v>1;
            int corner=upper?Spacing:0;
            if(!VertexCover(survey,x+corner,z+corner,out var a) ||
               !VertexCover(survey,x+Spacing,z,out var b) || !VertexCover(survey,x,z+Spacing,out var c)) return false;
            var cover=upper ? a*(u+v-1)+b*(1-v)+c*(1-u) : a*(1-u-v)+b*u+c*v;
            return lichen ? cover.y>=.53f && cover.x<.18f : Habitat.Rootable(cover);
        }

        static uint RootOffset(int planet,int species,int i,int j,int site,int n,float spacing,
            out uint state,out float u,out float v)
        {
            int col=site%n,row=site/n;
            state=SiteSeed(planet,i*n+col,j*n+row)^unchecked(0xa341316cu*(uint)(species+1));
            if(state==0) state=1;
            uint lineage=state;
            u=spacing*(col+.1f+.8f*Draw(ref state));
            v=spacing*(row+.1f+.8f*Draw(ref state));
            return lineage;
        }

        readonly HearthRange[] hearths=new HearthRange[4];
        readonly List<Lode> lodes=new();
        static float Hash01(uint state) => (state*2654435769u>>8)*(1f/16777216);

        internal static bool ThawfoldBed(float moisture,float high,float low) =>
            moisture>=.61f && high>0 && low<0;

        // Water collects between opposing banks. Require a lower outlet along
        // the trough so an isolated puddle cannot seed a run of fans.
        internal static bool Channel(double x,double z,float y,out bool north)
        {
            north=false;
            if(!TryGround(x-4,z,out float w) || !TryGround(x+4,z,out float e) ||
               !TryGround(x,z-4,out float s) || !TryGround(x,z+4,out float n)) return false;
            north=Mathf.Min(w,e)>y+.025f && Mathf.Min(s,n)<y;
            return north || Mathf.Min(s,n)>y+.025f && Mathf.Min(w,e)<y;
        }

        // A channel spans both banks. Only runners lower than the soil
        // half a metre to either side follow the bottom of the trough.
        static bool ChannelBottom(double x,double z,float y,bool north)
        {
            double dx=north?.55:0,dz=north?0:.55;
            return TryGround(x-dx,z-dz,out float left) && TryGround(x+dx,z+dz,out float right) &&
                y<Mathf.Min(left,right);
        }

        // A steep bank can fail Channel at the root. Look half a terrain
        // cell downhill for the same trough, along either possible cross slope.
        static bool ChannelBank(double x,double z,float y,Vector3 normal)
        {
            double e=x+Mathf.Sign(normal.x)*2,n=z+Mathf.Sign(normal.z)*2;
            return (TryGround(e,z,out float h) && h<y && Channel(e,z,h,out bool north) && north) ||
                (TryGround(x,n,out h) && h<y && Channel(x,n,h,out north) && !north);
        }

        // Test even unoccupied tree cells. A crown can grow or fall and
        // patches load in different orders on a guest. Neither moves a shrub.
        internal static bool KeepnutClearOfTrees(double east,double north)
        {
            int rows=RowsForTrees(0);
            float spacing=TreeSide/(float)rows;
            const double radius=4.5;
            int Cell(double metres) => (int)Math.Floor(metres*rows/TreeSide);
            int right=Cell(east+radius),top=Cell(north+radius);
            for(int z=Cell(north-radius);z<=top;z++)
            for(int x=Cell(east-radius);x<=right;x++)
            {
                int i=(int)Math.Floor(x/(double)rows),j=(int)Math.Floor(z/(double)rows);
                int site=(z-j*rows)*rows+x-i*rows;
                uint family=RootOffset(0,0,i,j,site,rows,spacing,out _,out float u,out float v);
                double e=i*(double)TreeSide+u,b=j*(double)TreeSide+v;
                if(rows!=TreeRows && !InGrove(e,b,family,out _)) continue;
                double dx=e-east,dz=b-north;
                if(dx*dx+dz*dz<radius*radius) return false;
            }
            return true;
        }

        static bool OnTubeApproach(in LavaTube tube,double east,double north,float scale)
        {
            // Follow the straight first rings out onto the slope. Keep the
            // outer leaflets of a mature Rainfern off the three metre path.
            var p=tube.Local(east,tube.floor,north).xz;
            var way=math.normalize(tube.rings[1].at.xz-tube.rings[0].at.xz);
            float along=Mathf.Clamp(math.dot(p,way),-11,2);
            float clearance=1.5f+Mathf.Max(1,1.4f*scale);
            return math.lengthsq(p-way*along)<clearance*clearance;
        }

        // Wild sedge can send runners onto damp gravel that still supports
        // groundcover. A transplanted plug needs established turf.
        static bool WildSite(int world,int species,in Habitat habitat)
        {
            // Marsh turf can tolerate flooding, but leave river shallows to Pipereed.
            if(species==3 && habitat.Clearance<0 && RiverTree(world)) return false;
            return habitat.Suitable(species) || species==3 && Highland(world) &&
                habitat.Suitable(2) && (habitat.Rock>.42f && habitat.Grass>.012f && habitat.Moisture>.60f ||
                    ReliefMap.Revision>=2 && habitat.Grass>.045f && habitat.Moisture>.52f && habitat.Rock<.58f);
        }

        static bool GrassPocket(int world,Vector3 point,in Habitat habitat,uint lineageSite,uint state,
            bool meadow,bool flowers,ref float scale,out bool bloom)
        {
            bloom=false;
            // Sedge spreads through damp pockets. A few short tillers
            // precede the closed stand. Both scales follow the sphere
            // across patch seams and survive every camera or origin shift.
            float band=Noise(RotateBand(point)*.27f);
            float pocket=.54f*band+.46f*Noise(point*.93f)
                +.18f*(habitat.Grass-.8f)+.20f*(habitat.Moisture-.64f);
            // Damp hollows and the sheltered fringe keep short runners alive
            // between clumps. Leave the flowering cores on their original sites.
            float runners=0;
            bool crowded=false;
            if(meadow && ReliefMap.Revision>=2)
            {
                float canopy=habitat.StandingCanopy;
                float shelter=Mathf.Max(habitat.Fringe,4*canopy*(1-canopy));
                float damp=Mathf.InverseLerp(.48f,.65f,habitat.Moisture+.08f*shelter);
                runners=.24f*damp*Mathf.InverseLerp(.65f,.28f,habitat.Rock);
                // Tree roots crowd out sedge in the troughs of the broader
                // band. Use potential cover so streaming never moves a gap.
                float competition=damp*Mathf.Max(shelter,canopy)*Mathf.InverseLerp(.54f,.36f,band);
                crowded=competition>Mathf.InverseLerp(.28f,.61f,pocket);
            }
            // Only the denser fingers reach past the turf. Keep flowers
            // inside the stand and taper the blades as soil runs out.
            if(meadow && !habitat.Suitable(3))
            {
                if(OceanWorld.Hash(lineageSite)>=Mathf.InverseLerp(.43f-runners,.56f,pocket)) return false;
                if(crowded) return false;
                scale*=Mathf.Lerp(.32f,.58f,Mathf.InverseLerp(.80f,.48f,habitat.Rock));
                return true;
            }
            // Wet soil lets runners survive between clumps. Only the pocket
            // sets their size, so the margins stay low even in fertile meadow.
            float spread=0;
            if(meadow && ReliefMap.Revision>=2 && habitat.Moisture>.80f && habitat.Soil>.4f &&
                habitat.BiomeName=="Meadow" && habitat.Abundance(0)<.30f)
            {
                float wet=Mathf.InverseLerp(.80f,.87f,habitat.Moisture);
                spread=.24f*wet;
            }
            spread=Mathf.Max(spread,runners);
            if(meadow && OceanWorld.Hash(lineageSite)>=Mathf.InverseLerp(.40f-spread,.61f,pocket)) return false;
            bloom=flowers && Knotbloom.Site(world,habitat.BiomeName,
                habitat.Zone.Celsius,habitat.Soil,habitat.Abundance(0),pocket,lineageSite);
            if(!bloom && flowers && meadow) bloom=Knotbloom.TableSite(habitat,point,lineageSite);
            if(bloom) scale=.84f+.32f*Hash01(state);
            else if(meadow)
            {
                if(crowded) return false;
                scale*=Mathf.Lerp(.37f,1,Mathf.InverseLerp(.40f,.73f,pocket));
            }
            return true;
        }

        // The lit side of a wood and soil caught between outcrops support
        // taller clumps. Let the low mat run farther down the same seams.
        // Use potential shade so streaming a crown cannot move a root.
        static float BrushEdge(in Habitat h)
        {
            float wood=Mathf.Max(h.Fringe,4*h.StandingCanopy*(1-h.StandingCanopy));
            float ledge=Mathf.InverseLerp(.08f,.42f,h.Rock)*(.55f+.45f*h.Cracks);
            return Mathf.Max(wood,ledge);
        }

        static float BrushCover(double east,double north,int species,in Habitat h,float chance)
        {
            if(chance<=0 || h.Clearance<=2.4f) return chance;
            float edge=BrushEdge(h);
            float influence=Mathf.Max(edge,h.StandingCanopy);
            if(influence<=0) return chance;
            // Share winding breaks between all three layers across patch borders.
            float seam=Noise(RotateBand(Point(east/Radius,north/Radius))*.11f);
            float shelter=Mathf.InverseLerp(.48f,.18f,h.Wind)*Mathf.InverseLerp(.47f,.75f,h.Moisture);
            float pocket=seam+.14f*edge*shelter-.08f*h.StandingCanopy;
            float fill=species==1 ? Mathf.InverseLerp(.44f,.61f,pocket) :
                Mathf.InverseLerp(.36f,.53f,pocket);
            // Sedge can still root in breaks between the ferns. Keep the
            // smaller damp pockets within them, fading out on poor turf.
            if(species==3)
                fill=Mathf.Max(fill,.34f*Mathf.InverseLerp(.19f,.55f,h.Grass));
            float gain=species==1 ? 1.35f : species==2 ? .55f : 0;
            return chance*Mathf.Lerp(1,fill*(1+gain*edge*shelter),influence);
        }

        static bool Recruit(int world,int species,double e,double b,float y,Vector3 normal,uint state,
            List<Lode> lodes,bool nuts,out Habitat habitat,out int variant,out float poison,out bool vacant)
        {
            habitat=default;
            variant=0;
            vacant=false;
            // Metal in the soil keeps most plants off the line of a vein.
            poison=lodes.Count>0?Strata.Outcrop(e,b,y,lodes,clearRim:world==0 && species is >=1 and <=3):0;
            if(poison>.12f+.8f*Hash01(state)) return false;
            // Every storm turns over the black sand at its own line. On a flat coast it
            // reaches far inland, and a herd that lives there needs what is left.
            if(y<3 && Strata.Sand(world,e,b,y)>.35f+.9f*Hash01(state)) return false;
            // Thin viable sites with an independent stream so the surviving
            // plants keep the same scale, yaw and family at every detail level.
            habitat=Habitat.Sample(world,e,b,y,normal);
            variant=species==4?habitat.ColonySize-1:habitat.Variety;
            if(species==4 ? variant<0 : !WildSite(world,species,habitat)) return false;
            if(species<4)
            {
                uint selection=state^0x9e3779b9u;
                float chance=habitat.Abundance(species);
                // Keep the meadow open away from the sheltered wood edge.
                if(species==0 && RowsForTrees(world)!=TreeRows)
                    chance*=Mathf.Lerp(.5f,1,Mathf.InverseLerp(.12f,.43f,habitat.Wooded));
                else if(world==0 && ReliefMap.SurfaceRevision==4 && species>0)
                {
                    chance=BankCover(e,b,species,habitat,chance);
                    chance=BrushCover(e,b,species,habitat,chance);
                }
                if(species<=2 && Habitat.SlopeBands(world))
                {
                    chance=Mathf.Lerp(chance,1,.65f*habitat.SlopeRecruitment(species));
                    if(species==0 && ReliefShelf.TrySample(world,e,b,normal,habitat,out var shelf))
                    {
                        if(shelf.Form is ReliefShelf.Shape.SheerFace or ReliefShelf.Shape.Rubble) return false;
                        chance=ShelfTrees(e,b,habitat,shelf,chance);
                    }
                }
                vacant=Draw(ref selection)>chance;
                if(vacant && !nuts) return false;
            }
            return true;
        }

        static float Stature(int world,int species,in Habitat habitat,float growth,float poison,bool lichen,ref uint state)
        {
            float vigour=species==4?habitat.Cracks:habitat.Soil;
            float scale=(.62f+.72f*Draw(ref state))*(.76f+.38f*vigour)*(.59f+.41f*growth);
            // What does live there stays small.
            if(lichen) scale=(habitat.Zone.Celsius< -7?.34f:.96f+.2f*vigour)*(1-.55f*poison);
            else if(world==2 && species==0) scale=Wickwood.Stature(habitat.Zone.Celsius);
            else scale*=habitat.Stature(species)*(1-.55f*poison);
            if(species==0 && Habitat.SlopeBands(world))
                scale*=Mathf.Lerp(1,.58f,Mathf.InverseLerp(.26f,.47f,habitat.Wind));
            return scale;
        }

        // Ground probes touch streamed triangles and stones on the main thread.
        // Once gathered, each wild site can read the same lodes and climate
        // independently. Join before publishing any plants, in original site order.
        struct WildRoot
        {
            public double east,north;
            public float y,poison;
            public Vector3 normal;
            public uint state;
            public Habitat habitat;
            public int variant;
            public bool accepted;
        }

        readonly WildRoot[] wildRoots=new WildRoot[GrassRows*GrassRows];
        static readonly System.Threading.Tasks.ParallelOptions rootWorkers=new() { MaxDegreeOfParallelism=4 };

        void SurveyGrass(int i,int j,double x,double z,float spacing)
        {
            for(int a=0;a<wildRoots.Length;a++)
            {
                ref var root=ref wildRoots[a];
                RootOffset(0,3,i,j,a,GrassRows,spacing,out root.state,out float u,out float v);
                double e=root.east=x+u,b=root.north=z+v;
                root.accepted=!Scoured(e,b) && Ground(e,b,3,out root.y,out root.normal);
            }
            System.Threading.Tasks.Parallel.For(0,GrassRows,rootWorkers,SurveyRow);
        }

        void SurveyRow(int row)
        {
            for(int a=row*GrassRows;a<(row+1)*GrassRows;a++)
            {
                ref var root=ref wildRoots[a];
                if(root.accepted)
                    root.accepted=Recruit(0,3,root.east,root.north,root.y,root.normal,root.state,lodes,false,
                        out root.habitat,out root.variant,out root.poison,out _);
            }
        }

        void Grow(Patch patch,int i,int j,int species,Layer layer,int only=-1,NutStand census=null)
        {
            bool lichen=world==2 && species==2;
            bool meadow=Meadow(species);
            bool flowers=MeadowPair.Arrived && world==0 && species==3;
            bool fern=species==1 && Highland(world);
            bool nuts=fern && world==0 && KeepnutPair.Arrived;
            patch.nutYear=nuts?NutYear:0;
            patch.margin?.Clear();
            var stand=nuts && census==null?Nuts(i,j,patch.nutYear):null;
            int n=layer.rows;
            float spacing=layer.side/(float)n;
            double x=i*(double)layer.side,z=j*(double)layer.side;
            // A 32 m shrub patch fits exactly inside one 640 m lava square.
            var cave=fern?LavaTubes.Of(world,x,z):null;
            patch.x=i;
            patch.z=j;
            patch.count=0;
            patch.recovering=false;
            patch.refill=patch.disturbed=patch.covering=false;
            if(lichen) patch.rain=patch.melt=default;
            if(world==2 && species==0) patch.wick=default;
            bool cushion=world==2 && species==1;
            if(world==2 && species<=1) HearthRange.Protect(x,z,hearths);
            patch.paintFlowers|=patch.flowers;
            patch.shy=patch.flowers=false;
            Strata.Gather(world,x+layer.side*.5,z+layer.side*.5,layer.side*.75f,lodes);
            // Editor water probes can depend on a temporary survey origin.
            bool surveyed=world==0 && species==3 && only<0 && meadow && terrain is 2 or 4 && !Application.isEditor;
            int survey=patch==surveyPatch?world:-1;
            bool groveTrees=species==0 && n!=TreeRows;
            if(surveyed) SurveyGrass(i,j,x,z,spacing);
            for(int a=Mathf.Max(0,only);a<(only<0?n*n:only+1);a++)
            {
                int row=a/n,col=a%n;
                uint lineageSite=RootOffset(world,species,i,j,a,n,spacing,out uint state,out float u,out float v);
                double e=x+u,b=z+v;
                float grove=1;
                if(groveTrees && !InGrove(e,b,lineageSite,out grove)) continue;
                if(world==0 && species==1 && shrubBeds.Count!=0)
                {
                    var site=(i,j,a+CrewPlants.Change.ShrubTag);
                    if(census!=null ? shrubBeds.ContainsKey(site) || sedges.ContainsKey(site) :
                        SedgeSite(patch,a,u,v,e,b,true)) continue;
                }
                if(world==0 && species==3 && sedgeBeds.Count!=0 && SedgeSite(patch,a,u,v,e,b)) continue;
                if(world==2 && species==3 && game?.Fauna?.Hearths?.Worn(e,b)==true) continue;
                float growth=Habitat.Regrowth(e,b,species);
                if(growth<=.09f) continue;
                float y,poison;
                Vector3 normal;
                Habitat habitat;
                int variant;
                bool vacant=false;
                if(surveyed)
                {
                    ref readonly var root=ref wildRoots[a];
                    if(!root.accepted) continue;
                    y=root.y;
                    normal=root.normal;
                    habitat=root.habitat;
                    variant=root.variant;
                    poison=root.poison;
                }
                else
                {
                    if(Scoured(e,b)) continue;
                    // Tree spacing depends only on seed positions. Skip the terrain
                    // and habitat probes for sites the Keepnut census cannot use.
                    if(census!=null && !KeepnutClearOfTrees(e,b)) continue;
                    if(survey>=0 ? !RootBed(e,b,species,false,survey,out y,out normal) :
                        census!=null ? !NutGround(e,b,out y,out normal) : !Ground(e,b,species,out y,out normal)) continue;
                    if(!Recruit(world,species,e,b,y,normal,state,lodes,nuts,out habitat,out variant,out poison,out vacant))
                    {
                        if(species==2 && world==0 && ReliefMap.SurfaceRevision==4 && habitat.Clearance<0)
                            BankReed(patch,e,b,u,v,habitat,state);
                        continue;
                    }
                }
                float runner=1;
                if(Matted(world,species))
                {
                    // The old root had to take as well, so mats never add a plant.
                    MatRoot(i,j,ref u,ref v,out float edge);
                    e=x+u;
                    b=z+v;
                    growth=Habitat.Regrowth(e,b,species);
                    if(growth<=.09f || Scoured(e,b) || !Ground(e,b,species,out y,out normal) ||
                        !Recruit(world,species,e,b,y,normal,state,lodes,nuts,out habitat,out variant,out poison,out vacant)) continue;
                    runner=Mathf.Lerp(1.3f,.75f,edge*edge);
                }
                if(species==0 && !groveTrees && !VisibleRoot(e,b,survey:survey)) continue;
                // The two millimetre sheet needs one unbroken rock face.
                // Across a crease, a tangent plane could hang in midair.
                if(lichen && (!Raintripe.Seated(e,b) || !VisibleRoot(e,b,true))) continue;
                var point=Point(e/Radius,b/Radius);
                float scale=Stature(world,species,in habitat,growth,poison,lichen,ref state);
                scale*=runner;
                bool bloom=false;
                if(meadow || flowers)
                {
                    if(!GrassPocket(world,point,habitat,lineageSite,state,meadow,flowers,ref scale,out bloom)) continue;
                }
                else if(fern && habitat.Region.Meadow>0)
                {
                    // A thicket spans several four metre root cells. Damp, sheltered
                    // ground extends its margin, where the fronds stay short.
                    float open=Mathf.InverseLerp(0,.55f,habitat.Region.Meadow);
                    if(world==0 && ReliefMap.SurfaceRevision==4 && habitat.Clearance>2.4f)
                        open*=1-BrushEdge(habitat);
                    float pocket=Noise(RotateBand(point)*.11f)
                        +.24f*(habitat.Moisture-.62f)-.18f*(habitat.Wind-.25f);
                    float density=Mathf.InverseLerp(.43f,.61f,pocket);
                    vacant|=OceanWorld.Hash(lineageSite)<open*(1-density);
                    if(vacant && !nuts) continue;
                    scale*=Mathf.Lerp(1,.35f,open*(1-Mathf.InverseLerp(.43f,.78f,pocket)));
                }
                if(species==0 && !groveTrees && (!RootZone(e,b,y,scale,survey) || LostSupport(i*n+col,j*n+row,e,b))) continue;
                if(cushion)
                {
                    // Keep the whole crown inside its own four metre seed cell.
                    float space=Mathf.Min(spacing*.5f-Mathf.Abs(u-(col+.5f)*spacing),
                        spacing*.5f-Mathf.Abs(v-(row+.5f)*spacing));
                    scale=Mathf.Min(.15f+1.10f*Draw(ref state),space-.04f);
                    if(WickNeighbour(e,b,scale)) continue;
                }
                if(world==2 && species<=1)
                {
                    if(Reserved(hearths,e,b,cushion?scale:WickRoom) || cushion && !Stovecushion.Seated(e,b,y,normal,scale)) continue;
                }
                float lean=species==0?.12f:species==4 || lichen || cushion?1:.78f;
                var tilt=Quaternion.FromToRotation(Vector3.up,Vector3.Lerp(Vector3.up,normal,lean));
                float yaw=360*Draw(ref state);
                int line=species==4?LineCount+variant:Line(species,variant,point,Draw(ref state));
                if(groveTrees)
                {
                    // Reject the wood edge before sampling three triangle vertices
                    // and eight support points. Saved logs still need their site.
                    if(!WoodEdge(point,in habitat,in lines[line],lineageSite)
                        && !Fallen(patch,layer,a)) continue;
                    if(!VisibleRoot(e,b,survey:survey) || !RootZone(e,b,y,scale,survey) || LostSupport(i*n+col,j*n+row,e,b)) continue;
                    if(grove<1) scale*=GroveScale(grove);
                }
                if(species==0 && world==0 && ReliefMap.Revision>=2)
                {
                    int kind=TreeKindAt(in habitat,i*n+col,j*n+row,n,e,b);
                    if(kind!=0)
                    {
                        if(Crowded(FloraGeometry.Trees[kind],e,b,scale)) continue;
                        line=BaseLines+(kind-1)*FloraLineage.Populations+line%FloraLineage.Populations;
                    }
                }
                bool bank=false;
                if(world==2 && species==3)
                {
                    // Reserve the second fen population for runner sites. Use
                    // a fixed climate cycle even when streaming in at night.
                    int fen=species*LinesPerSpecies+2*FloraLineage.Populations;
                    if(line==fen+1) line=fen;
                    if(habitat.Moisture>=.61f)
                    {
                        bool channel=Channel(e,b,y,out bool north);
                        if(channel || ChannelBank(e,b,y,normal))
                        {
                            var cycle=WorldClimate.DayAt(world,e/Radius,b/Radius,y,0);
                            if(ThawfoldBed(habitat.Moisture,cycle.High,cycle.Low))
                            {
                                if(channel && ChannelBottom(e,b,y,north)) line=fen+1;
                                else bank=true;
                            }
                        }
                    }
                }
                byte shrub=0;
                var address=(i,j,a);
                if(census!=null)
                {
                    if(!Keepnut.Edge(habitat.Soil,habitat.Zone.Celsius,habitat.Fringe)) continue;
                    if(vacant)
                    {
                        if(cave!=null && OnTubeApproach(in cave.tube,e,b,1.12f)) continue;
                        census.gaps.Add(address);
                    }
                    else if(Keepnut.Site(world,habitat.Soil,habitat.Zone.Celsius,habitat.Fringe,lineageSite))
                        census.born.Add(address,FirstYear-(int)(lineageSite>>29));
                    else continue;
                }
                // The published ground can differ at a crease or rock. Never
                // displace a standing fern with an analytically vacant site.
                bool established=stand!=null && stand.born.TryGetValue(address,out int birth) &&
                    vacant==(birth>FirstYear);
                if(vacant && census==null && !established) continue;
                if(census!=null || established)
                {
                    shrub=(byte)(1+lineageSite%Keepnut.Forms);
                    scale=.85f+.27f*Hash01(state);
                }
                if(shrub==0 && cave!=null && OnTubeApproach(in cave.tube,e,b,scale)) continue;
                patch.flowers|=bloom;
                bool shy=line<LineCount && Hides(in lines[line]);
                patch.shy|=shy;
                var specimen=new Specimen {
                    flowerForm=bloom ? Knotbloom.Form(lineageSite) : (byte)0,
                    site=a, line=line, bloom=bloom, shrub=shrub, bank=bank, thaw=1, shy=shy, felt=double.NegativeInfinity, until=double.NegativeInfinity, lineageSite=lineageSite,
                    adultScale=RimScale(world,e,b,species,scale), remaining=1,
                    meltOnly=lichen && habitat.Zone.Celsius<=-3,
                    water=habitat.Moisture,humus=.48f*habitat.Soil+.18f*habitat.Grass+.11f*habitat.Cracks,
                    ground=y, root=new Vector3(u,y,v),
                    rotation=tilt*Quaternion.AngleAxis(yaw,Vector3.up)
                };
                if(census!=null)
                {
                    census.plants.Add(address,specimen);
                    continue;
                }
                patch.plants[patch.count++]=specimen;
                if(only<0 && survey<0) approaching[specimen.Model]=true;
            }
            if(census!=null || patch.count==0 || only>=0) return;
            if(patch.flowers) SelectIvory(patch);
            if(cushion)
            {
                var start=WorldClimate.DayAt(2,(x+layer.side*.5)/Radius,(z+layer.side*.5)/Radius,0,0);
                patch.dawn=start.Sunrise/start.Length;
            }
            if(species is 2 or 3 || world==2 && species==1) RestoreBrowse(patch,species);
            Nourish(patch,species,recruit:true);
            Measure(patch);
        }

        // The span of its roots lets a whole patch be skipped off screen.
        static void Measure(Patch patch)
        {
            patch.low=float.PositiveInfinity;
            patch.high=float.NegativeInfinity;
            foreach(ref readonly var plant in patch.plants[..patch.count])
            {
                patch.low=Mathf.Min(patch.low,plant.ground);
                patch.high=Mathf.Max(patch.high,plant.ground);
            }
        }

        Mesh Build(int line,int lod) => line<LineCount
            ? FloraGeometry.Build(lines[line],lod)
            : line==ArchModel ? FloraGeometry.RedArch(lod)
            : line>=FirstKeepnut ? Keepnut.Build(line-FirstKeepnut,Keepnut.Grown,lod)
            : line>=KnotFirst ? Knotbloom.Build(line-KnotFirst,lod) : FloraFungi.Build(world,line-LineCount,lod);

        // Grow already knows which populations occur along the predicted
        // descent. Keep warming one unused mesh at a time until low approach.
        // Submit still builds immediately after an unexpected turn.
        void WarmApproach()
        {
            for(int lod=2;lod>=0;lod--)
            for(int line=0;line<approaching.Length;line++)
            {
                if(!approaching[line]) continue;
                var batch=batches[line*3+lod];
                if(batch.mesh) continue;
                // Grow the heaviest close meshes in the nursery on
                // approach too. Together the two species exceed half a
                // million vertices across the six local populations.
                if(world==2 && lod==0 && line<LineCount && lines[line].Species is 0 or 1)
                {
                    batch.mesh=Pick(line*3,lines[line],lod,Part.Plant,double.PositiveInfinity);
                    if(!batch.mesh) return;
                }
                else batch.mesh=Build(line,lod);
                batch.mesh.UploadMeshData(false);
                PrewarmedMeshes++;
                return;
            }
        }

        // Only sample on fracture. Rocks can stand above the height atlas.
        float LogBed(Vector3 position)
        {
            const float lift=18;
            var ray=forest.TransformPoint(position+Vector3.up*lift);
            int count=Physics.RaycastNonAlloc(ray,-forest.up,groundHits,48,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float bed=float.NegativeInfinity;
            for(int i=0;i<count;i++)
            {
                var hit=groundHits[i];
                if(hit.collider.name is "Ocean island" or "Fractured basalt")
                    bed=Mathf.Max(bed,position.y+lift-hit.distance);
            }
            if(float.IsFinite(bed)) return bed;
            return TryFloor(east+position.x,north+position.z,out float floor) ? floor-height : position.y;
        }

        // Fit the actual crooked, tapered stem to the slope. Reproject once
        // the contact angle changes, including the buttress and crown pad.
        float RestAngle(Vector3 direction,Vector3 axis,Quaternion initial,float scale,
            float length,float bottom,ref Vector3 root)
        {
            float angle=Mathf.PI*.5f;
            for(int pass=0;pass<3;pass++)
            {
                var rotation=Quaternion.AngleAxis(angle*Mathf.Rad2Deg,axis)*initial;
                Array.Fill(supports,Vector3.positiveInfinity);
                foreach(var vertex in bark)
                {
                    var q=rotation*(vertex*scale);
                    int i=Mathf.Clamp((int)((vertex.y-bottom)*(scale*supports.Length/length)),0,supports.Length-1);
                    if(q.y<supports[i].y) supports[i]=q;
                }
                var basePoint=root+supports[0];
                root.y=LogBed(basePoint)-supports[0].y;
                float adjust=.45f;
                for(int i=1;i<supports.Length;i++)
                {
                    var q=supports[i];
                    if(!float.IsFinite(q.y)) continue;
                    float forward=Vector3.Dot(q,direction);
                    if(forward<.2f*scale) continue;
                    float rise=LogBed(root+q)-root.y;
                    if(i>=supports.Length-2) rise+=.45f*scale;
                    adjust=Mathf.Min(adjust,Mathf.Atan2(q.y-rise,forward));
                }
                angle=Mathf.Clamp(angle+adjust,.32f,2.38f);
                if(Mathf.Abs(adjust)<.002f) break;
            }
            return angle;
        }

        internal void Gust(float seconds,float dt)
        {
            if(!Foraging || world!=OchreStorms.World || !forest || !forest.gameObject.activeSelf) return;
            var layer=layers[0];
            foreach(var patch in layer.patches)
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                var tree=Solid(in plant);
                if(!tree || !tree.shape.enabled || fallen.ContainsKey((world,seed,tree.x,tree.z))) continue;
                double x=patch.x*(double)layer.side+plant.root.x,z=patch.z*(double)layer.side+plant.root.z;
                var storm=OchreStorms.At(x,z,seconds);
                tree.Gust(storm.Wind,storm.Tornado,seconds,dt);
            }
        }

        internal bool CanCut(FloraTrunk tree) => !OnlyHullFellsTrees && !fallen.ContainsKey((world,seed,tree.x,tree.z));

        Mesh LogMesh(int line) => world==0 ? willowLogs[line] : stems[line];

        internal void Fell(FloraTrunk tree,Vector3 direction,float closing,float lever)
        {
            var key=(world,seed,tree.x,tree.z);
            if(fallen.ContainsKey(key)) return;
            var original=tree.transform.localPosition;
            var initial=tree.transform.localRotation;
            float scale=tree.transform.localScale.y;
            // Fit the log without the standing tree's roots.
            var mesh=LogMesh(tree.line);
            mesh.GetVertices(bark);
            float length=mesh.bounds.size.y*scale;
            var axis=Vector3.Cross(Vector3.up,direction);
            float g=Orbit.GravityAt(height);
            // I = mL²/3 about the root. A low hit tears it loose and
            // translates the stem, a high hit transfers more angular momentum.
            float arm=Mathf.Clamp(lever/length,.12f,.95f);
            float kick=closing/(1+tree.MassRatio);
            float spin=Mathf.Clamp(3*kick*arm/length,.54f,3.4f);
            float slide=kick*(1-arm);
            float run=Mathf.Min(length,slide*slide/(3*g));
            var root=original+direction*run;
            float angle=RestAngle(direction,axis,initial,scale,length,world==0?mesh.bounds.min.y:0,ref root);
            float duration=Mathf.Max(.22f,2*run/Mathf.Max(.01f,slide));
            var fall=new TreeFall(axis,initial,angle,root-original,duration,spin,1.5f*g/length){Scale=scale};
            if(game.Crew?.Get<CrewPlants>() is { } crew) crew.Fell(world,seed,tree.x,tree.z,fall);
            else
            {
                var cut=new CrewPlants.Change {planet=world,seed=seed,x=tree.x,z=tree.z,log=fall,
                    time=Math.Max(double.Epsilon,game.EcologyTime)};
                if(cut.Valid()) ApplyFall(cut,game.EcologyTime);
            }
        }

        FloraTrunk NewTrunk(string name)
        {
            var trunk=new GameObject(name).AddComponent<FloraTrunk>();
            trunk.transform.SetParent(forest,false);
            trunk.shape=trunk.GetComponent<MeshCollider>();
            trunk.field=this;
            return trunk;
        }

        void PoseStump(FloraTrunk log,Vector3 root,Quaternion rotation)
        {
            if(!log.stump) log.stump=NewTrunk("Flora stump");
            var stump=log.stump;
            stump.x=log.x;
            stump.z=log.z;
            stump.line=log.line;
            if(stump.shape.sharedMesh!=willowStumps[log.line]) stump.shape.sharedMesh=willowStumps[log.line];
            stump.transform.localScale=log.transform.localScale;
            stump.transform.SetLocalPositionAndRotation(root,rotation);
            stump.gameObject.SetActive(true);
        }

        PocketbillAudio.Cue trunkCrack;

        void Tree(ref Specimen plant,Patch patch,int n,ref Vector3 root,Vector3 camera,ref Quaternion turn,out Quaternion stump)
        {
            var foot=root;
            stump=default;
            int x=patch.x*n+plant.site%n,z=patch.z*n+plant.site/n;
            bool falling=false,upright=true;
            if(fallen.Count!=0 && fallen.TryGetValue((world,seed,x,z),out var fall))
            {
                upright=false;
                if(world==0) stump=fall.initial;
                falling=fall.Pose(ref root,ref turn);
                if(fall.CrackPending)
                {
                    fall.CrackPending=false;
                    // A lower, longer woody snap at the first moving pose. No landing hit.
                    if(falling)
                    {
                        game.Fauna?.Disturb(east+root.x,north+root.z,18);
                        (trunkCrack??=new(forest,"PocketbillCrack",18,2,pitch:.8f,frame:true))
                            .Play(game,forest.TransformPoint(root));
                    }
                }
            }
            float separation=Mathf.Min((root-camera).sqrMagnitude,root.sqrMagnitude);
            if(!upright && world==0)
                separation=Mathf.Min(separation,Mathf.Min((foot-camera).sqrMagnitude,foot.sqrMagnitude));
            if(separation>52*52) { Retire(ref plant); return; }
            // Every live trunk can be felled immediately, even by an impact.
            if(world==0 && !cutsReady[plant.line]) return;
            if(plant.solid==0)
            {
                if(!unused.TryPop(out plant.solid))
                {
                    trunks.Add(NewTrunk("Flora trunk"));
                    plant.solid=trunks.Count;
                }
                var solid=Solid(in plant);
                solid.x=x;
                solid.z=z;
                if(!stems[plant.line]) stems[plant.line]=FloraGeometry.Trunk(lines[plant.line]);
                solid.line=plant.line;
                solid.transform.localScale=Vector3.one*plant.scale;
                solid.gameObject.SetActive(true);
            }
            var stem=Solid(in plant);
            // A guest can also roll a predicted fall back to a standing tree.
            if(world==0 && upright && !rootedWillows[plant.line])
                rootedWillows[plant.line]=FloraGeometry.RootedWillow(lines[plant.line]);
            var mesh=world==0 && upright ? rootedWillows[plant.line] : LogMesh(plant.line);
            if(stem.shape.sharedMesh!=mesh) stem.shape.sharedMesh=mesh;
            if(world==0 && !upright) PoseStump(stem,foot,stump);
            else if(stem.stump && stem.stump.gameObject.activeSelf) stem.stump.gameObject.SetActive(false);
            // A broken sapling is no obstacle. Its stem gives under a tyre.
            stem.shape.enabled=!falling && (upright || Body(plant.line).Hold(plant.scale)>FloraBody.Shove);
            if(upright) turn=stem.Flex*turn;
            stem.transform.SetLocalPositionAndRotation(root,turn);
        }

        // Match the detailed animal range. Pose data belongs to these draws
        // only, so it cannot leak into a viewer or a different planet.
        void Herd(FaunaField field)
        {
            herd=0;
            if(field==null) return;
            var eye=game.eyes.transform.position;
            for(int i=0;i<field.Count && herd<GrazerLimit;i++)
            {
                var p=field[i];
                if((p.Position-eye).sqrMagnitude>54*54 || p.Scale<=0) continue;
                grazingSites[herd]=game.Rotation*p.Position;
                var course=p.Travel.sqrMagnitude>.0001f?p.Travel:Vector2.up;
                var drift=(p.Direction*course.y+new Vector2(p.Direction.y,-p.Direction.x)*course.x)
                    *Blend(.015f,.37f,p.Speed);
                float pace=FaunaModels.Pace(in p);
                int j=PoseStride*herd;
                GrazerPose(grazers,j,in p);
                var shape=new Hooves{site=grazingSites[herd],forward=p.Direction,drift=drift,travel=Blend(.015f,.37f,pace),
                    scale=grazers[j].w,posture=grazers[j+2].w};
                for(int f=0;f<(grazers[j+2].w<=0?6:4);f++) shape.feet.Add(grazers[j+3+f]);
                hooves[herd++]=shape;
            }
        }

        // Use the same locked feet, terrain offsets and swing as the rig.
        internal static void GrazerPose(Vector4[] grazers,int j,in FaunaContact p)
        {
            int shape=p.BodyPlan;
            grazers[j]=new Vector4(p.Position.x,p.Position.y,p.Position.z,p.Scale);
            float rest=Blend(.067f,1,p.Rest);
            float feeding=(p.OnFan?1:p.Graze)*(1-Mathf.Max(p.Vigilance,p.Alarm))*(1-rest);
            grazers[j+1]=new Vector4(p.Forward.x,p.Forward.y,p.Forward.z,feeding);
            // Pack settling away from each shape endpoint. Saturation in
            // the shader recovers the body type without an extra uniform.
            grazers[j+2]=new Vector4(p.Normal.x,p.Normal.y,p.Normal.z,shape==0?-rest:1+rest);
            // Four-legged grazers have two spare hoof slots. Clear the target between bites.
            if(shape!=0) grazers[j+7]=p.OnFan?new Vector4(Forage.Reach(p.Species),p.Lip,0,0):Vector4.zero;
            for(int hoof=0;hoof<(shape==0?6:4);hoof++)
            {
                var foot=FaunaModels.Foot(in p,hoof);
                float height=foot.y+(hoof<4?p.Soles[hoof]:p.RearSoles[hoof-4]);
                grazers[j+3+hoof]=new Vector4(foot.x,foot.z+.05f,FaunaModels.Stance(in p,hoof),height);
            }
        }

        // Integrate in the simulation tick, including off-camera movement.
        // Per-root arc-space offsets survive camera turns and ship rotation.
        internal void Brush(FaunaField field,float dt)
        {
            if(!Foraging || dt<=0) return;
            Herd(field);
            for(int i=1;i<=3;i++) soils[i].Brush(this,layers[i],game.Latitude*Radius,game.SurfaceAngle*Radius,dt);
        }

        public Vector2 BrushAt(double east,double north,float radius=.5f)
        {
            var layer=layers[3];
            Vector2 peak=default;
            foreach(var patch in layer.patches)
            {
                if(!patch.recovering) continue;
                double x=east-patch.x*(double)layer.side,z=north-patch.z*(double)layer.side;
                if(x < -radius || x > layer.side+radius || z < -radius || z > layer.side+radius) continue;
                var plants=patch.plants;
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref plants[i];
                    double dx=x-plant.root.x,dz=z-plant.root.z;
                    if(dx*dx+dz*dz<=radius*radius && plant.brush.sqrMagnitude>peak.sqrMagnitude)
                        peak=plant.brush;
                }
            }
            return peak;
        }

        // The two meshes draw complementary pixels. Keep the overlap narrow
        // enough to avoid holding the detailed silhouette for another ring.
        static float Blend(float from,float to,float value)
        {
            float t=Mathf.InverseLerp(from,to,value);
            return t*t*(3-2*t);
        }

        // Leaves have no colliders. Walk the nearby trees once for a whole
        // panel, dropping each ray as soon as it touches a two-sided leaf.
        internal int Sunlit(Span<Vector3> points,Vector3 way,float reach)
        {
            int n=points.Length;
            if(!Rooted || n==0) return n;
            var turn=game.Rotation;
            var direction=turn*way;
            var origin=turn*points[0];
            for(int i=0;i<n;i++) points[i]=turn*points[i]-origin;
            double x=game.Latitude*Radius+origin.x,z=game.SurfaceAngle*Radius+origin.z;
            double y=game.Local.Position.y+origin.y;
            var layer=layers[0];
            foreach(var patch in layer.patches)
            {
                if(patch.count==0) continue;
                var offset=From(patch,layer,x,y,z);
                if(Beyond(offset,layer.side,reach+14)) continue;
                var plants=patch.plants;
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref plants[i];
                    if(plant.scale<=0 || Fallen(patch,layer,plant.site)) continue;
                    var root=offset+plant.root;
                    float along=Mathf.Clamp(Vector3.Dot(direction,root),0,reach);
                    float radius=19*plant.scale+3.1f; // Tree height plus a panel diagonal.
                    if((root-direction*along).sqrMagnitude>radius*radius) continue;
                    var local=Quaternion.Inverse(plant.solid!=0?Solid(in plant).transform.localRotation:plant.rotation);
                    var beam=local*direction;
                    // Use the same prewarmed crown whether the camera is close
                    // or turned away. A newly streamed tree may have only one mesh.
                    var batch=batches[3*plant.line+1];
                    if(!batch.mesh && plant.drawn!=0) batch=batches[3*plant.line+plant.drawn-1];
                    for(int j=n-1;j>=0;j--)
                    {
                        float far=reach;
                        var ray=new Ray(local*(points[j]-root)/plant.scale,beam);
                        if(!batch.Hit(ray,plant.scale,ref far,world==2?1-plant.thaw:-1,plant.plumes,plant.ecology.LeafLoss,plant.ecology.Age,true)) continue;
                        points[j]=points[--n];
                        if(n==0) return 0;
                    }
                }
            }
            return n;
        }

        // The caller clips this ray to the first opaque surface. Query the
        // dominant submitted LOD only, without a collider on each blade.
        internal bool Identify(Ray ray,float distance,out string name,out string variety,out float range) =>
            Identify(ray,distance,out name,out variety,out range,out _,out _);

        internal bool Identify(Ray ray,float distance,out string name,out string variety,out float range,
            out FloraEcology ecology,out float remaining) =>
            Identify(ray,distance,out name,out variety,out range,out ecology,out remaining,out _);

        internal bool Identify(Ray ray,float distance,out string name,out string variety,out float range,
            out FloraEcology ecology,out float remaining,out float ripeness)
        {
            ecology=default;
            ripeness=-1;
            remaining=0;
            name=variety=null;
            range=0;
            if(!Foraging || !forest || !forest.gameObject.activeSelf || game.InOrbit ||
                !(distance>0) || !float.IsFinite(distance) || ray.direction.sqrMagnitude<.99f) return false;
            var origin=game.Rotation*ray.origin;
            var direction=game.Rotation*ray.direction;
            var end=origin+direction*distance;
            var min=Vector3.Min(origin,end);
            var max=Vector3.Max(origin,end);
            int selected=-1;
            float nearest=distance;
            double x=game.Latitude*Radius,z=game.SurfaceAngle*Radius;
            for(int species=0;species<layers.Length;species++)
            {
                var layer=layers[species];
                float pad=species switch {0=>10,1=>4,2=>2,3=>1.4f,_=>.45f};
                foreach(var patch in layer.patches)
                {
                    if(patch.count==0 || !patch.submitted) continue;
                    var offset=new Vector3((float)(patch.x*(double)layer.side-x),-game.Local.Position.y,
                        (float)(patch.z*(double)layer.side-z));
                    if(offset.x>max.x+pad || offset.z>max.z+pad ||
                       offset.x+layer.side<min.x-pad || offset.z+layer.side<min.z-pad) continue;
                    var plants=patch.plants;
                    for(int i=0;i<patch.count;i++)
                    {
                        ref var plant=ref plants[i];
                        if(plant.drawn==0 || plant.shy && Shy.Hidden(in plant,in sun,game.EcologyTime)>.3f) continue;
                        var relative=plant.root+offset-origin;
                        float along=Mathf.Clamp(Vector3.Dot(direction,relative),0,nearest);
                        float reach=(species==0?19:pad)*plant.scale;
                        if((relative-direction*along).sqrMagnitude>reach*reach) continue;
                        if(species==0 && fallen.ContainsKey((world,seed,patch.x*layer.rows+plant.site%layer.rows,
                            patch.z*layer.rows+plant.site/layer.rows))) continue;
                        var turn=Quaternion.Inverse(plant.solid!=0?Solid(in plant).transform.localRotation:
                            plant.harm.Any?plant.harm.Lay(plant.rotation,game.EcologyTime):plant.rotation);
                        var local=new Ray(turn*(-relative/plant.scale),turn*direction);
                        float curl=world==2 && species is 0 or 2?1-plant.thaw:-1;
                        if(batches[3*plant.Model+plant.drawn-1].Hit(local,plant.scale,ref nearest,curl,plant.plumes,plant.ecology.LeafLoss,plant.ecology.Age))
                        {
                            selected=plant.Model;
                            ecology=plant.ecology;
                            remaining=plant.remaining;
                            ripeness=ecology.Role==FloraRole.Cushion && plant.remaining>=.9f && plant.fruit<8
                                ? (plant.fruit-Mathf.Floor(plant.fruit))/.75f : -1;
                        }
                    }
                }
            }
            if(IdentifyDrawn(origin,direction,x,z,ref nearest,out string drawn,out var other))
            {
                name=variety=drawn;
                ecology=other;
                remaining=1;
                ripeness=-1;
                range=nearest;
                return true;
            }
            if(selected<0) return false;
            range=nearest;
            if(selected==ArchModel) name=variety="Red Arch";
            else if(selected>=FirstKeepnut) name=variety="Keepnut";
            else if(selected>=KnotFirst) name=variety="Knotbloom";
            else if(selected<LineCount)
            {
                name=lines[selected].SpeciesName;
                variety=lines[selected].Name;
            }
            else
            {
                name=world switch {0=>"Rain Cup",1=>"Amber Bell",2=>"Azure Flute",_=>"Icecap"};
                variety=(selected-LineCount) switch {0=>"Single",1=>"Pair",_=>"Triple"};
            }
            return true;
        }

        Texture2D flowerSites;
        static readonly int FlowerWindow=Shader.PropertyToID("_FlowerWindow");

        // One texel per possible root, in the same ring as Layer.At. Reuse
        // the actual survivors, including gaps left by transplanted sedge.
        void PaintFlowers(Layer layer,int left,int bottom)
        {
            int size=layer.width*GrassRows;
            bool dirty=!flowerSites;
            if(dirty)
                flowerSites=new Texture2D(size,size,TextureFormat.RGBA32,false,true) { name="Knotbloom roots" };
            var pixels=flowerSites.GetRawTextureData<byte>().AsSpan();
            if(dirty) pixels.Clear();
            Span<Color32> roots=stackalloc Color32[GrassRows*GrassRows];
            foreach(var patch in layer.patches)
            {
                if(!patch.paintFlowers) continue;
                patch.paintFlowers=false;
                roots.Clear();
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    if(!plant.bloom || plant.buried || plant.harm.Dead || plant.scale<=0) continue;
                    int row=plant.site/GrassRows,col=plant.site%GrassRows;
                    float open=plant.thaw*(1-Blend(.42f,.88f,plant.fruit));
                    float area=plant.scale*plant.scale*(2+open)/3;
                    // RG offsets within the cell, B individual horizon, A area in units of 36 cm².
                    roots[plant.site]=(Color32)new Color(
                        plant.root.x*GrassRows/GrassSide-col,plant.root.z*GrassRows/GrassSide-row,
                        Hash01(plant.lineageSite),.5f*area);
                }
                // Most growth ticks leave the quantized colour channels unchanged.
                int slot=patch.first/roots.Length;
                int start=(slot/layer.width*size+slot%layer.width)*GrassRows;
                for(int row=0;row<GrassRows;row++)
                {
                    var source=MemoryMarshal.AsBytes(roots.Slice(row*GrassRows,GrassRows));
                    var target=pixels.Slice((start+row*size)*4,source.Length);
                    if(source.SequenceEqual(target)) continue;
                    source.CopyTo(target);
                    dirty=true;
                }
            }
            if(dirty) flowerSites.Apply(false);
            Shader.SetGlobalTexture("_FlowerSites",flowerSites);
            Shader.SetGlobalVector(FlowerWindow,new Vector4((float)(east-left*(double)GrassSide),
                (float)(north-bottom*(double)GrassSide),GrassRows/(float)GrassSide,size));
            Shader.SetGlobalVector("_FlowerRing",new Vector4(
                (left%layer.width+layer.width)%layer.width*GrassRows,
                (bottom%layer.width+layer.width)%layer.width*GrassRows,SedgeInner,SedgeOuter));
        }

        void Stream(int species,Vector3 camera,Vector3 velocity,double targetX,double targetZ,Vector2 trail,bool draw)
        {
            var layer=layers[species];
            int side=layer.side, radius=layer.width/2;
            float reach=Meadow(species)?SedgeOuter:layer.far;
            // A save can open on foot beside the ship. Keep the undergrowth
            // already grown for the helm while the walker is close, then
            // hand the ring back gradually. Priority still follows the eye.
            // The seat can change after Weather sampled the walking eye
            // but before LateUpdate. Keep that last offset through boarding.
            if(species>=2 && game.Seat is Expedition.Station.Walking or Expedition.Station.Helm)
            {
                var observer=game.weather.GroundObserver;
                trail=observer*Mathf.Clamp01(2-observer.magnitude/BedSide);
            }
            // As with a rider's chase camera, only use spare width beyond the full view.
            float spare=radius*side-reach;
            int x=(int)Math.Floor((targetX-Mathf.Clamp(trail.x,-spare,spare))/side);
            int z=(int)Math.Floor((targetZ-Mathf.Clamp(trail.y,-spare,spare))/side);
            float fx=(float)(targetX-x*(double)side), fz=(float)(targetZ-z*(double)side);
            var lead=Vector2.ClampMagnitude(new Vector2(velocity.x,velocity.z)*.55f,side*1.6f);
            bool opening=draw && firstView;
            int budget=species==0?8:opening && species<4?(species==3?8:6):4;
            // Sprout.Choose uses full 3D distance for undergrowth. Allow two
            // seconds of descent and 96 m for relief, flowers and nursery time.
            // Use the lower of ship and eye so a low chase camera still gets plants.
            float approach=height+Mathf.Min(0,camera.y)+2*Mathf.Min(0,velocity.y);
            float floorLimit=world==0 && species!=0 ? approach-reach-96 : float.NegativeInfinity;
            // The title camera and a walker can both be away from the ship.
            // Prioritise visible ground and the next stride, keeping the ship's
            // immediate collision neighbourhood ahead of all visual requests.
            var eye=draw?new Vector2((float)(east-targetX)+camera.x,(float)(north-targetZ)+camera.z):Vector2.zero;
            var ahead=Vector2.ClampMagnitude(new Vector2(view.cone.x,view.cone.z),1)*Mathf.Min(12,side);
            // Include the last hanging fans even when the flight lead points
            // away. A patch centre can be half a diagonal beyond its roots.
            bool willows=species==0 && world==0;
            float cap=willows?reach+62+side*.71f:reach+side*.8f, prefetch=layer.far+side*1.65f;
            bool HasRim(int i,int j)
            {
                double e=(i+.5)*side,b=(j+.5)*side,r=side*.5+8;
                return TryFloor(e-r,b-r,out _) && TryFloor(e+r,b-r,out _) &&
                    TryFloor(e-r,b+r,out _) && TryFloor(e+r,b+r,out _);
            }
            // Limit catch-up after a large clock jump, independently of
            // the terrain-streaming budget and camera visibility.
            int queued=0,refreshes=4;
            bool nuts=species==1 && world==0 && KeepnutPair.Arrived;
            int greenup=nuts?NutYear:0;
            // Only a local landing waits for surveys. Forecast patches can lie
            // outside the nine squares WarmLanding surveys around the observer.
            bool Deferred(int i,int j)
            {
                if(!nuts || PocketbillFood.Ready(i,j)) return false;
                layer.bare++;
                if(!waitingForHunts && Nursed && !game.InOrbit && !game.Route.Active && !game.Lost && game.OverGround<LocalRange)
                    waitingForHunts=true;
                return true;
            }
            layer.settled=layer.bare=0;
            for(int dz=-radius;dz<=radius;dz++)
            for(int dx=-radius;dx<=radius;dx++)
            {
                int i=x+dx,j=z+dz;
                var patch=layer.At(i,j);
                if(patch.x==i && patch.z==j)
                {
                    // Revisit the outer strip once its neighbours publish.
                    // Keep the original arrival time for trees already in view.
                    if(patch.partialTrees && refreshes>0 && HasRim(i,j))
                    {
                        Release(patch);
                        patch.partialTrees=false;
                        Grow(patch,i,j,species,layer);
                        Record(patch,true);
                        refreshes--;
                    }
                    bool renew=nuts && patch.nutYear!=greenup && refreshes>0;
                    if((patch.refill || renew) && Deferred(i,j)) continue;
                    // A dig can undermine a wide skirt without touching its
                    // centre. Recheck the same rim as a newly arrived visitor.
                    if(patch.refill || patch.disturbed && (world==2 && species==1 || patch.margin?.Count>0))
                        Grow(patch,i,j,species,layer);
                    else if(renew)
                    {
                        Grow(patch,i,j,species,layer);
                        refreshes--;
                    }
                    else if(patch.disturbed) Reground(patch,layer,species);
                    // Stovecushions are solid and grow anew as a whole patch above.
                    if(species!=0 && !(world==2 && species==1) && (patch.covering || (cutting || pouring || muddy) && UnderCover(patch,layer))) Cover(patch,layer,species);
                    if(refreshes>0 && patch.count>0 &&
                        (game.EcologyTime>=patch.nextGrowth || game.EcologyTime+4<patch.nextGrowth))
                    {
                        if(Deferred(i,j)) continue;
                        Nourish(patch,species);
                        if(species==0) Record(patch,true);
                        refreshes--;
                    }
                    layer.settled++;
                    continue;
                }
                if(patch.x!=int.MinValue)
                {
                    if(species==0) Record(patch,false);
                    Release(patch);
                }
                var delta=new Vector2((dx+.5f)*side-fx,(dz+.5f)*side-fz);
                float anticipated=(delta-lead).sqrMagnitude;
                if(anticipated>prefetch*prefetch && delta.sqrMagnitude>cap*cap) continue;
                float score=Mathf.Min(delta.sqrMagnitude,anticipated+side*side*.5f);
                if(draw) score=Mathf.Min(score,(delta-eye-ahead).sqrMagnitude);
                if(species==0 && delta.sqrMagnitude<side*side) score=delta.sqrMagnitude-side*side;
                if(queued==budget && score>=pending[queued-1].score) { layer.bare++; continue; }
                // Rock shoulders can extend up to 7 m into the next terrain
                // tile. Wait for its footprints before planting at a seam.
                if(!TryFloor((i+.5)*side,(j+.5)*side,out float floor) || floor<floorLimit) continue;
                // A 64 m tree patch fits inside one 128 m terrain tile.
                // Beyond the full trees, let VisibleRoot and RootZone reject
                // individual unsupported sites instead of losing the whole tile.
                bool partialTrees=!HasRim(i,j);
                if(partialTrees && (!willows || Mathf.Max(Mathf.Abs(delta.x),Mathf.Abs(delta.y))<reach+side*.5f)) continue;
                if(Deferred(i,j)) continue;
                layer.bare++;
                int at=Math.Min(queued,budget-1);
                while(at>0 && score<pending[at-1].score)
                {
                    pending[at]=pending[at-1];
                    at--;
                }
                pending[at]=(score,i,j,partialTrees);
                queued=Math.Min(queued+1,budget);
            }
            // Spread distant rows of crowns across frames at altitude. If the
            // ring falls behind, keep the full budget within two patch widths
            // of the player or the predicted path, and always on approach.
            if(world==0 && species==0 && queued>2 && !firstView && !Nursed && approach-Shoulder(east,north)>180)
                while(queued>2 && pending[queued-1].score>4*side*side) queued--;
            // A ring crossing can bring a whole strip of ground into range
            // at once. Plant one forecast patch per lower layer per frame.
            // Keep the full queue through any patch touching the visible
            // circle, even when the flight lead ranked a farther patch first.
            if(world==0 && terrain is 2 or 4 && species is >=1 and <=3 && draw && !firstView && !Nursed)
            {
                float edge=reach+.71f*side;
                while(queued>1)
                {
                    var (_,i,j,_)=pending[queued-1];
                    var centre=new Vector2((i-x+.5f)*side-fx,(j-z+.5f)*side-fz);
                    if((centre-eye).sqrMagnitude<=edge*edge) break;
                    queued--;
                }
            }
            for(int k=0;k<queued;k++)
            {
                var (_,i,j,partialTrees)=pending[k];
                var patch=layer.At(i,j);
                patch.partialTrees=partialTrees;
                if(draw && Beside(layer,i,j,camera)) Latecomers.Plants++;
                Grow(patch,i,j,species,layer);
                patch.born=opening || !draw?float.NegativeInfinity:Time.unscaledTime;
                patch.nursing=!opening && draw;
                if(species==0) Record(patch,true);
            }
            if(species==3 && draw && world==0 && MeadowPair.Arrived)
                PaintFlowers(layer,x-radius,z-radius);
            GrownPatches+=queued;
        }

        // Near enough to be seen growing up.
        bool Beside(Layer layer,int i,int j,Vector3 camera)
        {
            float x=(float)((i+.5)*layer.side-east)-camera.x, z=(float)((j+.5)*layer.side-north)-camera.z;
            float reach=.6f*layer.far-.71f*layer.side;
            return reach>0 && x*x+z*z<reach*reach;
        }

        static Vector4 Axis(Vector3 axis,double phase) => new(axis.x,axis.y,axis.z,(float)(phase%2048));

        static readonly Unity.Profiling.ProfilerMarker Cost=new("Heliopause.Plants");
        // Behind the title a finished site has nothing left to grow or draw.
        void LateUpdate()
        {
            DrawCases();
            if(game.SiteStands) return;
            using var _=Cost.Auto();
            bool hurry=game.Boarding;
            if(hurry && !game.PlantsTurn) return;
            int rounds=hurry ? 4 : 1;
            double now=Time.realtimeSinceStartupAsDouble;
            do Refresh(true,game.eyes);
            while(--rounds>0 && GrownPatches>0 && Time.realtimeSinceStartupAsDouble<now+.006);
            // A walk or a low flight plants patches with kinds that the site did not have.
            if(Nursed || forest.gameObject.activeSelf) Raise(Time.realtimeSinceStartupAsDouble+(hurry ? .005 : .0015));
        }

        // Survey captures can move the camera between submission and render.
        public void Refresh(bool draw) => Refresh(draw,null);

        // Fold the integer origin into SiteSeed before sending the local
        // patch coordinates. A float longitude loses whole crowns in flight.
        void Canopy(double targetX,double targetZ,bool loaded)
        {
            var tree=layers[0];
            int x=(int)Math.Floor(east/tree.side),z=(int)Math.Floor(north/tree.side);
            uint baseSeed=unchecked(Seed(World)+1597334677u*(uint)(x*tree.rows)+2798796415u*(uint)(z*tree.rows));
            Shader.SetGlobalInteger("_CanopySeed",unchecked((int)baseSeed));
            Shader.SetGlobalVector("_CanopyPatch",new Vector4((float)(east-x*(double)tree.side),
                (float)(north-z*(double)tree.side),tree.rows/(float)tree.side,world==0?CardRange:tree.far));
            var eye=game.Rotation*game.eyes.transform.position;
            Shader.SetGlobalVector("_CanopyEye",new Vector4(eye.x,height+eye.y,eye.z,VerticalTreeScale));
            Shader.SetGlobalFloat("_CanopySpan",loaded?treeSpan:0);
            Shader.SetGlobalFloat("_TreeShade",tree.mid*Shape);
            Shader.SetGlobalVector("_SedgeRange",new Vector4(SedgeInner*Distance,SedgeOuter*Distance,0,0));
            // The ground paints the ferns beyond their meshes, from the same roots.
            int i=(int)Math.Floor(east/ShrubSide),j=(int)Math.Floor(north/ShrubSide);
            Shader.SetGlobalInteger("_BrushSeed",unchecked((int)(Seed(World)+1597334677u*(uint)(i*ShrubRows)+2798796415u*(uint)(j*ShrubRows))));
            Shader.SetGlobalVector("_BrushPatch",new Vector4((float)(east-i*(double)ShrubSide),(float)(north-j*(double)ShrubSide),
                ShrubRows/(float)ShrubSide,loaded && World==0?layers[1].far*Distance:0));
            if(!loaded) return;
            if(changed)
            {
                kindMap.SetPixelData(kinds,0);
                kindMap.Apply(false);
                canopy.SetPixelData(crowns,0);
                canopy.Apply(false);
                changed=false;
            }
            Shader.SetGlobalTexture("_TreeSites",canopy);
            Shader.SetGlobalTexture("_TreeKinds",kindMap);
            Shader.SetGlobalVectorArray("_TreeProfiles",profiles);
            // The physical observer may be walking far from the ship origin.
            int left=(int)Math.Floor(targetX/tree.side)-StandWidth/2;
            int bottom=(int)Math.Floor(targetZ/tree.side)-StandWidth/2;
            Shader.SetGlobalVector("_TreeWindow",new Vector4(TreeSlot(x*tree.rows),TreeSlot(z*tree.rows),
                (left-x)*tree.rows,(bottom-z)*tree.rows));
        }

        void Refresh(bool draw,Camera viewer)
        {
            Shader.SetGlobalVector(FlowerWindow,Vector4.zero);
            Shader.SetGlobalInteger(PaneCount,0);
            if(!forest) Initialise();
            GrownPatches=0;
            waitingForHunts=waitingForLitter=false;
            foreach(var layer in layers) layer.visible=layer.crossing=0;
            height=game.InOrbit?game.Altitude:game.Local.Position.y;
            var velocity=game.Local.Velocity;
            east=game.Latitude*Radius;
            north=game.SurfaceAngle*Radius;
            float above=height-Shoulder(east,north);
            if(draw && World==LifeLake.Home && !game.InOrbit) ShowFelt();
            if(draw && World==OchreStorms.World && !game.InOrbit && above<60) ShowDawnflush();
            bool plants=World==Ochre || HasLife(World);
            draw&=above<LocalRange && plants;
            if(forest.gameObject.activeSelf!=draw) forest.gameObject.SetActive(draw);
            if(!NearApproach(above,velocity) || !plants)
            {
                if(height<6000) Canopy(east,north,false);
                return;
            }
            if(world!=World || seed!=Seed(World) || terrain!=ReliefMap.Revision) ResetWorld();
            else if(reservationEpoch!=LandingSite.ReservationEpoch) ResetSites();
            var inv=Quaternion.Inverse(game.Rotation);
            forest.rotation=inv;
            tread.Follow(game.Crew is { Active:true },game.EcologyTime);
            windResponse.Apply(game.weather.LocalAir,inv);
            if(draw && world==Ochre) SurveyBeds();
            if(draw)
            {
                pressure.Apply(game,inv,east,north,height);
                if(viewer && !game.Halted) Settle();
                Herd(game.Fauna);
            }
            WatchSoil();
            Shader.SetGlobalVector("_FloraEast",Axis(inv*Vector3.right,east));
            Shader.SetGlobalVector("_FloraNorth",Axis(inv*Vector3.forward,north));
            Shader.SetGlobalVector("_FloraUp",new Vector4((inv*Vector3.up).x,(inv*Vector3.up).y,(inv*Vector3.up).z,height));
            var camera=game.Rotation*game.eyes.transform.position;
            var window=viewer?Sightlines.Of(game,viewer):default;
            BehindRock=viewer && world==0 && CullInTubes && Sightlines.BelowRock(viewer,game.Rotation,
                east+camera.x,height+camera.y,north+camera.z,cavePlanes);
            bool hidden=BehindRock || viewer && window.Empty;
            shut=BehindRock || hidden && !Sightlines.Shaded(game,viewer);
            view=viewer?Sightlines.Narrow(game.Rotation*viewer.transform.rotation,window,
                Sightlines.Full(viewer.fieldOfView,viewer.aspect)):default;
            nearParams.shadowCastingMode=hidden?ShadowCastingMode.ShadowsOnly:ShadowCastingMode.On;
            if(world==Ochre)
            {
                if(draw && !shut)
                {
                    DrawBrooms(camera,inv);
                    DrawBeds(camera,inv);
                }
                Canopy(east,north,false);
                return;
            }
            var target=Approach(east,north,above,velocity);
            var observer=game.weather.GroundObserver;
            target.east+=observer.x;
            target.north+=observer.y;
            var trail=Vector2.zero;
            if(game.Seat==Expedition.Station.Riding && game.Outside)
            {
                var rider=game.Rotation*game.transform.position;
                trail=observer-new Vector2(rider.x,rider.z);
            }
            if(world==2)
            {
                Stream(0,camera,velocity,target.east,target.north,trail,draw);
                Stream(1,camera,velocity,target.east,target.north,trail,draw);
                Stream(2,camera,velocity,target.east,target.north,trail,draw);
                Stream(3,camera,velocity,target.east,target.north,trail,draw);
            }
            else for(int i=0;i<layers.Length;i++) Stream(i,camera,velocity,target.east,target.north,trail,draw);
            if(world==0 && draw && !hidden) DrawStands(target.east,target.north,camera,inv);
            if(draw) SupportCushions(world==2 && game.Outside && game.enabled ? game.Rotation*game.transform.position : camera);
            Keep(game.EcologyTime);
            Shudder(game.EcologyTime);
            if(draw)
            {
                for(int i=0;i<layers.Length;i++) soils[i].Begin(this,layers[i],i,camera);
                JobHandle.ScheduleBatchedJobs();
                for(int i=0;i<layers.Length;i++) soils[i].Submit(this,layers[i],i);
                Mouths(camera,inv,game.EcologyTime);
                DrawSilver(camera,inv);
                if(world==0 && !hidden && above<80) DrawLitter(camera,inv);
                if(ShowDrifts && above<80 && LavaTubes.Grow(world)) DrawDrift(camera,inv);
                if(world==0 && !hidden) DrawReeds(camera,inv);
                DrawHeath(camera,inv);
                if(world==0 && sedges.Count>0 && !hidden) DrawPasture(camera,inv);
                if(world==0 && !hidden) DrawBedMark(inv);
                shreds.Draw(game,inv,east,north,height,farParams);
            }
            if(!game.Halted && (height>=LocalRange || height>60 && velocity.y<0)) WarmApproach();
            if(height<6000) Canopy(target.east,target.north,draw);
            if(draw)
            {
                Lee(target.east,target.north);
                firstView=false;
            }
        }

        // Construction can arrive during a terrain stroke or a load. It
        // always checks the whole footprint and never causes a tremor.
        void ClearHome(int planet,double x,double z,float radius)
        {
            if(world==planet) Disturb(x,z,radius,false);
        }

        void OnEnable()
        {
            ImpactField.Changed+=Impact;
            GroundLedger.Published+=Impact;
            Homes.Cleared+=ClearHome;
        }

        void OnDisable()
        {
            ImpactField.Changed-=Impact;
            Homes.Cleared-=ClearHome;
            GroundLedger.Published-=Impact;
            pressure.Reset();
            Shader.SetGlobalVector(FlowerWindow,Vector4.zero);
            Shader.SetGlobalInteger(PaneCount,0);
            Shader.SetGlobalFloat("_CanopySpan",0);
            Shader.SetGlobalVector("_BrushPatch",Vector4.zero);
            Shader.SetGlobalVector(LeeMap,Vector4.zero);
            if(forest) forest.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            ClearDrift();
            ClearCases();
            ClearDawnflush();
            if(feltMesh) Destroy(feltMesh);
            foreach(var mark in sodMarks) if(mark) Destroy(mark);
            if(sodEarth) Destroy(sodEarth);
            if(bedRing) Destroy(bedRing);
            foreach(var light in bedLight) if(light) Destroy(light);
            if(sulphur) Destroy(sulphur);
            foreach(var soil in soils) soil?.Dispose();
            if(hooves.IsCreated) hooves.Dispose();
            ClearLitterMeshes();
            ClearCards();
            foreach(var batch in cutWillows) batch?.ClearMesh();
            foreach(var mesh in willowStumps) if(mesh) Destroy(mesh);
            foreach(var mesh in willowLogs) if(mesh) Destroy(mesh);
            foreach(var batch in batches) if(batch!=null && batch.mesh) Destroy(batch.mesh);
            foreach(var mesh in stems) if(mesh) Destroy(mesh);
            foreach(var mesh in rootedWillows) if(mesh) Destroy(mesh);
            shreds.Clear();
            ForgetDoors();
            DisposeLee();
            ClearReeds();
            ClearBrooms();
            ClearBeds();
            foreach(var mesh in silverFans) if(mesh) Destroy(mesh);
            if(silverSkin) Destroy(silverSkin);
            if(plateLeaf) Destroy(plateLeaf);
            if(plateSkin) Destroy(plateSkin);
            ClearHeath();
            if(flowerSites) Destroy(flowerSites);
            if(canopy) Destroy(canopy);
            if(kindMap) Destroy(kindMap);
            if(cushionShell) Destroy(cushionShell);
            if(forest) Destroy(forest.gameObject);
        }
    }
}
