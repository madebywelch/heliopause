using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewShip
    {
        internal Transform Shoe(int i)
        {
            var shoe=kestrel?.gear[i]?.Parts[0];
            return shoe && shoe.gameObject.activeInHierarchy ? shoe : null;
        }

        internal float Sunk(int i) => kestrel?.shoes[i].Depth??0;

        internal void Aft(int peer,in CrewFrame frame,CourierManifest manifest,float dt,CrewDamage.Snapshot damage)
        {
            if(kestrel!=null)
            {
                ReplayDamage(damage,kestrel.model,frame);
                kestrel.Aft(peer,frame,manifest,dt,damage);
            }
            if(damage is {Ice:>0})
            {
                float distance=(root.position-game.eyes.transform.position).sqrMagnitude;
                if(distance>=300*300) return;
                if(kestrel==null) peerFrost.BindLegacy(root);
                peerFrost.Draw(new IceLoad(damage.Ice),Stern,Mathf.InverseLerp(300*300,180*180,distance));
            }
        }

        // All Kestrel export meshes are in deck space. Reuse their rest
        // geometry, never the local ship's live damage, pivots or avionics.
        sealed class KestrelPeer : IDisposable
        {
            readonly CrewShip owner;
            internal readonly KestrelModel model;
            readonly Transform trim;
            readonly Transform[] shutter;
            Transform cabin;
            readonly FreightRack rack;
            internal readonly CargoRamp ramp;
            readonly Collider[] rampContacts;
            Collider[] cabinContacts;
            bool? colliding;
            CargoDoor.Rig cargoDoor;
            readonly Transform[] leaves=new Transform[2];
            readonly Transform[] privacy=new Transform[2];
            internal readonly KestrelGear[] gear=new KestrelGear[4];
            internal readonly Footprints.Bearing[] shoes={ new(),new(),new(),new() };
            readonly Dictionary<string,Transform> fittings=new();
            readonly List<Mesh> lenses=new();
            readonly List<(Renderer lens,int slot,string circuit,Bounds bounds,Color tint,Color glow)> lamps=new();
            readonly Action<string,string,Renderer,int,Bounds> addLamp;
            CrewDamage.Snapshot faults;
            int revision=int.MinValue;
            bool landingLights,deckLights;
            readonly (Transform aft,Transform fore,BoxCollider seal,Transform upper,Transform lower,Transform[] rails) entry;
            internal readonly BoxCollider stair,landing;
            bool walking,probed,lastBlocked;
            int lastLost;
            float lastFold=-1,lastDoor=-1,lastRamp=-1,lastPitch;

            internal KestrelPeer(CrewShip owner,KestrelModel model)
            {
                this.owner=owner;
                this.model=model;
                addLamp=Lamp;
                if(model.IsSounder)
                {
                    ramp=new CargoRamp(owner.root);
                    rampContacts=ramp.Root.GetComponentsInChildren<Collider>(true);
                    rack=new FreightRack();
                }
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
                    owner.BindDamage(part,renderer);
                    if(throat) owner.throats.Add((renderer,0));
                }
                owner.damagePorts=(MeshRenderer)owner.Copy(KestrelDrives.Ports(owner.game,model).transform,null);
                stair=owner.Panel(Vector3.one);
                landing=owner.Panel(Vector3.one);
                for(int i=0;i<owner.rails.Length;i++) owner.rails[i]=owner.Panel(Vector3.one);
                Transform Moving(KestrelModel.Part part) => Skin(part,owner.root).transform;
                entry=BoardingSteps.BuildKestrelEntry(owner.root,owner.contacts,model,
                    Moving,stair,landing,owner.rails);
                shutter=BoardingSteps.BuildShutter(owner.root,model,Moving);
            }

            internal bool Shines(Renderer part)
            {
                foreach(var lamp in lamps) if(lamp.lens==part) return true;
                foreach(var (throat,_) in owner.throats) if(throat==part) return true;
                return false;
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
                renderer.sharedMaterial=damage.skin.Whole(part.Renderer,out _,out var paint)?paint[0]:
                    damage.Surveying?damage.Finishes(part.Renderer)[0]:part.Renderer.sharedMaterial;
                renderer.shadowCastingMode=part.Renderer.shadowCastingMode;
                renderer.receiveShadows=part.Renderer.receiveShadows;
                VesselLighting.BindLens(part,renderer,lenses,addLamp,true);
                if(part.Material=="K / silica laminate")
                {
                    owner.block.Clear();
                    owner.block.SetFloat("_RainAmount",0);
                    owner.block.SetFloat("_FaultCount",0);
                    renderer.SetPropertyBlock(owner.block);
                }
                return renderer;
            }

            void Lamp(string name,string material,Renderer lens,int slot,Bounds bounds)
            {
                string circuit=VesselLighting.Circuit(name,material,bounds.center);
                var tint=lens.sharedMaterial.GetColor("_BaseColor");
                lamps.Add((lens,slot,circuit,bounds,tint,tint.linear*VesselLighting.Gain(circuit,material)));
            }

            void Systems(int peer,in CrewFrame frame,CrewDamage.Snapshot damage)
            {
                var systems=owner.game.Crew.Get<CrewSystems>();
                int next=systems?.Revision(peer)??-1;
                if(revision==next && faults==damage && landingLights==frame.Lights && deckLights==frame.DeckLight) return;
                if(systems!=null && revision!=next)
                    foreach(var pair in fittings)
                        if(systems.TryFitting(peer,pair.Key,out var p,out var q))
                            pair.Value.SetLocalPositionAndRotation(p,q);
                revision=next;
                faults=damage;
                landingLights=frame.Lights;
                deckLights=frame.DeckLight;
                foreach(var lamp in lamps)
                {
                    bool broken=damage?.Dark(lamp.bounds)==true;
                    bool on=lamp.circuit switch
                    {
                        "Landing"=>landingLights,
                        "Deck"=>deckLights,
                        _=>systems?.IsOn(peer,lamp.circuit,true)??true
                    };
                    owner.block.Clear();
                    owner.block.SetColor("_EmissionColor",on && !broken?lamp.glow:Color.black);
                    owner.block.SetColor("_BaseColor",broken?new Color(.046f,.038f,.032f):
                        on?lamp.tint:new Color(.24f,.24f,.22f));
                    lamp.lens.SetPropertyBlock(owner.block,lamp.slot);
                }
            }

            static void Visible(Transform group,bool visible)
            {
                if(group.gameObject.activeSelf!=visible) group.gameObject.SetActive(visible);
            }

            internal void Aft(int peer,in CrewFrame frame,CourierManifest manifest,float dt,CrewDamage.Snapshot damage)
            {
                Systems(peer,frame,damage);
                if(ramp!=null && (ramp.Progress!=frame.RampProgress || ramp.SlopeDegrees!=frame.RampSlope))
                {
                    ramp.Pose(frame.RampProgress,frame.RampSlope);
                    if(colliding!=true) ramp.Interlock.enabled=false;
                }
                ramp?.LightWork(frame.DeckLight);
                if((owner.root.position-owner.game.eyes.transform.position).sqrMagnitude<85*85) ramp?.Bed(owner.game,frame.Landed,Time.deltaTime);
                else ramp?.Depart(owner.game);
                if(!cabin || !cabin.gameObject.activeSelf) return;
                cargoDoor?.Pose(frame.CargoDoorProgress);
                rack?.Present(owner.game,cabin,manifest,peer,dt);
                var travel=EngineeringDoor.LeafOffset(frame.BayProgress);
                for(int i=0;i<leaves.Length;i++)
                {
                    if(leaves[i]) leaves[i].localPosition=i==0?travel:-travel;
                    if(privacy[i]) privacy[i].localPosition=Joinery.PrivacyOffset(i,frame.WetProgress);
                }
            }

            void FitCabin()
            {
                revision=int.MinValue;
                cabin=Child(owner.root,"Accommodation");
                if(model.IsSounder) cargoDoor=new CargoDoor.Rig(cabin);
                foreach(var part in model.Parts)
                {
                    if(!Interior(part.Path)) continue;
                    bool wet=part.Name is "Kestrel moving Privacy0" or "Kestrel moving Privacy1";
                    if(!wet && part.Name is not ("Kestrel moving Bay0" or "Kestrel moving Bay1"))
                    {
                        const string prefix="Kestrel moving ";
                        if(!part.Name.StartsWith(prefix,StringComparison.Ordinal)) Skin(part,cabin);
                        else
                        {
                            string name=part.Name.Substring(prefix.Length);
                            if(!fittings.TryGetValue(name,out var target))
                                fittings[name]=target=Child(cabin,name);
                            Skin(part,target);
                        }
                        continue;
                    }
                    int index=part.Name[^1]-'0';
                    var pair=wet?privacy:leaves;
                    if(!pair[index])
                    {
                        string key=(wet?"Privacy":"Bay")+index;
                        var leaf=pair[index]=Child(cabin,key);
                        var shape=owner.game.Interior.Envelope(key);
                        var contact=leaf.gameObject.AddComponent<BoxCollider>();
                        contact.center=shape.center;
                        contact.size=shape.size;
                    }
                    Skin(part,pair[index]);
                }
                cabinContacts=cabin.GetComponentsInChildren<Collider>(true);
                colliding=null;
            }

            internal void Pose(float distanceSquared,float fold,float door,float deployment,float pitch,
                int lostGear,bool blocked)
            {
                // Do not allocate hundreds of hidden cabin parts for a pilot
                // who only ever passes in the distance.
                if(!cabin && distanceSquared<85*85) FitCabin();
                if(cabin) Visible(cabin,distanceSquared<(cabin.gameObject.activeSelf?95*95:85*85));
                Visible(trim,distanceSquared<300*300);
                bool solid=owner.game.Outside && !owner.game.InOrbit && distanceSquared<35*35;
                if(solid && !walking)
                {
                    KestrelWalk.Build(owner.contacts,model.IsSounder);
                    foreach(var bell in KestrelHull.FairingsOf(model.IsSounder))
                        if(bell.center.z< -12.7f) owner.Box(bell.center,bell.size);
                    walking=true;
                }
                Visible(owner.contacts,solid);
                // Animated cabin and stern colliders travel on their own pivots,
                // outside the static contact group. Keep them on the same policy.
                if(colliding!=solid)
                {
                    colliding=solid;
                    if(cabinContacts!=null)
                        foreach(var shape in cabinContacts) shape.enabled=solid;
                    if(rampContacts!=null)
                        foreach(var shape in rampContacts)
                            shape.enabled=solid && (shape!=ramp.Interlock || ramp.Moving && !ramp.Walkable);
                }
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
                if(deployment!=lastRamp || pitch!=lastPitch || blocked!=lastBlocked)
                {
                    BoardingSteps.PoseKestrel(owner.root,entry.upper,entry.lower,entry.rails,
                        stair,landing,owner.rails,pitch,deployment,pitch< -42,blocked,shutter);
                    lastRamp=deployment;
                    lastPitch=pitch;
                    lastBlocked=blocked;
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
                    bool present=(lostGear&(1<<i))==0;
                    bool changed=((lostGear^lastLost)&(1<<i))!=0;
                    if(first || changed) gear[i].Deploy(present);
                    gear[i].Solid(present && solid && fold<.1f);
                    if(!present) shoes[i].Release(owner.game);
                    if(!present || !first && !changed && !probe && !probed && fold==lastFold) continue;
                    float travel=LandingGear.UnloadedTravel,sunk=0;
                    var normal=Vector3.up;
                    if(probe)
                    {
                        float limit=KestrelGear.GroundLimit(i,ref owner.hits,out normal,owner.root);
                        travel=Mathf.Clamp(limit,LandingGear.LoadedStop,LandingGear.UnloadedTravel);
                        normal=Vector3.Slerp(normal,Vector3.up,Mathf.SmoothStep(0,1,(limit-travel)/.10f));
                        if(travel<LandingGear.UnloadedTravel && fold==0)
                        {
                            var sole=gear[i].Underside(travel,normal);
                            sunk=shoes[i].Press(owner.game,new(owner.root.TransformPoint(sole.Position),owner.root.rotation*sole.Rotation,
                                sole.Half,sole.Corner,false,owner.root.rotation*sole.Way),gear[i].Load(travel),Time.deltaTime);
                        }
                        else sunk=shoes[i].Lift(owner.game,limit-travel);
                    }
                    else shoes[i].Release(owner.game);
                    gear[i].Pose(travel,fold,normal,sunk);
                }
                lastFold=fold;
                lastLost=lostGear;
                probed=probe;
            }

            // Its marks on the ground outlive the ship.
            internal void Depart()
            {
                foreach(var shoe in shoes) shoe.Release(owner.game);
                ramp?.Depart(owner.game);
            }

            public void Dispose()
            {
                foreach(var lens in lenses) UnityEngine.Object.Destroy(lens);
                rack?.Dispose();
                ramp?.Dispose();
                foreach(var leg in gear) leg?.Dispose();
            }
        }
    }
}
