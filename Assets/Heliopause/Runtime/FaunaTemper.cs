using System;
using static Heliopause.FaunaAct;

namespace Heliopause
{
    // What a species is like: how it stands, how near it lets a person come and
    // how it keeps company. One row for each, in the order of FaunaKinds.
    internal sealed class FaunaTemper
    {
        // The least upward part of the ground's normal, the bumps it steps over,
        // the least height above the waterline, the most the body leans with the
        // ground in degrees, and how far a sole may sit above or below the stance.
        internal readonly struct Footing
        {
            public readonly float MinUp,Rough,Dry,Tilt,Reach;
            public Footing(float minUp,float rough,float dry,float tilt,float reach) =>
                (MinUp,Rough,Dry,Tilt,Reach)=(minUp,rough,dry,tilt,reach);
            // A drinker wets its fore feet, so the muzzle clears the brink.
            public Footing Wet(float depth) => Above(-depth);
            public Footing Above(float dry) => new(MinUp,Rough,Math.Min(Dry,dry),Tilt,Reach);
        }

        public Footing Foot;
        // Metres at which a person walking straight in is noticed, then fled from.
        public float Look,Leave;
        public float Sprint;    // Flight, metres a second for a body in its prime
        public float Walk=1.34f;
        public float File=3.9f; // Between animals that walk in line
        public float Space=5.5f;// Between animals that feed
        public float Ear=1;     // How far off it hears, against a grazer of the open

        // Degrees to either side of the nose that the eyes take in at all, and that
        // they see sharply. From the way the eyes sit in the skull: 72 to 77 degrees
        // off the nose on those that graze, 43 on the one that hunts them.
        (float wide,float keen) sight;
        public float Rim { get; private set; }  // Cosines of the two
        public float Core { get; private set; }
        public (float wide,float keen) Sight
        {
            get => sight;
            set => (sight,Rim,Core)=(value,(float)Math.Cos(value.wide*Math.PI/180),(float)Math.Cos(value.keen*Math.PI/180));
        }

        static readonly FaunaTemper[] All={
            new() {Foot=new(.92f,.14f,.22f,25,.16f),Look=70,Leave=35,Sprint=6.95f,Sight=(150,50)},
            new() {Foot=new(.94f,.16f,.22f,25,.16f),Look=25,Leave=8,Sprint=7.05f,Walk=1.2f,Space=7,Sight=(140,50),Ear=.6f},
            new() {Foot=new(.96f,.14f,-.75f,20,.16f),Look=90,Leave=45,Sprint=7.0f,File=4.2f,Sight=(155,50),Ear=.9f},
            new() {Foot=new(.93f,.14f,.22f,25,.16f),Look=45,Leave=18,Sprint=6.7f,Walk=1.25f,File=4.1f,Sight=(142,45),Ear=.8f},
            new() {Foot=new(.77f,.24f,.10f,30,.24f),Look=60,Leave=30,Sprint=8.3f,Sight=(75,25),Ear=1.2f},
            new() {Foot=new(.57f,.45f,.22f,22,.45f),Look=120,Leave=50,Sprint=6.4f,Sight=(152,55)},
            new() {Foot=new(.70f,.30f,.22f,25,.16f),Look=40,Leave=14,Sprint=4,Sight=(150,50)},
            new() {Foot=new(.88f,.20f,.22f,25,.20f),Look=25,Leave=12,Sprint=5.6f,Space=4,Sight=(137,45),Ear=2},
            new() {Foot=new(.70f,.30f,.22f,25,.16f),Look=60,Leave=30,Sprint=5,Sight=(115,40)},
            new() {Foot=new(.93f,.16f,.22f,22,.18f),Look=55,Leave=22,Sprint=3.8f,Walk=.90f,File=4.2f,Space=5.4f,Sight=(148,49),Ear=.9f}
        };
        static readonly FaunaTemper Thimbleback=new() {Sight=(124,52)};
        static readonly FaunaTemper Pocketbill=new() {Sight=(135,50),Look=12};
        // It sits higher than any head and has to notice first. Blind behind, so one can come from there.
        static readonly FaunaTemper Tuftling=new() {Sight=(105,48),Look=60};
        internal static FaunaTemper Of(int species) => species switch {
            FaunaKinds.Thimbleback=>Thimbleback,
            FaunaKinds.Pocketbill=>Pocketbill,
            FaunaKinds.Tuftling=>Tuftling,
            _=>All[species]
        };
    }

    // Who may do an act, when and where, for how long, and how firmly it holds.
    // Fear breaks every hold. 0 yields to a better idea, 1 only to a companion
    // that asks, 2 runs to its end.
    internal static class FaunaRules
    {
        internal readonly struct Row
        {
            public readonly FaunaAct Act;
            public readonly int Species,Ages,Seasons,Stations;
            public readonly int Sexes; // 1 female, 2 male
            public readonly float Least,Most;
            public readonly int Hold;
            public readonly bool Paired;
            public Row(FaunaAct act,float least,float most,int hold=0,int species=Every,int ages=Every,int sexes=3,
                int seasons=Every,int stations=Every,bool paired=false) =>
                (Act,Least,Most,Hold,Species,Ages,Sexes,Seasons,Stations,Paired)=(act,least,most,hold,species,ages,sexes,seasons,stations,paired);

            public bool Fits(in FaunaContact p,LifeSeason season,LifeStation station) =>
                (Species>>p.Species&1)!=0 && (Ages>>(int)p.Age&1)!=0 && (Sexes>>(p.Male?1:0)&1)!=0 &&
                (Seasons>>(int)season&1)!=0 && (Stations>>(int)station&1)!=0;
        }

        const int Every=~0, Grown=1<<(int)FaunaAge.Adult|1<<(int)FaunaAge.Elder, Calf=1<<(int)FaunaAge.Juvenile,
            Youth=Calf|1<<(int)FaunaAge.Adolescent, Adult=1<<(int)FaunaAge.Adult,
            Reed=1<<FaunaKinds.Reedhart, Sail=1<<FaunaKinds.Sailback, Tide=1<<FaunaKinds.Tidecrown, Frost=1<<FaunaKinds.Frostback,
            Stalker=1<<FaunaKinds.Riftstalker, Grazers=~Stalker,
            Rut=1<<(int)LifeSeason.Rut, Birth=1<<(int)LifeSeason.Birth,
            AtWater=1<<(int)LifeStation.Water|1<<(int)LifeStation.Crossing;

        // Carry, Rear, Soar, FaunaAct.Perch, Dig, Tamp, Sew and Roll belong to bodies with minds of their own.
        static readonly Row[] Listed={
            new(Free,1.5f,130),
            new(Graze,6,240,species:Grazers),
            new(Walk,2,900),
            new(Drink,4,75,1,species:Grazers),
            new(Wade,10,300,species:Tide),
            new(Lick,8,90,1,species:Grazers,stations:1<<(int)LifeStation.Salt),
            new(Lie,35,420,1),
            new(Watch,3,110),
            new(Bask,20,300,1,species:Sail),
            new(Nurse,12,45,2,species:Grazers,paired:true),
            new(Nuzzle,4,14,2,species:Grazers,paired:true),
            new(Play,6,25,1,ages:Youth,species:Grazers),
            new(Display,15,240,1,species:Grazers,ages:Grown,sexes:2,seasons:Rut),
            new(Parallel,20,90,2,species:Grazers,ages:Grown,sexes:2,seasons:Rut,paired:true),
            new(Clash,10,200,2,species:Frost,ages:Grown,sexes:2,seasons:Rut,paired:true),
            new(Shove,5,18,2,species:Grazers,ages:~Calf,paired:true),
            new(Court,15,90,2,species:Grazers,ages:Grown,seasons:Rut,paired:true),
            new(Guard,15,120,1,species:Grazers,ages:Grown,sexes:2,seasons:Rut),
            new(Mark,5,12,2,ages:Grown),
            new(Call,2,4,2),
            new(Stalk,0,90,2,species:Stalker),
            new(Ambush,8,600,1,species:Stalker),
            new(Drag,2,60,2,species:Stalker),
            new(FaunaAct.Stand,20,120,1,species:Grazers,ages:~Calf),
            new(Limp,3,60,2,species:Reed,ages:Grown,sexes:1,seasons:Birth),
            new(Ring,4,240,2,species:Frost|1<<FaunaKinds.Lowmane),
            new(Freeze,20,360,2,species:Reed,ages:Calf,seasons:Birth)
        };
        static readonly int[] at=Index();
        static int[] Index()
        {
            var index=new int[(int)FaunaAct.Roll+1];
            Array.Fill(index,-1);
            for(int i=0;i<Listed.Length;i++) index[(int)Listed[i].Act]=i;
            return index;
        }
        internal static ReadOnlySpan<Row> Acts => Listed;
        internal static bool Known(FaunaAct act) => at[(int)act]>=0;
        internal static ref readonly Row Rule(FaunaAct act) => ref Listed[at[(int)act]];
    }
}
