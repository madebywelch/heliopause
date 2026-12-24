using System;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class EngineWash : MonoBehaviour
{
    const float Exit = -8.285f;
    const float MainSpacing = .54f;
    const float MainLow = .685f;
    const float MainHigh = 1.585f;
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
    [SerializeField] ParticleSystemForceField field;
    [SerializeField] ParticleSystem plume;
    [SerializeField] Transform jets;
    [SerializeField] Light scatter;
    readonly System.Random random = new(9231);
    readonly RaycastHit[] ground = new RaycastHit[12];
    MaterialPropertyBlock emission, pulse;
    float power, start, carry, lift;
    public float VectorAngle { get; private set; }
    public float PortDrive { get; private set; }
    public float StarboardDrive { get; private set; }
    [SerializeField] Transform vectorDrive;
    Quaternion structureBind,nozzleBind;
    readonly Vector3 pivot=new(0,1.135f,-7.5f);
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
        Transform Child(string title, Vector3 position)
        {
            var child = new GameObject(title).transform;
            child.SetParent(transform, false);
            child.position = position;
            child.rotation = Quaternion.identity;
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
        foreach (float side in new[] { -MainSpacing, MainSpacing })
        foreach (float y in new[] { MainLow, MainHigh })
            Outlet(jets,new(side,y,Exit),Vector3.back,.321f);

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
            Mount("Aft lateral",new(2.065f*s,1.425f,-sideAft),Vector3.right*s,.054f,true,sideBow/sideAft);
            Mount("Bow lateral",new(2.065f*s,1.425f,sideBow),Vector3.right*s,.054f,true);
            Mount("Bow trim",new(.594f*s,-.260f,trimArm),Vector3.down,trimRadius,true);

            Mount("Forward lift",new(1.151f*s,-.622f,liftBow),Vector3.down,liftRadius,false);
        }
        controls = banks.ToArray();
        scatter = Child("Exhaust light", new(0, 1.10f, Exit - .55f)).gameObject.AddComponent<Light>();
        scatter.type = LightType.Point;
        scatter.range = 8;
        scatter.intensity = 0;
        field = Child("Plume momentum", new(0, 1.1f, Exit - 3.4f)).gameObject.AddComponent<ParticleSystemForceField>();
        field.shape = ParticleSystemForceFieldShape.Sphere;
        field.endRange = 4.12f;
        field.directionZ = -310;
        field.gravity = -92;
        field.enabled = false;
        var forces = rain.externalForces;
        forces.enabled = true;
        forces.influenceFilter = ParticleSystemGameObjectFilter.List;
        forces.AddInfluence(field);

        plume = Child("Entrained spray", new(0, 0, Exit)).gameObject.AddComponent<ParticleSystem>();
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
#endif

    void OnDisable()
    {
        Shader.SetGlobalVector("_Exhaust",Vector4.zero);
        Shader.SetGlobalVector("_LiftWash",Vector4.zero);
        if (field) field.enabled = false;
    }

    public void Maneuver(Vector3 thrust, float yaw, float pitch,float roll)
    {
        lift=Mathf.Clamp01(thrust.y*1.95f-Mathf.Max(0,thrust.z)*.47f+pitch*.19f);
        float fore=0,port=0,starboard=0;
        foreach (var bank in controls)
        {
            // The impulse is opposite the exhaust. Its moment about the centre
            // of mass selects opposing pairs for yaw, or one lift bank for pitch.
            float command=Vector3.Dot(thrust,bank.force)+bank.torque.x*yaw+bank.torque.y*pitch+bank.torque.z*roll;
            float previous = bank.drive;
            bank.drive = Mathf.MoveTowards(previous, Mathf.Clamp01(command), Time.deltaTime * 14);
            bool liftJet=bank.outlets.Length==1;
            if(liftJet) fore=Mathf.Max(fore,bank.drive);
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
        Shader.SetGlobalVector("_LiftWash",new Vector4(fore,power*Mathf.Sin(VectorAngle*Mathf.Deg2Rad),0,0));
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
        scatter.transform.position=Port(new(0,1.10f,Exit-.55f));
        field.transform.SetPositionAndRotation(Port(new(0,1.1f,Exit-3.4f)),vectorRotation);
        if (throttle > 0 && power == 0 && dt > 0) start = 1;
        start = Mathf.Max(0,start - 1.8f*dt);
        power = Mathf.MoveTowards(power,Mathf.Clamp01(throttle),dt * (throttle > power ? 3 : 1.75f));
        float hot = power * (1 + .038f*Mathf.Sin(Time.time*47));
        bool active = hot > .003f;
        Shader.SetGlobalVector("_Exhaust",new Vector4(hot,density,start,Exit));
        if (jets.gameObject.activeSelf != active) jets.gameObject.SetActive(active);
        if (nozzles)
        {
            emission ??= new MaterialPropertyBlock();
            var glow = Color.Lerp(new Color(.05f,.012f,.003f),new Color(4.6f,8,12),hot);
            emission.SetColor("_EmissionColor",glow + new Color(7.2f,2,.36f) * start);
            nozzles.SetPropertyBlock(emission,lightSlot);
        }
        scatter.color = Color.Lerp(new Color(1,.37f,.10f),new Color(.43f,.72f,1),hot);
        scatter.intensity = 13*hot;
        bool blowing = active && density > .04f;
        if (field.enabled != blowing) field.enabled = blowing;
        if (!active || density <= .04f) return;
        field.directionZ = -310*hot*density;
        field.gravity = -92*hot*density;
        if (dt > 0) Scatter(dt,wind,density);
    }

    void Scatter(float dt, Vector3 wind, float density)
    {
        // A ground jet entrains dust and surface water only when it can reach the ground.
        int count = Physics.RaycastNonAlloc(Port(new(0,1.1f,Exit)),Vector3.down,ground,4.5f);
        float surface = float.NegativeInfinity;
        for (int i=0;i<count;i++)
            if (ground[i].collider is MeshCollider) surface = Mathf.Max(surface,ground[i].point.y);
        float Sample() => (float)random.NextDouble();
        carry += dt*density*(122*power + 260*start);
        for (;carry>=1;carry--)
        {
            float side = Sample()<.5f ? -1 : 1;
            bool spray = surface > -4 && Sample() > .31f;
            float radius = spray ? .94f + Sample()*1.74f : MainSpacing;
            float y = spray ? surface+.12f : (Sample()<.5f ? MainLow : MainHigh);
            plume.Emit(new ParticleSystem.EmitParams
            {
                position = spray?new(side*radius,y,Mathf.Lerp(Exit-2-Sample()*2,pivot.z,lift)):Port(new(side*radius,y,Exit-.2f)),
                velocity = wind*.35f + (spray?Quaternion.identity:vectorRotation)*new Vector3(side*(1.5f+Sample()*3),Sample()*2.9f,-4-power*8),
                startLifetime = .46f+Sample()*.65f,
                startSize = spray ? .22f+Sample()*.89f : .56f+Sample()*1.43f,
                startColor = spray ? new Color(.81f,.89f,1,.42f)
                    : Color.Lerp(new Color(.69f,.78f,.89f,.09f), new Color(1,.59f,.23f,.57f),start)
            },1);
        }
    }
}
