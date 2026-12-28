using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewShip
    {
        // The outside of somebody else's complete hull, and what moves on it.
        abstract class HullPeer : IDisposable
        {
            private protected readonly CrewShip owner;
            internal readonly KestrelModel model;
            internal readonly GearLeg[] gear=new GearLeg[4];
            internal readonly Footprints.Bearing[] shoes={ new(),new(),new(),new() };
            internal SternGate ramp {get;private protected set;}
            // What a visitor walks up on, where plants have to give way.
            internal BoxCollider stair {get;private protected set;}
            internal BoxCollider landing {get;private protected set;}

            private protected HullPeer(CrewShip owner,KestrelModel model)
            {
                this.owner=owner;
                this.model=model;
            }

            internal abstract void Pose(float distanceSquared,float fold,float door,float deployment,float pitch,
                float extension,int lostGear,bool blocked);
            internal abstract void Aft(int peer,in CrewFrame frame,CourierManifest manifest,float dt,CrewDamage.Snapshot damage);

            // A leg on the ground, in the dent that it presses there.
            private protected void Stand(int i,bool probe,float fold)
            {
                var set=model.Type.Gear;
                float travel=set.UnloadedTravel,sunk=0;
                var normal=Vector3.up;
                if(probe)
                {
                    float limit=set.GroundLimit(i,ref owner.hits,out normal,owner.root);
                    travel=Mathf.Clamp(limit,set.LoadedStop,set.UnloadedTravel);
                    normal=Vector3.Slerp(normal,Vector3.up,Mathf.SmoothStep(0,1,(limit-travel)/.10f));
                    if(travel<set.UnloadedTravel && fold==0)
                    {
                        var sole=gear[i].Underside(travel,normal);
                        sunk=shoes[i].Press(owner.game,new(owner.root.TransformPoint(sole.Position),owner.root.rotation*sole.Rotation,
                            sole.Half,sole.Corner,false,owner.root.rotation*sole.Way),set.Load(model.Type,travel),Time.deltaTime);
                    }
                    else sunk=shoes[i].Lift(owner.game,limit-travel);
                }
                else shoes[i].Release(owner.game);
                gear[i].Pose(travel,fold,normal,sunk);
            }

            // Its marks on the ground outlive the ship.
            internal void Depart()
            {
                foreach(var shoe in shoes) shoe.Release(owner.game);
                ramp?.Depart(owner.game);
            }

            // Lamps and throats that carry farther than the shape of the hull.
            internal virtual bool Shines(Renderer part)
            {
                foreach(var (throat,_) in owner.throats) if(throat==part) return true;
                return false;
            }

            private protected static void Visible(Transform group,bool visible)
            {
                if(group.gameObject.activeSelf!=visible) group.gameObject.SetActive(visible);
            }

            // Rest geometry in the paint of an undamaged ship. The local hull may
            // be dented or under inspection while a new peer arrives.
            private protected MeshRenderer Dress(KestrelModel.Part part,Transform frame)
            {
                var shape=Child(frame,part.Name).gameObject;
                shape.AddComponent<MeshFilter>().sharedMesh=part.Mesh;
                var renderer=shape.AddComponent<MeshRenderer>();
                var damage=owner.game.damage;
                renderer.sharedMaterial=damage.skin.Whole(part.Renderer,out _,out var paint)?paint[0]:
                    damage.Surveying?damage.Finishes(part.Renderer)[0]:part.Paint;
                renderer.shadowCastingMode=part.Renderer.shadowCastingMode;
                renderer.receiveShadows=part.Renderer.receiveShadows;
                if(HullSkin.Clear(part))
                {
                    owner.block.Clear();
                    owner.block.SetFloat("_RainAmount",0);
                    owner.block.SetFloat("_FaultCount",0);
                    renderer.SetPropertyBlock(owner.block);
                }
                return renderer;
            }

            public virtual void Dispose()
            {
                ramp?.Dispose();
                foreach(var leg in gear) leg?.Dispose();
            }
        }

        // The same bodies as on the pilot's own hauler, posed by the few numbers
        // that every ship sends: its door, stair, ramp, inner doors and legs.
        sealed class DrayPeer : HullPeer
        {
            public override void Dispose()
            {
                cargo?.Dispose();
                base.Dispose();
            }


            static readonly float[] outer={30}, inner={12,60};
            readonly ShipRig rig;
            // By level. Only the full one can show dents, so a struck hull keeps it.
            readonly List<MeshRenderer>[] skins={new(),new()};
            readonly List<(MeshRenderer renderer,HullLevels.Part room)>[] rooms=new List<(MeshRenderer,HullLevels.Part)>[2];
            Collider[] solids;
            bool solid,probed;
            int skin,fitout=2;
            readonly List<RollerBlind> blinds;
            HullLevels.Part shown;
            ShipCargo cargo;
            float lastFold=-1,lastDoor=-1;
            int lastLost;

            internal DrayPeer(CrewShip owner,KestrelModel model):base(owner,model)
            {
                rig=new ShipRig(owner.root,ShipPlan.Load(model.Type.Plan));
                blinds=RollerBlind.Fit(rig);
                foreach(var part in model.Parts)
                {
                    if(HaulerSkin.Inside(part) || part.Path=="Dray/Gear" && part.Parent!="") continue;
                    var renderer=Dress(part,rig.Body(part.Parent));
                    skins[0].Add(renderer);
                    owner.BindDamage(part,renderer,model.Type.Skin);
                    if(part.Material is "Dray  /  Drive  /  Carbon throat" && part.Parent.StartsWith("Bell",StringComparison.Ordinal))
                        owner.throats.Add((renderer,0));
                }
                ramp=new DrayRamp(rig,false);
            }

            // Coarser from afar, and the rooms only as far as a glance through the
            // glass or an open door can reach.
            void Detail(HullLevels.Part seen)
            {
                var eye=owner.root.InverseTransformPoint(owner.game.eyes.transform.position);
                float metres=HullLevels.Distance(model.Type,eye);
                bool struck=owner.applied is { } damage && (damage.Strikes.Length>0 || damage.Frames.Length>0 || damage.Scour.Any);
                int next=struck ? 0 : HullLevels.Choose(outer,metres,skin), lining=HullLevels.Choose(inner,metres,fitout);
                if(next!=skin)
                {
                    if(skins[next].Count==0)
                        foreach(var part in model.Level("DrayNear").Parts)
                        {
                            // The legs of the full level pose themselves and shear off.
                            if(part.Parent.StartsWith("Leg ",StringComparison.Ordinal)) continue;
                            skins[next].Add(Dress(part,rig.Body(part.Parent)));
                        }
                    foreach(var renderer in skins[skin]) renderer.enabled=false;
                    foreach(var renderer in skins[next]) renderer.enabled=true;
                    skin=next;
                }
                if(lining==fitout && seen==shown) return;
                (fitout,shown)=(lining,seen);
                if(lining<rooms.Length && rooms[lining]==null)
                {
                    rooms[lining]=new();
                    foreach(var part in lining==0 ? model.Parts : model.Level("DrayInsideNear").Parts)
                        if(HaulerSkin.Inside(part)) rooms[lining].Add((Dress(part,rig.Body(part.Parent)),HullLevels.Room(part)));
                }
                for(int i=0;i<rooms.Length;i++)
                    if(rooms[i]!=null)
                        foreach(var (renderer,room) in rooms[i]) renderer.enabled=i==lining && (seen&room)!=0;
            }

            internal override void Pose(float distanceSquared,float fold,float door,float deployment,float pitch,
                float extension,int lostGear,bool blocked)
            {
                bool walk=owner.game.Outside && !owner.game.InOrbit && distanceSquared<35*35;
                if(walk && solids==null)
                {
                    rig.Solidify(owner.root);
                    solids=owner.root.GetComponentsInChildren<Collider>(true);
                }
                if(walk!=solid)
                {
                    solid=walk;
                    foreach(var shape in solids) if(shape) shape.enabled=walk;
                }
                if(lastDoor!=door)
                {
                    rig.Body("Crew door").localPosition=BoardingSteps.Plug(door);
                    lastDoor=door;
                }
                if(deployment>.999f) deployment=1;
                rig.Slide("Stair",BoardingSteps.Hoist(rig.Plan.stair,deployment,extension));

                bool probe=!owner.game.InOrbit && distanceSquared<85*85 && fold<.1f;
                for(int i=0;i<gear.Length;i++)
                {
                    bool first=gear[i]==null;
                    if(first)
                    {
                        if(distanceSquared>500*500) continue;
                        gear[i]=new DrayLeg(rig,model,i,false);
                    }
                    bool present=(lostGear&(1<<i))==0;
                    bool changed=((lostGear^lastLost)&(1<<i))!=0;
                    if(first || changed) gear[i].Deploy(present);
                    gear[i].Solid(present && walk && fold<.1f);
                    if(!present) shoes[i].Release(owner.game);
                    if(!present || !first && !changed && !probe && !probed && fold==lastFold) continue;
                    Stand(i,probe,fold);
                }
                lastFold=fold;
                lastLost=lostGear;
                probed=probe;
            }

            internal override void Aft(int peer,in CrewFrame frame,CourierManifest manifest,float dt,CrewDamage.Snapshot damage)
            {
                if(ramp.Progress!=frame.RampProgress || ramp.SlopeDegrees!=frame.RampSlope) ramp.Pose(frame.RampProgress,frame.RampSlope);
                Detail(HullLevels.Seen(lastDoor>0 || HullLevels.Close(owner.root,owner.game),!ramp.Safe,
                    frame.CargoDoorProgress>0,frame.BayProgress>0));
                if(fitout>1) return;
                if((shown&HullLevels.Part.Hold)!=0) (cargo??=new()).Present(owner.game,owner.root,model,manifest,peer,dt,rig);
                rig.Slide("Cell door",EngineeringDoor.RigTravel*Mathf.SmoothStep(0,1,frame.BayProgress));
                rig.Slide("Hold door",CargoDoor.RigTravel*Mathf.SmoothStep(0,1,frame.CargoDoorProgress));
                rig.Slide("Toilet door",Joinery.RigTravel*Mathf.SmoothStep(0,1,frame.WetProgress));
                var systems=owner.game.Crew.Get<CrewSystems>();
                for(int i=0;i<blinds.Count;i++)
                    blinds[i].Pose(systems!=null && systems.TryBlind(peer,i,out float drawn) ? drawn : blinds[i].Progress);
            }
        }
    }
}
