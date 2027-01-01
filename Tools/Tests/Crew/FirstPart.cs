using System;
using System.Collections;
using System.Linq;
using System.IO;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        // Neither pilot has ever flown. The host opens a session, builds, leaves and continues.
        IEnumerator FirstPart()
        {
            Verify(!Land.Creative && game.Poor,"a first shared session is a journey");
            Verify(LandingSite.Host.Finds.Length==3 && Strata.BaySchist,"it starts where a new journey does");
            Verify(game.Map.SurfacePinCount(0)==3,"three ore marks on the map");
            Verify(game.Pack.Store.Slots[0].Item==Tool.Grip && game.Pack.Store.Slots[1].Item==Tool.Builder && game.Stores.Empty,"the pack of a new journey");
            Verify(game.QuestPin==Quest.Iron && !game.QuestDone(Quest.Iron),"First iron comes first");
            yield return Wait("180 blocks each",()=>Land.Stock(host)==Expedition.PoorStock && Land.Stock(guest)==Expedition.PoorStock);
            yield return Wait("in play on land",()=>!game.Boarding && crew.Me.Frame.Landed,240);
            yield return Wait("starting guest pack",()=>crew.Get<CrewGear>().For(guest).Pack!=null);
            if(!IsHost)
            {
                if(Strata.Regional(0))
                    Verify(game.GetComponent<Instruments>().StarterRock(out _),"guest has an Iron mark from the landing");
                foreach(var quest in new[]{Quest.Copper,Quest.Canister,Quest.Oil})
                    Verify(game.QuestText((int)quest).Machine!=HomeKind.Printer,$"{quest} needs steel before the printer");
            }
            yield return Sync("first");
            // Only the guest gets ore and earns the first iron point.
            if(!IsHost) game.Pack.Store.Add(Stuff.Lump(Matter.Iron,1f),Inventory.BeltSize);
            yield return Wait("guest iron received",()=>crew.Get<CrewGear>().For(guest).FirstIron);
            if(!IsHost) yield return Wait("guest advances to Room",()=>game.QuestPin==Quest.Room);
            yield return Sync("guest-iron");
            Verify(game.QuestDone(Quest.Iron)==!IsHost && game.QuestPin==Quest.Room,
                $"after guest iron, pin {game.QuestPin}, personal iron {game.QuestDone(Quest.Iron)}");
            yield return Wait("only the miner earns a point",()=>game.FreePoints==(IsHost?0:1));
            var aboard=game.transform.position;
            if(IsHost)
            {
                var plot=Plot(20);
                StandBy(plot,new Vector3(0,.35f,3.4f));
                var ask=new HomeEdit { Action=HomeAction.Bundle, Kind=HomeKind.FieldFloor, Key=HomeShape.Origin,
                    Amount=2|(120<<4), Anchor=plot };
                Verify(Land.Commit(ask,game.Home,out var camp)==HomeRefusal.None,"the host builds");
                camp.Name="First Camp";
                Place(aboard);
            }
            yield return Wait("the shelter stands",()=>Land.Sites.Any(s=>s.Name=="First Camp"));
            var site=Land.Sites.Single(s=>s.Name=="First Camp");
            yield return FirstPin("building",Quest.Room,Quest.Furnace);

            // Issue a packed furnace. Placement and payment go through the guest request.
            var pack=game.Pack;
            if(!IsHost)
            {
                StandBy(site.Anchor,new Vector3(0,.35f,-3.4f));
                yield return Wait("guest beside the shelter",()=>crew.Me.Frame.Outside);
                int slot=game.BeltTool(Tool.Builder);
                pack.Stow();
                var original=pack.Store.Slots[slot];
                pack.Store.Slots[slot]=ItemStack.Case(HomeKind.Furnace);
                pack.Store.Revision++;
                pack.Use(game,slot);
                yield return Wait("guest holds the furnace",()=>crew.Get<CrewGear>().For(guest).CanUnpack);
                yield return new WaitForSeconds(.4f);
                var spot=new HomeFitting { Kind=HomeKind.Furnace, Mount=HomeMount.Floor };
                game.Home.Submit(new HomeEdit { Action=HomeAction.Unpack, Kind=spot.Kind, Site=site.Id,
                    Revision=site.Revision, Spot=spot, State=(byte)slot });
                yield return Wait("furnace receipt",()=>!crew.Get<CrewHomes>().Busy);
                Verify(pack.Store.Slots[slot].Empty,"the guest installs the furnace: "+game.Build.Last);
                pack.Stow();
                pack.Store.Slots[slot]=original;
                pack.Store.Revision++;
            }
            yield return Wait("furnace installed",()=>site.Has(HomeKind.Furnace));
            yield return FirstPin("furnace",Quest.Furnace,Quest.Graphite);
            if(IsHost) pack.Store.Add(Stuff.Lump(Matter.Graphite,1f),Inventory.BeltSize);
            yield return Wait("host graphite received",()=>crew.Get<CrewGear>().For(host).FirstGraphite);
            yield return FirstPin("graphite",Quest.Graphite,Quest.Power);

            var id=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Furnace).Id;
            var tray=site.Lockers[id];
            if(!IsHost)
            {
                game.OpenLocker(site,id);
                int iron=Array.FindIndex(pack.Store.Slots,s=>s.Item==Stuff.Item(Matter.Iron));
                pack.TransferAcross(iron,Inventory.Transfer.One);
                yield return Wait("guest feeds iron",()=>!crew.Get<CrewHomes>().Busy && tray.Holds(Stuff.Item(Matter.Iron))>0);
                pack.Close(game);
                Place(aboard);
            }
            yield return Sync("iron-in-furnace");
            // Meter the energy so Power and Steel cannot arrive in the same frame.
            if(IsHost)
            {
                int graphite=Array.FindIndex(pack.Store.Slots,s=>s.Item==Stuff.Item(Matter.Graphite));
                tray.Add(pack.Store.Slots[graphite],0);
                pack.Store.Draw(graphite,1);
                Furnaces.Of(site,id).Run(tray,.01,false,false,Land);
            }
            yield return FirstPin("power",Quest.Power,Quest.Steel);
            if(IsHost) Furnaces.Of(site,id).Run(tray,1,false,false,Land);
            yield return FirstPin("steel",Quest.Steel,Quest.Lamp);
            yield return Wait("steel in the tray and one shared point",()=>tray.Holds(Tool.Steel)>0 && game.FreePoints==(IsHost?1:2));
            const int left=137;
            if(IsHost) Land.Provision(host,left);
            yield return Sync("save-steel");
            if(IsHost) crew.Disconnect();
            yield return Title();
            Verify(!Journey.Available,"no solo flight appeared");
            yield return Sync("titles");
            var continued=Path.Combine(Run,"continued");
            if(!IsHost) yield return Wait("host continued",()=>File.Exists(continued));
            yield return Connect(announce:false,continuing:IsHost);
            if(IsHost) File.WriteAllText(continued,"");
            yield return Roster();
            yield return Wait("both back on land",()=>!game.Boarding && crew.Me.Frame.Landed,240);
            Verify(!Land.Creative && game.Poor,"the continued session is still a journey");
            yield return Wait("its home stands again",()=>Land.Sites.Any(s=>s.Name=="First Camp" && s.Lockers[id].Holds(Tool.Steel)>0));
            yield return Wait("the blocks are what they were",()=>Land.Stock(host)==left);
            Verify(LandingSite.Host.Finds.Length==3 && Strata.BaySchist,"on the same land");
            yield return FirstPin("rejoin",Quest.Steel,Quest.Lamp);
            Verify(game.FreePoints==(IsHost?1:2),"no points lost or repeated");
            if(!IsHost) game.Pack.Store.Add(Stuff.Lump(Matter.Graphite,1f),Inventory.BeltSize);
            yield return Wait("guest collects personal graphite",()=>crew.Get<CrewGear>().For(guest).FirstGraphite);
            Verify(game.QuestPin==Quest.Lamp && game.QuestDone(Quest.Graphite),"later graphite keeps the lamp pinned");
            yield return Sync("complete");
        }

        IEnumerator FirstPin(string step,Quest done,Quest next)
        {
            yield return Wait(step+" advances to "+next,()=>game.QuestPin==next,details:()=>$"pin {game.QuestPin}, workshop {Land.Workshop}");
            Verify(game.QuestDone(done)==(done!=Quest.Graphite || IsHost) &&
                game.QuestDone(Quest.Iron)==!IsHost && game.QuestDone(Quest.Graphite)==(IsHost && next is Quest.Power or Quest.Steel or Quest.Lamp),
                $"{step}: pin {game.QuestPin}, iron {game.QuestDone(Quest.Iron)}, graphite {game.QuestDone(Quest.Graphite)}");
            yield return Sync(step);
        }
    }
}
