using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Long-term conditions attached to the planet. A passing squall bends
    // foliage but cannot change which plants grew here.
    public readonly struct Habitat
    {
        public readonly float Grass, Rock, Cracks, Soil, Moisture, Wind, Elevation, Clearance, Up;
        public readonly BiomeBlend Region;
        public readonly ThermalZone Zone;
        public string BiomeName => BiomeNames.Dominant(Region.Heath,Region.Meadow,Region.Woodland,Region.Marsh,Zone.Frost,Zone.Heat);
        internal float Abundance(int kind) => Niche.Abundance(kind,Region.Heath,Region.Meadow,Region.Woodland,Region.Marsh,Zone.Frost,Zone.Heat);
        internal float Stature(int kind) => PlantStature.Scale(kind,Region.Heath,Region.Meadow,Region.Woodland,Region.Marsh,Zone.Frost,Zone.Heat);
        public int Animal(float sample) => Niche.Animal(Region.Heath,Region.Meadow,Region.Woodland,Region.Marsh,Zone.Frost,Zone.Heat,sample);
        readonly bool arid;
        internal readonly int Variety;
        public Vector4 Cover => new(Grass,Rock,Cracks,Soil);

        static float Ramp(float lo,float hi,float x)
        {
            float t=Mathf.InverseLerp(lo,hi,x);
            return t*t*(3-2*t);
        }

        internal static float Regrowth(double east,double north,int species)
        {
            if (species > 1) return 1;
            return LandingSite.Clear(east, north, species == 0 ? 4.7f : 1.8f) ? 0 : 1;
        }

        internal static float Rainfall(Vector3 point)
        {
            var q=RotateBand(point*.00054f+(Vector3)Domain(World)*.013f);
            float water=.45f*Squall.Humidity(World)+.31f*Noise(q)+.24f*Noise(q*5.73f);
            return Mathf.Clamp01(water-.28f*Mathf.Abs(point.x)/(float)Radius);
        }

        public static Habitat Sample(double east,double north,float height,Vector3 normal) =>
            new(east,north,height,normal);

        Habitat(double east,double north,float height,Vector3 normal)
        {
            arid=Biome(World)==1;
            Elevation=height;
            Clearance=height+OpenOcean.Draft-Waterline(east,north);
            Up=normal.y;
            var p=Point(east/Radius,north/Radius);
            // Seeded spherical coordinates keep ecotones fixed through tile reloads,
            // origin shifts and weather. Match BiomeWeights in Geology.hlsl.
            var domain=Domain(World);
            var q=p*domain.w+(Vector3)domain;
            var region=RotateBand(q);
            float rain=.68f*Noise(region*.00145f)+.32f*Noise(q*.0067f);
            float shelter=.62f*Noise(q*.0027f)+.38f*Noise(region*.011f);
            Region=new BiomeBlend(rain,shelter,height);
            Zone=new ThermalZone(World,p.x/(float)Radius,Noise(region*.00063f),height);
            var bed=Substrate(World,east,north,height,normal);
            float high=Ramp(14,83,height);
            // The upwind face sheds soil. Thin patches expose joints even
            // on level basalt where the surrounding ground carries turf.
            var wind=Squall.Flow(World);
            float facing=-Vector3.Dot(normal,wind)/18;
            Wind=Mathf.Clamp01(.12f+.62f*high+.40f*bed.y+.64f*facing);
            float fines=Noise(p*.133f+(Vector3)Domain(World)*.00091f);
            float scoured=1-Ramp(.18f,.43f,fines-.09f*Wind);
            Rock=Mathf.Max(bed.y,scoured);
            Soil=Mathf.Clamp01(bed.x*(1-.83f*scoured)-.15f*Wind);
            float joint=1-Ramp(.015f,.08f,Mathf.Abs(fines-.265f));
            Cracks=Mathf.Max(bed.z,joint*scoured);
            Moisture=Mathf.Clamp01(.48f*Rainfall(p)+.46f*bed.w+.12f*Cracks+.10f*(1-Wind)-.12f*high);
            float turf=Ramp(.16f,.74f,Soil)*Ramp(arid?.17f:.30f,arid?.54f:.65f,Moisture);
            Grass=turf*(1-Rock)*Ramp(.78f,.96f,Up)*Ramp(.075f,.36f,Clearance)*(1-high);

            // Relative water stress selects the local variety. Compare with
            // the planet's baseline so dry-adapted populations can thrive.
            float baseline=(arid?.51f:.58f)+.22f*Squall.Humidity(World);
            float water=Moisture-baseline+.14f*(Soil-.68f)-.26f*(Wind-.23f);
            water+=.18f*(Region.Marsh-Region.Heath)+.08f*Region.Woodland;
            water-=.23f*Zone.Heat+.17f*Zone.Frost;
            Variety=water<-.06f?1:water>.07f?2:0;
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
                float capacity=pocket*water*(1-.8f*Wind);
                return capacity>.72f?3:capacity>.55f?2:1;
            }
        }

        internal static bool Rootable(Vector4 cover) => cover.x>.52f && cover.y<.65f && cover.w>.36f;

        public bool Suitable(int species)
        {
            if(!(Clearance>.10f && Up>.53f && Elevation<95)) return false;
            return species switch
            {
                0 => Up>.92f && Elevation<49 && Clearance>.40f && Wind<.47f &&
                    Rootable(Cover) && Moisture>(arid?.40f:.53f),
                1 => Up>.82f && Soil>.36f && Rock<.59f && Wind<.65f &&
                    Moisture>(arid?.26f:.47f) && Clearance>.24f && Elevation<65,
                2 => Up>.73f && Soil>.20f && Rock<.80f && Wind<.82f &&
                    Moisture>(arid?.18f:.41f) && Clearance>.14f,
                3 => Grass>.19f,
                4 => Rock>.52f && Cracks>.51f && Moisture>(arid?.44f:.54f) && Wind<.65f,
                _ => false
            };
        }
    }
}
