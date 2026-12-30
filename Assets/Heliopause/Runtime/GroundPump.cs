using System;
using UnityEngine;
using PumpAction=Heliopause.GroundTool.PumpAction;

namespace Heliopause
{
    // One pump and pillow belong to the expedition. The canister is the
    // handle for deploying the kit and taking oil away from the pillow.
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
        public bool Set, Plugged;
        internal readonly bool Laid => Bed.Kind==Pool.Oil;
        internal readonly bool Valid => Grams is >=0 and <=Capacity &&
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
            end=Quaternion.Inverse(pose.rotation)*(game.Hull.Port.Contact-pose.position);
            return end.magnitude<=HomeCable.Length;
        }

        void PumpTick(Hands hands,float dt)
        {
            ref var kit=ref PumpKit;
            bool host=game.Crew?.Active!=true || game.Crew.IsHost;
            if(kit.Set && host && kit.Plugged && !Cable(out _))
            {
                kit.Plugged=false;
                game.CrewNotice("Pump cable pulled loose");
            }
            if(!kit.Set || !kit.Site.Locate(game,out var pose))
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
                    pumpView.Show(kit,pose,game.Drill.Drop,game.Drill.Shake,game.Drill.Lead);
                }
                else { pumpView?.Dispose(); pumpView=null; }
            }
            if(hands==null || game.Crew?.Visiting==true || game.Pack.Held!=Inventory.Tool.Canister || game.Tools.Current!=Inventory.Tool.Canister ||
                !game.Outside || !Inventory.OnFoot(game) || game.Pack.Open || game.Paused || game.InOrbit ||
                game.Exterior || game.Walk?.Floating==true || game.Prompt.Length!=0 || OceanWorld.World!=0) return;
            var eye=game.eyes.transform;
            bool use=hands.Down(Act.Use);
            void Operate(PumpAction action,Perch site,Vector3 mouth=default)
            {
                int slot=game.Pack.CanisterSlot;
                if(slot<0) return;
                if(!host)
                {
                    game.Crew.Get<CrewWells>().Operate(action,site,mouth,slot);
                    return;
                }
                game.CrewNotice(ApplyPump(action,site,mouth,ref game.Pack.Store.Slots[slot]));
                if(action==PumpAction.Fill) game.Pack.Store.Revision++;
            }
            if(!kit.Set)
            {
                if(!Physics.Raycast(eye.position,eye.forward,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    || !GroundBed.Terrain(hit.collider) || (game.Rotation*hit.normal).y<.95f) return;
                TreePrompt="E   Set oil pump and pillow tank";
                if(!use) return;
                var forward=Vector3.ProjectOnPlane(game.Rotation*eye.forward,Vector3.up);
                if(forward.sqrMagnitude<.001f) forward=Vector3.forward;
                var site=Perch.Capture(game,hit.point,Quaternion.Inverse(game.Rotation)*Quaternion.LookRotation(forward));
                if(!site.Valid || site.Sunk) return;
                Operate(PumpAction.Set,site);
                return;
            }
            if(!kit.Site.Locate(game,out var at)) return;
            var back=Quaternion.Inverse(at.rotation);
            var ray=new Ray(back*(eye.position-at.position),back*eye.forward);
            bool tank=new Bounds(GroundPumpView.Tank,new Vector3(1.9f,.85f,2.85f)).IntersectRay(ray,out float d) && d<3;
            bool pump=new Bounds(Vector3.up*.18f,new Vector3(.62f,.45f,.5f)).IntersectRay(ray,out d) && d<3;
            string load=$"{kit.Grams/(float)Pool.Density(Pool.Oil):0.0} L";
            string status=host?drive.Status:!kit.Laid?"Aim hose at a hole":game.Drill.Shake?"Too deep":
                game.Drill.Store.Used(kit.Bed)>=kit.Bed.Stock?"Bed dry":kit.Plugged?"Connected":"Hose lowered";
            if(tank)
            {
                int slot=game.Pack.CanisterSlot;
                if(slot<0) return;
                ref var can=ref game.Pack.Store.Slots[slot];
                int grams=Math.Min(kit.Grams,ItemStack.OilCapacity-(int)can.Charge);
                TreePrompt=$"Pillow   {load}   "+(grams>0?"E   Fill canister":kit.Grams==0?"Empty":"Canister full");
                if(use && grams>0) Operate(PumpAction.Fill,kit.Site);
            }
            else if(pump)
            {
                var action=kit.Plugged?PumpAction.Unplug:kit.Laid?PumpAction.Lift:PumpAction.Pack;
                string label=action==PumpAction.Unplug?"Unplug":action==PumpAction.Lift?"Lift hose":"Pack pump";
                bool blocked=!kit.Laid && kit.Grams>0;
                TreePrompt=$"{status}   {load}   "+(blocked?"Empty pillow first":"E   "+label);
                if(use && !blocked) Operate(action,kit.Site);
            }
            else if(!kit.Plugged && ray.direction.y<-.05f)
            {
                float distance=-ray.origin.y/ray.direction.y;
                var mouth=ray.GetPoint(distance);
                if(distance is <0 or >4 || mouth.sqrMagnitude is <.36f or >64) return;
                if(kit.Laid && (mouth-kit.Intake).sqrMagnitude>1) return;
                TreePrompt=kit.Laid?(host || game.Crew.Pilot(0)==null?"E   Plug pump into ship   ":"E   Plug pump into host ship   ")+status:"E   Lower hose into hole";
                if(use) Operate(kit.Laid?PumpAction.Plug:PumpAction.Lower,kit.Site,mouth);
            }
        }

        internal enum PumpAction : byte { Set=32, Lower, Plug, Unplug, Lift, Pack, Fill }

        internal string ApplyPump(PumpAction action,Perch site,Vector3 mouth,ref ItemStack can) =>
            drive.Apply(game.Drill,action,site,mouth,ref can,action==PumpAction.Plug && Cable(out var lead)?lead:null,
                game.weather.Airflow.PressureSeverity);

        internal void PumpStep(int steps)
        {
            var drill=game.Drill;
            if(drill.Portable.Plugged && !Cable(out drill.Lead)) return;
            if(!drive.Inspect(drill,game.weather.Airflow.PressureSeverity) || steps<=0) return;
            if(!GroundPumpDrive.Pay(game.Power,steps)) drive.Status="Low ship power";
            else if(!drill.Shake) drill.Portable.Draw(drill.Store,steps);
        }
    }

    // The same hose, head and tank limits apply with or without a scene.
    internal sealed class GroundPumpDrive
    {
        int sampledCuts=-1;
        double sampledEast, sampledNorth;
        float sampledLift, sampledDepth;
        internal string Status;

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
            if(action==PumpAction.Set && !kit.Set)
            {
                kit=new GroundPump { Set=true,Site=site };
                Inspect(drill,storm);
                return "Pump set. Aim at a hole and press E to lower the hose";
            }
            if(!kit.Set || !kit.Site.Same(site)) return changed;
            switch(action)
            {
                case PumpAction.Fill:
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
                    Inspect(drill,storm);
                    return "Hose recovered";
                case PumpAction.Pack when !kit.Laid && kit.Grams==0:
                    kit=default;
                    return "Pump packed";
                case PumpAction.Plug when kit.Laid && !kit.Plugged && (mouth-kit.Intake).sqrMagnitude<=1:
                    if(!lead.HasValue) return "Need a parked ship with a free port within 30 m";
                    drill.Lead=lead.Value;
                    kit.Plugged=true;
                    Inspect(drill,storm);
                    return Status;
                case PumpAction.Lower when !kit.Laid: break;
                default: return changed;
            }
            // A rod leaves a narrow opening. Centre the strainer on the
            // closest vertical cut under the cursor, then test the void.
            var offsetOnWorld=kit.Site.Pose*mouth;
            double x=kit.Site.East+offsetOnWorld.x,z=kit.Site.North+offsetOnWorld.z;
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
            if(!drill.Finder.Near(point,out var bed,out var offset) || offset.magnitude>bed.Radius)
                return "No oil under this hole";
            kit.Intake=mouth;
            kit.Bed=bed;
            Inspect(drill,storm);
            return Status+"   E at hose to plug in";
        }

        // True when the motor needs a paid stroke, including a stalled suction head.
        internal bool Inspect(Drilling drill,float storm)
        {
            ref var kit=ref drill.Portable;
            drill.Shake=false;
            drill.Drop=0;
            if(!kit.Laid) { Status="Aim hose at a hole"; return false; }
            float lift=Mathf.Max(0,kit.Lift);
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
            string head=$"Oil {lift:0.0} m   Suction limit {limit:0.0} m";
            Status=head;
            if(!kit.Plugged) return false;
            if(lift>limit)
            {
                drill.Shake=true;
                Status=head+"   Too deep";
                return true;
            }
            if(openDepth+.08f<lift) { Status=$"Hose blocked at {openDepth:0.0} m   "+head; return false; }
            if(kit.Grams==GroundPump.Capacity) { Status="Pillow full"; return false; }
            if(drill.Store.Used(kit.Bed)>=kit.Bed.Stock) { Status="Bed dry"; return false; }
            Status=$"{GroundPump.Litres} L/s   "+head;
            return true;
        }
    }
}
