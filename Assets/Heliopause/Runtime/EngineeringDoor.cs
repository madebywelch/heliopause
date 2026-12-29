using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The original ring is solid all the way through the bulkhead. Run the
    // leaves on its aft face, inside two lined pockets, clear of the locker
    // hinges forward and the coolant connections on the machinery side.
    public sealed class EngineeringDoor
    {
        const float Plane = -4.640f, Travel = .509f, Duration = .78f;
        internal static float PlaneFor(bool kestrel) => kestrel ? -5.573f : Plane;
        readonly Expedition game;
        readonly Transform root;
        readonly float plane, middle, halfWidth, sill;
        readonly float duration=Duration;
        readonly string interlock;
        // The doorway leads across the ship and not along it.
        readonly bool athwart;
        // A hull with a plan has its own leaf, and touch plates beside the doorway.
        readonly ShipRig rig;
        readonly string door;
        readonly TouchPlate panel;
        readonly BoxCollider[] leaves = new BoxCollider[2];
        readonly CharacterController player;
        readonly Mesh casing, leaf;
        readonly AudioSource slide;
        float progress;
        internal float Progress => progress;
        public bool Open { get; private set; }
        public float Aperture => Mathf.SmoothStep(0, 1, progress);
        public string Prompt => Open ? Occupied ? "Stand clear of the doorway" : "E   Close "+Name
            : Held ? "Close the outer hatch first" : "E   Open "+Name+game.Leeway(ShipAir.Control.Engineering);
        // The lock cannot open into a venting chamber, including the time
        // between an outer-door request and the first movement of its leaf.
        bool Held => interlock!=null && (game.SideHatchOpen || game.Vents(ShipAir.Room.Engineering) || rig.Works.Refusal(interlock,1)!=null);
        string Name => game.ObservedHull.Air.Title(ShipAir.Control.Engineering)??"engineering door";

        internal bool Occupied
        {
            get
            {
                return Blocked(player.transform.position) || game.Crew?.EngineeringBlocked==true;
            }
        }

        internal bool Blocked(Vector3 feet)
        {
            float radius=player.radius+player.skinWidth;
            var (through,along)=athwart ? (feet.x,feet.z) : (feet.z,feet.x);
            float height=feet.y-sill;
            return height>-.4f && height<(game.steps.Overturned ? 2.6f : 2.1f) && Mathf.Abs(through-plane)<radius+.105f &&
                Mathf.Abs(along-middle)<halfWidth+radius;
        }

        public EngineeringDoor(Expedition owner, CharacterController motor)
        {
            game = owner;
            player = motor;
            root = new GameObject("Engineering door").transform;
            root.SetParent(game.weather.transform, false);
            if(game.Model && game.Model.Rig!=null)
            {
                rig=game.Model.Rig;
                door=game.Hull.Air.Leaf(ShipAir.Control.Engineering);
                var opening=rig.Plan.Door(door);
                if(game.Hull==ShipType.Heron)
                {
                    sill=opening.center.y-opening.size.y*.5f;
                    interlock=opening.channel;
                    duration=TravelTime(rig,opening);
                }
                athwart=opening.size.z>opening.size.x;
                (plane,middle,halfWidth)=athwart ? (opening.center.x,opening.center.z,opening.size.z*.5f) : (opening.center.z,opening.center.x,opening.size.x*.5f);
                root.localPosition=opening.center;
                slide=Motor(root);
                leaves[0]=rig.Leaf(door);
                panel=rig.Control(door);
                panel.Show(0);
                return;
            }
            plane=PlaneFor(game.Interior!=null);
            halfWidth=game.Interior!=null ? .814f : .50f;
            root.localPosition=Vector3.forward*plane;
            slide = Motor(root);
            if(game.Interior!=null)
            {
                leaves[0]=game.Interior.Shape("Bay1");
                leaves[1]=game.Interior.Shape("Bay0");
                panel=new TouchPlate(game.Interior.Root,KestrelPlates.Engineering,Sign.Door);
                return;
            }
            var paint = game.avionics.transform.Find("Engineering").GetComponent<MeshRenderer>().sharedMaterials;
            var metal = new Press(paint);
            BuildCasing(metal);
            casing = metal.Finish(root.gameObject);
            BuildLeaf(metal);
            for (int i = 0; i < 2; i++)
            {
                var side = new GameObject(i == 0 ? "Port leaf" : "Starboard leaf");
                side.transform.SetParent(root, false);
                if (i == 0) leaf = metal.Finish(side);
                else
                {
                    side.AddComponent<MeshFilter>().sharedMesh = leaf;
                    side.AddComponent<MeshRenderer>().sharedMaterials = leaves[0].GetComponent<MeshRenderer>().sharedMaterials;
                }
                leaves[i] = side.AddComponent<BoxCollider>();
                leaves[i].center = new(0, 1.018f, 0);
                leaves[i].size = new(.5f, 1.948f, .046f);
            }
            Pose();
        }

        internal static float TravelTime(ShipRig rig,ShipPlan.Opening opening)
        {
            float seconds=1/rig.Plan.Find(rig.Works.Plan.channels,c=>c.name==opening.channel,opening.channel).speed;
            if(!float.IsFinite(seconds) || seconds<=0)
                throw new System.IO.InvalidDataException($"Invalid door speed for {opening.channel}");
            return seconds;
        }

        bool Contact(RaycastHit hit) => hit.collider &&
            (hit.collider.transform==root || hit.collider==leaves[0] || hit.collider==leaves[1] ||
             panel?.Owns(hit.collider)==true);

        public bool CanUse(RaycastHit hit) => Contact(hit) && hit.distance<=1.75f &&
            !game.Outside && game.Feet.Grounded;

        // Test the visiting suit's view. The captain may be at the helm.
        internal bool Aim(Ray ray) => Physics.Raycast(ray,out var hit,1.75f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && Contact(hit);

        public void Toggle()
        {
            if (Open ? Occupied : Held) return;
            Open = !Open;
            Play();
        }

        internal void Follow(bool open,float stroke,bool boarding)
        {
            if(interlock!=null && game.SideHatchOpen) (open,stroke)=(false,0);
            bool changed=Open!=open;
            Open=open;
            if(changed && !boarding) Play();
            if(progress==stroke) return;
            progress=stroke;
            Pose();
        }

        internal static AudioSource Motor(Transform root)
        {
            var source=root.gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.spatialBlend=.65f;
            source.dopplerLevel=0;
            return source;
        }

        void Play() => Play(game,slide,Open,1.16f);

        internal static void Play(Expedition game,AudioSource slide,bool open,float pitch)
        {
            if (!game.sounds || !game.sounds.isActiveAndEnabled || game.Halted || game.Lost) return;
            var clip = game.sounds.Leaf(open);
            if (!clip) return;
            slide.clip = clip;
            slide.volume = VesselAudio.Answer * game.Settings.cabin * Mathf.Sqrt(Mathf.Clamp01(game.damage.Pressure / 101.3f)) * game.Passage.Gain;
            slide.pitch = pitch;
            slide.Play();
        }

        public void Tick(float dt)
        {
            if (game.Crew?.Visiting==true) return;
            // The valve can start between an accepted request and this frame.
            if(Open && Held) Open=false;
            if (!Open && progress > 0 && Occupied)
            {
                Toggle();
                if(!Open) return;
            }
            float next = Mathf.MoveTowards(progress, Open ? 1 : 0, dt / duration);
            if (next == progress) return;
            progress = next;
            Pose();
        }

        internal static Vector3 LeafOffset(float stroke) => Vector3.right*(.700f*Mathf.SmoothStep(0,1,stroke));

        void Pose()
        {
            if(rig!=null)
            {
                rig.Open(door,Aperture);
                panel.Show(progress);
                return;
            }
            panel?.Show(progress);
            var offset=game.Interior!=null?LeafOffset(progress):Vector3.right*(.25f+Travel*Aperture);
            leaves[0].transform.localPosition = -offset;
            leaves[1].transform.localPosition = offset;
        }

        public void Dispose()
        {
            Object.Destroy(casing);
            Object.Destroy(leaf);
            if (root) Object.Destroy(root.gameObject);
        }

        void BuildCasing(Press metal)
        {
            // Front and rear guides overlap the leaves in elevation only.
            // The clear channel is 56 mm wide, the leaves at most 46 mm.
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * .774f;
                metal.Plate("DarkSteel", side * .783f, 1.018f, .470f, 1.958f, .032f, .029f, .060f);
                metal.Plate("DarkSteel", side * 1.030f, 1.018f, .024f, 1.957f, .009f, -.038f, .036f);
                metal.Plate("Bone", x, 1.018f, .536f, 1.956f, .028f, -.042f, -.028f);
                metal.Plate("Rubber", side * .516f, 1.018f, .020f, 1.922f, .008f, -.046f, -.027f);
                metal.Plate("Rubber", side * .516f, 1.018f, .020f, 1.922f, .008f, .028f, .036f);
                metal.Plate("Trim", x, 1.018f, .421f, 1.752f, .050f, -.046f, -.042f);
                metal.Plate("Bone", x, 1.018f, .403f, 1.734f, .043f, -.049f, -.046f);
                foreach (float y in new[] { .19f, 1.846f })
                    foreach (int edge in new[] { -1, 1 })
                        metal.Plate("Steel", x + edge * .17f, y, .016f, .016f, .0079f, -.051f, -.049f);
                // Each cassette shields the retracted panel from use rays.
                var housing = new GameObject("Door pocket").transform;
                housing.SetParent(root, false);
                housing.localPosition = new(x, 1.018f, .004f);
                housing.gameObject.AddComponent<BoxCollider>().size = new(.536f, 1.956f, .106f);
                Pad(metal, side, .445f, .164f, 1);
                Pad(metal, side, .546f, -.049f, -1);
            }
            foreach (int face in new[] { -1, 1 })
            {
                metal.Face("Steel", 0, .044f, 2.082f, .020f, .008f, .028f, .035f, face);
                metal.Face("DarkSteel", 0, 2.008f, 2.082f, .060f, .009f, .028f, .035f, face);
            }
            metal.Plate("DarkSteel", 0, .038f, 2.082f, .008f, .003f, -.028f, .028f);
            metal.Plate("DarkSteel", 0, 2.018f, 2.082f, .040f, .009f, -.028f, .028f);
        }

        void Pad(Press metal, int side, float center, float z, int face)
        {
            // Clamp the cabin switch to the turned jamb, with a return along
            // the inner reveal. The aft pair bolts through the pocket covers.
            const float y = 1.20f;
            float x = side * center;
            if (face > 0)
                metal.Plate("DarkSteel", side * .448f, y, .038f, .175f, .012f, .090f, z);
            metal.Plate("DarkSteel", side * (center + .023f), y, .131f, .204f, .025f, z, z + face * .013f);
            foreach (int end in new[] { -1, 1 })
            {
                float bolt = side * (center + .067f), height = y + end * .073f;
                metal.Plate("Steel", bolt, height, .015f, .015f, .0074f, z + face * .013f, z + face * .016f);
                metal.Plate("Trim", bolt, height, .007f, .007f, .0034f, z + face * .016f, z + face * .017f);
            }
            metal.Plate("Steel", x, y, .069f, .159f, .026f, z + face * .013f, z + face * .016f);
            metal.Plate("Rubber", x, y, .059f, .149f, .022f, z + face * .016f, z + face * .021f);
            metal.Plate("Orange", x, y, .045f, .123f, .016f, z + face * .021f, z + face * .031f);
            for (int j = -1; j <= 1; j++)
                metal.Plate("Rubber", x, y + j * .013f, .028f, .004f, .0018f, z + face * .031f, z + face * .032f);
            var pad = root.gameObject.AddComponent<BoxCollider>();
            pad.center = new(x, y, z + face * .016f);
            pad.size = new(.084f, .194f, .032f);
        }

        static void BuildLeaf(Press metal)
        {
            // Leave 6 mm between meeting stiles. Opposed flexible lips pass
            // one another on separate faces, blocking light without sharing
            // a plane at the centre of the closed door.
            metal.Plate("Rubber", 0, 1.018f, .494f, 1.948f, .007f, -.011f, .011f);
            foreach (int face in new[] { -1, 1 })
            {
                metal.Face("Rubber", face * .242f, 1.018f, .007f, 1.944f, .002f, .011f, .012f, face);
                metal.Face("Rubber", face * .247f, 1.018f, .018f, 1.946f, .003f, .012f, .018f, face);
                metal.Face("DarkSteel", 0, 1.018f, .472f, 1.939f, .017f, .011f, .014f, face);
                metal.Face("Bone", 0, 1.018f, .461f, 1.927f, .030f, .014f, .018f, face);
                metal.Face("Trim", 0, 1.075f, .410f, 1.665f, .088f, .018f, .019f, face);
                metal.Face("Bone", 0, 1.075f, .397f, 1.652f, .082f, .019f, .021f, face);
                metal.Face("Orange", 0, 1.20f, .397f, .016f, .004f, .021f, .022f, face);
                metal.Face("DarkSteel", 0, .151f, .402f, .135f, .027f, .018f, .020f, face);
                metal.Face("Steel", 0, .151f, .390f, .123f, .024f, .020f, .022f, face);
                foreach (float y in new[] { .15f, 1.923f })
                    foreach (int side in new[] { -1, 1 })
                        metal.Face("DarkSteel", side * .178f, y, .012f, .012f, .0059f,
                            y < 1 ? .022f : .018f, y < 1 ? .023f : .019f, face);
            }
        }

        // Sweep a rounded stamping through two rolled edges. Bake fixed
        // hardware into one mesh and share the other between both leaves.
        sealed class Press
        {
            const int Arc = 6, Count = 4 * (Arc + 1);
            readonly List<Vector3> vertices = new();
            readonly Dictionary<string,Material> palette = new();
            readonly Dictionary<Material,List<int>> faces = new();

            public Press(Material[] materials)
            {
                foreach (var material in materials) palette[material.name] = material;
            }

            public void Face(string paint, float x, float y, float w, float h, float radius,
                float start, float end, int side) => Plate(paint, x, y, w, h, radius, start * side, end * side);

            public void Plate(string paint, float x, float y, float w, float h, float radius, float a, float b)
            {
                var material = palette[paint];
                if (!faces.TryGetValue(material, out var indices)) faces.Add(material, indices = new List<int>());
                if (a > b) (a, b) = (b, a);
                float bevel = Mathf.Min(radius * .42f, (b-a) * .38f);
                float dx = w * .5f - radius, dy = h * .5f - radius;
                int start = vertices.Count;
                void Ring(float depth, float r)
                {
                    for (int corner = 0; corner < 4; corner++)
                    {
                        float cx = x + (corner is 0 or 3 ? dx : -dx), cy = y + (corner < 2 ? dy : -dy);
                        for (int step = 0; step <= Arc; step++)
                        {
                            float angle = (corner + step / (float)Arc) * Mathf.PI * .5f;
                            vertices.Add(new(cx + Mathf.Cos(angle)*r, cy + Mathf.Sin(angle)*r, depth));
                        }
                    }
                }
                Ring(a, radius - bevel);
                Ring(a + bevel, radius);
                Ring(b - bevel, radius);
                Ring(b, radius - bevel);
                for (int k = 0; k < 3; k++)
                for (int i = 0; i < Count; i++)
                {
                    int m = start + k * Count, p = m + i, q = m + (i+1) % Count;
                    indices.Add(p); indices.Add(q); indices.Add(p + Count);
                    indices.Add(q); indices.Add(q + Count); indices.Add(p + Count);
                }
                // Split cap normals from the return to keep the enamel face flat.
                int back = vertices.Count, front = back + Count;
                Ring(a, radius - bevel);
                Ring(b, radius - bevel);
                for (int i = 1; i < Count - 1; i++)
                {
                    indices.Add(back); indices.Add(back + i + 1); indices.Add(back + i);
                    indices.Add(front); indices.Add(front + i); indices.Add(front + i + 1);
                }
            }

            public Mesh Finish(GameObject part)
            {
                var mesh = new Mesh { name = part.name, subMeshCount = faces.Count };
                mesh.SetVertices(vertices);
                var slots = new Material[faces.Count];
                int i = 0;
                foreach (var pair in faces)
                {
                    slots[i] = pair.Key;
                    mesh.SetTriangles(pair.Value, i++, false);
                }
                mesh.RecalculateBounds();
                mesh.RecalculateNormals();
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = slots;
                faces.Clear();
                vertices.Clear();
                return mesh;
            }
        }
    }
}
