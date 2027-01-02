using System;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal static readonly int LargePrinterRow=Array.FindIndex(Print.Table,p=>p.Fitting==HomeKind.Printer)+1;
        static readonly int FieldRow=Print.Row(Tool.FieldSuit);

        // Read only. A preview and a scanner pulse must never pay for a recipe.
        struct SuitStock
        {
            internal bool Printer, Suit;
            internal HomeCost Bars;
            internal int Iron, Meteorite, Graphite;
            internal float Steel, MeltingSteel, MeteorSteel, Glass, Wire, Carbon, Spare;
            internal ushort CaseSource;
            internal bool HoldCase;

            internal void Count(ItemStack[] slots,ushort locker=0,bool hold=false)
            {
                foreach(var s in slots)
                {
                    if(s.Empty) continue;
                    if(s.Item==Tool.FieldSuit) Suit=true;
                    if(s.Fitting==HomeKind.Printer)
                    {
                        Printer=true;
                        if(hold) HoldCase=true;
                        else CaseSource=locker;
                    }
                    if(!Stuff.IsOre(s.Item)) continue;
                    var ore=Stuff.Ore(s.Item);
                    if(ore is not (Matter.Iron or Matter.Meteorite or Matter.Copper or Matter.Quartz or Matter.Graphite)) continue;
                    float yieldBars=s.Count*Smelt.Table[Smelt.Row(ore)-1].Output(Stuff.Grade(s));
                    switch(ore)
                    {
                        case Matter.Iron: Iron+=s.Count; Steel+=yieldBars; break;
                        case Matter.Meteorite: Meteorite+=s.Count; MeteorSteel+=yieldBars; break;
                        case Matter.Quartz: Glass+=yieldBars; break;
                        case Matter.Copper: Wire+=yieldBars; break;
                        case Matter.Graphite: Graphite+=s.Count; Carbon+=yieldBars; break;
                    }
                }
            }

            internal HomeCost Price => (Printer?default:Print.Table[LargePrinterRow-1].Price)+
                (Suit?default:Print.Table[FieldRow-1].Price);

            // Compare shortages in good-grade lumps. Show the target, never a
            // promised lump count for a seam whose grade we haven't seen yet.
            internal Matter Shortage(bool printerOnly=false)
            {
                var need=(printerOnly?Print.Table[LargePrinterRow-1].Price:Price).Beyond(Bars);
                float neededSteel=Math.Max(0,need.Steel-MeltingSteel);
                float largest=.0001f;
                Matter target=Matter.Air;
                void Consider(Matter ore,float amount)
                {
                    if(amount<=largest) return;
                    largest=amount;
                    target=ore;
                }
                static Smelt Recipe(Matter ore) => Smelt.Table[Smelt.Row(ore)-1];
                static float Share(Smelt row) => Array.Find(row.With,p=>p.Ore==Matter.Graphite).Share;
                var iron=Recipe(Matter.Iron);
                var meteor=Recipe(Matter.Meteorite);
                float steel=Math.Max(0,neededSteel-Steel-MeteorSteel);
                Consider(Matter.Iron,steel/iron.Bars);
                // One graphite lump can feed several steel batches. Only
                // whole, unopened lumps can subsequently be melted for carbon.
                float fromIron=Math.Min(neededSteel,Steel);
                int batches=Iron==0?0:Math.Min(Iron,Mathf.CeilToInt(fromIron*Iron/Steel-.0001f));
                int rocks=Meteorite==0?0:Math.Min(Meteorite,Mathf.CeilToInt((neededSteel-fromIron)*Meteorite/MeteorSteel-.0001f));
                float share=(batches+Mathf.CeilToInt(steel/iron.Bars-.0001f))*Share(iron)+rocks*Share(meteor);
                int additive=Math.Max(0,Mathf.CeilToInt(share-Spare-.0001f));
                float available=Graphite==0?0:Carbon*Math.Max(0,Graphite-additive)/Graphite;
                Consider(Matter.Graphite,Math.Max(0,additive-Graphite)+(need.Carbon-available)/Recipe(Matter.Graphite).Bars);
                Consider(Matter.Quartz,(need.Glass-Glass)/Recipe(Matter.Quartz).Bars);
                Consider(Matter.Copper,(need.Wire-Wire)/Recipe(Matter.Copper).Bars);
                return target;
            }
        }

        static bool BoxAtHome(Shipment box,HomeSite site) => site!=null && box.Spot.World==site.Anchor.World &&
            FreightRoute.Offset(box.Spot.World,box.Spot.Latitude,box.Spot.Longitude,site.Anchor.East,site.Anchor.North).sqrMagnitude<=120*120;

        bool SupplyBox(Shipment box,HomeSite site) => box.Kind==FreightKind.Ore && box.Lumps!=null && box.Stage switch
        {
            FreightStage.Carried=>box.Carrier==FreightPeer,
            FreightStage.Ground=>!box.Spot.Sunk && (BoxAtHome(box,site) || box.Spot.Locate(this,out var pose) &&
                (pose.position-transform.position).sqrMagnitude<120*120),
            _=>true
        };

        SuitStock SuitStores(HomeSite site)
        {
            var stock=new SuitStock {
                Printer=site?.Has(HomeKind.Printer)==true || Goods.Own.Recipe==LargePrinterRow,
                Suit=Outfit==Outfit.Field || Closet.Holds(Tool.FieldSuit)>0, Bars=HomeLedger.Bars(Pack.Store,Stores)
            };
            stock.Count(Pack.Store.Slots);
            stock.Count(Stores.Slots,hold:true);
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is Shipment box && SupplyBox(box,site))
                    stock.Count(box.Lumps);
            if(site==null) return stock;
            foreach(var pair in site.Lockers)
            {
                stock.Count(pair.Value.Slots,pair.Key);
                stock.Bars+=HomeLedger.Bars(pair.Value,null);
            }
            // Finished bars can travel between furnaces. Fractions cannot.
            // Use the fullest bath for the next melt, never add two remainders.
            float Pending(Substance bar)
            {
                int whole=0;
                float best=0;
                foreach(var fire in site.Furnaces.Values)
                {
                    int ready=fire.Pending(bar);
                    whole+=ready;
                    best=Math.Max(best,fire.InProcess(bar)-ready);
                }
                return whole+best;
            }
            stock.MeltingSteel=Pending(Substance.Steel);
            stock.Glass+=Pending(Substance.Glass);
            stock.Wire+=Pending(Substance.Wire);
            stock.Carbon+=Pending(Substance.Carbon);
            foreach(var fire in site.Furnaces.Values)
                stock.Spare=Math.Max(stock.Spare,fire.Additive(Matter.Graphite));
            foreach(var bench in site.Printers.Values)
            {
                if(!bench.State.Running) continue;
                if(bench.State.Recipe==FieldRow) stock.Suit=true;
                if(bench.State.Recipe==LargePrinterRow) stock.Printer=true;
            }
            return stock;
        }

        float nextSuitCheck;
        void CheckSuitHaul()
        {
            if(!QuestDone(Quest.Lamp) || QuestDone(Quest.Linger) || InOrbit || Time.unscaledTime<nextSuitCheck) return;
            nextSuitCheck=Time.unscaledTime+.25f;
            var site=Home.Here??Home.NearestOwn(120);
            if(site?.Standing!=true || (Outside?Home.Into(site,transform.position).sqrMagnitude>120*120:!Settled)) return;
            if(SuitStores(site).Shortage()==Matter.Air) personalQuests|=1<<(int)Quest.Linger;
        }
    }
}
