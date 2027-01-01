using System;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;
using PumpAction=Heliopause.GroundTool.PumpAction;

namespace Heliopause
{
    // One deployed pump and pillow per expedition. Old saves have a bore intake.
    [Serializable]
    internal struct GroundPump
    {
        internal const int Capacity=1200000, Litres=5;
        // Half a second gives exactly 2075 g. A quarter loses half a gram.
        internal const float KW=2, Step=.5f;
        public Perch Site;
        public Pool Bed;
        public Vector3 Intake;
        public int Grams;
        public bool Set, Plugged, Surface;
        internal readonly bool Laid => Bed.Kind==Pool.Oil;
        internal readonly bool Valid => Grams is >=0 and <=Capacity &&
            (!Surface || Set && Laid && Bed.Seep) &&
            (!Set ? Grams==0 && !Plugged && Bed.Kind==0 :
                Site.Valid && Site.World==0 && !Site.Sunk &&
                (Laid ? Bed.Valid && Intake.sqrMagnitude<=64 : Bed.Kind==0 && !Plugged));

        // Ideal static suction head. kPa to Pa, grams per litre equal kg/m3.
        internal static float Limit(float level,float storm)
        {
            var air=WorldAtmosphere.Sample(0,level,storm);
            return 1000*air.PressureKPa/(Pool.Density(Pool.Oil)*air.Gravity);
        }

        internal readonly double East => Site.East+(Site.Pose*Intake).x;
        internal readonly double North => Site.North+(Site.Pose*Intake).z;
        internal readonly float Lift => Site.Level+GroundKit.Suction.At.y-OceanWorld.IntactHeight(0,East,North,0)+Bed.Depth;

        // Sample the actual void, including later backfill. Stop at the
        // first obstruction, even when another tunnel lies below it.
        internal readonly float OpenDepth(float lift)
        {
            float depth=0;
            while(depth<lift)
            {
                if(GroundLedger.Gap(0,East,Site.Level+GroundKit.Suction.At.y-depth,North) is not float gap || gap<=0) break;
                depth+=Mathf.Clamp(gap,.04f,.4f);
            }
            return Mathf.Min(depth,lift);
        }

        internal int Draw(PoolStore store,int steps)
        {
            if(!Plugged || !Laid || store.Survey!=PoolStore.Replay.Local || steps<=0) return 0;
            int used=store.Used(Bed);
            int amount=Math.Min(Math.Min(Capacity-Grams,Bed.Stock-used),
                (int)(Math.Min(steps,2)*Step*Litres*Pool.Density(Bed.Kind)));
            if(amount<=0) return 0;
            Grams+=amount;
            store.SetUsed(Bed,used+amount);
            return amount;
        }
    }

    sealed partial class GroundTool
    {
        ref GroundPump PumpKit => ref game.Drill.Portable;
        float pumpTime;
        readonly GroundPumpDrive drive=new();
        GroundPumpView pumpView;

        internal bool Cable(out Vector3 end)
        {
            end=default;
            if(!game.Model || game.Lost || !HomeField.Lying(game) || game.PilotSpeed>.3f ||
                Tripod?.Connected==true || game.Home.Fed(game.FreightPeer)!=null || !PumpKit.Site.Locate(game,out var pose)) return false;
            end=Quaternion.Inverse(pose.rotation)*(game.Hull.Port.CableEnd-pose.position);
            return end.magnitude<=HomeCable.Length;
        }

        (string status,string action,bool motor) pumpReading;
        string pumpHint;

        string PumpHint(string status,string action=null,bool motor=false)
        {
            if(pumpHint!=null && pumpReading==(status,action,motor)) return pumpHint;
            pumpReading=(status,action,motor);
            const string load="Pillow tank";
            if(motor) return pumpHint=$"{status}   {load}   E   {action}";
            return pumpHint=action==null?$"{load}   {status}":$"{load}   {status}   {action}";
        }

        void PumpTick(Hands hands,float dt)
        {
            ref var kit=ref PumpKit;
            bool host=game.Crew?.Active!=true || game.Crew.IsHost;
            if(kit.Set && host && kit.Plugged && !Cable(out _))
            {
                kit.Plugged=false;
                game.Drill.Shake=false;
                game.CrewNotice("Pump cable pulled loose");
            }
            if(!kit.Set)
            {
                if(pumpView!=null) pumpView.Visible=false;
                pumpTime=0;
                drive.Reset();
            }
            else if(!kit.Site.Locate(game,out var pose))
            {
                pumpView?.Dispose();
                pumpView=null;
                pumpTime=0;
                drive.Reset();
            }
            else
            {
                if(host && dt>0 && !game.Paused)
                {
                    pumpTime+=Mathf.Min(1,dt);
                    int steps=(int)(pumpTime/GroundPump.Step);
                    if(steps>0)
                    {
                        pumpTime-=steps*GroundPump.Step;
                        PumpStep(steps);
                    }
                }
                if((pose.position-game.eyes.transform.position).sqrMagnitude<150*150)
                {
                    pumpView??=new GroundPumpView(game.weather.transform);
                    pumpView.Visible=true;
                    var facing=game.Hull.Port.Facing;
                    int peer=game.Drill.PumpShip;
                    if(kit.Plugged && peer!=game.FreightPeer && game.Crew?.Pilot(peer)?.Hull is ShipType hull &&
                        game.Crew.DeckPose(peer,out _,out var turn)) facing=turn*hull.Port.Facing;
                    var way=Quaternion.Inverse(pose.rotation)*facing*Vector3.forward;
                    pumpView.Show(game.eyes,kit,pose,game.Drill.Drop,game.Drill.Shake,game.Drill.Lead,way);
                }
                else { pumpView?.Dispose(); pumpView=null; }
            }
            if(hands==null || game.Crew?.Visiting==true || FillingOil ||
                !game.Outside || !Inventory.OnFoot(game) || game.Pack.Open || game.Paused || game.InOrbit ||
                game.Exterior || game.Walk?.Floating==true || game.Prompt.Length!=0 || OceanWorld.World!=0) return;
            var eye=game.eyes.transform;
            bool use=hands.Down(Act.Use);
            void Operate(PumpAction action,Perch site,Vector3 mouth=default)
            {
                var pack=game.Pack;
                int slot=action switch
                {
                    PumpAction.Place=>Array.FindIndex(pack.Store.Slots,0,Inventory.BeltSize,s=>s.Item==Tool.OilPump),
                    PumpAction.Pack=>pack.Store.Free(Tool.OilPump),
                    PumpAction.Fill=>pack.CanisterSlot,
                    _=>0
                };
                if(slot<0) { game.CrewNotice("Make room for the pump"); return; }
                if(action is PumpAction.Place or PumpAction.Pack or PumpAction.Fill && pack.Store.Reserved==slot) return;
                if(!host)
                {
                    game.Crew.Get<CrewWells>().Operate(action,site,mouth,slot);
                    return;
                }
                game.CrewNotice(ApplyPump(action,site,mouth,ref pack.Store.Slots[slot]));
                if(action==PumpAction.Place && pack.Store.Slots[slot].Empty) pack.Stow();
                if(action is PumpAction.Place or PumpAction.Pack or PumpAction.Fill) pack.Store.Revision++;
            }
            if(!kit.Set)
            {
                if(game.Pack.Held!=Tool.OilPump || game.Tools.Current!=Tool.OilPump) return;
                if(!Physics.Raycast(eye.position,eye.forward,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    || !GroundBed.Terrain(hit.collider) || (game.Rotation*hit.normal).y<.95f)
                {
                    TreePrompt="Aim at level ground for the oil pump";
                    return;
                }
                var site=Perch.Capture(game,hit.point,Quaternion.identity);
                var forward=Vector3.ProjectOnPlane(game.Rotation*eye.forward,Vector3.up);
                site.Pose=forward.sqrMagnitude<.001f?Quaternion.identity:Quaternion.LookRotation(forward);
                if(!site.Valid || !site.Locate(game,out var preview)) return;
                pumpView??=new GroundPumpView(game.weather.transform);
                pumpView.Visible=true;
                pumpView.Show(game.eyes,new GroundPump { Set=true, Site=site },preview,0,false,default);
                TreePrompt="E   Place oil pump and pillow tank";
                if(use) Operate(PumpAction.Place,site);
                return;
            }
            if(!kit.Site.Locate(game,out var at)) return;
            var back=Quaternion.Inverse(at.rotation);
            var ray=new Ray(back*(eye.position-at.position),back*eye.forward);
            bool tank=new Bounds(GroundPumpView.Tank,new Vector3(1.9f,.85f,2.85f)).IntersectRay(ray,out float d) && d<3;
            bool pump=new Bounds(Vector3.up*.18f,new Vector3(.62f,.45f,.5f)).IntersectRay(ray,out d) && d<3;
            if(!tank && !pump)
            {
                if(ray.direction.y>=-.05f) return;
                // Terrain hits are projected onto the pump plane. A 4 m ray
                // must reach within 8 m of the pump and within 1 m of a laid intake.
                var offset=new Vector2(ray.origin.x,ray.origin.z);
                if(offset.sqrMagnitude>(8+4)*(8+4)) return;
                if(kit.Laid && (offset-new Vector2(kit.Intake.x,kit.Intake.z)).sqrMagnitude>(1+4)*(1+4)) return;
                float distance=-ray.origin.y/ray.direction.y;
                var mouth=ray.GetPoint(distance);
                if(Physics.Raycast(eye.position,eye.forward,out var ground,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    && GroundBed.Terrain(ground.collider))
                {
                    mouth=back*(ground.point-at.position);
                    mouth.y=0;
                    distance=ground.distance;
                }
                if(distance is <0 or >4 || mouth.sqrMagnitude is <.36f or >64) return;
                if(kit.Laid && (mouth-kit.Intake).sqrMagnitude>1) return;
                if(!kit.Plugged)
                {
                    TreePrompt=kit.Laid?(host || game.Crew.Pilot(0)==null?"E   Plug power cable into ship":"E   Plug power cable into host ship"):
                        "E   Lay hose on wet oil or lower into hole";
                    if(use) Operate(kit.Laid?PumpAction.Plug:PumpAction.Lower,kit.Site,mouth);
                    return;
                }
            }
            string status=kit.Grams==GroundPump.Capacity?"Tank full":
                !kit.Laid?(kit.Grams>0?"Hose recovered":"Aim at a seep or hole"):
                !kit.Plugged?"No power":GroundPumpDrive.Status(game.Drill);
            if(tank)
            {
                int slot=game.Pack.CanisterSlot;
                if(slot<0)
                {
                    TreePrompt=PumpHint(status,"Put a canister on your belt to fill it");
                    return;
                }
                ref var can=ref game.Pack.Store.Slots[slot];
                int grams=Math.Min(kit.Grams,ItemStack.OilCapacity-(int)can.Charge);
                TreePrompt=PumpHint(status,grams>0?"E   Fill canister":kit.Grams==0?"Empty":"Canister full");
                if(use && grams>0) Operate(PumpAction.Fill,kit.Site);
            }
            else if(pump)
            {
                var action=kit.Plugged?PumpAction.Unplug:kit.Laid?PumpAction.Lift:PumpAction.Pack;
                string label=action==PumpAction.Unplug?"Unplug":action==PumpAction.Lift?"Lift hose":"Pack pump";
                bool blocked=!kit.Laid && kit.Grams>0;
                TreePrompt=blocked?PumpHint("Empty the pillow tank into canisters to pack"):
                    PumpHint(status,label,motor:true);
                if(use && !blocked) Operate(action,kit.Site);
            }
            else TreePrompt=PumpHint(status);
        }

        // Wire value 32 was placement. Leave it unused for older guests.
        internal enum PumpAction : byte { Lower=33, Plug, Unplug, Lift, Pack, Fill, Place }

        internal string ApplyPump(PumpAction action,Perch site,Vector3 mouth,ref ItemStack can) =>
            drive.Apply(game.Drill,action,site,mouth,ref can,action==PumpAction.Plug && Cable(out var lead)?lead:null,
                game.weather.Airflow.PressureSeverity);

        internal void PumpStep(int steps)
        {
            var drill=game.Drill;
            if(drill.Portable.Plugged && !Cable(out drill.Lead)) { drill.Shake=false; return; }
            if(!drive.Inspect(drill,game.weather.Airflow.PressureSeverity) || steps<=0) return;
            if(!GroundPumpDrive.Pay(game.Power,steps)) drill.PumpStatus="No ship power";
            else drive.PaidStroke(drill,steps);
        }
    }

    // The same hose, head and tank limits apply with or without a scene.
    internal sealed class GroundPumpDrive
    {
        static readonly string Rate=$"{GroundPump.Litres} L/s";
        internal static string Status(Drilling drill) => drill.PumpStatus==Rate?"Pumping":drill.PumpStatus;

        int sampledCuts=-1;
        double sampledEast, sampledNorth;
        float sampledLift, sampledDepth;

        internal void Reset() => sampledCuts=-1;

        internal static bool Pay(PowerSupply power,int steps)
        {
            double cost=GroundPump.KW*GroundPump.Step*steps/3600d;
            return power.ServiceBudget>=cost && power.Give(cost)==cost;
        }

        // Never reinterpret a late unplug as a request to lift or pack.
        internal string Apply(Drilling drill,PumpAction action,Perch site,Vector3 mouth,ref ItemStack can,Vector3? lead,float storm)
        {
            ref var kit=ref drill.Portable;
            const string changed="Pump changed. Aim again";
            if(action==PumpAction.Place && !kit.Set && site.Valid && !site.Sunk && site.World==0 && can.Item==Tool.OilPump)
            {
                can=default;
                kit=new GroundPump { Set=true, Site=site };
                Inspect(drill,storm);
                return "Pump placed. Aim at wet oil or a drilled hole and press E";
            }
            if(!kit.Set || !kit.Site.Same(site)) return changed;
            switch(action)
            {
                case PumpAction.Fill when can.Item==Tool.Canister:
                    int grams=Math.Min(kit.Grams,ItemStack.OilCapacity-(int)can.Charge);
                    if(grams<=0) return kit.Grams==0?"Pillow empty":"Canister full";
                    can.Charge+=grams;
                    kit.Grams-=grams;
                    return $"Took {grams} g of light oil";
                case PumpAction.Unplug when kit.Plugged:
                    kit.Plugged=false;
                    Inspect(drill,storm);
                    return "Pump unplugged";
                case PumpAction.Lift when kit.Laid && !kit.Plugged:
                    kit.Bed=default;
                    kit.Surface=false;
                    Inspect(drill,storm);
                    return "Hose recovered";
                case PumpAction.Pack when !kit.Laid && kit.Grams==0:
                    if(!can.Empty) return "Make room for the pump";
                    can=ItemStack.Of(Tool.OilPump);
                    kit=default;
                    return "Pump packed";
                case PumpAction.Plug when kit.Laid && !kit.Plugged && (mouth-kit.Intake).sqrMagnitude<=1:
                    if(!lead.HasValue) return "Need a parked ship with a free port within 30 m";
                    drill.Lead=lead.Value;
                    kit.Plugged=true;
                    Inspect(drill,storm);
                    return Status(drill);
                case PumpAction.Lower when !kit.Laid: break;
                default: return changed;
            }
            // A rod leaves a narrow opening. Centre the strainer on the
            // closest vertical cut under the cursor, then test the void.
            var offsetOnWorld=kit.Site.Pose*mouth;
            double x=kit.Site.East+offsetOnWorld.x,z=kit.Site.North+offsetOnWorld.z;
            if(mouth.sqrMagnitude is <.36f or >64) return "Aim beside the pump";
            if(Drilling.Wet(drill.Seep(0,x,z)))
            {
                kit.Bed=drill.Vent(0,x,z);
                kit.Intake=mouth;
                kit.Surface=true;
                Inspect(drill,storm);
                return "Hose on seep. Press E at the hose to plug the power cable into the ship";
            }
            float nearest=.32f*.32f;
            foreach(var cut in GroundLedger.Bores(0,x,z,.32f))
            {
                if(cut.run.y>=0 || cut.run.x!=0 || cut.run.z!=0) continue;
                var delta=new Vector3((float)(cut.x-x),0,(float)Math.IEEERemainder(cut.z-z,2*Math.PI*OceanWorld.RadiusOf(0)));
                if(delta.sqrMagnitude>=nearest) continue;
                nearest=delta.sqrMagnitude;
                mouth=Quaternion.Inverse(kit.Site.Pose)*(offsetOnWorld+delta);
            }
            if(mouth.sqrMagnitude is <.36f or >64) return "Aim at a hole beside the pump";
            var next=kit;
            next.Intake=mouth;
            var point=new Heliopause.Place(0,next.East,next.North,0);
            if(!drill.Finder.Near(point,out var bed,out var offset) || bed.Kind!=Pool.Oil || offset.magnitude>bed.Radius)
                return "No oil under this hole";
            kit.Intake=mouth;
            kit.Bed=bed;
            Inspect(drill,storm);
            if(drill.Drop+.08f<Mathf.Min(kit.Lift,GroundPump.Limit(site.Level,storm)))
            {
                kit.Bed=default;
                return "No open hole to the oil. Aim at a wet seep or drill down";
            }
            return "Hose lowered. Press E at the hose to plug the power cable into the ship";
        }

        bool tooDeep;

        internal void PaidStroke(Drilling drill,int steps)
        {
            drill.Shake=tooDeep;
            if(!tooDeep) drill.Portable.Draw(drill.Store,steps);
        }

        // True when the motor needs a paid stroke, including a stalled suction head.
        internal bool Inspect(Drilling drill,float storm)
        {
            ref var kit=ref drill.Portable;
            drill.Shake=false;
            if(!kit.Laid || kit.Surface) drill.Drop=0;
            if(!kit.Laid) { drill.PumpStatus="Aim at a seep or hole"; return false; }
            if(kit.Grams==GroundPump.Capacity) { drill.PumpStatus="Tank full"; return false; }
            if(drill.Store.Used(kit.Bed)>=kit.Bed.Stock || kit.Surface && !Drilling.Wet(drill.Seep(0,kit.East,kit.North)))
            {
                drill.PumpStatus="No oil at hose";
                return false;
            }
            float lift=kit.Surface?0:Mathf.Max(0,kit.Lift);
            float limit=GroundPump.Limit(kit.Site.Level,storm);
            // A narrow rod bore needs many gap queries. Reuse the column until
            // an edit, a new intake or a change in required head.
            float check=Mathf.Min(lift,limit);
            int cuts=GroundLedger.Log(0)?.Count??0;
            if(sampledCuts!=cuts || sampledEast!=kit.East || sampledNorth!=kit.North || sampledLift!=check)
            {
                sampledDepth=kit.OpenDepth(check);
                sampledCuts=cuts;
                sampledEast=kit.East;
                sampledNorth=kit.North;
                sampledLift=check;
            }
            float openDepth=sampledDepth;
            drill.Drop=openDepth;
            if(openDepth+.08f<check) { drill.PumpStatus="No open hole to the oil"; return false; }
            if(!kit.Plugged) { drill.PumpStatus="No power"; return false; }
            tooDeep=lift>limit;
            drill.PumpStatus=tooDeep?"Oil too deep. Try a wet seep":Rate;
            return true;
        }
    }
}
