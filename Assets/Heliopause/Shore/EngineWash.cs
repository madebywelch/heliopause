using System;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class EngineWash : MonoBehaviour
{
    const float Exit = -8.25f;
    [SerializeField] Renderer nozzles;
    [SerializeField] int lightSlot = -1;
    [SerializeField] ParticleSystemForceField field;
    [SerializeField] ParticleSystem plume;
    [SerializeField] Transform jets;
    [SerializeField] Light scatter;
    readonly System.Random random = new(9231);
    readonly RaycastHit[] ground = new RaycastHit[12];
    MaterialPropertyBlock emission;
    float power, start, carry;

#if UNITY_EDITOR
    public void Initialize(Transform hull, ParticleSystem rain)
    {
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
        foreach (float side in new[] { -.675f, .675f })
        foreach (float y in new[] { .535f, 1.735f })
        {
            var volume = GameObject.CreatePrimitive(PrimitiveType.Cube);
            volume.name = "Plasma";
            DestroyImmediate(volume.GetComponent<Collider>());
            volume.transform.SetParent(jets,false);
            volume.transform.localPosition = new Vector3(side, y, Exit - 4.7f);
            volume.transform.localScale = new Vector3(2.6f, 2.6f, 10);
            var r = volume.GetComponent<Renderer>();
            r.sharedMaterial = shader;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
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
        if (field) field.enabled = false;
    }

    public void Simulate(float throttle, float atmosphericDensity, Vector3 wind)
    {
        float dt = Mathf.Min(.1f,Time.deltaTime);
        float density = Mathf.Clamp01(atmosphericDensity);
        if (throttle > .08f && power < .005f && dt > 0) start = 1;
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
        int count = Physics.RaycastNonAlloc(new(0,.30f,Exit - 3),Vector3.down,ground,4.5f);
        float surface = float.NegativeInfinity;
        for (int i=0;i<count;i++)
            if (ground[i].collider is MeshCollider) surface = Mathf.Max(surface,ground[i].point.y);
        float Sample() => (float)random.NextDouble();
        carry += dt*density*(122*power + 260*start);
        for (;carry>=1;carry--)
        {
            float side = Sample()<.5f ? -1 : 1;
            bool spray = surface > -4 && Sample() > .31f;
            float radius = spray ? .94f + Sample()*1.74f : .675f;
            float y = spray ? surface+.12f : (Sample()<.5f ? .53f : 1.73f);
            plume.Emit(new ParticleSystem.EmitParams
            {
                position = new(side*radius,y,Exit - (spray ? 2+Sample()*2 : .2f)),
                velocity = wind*.35f + new Vector3(side*(1.5f+Sample()*3),Sample()*2.9f,-4-power*8),
                startLifetime = .46f+Sample()*.65f,
                startSize = spray ? .22f+Sample()*.89f : .56f+Sample()*1.43f,
                startColor = spray ? new Color(.81f,.89f,1,.42f)
                    : Color.Lerp(new Color(.69f,.78f,.89f,.09f), new Color(1,.59f,.23f,.57f),start)
            },1);
        }
    }
}
