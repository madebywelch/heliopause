using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        // Rock has four rings and a peak above the seat. Measure the widest
        // exposed ring, leaving out the buried flare.
        internal List<(Vector3 centre, Vector3 side, float width, float half, float height, MeshCollider rock, int peak, float crown)> DigSites()
        {
            var sites = new List<(Vector3 centre, Vector3 side, float width, float half, float height, MeshCollider rock, int peak, float crown)>();
            foreach (var cell in cells)
            {
                if (!cell.Current || !cell.land || !cell.rock || !cell.rock.gameObject.activeInHierarchy) continue;
                var mesh = cell.rock.sharedMesh;
                var points = mesh.vertices;
                var colors = mesh.colors32;
                var seats = new HashSet<Vector2>();
                foreach (var foot in cell.footprint) seats.Add(new(foot.x, foot.z));
                for (int i = 28; i < points.Length; i++)
                {
                    var p = points[i];
                    if (colors[i].g != 51 || !seats.Contains(new(p.x, p.z))) continue;
                    int count = i >= 40 && colors[i-29].g != 51 ? 10 : 7;
                    float width = 0;
                    Vector3 axis = default;
                    for (int a = i-count*4+1; a < i; a += 4)
                    for (int b = a+4; b < i; b += 4)
                    {
                        var d = points[a]-points[b];
                        d.y = 0;
                        if (d.magnitude > width) (width, axis) = (d.magnitude, d.normalized);
                    }
                    if (width < 1.8f || width > 5.25f) continue;
                    var side = Vector3.Cross(axis, Vector3.up);
                    float low = 0, high = 0;
                    for (int j = i-count*4+1; j < i; j += 4)
                    {
                        float across = Vector3.Dot(points[j]-p, side);
                        low = Mathf.Min(low, across);
                        high = Mathf.Max(high, across);
                    }
                    float bed = Triangle(cell.heights, ((int)(p.z/Spacing)+1)*Padded+(int)(p.x/Spacing)+1,
                        Padded, Mathf.Repeat(p.x/Spacing,1), Mathf.Repeat(p.z/Spacing,1));
                    var frame = cell.rock.transform;
                    var centre = frame.TransformPoint(new Vector3(p.x,bed,p.z));
                    sites.Add((centre, frame.TransformDirection(side), width, high, p.y-bed, cell.rock, i, p.y));
                    sites.Add((centre, frame.TransformDirection(-side), width, -low, p.y-bed, cell.rock, i, p.y));
                }
            }
            return sites;
        }
    }
}
