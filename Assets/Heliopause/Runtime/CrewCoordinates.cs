using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static class CrewCoordinates
    {
        const float ViewRange = 2000, Farthest = 60000;

        public static LandingSite Landing(uint seed, int slot) => LandingSite.ForCrew(seed, slot);

        public static float Distance(in CrewFrame a, in CrewFrame b) =>
            Translate(a, b, out var delta, out _) ? delta.magnitude : float.PositiveInfinity;

        // A frame's attitude takes its deck into the east/up/north axes at
        // that ship. Unity renders the local deck at the origin, unrotated.
        public static bool Relative(in CrewFrame local, in CrewFrame remote,
            out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!Translate(local, remote, out var delta, out var basis) ||
                delta.sqrMagnitude >= ViewRange * ViewRange ||
                !Valid(local.Rotation) || !Valid(remote.Rotation)) return false;

            var q = local.Rotation.normalized;
            var inverse = new Quaternion(-q.x, -q.y, -q.z, q.w);
            position = inverse * delta;
            rotation = (inverse * basis * remote.Rotation.normalized).normalized;
            return true;
        }

        // The same frame, looking at something that stands on the ground. Whoever
        // walks far from their ship is still beside someone, so callers limit
        // the range from the eye.
        public static bool Relative(in CrewFrame local, in Place spot, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (local.World != spot.World || !Valid(local) || !Valid(local.Rotation) ||
                !Translate(Place.Of(local), spot, out var delta, out var basis)) return false;
            // Lift the spot off the curve and onto the flat ground this
            // machine draws. Beyond a sixth of the way round there is none.
            double climb = spot.Level - local.Altitude;
            double level = 1 - (climb - delta.y) / (OceanWorld.RadiusOf(spot.World) + spot.Level);
            if (level < .5) return false;
            delta = new Vector3((float)(delta.x / level), (float)climb, (float)(delta.z / level));
            var q = local.Rotation.normalized;
            var inverse = new Quaternion(-q.x, -q.y, -q.z, q.w);
            position = inverse * delta;
            rotation = (inverse * basis).normalized;
            return true;
        }

        // A ship as it is drawn. The ground here is laid out flat around the
        // local ship, and so is whatever stands on it or flies over it. Someone
        // may have gone far from their own ship, and a friend who comes to pick
        // them up has to be there, so callers limit the range from the eye.
        internal static bool Drawn(in CrewFrame local, in CrewFrame remote, out Vector3 position, out Quaternion rotation)
        {
            if (local.Orbit || remote.Orbit) return Relative(local, remote, out position, out rotation);
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!Valid(remote) || !Valid(remote.Rotation) || Distance(local, remote) > Farthest ||
                !Relative(local, Place.Of(remote), out position, out rotation)) return false;
            rotation = (rotation * remote.Rotation.normalized).normalized;
            return true;
        }

        // The same for something that left that ship, in the ship's own metres.
        // Both grounds are flat, but they only touch at one end. So move the
        // ship's axes until they are right where the thing is.
        internal static void Lay(in CrewFrame local, in CrewFrame ship, Vector3 metres, ref Vector3 position, ref Quaternion rotation)
        {
            if (!ship.Landed || !Relative(local, Place.Of(ship).Tread(ship.Rotation * metres), out var at, out var turn)) return;
            rotation = (turn * ship.Rotation.normalized).normalized;
            position = at - rotation * metres;
        }

        static bool Translate(in CrewFrame local, in CrewFrame remote, out Vector3 delta, out Quaternion basis)
        {
            delta = Vector3.zero;
            basis = Quaternion.identity;
            return local.World == remote.World && (uint)local.World < OceanWorld.WorldCount &&
                Valid(local) && Valid(remote) && Translate(Place.Of(local), Place.Of(remote), out delta, out basis);
        }

        // Length of a step north, as a share of the same step at the equator.
        // Near the ground every machine lays its terrain out in the plain east
        // and north metres of OceanWorld, where the lines of longitude never
        // close in. A friend placed on the sphere would stand on another hill.
        // Higher up ships fly round the sphere.
        internal static double Girth(int world, double latitude, double level)
        {
            double Low = OceanWorld.Shape(world).Contact, High = Low + OceanWorld.LocalRange - OceanWorld.ContactHeight;
            return 1 + Math.Clamp((level - Low) / (High - Low), 0, 1) * (Math.Cos(latitude) - 1);
        }

        internal static bool Translate(in Place local, in Place remote, out Vector3 delta, out Quaternion basis)
        {
            delta = Vector3.zero;
            basis = Quaternion.identity;
            if (local.World != remote.World) return false;

            // Retain the small height difference and curvature term separately.
            // Subtracting planet-sized floats loses contact-scale displacement.
            double latitude = remote.Latitude - local.Latitude;
            double longitude = Math.IEEERemainder(remote.Longitude - local.Longitude, 2 * Math.PI);
            double sl = Math.Sin(.5 * latitude), cl = Math.Cos(.5 * latitude);
            double so = Math.Sin(.5 * longitude), co = Math.Cos(.5 * longitude);
            double h = OceanWorld.RadiusOf(local.World) + remote.Level;
            double arc = 2 * Math.Cos(remote.Latitude) * so * so;
            delta = new Vector3(
                (float)(h * (2 * sl * cl + Math.Sin(local.Latitude) * arc)),
                (float)(remote.Level - local.Level - h * (2 * sl * sl + Math.Cos(local.Latitude) * arc)),
                (float)(h * Girth(remote.World, remote.Latitude, remote.Level) * 2 * so * co));
            if (!float.IsFinite(delta.sqrMagnitude)) return false;

            // FlightScenery's tangent basis is Rx(longitude) Rz(-latitude).
            // Form localBasis^-1 * remoteBasis directly in half angles.
            double mean = .5 * (local.Latitude + remote.Latitude);
            basis = new Quaternion((float)(so * Math.Cos(mean)), (float)(so * Math.Sin(mean)),
                (float)(-co * sl), (float)(co * cl));
            return true;
        }

        internal static bool Valid(in CrewFrame frame) =>
            !frame.InTransfer && double.IsFinite(frame.Longitude) &&
            Math.Abs(frame.Latitude) <= .5 * Math.PI && frame.Altitude is >= Place.Floor and <= Place.Ceiling;

        static bool Valid(Quaternion rotation)
        {
            float norm = Quaternion.Dot(rotation, rotation);
            return float.IsFinite(norm) && norm > 1e-8f;
        }
    }

    public readonly partial struct LandingSite
    {
        // Every client surveys the first four places, even if a pilot joins
        // later, and more when a session grows. If the first clearing is too
        // isolated, the host selects the next one without changing the terrain.
        public const int FirstBerths = 4;
        // Where the search for more goes on. Nothing passed over fits later.
        static int range, cell;
        static uint survey;

        // A server keeps every pilot's dock even after they fly away. Survey
        // the first hundred nearby, then the rest of the world population
        // plus spare docks for moved ships and construction. Limit the work
        // on isolated islands before trying another starting point.
        internal static void ReserveServer(int world, uint seed)
        {
            const int nearby = 104, capacity = 316;
            var sites = new LandingSite[capacity];
            LandingSite[] best = null;
            (int range, int cell, uint survey) resume = default;
            for (int i = 0; i < Draws; i++)
            {
                uint key = OceanWorld.SiteSeed(world, unchecked((int)seed), i);
                int x = Axis(key), z = Axis(key >> 16);
                if (NearEdge(x) || NearEdge(z)) continue;
                float h = OceanWorld.IntactHeight(world, x, z, 0);
                if (h < 3 || h > 27 || !Survey(world, x, z, h, out sites[0], out _)) continue;
                if (!OceanWorld.TryLand(world, x + 7.2, z - 4.1, out _, out var ramp) || ramp.y < .965f) continue;
                (range, cell, survey) = (NearRange, 0, key);
                if (SurveyGroup(sites, 1, limit: FirstBerths) != FirstBerths) continue;
                (range, cell) = (3 * NearRange, 0);
                int found = SurveyGroup(sites, FirstBerths, limit: nearby, trials: 2000);
                if (found == nearby)
                {
                    (range, cell) = (6 * NearRange, 0);
                    found = SurveyGroup(sites, nearby, trials: 8000);
                }
                if (found == capacity)
                {
                    Reserve(sites);
                    return;
                }
                if (best != null && found <= best.Length) continue;
                best = sites[..found];
                resume = (range, cell, survey);
            }
            // Even on terrain with no large clearing, retain the best start
            // and let Extend continue beyond the trial budget.
            if (best != null)
            {
                (range, cell, survey) = resume;
                Reserve(best);
                return;
            }
            throw new InvalidOperationException($"No safe crew landing on {OceanWorld.Name(world)} for session {seed}.");
        }

        // A saved flight names the clearing of its host. The search by seed may choose
        // another one today, so it is only for a new flight.
        internal static LandingSite ForCrew(uint seed, int slot, Mooring? saved = null, bool beginning = false, HomeRecord homes = null)
        {
            if ((uint)slot >= FirstBerths) throw new ArgumentOutOfRangeException(nameof(slot));
            var sites = new LandingSite[FirstBerths];
            // The host chooses before CrewHomes restores the ledger. Use the
            // same footprints (including old planet radii) for all four ships.
            var buildings = new List<HomeSite>();
            if (homes is { Present: true, Sites: not null })
                foreach (var record in homes.Sites)
                    if (record.Anchor.World == 0 && HomeRecord.Read(record, 0, out var home) && home.Kept)
                    {
                        home.Survey();
                        buildings.Add(home);
                    }
            foreach (var site in BesideHomes(buildings))
            {
                sites[0] = site;
                (range, cell, survey) = (NearRange, 0, seed);
                if (SurveyGroup(sites, 1, buildings) != sites.Length) continue;
                Reserve(sites);
                return Current = sites[slot];
            }
            if (beginning && CrewBeginning(seed, sites, buildings))
            {
                Reserve(sites);
                return Current = sites[slot];
            }
            bool kept = saved is { } port && Again(port, out sites[0]);
            for (int attempt = 0; attempt < 8; attempt++)
            {
                uint key = attempt == 0 ? seed : OceanWorld.SiteSeed(OceanWorld.World, unchecked((int)seed), -attempt);
                if (!kept) sites[0] = SurveyHome(key);
                if (!sites[0].Valid || BlockedByHome(buildings, sites[0].East, sites[0].North)) continue;
                (range, cell, survey) = (NearRange, 0, key);
                if (SurveyGroup(sites, 1, buildings) != sites.Length) continue;
                Reserve(sites);
                return Current = sites[slot];
            }
            throw new InvalidOperationException($"No safe crew landing on {OceanWorld.Name(OceanWorld.World)} for session {seed}.");
        }

        static bool BlockedByHome(List<HomeSite> buildings, double x, double z)
        {
            if (buildings != null)
                foreach (var home in buildings)
                    if (home.Covers(x, z, 28)) return true;
            return false;
        }

        // Search outwards from the workshop first. Limit full group surveys
        // on isolated ground where one ship fits but three friends cannot.
        static IEnumerable<LandingSite> BesideHomes(List<HomeSite> buildings)
        {
            if (buildings.Count == 0) yield break;
            const int step = OceanWorld.Spacing, extent = NearRange / step * step;
            var offsets = new List<Vector2Int>();
            for (int x = -extent; x <= extent; x += step)
            for (int z = -extent; z <= extent; z += step)
                if (x*x + z*z <= NearRange*NearRange) offsets.Add(new Vector2Int(x, z));
            offsets.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));

            foreach (bool workshop in new[] { true, false })
            foreach (var home in buildings)
            {
                if (home.Has(HomeKind.Furnace) != workshop) continue;
                int east = (int)Math.Round(home.Anchor.East / step) * step;
                int north = (int)Math.Round(home.Anchor.North / step) * step;
                int tried = 0;
                foreach (var offset in offsets)
                {
                    int x = east + offset.x, z = north + offset.y;
                    if (!Place.Valid(0, x, z) || BlockedByHome(buildings, x, z) || !Fits(x, z, out var site)) continue;
                    yield return site;
                    if (++tried == 8) break;
                }
            }
        }

        static bool Again(in Mooring port, out LandingSite site)
        {
            int x = (int)Math.Round(port.East), z = (int)Math.Round(port.North);
            site = default;
            return port.World == OceanWorld.World && Survey(x, z, OceanWorld.Height(x, z), out site, out _);
        }

        // Host. Four more places as near to the first as the ground allows.
        // Ships that have moved in the meantime are the caller's concern.
        internal static bool Extend()
        {
            var sites = new LandingSite[crew.Length + FirstBerths];
            crew.CopyTo(sites, 0);
            int found = crew.Length;
            while (found < sites.Length && range <= FarRange)
            {
                found = SurveyGroup(sites, found);
                if (found < sites.Length) (range, cell) = (range + NearRange, 0);
            }
            if (found == crew.Length) return false;
            Array.Resize(ref sites, found);
            Reserve(sites);
            return true;
        }

        // Guest. The host has chosen them on ground that may have craters by
        // now, so take each as it is.
        internal static void Add(Vector2Int[] more)
        {
            var sites = new LandingSite[crew.Length + more.Length];
            crew.CopyTo(sites, 0);
            for (int i = 0; i < more.Length; i++)
            {
                int world = crew[0].World;
                float h = OceanWorld.IntactHeight(world, more[i].x, more[i].y, 0);
                if (!Survey(world, more[i].x, more[i].y, h, out var site, out _)) site = new LandingSite(world, more[i].x, more[i].y, h, Vector3.up);
                sites[crew.Length + i] = site;
            }
            Reserve(sites);
        }

        const int NearRange = 159, FarRange = 1500;

        // Fills the list from the current ring on and returns how many it has.
        static int SurveyGroup(LandingSite[] sites, int occupied, List<HomeSite> buildings = null,
            int limit = int.MaxValue, int trials = int.MaxValue)
        {
            // Allow a metre for elevation and longitude convergence when
            // testing the grid before taking the more expensive ground survey.
            const int spacing = OceanWorld.Spacing, separation = 41;
            // Everybody can board everybody while there is room for that.
            float boarding = range == NearRange ? CrewParty.BoardingRange - 1 : float.PositiveInfinity;
            int world = sites[0].World, half = range / spacing, side = 2 * half + 1, cells = side * side;
            float Ground(int east, int north) => GroundLedger.Top(world, east, north,
                OceanWorld.IntactHeight(world, east, north, 0) + ImpactField.Sample(world, east, north));
            int first = (int)(OceanWorld.SiteSeed(world, unchecked((int)survey), 29) % cells);
            for (; cell < cells && cell < trials; cell++)
            {
                int i = cell;
                // A stride coprime to the 79x79 square visits each grid point
                // once, with consecutive tests in different parts of the clearing.
                int at = (int)((first + 4019L * i) % cells);
                int dx = (at % side - half) * spacing, dz = (at / side - half) * spacing;
                if (dx * dx + dz * dz > range * range) continue;
                int x = (int)sites[0].East + dx, z = (int)sites[0].North + dz;
                if (NearEdge(x) || NearEdge(z)) continue;
                // By the time a session grows somebody may live here.
                if (occupied >= FirstBerths && Homes.Occupied(world, x, z, 28)) continue;
                bool fits = true;
                for (int j = 0; j < occupied; j++)
                {
                    double a = x - sites[j].East, b = z - sites[j].North;
                    double d2 = a * a + b * b;
                    if (d2 < separation * separation || d2 > boarding * boarding) { fits = false; break; }
                }
                if (!fits || BlockedByHome(buildings, x, z)) continue;
                float h = Ground(x, z);
                if (h < 2 || !Survey(world, x, z, h, out var site, out _)) continue;
                if (Mathf.Abs(site.Deck - sites[0].Deck) > 10) continue;
                if (!OceanWorld.TryLand(world, x+(Kestrel.Active?7.2:5.25), z-(Kestrel.Active?4.1:3.32), out _, out var ramp) || ramp.y < .965f) continue;
                sites[occupied++] = site;
                if (occupied == sites.Length || occupied == limit) { cell++; break; }
            }
            return occupied;
        }
    }
}
