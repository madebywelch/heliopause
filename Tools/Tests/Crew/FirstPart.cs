using System;
using System.Collections;
using System.Linq;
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
            if(!IsHost) yield break;

            var ask=new HomeEdit { Action=HomeAction.Bundle, Kind=HomeKind.FieldFloor, Key=HomeShape.Origin, Amount=2, Anchor=new HomeAnchor { World=2, East=1200, North=-800, Level=5.2f } };
            Verify(Land.Commit(ask,new Flat(),out var site)==HomeRefusal.None,"the host builds");
            site.Name="First Camp";
            const int left=137;
            Land.Provision(host,left);
            crew.Disconnect();
            yield return Title();
            Verify(!Journey.Available,"no solo flight appeared");
            yield return Connect(announce:false,continuing:true);
            Verify(!Land.Creative && game.Poor,"the continued session is still a journey");
            Verify(Land.Sites.Any(s=>s.Name=="First Camp"),"its home stands again");
            yield return Wait("the blocks are what they were",()=>Land.Stock(host)==left);
            Verify(LandingSite.Host.Finds.Length==3 && Strata.BaySchist,"on the same land");
        }
    }
}
