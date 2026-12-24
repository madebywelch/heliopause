using System;
using Heliopause;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class EngineWash : MonoBehaviour
{
    [Serializable]
    sealed class Bell
    {
        public Transform exit;
        public Light glow;
        public ParticleSystemForceField momentum;
    }

    [Serializable]
    sealed class Bank
    {
        public Renderer[] outlets;
        public Light lamp;
        public Vector3 force;
        public Vector3 torque;
        [NonSerialized] public float drive;
    }
    [SerializeField] Bank[] controls = Array.Empty<Bank>();
    [SerializeField] Renderer nozzles;
    [SerializeField] int lightSlot = -1;
    [SerializeField] Bell[] bells = Array.Empty<Bell>();
    [SerializeField] ParticleSystem plume;
    [SerializeField] Transform jets;
    readonly System.Random random = new(9231);
    readonly RaycastHit[] ground = new RaycastHit[12];
    MaterialPropertyBlock emission, pulse;
    float power, start, carry, lift;
    // Four movable stern outlets, two fixed bow lifts. The surface solver
    // and spray both receive the very transforms used to draw the jets.
    public const int OutletCount = 6;
    readonly Vector4[] outlets = new Vector4[OutletCount];
    readonly Vector4[] directions = new Vector4[OutletCount];
    public bool GetOutlet(int index, out Vector3 origin, out Vector3 axis, out float strength)
    {
        origin = outlets[index];
        axis = directions[index];
        strength = outlets[index].w;
        return strength > .001f;
    }
    public float VectorAngle { get; private set; }
    public float PortDrive { get; private set; }
    public float StarboardDrive { get; private set; }
    [SerializeField] Transform vectorDrive;
    Quaternion structureBind,nozzleBind;
    static readonly Vector3 pivot=DriveLayout.Pivot;
    Quaternion vectorRotation=Quaternion.identity;
    void Awake()
    {
        if(vectorDrive) structureBind=vectorDrive.localRotation;
        if(nozzles) nozzleBind=nozzles.transform.localRotation;
    }

    Vector3 Port(Vector3 point) => pivot+vectorRotation*(point-pivot);

#if UNITY_EDITOR
    public void Initialize(Transform hull, ParticleSystem rain)
    {
        vectorDrive=hull.Find("VectorDrive");
        foreach (var part in hull.GetComponentsInChildren<Renderer>(true))
        {
            if (!part.name.StartsWith("Nozzles", StringComparison.Ordinal)) continue;
            int slot = Array.FindIndex(part.sharedMaterials, m => m && m.name == "HullLight");
            if (slot < 0) continue;
            nozzles = part;
            lightSlot = slot;
            break;
        }
        if (!vectorDrive || !nozzles)
            throw new InvalidOperationException("Missing drive hinge mesh or emissive nozzle throats on " + hull.name);
        Transform Child(string title, Vector3 position, Transform parent=null)
        {
            var child = new GameObject(title).transform;
            child.SetParent(parent ? parent : transform, false);
            child.localPosition = position;
            return child;
        }
        jets = Child("Exhaust cones", Vector3.zero);
        var shader = ShoreBuilder.MaterialAsset("Exhaust", "Exhaust");
        Renderer Outlet(Transform group, Vector3 port, Vector3 exhaust, float radius)
        {
            // The shader integrates a canonical jet with a .46 radius and -Z axis.
            float scale = radius / .46f;
            var volume = GameObject.CreatePrimitive(PrimitiveType.Cube);
            volume.name = "Plasma";
            DestroyImmediate(volume.GetComponent<Collider>());
            volume.transform.SetParent(group,false);
            volume.transform.localPosition = port + exhaust * (4.7f * scale);
            volume.transform.localRotation = Quaternion.FromToRotation(Vector3.back,exhaust);
            volume.transform.localScale = new Vector3(2.6f, 2.6f, 10) * scale;
            var r = volume.GetComponent<Renderer>();
            r.sharedMaterial = shader;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }
        // Four bearings share one hinge axis. Parenting all effects to the
        // actual mouth keeps their offsets fixed throughout the gimbal sweep.
        var forces = rain.externalForces;
        forces.enabled = true;
        forces.influenceFilter = ParticleSystemGameObjectFilter.List;
        Bell Attach(string name, float x)
        {
            var exit=Child(name,new(x,DriveLayout.Height,DriveLayout.Exit),jets);
            Outlet(exit,Vector3.zero,Vector3.back,.321f);
            var glow=Child("Exhaust light",Vector3.back*.47f,exit).gameObject.AddComponent<Light>();
            glow.type=LightType.Point;
            glow.range=4.8f;
            glow.intensity=0;
            var field=Child("Plume momentum",Vector3.back*1.85f,exit).gameObject.AddComponent<ParticleSystemForceField>();
            field.shape=ParticleSystemForceFieldShape.Sphere;
            field.endRange=1.85f;
            field.enabled=false;
            forces.AddInfluence(field);
            return new Bell { exit=exit, glow=glow, momentum=field };
        }
        bells=new[]
        {
            Attach("Port outer",-DriveLayout.Outer), Attach("Port inner",-DriveLayout.Inner),
            Attach("Starboard inner",DriveLayout.Inner), Attach("Starboard outer",DriveLayout.Outer)
        };

        ValidateMounts();

        var banks = new System.Collections.Generic.List<Bank>();
        void Mount(string name, Vector3 center, Vector3 axis, float radius, bool paired, float translation = 1)
        {
            var root = Child(name,center);
            var force = -axis;
            var moment = Vector3.Cross(center,force);
            var bank = new Bank
            {
                force = force * translation,
                torque = new Vector3(moment.y/Mathf.Abs(center.z),moment.x/Mathf.Abs(center.z),Mathf.Clamp(moment.z,-1,1)),
                outlets = new Renderer[paired ? 2 : 1]
            };
            for (int i = 0; i < bank.outlets.Length; i++)
            {
                var offset = paired ? Vector3.forward * (.175f * (i - .5f)) : Vector3.zero;
                bank.outlets[i] = Outlet(root,offset,axis,radius);
                bank.outlets[i].enabled = false;
            }
            bank.lamp = new GameObject("Jet glow").AddComponent<Light>();
            bank.lamp.transform.SetParent(root,false);
            bank.lamp.transform.localPosition = axis * (1.6f * radius);
            bank.lamp.type = LightType.Point;
            bank.lamp.color = new Color(.52f,.78f,1);
            bank.lamp.range = radius * 6;
            bank.lamp.enabled = false;
            banks.Add(bank);
        }
        // Equal chamber pressure gives thrust proportional to exit area. Throttle
        // the longer lever arm back for translation so it does not induce a turn.
        const float sideAft = 5.1825f, sideBow = 3.5325f;
        const float trimArm = 5.0625f, liftBow = 3.045f;
        const float trimRadius = .064f, liftRadius = .345f;

        foreach (float s in new[] { -1f, 1f })
        {
            Mount("Aft lateral",new(DriveLayout.AftRcs*s,1.425f,-sideAft),Vector3.right*s,.054f,true,sideBow/sideAft);
            Mount("Bow lateral",new(2.065f*s,1.425f,sideBow),Vector3.right*s,.054f,true);
            Mount("Bow trim",new(.594f*s,-.260f,trimArm),Vector3.down,trimRadius,true);

            Mount("Forward lift",new(1.151f*s,-.622f,liftBow),Vector3.down,liftRadius,false);
        }
        controls = banks.ToArray();
        plume = Child("Entrained spray", pivot).gameObject.AddComponent<ParticleSystem>();
        plume.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = plume.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 450;
        main.gravityModifier = .54f;
        var emit = plume.emission;
        emit.enabled = false;
        var shape = plume.shape;
        shape.enabled = false;
        var size = plume.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,.3f,1,1));
        var alpha = plume.colorOverLifetime;
        alpha.enabled = true;
        var fade = new Gradient { alphaKeys = new[] { new GradientAlphaKey(1, .12f), new GradientAlphaKey(0, 1) } };
        alpha.color = fade;
        var particles = plume.GetComponent<ParticleSystemRenderer>();
        particles.sharedMaterial = ShoreBuilder.MaterialAsset("Spray", "Spray");
        particles.shadowCastingMode = ShadowCastingMode.Off;
        jets.gameObject.SetActive(false);
    }

    // The FBX and jet layout are built by different tools. Measure the imported
    // throat centres in ship coordinates before saving a newly assembled scene.
    void ValidateMounts()
    {
        var vertices=nozzles.GetComponent<MeshFilter>().sharedMesh.vertices;
        foreach(var bell in bells)
        {
            var exit=bell.exit.position;
            Bounds throat=default;
            bool found=false;
            foreach(var vertex in vertices)
            {
                var p=nozzles.transform.TransformPoint(vertex);
                if (Mathf.Abs(p.x-exit.x)>.5f*(DriveLayout.Outer-DriveLayout.Inner)) continue;
                if (found) throat.Encapsulate(p);
                else throat=new Bounds(p,Vector3.zero);
                found=true;
            }
            var delta=throat.center-exit;
            if (!found || new Vector2(delta.x,delta.y).magnitude>.002f || delta.z<0 || delta.z>.48f)
                throw new InvalidOperationException($"{bell.exit.name} exhaust at {exit:F4} does not align with the imported throat at {throat.center:F4}. Check Hull.fbx and DriveLayout.");
        }
    }
#endif

    void OnDisable()
    {
        Shader.SetGlobalVector("_Exhaust",Vector4.zero);
        Array.Clear(outlets,0,outlets.Length);
        Shader.SetGlobalVectorArray("_JetMouth",outlets);
        if (jets) jets.gameObject.SetActive(false);
    }

    public void Maneuver(Vector3 thrust, float yaw, float pitch,float roll)
    {
        // Each bearing can swing from aft to vertical. Pitch authority is
        // differential lift between the bow jets and the rear mounts.
        float angle=Mathf.Atan2(Mathf.Max(0,thrust.y),Mathf.Max(0,thrust.z));
        lift=Mathf.Clamp01(angle*(2/Mathf.PI)+pitch*.19f);
        float port=0,starboard=0;
        foreach (var bank in controls)
        {
            // The impulse is opposite the exhaust. Its moment about the centre
            // of mass selects opposing pairs for yaw, or one lift bank for pitch.
            float command=Vector3.Dot(thrust,bank.force)+bank.torque.x*yaw+bank.torque.y*pitch+bank.torque.z*roll;
            if (power <= 0) command = 0;
            float previous = bank.drive;
            bank.drive = Mathf.MoveTowards(previous, Mathf.Clamp01(command), Time.deltaTime * 14);
            bool liftJet=bank.outlets.Length==1;
            if(bank.torque.z<0) port=Mathf.Max(port,bank.drive);
            if(bank.torque.z>0) starboard=Mathf.Max(starboard,bank.drive);
            if (previous == bank.drive) continue;
            bool on = bank.drive > .012f;
            bank.lamp.enabled = on;
            bank.lamp.intensity = bank.drive * (liftJet ? .74f : .12f);
            pulse ??= new MaterialPropertyBlock();
            pulse.SetFloat("_JetDrive", bank.drive * (liftJet ? .71f : .98f));
            foreach (var outlet in bank.outlets)
            {
                outlet.enabled = on;
                if (on) outlet.SetPropertyBlock(pulse);
            }
        }
        PortDrive=port;
        StarboardDrive=starboard;
    }

    public void Simulate(float throttle, float atmosphericDensity, Vector3 wind)
    {
        float dt = Mathf.Min(.1f,Time.deltaTime);
        float density = Mathf.Clamp01(atmosphericDensity);
        VectorAngle=Mathf.MoveTowards(VectorAngle,throttle>0?lift*90:0,dt*93);
        vectorRotation=Quaternion.AngleAxis(-VectorAngle,Vector3.right);
        jets.SetPositionAndRotation(Port(Vector3.zero),vectorRotation);
        if(vectorDrive && nozzles)
        {
            // The FBX has a half-turn about the up axis. Both moving meshes
            // share the drive cradle origin. The exhaust uses ship coordinates.
            var local=Quaternion.Inverse(vectorRotation);
            var localPivot=new Vector3(0,pivot.y,-pivot.z);
            var offset=localPivot-local*localPivot;
            vectorDrive.SetLocalPositionAndRotation(offset,local*structureBind);
            nozzles.transform.SetLocalPositionAndRotation(offset,local*nozzleBind);
        }
        if (throttle > 0 && power == 0 && dt > 0) start = 1;
        start = Mathf.Max(0,start - 1.8f*dt);
        power = Mathf.MoveTowards(power,Mathf.Clamp01(throttle),dt * (throttle > power ? 3 : 1.75f));
        float hot = power * (1 + .038f*Mathf.Sin(Time.time*47));
        bool active = hot > .003f;
        int outlet=0;
        void Publish(Vector3 p, Vector3 axis, float drive)
        {
            outlets[outlet]=new Vector4(p.x,p.y,p.z,drive*density);
            directions[outlet++]=axis;
        }
        foreach(var bell in bells) Publish(bell.exit.position,-bell.exit.forward,hot);
        foreach(var bank in controls)
            if(bank.outlets.Length==1) Publish(bank.lamp.transform.parent.position,-bank.force,bank.drive);
        Shader.SetGlobalVector("_Exhaust",new Vector4(hot,density,start,0));
        Shader.SetGlobalVectorArray("_JetMouth",outlets);
        Shader.SetGlobalVectorArray("_JetDirection",directions);
        if (jets.gameObject.activeSelf != active) jets.gameObject.SetActive(active);
        if (nozzles)
        {
            emission ??= new MaterialPropertyBlock();
            var glow = Color.Lerp(new Color(.05f,.012f,.003f),new Color(4.6f,8,12),hot);
            emission.SetColor("_EmissionColor",glow + new Color(7.2f,2,.36f) * start);
            nozzles.SetPropertyBlock(emission,lightSlot);
        }
        bool blowing = active && density > .04f;
        var color = Color.Lerp(new Color(1,.37f,.10f),new Color(.43f,.72f,1),hot);
        foreach(var bell in bells)
        {
            bell.glow.color=color;
            bell.glow.intensity=4*hot;
            var field=bell.momentum;
            if (field.enabled != blowing) field.enabled=blowing;
            if (!blowing) continue;
            field.directionZ=-225*hot*density;
            field.gravity=-51*hot*density;
        }
        if (blowing && dt>0 && bells.Length>0) Scatter(dt,wind,density);
    }

    void Scatter(float dt, Vector3 wind, float density)
    {
        float Sample() => (float)random.NextDouble();
        carry += dt*density*(122*power + 260*start);
        for (;carry>=1;carry--)
        {
            var exit=bells[random.Next(bells.Length)].exit;
            float phase=Sample()*2*Mathf.PI;
            var radial=vectorRotation*new Vector3(Mathf.Cos(phase),Mathf.Sin(phase),0);
            var axis=-exit.forward;
            var origin=exit.position;
            Vector3 position=origin+axis*.12f+radial*(.18f*Sample());
            Vector3 velocity=axis*(4+power*8)+radial*(Sample()*1.5f);
            bool spray=false;
            if (Sample()>.31f)
            {
                // Constrain entrainment to the first surface inside this bell's cone.
                var direction=(axis+radial*(.37f*Sample())).normalized;
                float range=4+power*6;
                int count=Physics.RaycastNonAlloc(origin,direction,ground,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++)
                {
                    ref var hit=ref ground[i];
                    if (hit.collider is not MeshCollider || hit.distance>=range) continue;
                    range=hit.distance;
                    spray=true;
                    position=hit.point+hit.normal*.08f;
                    var tangent=Vector3.ProjectOnPlane(direction+radial*.31f,hit.normal);
                    velocity=tangent.normalized*(2+power*5)+hit.normal*1.1f;
                }
            }
            plume.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = wind*.35f + velocity,
                startLifetime = .46f+Sample()*.65f,
                startSize = spray ? .22f+Sample()*.89f : .56f+Sample()*1.43f,
                startColor = spray ? new Color(.81f,.89f,1,.42f)
                    : Color.Lerp(new Color(.69f,.78f,.89f,.09f), new Color(1,.59f,.23f,.57f),start)
            },1);
        }
    }
}
