using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Thermal protection is sacrificial. A flight leaves a record in the
    // finish, independent of the pressure hull's mechanical damage.
    public sealed class EntryHeat : MonoBehaviour
    {
        public Expedition game;
        public Shader plasma, finish;
        public float Flux { get; private set; }
        public float Glow { get; private set; }
        public float Wear { get; private set; }

        Vector3 radii, centre, windscreen;
        float beam;
        Vector3 positive, negative, leading, tangent;
        float advection, sweep, sideHeat;
        readonly HullFrost frost = new();
        Material sheath, coating;
        Mesh envelope;
        Light spill;
        readonly List<(MeshFilter mesh, int slot, MaterialPropertyBlock plate)> skins = new();

        // Convective stagnation heating scales with sqrt(density) * speed^3
        // at a fixed nose radius. Normalize to visible incandescence rather
        // than claiming a calibrated material temperature.
        public static float Heating(float speed, float density)
        {
            if (!float.IsFinite(speed) || !float.IsFinite(density) || speed <= 850 || density <= 0) return 0;
            float v = speed / 2090;
            return Mathf.Clamp01(Mathf.Sqrt(density) * v * v * v * Mathf.InverseLerp(850, 1650, speed));
        }

        void LateUpdate()
        {
            if (game.Lost)
            {
                if (spill) spill.enabled = false;
                return;
            }
            float dt = Time.deltaTime * (game.InOrbit ? game.Warp : 1);
            var air = game.weather.Airflow;
            var incoming = Quaternion.Inverse(game.Rotation) *
                (game.InOrbit ? game.Sun.Direction : game.Local.Velocity - air.Wind);
            Flux = game.InOrbit ? HullDamage.SolarHeat(game.Sun.Flux) : Heating(incoming.magnitude, air.Density);
            if (!float.IsFinite(Flux)) Flux = 0;
            frost.Tick(game, dt, Flux);
            if (!envelope)
            {
                if (Flux < .002f) return;
                Initialize();
            }

            Glow = Mathf.Lerp(Glow, Flux, 1 - Mathf.Exp(-dt * (Flux > Glow ? 2.8f : .36f)));
            if (Flux > .001f)
            {
                leading = incoming.normalized;
                // Integrate six independent faces. A subsequent tail-first pass
                // leaves the previous bow discoloration in place.
                float dose = dt * Flux * Flux * .22f;
                positive = Vector3.Min(Vector3.one, positive + Vector3.Max(leading, Vector3.zero) * dose);
                negative = Vector3.Min(Vector3.one, negative + Vector3.Max(-leading, Vector3.zero) * dose);
                Wear = Mathf.Clamp01((positive + negative).magnitude);
                // Direct radiation heats the sunward plate. Only a flow
                // of gas sweeps around the hull and forms a visible shock.
                sideHeat = 0;
                if (!game.InOrbit)
                {
                    sideHeat = Mathf.Sqrt(leading.y * leading.y + leading.z * leading.z);
                    sweep = Mathf.Min(1, sweep + sideHeat * dose);
                    advection += dt * incoming.magnitude / 4000;
                    DrawSheath();
                }
            }
            spill.enabled = Glow > .008f;
            if (spill.enabled)
            {
                spill.intensity = (4 * Glow + 13 * Flux) * (.88f + .12f * leading.z) *
                    (.89f + .17f * Mathf.PerlinNoise(advection * 9, leading.y));
                spill.transform.localPosition = windscreen + new Vector3(leading.x * beam, leading.y * .29f, 0);
            }

            coating.SetVector("_Sweep", new Vector4(sweep, sideHeat, 0, 0));
            coating.SetVector("_Positive", positive);
            coating.SetVector("_Negative", negative);
            coating.SetVector("_Ram", new Vector4(leading.x, leading.y, leading.z, Glow));
            var draw = new RenderParams(coating) { shadowCastingMode = ShadowCastingMode.Off };
            // Reference the live submeshes so dents, punctures and repairs are
            // followed exactly. No extra collision or breakable geometry.
            foreach (var (mesh, slot, plate) in skins)
            {
                if (!mesh || !mesh.gameObject.activeInHierarchy) continue;
                var current = mesh.sharedMesh;
                if (!current || slot >= current.subMeshCount) continue;
                draw.matProps = plate;
                Graphics.RenderMesh(draw, current, slot, mesh.transform.localToWorldMatrix);
            }
        }

        void Initialize()
        {
            // Only ivory and bone belong exclusively to the exterior of
            // the sliding door. Leave its inner trim and hardware clean.
            void Skin(Transform part, bool plate)
            {
                var mesh = part.GetComponent<MeshFilter>();
                var materials = part.GetComponent<Renderer>().sharedMaterials;
                var bind = new MaterialPropertyBlock();
                bind.SetMatrix("_SkinToShip", part.localToWorldMatrix);
                for (int i = 0; i < materials.Length; i++)
                {
                    var name = materials[i].name;
                    if (name is "HullIvory" or "HullBone" ||
                        !plate && name is ("HullOrange" or "HullDark" or "HullAlloy" or "HullIron"))
                        skins.Add((mesh, i, bind));
                }
            }
            Vector3 extents;
            if (game.Model)
            {
                // Only fixed exterior parts set the envelope. Deployed gear
                // and steps extend beyond it while the ship is on the ground.
                var bounds = new Bounds();
                var fixedPose = new MaterialPropertyBlock();
                fixedPose.SetMatrix("_SkinToShip", Matrix4x4.identity);
                foreach (var part in game.Model.Parts)
                {
                    var kind = game.Model.Type.Skin;
                    bool shell = kind.Outer(part), engine = kind.Engine(part);
                    if (shell || engine || kind.Glass(part))
                        bounds.Encapsulate(part.Bounds);

                    // The quartz contributes to the bow profile but never to
                    // the scorch overlay. Follow only the original finish slot
                    // when an impact adds cut edges and exposed lining.
                    bool frame = kind.Girder(part) && part.Material is
                        "Dray chassis  /  Gear  /  Enamel" or "Dray older chassis  /  Gear  /  Enamel";
                    bool skin = frame || shell && kind.Weathers(part);
                    if (skin || engine && kind.Weathers(part) && part.Material != "Kestrel  /  Drive  /  Smoked pearl")
                        skins.Add((part.Transform.GetComponent<MeshFilter>(), 0, fixedPose));
                    else if (part.Path == "Kestrel/Boarding" && part.Name.StartsWith("Entry  /  Rear shield",System.StringComparison.Ordinal))
                    {
                        var stowed = new MaterialPropertyBlock();
                        stowed.SetMatrix("_SkinToShip", part.Transform.localToWorldMatrix);
                        skins.Add((part.Transform.GetComponent<MeshFilter>(), 0, stowed));
                    }
                }
                if (game.CargoRamp is CargoRamp gate)
                {
                    // Only the two outer enamel plates see the airstream.
                    // Keep the exposure in the stowed frame as they unfold.
                    void Shield(MeshRenderer plate)
                    {
                        var stowed = new MaterialPropertyBlock();
                        stowed.SetMatrix("_SkinToShip", plate.transform.localToWorldMatrix);
                        skins.Add((plate.GetComponent<MeshFilter>(), CargoRamp.Enamel, stowed));
                    }
                    Shield(gate.HoodShield);
                    Shield(gate.RampShield);
                }
                centre = bounds.center;
                extents = bounds.extents;
                radii = Vector3.Scale(extents, new Vector3(1.09f, 1.15f, 1.09f));
                windscreen = new Vector3(0, KestrelHelm.Seat.y + KestrelHelm.Eye.y + .37f, KestrelHelm.Seat.z + 1.65f);
                beam = 1.82f;
            }
            else
            {
                var skin = game.damage.skin.transform;
                Skin(skin.Find("Hull"), false);
                Skin(game.hatch, true);
                Skin(skin.Find("Boarding ramp"), true);
                Skin(skin.Find("Boarding tongue"), true);
                Skin(skin.Find("Gear"), true);
                centre = new Vector3(0, 1, -.38f);
                extents = new Vector3(3.35f, 1.81f, 7.62f);
                radii = new Vector3(3.95f, 2.54f, 8.42f);
                windscreen = new Vector3(0, 1.72f, 3.95f);
                beam = 1.37f;
            }
            sheath = new Material(plasma);
            sheath.SetVector("_InverseRadii", new Vector4(1/radii.x, 1/radii.y, 1/radii.z, game.Model ? 1 : 0));
            coating = new Material(finish);
            coating.SetVector("_PlateOrigin", centre);
            coating.SetVector("_PlateScale", new Vector3(1/extents.x, 1/extents.y, 1/extents.z));
            spill = new GameObject("Reentry light").AddComponent<Light>();
            spill.transform.SetParent(transform, false);
            spill.color = new Color(1, .39f, .105f);
            spill.range = game.Model ? 9 : 6;
            spill.shadows = LightShadows.None;
            envelope = ShockMesh();
        }

        void DrawSheath()
        {
            // Work in ellipsoid coordinates, then scale the wake back to
            // metres. Transport the transverse frame through vertical dives.
            Vector3 axis = new Vector3(leading.x/radii.x, leading.y/radii.y, leading.z/radii.z).normalized;
            tangent = Vector3.ProjectOnPlane(tangent, axis).normalized;
            if (tangent.sqrMagnitude < .001f)
                tangent = Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right;
            var model = Matrix4x4.TRS(centre, Quaternion.identity, radii) *
                        Matrix4x4.Rotate(Quaternion.LookRotation(axis, tangent));
            sheath.SetFloat("_Flux", Flux);
            sheath.SetFloat("_Advection", advection);
            var draw = new RenderParams(sheath) { shadowCastingMode = ShadowCastingMode.Off };
            Graphics.RenderMesh(draw, envelope, 0, model);
        }

        // Two nested compression layers. The vertex shader bends their meridians
        // from the stagnation point into a longer turbulent downstream wake.
        static Mesh ShockMesh()
        {
            const int sides = 96, rows = 48;
            var vertices = new List<Vector3>();
            var layers = new List<Vector2>();
            var indices = new List<int>();
            for (int layer = 0; layer < 2; layer++)
            for (int j = 0; j <= rows; j++)
            for (int i = 0; i < sides; i++)
            {
                int a = vertices.Count;
                float angle = i * (2 * Mathf.PI / sides);
                vertices.Add(new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 2f * j / rows));
                layers.Add(new Vector2(layer, 0));
                if (j == rows) continue;
                int b = i == sides-1 ? a+1-sides : a+1;
                indices.Add(a); indices.Add(b); indices.Add(a+sides);
                indices.Add(b); indices.Add(b+sides); indices.Add(a+sides);
            }
            var mesh = new Mesh { name = "Bow shock" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, layers);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 16);
            return mesh;
        }

        void OnDisable() { if (spill) spill.enabled = false; }

        void OnDestroy()
        {
            frost.Dispose();
            if (spill) Destroy(spill.gameObject);
            if (envelope) Destroy(envelope);
            if (sheath) Destroy(sheath);
            if (coating) Destroy(coating);
        }
    }
}
