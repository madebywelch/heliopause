using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Heliopause;

public sealed class OpenOcean : MonoBehaviour
{
    public const float Draft = .13f;
    public ParticleSystem spray;
    public int JetSprayCount { get; private set; }

    // Keep the history in tangent metres, independent of banking and yawing.
    // Two half-float fields cost 576 KiB. One texel covers 25 cm at the hull.
    const int Resolution = 192;
    const float Width = 48;
    static readonly int Wake = Shader.PropertyToID("_SeaWake");
    static readonly int SeaWind = Shader.PropertyToID("_SeaWind");
    readonly SeaState state = new();
    readonly System.Random dice = new(4503);
    readonly RaycastHit[] hits = new RaycastHit[12];
    readonly float[] jetCarry = new float[EngineWash.OutletCount];
    Material water, horizon;
    MeshRenderer surface, band;
    Mesh gridMesh;
    Bounds gridBounds;
    readonly Plane[] view = new Plane[6];
    RenderTexture current, next;
    double oldEast, oldNorth;
    int oldWorld = -1;
    float hullCarry;
    DeckWater decks;
    // Where the ships are and the water that came aboard them.
    internal DeckWater Decks => decks ??= new DeckWater(GetComponent<MeshRenderer>(),GetComponent<MeshRenderer>().sharedMaterial);

    // Behind the skin, in metal or in a room, and far enough that water running down
    // the outside of a wall is not taken for water inside it.
    internal bool Behind(Vector3 ship)
    {
        // No room reaches further out. Most drops lie on the roof, so ask there first.
        const float widest = 4.2f, deep = .02f;
        if (Mathf.Abs(ship.x)>widest || decks?.Own is not { Ready: true } hull) return false;
        hull.Finish();
        // The hull is measured with its hatch shut. The landing outside the leaves is open air.
        if (Fleet.Active.Plan==null && ship.x>2.54f && ship.y<2.06f && Mathf.Abs(ship.z-KestrelWalk.Entrance)<1)
            return ship.x<2.69f && ship.y>-.1f;
        return hull.Distance(ship) < -deep;
    }

    float Sample() => (float)dice.NextDouble();

    // The first-person camera shades only what its depth prepass drew. Water
    // must stay out of that depth to show the bed below, so this camera draws
    // the near sea in a pass of its own, straight after the other opaques.
    sealed class Near : ScriptableRenderPass
    {
        internal Mesh mesh;
        internal Material water;
        internal Matrix4x4 pose;
        internal Material aboard;
        internal readonly List<(Mesh mesh,Matrix4x4 pose,MaterialPropertyBlock block)> sheets=new();

        // GroundKeep.cs still draws the bed and the wet sand at the event itself.
        internal Near() => renderPassEvent = RenderPassEvent.AfterRenderingOpaques+1;

        sealed class Data
        {
            public Near near;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            using var builder = graph.AddRasterRenderPass<Data>("Near sea",out var data);
            data.near = this;
            builder.UseAllGlobalTextures(true);
            builder.SetRenderAttachment(resources.activeColorTexture,0);
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture);
            builder.SetRenderFunc(static (Data data, RasterGraphContext context) =>
            {
                var near = data.near;
                context.cmd.DrawMesh(near.mesh,near.pose,near.water,0,0);
                foreach (var sheet in near.sheets)
                    context.cmd.DrawMesh(sheet.mesh,sheet.pose,near.aboard,0,0,sheet.block);
            });
        }
    }

    readonly Near near = new();

    // Null when the renderer draws the water itself, for every other camera.
    internal ScriptableRenderPass Separate(Camera eyes)
    {
        if (!surface) return null;
        bool apart = eyes && isActiveAndEnabled && surface.enabled && surface.sharedMaterial == water;
        surface.forceRenderingOff = apart;
        decks?.Separate(apart,near.sheets);
        if (!apart || (eyes.cullingMask & 1<<gameObject.layer) == 0) return null;
        GeometryUtility.CalculateFrustumPlanes(eyes,view);
        if (!GeometryUtility.TestPlanesAABB(view,surface.bounds)) return null;
        (near.mesh,near.water,near.pose,near.aboard) = (gridMesh,water,surface.localToWorldMatrix,decks?.Sheets);
        return near;
    }

    void OnEnable()
    {
        gameObject.layer = Heliopause.Sightlines.Sea;
        surface = GetComponent<MeshRenderer>();
        gridMesh = GetComponent<MeshFilter>().sharedMesh;
        gridBounds = gridMesh.bounds;
        water = surface.sharedMaterial;
        // Skybox water is rendered after opaque objects. Blend the outer
        // band over it while keeping the near sea in the opaque capture.
        if (!band)
        {
            var edge = new GameObject("Ocean horizon") { layer = gameObject.layer };
            edge.transform.SetParent(transform,false);
            edge.AddComponent<MeshFilter>().sharedMesh = gridMesh;
            horizon = new Material(water)
            {
                name = "Ocean horizon", hideFlags = HideFlags.HideAndDontSave,
                renderQueue = (int)RenderQueue.Transparent-100
            };
            horizon.SetFloat("_HorizonBand",1);
            band = edge.AddComponent<MeshRenderer>();
            band.sharedMaterial = horizon;
            band.shadowCastingMode = ShadowCastingMode.Off;
        }
        Shader.SetGlobalTexture(Wake,Texture2D.blackTexture);
        if (spray)
        {
            spray.gameObject.layer = gameObject.layer;
            // The sea grid counter-rotates and follows the ocean datum. Keep
            // emitted droplets in this frame through a hull roll or heave.
            spray.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = spray.main;
            main.maxParticles = 960;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.gravityModifier = 0;
            var gravity = spray.forceOverLifetime;
            gravity.enabled = true;
            gravity.space = ParticleSystemSimulationSpace.Local;
            var travel = spray.velocityOverLifetime;
            travel.enabled = true;
            travel.space = ParticleSystemSimulationSpace.Local;
            travel.x = travel.y = travel.z = 0;
            var drops = spray.GetComponent<ParticleSystemRenderer>();
            drops.renderMode = ParticleSystemRenderMode.Stretch;
            drops.lengthScale = 1.18f;
            drops.velocityScale = .016f;
            spray.Play();
        }
    }

    MeshRenderer river;
    MeshFilter channel;
    Material running;

    internal void SetRiver(Mesh mesh)
    {
        Shader.SetGlobalFloat("_RiverActive",mesh ? 1 : 0);
        if (!mesh)
        {
            if (river) river.enabled = false;
            return;
        }
        if (!river)
        {
            var reach = new GameObject("River") { layer = gameObject.layer };
            reach.transform.SetParent(transform,false);
            channel = reach.AddComponent<MeshFilter>();
            running = new Material(horizon) { name = "Running water" };
            running.SetFloat("_RiverSurface",1);
            running.SetInt("_SeaWriteMask",0);
            river = reach.AddComponent<MeshRenderer>();
            river.sharedMaterial = running;
            river.shadowCastingMode = ShadowCastingMode.Off;
        }
        // Both sea bands must finish marking coverage before the outlet draws.
        bool outlet = OceanWorld.RiverTree(OceanWorld.World);
        int queue = horizon.renderQueue + (outlet ? 1 : 0);
        if (running.renderQueue != queue)
        {
            running.renderQueue = queue;
            running.SetInt("_SeaCompare",(int)(outlet ? CompareFunction.NotEqual : CompareFunction.Always));
        }
        channel.sharedMesh = mesh;
        // Vert subtracts the moving ship offset from the ring coordinates.
        var bounds = mesh.bounds;
        var offset = Shader.GetGlobalVector("_FloorOrigin");
        bounds.center -= new Vector3(offset.x,0,offset.y);
        // Include the bed rounding applied in the vertex shader.
        bounds.Expand(new Vector3(0,32,0));
        river.localBounds = bounds;
        river.enabled = true;
    }

    void OnDestroy()
    {
        if (running) Destroy(running);
        if (horizon) Destroy(horizon);
        decks?.Dispose();
    }

    void OnDisable()
    {
        Shader.SetGlobalFloat("_RiverActive",0);
        decks?.Hide();
        Shader.SetGlobalTexture(Wake,Texture2D.blackTexture);
        Shader.SetGlobalVector(SeaWind,Vector4.zero);
        if (current) Destroy(current);
        if (next) Destroy(next);
        current = next = null;
        oldWorld = -1;
        hullCarry = 0;
        Array.Clear(jetCarry,0,jetCarry.Length);
        if (spray) spray.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    // The projected ocean still resolves swell after the local grid retires.
    public void Sample(double east, double north, Squall air)
    {
        state.Sample(east,north,air,air.SeaTime);
        state.Upload();
        // Surface roughness follows the weather. The hull-relative gust is
        // only appropriate for airborne spray and jet entrainment.
        Vector3 breeze = state.SurfaceWind;
        Shader.SetGlobalVector(SeaWind,new Vector4(breeze.x,breeze.y,breeze.z,breeze.magnitude));
    }

    public void Simulate(double east, double north, float height, Quaternion attitude,
        Vector3 velocity, EngineWash exhaust, Squall air, float dt, Vector3 observer = default)
    {
        Sample(east,north,air);
        Shader.SetGlobalVector("_SeaGrid",new Vector4(1f/Width,Width/Resolution,1f/Resolution,height+Draft));
        var inverse = Quaternion.Inverse(attitude);
        transform.SetPositionAndRotation(inverse * (Vector3.down * (Draft + height)),inverse);
        // Breakers shifts the mesh under the walking camera, but its wave
        // phases, wake texture and spray all stay in the ship's local frame.
        var bounds = gridBounds;
        bounds.center += new Vector3(observer.x,0,observer.z);
        if (surface.localBounds.center != bounds.center)
            surface.localBounds = band.localBounds = bounds;
        surface.enabled = height + observer.y < 134;
        band.enabled = height + observer.y < 200;
        if (dt <= 0) return;
        dt = Mathf.Min(dt,.1f);
        float clearance = height - state.Mean;
        if (clearance > 26)
        {
            if (oldWorld != -1) Shader.SetGlobalTexture(Wake,Texture2D.blackTexture);
            oldWorld = -1;
            Decks.Run(velocity,state,dt);
            return;
        }

        var flow = OceanCurrent.Sample(OceanWorld.World,east/OceanWorld.Radius,
            north/OceanWorld.Radius,air.SeaTime);
        var slip = velocity-flow;
        AdvanceWake(east,north,slip,flow,dt);
        Decks.Run(slip,state,dt);
        if (!spray) return;
        // A landing can switch gravity revisions while the sea stays enabled.
        var gravity = spray.forceOverLifetime;
        gravity.y = -Orbit.GravityAt(0);
        // Rebase every live particle, including those emitted before a turn.
        // The grid transform already accounts for vertical displacement.
        var travel = spray.velocityOverLifetime;
        travel.x = -velocity.x;
        travel.z = -velocity.z;
        Vector3 wind = Vector3.ClampMagnitude(air.Wind-velocity,36);
        // Young droplets carry the current until the breeze entrains them.
        Vector3 drift = Vector3.Lerp(flow,air.Wind,.18f);
        if (Mathf.Abs(clearance) < 6)
            HullSpray(attitude,wind.magnitude,slip.magnitude,drift,dt);
        for (int j = 0; j < EngineWash.OutletCount; j++)
        {
            if (!exhaust.GetOutlet(j,out var mouth,out var direction,out float drive)) continue;
            JetSpray(j,attitude*mouth + Vector3.up*(Draft + height),attitude*direction,drive,exhaust.VentDepth(j),wind,drift,dt);
        }
    }

    static RenderTexture Field()
    {
        return new RenderTexture(Resolution,Resolution,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
        {
            name = "Sea displacement", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
    }

    void AdvanceWake(double east, double north, Vector3 slip, Vector3 flow, float dt)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        if (!current)
        {
            current = Field();
            next = Field();
        }
        // Backtrace foam and displaced water through the current. A freely
        // drifting craft stays with its own wake when its slip reaches zero.
        var offset = new Vector2((float)(east-oldEast)-flow.x*dt,(float)(north-oldNorth)-flow.z*dt);
        var previous = RenderTexture.active;
        // Clear before the first tick, after a deorbit or after losing the GPU allocation.
        if (!current.IsCreated() || oldWorld != OceanWorld.World || offset.sqrMagnitude > Width*Width)
        {
            RenderTexture.active = current;
            GL.Clear(false,true,Color.clear);
            offset = Vector2.zero;
        }
        oldEast = east;
        oldNorth = north;
        oldWorld = OceanWorld.World;
        Shader.SetGlobalMatrix("_SeaToShip",transform.localToWorldMatrix);
        Shader.SetGlobalVector("_SeaVelocity",Vector3.ClampMagnitude(slip,32));

        // CFL at 4 m/s for this stencil is below 0.4, including slow frames.
        int count = Mathf.CeilToInt(dt*44);
        offset /= Width*count;
        Shader.SetGlobalVector("_SeaStep",new Vector4(offset.x,offset.y,dt/count,0));
        for (int i = 0; i < count; i++)
        {
            Graphics.Blit(current,next,water,1);
            (current,next) = (next,current);
        }
        RenderTexture.active = previous;
        Shader.SetGlobalTexture(Wake,current);
    }

    // A dry patch may completely cover a passing wave. Solid ground should
    // only throw dust via EngineWash.
    bool Sheltered(Vector3 point)
    {
        var up = transform.up;
        int count = Physics.RaycastNonAlloc(point + up*12,-up,hits,12,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (hits[i].collider is MeshCollider) return true;
        return false;
    }

    // Walk inward on the horizontal sea plane until the skin of the ship.
    static float Waterline(HullVolume hull,Vector3 origin,Vector3 across,float reach)
    {
        for (float at=reach; at>0;)
        {
            float gap = hull.Distance(origin+across*at);
            if (gap < .02f) return at;
            // Never step over a thin edge, whatever the angle it is met at.
            at -= Mathf.Max(.03f,.7f*gap);
        }
        return 0;
    }

    bool SprayContact(Quaternion attitude,int side,float sample,out Vector3 point,out Vector3 ship,out Vector3 outward)
    {
        point = ship = default;
        outward = attitude*Vector3.right*side;
        var hull = Decks.Own;
        if (hull is not { Ready: true }) return false;
        var right = Vector3.Cross(Vector3.up,attitude*Vector3.forward).normalized;
        if (right.sqrMagnitude < .5f) right = attitude*Vector3.right;
        float length = hull.Size.z*HullVolume.Cell, centre = hull.Origin.z+.5f*length;
        var stationCenter = Vector3.Cross(right,Vector3.up)*(centre+sample*.5f*length);
        outward = right*side;
        var across = Quaternion.Inverse(attitude)*outward;
        float reach = hull.Size.x*HullVolume.Cell*.5f, radius = .5f*reach;
        // Refine at the actual wave height. On a steep breaker discard
        // an unstable crossing instead of spraying through the hull.
        for (int step=0; step<4; ++step)
        {
            point = stationCenter + outward*radius;
            point.y = state.Surface(point,out float depth);
            if (depth <= 0) return false;
            ship = transform.TransformPoint(point);
            float beam = Waterline(hull,ship-across*radius,across,reach);
            if (beam <= 0) return false;
            float gap = radius-beam;
            if (gap >= .052f && gap <= .14f) return true;
            radius = beam+.092f;
        }
        return false;
    }

    void HullSpray(Quaternion attitude, float wind, float speed, Vector3 drift, float dt)
    {
        speed = Mathf.Min(18,speed);
        hullCarry += dt*(80+wind*11+32*speed);
        for (; hullCarry >= 1; hullCarry--)
        {
            int side = Sample() < .5f ? -1 : 1;
            if (!SprayContact(attitude,side,Sample()*2-1,out var point,out var ship,out var outward) || Sheltered(ship)) continue;
            float surge = .75f + speed*.31f + Mathf.Clamp01(ship.y+.45f);
            outward += attitude*Vector3.forward*(Sample()-.5f);
            Emit(point,drift + outward*surge + Vector3.up*(.7f + Sample()*surge),surge);
        }
    }

    void JetSpray(int jet, Vector3 origin, Vector3 axis, float thrust, float ventDepth, Vector3 wind, Vector3 drift, float dt)
    {
        // Integrate the overlap with the expanding cone. A skimming jet can
        // shear the tops of waves even when its centreline misses the ocean.
        float pressure = 0, total = 0, moment = 0;
        // While a mouth is submerged the downwash cannot intersect the
        // free surface. Gas escapes back around the hull in a wider ring.
        float vent = 0;
        if (ventDepth > 0 && axis.y < -.25f)
        {
            float head = (origin.y-state.Surface(origin,out float depth)) / -axis.y;
            if (depth > 0 && head < .32f)
            {
                vent = Mathf.SmoothStep(1,0,-head/ventDepth)*Mathf.SmoothStep(1,0,head/.32f);
                pressure = total = vent;
                moment = head*vent;
            }
        }
        Vector3 bend = Vector3.ProjectOnPlane(wind,axis)*.0015f;
        for (float d = .35f; d < 17; d += .6f)
        {
            Vector3 p = origin + axis*d + bend*(d*d);
            float level = state.Surface(p,out float depth);
            if (depth <= 0) continue;
            float distance = (p.y-level)/(.45f+.24f*d);
            float taper = Mathf.SmoothStep(1,0,Mathf.InverseLerp(6,17,d));
            float weight = Mathf.Exp(-.936f*distance*distance)*taper/(1+.019f*d*d);
            pressure = Mathf.Max(pressure,weight);
            total += weight;
            moment += d*weight;
        }
        pressure *= thrust;
        if (pressure < .004f) return;
        float travel = moment/total;
        float radius = .45f + .24f*Mathf.Max(0,travel) + 1.3f*vent;
        Vector3 center = origin + axis*travel + bend*(travel*travel);
        float strength = Mathf.Sqrt(pressure);
        jetCarry[jet] += dt*380*strength;
        for (; jetCarry[jet] >= 1; jetCarry[jet]--)
        {
            float angle = Sample()*2*Mathf.PI;
            var outward = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            Vector3 p = center + outward*(radius*(.58f + Sample()*.74f));
            p.y = state.Surface(p,out float depth);
            if (depth <= 0) continue;
            var ship = transform.TransformPoint(p);
            if (Sheltered(ship)) continue;
            var jetFlow = new Vector3(axis.x,0,axis.z)*8;
            var velocity = drift + strength*(outward*(3+Sample()*5) + jetFlow + Vector3.up*(2+Sample()*6));
            Emit(p,velocity,2+strength*5);
            JetSprayCount++;
        }
    }

    void Emit(Vector3 point, Vector3 velocity, float energy)
    {
        bool mist = Sample() < .24f;
        spray.Emit(new ParticleSystem.EmitParams
        {
            position = point,
            velocity = velocity,
            startSize = mist ? .09f + Sample()*.062f*energy : .009f + Sample()*.018f,
            startLifetime = (mist ? .16f : .24f) + Sample()*.32f,
            startColor = new Color(1,1,1,mist ? .09f + Sample()*.08f : .39f + Sample()*.37f)
        },1);
    }
}
