using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The furnaces and printers that stand in a home, as one sees them.
    internal sealed partial class HomeField
    {
        readonly List<ushort> cold=new();
        void Stoke(View v,float dt)
        {
            var site=v.Site;
            Hunger(v,dt);
            // A removed fitting's number can already belong to another machine.
            cold.Clear();
            foreach(var (id,machine) in v.Stoves)
                if(!site.Fittings.TryGetValue(id,out var fitting) ||
                    fitting.Kind!=(machine.model is MakerPrinter?HomeKind.Printer:HomeKind.Furnace)) cold.Add(id);
            foreach(ushort id in cold) { v.Stoves[id].model.Dispose(); UnityEngine.Object.Destroy(v.Stoves[id].root.gameObject); v.Stoves.Remove(id); }
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind is not (HomeKind.Furnace or HomeKind.Printer)) continue;
                bool printer=f.Kind==HomeKind.Printer;
                if(!v.Stoves.TryGetValue(f.Id,out var stove))
                {
                    var root=new GameObject(HomeShape.Name(f.Kind)).transform;
                    root.SetParent(v.Root,false);
                    v.Stoves[f.Id]=stove=(root,MakerModel.Build(printer?MakerState.HomePrinter:MakerState.Furnace,root));
                    if(printer) root.localScale=Vector3.one*MakerPrinter.HomeScale;
                    // The shell of the home is solid here already and knows the fitting.
                    foreach(var part in root.GetComponentsInChildren<Collider>(true)) part.enabled=false;
                }
                if(printer)
                {
                    stove.root.SetLocalPositionAndRotation(f.Position+f.Rotation*MakerPrinter.HomeOffset,f.Rotation);
                    if(!Host && site.Printers.TryGetValue(f.Id,out var bench) && bench.State is { Running:true, Starved:false, Recipe:>0 })
                        bench.State.Done=Mathf.Min(.995f,bench.State.Done+dt*bench.State.Heat/Print.Table[bench.State.Recipe-1].Seconds);
                    var model=(MakerPrinter)stove.model;
                    var state=Benches.State(site,f.Id);
                    model.Receive(site.Lockers[f.Id].Kg,state,dt);
                    if(model.Close) model.Tell(Crafting.Door(state,site,f.Id),state,game.AtPrinter(site,f.Id),game.HandsFull);
                    continue;
                }
                stove.root.SetLocalPositionAndRotation(f.Position,f.Rotation);
                var furnace=Furnaces.Of(site,f.Id);
                // The host says it once a second. In between the fire burns on here.
                if(!Host && furnace.State.Running && !furnace.State.Starved && furnace.State.Recipe!=0)
                    furnace.State.Done=Mathf.Min(.995f,furnace.State.Done+dt*Furnace.KW*furnace.State.Heat/(3600*Furnace.Row(furnace.State).KWh));
                stove.model.Show(furnace.State,dt);
            }
        }

        // How long the fire still has to do, as one would say it.
        internal static string Wait(double seconds) => seconds<=0?"":seconds<55?"less than a minute":$"{Math.Ceiling(seconds/60):0} min";

        internal static string PowerTip(HomeSite site) => !site.Has(HomeKind.PowerPost)?
            "Fit a power post to draw from your ship":!site.Cable.Plugged?
            "Plug the power post cable into your ship":site.Cable.Lever!=HomeLever.FromShip?
            "Set the power post to charge your home":"Check your ship's power";

        // An idle furnace draws nothing even on a live grid. Only the main bank
        // above its reserve can feed a melt without generation or the ship.
        internal static bool Cold(HomeSite site)
        {
            var power=site.Power;
            if(site.Cable.Plugged && site.Cable.Lever==HomeLever.FromShip ||
                power.Now.Heat>0 || power.Now.Sun+power.Now.Wind>0) return false;
            foreach(var bank in power.Batteries)
                if(bank.Charge>HomePower.Battery*HomePower.Keep) return false;
            return true;
        }

        internal static (string,string) Waits(HomeSite site,Furnace oven,ItemStore store)
        {
            for(int i=0;i<Smelt.Table.Length;i++)
            {
                ref readonly var row=ref Smelt.Table[i];
                int count=store.Holds(row.Input);
                if(count==0) continue;
                if(count<row.Batch) return ("Keepnut charcoal",$"Needs {row.Batch-count} more Keepnuts");
                int lack=oven.Lacks(store,i);
                if(lack<0) return HomeField.Cold(site)?("Needs power",HomeField.PowerTip(site)):
                    (Items.Of(Stuff.Item(row.Makes)).Name,"Lights up");
                var part=row.With[lack];
                return (Items.Of(Stuff.Item(row.Makes)).Name+" lacks",Ore.Of(part.Ore).Name+(part.Or!=Matter.Air?" or "+Ore.Of(part.Or).Name.ToLowerInvariant():""));
            }
            // Ore that only goes with another one.
            foreach(var row in Smelt.Table) foreach(var part in row.With)
                foreach(var ore in new[]{part.Ore,part.Or})
                    if(ore!=Matter.Air && store.Holds(Stuff.Item(ore))>0) return (Ore.Of(ore).Name,"Waits for "+Ore.Of(row.Main).Name.ToLowerInvariant());
            return HomeField.Cold(site)?("Needs power",HomeField.PowerTip(site)):
                ("Cold","Ore goes in above, bars come out below");
        }

        internal static string Fire(HomeSite site,ushort id)
        {
            var (title,detail)=FireReading(site,id);
            return title+"    "+detail;
        }

        internal static (string title,string detail) FireReading(HomeSite site,ushort id)
        {
            var furnace=Furnaces.Of(site,id);
            var state=furnace.State;
            var store=site.Lockers[id];
            if(state.Running)
            {
                string name=Items.Of(Stuff.Item(Furnace.Row(state).Makes)).Name;
                if(state.Starved) return (name+" needs power",PowerTip(site));
                double seconds=furnace.Left(store);
                return ("Making "+name,seconds>0?"Batch    "+Wait(seconds):"Heating up");
            }
            if(furnace.Full) return ("Furnace full","Take bars from the lower rows");
            foreach(var stack in store.Slots)
                if(Stuff.IsMaterial(stack.Item)) return (Items.Of(stack.Item).Name+" ready","Take bars from the lower rows");
            return Waits(site,furnace,store);
        }
    }
}
