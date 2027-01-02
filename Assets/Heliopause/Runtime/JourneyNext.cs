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
        internal string StockOffer(string shortage,int missing,out string[] lines)
        {
            var site=LandingSite.Current;
            string range=site.Valid?StarMap.Range(FreightRoute.Offset(this,site.East,site.North).magnitude):
                site.Normal.y>0?OceanWorld.Name(site.World):"unavailable";
            const int blocks=CourierManifest.StockKg, price=CourierManifest.StockPrice;
            string action=Crew?.Active==true && !Crew.IsHost?"Ask the host to buy at":
                Manifest.Credits<price?$"Need {price-Manifest.Credits} more cr for":
                FreightDepot.Attending(this)?"Buy at":$"Land within {CourierManifest.Reach} m of";
            string route=$"{action} SITE ({range}). Helm map > Ship";
            string quote=$"{blocks/Items.KitKg} crates ({blocks} blocks) for {price} cr";
            lines=null;
            if(Hull==ShipType.Swift && !Creative && Crew?.Active!=true)
            {
                lines=new[] {
                    shortage.Length<=40?shortage:$"{missing:N0} blocks missing",
                    "SITE · "+quote,
                    route.Length<=40?route:$"{action} SITE · Map > Ship"
                };
            }
            return $"{shortage}. {route}    {quote}";
        }
    }

    internal sealed partial class HomeField
    {
        // Creative keeps its own power hint. Journeys mark only the pinned quest target.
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
                bool post=site.CableOutlet(out var at);
                bool far=post && !Port(site,game.FreightPeer,out _);
                game.Suggest(!post?"Low power. Craft a power post in pack":far?$"Almost no power. Park within {HomeCable.Length:0} m":"Almost no power. Plug into Swift",
                    ()=>!PowerTipInPrompt() && starved==v && hungry>2 && !site.Cable.Plugged && site.Power.Now.Heat<Meagre &&
                        post==site.CableOutlet(out _) && (!post || far==!Port(site,game.FreightPeer,out _)),
                    ()=>v.WarnedFurnace=true,3,furnace:true);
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
                if(!site.CableOutlet(out var post) || post.Kind==HomeKind.FieldDoor || v.Wound>=0) on=false;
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
        // Bit positions in existing saves, including gaps left by retired hints. 10 was the radar.
        enum Clue { Pit=6, Almanac=9 }
        internal int clues;
        float pondered, sunk;

        static int Bit(Clue clue) => 1<<(int)clue;

        internal bool ScanAdvice()
        {
            const string line="F1   Read this entry in the Almanac";
            var scan=Pack.Scanner;
            if((clues & Bit(Clue.Almanac))==0 && Settings.hints && scan.Name is string name && Book?.Scan(scan)!=null)
                Suggest(line,()=>scan.Aiming && scan.Name==name,()=>clues|=Bit(Clue.Almanac),1);
            return advice?.Text==line;
        }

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

            if(sunk>5 && !Told(Clue.Pit))
                Offer(Bit(Clue.Pit),"Walk into the wall and dig upwards",InPit);
        }

        internal HomeSite Workshop(int world)
        {
            HomeSite home=null;
            foreach(var site in Home.Ledger.Sites)
                if(site.Standing && site.Anchor.World==world && site.Owner==FreightPeer)
                {
                    if(site.Has(HomeKind.Furnace)) return site;
                    home=site;
                }
            return home;
        }

        // Where the crate would stand, before it stands there. Empty if the ship can feed it.
        internal string CableShort(HomeSite draft,ushort cell,int door)
        {
            if(!Poor || Crew?.Active==true || !Settled) return "";
            var outlet=HomeSite.DoorOutlet(HomeLedger.KitDoor(cell,door));
            if(Home.CableReach(draft,FreightPeer,outlet,out var port)!=HomeRefusal.ShortCable) return "";
            int far=CeilToInt(Vector3.Distance(port,HomeField.Outlet(outlet)));
            return $"Your ship is {far} m away. Her power cable reaches {HomeCable.Length:0} m";
        }
        bool Settled => !Hovering && !InOrbit;
    }

    public sealed partial class Instruments
    {
        readonly List<int> prints=new();

        void Prints(Crafting goods)
        {
            prints.Clear();
            for(int i=0;i<Print.Table.Length;i++)
                if((goods.Yard!=null?Print.Table[i].Home:Print.Table[i].Ship) && goods.Knows(Print.Table[i]))
                {
                    if(Print.Table[i].Makes==Tool.Grip) prints.Insert(prints.IndexOf(Print.Row(Tool.Lamp)-1)+1,i);
                    else prints.Add(i);
                }
        }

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
            int lines=row.Cost.Length+(row.OilGrams>0?1:0)+(row.Blocks>0?1:0);
            float y=231,step=Mathf.Min(83,275f/lines);
            if(row.Blocks>0 && (paid || goods.CanSpendBlocks))
            {
                int have=paid?row.Blocks:goods.Blocks;
                KitImage(Inventory.Tool.Kit,RowIcon(new Rect(856,y,40,42)));
                Text(899,y-2,"Blocks",15,Ivory,133);
                Text(1032,y-2,paid?row.Blocks.ToString():$"{have} / {row.Blocks}",16,have<row.Blocks?Brass:water,108,true);
                if(!paid) Text(899,y+19,goods.BlockSource(row.Blocks),14,SteelText,241);
                y+=step;
                Fill(856,y-1,284,1,Lip);
            }
            bool local=game.Standing(out int world,out _,out _);
            var home=local && !goods.Guest?game.Workshop(world):null;
            foreach(var (what,count) in row.Cost)
            {
                var item=Stuff.Item(what);
                int have=paid?count:goods.Has(what),need=count-have;
                int stored=goods.Yard?.Lockers[game.Pack.Locker].Holds(item)??0;
                string source=paid?"":PrintSource(have,count,stored,game.Pack.Store.Holds(item));
                if(goods.Shown.Waiting) source="Printer";
                int tray=need>0?AtFurnace(home,item):0;
                bool melting=need>tray && Melting(home,what);
                var slot=new Rect(856,y,284,step);
                game.Hands.Offer(slot);
                CardAt(slot,item,count,"Per print");
                if(game.Hands.On(slot)) Plate(slot,Burnished);
                KitImage(item,RowIcon(new Rect(856,y,40,42)));
                Text(899,y-2,Items.Of(item).Name,15,Ivory,133);
                Text(1032,y-2,paid?count.ToString():$"{have} / {count}",16,need>0?Brass:water,108,true);
                string detail=source;
                float left=899;
                var recipe=goods.Melt(what);
                if(shortfall && need>0 && recipe.Main!=Matter.Air)
                {
                    // Keep the input signs in recipe order beside the same list of names.
                    void InputSign(Matter ore)
                    {
                        game.Map.Signs.Draw(new Vector2(left+8,y+33),17,PlaceKind.Ore,SteelText,Crafting.Plain(ore));
                        left+=17;
                    }
                    InputSign(recipe.Main);
                    string input=Crafting.Plain(recipe.Main);
                    foreach(var part in recipe.With)
                    {
                        var ore=part.Or!=Matter.Air && goods.Raw(part.Ore)==0 && goods.Raw(part.Or)>0?part.Or:part.Ore;
                        InputSign(ore);
                        input+=" + "+Crafting.Plain(ore).ToLowerInvariant();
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
                    }
                    detail=input+(source==""?"":"   /   "+source);
                    if(Measured(detail,12)>1140-left)
                    {
                        // Leave the full ingredient list on its own line in a tight row.
                        detail=input;
                        if(source!="" && step>=70) note=source+(note==""?"":"   /   "+note);
                    }
                    if(note!="") Text(899,y+43,note,13,water,241);
                }
                int size=14;
                while(size>10 && Measured(detail,size)>1140-left) size--;
                Text(left,y+19,detail,size,SteelText,1140-left);
                y+=step;
                Fill(856,y-1,284,1,Lip);
            }
            if(row.OilGrams>0)
            {
                int have=paid?row.OilGrams:goods.OilAvailable();
                game.Map.Signs.Draw(new Vector2(865,y+14),18,PlaceKind.Water,Ivory,Pool.Name(Pool.Oil));
                Text(879,y,"Oil (g)",15,Ivory,69);
                Text(949,y,paid?have.ToString():$"{have} / {row.OilGrams}",15,have<row.OilGrams?Brass:water,191,true);
                Text(856,y+24,paid?"":PrintSource(have,row.OilGrams,0,goods.OilAvailable(true)),14,SteelText,284);
            }
            if(!shortfall) return;
            int oil=goods.MissingOil(row);
            if(oil>0) Text(648,524,$"Need {oil} g more oil.",16,Brass,492);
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
    }
}
