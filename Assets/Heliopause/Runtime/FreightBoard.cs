using UnityEngine;

namespace Heliopause
{
    public sealed partial class StarMap
    {
        readonly Rect freight=new(598,33,142,43);
        readonly Shipment[,] quotes=new Shipment[OceanWorld.WorldCount,3];
        int source=-1;
        Shipment confirmation;
        int? repairPrice;

        public bool FreightOpen {get;private set;}
        public Rect FreightButton=>Pixels(freight);
        public Rect OfferButton(FreightKind kind)=>Pixels(RowButton(MarketRow((int)kind)));
        static Rect MarketRow(int i)=>new(28,153+i*68,852,68);
        static Rect BayRow(int i)=>new(28,426+i*50,852,50);
        static Rect RowButton(Rect row)=>new(728,row.center.y-19,134,38);
        static int DestinationAt(int i)=>i<OceanWorld.World?i:i+1;

        // Stable lane prices. Accept still checks the current balance, landing
        // conditions and available bays before assigning a fresh case.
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
        }

        void Accept(Expedition game,FreightKind kind)
        {
            if(game.Manifest.Accept(game,SelectedWorld,kind)) SetCourse(game,SelectedWorld);
            else game.SwitchSound(false);
        }

        // Paid orders, impound risk, cancellations and repairs require a
        // second click on the same quote. Other clicks dismiss the preview.
        bool FreightInput(Expedition game)
        {
            var pending=confirmation;
            var repair=repairPrice;
            ClearConfirmation();
            if(freight.Contains(pointer))
            {
                FreightOpen=!FreightOpen;
                if(FreightOpen) plot.ReleaseFrame();
                game.SwitchSound(FreightOpen);
                return true;
            }
            var manifest=game.Manifest;
            bool local=SelectedWorld==OceanWorld.World;
            if(!FreightOpen)
            {
                if(!Dispatch.Contains(pointer)) return false;
                if(!local && !manifest.Loaded && manifest.CanAccept(game,SelectedWorld,FreightKind.Dispatch)==null)
                    Accept(game,FreightKind.Dispatch);
                else game.SwitchSound(true);
                FreightOpen=true;
                plot.ReleaseFrame();
                return true;
            }
            if(reset.Contains(pointer))
            {
                Select(game,OceanWorld.World);
                return true;
            }
            if(Dispatch.Contains(pointer))
            {
                if(manifest.CanRepair(game)!=null) return true;
                int cost=manifest.RepairCost(game);
                if(repair==cost) game.SwitchSound(manifest.Repair(game));
                else { repairPrice=cost; game.SwitchSound(true); }
                return true;
            }
            for(int i=0;i<3;i++)
            {
                var row=MarketRow(i);
                if(!row.Contains(pointer)) continue;
                if(local) Select(game,DestinationAt(i));
                else if(RowButton(row).Contains(pointer))
                {
                    var kind=(FreightKind)i;
                    if(manifest.CanAccept(game,SelectedWorld,kind)!=null) return true;
                    var offer=Quote(SelectedWorld,kind);
                    if(kind==FreightKind.Dispatch || pending==offer) Accept(game,kind);
                    else { confirmation=offer; game.SwitchSound(true); }
                }
                return true;
            }
            for(int i=0;i<manifest.Capacity;i++)
            {
                var row=BayRow(i);
                var cargo=manifest[i];
                if(cargo==null || !row.Contains(pointer)) continue;
                if(RowButton(row).Contains(pointer) && manifest.CanCancel(game,i)==null)
                {
                    if(pending==cargo) game.SwitchSound(manifest.Cancel(game,i));
                    else { confirmation=cargo; game.SwitchSound(true); }
                }
                else
                {
                    bool missedPickup=cargo.Stage==FreightStage.Pickup && cargo.Origin!=OceanWorld.World;
                    SetCourse(game,missedPickup?cargo.Origin:cargo.Destination);
                    manifest.Select(i);
                }
                return true;
            }
            return false;
        }

        void DrawFreight(Expedition game)
        {
            bool routes=SelectedWorld==OceanWorld.World;
            string origin=OceanWorld.Name(OceanWorld.World);
            Button(reset,"All routes",!routes);
            Fill(new Rect(28,100,852,257),panel);
            Text(new Rect(48,100,313,31),routes?"From "+origin:origin+"   to   "+OceanWorld.Name(SelectedWorld),20,paper,bold:true);
            var supply=Quote(DestinationAt(0),FreightKind.Trade);
            var closed=routes?null:game.Manifest.CanAccept(game,SelectedWorld,FreightKind.Dispatch);
            int offset=closed==null?0:158;
            string detail=routes?$"{supply.Name}    /    {supply.Cost:N0} cr here":"Prices in credits at full condition";
            Text(new Rect(48,128,313,22),closed??detail,15,closed==null?muted:gold);
            void Column(int x,string name)=>Text(new Rect(x+offset,100,110,52),name,15,muted,TextAnchor.MiddleRight);
            Column(357,routes?"Dispatch":"Cost");
            Column(475,routes?"Trade profit":"Payout");
            Column(593,routes?"Illicit profit":"Net");
            for(int i=0;i<3;i++)
            {
                var row=MarketRow(i);
                if(routes && row.Contains(pointer)) Fill(row,rule);
                Fill(new Rect(48,row.y,814,1),rule);
                if(routes) DrawRoute(i,row);
                else DrawOffer(game,(FreightKind)i,row,offset);
            }
            DrawHold(game);
        }

        void Amount(Rect row,int x,int value,Color tint)
        {
            Text(new Rect(x,row.y,110,row.height),value.ToString("N0"),18,value<0?warning:tint,TextAnchor.MiddleRight);
        }

        void DrawRoute(int i,Rect row)
        {
            int world=DestinationAt(i);
            var dispatch=Quote(world,FreightKind.Dispatch);
            var trade=Quote(world,FreightKind.Trade);
            var illicit=Quote(world,FreightKind.Contraband);
            Text(new Rect(48,row.y+6,296,28),OceanWorld.Name(world),18,world==waypoint?gold:paper,bold:true);
            var range=Avionics.SpaceRange(BinarySystem.Distance(OceanWorld.World,world)*.001);
            Text(new Rect(48,row.y+33,300,24),$"Resale {trade.Value:N0} cr    /    {range}",15,muted);
            Amount(row,357,dispatch.Value,paper);
            Amount(row,475,trade.Value-trade.Cost,aqua);
            Amount(row,593,illicit.Value-illicit.Cost,gold);
            Button(RowButton(row),"View offers");
        }

        void DrawOffer(Expedition game,FreightKind kind,Rect row,int offset)
        {
            var offer=Quote(SelectedWorld,kind);
            bool risk=kind==FreightKind.Contraband;
            string info=kind switch
            {
                FreightKind.Dispatch=>"Dispatch   /   No deposit",
                FreightKind.Trade=>"Trade   /   Buy here, sell on delivery",
                _=>$"Contraband   /   Seizure + {Customs.Fine(offer):N0} cr fine"
            };
            Text(new Rect(48,row.y+6,314,28),offer.Name,18,risk?gold:paper,bold:true);
            Text(new Rect(48,row.y+33,324,24),info,15,risk?gold:muted);
            Amount(row,357+offset,offer.Cost,game.Manifest.Credits>=offer.Cost?paper:gold);
            Amount(row,475+offset,offer.Value,paper);
            Amount(row,593+offset,offer.Value-offer.Cost,risk?gold:aqua);
            if(offset>0) return;
            var reason=game.Manifest.CanAccept(game,SelectedWorld,kind);
            bool pending=offer==confirmation && reason==null;
            string action=pending?"Confirm":risk?"Smuggle":kind==FreightKind.Trade?"Buy":"Accept";
            if(reason==null) Button(RowButton(row),action,true,pending || kind==FreightKind.Dispatch);
            else Text(new Rect(710,row.y,164,row.height),reason,15,muted,TextAnchor.MiddleCenter);
        }

        void DrawHold(Expedition game)
        {
            var manifest=game.Manifest;
            var active=manifest.Focus;
            Fill(new Rect(28,375,852,291),panel);
            Text(new Rect(48,375,178,50),$"Hold    {manifest.Count} / {manifest.Capacity}",21,paper,bold:true);
            Text(new Rect(318,375,122,50),"Status",15,muted);
            Text(new Rect(445,375,102,50),"Deliver to",15,muted);
            Text(new Rect(541,375,94,50),"Condition",15,muted);
            Text(new Rect(614,375,89,50),"Payout",15,muted,TextAnchor.MiddleRight);
            for(int i=0;i<manifest.Capacity;i++)
            {
                var cargo=manifest[i];
                var row=BayRow(i);
                if(cargo!=null && row.Contains(pointer)) Fill(row,rule);
                Fill(new Rect(48,row.y,814,1),rule);
                Text(new Rect(48,row.y,65,50),$"Rack {i+1}",15,muted);
                if(cargo==null)
                {
                    Text(new Rect(118,row.y,160,50),"Empty",16,muted);
                    continue;
                }
                bool focus=active==cargo;
                var tint=focus?aqua:paper;
                if(focus) Fill(new Rect(28,row.y,4,50),aqua);
                Text(new Rect(118,row.y,197,50),cargo.Name,16,tint,bold:focus);
                string state=cargo.Stage==FreightStage.Pickup?"At terminal":
                    cargo.Stage==FreightStage.Carried?"Carried":"Secured";
                Text(new Rect(318,row.y,122,50),state,16,cargo.Stage==FreightStage.Secured?tint:gold);
                Text(new Rect(445,row.y,94,50),OceanWorld.Name(cargo.Destination),16,tint);
                Text(new Rect(541,row.y,68,50),$"{cargo.Condition:0%}",16,cargo.Condition<.99f?gold:paper);
                Amount(row,593,cargo.Value,tint);
                if(manifest.CanCancel(game,i)==null)
                    Button(RowButton(row),confirmation==cargo?"Confirm":"Cancel");
                else Text(RowButton(row),focus?"Tracking":"Track",16,focus?aqua:paper,TextAnchor.MiddleCenter);
            }
            float y=BayRow(manifest.Capacity-1).yMax;
            Fill(new Rect(48,y,814,1),rule);
            DrawInstructions(game,active,y+8);
        }

        // A single rack leaves space for the complete handling sequence.
        // A freighter uses this space for the two additional case rows.
        void DrawStages(int current)
        {
            void Stage(int i,string name)
            {
                float x=48+i*137;
                Color tint=current==i?aqua:i<current?paper:muted;
                Fill(new Rect(x,598,129,3),i>current?rule:tint);
                Text(new Rect(x,605,129,36),name,16,tint,TextAnchor.MiddleCenter,i==current);
            }
            Stage(0,"Choose");
            Stage(1,"Collect");
            Stage(2,"Secure");
            Stage(3,"Fly");
            Stage(4,"Unload");
            Stage(5,"Deliver");
        }

        void DrawInstructions(Expedition game,Shipment cargo,float y)
        {
            void Line(int i,string text,Color ink)=>Text(new Rect(48,y+i*25,814,25),text,16,ink);
            if(cargo==null)
            {
                if(game.Manifest.Capacity==1) DrawStages(0);
                Line(0,"Choose a destination, then accept a dispatch or buy a case for resale.",aqua);
                Line(1,"Collect the case outside at the orange terminal. Secure it in the matching rack before launch.",paper);
                Line(2,"Hard landings reduce cargo value. Contributing crew earn a share on delivery.",muted);
                return;
            }
            bool pickup=cargo.Stage==FreightStage.Pickup;
            bool loading=pickup || cargo.Stage==FreightStage.Carried && !cargo.LoadedOnce;
            int world=loading?cargo.Origin:cargo.Destination;
            string name=OceanWorld.Name(world);
            bool here=world==OceanWorld.World && !game.Route.Active;
            string destination=pickup?"Collect at "+name:loading?"Secure at "+name:"Deliver to "+name;
            bool landed=false;
            if(here)
            {
                var offset=FreightRoute.Offset(game,loading?cargo.PickupEast:cargo.DropEast,loading?cargo.PickupNorth:cargo.DropNorth);
                int bearing=Mathf.RoundToInt(Mathf.Atan2(offset.x,offset.y)*Mathf.Rad2Deg+360)%360;
                destination+=$"    /    Terminal {Avionics.SpaceRange(offset.magnitude*.001)}    /    {bearing:000}°";
                landed=game.FreightLanded && offset.magnitude<=CourierManifest.Reach;
            }
            Line(0,$"Rack {cargo.Slot+1}    /    "+destination,aqua);
            string action;
            bool secure=cargo.Stage==FreightStage.Carried && (!landed || loading);
            if(game.Manifest.Capacity==1)
                DrawStages(pickup?1:secure?2:!landed?3:cargo.Stage==FreightStage.Secured?4:5);
            if(secure)
                action=$"Use E at rack {cargo.Slot+1} just left of the entrance. Secure the case before flight.";
            else if(pickup)
                action=landed?"Esc, then F to stand. Use E at the orange terminal outside, then at the rack left of the entrance.":
                    "Return to the pickup marker on NAV. Land near the orange terminal and collect the case with E.";
            else if(!landed)
                action=$"Fly to {name}. Follow the gold NAV marker to land {FreightRoute.Apron} m west of the terminal.";
            else
                action=cargo.Stage==FreightStage.Secured?
                    "Release the case with E at its rack. Bring it to the orange terminal and use E to collect payment.":
                    "Bring the case to the orange terminal. Use E on its bay to collect payment.";
            Line(1,action,paper);
            string alert=game.Inspection?.Status;
            if(!string.IsNullOrEmpty(alert)) Line(2,alert,gold);
            else if(cargo.Kind==FreightKind.Contraband && !cargo.Inspected)
                Line(2,"Break patrol sight or hold Y at the helm to surrender all local contraband without a fine.",gold);
            else Line(2,$"Land within {CourierManifest.Reach:0} m for handoff. Hard impacts reduce payment.",muted);
        }

        void DrawFreightSummary(Expedition game)
        {
            var manifest=game.Manifest;
            var cargo=manifest.Focus;
            void Line(int y,string text,int size,Color tint,bool right=false)=>
                Text(new Rect(job.x,job.y+y,job.width,26),text,size,tint,right?TextAnchor.MiddleRight:TextAnchor.MiddleLeft);
            Line(0,FreightOpen?"BALANCE":$"FREIGHT    {manifest.Count} / {manifest.Capacity}",14,aqua);
            Line(0,$"{manifest.Credits:N0} cr",16,paper,true);
            if(FreightOpen)
            {
                int cost=manifest.RepairCost(game);
                string reason=manifest.CanRepair(game);
                var damage=game.damage;
                Line(32,$"Hull    {damage.Integrity:0}%",16,damage.Integrity<99.9f?gold:paper);
                Line(32,$"Gear    {damage.LegsIntact} / 4",16,damage.LegsIntact<4?gold:paper,true);
                Line(62,$"Leaks    {damage.LeakCount}",16,damage.CanSeal?paper:gold);
                if(game.VesselLights!=null)
                {
                    bool broken=game.VesselLights.NeedsService;
                    Line(62,broken?"Lights damaged":"Lights intact",16,broken?gold:paper,true);
                }
                if(reason!=null)
                {
                    Line(116,cost>0?reason:"No repairs needed",15,muted);
                    if(cost>0) Line(116,$"{cost:N0} cr",16,gold,true);
                }
                else Button(Dispatch,(repairPrice==cost?"Confirm":"Repair ship")+$"    {cost:N0} cr",true,true);
                return;
            }
            if(cargo==null && SelectedWorld==OceanWorld.World)
            {
                Line(30,"Freight exchange",19,paper);
                Line(63,"Compare routes, trade or repair.",15,muted);
                Button(Dispatch,"Browse freight",true,true);
                return;
            }
            var shipment=cargo??Quote(SelectedWorld,FreightKind.Dispatch);
            Line(30,shipment.Name,18,paper);
            Line(30,$"+{shipment.Value:N0} cr",16,gold,true);
            if(cargo!=null)
            {
                string status=cargo.Stage==FreightStage.Pickup?"Collect at "+OceanWorld.Name(cargo.Origin):
                    cargo.Stage==FreightStage.Carried?"Carried":"To "+OceanWorld.Name(cargo.Destination);
                Line(63,$"Rack {cargo.Slot+1}    /    {status}    /    {cargo.Condition:0%}",15,muted);
                Button(Dispatch,"Manage freight",true,true);
            }
            else
            {
                string reason=manifest.CanAccept(game,SelectedWorld,FreightKind.Dispatch);
                Line(63,reason??"Dispatch to "+OceanWorld.Name(SelectedWorld),15,muted);
                Button(Dispatch,reason==null?"Accept and set course":"Browse freight",true,true);
            }
        }

        void DrawFreightHint(Expedition game)
        {
            var manifest=game.Manifest;
            string hint=manifest.Message;
            for(int i=0;i<manifest.Capacity;i++)
            {
                var cargo=manifest[i];
                if(cargo==null || !BayRow(i).Contains(pointer)) continue;
                hint=manifest.CanCancel(game,i)==null?"Select the row to track this shipment, or cancel to release its rack.":
                    $"To cancel, return the case to the {OceanWorld.Name(cargo.Origin)} pickup terminal.";
            }
            if(confirmation!=null)
            {
                if(confirmation.Id!=null)
                    hint=confirmation.Cost>0?$"Cancel and recover {confirmation.Refund:N0} cr?":$"Cancel {confirmation.Name}?";
                else hint=confirmation.Kind==FreightKind.Contraband?
                    "Customs may seize the case. Evade patrols or surrender at the helm with Y.":
                    $"Pay {confirmation.Cost:N0} cr now for {confirmation.Name}?";
            }
            if(repairPrice.HasValue) hint="Confirm full service or click elsewhere to keep flying.";
            Text(new Rect(28,749,852,40),string.IsNullOrEmpty(hint)?
                "Select a world for its offers. Select your local world to compare routes.":hint,16,
                string.IsNullOrEmpty(hint)?muted:gold);
        }
    }
}
