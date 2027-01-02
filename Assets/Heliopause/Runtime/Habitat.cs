using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Long-term conditions attached to the planet. A passing squall bends
    // foliage but cannot change which plants grew here.
    public readonly struct Habitat
    {
        // Fertile is ground that would carry turf if it were warm and the world alive,
        // Grass the turf that is there.
        internal readonly float Fertile;
        public readonly float Grass, Rock, Cracks, Soil, Moisture, Wind, Clearance, Up;
        // Ground measures altitude. Elevation measures exposure above the valley floor.
        public readonly float Ground, Elevation;
        // Solid rock at the surface. Rock above also counts flat ground that the
        // wind has scoured, which feeds no roots but is still packed dirt.
        internal readonly float Bedrock;
        public readonly float Sand;
        public readonly BiomeBlend Region;
        public readonly ThermalZone Zone;
        readonly string regolith; // What airless ground is called
        public string BiomeName => regolith ?? (World==0 ? null : Bare) ?? BiomeNames.Dominant(Region.Heath,Region.Meadow,Region.Woodland,Region.Marsh,Zone.Frost,Zone.Heat);
        // The ground alone, where nothing grows.
        string Bare => World switch
        {
            1 => Sand>.5f ? "Sand sea" : Rock>.55f ? "Stone desert" : Region.Marsh>.5f ? "Salt pan" : Zone.Heat>.5f ? "Sun flats" : "Gravel plain",
            2 => Grass>.19f ? "Duskmantle fen" : Zone.Frost>.5f ? "Snowfield" : Rock>.55f ? "Bare rock" : Region.Marsh>.5f ? "Mud flats" : "Silt plain",
            _ => Rock>.55f ? "Frozen rock" : Region.Marsh>.5f ? "Ice flats" : "Frost plain"
        };
        public readonly float Richness, Wetland;
        readonly float grove, barren, canopy, lichen, glade, youth, mat;
        internal float Glade => glade;
        internal float Canopy => canopy*(1-glade);
        // Closed crowns after the cold thins the trees, with glades left open.
        internal float StandingCanopy => Canopy*PlantLine.Hold(0,warmth);
        internal readonly float Fringe;
        // See PlantLine. The degrees that decide what can grow.
        readonly float warmth, drainage;

#if UNITY_EDITOR
        internal static bool OldTreeline;
#endif
        internal static bool SlopeBands(int world)
        {
#if UNITY_EDITOR
            if(OldTreeline) return false;
#endif
            return world==0 && ReliefMap.SurfaceRevision==4 && Highland(world);
        }

        // Use long-term warmth at the actual ground altitude. Drainage follows
        // incised channels, while Wind already includes the prevailing aspect.
        // A cold or exposed bench is left for hardier trees to come.
        float WillowShelter => Ramp(3,7,warmth+1.2f*drainage)*
            Ramp(.36f,.76f,Soil)*Ramp(.53f,.75f,Moisture)*
            (1-Ramp(.16f,.47f,Wind-.08f*drainage))*Ramp(.94f,.98f,Up);

        internal float BankGrade => .28f+.12f*Ramp(12,18,Elevation)*WillowShelter;

        // Add only the lower, damp woodland fringe. Ferns and low mats
        // tolerate successively shallower, windier ground beyond it.
        internal float SlopeRecruitment(int kind)
        {
            float slope=Ramp(12,18,Elevation);
            if(slope<=0) return 0;
            float lee=WillowShelter;
            float band=kind switch
            {
                0 => lee*(.35f+.65f*drainage)*(1-glade),
                1 => (1-lee)*Ramp(.36f,.62f,Soil)*(1-Ramp(.32f,.65f,Wind)),
                2 => (1-lee)*Ramp(.20f,.40f,Soil)*(1-Ramp(.55f,.82f,Wind)),
                _ => 0
            };
            return slope*band*PlantLine.Hold(kind,warmth);
        }
        // How far above its lowest foothold a blade stands here. On marsh
        // the reeds go on into the shallows.
        readonly float foothold;

        // Recruitment only fills vacant viable sites. Keep the existing seed
        // stream, landing clearances and maximum number of roots per cell.
        internal float Abundance(int kind) => World==2 ? kind switch {
            0=>Wickwood.Density(in this), 1=>Stovecushion.Density(in this),
            2=>lichen, 3=>Ramp(.13f,.59f,Grass), _=>0 } :
            Crowding(kind)*PlantLine.Hold(kind,warmth);
        // The turf that the cold leaves standing, whatever the soil.
        internal float Turf => World==2 ? PlantLine.Mantle(Zone.Celsius) : PlantLine.Hold(3,warmth);
        // The same if no place were too cold for it.
        internal float Crowding(int kind) => kind switch
        {
            0 => Stand(0)*(1-.94f*glade),
            2 => Mathf.Lerp(Stand(2),1,mat),
            _ => Stand(kind)
        };
        // The wood as a whole, glades and all. The herds were settled on it, so
        // an opening a few crowns wide must not move them.
        internal float Wooded => World==2 ? Abundance(0) : Stand(0)*PlantLine.Hold(0,warmth);
        internal float Stand(int kind)
        {
            float sparse=Niche.Abundance(kind,Region.Heath,Region.Meadow,Region.Woodland,Region.Marsh,Zone.Frost,Zone.Heat)*(1-barren);
            if(kind==0 && canopy>0) sparse=Mathf.Lerp(sparse,1,canopy);
            if(kind==1 && Fringe>0) sparse=Mathf.Lerp(sparse,1,Fringe);
            if(Richness<=0) return sparse;
            float recruitment=kind switch
            {
                0 => (.04f+.29f*grove)*(1-Wetland),
                1 => .22f+.68f*grove+.28f*Wetland,
                2 => .38f+.52f*Wetland+.26f*(1-grove),
                3 => .22f+.50f*(1-grove),
                _ => 0
            };
            return Mathf.Lerp(sparse,1,Richness*recruitment);
        }
        // The last ones before the cold stay low.
        internal float Stature(int kind) => World==2 ? 1.08f+.18f*Grass : PlantStature.Scale(kind,Region.Heath,Region.Meadow,Region.Woodland,Region.Marsh,Zone.Frost,Zone.Heat)*
            Mathf.Lerp(.55f,1,PlantLine.Hold(kind,warmth))*(kind==0 ? 1-.60f*youth : kind==2 ? 1+.42f*mat : 1);
        readonly int World;
        readonly bool arid;
        internal readonly int Variety;
        // The ground shader takes zero grass, rock and cracks for a rock stack,
        // which carries no cover at all. Bare soil must not read as one, or it
        // loses its colour, its stones and every print made in it.
        public Vector4 Cover => new(Grass,Mathf.Max(Rock,.035f),Cracks,Soil);

        static float Ramp(float lo,float hi,float x)
        {
            float t=Mathf.InverseLerp(lo,hi,x);
            return t*t*(3-2*t);
        }

        internal static float Regrowth(double east,double north,int species) => Regrowth(OceanWorld.World,east,north,species);

        internal static float Regrowth(int world,double east,double north,int species)
        {
            if (Homes.Overgrown(world, east, north, species)) return 0;
            if (species > 1) return 1;
            return LandingSite.Clear(world, east, north, species == 0 ? 4.7f : 1.8f) ? 0 : 1;
        }

        internal static float Rainfall(Vector3 point) => Rainfall(OceanWorld.World,point);

        static float Rainfall(int world,Vector3 point)
        {
            var q=RotateBand(point*.00054f+(Vector3)Domain(world)*.013f);
            float water=.45f*Squall.Humidity(world)+.31f*Noise(q)+.24f*Noise(q*5.73f);
            return Mathf.Clamp01(water-.28f*Mathf.Abs(point.x)/(float)RadiusOf(world));
        }

        // Also sampled by Burst on the valley surface before beds reshape it.
        internal static BiomeBlend Country(Vector3 p,Vector3 q,Vector3 region,float height,bool highland,
            out Vector3 climate,out float lee)
        {
            climate=WorldClimate.Region(p,q,region);
            float rain=.5f+(.68f*Noise(region*.00145f)+.32f*Noise(q*.0067f)-.5f)*(1-.5f*climate.z)+.95f*climate.y;
            lee=Noise(region*.011f);
            float shelter=.62f*Noise(q*.0027f)+.38f*lee;
            if(highland) { rain+=.06f; shelter+=.13f; }
            return new BiomeBlend(rain,shelter,height);
        }

        public static Habitat Sample(double east,double north,float height,Vector3 normal) =>
            new(OceanWorld.World,east,north,height,normal);

        internal static Habitat Sample(int world,double east,double north,float height,Vector3 normal) =>
            new(world,east,north,height,normal);

        Habitat(int world,double east,double north,float height,Vector3 normal)
        {
            World=world;
            double radius=RadiusOf(World);
            arid=Biome(World)==1;
            regolith=null;
            if(!HasAir(World))
            {
                // Metres of fines, bare only where a wall sheds them.
                var ground=Substrate(World,east,north,height,normal);
                this=default;
                World=world;
                Ground=Elevation=height;
                Clearance=height;
                Up=normal.y;
                Rock=Mathf.Max(.05f,ground.y);
                Soil=ground.x;
                Region=new BiomeBlend(0,0,height);
                regolith=Rock>.4f?"Crater wall":Mare(PointOn(World,east/radius,north/radius),Seed(World))>.5f?"Dark plain":"Highland";
                return;
            }
            Clearance=height+OpenOcean.Draft-Waterline(east,north);
            var bed=Substrate(World,east,north,height,normal);
            Ground=height;
            normal=Footing(World,normal);
            Elevation=height=AboveValley(World,east,north,height,out float flow,out float cut);
            Up=normal.y;
            var p=PointOn(World,east/radius,north/radius);
            // Seeded spherical coordinates keep ecotones fixed through tile reloads,
            // origin shifts and weather. Match BiomeWeights in Geology.hlsl.
            var domain=Domain(World);
            var q=p*domain.w+(Vector3)domain;
            var region=RotateBand(q);
            bool highland=Highland(World);
            Region=Country(p,q,region,height,highland,out var climate,out float lee);
            foothold=Clearance+.45f*Ramp(.26f,.60f,Region.Marsh);
            Zone=new ThermalZone(World,WorldClimate.Slant(World,p),WorldClimate.Field(q,region,climate),Ground);
            float high=Ramp(14,83,height);
            // The upwind face sheds soil. Thin patches expose joints even
            // on level basalt where the surrounding ground carries turf.
            var wind=Squall.Flow(World);
            float facing=-Vector3.Dot(normal,wind)/18;
            Wind=Mathf.Clamp01(.12f+.62f*high+.40f*bed.y+.64f*facing);
            float fines=Noise(p*.133f+(Vector3)Domain(World)*.00091f);
            float scoured=1-Ramp(.18f,.43f,fines-.09f*Wind);
            canopy=Fringe=glade=youth=0;
            float retained=0;
            drainage=0;
            if(highland)
            {
                // Follow the same streams and incised gullies that cut the land.
                float drain=Mathf.Max(flow,Mathf.Clamp01(-cut));
                drainage=Mathf.Clamp01(drain);
                float bank=Ramp(.3f,1.2f,Clearance)*(1-Ramp(5,13,Clearance));
                // Wind throws old crowns on a slope, and the light lets young ones
                // up around the gap. A wet gully closes again sooner. Match Glade
                // in Highland.hlsl, or an opening shuts as the last stems recede.
                float gap=Noise(q*.0173f+new Vector3(67,11,29))+1.6f*(1-Up)-.12f*drain;
                glade=Ramp(.62f,.67f,gap);
                youth=Ramp(.54f,.62f,gap);
                // Legacy canopy also sets soil retention and visible turf.
                // Keep that substrate stable as the actual tree line moves.
                float site=Ramp(.82f,.90f,Up)*Ramp(.25f,.7f,Clearance)*(1-Ramp(36,49,height))*
                    (1-Zone.Frost)*(1-Zone.Heat)*(1-bed.y);
                if(site>0)
                {
                    float stand=Noise(region*.0231f+new Vector3(31,7,19));
                    float copse=Noise(q*.061f+new Vector3(5,43,11));
                    float drive=.80f*Region.Woodland+.44f*drain+.34f*bank-.42f*Region.Heath-.30f*Region.Marsh
                        -.62f*Ramp(.30f,.62f,Wind)+.62f*(.62f*stand+.38f*copse-.5f);
                    canopy=site*Ramp(.26f,.34f,lee)*Ramp(.37f,.55f,drive);
                    Fringe=site*(1-canopy)*Ramp(.20f,.42f,drive);
                }
                // Roots slow erosion in packed soil but never cover exposed bedrock.
                float held=.92f*canopy;
                scoured*=1-held;
                retained=.09f*held+.06f*drain;
            }
            Bedrock=bed.y;
            Rock=Mathf.Max(bed.y,scoured);
            Soil=Mathf.Clamp01(bed.x*(1-.83f*scoured)-.15f*Wind);
            float joint=1-Ramp(.015f,.08f,Mathf.Abs(fines-.265f));
            Cracks=Mathf.Max(bed.z,joint*scoured);
            Moisture=Mathf.Clamp01(.48f*Rainfall(World,p)+.46f*bed.w+.12f*Cracks+.10f*(1-Wind)-.12f*high+retained);
            float turf=Ramp(.16f,.74f,Soil)*Ramp(arid?.17f:.30f,arid?.54f:.65f,Moisture);
            // Dunes move faster than turf can root. Shrubs hold on in the level
            // troughs, where the water table is near, and nothing on a slope.
            (barren,Sand)=SandAt(World,east,north);
            if(barren>0)
            {
                float trough=Ramp(.985f,.998f,normal.y);
                Rock=Mathf.Lerp(Rock,.94f-.88f*Sand,barren);
                Bedrock=Mathf.Lerp(Bedrock,.94f*(1-Sand),barren);
                Soil=Mathf.Lerp(Soil,Sand*.5f*trough,barren);
                Cracks=Mathf.Lerp(Cracks,.5f*(1-Sand),barren);
                Moisture=Mathf.Lerp(Moisture,Mathf.Min(Moisture,.38f),barren);
                turf*=1-barren;
                barren*=.955f;
            }
            Fertile=turf*(1-Rock)*Ramp(.78f,.96f,Up)*Ramp(.075f,.36f,foothold)*(1-high);
            warmth=PlantLine.Warmth(World,in Zone,p);
            Grass=World==2 ? PlantLine.Mantle(Zone.Celsius)*Ramp(.14f,.40f,Moisture)*Ramp(.05f,.48f,Soil)*
                (1-Rock)*Ramp(.73f,.94f,Up)*Ramp(.12f,.60f,foothold) : HasLife(World)?Fertile*PlantLine.Hold(3,warmth):0;

            // Shared spherical fields place fern thickets in sheltered groves
            // and open swathes of ground cover between them. Lumen favours
            // water-retaining lowlands while Vesper favours deeper forest.
            Wetland=Mathf.Max(Region.Marsh,World==2 ? (1-Ramp(3,18,height))*Moisture : 0);
            Richness=World!=0?0:Fertile*(1-Zone.Frost-Zone.Heat)*(1-Region.Heath)*
                (1-Ramp(.22f,.58f,Wind))*Ramp(.40f,.64f,Moisture+.11f*Wetland);
            // Lantern mats spread across damp pockets of fine soil at the outer
            // fringe and under young crowns. Leave the centre of a glade open.
            mat=0;
            if(highland && Richness>0)
            {
                float edge=Mathf.Max(Fringe,canopy*youth)*(1-glade);
                mat=edge*Ramp(.05f,.45f,Richness)*Ramp(.42f,.62f,fines+.35f*(Moisture-.6f));
            }
            grove=Ramp(.26f,.70f,.46f*lee+.34f*fines+.20f*Region.Woodland);

            // Relative water stress selects the local variety. Compare with
            // the planet's baseline so dry-adapted populations can thrive.
            float baseline=(arid?.51f:.58f)+.22f*Squall.Humidity(World);
            float water=Moisture-baseline+.14f*(Soil-.68f)-.26f*(Wind-.23f);
            water+=.18f*(Region.Marsh-Region.Heath)+.08f*Region.Woodland;
            water-=.23f*Zone.Heat+.17f*Zone.Frost;
            // Metre-scale bands of water retained between Lumen's hummocks.
            if(World==2) water=Moisture-.58f+.42f*(Noise(p*.20f)-.5f);
            Variety=water<-.06f?1:water>.07f?2:0;
            lichen=0;
            if(World==2 && Bedrock>.53f && Clearance>1.5f && Up>.53f && Elevation<95 &&
                Wind<.94f && Grass<.18f && Sand==0 && barren==0 && Zone.Celsius<18)
            {
                // Fragments lodge in joints in bedrock. Scoured earth may look
                // equally bare but moves under the first spring runoff.
                float bedrock=Ramp(.53f,.82f,Bedrock)*(.55f+.45f*Cracks)*(1-Ramp(.73f,.94f,Wind));
                lichen=bedrock*Raintripe.Range(Zone.Celsius,normal,p);
            }
        }

        // A damp crack supports one cap. More fruiting bodies need a wide
        // seam with enough trapped sediment, persistent moisture and shelter.
        public int ColonySize
        {
            get
            {
                if(!Suitable(4)) return 0;
                float pocket=Mathf.Min(Cracks,3.6f*(1-Rock)+1.35f*Soil);
                float water=Mathf.InverseLerp(arid?.44f:.54f,arid?.62f:.76f,Moisture);
                float capacity=pocket*water*(1-.8f*Wind)*PlantLine.Hold(4,warmth);
                return capacity>.72f?3:capacity>.55f?2:capacity>0?1:0;
            }
        }

        internal static bool Rootable(Vector4 cover) => cover.x>.52f && cover.y<.65f && cover.w>.36f;

        public bool Suitable(int species)
        {
            bool slope=species is >=0 and <=2 && SlopeBands(World);
            if(!((species==3 ? foothold : Clearance)>.10f && Up>.53f && (slope || Elevation<95))) return false;
            if(World==2 && species==0) return Wickwood.Density(in this)>0;
            if(World==2 && species==1) return Stovecushion.Density(in this)>0;
            if(World==2) return species==3 && Grass>.19f || species==2 && lichen>0;
            if(species<4 && Zone.Frost>.6f && Highland(World)) return false;
            return species switch
            {
                0 => Up>.92f && (slope ? PlantLine.Hold(0,warmth)>0 : Elevation<49) && Clearance>.40f && Wind<.47f &&
                    Rootable(Cover) && Moisture>(arid?.40f:.53f),
                1 => Up>.82f && Soil>.36f && Rock<.59f && Wind<.65f &&
                    Moisture>(arid?.26f:.47f) && Clearance>.24f && (slope ? PlantLine.Hold(1,warmth)>0 : Elevation<65),
                2 => Up>.73f && Soil>.20f && Rock<.80f && Wind<.82f &&
                    Moisture>(arid?.18f:.41f) && Clearance>.14f,
                3 => Grass>.19f,
                4 => Rock>.52f && Cracks>.51f && Moisture>(arid?.44f:.54f) && Wind<.65f,
                _ => false
            };
        }
    }
}
