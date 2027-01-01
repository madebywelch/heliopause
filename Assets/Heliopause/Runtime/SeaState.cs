using System;
using UnityEngine;

namespace Heliopause
{
    // A directional spectrum in the planet frame. The renderer, hull and spray
    // all evaluate the same local projection, including near longitude wrap.
    public sealed class SeaState
    {
        // At fixed wavelength the sea speeds up as sqrt(g). Keep the
        // original tuning on other worlds and on the catalogue field.
        internal static float GravityScale => BinarySystem.LocalGravity && OceanWorld.World==0
            ? Orbit.GravityAt(0)/1.8f : 1;
        internal static float WaveRate => Mathf.Sqrt(GravityScale);

        const int Bands = 10;
        // Limit the largest wave to less than the water column. Deep water
        // retains the entire spectrum and its original pitch and roll.
        const float BreakingDepth = 7.5f;
        double eastM, northM;
        readonly Vector3[] bearings = new Vector3[Bands];
        readonly float[] phases = new float[Bands];
        readonly Vector4[] waves = new Vector4[Bands];
        int world = -1;
        uint seed;
        Vector4 offset, surf;
        float gravity;
        float landings; // waves that reach the beach in a second
        public float Mean { get; private set; }
        internal Vector3 SurfaceWind { get; private set; }

        void Generate(int body)
        {
            world = body;
            seed = OceanWorld.Seed(body);
            var random = new System.Random(unchecked((int)seed));
            float Unit() => (float)random.NextDouble();
            float angle = Unit() * 2 * Mathf.PI;
            for (int i = 0; i < Bands; i++)
            {
                // Spread the shorter trains through the wind sea. Long swells
                // cross at oblique angles instead of travelling in parallel.
                float a = angle + (i % 2 == 0 ? 1 : -1) * (.78f + .23f*i) * (.48f + Unit());
                bearings[i] = new Vector3(Mathf.Cos(a),Unit()-.5f,Mathf.Sin(a)).normalized;
                phases[i] = Unit() * 2 * Mathf.PI;
            }
        }

        public void Sample(double east, double north, Squall air, double seconds)
        {
            if (world != OceanWorld.World || seed != OceanWorld.Seed(world)) Generate(OceanWorld.World);
            eastM = east;
            northM = north;
            double lat = east/OceanWorld.Radius, lon = north/OceanWorld.Radius;
            double c = Math.Cos(lat), s = Math.Sin(lat), u = Math.Cos(lon), v = Math.Sin(lon);
            double x = OceanWorld.Radius*s, y = OceanWorld.Radius*(c*u-1), z = OceanWorld.Radius*c*v;
            Mean = OceanWorld.Waterline(east,north);
            offset = new Vector4((float)(east % 100),(float)(north % 100),
                (float)(east % 4000),(float)(north % 4000));
            // A crew member who just arrived from orbit has no history of
            // local gusts. Resolve the sea at the sampled column and time,
            // independent of the observer's altitude, drift or flight path.
            var surface = Squall.Sample(new Vector3((float)x,(float)y,(float)z),(float)seconds,out _);
            SurfaceWind = surface.Wind;
            float storm = surface.Storm;
            float wind = Mathf.Clamp01(SurfaceWind.magnitude / 18);
            // There is no fetch under the continuous sheet on Rime. In openings
            // the hull, boots and thrusters can still move the exposed water.
            float swell = world==PackIce.Rime ? 0 : OceanWorld.Swell(world,storm);
            gravity = Orbit.GravityAt(0);
            float k = .178f, amplitude = 1.02f*swell;
            for (int i = 0; i < Bands; i++)
            {
                var d = bearings[i];
                float kx = (float)(k*(d.x*c-s*(d.y*u+d.z*v)));
                // A ship counts north in metres of longitude, which are shorter
                // on the globe away from the equator. Without that the swell
                // would travel along with every ship that flies north.
                float kz = (float)(k*c*(d.z*u-d.y*v));
                double omega = Math.Sqrt(gravity*k);
                double phase = phases[i] + k*(x*d.x+y*d.y+z*d.z) - omega*seconds;
                float strength = i < 3 ? 1 : .48f + .64f*wind;
                waves[i] = new Vector4(kx,kz,(float)Math.IEEERemainder(phase,2*Math.PI),amplitude*strength);
                amplitude *= .63f;
                k *= 1.414214f;
            }
            // The third train is short enough to form inside a bay and long
            // enough to carry a crest to the beach. Its period sets the surf.
            double beat = Math.Sqrt(gravity*.356)/(2*Math.PI);
            landings = (float)beat;
            // The wind sea is full grown in a fresh gale. A storm piles water
            // against the coast and drives taller breakers up the beach.
            float gale = Smooth(18,48,SurfaceWind.magnitude);
            surf = new Vector4((float)(seconds*beat % 1024),(float)(2*beat/(Slope*Math.Sqrt(gravity))),
                swell*(.50f+.62f*wind)*(1+.55f*gale),world==PackIce.Rime ? 0 : .06f+.30f*swell*(.55f+.62f*wind)*(1+.45f*gale));
        }

        // One value for each corner of a square grid that closes over the
        // 4 km address, drawn again for every wave.
        static float Tide(float x, float z, uint cells, uint wave)
        {
            x = (x+8000)*(cells/4000f);
            z = (z+8000)*(cells/4000f);
            uint i = (uint)x, j = (uint)z;
            float u = x-i, v = z-j;
            u *= u*(3-2*u);
            v *= v*(3-2*v);
            float Corner(uint a, uint b)
            {
                unchecked
                {
                    uint h = a%cells*1597334677u + b%cells*3812015801u + wave*2798796415u;
                    h = (h ^ (h >> 16))*0x7feb352du;
                    h = (h ^ (h >> 15))*0x846ca68bu;
                    return (h ^ (h >> 16))*(1f/4294967296f);
                }
            }
            return Mathf.Lerp(Mathf.Lerp(Corner(i,j),Corner(i+1,j),u),Mathf.Lerp(Corner(i,j+1),Corner(i+1,j+1),u),v);
        }

        // The nearest front of a breaker: metres it has gone past a place, how
        // hard it breaks there, how tall it stands and which way it runs.
        internal struct Front { internal float Behind, Power, Height; internal Vector3 Way; }

        internal bool Breaker(Vector3 point, out Front front)
        {
            front = default;
            double east = eastM+point.x, north = northM+point.z;
            var coast = OceanWorld.Coast(east,north);
            if (coast.x is <= .2f or > 30 || !OceanWorld.TryFloor(east,north,out float ground)) return false;
            float depth = OceanWorld.Waterline(east,north)-OpenOcean.Draft-ground, gain = Mathf.Clamp01(3*coast.y);
            float swell = surf.z*gain;
            if (depth is <= .05f or > 5 || swell < .06f) return false;
            float x = point.x+offset.z, z = point.z+offset.w, run = Mathf.Sqrt(Slope*coast.x+.15f);
            float phase = surf.x+.9f*Tide(x,z,50,1024)+.3f*Tide(x,z,125,1025)+surf.y*(run-.38730f);
            float wave = Mathf.Floor(phase), since = phase-wave;
            if (since > .5f) (since,wave) = (since-1,wave+1);
            const float Step = 4;
            front.Way = new Vector3(OceanWorld.Coast(east-Step,north).x-OceanWorld.Coast(east+Step,north).x,0,
                OceanWorld.Coast(east,north-Step).x-OceanWorld.Coast(east,north+Step).x).normalized;
            front.Behind = since*2*run/(surf.y*Slope);
            swell *= Mathf.Clamp(Mathf.Pow(depth/3,-.25f),.8f,1.5f);
            float limit = .72f*depth, size = Size(x,z,wave);
            front.Power = Smooth(.75f,1.2f,swell*size/limit)*Smooth(.02f,.12f,swell);
            front.Height = swell*limit/Mathf.Sqrt(swell*swell+limit*limit)*size;
            return front.Power > .05f;
        }

        static float Size(float x, float z, float wave) => .45f+.75f*Tide(x,z,100,(uint)wave & 1023);
        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0,1,(x-a)/(b-a));

        // Swell that has felt the bottom. It turns to face the beach, stands
        // up, breaks, runs in as a bore and ends as a sheet that climbs the
        // sand and slides back. ShoreWave in SeaState.hlsl draws the same water.
        const float Slope = .07f;
        float ShoreWave(Vector3 point, float depth, Vector2 coast)
        {
            if (coast.x > 44 || depth > 9 || depth < -3) return 0;
            float gain = Mathf.Clamp01(3*coast.y), reach = surf.w*gain;
            float x = point.x+offset.z, z = point.z+offset.w;
            float arrival = surf.x+.9f*Tide(x,z,50,1024)+.3f*Tide(x,z,125,1025);
            float landed = Mathf.Floor(arrival), beat = arrival-landed;
            float phase = arrival+surf.y*(Mathf.Sqrt(Slope*Mathf.Max(0,coast.x)+.15f)-.38730f);
            float wave = Mathf.Floor(phase), since = phase-wave;
            float swell = surf.z*gain*Mathf.Clamp(Mathf.Pow(Mathf.Max(depth,.05f)/3,-.25f),.8f,1.5f);
            float limit = .72f*Mathf.Max(depth,.001f);
            float inshore = (1-Smooth(26,44,coast.x))*(1-Smooth(5.5f,9,depth));
            float steep = Smooth(.35f,1.1f,swell/limit), front = Mathf.Lerp(.5f,.09f,steep);
            float rise = Mathf.SmoothStep(0,1,(since-1+front)/front), fall = Mathf.Clamp01(1-since/(1-front));
            float back = Mathf.Lerp(.5f-.5f*Mathf.Cos(Mathf.PI*fall),fall*fall,steep);
            float body = swell*limit/Mathf.Sqrt(swell*swell+limit*limit)*inshore;
            float height = body*Mathf.Lerp(Size(x,z,wave),Size(x,z,wave+1),rise)*(Mathf.Max(rise,back)-.36f);
            float climb = Climb(reach,Size(x,z,landed),beat);
            climb = Mathf.Max(-.25f*reach,climb-.07f*Mathf.Max(0,-coast.x-3));
            return height+climb*(1-Smooth(0,.2f+4*reach,depth));
        }

        // The sheet's level at the waterline over one period.
        // A place that stands exactly on a beat can round to a hair before it,
        // and a negative number has no such power.
        static float Climb(float reach,float size,float beat) =>
            reach*(1.25f*size*Mathf.Sin(Mathf.PI*Mathf.Pow(Mathf.Max(beat,1e-5f),.6f))-.25f);

        // How fast the sheet runs up the sand or slides back, in metres a
        // second. It covers as much ground as its level on the slope asks.
        public Vector3 Sheet(Vector3 point)
        {
            double east = eastM+point.x, north = northM+point.z;
            const float Step = 2, Part = .02f;
            float here = OceanWorld.Coast(east,north).x;
            var ashore = new Vector3(here-OceanWorld.Coast(east+Step,north).x,0,here-OceanWorld.Coast(east,north+Step).x);
            if (ashore.sqrMagnitude < .01f) return Vector3.zero;
            float x = point.x+offset.z, z = point.z+offset.w, reach = Reach(east,north);
            float arrival = surf.x+.9f*Tide(x,z,50,1024)+.3f*Tide(x,z,125,1025), landed = Mathf.Floor(arrival);
            float beat = Mathf.Min(arrival-landed,1-Part), size = Size(x,z,landed);
            float pace = (Climb(reach,size,beat+Part)-Climb(reach,size,beat))*landings/(Part*Slope);
            return ashore.normalized*Mathf.Clamp(pace,-2.5f,2.5f);
        }

        // How far the sheets of an ordinary wave climb here.
        internal float Reach(double east,double north) => surf.w*Mathf.Clamp01(3*OceanWorld.Coast(east,north).y);

        // Hull, spray and rendering sample the same collision triangles.
        public float Surface(Vector3 point) => Surface(point, out _);

        public float Surface(Vector3 point, out float depth)
        {
            double east = eastM+point.x, north = northM+point.z;
            if (!OceanWorld.TryFloor(east,north,out float ground))
                ground = OceanWorld.ChartHeight(east,north);
            float standing = OceanWorld.Waterline(east,north);
            depth = standing - OpenOcean.Draft - ground;
#if UNITY_EDITOR
            if (Freshwater.Water(east,north,out _)) return standing;
#endif
            if (depth > 0 && OceanWorld.DryPit(east,north)) { depth = 0; return standing; }
            if (standing > 0) return standing;
            var coast = OceanWorld.Coast(east,north);
            float shore = ShoreWave(point,depth,coast);
            // Over dry sand this is the level of the sheet that washes it.
            if (depth <= 0) return standing+shore;
            float exposure = depth < BreakingDepth ? Mathf.Sin(depth*(Mathf.PI*.5f/BreakingDepth)) : 1;
            float height = 0, fetch = coast.y;
            foreach (var w in waves)
            {
                float s = Mathf.Sin(point.x*w.x + point.z*w.y + w.z);
                // Long waves need a long run of open water.
                height += w.w * Mathf.Sqrt(Mathf.Min(1,fetch)) * (s + .24f*(s*s-.5f));
                fetch *= 1.414214f;
            }
            return standing + Mathf.Max(-depth,height*exposure+shore);
        }

        public void Upload()
        {
            Shader.SetGlobalFloat("_SeaGravity",gravity);
            Shader.SetGlobalVectorArray("_Swell",waves);
            Shader.SetGlobalVector("_SurfDomain",new Vector4(OpenOcean.Draft,Mathf.PI*.5f/BreakingDepth,OceanWorld.Spacing,BreakingDepth));
            Shader.SetGlobalVector("_WaveOffset",offset);
            Shader.SetGlobalVector("_Surf",surf);
        }
    }
}
