using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("iron-delivery")]
        static IEnumerator DrayTrade(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Dray) throw new InvalidOperationException("Set HELIOPAUSE_SHIP=Dray");
            OceanWorld.World=2;
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            game.enabled=true;
            game.GetComponent<Instruments>().enabled=true;
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(60);
            var ledger=game.Home.Ledger;
            int peer=game.FreightPeer;
            var manifest=game.Manifest;
            var iron=Stuff.Lump(Matter.Iron,.6f);
            game.Stores.Clear();
            for(int i=0;i<320;i++) game.Stores.Add(iron);
            var box=Shipment.EmptyBox();
            box.Rest=new Vector3(1.42f,.18f,2.9f);
            box.Turn=Quaternion.Euler(0,90,0);
            for(int i=0;i<19;i++) box.Take(iron);
            box.Take(Stuff.Lump(Matter.Quartz,.5f));
            ledger.Provision(peer,180);
            if(!manifest.Restore(new[]{box},manifest.Credits) || manifest.DeliverIron(game) || manifest.OreAboard(game,Matter.Iron)!=339)
                throw new InvalidOperationException("Short iron order");
            manifest[0].Take(iron);
            ledger.Provision(peer,210);
            if(manifest.DeliverIron(game) || manifest.OreAboard(game,Matter.Iron)!=340) throw new InvalidOperationException("Full racks");
            ledger.Provision(peer,180);
            if(!manifest.Restore(manifest.Snapshot(),manifest.Credits)) throw new InvalidOperationException("Reload iron order");
            game.Map.Show(game);
            typeof(StarMap).GetProperty("FreightOpen").SetValue(game.Map,true);
            typeof(StarMap).GetMethod("Select",Instance).Invoke(game.Map,new object[]{game,2});
            yield return Frames(30);
            if(!game.Map.Open || manifest.IronOrder(game,manifest.OreAboard(game,Matter.Iron)) is string)
                throw new InvalidOperationException("Trade unavailable: "+manifest.IronOrder(game,manifest.OreAboard(game,Matter.Iron)));
            yield return Hold("iron-delivery");
            float kg=game.Mass.Kilograms;
            if(!manifest.DeliverIron(game) || ledger.Stock(peer)!=1200 || manifest.OreAboard(game,Matter.Iron)!=0 ||
                manifest[0].Mostly!=Matter.Quartz || !manifest[0].Packed || game.Mass.Kilograms!=kg)
                throw new InvalidOperationException("Iron exchange changed mass or other cargo");
            var nickel=Stuff.Lump(Matter.Nickel,0);
            var load=Shipment.EmptyBox();
            for(int i=0;i<CourierManifest.NickelLumps;i++)
                if(load.Take(nickel)!=1) throw new InvalidOperationException("Turnstone needs a second box");
            if(!load.Packed || Ore.Recipe(2,Matter.Nickel)<=0 || Ore.Recipe(0,Matter.Nickel)!=0 ||
                Ore.Recipe(1,Matter.Nickel)!=0 || Ore.Recipe(3,Matter.Nickel)!=0)
                throw new InvalidOperationException("Turnstone nickel supply");
            for(int i=1;i<CourierManifest.NickelLumps;i++) manifest[0].Take(nickel);
            if(manifest.OreAboard(game,Matter.Nickel)!=CourierManifest.NickelLumps-1 ||
                !game.Stores.Add(nickel) || manifest.OreAboard(game,Matter.Nickel)!=CourierManifest.NickelLumps)
                throw new InvalidOperationException("Turnstone nickel count");
            game.Map.Close();
        }
    }
}
