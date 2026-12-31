using System;
using System.Collections;
using System.IO;
using UnityEngine;
using PumpOrder=Heliopause.GroundTool.PumpAction;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator SharedPump()
        {
            yield return Connect(announce:false);
            (host,guest)=(0,1);
            yield return Wait("landed",()=>!game.Boarding && crew.Me.Frame.Landed,120);
            var drill=game.Drill;
            if(IsHost)
            {
                var port=Perch.Capture(game,game.Hull.Port.Contact,Quaternion.identity);
                var perch=new Perch { Radius=port.Radius,East=port.East+12,North=port.North,Pose=Quaternion.identity };
                perch.Level=OceanWorld.Height(perch.East,perch.North);
                drill.Portable=new GroundPump { Site=perch,Set=true,Grams=17 };
                File.WriteAllText(Path.Combine(Run,"listening"),"");
            }
            yield return Wait("late join sees 17 g",()=>crew.Pilots.Length==2 && drill.Store.SurveyReady && drill.Portable.Grams==17,120);
            var site=drill.Portable.Site;
            var mouth=Vector3.right*2;
            var bed=new Pool { Kind=Pool.Oil,East=(int)Math.Round(site.East+2),North=(int)Math.Round(site.North),Seep=true };
            if(!IsHost)
            {
                if(game.Seat!=Expedition.Station.Walking)
                    yield return Wait("walking",()=>{ if(!game.ChangingSeat && game.Seat!=Expedition.Station.Walking) Hand("Interact"); return !game.ChangingSeat && game.Seat==Expedition.Station.Walking; });
                yield return StandAt(site.East,site.North-1.5);
                game.Pack.Store.Slots[0]=ItemStack.Of(Tool.Canister);
                game.Pack.Use(game,0);
            }
            yield return Wait("guest holding canister outside",()=>Find(1).Frame.Outside && crew.Get<CrewGear>().For(1).Held==Tool.Canister,45);
            yield return Sync("ready");
            var channel=crew.Get<CrewWells>();
            IEnumerator Ask(PumpOrder action,Func<bool> seen,string label)
            {
                if(!IsHost) channel.Operate(action,site,mouth,0);
                if(!IsHost && action==PumpOrder.Fill)
                    Verify(game.Pack.Store.Reserved==0 && !channel.Fill(0,1,site.East,site.North),"pump reserves canister against seep");
                yield return Wait(label,()=>!channel.Operating && seen(),12);
                if(!IsHost) Verify(game.Pack.Store.Reserved==-1,"canister released");
                yield return Sync(label);
            }
            yield return Ask(PumpOrder.Fill,()=>drill.Portable.Grams==0 && (IsHost || game.Pack.Store.Slots[0].Charge==17),"filled");
            if(IsHost)
            {
                drill.Finder.First=bed;
                Verify(GroundLedger.Submit(new GroundChange(GroundKind.Dig,site.East+2,site.Level+1,site.North,
                    new Unity.Mathematics.float3(0,-22,0),.42f,0,world:0)),"shaft");
                game.Pack.Store.Slots[0]=ItemStack.Of(Tool.Tripod);
                var stand=site;
                stand.North+=4;
                game.Cutter.Deploy(stand);
                Verify(game.Cutter.SaveTripod().Valid,"valid tripod for replay");
                game.Cutter.Tripod.Cable();
                Verify(game.Cutter.Tripod.Connected,"tripod takes free port");
            }
            yield return Sync("shaft");
            yield return Ask(PumpOrder.Lower,()=>drill.Portable.Laid,"lowered");
            yield return Ask(PumpOrder.Plug,()=>!drill.Portable.Plugged,"busy");
            if(IsHost)
            {
                game.Cutter.Tripod.Cable();
                drill.Store.SetUsed(bed,bed.Stock-2076);
            }
            yield return Sync("free");
            yield return Ask(PumpOrder.Plug,()=>drill.Portable.Plugged,"plugged");
            yield return Wait("last gram pumped",()=>drill.Portable.Grams==2076 && drill.Store.Used(bed)==bed.Stock);
            if(IsHost)
            {
                game.Cutter.Tripod.Cable();
                Verify(!game.Cutter.Tripod.Connected,"pump keeps port");
                var rig=new WellState { Bed=bed,Phase=Pump.Drawing,Front=1 };
                rig.Clock=rig.Bottom;
                rig.Advance(drill.Store,true,true);
                Verify(rig.Phase==Pump.Dry && rig.Grams==0,"Turnstone cannot take last gram twice");
                // The extended pipe draws instanced spoil in a window.
                // A headless pair still checks both orders on the same ledger.
                if(SystemInfo.supportsInstancing) drill.Own=rig;
                drill.Store.SetUsed(bed,bed.Stock-1);
                rig.Phase=Pump.Drawing;
                rig.Advance(drill.Store,true,true);
                Verify(rig.Grams==1 && drill.Portable.Draw(drill.Store,1)==0 &&
                    drill.Portable.Grams==2076,"Turnstone wins the reverse order");
            }
            if(SystemInfo.supportsInstancing) yield return Wait("Turnstone reads dry",()=>channel.See(0).Phase==Pump.Dry);
            yield return Ask(PumpOrder.Unplug,()=>!drill.Portable.Plugged,"unplugged");
            yield return Ask(PumpOrder.Lift,()=>!drill.Portable.Laid,"lifted");
            yield return Ask(PumpOrder.Pack,()=>drill.Portable.Set && drill.Portable.Grams==2076,"oil blocks packing");
            var prior=crew.ParkedMeter;
            yield return Sync("cut");
            if(IsHost)
            {
                yield return Wait("host transfers remaining oil",()=>drill.Portable.Grams==0);
                crew.CutGuest();
            }
            else channel.Operate(PumpOrder.Fill,site,mouth,0);
            yield return Wait("reconnected with pillow and dry ledger",()=>crew.ParkedMeter!=null && crew.ParkedMeter!=prior &&
                drill.Store.SurveyReady && drill.Portable.Grams==0 && drill.Store.Used(bed)==bed.Stock &&
                (IsHost || game.Pack.Store.Reserved==-1 && game.Pack.Store.Slots[0].Charge==2093),60);
            yield return Ask(PumpOrder.Pack,()=>!drill.Portable.Set,"packed");
            yield return Sync("complete");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
