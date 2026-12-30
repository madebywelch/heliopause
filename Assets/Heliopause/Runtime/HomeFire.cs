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
                    ((MakerPrinter)stove.model).Receive(site.Lockers[f.Id].Kg,Benches.State(site,f.Id),dt);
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

        internal static string PowerTip(HomeSite site) => !site.Cable.Plugged?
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

        internal static string Fire(HomeSite site,ushort id)
        {
            var furnace=Furnaces.Of(site,id);
            var state=furnace.State;
            if(state.Running)
            {
                string name=Items.Of(Stuff.Item(Furnace.Row(state).Makes)).Name;
                if(state.Starved) return name+" needs power. "+PowerTip(site);
                return "Making "+name+(site.Lockers.TryGetValue(id,out var ore)?"    "+Wait(furnace.Left(ore)):"");
            }
            if(furnace.Full) return "Full";
            site.Lockers.TryGetValue(id,out var store);
            foreach(var s in store?.Slots??System.Array.Empty<ItemStack>()) if(Stuff.IsMaterial(s.Item)) return "Done";
            if(store!=null)
                for(int i=0;i<Smelt.Table.Length;i++)
                    if(store.Holds(Smelt.Table[i].Input)>0 && furnace.Lacks(store,i) is >=0 and int lack)
                        return $"{Items.Of(Stuff.Item(Smelt.Table[i].Makes)).Name}    Needs {Crafting.Plain(Smelt.Table[i].With[lack].Ore).ToLowerInvariant()}";
            return Cold(site)?"Needs power. "+PowerTip(site):"";
        }
    }
}
