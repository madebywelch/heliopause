using System;
using UnityEngine;

namespace Heliopause
{
    // How one sculpted animal is put together and how it carries itself. The
    // simulation and the rig read the same numbers. Lengths are metres at scale
    // 1, angles are degrees from the sculpted pose and pitch is nose down.
    internal sealed partial class FaunaBuild
    {
        // Turns of each joint for a limb folded under a resting or fallen body.
        internal readonly struct Fold
        {
            public readonly float upper,fore,cannon,pastern,hoof;
            public Fold(float upper,float fore,float cannon,float pastern,float hoof) =>
                (this.upper,this.fore,this.cannon,this.pastern,this.hoof)=(upper,fore,cannon,pastern,hoof);
        }

        public string Name;
        // A bulky body holds its detail for longer. A body that does not stride
        // brings its own poser, and any body can bring its own gestures.
        public float Bulk=1;
        public Bounds? MotionBounds;
        // Metres to a metre of the sculpt. A small body is sculpted large, so that every
        // number for limbs still holds, and shrinks to this size.
        public float Size=1;
        public Func<FaunaRig.Bone[],FaunaBuild,uint,IFaunaPose> Pose;
        public Func<FaunaAct,float,FaunaGesture?> Acts;
        // Right sole of each pair, front to back. The toe joints of the sculpt.
        public Vector3[] Feet;
        // Travel in one cycle, and how much faster than a trot a walk must step
        // because each foot stays down for longer.
        public float Stride=1.55f, Cadence=1.24f;
        // Speeds in body scales over which it breaks into a trot and a bound.
        public Vector2 Trot=new(1.2f,2.4f), Bound=new(2.5f,4);
        // Share of a cycle by which each pair follows the hind feet, walking,
        // trotting and bounding, and how far the near side follows the far one.
        public float[] Walking={2/3f,1/3f,0}, Trotting={1,.5f,0}, Bounding={.76f,.42f,0};
        public float Pair=.94f;
        // Clearance either side of the midline and behind the foot in front.
        public float Track=.036f, Gap=.23f;
        public float Step=.127f; // Height of the sole in mid swing

        // Resting: how far each girdle sinks, when it goes, and where feet end up.
        public float KneelBy=.652f, SitBy=.660f;
        public float TuckOut=13; // Degrees the folded hind legs splay away from the belly
        public Vector2 Kneel=new(0,.62f), Sit=new(.34f,1);
        public float[] Folded={.50f,-.05f,-.42f};
        public Fold[] Tucked={new(10,-60,86,108,112),new(22,-66,84,106,110),new(-24,19,-76,-58,-54)};
        public Fold[] Slack={new(6,-10,12,30,38),new(4,-14,10,28,36),new(6,10,-8,16,24)};
        // Limbs that sprawl stay planted and let the body down between them.
        public bool Sprawls;
        // Sideways shift and height of the body lying on its flank, and the
        // height a hull can press it down to.
        public Vector2 Flank=new(.88f,.238f);
        public float Height=.62f;

        // Limbs. Wrist and hock fold as the leg shortens and as it swings.
        public float Buckle=150, Hock=230;
        public Vector2 Wrist=new(58,96), Shank=new(16,34);
        public float Touchdown=-7; // Pitch just before the foot lands. Wide soles meet the ground flat.
        // Turn of the pastern and the toes for each degree the heel lifts.
        public float Ankle=.74f, Toe=1;
        public float Vault=1;  // Rise and fall of the body over its legs
        public float Swagger=1; // Roll of the shoulders and hips
        public float Rear=1;    // Flexion of the spine in a bound
        public float Sling=1;   // Travel of the blades on the ribs as each foot takes the weight

        // Head and neck: standing, walking, running and on watch, then the face.
        public Vector4 Carry=new(7,11,17,-17), Face=new(5,5,-8,-11);
        public float Nod=1;
        public Vector3 Lip=new(0,-.068f,.041f); // From the muzzle bone to the edge of the lips
        public float Stoop=.082f, Crop=.075f, Skull=33; // Feeding: sink of the chest, height of the lips, pitch of the face
        public float Gape=1;
        // How far the head turns to watch, and to nibble its own flank.
        public float Swivel=66, Nibble=118;

        // A tail that trails level swings from side to side. One that hangs rolls.
        public bool Trails;
        public Vector2 Flag=new(3,18); // Pitch at ease and in flight
        public float Swish=1;

        // The living shape for rays, strikes and shadows: chest, neck and head.
        public Vector3 Chest=new(0,.99f,-.08f), Girth=new(.24f,.29f,.886f), Nape=new(0,1.11f,.56f),
            Head=new(0,1.47f,1.2f), Cranium=new(.13f,.17f,.32f);
        public float Bow=85; // Swing of the head about the nape when feeding

        static readonly float[] Pacing={.25f,0}, Diagonal={.5f,0};

        // One record per species index. A species without a body stays null.
        public static readonly FaunaBuild[] All=Assemble();

        static FaunaBuild[] Assemble()
        {
            var all=new FaunaBuild[FaunaKinds.Tuftling+1];
            Walkers().CopyTo(all,0);
            Ledgehorn(ref all[FaunaKinds.Ledgehorn]);
            Stonepip(ref all[FaunaKinds.Stonepip]);
            Ferndiver(ref all[FaunaKinds.Ferndiver]);
            Galekite(ref all[FaunaKinds.Galekite]);
            Lowmane(ref all[FaunaKinds.Lowmane]);
            Mender(ref all[FaunaKinds.Mender]);
            Thimbleback(ref all[FaunaKinds.Thimbleback]);
            Thatchcurl(ref all[FaunaKinds.Thatchcurl]);
            Longhand(ref all[FaunaKinds.Longhand]);
            Hemling(ref all[FaunaKinds.Hemling]);
            Dewneck(ref all[FaunaKinds.Dewneck]);
            Cellarer(ref all[FaunaKinds.Cellarer]);
            Pocketbill(ref all[FaunaKinds.Pocketbill]);
            Stitchcase(ref all[FaunaKinds.Stitchcase]);
            Foldray(ref all[FaunaKinds.Foldray]);
            StitchcaseAdult(ref all[FaunaKinds.StitchcaseAdult]);
            Leafturner(ref all[FaunaKinds.Leafturner]);
            Tuftling(ref all[FaunaKinds.Tuftling]);
            return all;
        }
        static partial void Ledgehorn(ref FaunaBuild b);
        static partial void Stonepip(ref FaunaBuild b);
        static partial void Ferndiver(ref FaunaBuild b);
        static partial void Galekite(ref FaunaBuild b);
        static partial void Lowmane(ref FaunaBuild b);
        static partial void Mender(ref FaunaBuild b);
        static partial void Thimbleback(ref FaunaBuild b);
        static partial void Thatchcurl(ref FaunaBuild b);
        static partial void Longhand(ref FaunaBuild b);
        static partial void Hemling(ref FaunaBuild b);
        static partial void Dewneck(ref FaunaBuild b);
        static partial void Cellarer(ref FaunaBuild b);
        static partial void Pocketbill(ref FaunaBuild b);
        static partial void Stitchcase(ref FaunaBuild b);
        static partial void Foldray(ref FaunaBuild b);
        static partial void StitchcaseAdult(ref FaunaBuild b);
        static partial void Leafturner(ref FaunaBuild b);
        static partial void Tuftling(ref FaunaBuild b);

        static FaunaBuild[] Walkers() => new FaunaBuild[] {
            new() {Name="Reedhart",Feet=new Vector3[]{new(.147f,0,.64f),new(.236f,0,.105f),new(.16f,0,-.66f)}},
            // Low and wide. The body snakes between sprawled limbs, and it would
            // rather hurry than run.
            new() {
                Name="Sailback",Feet=new Vector3[]{new(.268f,0,.59f),new(.272f,0,-.538f)},
                Stride=1.42f,Cadence=1.32f,Trot=new(1.3f,2.3f),Bound=new(9,10),Walking=Pacing,Trotting=Diagonal,Bounding=Diagonal,Pair=.5f,
                Track=.12f,Gap=.22f,Step=.075f,Sprawls=true,KneelBy=.395f,SitBy=.375f,Kneel=new(0,.8f),Sit=new(.15f,1),Folded=new[]{.62f,-.50f},
                Slack=new Fold[]{new(8,-14,10,8,8),new(-6,16,-10,8,8)},Flank=new(.58f,.262f),Height=.50f,
                Buckle=25,Hock=70,Wrist=new(24,40),Shank=new(10,18),Ankle=1,Toe=.42f,Vault=.45f,Swagger=1.9f,
                Carry=new(2,6,4,-20),Face=new(3,4,-4,-9),Nod=.6f,Lip=new(0,-.074f,.044f),Stoop=.165f,Crop=.20f,Skull=26,Gape=.8f,Swivel=40,Nibble=48,
                Trails=true,Flag=new(1,7),Swish=.7f,
                Chest=new(0,.67f,-.04f),Girth=new(.255f,.235f,.806f),Nape=new(0,.745f,.52f),Head=new(0,.80f,1.05f),Cranium=new(.125f,.115f,.25f),Bow=52
            },
            // Tall and careful. It lifts each foot clear of the water and sets it
            // down flat, and the long neck counters every step.
            new() {
                Name="Tidecrown",Feet=new Vector3[]{new(.163f,0,.622f),new(.243f,0,.108f),new(.168f,0,-.597f)},
                Stride=1.60f,Step=.185f,Cadence=1.20f,Trot=new(1.35f,2.6f),Bound=new(2.7f,4.3f),
                KneelBy=.752f,SitBy=.758f,Folded=new[]{.50f,-.04f,-.36f},
                Tucked=new Fold[]{new(10,-55,86,108,112),new(22,-60,84,106,110),new(-24,19,-76,-58,-54)},
                Flank=new(1.02f,.212f),Height=.60f,Wrist=new(78,104),Shank=new(26,40),Vault=1.25f,Swagger=.85f,
                Carry=new(4,7,20,-9),Face=new(4,4,-10,-8),Nod=1.5f,Lip=new(0,-.123f,.055f),Stoop=.10f,Crop=.22f,Skull=38,
                Flag=new(4,26),Swish=.8f,
                Chest=new(0,1.13f,-.06f),Girth=new(.235f,.30f,.83f),Nape=new(0,1.29f,.54f),Head=new(0,1.74f,1.10f),Cranium=new(.12f,.17f,.30f),Bow=92
            },
            // Everything is mass. It rolls from side to side over short stiff
            // legs, and it is slow to start and slow to stop.
            new() {
                Name="Frostback",Feet=new Vector3[]{new(.210f,0,.548f),new(.202f,0,-.652f)},
                Stride=1.50f,Cadence=1.34f,Trot=new(1.5f,2.7f),Bound=new(2.9f,4.6f),Walking=Pacing,Trotting=Diagonal,Bounding=new[]{.55f,0},Pair=.86f,
                Track=.10f,Gap=.26f,Step=.085f,KneelBy=.455f,SitBy=.470f,Folded=new[]{.42f,-.42f},
                Tucked=new Fold[]{new(10,-50,86,108,112),new(-24,8,-76,-58,-54)},Slack=new Fold[]{new(6,-10,12,30,38),new(6,10,-8,16,24)},
                Flank=new(.80f,.315f),Height=.72f,Wrist=new(44,72),Shank=new(12,26),Vault=.9f,Swagger=1.7f,Rear=.62f,
                Carry=new(0,3,9,-15),Face=new(2,3,-6,-12),Nod=1.35f,Lip=new(0,-.086f,.020f),Stoop=.09f,Crop=.20f,Skull=16,Gape=1.1f,Swivel=44,Nibble=60,Sling=1.6f,
                Flag=new(0,10),Swish=.6f,
                Chest=new(0,.90f,-.06f),Girth=new(.33f,.41f,.90f),Nape=new(0,1.05f,.54f),Head=new(0,.88f,1.19f),Cranium=new(.19f,.20f,.30f),Bow=38
            },
            // Low at the head, high at the shoulder. The blades work above the
            // spine, every paw is placed, and the tail answers each turn.
            new() {
                Name="Riftstalker",Feet=new Vector3[]{new(.166f,0,.56f),new(.158f,0,-.587f)},
                Stride=1.70f,Cadence=1.28f,Trot=new(1.7f,2.9f),Bound=new(3.4f,5.4f),Walking=Pacing,Trotting=Diagonal,Bounding=new[]{.58f,0},Pair=.105f,
                Track=.045f,Gap=.25f,Step=.095f,KneelBy=.548f,SitBy=.530f,Kneel=new(.30f,1),Sit=new(0,.66f),Folded=new[]{.86f,-.34f},
                Tucked=new Fold[]{new(15,-70,-76,-4,0),new(-35,20,-70,-4,0)},Slack=new Fold[]{new(4,-12,16,20,10),new(8,8,-14,20,10)},
                Flank=new(.74f,.205f),Height=.50f,Buckle=22,Hock=150,Wrist=new(46,70),Shank=new(14,38),Ankle=1.05f,Toe=.38f,
                Vault=.7f,Swagger=1.5f,Rear=1.5f,
                Carry=new(5,8,3,2),Face=new(4,5,-3,-2),Nod=.9f,Lip=new(0,-.056f,.038f),Stoop=.17f,Crop=.12f,Skull=30,Gape=1.5f,Swivel=56,Nibble=70,Sling=2.6f,
                Trails=true,Flag=new(1,12),Swish=1.15f,
                Chest=new(0,.83f,-.03f),Girth=new(.235f,.25f,.86f),Nape=new(0,.925f,.52f),Head=new(0,.945f,1.21f),Cranium=new(.105f,.125f,.27f),Bow=46
            }
        };
        public int Rows => Feet.Length;

        // How low a hunter sinks as it closes, at the shoulder and the hip.
        internal const float Creep=.205f, Haunch=.135f;
    }
}
