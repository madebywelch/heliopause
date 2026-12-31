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
        readonly Rect trade=new(394,573,210,43), repairButton=new(392,400,212,43);
        readonly Rect systemMap=new(58,650,175,44), back=new(244,650,155,44);
        Texture2D stockSign;

        public bool FreightOpen {get;private set;}
        public Rect FreightButton=>Pixels(FreightOpen?systemMap:freight);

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

        void LeaveShip(Expedition game,bool system)
        {
            ClearConfirmation();
            FreightOpen=false;
            if(system && (FocusedWorld>=0 || plot.Family>=0)) plot.Reset();
            plot.Calculate();
            game.Hands.Put(FreightButton.center);
            game.SwitchSound(false);
        }

        bool FreightInput(Expedition game)
        {
            if(suit) return false;
            var repair=repairPrice;
            bool stock=stocking, confirmTrade=trading;
            ClearConfirmation();
            var manifest=game.Manifest;
            if(!FreightOpen)
            {
                if(!freight.Contains(pointer)) return false;
                FreightOpen=true;
                oreHelp=false;
                plot.ReleaseFrame();
                game.Hands.Put(StockButton.center);
                game.SwitchSound(true);
                return true;
            }
            if(systemMap.Contains(pointer)) { LeaveShip(game,true); return true; }
            if(back.Contains(pointer))
            {
                if(!stock && !confirmTrade && !repair.HasValue) LeaveShip(game,false);
                return true;
            }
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
            var site=LandingSite.Current;
            if(site.Normal.y<=0) return "SITE unavailable";
            if(!site.Valid) return $"SITE depot   /   {OceanWorld.Name(site.World)}";
            var offset=FreightRoute.Offset(game,site.East,site.North);
            // Rounding just outside the boundary must not promise a valid landing.
            string distance=offset.magnitude>CourierManifest.Reach && offset.magnitude<CourierManifest.Reach+1
                ?$">{CourierManifest.Reach} m":Range(offset.magnitude);
            return $"SITE depot   /   {distance}"+(offset.magnitude>=1?$"   {Bearing(offset):000}°":"");
        }

        void DrawShip(Expedition game,in ShipMass mass)
        {
            var manifest=game.Manifest;
            Fill(new Rect(28,100,602,620),field);
            Fill(new Rect(650,100,602,620),field);
            void Pair(int x,int y,string name,string value,Color ink,int size=16)
            {
                var row=new Rect(x,y,x==694?516:544,34);
                Text(row,name,size,paper);
                Text(row,value,size,ink,TextAnchor.MiddleRight);
            }
            void Weight(int y,string name,float kg)=>Pair(58,y,name,$"{kg:N1} kg",muted);
            Pair(58,118,"Ship mass",$"{mass.Kilograms:N1} kg",aqua,21);
            Fill(new Rect(58,162,544,1),rule);
            Weight(169,"Dry ship",mass.DryKg);
            Weight(200,"Water",mass.WaterKg);
            Weight(231,"Vehicles",mass.TrikeKg);
            Weight(262,"Cargo",mass.CargoKg);
            Weight(293,"Fuel cells",mass.CellKg);
            Weight(324,"Stores",mass.StoreKg);
            Fill(new Rect(58,363,544,1),rule);
            var damage=game.damage;
            string lights=game.VesselLights==null?"":game.VesselLights.NeedsService?"Lights damaged":"Lights intact";
            Pair(58,366,$"Hull   {damage.Integrity:0}%      Gear   {damage.LegsIntact} / 4      Leaks   {damage.LeakCount}",lights,muted);
            int cost=manifest.RepairCost(game);
            string repair=manifest.CanRepair(game);
            if(cost==0) repair="No repairs needed";
            if(repair==null)
                Button(repairButton,(repairPrice==cost?"Confirm":"Repair ship")+$"   {cost:N0} cr");
            else Pair(58,402,repair,cost>0?$"{cost:N0} cr":"",gold);

            if(game.Hull==ShipType.Dray)
            {
                Fill(new Rect(58,452,544,1),rule);
                int nickel=manifest.OreAboard(game,Matter.Nickel);
                Pair(58,457,$"Turnstone   /   Nickel for {CourierManifest.TurnstoneBars} hard alloy bars",
                    $"{nickel*Stuff.LumpKg:N0} / {CourierManifest.NickelLumps*Stuff.LumpKg:N0} kg",aqua,15);
                int count=manifest.OreAboard(game,Matter.Iron);
                Pair(58,494,$"Lumen   /   Banded iron for {CourierManifest.ReturnCrates} crates",
                    $"{count*Stuff.LumpKg:N0} / {CourierManifest.ReturnKg:N0} kg",aqua,15);
                string reason=manifest.IronOrder(game,count);
                if(reason!=null) Text(new Rect(58,537,544,42),reason,16,muted);
                else Button(trade,trading?"Confirm exchange":"Deliver iron");
            }
            Fill(new Rect(58,633,544,1),rule);
            Button(systemMap,"System map");
            Button(back,"Esc   Back");
            Text(new Rect(406,650,196,44),"The world goes on",15,muted,TextAnchor.MiddleRight);

            int blocks=game.Home.Ledger.Stock(game.FreightPeer);
            const int delivery=CourierManifest.StockKg, crates=delivery/Items.KitKg, price=CourierManifest.StockPrice;
            int after=blocks+delivery, balance=manifest.Credits-price;
            Pair(680,118,"Building stock",$"{blocks:N0} blocks aboard",aqua,21);
            Fill(new Rect(680,162,544,1),rule);
            Fill(new Rect(680,182,544,132),CabinLight.Recess);
            Instruments.StockSign(new Rect(714,213,36,36),ref stockSign);
            Text(new Rect(758,202,92,58),$"{blocks:N0}",24,aqua);
            Text(new Rect(841,202,38,58),"+",22,muted);
            var crate=game.Tools.Portrait(Inventory.Tool.Kit);
            if(crate) GUI.DrawTexture(new Rect(879,195,72,72),crate,ScaleMode.ScaleToFit);
            Text(new Rect(958,202,104,58),$"× {crates}    =",21,paper);
            Instruments.StockSign(new Rect(1068,213,36,36),ref stockSign);
            Text(new Rect(1112,202,102,58),$"{after:N0}",24,aqua);
            Text(new Rect(680,266,544,34),$"Each crate holds {Items.KitKg} blocks",16,muted,TextAnchor.MiddleCenter);
            Pair(680,330,DepotStatus(game),$"{manifest.Credits:N0} cr available",aqua,17);
            Text(new Rect(680,366,544,28),$"Land on dry ground within {CourierManifest.Reach} m of SITE.",15,muted);
            Instruments.KitRow(new Rect(680,412,544,50));
            Instruments.KitRow(new Rect(680,468,544,50));
            Pair(694,420,$"{crates} building crates",$"{delivery} blocks",aqua);
            Pair(694,476,"Price",$"{price} cr",aqua);
            string held=manifest.CanRestock(game);
            if(after>HomeLedger.Issued && balance<0)
                Pair(680,533,"Shortfall",$"{after-HomeLedger.Issued:N0} blocks of space    /    {-balance:N0} cr",warning);
            else if(after>HomeLedger.Issued)
                Pair(680,533,"Rack space",$"Make room for {after-HomeLedger.Issued:N0} more blocks",warning);
            else if(balance<0)
                Pair(680,533,"Credit shortfall",$"{-balance:N0} cr",warning);
            else Pair(680,533,"After purchase",$"{after:N0} blocks aboard    /    {balance:N0} cr left",aqua);
            if(!string.IsNullOrEmpty(manifest.Message))
                Text(new Rect(680,580,544,34),manifest.Message,16,gold);
            Fill(new Rect(680,633,544,1),rule);
            if(held!=null)
            {
                game.Hands.Offer(restock);
                if(game.Hands.On(restock)) Fill(restock,CabinLight.Focus);
                Text(restock,held,17,gold,TextAnchor.MiddleRight);
            }
            else Button(restock,stocking?$"Confirm purchase   {price} cr":"Review purchase",true,true,17);
        }

        void DrawFreightSummary(Expedition game,in ShipMass mass)
        {
            void Line(int y,string name,string value)
            {
                var r=new Rect(job.x,job.y+y,job.width,26);
                Text(r,name,15,muted);
                Text(r,value,16,paper,TextAnchor.MiddleRight);
            }
            Line(0,"Balance",$"{game.Manifest.Credits:N0} cr");
            Line(30,"Ship mass",$"{mass.Kilograms:N1} kg");
            Line(59,"Payload",$"{mass.PayloadKg:N1} kg");
            Text(new Rect(job.x,job.y+96,job.width,28),DepotStatus(game),15,aqua);
            Text(new Rect(job.x,job.y+124,job.width,28),suit?"Buy building crates at the helm":
                $"Dry landing within {CourierManifest.Reach} m of SITE",15,muted);
        }
    }
}
