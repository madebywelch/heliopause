using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Read the actual submitted instance counts. During a distance
        // transition the same clump can contribute to two resolutions.
        static void WickLoads(FloraField field)
        {
            object soil=Part<Array>(field,"soils").GetValue(0);
            var ranges=Part<Unity.Collections.NativeArray<Unity.Mathematics.int2>>(soil,"ranges");
            var batches=Part<Array>(field,"batches");
            var counts=new int[3];
            var vertices=new int[3];
            int faces=0;
            for(int i=0;i<ranges.Length;i++)
            {
                int n=ranges[i].y;
                if(n==0) continue;
                var mesh=Part<Mesh>(batches.GetValue(i),"mesh");
                if(!mesh) throw new InvalidOperationException("Unbuilt Wickwood in a settled view.");
                counts[i%3]+=n;
                vertices[i%3]+=n*mesh.vertexCount;
                faces+=n*(int)mesh.GetIndexCount(0)/3;
            }
            if(counts.Sum()!=field.Count(0)+field.Crossing(0))
                throw new InvalidOperationException("Wickwood submissions do not match the visible ring.");
            Log($"Wickwood near/mid/far instances {string.Join("/",counts)}, vertices {string.Join("/",vertices)}, total {vertices.Sum()}, triangles {faces}");
        }

        // Compare botanical nodes, not bounding boxes. A new mesh could
        // match the old extent exactly while detaching every frond in it.
        [LookView("lumen-wick-mesh")]
        static IEnumerator WickwoodMeshes(Vector3 spot,Vector3 light)
        {
            var watch=new Stopwatch();
            var cost=new List<double>();
            double total=0;
            int fronds=0;
            float shortest=1,longest=0;
            for(int v=0;v<3;v++)
            for(int pop=0;pop<2;pop++)
            {
                var line=FloraLineage.For(2,0,v,pop);
                int count=FloraGeometry.WickCount(v);
                if(count!=4+v*2 || line.SpeciesName!="Wickwood")
                    throw new InvalidOperationException("Wrong Wickwood identity.");
                int previous=int.MaxValue;
                var anchors=new List<Vector3>();
                for(int lod=0;lod<3;lod++)
                {
                    watch.Restart();
                    var mesh=FloraGeometry.Build(line,lod);
                    watch.Stop();
                    double ms=watch.Elapsed.TotalMilliseconds;
                    cost.Add(ms);
                    total+=ms;
                    int triangles=(int)mesh.GetIndexCount(0)/3;
                    if(mesh.vertexCount>=65536 || triangles>=previous || triangles<=0)
                        throw new InvalidOperationException("Invalid Wickwood resolution.");
                    previous=triangles;
                    var points=mesh.vertices;
                    var blade=new List<Vector4>();
                    var fold=new List<Vector4>();
                    var crown=new List<Vector4>();
                    mesh.GetUVs(0,blade);
                    mesh.GetUVs(2,fold);
                    mesh.GetUVs(3,crown);
                    int stride=lod==0?3:2;
                    int next=0;
                    float length=0;
                    Vector3 last=default;
                    for(int i=0;i<points.Length;i++)
                    {
                        if(!float.IsFinite(points[i].sqrMagnitude+fold[i].sqrMagnitude))
                            throw new InvalidOperationException("Non-finite Wickwood vertex.");
                        if(crown[i].w==-5 && fold[i]!=Vector4.zero)
                            throw new InvalidOperationException("Frost displaced a woody axis.");
                        if(crown[i].w!=(lod==0?-6:-7) || blade[i].x!=-1) continue;
                        var centre=.5f*(points[i]+points[i+stride-1]);
                        if(blade[i].y==0)
                        {
                            int stem=next/26;
                            float t=.338f+.65f*(next%26)/25;
                            var axis=FloraGeometry.WickAxis(line,stem,t);
                            if((centre-axis).magnitude>=FloraGeometry.WickRadius(line,stem,t))
                                throw new InvalidOperationException("Detached Wickwood frond.");
                            if(lod==0) anchors.Add(centre);
                            else if((centre-anchors[next]).sqrMagnitude>1e-9f)
                                throw new InvalidOperationException("Wickwood attachment moved at another resolution.");
                            next++;
                            length=0;
                        }
                        else length+=Vector3.Distance(centre,last);
                        last=centre;
                        if(blade[i].y!=1 || lod!=0) continue;
                        shortest=Mathf.Min(shortest,length*Wickwood.Minimum);
                        longest=Mathf.Max(longest,length);
                        fronds++;
                    }
                    if(next!=26*count)
                        throw new InvalidOperationException($"Wickwood lost a frond at LOD {lod}.");
                    Log($"Wickwood {line.Name}/{pop} LOD {lod} vertices {mesh.vertexCount} tris {triangles} fronds {next} build {ms:F2} ms");
                    UnityEngine.Object.Destroy(mesh);
                }
                yield return Frames(1);
            }
            cost.Sort();
            Log($"Wickwood {fronds} fronds, range {shortest:F3} to {longest:F3} m, {cost.Count} meshes {total:F2} ms median {cost[cost.Count/2]:F2} ms peak {cost.Last():F2} ms");
            if(fronds!=936 || shortest<.40f || longest>.80f)
                throw new InvalidOperationException("Wrong Wickwood frond count or length.");
        }
    }
}
