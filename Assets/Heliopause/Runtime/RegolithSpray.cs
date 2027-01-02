using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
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
            internal Vector3 p, v, source; // Tangent metres from the ship
            internal float left, floor, size, tone, alpha;
        }

        NativeList<Grain> grains;
        readonly GrainBarriers barriers = new();
        Quaternion previous = Quaternion.identity;
        int checkedCount;
        NativeArray<ParticleSystem.Particle> drawn;
        readonly System.Random random = new(40961);

        ParticleSystem motes;
        Material material;
        double latitude, longitude;
        float altitude, carry, wheels;
        Vector3 axle;
        internal int Count => grains.IsCreated ? grains.Length : 0;

        internal GrainBarriers.Field Obstacles(Expedition game)
        {
            barriers.Refresh(game);
            return barriers.Current;
        }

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
            ThrowFrom(p, p, v, floor, size, alpha);
        }

        void ThrowFrom(Vector3 source, Vector3 p, Vector3 v, float floor, float size, float alpha = .85f)
        {
            if (Count == Capacity) return;
            if (!grains.IsCreated) grains = new(Capacity, Allocator.Persistent);
            grains.Add(new Grain { source = source, p = p, v = v, left = 14, floor = floor, size = size, tone = Unit(), alpha = alpha });
        }

        // The static world sees only the arc. The ship also moves under it.
        // Include the sideways spread at launch, before the first billboard.
        [BurstCompile]
        struct Flight : IJob
        {
            internal NativeList<Grain> grains;
            internal GrainBarriers.Field field;
            internal quaternion inverse, prior;
            internal float3 travel;
            internal float dt, gravity;
            internal int first, fresh;

            public void Execute()
            {
                for (int i = grains.Length - 1; i >= first; --i)
                {
                    var grain = grains[i];
                    float3 start = grain.p;
                    float3 v = grain.v;
                    float3 end = start + v * dt - travel;
                    end.y -= .5f * gravity * dt * dt;
                    grain.floor -= travel.y;
                    grain.v.y -= gravity * dt;
                    grain.left -= dt;
                    float3 a = math.rotate(inverse, start - travel);
                    float3 b = math.rotate(inverse, end);
                    if (grain.left <= 0 || grain.v.y < 0 && end.y <= grain.floor || math.lengthsq(end) > 190 * 190 ||
                        i >= fresh && field.Stops(math.rotate(inverse, (float3)grain.source - travel), a, math.rotate(prior, grain.source)) ||
                        dt > 0 && field.Stops(a, b, math.rotate(prior, start)))
                    {
                        grains.RemoveAtSwapBack(i);
                        continue;
                    }
                    grain.p = end;
                    grains[i] = grain;
                }
            }
        }

        internal void Advance(Expedition game, float dt)
        {
            double r = OceanWorld.Radius;
            var travel = new Vector3((float)((game.Latitude - latitude) * r), game.Local.Position.y - altitude,
                (float)(Math.IEEERemainder(game.SurfaceAngle - longitude, 2 * Math.PI) * r));
            if (game.InOrbit || OceanWorld.HasAir(OceanWorld.World) || travel.sqrMagnitude > 2500) Clear();
            latitude = game.Latitude;
            longitude = game.SurfaceAngle;
            altitude = game.Local.Position.y;
            if (OceanWorld.HasAir(OceanWorld.World)) return;
            var inverse = Quaternion.Inverse(game.Rotation);
            if (Count > 0)
            {
                new Flight { grains = grains, field = Obstacles(game), inverse = inverse, prior = previous,
                    travel = travel, gravity = Orbit.GravityAt(altitude), dt = dt, fresh = checkedCount }.Run();
            }
            previous = inverse;
            checkedCount = Count;
            Wheels(game, dt);
        }

        // A jet in vacuum spreads without a boundary. It scours the ground in
        // a low sheet that leaves at the speed of the gas near it.
        internal void Blow(Expedition game, Vector3 mouth, Vector3 axis, float drive, float dt)
        {
            if (drive < .02f || game.InOrbit || OceanWorld.HasAir(OceanWorld.World)) return;
            // A roof or a deck shields the soil below it from the jet.
            if (!Physics.Raycast(mouth, axis, out var hit, 45, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                || !GroundBed.Terrain(hit.collider)) return;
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
                ThrowFrom(centre, from, outward * speed + up * (speed * (.03f + .16f * Unit() * Unit())), from.y - .1f,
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
                ThrowFrom(point, point + jitter * .12f, push * share + jitter, point.y - .02f, .006f + .012f * Unit());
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
            bool Soil(float side) => Physics.Raycast(root.TransformPoint(side * .5f * trike.Spec.Track, .5f, -trike.Spec.HalfBase),
                -root.up, out var hit, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && GroundBed.Terrain(hit.collider);
            bool left = Soil(-1), right = Soil(1);
            for (; wheels >= 1; wheels--)
            {
                int side = random.Next(2) * 2 - 1;
                if (!(side < 0 ? left : right)) continue;
                var hub = p + game.Rotation * (root.right * (side * .5f * trike.Spec.Track) - root.forward * trike.Spec.HalfBase);
                // The rooster tail leaves the tyre a little slower than it turns.
                float share = .15f + .75f * Unit();
                var fling = v * .25f - forward * (speed * .55f * share) + Vector3.up * (speed * .34f * share * Unit())
                    + new Vector3(Unit() - .5f, 0, Unit() - .5f) * .5f;
                Throw(hub + Vector3.up * .04f, fling, hub.y - .03f, .007f + .016f * Unit());
            }
        }

        internal void Submit(Expedition game, Transform owner)
        {
            if (Count > checkedCount)
            {
                if (checkedCount == 0) barriers.Refresh(game);
                var turn = Quaternion.Inverse(game.Rotation);
                new Flight { grains = grains, field = barriers.Current, inverse = turn, prior = turn,
                    first = checkedCount, fresh = checkedCount }.Run();
                checkedCount = Count;
            }
            if (Count == 0)
            {
                if (motes && motes.isPlaying) motes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if (!Ready(owner)) return;
            if (!motes.isPlaying) motes.Play(false);
            if (!drawn.IsCreated) drawn = new(Capacity, Allocator.Persistent);
            new Billboards { grains = grains.AsArray(), drawn = drawn, inverse = Quaternion.Inverse(game.Rotation) }.Run();
            motes.SetParticles(drawn, Count);
        }

        [BurstCompile]
        struct Billboards : IJob
        {
            [ReadOnly] internal NativeArray<Grain> grains;
            [WriteOnly] internal NativeArray<ParticleSystem.Particle> drawn;
            internal quaternion inverse;

            public void Execute()
            {
                for (int i = 0; i < grains.Length; ++i)
                {
                    var grain = grains[i];
                    drawn[i] = new ParticleSystem.Particle {
                        position = math.rotate(inverse, grain.p), velocity = math.rotate(inverse, grain.v), startSize = grain.size,
                        startLifetime = 14, remainingLifetime = math.max(.01f, grain.left),
                        startColor = new Color32((byte)(grain.tone * 255 + .5f), 255, 255, (byte)(grain.alpha * 255 + .5f))
                    };
                }
            }
        }

        internal void Clear()
        {
            if (grains.IsCreated) grains.Clear();
            checkedCount = 0;
            if (motes) motes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void Dispose()
        {
            barriers.Dispose();
            if (drawn.IsCreated) drawn.Dispose();
            if (grains.IsCreated) grains.Dispose();
            if (motes) Object.Destroy(motes.gameObject);
            if (material) Object.Destroy(material);
        }
    }
}
