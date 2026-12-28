using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // In a journey the builder's wheel and the printer show the next useful thing first, and what
    // it still needs. No list of tasks, only an answer where somebody asks the machine.
    internal sealed partial class HomeField
    {
        // The part that is missing for a home that melts ore, and one line about it.
        internal HomeKind Next(out string line)
        {
            line="";
            if(!game.Poor || game.Crew?.Active==true) return HomeKind.None;
            HomeSite site=null;
            foreach(var v in order) if(v.Site.Owner==game.FreightPeer && v.Site.Standing) { site=v.Site; break; }
            if(site==null)
            {
                bool stands=false;
                foreach(var s in Ledger.Sites) stands|=s.Standing;
                if(!stands) line="Unfold your building crate first. A furnace needs a floor";
                return HomeKind.None;
            }
            var next=!site.Has(HomeKind.Furnace)?HomeKind.Furnace:!site.Has(HomeKind.PowerPost)?HomeKind.PowerPost:HomeKind.None;
            if(next==HomeKind.None) return next;
            int lacks=HomeShape.Kg(next)-Ledger.Within(game.FreightPeer,site,this);
            line=lacks>0?$"{HomeShape.Name(next)} next. {lacks} kg of stock missing":
                next==HomeKind.Furnace?"Furnace next. It melts your ore":"Power post next. It holds the cable of your ship";
            return next;
        }

        // Somebody whose furnace gets next to nothing never gets on. He is told once, and the plug
        // of the ship cable glows until it sits in the ship.
        const float Meagre=3; // kW
        float hungry;
        bool told;
        byte starved;
        GameObject beacon;
        Light shine;
        Material ember;
        Mesh halo;

        void Hunger(View v,float dt)
        {
            var site=v.Site;
            // The home was taken down meanwhile.
            if(starved!=0 && Ledger.Find(starved)==null) { hungry=0; starved=0; told=false; }
            if(starved!=0 && starved!=site.Id) return;
            bool want=false;
            if(Host && !site.Cable.Plugged && v.Distance<60)
                foreach(var f in site.Fittings.Values)
                    want|=f.Kind==HomeKind.Furnace && site.Lockers.TryGetValue(f.Id,out var store) && Furnaces.Of(site,f.Id).Busy(store,true);
            want&=site.Power.Now.Heat<Meagre;
            if(want) { hungry+=dt; starved=site.Id; }
            else if(site.Cable.Plugged || !site.Has(HomeKind.Furnace)) { hungry=0; starved=0; told=false; }
            if(hungry>2 && !told && !game.Pack.Open && game.Message.Length==0)
            {
                told=true;
                bool post=site.Find(HomeKind.PowerPost,out var at);
                bool far=post && !Port(site,game.FreightPeer,out _);
                game.CrewNotice("Almost no power. Your ship can feed it"+(!post?" through a power post.":far?$" from within {HomeCable.Length:0} m.":"."),9);
            }
            Glow(v,told && starved==site.Id);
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
        enum Clue { Crate, Graphite, Printer, Stock, Full, Buried, Pit }
        internal int clues;
        float pondered, sunk;

        void Ponder(float dt)
        {
            if(!Poor || Crew?.Active==true || (pondered-=dt)>0) return;
            pondered=.5f;
            // How long he has stood in a hole of his own without digging on.
            var feet=Rotation*transform.position;
            double east=Latitude*OceanWorld.Radius+feet.x, north=SurfaceAngle*OceanWorld.Radius+feet.z;
            bool pit=Outside && !Home.Indoors && Seat==Station.Walking && !Hovering && !InOrbit && Cutter.Doing==GroundTool.Work.None &&
                OceanWorld.IntactHeight(east,north)-Local.Position.y-feet.y>2;
            sunk=pit?sunk+.5f:0;
            if(AtTitle || Paused || Pack.Open || Message.Length>0 || Goods.Telling || Goods.Flight.Busy) return;
            bool stands=false, idle=false, powered=false;
            foreach(var site in Home.Ledger.Sites)
            {
                if(!site.Standing) continue;
                stands=true;
                powered|=site.Cable.Plugged && site.Has(HomeKind.Furnace);
                foreach(var (id,store) in site.Lockers)
                    idle|=site.Fittings.TryGetValue(id,out var f) && f.Kind==HomeKind.Furnace && store.Holds(Stuff.Item(Matter.Iron))>0 && store.Holds(Stuff.Item(Matter.Graphite))==0 && Furnaces.Of(site,id).Next(store)==0;
            }
            bool bars=false, ore=false;
            foreach(var item in Goods.Held) { bars|=Stuff.IsMaterial(item); ore|=Stuff.IsOre(item); }
            int stock=Home.Ledger.Stock(FreightPeer);
            if(ore && !stands && Pack.Store.Holds(Tool.Kit)>0 && Outside) Say(Clue.Crate,"Your building crate unfolds into a shelter. Your furnace goes inside.");
            else if(idle) Say(Clue.Graphite,"Iron alone does not melt. It needs a little graphite.");
            else if(bars) Say(Clue.Printer,"The printer in your ship makes tools of it. It hangs beside the entry.");
            else if(powered && stock<HomeShape.Kg(HomeKind.PowerPost)) Say(Clue.Stock,$"{stock} kg of building stock left. Freight terminals sell more.");
            if(sunk>5) Say(Clue.Pit,"Out of a hole: earth mover on, walk against the wall and look up. It digs a ramp.");
            if(Outside && AtUnknown) Say(Clue.Buried,"The ore lies under the ground here. Dig down.");
            if(Mass is var mass && mass.LoadKg>=.95f*mass.RatedKg) Say(Clue.Full,"Your ship is full. This is where the test ends, larger ships come next.");

            void Say(Clue what,string line)
            {
                int bit=1<<(int)what;
                if((clues&bit)!=0) return;
                clues|=bit;
                Notify(line,8);
            }
        }

        // Beside a mark of something that he has never held.
        bool AtUnknown
        {
            get
            {
                if(!Standing(out int world,out double lat,out double lon)) return false;
                for(int i=0;i<Map.SurfacePinCount(world);i++)
                    if(Map.Place(world,i) is var place && place.Name==Unknown && Course(this,lat,lon,place.Latitude,place.Longitude).magnitude<9) return true;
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
        static readonly Tool[] helpful={ Tool.Box, Tool.Lamp, Tool.Foam, Tool.Monocular, Tool.Detector };
        readonly List<int> prints=new();

        // The rows that this pilot knows, the next useful one first. Minus one if none is.
        int Prints(Crafting goods)
        {
            prints.Clear();
            for(int i=0;i<Print.Table.Length;i++) if(goods.Knows(Print.Table[i])) prints.Add(i);
            if(!game.Poor || goods.Guest) return -1;
            foreach(var item in helpful)
            {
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
            if(item!=Tool.Box) return game.Pack.Store.Holds(item)+game.Stores.Holds(item)>0;
            for(int i=0;i<game.Manifest.Capacity;i++) if(game.Manifest[i] is { Own:true }) return true;
            return false;
        }

        // What a material is melted from, as one would say it.
        static string From(Substance s)
        {
            int row=Array.FindIndex(Smelt.Table,r=>r.Makes==s);
            if(row<0) return "";
            string text=Crafting.Plain(Smelt.Table[row].Main).ToLowerInvariant();
            foreach(var part in Smelt.Table[row].With) text+=" and "+Crafting.Plain(part.Ore).ToLowerInvariant();
            return text;
        }
    }
}
