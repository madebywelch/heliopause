using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // How far what is seen stands in front of the lining: a door post, a rib or
    // a whole locker. The colliders of a cabin are too plain for that, so this
    // looks through the drawn meshes, once for each hole and off the main thread.
    sealed class WallProbe : IDisposable
    {
        internal const float Deep=.95f, Behind=.12f;
        [BurstCompile]
        struct Look : IJob
        {
            [ReadOnly] internal Mesh.MeshDataArray meshes;
            [ReadOnly] internal NativeArray<float4x4> into;
            [ReadOnly] internal NativeArray<float3> from;
            internal float3 way;
            internal NativeArray<float> best;

            public void Execute()
            {
                for(int m=0;m<meshes.Length;m++)
                {
                    var mesh=meshes[m];
                    var v=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                    mesh.GetVertices(v);
                    float3 dir=rotate(into[m],way);
                    for(int s=0;s<mesh.subMeshCount;s++)
                    {
                        var part=mesh.GetSubMesh(s);
                        if(part.topology!=MeshTopology.Triangles) continue;
                        var index=new NativeArray<int>(part.indexCount,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                        mesh.GetIndices(index,s);
                        for(int r=0;r<from.Length;r++)
                        {
                            float3 at=transform(into[m],from[r]);
                            float near=best[r];
                            for(int j=0;j<index.Length;j+=3)
                            {
                                float3 a=v[index[j]], ab=(float3)v[index[j+1]]-a, ac=(float3)v[index[j+2]]-a, h=cross(dir,ac);
                                float det=dot(ab,h);
                                if(abs(det)<1e-10f) continue;
                                float3 off=at-a, q=cross(off,ab);
                                float u=dot(off,h)/det, w=dot(dir,q)/det, t=dot(ac,q)/det;
                                if(u<0 || w<0 || u+w>1 || t<0 || t>=near) continue;
                                // Only what faces the room.
                                if(dot(normalizesafe(cross(ab,ac)),dir)>-.35f) continue;
                                near=t;
                            }
                            best[r]=near;
                        }
                        index.Dispose();
                    }
                    v.Dispose();
                }
            }
        }

        Look job;
        JobHandle handle;
        bool open;
        internal bool Done => handle.IsCompleted;

        internal WallProbe(KestrelModel model,Vector3 inner,Vector3 into,Vector3[] cells)
        {
            var meshes=new List<Mesh>();
            var poses=new List<float4x4>();
            var seen=new Bounds(inner+into*(.5f*(Deep-Behind)),Vector3.zero);
            foreach(var c in cells) { seen.Encapsulate(inner+c+into*Deep); seen.Encapsulate(inner+c-into*Behind); }
            foreach(var part in model.Parts)
            {
                var r=part.Renderer;
                if(!r || !part.Mesh.isReadable || part.Paint.renderQueue>=2900 || !r.bounds.Intersects(seen)) continue;
                meshes.Add(part.Mesh);
                poses.Add(r.transform.worldToLocalMatrix);
            }
            job=new Look { meshes=Mesh.AcquireReadOnlyMeshData(meshes), into=new NativeArray<float4x4>(poses.ToArray(),Allocator.Persistent),
                from=new NativeArray<float3>(cells.Length,Allocator.Persistent), best=new NativeArray<float>(cells.Length,Allocator.Persistent), way=-into };
            for(int i=0;i<cells.Length;i++)
            {
                job.from[i]=inner+cells[i]+into*Deep;
                job.best[i]=Deep+Behind;
            }
            handle=job.Schedule();
            open=true;
            JobHandle.ScheduleBatchedJobs();
        }

        // Metres in front of the lining, for every place that was asked about.
        internal float[] Take()
        {
            handle.Complete();
            var height=new float[job.best.Length];
            for(int i=0;i<height.Length;i++) height[i]=job.best[i]<Deep+Behind-.001f ? Deep-job.best[i] : 0;
            Dispose();
            return height;
        }

        public void Dispose()
        {
            if(!open) return;
            open=false;
            handle.Complete();
            job.meshes.Dispose();
            job.into.Dispose();
            job.from.Dispose();
            job.best.Dispose();
        }
    }
}
