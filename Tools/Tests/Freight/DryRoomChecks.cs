using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        // Film finds every seam of the outer skin, and behind it is a hollow roof.
        // Drips fell through both into the salon and only ended at head height.
        // Nothing may lie between an eye in a closed room and a drop it can see.
        static void CheckDryRooms()
        {
            var eyes=new List<Vector3>{new(-.586f,1.65f,2.544f),new(.5f,1.65f,.6f),new(0,1.62f,5),new(0,1.6f,7.4f),
                new(.5f,1.62f,-2.6f),new(0,1.6f,-6.2f)};
            if(game.Model.Type.Stern) eyes.Add(new(0,1.62f,-13.5f));
            var rain=game.weather.Contact;
            bool wet=rain.gameObject.activeSelf, backs=Physics.queriesHitBackfaces;
            rain.gameObject.SetActive(true);
            var catchment=GameObject.Find("Rain catchment").transform;
            var spray=catchment.Find("Spray and runoff").GetComponent<ParticleSystem>();
            var drops=new ParticleSystem.Particle[spray.main.maxParticles];
            var hits=new RaycastHit[64];
            // On a layer of their own, or the rays of the rain would meet them.
            const int Walls=30;
            var walls=new GameObject("Walls");
            foreach(var part in game.Model.Parts)
            {
                if(part.Renderer.sharedMaterial.renderQueue>=2900 && part.Material!="K / silica laminate" &&
                    !part.Path.StartsWith("Kestrel/Boarding",StringComparison.Ordinal)) continue;
                // The suit closet removes faces but keeps empty parts for the joinery.
                if(part.Mesh.GetIndexCount(0)==0) continue;
                var shape=new GameObject(part.Name){layer=Walls}.AddComponent<MeshCollider>();
                shape.transform.SetParent(walls.transform,false);
                shape.sharedMesh=part.Mesh;
            }
            // The parts of the ship block the view, the invisible liners do not.
            bool Seen(Vector3 eye,Vector3 drop)
            {
                int n=Physics.RaycastNonAlloc(eye,drop-eye,hits,(drop-eye).magnitude,1<<Walls|1<<2,QueryTriggerInteraction.Ignore);
                for(int i=0;i<n;i++) if(!hits[i].collider.name.EndsWith("liner",StringComparison.Ordinal)) return false;
                return true;
            }
            try
            {
                foreach(string air in new[]{"gusts","turning wind","a roll","long frames"})
                {
                    int drips=rain.DripCount, inside=0;
                    long spent=0;
                    var first=Vector3.zero;
                    for(int step=0;step<900;step++)
                    {
                        float t=step/60f;
                        var wind=Quaternion.Euler(0,air=="turning wind" ? 24*t : 40+35*Mathf.Sin(.41f*t),0)*
                            Vector3.forward*(15+11*Mathf.Sin(1.9f*t)+4*Mathf.Sin(7.3f*t));
                        var pose=air=="a roll" ? Quaternion.Euler(12*Mathf.Sin(.9f*t),0,35*Mathf.Sin(1.25f*t)) : Quaternion.identity;
                        rain.SetFlow(pose*Vector3.down,pose*(wind+15*Vector3.down),1,12);
                        if(step==0) Physics.SyncTransforms();
                        long before=GC.GetAllocatedBytesForCurrentThread();
                        rain.SimulateDrops(air=="long frames" && step%7==0 ? .08f : 1f/60);
                        if(step>0) spent+=GC.GetAllocatedBytesForCurrentThread()-before;
                        int n=spray.GetParticles(drops);
                        Physics.queriesHitBackfaces=true;
                        for(int i=0;i<n;i++)
                        {
                            var p=drops[i].position;
                            // Beside the narrow rooms aft, behind the gate and before the bow is open air, seen through chinks.
                            if(Mathf.Abs(p.x)>(p.z<-5.4f ? 2.1f : 3.6f) || p.z<-17.55f || p.z>11.8f || p.y<0 || p.y>4 || !eyes.Exists(eye=>Seen(eye,p))) continue;
                            if(inside++==0) first=p;
                        }
                        Physics.queriesHitBackfaces=backs;
                    }
                    // Now and then a ray slips between two parts of the skin and meets a drop on it.
                    Require(rain.DripCount-drips>100 && inside<5,
                        $"{rain.DripCount-drips} drips stay out of the closed ship in {air}, {inside} drawings of a drop show inside, the first at {first:F2}");
                    Require(spent==0,$"rain in {air} leaves no garbage, {spent} bytes");
                }
            }
            finally
            {
                Physics.queriesHitBackfaces=backs;
                UnityEngine.Object.DestroyImmediate(walls);
                rain.gameObject.SetActive(wet);
            }
        }
    }
}
