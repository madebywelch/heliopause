using System;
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
    Material water, horizon, transmission;
    MeshRenderer surface, band;
    Mesh gridMesh;
    Bounds gridBounds;
    readonly Plane[] view = new Plane[6];
    RenderTexture current, next;
    double oldEast, oldNorth;
    int oldWorld = -1;
    float hullCarry;
    Vector2[] crossings;
    Vector4[] bow;
    bool freighter;
    Texture2D bowProfile;
    int columns, rows;
    float pixelsPerMetre;

    internal void SetWaterline(Vector2[] sections,int width,int length,float scale,Vector4[] forward,bool sounder)
    {
        crossings = sections;
        columns = width;
        rows = length;
        pixelsPerMetre = scale;
        bow = forward;
        freighter = sounder;
        if (!bowProfile)
            bowProfile = new Texture2D(width,WeatherShell.BowRows,TextureFormat.RGBAFloat,false,true)
            {
                name = "Bow waterline", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
        bowProfile.SetPixelData(bow,0);
        bowProfile.Apply(false);
        if (isActiveAndEnabled) BindProfile();
    }

    // Behind the outer skin, by the vertical sections and, around the cabin, by
    // the diagonal profile of its glass. The gap under a visor is open air.
    bool Solid(Vector3 ship)
    {
        int row = Mathf.FloorToInt(ship.z*pixelsPerMetre + rows*.5f);
        int column = Mathf.FloorToInt(ship.x*pixelsPerMetre + columns*.5f);
        if ((uint)row >= (uint)rows || (uint)column >= (uint)columns) return false;
        float y = ship.y;
        var span = crossings[row*columns+column];
        if (ship.z<=1 || ship.z>=16 || !(freighter ? y is >-1.35f and <3.46f : y is >.12f and <2.10f))
            return y>=span.x && y<=span.y;
        float x = Mathf.Abs(ship.x);
        if (x>=5) return false;
        var p = WeatherShell.BowPoint(ship);
        int u = Mathf.FloorToInt(p.x*pixelsPerMetre + columns*.5f);
        int v = Mathf.FloorToInt(p.z*pixelsPerMetre + WeatherShell.BowRows*.5f);
        if ((uint)u >= (uint)columns || (uint)v >= WeatherShell.BowRows) return false;
        var reach = bow[v*columns+u];
        if (p.y<=reach.y) return true;
        if (!freighter) return false;
        // Same open span and stem as WaterHullDistance. Spray hits the visor
        // only when a breaker reaches its underside.
        var gap = bow[(int)(x*pixelsPerMetre)*columns+(int)(ship.z*pixelsPerMetre)];
        if (y>gap.z && y<gap.w) return false;
        return p.y<=reach.x || y>=span.x && y<=span.y;
    }

    // More than half a sample behind the skin, so that water running down the
    // outside of a wall is not taken for water inside it.
    internal bool Behind(Vector3 ship)
    {
        // No room reaches further out. Most drops lie on the roof, so ask there first.
        const float widest = 4.2f, deep = .02f;
        if (crossings == null || Mathf.Abs(ship.x)>widest) return false;
        // The landing is cut out of the hull as far as the leaves of the side
        // hatch, and the sections have no floor there.
        if (ship.x>2.54f && ship.y<2.06f && Mathf.Abs(ship.z-KestrelWalk.Entrance)<1)
            return ship.x<2.69f && ship.y>-.1f;
        return Solid(ship+new Vector3(0,deep,0)) &&
            Solid(ship+new Vector3(deep,0,deep)) && Solid(ship+new Vector3(-deep,0,-deep)) &&
            Solid(ship+new Vector3(deep,0,-deep)) && Solid(ship+new Vector3(-deep,0,deep)) &&
            Solid(ship-new Vector3(0,deep,0));
    }

    void BindProfile()
    {
        Shader.SetGlobalTexture("_BowShell",bowProfile);
        Shader.SetGlobalVector("_BowScale",new Vector4(WeatherShell.Diagonal*pixelsPerMetre/columns,
            pixelsPerMetre/WeatherShell.BowRows,WeatherShell.BowZ,WeatherShell.BowY));
    }

    float Sample() => (float)dice.NextDouble();

    // The submerged hull has to be present in the opaque camera texture
    // before exterior water can refract it. Keep the displacement pass and
    // cockpit path on the original material, including on scene reload.
    internal void RevealHull(bool show)
    {
        if (!surface || !water || show && !isActiveAndEnabled) return;
        if (show && !transmission)
            transmission = new Material(water)
            {
                name = "Ocean transmission", hideFlags = HideFlags.HideAndDontSave,
                renderQueue = (int)RenderQueue.Transparent-110
            };
        var selected = show ? transmission : water;
        if (surface.sharedMaterial != selected) surface.sharedMaterial = selected;
    }

    // The first-person camera shades only what its depth prepass drew. Water
    // must stay out of that depth to show the bed below, so this camera draws
    // the near sea in a pass of its own, straight after the other opaques.
    sealed class Near : ScriptableRenderPass
    {
        internal Mesh mesh;
        internal Material water;
        internal Matrix4x4 pose;

        internal Near() => renderPassEvent = RenderPassEvent.AfterRenderingOpaques;

        sealed class Data
        {
            public Mesh mesh;
            public Material water;
            public Matrix4x4 pose;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            using var builder = graph.AddRasterRenderPass<Data>("Near sea",out var data);
            (data.mesh,data.water,data.pose) = (mesh,water,pose);
            builder.UseAllGlobalTextures(true);
            builder.SetRenderAttachment(resources.activeColorTexture,0);
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture);
            builder.SetRenderFunc(static (Data data, RasterGraphContext context) =>
                context.cmd.DrawMesh(data.mesh,data.pose,data.water,0,0));
        }
    }

    readonly Near near = new();

    // Null when the renderer draws the water itself, for every other camera.
    internal ScriptableRenderPass Separate(Camera eyes)
    {
        if (!surface) return null;
        bool apart = eyes && isActiveAndEnabled && surface.enabled && surface.sharedMaterial == water;
        surface.forceRenderingOff = apart;
        if (!apart || (eyes.cullingMask & 1<<gameObject.layer) == 0) return null;
        GeometryUtility.CalculateFrustumPlanes(eyes,view);
        if (!GeometryUtility.TestPlanesAABB(view,surface.bounds)) return null;
        (near.mesh,near.water,near.pose) = (gridMesh,water,surface.localToWorldMatrix);
        return near;
    }

    void OnEnable()
    {
        if (bowProfile) BindProfile();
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
            gravity.y = -Orbit.GravityAt(0);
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

    void OnDestroy()
    {
        if (horizon) Destroy(horizon);
        if (transmission) Destroy(transmission);
        if (bowProfile) Destroy(bowProfile);
    }

    void OnDisable()
    {
        RevealHull(false);
        Shader.SetGlobalTexture("_BowShell",null);
        Shader.SetGlobalVector("_BowScale",Vector4.zero);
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
            return;
        }

        var flow = OceanCurrent.Sample(OceanWorld.World,east/OceanWorld.Radius,
            north/OceanWorld.Radius,air.SeaTime);
        var slip = velocity-flow;
        AdvanceWake(east,north,slip,flow,dt);
        if (!spray) return;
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

    // Walk inward on the horizontal sea plane, through the same 31 mm
    // vertical sections that mask waves. The keel becomes the outer face
    // of a ship on its side, so a fixed beam fails during a capsize.
    float Waterline(Vector3 origin,Vector3 across)
    {
        // Across is perpendicular to the bow. All samples cross the
        // same row even while the ship pitches or rolls.
        int row = Mathf.FloorToInt(origin.z*pixelsPerMetre + rows*.5f);
        if ((uint)row >= (uint)rows) return 0;
        float column = origin.x*pixelsPerMetre + (1+across.x)*columns*.5f;
        float step = across.y/pixelsPerMetre;
        float y = origin.y + step*(columns/2);
        for (int i=columns/2; i>0; --i,column-=across.x,y-=step)
        {
            if (column < 0 || column >= columns) continue;
            if (!Solid(new Vector3(origin.x+across.x*i/pixelsPerMetre,y,origin.z))) continue;
            // A crossing in the open stair cassette faces the interior.
            if (column > columns*.5f+2.5f*pixelsPerMetre && Mathf.Abs(origin.z-KestrelWalk.Entrance) < 1.22f) return 0;
            return i/pixelsPerMetre;
        }
        return 0;
    }

    bool SprayContact(Quaternion attitude,int side,float sample,out Vector3 point,out Vector3 ship,out Vector3 outward)
    {
        point = ship = default;
        outward = attitude*Vector3.right*side;
        if (Kestrel.Active)
        {
            if (crossings == null) return false;
            var right = Vector3.Cross(Vector3.up,attitude*Vector3.forward).normalized;
            if (right.sqrMagnitude < .5f) right = attitude*Vector3.right;
            var stationCenter = Vector3.Cross(right,Vector3.up)*(sample*rows*.5f/pixelsPerMetre);
            outward = right*side;
            var across = Quaternion.Inverse(attitude)*outward;
            float radius = columns*.25f/pixelsPerMetre;
            // Refine at the actual wave height. On a steep breaker discard
            // an unstable crossing instead of spraying through the hull.
            for (int step=0; step<4; ++step)
            {
                point = stationCenter + outward*radius;
                point.y = state.Surface(point,out float depth);
                if (depth <= 0) return false;
                ship = transform.TransformPoint(point);
                float beam = Waterline(ship-across*radius,across);
                if (beam <= 0) return false;
                float gap = radius-beam;
                if (gap >= .052f && gap <= .14f) return true;
                radius = beam+.092f;
            }
            return false;
        }

        float station = sample*5.8f;
        float width = 2.15f;
        foreach (var part in HullSweep.Fairings)
            if (station >= part.min.z && station <= part.max.z && part.min.y < .3f)
                width = Mathf.Max(width,part.max.x);
        point = attitude*new Vector3(side*width,0,station);
        point.y = state.Surface(point,out float waterDepth);
        if (waterDepth <= 0) return false;
        ship = transform.TransformPoint(point);
        return ship.y >= -.45f && ship.y <= 1.8f;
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
