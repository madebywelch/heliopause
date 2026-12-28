using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Dust thrown up where there is no air to carry it. Every grain follows
    // its own parabola and drops back in one arc, so nothing billows and
    // nothing hangs. Purely local to each machine, like the exhaust.
    sealed class RegolithSpray
    {
        const int Capacity = 2600;
        struct Grain
        {
            internal Vector3 p, v; // Tangent metres from the ship
            internal float left, floor, size, tone, alpha;
        }

        readonly Grain[] grains = new Grain[Capacity];
        readonly ParticleSystem.Particle[] drawn = new ParticleSystem.Particle[Capacity];
        readonly System.Random random = new(40961);
        readonly RaycastHit[] hits = new RaycastHit[8];
        ParticleSystem motes;
        Material material;
        double latitude, longitude;
        float altitude, carry, wheels;
        Vector3 axle;
        internal int Count { get; private set; }

        float Unit() => (float)random.NextDouble();

        bool Ready(Transform owner)
        {
            if (motes) return true;
            var shader = Resources.Load<Shader>("RegolithGrain");
            if (!shader || !shader.isSupported) return false;
            material = new Material(shader);
            var go = new GameObject("Thrown regolith");
            go.transform.SetParent(owner, false);
            motes = go.AddComponent<ParticleSystem>();
            motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var emission = motes.emission;
            emission.enabled = false;
            var main = motes.main;
            main.maxParticles = Capacity;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.simulationSpeed = 0;
            var draw = go.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial = material;
            draw.renderMode = ParticleSystemRenderMode.Stretch;
            draw.velocityScale = .022f;
            draw.lengthScale = 1.4f;
            draw.minParticleSize = .0006f;
            draw.shadowCastingMode = ShadowCastingMode.Off;
            go.layer = LayerMask.NameToLayer("TransparentFX");
            return true;
        }

        void Throw(Vector3 p, Vector3 v, float floor, float size, float alpha = .85f)
        {
            if (Count == Capacity) return;
            grains[Count++] = new Grain { p = p, v = v, left = 14, floor = floor, size = size, tone = Unit(), alpha = alpha };
        }

        internal void Advance(Expedition game, float dt)
        {
            double r = OceanWorld.Radius;
            var travel = new Vector3((float)((game.Latitude - latitude) * r), game.Local.Position.y - altitude,
                (float)(Math.IEEERemainder(game.SurfaceAngle - longitude, 2 * Math.PI) * r));
            if (game.InOrbit || OceanWorld.HasAir(OceanWorld.World) || travel.sqrMagnitude > 2500) Count = 0;
            latitude = game.Latitude;
            longitude = game.SurfaceAngle;
            altitude = game.Local.Position.y;
            if (OceanWorld.HasAir(OceanWorld.World)) return;
            float g = Orbit.GravityAt(altitude);
            for (int i = Count - 1; i >= 0; i--)
            {
                ref var grain = ref grains[i];
                grain.p += grain.v * dt + Vector3.down * (.5f * g * dt * dt) - travel;
                grain.floor -= travel.y;
                grain.v.y -= g * dt;
                grain.left -= dt;
                if (grain.left <= 0 || grain.v.y < 0 && grain.p.y <= grain.floor || grain.p.sqrMagnitude > 190 * 190)
                    grain = grains[--Count];
            }
            Wheels(game, dt);
        }

        // A jet in vacuum spreads without a boundary. It scours the ground in
        // a low sheet that leaves at the speed of the gas near it.
        internal void Blow(Expedition game, Vector3 mouth, Vector3 axis, float drive, float dt)
        {
            if (drive < .02f || game.InOrbit || OceanWorld.HasAir(OceanWorld.World)) return;
            int n = Physics.RaycastNonAlloc(mouth, axis, hits, 45, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            int best = -1;
            for (int i = 0; i < n; i++)
                if (GroundBed.Terrain(hits[i].collider) && (best < 0 || hits[i].distance < hits[best].distance)) best = i;
            if (best < 0) return;
            var hit = hits[best];
            float reach = hit.distance / 7, pressure = drive / (1 + reach * reach);
            carry = Mathf.Min(60, carry + dt * 900 * pressure);
            var up = game.Rotation * hit.normal;
            var side = Vector3.Cross(up, Mathf.Abs(up.x) < .8f ? Vector3.right : Vector3.forward).normalized;
            var ahead = Vector3.Cross(side, up);
            var centre = game.Rotation * hit.point;
            for (; carry >= 1; carry--)
            {
                float a = 2 * Mathf.PI * Unit(), speed = (5 + 30 * Unit() * Unit()) * Mathf.Sqrt(pressure + .05f);
                var outward = side * Mathf.Cos(a) + ahead * Mathf.Sin(a);
                var from = centre + outward * ((.4f + 1.5f * Unit()) * (1 + .25f * hit.distance)) + up * .05f;
                // Among the grains fly sheets too fine to tell apart.
                bool sheet = Unit() < .14f;
                Throw(from, outward * speed + up * (speed * (.03f + .16f * Unit() * Unit())), from.y - .1f,
                    sheet ? .35f + .55f * Unit() : .012f + .024f * Unit(), sheet ? .085f : .85f);
            }
        }

        // One step or one skid. The point and push are in tangent metres.
        internal void Kick(Vector3 point, Vector3 push, int count, float spread)
        {
            for (int i = 0; i < count; i++)
            {
                var jitter = new Vector3(Unit() - .5f, .5f * Unit(), Unit() - .5f) * spread;
                float share = .25f + .75f * Unit();
                Throw(point + jitter * .12f, push * share + jitter, point.y - .02f, .006f + .012f * Unit());
            }
        }

        void Wheels(Expedition game, float dt)
        {
            if (game.Mounted is not { } trike || !trike.Root || trike.Inside || trike.InAir) { axle = Vector3.zero; return; }
            var root = trike.Root;
            var p = game.Rotation * root.position;
            var v = axle == Vector3.zero ? Vector3.zero : (p - axle) / dt;
            axle = p;
            float speed = new Vector2(v.x, v.z).magnitude;
            if (speed is < .4f or > 40) return;
            wheels += dt * 46 * Mathf.Min(9, speed);
            var forward = game.Rotation * root.forward;
            for (; wheels >= 1; wheels--)
            {
                var hub = p + game.Rotation * (root.right * ((random.Next(2) * 2 - 1) * .5f * trike.Spec.Track) - root.forward * trike.Spec.HalfBase);
                // The rooster tail leaves the tyre a little slower than it turns.
                float share = .15f + .75f * Unit();
                var fling = v * .25f - forward * (speed * .55f * share) + Vector3.up * (speed * .34f * share * Unit())
                    + new Vector3(Unit() - .5f, 0, Unit() - .5f) * .5f;
                Throw(hub + Vector3.up * .04f, fling, hub.y - .03f, .007f + .016f * Unit());
            }
        }

        internal void Submit(Expedition game, Transform owner)
        {
            if (Count == 0)
            {
                if (motes && motes.isPlaying) motes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if (!Ready(owner)) return;
            if (!motes.isPlaying) motes.Play(false);
            var inverse = Quaternion.Inverse(game.Rotation);
            for (int i = 0; i < Count; i++)
            {
                ref var grain = ref grains[i];
                drawn[i] = new ParticleSystem.Particle {
                    position = inverse * grain.p, velocity = inverse * grain.v, startSize = grain.size,
                    startLifetime = 14, remainingLifetime = Mathf.Max(.01f, grain.left),
                    startColor = new Color(grain.tone, 1, 1, grain.alpha)
                };
            }
            motes.SetParticles(drawn, Count);
        }

        internal void Clear()
        {
            Count = 0;
            if (motes) motes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void Dispose()
        {
            if (motes) Object.Destroy(motes.gameObject);
            if (material) Object.Destroy(material);
        }
    }
}
