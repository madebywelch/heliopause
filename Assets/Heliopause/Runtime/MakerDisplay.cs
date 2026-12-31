using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The fire between ore and bars, and the printer's own page.
    public sealed partial class Instruments
    {

        void DrawOven(Inventory kit)
        {
            const float x=648, y=300, wide=539, high=80;
            Text(x,y+high+1,"Bars out",15,Brass,wide);
            var state=kit.Oven.State;
            Plate(new Rect(x,y,wide,high),state.Running?Burnished:Inset,7);
            Plate(new Rect(x,y,wide,high),state.Running?Burnished:Lip,7,1);
            // It says what it makes, or what it waits for.
            string name="", note="";
            var made=Tool.None;
            if(state.Recipe!=0)
            {
                made=Stuff.Item(Furnace.Row(state).Makes);
                name=Items.Of(made).Name;
                if(state.Running && !state.Starved) name="Making "+name;
                note=kit.Oven.Full?"No room for more bars":!state.Running?"No power":
                    $"{state.Heat*Furnace.KW:0} kW.  All of it: {HomeField.Wait(kit.Oven.Left(kit.Beside))}";
            }
            else (name,note)=HomeField.Waits(kit.LockerSite,kit.Oven,kit.Beside);
            if(state.Starved)
            {
                Text(x+12,y+9,name+" needs power",17,Brass,wide-24);
                Text(x+12,y+40,HomeField.PowerTip(kit.LockerSite),13,Ivory,wide-24);
                return;
            }
            if(made!=Tool.None)
            {
                var icon=RowIcon(new Rect(x,y,94,high));
                CardAt(icon,made,1,"Per bar");
                KitImage(made,icon);
                Text(x+98,y+10,name,19,Ivory,360);
                Text(x+wide-76,y+12,$"{100*state.Done:0}%",17,state.Running?water:SteelText,64,true);
                Fill(x+98,y+44,wide-110,6,Lip);
                Fill(x+98,y+44,(wide-110)*state.Done,6,state.Running?Color.Lerp(water,Ivory,Mathf.PingPong(Time.unscaledTime,1)):SteelText);
                Text(x+98,y+54,note,13,Brass,wide-110);
                return;
            }
            Text(x+16,y+12,name,17,Ivory,wide-32);
            Text(x+16,y+42,note,14,SteelText,wide-32);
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
            Text(988,19,"The world goes on",15,SteelText,152,true);
            Fill(648,68,492,1,Lip);
            Fill(648,644,492,1,Lip);
            var state=goods.Shown;
            int next=Prints(goods),busy=state.Recipe-1;
            if(game.Creative) next=-1;
            if(busy>=0 && !prints.Contains(busy)) prints.Insert(0,busy);
            if(prints.Count==0)
            {
                var picture=new Rect(754,113,280,202);
                var tool=game.Pack.Store.Owns(Tool.Grip)?Tool.Grip:Tool.Mover;
                CardAt(picture,tool);
                KitImage(tool,picture);
                string dig=tool==Tool.Grip?"Choose Dig on the multi-tool":"Use the soil hose";
                Text(648,338,"Nothing to print yet",22,Ivory,492,true);
                Paragraph(new Rect(671,397,446,115),game.Poor?
                    dig+" at an unknown ore mark. Pick up a piece to identify it on the map and discover recipes.":
                    dig+" to dig up ore. Recipes appear here.",17,SteelText);
                if(game.Poor) DrawOreLead(null);
                return;
            }
            ref int chosen=ref (home?ref suitPrint:ref shipPrint);
            if(busy>=0) chosen=busy;
            int at=prints.IndexOf(chosen);
            if(at<0) { at=0; chosen=prints[0]; }
            var hands=game.Hands;
            int last=Mathf.Max(0,prints.Count-VisiblePrints);
            printTop=Mathf.Clamp(printTop,Mathf.Max(0,at-VisiblePrints+1),Mathf.Min(at,last));
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && game.Pack.Dragging<0;
            if(last>0 && busy<0)
            {
                int move=0;
                var e=Event.current;
                if(e.type==EventType.ScrollWheel && new Rect(648,80,194,382).Contains(e.mousePosition) && GUI.enabled)
                {
                    move=e.delta.y>0?1:-1;
                    e.Use();
                }
                if(KitButton(new Rect(648,464,92,42),"Earlier")) move=-VisiblePrints;
                if(KitButton(new Rect(748,464,94,42),"Later")) move=VisiblePrints;
                printTop=Mathf.Clamp(printTop+move,0,last);
                if(move!=0) chosen=prints[Mathf.Clamp(at,printTop,printTop+VisiblePrints-1)];
            }
            int end=Mathf.Min(prints.Count,printTop+VisiblePrints);
            Text(852,18,$"{printTop+1} to {end} of {prints.Count}",15,water,122,true);
            for(int n=printTop;n<end;n++)
            {
                int i=prints[n];
                var item=Print.Table[i].Makes;
                var r=new Rect(648,82+(n-printTop)*54,194,48);
                bool on=i==chosen,over=hands.On(r);
                hands.Offer(r,on);
                CardAt(r,item);
                KitRow(r,on,over);
                if(on) Fill(r.x+2,r.y+7,3,34,Brass);
                KitImage(item,RowIcon(new Rect(r.x+5,r.y,50,48)));
                string name=Items.Of(item).Name;
                Text(r.x+56,r.y+(i==next?1:9),name,Measured(name,15)>133?13:15,Ivory,134);
                if(i==next) Text(r.x+56,r.y+20,"Next",13,Brass,120);
                if(hands.Push(r) && busy<0) { chosen=i; game.SwitchSound(true); }
            }
            DrawPrint(goods,chosen,state);
            GUI.enabled=enabled;
        }

        float Measured(string text,int size)
        {
            face.fontSize=size;
            return face.CalcSize(new GUIContent(text)).x;
        }

        void DrawPrint(Crafting goods,int index,in MakerState state)
        {
            ref readonly var row=ref Print.Table[index];
            ref readonly var about=ref Items.Of(row.Makes);
            bool busy=state.Recipe!=0,paid=busy && !state.Waiting;
            var picture=new Rect(856,82,284,112);
            Plate(picture,CabinLight.Raised,7);
            CardAt(picture,row.Makes);
            var icon=new Rect(860,87,132,100);
            if(paid && !state.Finished)
            {
                // Reveal the fitted portrait from the foot up as the machine builds it.
                var was=GUI.color;
                GUI.color=new Color(1,1,1,.16f);
                var image=game.Tools.Portrait(row.Makes);
                GUI.DrawTexture(icon,image,ScaleMode.ScaleToFit);
                GUI.color=was;
                float height=icon.height*state.Done;
                if(height>0)
                {
                    GUI.BeginGroup(new Rect(icon.x,icon.yMax-height,icon.width,height));
                    GUI.DrawTexture(new Rect(0,height-icon.height,icon.width,icon.height),image,ScaleMode.ScaleToFit);
                    GUI.EndGroup();
                }
                Fill(icon.x,icon.yMax-height,icon.width,2,state.Starved?Brass:water);
            }
            else KitImage(row.Makes,icon);
            Text(995,96,about.Name,Measured(about.Name,17)>143?14:17,Ivory,144);
            Text(995,130,game.Creative?"Instant":$"{row.Seconds:0} s",15,SteelText,139);
            Text(995,153,game.Creative?"Free":$"{row.KWh:0.##} kWh",15,water,139);
            bool shortfall=!busy && !goods.Affords(row);
            if(!game.Creative || state.Waiting) DrawNeeds(goods,row,paid,shortfall);
            var button=new Rect(856,666,284,44);
            if(shortfall)
            {
                if(row.Home)
                {
                    if(KitButton(button,"Order from furnace",true)) goods.Begin(index);
                }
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
            string purpose=row.Makes==Tool.Cartridge?about.Purpose+" Comes empty.":about.Purpose;
            Paragraph(new Rect(648,531,492,100),purpose,17,SteelText);
            if(!busy)
            {
                if(goods.Guest && row.Makes is Tool.Box or Tool.Satellite)
                    Text(648,671,"Only the captain can print this.",17,Brass,492);
                else if(KitButton(button,"Print",true)) goods.Begin(index);
                return;
            }
            if(state.Finished) { if(KitButton(button,"Take",true)) goods.Use(); return; }
            // Keep Print's place for Take until the pilot moves away.
            if(game.Hands.On(button)) game.Hands.Offer(button);
            Plate(button,Inset);
            var fill=button;
            fill.width*=Mathf.Max(.02f,state.Done);
            Plate(fill,Burnished);
            Plate(button,Lip,5,1);
            int left=Mathf.CeilToInt(Crafting.Left(row,state));
            Text(button.x,button.y+6,state.Starved?row.Home?"Waits for power":"Waits for ship power":$"Printing   {100*state.Done:0}%    {left/60}:{left%60:00}",17,state.Starved?Brass:Ivory,button.width,true);
        }
    }
}
