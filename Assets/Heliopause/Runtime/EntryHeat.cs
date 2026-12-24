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

        static readonly Vector3 Radii = new(3.95f, 2.54f, 8.42f);
        static readonly Vector3 Centre = new(0, 1, -.38f);
        Vector3 positive, negative, leading, tangent;
        float advection, sweep, sideHeat;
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
                spill.transform.localPosition = new Vector3(leading.x * 1.37f, 1.72f + leading.y * .29f, 3.95f);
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
                draw.matProps = plate;
                Graphics.RenderMesh(draw, mesh.sharedMesh, slot, mesh.transform.localToWorldMatrix);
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
            var skin = game.damage.skin.transform;
            Skin(skin.Find("Hull"), false);
            Skin(game.hatch, true);
            Skin(skin.Find("Boarding ramp"), true);
            Skin(skin.Find("Boarding tongue"), true);
            Skin(skin.Find("Gear"), true);
            sheath = new Material(plasma);
            sheath.SetVector("_InverseRadii", new Vector3(1 / Radii.x, 1 / Radii.y, 1 / Radii.z));
            coating = new Material(finish);
            spill = new GameObject("Reentry light").AddComponent<Light>();
            spill.transform.SetParent(transform, false);
            spill.color = new Color(1, .39f, .105f);
            spill.range = 6;
            spill.shadows = LightShadows.None;
            envelope = ShockMesh();
        }

        void DrawSheath()
        {
            // Work in ellipsoid coordinates, then scale the wake back to
            // metres. Transport the transverse frame through vertical dives.
            Vector3 axis = new Vector3(leading.x/Radii.x, leading.y/Radii.y, leading.z/Radii.z).normalized;
            tangent = Vector3.ProjectOnPlane(tangent, axis).normalized;
            if (tangent.sqrMagnitude < .001f)
                tangent = Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right;
            var model = Matrix4x4.TRS(Centre, Quaternion.identity, Radii) *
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
            if (spill) Destroy(spill.gameObject);
            if (envelope) Destroy(envelope);
            if (sheath) Destroy(sheath);
            if (coating) Destroy(coating);
        }
    }
}
