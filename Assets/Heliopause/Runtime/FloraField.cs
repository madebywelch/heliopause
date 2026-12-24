using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Each layer has its own bounded, reusable grid. Sites are addressed by
    // integer cell coordinates rather than by generation order or camera pose.
    public sealed class FloraField : MonoBehaviour
    {
        public Expedition game;
        public Material leaves;
        public int Count(int species) => layers[species].visible;
        public int Felled => fallen.Count;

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
            public Specimen[] plants;
        }

        sealed class Layer
        {
            public readonly int side, rows, width;
            public readonly float near, mid, far;
            public readonly Patch[] patches;
            public int visible;
            public Layer(int species,int side,int rows,float near,float mid)
            {
                this.side=side;
                this.rows=rows;
                this.near=near;
                this.mid=mid;
                far=FloraGeometry.Range(species);
                width=2*Mathf.CeilToInt(far/side)+3;
                patches=new Patch[width*width];
                for(int i=0;i<patches.Length;i++) patches[i]=new Patch();
            }

            public Patch At(int x,int z) => patches[(z%width+width)%width*width+(x%width+width)%width];
        }

        sealed class Batch
        {
            public Mesh mesh;
            public int count;
            public readonly Matrix4x4[] poses;
            public Batch(int species) => poses=new Matrix4x4[species==3?500:species==2?256:128];
            public void Flush(RenderParams parameters)
            {
                if(count==0) return;
                Graphics.RenderMeshInstanced(parameters,mesh,0,poses,count);
                count=0;
            }
        }

        readonly Layer[] layers={
            new(0,64,11,35,100),new(1,32,11,18,50),new(2,16,15,12,30),new(3,8,22,8,17)
        };
        const int LinesPerSpecies=FloraLineage.Varieties*FloraLineage.Populations;
        const int LineCount=FloraLineage.SpeciesCount*LinesPerSpecies;
        readonly FloraLineage[] lines=new FloraLineage[LineCount];
        readonly Vector3[] basins=new Vector3[LineCount/FloraLineage.Populations];
        readonly Batch[] batches=new Batch[LineCount*3];
        readonly Mesh[] stems=new Mesh[LinesPerSpecies];
        readonly Stack<FloraTrunk> unused=new();
        readonly Dictionary<(int world,uint seed,int x,int z),(Vector3 axis,float angle,float time)> fallen=new();
        readonly RaycastHit[] groundHits=new RaycastHit[16];
        readonly FloraWind windResponse=new();
        Texture2D canopy;
        byte[] crowns;
        bool changed;
        int span;
        Transform forest;
        MeshCollider shelf,ledges,cliffs;
        Vector2 path;
        int world=-1;
        uint seed;
        RenderParams nearParams,farParams;
        double east,north;
        float height;
        bool synced;
        Vector3 cone;

        // Use long-term moisture rather than current rain. Stable in a storm
        // and continuous at the seam of the spherical weather domain.
        public static float Moisture(double east,double north)
        {
            var p=Point(east/Radius,north/Radius);
            var q=RotateBand(p*.00054f+(Vector3)Domain(World)*.013f);
            float water=.45f*Squall.Humidity(World)+.31f*Noise(q)+.24f*Noise(q*5.73f);
            return Mathf.Clamp01(water-.28f*Mathf.Abs(p.x)/(float)Radius);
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
            for(int i=0;i<batches.Length;i++) batches[i]=new Batch(i/(3*LinesPerSpecies));
        }

        void ResetWorld()
        {
            Array.Clear(crowns,0,crowns.Length);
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
            var dock=ShoreBuilder.RecorderPosition;
            path=new Vector2(dock.x,dock.z)-ShoreBuilder.Stair;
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

        // Neighbouring plants share a drainage basin, with enough individual
        // variation for mixed borders. Preserve the placement and yaw draws.
        static int Variant(Vector3 p,Vector3 offset,float wet,float soil,float individual)
        {
            float drainage=Noise(p*.019f+offset);
            float moisture=drainage+.34f*(wet-.57f)+.23f*(soil-1)+.18f*(individual-.5f);
            return moisture<.42f?1:moisture>.60f?2:0;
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

        float Regrowth(float x,float z,int species)
        {
            if(species==0 && (x*x+z*z<121 || Mathf.Abs(x)<5 && z>0 && z<36)) return 0;
            float room=species==0?4.7f:species==1?1.8f:0;
            float pad=new Vector2(x,(z+.55f)*.56f).magnitude-3.53f;
            var delta=new Vector2(x,z)-ShoreBuilder.Stair;
            delta-=path*Mathf.Clamp01(Vector2.Dot(path,delta)/path.sqrMagnitude);
            float distance=Mathf.Min(pad,delta.magnitude-.78f)-room;
            if(distance<=0 || distance>=3) return Mathf.Clamp01(distance);
            return Mathf.SmoothStep(0,1,distance/(.9f+2*Noise(new Vector3(x*.36f,z*.36f,0))));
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
                if(y<Waterline(x,z)-OpenOcean.Draft+.18f) return false;
                if(ledges.Raycast(ray,out _,bed.distance) || cliffs.Raycast(ray,out _,bed.distance)) return false;
                normal=t.InverseTransformDirection(bed.normal);
            }
            else
            {
                if(!TryFloor(x,z,out y) || y<.33f || OverlapsRock(x,z,species==0?.54f:.16f)) return false;
                // One-sided samples stay inside the same published terrain
                // cell, even if its neighbour has not finished streaming.
                float X=x/Spacing-Math.Floor(x/Spacing)<.5?.2f:-.2f;
                float Z=z/Spacing-Math.Floor(z/Spacing)<.5?.2f:-.2f;
                if(!TryFloor(x+X,z,out float along) || !TryFloor(x,z+Z,out float across)) return false;
                normal=new Vector3((y-along)/X,1,(y-across)/Z).normalized;
            }
            return normal.y>(species==0?.87f:.77f);
        }

        void Grow(Patch patch,int i,int j,int species,Layer layer)
        {
            int n=layer.rows;
            float spacing=layer.side/(float)n;
            double x=i*(double)layer.side,z=j*(double)layer.side;
            float wet=Moisture(x+layer.side*.5,z+layer.side*.5);
            var province=Province(x,z);
            float soil=province is Landform.SaltFlats or Landform.Dunes?.62f:1;
            float coverage=soil*Mathf.Lerp(.13f,.85f,wet);
            var offset=(Vector3)Domain(world)*.00091f;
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
                float chance=Draw(ref state);
                double e=x+u,b=z+v;
                var point=Point(e/Radius,b/Radius);
                var q=point*.047f+offset;
                float clump=Noise(q)*.63f+Noise(q*(species+.95f))*.37f;
                float density=coverage*Mathf.SmoothStep(.12f,1.47f,Mathf.InverseLerp(.28f,.68f,clump));
                float growth=world==0 && e*e+b*b<40*40?Regrowth((float)e,(float)b,species):1;
                if(chance>=density*growth*(species==0?.55f:species==3?1.45f:.94f)) continue;
                if(!Ground(e,b,species,out var y,out var normal)) continue;
                float scale=(.62f+.72f*Draw(ref state))*(.83f+.35f*clump)*(.59f+.41f*growth);
                var tilt=Quaternion.FromToRotation(Vector3.up,Vector3.Lerp(Vector3.up,normal,species==0?.12f:.78f));
                int variant=Variant(point,offset,wet,soil,Draw(ref state));
                float yaw=360*Draw(ref state);
                patch.plants??=new Specimen[n*n];
                patch.plants[patch.count++]=new Specimen {
                    site=a, line=Line(species,variant,point,Draw(ref state)), scale=scale,
                    root=new Vector3(u,y-(species==0?.17f:species==1?.068f:.032f)*scale,v),
                    rotation=tilt*Quaternion.AngleAxis(yaw,Vector3.up)
                };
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
            if(!fallen.TryAdd((world,seed,tree.x,tree.z),(axis,angle,Time.time))) return;
            tree.shape.enabled=false;
            crowns[Slot(tree.z)*span+Slot(tree.x)]=1;
            changed=true;
        }

        void Tree(ref Specimen plant,Patch patch,int n,Vector3 root,float separation,ref Quaternion turn)
        {
            int x=patch.x*n+plant.site%n,z=patch.z*n+plant.site/n;
            bool falling=false;
            if(fallen.Count!=0 && fallen.TryGetValue((world,seed,x,z),out var fall))
            {
                float t=Mathf.Clamp01((Time.time-fall.time)*.88f);
                turn=Quaternion.AngleAxis(fall.angle*t*t,fall.axis)*turn;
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
            plant.solid.transform.SetLocalPositionAndRotation(root,turn);
        }

        void DrawPatch(Patch patch,Layer layer,int species,Vector3 camera)
        {
            var offset=new Vector3((float)(patch.x*(double)layer.side-east),-height,
                (float)(patch.z*(double)layer.side-north));
            var inverse=forest.rotation;
            float margin=cone==Vector3.zero?layer.far:species==0?35:species==1?5:species==2?2.4f:1.6f;
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                Vector3 p=plant.root+offset;
                var delta=p-camera;
                float distance=delta.sqrMagnitude;
                var turn=plant.rotation;
                if(species==0) Tree(ref plant,patch,layer.rows,p,Mathf.Min(distance,p.sqrMagnitude),ref turn);
                if(distance>layer.far*layer.far) continue;
                // The collision ring stays intact behind the viewer. Include
                // extra room beyond the diagonal FOV for motion and shadows.
                float projection=Vector3.Dot(delta,cone)+margin;
                if(projection<0 || projection*projection<distance) continue;
                int lod=distance<layer.near*layer.near?0:distance<layer.mid*layer.mid?1:2;
                var batch=batches[plant.line*3+lod];
                if(!batch.mesh) batch.mesh=FloraGeometry.Build(lines[plant.line],lod);
                batch.poses[batch.count++]=Matrix4x4.TRS(inverse*p,inverse*turn,Vector3.one*plant.scale);
                if(batch.count==batch.poses.Length) batch.Flush(lod==2?farParams:nearParams);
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
            int budget=species==0?8:4;
            // Fill in widening rings, prioritising the immediate collision zone
            // before the forward edge. Never render a reused patch's last site.
            for(int ring=0;ring<=radius;ring++)
            for(int dz=-ring;dz<=ring;dz++)
            for(int dx=-ring;dx<=ring;dx++)
            {
                if(Math.Max(Math.Abs(dx),Math.Abs(dz))!=ring) continue;
                int i=x+dx,j=z+dz;
                var patch=layer.At(i,j);
                if(patch.x!=i || patch.z!=j)
                {
                    if(species==0 && patch.x!=int.MinValue) Record(patch,false);
                    Release(patch);
                    var delta=new Vector2((dx+.5f)*side-fx,(dz+.5f)*side-fz);
                    if(budget<=0 && !(species==0 && delta.sqrMagnitude<side*side)) continue;
                    if((delta-lead).sqrMagnitude>Mathf.Pow(layer.far+side*1.65f,2)
                        && delta.sqrMagnitude>Mathf.Pow(layer.far+side*.8f,2)) continue;
                    double e=(i+.5)*side,b=(j+.5)*side;
                    // Rock shoulders can extend up to 7 m into the next
                    // terrain tile. Wait for its footprints before planting.
                    double r=side*.5+8;
                    if(!TryFloor(e,b,out _) || !TryFloor(e-r,b-r,out _) || !TryFloor(e+r,b-r,out _)
                        || !TryFloor(e-r,b+r,out _) || !TryFloor(e+r,b+r,out _)) continue;
                    if(world==0 && e*e+b*b<Mathf.Pow(ShelfRadius+side,2) && !shelf.gameObject.activeInHierarchy) continue;
                    Grow(patch,i,j,species,layer);
                    if(species==0) Record(patch,true);
                    budget--;
                }
                if(draw) DrawPatch(patch,layer,species,camera);
            }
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
            foreach(var layer in layers) layer.visible=0;
            height=game.InOrbit?game.Altitude:game.Local.Position.y;
            var velocity=game.Local.Velocity;
            east=game.Latitude*Radius;
            north=game.SurfaceAngle*Radius;
            draw&=height<LocalRange;
            if(forest.gameObject.activeSelf!=draw) forest.gameObject.SetActive(draw);
            if(!NearApproach(height,velocity))
            {
                if(height<4200) Canopy(east,north,false);
                return;
            }
            if(world!=World || seed!=Seed(World)) ResetWorld();
            synced=false;
            var inv=Quaternion.Inverse(game.Rotation);
            forest.rotation=inv;
            windResponse.Apply(game.weather.Airflow,inv);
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
            if(height<4200) Canopy(target.east,target.north,draw);
            if(draw)
                for(int i=0;i<batches.Length;i++) batches[i].Flush(i%3==2?farParams:nearParams);
        }

        void OnDisable()
        {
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
