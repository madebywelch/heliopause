using System;

namespace Heliopause
{
    // Parent, habitat variety and regional population are separate levels.
    // Neither mesh resolution nor generation order is part of their identity.
    public readonly struct FloraLineage
    {
        public const int SpeciesCount=4, Varieties=3, Populations=2;
        public readonly int World, Species, Variant, Population;
        internal readonly int TreeKind;
        internal FloraGeometry.TreeKind Tree => FloraGeometry.Trees[TreeKind];

        internal FloraLineage AsTree(int kind)
        {
            int variant=FloraGeometry.Trees[kind].Variant;
            var parent=Variant==variant ? this : For(World,0,variant,Population);
            return new FloraLineage(parent,kind);
        }

        FloraLineage(FloraLineage original,int kind)
        {
            this=original;
            TreeKind=kind;
            Seed=Branch(original.Seed,kind);
        }
        public readonly uint ParentSeed, VarietySeed, Seed;
        public readonly float Length, Width, Spread, Stiffness, Curl, Hue;

        public bool Thawfold => World==2 && Species==3 && Variant==2 && Population==1;

        public string SpeciesName => TreeKind!=0 ? Tree.Name : Thawfold ? "Thawfold" : (World,Species) switch
        {
            (0,0)=>"Tidewillow", (0,1)=>"Rainfern", (0,2)=>"Lantern Mat", (0,3)=>"Ribbon Sedge",
            (1,0)=>"Crown Spire", (1,1)=>"Shield Coral", (1,2)=>"Amber Cushion", (1,3)=>"Spear Reed",
            (2,0)=>"Wickwood", (2,1)=>"Stovecushion", (2,2)=>"Raintripe", (2,3)=>"Duskmantle",
            (3,0)=>"Cairn Pine", (3,1)=>"Rimebrush", (3,2)=>"Frost Rosette", _=>"Quill Moss"
        };

        public string Habitat => TreeKind!=0 ? Tree.Habitat : Thawfold ? "Meltwater channels" : World==2 && Species==1
            ? Variant switch { 1=>"Dry sheltered banks", 2=>"Moist moss hollows", _=>"Sheltered peat" }
            : World==2 && Species==2
            ? Variant switch { 1=>"Dry ledges", 2=>"Seeping rock", _=>"Rock joints" }
            : World==2 && Species==0
            ? Variant switch { 1=>"Leeward banks", 2=>"Damp hollows", _=>"Sheltered moss beds" }
            : World==2 && Species==3
            ? Variant switch { 1=>"Dry hummocks", 2=>"Wet hollows", _=>"Damp lowlands" }
            : (World,Variant) switch
        {
            (0,0)=>"Sheltered slopes", (0,1)=>"Exposed ridges", (0,2)=>"Wet hollows",
            (1,0)=>"Basin margins", (1,1)=>"Dry mineral beds", (1,2)=>"Drainage channels",
            (3,0)=>"Stone terraces", (3,1)=>"Exposed saddles", _=>"Snowmelt channels"
        };

        public string Name => Description.name;
        public string Traits => Description.traits;

        // The gallery and live field use the same identities as the mesh builder.
        (string name,string traits) Description => TreeKind!=0 ? (Tree.Name,Tree.Traits) : Thawfold ? ("Thawfold","Fans fold silver over buried runners") : (World,Species,Variant) switch
        {
            (0,0,0)=>("Green Tidewillow","An open crown with paired fronds"),
            (0,0,1)=>("Flag Tidewillow","Short, narrow fronds on swept boughs"),
            (0,0,2)=>("Veil Tidewillow","Long blue-green curtains of flexible leaves"),
            (0,1,0)=>("Arch Rainfern","Arched stems with alternating leaflets"),
            (0,1,1)=>("Ridge Rainfern","Narrow leaflets on stiff, compact arches"),
            (0,1,2)=>("Cascade Rainfern","Broad, trailing fronds on long stems"),
            (0,2,0)=>("Twin Lantern Mat","Paired hanging bulbs above low runners"),
            (0,2,1)=>("Dwarf Lantern Mat","A single bulb on a compact mat"),
            (0,2,2)=>("Brook Lantern Mat","Broad leaves on spreading runners"),
            (0,3,0)=>("Fan Ribbon Sedge","An open fan of twisted blades"),
            (0,3,1)=>("Wire Ribbon Sedge","Stiff, tightly curled blades"),
            (0,3,2)=>("Silk Ribbon Sedge","Long, yielding blue-green ribbons"),
            (1,0,0)=>("Copper Crown Spire","Upright arms tipped with copper scales"),
            (1,0,1)=>("Garnet Crown Spire","Compact burgundy crowns on short arms"),
            (1,0,2)=>("Gold Crown Spire","Long arms bearing broad golden scales"),
            (1,1,0)=>("Rust Shield Coral","Pairs of cupped scales along branching arms"),
            (1,1,1)=>("Clasp Shield Coral","Short arms with tightly curled shields"),
            (1,1,2)=>("Flare Shield Coral","Wide, open shields on spreading arms"),
            (1,2,0)=>("Ribbed Amber Cushion","Clustered lobes with rows of raised ribs"),
            (1,2,1)=>("Knob Amber Cushion","Small, closely packed lobes"),
            (1,2,2)=>("Honey Amber Cushion","Full golden lobes in wide clusters"),
            (1,3,0)=>("Bronze Spear Reed","Upright seed heads above narrow sheaths"),
            (1,3,1)=>("Bristle Spear Reed","Short, rigid stems with narrow heads"),
            (1,3,2)=>("Plume Spear Reed","Long, flexible stems with golden heads"),
            (2,0,0)=>("Olive Wickwood","Four felted stems share one root pad"),
            (2,0,1)=>("Ochre Wickwood","Narrow ochre plumes fold at dry noon"),
            (2,0,2)=>("Fen Wickwood","Eight stems with frost-brittle plumes"),
            (2,1,0)=>("Plum Stovecushion","Plum rosettes open on the sunward face"),
            (2,1,1)=>("Pin Stovecushion","Tight crowded buds shelter green fruit"),
            (2,1,2)=>("Wine Stovecushion","Broad rosettes carry clusters of late ripening berries"),
            (2,2,0)=>("Slate Raintripe","Overlapping lobes return nitrogen to the ground"),
            (2,2,1)=>("Rim Raintripe","Short lobes curl rose side out in frost or drought"),
            (2,2,2)=>("Veil Raintripe","Wide dark lobes open in rain or snowmelt"),
            (2,3,0)=>("Olive Duskmantle","Folded leaves in low cushions"),
            (2,3,1)=>("Rust Duskmantle","Copper tips on drier hummocks"),
            (2,3,2)=>("Fen Duskmantle","Dark cushions in wet ground"),
            (3,0,0)=>("Slate Cairn Pine","Layered skirts of waxy needles"),
            (3,0,1)=>("Taper Cairn Pine","Short limbs sweeping down a narrow spire"),
            (3,0,2)=>("Silver Cairn Pine","Wide tiers of long silver needles"),
            (3,1,0)=>("Plume Rimebrush","Forked sprays on upright stems"),
            (3,1,1)=>("Mat Rimebrush","Low, compact sprays hugging the stone"),
            (3,1,2)=>("Fountain Rimebrush","Tall stems tipped with pale buds"),
            (3,2,0)=>("Slate Frost Rosette","A deep spiral of cupped leaves around a bud"),
            (3,2,1)=>("Stone Frost Rosette","Close-set scales shelter a low bud"),
            (3,2,2)=>("Star Frost Rosette","Broad outer scales surround a raised bud"),
            (3,3,0)=>("Tuft Quill Moss","Short silver quills radiating from a low hummock"),
            (3,3,1)=>("Spine Quill Moss","Dense clusters of rigid quills"),
            _=>("Fan Quill Moss","Long quills with blue tips")
        };

        public static FloraLineage For(int world,int species,int variant,int population=0)
        {
            if((uint)world>=OceanWorld.WorldCount) throw new ArgumentOutOfRangeException(nameof(world));
            return FromSeed(world,OceanWorld.Seed(world),species,variant,population);
        }

        public static FloraLineage FromSeed(int world,uint worldSeed,int species,int variant,int population=0)
        {
            if((uint)world>=OceanWorld.WorldCount) throw new ArgumentOutOfRangeException(nameof(world));
            if((uint)species>=SpeciesCount) throw new ArgumentOutOfRangeException(nameof(species));
            if((uint)variant>=Varieties) throw new ArgumentOutOfRangeException(nameof(variant));
            if((uint)population>=Populations) throw new ArgumentOutOfRangeException(nameof(population));
            return new FloraLineage(world,worldSeed,species,variant,population);
        }

        internal static uint Branch(uint parent,int child)
        {
            unchecked
            {
                uint h=parent+0x9e3779b9u*(uint)(child+1);
                h=(h^(h>>16))*0x7feb352du;
                h=(h^(h>>15))*0x846ca68bu;
                return h^(h>>16);
            }
        }

        static float Signed(uint seed,int axis) => (Branch(seed,axis)>>8)*(1f/8388608)-1;

        FloraLineage(int world,uint worldSeed,int species,int variant,int population)
        {
            TreeKind=0;
            World=world;
            Species=species;
            Variant=variant;
            Population=population;
            ParentSeed=Branch(worldSeed,world*SpeciesCount+species);
            VarietySeed=Branch(ParentSeed,variant);
            Seed=Branch(VarietySeed,population);

            // Related populations retain the parent's blade and branching
            // proportions. A common water response links growth with flex.
            float blade=Signed(ParentSeed,0), habit=Signed(ParentSeed,1);
            float wet=variant==0?0:variant==1?-1:1;
            float growth=.10f*wet+.017f*Signed(VarietySeed,0);
            float local=(population==0?-1:1)*(.82f+.18f*Signed(Seed,0));
            Length=1+.03f*blade+growth+.076f*local;
            Width=1+.04f*blade+1.2f*growth+.093f*local;
            Spread=1+.045f*habit+growth-.098f*local;
            Stiffness=1+.025f*habit-growth-.037f*local;
            Curl=1-.039f*blade-1.2f*growth-.085f*local;
            Hue=.009f*Signed(ParentSeed,2)+.008f*Signed(VarietySeed,1)+.019f*local;
        }
    }
}
