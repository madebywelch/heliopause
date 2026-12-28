using System;
using static Heliopause.FaunaKinds;

namespace Heliopause
{
    // Where each animal can live. A band gives nothing outside its two ends and
    // everything between its inner pair, so one table holds both the hard
    // limits and the preferences. Ground that suits nobody well stays empty.
    internal static class LifeNiche
    {
        internal const float Settle=.50f;

        internal readonly struct Band
        {
            readonly float none,good,fine,over;
            public Band(float none,float good,float fine,float over) =>
                (this.none,this.good,this.fine,this.over)=(none,good,fine,over);
            internal float Last => over==none?90:over;
            internal bool Holds(float x) => over==none || x>=none && x<=over;
            internal float Of(float x)
            {
                if(over==none) return 1; // A band that nobody set
                if(!(x>=none && x<=over)) return 0;
                if(x<good) return (x-none)/(good-none);
                return x>fine ? (over-x)/(over-fine) : 1;
            }
        }
        const float Any=1e6f;
        static Band From(float none,float good) => new(none,good,Any,Any+1);
        static Band Upto(float fine,float over) => new(-Any-1,-Any,fine,over);

        internal struct Row
        {
            public int Worlds;      // One bit for each world
            public Band Temperature,Frost,Heat,Slope,Relief,Steep,Water,Life,Stream,Bedrock,Soil,Moisture,Grass,Canopy,Sand;
            public float Clear;     // No canopy over the open limit this near, metres
            public float Shade;     // The least cover for an animal of the woods
            public float Fringe;    // What a wood's edge adds to the score
            public float Crowd;     // Animals for each square kilometre of good ground
            public int Seats,Herds; // Animals in a herd, herds in a deme
        }
        // The first nine are Vesper's, and two of them have no country there. A new kind for
        // another world gets a row with the bit of that world.
        const int Nowhere=0,Vesper=1;
        internal const float Open=.20f; // More canopy than this is a wood

        static readonly Row[] Table=
        {
            new() { // Reedhart
                Worlds=Vesper,Temperature=new(.38f,.42f,.71f,.75f),Slope=Upto(8,20),Canopy=Upto(.20f,.50f),Moisture=From(.44f,.52f),
                Life=Upto(40,45),Bedrock=Upto(.26f,.35f),Stream=Upto(600,1500),Water=From(.35f,1.2f),Grass=From(.04f,.20f),Fringe=.15f,Crowd=30,Seats=14,Herds=6
            },
            new() { // Sailback
                Worlds=Nowhere,Temperature=new(.50f,.58f,.90f,1.01f),Slope=Upto(11,15),Canopy=Upto(.135f,.15f),Clear=60,Moisture=Upto(.57f,.62f),
                Frost=Upto(0,.01f),Sand=Upto(.3f,.5f),Water=From(1,3),Crowd=12,Seats=6,Herds=6
            },
            new() { // Tidecrown
                Worlds=Nowhere,Temperature=From(.20f,.30f),Slope=Upto(5,10),Canopy=Upto(.20f,.35f),Water=new(-.70f,-.55f,4,8),Stream=Upto(260,700),Frost=Upto(.3f,.7f),
                Crowd=60,Seats=22,Herds=6
            },
            new() { // Frostback, on the last turf before the ground stays frozen. See PlantLine
                Worlds=Vesper,Temperature=new(.36f,.40f,.46f,.49f),Grass=From(.03f,.12f),Slope=Upto(11,15),Canopy=Upto(.12f,.20f),Bedrock=Upto(.36f,.45f),
                Water=From(.6f,2),Crowd=15,Seats=18,Herds=6
            },
            new() { // Riftstalker, by its den
                Worlds=Vesper,Slope=new(15,18,34,40),Bedrock=From(.45f,.55f),Water=From(2,4),Seats=4,Herds=1
            },
            new() { // Ledgehorn
                Worlds=Vesper,Slope=new(25,29,48,55),Bedrock=new(.30f,.40f,.75f,.85f),Relief=From(40,48),Steep=Upto(35,60),Canopy=Upto(.12f,.20f),
                Water=From(4,8),Crowd=20,Seats=14,Herds=3
            },
            new() { // Stonepip, by its burrow
                Worlds=Vesper,Soil=From(.45f,.55f),Slope=new(3,4,20,25),Canopy=Upto(.20f,.30f),Water=From(2,4),Seats=0,Herds=4
            },
            new() { // Ferndiver
                Worlds=Vesper,Slope=Upto(16,25),Soil=From(.40f,.48f),Water=From(.6f,1.5f),Shade=.55f,Crowd=25,Seats=3,Herds=24
            },
            new() { // Galekite, by its cliff
                Worlds=Vesper,Slope=From(45,50),Relief=From(14,20),Water=From(8,14),Seats=0,Herds=1
            },
            new() { // Lowmane lives at the cold fringe of Lumen's lichen and cushion banks.
                Worlds=1<<2,Slope=Upto(9,17),Water=From(1,2),Sand=Upto(0,.01f),Canopy=Upto(.1f,.25f),
                Crowd=.3f,Seats=10,Herds=1
            }
        };

        // The first landings were laid beside the herds that a survey from before
        // PlantLine told of. A new flight must begin where it always did, so for that
        // search alone the cold clears nothing and Frostbacks stand on frozen ground.
        internal static bool Founding;
        static readonly Row[] Former={ new() {
            Worlds=Vesper,Frost=From(.60f,.72f),Heat=Upto(.05f,.10f),Slope=Upto(11,15),Canopy=Upto(.12f,.20f),Bedrock=Upto(.36f,.45f),
            Water=From(.6f,2),Crowd=15,Seats=18,Herds=6
        }};
        internal static ref readonly Row Of(int species) => ref Founding && species==Frostback ? ref Former[0] : ref Table[species];
        internal static bool Native(int species,int world) => (Table[species].Worlds>>world&1)!=0;
        // A herd needs a body to be seen in.
        internal static bool Embodied(int species) => FaunaBuild.All[species]!=null || Unseen;
        internal static bool Unseen; // The checks place each species

        // Vesper raises goats on its high ground.
        static bool Local(int species,int world,in LifeGround g) => (species switch
        {
            Lowmane => g.Mean is >=-7 and <=0 && g.Wind<.94f,
            Frostback => !Founding || g.Frost>.70f,
            Ledgehorn => world!=0 || g.Life>40,
            Sailback => g.Soil>.22f || g.Cracks>.46f,
            Ferndiver => g.Canopy>.55f || g.Fringe>.5f,
            _ => true
        }) && (g.Fed>.15f || species is Riftstalker or Galekite or Lowmane); // Who eats plants needs some

        // The limits that nothing crosses, on what the point itself can tell.
        public static bool Allowed(int species,int world,in LifeGround g)
        {
            ref readonly var r=ref Of(species);
            return Native(species,world) && r.Temperature.Holds(g.Temperature) && r.Frost.Holds(g.Frost) && r.Heat.Holds(g.Heat) && r.Slope.Holds(g.Slope) &&
                r.Water.Holds(g.Water) && r.Life.Holds(g.Life) && r.Bedrock.Holds(g.Bedrock) && r.Soil.Holds(g.Soil) && r.Moisture.Holds(g.Moisture) &&
                r.Canopy.Holds(g.Canopy) && r.Sand.Holds(g.Sand) && Local(species,world,in g);
        }

        public static float Score(int species,int world,in LifeGround g)
        {
            ref readonly var r=ref Of(species);
            if(!Native(species,world) || !Local(species,world,in g)) return 0;
            float s=r.Temperature.Of(g.Temperature)*r.Frost.Of(g.Frost)*r.Heat.Of(g.Heat)*r.Slope.Of(g.Slope)*r.Water.Of(g.Water)*r.Life.Of(g.Life);
            if(s<=0) return 0;
            s*=r.Bedrock.Of(g.Bedrock)*r.Soil.Of(g.Soil)*r.Moisture.Of(g.Moisture)*r.Grass.Of(g.Grass)*r.Canopy.Of(g.Canopy)*r.Sand.Of(g.Sand)*
                r.Relief.Of(g.Relief)*r.Steep.Of(g.Steep)*r.Stream.Of(g.Stream);
            return Math.Min(1,s*(1+r.Fringe*g.Fringe));
        }
    }
}
