#if UNITY_EDITOR
using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        internal void CheckPlacement(LandingSite site)
        {
            int x = (int)Math.Floor(site.East / Side), z = (int)Math.Floor(site.North / Side);
            void Load(int i, int j)
            {
                Build(hand, cells[Slot(j) * Width + Slot(i)], i, j);
                hand.Finish();
            }
            void Compare(double east, double north, bool expected)
            {
                bool streamed = OverlapsRock(east, north, 1.5f);
                bool generated = OverlapsRock(World, east, north, 1.5f);
                string result = $"at ({east:R}, {north:R}) streamed={streamed} generated={generated}";
                if (streamed != expected || generated != expected) throw new Exception(result);
                Debug.Log("PASS " + result);
            }

            for (int j = z - 1; j <= z + 1; j++)
            for (int i = x - 1; i <= x + 1; i++) Load(i, j);
            Compare(site.East, site.North, false);
            foreach (var tile in cells)
            {
                if (!tile.Current || !tile.land) continue;
                foreach (var rock in tile.footprint)
                {
                    if (rock.x < 12 || rock.z < 12 || rock.x > Side - 12 || rock.z > Side - 12) continue;
                    double east = tile.x * (double)Side + rock.x, north = tile.z * (double)Side + rock.z;
                    if (IntactHeight(east, north) < 1) continue;
                    Compare(east, north, true);
                    ImpactField.Apply(World, 0, new GroundStroke(GroundStroke.Op.Pit, World, east, north, 1, 10, Vector2.right, 0));
                    Load(tile.x, tile.z);
                    Compare(east, north, false);
                    return;
                }
            }
            throw new Exception("No dry rock within the streamed tiles");
        }
    }

    public static class RockChecks
    {
        public static void Run()
        {
            try
            {
                World = 0;
                ReliefMap.Use(2);
                var site = LandingSite.Find(1);
                if (RockProbe != null || OverlapsRock(World, site.East, site.North, 1.5f))
                    throw new Exception("Expected a clear berth before streaming");
                var stream = new IslandStream(new Material(Shader.Find("Heliopause/Wet Basalt")));
                stream.CheckPlacement(site);
                Debug.Log("PASS completed");
            }
            finally { GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
#endif
