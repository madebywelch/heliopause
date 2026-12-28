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
                    furnace.State.Done=Mathf.Min(.995f,furnace.State.Done+dt*Furnace.KW/(3600*Furnace.Row(furnace.State).KWh));
                stove.model.Show(furnace.State,dt);
            }
            if(v.Stoves.Count==0) return;
            cold.Clear();
            foreach(ushort id in v.Stoves.Keys) if(!site.Fittings.ContainsKey(id)) cold.Add(id);
            foreach(ushort id in cold) { v.Stoves[id].model.Dispose(); Object.Destroy(v.Stoves[id].root.gameObject); v.Stoves.Remove(id); }
        }

        // One word on how a furnace is doing.
        internal static string Fire(HomeSite site,ushort id)
        {
            var furnace=Furnaces.Of(site,id);
            var state=furnace.State;
            if(state.Running) return $"{Items.Of(Stuff.Item(Furnace.Row(state).Makes)).Name}, {100*state.Done:0}%{(state.Starved?"    Short of power":"")}";
            if(furnace.Full) return "Full";
            foreach(var s in site.Lockers.TryGetValue(id,out var store)?store.Slots:System.Array.Empty<ItemStack>()) if(Stuff.IsMaterial(s.Item)) return "Done";
            return "";
        }
    }
}
