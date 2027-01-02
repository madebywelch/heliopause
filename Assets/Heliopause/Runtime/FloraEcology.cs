using System;

namespace Heliopause
{
    // The first four roles match Vesper species indices in FloraLineage.
    public enum FloraRole : byte { Canopy=0, Understory=1, Groundcover=2, GrazerFood=3, Decomposer=4, PeatFormer=5, Cushion=6 }
    public enum FloraStage : byte { Sprout, Juvenile, Mature, Senescent }
    // Numeric values also select the instanced forms in Flora.shader.
    public enum FloraMutation : byte { None=0, Pale=1, Broad=2, Dwarf=3 }

    // A perennial site is a succession of stems. Sample it directly at the
    // simulation clock so unloaded patches don't need a background update.
    public readonly struct FloraEcology
    {
        const float MatureAt=.16f, SenescentAt=.91f;
        public readonly FloraRole Role;
        public readonly FloraStage Stage;
        public readonly FloraMutation Mutation;
        public readonly float LightNeed, WaterNeed, NutrientNeed;
        public readonly float Age, LifetimeSeconds, Growth, Scale, Forage, Regrowth, Litter, LeafLoss;

        static double Phase(uint individual) => (individual>>8)*(1d/16777216);

        // A subset of the juvenile third in mixed stands. Use birth phase,
        // never the running clock, so an outlying tree can grow up in place.
        internal static bool Pioneer(in FloraLineage line,uint site) =>
            Phase(FloraLineage.Branch(line.Seed,unchecked((int)site)))<.12;

        public static FloraEcology At(in FloraLineage line,uint site,float sunlight,float moisture,
            float detritus,double seconds=0,float spread=1,bool mixedAges=false)
        {
            if(line.Stiffness<=0) throw new ArgumentException("Uninitialized plant lineage.",nameof(line));
            var role=(line.World,line.Species) switch {
                (2,1)=>FloraRole.Cushion, (2,2)=>FloraRole.GrazerFood, (2,3)=>FloraRole.PeatFormer, _=>(FloraRole)line.Species
            };
            return new(role,line.World,line.Seed,site,line.Width,line.Stiffness,
                sunlight,moisture,detritus,seconds,spread,line.Thawfold,mixedAges,line.World==0 && line.Species==0 ? line.Tree : null);
        }

        public static FloraEcology Fungus(int world,uint site,float sunlight,float moisture,
            float detritus,double seconds=0)
        {
            if((uint)world>=OceanWorld.WorldCount) throw new ArgumentOutOfRangeException(nameof(world));
            return new(FloraRole.Decomposer,world,OceanWorld.Seed(world),site,1,1,
                sunlight,moisture,detritus,seconds);
        }

        // Plants that are drawn beside the layers. They stand for years, so they have no cycle to
        // sample. Heather wants open light and lives on lean dry soil, surfgrass on what waves bring.
        internal static FloraEcology Heather(float years) => new(FloraRole.Groundcover,
            years<5 ? FloraStage.Sprout : years<10 ? FloraStage.Juvenile : years<60 ? FloraStage.Mature : FloraStage.Senescent,.80f,.40f,.18f);

        internal static FloraEcology Surfgrass(int age) => new(FloraRole.Groundcover,
            age<1 ? FloraStage.Sprout : age<3 ? FloraStage.Juvenile : FloraStage.Mature,.70f,1,.45f);

        FloraEcology(FloraRole role,FloraStage stage,float light,float water,float minerals)
        {
            this=default;
            (Role,Stage,LightNeed,WaterNeed,NutrientNeed)=(role,stage,light,water,minerals);
        }

        // Fern stems cycle in minutes. A Keepnut keeps the same root across
        // harvests and reaches bearing size in its third Greenup.
        internal FloraEcology(FloraEcology fern,int years)
        {
            this=fern;
            Stage=years<1?FloraStage.Sprout:years<2?FloraStage.Juvenile:FloraStage.Mature;
            Age=years<1?0:years<2?.10f:MatureAt;
            Scale=Keepnut.Height(Math.Clamp(years,0,Keepnut.Grown))/Keepnut.Height(Keepnut.Grown);
        }

        static float Unit(float x) => x>0 ? Math.Min(1,x) : 0;

        static float Smooth(float x)
        {
            float t=Unit(x);
            return t*t*(3-2*t);
        }

        // Lower demand means better use of scarce resources. All strains
        // converge at saturation, with no response threshold or division.
        static float Uptake(float supply,float demand)
        {
            float x=Unit(supply);
            return x+x*(1-x)*(1-2*demand);
        }

        FloraEcology(FloraRole role,int world,uint seed,uint site,float width,float stiffness,
            float sunlight,float moisture,float detritus,double seconds,float spread=1,bool fan=false,bool mixedAges=false,
            FloraGeometry.TreeKind tree=null)
        {
            Role=role;
            // Each rare form occupies one of 128 slots. Separate bits phase
            // the lifecycle so rare plants aren't all the same age.
            uint individual=FloraLineage.Branch(seed,unchecked((int)site));
            uint form=individual&127;
            Mutation=form<=3 ? (FloraMutation)form : FloraMutation.None;
            bool dwarf=Mutation==FloraMutation.Dwarf;
            bool pale=Mutation==FloraMutation.Pale;
            bool fungus=role==FloraRole.Decomposer;

            // Light, water, mineral demand, browse yield, litter, lifetime.
            var (light,water,food,browse,shed,lifetime)=role switch
            {
                FloraRole.Cushion    => (.38f,.42f,.24f,.36f,.49f,240*Raintripe.Year),
                FloraRole.PeatFormer => (.22f,.58f,.19f,fan?.33f:0f,.80f, 1108800f),
                // Young stems add up to 47 cm in roughly 23 Earth years.
                FloraRole.Canopy when world==2 => (.32f,.69f,.24f,.11f,.83f,145*Raintripe.Year),
                FloraRole.Canopy     => (.80f,.62f,.56f,.40f,1.00f,21600f),
                FloraRole.Understory => (.27f,.60f,.46f,.64f,.60f, 2400f),
                FloraRole.Groundcover=> (.48f,.42f,.32f,.89f,.38f, 1200f),
                // A lobe grows about 8 cm from sprout to adult. Give it
                // 25 years to reach that size under the weak sun of Lumen.
                FloraRole.GrazerFood when world==2 => (.22f,.33f,.09f,.85f,.67f,160*Raintripe.Year),
                FloraRole.GrazerFood => (.70f,.50f,.38f,1.00f,.25f,  720f),
                _                    => (   0,.78f,.83f,   0,   0,  450f)
            };
            // Broad leaves shade well but need more water. Stiff upland
            // varieties retain moisture. These are the actual mesh traits.
            float breadth=width-1+(Mutation==FloraMutation.Broad ? .22f : 0);
            float climate=world switch { 1=>-.16f, 2=>.10f, 3=>-.08f, _=>0 };
            LightNeed=fungus ? 0 : Unit(light-.37f*breadth+(pale ? .16f : 0));
            WaterNeed=Unit(water+climate+.45f*breadth-.42f*(stiffness-1)-(dwarf ? .12f : 0));
            NutrientNeed=Unit(food+.23f*breadth-(dwarf ? .09f : 0));
            if(tree!=null) (lifetime,browse,shed)=(tree.Lifetime,tree.Browse,tree.Litter);
            LifetimeSeconds=lifetime*stiffness;
            double start=Phase(individual);
            // In a new grove a third of stems are still rising under older
            // neighbours. Only the initial ages differ, all age at full speed.
            if(mixedAges) start=start<.33 ? .045+.31*start : .24+.58*start;
            double phase=start+(double.IsFinite(seconds)?seconds/LifetimeSeconds:0);
            Age=Math.Min(.99999994f,(float)(phase-Math.Floor(phase)));
            bool willow=world==0 && role==FloraRole.Canopy;
            float decline=willow?.83f:SenescentAt;
            Stage=Age<.04f ? FloraStage.Sprout : Age<MatureAt ? FloraStage.Juvenile :
                Age<decline ? FloraStage.Mature : FloraStage.Senescent;

            float wet=Uptake(moisture,WaterNeed);
            float nutrients=Uptake(detritus,NutrientNeed);
            // Fungi feed directly on litter. For foliage it enriches the soil
            // and roots can draw on reserves through a night or dry spell.
            float energy=fungus ? nutrients :
                (.08f+.92f*Uptake(sunlight,LightNeed))*(.55f+.45f*nutrients);
            float supply=energy*(.25f+.75f*wet);
            float fade=Smooth((Age-SenescentAt)/(1-SenescentAt));
            float canopy=Smooth(Age/MatureAt)*(1-fade);
            // A Tidewillow sheds its crown before the standing wood decays.
            // The next shoot opens over the last bare stem at the phase wrap.
            LeafLoss=willow ? (Age<.025f ? 1-Smooth(Age/.025f) : Smooth((Age-decline)/.10f)) : 0;
            float vigour=.80f+.20f*supply;
            Growth=willow ? Smooth(Age/MatureAt)*(1-LeafLoss)*vigour : canopy*vigour;
            float wood=willow ? Smooth(Age/MatureAt)*(1-Smooth((Age-.98f)/.02f))*vigour : Growth;
            // A woody pad survives dry spells. Only its plumes respond on
            // the half-hour clock, keeping the collider steady in the dark.
            Scale=world==2 && role==FloraRole.Canopy
                ? Wickwood.Minimum+(dwarf?.09f:1-Wickwood.Minimum)*canopy
                : .50f+(dwarf ? .31f : .57f)*(role==FloraRole.Cushion?canopy:wood);
            Scale*=spread;
            Growth*=spread;
            Forage=browse*Growth*(dwarf ? .61f : pale ? .74f : 1);
            Regrowth=.25f+1.15f*supply*(1-.55f*fade)*(dwarf ? 1.08f : pale ? .74f : 1);
            // Leaf fall peaks partway through senescence and ends before
            // the next shoot emerges. Decomposers contribute no fresh litter.
            Litter=shed*spread*canopy*(.22f+3.4f*fade)*(dwarf ? .55f : 1);
        }
    }
}
