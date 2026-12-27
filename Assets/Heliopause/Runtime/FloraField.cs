using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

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
            {
                var mesh=tree.shape.sharedMesh;
                for(int i=0;i<stems.Length;i++)
                    if(stems[i] && stems[i]==mesh) return lines[i];
            }
            throw new ArgumentException("Expected an active trunk from this field.",nameof(tree));
        }

        struct Specimen
        {
            public Vector3 root;
            public Vector2 brush;
            public Quaternion rotation;
            public float scale,adultScale,ground,water,humus,remaining;
            public uint lineageSite;
            public FloraEcology ecology;
            public FloraHarm harm;
            public int line, site;
            public byte drawn;
            public FloraTrunk solid;
        }

        sealed class Patch
        {
            public int x=int.MinValue,z,count;
            public bool recovering,disturbed,submitted,trodden;
            public float born,cover,litter;
            public double nextGrowth;
            public Specimen[] plants;
        }

        sealed class Layer
        {
            public readonly int side, rows, width;
            public readonly float near, mid, far;
            public readonly Patch[] patches;
            public int visible,crossing;
            public Layer(int species,int side,int rows,float near,float mid)
            {
                this.side=side;
                this.rows=rows;
                this.near=near;
                this.mid=mid;
                far=species==4?FloraFungi.Range:FloraGeometry.Range(species);
                width=2*Mathf.CeilToInt(far/side)+3;
                patches=new Patch[width*width];
                for(int i=0;i<patches.Length;i++) patches[i]=new Patch();
            }

            public Patch At(int x,int z) => patches[(z%width+width)%width*width+(x%width+width)%width];
        }

        sealed class Batch
        {
            static readonly int Coverage=Shader.PropertyToID("_PlantCoverage");
            static readonly int Life=Shader.PropertyToID("_PlantLife");
            static readonly int Grazers=Shader.PropertyToID("_PlantGrazers");
            readonly Vector4[] weights,grazers,life;
            readonly MaterialPropertyBlock properties=new();
            bool grazing;
            public Mesh mesh;
            Vector3[] points;
            int[] faces;
            Bounds bounds;
            Bounds[] blocks;
            const int Block=3*64;

            public void ClearMesh()
            {
                if(mesh) Destroy(mesh);
                mesh=null;
                points=null;
                faces=null;
                blocks=null;
            }

            // A batch shares one indexed surface among all its instances.
            // Resolve only rays passing the local bounds. Leaves are two-sided.
            public bool Hit(Ray ray,float scale,ref float nearest)
            {
                if(!mesh) return false;
                if(points==null)
                {
                    if(!mesh.bounds.IntersectRay(ray)) return false;
                    points=mesh.vertices;
                    faces=mesh.triangles;
                    // Geometry is emitted in shoot order. Group adjacent
                    // triangles to skip whole boughs on a trunk scan.
                    blocks=new Bounds[(faces.Length+Block-1)/Block];
                    bounds=new Bounds(points[0],Vector3.zero);
                    for(int i=0;i<blocks.Length;i++)
                    {
                        int begin=i*Block, end=Math.Min(faces.Length,begin+Block);
                        var box=new Bounds(points[faces[begin]],Vector3.zero);
                        for(int t=begin+1;t<end;t++) box.Encapsulate(points[faces[t]]);
                        blocks[i]=box;
                        bounds.Encapsulate(box);
                    }
                }
                if(!bounds.IntersectRay(ray,out float entry) || entry*scale>nearest) return false;
                bool hit=false;
                var direction=ray.direction;
                for(int b=0;b<blocks.Length;b++)
                {
                    if(!blocks[b].IntersectRay(ray,out float d) || d*scale>nearest) continue;
                    int start=b*Block, end=Math.Min(faces.Length,start+Block);
                    for(int i=start;i<end;i+=3)
                    {
                        var a=points[faces[i]];
                        var ab=points[faces[i+1]]-a;
                        var ac=points[faces[i+2]]-a;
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
                        nearest=distance;
                        hit=true;
                    }
                }
                return hit;
            }
            public int count;
            public readonly Matrix4x4[] poses;
            public Batch(int species,Vector4[] grazers)
            {
                poses=new Matrix4x4[species==3?500:species==2?256:128];
                this.grazers=grazers;
                weights=new Vector4[poses.Length];
                life=new Vector4[poses.Length];
            }
            public void Add(Matrix4x4 pose,float weight,int contact,Vector2 brush,Vector4 state,RenderParams parameters)
            {
                weights[count]=new Vector4(weight,contact,brush.x,brush.y);
                life[count]=state;
                grazing|=contact>0;
                poses[count++]=pose;
                if(count==poses.Length) Flush(parameters);
            }
            public void Flush(RenderParams parameters)
            {
                if(count==0) return;
                properties.SetVectorArray(Coverage,weights);
                properties.SetVectorArray(Life,life);
                if(grazing) properties.SetVectorArray(Grazers,grazers);
                parameters.matProps=properties;
                if(SystemInfo.supportsInstancing) Graphics.RenderMeshInstanced(parameters,mesh,0,poses,count);
                count=0;
                grazing=false;
            }
        }

        internal const int TreeSide=64,TreeRows=7,BedSide=16,BedRows=11,GrassSide=8,GrassRows=22;
        readonly Layer[] layers={
            new(0,TreeSide,TreeRows,35,100),new(1,32,8,18,50),new(2,BedSide,BedRows,12,30),new(3,GrassSide,GrassRows,8,17),
            new(4,8,4,6,14)
        };
        const int LinesPerSpecies=FloraLineage.Varieties*FloraLineage.Populations;
        const int LineCount=FloraLineage.SpeciesCount*LinesPerSpecies;
        readonly FloraLineage[] lines=new FloraLineage[LineCount];
        readonly Vector3[] basins=new Vector3[LineCount/FloraLineage.Populations];
        const int Models=LineCount+3;
        readonly Batch[] batches=new Batch[Models*3];
        internal const int GrazerLimit=8, PoseStride=9;
        readonly Vector4[] grazers=new Vector4[GrazerLimit*PoseStride];
        readonly Vector3[] grazingSites=new Vector3[GrazerLimit];
        readonly Vector3[] motions=new Vector3[GrazerLimit];
        readonly Vector2[] directions=new Vector2[GrazerLimit];
        readonly int[] nearby=new int[GrazerLimit];
        int herd;
        readonly (float score,int x,int z)[] pending=new (float,int,int)[8];
        const float VerticalTreeScale=.56f;
        bool firstView;
        int previewMeshes;
        internal bool PreviewPending { get; private set; }
        readonly bool[] approaching=new bool[Models];
        readonly Mesh[] stems=new Mesh[LinesPerSpecies];
        readonly Stack<FloraTrunk> unused=new();
        readonly Dictionary<(int world,uint seed,int x,int z),TreeFall> fallen=new();
        readonly List<Vector3> bark=new(96);
        readonly Vector3[] supports=new Vector3[12];
        readonly RaycastHit[] groundHits=new RaycastHit[16];
        readonly FloraWind windResponse=new();
        readonly FloraPress pressure=new();

        internal void Step(Vector3 sole,Vector3 forward,bool remote=false)
        {
            pressure.Step(game,sole,forward);
            if(!remote) Tread(sole,forward);
        }
        Texture2D canopy;
        byte[] crowns;
        bool changed;
        int span;
        Transform forest;
        int world=-1;
        int reservationEpoch;
        uint seed;
        RenderParams nearParams,farParams;
        double east,north;
        float height;
        // The old diagonal cone is useful for the shadow casters around the
        // camera. Beyond them, reject crowns outside either screen dimension.
        internal readonly struct PlantView
        {
            internal readonly Vector3 cone;
            readonly Vector3 right,up;
            readonly Vector2 slope,pad;

            internal PlantView(Quaternion facing,float fov,float aspect)
            {
                float y=Mathf.Tan(fov*.5f*Mathf.Deg2Rad), x=y*aspect;
                float diagonal=Mathf.Sqrt(1+x*x+y*y);
                cone=facing*Vector3.forward*diagonal;
                right=facing*Vector3.right;
                up=facing*Vector3.up;
                slope=new(x/diagonal,y/diagonal);
                pad=new(Mathf.Sqrt(1+x*x),Mathf.Sqrt(1+y*y));
            }

            internal bool Visible(Vector3 delta,float square,float margin,float shadowRangeSquared)
            {
                float depth=Vector3.Dot(delta,cone);
                float bound=depth+margin;
                if(bound<0 || bound*bound<square) return false;
                if(square<shadowRangeSquared) return true;
                return Mathf.Abs(Vector3.Dot(delta,right))<=depth*slope.x+margin*pad.x &&
                    Mathf.Abs(Vector3.Dot(delta,up))<=depth*slope.y+margin*pad.y;
            }
        }
        PlantView view;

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
                if(stem.solid!=tree) continue;
                double e=i*(double)layer.side+stem.root.x,b=j*(double)layer.side+stem.root.z;
                if(Ground(e,b,0,out var y,out var normal)) return Habitat.Sample(e,b,y,normal);
            }
            throw new InvalidOperationException("The trunk has no loaded support.");
        }

        void Initialise()
        {
            forest=new GameObject("Vegetation contacts").transform;
            span=layers[0].width*layers[0].rows;
            crowns=new byte[span*span];
            canopy=new Texture2D(span,span,TextureFormat.R8,false,true) {
                name="Tree sites",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Repeat
            };
            changed=true;
            nearParams=new RenderParams(leaves){shadowCastingMode=ShadowCastingMode.On,receiveShadows=true,
                lightProbeUsage=LightProbeUsage.Off,layer=Scenery};
            farParams=nearParams;
            farParams.shadowCastingMode=ShadowCastingMode.Off;
            for(int i=0;i<batches.Length;i++) batches[i]=new Batch(i/(3*LinesPerSpecies),grazers);
        }

        void ResetSites()
        {
            reservationEpoch=LandingSite.ReservationEpoch;
            pressure.Reset();
            Array.Clear(crowns,0,crowns.Length);
            firstView=true;
            changed=true;
            foreach(var layer in layers)
                foreach(var patch in layer.patches) Release(patch);
        }

        void ResetWorld()
        {
            ResetSites();
            Array.Clear(approaching,0,approaching.Length);
            PrewarmedMeshes=0;
            foreach(var batch in batches) batch.ClearMesh();
            foreach(var mesh in stems) if(mesh) Destroy(mesh);
            Array.Clear(stems,0,stems.Length);
            world=World;
            seed=Seed(world);
            Array.Clear(bodies,0,bodies.Length);
            shreds.Clear();
            rolling=false;
            for(int i=0;i<lines.Length;i++)
                lines[i]=FloraLineage.FromSeed(world,seed,i/LinesPerSpecies,
                    i%LinesPerSpecies/FloraLineage.Populations,i%FloraLineage.Populations);
            for(int i=0;i<basins.Length;i++)
            {
                uint h=lines[i*FloraLineage.Populations].VarietySeed;
                basins[i]=new Vector3(h&1023,(h>>10)&1023,h>>20);
            }
        }

        void Release(Patch patch)
        {
            for(int i=0;i<patch.count;i++) Retire(ref patch.plants[i]);
            patch.count=0;
            patch.x=int.MinValue;
        }

        void Retire(ref Specimen plant)
        {
            if(!plant.solid) return;
            plant.solid.gameObject.SetActive(false);
            unused.Push(plant.solid);
            plant.solid=null;
        }

        static float Draw(ref uint state)
        {
            state^=state<<13;
            state^=state>>17;
            state^=state<<5;
            return (state>>8)*(1f/16777216);
        }

        // Related stands span patch seams. Only their borders mix freely.
        int Line(int species,int variant,Vector3 point,float individual)
        {
            int family=species*FloraLineage.Varieties+variant;
            float basin=Noise(RotateBand(point)*.009f+basins[family]);
            int population=basin+.16f*(individual-.5f)<.5f?0:1;
            return family*FloraLineage.Populations+population;
        }

        int Slot(int value) => (value%span+span)%span;

        // One byte per candidate in the same ring as the tree patches. Zero
        // requests the analytic fallback, one marks an empty or felled site,
        // two to four identify standing trees. Upload only when the ring changes.
        void Record(Patch patch,bool loaded)
        {
            int n=layers[0].rows;
            int x=patch.x*n,z=patch.z*n;
            int origin=Slot(z)*span+Slot(x);
            for(int row=0;row<n;row++) Array.Fill(crowns,(byte)(loaded?1:0),origin+row*span,n);
            if(loaded)
                for(int i=0;i<patch.count;i++)
                {
                    ref var tree=ref patch.plants[i];
                    int col=tree.site%n,row=tree.site/n;
                    if(!fallen.ContainsKey((world,seed,x+col,z+row)))
                        crowns[origin+col+row*span]=(byte)(2+lines[tree.line].Variant);
                }
            changed=true;
        }

        // Scouring and relief are independent. A raised bank can cancel a
        // second gouge in elevation without restoring the displaced plants.
        static bool Scoured(double x,double z)
        {
            float amount=ImpactField.Intensity(x,z);
            return amount>.02f || amount>0 && Mathf.Abs(ImpactField.Sample(x,z))>.01f;
        }

        static float Burial(int species) =>
            species==0?.17f:species==1?.068f:species==4?.020f:.032f;

        bool LostSupport(int x,int z,double east,double north)
        {
            if(!fallen.TryGetValue((world,seed,x,z),out var log)) return false;
            var shift=log.Displacement;
            return Scoured(east+shift.x,north+shift.z);
        }

        // A crash can register multiple cuts in one physics sweep. Flag
        // touched patches here, and retire their colliders only after the
        // sweep, when the terrain has published its replacement surface.
        void Impact(int planet,double x,double z,float radius)
        {
            if(world!=planet) return;
            for(int species=0;species<layers.Length;species++)
            {
                var layer=layers[species];
                float edge=radius+layer.side*.5f+(species==0?16:1.5f);
                foreach(var patch in layer.patches)
                {
                    if(patch.x==int.MinValue) continue;
                    if(float.IsPositiveInfinity(radius))
                    {
                        if(species==0) Record(patch,false);
                        Release(patch);
                        continue;
                    }
                    if(Math.Abs(x-(patch.x+.5)*layer.side)>edge) continue;
                    double dz=Math.IEEERemainder(z-(patch.z+.5)*layer.side,2*Math.PI*Radius);
                    if(Math.Abs(dz)<=edge) patch.disturbed=true;
                }
            }
        }

        void Reground(Patch patch,Layer layer,int species)
        {
            patch.disturbed=false;
            int prior=patch.count;
            for(int i=prior-1;i>=0;i--)
            {
                ref var plant=ref patch.plants[i];
                double x=patch.x*(double)layer.side+plant.root.x,z=patch.z*(double)layer.side+plant.root.z;
                bool gone=Scoured(x,z);
                if(!gone && TryFloor(x,z,out var floor))
                {
                    if(species==0)
                    {
                        int n=layer.rows;
                        gone=LostSupport(patch.x*n+plant.site%n,patch.z*n+plant.site/n,x,z)
                            || !RootZone(x,z,floor,plant.scale);
                    }
                    plant.ground=floor;
                    plant.root.y=floor-Burial(species)*plant.scale;
                }
                if(!gone) continue;
                Retire(ref plant);
                plant=patch.plants[--patch.count];
                patch.plants[patch.count]=default;
            }
            if(species==0 && prior!=patch.count) Record(patch,true);
            if(species is 2 or 3 && prior!=patch.count) RestoreBrowse(patch,species);
        }

        static bool Ground(double x,double z,int species,out float y,out Vector3 normal)
        {
            if(!CachedFloor(x,z,out y,out normal) || y<-.03f ||
                OverlapsRock(x,z,species==0?.54f:.16f)) return false;
            return normal.y>(species==0?.92f:species==4?.53f:.73f);
        }

        static bool CachedFloor(double x,double z,out float y,out Vector3 normal)
        {
            // One-sided samples stay inside the same published terrain
            // cell, even if its neighbour has not finished streaming.
            normal=Vector3.up;
            float X=x/Spacing-Math.Floor(x/Spacing)<.5?.2f:-.2f;
            float Z=z/Spacing-Math.Floor(z/Spacing)<.5?.2f:-.2f;
            if(!TryFloor(x,z,out y) || !TryFloor(x+X,z,out float along) ||
                !TryFloor(x,z+Z,out float across)) return false;
            normal=new Vector3((y-along)/X,1,(y-across)/Z).normalized;
            return true;
        }

        // A flat cap between cliff faces cannot support a mature tree.
        // Probe across the drip line once when the patch grows.
        static bool RootZone(double east,double north,float bed,float scale)
        {
            float reach=Mathf.Clamp(3.4f*scale,2.8f,4);
            int deep=0;
            for(int i=-1;i<=1;i++)
            for(int j=-1;j<=1;j++)
            {
                if(i==0 && j==0) continue;
                float step=i*j==0?reach:reach*.70710678f;
                double x=east+i*step,z=north+j*step;
                if(!CachedFloor(x,z,out float y,out var normal) || ImpactField.Intensity(x,z)>.25f ||
                    Mathf.Abs(y-bed)>.28f*reach || normal.y<.90f) return false;
                var pocket=Habitat.Sample(x,z,y,normal);
                if(!pocket.Suitable(3) || pocket.Rock>.60f) return false;
                if(pocket.Suitable(0)) deep++;
            }
            return deep>=6;
        }

        // Match the rendered 4 m triangle as well as the exact planting
        // point. A thin soil pocket can disappear between coarse vertices.
        // The stream waits for an 8 m margin, including the normal samples.
        static bool VertexCover(double x,double z,out Vector4 cover)
        {
            cover=default;
            if(!TryFloor(x,z,out var y) || !TryFloor(x-Spacing,z,out var left) ||
                !TryFloor(x+Spacing,z,out var right) || !TryFloor(x,z-Spacing,out var back) ||
                !TryFloor(x,z+Spacing,out var front)) return false;
            var normal=new Vector3(left-right,2*Spacing,back-front).normalized;
            cover=Habitat.Sample(x,z,y,normal).Cover;
            return true;
        }

        static bool VisibleRoot(double east,double north)
        {
            double x=Math.Floor(east/Spacing)*Spacing,z=Math.Floor(north/Spacing)*Spacing;
            float u=(float)((east-x)/Spacing),v=(float)((north-z)/Spacing);
            bool upper=u+v>1;
            int corner=upper?Spacing:0;
            if(!VertexCover(x+corner,z+corner,out var a) ||
               !VertexCover(x+Spacing,z,out var b) || !VertexCover(x,z+Spacing,out var c)) return false;
            var cover=upper ? a*(u+v-1)+b*(1-v)+c*(1-u) : a*(1-u-v)+b*u+c*v;
            return Habitat.Rootable(cover);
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

        void Grow(Patch patch,int i,int j,int species,Layer layer)
        {
            int n=layer.rows;
            float spacing=layer.side/(float)n;
            double x=i*(double)layer.side,z=j*(double)layer.side;
            patch.x=i;
            patch.z=j;
            patch.count=0;
            patch.recovering=false;
            patch.disturbed=false;
            for(int a=0;a<n*n;a++)
            {
                int row=a/n,col=a%n;
                uint lineageSite=RootOffset(world,species,i,j,a,n,spacing,out uint state,out float u,out float v);
                double e=x+u,b=z+v;
                float growth=Habitat.Regrowth(e,b,species);
                if(growth<=.09f || Scoured(e,b) || !Ground(e,b,species,out var y,out var normal)) continue;
                // Thin viable sites with an independent stream so the surviving
                // plants keep the same scale, yaw and family at every detail level.
                var habitat=Habitat.Sample(e,b,y,normal);
                int variant=species==4?habitat.ColonySize-1:habitat.Variety;
                if(species==4 ? variant<0 : !habitat.Suitable(species)) continue;
                if(species<4)
                {
                    uint selection=state^0x9e3779b9u;
                    if(Draw(ref selection)>habitat.Abundance(species)) continue;
                }
                if(species==0 && !VisibleRoot(e,b)) continue;
                var point=Point(e/Radius,b/Radius);
                float vigour=species==4?habitat.Cracks:habitat.Soil;
                float scale=(.62f+.72f*Draw(ref state))*(.76f+.38f*vigour)*(.59f+.41f*growth);
                scale*=habitat.Stature(species);
                if(species==0 && (!RootZone(e,b,y,scale) || LostSupport(i*n+col,j*n+row,e,b))) continue;
                float lean=species==0?.12f:species==4?1:.78f;
                var tilt=Quaternion.FromToRotation(Vector3.up,Vector3.Lerp(Vector3.up,normal,lean));
                float yaw=360*Draw(ref state);
                int line=species==4?LineCount+variant:Line(species,variant,point,Draw(ref state));
                approaching[line]=true;
                patch.plants??=new Specimen[n*n];
                patch.plants[patch.count++]=new Specimen {
                    site=a, line=line, lineageSite=lineageSite, adultScale=scale, remaining=1,
                    water=habitat.Moisture,humus=.48f*habitat.Soil+.18f*habitat.Grass+.11f*habitat.Cracks,
                    ground=y, root=new Vector3(u,y,v),
                    rotation=tilt*Quaternion.AngleAxis(yaw,Vector3.up)
                };
            }
            if(patch.count==0) return;
            if(species is 2 or 3) RestoreBrowse(patch,species);
            Nourish(patch,species);
        }

        Mesh Build(int line,int lod) => line<LineCount
            ? FloraGeometry.Build(lines[line],lod)
            : FloraFungi.Build(world,line-LineCount,lod);

        // Grow already knows which populations occur along the predicted
        // descent. Keep warming one unused mesh at a time until low approach.
        // DrawPatch still builds immediately after an unexpected turn.
        void WarmApproach()
        {
            for(int lod=2;lod>=0;lod--)
            for(int line=0;line<approaching.Length;line++)
            {
                if(!approaching[line]) continue;
                var batch=batches[line*3+lod];
                if(batch.mesh) continue;
                batch.mesh=Build(line,lod);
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
            float length,ref Vector3 root)
        {
            float angle=Mathf.PI*.5f;
            for(int pass=0;pass<3;pass++)
            {
                var rotation=Quaternion.AngleAxis(angle*Mathf.Rad2Deg,axis)*initial;
                Array.Fill(supports,Vector3.positiveInfinity);
                foreach(var vertex in bark)
                {
                    var q=rotation*(vertex*scale);
                    int i=Mathf.Clamp((int)(vertex.y*(scale*supports.Length/length)),0,supports.Length-1);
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
                var tree=plant.solid;
                if(!tree || !tree.shape.enabled || fallen.ContainsKey((world,seed,tree.x,tree.z))) continue;
                double x=patch.x*(double)layer.side+plant.root.x,z=patch.z*(double)layer.side+plant.root.z;
                var storm=OchreStorms.At(x,z,seconds);
                tree.Gust(storm.Wind,storm.Tornado,seconds,dt);
            }
        }

        internal void Fell(FloraTrunk tree,Vector3 direction,float closing,float lever)
        {
            var key=(world,seed,tree.x,tree.z);
            if(fallen.ContainsKey(key)) return;
            var original=tree.transform.localPosition;
            var initial=tree.transform.localRotation;
            float scale=tree.transform.localScale.y;
            var mesh=tree.shape.sharedMesh;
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
            float angle=RestAngle(direction,axis,initial,scale,length,ref root);
            float duration=Mathf.Max(.22f,2*run/Mathf.Max(.01f,slide));
            var fall=new TreeFall(axis,initial,angle,root-original,duration,spin,1.5f*g/length){Scale=scale};
            fall.Start();
            fallen.Add(key,fall);
            game.Crew?.Get<CrewPlants>()?.Fell(world,seed,tree.x,tree.z,fall);
            tree.shape.enabled=false;
            crowns[Slot(tree.z)*span+Slot(tree.x)]=1;
            changed=true;
        }

        void Tree(ref Specimen plant,Patch patch,int n,ref Vector3 root,Vector3 camera,ref Quaternion turn)
        {
            int x=patch.x*n+plant.site%n,z=patch.z*n+plant.site/n;
            bool falling=false,upright=true;
            if(fallen.Count!=0 && fallen.TryGetValue((world,seed,x,z),out var fall))
            {
                upright=false;
                falling=fall.Pose(ref root,ref turn);
            }
            float separation=Mathf.Min((root-camera).sqrMagnitude,root.sqrMagnitude);
            if(separation>52*52) { Retire(ref plant); return; }
            if(!plant.solid)
            {
                if(!unused.TryPop(out plant.solid))
                {
                    var trunk=new GameObject("Flora trunk");
                    trunk.transform.SetParent(forest,false);
                    plant.solid=trunk.AddComponent<FloraTrunk>();
                    plant.solid.shape=trunk.GetComponent<MeshCollider>();
                    plant.solid.field=this;
                }
                var solid=plant.solid;
                solid.x=x;
                solid.z=z;
                if(!stems[plant.line]) stems[plant.line]=FloraGeometry.Trunk(lines[plant.line]);
                solid.shape.sharedMesh=stems[plant.line];
                solid.transform.localScale=Vector3.one*plant.scale;
                solid.gameObject.SetActive(true);
            }
            // A broken sapling is no obstacle. Its stem gives under a tyre.
            plant.solid.shape.enabled=!falling && (upright || Body(plant.line<LinesPerSpecies?plant.line:0).Hold(plant.scale)>FloraBody.Shove);
            if(upright) turn=plant.solid.Flex*turn;
            plant.solid.transform.SetLocalPositionAndRotation(root,turn);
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
                directions[herd]=p.Direction;
                var course=p.Travel.sqrMagnitude>.0001f?p.Travel:Vector2.up;
                var drift=(p.Direction*course.y+new Vector2(p.Direction.y,-p.Direction.x)*course.x)
                    *Blend(.015f,.37f,p.Speed);
                float pace=FaunaModels.Pace(in p);
                motions[herd]=new Vector3(drift.x,drift.y,Blend(.015f,.37f,pace));
                GrazerPose(grazers,PoseStride*herd++,in p);
            }
        }

        // Use the same locked feet, terrain offsets and swing as the rig.
        internal static void GrazerPose(Vector4[] grazers,int j,in FaunaContact p)
        {
            int shape=p.BodyPlan;
            grazers[j]=new Vector4(p.Position.x,p.Position.y,p.Position.z,p.Scale);
            float rest=Blend(.067f,1,p.Rest);
            float feeding=p.Graze*(1-Mathf.Max(p.Vigilance,p.Alarm))*(1-rest);
            grazers[j+1]=new Vector4(p.Forward.x,p.Forward.y,p.Forward.z,feeding);
            // Pack settling away from each shape endpoint. Saturation in
            // the shader recovers the body type without an extra uniform.
            grazers[j+2]=new Vector4(p.Normal.x,p.Normal.y,p.Normal.z,shape==0?-rest:1+rest);
            for(int hoof=0;hoof<(shape==0?6:4);hoof++)
            {
                var foot=FaunaModels.Foot(in p,hoof);
                float height=foot.y+(hoof<4?p.Soles[hoof]:p.RearSoles[hoof-4]);
                grazers[j+3+hoof]=new Vector4(foot.x,foot.z+.05f,FaunaModels.Stance(in p,hoof),height);
            }
        }

        int Neighbours(Vector3 offset,int side)
        {
            int count=0;
            for(int i=0;i<herd;i++)
            {
                var delta=grazingSites[i]-offset;
                if(delta.x>=-4 && delta.x<=side+4 && delta.z>=-4 && delta.z<=side+4)
                    nearby[count++]=i;
            }
            return count;
        }

        Vector2 Stroke(int id,Vector3 delta)
        {
            int j=id*PoseStride;
            var forward=directions[id];
            var right=new Vector2(forward.y,-forward.x);
            var offset=new Vector2(delta.x,delta.z)/grazers[j].w;
            float x=Vector2.Dot(offset,right),z=Vector2.Dot(offset,forward);
            var drift=new Vector2(motions[id].x,motions[id].y);
            float travel=motions[id].z;
            // Low blades brush the shins. Only a planted foot bears weight.
            float side=0,load=0;
            float posture=grazers[j+2].w;
            int feet=posture<=0?6:4;
            for(int f=0;f<feet;f++)
            {
                var hoof=grazers[j+3+f];
                float dx=x-hoof.x,dz=z-hoof.y;
                float d=dx*dx+dz*dz;
                if(d>.16f) continue;
                float contact=1-Blend(.005f,.16f,d);
                side+=contact*Mathf.Clamp(7*dx,-1,1)*(.16f+.12f*travel);
                load=Mathf.Max(load,hoof.z*(1-Blend(.002f,.052f,d)));
            }
            float swept=(1-Blend(.25f,.72f,Mathf.Abs(x)))*(1-Blend(.42f,1,Mathf.Abs(z)));
            float rest=Mathf.Abs(posture-Mathf.Clamp01(posture));
            side+=swept*(.14f*travel+.24f*rest)*Mathf.Clamp(x*6,-1,1);
            return right*side+drift*(.12f*swept)+forward*(.19f*load);
        }

        // Integrate in the simulation tick, including off-camera movement.
        // Per-root arc-space offsets survive camera turns and ship rotation.
        internal void Brush(FaunaField field,float dt)
        {
            if(!Foraging || dt<=0) return;
            Herd(field);
            float rise=1-Mathf.Exp(-18*dt),release=1-Mathf.Exp(-1.95f*dt);
            double x=game.Latitude*Radius,z=game.SurfaceAngle*Radius;
            for(int species=1;species<=3;species++)
            {
                var layer=layers[species];
                foreach(var patch in layer.patches)
                {
                    if(patch.count==0) continue;
                    var offset=new Vector3((float)(patch.x*(double)layer.side-x),-game.Local.Position.y,
                        (float)(patch.z*(double)layer.side-z));
                    int local=Neighbours(offset,layer.side);
                    if(local==0 && !patch.recovering) continue;
                    patch.recovering=false;
                    for(int i=0;i<patch.count;i++)
                    {
                        ref var plant=ref patch.plants[i];
                        var target=Vector2.zero;
                        for(int k=0;k<local;k++)
                        {
                            int id=nearby[k];
                            var delta=plant.root+offset-grazingSites[id];
                            if(delta.sqrMagnitude<3.24f) target+=Stroke(id,delta);
                        }
                        float before=plant.brush.sqrMagnitude,after=target.sqrMagnitude;
                        if(before==0 && after==0) continue;
                        plant.brush=Vector2.Lerp(plant.brush,Vector2.ClampMagnitude(target,.46f),after>before?rise:release);
                        if(plant.brush.sqrMagnitude<.000001f) plant.brush=Vector2.zero;
                        else patch.recovering=true;
                    }
                }
            }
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
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref patch.plants[i];
                    double dx=x-plant.root.x,dz=z-plant.root.z;
                    if(dx*dx+dz*dz<=radius*radius && plant.brush.sqrMagnitude>peak.sqrMagnitude)
                        peak=plant.brush;
                }
            }
            return peak;
        }

        void Submit(int line,int lod,Matrix4x4 pose,float weight,int contact,Vector2 brush,Vector4 life)
        {
            if(weight==0) return;
            var batch=batches[line*3+lod];
            if(!batch.mesh)
            {
                if(previewMeshes==0)
                {
                    // A new camera angle can expose dozens of populations.
                    // Keep the same lineage on screen as its finer mesh cooks.
                    PreviewPending=true;
                    for(lod=2;lod>=0;lod--)
                    {
                        batch=batches[line*3+lod];
                        if(batch.mesh) break;
                    }
                    if(lod<0) return;
                }
                else
                {
                    batch.mesh=Build(line,lod);
                    if(previewMeshes>0) previewMeshes--;
                }
            }
            batch.Add(pose,lod==1?-weight:weight,contact,brush,life,lod==2?farParams:nearParams);
        }

        // The two meshes draw complementary pixels. Keep the overlap narrow
        // enough to avoid holding the detailed silhouette for another ring.
        static float Blend(float from,float to,float value)
        {
            float t=Mathf.InverseLerp(from,to,value);
            return t*t*(3-2*t);
        }

        // The caller clips this ray to the first opaque surface. Query the
        // dominant submitted LOD only, without a collider on each blade.
        internal bool Identify(Ray ray,float distance,out string name,out string variety,out float range) =>
            Identify(ray,distance,out name,out variety,out range,out _,out _);

        internal bool Identify(Ray ray,float distance,out string name,out string variety,out float range,
            out FloraEcology ecology,out float remaining)
        {
            ecology=default;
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
                    for(int i=0;i<patch.count;i++)
                    {
                        ref var plant=ref patch.plants[i];
                        if(plant.drawn==0) continue;
                        var relative=plant.root+offset-origin;
                        float along=Mathf.Clamp(Vector3.Dot(direction,relative),0,nearest);
                        float reach=(species==0?19:pad)*plant.scale;
                        if((relative-direction*along).sqrMagnitude>reach*reach) continue;
                        if(species==0 && fallen.ContainsKey((world,seed,patch.x*layer.rows+plant.site%layer.rows,
                            patch.z*layer.rows+plant.site/layer.rows))) continue;
                        var turn=Quaternion.Inverse(plant.solid?plant.solid.transform.localRotation:
                            plant.harm.Any?plant.harm.Lay(plant.rotation,game.EcologyTime):plant.rotation);
                        var local=new Ray(turn*(-relative/plant.scale),turn*direction);
                        if(batches[3*plant.line+plant.drawn-1].Hit(local,plant.scale,ref nearest))
                        {
                            selected=plant.line;
                            ecology=plant.ecology;
                            remaining=plant.remaining;
                        }
                    }
                }
            }
            if(selected<0) return false;
            range=nearest;
            if(selected<LineCount)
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

        void DrawPatch(Patch patch,Layer layer,int species,Vector3 camera)
        {
            var offset=new Vector3((float)(patch.x*(double)layer.side-east),-height,
                (float)(patch.z*(double)layer.side-north));
            var inverse=forest.rotation;
            // The sliding cache includes a prefetch ring. Skip its whole
            // ground-cover patches without disturbing ecology or tree contacts.
            if(species!=0)
            {
                var eye=camera-offset;
                float x=eye.x-Mathf.Clamp(eye.x,0,layer.side);
                float z=eye.z-Mathf.Clamp(eye.z,0,layer.side);
                if(x*x+z*z>=layer.far*layer.far)
                {
                    patch.submitted=false;
                    return;
                }
            }
            patch.submitted=true;
            bool survey=view.cone==Vector3.zero;
            float shadows=layer.mid*1.1f;
            float margin=species==0?35:species==1?5:species==2?2.4f:1.6f;
            float age=Time.unscaledTime-patch.born;
            int local=species==0 || species==4?0:Neighbours(offset,layer.side);
            double clock=patch.trodden?game.EcologyTime:0;
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                plant.drawn=0;
                bool harmed=patch.trodden && plant.harm.Any;
                if(harmed && plant.harm.lost>.95f) continue;
                Vector3 p=plant.root+offset;
                var turn=plant.rotation;
                if(species==0) Tree(ref plant,patch,layer.rows,ref p,camera,ref turn);
                var delta=p-camera;
                float distance=delta.sqrMagnitude;
                // Preserve the full physical collision ring. Tree crowns viewed
                // from above retain their silhouette well beyond ground range.
                float range=species==0 ? distance-(1-VerticalTreeScale*VerticalTreeScale)*delta.y*delta.y : distance;
                if(range>=layer.far*layer.far) continue;
                if(!survey && !view.Visible(delta,distance,margin,shadows*shadows)) continue;
                float reach=Mathf.Sqrt(range)/layer.far;
                // A ragged limit keeps the meadow from ending on an arc.
                if(species==3) reach/=.80f+.20f*Mathf.Repeat(plant.site*.754878f,1);
                float coverage=1-Blend(.75f,1,reach);
                // Stagger late arrivals per plant, not per square. The opening
                // frame and plants prepared before the approach are complete.
                if(!survey && age<.58f)
                {
                    float delay=.18f*Mathf.Repeat(plant.site*.618034f,1);
                    coverage*=Blend(delay,delay+.4f,age);
                }
                if(coverage<=0) continue;
                var pose=Matrix4x4.TRS(inverse*p,inverse*turn,Vector3.one*plant.scale);
                float metres=Mathf.Sqrt(distance);
                int lod=metres<layer.near*1.1f?0:1;
                float boundary=lod==0?layer.near:layer.mid;
                float mix=Blend(.86f*boundary,1.1f*boundary,metres);
                if(mix>0 && mix<1) layer.crossing++;
                int contact=0;
                float best=species==1?16:6.25f;
                for(int j=0;j<local;j++)
                {
                    int id=nearby[j];
                    float square=(p-grazingSites[id]).sqrMagnitude;
                    if(square>=best) continue;
                    best=square;
                    contact=id+1;
                }
                plant.drawn=(byte)(1+lod+(mix>=.5f?1:0));
                var life=new Vector4(plant.ecology.Age,harmed?plant.harm.Pack((int)plant.ecology.Mutation,clock):(int)plant.ecology.Mutation,
                    plant.remaining,plant.ecology.Growth);
                Submit(plant.line,lod,pose,coverage*(1-mix),contact,plant.brush,life);
                Submit(plant.line,lod+1,pose,coverage*mix,contact,plant.brush,life);
                layer.visible++;
            }
        }

        void Stream(int species,Vector3 camera,Vector3 velocity,double targetX,double targetZ,bool draw)
        {
            var layer=layers[species];
            int side=layer.side, radius=layer.width/2;
            int x=(int)Math.Floor(targetX/side), z=(int)Math.Floor(targetZ/side);
            float fx=(float)(targetX-x*(double)side), fz=(float)(targetZ-z*(double)side);
            var lead=Vector2.ClampMagnitude(new Vector2(velocity.x,velocity.z)*.55f,side*1.6f);
            bool opening=draw && firstView;
            int budget=species==0?8:opening && species<4?(species==3?8:6):4;
            // The title camera and a walker can both be away from the ship.
            // Prioritise visible ground and the next stride, keeping the ship's
            // immediate collision neighbourhood ahead of all visual requests.
            var eye=draw?new Vector2((float)(east-targetX)+camera.x,(float)(north-targetZ)+camera.z):Vector2.zero;
            var ahead=Vector2.ClampMagnitude(new Vector2(view.cone.x,view.cone.z),1)*Mathf.Min(12,side);
            float cap=layer.far+side*.8f, prefetch=layer.far+side*1.65f;
            // Limit catch-up after a large clock jump, independently of
            // the terrain-streaming budget and camera visibility.
            int queued=0,refreshes=4;
            for(int dz=-radius;dz<=radius;dz++)
            for(int dx=-radius;dx<=radius;dx++)
            {
                int i=x+dx,j=z+dz;
                var patch=layer.At(i,j);
                if(patch.x==i && patch.z==j)
                {
                    if(patch.disturbed) Reground(patch,layer,species);
                    if(refreshes>0 && patch.count>0 &&
                        (game.EcologyTime>=patch.nextGrowth || game.EcologyTime+4<patch.nextGrowth))
                    {
                        Nourish(patch,species);
                        refreshes--;
                    }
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
                if(queued==budget && score>=pending[queued-1].score) continue;
                // Rock shoulders can extend up to 7 m into the next terrain
                // tile. Wait for its footprints before planting at a seam.
                double e=(i+.5)*side,b=(j+.5)*side,r=side*.5+8;
                if(!TryFloor(e,b,out _) || !TryFloor(e-r,b-r,out _) || !TryFloor(e+r,b-r,out _)
                    || !TryFloor(e-r,b+r,out _) || !TryFloor(e+r,b+r,out _)) continue;
                int at=Math.Min(queued,budget-1);
                while(at>0 && score<pending[at-1].score)
                {
                    pending[at]=pending[at-1];
                    at--;
                }
                pending[at]=(score,i,j);
                queued=Math.Min(queued+1,budget);
            }
            for(int k=0;k<queued;k++)
            {
                var (_,i,j)=pending[k];
                var patch=layer.At(i,j);
                Grow(patch,i,j,species,layer);
                patch.born=opening || !draw?float.NegativeInfinity:Time.unscaledTime;
                if(species==0) Record(patch,true);
            }
            GrownPatches+=queued;
            if(draw)
                foreach(var patch in layer.patches)
                    if(patch.count>0) DrawPatch(patch,layer,species,camera);
        }

        static Vector4 Axis(Vector3 axis,double phase) => new(axis.x,axis.y,axis.z,(float)(phase%2048));

        void LateUpdate() => Refresh(true,game.eyes);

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
                (float)(north-z*(double)tree.side),tree.rows/(float)tree.side,tree.far));
            var eye=game.Rotation*game.eyes.transform.position;
            Shader.SetGlobalVector("_CanopyEye",new Vector4(eye.x,height+eye.y,eye.z,VerticalTreeScale));
            Shader.SetGlobalFloat("_CanopySpan",loaded?span:0);
            if(!loaded) return;
            if(changed)
            {
                canopy.SetPixelData(crowns,0);
                canopy.Apply(false);
                changed=false;
            }
            Shader.SetGlobalTexture("_TreeSites",canopy);
            // The physical observer may be walking far from the ship origin.
            int left=(int)Math.Floor(targetX/tree.side)-tree.width/2;
            int bottom=(int)Math.Floor(targetZ/tree.side)-tree.width/2;
            Shader.SetGlobalVector("_TreeWindow",new Vector4(Slot(x*tree.rows),Slot(z*tree.rows),
                (left-x)*tree.rows,(bottom-z)*tree.rows));
        }

        void Refresh(bool draw,Camera viewer)
        {
            if(!forest) Initialise();
            // Flight, survey captures and physical contacts remain immediate.
            previewMeshes=game.AtTitle && viewer ? 3 : -1;
            PreviewPending=false;
            GrownPatches=0;
            foreach(var layer in layers) layer.visible=layer.crossing=0;
            height=game.InOrbit?game.Altitude:game.Local.Position.y;
            var velocity=game.Local.Velocity;
            east=game.Latitude*Radius;
            north=game.SurfaceAngle*Radius;
            draw&=height<LocalRange;
            if(forest.gameObject.activeSelf!=draw) forest.gameObject.SetActive(draw);
            if(!NearApproach(height,velocity))
            {
                if(height<6000) Canopy(east,north,false);
                return;
            }
            if(world!=World || seed!=Seed(World)) ResetWorld();
            else if(reservationEpoch!=LandingSite.ReservationEpoch) ResetSites();
            var inv=Quaternion.Inverse(game.Rotation);
            forest.rotation=inv;
            tread.Follow(game.Crew is { Active:true },game.EcologyTime);
            windResponse.Apply(game.weather.LocalAir,inv);
            if(draw)
            {
                pressure.Apply(game,inv,east,north,height);
                if(viewer && !game.Paused) Settle();
                Herd(game.Fauna);
            }
            Shader.SetGlobalVector("_FloraEast",Axis(inv*Vector3.right,east));
            Shader.SetGlobalVector("_FloraNorth",Axis(inv*Vector3.forward,north));
            Shader.SetGlobalVector("_FloraUp",new Vector4((inv*Vector3.up).x,(inv*Vector3.up).y,(inv*Vector3.up).z,height));
            var camera=game.Rotation*game.eyes.transform.position;
            view=viewer?new PlantView(game.Rotation*viewer.transform.rotation,viewer.fieldOfView,viewer.aspect):default;
            var target=Approach(east,north,height,velocity);
            var observer=game.weather.GroundObserver;
            target.east+=observer.x;
            target.north+=observer.y;
            for(int i=0;i<layers.Length;i++) Stream(i,camera,velocity,target.east,target.north,draw);
            if(!game.Paused && (height>=LocalRange || height>60 && velocity.y<0)) WarmApproach();
            if(height<6000) Canopy(target.east,target.north,draw);
            if(draw)
            {
                firstView=false;
                for(int i=0;i<batches.Length;i++) batches[i].Flush(i%3==2?farParams:nearParams);
                shreds.Draw(game,inv,east,north,height,farParams);
            }
        }

        void OnEnable() => ImpactField.Changed+=Impact;

        void OnDisable()
        {
            ImpactField.Changed-=Impact;
            pressure.Reset();
            Shader.SetGlobalFloat("_CanopySpan",0);
            if(forest) forest.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            foreach(var batch in batches) if(batch!=null && batch.mesh) Destroy(batch.mesh);
            foreach(var mesh in stems) if(mesh) Destroy(mesh);
            shreds.Clear();
            if(canopy) Destroy(canopy);
            if(forest) Destroy(forest.gameObject);
        }
    }
}
