using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed class Squall
    {
        public FrontReading Conditions { get; private set; }
        public Vector3 Wind => Conditions.Wind;
        public Vector3 SurfaceWind => Conditions.SurfaceWind;
        public Vector3 Drift { get; private set; }
        public float Density => Conditions.Density;
        // Normalized immersion and liquid water for the listener.
        public float CloudDepth => Conditions.CloudDepth;
        public float Rain => Conditions.Rain * (1 - Frozen);
        internal float Frozen { get; set; }
        public float Storm => Conditions.Storm;
        public OchreStorms.Reading Hazard => Conditions.Hazard;
        public float PressureSeverity => Hazard.Severity(Storm);
        public float Coverage => Conditions.Coverage;
        public float CloudBase => Conditions.CloudBase;
        public float CloudTop => Conditions.CloudTop;
        public float LowestCloud => Conditions.LowestCloud;
        public float Visibility => Conditions.Visibility;
        public float Severity => Conditions.Severity;
        public float Flash { get; private set; }
        public int Lightning { get; private set; }
        public Vector3 Discharge { get; private set; }
        public float DischargeStrength { get; private set; }
        double elapsed;

        // Start on the same advected weather field as the chart and orbit view.
        // Jumping the weather clock must not integrate hours of local gusts.
        internal void StartAt(bool storm, double latitude = 0, double longitude = 0)
        {
            var point = Point(latitude, longitude);
            Seek(Departure(storm, point, SolarSystem.Surface(World, latitude, longitude, 0, BinarySystem.Time)), 0, point);
        }

        public void Seek(float seconds, float altitude, Vector3 location)
        {
            elapsed = float.IsFinite(seconds) ? Mathf.Max(0, seconds) : 0;
            Drift=Vector3.zero;
            Lightning=0;
            DischargeStrength=0;
            Tick(0,altitude,location);
        }

        internal static Vector3 LightColumn(int world, Vector3 origin, SolarLight star, float altitude, float bottom, float top)
        {
            var normal = origin / (float)RadiusOf(world) + Vector3.up;
            float elevation = star.Direction.y;
            float path = Mathf.Max(0, Mathf.Lerp(bottom, top, .26f) - altitude) / Mathf.Max(.14f, elevation);
            return origin + (star.PlanetDirection - elevation * normal) * path;
        }

        // Pick a real passing front or sunlit gap at this landing site. Jump
        // between distant weather systems before searching neighbouring cells.
        // Retain the longest match if a very dry seed cannot sustain a storm.
        static int Departure(bool storm, Vector3 point, SolarLight sun)
        {
            int preferred = storm ? 0 : 62440;
            int duration = storm ? 60 : 180;
            int best = preferred, longest = 0;
            // A golden-ratio stride across the day avoids testing nearly
            // identical weather repeatedly when a pressure front stalls.
            const int day = 86400, stride = 53399;
            for (int i = 0; i < 2048; i++)
            {
                int start = (preferred + i * stride) % day;
                int t = 0;
                for (; t <= duration; t += 2)
                {
                    var air = Sample(point, start + t, out float cover);
                    if (storm)
                    {
                        if (air.Rain < .34f || (t == 0 && air.Rain < .56f)) break;
                    }
                    else
                    {
                        if (cover > .42f || air.Storm > .42f) break;
                        if (t % 30 != 0) continue;
                        var beam = LightColumn(World, point, sun, 0, air.CloudBase, air.CloudTop);
                        Sample(beam, start + t, out float shade);
                        if (shade > .45f) break;
                    }
                }
                if (t > duration) return start;
                if (t > longest) { best = start; longest = t; }
            }
            return best;
        }

        // Reserve separate hash channels for atmospheric composition, prevailing
        // circulation and pressure. Changing a world's seed changes its climate.
        static float Channel(int world, int x, int z) => SiteSeed(world, x, z) * (1f / 4294967296f);
        static float Fade(float from, float to, float v)
        {
            float t = Mathf.InverseLerp(from, to, v);
            return t * t * (3 - 2 * t);
        }
        public static float Humidity(int world) => Channel(world, 0, -1);
        public static float Aerosol(int world) => Fade(.08f, .96f, Channel(world, 7, 2));
        static float Column(int world) => Mathf.Lerp(.72f, 1, Fade(.06f, .84f, Channel(world, 2, -2)));
        // Without air this is only where local flight hands over to an orbit.
        public static float TopFor(int world) => HasAir(world) ? 75000 * Column(world) : Shape(world).Ceiling;
        public static float AtmosphereTop => TopFor(World);

        // Normalized to Vesper's sea-level density. The last two scale heights
        // taper into vacuum, where air resistance and exterior sound must vanish.
        public static float DensityAt(float altitude) => DensityFor(World, altitude);

        internal static float DensityFor(int world, float altitude)
        {
            if (!HasAir(world)) return 0;
            float column = Column(world);
            float h = Mathf.Max(0, altitude) / column;
            if (h >= 75000) return 0;
            return column * Mathf.Exp(-h / 9600) * (1 - Fade(54500, 75000, h));
        }

        // Drops fall at the speed where the air holds up their weight.
        internal static float RainSpeed => 15 * Mathf.Sqrt(Orbit.GravityAt(0) / (1.8f * Mathf.Max(.1f, DensityAt(0))));

        internal static Vector3 Flow(int world)
        {
            var trade = Trade(world);
            return new Vector3(trade.x, 0, trade.y) * (9 + 9 * Humidity(world));
        }

        // Sample has no instrument height. Use the same 10 m reference as WetChecks
        // uses for SurfaceWind in bulk transfer. Pass Sample/Forecast.Wind including
        // gusts and veer. Applying the neutral mean profile to each gust estimates
        // shelter but does not resolve turbulence between individual stems.
        internal static Vector3 NearGroundWind(Vector3 surfaceWind, float metres, bool grass)
        {
            // Smooth bare soil as in WetChecks, low end of doi:10.1111/pce.12488.
            const float soil = .001f, reference = 10;
            if (!(metres > soil)) return Vector3.zero;

            // Stull, Practical Meteorology 17.53. Friction velocity cancels in the ratio.
            if (!grass) return surfaceWind * (Mathf.Log(metres / soil) / Mathf.Log(reference / soil));

            // FAO Irrigation and Drainage Paper 56, Box 4, short reference grass.
            const float h = .12f, displacement = 2 * h / 3, roughness = .123f * h;
            float ratio = Mathf.Log((Mathf.Max(metres, h) - displacement) / roughness)
                        / Mathf.Log((reference - displacement) / roughness);
            if (metres < h)
            {
                // Campbell & Norman, An Introduction to Environmental Biophysics,
                // ch. 5, Table 5.2. Use wheat as a dense grass analogue. Match the
                // exponential to a soil log profile in the bottom tenth.
                const float baseHeight = .1f * h;
                ratio *= Mathf.Exp(2.5f * (Mathf.Max(metres, baseHeight) / h - 1));
                if (metres < baseHeight)
                    ratio *= Mathf.Log(metres / soil) / Mathf.Log(baseHeight / soil);
            }
            return surfaceWind * ratio;
        }

        // The same advected volume is sampled under the ship, at a requested
        // approach point, from orbit and on the destination disc during warp.
        static Vector3 DomainOffset(int world, Vector3 flow, float seconds)
        {
            var origin = new Vector3(Channel(world, 0, 1), Channel(world, 1, 1), Channel(world, 2, 1));
            return origin * 674000 - flow * seconds;
        }

        internal Vector4 Domain(int world)
        {
            var p = DomainOffset(world, Flow(world), Seconds);
            return new Vector4(p.x, p.y, p.z, Humidity(world));
        }

        // Convective cells cross the parent front under wind shear. Send the
        // same displacement in the fine noise's rotated coordinates to the GPU.
        static Vector3 BankShift(Vector3 flow, float seconds)
        {
            Vector3 shear = .11f * flow + .13f * Vector3.Cross(Vector3.up, flow);
            return RotateBand(RotateBand(shear)) * (-.00185f * seconds);
        }

        internal Vector3 BankShift(int world) => BankShift(Flow(world), Seconds);
        public float Seconds => (float)elapsed;
        // Waves are a function of place and weather time. Loading the same
        // save, or arriving late, finds the same sea.
        internal double SeaTime => elapsed;

        // A pair of migrating pressure centres on opposite hemispheres bends
        // the fronts into spiral bands. Their bearing and extent are seeded.
        internal static Vector4 Gyre(int world, float seconds)
        {
            float latitude = .24f + .35f * Channel(world, 0, 2);
            float longitude = 2 * Mathf.PI * Channel(world, 8, 2) + seconds * .000006f;
            float c = Mathf.Cos(latitude);
            return new Vector4(Mathf.Sin(latitude), c * Mathf.Cos(longitude), c * Mathf.Sin(longitude),
                .23f + .11f * Humidity(world));
        }

        public (Vector3 Wind, float Storm, float Rain, float CloudBase, float CloudTop)
            Forecast(double latitude, double longitude, float secondsAhead = 0) =>
            Sample(Point(latitude, longitude), (float)(elapsed + secondsAhead), out _);

        // A point forecast samples the same clock, wind shear and optical
        // depth as a live observer, without switching the active terrain.
        public FrontReading Front(double latitude, double longitude, float secondsAhead = 0, float altitude = 0) =>
            FrontOn(World, latitude, longitude, secondsAhead, altitude);

        public FrontReading FrontOn(int world, double latitude, double longitude, float secondsAhead = 0, float altitude = 0) =>
            new(world, PointOn(world, latitude, longitude), (float)(elapsed + secondsAhead), altitude);

        public readonly struct FrontReading
        {
            public readonly Vector3 Wind, SurfaceWind;
            public readonly float Rain, Storm, Coverage, CloudBase, CloudTop, Density;
            public readonly float Severity, Visibility, Downburst;
            public readonly OchreStorms.Reading Hazard;
            internal readonly float extinction, SnowCover;
            public readonly float CloudDepth;
            public readonly float Heap; // how deep inside one of the low clouds

            // What a pilot meets first on the way up.
            public float LowestCloud => heaped ? Heaps.Foot : CloudBase;
            readonly bool heaped;

            public string Warning => Hazard.Tornado >= .18f ? "TORNADO" :
                Hazard.Hurricane >= .38f ? "HURRICANE" : Hazard.Eye > .5f ? "CYCLONE EYE" :
                Hazard.Acid > .02f ? "ACID RAIN" : Downburst >= .68f ? "DOWNBURST" :
                Severity >= .35f ? "SQUALL" : Visibility < 150 ? "LOW VISIBILITY" : "";

            internal FrontReading(int world, Vector3 point, float seconds, float altitude, bool natural = false)
            {
                if (!HasAir(world))
                {
                    this = default;
                    CloudBase = 2000;
                    CloudTop = 3000;
                    Visibility = float.PositiveInfinity;
                    return;
                }
                altitude = Mathf.Max(0, altitude);
                var surface = Sample(world, point, seconds, out float coverage, out var field, out float burst, out SnowCover, natural: natural);
                Storm = surface.Storm;
                Coverage = coverage;
                SurfaceWind = surface.Wind;
                CloudBase = surface.CloudBase;
                CloudTop = surface.CloudTop;
                Density = DensityFor(world, altitude);
                // A shower grows a low head from its existing footprint. Keep the
                // ground climate intact and taper water inside that head, below its skin.
                float wet = world == 0 ? Mathf.Sqrt(surface.Rain) : 0;
                // Match HeapColumn as isolated wet cores rise above the fair heaps.
                float tower = (1 - Fade(.72f, .96f, Storm)) * Fade(.08f, .48f, surface.Rain);
                float depth = Mathf.Lerp(1100 + 1250 * wet, 2350, tower);
                float rise = altitude - Heaps.Foot;
                Rain = surface.Rain * (world == 0 ? 1 - Fade(.48f * depth, .80f * depth, rise)
                    : 1 - Fade(CloudBase, CloudBase + 540, altitude));
                Hazard = world == OchreStorms.World
                    ? field.AtHeight(altitude, CloudBase, CloudTop, Rain, Storm) : default;
                float shear = Fade(CloudBase, CloudTop, altitude);
                var flow = field.reach > 0 && altitude > .65f * CloudBase
                    ? SurfaceWind - field.Wind + Hazard.Wind : SurfaceWind;
                // A downburst spreads horizontally at the ground. Keep the
                // downdraft clear of liftoff and diminish it above the bank.
                Downburst = burst * (1 - shear);
                flow.y -= 12 * Downburst * Fade(8, 85, altitude);
                Wind = flow * ((1 + .45f * shear) * Density / Column(world));
                float gale = Fade(18, 42, Wind.magnitude);
                Severity = Mathf.Max(Mathf.Max(Downburst, gale), Mathf.Max(Hazard.Tornado, Hazard.Hurricane));

                // The marine shaders use exp(-(distance * extinction)^2).
                // Report the distance where a dark silhouette has 2% contrast.
                float spray = .00016f + .00019f * Aerosol(world) + .0014f * Storm * Storm + .011f * Rain;
                float aerosol = (world == 0 ? .000011f : .000023f) * (1 - Fade(3500, 12000, altitude));
                // A chilled rain shaft becomes briefly opaque as the cold
                // pool arrives. Between shafts distant coastlines reappear.
                float veil = Rain * (.049f * Severity + .065f * Fade(.80f,.99f,Downburst))
                    + .072f * Hazard.Tornado;
                float cloud = Coverage * Fade(CloudBase - 180, CloudBase + 60, altitude) *
                    (1 - Fade(CloudTop - 220, CloudTop + 100, altitude));
                Heap = world == 0 && altitude > Heaps.Foot && altitude < Heaps.Lid
                    ? HeapAt(point, seconds, altitude, Storm) : 0;
                if (wet > 0)
                {
                    float head = Fade(0, .20f, wet) * Fade(0, 60, rise) * (1 - Fade(.7f * depth, depth, rise));
                    Heap = Mathf.Max(Heap, head);
                }
                CloudDepth = Mathf.Max(Heap, cloud);
                heaped = world == 0 && (wet > .1f || HeapsNear(point, seconds, Storm));
                extinction = Density * (aerosol + spray / (1 + altitude / 26 + altitude * altitude / 2600)
                    + veil + cloud * (.003f + .012f * Storm) + .0118f * Heap);
                Visibility = extinction > 0 ? 1.9778835f / extinction : float.PositiveInfinity;
            }
        }

        static bool HeapsNear(Vector3 surface, float seconds, float storm) =>
            Heaps.Share(surface + DomainOffset(0, Flow(0), seconds), storm, 1) > .1f;

        static float HeapAt(Vector3 surface, float seconds, float altitude, float storm)
        {
            var layer = surface + DomainOffset(0, Flow(0), seconds);
            float share = Heaps.Share(layer, storm, WeatherDebug.On(0, seconds)?.Open(surface) ?? 1);
            return share > 0 ? Heaps.Within(layer, surface / (float)RadiusOf(0) + Vector3.up, altitude, share) : 0;
        }

        // The part of the sunlight that the low heaps take on its way to a point,
        // counted as CloudShade does. The deck above them is in Coverage.
        internal float HeapShade(Vector3 origin, SolarLight star, float altitude)
        {
            float slope = star.Direction.y;
            if (World != 0 || slope < .03f || altitude >= Heaps.Lid) return 0;
            float foot = Mathf.Max(altitude, Heaps.Foot), stride = (Heaps.Lid - foot) / 8, depth = 0;
            for (int i = 0; i < 8; i++)
            {
                float y = foot + stride * (i + .5f);
                var column = origin + (star.PlanetDirection - slope * (origin / (float)Radius + Vector3.up)) * ((y - altitude) / slope);
                depth += .027f * stride / slope * HeapAt(column, Seconds, y, Storm);
            }
            return 1 - Mathf.Exp(-.30f * depth);
        }

        public float CoverageAt(Vector3 surfacePoint, float secondsAhead = 0)
        {
            Sample(surfacePoint, (float)(elapsed + secondsAhead), out float coverage);
            return coverage;
        }

        // Cloud over one point of any world at any time, for homes nobody is near.
        internal static float CoverOn(int world, Vector3 surfacePoint, float seconds)
        {
            Sample(world, surfacePoint, seconds, out float coverage, out _, out _, out _);
            return coverage;
        }

        // What comes down on a place, for the snow on the ground. It can be asked from any
        // thread and leaves out the tropical storms, which bring none.
        internal static (float rain,float storm,float cover,Vector3 wind) Falls(int world,Vector3 surfacePoint,float seconds)
        {
            var air=Sample(world,surfacePoint,seconds,out _,out _,out _,out float cover,false);
            return (air.Rain,air.Storm,cover,air.Wind);
        }

        // Asks the world the player is on. FrontOn answers for all of them.
        internal static OchreStorms.Reading SurfaceHazard(Vector3 location, float seconds)
        {
            var local = Sample(World, location, seconds, out _, out var field, out _, out _);
            return field.AtHeight(0, local.CloudBase, local.CloudTop, local.Rain, local.Storm);
        }

        internal const float VesperLift = 4150, VesperDrying = .16f, ShowerStart = .48f, ShowerFull = .70f;

        // BankCover in CloudBanks.hlsl samples this same advected column.
        // The storm sets the regional humidity. Passing cells can leave
        // breaks in a front and carry showers across otherwise dry ground.
        static float BankCover(int world, Vector3 layer, float storm, Vector3 shift, out float mass)
        {
            Vector3 p = RotateBand(layer);
            mass = .65f * Noise(p * .00066f) + .35f * Noise(RotateBand(p) * .00185f + shift);
            float wet = mass + .46f * (storm - .5f);
            return Fade(.36f, .66f, world == 0 ? wet - VesperDrying : wet);
        }

        // Keep the regional front and cloud boundaries in sync with Horizon.shader.
        // Sampling the sphere rather than flat latitude/longitude prevents a seam.
        internal static (Vector3 Wind, float Storm, float Rain, float CloudBase, float CloudTop)
            Sample(Vector3 location, float seconds, out float coverage) =>
            Sample(World, location, seconds, out coverage, out _, out _, out _);

        static (Vector3 Wind, float Storm, float Rain, float CloudBase, float CloudTop)
            Sample(int world, Vector3 location, float seconds, out float coverage,
                out OchreStorms.Reading field, out float burst, out float snowCover, bool cyclones = true, bool natural = false)
        {
            if (!HasAir(world))
            {
                snowCover = coverage = burst = 0;
                field = default;
                return (Vector3.zero, 0, 0, 2000, 3000);
            }
            float humidity = Humidity(world);
            var gyre = Gyre(world, seconds);
            float radiusOf = (float)RadiusOf(world);
            var up = location / radiusOf + Vector3.up;
            Vector3 pole = gyre;
            var plane = up - pole * Vector3.Dot(pole, up);
            var prevailing = Flow(world);
            var undisturbed = location + DomainOffset(world, prevailing, seconds);
            float shear = Noise(undisturbed * .0000052f) - .5f;
            float radius = plane.magnitude / gyre.w * (1 + .32f * shear);
            float spin = 1 - Fade(0, 1, radius);
            var tangent = Vector3.Cross(pole, plane);
            float twist = 4.35f * spin * spin;
            Vector3 shift = (plane * (Mathf.Cos(twist) - 1) + tangent * Mathf.Sin(twist)) * radiusOf;
            var (round, arm) = Synoptic.Around(world, up, undisturbed, seconds);
            Vector3 p = undisturbed + shift + round * radiusOf;
            Vector3 sector = RotateBand(p);
            float pressure = Noise(Vector3.Scale(sector, new Vector3(.0000014f,.0000042f,.0000018f)) + Vector3.right * 2);
            float band = Noise(RotateBand(sector) * .000011f + Vector3.one * (pressure * 1.62f));
            // Small cells form locally instead of stretching into rings at
            // the boundary between the moving storm and the prevailing flow.
            float cell = Noise(undisturbed * .00022f + Vector3.one * (band * .81f));
            float moisture = .52f * pressure + .29f * band + .19f * cell + .24f * humidity + arm + Synoptic.Weave(world, p, band, location);
            float eyewall = .31f * (1 - Fade(.08f, .36f, radius)) - .74f * (1 - Fade(.012f, .052f, radius));
            float storm = Fade(.51f, .86f, moisture + eyewall);
            var north = new Vector3(0, -up.z, up.y);
            north = north.sqrMagnitude > 1e-10f ? north.normalized : Vector3.forward;
            field = cyclones && world == OchreStorms.World ? OchreStorms.Field(up, north, seconds, natural) : default;
            if (field.reach > 0)
                storm = Mathf.Lerp(Mathf.Max(storm,field.band), .025f, field.Eye);
            var test=natural ? null : WeatherDebug.On(world,seconds);
            float blend=test?.Blend(location,ref storm)??0;
            coverage = BankCover(world, undisturbed, storm, BankShift(prevailing, seconds), out float mass);
            if (field.reach > 0)
                coverage = (1 - field.Eye) * Mathf.Max(coverage, .98f * Fade(.16f, .71f, field.band));
            float bottom = 2040 - 660 * humidity - 845 * storm;
            // Leave room for ridge crossings even under the wettest banks.
            if (world == 0) bottom += VesperLift;
            float top = bottom + 860 + storm * (710 + 970 * humidity);
            float gust = Noise(RotateBand(undisturbed) * .0038f + Vector3.up * (.16f * seconds));
            float veer = Noise(undisturbed * .0011f + Vector3.right * (.045f * seconds));
            float angle = (veer - .5f) * 1.84f + (band - .5f) * .86f;
            // Resolve the planetary wind along the ship's tangent axes. Storm
            // winds circulate around the eye rather than crossing straight through.
            var air = prevailing - tangent.normalized * (spin * 23 * Fade(0, .08f, radius));
            var flow = new Vector3(Vector3.Dot(air, Vector3.Cross(up, north)), 0, Vector3.Dot(air, north));
            float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
            var wind = new Vector3(flow.x * cos + flow.z * sin, 0, flow.z * cos - flow.x * sin);
            wind *= .25f + .54f * storm + .48f * gust;
            if (field.reach > 0) wind = wind * (1 - .96f * field.reach) + field.Wind;
            test?.Apply(blend,ref coverage,ref gust,ref wind);
            float rain = Fade(.60f, .84f, coverage) * Fade(.20f, .80f, storm + .38f * (veer - .5f))
                       * (.56f + .44f * gust);
            // On Vesper a wet cell only pours where the cloud above it is thick.
            // A placed front takes over smoothly at its existing boundary.
            if (world == 0)
            {
                float shower = Fade(.43f, .71f, cell) * Fade(ShowerStart, ShowerFull, mass);
                rain *= Mathf.Lerp(shower, 1, blend);
            }
            // Wet cells carry a descending cold pool. The advancing edge
            // accelerates outflow and veers across the prevailing wind. Leave
            // the eye and vortex winds to their resolved circulation model.
            burst = Fade(.45f, .86f, storm) * Fade(.55f, .94f, coverage)
                * (.48f + .52f * Fade(.24f, .78f, gust)) * (1 - field.reach);
            if (burst > 0)
            {
                var heading = wind.normalized;
                var flank = new Vector3(-heading.z, 0, heading.x);
                wind += burst * ((10 + 10 * gust) * heading + 22 * (veer - .5f) * flank);
            }
            // Keep the original moisture for drifting flakes and settled snow.
            // Only erode Lumen's thin edges, below the downburst and rain thresholds.
            // Match BankMoisture in CloudBanks.hlsl.
            snowCover = coverage;
            if (world == 2 && storm < .9f && blend < 1)
            {
                float wet = mass + .46f * (storm - .5f);
                float gap = .11f * (1 - Fade(.41f, .52f, wet)) * (1 - Fade(.65f, .9f, storm));
                coverage = Mathf.Lerp(Fade(.36f, .66f, wet - gap), coverage, blend);
            }
            return (wind, storm, rain, bottom, top);
        }

        // Match Horizon's PlanetVector at the walking eye. A separate sample
        // lets the listener cross a shower without changing forces on the hull.
        internal Vector3 Observe(Squall ship, Vector3 origin, double longitude, float altitude, Vector3 offset)
        {
            var up = origin / (float)Radius + Vector3.up;
            var north = new Vector3(0, (float)-System.Math.Sin(longitude), (float)System.Math.Cos(longitude));
            var tangent = Vector3.Cross(up, north) * offset.x + north * offset.z;
            var column = origin + tangent - up * (tangent.sqrMagnitude / (2 * (float)Radius));
            elapsed = ship.elapsed;
            Tick(0, altitude, column);
            // Boarding must not jump the foliage phase or replay old thunder.
            Drift = ship.Drift;
            Lightning = ship.Lightning;
            Discharge = ship.Discharge - offset;
            DischargeStrength = ship.DischargeStrength;
            return column;
        }

        // Take the session's time as given. It is already smooth, so there is
        // nothing to filter. After a suspension, resample instead of
        // integrating a gust that nobody felt.
        public void Follow(double seconds, float altitude, Vector3 location)
        {
            double step = seconds - elapsed;
            if (!(step >= 0 && step <= .75))
            {
                Seek((float)seconds, altitude, location);
                return;
            }
            Tick((float)step, altitude, location);
            elapsed = seconds;
        }

        public void Tick(float dt, float altitude, Vector3 location)
        {
            elapsed += dt;
            Conditions = new FrontReading(World, location, Seconds, altitude);
            Drift += SurfaceWind * dt;

            // Each time interval gets a different discharge instant. Clear
            // columns skip it and the sheet flash fades above the cloud top.
            int slot = (int)(elapsed / 13);
            float age = (float)(elapsed - slot * 13d) - 1 - 10 * Channel(World, slot, -5);
            float pulse = age < 0 ? 0 : Mathf.Exp(-age * 8) + .55f * Mathf.Exp(-Mathf.Abs(age - .22f) * 22);
            float strength = Coverage * Fade(.49f, .88f, Storm) * (1 - Fade(CloudTop - 650, CloudTop + 1350, altitude));
            Flash = pulse * strength;
            // Both pulses illuminate the same cloud. Cross its discharge time
            // once, even if a frame spans the first pulse.
            if (age >= 0 && age < dt && strength > .035f)
            {
                float range = 325 + 2250 * Channel(World, slot, -6);
                float azimuth = 2 * Mathf.PI * Channel(World, slot, -7);
                Discharge = new(range * Mathf.Sin(azimuth), CloudBase - altitude, range * Mathf.Cos(azimuth));
                DischargeStrength = strength;
                Lightning++;
            }
        }
    }
}
