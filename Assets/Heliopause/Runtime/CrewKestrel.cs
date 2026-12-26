using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewShip
    {
        // All Kestrel export meshes are in deck space. Reuse their rest
        // geometry, never the local ship's live damage, pivots or avionics.
        sealed class KestrelPeer : IDisposable
        {
            readonly CrewShip owner;
            readonly KestrelModel model;
            readonly Transform trim;
            readonly Transform[] shutter;
            Transform cabin;
            readonly KestrelGear[] gear=new KestrelGear[4];
            readonly (Transform aft,Transform fore,BoxCollider seal,Transform upper,Transform lower,Transform[] rails) entry;
            readonly BoxCollider stair,landing;
            bool walking,probed;
            float lastFold=-1,lastDoor=-1,lastRamp=-1,lastPitch;

            internal KestrelPeer(CrewShip owner,KestrelModel model)
            {
                this.owner=owner;
                this.model=model;
                trim=Child(owner.root,"Exterior detail");
                foreach(var part in model.Parts)
                {
                    string path=part.Path;
                    if(path.StartsWith("Kestrel/Gear",StringComparison.Ordinal) ||
                        path.StartsWith("Kestrel/Boarding",StringComparison.Ordinal)) continue;
                    if(Interior(path)) continue;
                    bool lamp=!part.Name.Contains("Coaming") && part.Material is
                        "K / port" or "K / starboard" or "K / warm locator";
                    // The carbon batch also contains cold intakes and grilles.
                    bool throat=part.Name.Contains("Twin fixed") &&
                        part.Material=="Kestrel  /  Drive  /  Heat bluing";
                    bool small=!lamp && !throat && part.Bounds.size.sqrMagnitude<2.25f;
                    var renderer=Skin(part,small?trim:owner.root);
                    if(lamp) owner.lamps.Add((renderer,0,renderer.sharedMaterial.GetColor("_BaseColor")));
                    if(throat) owner.throats.Add((renderer,0));
                }
                var ports=model==owner.game.Model?owner.game.weather.exhaust.transform:model.transform;
                owner.Copy(ports.Find("Ceramic control ports"),null);
                stair=owner.Panel(Vector3.one);
                landing=owner.Panel(Vector3.one);
                for(int i=0;i<owner.rails.Length;i++) owner.rails[i]=owner.Panel(Vector3.one);
                Transform Moving(KestrelModel.Part part) => Skin(part,owner.root).transform;
                entry=BoardingSteps.BuildKestrelEntry(owner.root,owner.contacts,model,
                    Moving,stair,landing,owner.rails);
                shutter=BoardingSteps.BuildShutter(owner.root,model,Moving);
            }

            static bool Interior(string path) => path.StartsWith("Kestrel/Interior",StringComparison.Ordinal) ||
                path.StartsWith("Kestrel/Engineering",StringComparison.Ordinal);

            MeshRenderer Skin(KestrelModel.Part part,Transform frame)
            {
                var shape=Child(frame,part.Name).gameObject;
                shape.AddComponent<MeshFilter>().sharedMesh=part.Mesh;
                var renderer=shape.AddComponent<MeshRenderer>();
                // A new peer can arrive while the local hull is in survey
                // mode. The overlay belongs only to the inspecting pilot.
                var damage=owner.game.damage;
                renderer.sharedMaterial=damage.Surveying?damage.Finishes(part.Renderer)[0]:part.Renderer.sharedMaterial;
                renderer.shadowCastingMode=part.Renderer.shadowCastingMode;
                renderer.receiveShadows=part.Renderer.receiveShadows;
                if(part.Material=="K / silica laminate")
                {
                    owner.block.Clear();
                    owner.block.SetFloat("_RainAmount",0);
                    owner.block.SetFloat("_FaultCount",0);
                    renderer.SetPropertyBlock(owner.block);
                }
                return renderer;
            }

            static void Visible(Transform group,bool visible)
            {
                if(group.gameObject.activeSelf!=visible) group.gameObject.SetActive(visible);
            }

            internal void Pose(float distanceSquared,float fold,float door,float deployment,float pitch)
            {
                // Do not allocate hundreds of hidden cabin parts for a pilot
                // who only ever passes in the distance.
                if(!cabin && distanceSquared<85*85)
                {
                    cabin=Child(owner.root,"Accommodation");
                    foreach(var part in model.Parts)
                        if(Interior(part.Path)) Skin(part,cabin);
                }
                if(cabin) Visible(cabin,distanceSquared<(cabin.gameObject.activeSelf?95*95:85*85));
                Visible(trim,distanceSquared<300*300);
                bool solid=owner.game.Outside && !owner.game.InOrbit && distanceSquared<35*35;
                if(solid && !walking)
                {
                    KestrelWalk.Build(owner.contacts,model.IsSounder);
                    foreach(var bell in KestrelHull.Fairings)
                        if(bell.center.z< -12.7f) owner.Box(bell.center,bell.size);
                    walking=true;
                }
                Visible(owner.contacts,solid);
                if(lastDoor!=door)
                {
                    BoardingSteps.Slide(entry.aft,entry.fore,entry.seal,door);
                    lastDoor=door;
                }
                // Interpolated deployment approaches 1 asymptotically. The
                // walk surface becomes solid only on the end stop.
                if(deployment>.999f) deployment=1;
                // Landings fit between -41 and -9 degrees. The overturned
                // clearance pose parks at -44 with the rails folded.
                pitch=float.IsFinite(pitch)?Mathf.Clamp(pitch,-44,-9):-33;
                if(deployment!=lastRamp || pitch!=lastPitch)
                {
                    BoardingSteps.PoseKestrel(owner.root,entry.upper,entry.lower,entry.rails,
                        stair,landing,owner.rails,pitch,deployment,pitch< -42,false,shutter);
                    lastRamp=deployment;
                    lastPitch=pitch;
                }

                bool probe=!owner.game.InOrbit && distanceSquared<85*85 && fold<.1f;
                for(int i=0;i<gear.Length;i++)
                {
                    bool first=gear[i]==null;
                    if(first)
                    {
                        if(distanceSquared>500*500) continue;
                        gear[i]=new KestrelGear(model,i,owner.root);
                    }
                    gear[i].Solid(solid && fold<.1f);
                    if(!first && !probe && !probed && fold==lastFold) continue;
                    float travel=LandingGear.UnloadedTravel;
                    var normal=Vector3.up;
                    if(probe)
                    {
                        float limit=KestrelGear.GroundLimit(i,ref owner.hits,out normal,owner.root);
                        travel=Mathf.Clamp(limit,LandingGear.LoadedStop,LandingGear.UnloadedTravel);
                        normal=Vector3.Slerp(normal,Vector3.up,Mathf.SmoothStep(0,1,(limit-travel)/.10f));
                    }
                    gear[i].Pose(travel,fold,normal);
                }
                lastFold=fold;
                probed=probe;
            }

            public void Dispose()
            {
                foreach(var leg in gear) leg?.Dispose();
            }
        }
    }
}
