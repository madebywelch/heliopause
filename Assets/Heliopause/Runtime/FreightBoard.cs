using UnityEngine;

namespace Heliopause
{
    public sealed partial class StarMap
    {
        readonly Rect freight=new(598,33,142,43);
        readonly Shipment[,] quotes=new Shipment[OceanWorld.WorldCount,CourierManifest.ProductCount];
        static readonly FreightKind[] products={ FreightKind.Dispatch, FreightKind.Trade,
            FreightKind.Medicinal, FreightKind.Wildlife, FreightKind.Premium, FreightKind.Pillow };
        // The last offer needs both a pump at the origin and Swift's belly slings.
        bool TankLane=>owner && owner.Hull==ShipType.Swift && Pillow.Kind(OceanWorld.World)!=0;
        int ProductRows=>TankLane?products.Length:products.Length-1;
        Texture2D goods;
        int source=-1, offerWorld=-1;
        // Keep the receiver's other offers available during pickup guidance.
        int OfferedWorld=>offerWorld>=0?offerWorld:SelectedWorld;
        Shipment confirmation;
        int? repairPrice;
        bool stocking;

        public bool FreightOpen {get;private set;}
        public Rect FreightButton=>Pixels(freight);
        public Rect OfferButton(FreightKind kind)
        {
            int i=System.Array.IndexOf(products,kind);
            return i>=0 && i<ProductRows?Pixels(RowButton(MarketRow(i))):default;
        }
        public Rect TrackButton(int slot)=>Pixels(TrackButton(OrderRow(Mathf.Max(0,Listed(owner?.Manifest).IndexOf(slot)-firstOrder))));
        static Rect RouteRow(int i)=>new(28,222+i*61,852,61);
        Rect MarketRow(int i)
        {
            float height=315f/ProductRows;
            return new(28,150+i*height,852,height);
        }
        Rect GoodsColumn(int index,float y,float height)
        {
            float width=392f/(ProductRows-1);
            return new(332+(index-1)*width,y,width-2,height);
        }
        // Three orders at a time. The wheel, the triggers or the button turn the page.
        const int Shown=3;
        int firstOrder;
        float turned;
        void TurnOrders(float wheel)
        {
            turned+=wheel;
            int lines=(int)turned;
            turned-=lines;
            if(lines!=0) firstOrder=Mathf.Max(0,firstOrder-lines);
        }
        readonly System.Collections.Generic.List<int> listed=new();
        static readonly Rect more=new(772,479,90,26);
        System.Collections.Generic.List<int> Listed(CourierManifest manifest)
        {
            listed.Clear();
            for(int i=0;i<(manifest?.Capacity??0);i++) if(manifest[i] is { Own:false }) listed.Add(i);
            firstOrder=Mathf.Clamp(firstOrder,0,Mathf.Max(0,listed.Count-Shown));
            return listed;
        }
        void ShowOrder(CourierManifest manifest,int slot)
        {
            int at=Listed(manifest).IndexOf(slot);
            if(at>=0) firstOrder=Mathf.Clamp(firstOrder,Mathf.Max(0,at-Shown+1),at);
        }
        static Rect OrderRow(int i)=>new(28,507+i*32,852,32);
        static Rect RowButton(Rect row)=>new(735,row.center.y-19,127,38);
        static Rect TrackButton(Rect row)=>new(664,row.y+2,96,28);
        static Rect CancelButton(Rect row)=>new(768,row.y+2,94,28);
        static int DestinationAt(int i)=>i<OceanWorld.World?i:i+1;
        static bool CanTrack(Expedition game)=>!game.Route.Active && !game.Route.Assisting && !game.Route.Waiting;
        bool Tracking(Expedition game,Shipment job)=>game.Manifest.Focus==job &&
            game.Route.TargetWorld==job.NextWorld;

        // Stable lane prices. Accept still checks the current balance, landing
        // conditions and open orders before assigning a fresh case.
        Shipment Quote(int world,FreightKind kind)
        {
            if(source!=OceanWorld.World)
            {
                source=OceanWorld.World;
                System.Array.Clear(quotes,0,quotes.Length);
            }
            return quotes[world,(int)kind]??=CourierManifest.Offer(source,world,kind);
        }

        void ClearConfirmation()
        {
            confirmation=null;
            repairPrice=null;
            stocking=false;
        }

        void ClearOffers()
        {
            offerWorld=-1;
            ClearConfirmation();
        }

        static void Answer(Expedition game,bool done)
        {
            if(done) game.SwitchSound(true);
            else game.Refused();
        }

        void Accept(Expedition game,FreightKind kind)
        {
            int receiver=OfferedWorld;
            if(!game.Manifest.Accept(game,receiver,kind))
            {
                game.Refused();
                return;
            }
            offerWorld=receiver;
            ShowOrder(game.Manifest,game.Manifest.ActiveSlot);
        }

        // Purchases, cancellations and repairs require a
        // second click on the same quote. Other clicks dismiss the preview.
        bool FreightInput(Expedition game)
        {
            if(suit) return false;
            var pending=confirmation;
            var repair=repairPrice;
            bool stock=stocking;
            ClearConfirmation();
            if(freight.Contains(pointer))
            {
                ClearOffers();
                FreightOpen=!FreightOpen;
                if(FreightOpen) { plot.ReleaseFrame(); ShowOrder(game.Manifest,game.Manifest.ActiveSlot); }
                game.SwitchSound(FreightOpen);
                return true;
            }
            var manifest=game.Manifest;
            bool local=OfferedWorld==OceanWorld.World;
            if(!FreightOpen)
            {
                if(!Dispatch.Contains(pointer)) return false;
                if(!local && !manifest.Loaded && manifest.CanAccept(game,SelectedWorld,FreightKind.Dispatch)==null)
                    Accept(game,FreightKind.Dispatch);
                else
                {
                    if(local && manifest.Focus is {PickupLeg:true} pickup && pickup.Origin==OceanWorld.World)
                        offerWorld=pickup.Destination;
                    game.SwitchSound(true);
                }
                FreightOpen=true;
                plot.ReleaseFrame();
                ShowOrder(game.Manifest,game.Manifest.ActiveSlot);
                return true;
            }
            if(reset.Contains(pointer))
            {
                ClearOffers();
                Select(game,OceanWorld.World);
                return true;
            }
            if(Dispatch.Contains(pointer))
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
            int rows=local?OceanWorld.WorldCount-1:ProductRows;
            for(int i=0;i<rows;i++)
            {
                var row=local?RouteRow(i):MarketRow(i);
                if(!row.Contains(pointer)) continue;
                if(local)
                {
                    offerWorld=DestinationAt(i);
                    game.SwitchSound(true);
                }
                else if(RowButton(row).Contains(pointer))
                {
                    var kind=products[i];
                    if(manifest.CanAccept(game,OfferedWorld,kind)!=null || Quote(OfferedWorld,kind)==null) return true;
                    var offer=Quote(OfferedWorld,kind);
                    if(offer.Cost==0 || pending==offer) Accept(game,kind);
                    else { confirmation=offer; game.SwitchSound(true); }
                }
                return true;
            }
            var lines=Listed(manifest);
            if(lines.Count>Shown && more.Contains(pointer))
            {
                firstOrder=firstOrder+Shown>=lines.Count ? 0 : firstOrder+Shown;
                game.SwitchSound(true);
                return true;
            }
            for(int n=firstOrder;n<Mathf.Min(lines.Count,firstOrder+Shown);n++)
            {
                int i=lines[n];
                var row=OrderRow(n-firstOrder);
                var cargo=manifest[i];
                if(!row.Contains(pointer)) continue;
                if(CancelButton(row).Contains(pointer) && manifest.CanCancel(game,i)==null)
                {
                    if(pending==cargo) Answer(game,manifest.Cancel(game,i));
                    else { confirmation=cargo; game.SwitchSound(true); }
                }
                else if(CanTrack(game))
                {
                    manifest.Select(i);
                    SetCourse(game,cargo.NextWorld);
                    if(cargo.PickupLeg && cargo.Origin==OceanWorld.World) offerWorld=cargo.Destination;
                }
                return true;
            }
            return false;
        }

        // The gauge follows the actual transfer. Quotes show the full batch.
        static float TankLevel(Shipment cargo) => cargo.Stage==FreightStage.Pickup?1:
            Mathf.Clamp01(cargo.Grams/(float)Pillow.Batch(Pillow.Kind(cargo.Origin)));

        void TankBadge(Rect frame,Shipment cargo)
        {
            float scale=frame.width/72;
            void Part(float x,float y,float w,float h,float radius,Color tint) =>
                GUI.DrawTexture(new Rect(frame.x+x*scale,frame.y+y*scale,w*scale,h*scale),Texture2D.whiteTexture,
                    ScaleMode.StretchToFill,true,0,tint,0,radius*scale);
            var liquid=Pillow.Kind(cargo.Origin)==Pool.Oil?gold:aqua;
            int kind=Pillow.Kind(cargo.Origin);
            float level=TankLevel(cargo)*Pillow.Batch(kind)/Pillow.Capacity(kind);
            Part(0,0,72,48,5,CabinLight.Recess);
            Part(32,5,8,8,1,muted);
            Part(29,4,14,4,1,liquid);
            Part(5,11,62,31,11,muted);
            Part(7,13,58,27,9,field);
            if(level>0) Part(9,38-21*level,54,21*level,Mathf.Min(7,10*level),Color.Lerp(field,liquid,.45f));
            Part(9,36-20*level,54,3,1,liquid);
            for(int x=18;x<=49;x+=31)
            {
                Part(x,10,5,33,1,rule);
                Part(x,28,5,5,1,paper);
            }
        }

        // Tools/Blender/freight_goods.py packs six columns of 3:2 renders.
        // Orders depend on the receiving lab. All other goods come from the origin.
        void ProductImage(Rect rect,Shipment cargo)
        {
            if(cargo.Kind==FreightKind.Pillow) { TankBadge(rect,cargo); return; }
            if(!goods) goods=Resources.Load<Texture2D>("FreightGoods");
            if(!goods) return;
            int tile=cargo.Kind switch
            {
                FreightKind.Dispatch=>Mathf.Min(3,cargo.Destination),
                FreightKind.Trade=>4+Mathf.Min(3,cargo.Origin),
                FreightKind.Medicinal=>8+cargo.Origin,
                FreightKind.Wildlife=>12+cargo.Species,
                _=>cargo.Legacy?17:16
            };
            GUI.DrawTextureWithTexCoords(rect,goods,new Rect(tile%6/6f,(2-tile/6)/3f,1/6f,1/3f));
        }

        void DrawFreight(Expedition game)
        {
            bool routes=OfferedWorld==OceanWorld.World;
            string origin=OceanWorld.Name(OceanWorld.World);
            Button(reset,"All routes",!routes);
            Fill(new Rect(28,100,852,365),panel);
            if(routes)
            {
                Text(new Rect(48,113,296,35),"Pickup on "+origin,23,paper,bold:true);
                Text(new Rect(48,150,296,25),"Net per shipment in credits",16,muted);
                Text(new Rect(48,187,120,27),"Destination",15,muted);
                Text(new Rect(183,187,147,27),"Dispatch",15,muted);
                // The local goods stay the same across all destinations.
                for(int j=1;j<ProductRows;j++)
                {
                    var cargo=Quote(DestinationAt(0),products[j]);
                    string group=products[j] switch {
                        FreightKind.Trade=>"Trade", FreightKind.Medicinal=>"Medicine",
                        FreightKind.Wildlife=>"Wildlife", FreightKind.Pillow=>"Liquids", _=>"Premium"
                    };
                    var column=GoodsColumn(j,185,30);
                    if(cargo!=null) ProductImage(new Rect(column.x,146-column.width/3,column.width,column.width*2/3),cargo);
                    Text(column,group,15,cargo?.Premium==true?gold:muted,TextAnchor.MiddleCenter);
                }
                for(int i=0;i<OceanWorld.WorldCount-1;i++) DrawRoute(i);
            }
            else
            {
                var reason=game.Manifest.CanAccept(game,OfferedWorld,FreightKind.Dispatch);
                Text(new Rect(48,102,386,26),$"Pickup {origin}    /    Deliver {OceanWorld.Name(OfferedWorld)}",18,paper,bold:true);
                Text(new Rect(48,128,360,21),reason??"Collect each order at the surface terminal.",15,reason==null?muted:gold);
                void Column(int x,string name)=>Text(new Rect(x,100,98,50),name,15,muted,TextAnchor.MiddleRight);
                Column(406,"Cost");
                Column(509,"Payout");
                Column(612,"Net");
                for(int i=0;i<ProductRows;i++) DrawOffer(game,i,reason!=null);
            }
            DrawHold(game);
        }

        void Amount(Rect row,int x,int value,Color tint)
        {
            Text(new Rect(x,row.y,98,row.height),value.ToString("N0"),18,value<0?warning:tint,TextAnchor.MiddleRight);
        }

        void DrawRoute(int i)
        {
            var row=RouteRow(i);
            int world=DestinationAt(i);
            var order=Quote(world,FreightKind.Dispatch);
            if(row.Contains(pointer)) Fill(row,rule);
            Fill(new Rect(48,row.y,814,1),rule);
            Text(new Rect(48,row.y+5,108,28),OceanWorld.Name(world),18,world==waypoint?gold:paper,bold:true);
            var range=Avionics.SpaceRange(BinarySystem.Distance(OceanWorld.World,world)*.001);
            Text(new Rect(48,row.y+31,116,25),range,15,muted);
            ProductImage(new Rect(144,row.y+8,69,46),order);
            Text(new Rect(219,row.y+5,120,26),order.Product,15,muted);
            Text(new Rect(219,row.y+30,110,26),order.Value.ToString("N0"),18,paper);
            for(int j=1;j<ProductRows;j++)
            {
                var cargo=Quote(world,products[j]);
                Text(GoodsColumn(j,row.y,row.height),cargo==null?"-":cargo.Profit.ToString("N0"),18,
                    cargo==null?muted:cargo.Premium?gold:aqua,TextAnchor.MiddleCenter);
            }
            Button(RowButton(row),"View offers");
        }

        static string UnitTerms(Shipment cargo) => cargo.Kind switch
        {
            FreightKind.Dispatch=>"Dispatch   /   No deposit",
            FreightKind.Pillow=>$"Sling tank  /  {cargo.Kilograms:N0} kg  /  No deposit",
            FreightKind.Trade=>"Trade   /   One lot",
            FreightKind.Wildlife=>$"{cargo.Units} live {cargo.Unit}   /   {cargo.UnitPrice:N0} cr each",
            _=>$"{cargo.Units} {cargo.Unit}    Buy {cargo.UnitCost:N0}   /   Sell {cargo.UnitPrice:N0} per unit"
        };

        void DrawOffer(Expedition game,int index,bool closed)
        {
            var kind=products[index];
            var row=MarketRow(index);
            var offer=Quote(OfferedWorld,kind);
            if(offer==null)
            {
                Fill(new Rect(48,row.y,814,1),rule);
                Text(new Rect(138,row.y,500,row.height),(kind==FreightKind.Wildlife?"Live embryos":"Medicine")+"   /   Not traded on this lane",16,muted);
                return;
            }
            var active=game.Manifest.Focus;
            bool reserved=active is {Stage:FreightStage.Pickup} && active.Kind==kind && active.Product==offer.Product &&
                active.Origin==offer.Origin && active.Destination==offer.Destination;
            bool tank=kind==FreightKind.Pillow;
            var ink=offer.Premium?gold:tank?aqua:paper;
            if(row.Contains(pointer) || confirmation==offer) Fill(row,rule);
            else if(tank) Fill(row,CabinLight.Selected);
            if(confirmation==offer || reserved) Fill(new Rect(row.x,row.y,4,row.height),gold);
            Fill(new Rect(48,row.y,814,1),rule);
            float h=row.height-5;
            ProductImage(new Rect(82.5f-h*.75f,row.y+2.5f,h*1.5f,h),offer);
            string title=tank?offer.Contents:offer.Premium?offer.Product+"   /   Premium":offer.Product;
            Text(new Rect(138,row.center.y-24,272,24),title,18,ink,bold:true);
            Text(new Rect(138,row.center.y,278,23),UnitTerms(offer),15,offer.Premium?gold:muted);
            Amount(row,406,offer.Cost,game.Manifest.Credits>=offer.Cost?paper:gold);
            Amount(row,509,offer.Value,paper);
            Amount(row,612,offer.Profit,offer.Premium?gold:aqua);
            if(closed)
            {
                if(reserved) Text(RowButton(row),"At depot",16,gold,TextAnchor.MiddleCenter);
                return;
            }
            string reason=game.Manifest.CanAccept(game,OfferedWorld,kind);
            bool pending=offer==confirmation;
            string action=pending?$"Pay {offer.Cost:N0} cr":offer.Cost>0?"Buy":"Reserve";
            if(reserved && !pending) action+=" more";
            if(reason==null) Button(RowButton(row),action,true,pending || kind==FreightKind.Dispatch || tank);
            else Text(new Rect(718,row.y,160,row.height),tank?reserved?"Reserved":"Finish tank first":reason,15,muted,TextAnchor.MiddleCenter);
        }

        static int Bearing(Vector2 offset)=>Mathf.RoundToInt(Mathf.Atan2(offset.x,offset.y)*Mathf.Rad2Deg+360)%360;

        // Water, foam, stock and lost vehicles need a depot, never an order.
        static string DepotStatus(Expedition game)
        {
            if(game.Depot.Attending(game)) return "Depot services available";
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

        void DrawHold(Expedition game)
        {
            var manifest=game.Manifest;
            var active=manifest.Focus;
            Fill(new Rect(28,476,852,196),panel);
            Text(new Rect(48,476,136,32),$"Orders    {manifest.Orders}",17,paper,bold:true);
            Text(new Rect(184,476,142,32),$"Aboard    {manifest.OrdersAboard}",16,aqua);
            var lines=Listed(manifest);
            bool paged=lines.Count>Shown;
            if(paged) Button(more,$"{firstOrder+1} to {Mathf.Min(lines.Count,firstOrder+Shown)}",true);
            Text(new Rect(331,476,143,32),"Location",15,muted);
            Text(new Rect(480,476,82,32),"Deliver to",15,muted);
            Text(new Rect(566,476,84,32),"Payout",15,muted,TextAnchor.MiddleRight);
            Text(new Rect(650,476,paged?116:212,32),paged?$"{game.Mass.PayloadKg:N0} kg":$"Payload    {game.Mass.PayloadKg:N1} kg",15,aqua,TextAnchor.MiddleRight);
            int rows=Mathf.Clamp(lines.Count,1,Shown);
            if(lines.Count==0)
            {
                Fill(new Rect(48,OrderRow(0).y,814,1),rule);
                Text(new Rect(48,OrderRow(0).y,136,32),"No orders",16,muted);
                Text(new Rect(184,OrderRow(0).y,678,32),DepotStatus(game),16,aqua);
            }
            for(int n=firstOrder;n<Mathf.Min(lines.Count,firstOrder+Shown);n++)
            {
                int i=lines[n];
                var cargo=manifest[i];
                var row=OrderRow(n-firstOrder);
                if(row.Contains(pointer)) Fill(row,rule);
                Fill(new Rect(48,row.y,814,1),rule);
                bool focus=active==cargo;
                bool tracked=focus && Tracking(game,cargo);
                var tint=tracked?cargo.PickupLeg?gold:aqua:paper;
                if(tracked) Fill(new Rect(28,row.y,4,32),tint);
                ProductImage(new Rect(48,row.y+3,39,26),cargo);
                bool tank=cargo.Kind==FreightKind.Pillow;
                string contents=tank?cargo.Contents:cargo.Units>1?$"{cargo.Product}  ×{cargo.Units}":cargo.Product;
                Text(new Rect(96,row.y,232,32),contents,15,tint,bold:focus);
                string state=tank?TankState(cargo):cargo.Away?cargo.Spot.Sunk?"Lost in the sea":"Left on "+OceanWorld.Name(cargo.Spot.World):cargo.Stage==FreightStage.Pickup?OceanWorld.Name(cargo.Origin)+" depot":
                    cargo.Stage==FreightStage.Carried?"In hand":$"{(cargo.Stage==FreightStage.Strapped?"On the Drover":cargo.Stage==FreightStage.Hoisted?"On the crane":cargo.Stage==FreightStage.Slung?"In the slings":game.Cargo.Loose(cargo)?"Loose":"Aboard")}   {cargo.Condition:0%}";
                Text(new Rect(331,row.y,143,32),state,16,cargo.Stowed?tint:gold);
                Text(new Rect(480,row.y,82,32),OceanWorld.Name(cargo.Destination),16,tint);
                Amount(row,552,cargo.Value,cargo.Condition<.99f?gold:tint);
                if(tracked) Text(TrackButton(row),"Tracking",16,tint,TextAnchor.MiddleCenter);
                else Button(TrackButton(row),"Track",CanTrack(game));
                if(manifest.CanCancel(game,i)==null)
                    Button(CancelButton(row),confirmation==cargo?"Confirm":"Cancel");
            }
            float y=OrderRow(rows-1).yMax;
            Fill(new Rect(48,y,814,1),rule);
            DrawInstructions(game,active,y+3);
        }

        // One order leaves space for the complete handling sequence. More of
        // them need it for their own lines.
        void DrawStages(int current,bool tank=false)
        {
            void Stage(int i,string name)
            {
                float x=48+i*137;
                Color tint=current==i?aqua:i<current?paper:muted;
                Fill(new Rect(x,621,129,3),i>current?rule:tint);
                Text(new Rect(x,627,129,36),name,16,tint,TextAnchor.MiddleCenter,i==current);
            }
            Stage(0,"Choose");
            Stage(1,tank?"Fill":"Collect");
            Stage(2,tank?"Sling":"Stow");
            Stage(3,"Fly");
            Stage(4,tank?"Lower":"Unload");
            Stage(5,tank?"Drain":"Deliver");
        }

        static string TankState(Shipment cargo) => cargo.Stage switch
        {
            FreightStage.Pickup=>OceanWorld.Name(cargo.Origin)+" depot",
            FreightStage.Filling=>$"Filling   {TankLevel(cargo):0%}",
            FreightStage.Draining=>$"Draining   {1-TankLevel(cargo):0%}",
            FreightStage.Slung when cargo.Leaving=>"Lowering",
            FreightStage.Slung when cargo.Haul<1=>"Lifting",
            FreightStage.Slung=>"In the slings",
            _=>cargo.Spot.Sunk?"Lost in the sea":"On "+OceanWorld.Name(cargo.Spot.World)
        };

        void DrawTankInstructions(Expedition game,Shipment cargo,float y)
        {
            bool pickup=!cargo.LoadedOnce;
            bool ground=cargo.Stage==FreightStage.Ground;
            bool here=cargo.NextWorld==OceanWorld.World && !game.Route.InTransitSpace && !game.Route.Active;
            // The chart pin can be the landing spot or the loose tank. The hose runs to the terminal itself.
            bool terminal=here && OceanWorld.World==(pickup?cargo.Origin:cargo.Destination);
            var offset=terminal?FreightRoute.Offset(game,pickup?cargo.PickupEast:cargo.DropEast,pickup?cargo.PickupNorth:cargo.DropNorth):default;
            bool near=terminal && game.FreightLanded && offset.magnitude<=Pillow.Reach;
            string world=OceanWorld.Name(cargo.NextWorld);
            string action;
            int step;
            if(cargo.Stage==FreightStage.Filling)
            {
                step=1;
                action="Wait for the hose to disconnect. Then press E at the sling plate beside the hatch to lift the tank.";
            }
            else if(cargo.Stage==FreightStage.Draining)
            {
                step=5;
                action="The terminal is draining the tank. Payment follows automatically when the tank is empty.";
            }
            else if(cargo.Stage==FreightStage.Slung && (cargo.Leaving || cargo.Haul<1))
            {
                step=cargo.Leaving?4:2;
                action=cargo.Leaving?"Wait for the slings to release the tank. Then use E at the delivery terminal.":
                    "Wait for the slings to lock before lifting off.";
            }
            else if(ground && (pickup || !terminal || Pillow.Connection(game,cargo,false,out _)!=null))
            {
                step=2;
                action=!here || !game.FreightLanded?"Return to the tank on "+world+" and land with the port slings beside it.":
                    "Park beside the tank with the port side clear. Press E at the sling plate beside the hatch to lift it.";
            }
            else if(!ground && !near)
            {
                step=pickup?1:3;
                action=!Tracking(game,cargo) && CanTrack(game)?$"Select Track to restore guidance to {world}.":
                    $"Land within {Pillow.Reach:0} m of the {(pickup?"pickup":"delivery")} terminal on {world}. Keep the port side clear.";
            }
            else if(pickup)
            {
                step=1;
                action="Empty the slings. Press E at the pickup terminal to issue a sealed tank beside Swift and start filling.";
            }
            else if(!ground)
            {
                step=4;
                action="Press E at the sling plate beside the hatch to lower the tank beside the delivery terminal.";
            }
            else
            {
                step=5;
                action="Press E at the delivery terminal to connect the hose and drain the tank for payment.";
            }
            if(game.Manifest.Count==1) DrawStages(step,true);
            string range=terminal?$"    /    Terminal    {Avionics.SpaceRange(offset.magnitude*.001)}":"";
            Text(new Rect(48,y,814,21),$"{cargo.Contents}    /    {TankState(cargo)}{range}",15,pickup?gold:aqua);
            Text(new Rect(48,y+21,814,21),owner.Hands.Say(action),15,paper);
            Text(new Rect(48,y+42,814,21),$"Tank    {cargo.Kilograms:N0} kg    /    Hose reach    {Pillow.Reach:0} m    /    Payout    {cargo.Value:N0} cr",15,muted);
        }

        void DrawInstructions(Expedition game,Shipment cargo,float y)
        {
            void Line(int i,string text,Color ink)=>Text(new Rect(48,y+i*21,814,21),owner.Hands.Say(text),15,ink);
            if(cargo==null)
            {
                string origin=OceanWorld.Name(OceanWorld.World);
                bool routes=OfferedWorld==OceanWorld.World;
                bool tank=!routes && TankLane && MarketRow(products.Length-1).Contains(pointer);
                DrawStages(0,tank);
                if(tank)
                {
                    Line(0,$"Reserve a tank on {origin} with no deposit. Keep the belly slings empty.",aqua);
                    Line(1,$"Land within {Pillow.Reach:0} m of the terminal. Use E there to fill the tank, then E at the hatch plate to lift it.",paper);
                    Line(2,"Lower the tank at the destination. Use the delivery terminal to drain it and collect payment.",muted);
                    return;
                }
                Line(0,routes?"Choose a delivery world to compare offers.":$"Reserve or buy to mark your pickup on {origin}.",aqua);
                Line(1,routes?$"Each shipment starts at a depot on {origin}. Viewing offers leaves your course unchanged.":
                    "Follow the amber marker. Use E at the orange terminal to collect the case.",paper);
                Line(2,routes?"Net includes the purchase cost and assumes delivery at full condition.":
                    $"Set the case down anywhere in the ship before flying to {OceanWorld.Name(OfferedWorld)}.",muted);
                return;
            }
            if(cargo.Kind==FreightKind.Pillow && !(cargo.Away && cargo.Spot.Sunk))
            {
                DrawTankInstructions(game,cargo,y);
                return;
            }
            if(cargo.Away)
            {
                bool lost=cargo.Spot.Sunk;
                string on=OceanWorld.Name(cargo.Spot.World);
                Line(0,$"{cargo.Product}    /    {(lost?"Lost":"Late")}, left on {on}",gold);
                Line(1,lost?"The sea has it. This order cannot be delivered any more.":
                    cargo.Stage==FreightStage.Strapped?$"It is strapped to the Drover, which stands where you left it on {on}. Fetch it and the delivery still pays in full.":
                    $"It stands where you left it on {on}. Fetch it and the delivery still pays in full.",paper);
                Line(2,"Cancel writes it off. What it cost is not paid back.",muted);
                return;
            }
            bool pickup=cargo.Stage==FreightStage.Pickup;
            bool here=cargo.NextWorld==OceanWorld.World && !game.Route.InTransitSpace && !game.Route.Active;
            bool landed=here && game.FreightLanded && CourierManifest.Near(game,cargo,cargo.PickupLeg);
            bool strapped=cargo.Stage==FreightStage.Strapped;
            bool secure=cargo.Stage==FreightStage.Carried && (cargo.PickupLeg || !landed) || strapped && cargo.PickupLeg;
            if(game.Manifest.Orders==1)
                DrawStages(pickup?1:secure?2:!landed?3:cargo.Aboard || cargo.Stage==FreightStage.Slung?4:5);

            string name=OceanWorld.Name(cargo.NextWorld);
            string next=pickup?"Collect on "+name:strapped && secure?"Drive it into the hold":secure?"Take it aboard":"Deliver to "+name;
            string detail="";
            if(here && !secure && FreightRoute.Approach(game,out var offset,out _,out string mark))
            {
                int bearing=Bearing(offset);
                detail=$"    /    {mark}    {Avionics.SpaceRange(offset.magnitude*.001)}    {bearing:000}°";
            }
            Line(0,$"{cargo.Product}    /    {next}{detail}",cargo.PickupLeg?gold:aqua);
            string action;
            if(strapped && secure)
                action="Drive the Drover up the stern ramp and park it in the hold. The case can travel on its bed.";
            else if(secure)
                action="Look at any free floor in the ship, or at another case, and press E. Turn it with the wheel first if you like.";
            else if(!Tracking(game,cargo))
                action=CanTrack(game)?$"Select Track to restore guidance to {name}.":"Resume tracking after this crossing.";
            else if(!here)
                action=$"Fly to {name}. Follow the {(pickup?"amber pickup":"cyan delivery")} marker after arrival.";
            else if(!landed)
                action=$"Esc to fly. Follow the {(pickup?"amber":"cyan")} marker and land within {CourierManifest.Reach:0} m of the orange terminal.";
            else if(pickup)
                action=$"Esc, then F to stand. Follow PICKUP outside and use E at the orange terminal for {cargo.Product}.";
            else
                action=strapped?"Drive the Drover to the orange terminal. Use E to unstrap the case and again at the counter to collect payment.":
                    cargo.Aboard?
                    "Esc, then F to stand. Follow UNLOAD and pick up the case with E. Then follow DELIVERY to the orange terminal.":
                    "Follow DELIVERY to the orange terminal. Use E at the marked place to collect payment.";
            Line(1,action,paper);
            if(pickup)
                Line(2,$"The case waits at the depot. It can stand anywhere in the ship on the way to {OceanWorld.Name(cargo.Destination)}.",muted);
            else if(secure) Line(2,"Its feet hold any deck by themselves. Seal the exterior doors before warp.",muted);
            else Line(2,$"Payment at handoff    {cargo.Value:N0} cr    /    Case condition    {cargo.Condition:0%}",muted);
        }

        void DrawFreightSummary(Expedition game)
        {
            var manifest=game.Manifest;
            var cargo=manifest.Focus;
            void Line(int y,string text,int size,Color tint,bool right=false)=>
                Text(new Rect(job.x,job.y+y,job.width,26),text,size,tint,right?TextAnchor.MiddleRight:TextAnchor.MiddleLeft);
            Line(0,FreightOpen?"BALANCE":$"ABOARD    {manifest.OrdersAboard} of {manifest.Orders}",14,aqua);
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
                Line(78,$"{game.Mass.Kilograms:N1} kg",16,paper,true);
                if(reason!=null)
                {
                    Line(116,cost>0?reason:"No repairs needed",15,muted);
                    if(cost>0) Line(116,$"{cost:N0} cr",16,gold,true);
                }
                else Button(Dispatch,(repairPrice==cost?"Confirm":"Repair ship")+$"    {cost:N0} cr",true,true);
                Line(153,$"Building crates  {game.Home.Ledger.Stock(game.FreightPeer)/Items.KitKg:N0}",15,muted);
                string held=manifest.CanRestock(game);
                if(held!=null) Text(restock,held,14,muted,TextAnchor.MiddleRight);
                else Button(restock,stocking?$"Confirm   {CourierManifest.StockPrice} cr":$"+{CourierManifest.StockKg/Items.KitKg} crates   {CourierManifest.StockPrice} cr",true,stocking);
                return;
            }
            if(cargo==null && SelectedWorld==OceanWorld.World)
            {
                Line(30,"Freight exchange",19,paper);
                Line(63,"Compare routes, trade or repair.",15,muted);
                Button(Dispatch,suit?"Freight orders at the helm":"Browse freight",!suit,true);
                return;
            }
            var shipment=cargo??Quote(SelectedWorld,FreightKind.Dispatch);
            Line(30,shipment.Product,17,paper);
            Line(30,$"+{shipment.Value:N0} cr",16,gold,true);
            if(cargo!=null)
            {
                string status=cargo.Kind==FreightKind.Pillow?$"{TankState(cargo)}    /    {Pillow.Volume(cargo)}":
                    cargo.Away?cargo.Spot.Sunk?"Lost in the sea":"Late, left on "+OceanWorld.Name(cargo.Spot.World):cargo.Stage==FreightStage.Pickup?$"Awaiting pickup at {OceanWorld.Name(cargo.Origin)} depot":
                    cargo.Stage==FreightStage.Carried?"In hand":$"{(cargo.Stage==FreightStage.Strapped?"Drover":cargo.Stage==FreightStage.Slung?"In the slings":"Aboard")}    /    Deliver to {OceanWorld.Name(cargo.Destination)}";
                Line(63,status,16,cargo.PickupLeg || cargo.Away?gold:aqua);
                Button(Dispatch,suit?"Freight orders at the helm":"Manage freight",!suit,true);
            }
            else
            {
                string reason=manifest.CanAccept(game,SelectedWorld,FreightKind.Dispatch);
                Line(63,reason??$"Collect on {OceanWorld.Name(shipment.Origin)} first",15,muted);
                Button(Dispatch,suit?"Freight orders at the helm":reason==null?"Reserve pickup":"Browse freight",!suit,true);
            }
        }

        void DrawFreightHint(Expedition game)
        {
            var manifest=game.Manifest;
            string hint=manifest.Message;
            if(confirmation!=null)
            {
                if(confirmation.Id!=null)
                    hint=confirmation.Away?$"Write off {confirmation.Product}? Nothing is paid back.":confirmation.Cost>0?$"Cancel and recover {confirmation.Refund:N0} cr?":$"Cancel {confirmation.Product}?";
                else
                {
                    string purchase=confirmation.Units>1?$"{confirmation.Units} {confirmation.Unit} of {confirmation.Product}":confirmation.Product;
                    hint=$"Pay {confirmation.Cost:N0} cr for {purchase}? Collect at the {OceanWorld.Name(confirmation.Origin)} terminal.";
                }
            }
            if(repairPrice.HasValue) hint="Confirm full service or click elsewhere to keep flying.";
            if(stocking) hint=$"Pay {CourierManifest.StockPrice} cr for {CourierManifest.StockKg/Items.KitKg} building crates?";
            if(!string.IsNullOrEmpty(hint)) Text(new Rect(28,749,852,40),hint,16,gold);
        }
    }
}
