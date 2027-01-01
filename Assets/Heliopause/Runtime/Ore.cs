using System;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    // One row for each ore: how often, how large, and what it stands on.
    // Its colours are the row with the same number in Lodes.hlsl.
    public readonly struct Ore
    {
        public readonly Matter Matter;
        public readonly string FullName, Mineral;
        public string Name => Matter switch
        {
            Matter.Iron=>"Iron", Matter.Graphite=>"Graphite", Matter.Quartz=>"Quartz", Matter.Copper=>"Copper",
            _=>FullName
        };
        // Chance of a system in each 8 km cell of ground that has its cause,
        // how far its small showings reach, and how many there are in a km2.
        public readonly float Chance, Reach, Showings;
        // The main body, and the share of them whose top meets the surface.
        public readonly Form Main;
        public readonly float Seen;
        public readonly float2 MainHalf, MainReach, MainDown;
        // A small showing. Its down dip length is up to twice its strike. Rise is how far its tip outlasts the rock beside it.
        public readonly Form Small;
        public readonly float2 Half, Length, Dip;
        public readonly float Rise;
        // Share of the plants that cannot live on it.
        public readonly float Bare;
        // How far a sheet of it strays from a plane.
        public readonly float Wave;

        Ore(Matter matter,string name,string mineral,float chance,float reach,float showings,
            Form main,float seen,float2 mainHalf,float2 mainReach,float2 mainDown,
            Form small,float2 half,float2 length,float2 dip,float rise,float bare,float wave=1)
        {
            (Matter,FullName,Mineral,Chance,Reach,Showings)=(matter,name,mineral,chance,reach,showings);
            (Main,Seen,MainHalf,MainReach,MainDown)=(main,seen,mainHalf,mainReach,mainDown);
            (Small,Half,Length,Dip,Rise,Bare,Wave)=(small,half,length,dip,rise,bare,wave);
        }

        [NoAutoStaticsCleanup]
        internal static readonly Ore[] Table=Build();
        public static ref readonly Ore Of(Matter matter) => ref Table[Math.Max(0,(int)matter-(int)Matter.Quartz)];

        static Ore[] Build()
        {
            static float2 R(float a,float b) => new(a,b);
            const Form Sheet=Form.Sheet, Pod=Form.Pod, Pipe=Form.Pipe, Blanket=Form.Blanket;
            var rows=new Ore[]
            {
                new(Matter.Quartz,"Quartz reef","Quartz, pyrite casts",0,0,2,Sheet,0,default,default,default,Sheet,R(.25f,1),R(32,74),R(62,86),1.5f,.55f,.5f),
                new(Matter.Copper,"Copper ore","Malachite, azurite",.35f,4000,.9f,Pod,.65f,R(180,480),R(320,950),R(320,950),Sheet,R(.25f,1.1f),R(24,60),R(58,84),.7f,.90f,1.5f),
                new(Matter.Iron,"Banded iron","Hematite, jasper",.55f,5000,1,Sheet,.60f,R(30,62),R(1500,3900),R(160,420),Sheet,R(.8f,3.2f),R(30,80),R(48,80),2.1f,.97f,.8f),
                new(Matter.Gold,"Gold in quartz","Native gold",.20f,4000,.12f,Sheet,.35f,R(.7f,2.2f),R(80,400),R(150,400),Sheet,R(.2f,.8f),R(30,70),R(62,86),1.2f,.55f,.6f),
                new(Matter.Aluminium,"Bauxite","Gibbsite, boehmite",.60f,3000,1.2f,Blanket,.90f,R(1.5f,5),R(1000,2000),default,Blanket,R(1,2.5f),R(35,120),default,0,.70f),
                new(Matter.Titanium,"Black sand","Ilmenite, rutile, zircon",0,0,0,Blanket,0,default,default,default,Blanket,default,default,default,0,0),
                new(Matter.Graphite,"Graphite schist","Flake graphite",.45f,4000,.35f,Sheet,.35f,R(4,14),R(400,1400),R(120,300),Sheet,R(.6f,2),R(40,110),R(45,78),0,.75f,1.3f),
                new(Matter.Zinc,"Zinc and lead gossan","Limonite, sphalerite, galena",.35f,3500,1.2f,Pod,.50f,R(8,25),R(50,240),R(60,200),Pod,R(3,8),R(9,30),R(40,75),1.7f,.90f),
                new(Matter.Nickel,"Nickel laterite","Garnierite, asbolane",.55f,2500,1,Blanket,.90f,R(4,18),R(1100,2300),default,Blanket,R(1.5f,4),R(35,110),default,0,.92f),
                new(Matter.Tin,"Tin greisen","Cassiterite, quartz, mica",.20f,4000,.7f,Pod,.30f,R(60,150),R(40,240),R(40,240),Sheet,R(.15f,.6f),R(24,60),R(65,88),.8f,.62f,.5f),
                new(Matter.Lithium,"Lithium pegmatite","Spodumene, tourmaline",.10f,5000,.2f,Sheet,.45f,R(5,42),R(250,1400),R(120,380),Sheet,R(1.2f,5),R(40,120),R(50,85),2.0f,.65f,.9f),
                new(Matter.Silver,"Silver and cobalt vein","Native silver, erythrite",.12f,3000,1,Sheet,0,default,default,default,Sheet,R(.12f,.34f),R(26,74),R(72,89),.6f,.50f,.8f),
                new(Matter.Uranium,"Uranium ore","Carnotite, pitchblende",.12f,3500,.8f,Sheet,.25f,R(.8f,3),R(60,700),R(60,300),Sheet,R(.5f,1.8f),R(30,90),R(10,24),.5f,.65f,1.2f),
                new(Matter.Chromite,"Chromite","Chromite in anorthosite",.05f,4000,.05f,Sheet,.90f,R(.4f,1.1f),R(1400,3600),R(300,900),Sheet,R(.2f,.6f),R(60,140),R(24,50),.45f,.60f,.12f),
                new(Matter.Opal,"Opal","Potch, precious opal",.15f,4000,.8f,Pod,0,default,default,default,Pod,R(.4f,1.2f),R(5,14),R(2,8),0,.35f),
                new(Matter.Meteorite,"Meteoric iron","Kamacite, taenite",.08f,4000,1.6f,Pod,0,default,default,default,Pod,R(.22f,1.1f),R(.3f,1.4f),default,1,.2f),
                new(Matter.RareEarth,"Rare earth stock","Bastnaesite, monazite",.025f,4000,.25f,Pipe,.80f,R(250,900),R(250,900),R(900,1400),Sheet,R(.4f,2.2f),R(24,70),R(55,88),1.5f,.75f),
                new(Matter.Platinum,"Platinum reef","Sperrylite, pentlandite",0,0,0,Sheet,.55f,R(.16f,.5f),default,default,Sheet,default,default,default,.35f,.35f,.12f),
                new(Matter.Diamond,"Kimberlite","Garnet, diopside, diamond",.05f,4000,.2f,Pipe,.75f,R(50,420),R(50,420),R(400,1000),Pipe,R(9,40),R(9,40),default,0,.50f)
            };
            for(int i=0;i<rows.Length;i++)
                if((int)rows[i].Matter!=i+(int)Matter.Quartz) throw new InvalidOperationException("Ore row out of order "+rows[i].Name);
            return rows;
        }

        // What each world is known for. Multiplies the chance of a system.
        public static float Recipe(int world,Matter ore) => ore switch
        {
            //                                      Vesper Ochre Lumen Rime
            Matter.Quartz => Pick(world,             1f,   1,    .8f,  1),
            Matter.Copper => Pick(world,             1f,   1,    .5f,  .4f),
            Matter.Iron => Pick(world,               .5f,  1,    0,    .7f),
            Matter.Gold => Pick(world,               1f,   .7f,  .8f,  .4f),
            Matter.Aluminium => Pick(world,          .8f,  0,    1,    0),
            Matter.Titanium => Pick(world,           1f,   1,    1,    0),
            Matter.Graphite => Pick(world,           1f,   .3f,  .5f,  1),
            Matter.Zinc => Pick(world,               .6f,  .8f,  1,    .8f),
            Matter.Nickel => Pick(world,               0,  0,    1,    0),
            Matter.Tin => Pick(world,                1f,   .4f,  1,    .3f),
            Matter.Lithium => Pick(world,            .7f,  .3f,  .3f,  1),
            Matter.Silver => Pick(world,             .4f,  .3f,  0,    1),
            Matter.Uranium => Pick(world,            .2f,  1,    0,    .8f),
            Matter.Chromite => Pick(world,           .3f,  .5f,  .3f,  1),
            Matter.Opal => Pick(world,               0f,   1,    0,    0),
            Matter.Meteorite => Pick(world,          0f,   .6f,  0,    1),
            Matter.RareEarth => Pick(world,          .2f,  1,    .3f,  1),
            Matter.Platinum => Pick(world,           0f,   .5f,  .2f,  1),
            Matter.Diamond => Pick(world,            0f,   .7f,  0,    1),
            _ => 0
        };
        static float Pick(int world,float a,float b,float c,float d) => world switch{0=>a,1=>b,2=>c,3=>d,_=>0};

        // The few that turn up as scattered small finds wherever one lands.
        internal static Matter Common(int world,float draw) => world switch
        {
            0 => draw<.60f?Matter.Quartz:draw<.75f?Matter.Copper:draw<.90f?Matter.Iron:Matter.Graphite,
            1 => draw<.55f?Matter.Quartz:draw<.85f?Matter.Iron:Matter.Copper,
            2 => draw<.55f?Matter.Quartz:draw<.80f?Matter.Aluminium:Matter.Zinc,
            _ => draw<.55f?Matter.Quartz:draw<.88f?Matter.Iron:Matter.Graphite
        };

        internal static float Drive(Matter ore,in Cause c)
        {
            float rot=c.Wet*c.Warm*(1-.8f*c.Fold);
            return ore switch
            {
                Matter.Quartz => math.max(math.max(c.Fold,c.Shield),.6f*c.Volcanic),
                Matter.Copper => c.Volcanic,
                Matter.Iron => math.max(c.Shield,.8f*c.Fold),
                Matter.Gold => c.Fold,
                Matter.Aluminium => c.Height is >6 and <90?rot:0,
                Matter.Graphite => c.Fold,
                Matter.Zinc => math.max(c.Fold,.6f*c.Volcanic),
                Matter.Nickel => rot*math.max(.40f,math.max(c.Rift,c.Shield)),
                Matter.Tin or Matter.Lithium => math.max(c.Fold,.6f*c.Shield),
                Matter.Silver or Matter.RareEarth => c.Rift,
                Matter.Uranium => math.max(math.max(c.Sand,c.Basin),.5f*c.Fold),
                Matter.Opal => math.max(c.Salt,c.Basin),
                Matter.Meteorite => c.Basin,
                Matter.Chromite or Matter.Diamond => c.Shield,
                _ => 0
            };
        }
    }
}
