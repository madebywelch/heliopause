using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // What the rain does where it lands. The streaks end on the ship by the
    // picture in RainShelter. Here a sample of the same rain is traced to the
    // hull, the ground and the trike close to the eye for spray, film and
    // beads. All rays run on worker threads and are read a frame later.
    // Keep weather queries out of walking, flight and interaction raycasts.
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class RainContact : MonoBehaviour
    {
        const int RainLayer = 2; // Ignore Raycast
        const int Films = 448, Sprays = 1024, Rays = 1024;
        // Film and spray have faded out at this distance. See Rain.shader.
        const float Sight = 21, Near = 6;
        // More strikes than streaks at the feet and on the trike, where each
        // one is a few pixels tall.
        const float Close = 3;
        readonly List<(MeshFilter source, MeshCollider surface, Mesh pristine, Transform parent, Transform proxy, bool plate)> skin = new();
        readonly RaycastHit[] contacts = new RaycastHit[8];
        readonly System.Random random = new(597);
        ParticleSystem rain, runoff;
        ParticleSystemRenderer streaks;
        Transform surfaces;
        BoxCollider liner, aft, cargo;
        Expedition player;
        // A coarse copy of a hull with a plan, hung on the same moving bodies.
        KestrelModel coarse;
        Renderer shell;
        enum Surface : byte { Fitting, Plating, Glass, SideGlass, Liner }
        readonly Dictionary<EntityId,Surface> surface = new();
        readonly List<Collider> catchment = new();
        // Every sealed room, where no water belongs.
        readonly List<Bounds> rooms = new();
        RainShelter shelter;
        static readonly int Path=Shader.PropertyToID("_RainDown");
        bool kestrel;
        float paneRadius; // Maximum visible radius in atlas tiles, zero when dry in Glass.shader.
        // One optical sample per tile, with the centre encoded at
        // sub-millimetre precision. Only real strikes on glazing seed beads.
        const int Columns=320;
        int rows;
        bool swift;
        internal int ForwardHits { get; private set; }
        internal int FineHits { get; private set; }
        int fineCount;
        internal int FineCount => fineCount;
        static readonly int GlassMap=Shader.PropertyToID("_PaneRain");
        Color32[] map;
        Texture2D glass;
        struct Bead
        {
            public Vector3 point,normal,velocity,next;
            public float wait,life,radius;
            public bool fine;
            public int ray;
        }
        Bead[] beads;
        int beadCount;
        HullDamage damage;
        int openings;
        Material water;
        HatchRain hatch, stern;
        float rainAmount, paneWater=1;
        Vector3 paneWind;
        Vector3 down = Vector3.down, wind;
        public int IngressCount => (hatch?.IngressCount ?? 0)+(stern?.IngressCount ?? 0);
        public int SillDrips => (hatch?.SillDrips ?? 0)+(stern?.SillDrips ?? 0);
        public int DeckHits => (hatch?.DeckHits ?? 0)+(stern?.DeckHits ?? 0);
        public int BodyHits => (hatch?.BodyHits ?? 0)+(stern?.BodyHits ?? 0);
        public int Impacts { get; private set; }
        public int RunoffCount { get; private set; }
        public int DripCount { get; private set; }

        struct Drop
        {
            // Carry is the speed of the vehicle it was struck from.
            public Vector3 point, normal, velocity, carry;
            // Clear is how many seconds of its way a ray has found empty.
            public float seconds, size, trail, height, clear;
            // A drip is long enough in the air to meet the ship again.
            public bool onHull, drip;
            public int ray;
        }
        // Film clings to a surface and follows it. Spray flies for a moment.
        readonly Drop[] films = new Drop[Films], sprays = new Drop[Sprays];
        readonly ParticleSystem.Particle[] view = new ParticleSystem.Particle[Films+Sprays];
        int filmCount, sprayCount;

        NativeArray<RaycastCommand> rays;
        NativeArray<RaycastHit> results;
        JobHandle tracing;
        // The first rays are strikes on the ship, then strikes on the ground.
        int rayCount, shipRays, paneRays, groundRays;
        float paneCarry;
        float flux, shipCarry, groundCarry, trikeCarry;
        Vector3 trikeWas;

        public void Initialize(Expedition game,KestrelModel model=null)
        {
            player=game;
            if(!model) model=game.Model;
            damage = game.damage;
            kestrel = model;
            swift = model && model.Type==ShipType.Swift;
            // 16 cells per metre on Swift instead of 10, same 17 mm optical radius.
            paneRadius = swift ? .272f : .04f;
            rows = swift ? 64 : 32;
            map = new Color32[Columns*rows];
            beads = new Bead[swift ? 2304 : 256];
            rain = GetComponent<ParticleSystem>();
            surfaces = new GameObject("Rain catchment").transform;
            // Fast crosswind can pass through a hairline panel gap. The
            // pressure liner absorbs it without producing an interior splash.
            BoxCollider Liner(string name,Vector3 center,Vector3 size)
            {
                var box = new GameObject(name) { layer = RainLayer }.AddComponent<BoxCollider>();
                box.transform.SetParent(surfaces,false);
                box.excludeLayers = ~0;
                box.center = center;
                box.size = size;
                Expose(box,Surface.Liner);
                rooms.Add(new Bounds(center,size));
                return box;
            }
            void Expose(Collider shape,Surface kind)
            {
                catchment.Add(shape);
                surface.Add(shape.GetEntityId(),kind);
            }
            void Catch(MeshFilter source, Mesh pristine, bool plate, bool pane)
            {
                if(!pristine) return;
                // Keep catchment colliders out of collision and debris meshes.
                var node = new GameObject("Catch "+source.name) { layer = RainLayer };
                node.transform.SetParent(surfaces,false);
                var shape = node.AddComponent<MeshCollider>();
                shape.excludeLayers = ~0;
                Expose(shape,plate ? Surface.Plating : !pane ? Surface.Fitting :
                    !kestrel && source.name=="WindowSide" ? Surface.SideGlass : Surface.Glass);
                skin.Add((source,shape,pristine,source.transform,node.transform,plate));
            }
            if(kestrel && model.Rig!=null)
            {
                var dry=model.Type.Walls.Dry;
                liner=Liner("Pressure liner",dry[0].center,dry[0].size);
                aft=cargo=Liner("Cargo rain liner",dry[1].center,dry[1].size);
                for(int i=2;i<dry.Length;i++) Liner("Room liner",dry[i].center,dry[i].size);
                // A near level has the outline of the full one and a fifth of its
                // triangles. Whether it is drawn is decided elsewhere.
                coarse=model.Level(model.Type.Catchment);
                foreach(var part in coarse.Parts)
                {
                    bool pane=HullSkin.Clear(part);
                    Catch(part.Transform.GetComponent<MeshFilter>(),part.Mesh,!pane && part.Parent=="",pane);
                    if(!shell && part.Parent=="") shell=part.Renderer;
                }
            }
            else if(kestrel)
            {
                // Stop at the inboard face of the two sliding leaves. A
                // single rectangular liner would occlude the boarding well.
                liner=Liner("Pressure liner",new(-.52f,1.03f,-1.97f),new(6.26f,2.32f,6.9f));
                aft=Liner("Engineering liner",new(0,1,-7.50f),new(4.1f,2.12f,4.34f));
                Liner("Lounge liner",new(0,1,2.61f),new(7.06f,2.20f,7.92f));
                Liner("Bridge liner",new(0,1,7.56f),new(5.62f,2.12f,3.63f));
                Liner("Bow liner",new(0,.92f,10.21f),new(3.92f,1.95f,3.14f));
                // A visiting pilot keeps the animated boarding assembly and
                // glazing while the pressure skin follows the hosted ship.
                foreach(var part in model.Parts)
                {
                    if(!WeatherShell.Pressure(part) || part.Material=="K / silica laminate") continue;
                    if(!shell) shell=part.Renderer;
                    Catch(part.Transform.GetComponent<MeshFilter>(),part.Mesh,true,false);
                }
                foreach(var part in game.Model.Parts)
                {
                    bool pane=part.Material=="K / silica laminate" && WeatherShell.Pressure(part);
                    if(!pane && !part.Path.StartsWith("Kestrel/Boarding",System.StringComparison.Ordinal)) continue;
                    Catch(part.Transform.GetComponent<MeshFilter>(),part.Mesh,false,pane);
                }
            }
            else
            {
                var hull = damage.skin.transform;
                liner = Liner("Pressure liner",new(0,1.16f,-.23f),new(3.53f,2.68f,8.62f));
                aft = Liner("Engineering liner",new(0,1.06f,-5.30f),new(2.64f,2.40f,1.80f));
                shell = hull.Find("Hull").GetComponent<Renderer>();
                foreach(var source in hull.GetComponentsInChildren<MeshFilter>(true))
                    Catch(source,ShipDetail.PhysicalMesh(source),source.transform==shell.transform,
                        source.name=="WindowFront" || source.name=="WindowSide");
            }
            edits = new SkinEdit[skin.Count];
            SyncSkin();

            // The emitter moves upwind relative to the camera. Its bounds
            // can leave the frustum while drops are still crossing the hull.
            var weather = rain.main;
            weather.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            weather.playOnAwake = false;
            weather.startSize = new ParticleSystem.MinMaxCurve(.0045f,.013f);
            glass = new Texture2D(Columns,rows,TextureFormat.RGBA32,false,true)
                { name="Rain on pressure glass",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp };
            Publish();
            streaks = rain.GetComponent<ParticleSystemRenderer>();
            streaks.minParticleSize = .00105f;
            // Unity can retain a killed particle at the contact position
            // until the following simulation step. Never draw its last streak.
            var fade = new Gradient();
            fade.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(1,.98f),new GradientAlphaKey(0,1)});
            var lifetime = rain.colorOverLifetime;
            lifetime.enabled = true;
            lifetime.color = fade;
            shelter = new RainShelter(streaks.sharedMaterial);
            // Compile its pipeline behind the title, not with the first shower.
            shelter.Draw(Vector3.down,catchment);
            shelter.Clear();
            rays = new NativeArray<RaycastCommand>(Rays,Allocator.Persistent);
            results = new NativeArray<RaycastHit>(Rays,Allocator.Persistent);

            water = new Material(streaks.sharedMaterial);
            water.SetFloat("_Runoff",1);
            water.SetVector("_BayMin",aft.center-aft.size*.5f);
            water.SetVector("_BayMax",aft.center+aft.size*.5f);
            runoff = Droplets(surfaces,"Spray and runoff",water,Films+Sprays,.064f);
            hatch = new HatchRain(game,liner,water);
            if(cargo) stern = new HatchRain(game,cargo,water,true);
        }

        internal static ParticleSystem Droplets(Transform parent,string name,Material material,int capacity,float stretch)
        {
            var node = new GameObject(name);
            node.transform.SetParent(parent,false);
            var system = node.AddComponent<ParticleSystem>();
            system.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.maxParticles = capacity;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.enabled = false;
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = stretch>0 ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.HorizontalBillboard;
            renderer.velocityScale = stretch;
            // Below a pixel wide, a long drip breaks up into dashes.
            if(stretch>0) renderer.minParticleSize = .0009f;
            renderer.lengthScale = 1;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            // Streaks are driven by the collision solver. Only stationary
            // impressions on the deck age through the particle system.
            system.Play();
            if(stretch>0) system.Pause();
            return system;
        }

        bool stirred;
        bool moved { get=>stirred; set { stirred=value; if(value) Version++; } }
        // For the pictures that Snowfall takes of the same skin.
        internal int Version { get; private set; }
        internal List<Collider> Catchment => catchment;
        internal BoxCollider Hold => cargo;
        internal void Sync() => SyncSkin();
        // Share of the strikes that are flakes. They stay where they land, and
        // only warm glass turns them into drops.
        internal float Flakes { get; set; }

        struct SkinEdit
        {
            public MeshCollider shape;
            public Transform proxy;
            public bool toggle, active, move, resize, recook;
            public Vector3 position, scale;
            public Quaternion rotation;
            public Mesh mesh;
        }
        SkinEdit[] edits;

        void SyncSkin()
        {
            // Inspect the whole skin while last frame's rays run. Each part
            // has its own proxy, so no read depends on another part's edit.
            int count = 0;
            bool struck = damage && damage.LeakCount != openings;
            if(struck) openings = damage.LeakCount;
            foreach(var (source,shape,pristine,parent,proxy,plate) in skin)
            {
                bool active = source && source.gameObject.activeInHierarchy;
                bool toggle = shape.enabled != active;
                if(!active)
                {
                    if(toggle) edits[count++] = new SkinEdit { shape=shape, toggle=true };
                    continue;
                }
                parent.GetPositionAndRotation(out var position,out var rotation);
                proxy.GetPositionAndRotation(out var oldPosition,out var oldRotation);
                bool move = oldPosition != position || oldRotation != rotation;
                var scale = parent.lossyScale;
                bool resize = proxy.localScale != scale;
                // Keep plating stable through corrosion. Recook broken panes
                // only when a new opening actually cuts their mesh.
                var mesh = plate || source.sharedMesh == pristine
                    ? pristine : ShipDetail.PhysicalMesh(source);
                bool recook = shape.sharedMesh != mesh || struck && mesh != pristine;
                if(toggle || move || resize || recook)
                    edits[count++] = new SkinEdit {
                        shape=shape, toggle=toggle, active=true, proxy=proxy,
                        move=move, position=position, rotation=rotation,
                        resize=resize, scale=scale, recook=recook, mesh=mesh
                    };
            }
            if(count==0) return;
            tracing.Complete();
            for(int i=0;i<count;i++)
            {
                ref var edit = ref edits[i];
                if(edit.toggle) edit.shape.enabled = edit.active;
                if(edit.move) edit.proxy.SetPositionAndRotation(edit.position,edit.rotation);
                if(edit.resize) edit.proxy.localScale = edit.scale;
                if(edit.recook) edit.shape.sharedMesh = edit.mesh;
                if(edit.toggle || edit.move || edit.recook) moved = true;
                edit = default;
            }
        }

        // The flux is the visible rain, in drops per square metre and second.
        public void SetFlow(Vector3 gravityDirection,Vector3 rainVelocity,float amount=1,float dropFlux=0,
            Vector3? airflow=null,float remaining=1)
        {
            rainAmount = amount;
            flux = dropFlux;
            down = gravityDirection;
            wind = rainVelocity - down*Squall.RainSpeed;
            // The particle emitter caps speed to keep collisions local.
            paneWind = airflow ?? wind;
            paneWater = remaining;
            streaks.velocityScale = Mathf.Min(.016f,.42f/Mathf.Max(1,rainVelocity.magnitude));
            SyncSkin();
            // Prewarm only after the rain catchment is active and in position.
            if(!rain.isPlaying)
            {
                Physics.SyncTransforms();
                rain.Play();
            }
        }

        // The player also ignores interaction rays. Keep only our wet surfaces.
        public bool Trace(Vector3 from,Vector3 to,out RaycastHit hit)
        {
            var delta = to-from;
            float length = delta.magnitude;
            hit = default;
            if(length < .00001f) return false;
            int n = Physics.RaycastNonAlloc(from,delta/length,contacts,length,1 << RainLayer,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var candidate = contacts[i];
                if(candidate.distance > length || candidate.transform.parent != surfaces) continue;
                if(candidate.collider==liner && hatch.Aperture(candidate.point)) continue;
                if(candidate.collider==cargo && stern.Aperture(candidate.point)) continue;
                hit = candidate;
                length = hit.distance;
            }
            return hit.collider;
        }

        struct Cooker : IJobParallelFor
        {
            [ReadOnly] internal NativeArray<EntityId> Meshes;
            internal MeshColliderCookingOptions Options;
            public void Execute(int i) => Physics.BakeMesh(Meshes[i],false,Options);
        }
        NativeArray<EntityId> raw;
        JobHandle cooking;
        bool cooked;

        // The skin is only cooked when it first rains, which stops the game. A pilot
        // on the way out needs it too, so do it on the side while the air goes out.
        internal void Cook()
        {
            if(cooked || raw.IsCreated || skin.Count==0) return;
            raw=new(skin.Count,Allocator.Persistent);
            for(int i=0;i<raw.Length;i++) raw[i]=skin[i].pristine.GetEntityId();
            cooking=new Cooker { Meshes=raw,Options=skin[0].surface.cookingOptions }.Schedule(raw.Length,1);
            JobHandle.ScheduleBatchedJobs();
        }

        internal void Rest() { if(surfaces && !isActiveAndEnabled) surfaces.gameObject.SetActive(false); }

        // The outer plates alone, for a glove that wants to lie on them.
        internal bool Plate(Vector3 from,Vector3 to,out RaycastHit hit)
        {
            hit=default;
            if(!cooked)
            {
                if(!raw.IsCreated || !cooking.IsCompleted) return false;
                cooking.Complete();
                raw.Dispose();
                SyncSkin();
                cooked=true;
            }
            // Without rain the whole catchment is asleep.
            if(!surfaces.gameObject.activeSelf)
            {
                surfaces.gameObject.SetActive(true);
                Physics.SyncTransforms();
            }
            if(!Trace(from,to,out hit) || surface.GetValueOrDefault(hit.colliderEntityId)!=Surface.Plating) return false;
            // The catchment keeps its rest shape. A glove goes down into the dent.
            var bent=damage.skin.WetSurface(hit.point);
            hit.distance+=Vector3.Dot(bent-hit.point,(to-from).normalized);
            hit.point=bent;
            return true;
        }

        float Sample() => (float)random.NextDouble();

        // Only the outer ply of the observation window can collect rain.
        // The curved front canopy is a single sheet with two-sided rendering.
        static bool Exposed(Surface kind,Vector3 normal) =>
            kind==Surface.Glass || kind==Surface.SideGlass && normal.x>.5f;

        void LandOnGlass(Vector3 point,Vector3 normal,bool draining,bool fine=false)
        {
            // Reserve the original pool for runoff and moving drops.
            if(fine ? fineCount>=2048 : beadCount-fineCount>=256) return;
            if(fine) fineCount++;
            float r=draining ? .76f+.24f*Sample() : Sample();
            beads[beadCount++]=new Bead {
                point=point, normal=normal, fine=fine, ray=-1,
                radius=fine ? .0012f+.00095f*r : .00085f+.0029f*r*r,
                life=3+7*Sample(), wait=draining ? 0 : !fine && r>.68f ? .18f+2*Sample() : 12
            };
        }

        static readonly QueryParameters Skin=new(1<<RainLayer,false,QueryTriggerInteraction.Ignore),
            Land=new(Physics.DefaultRaycastLayers|1<<RainLayer,false,QueryTriggerInteraction.Ignore);

        int Cast(Vector3 from,Vector3 direction,float length,QueryParameters query)
        {
            if(rayCount==Rays) return -1;
            rays[rayCount]=new RaycastCommand(from,direction,query,length);
            return rayCount++;
        }

        int Cast(Vector3 from,Vector3 to)
        {
            var delta=to-from;
            float length=delta.magnitude;
            return Cast(from,delta/length,length,Skin);
        }

        bool Struck(int ray,out RaycastHit hit,out Surface kind)
        {
            hit=results[ray];
            return surface.TryGetValue(hit.colliderEntityId,out kind);
        }

        void Fly(in Drop drop)
        {
            if(sprayCount<Sprays) sprays[sprayCount++]=drop;
        }

        // A drop breaks into more pieces where they can be told apart. Each is
        // smaller then, with a short trail, or it reads as a white chevron.
        void Splash(Vector3 point,Vector3 normal,Vector3 velocity,Vector3 carry,bool onHull=false)
        {
            float range=(point-player.eyes.transform.position).sqrMagnitude;
            int pieces=range<9 ? 4 : range<25 ? 2 : 1;
            for(int i=0;i<pieces;i++)
            {
                var fan=range<25 ? Vector3.ProjectOnPlane(new Vector3(Sample()-.5f,Sample()-.5f,Sample()-.5f),normal)*1.8f : Vector3.zero;
                Fly(new Drop {
                    point = point + normal*.006f,
                    normal = normal,
                    height = .006f,
                    onHull = onHull,
                    carry = carry,
                    velocity = carry + fan + normal*(.32f+Sample()*.81f)+Vector3.ProjectOnPlane(velocity,normal)*.05f,
                    seconds = .05f+Sample()*.08f,
                    size = (.009f+.01f*Sample())*(pieces==4 ? .42f : pieces==2 ? .65f : 1),
                    trail = pieces==4 ? .3f : pieces==2 ? .55f : 1
                });
            }
        }

        void Strike(in RaycastHit hit,Surface kind,Vector3 velocity)
        {
            if(Flakes>0 && kind is not (Surface.Glass or Surface.SideGlass) && Sample()<Flakes) return;
            if(kind==Surface.Liner)
            {
                var opening=hit.collider==liner ? hatch : cargo && hit.collider==cargo ? stern : null;
                opening?.Admit(hit.point,velocity);
                return;
            }
            Impacts++;
            if(kind is Surface.Glass or Surface.SideGlass)
            {
                if(Exposed(kind,hit.normal))
                {
                    if(swift && hit.point.z>3) ForwardHits++;
                    LandOnGlass(hit.point,hit.normal,false);
                }
                return;
            }
            if(Sample()>=.19f) Splash(hit.point,hit.normal,velocity,Vector3.zero,kind==Surface.Plating);
            else if(filmCount<Films)
            {
                films[filmCount++]=new Drop {
                    point = hit.point + hit.normal*.006f,
                    onHull = kind==Surface.Plating,
                    normal = hit.normal,
                    velocity = Vector3.ProjectOnPlane(velocity,hit.normal)*.021f,
                    seconds = 1.2f+2*Sample(),
                    size = .007f+.007f*Sample(),
                    trail = 1,
                    ray = -1
                };
                RunoffCount++;
            }
        }

        // Read what the rays of the frame before have met.
        void Resolve(Vector3 velocity)
        {
            tracing.Complete();
            for(int i=0;i<beadCount;i++)
            {
                ref var b=ref beads[i];
                if(b.ray<0) continue;
                if(Struck(b.ray,out var hit,out var kind) && Exposed(kind,hit.normal))
                {
                    b.next=hit.point;
                    b.normal=hit.normal;
                }
                else b.life=0;
            }
            for(int i=sprayCount-1;i>=0;i--)
            {
                ref var drop=ref sprays[i];
                if(!drop.drip || drop.ray<0) continue;
                if(Struck(drop.ray,out _,out _)) drop=sprays[--sprayCount];
                else drop.ray=-1;
            }
            for(int i=filmCount-1;i>=0;i--)
            {
                ref var drop=ref films[i];
                if(drop.ray<0) continue;
                bool held=Struck(drop.ray,out var hit,out var kind) &&
                    !(kind==Surface.Liner && (hatch.Aperture(hit.point) || cargo && stern.Aperture(hit.point)));
                drop.ray=-1;
                if(!held) Detach(i);
                // Rain collected on the metal brow can drain onto a
                // sheltered pane even when the wind is blowing away from it.
                else if(Exposed(kind,hit.normal))
                {
                    LandOnGlass(hit.point,hit.normal,true);
                    drop=films[--filmCount];
                }
                else
                {
                    drop.normal = hit.normal;
                    drop.onHull = kind==Surface.Plating;
                    drop.point = hit.point + drop.normal*.006f;
                    drop.velocity = Vector3.ProjectOnPlane(drop.velocity,drop.normal);
                    if(Indoors(drop.point)) drop=films[--filmCount];
                }
            }
            for(int i=0;i<shipRays;i++)
                if(Struck(i,out var hit,out var kind)) Strike(hit,kind,velocity);
            for(int i=shipRays;i<paneRays;i++)
                if(Struck(i,out var pane,out var surfaceKind) && pane.point.z>3 && Exposed(surfaceKind,pane.normal))
                {
                    FineHits++;
                    LandOnGlass(pane.point,pane.normal,false,true);
                }
            for(int i=paneRays;i<groundRays;i++)
            {
                // The ship takes its own strikes from the finer skin above.
                if(Struck(i,out var hit,out _) || hit.collider is not MeshCollider ground) continue;
                var t=ground.transform;
                if(!t.IsChildOf(damage.transform))
                    Splash(hit.point,hit.normal,velocity,Vector3.zero);
            }
            rayCount=shipRays=paneRays=groundRays=0;
        }

        // The liners stop at head height, a metre below the skin of the roof. What
        // fell through a seam of the skin was seen on its way down to them.
        bool Indoors(Vector3 point)
        {
            foreach(var room in rooms) if(room.Contains(point)) return true;
            return kestrel ? player.weather.sea.Behind(point) : WeatherShell.Barrel(point)<-.05f;
        }

        // Once airborne, a bead leaves the displaced surface.
        void Detach(int i)
        {
            ref var drop=ref films[i];
            if(drop.onHull) drop.point=damage.skin.WetSurface(drop.point);
            drop.onHull=false;
            drop.drip=true;
            drop.clear=0;
            drop.seconds=Mathf.Min(drop.seconds,.81f);
            Fly(drop);
            drop=films[--filmCount];
            DripCount++;
        }

        // Take the visible rain as a sample of lines. Skip those that end
        // where no eye can tell, so distance from the ship costs nothing.
        void Fall(float dt,Vector3 velocity)
        {
            var eye=player.eyes.transform.position;
            var along=shelter.Down;
            var box=shelter.Extent;
            var aside=eye-shelter.Centre;
            shipCarry=Mathf.Min(shipCarry+flux*4*box.x*box.y*dt,Rays/4);
            bool aboard=Mathf.Abs(Vector3.Dot(aside,shelter.Across))<box.x+Sight &&
                Mathf.Abs(Vector3.Dot(aside,shelter.Along))<box.y+Sight;
            if(!aboard) shipCarry=0;
            for(;shipCarry>=1;shipCarry--)
            {
                var p=shelter.Centre+shelter.Across*(box.x*(2*Sample()-1))+shelter.Along*(box.y*(2*Sample()-1))-along*box.z;
                if(Vector3.ProjectOnPlane(p-eye,along).sqrMagnitude<Sight*Sight) Cast(p,along,2*box.z,Skin);
            }
            shipRays=rayCount;
            // Sample the fine rain that sticks between the larger visible streaks.
            // Cover the bow from upwind so the roof, frame and broken glass
            // reject the same paths as they do for full-size drops.
            if(swift && aboard && flux>0)
            {
                const float span=4.6f;
                var bow=new Vector3(0,1.7f,3.8f);
                var start=bow-along*(box.z+Vector3.Dot(bow-shelter.Centre,along));
                paneCarry=Mathf.Min(128,paneCarry+16*flux*span*span*dt);
                for(;paneCarry>=1;paneCarry--)
                {
                    var p=start+span*((Sample()-.5f)*shelter.Across+(Sample()-.5f)*shelter.Along);
                    Cast(p,along,2*box.z,Skin);
                }
            }
            paneRays=rayCount;
            float water=flux*(1-Flakes);
            groundCarry=player.Outside ? Mathf.Min(groundCarry+Close*water*Mathf.PI*Near*Near*dt,Rays/4) : 0;
            for(;groundCarry>=1;groundCarry--)
            {
                float turn=Sample()*2*Mathf.PI, reach=Near*Mathf.Sqrt(Sample());
                var p=eye+down*1.7f+(shelter.Across*Mathf.Cos(turn)+shelter.Along*Mathf.Sin(turn))*reach;
                Cast(p-along*30,along,42,Land);
            }
            groundRays=rayCount;
        }

        // The rider sits over it, so it gets splashes of its own. They leave
        // with the speed of the vehicle.
        void WetTrike(float dt,Vector3 velocity)
        {
            if(player.Afield is not { Inside:false } trike) { trikeCarry=0; return; }
            var body=trike.Frame.Body;
            var carry=(body.position-trikeWas)/dt;
            trikeWas=body.position;
            if(carry.sqrMagnitude>900) carry=Vector3.zero;
            if((body.position-player.eyes.transform.position).sqrMagnitude>12*12) return;
            var fall=body.InverseTransformDirection(velocity.normalized);
            if(fall.y>-.1f) return;
            trikeCarry=Mathf.Min(trikeCarry-Close*Close*flux*(1-Flakes)*trike.Frame.Relief.Area*fall.y*dt,64);
            for(;trikeCarry>=1;trikeCarry--)
            {
                if(!trike.Frame.Relief.Strike(Sample(),Sample(),fall,out var p,out var normal)) continue;
                p=body.TransformPoint(p);
                // Every drop moves on once before it is drawn.
                if(!Trace(p-velocity.normalized*20,p,out _))
                    Splash(p-carry*dt,body.TransformDirection(normal),velocity-carry,carry);
            }
        }

        // Shared with Glass.shader. Spread the curved cheeks across the
        // atlas, leaving a gap before the separate observation window.
        Vector2 Tile(Vector3 p)
        {
            if(swift) return 16*new Vector2(10+Mathf.Sign(p.x)*(Mathf.Abs(p.x)+.82f*(4.5f-p.z)),p.y);
            float u=kestrel ? 16+Mathf.Sign(p.x)*(Mathf.Abs(p.x)+.82f*(13.5f-p.z))
                : p.z<2 ? p.z+11 : 4+p.x*(1+.3f*Mathf.Abs(p.x));
            return new Vector2(10*u,10*p.y);
        }

        void Publish()
        {
            glass.SetPixelData(map,0);
            glass.Apply(false,false);
            Shader.SetGlobalTexture(GlassMap,glass);
            Shader.SetGlobalFloat("_PaneRadius",beadCount>0 ? paneRadius : 0);
        }

        void WetGlass(float dt)
        {
            if(beadCount==0) return;
            System.Array.Clear(map,0,map.Length);
            for(int i=0;i<beadCount;i++)
            {
                ref var b=ref beads[i];
                b.life-=dt;
                b.wait-=dt;
                if(b.life<=0)
                {
                    if(b.fine) fineCount--;
                    beads[i--]=beads[--beadCount];
                    continue;
                }
                var tile=Tile(b.point);
                float track=0;
                if(b.ray>=0)
                {
                    var to=Tile(b.next);
                    var change=to-tile;
                    if(change.sqrMagnitude>.000001f)
                        track=.01f+.98f*(.5f+Mathf.Atan2(change.y,change.x)/(2*Mathf.PI));
                    tile=to;
                    b.point=b.next;
                    b.ray=-1;
                }
                if(b.wait<=0)
                {
                    // Surface tension pins the smallest beads. Heavier water
                    // releases into the tangent plane and follows a bank.
                    var drive=Vector3.ProjectOnPlane(.42f*down+.009f*paneWind,b.normal);
                    b.velocity=Vector3.Lerp(b.velocity,drive,1-Mathf.Exp(-4*dt));
                    var next=b.point+b.velocity*dt;
                    b.ray=Cast(next+b.normal*.022f,next-b.normal*.032f);
                }
                float size=paneWater*b.radius*Mathf.Clamp01(b.life*2)/.004f;
                // Duplicate the centre across an edge when the tail spans
                // two cells, so motion never clips to the atlas grid.
                float margin=paneRadius>.04f ? paneRadius*size*(track>0 ? 1.5f : 1)+.01f
                    : track>0 ? .20f : .05f;
                for(int y=(int)(tile.y-margin);y<=(int)(tile.y+margin);y++)
                for(int x=(int)(tile.x-margin);x<=(int)(tile.x+margin);x++)
                {
                    if((uint)x>=Columns || (uint)y>=rows) continue;
                    ref var pixel=ref map[y*Columns+x];
                    if(pixel.b>=size*255) continue;
                    pixel=new Color(.5f+.5f*(tile.x-x-.5f),.5f+.5f*(tile.y-y-.5f),size,track);
                }
            }
            Publish();
        }

        void LateUpdate() => SimulateDrops(Time.deltaTime);

        public void SimulateDrops(float dt)
        {
            if(!runoff || !(dt>0)) return;
            tracing.Complete();
            if(!shell || !damage || damage.Debris)
            {
                // Survey mode also hides the renderer, but the hull stays intact.
                enabled = false;
                return;
            }
            dt = Mathf.Min(.08f,dt);
            var velocity = wind + down*15;
            var direction = velocity.normalized;
            Shader.SetGlobalVector(Path,direction);
            if(moved || shelter.Turned(direction)) shelter.Draw(direction,catchment);
            moved = false;
            Resolve(velocity);
            Fall(dt,velocity);
            WetTrike(dt,velocity);
            WetGlass(dt);
            hatch.Tick(dt,down,velocity,rainAmount);
            stern?.Tick(dt,down,velocity,rainAmount);
            int shown = 0;
            for(int i=filmCount-1;i>=0;i--)
            {
                ref var drop = ref films[i];
                drop.seconds -= dt;
                if(drop.seconds<=0) { drop = films[--filmCount]; continue; }
                // Gravity projected onto the wetted triangle drives the film.
                // Follow the next face at a panel seam or detach at a free edge.
                var drive = Vector3.ProjectOnPlane(1.35f*down+.038f*wind,drop.normal);
                drop.velocity = Vector3.Lerp(drop.velocity,drive,1-Mathf.Exp(-5*dt));
                if(Vector3.Dot(down,drop.normal)>=.62f) { Detach(i); continue; }
                var p = drop.point+drop.velocity*dt;
                drop.ray = Cast(p+drop.normal*.046f,p-drop.normal*.055f);
                Show(ref shown,drop);
            }
            for(int i=sprayCount-1;i>=0;i--)
            {
                ref var drop = ref sprays[i];
                drop.seconds -= dt;
                // A drip only goes where its last ray went, and no further. The
                // first step off an edge or a long frame took it through the skin.
                if(drop.drip) drop.point += drop.velocity*Mathf.Min(dt,drop.clear);
                drop.velocity += (9.81f*down + .11f*wind)*dt;
                if(!drop.drip)
                {
                    drop.point += drop.velocity*dt;
                    drop.height += Vector3.Dot(drop.velocity-drop.carry,drop.normal)*dt;
                }
                // Splashes cast no rays. End those that are about to cross a pane.
                if(drop.seconds<=0 || drop.height<0 || Indoors(drop.drip ? drop.point : drop.point+.03f*drop.velocity))
                {
                    drop = sprays[--sprayCount];
                    continue;
                }
                if(drop.drip)
                {
                    drop.ray = Cast(drop.point,drop.point+1.5f*dt*drop.velocity);
                    drop.clear = drop.ray<0 ? 0 : 1.5f*dt;
                }
                Show(ref shown,drop);
            }
            runoff.SetParticles(view,shown);
            if(rayCount==0) return;
            tracing = RaycastCommand.ScheduleBatch(rays.GetSubArray(0,rayCount),results.GetSubArray(0,rayCount),32,1);
            JobHandle.ScheduleBatchedJobs();
        }

        void Show(ref int shown,in Drop drop) => view[shown++] = new ParticleSystem.Particle {
            position = drop.onHull ? damage.skin.WetSurface(drop.point) : drop.point,
            // The rider moves along, so a trail shows only the splash itself.
            velocity = (drop.velocity-drop.carry)*drop.trail,
            startLifetime = 4,
            remainingLifetime = drop.seconds,
            startColor = new Color(1,1,1,Mathf.Min(1,drop.seconds*21)),
            startSize = drop.size
        };

        void OnEnable()
        {
            if(surfaces) surfaces.gameObject.SetActive(true);
        }

        void OnDisable()
        {
            tracing.Complete();
            filmCount = sprayCount = beadCount = fineCount = rayCount = shipRays = paneRays = groundRays = 0;
            paneCarry = 0;
            shelter?.Clear();
            if(glass)
            {
                System.Array.Clear(map,0,map.Length);
                Publish();
            }
            hatch?.Clear();
            stern?.Clear();
            if(runoff) runoff.Clear();
            if(surfaces) surfaces.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if(raw.IsCreated)
            {
                cooking.Complete();
                raw.Dispose();
            }
            tracing.Complete();
            if(surfaces) Destroy(surfaces.gameObject);
            if(rays.IsCreated) { rays.Dispose(); results.Dispose(); }
            shelter?.Dispose();
            hatch?.Dispose();
            stern?.Dispose();
            if(water) Destroy(water);
            if(glass) Destroy(glass);
        }
    }
}
