using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The furnaces that stand in a home, as one sees them.
    internal sealed partial class HomeField
    {
        readonly List<ushort> cold=new();
        void Stoke(View v,float dt)
        {
            var site=v.Site;
            Hunger(v,dt);
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind!=HomeKind.Furnace) continue;
                if(!v.Stoves.TryGetValue(f.Id,out var stove))
                {
                    var root=new GameObject("Furnace").transform;
                    root.SetParent(v.Root,false);
                    v.Stoves[f.Id]=stove=(root,MakerModel.Build(MakerState.Furnace,root));
                    // The shell of the home is solid here already and knows the fitting.
                    foreach(var part in root.GetComponentsInChildren<Collider>(true)) part.enabled=false;
                }
                stove.root.SetLocalPositionAndRotation(f.Position,f.Rotation);
                var furnace=Furnaces.Of(site,f.Id);
                // The host says it once a second. In between the fire burns on here.
                if(!Host && furnace.State.Running && !furnace.State.Starved && furnace.State.Recipe!=0)
                    furnace.State.Done=Mathf.Min(.995f,furnace.State.Done+dt*Furnace.KW*furnace.State.Heat/(3600*Furnace.Row(furnace.State).KWh));
                stove.model.Show(furnace.State,dt);
            }
            if(v.Stoves.Count==0) return;
            cold.Clear();
            foreach(ushort id in v.Stoves.Keys) if(!site.Fittings.ContainsKey(id)) cold.Add(id);
            foreach(ushort id in cold) { v.Stoves[id].model.Dispose(); UnityEngine.Object.Destroy(v.Stoves[id].root.gameObject); v.Stoves.Remove(id); }
        }

        // How long the fire still has to do, as one would say it.
        internal static string Wait(double seconds) => seconds<=0?"":seconds<55?"less than a minute":$"{Math.Ceiling(seconds/60):0} min";

        // One word on how a furnace is doing.
        internal static string Fire(HomeSite site,ushort id)
        {
            var furnace=Furnaces.Of(site,id);
            var state=furnace.State;
            if(state.Running) return Items.Of(Stuff.Item(Furnace.Row(state).Makes)).Name+(state.Starved?"    Almost no power":site.Lockers.TryGetValue(id,out var ore)?"    "+Wait(furnace.Left(ore)):"");
            if(furnace.Full) return "Full";
            site.Lockers.TryGetValue(id,out var store);
            foreach(var s in store?.Slots??System.Array.Empty<ItemStack>()) if(Stuff.IsMaterial(s.Item)) return "Done";
            if(store!=null)
                for(int i=0;i<Smelt.Table.Length;i++)
                    if(store.Holds(Stuff.Item(Smelt.Table[i].Main))>0 && furnace.Lacks(store,i) is >=0 and int lack)
                        return $"{Items.Of(Stuff.Item(Smelt.Table[i].Makes)).Name}    Needs {Crafting.Plain(Smelt.Table[i].With[lack].Ore).ToLowerInvariant()}";
            return "";
        }
    }
}
