using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // The picture is local to this machine and follows its own camera. Nothing
    // about it is shared with a crew.
    [DisallowMultipleComponent, DefaultExecutionOrder(500)]
    public sealed class WetMirror : MonoBehaviour
    {
        // The fixed ship. Every camera sees this layer except the mirror's.
        internal const int Structure=8;
        // Only the mirror sees this one. It holds a cut of the few surfaces of
        // the ship that the glass can show, and the wearer's own helmet.
        internal const int Silvered=9;
        // From the glass to the far side of what it can show, and the washroom
        // before it: its ends, its door, and floor and ceiling.
        readonly struct Room
        {
            internal readonly float Reach, Door, Aft, Fore, Back, Front, Low, High;
            internal Room(float reach,float door,float aft,float fore,float back,float front,float low,float high) =>
                (Reach,Door,Aft,Fore,Back,Front,Low,High)=(reach,door,aft,fore,back,front,low,high);
        }
        static readonly Room cutter=new(7.25f,-1.15f,-3.96f,-2.66f,-5.4f,-1.45f,-.06f,2.6f), hauler=new(3.1f,-.236f,10.42f,11.17f,9,11.3f,1.3f,3.7f),
            // The door of the driller lies beside the glass, so all that can show stands within the reach.
            driller=new(1.3f,3,0,0,6.7f,9.4f,1.2f,3.9f);
        static Room Seen => Fleet.Active==ShipType.Turnstone ? driller : Fleet.Active.Plan!=null ? hauler : cutter;
        static float Reach => Seen.Reach;
        static readonly int ShoalId=Shader.PropertyToID("_MarineVisible");

        struct Cut
        {
            public MeshRenderer source,copy;
            public Mesh mesh;
        }

        // Anything whose own motion shows in the glass, and where it was drawn.
        struct Mover
        {
            public Transform part;
            public Vector3 at;
            public Quaternion along;
        }

        readonly Plane[] planes=new Plane[6];
        readonly RenderTexture[] pictures=new RenderTexture[2];
        readonly UniversalRenderPipeline.SingleCameraRequest request=new();
        readonly List<Cut> room=new();
        readonly List<Mover> movers=new();
        readonly List<MeshRenderer> suit=new();
        MaterialPropertyBlock look;
        Expedition game;
        MeshRenderer glass, view;
        Material original,silver,daylight;
        Bounds disc, hatch;
        Camera lens, country;
        Light sun;
        double nextFrame;
        bool shaded, shining;
        float scale;
        int waited;
        internal int Drawn { get; private set; }
        // The one place in first person where the player's own helmet is drawn.
        internal bool Reflecting => silver && glass.sharedMaterial==silver;

        internal static void Install(Expedition game)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            foreach(var part in game.Model.Parts)
            {
                if(part.Material!="Kestrel  /  Silvered glass") continue;
                var mirror=part.Renderer.gameObject.AddComponent<WetMirror>();
                mirror.game=game;
                mirror.glass=part.Renderer;
                mirror.original=part.Renderer.sharedMaterial;
                mirror.disc=part.Bounds;
                return;
            }
        }

        // The Blender disc faces +X in deck space. A virtual eye behind it
        // sees exactly the aperture, even when looking in from one side.
        // Its image right is -Z, matching the UVs on the silvered face.
        public static bool Frame(Camera lens,Transform mount,Bounds disc,Vector3 viewer)
        {
            var eye=mount.InverseTransformPoint(viewer);
            float depth=eye.x-disc.max.x;
            if(depth<.04f) return false;
            eye.x-=2*depth;
            lens.transform.SetPositionAndRotation(mount.TransformPoint(eye),
                mount.rotation*Quaternion.LookRotation(Vector3.right,Vector3.up));
            Through(lens,eye,disc,depth+.003f,depth+.003f+Reach);
            return true;
        }

        // Exactly what an eye that looks along +X sees through a flat opening.
        static void Through(Camera lens,Vector3 eye,Bounds opening,float near,float far)
        {
            float scale=near/(opening.max.x-eye.x);
            lens.nearClipPlane=near;
            lens.farClipPlane=far;
            lens.projectionMatrix=Matrix4x4.Frustum(
                (eye.z-opening.max.z)*scale,(eye.z-opening.min.z)*scale,
                (opening.min.y-eye.y)*scale,(opening.max.y-eye.y)*scale,near,far);
        }

        // Whether any ray from the glass can reach a box in deck space: all of
        // the washroom, then the lobby as it opens up beyond the doorway.
        public static bool Reaches(Bounds disc,Vector3 low,Vector3 high)
        {
            var room=Seen;
            float door=room.Door, aft=room.Aft, fore=room.Fore;
            if(high.x<disc.min.x || low.x>disc.max.x+Reach || high.y<room.Low || low.y>room.High) return false;
            if(low.x<door+.15f) return high.z>room.Back && low.z<room.Front;
            float beyond=(high.x-door)/(door-disc.max.x);
            return high.z>aft-beyond*(disc.max.z-aft) && low.z<fore+beyond*(fore-disc.min.z);
        }

        // Keep the triangles that the glass can show, in their own format.
        public static Mesh Trim(Mesh whole,Bounds disc)
        {
            using var held=Mesh.AcquireReadOnlyMeshData(whole);
            var from=held[0];
            using var points=new NativeArray<Vector3>(from.vertexCount,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            from.GetVertices(points);
            var place=new int[points.Length];
            var kept=new List<int>();
            // Each lamp on a shared part is a slot of its own, so the slots stay
            // where they are, even empty ones.
            var order=new List<int>[from.subMeshCount];
            for(int slot=0;slot<order.Length;slot++)
            {
                order[slot]=new List<int>();
                using var corners=new NativeArray<int>(from.GetSubMesh(slot).indexCount,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                from.GetIndices(corners,slot);
                for(int i=0;i<corners.Length;i+=3)
                {
                    Vector3 a=points[corners[i]], b=points[corners[i+1]], c=points[corners[i+2]];
                    if(!Reaches(disc,Vector3.Min(a,Vector3.Min(b,c)),Vector3.Max(a,Vector3.Max(b,c)))) continue;
                    for(int k=0;k<3;k++)
                    {
                        int v=corners[i+k];
                        if(place[v]==0) { kept.Add(v); place[v]=kept.Count; }
                        order[slot].Add(place[v]-1);
                    }
                }
            }
            if(kept.Count==0) return null;
            var mesh=new Mesh{name=whole.name+" in the mirror",hideFlags=HideFlags.HideAndDontSave};
            mesh.SetVertexBufferParams(kept.Count,whole.GetVertexAttributes());
            for(int stream=0;stream<from.vertexBufferCount;stream++)
            {
                int stride=from.GetVertexBufferStride(stream);
                var bytes=from.GetVertexData<byte>(stream);
                var packed=new NativeArray<byte>(kept.Count*stride,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                for(int i=0;i<kept.Count;i++) NativeArray<byte>.Copy(bytes,kept[i]*stride,packed,i*stride,stride);
                mesh.SetVertexBufferData(packed,0,0,packed.Length,stream);
                packed.Dispose();
            }
            mesh.indexFormat=kept.Count>ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.subMeshCount=order.Length;
            for(int slot=0;slot<order.Length;slot++) mesh.SetTriangles(order[slot],slot);
            // Raw vertex writes leave the outer bounds empty.
            var box=new Bounds(points[kept[0]],Vector3.zero);
            foreach(int v in kept) box.Encapsulate(points[v]);
            mesh.bounds=box;
            mesh.UploadMeshData(true);
            return mesh;
        }

        void Prepare()
        {
            var shader=Resources.Load<Shader>("WetMirror");
            if(!shader || !shader.isSupported) throw new InvalidOperationException("Missing wet room mirror shader");
            look=new MaterialPropertyBlock();
            sun=game.weather.daylight;
            lens=SideView.Make("Vanity reflection");
            for(int i=0;i<pictures.Length;i++)
            {
                int side=384<<i;
                pictures[i]=new RenderTexture(side,side,24,RenderTextureFormat.RGB111110Float,RenderTextureReadWrite.Linear)
                {
                    name="Vanity reflection "+side,wrapMode=TextureWrapMode.Clamp,antiAliasing=4,hideFlags=HideFlags.HideAndDontSave
                };
                if(!pictures[i].Create()) throw new InvalidOperationException("Could not allocate mirror target");
            }
            silver=new Material(shader){name=original.name};
            silver.SetVector("_Disc",new Vector4(disc.center.z,disc.center.y,1/disc.size.z,1/disc.size.y));
            Glaze(shader);
            Follow(game.eyes.transform);
            foreach(var part in game.suit.GetComponentsInChildren<MeshRenderer>(true)) Follow(part.transform);
            // Doors, drawers and people move, so the lens sees those directly.
            foreach(var part in game.Model.Parts)
            {
                if(part.Transform.parent!=game.Model.transform)
                {
                    if(Reaches(disc,part.Bounds.min,part.Bounds.max)) Follow(part.Transform.parent);
                    continue;
                }
                if(part.Renderer.gameObject.layer==0) part.Renderer.gameObject.layer=Structure;
                if(part.Renderer==glass || !Reaches(disc,part.Bounds.min,part.Bounds.max)) continue;
                var mesh=Trim(part.Renderer.GetComponent<MeshFilter>().sharedMesh,disc);
                if(!mesh) continue;
                var twin=new GameObject(mesh.name){layer=Silvered};
                twin.transform.SetParent(part.Transform,false);
                twin.AddComponent<MeshFilter>().sharedMesh=mesh;
                var copy=twin.AddComponent<MeshRenderer>();
                copy.shadowCastingMode=ShadowCastingMode.Off;
                room.Add(new Cut{source=part.Renderer,copy=copy,mesh=mesh});
            }
            game.eyes.cullingMask&=~(1<<Silvered);
            foreach(var probe in FindObjectsByType<ReflectionProbe>()) probe.cullingMask&=~(1<<Silvered);
            RenderPipelineManager.beginCameraRendering+=Shade;
            RenderPipelineManager.endCameraRendering+=Unshade;
        }

        // The country lies in sunlight, which the lens has to leave out. So an
        // open hatch gets a picture of its own on a pane across the outer sill.
        void Glaze(Shader shader)
        {
            country=SideView.Make("Vanity daylight");
            country.clearFlags=CameraClearFlags.Skybox;
            country.fieldOfView=60; // wide enough to choose the plants by
            country.aspect=1;
            request.destination=new RenderTexture(384,384,24,RenderTextureFormat.RGB111110Float,RenderTextureReadWrite.Linear)
            {
                name="Vanity daylight",wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave
            };
            if(!request.destination.Create()) throw new InvalidOperationException("Could not allocate mirror target");
            hatch=game.steps.HatchBounds;
            // The hauler's glass looks at the windows over bench and bunk.
            // The driller's sees no window, and its pane stays behind the lining.
            if(game.Hull.Plan!=null) hatch=game.Hull.Air.Airy ? new(new(0,2.3f,7.3f),Vector3.zero) : new(new(0,2.77f,11.3f),new(0,.5f,2.4f));
            hatch.SetMinMax(new(disc.max.x+Reach-.05f,hatch.min.y-.3f,hatch.min.z-.3f),
                new(disc.max.x+Reach-.05f,hatch.max.y+.3f,hatch.max.z+.3f));
            daylight=new Material(shader){name="Daylight"};
            daylight.SetVector("_Disc",new Vector4(hatch.center.z,hatch.center.y,1/hatch.size.z,1/hatch.size.y));
            daylight.SetTexture("_Reflection",request.destination);
            var (a,b)=(hatch.min,hatch.max);
            var pane=new Mesh{name="Daylight",hideFlags=HideFlags.HideAndDontSave,
                vertices=new[]{a,new Vector3(a.x,b.y,a.z),b,new Vector3(a.x,a.y,b.z)},triangles=new[]{0,3,2,0,2,1}};
            pane.UploadMeshData(true);
            var mount=new GameObject("Daylight"){layer=Silvered};
            mount.transform.SetParent(transform,false);
            mount.AddComponent<MeshFilter>().sharedMesh=pane;
            view=mount.AddComponent<MeshRenderer>();
            view.sharedMaterial=daylight;
            view.shadowCastingMode=ShadowCastingMode.Off;
        }

        // The country alone, through the opening as the lens sees it.
        void Overlook()
        {
            var eye=lens.transform.position;
            country.transform.SetPositionAndRotation(eye,lens.transform.rotation);
            eye=transform.InverseTransformPoint(eye);
            Through(country,eye,hatch,hatch.max.x-eye.x,1200);
            // The viewer may face away from every window.
            country.cullingMask=(game.eyes.cullingMask | Sightlines.Outdoors) & ~(1<<Structure | 1<<Silvered | 1<<FloraField.Scenery);
            // Fish are drawn into a picture that only fits the player's own view.
            float shoal=Shader.GetGlobalFloat(ShoalId);
            Shader.SetGlobalFloat(ShoalId,0);
            try
            {
                var flora=game.weather.GetComponent<FloraField>();
                if(flora) flora.Reflect(country);
                game.Fauna?.Reflect(country);
                game.Throng?.Reflect(country);
                SideView.Show(country,request);
            }
            finally { Shader.SetGlobalFloat(ShoalId,shoal); }
        }

        void Follow(Transform part)
        {
            if(!movers.Exists(m=>m.part==part)) movers.Add(new Mover{part=part});
        }

        // A millimetre moves the image by a pixel, so a step, a door or a hand
        // needs each frame. A person at rest only breathes.
        bool Moved()
        {
            if(game.Visor.Moving) return true;
            var level=Quaternion.Inverse(transform.rotation);
            foreach(var m in movers)
                if(m.part && ((transform.InverseTransformPoint(m.part.position)-m.at).sqrMagnitude>1e-6f ||
                    Quaternion.Angle(level*m.part.rotation,m.along)>.2f)) return true;
            // Someone else in the picture is never quite at rest.
            foreach(var other in BubbleHelmet.Worn)
            {
                if(other.transform.IsChildOf(game.transform)) continue;
                var at=transform.InverseTransformPoint(other.Eye);
                if(Reaches(disc,at-Vector3.one*.4f,at+Vector3.one*.4f)) return true;
            }
            return false;
        }

        void Remember()
        {
            var level=Quaternion.Inverse(transform.rotation);
            for(int i=0;i<movers.Count;i++)
            {
                var m=movers[i];
                if(!m.part) continue;
                (m.at,m.along)=(transform.InverseTransformPoint(m.part.position),level*m.part.rotation);
                movers[i]=m;
            }
        }

        // Without a shadow map the sun would shine through the hull. RenderScale
        // is meant for the window, and its filter costs more than it saves here.
        void Shade(ScriptableRenderContext context,Camera camera)
        {
            if(camera!=lens || shaded) return;
            var pipeline=UniversalRenderPipeline.asset;
            shaded=true;
            (scale,pipeline.renderScale)=(pipeline.renderScale,1);
            if(sun) (shining,sun.enabled)=(sun.enabled,false);
        }

        void Unshade(ScriptableRenderContext context,Camera camera)
        {
            if(camera!=lens || !shaded) return;
            shaded=false;
            UniversalRenderPipeline.asset.renderScale=scale;
            if(sun) sun.enabled=shining;
        }

        bool Visible(Camera eyes)
        {
            if(!glass.enabled || glass.forceRenderingOff || game.Exterior || !eyes.isActiveAndEnabled) return false;
            var from=eyes.transform.position;
            var delta=glass.bounds.center-from;
            if(delta.sqrMagnitude>Reach*Reach || Vector3.Dot(delta,transform.right)>=0) return false;
            GeometryUtility.CalculateFrustumPlanes(eyes,planes);
            if(!GeometryUtility.TestPlanesAABB(planes,glass.bounds)) return false;
            // A door jamb may cover the middle and leave an edge in view.
            float rim=.45f*disc.size.y;
            return Clear(delta) || Clear(delta+transform.forward*rim) || Clear(delta-transform.forward*rim) ||
                Clear(delta+transform.up*rim) || Clear(delta-transform.up*rim);

            bool Clear(Vector3 way) => !Physics.Raycast(from,way,way.magnitude-.04f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        void LateUpdate()
        {
            // The pipeline sets itself up with the first frames it draws. The
            // rehearsal has to use the shaders that the final one will.
            if(!game || !game.MayRehearse || waited<3 && ++waited<3) return;
            try
            {
                if(!lens)
                {
                    // Batch mode can run several updates before URP draws its first frame.
                    if(!VolumeManager.instance.isInitialized) return;
                    // Draw one picture while the ship is still loading. The
                    // first use of a shader variant takes far longer than a frame.
                    Prepare();
                    Draw(transform.TransformPoint(disc.center+Vector3.right*1.4f),1);
                    return;
                }
                lens.enabled=false;
                if(game.Halted) return;
                var eyes=game.eyes;
                if(!Visible(eyes))
                {
                    if(glass.sharedMaterial==silver) glass.sharedMaterial=original;
                    nextFrame=0;
                    return;
                }
                var from=eyes.transform.position;
                double now=Time.unscaledTimeAsDouble;
                // Every second frame at 60 while nothing moves but the water.
                if(now<nextFrame-.022 || now<nextFrame-.003 && !Moved()) return;
                float across=disc.size.y*eyes.pixelHeight/(2*Vector3.Distance(from,glass.bounds.center)*Mathf.Tan(eyes.fieldOfView*.5f*Mathf.Deg2Rad));
                if(!Draw(from,across>400 ? 1 : 0)) return;
                if(glass.sharedMaterial!=silver) glass.sharedMaterial=silver;
                Remember();
                nextFrame=now+1/30.0;
            }
            catch(Exception error)
            {
                Debug.LogWarning($"Vanity reflection disabled. {error.Message}",this);
                enabled=false;
            }
        }

        bool Draw(Vector3 viewer,int size)
        {
            if(!Frame(lens,transform,disc,viewer)) return false;
            lens.targetTexture=pictures[size];
            // The country lies behind the hull.
            lens.cullingMask=(game.eyes.cullingMask | 1<<Silvered) & ~(1<<Structure | 1<<FloraField.Scenery | Sightlines.Outdoors);
            // Every second picture of the glass is enough for the few degrees that
            // the hatch takes up behind the viewer.
            view.enabled=(game.Hull.Plan!=null ? game.joinery.WetProgress : game.HatchAperture)>0 || Drawn==0;
            if(view.enabled && Drawn%2==0) Overlook();
            SideView.Show(lens);
            foreach(var cut in room) Match(cut);
            if(Drawn++==0)
            {
                // The suit is put away behind the title and nobody looks at the
                // glass. Hold up both, or their shaders wait for the first look.
                var stage=Matrix4x4.Translate(viewer-(game.suit.position+Vector3.up*1.6f));
                foreach(var part in game.suit.GetComponentsInChildren<MeshRenderer>(true)) Submit(part,stage);
                glass.sharedMaterial=silver;
                Submit(glass,Matrix4x4.Translate(transform.right*.5f));
                glass.sharedMaterial=original;
                return true;
            }
            silver.SetTexture("_Reflection",pictures[size]);
            // A wearer never sees their own helmet, except in here.
            game.suit.GetComponentsInChildren(suit);
            foreach(var part in suit)
                if(part.enabled && !part.forceRenderingOff && part.shadowCastingMode==ShadowCastingMode.ShadowsOnly) Submit(part,Matrix4x4.identity);
            return true;
        }

        // Circuits, damage and a visit to another ship repaint or hide parts.
        void Match(in Cut cut)
        {
            var (source,copy)=(cut.source,cut.copy);
            bool shown=source.enabled && !source.forceRenderingOff && source.gameObject.activeInHierarchy;
            if(copy.enabled!=shown) copy.enabled=shown;
            if(!shown) return;
            int slots=cut.mesh.subMeshCount;
            if(copy.sharedMaterial!=source.sharedMaterial)
            {
                // A bent panel wears two more finishes on its torn edges.
                var paint=source.sharedMaterials;
                Array.Resize(ref paint,slots);
                copy.sharedMaterials=paint;
            }
            bool painted=source.HasPropertyBlock();
            if(!painted && !copy.HasPropertyBlock()) return;
            for(int slot=0;slot<slots;slot++)
            {
                if(painted) source.GetPropertyBlock(look,slot);
                copy.SetPropertyBlock(painted ? look : null,slot);
            }
        }

        void Submit(MeshRenderer source,Matrix4x4 stage)
        {
            var mesh=source.GetComponent<MeshFilter>().sharedMesh;
            var paint=source.sharedMaterials;
            for(int i=0;i<paint.Length;i++)
                Graphics.RenderMesh(new RenderParams(paint[i])
                {
                    layer=Silvered,renderingLayerMask=source.renderingLayerMask,
                    reflectionProbeUsage=source.reflectionProbeUsage,rendererShaderUserValue=source.GetShaderUserValue()
                },mesh,i,stage*source.localToWorldMatrix);
        }

        void OnDisable()
        {
            if(silver && glass && glass.sharedMaterial==silver) glass.sharedMaterial=original;
            RenderPipelineManager.beginCameraRendering-=Shade;
            RenderPipelineManager.endCameraRendering-=Unshade;
            if(lens) Destroy(lens.gameObject);
            if(silver) Destroy(silver);
            if(country) Destroy(country.gameObject);
            if(daylight) Destroy(daylight);
            if(view)
            {
                Destroy(view.GetComponent<MeshFilter>().sharedMesh);
                Destroy(view.gameObject);
            }
            if(request.destination)
            {
                request.destination.Release();
                Destroy(request.destination);
                request.destination=null;
            }
            lens=null;
            silver=null;
            nextFrame=0;
            foreach(var cut in room)
            {
                if(cut.copy) Destroy(cut.copy.gameObject);
                Destroy(cut.mesh);
            }
            room.Clear();
            movers.Clear();
            for(int i=0;i<pictures.Length;i++)
            {
                if(!pictures[i]) continue;
                pictures[i].Release();
                Destroy(pictures[i]);
                pictures[i]=null;
            }
        }
    }
}
