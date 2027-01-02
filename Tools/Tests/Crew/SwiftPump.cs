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
        // One pump changes hands twice. The guest goes home while the host's
        // Swift is powering the second draw, then rejoins to count the stock.
        IEnumerator SwiftPump()
        {
            yield return Connect(announce:false);
            (host,guest)=(0,1);
            yield return Wait("Swift landed",()=>!game.Boarding && crew.Me.Frame.Landed && game.Hands.Context!=Ctx.Entry,120);
            Verify(game.Hull==ShipType.Swift,"Swift");
            if(IsHost)
            {
                var port=Perch.Capture(game,game.Hull.Port.Contact,Quaternion.identity);
                // Put a full starter seep beside the ship, clear of the hull.
                game.Drill.Finder.First=new Pool { Kind=Pool.Oil,Seep=true,
                    East=(int)Math.Round(port.East)+10,North=(int)Math.Round(port.North)-4 };
                File.WriteAllText(Path.Combine(Run,"listening"),"");
            }
            yield return Wait("shared seep",()=>crew.Pilots.Length==2 && game.Drill.Store.SurveyReady && Seepage.Seep,120);
            var (east,north)=Vent();
            var site=new Perch { East=east-2,North=north,Level=OceanWorld.Height(east-2,north),Pose=Quaternion.identity };
            var mouth=Vector3.right*2;
            Verify(Drilling.Wet(game.Drill.Seep(0,east,north)) && Lost==0,"wet, untouched seep");
            if(game.Seat!=Expedition.Station.Walking)
                yield return Wait("walking",()=>{ if(!game.ChangingSeat && game.Seat!=Expedition.Station.Walking) Hand("Interact"); return !game.ChangingSeat && game.Seat==Expedition.Station.Walking; });
            yield return StandAt(site.East,site.North+(IsHost?1.3:-1.3));
            if(game.Paused) typeof(Expedition).GetMethod("SetPaused",Inside).Invoke(game,new object[]{false});
            GiveCan(0);
            game.Pack.Store.Slots[1]=IsHost?ItemStack.Of(Tool.OilPump):default;
            yield return Wait("both outside",()=>Find(0).Frame.Outside && Find(1).Frame.Outside && InBooks==0,45);
            yield return Sync("ready");

            GroundPump Kit()=>game.Drill.Portable;
            int Pumps(ItemStack[] slots)=>Array.FindAll(slots,s=>s.Item==Tool.OilPump).Length;
            int guestOil=0;
            bool Stock(int owner,int oil)
            {
                if(Lost!=oil || Pumps(game.Pack.Store.Slots)!=(owner==crew.LocalPeer?1:0)) return false;
                // Only the host keeps both packs across a leave and return.
                if(!IsHost) return InCan==guestOil;
                var gear=crew.Get<CrewGear>();
                var captain=gear.For(host).Pack;
                var friend=gear.For(guest).Pack;
                return captain!=null && friend!=null && Pumps(captain)==(owner==host?1:0) &&
                    Pumps(friend)==(owner==guest?1:0) &&
                    captain[0].Charge+friend[0].Charge+Kit().Grams==oil;
            }
            IEnumerator ActOn(bool captain,PumpOrder action,Func<bool> seen)
            {
                if(IsHost==captain)
                {
                    var store=game.Pack.Store;
                    int slot=action switch {
                        PumpOrder.Place=>Array.FindIndex(store.Slots,s=>s.Item==Tool.OilPump),
                        PumpOrder.Pack=>store.Free(Tool.OilPump),
                        _=>0
                    };
                    if(action==PumpOrder.Place)
                    {
                        game.Pack.Use(game,slot);
                        yield return Wait("holding pump",()=>game.Pack.Held==Tool.OilPump && game.Tools.Current==Tool.OilPump);
                    }
                    if(IsHost)
                    {
                        game.Cutter.ApplyPump(action,site,mouth,ref store.Slots[slot]);
                        if(action==PumpOrder.Place) game.Pack.Stow();
                        store.Revision++;
                    }
                    else Wells.Operate(action,site,mouth,slot);
                }
                string label=(captain?"captain-":"friend-")+action;
                yield return Wait(label,()=>!Wells.Operating && seen(),20,()=>$"set {Kit().Set} laid {Kit().Laid} plugged {Kit().Plugged} tank {Kit().Grams} used {Lost} can {InCan}");
                yield return Sync(label);
            }

            int total=0;
            foreach(bool captain in new[]{true,false})
            {
                yield return ActOn(captain,PumpOrder.Place,()=>Kit().Set && Stock(-1,total));
                yield return ActOn(captain,PumpOrder.Lower,()=>Kit().Surface && Kit().Laid);
                yield return ActOn(captain,PumpOrder.Plug,()=>Kit().Plugged && game.Drill.PumpShip==0 &&
                    GroundPumpDrive.Pumping(game.Drill) && Kit().Grams>0 && Lost==total+Kit().Grams);
                if(captain) yield return ActOn(false,PumpOrder.Unplug,()=>!Kit().Plugged);
                else
                {
                    if(IsHost)
                    {
                        yield return Wait("friend left",()=>crew.Pilots.Length==1,60);
                        int before=Kit().Grams;
                        yield return Wait("still drawing",()=>Kit().Grams>before);
                        game.Cutter.ApplyPump(PumpOrder.Unplug,site,mouth,ref game.Pack.Store.Slots[0]);
                        Verify(!Kit().Plugged && Lost==total+Kit().Grams,"host stops the pump alone");
                    }
                    else
                    {
                        crew.Disconnect();
                        yield return Title();
                    }
                    yield return Sync("stopped");
                    if(!IsHost) yield return Connect();
                    yield return Wait("back at the same tank",()=>crew.Pilots.Length==2 && !game.Boarding && game.Drill.Store.SurveyReady &&
                        Kit().Surface && !Kit().Plugged && Kit().Grams>0 && Stock(-1,total+Kit().Grams),90);
                    yield return Sync("returned");
                }
                int drawn=Kit().Grams;
                total+=drawn;
                yield return ActOn(!captain,PumpOrder.Lift,()=>!Kit().Laid && Kit().Grams==drawn);
                if(captain) guestOil=drawn;
                yield return ActOn(!captain,PumpOrder.Fill,()=>Kit().Grams==0 && Stock(-1,total) && (IsHost==captain || InCan==drawn));
                yield return ActOn(!captain,PumpOrder.Pack,()=>!Kit().Set && Stock(captain?guest:host,total));
                Verify(Lost==total,$"one pump, seep lost {Lost} g, cans hold {total} g, local {InCan} g");
                yield return Sync("counted");
            }
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
