using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The furnaces and printers that stand in a home, as one sees them.
    internal sealed partial class HomeField
    {
        readonly List<ushort> cold=new();
        void RetireFurnaces(View v)
        {
            cold.Clear();
            foreach(var (id,stove) in v.Stoves)
                if(stove.model is MakerFurnace) cold.Add(id);
            if(cold.Count==0) return;
            foreach(var id in cold)
            {
                UnityEngine.Object.Destroy(v.Stoves[id].root.gameObject);
                v.Stoves.Remove(id);
            }
            YardCords(v,v.Feed);
        }

        bool Stoke(View v,float dt)
        {
            bool visibilityChanged=false;
            var site=v.Site;
            if(game.Creative) Hunger(v,dt);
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
                bool existed=v.Stoves.TryGetValue(f.Id,out var stove);
                Furnace furnace=null;
                bool powered=site.Power.PanelsPowered;
                if(!printer)
                {
                    furnace=Furnaces.Of(site,f.Id);
                    // The host says it once a second. In between the fire burns on here.
                    if(!Host && powered && furnace.State.Running && !furnace.State.Starved && furnace.State.Recipe!=0)
                        furnace.State.Done=Mathf.Min(.995f,furnace.State.Done+dt*Furnace.KW*furnace.State.Heat/(3600*Furnace.Row(furnace.State).KWh));

                    // Keep the halo of a hot furnace just beyond its shell. A wider
                    // exit band avoids rebuilding it on every step at the boundary.
                    float range=MakerModel.Far+(existed?10:5);
                    if((v.Root.TransformPoint(f.Position)-game.eyes.transform.position).sqrMagnitude>=range*range)
                    {
                        if(existed)
                        {
                            visibilityChanged|=stove.model.ShellVisible;
                            UnityEngine.Object.Destroy(stove.root.gameObject);
                            v.Stoves.Remove(f.Id);
                        }
                        continue;
                    }
                }
                if(!existed)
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
                    // The home pays for the panel of the printer with its lights.
                    model.Receive(site.Lockers[f.Id],state,site.Power,dt);
                    continue;
                }
                stove.root.SetLocalPositionAndRotation(f.Position,f.Rotation);
                var body=(MakerFurnace)stove.model;
                bool inside=HomeShape.CellAt(f.Position+f.Rotation*Vector3.forward*.2f,out var cell);
                body.Hold(site.Lockers[f.Id],Dim(site,cell,inside),powered);
                bool visible=existed && body.ShellVisible;
                var shownState=furnace.State;
                if(!powered && shownState.Running) shownState.Starved=true;
                body.Show(shownState,dt);
                visibilityChanged|=visible!=body.ShellVisible;
                if(body.Close) body.Tell(site,f.Id,dt);
            }
            return visibilityChanged;
        }

        internal static string PowerTip(HomeSite site,bool creative)
        {
            if(site.CableOutlet(out var outlet) && outlet.Kind==HomeKind.FieldDoor)
                return site.Cable.Plugged?"Check your ship’s power":"Connect the shelter cable to your ship";
            if(!creative)
            {
                if(!site.Has(HomeKind.PowerPost)) return "No power post";
                if(!site.Cable.Plugged) return "Power cable disconnected";
                return site.Cable.Lever switch
                {
                    HomeLever.Off=>"Power post switched off",
                    HomeLever.ToShip=>"Power post set to charge the ship",
                    _=>"Power supply too low"
                };
            }
            return !site.Has(HomeKind.PowerPost)?
                "Fit a power post to draw from your ship":!site.Cable.Plugged?
                "Plug the power cable into your ship":site.Cable.Lever!=HomeLever.FromShip?
                "Set the power post to charge your home":"Check your ship's power";
        }

        // The panel can run on the lighting circuit. Only the main bank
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

        internal static (string,string) Waits(HomeSite site,Furnace oven,ItemStore store,bool glass=false,bool creative=false)
        {
            for(int i=0;i<Smelt.Table.Length;i++)
            {
                ref readonly var row=ref Smelt.Table[i];
                int count=store.Holds(row.Input);
                if(count==0) continue;
                if(count<row.Batch)
                {
                    int need=row.Batch-count;
                    string nuts=need==1?"1 Keepnut":$"{need} Keepnuts";
                    return glass?("Needs "+nuts,"Keepnut charcoal"):($"Add {nuts} for Carbon","");
                }
                int lack=oven.Lacks(store,i);
                if(lack<0) return HomeField.Cold(site)?("Needs power",HomeField.PowerTip(site,creative)):
                    (Items.Of(Stuff.Item(row.Makes)).Name,"Lights up");
                var part=row.With[lack];
                string product=Items.Of(Stuff.Item(row.Makes)).Name;
                if(glass)
                {
                    string missing=Crafting.Plain(part.Ore)+(part.Or!=Matter.Air?" or "+Crafting.Plain(part.Or):"");
                    return (product+" needs "+missing.ToLowerInvariant(),"");
                }
                // Start takes one whole lump when the saved fraction is too small.
                string input="1 "+Items.Of(Stuff.Item(part.Ore)).Name;
                if(part.Or!=Matter.Air) input+=" or 1 "+Items.Of(Stuff.Item(part.Or)).Name;
                return ($"Add {input} for {product}","");
            }
            bool Loaded(Matter ore) => ore!=Matter.Air && store.Holds(Stuff.Item(ore))>0;
            // Ore that only goes with another one.
            foreach(var row in Smelt.Table) foreach(var part in row.With)
                if(Loaded(part.Ore) || Loaded(part.Or)) return glass?
                        (Items.Of(Stuff.Item(row.Makes)).Name+" needs "+Crafting.Plain(row.Main).ToLowerInvariant(),""):
                        ($"Add {row.Batch} {Items.Of(row.Input).Name} for {Items.Of(Stuff.Item(row.Makes)).Name}","");
            if(glass) return ("Needs ore","");
            return HomeField.Cold(site)?("Needs power",HomeField.PowerTip(site,creative)):
                ("Cold","Ore goes in above, bars come out below");
        }

        // One entry per reader. Starting a batch consumes stock and advances
        // its revision. Within a batch the brief reading has no clock.
        internal struct FireCache
        {
            (Furnace,ItemStore,int,byte,bool,bool,bool,bool,bool,string) last;

            internal bool Changed(HomeSite site,Furnace oven,ItemStore store,bool creative)
            {
                var state=oven.State;
                bool cold=!state.Running && Cold(site);
                bool dark=cold || state.Starved || !site.Power.PanelsPowered;
                var key=(oven,store,store.Revision,state.Recipe,state.Running,state.Finished || oven.Full,
                    cold,dark,creative,dark?PowerTip(site,creative):null);
                if(last==key) return false;
                last=key;
                return true;
            }
        }

        internal static string Fire(HomeSite site,ushort id,bool brief=false,bool creative=false)
        {
            var (title,detail)=FireReading(site,id,false,creative,out _,out _,out _,brief);
            if(detail.Length==0) return title;
            return title+"    "+detail;
        }

        internal static int BatchSeconds(in MakerState state) =>
            Mathf.CeilToInt((1-state.Done)*Furnace.Row(state).KWh*3600/(state.Heat*Furnace.KW));

        internal static (string title,string detail) FireReading(HomeSite site,ushort id,bool creative=false) =>
            FireReading(site,id,false,creative,out _,out _,out _);

        static (string title,string detail) FireReading(HomeSite site,ushort id,bool glass,bool creative,
            out string ready,out bool dark,out bool warn,bool brief=false)
        {
            var furnace=Furnaces.Of(site,id);
            var state=furnace.State;
            var store=site.Lockers[id];
            dark=!site.Power.PanelsPowered || state.Starved || !state.Running && Cold(site);
            warn=false;
            ready="";
            if(glass && dark) return ("No power","");
            string first=null;
            foreach(var stack in store.Slots)
                if(Stuff.IsMaterial(stack.Item))
                {
                    first=Items.Of(stack.Item).Name;
                    break;
                }
            if(glass && first!=null) ready=ReadyBars(store);
            if(state.Running)
            {
                string name=Items.Of(Stuff.Item(Furnace.Row(state).Makes)).Name;
                if(dark) return (name+" needs power",PowerTip(site,creative));
                return ("Making "+name,brief?"":state.Heat<=0?"Heating up":glass?$"{BatchSeconds(state)} s left":"");
            }
            if(state.Finished || furnace.Full)
            {
                warn=true;
                return glass?("Drawer full",""):("Furnace full","Take bars from the lower rows");
            }
            int next=furnace.Next(store);
            if(next>0)
            {
                if(dark) return ("Needs power",PowerTip(site,creative));
                return ("Next batch",Items.Of(Stuff.Item(Smelt.Table[next-1].Makes)).Name);
            }
            bool loaded=false;
            foreach(var stack in store.Slots)
                if(Stuff.IsOre(stack.Item) || stack.Item==Inventory.Tool.Keepnut) { loaded=true; break; }
            if(!loaded)
            {
                // The glass can show the partial Wire above its separate Ready line.
                if(!dark && furnace.WirePercent>0 && store.Holds(Inventory.Tool.Wire)==0)
                {
                    string wire=$"Next Wire {furnace.WirePercent}%";
                    if(first==null) return brief?(wire,""):(wire,"Needs Copper");
                    if(glass) return (wire,"");
                }
                if(first!=null)
                {
                    if(!glass) return (first+" ready","Take bars from the lower rows");
                    string contents=ready;
                    ready="";
                    return (contents,"Ready to take");
                }
            }
            warn=true;
            if(dark && first==null) return ("Needs power",PowerTip(site,creative));
            return Waits(site,furnace,store,glass,creative);
        }

        // Count each material across stacks. Keep the line readable even with a full drawer.
        static string ReadyBars(ItemStore store)
        {
            string line="";
            int kinds=0;
            for(int i=1;i<Stuff.Kinds;i++)
            {
                var item=Stuff.Item((Substance)i);
                int count=store.Holds(item);
                if(count==0) continue;
                if(++kinds<=2) line+=(kinds==1?"":"   ")+$"{count} {Items.Of(item).Name}";
            }
            return kinds>2?line+"   + more":line;
        }

        // The 680 x 224 mm glass in the tilted head. The model owns the atlas and redraw schedule.
        internal static void DrawFire(Panel panel,Font type,Material ink,HomeSite site,ushort id,
            Vector3 eye,float sun,bool reflections)
        {
            var (title,detail)=FireReading(site,id,true,false,out string ready,out bool dark,out bool warn);
            var state=Furnaces.Of(site,id).State;
            bool melting=state.Running && !dark;
            if(ready.Length>0)
            {
                ready="Ready   "+ready;
                if(!melting)
                {
                    if(detail.Length>0) title+="   "+detail;
                    detail=ready;
                }
            }
            type.RequestCharactersInTexture(title+detail+(melting?ready:""),64);
            ink.mainTexture=type.material.mainTexture;

            var power=site.Power;
            float supply=power.Capacity>0?Mathf.Clamp01(power.Full/.15f):1;
            float light=Mathf.Lerp(.55f,1,sun)*Mathf.Lerp(.4f,1,supply);
            var value=Color.Lerp(CabinLight.Rain,CabinLight.Porcelain,supply);
            var accent=dark || warn?CabinLight.Cabin:CabinLight.Sounding;
            Instruments.KitPane(panel,new Rect(-340,-112,680,224));
            if(melting)
            {
                // Ink at 9.5 mm, casting at 8 mm. Keep the scale clear of both.
                int rear=panel.VertexCount;
                float width=624*Mathf.Clamp01(state.Done);
                panel.Bar(-312,-3,624,2,CabinLight.Rule);
                if(width>0)
                {
                    if(reflections) panel.Bar(-312,-3,width,22,CabinLight.Alpha(accent,.13f*light));
                    panel.Bar(-312,-3,width,4,CabinLight.Alpha(accent,light));
                }
                panel.Recess(rear,.001f);
            }
            else if(detail.Length>0) panel.Bar(-312,-3,624,2,CabinLight.Rule);

            if(reflections)
            {
                float x=Mathf.Clamp(eye.x/Mathf.Max(.1f,-eye.z)*240,-245,245);
                panel.Line(new(x-52,96),new(x+52,-96),64,CabinLight.Alpha(CabinLight.Rain,.012f+.028f*sun));
            }
            // The live row gets the edge. A stopped batch leaves the reason in amber.
            bool twoRows=detail.Length>0;
            float y=twoRows?54:0;
            if(reflections) panel.Bar(-332,y,9,84,CabinLight.Alpha(accent,.13f*light));
            panel.Bar(-329,y,3,84,CabinLight.Alpha(accent,light));
            if(dark) panel.Text(0,-26,title,76,accent,true,624);
            else
            {
                panel.Text(-312,twoRows?25:-26,title,70,warn?accent:value,false,624);
                if(melting)
                {
                    // Keep the clock in place as the first bars reach the drawer.
                    for(int i=0;i<=10;i++)
                        panel.Bar(-313+i*62.4f,-3,2,i%5==0?22:12,CabinLight.Rain);
                    panel.Text(-312,-78,detail,52,Color.Lerp(CabinLight.Rain,accent,supply),false,228,keepHeight:true);
                    if(ready.Length>0) panel.Text(-64,-78,ready,46,CabinLight.Rain,false,376);
                }
                else if(twoRows) panel.Text(-312,-78,detail,52,CabinLight.Rain,false,624);
            }
            panel.Present();
        }
    }
}
