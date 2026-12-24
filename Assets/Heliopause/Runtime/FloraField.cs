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
            public Quaternion rotation;
            public float scale;
            public int line, site;
            public FloraTrunk solid;
        }

        sealed class Patch
        {
            public int x=int.MinValue,z,count;
            public float born;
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
            static readonly int Grazers=Shader.PropertyToID("_PlantGrazers");
            readonly Vector4[] weights,grazers;
            readonly MaterialPropertyBlock properties=new();
            bool grazing;
            public Mesh mesh;
            public int count;
            public readonly Matrix4x4[] poses;
            public Batch(int species,Vector4[] grazers)
            {
                poses=new Matrix4x4[species==3?500:species==2?256:128];
                this.grazers=grazers;
                weights=new Vector4[poses.Length];
            }
            public void Add(Matrix4x4 pose,float weight,int contact,RenderParams parameters)
            {
                weights[count]=new Vector4(weight,contact,0,0);
                grazing|=contact>0;
                poses[count++]=pose;
                if(count==poses.Length) Flush(parameters);
            }
            public void Flush(RenderParams parameters)
            {
                if(count==0) return;
                properties.SetVectorArray(Coverage,weights);
                if(grazing) properties.SetVectorArray(Grazers,grazers);
                parameters.matProps=properties;
                Graphics.RenderMeshInstanced(parameters,mesh,0,poses,count);
                count=0;
                grazing=false;
            }
        }

        readonly Layer[] layers={
            new(0,64,7,35,100),new(1,32,8,18,50),new(2,16,11,12,30),new(3,8,22,8,17),
            new(4,8,4,6,14)
        };
        const int LinesPerSpecies=FloraLineage.Varieties*FloraLineage.Populations;
        const int LineCount=FloraLineage.SpeciesCount*LinesPerSpecies;
        readonly FloraLineage[] lines=new FloraLineage[LineCount];
        readonly Vector3[] basins=new Vector3[LineCount/FloraLineage.Populations];
        const int Models=LineCount+3;
        readonly Batch[] batches=new Batch[Models*3];
        const int GrazerLimit=8;
        readonly Vector4[] grazers=new Vector4[GrazerLimit*3];
        readonly Vector3[] grazingSites=new Vector3[GrazerLimit];
        readonly int[] nearby=new int[GrazerLimit];
        int herd;
        readonly (float score,int x,int z)[] pending=new (float,int,int)[8];
        const float VerticalTreeScale=.56f;
        bool firstView;
        readonly bool[] approaching=new bool[Models];
        readonly Mesh[] stems=new Mesh[LinesPerSpecies];
        readonly Stack<FloraTrunk> unused=new();
        readonly Dictionary<(int world,uint seed,int x,int z),(Vector3 axis,float angle,float time,float rate)> fallen=new();
        readonly RaycastHit[] groundHits=new RaycastHit[16];
        readonly FloraWind windResponse=new();
        readonly FloraPress pressure=new();

        internal void Step(Vector3 sole,Vector3 forward) => pressure.Step(game,sole,forward);
        Texture2D canopy;
        byte[] crowns;
        bool changed;
        int span;
        Transform forest;
        MeshCollider shelf,ledges,cliffs;
        int world=-1;
        uint seed;
        RenderParams nearParams,farParams;
        double east,north;
        float height;
        bool synced;
        Vector3 cone;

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
            var home=game.weather.landscape.Find("Basalt shelf");
            shelf=home.Find("Tide pools").GetComponent<MeshCollider>();
            ledges=home.Find("Lava benches").GetComponent<MeshCollider>();
            cliffs=home.Find("Fractured basalt").GetComponent<MeshCollider>();
            nearParams=new RenderParams(leaves){shadowCastingMode=ShadowCastingMode.On,receiveShadows=true,
                lightProbeUsage=LightProbeUsage.Off};
            farParams=nearParams;
            farParams.shadowCastingMode=ShadowCastingMode.Off;
            for(int i=0;i<batches.Length;i++) batches[i]=new Batch(i/(3*LinesPerSpecies),grazers);
        }

        void ResetWorld()
        {
            pressure.Reset();
            Array.Clear(crowns,0,crowns.Length);
            Array.Clear(approaching,0,approaching.Length);
            PrewarmedMeshes=0;
            firstView=true;
            changed=true;
            foreach(var layer in layers)
                foreach(var patch in layer.patches) Release(patch);
            foreach(var batch in batches)
            {
                if(batch.mesh) Destroy(batch.mesh);
                batch.mesh=null;
            }
            foreach(var mesh in stems) if(mesh) Destroy(mesh);
            Array.Clear(stems,0,stems.Length);
            world=World;
            seed=Seed(world);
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

        // The survey island uses finer, irregular triangles. Its collider
        // also tells us where a lava bench has buried an otherwise good root.
        bool Ground(double x,double z,int species,out float y,out Vector3 normal)
        {
            y=0;
            normal=Vector3.up;
            if(world==0 && x*x+z*z<ShelfRadius*ShelfRadius)
            {
                if(!synced)
                {
                    // Weather moved the island in Update. Its collision mesh
                    // would otherwise be one physics step behind on approach.
                    Physics.SyncTransforms();
                    synced=true;
                }
                var t=shelf.transform;
                var ray=new Ray(t.TransformPoint((float)x,70,(float)z),-t.up);
                if(!shelf.Raycast(ray,out var bed,72)) return false;
                y=70-bed.distance;
                if(y<Waterline(x,z)-OpenOcean.Draft+.10f) return false;
                if(ledges.Raycast(ray,out _,bed.distance) || cliffs.Raycast(ray,out _,bed.distance)) return false;
                normal=t.InverseTransformDirection(bed.normal);
            }
            else
            {
                if(!CachedFloor(x,z,out y,out normal) || y<-.03f ||
                    OverlapsRock(x,z,species==0?.54f:.16f)) return false;
            }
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
        // Probe across the drip line once when the patch grows. The streamed
        // height atlas also contains the actual shelf's sampled elevations.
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
                if(!CachedFloor(x,z,out float y,out var normal) ||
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

        void Grow(Patch patch,int i,int j,int species,Layer layer)
        {
            int n=layer.rows;
            float spacing=layer.side/(float)n;
            double x=i*(double)layer.side,z=j*(double)layer.side;
            patch.x=i;
            patch.z=j;
            patch.count=0;
            for(int a=0;a<n*n;a++)
            {
                int row=a/n,col=a%n;
                uint state=SiteSeed(world,i*n+col,j*n+row)^unchecked(0xa341316cu*(uint)(species+1));
                if(state==0) state=1;
                float u=spacing*(col+.1f+.8f*Draw(ref state));
                float v=spacing*(row+.1f+.8f*Draw(ref state));
                double e=x+u,b=z+v;
                float growth=Habitat.Regrowth(e,b,species);
                if(growth<=.09f || !Ground(e,b,species,out var y,out var normal)) continue;
                // A seed jitters the sample location, never the decision to
                // grow. The same substrate vector paints the ground below.
                var habitat=Habitat.Sample(e,b,y,normal);
                int variant=species==4?habitat.ColonySize-1:habitat.Variety;
                if(species==4 ? variant<0 : !habitat.Suitable(species)) continue;
                if(species==0 && (world!=0 || e*e+b*b>=ShelfRadius*ShelfRadius) &&
                    !VisibleRoot(e,b)) continue;
                var point=Point(e/Radius,b/Radius);
                float vigour=species==4?habitat.Cracks:habitat.Soil;
                float scale=(.62f+.72f*Draw(ref state))*(.76f+.38f*vigour)*(.59f+.41f*growth);
                if(species==0 && !RootZone(e,b,y,scale)) continue;
                float lean=species==0?.12f:species==4?1:.78f;
                var tilt=Quaternion.FromToRotation(Vector3.up,Vector3.Lerp(Vector3.up,normal,lean));
                float yaw=360*Draw(ref state);
                int line=species==4?LineCount+variant:Line(species,variant,point,Draw(ref state));
                approaching[line]=true;
                patch.plants??=new Specimen[n*n];
                patch.plants[patch.count++]=new Specimen {
                    site=a, line=line, scale=scale,
                    root=new Vector3(u,y-(species==0?.17f:species==1?.068f:species==4?.020f:.032f)*scale,v),
                    rotation=tilt*Quaternion.AngleAxis(yaw,Vector3.up)
                };
            }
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

        internal void Fell(FloraTrunk tree,Vector3 normal)
        {
            Vector3 direction=forest.InverseTransformDirection(-normal);
            direction.y=0;
            direction=direction.sqrMagnitude<.001f?Vector3.forward:direction.normalized;
            var axis=Vector3.Cross(Vector3.up,direction);
            // Settle against the highest supporting grade along the trunk.
            float scale=tree.transform.localScale.y,angle=115;
            for(int i=2;i<=7;i++)
            {
                var start=tree.transform.position+forest.TransformDirection(direction*(i*scale)+Vector3.up*14);
                int hits=Physics.RaycastNonAlloc(start,-forest.up,groundHits,30);
                for(int j=0;j<hits;j++)
                {
                    var hit=groundHits[j];
                    if(hit.collider.name is not ("Tide pools" or "Lava benches" or "Fractured basalt" or "Ocean island")) continue;
                    float rise=14-hit.distance+scale*(i>=6?.68f:.12f);
                    angle=Mathf.Min(angle,Mathf.Atan2(i*scale,rise)*Mathf.Rad2Deg);
                }
            }
            if(!fallen.TryAdd((world,seed,tree.x,tree.z),(axis,angle,Time.time,tree.DropRate))) return;
            tree.shape.enabled=false;
            crowns[Slot(tree.z)*span+Slot(tree.x)]=1;
            changed=true;
        }

        void Tree(ref Specimen plant,Patch patch,int n,Vector3 root,float separation,ref Quaternion turn)
        {
            int x=patch.x*n+plant.site%n,z=patch.z*n+plant.site/n;
            bool falling=false,upright=true;
            if(fallen.Count!=0 && fallen.TryGetValue((world,seed,x,z),out var fall))
            {
                upright=false;
                float t=Mathf.Clamp01((Time.time-fall.time)*fall.rate);
                float progress=Mathf.Lerp(t*t,t*(2-t),Mathf.InverseLerp(.88f,4,fall.rate));
                turn=Quaternion.AngleAxis(fall.angle*progress,fall.axis)*turn;
                falling=t<1;
            }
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
            plant.solid.shape.enabled=!falling;
            if(upright) turn=plant.solid.Flex*turn;
            plant.solid.transform.SetLocalPositionAndRotation(root,turn);
        }

        // Match the detailed animal range. Pose data belongs to these draws
        // only, so it cannot leak into a viewer or a different planet.
        void Herd()
        {
            herd=0;
            var field=game.Fauna;
            if(field==null) return;
            var eye=game.eyes.transform.position;
            for(int i=0;i<field.Count && herd<GrazerLimit;i++)
            {
                var p=field[i];
                if((p.Position-eye).sqrMagnitude>54*54 || p.Scale<=0) continue;
                grazingSites[herd]=game.Rotation*p.Position;
                int j=3*herd++;
                grazers[j]=new Vector4(p.Position.x,p.Position.y,p.Position.z,p.Scale);
                grazers[j+1]=new Vector4(p.Forward.x,p.Forward.y,p.Forward.z,p.Graze);
                grazers[j+2]=new Vector4(p.Normal.x,p.Normal.y,p.Normal.z,p.Species);
            }
        }

        void Submit(int line,int lod,Matrix4x4 pose,float weight,int contact)
        {
            if(weight==0) return;
            var batch=batches[line*3+lod];
            if(!batch.mesh) batch.mesh=Build(line,lod);
            batch.Add(pose,lod==1?-weight:weight,contact,lod==2?farParams:nearParams);
        }

        // The two meshes draw complementary pixels. Keep the overlap narrow
        // enough to avoid holding the detailed silhouette for another ring.
        static float Blend(float from,float to,float value)
        {
            float t=Mathf.InverseLerp(from,to,value);
            return t*t*(3-2*t);
        }

        void DrawPatch(Patch patch,Layer layer,int species,Vector3 camera)
        {
            var offset=new Vector3((float)(patch.x*(double)layer.side-east),-height,
                (float)(patch.z*(double)layer.side-north));
            var inverse=forest.rotation;
            bool survey=cone==Vector3.zero;
            float margin=species==0?35:species==1?5:species==2?2.4f:1.6f;
            float age=Time.unscaledTime-patch.born;
            int local=0;
            if(species!=0 && species!=4)
                for(int i=0;i<herd;i++)
                {
                    var delta=grazingSites[i]-offset;
                    if(delta.x>=-4 && delta.x<=layer.side+4 && delta.z>=-4 && delta.z<=layer.side+4)
                        nearby[local++]=i;
                }
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                Vector3 p=plant.root+offset;
                var delta=p-camera;
                float distance=delta.sqrMagnitude;
                var turn=plant.rotation;
                if(species==0) Tree(ref plant,patch,layer.rows,p,Mathf.Min(distance,p.sqrMagnitude),ref turn);
                // Preserve the full physical collision ring. Tree crowns viewed
                // from above retain their silhouette well beyond ground range.
                float range=species==0 ? distance-(1-VerticalTreeScale*VerticalTreeScale)*delta.y*delta.y : distance;
                if(range>=layer.far*layer.far) continue;
                float projection=Vector3.Dot(delta,cone)+margin;
                if(!survey && (projection<0 || projection*projection<distance)) continue;
                float reach=Mathf.Sqrt(range)/layer.far;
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
                Submit(plant.line,lod,pose,coverage*(1-mix),contact);
                Submit(plant.line,lod+1,pose,coverage*mix,contact);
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
            var ahead=Vector2.ClampMagnitude(new Vector2(cone.x,cone.z),1)*Mathf.Min(12,side);
            float cap=layer.far+side*.8f, prefetch=layer.far+side*1.65f;
            int queued=0;
            for(int dz=-radius;dz<=radius;dz++)
            for(int dx=-radius;dx<=radius;dx++)
            {
                int i=x+dx,j=z+dz;
                var patch=layer.At(i,j);
                if(patch.x==i && patch.z==j) continue;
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
                if(world==0 && e*e+b*b<(ShelfRadius+side)*(ShelfRadius+side) && !shelf.gameObject.activeInHierarchy) continue;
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
            synced=false;
            var inv=Quaternion.Inverse(game.Rotation);
            forest.rotation=inv;
            windResponse.Apply(game.weather.LocalAir,inv);
            if(draw)
            {
                pressure.Apply(game,inv,east,north,height);
                Herd();
            }
            Shader.SetGlobalVector("_FloraEast",Axis(inv*Vector3.right,east));
            Shader.SetGlobalVector("_FloraNorth",Axis(inv*Vector3.forward,north));
            Shader.SetGlobalVector("_FloraUp",new Vector4((inv*Vector3.up).x,(inv*Vector3.up).y,(inv*Vector3.up).z,height));
            var camera=game.Rotation*game.eyes.transform.position;
            cone=Vector3.zero;
            if(viewer)
            {
                float tangent=Mathf.Tan(viewer.fieldOfView*.5f*Mathf.Deg2Rad);
                cone=game.Rotation*viewer.transform.forward*Mathf.Sqrt(1+tangent*tangent*(1+viewer.aspect*viewer.aspect));
            }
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
            }
        }

        void OnDisable()
        {
            pressure.Reset();
            Shader.SetGlobalFloat("_CanopySpan",0);
            if(forest) forest.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            foreach(var batch in batches) if(batch!=null && batch.mesh) Destroy(batch.mesh);
            foreach(var mesh in stems) if(mesh) Destroy(mesh);
            if(canopy) Destroy(canopy);
            if(forest) Destroy(forest.gameObject);
        }
    }
}
