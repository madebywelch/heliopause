using UnityEngine;

namespace Heliopause
{
    public sealed partial class CourierManifest
    {
        // One whole consignment fits beside the six starter crates.
        internal const int ReturnCrates=34, ReturnKg=ReturnCrates*Items.KitKg;
        internal const int IronLumps=(int)(ReturnKg/Stuff.LumpKg);

        // Even trace ore must cover the whole order in one box.
        internal const int TurnstoneBars=40;
        internal static readonly int NickelLumps=Mathf.CeilToInt(TurnstoneBars/
            (Smelt.Table[Smelt.Row(Matter.Nickel)-1].Bars*Smelt.Yield(0)));

        internal int OreAboard(Expedition game,Matter ore)
        {
            var item=Stuff.Item(ore);
            int count=game.Stores.Holds(item);
            foreach(var box in slots)
                if(box is { Own:true, Aboard:true, Lumps:not null })
                    foreach(var stack in box.Lumps)
                        if(stack.Item==item) count+=stack.Count;
            return count;
        }

        internal string IronOrder(Expedition game,int count)
        {
            if(game.Hull!=ShipType.Dray || game.Crew?.Visiting==true) return "Dray captain only";
            if(game.Crew?.Active==true && !game.Crew.IsHost) return "Host only";
            if(count<IronLumps) return "Load banded iron in ship stores or boxes on deck";
            var ledger=game.Home.Ledger;
            if(!ledger.Provisioned(game.FreightPeer) || ledger.Stock(game.FreightPeer)>HomeLedger.Issued-ReturnKg)
                return $"Make room for {ReturnCrates} crates on the racks";
            return OceanWorld.World!=2 || !game.FreightLanded ? "Land on dry ground on Lumen" : null;
        }

        internal bool DeliverIron(Expedition game)
        {
            var reason=IronOrder(game,OreAboard(game,Matter.Iron));
            if(reason!=null) return Report(reason,false);
            var iron=Stuff.Item(Matter.Iron);
            int left=IronLumps;
            var stores=game.Stores;
            for(int i=0;i<stores.Slots.Length && left>0;i++)
                if(stores.Slots[i].Item==iron) left-=stores.Draw(i,left);
            foreach(var box in slots)
            {
                if(left==0) break;
                if(box is not { Own:true, Aboard:true, Lumps:not null }) continue;
                var rest=new System.Collections.Generic.List<ItemStack>();
                int before=left;
                foreach(var lump in box.Lumps)
                {
                    var stack=lump;
                    if(stack.Item==iron && left>0)
                    {
                        int n=System.Math.Min(left,stack.Count);
                        left-=n;
                        stack.Charge-=stack.Charge*n/stack.Count;
                        stack.Count-=(byte)n;
                    }
                    if(stack.Count>0) rest.Add(stack);
                }
                if(before!=left) box.Hold(rest);
            }
            game.Home.Ledger.Restock(game.FreightPeer,ReturnKg);
            Persist(game);
            return Report($"Iron delivered    /    {ReturnCrates} building crates aboard");
        }
    }

    public sealed partial class StarMap
    {
        readonly Rect freight=new(598,33,142,43);
        int? repairPrice;
        bool stocking, trading;
        readonly Rect trade=new(632,588,228,44);

        public bool FreightOpen {get;private set;}
        public Rect FreightButton=>Pixels(freight);

        void ClearConfirmation()
        {
            repairPrice=null;
            stocking=trading=false;
        }

        static void Answer(Expedition game,bool done)
        {
            if(done) game.SwitchSound(true);
            else game.Refused();
        }

        bool FreightInput(Expedition game)
        {
            if(suit) return false;
            var repair=repairPrice;
            bool stock=stocking, confirmTrade=trading;
            ClearConfirmation();
            var manifest=game.Manifest;
            if(freight.Contains(pointer) || !FreightOpen && Services.Contains(pointer))
            {
                FreightOpen=!FreightOpen;
                if(FreightOpen) plot.ReleaseFrame();
                game.SwitchSound(FreightOpen);
                return true;
            }
            if(!FreightOpen) return false;
            if(game.Hull==ShipType.Dray && trade.Contains(pointer))
            {
                if(confirmTrade) Answer(game,manifest.DeliverIron(game));
                else if(manifest.IronOrder(game,manifest.OreAboard(game,Matter.Iron))==null)
                {
                    trading=true;
                    game.SwitchSound(true);
                }
                return true;
            }
            if(Services.Contains(pointer))
            {
                if(manifest.CanRepair(game)!=null) return true;
                int cost=manifest.RepairCost(game);
                if(repair==cost) Answer(game,manifest.Repair(game));
                else { repairPrice=cost; game.SwitchSound(true); }
                return true;
            }
            if(restock.Contains(pointer))
            {
                if(manifest.CanRestock(game)!=null) return true;
                if(stock) Answer(game,manifest.Restock(game));
                else { stocking=true; game.SwitchSound(true); }
                return true;
            }
            return false;
        }

        static int Bearing(Vector2 offset)=>Mathf.RoundToInt(Mathf.Atan2(offset.x,offset.y)*Mathf.Rad2Deg+360)%360;

        static string DepotStatus(Expedition game)
        {
            if(FreightDepot.Attending(game)) return "Depot services available";
            var site=LandingSite.Current;
            if(site.Normal.y<=0) return "";
            string where=OceanWorld.Name(site.World);
            if(site.Valid)
            {
                var offset=FreightRoute.Offset(game,site.East,site.North);
                where=offset.magnitude<1?"Below":$"{Range(offset.magnitude)}    {Bearing(offset):000}°";
            }
            return $"Depot    /    Land within {CourierManifest.Reach} m of SITE    /    {where}";
        }

        void DrawShip(Expedition game,in ShipMass mass)
        {
            Fill(new Rect(28,100,852,365),panel);
            Text(new Rect(48,115,194,36),"Ship mass",23,paper,bold:true);
            Text(new Rect(242,115,618,36),DepotStatus(game),16,aqua,TextAnchor.MiddleRight);
            void Weight(int y,string name,float kg,bool total=false)
            {
                Fill(new Rect(48,y,812,1),rule);
                Text(new Rect(48,y,528,36),name,17,total?aqua:paper,bold:total);
                Text(new Rect(584,y,276,36),$"{kg:N1} kg",17,total?aqua:paper,TextAnchor.MiddleRight,total);
            }
            Weight(160,"Dry ship",mass.DryKg);
            Weight(196,"Water",mass.WaterKg);
            Weight(232,"Vehicles",mass.TrikeKg);
            Weight(268,"Cargo",mass.CargoKg);
            Weight(304,"Fuel cells",mass.CellKg);
            Weight(340,"Stores",mass.StoreKg);
            Weight(game.Hull==ShipType.Dray?376:392,"Total",mass.Kilograms,true);
            if(game.Hull!=ShipType.Dray) return;

            var manifest=game.Manifest;
            int nickel=manifest.OreAboard(game,Matter.Nickel);
            Text(new Rect(48,418,560,36),$"Turnstone    /    Lumen nickel for {CourierManifest.TurnstoneBars} hard alloy bars",17,paper);
            Text(new Rect(608,418,252,36),$"{nickel*Stuff.LumpKg:N0} / {CourierManifest.NickelLumps*Stuff.LumpKg:N0} kg aboard",17,
                nickel>=CourierManifest.NickelLumps?aqua:paper,TextAnchor.MiddleRight);
            int count=manifest.OreAboard(game,Matter.Iron);
            string reason=manifest.IronOrder(game,count);
            Fill(new Rect(28,479,852,180),panel);
            Text(new Rect(48,494,812,36),"Lumen    /    Banded iron",23,paper,bold:true);
            Text(new Rect(48,536,812,36),$"Bring {CourierManifest.ReturnKg:N0} kg of ore for {CourierManifest.ReturnCrates} building crates",18,paper);
            Text(new Rect(48,536,812,36),$"{count*Stuff.LumpKg:N0} kg aboard",17,aqua,TextAnchor.MiddleRight);
            Fill(new Rect(48,577,812,1),rule);
            Text(new Rect(48,588,576,44),reason??"Take the building stock home",16,reason==null?aqua:muted);
            Button(trade,trading?"Confirm exchange":"Deliver iron",reason==null,true);
        }

        void DrawFreightSummary(Expedition game,in ShipMass mass)
        {
            var manifest=game.Manifest;
            void Line(int y,string text,int size,Color tint,bool right=false)=>
                Text(new Rect(job.x,job.y+y,job.width,26),text,size,tint,right?TextAnchor.MiddleRight:TextAnchor.MiddleLeft);
            Line(0,"BALANCE",14,aqua);
            Line(0,$"{manifest.Credits:N0} cr",16,paper,true);
            if(FreightOpen)
            {
                int cost=manifest.RepairCost(game);
                string reason=manifest.CanRepair(game);
                var damage=game.damage;
                Line(26,$"Hull    {damage.Integrity:0}%",16,damage.Integrity<99.9f?gold:paper);
                Line(26,$"Gear    {damage.LegsIntact} / 4",16,damage.LegsIntact<4?gold:paper,true);
                Line(52,$"Leaks    {damage.LeakCount}",16,damage.CanSeal?paper:gold);
                if(game.VesselLights!=null)
                {
                    bool broken=game.VesselLights.NeedsService;
                    Line(52,broken?"Lights damaged":"Lights intact",16,broken?gold:paper,true);
                }
                Line(78,"Ship mass",16,muted);
                Line(78,$"{mass.Kilograms:N1} kg",16,paper,true);
                if(reason!=null)
                {
                    Line(116,cost>0?reason:"No repairs needed",15,muted);
                    if(cost>0) Line(116,$"{cost:N0} cr",16,gold,true);
                }
                else Button(Services,(repairPrice==cost?"Confirm":"Repair ship")+$"    {cost:N0} cr",true,true);
                Line(153,$"Building crates  {game.Home.Ledger.Stock(game.FreightPeer)/Items.KitKg:N0}",15,muted);
                string held=manifest.CanRestock(game);
                if(held!=null) Text(restock,held,14,muted,TextAnchor.MiddleRight);
                else Button(restock,stocking?$"Confirm   {CourierManifest.StockPrice} cr":$"+{CourierManifest.StockKg/Items.KitKg} crates   {CourierManifest.StockPrice} cr",true,stocking);
                return;
            }
            Line(30,"Ship mass",16,muted);
            Line(30,$"{mass.Kilograms:N1} kg",16,paper,true);
            Line(59,"Payload",16,muted);
            Line(59,$"{mass.PayloadKg:N1} kg",16,paper,true);
            Button(Services,suit?"Ship services at the helm":"Ship services",!suit,true);
        }

        void DrawFreightHint(Expedition game)
        {
            var manifest=game.Manifest;
            string hint=manifest.Message;
            if(repairPrice.HasValue) hint="Confirm full service or click elsewhere to keep flying.";
            if(stocking) hint=$"Pay {CourierManifest.StockPrice} cr for {CourierManifest.StockKg/Items.KitKg} building crates?";
            if(!string.IsNullOrEmpty(hint)) Text(new Rect(28,749,852,40),hint,16,gold);
        }
    }
}
