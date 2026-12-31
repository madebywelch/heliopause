using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        // SITE serves the ship. Walking there with the pack does not move the racks.
        internal string StockOffer(string unit="kg")
        {
            var site=LandingSite.Current;
            string range=site.Valid?StarMap.Range(FreightRoute.Offset(this,site.East,site.North).magnitude):
                site.Normal.y>0?OceanWorld.Name(site.World):"unavailable";
            string action=Crew?.Active==true && !Crew.IsHost?"Host buys at":
                Manifest.Credits<CourierManifest.StockPrice?$"Only {Manifest.Credits} cr.":
                FreightDepot.Attending(this)?"Buy at":$"Land within {CourierManifest.Reach} m of";
            return $"{action} SITE ({range})  {CourierManifest.StockKg} {unit} for {CourierManifest.StockPrice} cr";
        }

        internal string StockHint => "Stock = building blocks. "+StockOffer()+"  Helm > Map > Ship";
    }

    // In a journey the builder's wheel and the printer show the next useful thing first, and what
    // it still needs. No list of tasks, only an answer where somebody asks the machine.
    internal sealed partial class HomeField
    {
        // The part that is missing for a home that melts ore, and one line about it.
        internal HomeKind Next(HomeSite site,out string line)
        {
            line="";
            if(!game.Poor || game.Crew?.Active==true) return HomeKind.None;
            if(site?.Standing!=true)
            {
                site=null;
                foreach(var v in order) if(v.Site.Owner==game.FreightPeer && v.Site.Standing) { site=v.Site; break; }
            }
            if(site==null)
            {
                bool stands=false;
                foreach(var s in Ledger.Sites) stands|=s.Standing;
                if(!stands) line="Unfold your building crate first. A furnace needs a floor";
                return HomeKind.None;
            }
            var next=!site.Has(HomeKind.Furnace)?HomeKind.Furnace:HomeWheel.NeedsPost(site)?HomeKind.PowerPost:HomeKind.None;
            if(next==HomeKind.None) return next;
            int lacks=HomeCost.Of(next).Blocks-BuildStock(site);
            line=lacks>0?$"{HomeShape.Name(next)} next. {lacks} blocks missing":
                next==HomeKind.Furnace?"A furnace melts ore into bars.":"A power post connects your home to your ship.";
            return next;
        }

        // Only one plug glows at a time. Each home remembers its warning across
        // brief recoveries, but a pending warning needs a continuous shortage.
        const float Meagre=3; // kW
        float hungry;
        View starved;
        bool PowerTipInPrompt() =>
            !game.HandsFull && game.AtFurnace(out var view,out var door) && view==starved && Furnaces.Of(view.Site,door.Id).State.Starved;
        GameObject beacon;
        Light shine;
        Material ember;
        Mesh halo;

        void ClearHunger(View v)
        {
            if(starved!=v) return;
            Glow(v,false);
            hungry=0;
            starved=null;
        }

        void Hunger(View v,float dt)
        {
            var site=v.Site;
            if(v.WarnedFurnace && (site.Cable.Plugged || !site.Has(HomeKind.Furnace))) v.WarnedFurnace=false;
            if(starved!=null && starved!=v) return;
            bool want=false;
            if(Host && !site.Cable.Plugged && v.Distance<60 && site.Power.Now.Heat<Meagre)
                foreach(var f in site.Fittings.Values)
                    want|=f.Kind==HomeKind.Furnace && site.Lockers.TryGetValue(f.Id,out var store) && Furnaces.Of(site,f.Id).Busy(store,true);
            if(!want) { ClearHunger(v); return; }
            starved=v;
            hungry+=dt;
            if(game.Settings.hints && hungry>2 && !v.WarnedFurnace && !game.Pack.Open && game.Message.Length==0)
            {
                bool post=site.Find(HomeKind.PowerPost,out var at);
                bool far=post && !Port(site,game.FreightPeer,out _);
                game.Suggest("Almost no power. Your ship can feed the furnace"+(!post?" through a power post.":far?$" from within {HomeCable.Length:0} m.":"."),
                    ()=>!PowerTipInPrompt() && starved==v && hungry>2 && !site.Cable.Plugged && site.Power.Now.Heat<Meagre &&
                        post==site.Has(HomeKind.PowerPost) && (!post || far==!Port(site,game.FreightPeer,out _)),
                    ()=>v.WarnedFurnace=true,3);
            }
            Glow(v,game.Settings.hints && v.WarnedFurnace && hungry>2);
        }

        void Glow(View v,bool on)
        {
            Vector3 at=default;
            var turn=Quaternion.identity;
            if(on)
            {
                var site=v.Site;
                if(!site.Find(HomeKind.PowerPost,out var post) || v.Wound>=0) on=false;
                else if(site.Cable.Free)
                {
                    turn=post.Rotation*Quaternion.Euler(70,0,0);
                    at=Outlet(post)+post.Rotation*new Vector3(0,.187f,.02f);
                }
                else on=End(site,out at,out _,out turn);
            }
            if(!on) { if(beacon) beacon.SetActive(false); return; }
            if(!beacon)
            {
                Quench();
                beacon=new GameObject("Plug light");
                beacon.AddComponent<MeshFilter>().sharedMesh=halo=Ring(.047f,.0055f);
                var skin=beacon.AddComponent<MeshRenderer>();
                ember=new Material(Shader.Find("Universal Render Pipeline/Lit")) { name="Plug light" };
                ember.SetFloat("_Smoothness",.5f);
                ember.SetColor("_BaseColor",new Color(.30f,.16f,.06f));
                ember.EnableKeyword("_EMISSION");
                skin.sharedMaterial=ember;
                skin.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                shine=beacon.AddComponent<Light>();
                shine.type=LightType.Point;
                shine.range=1.7f;
                shine.shadows=LightShadows.None;
                shine.color=new Color(1,.56f,.20f);
            }
            beacon.SetActive(true);
            // It goes with the home that it belongs to.
            if(beacon.transform.parent!=v.Root) beacon.transform.SetParent(v.Root,false);
            beacon.transform.SetLocalPositionAndRotation(at,turn);
            // As slow as breathing, and never quite dark.
            float swell=.7f+.3f*Sin(Time.time*1.6f);
            ember.SetColor("_EmissionColor",new Color(1,.46f,.13f)*(3.2f*swell));
            shine.intensity=.55f*swell;
        }

        void Quench()
        {
            if(beacon) Object.Destroy(beacon);
            if(halo) Object.Destroy(halo);
            if(ember) Object.Destroy(ember);
        }

        // Round the neck of the plug, along its axis.
        static Mesh Ring(float radius,float thick)
        {
            const int around=40, sides=10;
            var at=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new List<int>();
            for(int i=0;i<around;i++) for(int k=0;k<sides;k++)
            {
                float a=2*PI*i/around, b=2*PI*k/sides;
                var spoke=new Vector3(Cos(a),Sin(a),0);
                var n=spoke*Cos(b)+Vector3.forward*Sin(b);
                at.Add(spoke*radius+n*thick);
                normals.Add(n);
                int p=i*sides+k, q=i*sides+(k+1)%sides, r=(i+1)%around*sides+k, s=(i+1)%around*sides+(k+1)%sides;
                faces.AddRange(new[]{p,r,q,q,r,s});
            }
            var mesh=new Mesh { name="Plug light" };
            mesh.SetVertices(at);
            mesh.SetNormals(normals);
            mesh.SetTriangles(faces,0);
            return mesh;
        }
    }

    // Where somebody who has never seen the game would stand and wonder. One line at
    // that moment, once, and only while nothing else is being said.
    public sealed partial class Expedition
    {
        enum Clue { Crate, Graphite, Printer, Stock, Full, Buried, Pit, Dig, Build, Almanac, Radar }
        internal int clues;
        float pondered, sunk;

        static int Bit(Clue clue) => 1<<(int)clue;

        internal bool ScanAdvice()
        {
            const string line="Press F1 to open the Almanac entry for what you’re looking at.";
            var scan=Pack.Scanner;
            if((clues & Bit(Clue.Almanac))==0 && Settings.hints && scan.Name is string name && Book?.Scan(scan)!=null)
                Suggest(line,()=>scan.Aiming && scan.Name==name,()=>clues|=Bit(Clue.Almanac),1);
            return advice?.Text==line;
        }

        internal void RadarUsed() => clues|=Bit(Clue.Radar);

        bool RadarApproach() => Seat==Station.Helm && !Exterior && !InOrbit && OceanWorld.World==0 &&
            Hovering && Local.Velocity.y<-.5f && Local.Clearance<1000 && Power.Live && systems.IsOn("Instruments") &&
            Avionics.Daylight(0,Latitude,SurfaceAngle,BinarySystem.Time).elevation<0 && Goods.Raw(Matter.Graphite)>0;

        bool InPit()
        {
            if(!Outside || Home.Indoors || Seat!=Station.Walking || Hovering || InOrbit || Cutter.Doing!=GroundTool.Work.None) return false;
            var feet=Rotation*transform.position;
            double east=Latitude*OceanWorld.Radius+feet.x, north=SurfaceAngle*OceanWorld.Radius+feet.z;
            return OceanWorld.IntactHeight(east,north)-Local.Position.y-feet.y>2;
        }

        void Ponder(float dt)
        {
            if(!Poor || Crew?.Active==true || (pondered-=dt)>0) return;
            pondered=.5f;
            sunk=InPit()?sunk+.5f:0;
            if(!Settings.hints || !Settings.hud || AtTitle || Paused || Pack.Open || Message.Length>0 || Goods.Flight.Busy) return;
            bool Told(Clue what) => (clues & Bit(what))!=0;
            void Offer(int bits,string line,Func<bool> live) => Suggest(line,live,()=>clues|=bits,1);

            if(!Told(Clue.Radar) && RadarApproach())
            {
                Offer(Bit(Clue.Radar),"Terrain radar beside the landing lights in NAV shows the slope ahead.",
                    ()=>RadarApproach() && !avionics.RadarVisible);
                return;
            }
            if(sunk>5 && !Told(Clue.Pit))
            {
                Offer(Bit(Clue.Pit),"To dig a ramp, walk against the wall and look up while digging.",InPit);
                return;
            }
            bool CanChoose() => Outside && Hands.CanChooseTool && !Hands.ToolRing;
            if(!CanChoose()) return;
            if(Pack.Store.Holds(Tool.Builder)>0 && Pack.Function!=Tool.Builder && !Told(Clue.Build) && Home.NearestOwn(9) is { Standing:true } shelter && !shelter.Has(HomeKind.Furnace))
            {
                int slot=BeltTool(Tool.Builder);
                string draw=slot<0?"Equip the Builder from your pack. ":
                    Hands.OnPad?$"{Heliopause.Hands.Sign(Settings.Physical(Hands.Context,Btn.R1))}   Cycle to the Builder. ":$"{slot+1}   Draw the Builder. ";
                string parts=Hands.OnPad?Heliopause.Hands.Sign(Settings.Physical(Ctx.Build,Btn.L1)).ToString():KeyMap.Now(KeyMap.Place.Foot,"Q");
                Offer(Bit(Clue.Build),KeyMap.Told+$"{draw}Hold {parts} for the furnace.",
                    ()=>CanChoose() && Pack.Store.Holds(Tool.Builder)>0 && Pack.Function!=Tool.Builder && Home.NearestOwn(9)==shelter && !shelter.Has(HomeKind.Furnace));
                return;
            }
            bool CanDig() => CanChoose() && Pack.GripIndex>=0 && Settled && !Home.Indoors && Inventory.OnFoot(this) && !Walk.Floating && Pack.Function!=Tool.Mover;
            if(!CanDig() || Told(Clue.Dig)) return;
            foreach(var item in Goods.Held) if(Stuff.IsOre(item)) return;
            bool unknown=AtUnknown;
            if(unknown || FacingOre())
                Offer(Bit(Clue.Dig) | (unknown?Bit(Clue.Buried):0),"Hold `, move the mouse up for Dig and release.",
                    ()=>CanDig() && (unknown?AtUnknown:FacingOre()));
        }

        // The first iron outcrop has no map pin. Read the same exposed face as Scan.
        bool FacingOre()
        {
            var eye=eyes.transform;
            if(!Physics.Raycast(eye.position,eye.forward,out var hit,GroundTool.Range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                || !GroundBed.Terrain(hit.collider)) return false;
            var p=Rotation*hit.point;
            return HandheldScanner.SurfaceOre(hit,Latitude*OceanWorld.Radius+p.x,SurfaceAngle*OceanWorld.Radius+p.z,
                p.y+Local.Position.y,out _)>=Matter.Quartz;
        }

        // Beside a mark of something that he has never held.
        bool AtUnknown
        {
            get
            {
                if(!Standing(out int world,out double lat,out double lon)) return false;
                for(int i=0;i<Map.SurfacePinCount(world);i++)
                    if(Map.Place(world,i) is var place && place.Kind==PlaceKind.Ore && place.Name==Unknown && Course(this,lat,lon,place.Latitude,place.Longitude).magnitude<9) return true;
                return false;
            }
        }

        // Where the crate would stand, before it stands there. Empty if the ship can feed it.
        internal string CableShort(HomeSite draft)
        {
            if(!Poor || Crew?.Active==true || !Settled) return "";
            float far=(Home.Into(draft,Hull.Port.Contact)).magnitude;
            return far>HomeCable.Length?$"Your ship is {far:0} m away. Her power cable reaches {HomeCable.Length:0} m":"";
        }
        bool Settled => !Hovering && !InOrbit;
    }

    public sealed partial class Instruments
    {
        // What helps most with the first loads of ore comes first.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Tool[] helpful={ Tool.Box, Tool.Lamp, Tool.Strap, Tool.Foam, Tool.Monocular, Tool.Detector };
        readonly List<int> prints=new();

        // The rows that this pilot knows, the next useful one first. Minus one if none is.
        int Prints(Crafting goods)
        {
            prints.Clear();
            for(int i=0;i<Print.Table.Length;i++) if(Print.Table[i].Home==(goods.Yard!=null) && goods.Knows(Print.Table[i])) prints.Add(i);
            if(!game.Poor || goods.Guest || goods.Yard!=null) return -1;
            foreach(var item in helpful)
            {
                // Only the Dray has rails to lash to.
                if(item==Tool.Strap && game.Hull!=ShipType.Dray) continue;
                int row=Print.Row(item)-1;
                if(row<0 || !prints.Remove(row)) continue;
                if(Owns(item)) { prints.Add(row); continue; }
                prints.Insert(0,row);
                return row;
            }
            return -1;
        }

        bool Owns(Tool item)
        {
            if(item==Tool.Foam && game.Foam.Filler.HasGun) return true;
            if(item!=Tool.Box) return game.Pack.Store.Owns(item) || game.Stores.Owns(item);
            for(int i=0;i<game.Manifest.Capacity;i++) if(game.Manifest[i] is { Kind:FreightKind.Ore }) return true;
            return false;
        }

        // Keep raw ore separate from the bars the ship can actually spend.
        readonly HashSet<string> wantedOre=new();

        // Show only stores that would contribute, in the same order as
        // HomeLedger.Print / Shift and Crafting.Begin. Has includes the surplus.
        string PrintSource(int have,int count,int tray,int pack)
        {
            int left=Mathf.Min(have,count);
            string source="";
            void Take(string name,int amount)
            {
                if(left<=0 || amount<=0) return;
                source+=(source==""?"":" + ")+name;
                left-=amount;
            }
            Take("Printer",tray);
            Take("Pack",pack);
            Take("Ship",left);
            return source;
        }

        void DrawNeeds(Crafting goods,in Print row,bool paid,bool shortfall)
        {
            Text(856,198,"Material",14,SteelText,130);
            Text(1032,198,paid?"Paid":"Have / need",14,SteelText,108,true);
            Fill(856,228,284,1,Lip);
            int lines=row.Cost.Length+(row.OilGrams>0?1:0);
            float y=231,step=Mathf.Min(83,275f/lines);
            bool local=game.Standing(out int world,out _,out _);
            var home=local && !goods.Guest?Workshop(world):null;
            wantedOre.Clear();
            string collect=null;
            foreach(var (what,count) in row.Cost)
            {
                var item=Stuff.Item(what);
                int have=paid?count:goods.Has(what),need=count-have;
                int stored=goods.Yard?.Lockers[game.Pack.Locker].Holds(item)??0;
                string source=paid?"":PrintSource(have,count,stored,game.Pack.Store.Holds(item));
                if(goods.Shown.Waiting) source="Printer";
                int tray=need>0?AtFurnace(home,item):0;
                bool melting=need>tray && Melting(home,what);
                if(tray>0) collect??=Items.Of(item).Name.ToLowerInvariant();
                var slot=new Rect(856,y,284,step);
                game.Hands.Offer(slot);
                CardAt(slot,item,count,"Per print");
                if(game.Hands.On(slot)) Plate(slot,Burnished);
                KitImage(item,RowIcon(new Rect(856,y,40,42)));
                Text(899,y-2,Items.Of(item).Name,15,Ivory,133);
                Text(1032,y-2,paid?count.ToString():$"{have} / {count}",16,need>0?Brass:water,108,true);
                string detail=source;
                var recipe=goods.Melt(what);
                if(shortfall && need>0 && recipe.Main!=Matter.Air)
                {
                    string input=Ingredient(recipe.Main);
                    foreach(var part in recipe.With)
                    {
                        var ore=part.Or!=Matter.Air && goods.Raw(part.Ore)==0 && goods.Raw(part.Or)>0?part.Or:part.Ore;
                        input+=" + "+Ingredient(ore).ToLowerInvariant();
                    }
                    string note="";
                    if(step>=70)
                    {
                        var ore=recipe.Main;
                        int raw=goods.Raw(ore);
                        if(tray>0) note=$"{tray} in the furnace tray";
                        else if(melting || AtFurnace(home,Stuff.Item(ore))>0) note="In the furnace";
                        else if(raw>0)
                        {
                            int carried=game.Pack.Store.Holds(Stuff.Item(ore));
                            string where=carried==raw?"your pack":carried==0?"ship stores":"pack and stores";
                            note=$"{raw} {Crafting.Plain(ore).ToLowerInvariant()} in {where}";
                        }
                        else if(ore==Matter.Iron && game.Poor && local && world==0) note="Red rock near your first landing";
                    }
                    detail=(source==""?"":source+"   /   ")+input;
                    if(note!="") Text(899,y+43,note,13,water,241);
                }
                Text(899,y+19,detail,Measured(detail,14)>241?12:14,SteelText,241);
                y+=step;
                Fill(856,y-1,284,1,Lip);

                string Ingredient(Matter ore)
                {
                    string name=Crafting.Plain(ore);
                    if(need>tray && !melting && goods.Raw(ore)==0 && AtFurnace(home,Stuff.Item(ore))==0) wantedOre.Add(name);
                    return name;
                }
            }
            if(row.OilGrams>0)
            {
                int have=paid?row.OilGrams:goods.OilAvailable();
                Text(856,y,"Oil (g)",15,Ivory,92);
                Text(949,y,paid?have.ToString():$"{have} / {row.OilGrams}",15,have<row.OilGrams?Brass:water,191,true);
                Text(856,y+24,paid?"":PrintSource(have,row.OilGrams,0,goods.OilAvailable(true)),14,SteelText,284);
            }
            if(!shortfall) return;
            int oil=goods.MissingOil(row);
            if(oil>0)
            {
                Text(648,524,$"Need {oil} g more oil. Fill a canister at the black seep.",16,Brass,492);
                Text(648,557,game.Foam.Filler.HasGun ? "Take the foam gun by the foam socket." : "No oil? Print Sealing foam or use a home socket.",15,Ivory,492);
            }
            else FurnaceHint(home,local && !goods.Guest,collect);
            if(wantedOre.Count!=0) DrawOreLead(wantedOre);
        }

        // Only match the names visible on this pilot's map. Prefer a named
        // ingredient, then the nearest unexplored mark. Never uncover a vein.
        void DrawOreLead(HashSet<string> wanted)
        {
            if(!game.Standing(out int world,out double lat,out double lon)) return;
            int lead=-1;
            float distance=float.MaxValue;
            bool known=false;
            // Iron is the red outcrop at the first landing. None of the starter marks points to it.
            bool ironOnly=game.Poor && world==0 && wanted?.Count==1 && wanted.Contains(Crafting.Plain(Matter.Iron));
            for(int i=0;i<game.Map.SurfacePinCount(world);i++)
            {
                var pin=game.Map.Place(world,i);
                if(pin.Kind!=PlaceKind.Ore) continue;
                bool named=pin.Name!=Expedition.Unknown;
                if(named ? wanted?.Contains(pin.Name)!=true : known || ironOnly) continue;
                float far=Expedition.Course(game,lat,lon,pin.Latitude,pin.Longitude).magnitude;
                if(named==known && far>=distance) continue;
                (lead,distance,known)=(i,far,named);
            }
            if(lead<0) return;
            var r=new Rect(648,598,492,42);
            string range=distance<1000?$"{distance:0} m":$"{distance/1000:0.#} km";
            string label=$"{game.Map.Place(world,lead).Name}     /     {OceanWorld.Name(world)}     /     {range}";
            if(game.Map.GuidanceIndex(world)==lead) Text(r.x,r.y+8,"Following     "+label,17,water,r.width,true);
            else if(KitButton(r,"Follow     "+label)) game.Map.Follow(game,world,lead);
        }

        HomeSite Workshop(int world)
        {
            HomeSite home=null;
            foreach(var site in game.Home.Ledger.Sites)
                if(site.Standing && site.Anchor.World==world && site.Owner==game.FreightPeer)
                {
                    if(site.Has(HomeKind.Furnace)) return site;
                    home=site;
                }
            return home;
        }

        // A furnace consumes its inputs as soon as it starts a batch.
        // Do not send the pilot out for the very ore that is melting.
        static bool Melting(HomeSite home,Substance what)
        {
            if(home==null) return false;
            foreach(var oven in home.Furnaces.Values)
                if(oven.State.Recipe!=0 && Furnace.Row(oven.State).Makes==what) return true;
            return false;
        }

        static int AtFurnace(HomeSite home,Tool item)
        {
            if(home==null) return 0;
            int count=0;
            foreach(var (id,store) in home.Lockers)
                if(home.Fittings.TryGetValue(id,out var f) && f.Kind==HomeKind.Furnace) count+=store.Holds(item);
            return count;
        }

        void FurnaceHint(HomeSite home,bool local,string collect)
        {
            string next="Use a powered furnace at home.";
            string how="Low-grade ore can take several lumps per bar.";
            string transfer="Load ore up top. Move bars from the lower tray to your pack.";
            if(collect!=null)
            {
                next=$"Collect {collect} from your furnace.";
                how="Move bars from the lower tray into your pack.";
                transfer="Return to the ship printer with your materials.";
            }
            else if(local)
            {
                bool oven=home?.Has(HomeKind.Furnace)==true;
                bool power=home!=null && (home.Power.Now.Heat>0 || home.Power.Makers.Count>0);
                if(!oven || !power && !home.Has(HomeKind.PowerPost))
                {
                    var part=oven?HomeKind.PowerPost:HomeKind.Furnace;
                    HomeWheel.Find(part,out int page,out _);
                    next=home==null && game.Pack.Store.Holds(Tool.Kit)>0?$"Unfold your building crate within {HomeCable.Length:0} m of the ship.":
                        oven?"Fit a power post. Run its cable to the ship.":"Fit a furnace on a floor in your shelter.";
                    string parts=game.Hands.OnPad?Hands.Sign(game.Settings.Physical(Ctx.Build,Btn.L1)).ToString():
                        KeyMap.Now(KeyMap.Place.Foot,"Q");
                    how=KeyMap.Told+$"Builder     /     Hold {parts}     /     {HomeWheel.Pages[page].name}     /     {HomeWheel.Name(part)}";
                    if(!oven && !power) transfer="Connect a power post. Load ore above, take bars below.";
                    int lacks=HomeCost.Of(part).Blocks-game.Home.BuildStock(home);
                    if(lacks>0)
                    {
                        next=$"{HomeWheel.Name(part)} needs {lacks} kg more stock (building blocks).";
                        how=game.StockOffer();
                        transfer="At the helm, open Map > Ship and buy building crates.";
                    }
                }
                else if(!power && !home.Cable.Plugged) next="Plug the power post cable into the ship.";
                else if(!power && home.Cable.Lever!=HomeLever.FromShip) next="Set the power post to charge your home.";
            }
            Plate(new Rect(648,511,492,83),Inset,6);
            Text(658,511,next,16,Ivory,472);
            Text(658,537,how,15,Brass,472);
            Text(658,563,transfer,15,SteelText,472);
        }
    }
}
