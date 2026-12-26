using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Keep weather queries out of walking, flight and interaction raycasts.
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class RainContact : MonoBehaviour
    {
        const int RainLayer = 2; // Ignore Raycast
        const int Capacity = 512;
        readonly List<(MeshFilter source, MeshCollider surface, Mesh pristine)> skin = new();
        readonly List<ParticleCollisionEvent> hits = new(128);
        readonly RaycastHit[] contacts = new RaycastHit[8];
        readonly System.Random random = new(597);
        ParticleSystem rain, runoff;
        ParticleSystemRenderer streaks;
        Transform surfaces;
        BoxCollider liner, aft, cargo;
        Expedition player;
        CargoRamp ramp;
        readonly List<(BoxCollider source,BoxCollider proxy)> gate = new();
        Renderer shell;
        readonly HashSet<GameObject> plating = new(), glazing = new(), liners = new();
        GameObject sideGlass;
        bool kestrel;
        // One optical sample per 10 cm tile, with the centre encoded at
        // sub-millimetre precision. Only real strikes on glazing seed beads.
        const int Columns=320,Rows=32;
        static readonly int GlassMap=Shader.PropertyToID("_PaneRain");
        readonly Color32[] map=new Color32[Columns*Rows];
        Texture2D glass;
        struct Bead
        {
            public Vector3 point,normal,velocity;
            public float wait,life,radius;
        }
        readonly Bead[] beads=new Bead[256];
        int beadCount;
        HullDamage damage;
        int openings;
        Material water;
        HatchRain hatch, stern;
        float rainAmount;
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
            public Vector3 point, normal, velocity;
            public float seconds, size;
            public bool onHull;
        }
        readonly Drop[] drops = new Drop[Capacity];
        readonly ParticleSystem.Particle[] view = new ParticleSystem.Particle[Capacity];
        int count;

        public void Initialize(Expedition game,KestrelModel model=null)
        {
            player=game;
            if(!model) model=game.Model;
            damage = game.damage;
            kestrel = model;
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
                liners.Add(box.gameObject);
                return box;
            }
            void Catch(MeshFilter source, Mesh pristine, bool plate, bool pane)
            {
                if(!pristine) return;
                // Keep catchment colliders out of collision and debris meshes.
                var node = new GameObject("Catch "+source.name) { layer = RainLayer };
                node.transform.SetParent(surfaces,false);
                var shape = node.AddComponent<MeshCollider>();
                shape.excludeLayers = ~0;
                if(plate) plating.Add(node);
                if(pane) glazing.Add(node);
                if(!kestrel && source.name=="WindowSide") sideGlass=node;
                skin.Add((source,shape,pristine));
            }
            if(kestrel)
            {
                // Stop at the inboard face of the two sliding leaves. A
                // single rectangular liner would occlude the boarding well.
                liner=Liner("Pressure liner",new(-.52f,1.03f,-1.97f),new(6.26f,2.32f,6.9f));
                aft=Liner("Engineering liner",new(0,1,-7.50f),new(4.1f,2.12f,4.34f));
                Liner("Lounge liner",new(0,1,2.61f),new(7.06f,2.20f,7.92f));
                Liner("Bridge liner",new(0,1,7.56f),new(5.62f,2.12f,3.63f));
                Liner("Bow liner",new(0,.92f,10.21f),new(3.92f,1.95f,3.14f));
                if(model.IsSounder)
                    cargo=Liner("Cargo rain liner",new(0,1.325f,-13.45f),new(4.36f,2.65f,8.30f));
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
            SyncSkin();

            // The emitter moves upwind relative to the camera. Its bounds
            // can leave the frustum while drops are still crossing the hull.
            var weather = rain.main;
            weather.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            weather.playOnAwake = false;
            weather.startSize = new ParticleSystem.MinMaxCurve(.0045f,.013f);
            glass = new Texture2D(Columns,Rows,TextureFormat.RGBA32,false,true)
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
            var collision = rain.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.collidesWith = 1 << RainLayer;
            collision.maxCollisionShapes = Mathf.Max(256,skin.Count+liners.Count+16);
            collision.lifetimeLoss = 1;
            collision.bounce = 0;
            collision.radiusScale = .3f;
            collision.sendCollisionMessages = true;

            water = new Material(streaks.sharedMaterial);
            water.SetFloat("_Runoff",1);
            water.SetVector("_BayMin",aft.center-aft.size*.5f);
            water.SetVector("_BayMax",aft.center+aft.size*.5f);
            runoff = Droplets(surfaces,"Spray and runoff",water,Capacity,.064f);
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
            renderer.lengthScale = 1;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            // Streaks are driven by the collision solver. Only stationary
            // impressions on the deck age through the particle system.
            system.Play();
            if(stretch>0) system.Pause();
            return system;
        }

        // Mirror the walking contacts onto the weather layer so the wet
        // frame, hood and nested treads follow the actual angle and stroke.
        void SyncGate(CargoRamp current)
        {
            if(current!=ramp)
            {
                foreach(var (_,box) in gate)
                {
                    box.enabled=false;
                    Destroy(box.gameObject);
                }
                gate.Clear();
                ramp=current;
                if(ramp==null) return;
                foreach(var source in ramp.Root.GetComponentsInChildren<BoxCollider>(true))
                {
                    if(source==ramp.Interlock) continue;
                    var box=new GameObject("Catch "+source.name){layer=RainLayer}.AddComponent<BoxCollider>();
                    box.transform.SetParent(surfaces,false);
                    box.excludeLayers=~0;
                    box.center=source.center;
                    box.size=source.size;
                    gate.Add((source,box));
                }
            }
            foreach(var (source,box) in gate)
            {
                bool active=source && source.enabled && source.gameObject.activeInHierarchy;
                if(box.enabled!=active) box.enabled=active;
                if(!active) continue;
                var from=source.transform;
                var to=box.transform;
                if(to.position!=from.position || to.rotation!=from.rotation)
                    to.SetPositionAndRotation(from.position,from.rotation);
                if(to.localScale!=from.lossyScale) to.localScale=from.lossyScale;
            }
        }

        void SyncSkin()
        {
            if(cargo) SyncGate(player.ObservedRamp);
            // Keep the full-detail hull as a stable catchment. Binding its
            // mutable render mesh makes PhysX recook half a million triangles
            // on every strike. Smaller fractured panes still update in place.
            // Corrosion changes integrity every frame. Re-cook an existing
            // broken pane only when a new opening actually cuts its mesh.
            bool struck = damage && damage.LeakCount != openings;
            if(struck) openings = damage.LeakCount;
            foreach(var (source,shape,pristine) in skin)
            {
                bool active = source && source.gameObject.activeInHierarchy;
                if(shape.enabled != active) shape.enabled = active;
                if(!active) continue;
                var parent = source.transform;
                var proxy = shape.transform;
                if(proxy.position != parent.position || proxy.rotation != parent.rotation)
                    proxy.SetPositionAndRotation(parent.position,parent.rotation);
                if(proxy.localScale != parent.lossyScale) proxy.localScale = parent.lossyScale;
                var mesh = source.sharedMesh == pristine || plating.Contains(shape.gameObject)
                    ? pristine : ShipDetail.PhysicalMesh(source);
                if(shape.sharedMesh != mesh || struck && mesh != pristine) shape.sharedMesh = mesh;
            }
        }

        public void SetFlow(Vector3 gravityDirection,Vector3 rainVelocity,float amount=1)
        {
            rainAmount = amount;
            down = gravityDirection;
            wind = rainVelocity - down*15;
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

        float Sample() => (float)random.NextDouble();

        // Only the outer ply of the observation window can collect rain.
        // The curved front canopy is a single sheet with two-sided rendering.
        bool ExposedGlass(GameObject surface,Vector3 normal) =>
            glazing.Contains(surface) && (surface!=sideGlass || normal.x>.5f);

        void LandOnGlass(Vector3 point,Vector3 normal,bool draining)
        {
            if(beadCount==beads.Length) return;
            float r=draining ? .76f+.24f*Sample() : Sample();
            beads[beadCount++]=new Bead {
                point=point, normal=normal, radius=.00085f+.0029f*r*r,
                life=3+7*Sample(), wait=draining ? 0 : r>.68f ? .18f+2*Sample() : 12
            };
        }

        void OnParticleCollision(GameObject other)
        {
            if(!surfaces || other.transform.parent!=surfaces) return;
            int n = rain.GetCollisionEvents(other,hits);
            if(liners.Contains(other))
            {
                var opening=other==liner.gameObject?hatch:cargo && other==cargo.gameObject?stern:null;
                if(opening==null) return;
                for(int i=0;i<n;i++) opening.Admit(hits[i].intersection,hits[i].velocity);
                return;
            }
            Impacts += n;
            if(glazing.Contains(other))
            {
                for(int i=0;i<n && beadCount<beads.Length;i++)
                    if(ExposedGlass(other,hits[i].normal)) LandOnGlass(hits[i].intersection,hits[i].normal,false);
                return;
            }
            bool onHull = plating.Contains(other);
            for(int i=0;i<n && count<Capacity;i++)
            {
                var hit = hits[i];
                var normal = hit.normal;
                bool flow = Sample()<.19f;
                var tangent = Vector3.ProjectOnPlane(hit.velocity,normal);
                var v = flow ? tangent*.021f : normal*(.32f+Sample()*.81f)+tangent*.05f;
                drops[count++] = new Drop {
                    point = hit.intersection + normal*.006f,
                    onHull = onHull,
                    normal = flow ? normal : Vector3.zero,
                    velocity = v,
                    seconds = flow ? 1.2f+2*Sample() : .05f+Sample()*.08f,
                    size = flow ? .007f+.007f*Sample() : .009f+.01f*Sample()
                };
                if(flow) RunoffCount++;
            }
        }

        // Shared with Glass.shader. Spread the curved cheeks across the
        // atlas, leaving a gap before the separate observation window.
        Vector2 Tile(Vector3 p)
        {
            float u=kestrel ? 16+Mathf.Sign(p.x)*(Mathf.Abs(p.x)+.82f*(13.5f-p.z))
                : p.z<2 ? p.z+11 : 4+p.x*(1+.3f*Mathf.Abs(p.x));
            return new Vector2(10*u,10*p.y);
        }

        void Publish()
        {
            glass.SetPixelData(map,0);
            glass.Apply(false,false);
            Shader.SetGlobalTexture(GlassMap,glass);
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
                var tile=Tile(b.point);
                float track=0;
                if(b.wait<=0)
                {
                    // Surface tension pins the smallest beads. Heavier water
                    // releases into the tangent plane and follows a bank.
                    var drive=Vector3.ProjectOnPlane(.42f*down+.009f*wind,b.normal);
                    b.velocity=Vector3.Lerp(b.velocity,drive,1-Mathf.Exp(-4*dt));
                    var next=b.point+b.velocity*dt;
                    if(Trace(next+b.normal*.022f,next-b.normal*.032f,out var hit) &&
                        ExposedGlass(hit.collider.gameObject,hit.normal))
                    {
                        var to=Tile(hit.point);
                        var change=to-tile;
                        if(change.sqrMagnitude>.000001f)
                            track=.01f+.98f*(.5f+Mathf.Atan2(change.y,change.x)/(2*Mathf.PI));
                        tile=to;
                        b.point=hit.point;
                        b.normal=hit.normal;
                    }
                    else b.life=0;
                }
                if(b.life<=0)
                {
                    beads[i--]=beads[--beadCount];
                    continue;
                }
                float size=b.radius*Mathf.Clamp01(b.life*2)/.004f;
                // Duplicate the centre across an edge when the tail spans
                // two cells, so motion never clips to the atlas grid.
                float margin=track>0 ? .20f : .05f;
                for(int y=(int)(tile.y-margin);y<=(int)(tile.y+margin);y++)
                for(int x=(int)(tile.x-margin);x<=(int)(tile.x+margin);x++)
                {
                    if((uint)x>=Columns || (uint)y>=Rows) continue;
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
            if(!shell || !damage || damage.Debris)
            {
                // Survey mode also hides the renderer, but the hull stays intact.
                var collision = rain.collision;
                collision.enabled = false;
                enabled = false;
                return;
            }
            dt = Mathf.Min(.08f,dt);
            WetGlass(dt);
            hatch.Tick(dt,down,wind + down*15,rainAmount);
            stern?.Tick(dt,down,wind + down*15,rainAmount);
            var hold = cargo ? cargo.bounds : default;
            var bounds = liner.bounds;
            var workshop = aft.bounds;
            for(int i=0;i<count;i++)
            {
                ref var drop = ref drops[i];
                drop.seconds -= dt;
                if(drop.seconds<=0 || !Step(ref drop,dt) || bounds.Contains(drop.point) ||
                    workshop.Contains(drop.point) || cargo && hold.Contains(drop.point))
                {
                    drops[i--] = drops[--count];
                    continue;
                }
                var point = drop.onHull ? damage.skin.WetSurface(drop.point) : drop.point;
                if(drop.onHull && drop.normal == Vector3.zero)
                {
                    // Once airborne, a bead leaves the displaced surface.
                    drop.point = point;
                    drop.onHull = false;
                }
                view[i] = new ParticleSystem.Particle {
                    position = point,
                    velocity = drop.velocity,
                    startLifetime = 4,
                    remainingLifetime = drop.seconds,
                    startColor = new Color(1,1,1,Mathf.Min(1,drop.seconds*21)),
                    startSize = drop.size
                };
            }
            runoff.SetParticles(view,count);
        }

        bool Step(ref Drop drop,float dt)
        {
            if(drop.normal == Vector3.zero)
            {
                drop.velocity += (9.81f*down + .11f*wind)*dt;
                var next = drop.point + drop.velocity*dt;
                if(Trace(drop.point,next,out _)) return false;
                drop.point = next;
                return true;
            }

            // Gravity projected onto the wetted triangle drives the film.
            // Follow the next face at a panel seam or detach at a free edge.
            var drive = Vector3.ProjectOnPlane(1.35f*down+.038f*wind,drop.normal);
            drop.velocity = Vector3.Lerp(drop.velocity,drive,1-Mathf.Exp(-5*dt));
            var p = drop.point+drop.velocity*dt;
            if(Vector3.Dot(down,drop.normal)<.62f &&
               Trace(p+drop.normal*.046f,p-drop.normal*.055f,out var hit))
            {
                // Rain collected on the metal brow can drain onto a
                // sheltered pane even when the wind is blowing away from it.
                if(ExposedGlass(hit.collider.gameObject,hit.normal))
                {
                    LandOnGlass(hit.point,hit.normal,true);
                    return false;
                }
                drop.normal = hit.normal;
                drop.onHull = plating.Contains(hit.collider.gameObject);
                drop.point = hit.point + drop.normal*.006f;
                drop.velocity = Vector3.ProjectOnPlane(drop.velocity,drop.normal);
            }
            else
            {
                drop.normal = Vector3.zero;
                drop.seconds = Mathf.Min(drop.seconds,.81f);
                DripCount++;
            }
            return true;
        }

        void OnEnable()
        {
            if(surfaces) surfaces.gameObject.SetActive(true);
        }

        void OnDisable()
        {
            count = beadCount = 0;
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
            if(surfaces) Destroy(surfaces.gameObject);
            hatch?.Dispose();
            stern?.Dispose();
            if(water) Destroy(water);
            if(glass) Destroy(glass);
        }
    }
}
