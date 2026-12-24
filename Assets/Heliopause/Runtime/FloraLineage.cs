using System;

namespace Heliopause
{
    // Parent, habitat variety and regional population are separate levels.
    // Neither mesh resolution nor generation order is part of their identity.
    public readonly struct FloraLineage
    {
        public const int SpeciesCount=4, Varieties=3, Populations=2;
        public readonly int World, Species, Variant, Population;
        public readonly uint ParentSeed, VarietySeed, Seed;
        public readonly float Length, Width, Spread, Stiffness, Curl, Hue;

        public string SpeciesName => (World,Species) switch
        {
            (0,0)=>"Tidewillow", (0,1)=>"Rainfern", (0,2)=>"Lantern Mat", (0,3)=>"Ribbon Sedge",
            (1,0)=>"Crown Spire", (1,1)=>"Shield Coral", (1,2)=>"Amber Cushion", _=>"Spear Reed"
        };

        public string Habitat => (World,Variant) switch
        {
            (0,0)=>"Sheltered slopes", (0,1)=>"Exposed ridges", (0,2)=>"Wet hollows",
            (1,0)=>"Basin margins", (1,1)=>"Dry mineral beds", _=>"Drainage channels"
        };

        public string Name => Description.name;
        public string Traits => Description.traits;

        // The gallery and live field use the same identities as the mesh builder.
        (string name,string traits) Description => (World,Species,Variant) switch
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
            _=>("Plume Spear Reed","Long, flexible stems with golden heads")
        };

        public static FloraLineage For(int world,int species,int variant,int population=0)
        {
            if((uint)world>1) throw new ArgumentOutOfRangeException(nameof(world));
            return FromSeed(world,OceanWorld.Seed(world),species,variant,population);
        }

        public static FloraLineage FromSeed(int world,uint worldSeed,int species,int variant,int population=0)
        {
            if((uint)world>1) throw new ArgumentOutOfRangeException(nameof(world));
            if((uint)species>=SpeciesCount) throw new ArgumentOutOfRangeException(nameof(species));
            if((uint)variant>=Varieties) throw new ArgumentOutOfRangeException(nameof(variant));
            if((uint)population>=Populations) throw new ArgumentOutOfRangeException(nameof(population));
            return new FloraLineage(world,worldSeed,species,variant,population);
        }

        static uint Branch(uint parent,int child)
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
            Length=1+.03f*blade+growth+.05f*local;
            Width=1+.04f*blade+1.2f*growth+.067f*local;
            Spread=1+.045f*habit+growth-.074f*local;
            Stiffness=1+.025f*habit-growth-.037f*local;
            Curl=1-.039f*blade-1.2f*growth-.059f*local;
            Hue=.009f*Signed(ParentSeed,2)+.008f*Signed(VarietySeed,1)+.012f*local;
        }
    }
}
