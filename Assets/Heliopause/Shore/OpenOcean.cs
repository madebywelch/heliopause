using System;
using UnityEngine;
using UnityEngine.Rendering;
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
    readonly SeaState state = new();
    readonly System.Random dice = new(4503);
    readonly RaycastHit[] hits = new RaycastHit[12];
    readonly float[] jetCarry = new float[EngineWash.OutletCount];
    Material water, horizon;
    MeshRenderer surface, band;
    Bounds gridBounds;
    RenderTexture current, next;
    double oldEast, oldNorth;
    int oldWorld = -1;
    float hullCarry;
    float Sample() => (float)dice.NextDouble();

    void OnEnable()
    {
        surface = GetComponent<MeshRenderer>();
        gridBounds = GetComponent<MeshFilter>().sharedMesh.bounds;
        water = surface.sharedMaterial;
        // Skybox water is rendered after opaque objects. Blend the outer
        // band over it while keeping the near sea in the opaque capture.
        if (!band)
        {
            var edge = new GameObject("Ocean horizon");
            edge.transform.SetParent(transform,false);
            edge.AddComponent<MeshFilter>().sharedMesh = GetComponent<MeshFilter>().sharedMesh;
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
            var main = spray.main;
            main.maxParticles = 960;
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
    }

    void OnDisable()
    {
        Shader.SetGlobalTexture(Wake,Texture2D.blackTexture);
        if (current) Destroy(current);
        if (next) Destroy(next);
        current = next = null;
        oldWorld = -1;
        hullCarry = 0;
        Array.Clear(jetCarry,0,jetCarry.Length);
        if (spray) spray.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    public void Simulate(double east, double north, float height, Quaternion attitude,
        Vector3 velocity, EngineWash exhaust, Squall air, float dt, Vector3 observer = default)
    {
        state.Sample(east,north,air,Time.timeAsDouble);
        state.Upload();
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

        AdvanceWake(east,north,velocity,dt);
        if (!spray) return;
        Vector3 wind = Vector3.ClampMagnitude(air.Wind-velocity,36);
        // Droplets inherit only some of the wind, but all of the motion
        // between the receding surface and the fixed ship frame.
        Vector3 drift = Vector3.ClampMagnitude(air.Wind*.18f-velocity,36);
        if (Mathf.Abs(clearance) < 6)
            HullSpray(attitude,wind.magnitude,velocity.magnitude,drift,dt);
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

    void AdvanceWake(double east, double north, Vector3 velocity, float dt)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        if (!current)
        {
            current = Field();
            next = Field();
        }
        var offset = new Vector2((float)(east-oldEast),(float)(north-oldNorth));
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
        Shader.SetGlobalVector("_SeaVelocity",Vector3.ClampMagnitude(velocity,32));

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

    void HullSpray(Quaternion attitude, float wind, float speed, Vector3 drift, float dt)
    {
        speed = Mathf.Min(18,speed);
        hullCarry += dt*(80+wind*11+32*speed);
        for (; hullCarry >= 1; hullCarry--)
        {
            float side = Sample() < .5f ? -1 : 1;
            float z = (Sample()*2-1)*5.8f;
            float beam = 2.15f;
            foreach (var part in HullSweep.Fairings)
                if (z >= part.min.z && z <= part.max.z && part.min.y < .3f)
                    beam = Mathf.Max(beam,part.max.x);
            var point = attitude*new Vector3(side*beam,0,z);
            point.y = state.Surface(point,out float depth);
            if (depth <= 0) continue;
            var ship = transform.TransformPoint(point);
            if (ship.y < -.45f || ship.y > 1.8f || Sheltered(ship)) continue;
            float surge = .75f + speed*.31f + Mathf.Clamp01(ship.y+.45f);
            var outward = attitude*new Vector3(side,0,Sample()-.5f);
            Emit(ship,drift + outward*surge + Vector3.up*(.7f + Sample()*surge),surge);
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
            Emit(ship,velocity,2+strength*5);
            JetSprayCount++;
        }
    }

    void Emit(Vector3 ship, Vector3 velocity, float energy)
    {
        bool mist = Sample() < .24f;
        spray.Emit(new ParticleSystem.EmitParams
        {
            position = ship,
            velocity = transform.TransformDirection(velocity),
            startSize = mist ? .09f + Sample()*.062f*energy : .009f + Sample()*.018f,
            startLifetime = (mist ? .16f : .24f) + Sample()*.32f,
            startColor = new Color(1,1,1,mist ? .09f + Sample()*.08f : .39f + Sample()*.37f)
        },1);
    }
}
