using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A hull driven into the ground. Every patch of skin that moves into fresh
    // soil is resisted, over its own area and along its own slope, and the six
    // rates of the ship are solved together and implicitly. The ground can only
    // take speed away, so the step stays stable for rock as well as for snow and
    // from a walking pace to orbital speed. Steps are cut by distance, never by
    // frame, so no speed can tunnel through and the frame rate does not matter.
    internal sealed class GroundPlough
    {
        const float Stride = .2f, Tick = 1f / 120, Creep = .05f;
        // Soil packed round a deep hull grips it, by this share of the stiffness.
        const float Grip = 1.3f;
        // Rock that a hull has shattered carries no more than packed soil, Pa.
        const float Rubble = 6e4f;
        const float Rough = .7f; // Friction of a torn hull at rest on broken ground.
        const float Trust = .5f; // Seconds without a movement before the ground is trusted.
        const int Side = 192; // Half-metre cells, a 96 m window that wraps.

        struct Soil
        {
            internal int x, z;
            internal float top, cut; // Old surface, and how deep the hull has cut.
            internal byte rock;      // Share of bedrock, in steps of the blend.
        }

        internal struct Body
        {
            internal double east, height, north;
            internal Quaternion pose;
            internal Vector3 velocity, spin;
        }

        internal struct Blow
        {
            internal Vector3 point, inward;
            internal float speed;
        }

        readonly struct Node
        {
            internal readonly double east, north;
            internal readonly float depth, width;
            internal Node(double east, double north, float depth, float width)
            {
                this.east = east;
                this.north = north;
                this.depth = depth;
                this.width = width;
            }
        }

        readonly Soil[] bed = new Soil[Side * Side];
        readonly double[,] system = new double[6,7];
        readonly List<Node> trench = new();
        readonly List<(int x, int z, float y)> cuts = new();
        readonly double[] arm6 = new double[6];
        HullForm form;
        // Loose ground mixed with rock in equal steps, for the place it is in.
        readonly GroundMatter[] blend = new GroundMatter[17];
        GroundMatter matter, loose;
        Vector3 up;
        float lip;   // How well this slope keeps broken ground in place.
        float still;
        bool broken; // The blow is over and the shattered ground has to carry the weight.
        double sampledEast, sampledNorth;
        double cutEast, cutNorth;
        float cutWeight, cutDepth, cutWide, sinceNode;
        int world;

        internal bool Touching { get; private set; }
        internal bool Started { get; private set; }
        internal float Travel { get; private set; }     // Metres since first contact.
        internal float Clock { get; private set; }      // Seconds since first contact.
        internal float Peak { get; private set; }       // Highest deceleration, m/s².
        internal float EntrySpeed { get; private set; }
        internal float Idle { get; private set; }       // Seconds since the last contact.
        internal float Rock { get; private set; }
        internal GroundMatter Matter => matter;
        internal bool Level => up.y > .97f;
        internal Blow Worst;
        internal Vector3 Mouth { get; private set; }    // Where soil is being thrown, from the hull datum.
        internal (double east, double north) Entry { get; private set; } // Where the hull broke the surface.

        internal void Begin()
        {
            Array.Fill(bed, new Soil { x = int.MinValue });
            trench.Clear();
            form = HullForm.Current;
            world = World;
            Started = Touching = false;
            Travel = Clock = Peak = EntrySpeed = Idle = Rock = sinceNode = still = 0;
            broken = false;
            cutWeight = cutDepth = cutWide = 0;
            Mouth = default;
            sampledEast = double.NaN;
            loose = default;
            up = Vector3.up;
        }

        ref Soil At(double east, double north)
        {
            int x = (int)Math.Floor(east / HullForm.Cell), z = (int)Math.Floor(north / HullForm.Cell);
            ref var cell = ref bed[(z & int.MaxValue) % Side * Side + (x & int.MaxValue) % Side];
            if (cell.x == x && cell.z == z) return ref cell;
            cell = new Soil { x = x, z = z };
            double e = (x + .5) * HullForm.Cell, n = (z + .5) * HullForm.Cell;
            if (!TryFloor(e, n, out cell.top))
                cell.top = TryLand(e, n, out float deck, out _) ? deck + LandingGear.Feet[0].y : Height(e, n);
            cell.cut = cell.top;
            cell.rock = (byte)Mathf.RoundToInt((blend.Length - 1) * GroundMatter.Bedrock(world, e, n, cell.top, up));
            return ref cell;
        }

        internal float Top(double east, double north) => At(east, north).top;

        // The lie of the land where the hull meets it, not below its middle.
        void Survey(in Body body)
        {
            double east = body.east + Mouth.x, north = body.north + Mouth.z;
            double dx = east - sampledEast, dz = north - sampledNorth;
            if (dx * dx + dz * dz < 16) return;
            sampledEast = east;
            sampledNorth = north;
            var kind = GroundMatter.Loose(world, east, north);
            if (kind.strength != loose.strength)
            {
                loose = kind;
                for (int i = 0; i < blend.Length; i++) blend[i] = GroundMatter.Mix(loose, GroundMatter.Rock, i / (blend.Length - 1f));
                matter = blend[0];
            }
            const float span = 4;
            up = new Vector3(Top(east - span, north) - Top(east + span, north), 2 * span,
                Top(east, north - span) - Top(east, north + span)).normalized;
            // Friction holds loose ground up to 45 degrees, and ever less of a
            // load beside a face that comes near to that.
            lip = Mathf.Max(0, 1 - Mathf.Sqrt(Mathf.Max(0, 1 - up.y * up.y)) / Mathf.Max(.01f, up.y));
            lip *= lip;
        }

        // Height of the lowest skin above the ground under it.
        internal float Clearance(in Body body)
        {
            float gap = float.PositiveInfinity;
            foreach (var s in form.skin)
            {
                var r = body.pose * s.point;
                gap = Mathf.Min(gap, (float)(body.height + r.y) - Top(body.east + r.x, body.north + r.z));
            }
            return gap;
        }

        // Advance by dt. True once the hull has stopped and the ground bears it.
        internal bool Advance(ref Body body, Vector3 heart, Vector3 inertia, Vector3 thrust, float kilograms, float dt)
        {
            Worst = default;
            for (float left = dt; left > 1e-6f;)
            {
                float speed = body.velocity.magnitude + 4 * body.spin.magnitude;
                float step = Mathf.Min(left, Mathf.Min(Tick, Stride / Mathf.Max(speed, .01f)));
                if (!Touching)
                {
                    // Cross the open air above the ground in one bounded leap.
                    float gap = Clearance(body);
                    if (gap > 1) step = Mathf.Min(left, Mathf.Max(step, .8f * (gap - .5f) / Mathf.Max(speed, .01f)));
                }
                left -= step;
                Survey(body);
                if (Step(ref body, heart, inertia, thrust, kilograms, step)) return true;
            }
            return false;
        }

        bool Step(ref Body body, Vector3 heart, Vector3 inertia, Vector3 thrust, float kilograms, float dt)
        {
            Array.Clear(system, 0, system.Length);
            cuts.Clear();
            var centre = body.pose * heart;
            int touching = 0;
            Vector3 mouth = default;
            float mouthWeight = 0, stone = 0;
            foreach (var s in form.skin)
            {
                var r = body.pose * s.point;
                float y = (float)(body.height + r.y);
                ref var soil = ref At(body.east + r.x, body.north + r.z);
                if (y >= soil.top || y > soil.cut + .3f) continue;
                var arm = r - centre;
                var n = body.pose * s.normal;
                var u = body.velocity + Vector3.Cross(body.spin, arm);
                float into = Vector3.Dot(u, n), size = u.magnitude;
                bool leaving = into < -.02f * size;
                if (!leaving && y > soil.cut + .05f) continue;
                float normal = 0, shear = 0;
                ref readonly var ground = ref blend[soil.rock];
                if (leaving) normal = ground.suction * s.area / (Mathf.Abs(into) + .3f);
                else
                {
                    float slide = Mathf.Sqrt(Mathf.Max(0, size * size - into * into)), depth = soil.top - y, pressure = 0;
                    if (into > 0)
                    {
                        // The top half metre breaks out upwards and holds less.
                        float whole = ground.strength + ground.gradient * depth, hold = whole / (1 + slide / ground.slip);
                        if (broken)
                        {
                            // Below the hull the ground is whole. Beside it the walls of
                            // the hole are shattered, and on a steep face they fall away.
                            float walls = Mathf.Lerp(ground.suction, Mathf.Min(ground.strength, Rubble) + ground.gradient * depth, lip);
                            hold = Mathf.Lerp(walls, whole, Mathf.SmoothStep(0, 1, (-Vector3.Dot(n, up) - .80f) / .17f));
                        }
                        hold *= Mathf.Min(1, depth * 2.5f);
                        pressure = hold + ground.inertia * into * into;
                        normal = pressure * s.area / (into + Creep);
                        // Skin buckles under the blow and is only scoured by the slide.
                        bool grazing = into < .25f * size;
                        float blow = grazing ? Mathf.Min(3.6f, .15f * size) : .9f * into;
                        if (blow > Worst.speed && size > 2) Worst = new Blow { point = s.point, inward = -s.normal, speed = blow };
                    }
                    float rub = broken ? Mathf.Max(ground.friction, Rough) : ground.friction;
                    float cling = ground.cling + Grip * ground.gradient * depth * depth / (depth + 4);
                    if (broken) cling *= lip * Mathf.Min(1, Rubble / ground.strength);
                    shear = (rub * pressure + cling + ground.drag * slide * slide) * s.area / (slide + .3f);
                    touching++;
                    cuts.Add((soil.x, soil.z, y));
                    mouth += r * s.area;
                    mouthWeight += s.area;
                    stone += soil.rock * s.area;
                }
                Resist(arm, n, normal, shear);
            }
            bool contact = touching > 0;
            float entry = body.velocity.magnitude;
            Solve(ref body, centre, inertia, thrust, kilograms, dt, contact);
            if (contact)
            {
                bool first = !Started;
                if (first)
                {
                    Started = true;
                    EntrySpeed = entry;
                }
                Mouth = mouth / Mathf.Max(.001f, mouthWeight);
                if (first) Entry = (body.east + Mouth.x, body.north + Mouth.z);
                Rock = stone / (Mathf.Max(.001f, mouthWeight) * (blend.Length - 1));
                matter = blend[Mathf.RoundToInt(Rock * (blend.Length - 1))];
                Idle = 0;
                Dig(body);
            }
            else Idle += dt;
            Touching = contact;
            centre = body.pose * heart;
            var turn = body.spin * dt;
            float angle = turn.magnitude;
            var next = angle > 1e-6f ? (Quaternion.AngleAxis(angle * Mathf.Rad2Deg, turn / angle) * body.pose).normalized : body.pose;
            // The ship turns about its centre of mass, not its deck datum.
            var move = body.velocity * dt + centre - next * heart;
            body.pose = next;
            body.east += move.x;
            body.height += move.y;
            body.north += move.z;
            if (!Started) return false;
            float run = body.velocity.magnitude * dt;
            Travel += run;
            Clock += dt;
            sinceNode += run;
            if (sinceNode > 4) Mark(body.velocity);
            // What carried the blow need not carry the weight. The hull has to
            // lie without any movement for a moment, or it slides or falls out
            // and the crash goes on.
            float swift = body.velocity.sqrMagnitude, turning = body.spin.sqrMagnitude;
            broken = broken ? swift < 16 : contact && swift < .06f && turning < .004f;
            still = broken && contact && swift < .0036f && turning < .00015f ? still + dt : 0;
            return still > Trust;
        }

        // Add one patch to the damping matrix: normal k along n, shear across it.
        void Resist(Vector3 arm, Vector3 n, float normal, float shear)
        {
            var moment = Vector3.Cross(arm, n);
            for (int i = 0; i < 3; i++) { arm6[i] = n[i]; arm6[i + 3] = moment[i]; }
            for (int i = 0; i < 6; i++)
            for (int j = i; j < 6; j++) system[i,j] += (normal - shear) * arm6[i] * arm6[j];
            if (shear == 0) return;
            float x = arm.x, y = arm.y, z = arm.z;
            for (int i = 0; i < 3; i++) system[i,i] += shear;
            system[0,4] += shear * z; system[0,5] -= shear * y;
            system[1,3] -= shear * z; system[1,5] += shear * x;
            system[2,3] += shear * y; system[2,4] -= shear * x;
            system[3,3] += shear * (y * y + z * z); system[3,4] -= shear * x * y; system[3,5] -= shear * x * z;
            system[4,4] += shear * (x * x + z * z); system[4,5] -= shear * y * z;
            system[5,5] += shear * (x * x + y * y);
        }

        void Solve(ref Body body, Vector3 centre, Vector3 inertia, Vector3 thrust, float kilograms, float dt, bool contact)
        {
            var v = body.velocity;
            var before = v;
            var a = body.pose * Vector3.right;
            var b = body.pose * Vector3.up;
            var c = body.pose * Vector3.forward;
            for (int i = 0; i < 6; i++)
            for (int j = i; j < 6; j++)
            {
                double k = system[i,j] * dt / kilograms;
                if (i == j && i < 3) k += 1;
                if (i >= 3) k += inertia.x * a[i - 3] * a[j - 3] + inertia.y * b[i - 3] * b[j - 3] + inertia.z * c[i - 3] * c[j - 3];
                system[i,j] = system[j,i] = k;
            }
            var pull = v + thrust * dt;
            for (int i = 0; i < 3; i++)
            {
                system[i,6] = pull[i];
                system[i + 3,6] = inertia.x * a[i] * Vector3.Dot(a, body.spin) + inertia.y * b[i] * Vector3.Dot(b, body.spin)
                    + inertia.z * c[i] * Vector3.Dot(c, body.spin);
            }
            for (int i = 0; i < 6; i++)
            for (int j = i + 1; j < 6; j++)
            {
                double f = system[j,i] / system[i,i];
                if (f != 0) for (int k = i; k < 7; k++) system[j,k] -= f * system[i,k];
            }
            for (int i = 5; i >= 0; i--)
            {
                double sum = system[i,6];
                for (int k = i + 1; k < 6; k++) sum -= system[i,k] * system[k,6];
                system[i,6] = sum / system[i,i];
            }
            v = new Vector3((float)system[0,6], (float)system[1,6], (float)system[2,6]);
            body.spin = new Vector3((float)system[3,6], (float)system[4,6], (float)system[5,6]);
            if (contact)
            {
                // Broken ground has no spring. A sloping bow may turn its path
                // along the surface but the soil never throws the ship back up.
                // Where the land falls away under a skid, that course is level.
                float leaving = Vector3.Dot(before, up), rise = Vector3.Dot(v, up) - Mathf.Max(0, leaving);
                if (rise > 0) v -= up * rise;
                if (leaving > 0) v.y = Mathf.Min(v.y, Mathf.Max(pull.y, 0));
                if (!broken) body.spin *= Mathf.Exp(-4 * dt);
                Peak = Mathf.Max(Peak, (pull - v).magnitude / dt);
            }
            body.velocity = v;
        }

        void Dig(in Body body)
        {
            foreach (var (x, z, y) in cuts)
            {
                double east = (x + .5) * HullForm.Cell, north = (z + .5) * HullForm.Cell;
                ref var soil = ref At(east, north);
                float fresh = soil.cut - y;
                if (fresh <= 0) continue;
                soil.cut = y;
                cutEast += (east - cutEast) * (fresh / (cutWeight + fresh));
                cutNorth += (north - cutNorth) * (fresh / (cutWeight + fresh));
                cutWeight += fresh;
                cutDepth = Mathf.Max(cutDepth, soil.top - y);
                var course = new Vector2(body.velocity.x, body.velocity.z);
                if (course.sqrMagnitude < 1) continue;
                course.Normalize();
                float dx = (float)(east - body.east), dz = (float)(north - body.north);
                cutWide = Mathf.Max(cutWide, Mathf.Abs(dz * course.x - dx * course.y));
            }
        }

        // Note the trench every few metres of travel.
        void Mark(Vector3 velocity)
        {
            sinceNode = 0;
            if (cutWeight > 0) trench.Add(new Node(cutEast, cutNorth, cutDepth, Mathf.Max(1.2f, cutWide)));
            cutWeight = cutDepth = cutWide = 0;
        }

        // Lay the open trench behind the hull. Soil still under the ship belongs
        // to the stroke that is laid when it stops.
        internal void Furrow(double east, double north, in HullForm.Rest under, bool ended)
        {
            if (ended) Mark(Vector3.zero);
            var (middle, along, half, breadth) = (under.centre, under.axis, under.half, under.width);
            bool Covered(in Node n)
            {
                var d = new Vector2((float)(n.east - east), (float)(n.north - north)) - middle;
                return Mathf.Abs(Vector2.Dot(d, along)) < half && Mathf.Abs(d.y * along.x - d.x * along.y) < breadth;
            }
            int done = 0;
            while (done + 1 < trench.Count)
            {
                // Join nodes while they stay on one line, up to a third of a hull.
                int end = done;
                float run = 0;
                Vector2 axis = default;
                while (end + 1 < trench.Count && run < 11 && !Covered(trench[end + 1]))
                {
                    var a = trench[done];
                    var b = trench[end + 1];
                    var span = new Vector2((float)(b.east - a.east), (float)(b.north - a.north));
                    if (span.magnitude < .5f) { end++; continue; }
                    if (run > 0 && Vector2.Dot(axis, span.normalized) < .985f) break;
                    axis = span.normalized;
                    run = span.magnitude;
                    end++;
                }
                var tail = trench[done];
                var head = trench[end];
                if (end == done || !ended && end == trench.Count - 1) break;
                // Where the hull slaps down, the first cuts can lie on one spot.
                if (run < 1) { done = end; continue; }
                float depth = 0, width = 0;
                for (int i = done; i <= end; i++)
                {
                    depth = Mathf.Max(depth, trench[i].depth);
                    width += trench[i].width / (end - done + 1);
                }
                // A cut deeper than it is wide falls in behind the hull and
                // leaves a sag. No wall stays vertical, the slope starts at its foot.
                float open = 1 + .6f * width;
                if (depth > open) depth = open * open / depth;
                float radius = width + .8f * depth, volume = 1.2f * width * depth * run * matter.spoil;
                float reach = 1.5f + .6f * width + depth;
                if (depth > .06f)
                    ImpactField.Lay(world, new GroundStroke(GroundStroke.Op.Furrow, world, head.east, head.north, depth, radius,
                        axis, run, Mathf.Clamp(Mathf.Min(tail.depth, open) / depth, .1f, 1), GroundStroke.Heap(volume, radius, run, reach), reach));
                done = end;
            }
            if (done > 0) trench.RemoveRange(0, done);
        }
    }
}
