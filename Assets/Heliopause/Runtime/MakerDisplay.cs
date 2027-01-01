using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The fire between ore and bars, and the printer's own page.
    public sealed partial class Instruments
    {

        HomeField.FireCache idleFire;
        int nextMelt;
        string idleTitle,idleDetail;
        (int used,int slots,string text) ovenSpace;
        (int recipe,bool full,bool shortfall,bool running,bool active) ovenHeadingKey;
        string ovenHeading;
        (int recipe,int seconds,string text) ovenTime;
        (int percent,string text) ovenProgress;
        (float kw,decimal shown,string text) ovenPower;

        void DrawOven(Inventory kit)
        {
            int Fit(string line,int size,float width)
            {
                while(size>14 && Measured(line,size)>width) size--;
                return size;
            }

            const float x=653, y=558, wide=544, high=86;
            Text(x,14,kit.BesideName,25,Ivory,300);
            var store=kit.Beside;
            int used=store.Used, slots=store.Slots.Length;
            if(ovenSpace.used!=used || ovenSpace.slots!=slots)
                ovenSpace=(used,slots,$"{used} / {slots}");
            Text(x+wide-100,19,ovenSpace.text,15,SteelText,100,true);
            Fill(x,68,wide,1,Lip);
            Text(x,79,"Ore in",19,Ivory,100);
            Text(x,334,"Bars out",19,Ivory,100);
            var oven=kit.Oven;
            var state=oven.State;
            bool active=state.Recipe!=0;
            // During the loading pause use the same choice as Start. An incomplete
            // recipe earlier in the table need not hold up the next batch.
            if(!active && idleFire.Changed(kit.LockerSite,oven,store,game.Creative))
            {
                nextMelt=oven.Next(store);
                idleTitle=null;
            }
            int recipe=active?state.Recipe:nextMelt;
            var panel=new Rect(x,y,wide,high);
            // While idle the quest gives the next action in the furnace's own slot.
            // With a batch in progress keep the live readings above any next step.
            if(recipe==0 && MachineQuest(HomeKind.Furnace,kit.LockerSite,panel)) return;
            Plate(panel,state.Running?Burnished:Inset,7);
            Plate(panel,Lip,7,1);
            if(recipe==0)
            {
                if(idleTitle==null)
                {
                    idleTitle="Load ore to start";
                    idleDetail=game.Creative?"Quartz makes glass. Iron needs graphite to make steel.":"";
                    foreach(var stack in store.Slots)
                        if(Stuff.IsOre(stack.Item) || stack.Item==Tool.Keepnut)
                        {
                            (idleTitle,idleDetail)=HomeField.Waits(kit.LockerSite,oven,store,creative:game.Creative);
                            break;
                        }
                }
                Text(x+16,y+(idleDetail.Length>0?12:26),idleTitle,Fit(idleTitle,19,wide-32),Ivory,wide-32);
                if(idleDetail.Length>0) Text(x+16,y+49,idleDetail,15,SteelText,wide-32);
                return;
            }

            ref readonly var row=ref Smelt.Table[recipe-1];
            var made=Stuff.Item(row.Makes);
            var icon=RowIcon(new Rect(x,y,high,high));
            CardAt(icon,made,1,"Per bar");
            KitImage(made,icon);
            // Finished travels to guests with MakerState. Full is local to the host.
            bool full=state.Finished;
            float kw=state.Running?state.Heat*Furnace.KW:0;
            bool shortfall=!full && (active?state.Starved:HomeField.Cold(kit.LockerSite));
            var headingKey=(recipe,full,shortfall,state.Running,active);
            if(ovenHeadingKey!=headingKey)
            {
                ovenHeadingKey=headingKey;
                string name=Items.Of(made).Name;
                ovenHeading=full?name+" ready":shortfall?name+(made is Tool.Cells or Tool.Circuits?" need power":" needs power"):
                    state.Running?"Making "+name:"Next batch   "+name;
                if(active && shortfall && !row.Charcoal)
                    ovenHeading+=$"    {row.Batch} {Items.Of(row.Input).Name} waiting";
            }
            string detailLine;
            if(full) detailLine="Make room in Bars out";
            else if(shortfall) detailLine=HomeField.PowerTip(kit.LockerSite,game.Creative);
            else if(!state.Running || kw<=0) detailLine="Starts when loaded";
            else
            {
                int seconds=HomeField.BatchSeconds(state);
                if(ovenTime.recipe!=recipe || ovenTime.seconds!=seconds)
                    ovenTime=(recipe,seconds,$"{(row.Charcoal?"Charring":"Melting")} {row.Batch} {Items.Of(row.Input).Name}    {seconds} s left");
                detailLine=ovenTime.text;
            }
            int percent=Mathf.FloorToInt(100*state.Done);
            if(ovenProgress.text==null || ovenProgress.percent!=percent) ovenProgress=(percent,$"{percent}%");
            if(ovenPower.text==null || ovenPower.kw!=kw)
            {
                // Generation can drift within the same displayed tenth of a kW.
                decimal shown=decimal.Round((decimal)kw,1,System.MidpointRounding.AwayFromZero);
                if(ovenPower.text==null || ovenPower.shown!=shown)
                    ovenPower=(kw,shown,$"{shown:0.#} / {Furnace.KW:0} kW");
                else ovenPower.kw=kw;
            }
            const float left=x+high, span=wide-high-14;
            Text(left,y+4,ovenHeading,Fit(ovenHeading,18,span-64),Ivory,span-64);
            Text(left+span-64,y+4,ovenProgress.text,17,water,64,true);
            Fill(left,y+40,span,6,Lip);
            Fill(left,y+40,span*state.Done,6,water);
            Text(left,y+52,detailLine,14,shortfall || full?Brass:SteelText,span-113);
            Text(left+span-110,y+52,ovenPower.text,14,water,110,true);
            MachineQuest(HomeKind.Furnace,kit.LockerSite,new Rect(x,y+high+10,wide,72));
        }

        // Keep the two selections independent, including across a trip to the furnace.
        int shipPrint=-1,suitPrint=-1,printTop;
        const int VisiblePrints=7;

        void DrawPrinter(Crafting goods)
        {
            var panel=new Rect(628,0,532,Inventory.Height);
            KitFrame(panel);
            bool home=goods.Yard!=null;
            Text(648,14,home?"Large printer":"Printer",25,Ivory,232);
            if(!game.Pack.PrinterStorage) Text(988,19,"The world goes on",15,SteelText,152,true);
            else if(game.Pack.Dragging<0 && KitButton(new Rect(980,14,160,44),"Storage"))
            {
                game.Pack.SwitchPrinter(game);
                return;
            }
            Fill(648,68,492,1,Lip);
            Fill(648,644,492,1,Lip);
            var state=goods.Shown;
            Prints(goods);
            int busy=state.Recipe-1;
            if(busy>=0 && !prints.Contains(busy)) prints.Insert(0,busy);
            var kit=game.Pack;
            int target=packPlan.Machine==HomeKind.Printer && !home?
                Print.Row(QuestPrint(game.QuestPin))-1:-1;
            if(target>=0)
            {
                prints.Remove(target);
                prints.Insert(0,target);
            }
            int page=kit.PrintPage,step=kit.PrintStep;
            kit.PrintPage=kit.PrintStep=0;
            if(prints.Count==0)
            {
                var picture=new Rect(754,113,280,202);
                var tool=game.Pack.Store.Owns(Tool.Grip)?Tool.Grip:Tool.Mover;
                CardAt(picture,tool);
                KitImage(tool,picture);
                Text(648,338,"Nothing to print yet",22,Ivory,492,true);
                Paragraph(new Rect(671,397,446,115),"Recipes appear when you collect one of their materials or the ore it comes from.",17,SteelText);
                return;
            }
            ref int chosen=ref (home?ref suitPrint:ref shipPrint);
            // Focus once on opening or a new quest step. Leave browsing alone afterwards.
            if(busy>=0) chosen=busy;
            else if(target>=0 && kit.PrintTarget!=target) chosen=target;
            kit.PrintTarget=busy>=0?-1:target;
            int at=prints.IndexOf(chosen);
            if(at<0) { at=0; chosen=prints[0]; }
            if(busy<0 && GUI.enabled && kit.Dragging<0 && step!=0)
            {
                at=Mathf.Clamp(at+step,0,prints.Count-1);
                chosen=prints[at];
            }
            var hands=game.Hands;
            int last=Mathf.Max(0,prints.Count-VisiblePrints);
            printTop=Mathf.Clamp(printTop,Mathf.Max(0,at-VisiblePrints+1),Mathf.Min(at,last));
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && game.Pack.Dragging<0;
            if(last>0 && busy<0)
            {
                int move=GUI.enabled?page*VisiblePrints:0;
                var e=Event.current;
                if(e.type==EventType.ScrollWheel && new Rect(648,80,194,382).Contains(e.mousePosition) && GUI.enabled)
                {
                    move=e.delta.y>0?1:-1;
                    e.Use();
                }
                var earlier=new Rect(648,464,106,42);
                var later=new Rect(760,464,82,42);
                char Sign(Btn b) => Hands.Sign(game.Settings.Physical(Ctx.Pack,b));
                string back=hands.OnPad?$"{Sign(Btn.L1)} Previous":KeyMap.Cap("PageUp");
                string next=hands.OnPad?$"{Sign(Btn.R1)} Next":KeyMap.Cap("PageDown");
                if(KitButton(earlier,back,size:14)) move=-VisiblePrints;
                if(KitButton(later,next,size:14)) move=VisiblePrints;
                if(!hands.OnPad) Text(648,506,$"{Hands.MouseWheel} Scroll    {KeyMap.VerticalArrows} Choose",14,SteelText,194,true,height:24);
                if(target>=0 && printTop>0) MarkQuestControl(earlier);
                printTop=Mathf.Clamp(printTop+move,0,last);
                if(move!=0) chosen=prints[Mathf.Clamp(Mathf.Abs(move)==VisiblePrints?at+move:at,printTop,printTop+VisiblePrints-1)];
            }
            int end=Mathf.Min(prints.Count,printTop+VisiblePrints);
            Text(852,18,$"{printTop+1} to {end} of {prints.Count}",15,water,122,true);
            for(int n=printTop;n<end;n++)
            {
                int i=prints[n];
                ref readonly var recipe=ref Print.Table[i];
                var r=new Rect(648,82+(n-printTop)*54,194,48);
                bool on=i==chosen,over=hands.On(r);
                hands.Offer(r,on);
                PrintCard(r,recipe);
                KitRow(r,on,over);
                if(on) Fill(r.x+2,r.y+7,3,34,Brass);
                KitImage(recipe.Thing,RowIcon(new Rect(r.x+5,r.y,50,48)));
                string name=recipe.Name;
                Text(r.x+56,r.y,name,Measured(name,15)>133?13:15,Ivory,134,height:r.height);
                if(i==target && !on && busy<0) MarkQuestControl(r);
                if(hands.Push(r) && busy<0) { chosen=i; game.SwitchSound(true); }
            }
            DrawPrint(goods,chosen,state);
            if(chosen==target && (state.Finished || busy<0 && goods.Affords(Print.Table[chosen])))
                MarkQuestControl(new Rect(856,666,284,44));
            GUI.enabled=enabled;
        }

        float Measured(string text,int size)
        {
            face.fontSize=size;
            return face.CalcSize(new GUIContent(text)).x;
        }

        void PrintCard(Rect r,in Print row)
        {
            if(row.Fitting==HomeKind.None && row.Makes!=Tool.Grip) CardAt(r,row.Makes);
            else if(game.Hands.On(r)) card=(r,row.Makes,1,row.Thing.Kg,row.Name,null);
        }

        void DrawPrint(Crafting goods,int index,in MakerState state)
        {
            ref readonly var row=ref Print.Table[index];
            ref readonly var about=ref Items.Of(row.Makes);
            bool busy=state.Recipe!=0,paid=busy && !state.Waiting;
            var picture=new Rect(856,82,284,112);
            Plate(picture,CabinLight.Raised,7);
            PrintCard(picture,row);
            var icon=new Rect(860,87,132,100);
            if(paid && !state.Finished)
            {
                // Reveal the fitted portrait from the foot up as the machine builds it.
                var was=GUI.color;
                GUI.color=new Color(1,1,1,.16f);
                var image=game.Tools.Portrait(row.Thing);
                if(image) GUI.DrawTexture(icon,image,ScaleMode.ScaleToFit);
                GUI.color=was;
                float height=icon.height*state.Done;
                if(image && height>0)
                {
                    GUI.BeginGroup(new Rect(icon.x,icon.yMax-height,icon.width,height));
                    GUI.DrawTexture(new Rect(0,height-icon.height,icon.width,icon.height),image,ScaleMode.ScaleToFit);
                    GUI.EndGroup();
                }
                Fill(icon.x,icon.yMax-height,icon.width,2,state.Starved?Brass:water);
            }
            else KitImage(row.Thing,icon);
            Text(995,96,row.Name,Measured(row.Name,17)>143?14:17,Ivory,144);
            Text(995,130,game.Creative?"Instant":$"{row.Seconds:0} s",15,SteelText,139);
            Text(995,153,game.Creative?"Free":$"{row.KWh:0.##} kWh",15,water,139);
            bool shortfall=!busy && !goods.Affords(row);
            if(!game.Creative || state.Waiting) DrawNeeds(goods,row,paid,shortfall);
            var button=new Rect(856,666,284,44);
            if(shortfall && row.Blocks>0 && !goods.CanSpendBlocks)
            {
                Text(648,671,"Only the captain can start this print on their ship.",16,SteelText,492);
                return;
            }
            if(shortfall)
            {
                if(goods.Yard!=null && row.Fitting==HomeKind.None)
                {
                    if(KitButton(button,"Order from furnace",true)) goods.Begin(index);
                }
                else if(goods.Yard!=null)
                    Text(648,671,goods.Blocks<row.Blocks?"Bring building blocks to this home.":"Bring the missing bars to this printer.",16,SteelText,492);
                else Text(648,671,goods.Guest?"Only materials in your pack can pay for a print.":"Materials come from your pack, then ship stores.",16,SteelText,492);
                return;
            }
            if(state.Waiting)
            {
                string need=Benches.Missing(goods.Yard.Lockers[game.Pack.Locker],state);
                Paragraph(new Rect(648,534,492,90),need,17,Brass);
                if(KitButton(button,"Cancel order")) goods.CancelOrder(state.Recipe);
                return;
            }
            string purpose=row.Makes==Tool.Grip?"Dig and mine faster":row.Fitting==HomeKind.Press?"Place on dry ground within cable reach of the deck. Uses spare solar or wind power to make blocks.":
                row.Fitting==HomeKind.Panel?"Mount on a finished wall to check air, power and the ship connection.":
                row.Fitting==HomeKind.Thermometer?"Mount on a wall or window. On a window you can read either side.":
                row.Fitting==HomeKind.Lamp?"Lights a room using home power. Select it on the belt to place it.":
                row.Fitting==HomeKind.Printer?"Place on a finished floor. Needs power to print suits and equipment.":row.Makes==Tool.Cartridge?about.Purpose+" Comes empty.":about.Purpose;

            bool matching=goods.Yard==null && !state.Starved && game.QuestPin is (Quest.Canister or Quest.Lamp or Quest.Oil or Quest.Copper) &&
                row.Makes==QuestPrint(game.QuestPin);
            if(!matching || !MachineQuest(HomeKind.Printer,null,new Rect(648,531,492,100)))
                Paragraph(new Rect(648,531,492,100),purpose,17,SteelText);
            if(!busy)
            {
                if(goods.Guest && row.Makes is Tool.Box or Tool.Satellite)
                    Text(648,671,"Only the captain can print this.",17,Brass,492);
                else if(KitButton(button,"Print",true)) goods.Begin(index);
                return;
            }
            if(state.Finished) { if(KitButton(button,row.Makes==Tool.Grip?"Upgrade multi-tool":"Take",true)) goods.Use(); return; }
            // Keep Print's place for Take until the pilot moves away.
            if(game.Hands.On(button)) game.Hands.Offer(button);
            Plate(button,Inset);
            var fill=button;
            fill.width*=Mathf.Max(.02f,state.Done);
            Plate(fill,Burnished);
            Plate(button,Lip,5,1);
            int left=Mathf.CeilToInt(Crafting.Left(row,state));
            Text(button.x,button.y+6,state.Starved?goods.Yard!=null?"Waits for power":"Waits for ship power":$"Printing   {100*state.Done:0}%    {left/60}:{left%60:00}",17,state.Starved?Brass:Ivory,button.width,true);
        }
    }
}
