using UnityEngine;

namespace Heliopause
{
    public sealed partial class StarMap
    {
        readonly Rect freight=new(598,33,142,43);
        int? repairPrice;
        bool stocking;

        public bool FreightOpen {get;private set;}
        public Rect FreightButton=>Pixels(freight);

        void ClearConfirmation()
        {
            repairPrice=null;
            stocking=false;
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
            bool stock=stocking;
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
            Weight(392,"Total",mass.Kilograms,true);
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
