using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewShip
    {
        internal void Stand(Vector3 position,Quaternion rotation,CrewDamage.Snapshot damage)
        {
            Show(position,rotation,true,0,0,0,rampExtension:0,lostGear:damage.LostGear);
            ReplayDamage(damage,kestrel.model,default);
            kestrel.ParkedDetail();
        }

        // The outside of somebody else's complete hull, and what moves on it.
        abstract class HullPeer : IDisposable
        {
            private protected readonly CrewShip owner;
            internal readonly KestrelModel model;
            internal readonly GearLeg[] gear=new GearLeg[4];
            internal readonly Footprints.Bearing[] shoes={ new(),new(),new(),new() };
            internal SternGate ramp {get;private protected set;}
            // What a visitor walks up on, there once somebody walks nearby.
            internal BoxCollider stair {get;private protected set;}
            internal BoardingLadder Ladder {get;private protected set;}

            private protected void PoseLadder(float deployment,float pitch,float extension) =>
                Ladder.Pose(float.IsFinite(pitch)?Mathf.Clamp01(pitch):0,deployment>.999f ? 1 : deployment,extension*Ladder.TravelScale);

            private protected HullPeer(CrewShip owner,KestrelModel model)
            {
                this.owner=owner;
                this.model=model;
            }

            internal abstract void Pose(float distanceSquared,float fold,float door,float deployment,float pitch,
                float extension,int lostGear);
            internal virtual void ParkedDetail() { }
            // Drawn together with others of its class from afar, and the parts for
            // close by only hung when somebody comes.
            internal virtual bool Shared => false;
            internal virtual void Complete() { }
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
                            sole.Half,sole.Corner,false,owner.root.rotation*sole.Way,sole.Rim),set.Load(model.Type,travel),Time.deltaTime,
                            soilOnly:model.Type==ShipType.Swift);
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
                    damage.Surveying?damage.Finish(part.Renderer):part.Paint;
                renderer.shadowCastingMode=part.Renderer.shadowCastingMode;
                renderer.renderingLayerMask=part.Renderer.renderingLayerMask;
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
                Ladder?.Dispose();
                ramp?.Dispose();
                foreach(var leg in gear) leg?.Dispose();
            }
        }

        // The same bodies as on the pilot's own hull with a plan, posed by the few
        // numbers that every ship sends: its door, stair, ramp, inner doors and legs.
        abstract class PlanPeer : HullPeer
        {
            private protected readonly ShipRig rig;
            private protected float lastDoor=-1;
            readonly ShipPlan.Solid slope;
            readonly Vector3 shoe;
            internal (Vector3 tip,Vector3 start) StepEnds()
            {
                var body=rig.Body(rig.Plan.stair.body);
                return (body.TransformPoint(rig.Plan.stair.foot),body.TransformPoint(shoe));
            }
            // Where plants have to give way to the treads. From the plan, because the
            // steps are seen long before walking range builds their collider.
            internal (Vector3 center,Vector3 run,float half)? StepSlope
            {
                get
                {
                    if(slope==null) return null;
                    var body=rig.Body(slope.body);
                    return (body.TransformPoint(slope.center),body.TransformDirection(slope.rotation*Vector3.right),slope.size.x*.5f);
                }
            }
            Collider[] solids;
            bool solid,probed;
            readonly int storeSlot;
            float lastDrawer;
            float lastFold=-1;
            private protected int lastLost;
            readonly SillLamp sillLamp;
            readonly TreadLamps treadLamps;
            bool powered,porch;

            private protected PlanPeer(CrewShip owner,KestrelModel model):base(owner,model)
            {
                rig=ShipRig.Of(owner.root,model.Type);
                storeSlot=Joinery.StoreSlot(rig.Plan);
                if(!rig.Plan.FoldingSteps) Ladder=new(owner.root,model.Type);
                // The rendered shoe exists before walking range builds the colliders.
                else
                {
                    slope=rig.Plan.Find(rig.Plan.colliders,
                        s=>s.body==rig.Plan.stair.body && s.name=="Stair slope","stair slope");
                    shoe=BoardingSteps.Shoe(slope);
                    sillLamp=new SillLamp(rig.Root);
                    treadLamps=new TreadLamps(rig.Works);
                }
            }

            public override void Dispose()
            {
                if(stair && owner.game.steps) owner.game.steps.visiting.Remove(stair);
                sillLamp?.Dispose();
                treadLamps?.Dispose();
                base.Dispose();
            }

            // The controls beside its doors, with lamps that tell what the doors do.
            readonly Dictionary<ShipAir.Control,TouchPlate> controls=new();
            void Show(ShipAir.Control control,float stroke)
            {
                if(!controls.TryGetValue(control,out var panel)) controls.Add(control,panel=rig.Control(Leaf(control),false));
                panel?.Show(stroke);
            }

            void Open(ShipAir.Control control,float stroke)
            {
                rig.Open(Leaf(control),Mathf.SmoothStep(0,1,stroke));
                Show(control,stroke);
            }

            string Leaf(ShipAir.Control control) => control==ShipAir.Control.Ramp && model.Type==ShipType.Swift ? RoofWindow.Leaf : model.Type.Air.Leaf(control);

            private protected void Inner(int peer,in CrewFrame frame)
            {
                if(model.Type==ShipType.Swift) Open(ShipAir.Control.Ramp,frame.RampProgress);
                Open(ShipAir.Control.Engineering,frame.BayProgress);
                if(Leaf(ShipAir.Control.Cargo)!=null) Open(ShipAir.Control.Cargo,frame.CargoDoorProgress);
                Open(ShipAir.Control.WetRoom,frame.WetProgress);
                // The outside door only gets a new stroke when it moves.
                powered=frame.Power>0;
                porch=powered && owner.game.Crew.Get<CrewSystems>()?.IsOn(peer,"Porch",false)==true;
                foreach(var plate in controls.Values) plate?.PowerDoor(powered);
                if(storeSlot<0 || owner.game.Crew.Get<CrewSystems>() is not { } systems ||
                    !systems.TryStroke(peer,storeSlot,out float progress) || progress==lastDrawer) return;
                lastDrawer=progress;
                rig.Drawer(Mathf.SmoothStep(0,1,progress));
            }

            internal override void Pose(float distanceSquared,float fold,float door,float deployment,float pitch,
                float extension,int lostGear)
            {
                bool walk=owner.game.Outside && !owner.game.InOrbit && distanceSquared<35*35;
                if(walk && solids==null)
                {
                    rig.Solidify(owner.root,model.Type.Walls.Plates);
                    if(rig.Plan.FoldingSteps) stair=rig.Solid(rig.Plan.stair.body,"Steps");
                    solids=owner.root.GetComponentsInChildren<Collider>(true);
                }
                if(walk!=solid)
                {
                    solid=walk;
                    foreach(var shape in solids) if(shape) shape.enabled=walk;
                    if(stair)
                    {
                        if(walk) owner.game.steps.visiting[stair]=(owner.root,model.Type);
                        else owner.game.steps.visiting.Remove(stair);
                    }
                }
                if(lastDoor!=door)
                {
                    if(rig.Works!=null) rig.Open(Leaf(ShipAir.Control.Hatch),door);
                    else rig.Body("Crew door").localPosition=BoardingSteps.Plug(door);
                    Show(ShipAir.Control.Hatch,door);
                    lastDoor=door;
                }
                if(deployment>.999f) deployment=1;
                // The host sends its rails in the place of a stair's slope.
                if(Ladder!=null) PoseLadder(deployment,pitch,extension);
                else
                {
                    BoardingSteps.Fold(rig,deployment,extension,deployment==1,walk ? stair : null);
                    sillLamp.Show(powered && door>0 && BoardingSteps.Treadless(deployment,extension));
                    treadLamps.Show(porch && BoardingSteps.TreadsDown(deployment,extension));
                }

                bool probe=!owner.game.InOrbit && distanceSquared<85*85 && fold<.1f;
                for(int i=0;i<gear.Length;i++)
                {
                    bool first=gear[i]==null;
                    if(first)
                    {
                        // Legs with channels are posed for the far levels too. Others have meshes to build.
                        if(rig.Works==null && distanceSquared>500*500) continue;
                        gear[i]=RoundGear.Leg(rig,model,i,false);
                    }
                    bool present=(lostGear&(1<<i))==0;
                    bool changed=((lostGear^lastLost)&(1<<i))!=0;
                    if(first || changed) gear[i].Deploy(present);
                    gear[i].Solid(present && walk && (fold<.1f || gear[i] is HeronLeg));
                    if(!present) shoes[i].Release(owner.game);
                    if(!present || !first && !changed && !probe && !probed && fold==lastFold) continue;
                    Stand(i,probe,fold);
                }
                lastFold=fold;
                lastLost=lostGear;
                probed=probe;
            }
        }

        // A hull with channels. Every level hangs on her bodies.
        sealed class ChannelPeer : PlanPeer
        {
            internal float StepLift => rig.Works["steps lift"];
            GroupDetail detail;
            readonly WellMotion wellMotion=new();

            readonly HeronModel.LinesOnDeck lines;
            readonly ShipCargo hold;
            readonly HullCrowd crowd;
            readonly List<(MeshRenderer lens,uint bit,Color glow)> lenses=new();
            static readonly uint landing=1u<<CabinSystems.SwitchIndex("Landing");
            uint powered;

            void Shine(MeshRenderer lens,uint bit,Color glow)
            {
                lens.GetPropertyBlock(owner.block);
                owner.block.SetColor("_EmissionColor",(powered&bit)!=0 ? glow : Color.black);
                lens.SetPropertyBlock(owner.block);
            }

            void Switches(uint switches)
            {
                uint changed=powered^switches;
                if(changed==0) return;
                powered=switches;
                foreach(var (lens,bit,glow) in lenses)
                    if((changed&bit)!=0) Shine(lens,bit,glow);
            }

            internal override bool Shines(Renderer part)
            {
                foreach(var lamp in lenses) if(lamp.lens==part) return true;
                return base.Shines(part);
            }

            internal ChannelPeer(CrewShip owner,KestrelModel model):base(owner,model)
            {
                detail=new(rig.Works.Plan.levels);
                crowd=HullCrowd.For(owner.game,model);
                if(crowd!=null) return;
                var drill=model.GetComponent<TurnstoneModel>();
                var builder=model.Works as HeronModel;
                if(builder)
                {
                    lines=new HeronModel.LinesOnDeck(rig.Works);
                    hold=new ShipCargo();
                }
                var copies=drill || builder ? new Dictionary<MeshRenderer,MeshRenderer>() : null;
                var known=new Dictionary<MeshRenderer,KestrelModel.Part>();
                foreach(var part in model.Parts) known.Add(part.Renderer,part);
                foreach(var shown in model.Works.All)
                {
                    if(copies!=null && copies.TryGetValue(shown.Skin,out var renderer))
                    {
                        detail.Add(shown.Level,shown.Path,rig.Works.At(shown.Body),renderer);
                        continue;
                    }
                    renderer=Hang(shown,known,builder);
                    copies?.Add(shown.Skin,renderer);
                }
                if(drill) wellMotion.Remote=new TurnstoneModel.WellCopy(drill,rig,copies);
            }

            MeshRenderer Hang(in ChannelHull.Shown shown,Dictionary<MeshRenderer,KestrelModel.Part> known,HeronModel builder=null)
            {
                var body=rig.Works.At(shown.Body);
                MeshRenderer renderer;
                if(known.TryGetValue(shown.Skin,out var part))
                {
                    renderer=Dress(part,body);
                    owner.BindDamage(part,renderer,model.Type.Skin);
                }
                else
                {
                    var shape=Child(body,shown.Skin.name).gameObject;
                    shape.transform.SetLocalPositionAndRotation(shown.Skin.transform.localPosition,shown.Skin.transform.localRotation);
                    var mesh=shown.Skin.GetComponent<MeshFilter>().sharedMesh;
                    shape.AddComponent<MeshFilter>().sharedMesh=builder && mesh==builder.LinesMesh ? lines.cables : mesh;
                    renderer=shape.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial=owner.game.damage.Finish(shown.Skin);
                    renderer.shadowCastingMode=shown.Skin.shadowCastingMode;
                    renderer.renderingLayerMask=shown.Skin.renderingLayerMask;
                }
                if(model.Works is SwiftModel swift && swift.Lenses.TryGetValue(renderer.sharedMaterial,out var lamp))
                {
                    lenses.Add((renderer,lamp.bit,lamp.glow));
                    Shine(renderer,lamp.bit,lamp.glow);
                }
                renderer.gameObject.SetActive(shown.Skin.gameObject.activeSelf);
                detail.Add(shown.Level,shown.Path,body,renderer);
                return renderer;
            }

            // A few parts a frame for all ships together, so nobody feels them come.
            const int Batch=24;
            [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
            static int batchFrame,batchLeft;
            readonly HullCrowd.Berth berth=new();
            readonly List<GameObject> hung=new();
            int level=-1;
            bool met;

            internal override bool Shared => crowd!=null;
            internal override void Complete() { if(crowd!=null) Hang(crowd.Close.Count); }

            void Hang(int parts)
            {
                for(;parts>0 && hung.Count<crowd.Close.Count;parts--)
                {
                    var renderer=Hang(crowd.Close[hung.Count],crowd.Known);
                    renderer.SetShaderUserValue(owner.coat?.Value??0);
                    hung.Add(renderer.gameObject);
                }
            }

            void Strip()
            {
                foreach(var part in hung) UnityEngine.Object.Destroy(part);
                hung.Clear();
                lenses.Clear();
                owner.damageParts.Clear();
                detail=new(rig.Works.Plan.levels);
            }

            // Close by each group of parts chooses its level. From where one level does for
            // the whole ship, she is a row in the table of her class.
            void Share(Vector3 eye,float grain)
            {
                float metres=crowd.Distance(owner.root,eye);
                int next=crowd.Choose(metres,grain,level);
                // Dents and holes are in the full level alone.
                if(detail.Torn && metres<(level<0 ? Simple : Simple-12)) next=-1;
                if(next<0 && !met) Complete();
                met=true;
                if(next<0 || metres<crowd.Edge(grain)+HullCrowd.Ahead)
                {
                    if(batchFrame!=Time.frameCount) (batchFrame,batchLeft)=(Time.frameCount,Batch);
                    int before=hung.Count;
                    Hang(batchLeft);
                    batchLeft-=hung.Count-before;
                }
                else if(metres>Simple && hung.Count>0 && !owner.remoteHull) Strip();
                if(next<0 && hung.Count==crowd.Close.Count)
                {
                    detail.Refresh(eye,grain);
                    next=detail.Whole;
                }
                else
                {
                    detail.Force(crowd.First);
                    if(next<0) next=crowd.First;
                }
                level=next;
                if(level>=0) crowd.Show(berth,owner.root,rig.Works,lastLost,level,owner.coat?.Value??0,powered);
            }

            public override void Dispose()
            {
                crowd?.Leave(berth);
                wellMotion.Dispose();
                hold?.Dispose();
                if(lines!=null) UnityEngine.Object.Destroy(lines.cables);
                base.Dispose();
            }

            readonly float[] shafts={ 90,90,90,90 };

            internal override void Aft(int peer,in CrewFrame frame,CourierManifest manifest,float dt,CrewDamage.Snapshot damage)
            {
                Inner(peer,frame);
                if(model.Type==ShipType.Swift)
                {
                    owner.game.Foam?.CarryDoorSeals(peer,rig,model.Type);
                    uint switches=owner.game.Crew.Get<CrewSystems>()?.PoweredSwitches(peer)??0;
                    Switches((switches&~landing)|(frame.Lights ? landing : 0));
                }
                if(hold!=null)
                {
                    hold.Present(owner.game,owner.root,model,manifest,peer,dt,rig);
                    lines.Hang();
                }
                if(model.Type==ShipType.Turnstone)
                {
                    var well=owner.game.Crew.Get<CrewWells>()?.See(peer)??default;
                    wellMotion.Show(rig,null,well,dt,frame);
                    wellMotion.Outside(owner.game,well,frame,dt);
                }
                if(model.Type.Turning)
                    ShipJoints.Follow(rig.Works,shafts,frame.Engine && !frame.Landed ? Mathf.Clamp(frame.Translation.z,-1,1) : 0,frame.Orbit,dt);
                ParkedDetail();
            }

            internal override void ParkedDetail()
            {
                var eyes=owner.game.eyes;
                detail.Torn=owner.applied is { } state && (state.Strikes.Length>0 || state.Scour.Any);
                float grain=2000*Mathf.Tan(.5f*Mathf.Deg2Rad*eyes.fieldOfView)/Mathf.Max(1,eyes.pixelHeight);
                if(crowd!=null) Share(eyes.transform.position,grain);
                else detail.Refresh(eyes.transform.position,grain);
            }
        }

        sealed class DrayPeer : PlanPeer
        {
            public override void Dispose()
            {
                cargo?.Dispose();
                base.Dispose();
            }

            static readonly float[] outer={30}, inner={12,60};
            // By level. Only the full one can show dents, so a struck hull keeps it.
            readonly List<MeshRenderer>[] skins={new(),new()};
            readonly List<(MeshRenderer renderer,HullLevels.Part room)>[] rooms=new List<(MeshRenderer,HullLevels.Part)>[2];
            int skin,fitout=2;
            readonly List<RollerBlind> blinds;
            HullLevels.Part shown;
            ShipCargo cargo;

            internal DrayPeer(CrewShip owner,KestrelModel model):base(owner,model)
            {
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

            internal override void ParkedDetail() =>
                Detail(HullLevels.Seen(HullLevels.Close(owner.root,owner.game),false,false,false));

            // Coarser from afar, and the rooms only as far as a glance through the
            // glass or an open door can reach.
            void Detail(HullLevels.Part seen)
            {
                var eye=owner.root.InverseTransformPoint(owner.game.eyes.transform.position);
                float metres=HullLevels.Distance(model.Type,eye);
                bool struck=owner.applied is { } damage && (damage.Strikes.Length>0 || damage.Scour.Any);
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

            internal override void Aft(int peer,in CrewFrame frame,CourierManifest manifest,float dt,CrewDamage.Snapshot damage)
            {
                if(ramp.Progress!=frame.RampProgress || ramp.SlopeDegrees!=frame.RampSlope) ramp.Pose(frame.RampProgress,frame.RampSlope);
                if((owner.root.position-owner.game.eyes.transform.position).sqrMagnitude<85*85) ramp.Bed(owner.game,frame.Landed,dt);
                else ramp.Depart(owner.game);
                Detail(HullLevels.Seen(lastDoor>0 || HullLevels.Close(owner.root,owner.game),!ramp.Safe,
                    frame.CargoDoorProgress>0,frame.BayProgress>0));
                if(fitout>1) return;
                if((shown&HullLevels.Part.Hold)!=0) (cargo??=new()).Present(owner.game,owner.root,model,manifest,peer,dt,rig);
                Inner(peer,frame);
                var systems=owner.game.Crew.Get<CrewSystems>();
                for(int i=0;i<blinds.Count;i++)
                    blinds[i].Pose(systems!=null && systems.TryStroke(peer,Joinery.CutterFittings+i,out float drawn) ? drawn : blinds[i].Progress);
            }
        }
    }
}
