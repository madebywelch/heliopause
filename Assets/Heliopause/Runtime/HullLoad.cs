using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // The earth that a hull brings up on its back. It lies on the columns of
    // HullForm, slides down them as steeply as the ship is tilted, and pours over
    // the edge. Metres and seconds, in the axes of the ship that carries it.
    internal sealed class HullLoad
    {
        internal const float Deepest = .85f; // More than that stays behind in the hole.
        const float Rest = .62f, Runs = .36f; // Slope at which loose earth lies still, and on a deck that shakes.
        const float Step = 1f / 30;
        internal delegate void Spill(Vector3 point, float volume);

        readonly HullForm form;
        readonly float[] depth, flow;
        readonly bool[] clear; // Out of the ground, so that nothing holds the earth back.
        readonly int width;
        readonly System.Collections.Generic.List<Vector3> points = new(), normals = new();
        readonly System.Collections.Generic.List<Vector2> layers = new();
        readonly System.Collections.Generic.List<int> indices = new();
        readonly int[] corner;
        float owed;
        Mesh mesh;
        Material soil;

        internal float Volume { get; private set; }

        internal HullLoad(HullForm form)
        {
            this.form = form;
            width = HullForm.Wide;
            depth = new float[form.top.Length];
            flow = new float[depth.Length];
            corner = new int[depth.Length];
            clear = new bool[depth.Length];
        }

        internal bool For(HullForm other) => form == other;

        Vector3 Column(int i) => new((i % width - width / 2 + .5f) * HullForm.Cell, form.top[i], (i / width - HullForm.Long / 2 + .5f) * HullForm.Cell);

        // What lies on the deck comes along as far as a hull can carry it. Over tells
        // how far the ground stands above a point of the ship.
        internal void Lift(Func<Vector3, float> over)
        {
            for (int i = 0; i < depth.Length; i++)
            {
                if (float.IsNaN(form.top[i])) continue;
                float above = over(Column(i));
                clear[i] = above < depth[i] + .02f;
                // Lumps and hollows, always the same ones on the same ship.
                float most = Deepest * (.35f + .65f * Rubble.Chance(0, i, 3));
                if (above > depth[i]) depth[i] = Mathf.Min(above, most);
            }
        }

        // Down is the pull of gravity in ship axes, as a unit vector.
        internal void Slide(Vector3 up, bool shaken, float dt, Spill spill)
        {
            float rest = shaken ? Runs : Rest;
            owed = Mathf.Min(owed + dt, .15f);
            for (; owed >= Step; owed -= Step)
            {
                Array.Clear(flow, 0, flow.Length);
                for (int i = 0; i < depth.Length; i++)
                {
                    if (depth[i] <= 0 || !clear[i]) continue;
                    if (depth[i] < .012f) { depth[i] = 0; continue; }
                    // A deck that hangs over drops all of it.
                    if (up.y < .15f) { Shed(i, depth[i], Vector3.zero); depth[i] = 0; continue; }
                    float head = Head(i, up), left = depth[i];
                    for (int side = 0; side < 4 && left > 0; side++)
                    {
                        int dx = side == 0 ? 1 : side == 1 ? -1 : 0, dz = side == 2 ? 1 : side == 3 ? -1 : 0;
                        int j = Beside(i, dx, dz);
                        // Beyond the edge it falls. Beside a drop of the deck it does too.
                        float next = j < 0 ? head - 2 : Head(j, up), fall = head - next - rest * HullForm.Cell;
                        if (fall <= 0) continue;
                        float moved = Mathf.Min(left, .3f * fall * Mathf.Min(1, 3 * depth[i] + .2f));
                        left -= moved;
                        if (j < 0 || form.top[i] - form.top[j] > .9f) Shed(i, moved, new Vector3(dx, 0, dz) * (.6f * HullForm.Cell));
                        // Down at the ground it joins what lies there.
                        else if (clear[j]) flow[j] += moved;
                    }
                    flow[i] += left - depth[i];
                }
                float sum = 0;
                for (int i = 0; i < depth.Length; i++)
                {
                    depth[i] = Mathf.Max(0, depth[i] + flow[i]);
                    if (clear[i]) sum += depth[i];
                }
                Volume = sum * HullForm.Cell * HullForm.Cell;
            }
            void Shed(int i, float amount, Vector3 out_) =>
                spill(Column(i) + out_ + Vector3.up * depth[i], amount * HullForm.Cell * HullForm.Cell);
        }

        float Head(int i, Vector3 up) => Vector3.Dot(up, Column(i) + Vector3.up * depth[i]);

        int Beside(int i, int dx, int dz)
        {
            int x = i % width + dx, z = i / width + dz;
            if (x < 0 || z < 0 || x >= width || z >= HullForm.Long) return -1;
            i = z * width + x;
            return float.IsNaN(form.top[i]) ? -1 : i;
        }

        internal void Drop() { Array.Clear(depth, 0, depth.Length); Volume = 0; }

        // A skin of earth over the loaded columns. Its rim runs into the deck, and
        // the shader cuts it off where it meets the plates.
        internal void Draw(Matrix4x4 ship, Color tint)
        {
            if (Volume < .05f || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (!mesh)
            {
                mesh = new Mesh { name = "Earth on the hull" };
                mesh.MarkDynamic();
                soil = new Material(Resources.Load<Shader>("PackedSoil"));
            }
            // The shader knows the plates of the class that the player flies.
            soil.SetFloat("_Pressed", form == HullForm.Current ? -1 : -2);
            soil.SetVector("_Tint", tint);
            points.Clear(); normals.Clear(); layers.Clear(); indices.Clear();
            const float under = .34f;
            // Eased over the neighbours, or the rim would show the steps of the grid.
            float Lying(int i)
            {
                float sum = 0;
                for (int side = 0; side < 4; side++)
                {
                    int j = Beside(i, side == 0 ? 1 : side == 1 ? -1 : 0, side == 2 ? 1 : side == 3 ? -1 : 0);
                    if (j >= 0) sum += depth[j];
                }
                return .55f * depth[i] + .1125f * sum;
            }
            float Top(int i) => i < 0 ? float.NaN : form.top[i] + Lying(i) - under * Mathf.Clamp01(1 - depth[i] / .08f);
            for (int i = 0; i < depth.Length; i++)
            {
                corner[i] = -1;
                if (float.IsNaN(form.top[i])) continue;
                bool near = false;
                for (int z = -1; z <= 1 && !near; z++)
                for (int x = -1; x <= 1 && !near; x++)
                {
                    int j = Beside(i, x, z);
                    near = j >= 0 && depth[j] > .02f;
                }
                if (!near) continue;
                corner[i] = points.Count;
                var p = Column(i);
                p.y = Top(i);
                float Slope(int dx, int dz)
                {
                    float a = Top(Beside(i, dx, dz)), b = Top(Beside(i, -dx, -dz));
                    return ((float.IsNaN(a) ? p.y - under : a) - (float.IsNaN(b) ? p.y - under : b)) / (2 * HullForm.Cell);
                }
                points.Add(p);
                normals.Add(new Vector3(-Slope(1, 0), 1, -Slope(0, 1)).normalized);
                layers.Add(new Vector2(Lying(i), 0));
            }
            // A rim along the edge of the deck closes the sides.
            for (int z = -1; z < HullForm.Long; z++)
            for (int x = -1; x < width; x++)
            {
                int a = At(x, z), b = At(x + 1, z), c = At(x, z + 1), d = At(x + 1, z + 1);
                if (a >= 0 && b >= 0 && c >= 0 && d >= 0) { Three(a, c, b); Three(b, c, d); }
                Wall(x, z, 1, 0);
                Wall(x, z, 0, 1);
            }
            if (indices.Count == 0) return;
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, layers);
            mesh.SetTriangles(indices, 0);
            Graphics.RenderMesh(new RenderParams(soil) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true,
                worldBounds = new Bounds(ship.GetPosition(), Vector3.one * 60) }, mesh, 0, ship);

            int At(int x, int z) => x < 0 || z < 0 || x >= width || z >= HullForm.Long ? -1 : corner[z * width + x];
            void Three(int a, int b, int c) { indices.Add(a); indices.Add(b); indices.Add(c); }
            // Between two columns with nothing on one side the earth ends in a face.
            void Wall(int x, int z, int dx, int dz)
            {
                int a = At(x, z), b = At(x + dx, z + dz);
                if (a < 0 || b < 0) return;
                bool one = At(x + dz, z + dx) >= 0 && At(x + dx + dz, z + dz + dx) >= 0, two = At(x - dz, z - dx) >= 0 && At(x + dx - dz, z + dz - dx) >= 0;
                if (one == two) return;
                var out_ = new Vector3(dz, 0, dx) * (one ? -1 : 1);
                int first = points.Count;
                foreach (int k in stackalloc[] { a, b })
                {
                    points.Add(points[k] + out_ * (.4f * HullForm.Cell) - Vector3.up * (layers[k].x + under));
                    normals.Add((out_ + .3f * Vector3.up).normalized);
                    layers.Add(layers[k]);
                }
                Three(a, first, b);
                Three(b, first, first + 1);
            }
        }

        internal void Dispose()
        {
            if (mesh) Object.Destroy(mesh);
            if (soil) Object.Destroy(soil);
        }
    }
}
