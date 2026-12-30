using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The fire between ore and bars, and the printer's own page.
    public sealed partial class Instruments
    {

        void DrawOven(Inventory kit)
        {
            const float x=824, y=345, wide=298, high=80;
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
            else (name,note)=Waits(kit);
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
                Text(x+98,y+10,name,Measured(name,19)>128?15:19,Ivory,128);
                Text(x+226,y+12,$"{100*state.Done:0}%",17,state.Running?water:SteelText,64,true);
                Fill(x+98,y+44,190,6,Lip);
                Fill(x+98,y+44,190*state.Done,6,state.Running?Color.Lerp(water,Ivory,Mathf.PingPong(Time.unscaledTime,1)):SteelText);
                Text(x+98,y+54,note,13,Brass,196);
                return;
            }
            Text(x+16,y+12,name,17,Ivory,wide-32);
            Text(x+16,y+42,note,14,SteelText,wide-32);
        }

        (string,string) Waits(Inventory kit)
        {
            var store=kit.Beside;
            for(int i=0;i<Smelt.Table.Length;i++)
            {
                ref readonly var row=ref Smelt.Table[i];
                int count=store.Holds(row.Input);
                if(count==0) continue;
                if(count<row.Batch) return ("Keepnut charcoal",$"Needs {row.Batch-count} more Keepnuts");
                int lack=kit.Oven.Lacks(store,i);
                if(lack<0) return HomeField.Cold(kit.LockerSite)?("Needs power",HomeField.PowerTip(kit.LockerSite)):
                    (Items.Of(Stuff.Item(row.Makes)).Name,"Lights up");
                var part=row.With[lack];
                return (Items.Of(Stuff.Item(row.Makes)).Name+" lacks",Ore.Of(part.Ore).Name+(part.Or!=Matter.Air?" or "+Ore.Of(part.Or).Name.ToLowerInvariant():""));
            }
            // Ore that only goes with another one.
            foreach(var row in Smelt.Table) foreach(var part in row.With)
                foreach(var ore in new[]{part.Ore,part.Or})
                    if(ore!=Matter.Air && store.Holds(Stuff.Item(ore))>0) return (Ore.Of(ore).Name,"Waits for "+Ore.Of(row.Main).Name.ToLowerInvariant());
            return HomeField.Cold(kit.LockerSite)?("Needs power",HomeField.PowerTip(kit.LockerSite)):
                ("Cold","Ore goes in above, bars come out below");
        }

        // What can be made on the left, one of them large on the right.
        int chosenPrint=-1;
        void DrawPrinter(float w,float h)
        {
            var kit=game.Pack;
            var goods=kit.Printer;
            game.Hands.Page(5);
            Fill(0,0,w,h,CabinLight.Alpha(Inset,.68f));
            GUI.BeginGroup(new Rect((w-Inventory.Width)*.5f,(h-Inventory.Height)*.5f,Inventory.Width,Inventory.Height));
            Plate(new Rect(0,0,Inventory.Width,Inventory.Height),Graphite,12);
            Plate(new Rect(0,0,Inventory.Width,Inventory.Height),Lip,12,1);
            if(!emblem) emblem=Insignia();
            GUI.DrawTexture(new Rect(31,17,52,52),emblem);
            bool home=goods.Yard!=null;
            Text(97,20,home?"Large printer":"Printer",30,Ivory,265);
            Fill(36,86,1088,1,Lip);
            Fill(596,109,1,524,Lip);
            var state=goods.Shown;
            int busy=state.Recipe-1, first=-1, n=0;
            int next=Prints(goods);
            if(prints.Count>0) first=prints.Contains(chosenPrint)?chosenPrint:prints[0];
            chosenPrint=busy>=0?busy:first;
            float step=Mathf.Min(75,480f/Mathf.Max(1,prints.Count));
            bool compact=step<56;
            foreach(int i in prints)
            {
                ref readonly var row=ref Print.Table[i];
                var r=new Rect(36,104+n++*step,540,step-(compact?3:6));
                bool over=game.Hands.On(r), on=i==chosenPrint;
                game.Hands.Offer(r,on);
                CardAt(r,row.Makes);
                Plate(r,on?CabinLight.Selected:over?Burnished:CabinLight.Raised,7);
                Plate(r,on?Brass:over?SteelText:Lip,7,on?2:1);
                GUI.DrawTexture(RowIcon(new Rect(r.x,r.y,96,r.height)),game.Tools.Portrait(row.Makes),ScaleMode.ScaleToFit);
                Text(r.x+100,r.center.y-(compact?22:28),Items.Of(row.Makes).Name,compact?15:18,Ivory,300);
                if(i==next) Text(r.xMax-92,r.center.y-15,"Next",15,Brass,80,true);
                Cost(goods,row,r.x+100,r.center.y-(compact?6:3),i==busy && !state.Waiting,r,compact?13:15);
                if(game.Hands.Push(r) && busy<0) { chosenPrint=i; game.SwitchSound(true); }
            }
            if(n==0)
            {
                Text(36,110,"Nothing to print yet",20,Ivory,520);
                var digger=kit.Store.Holds(Tool.Grip)>0?Tool.Grip:Tool.Mover;
                string name=Items.Of(digger).Name;
                Text(36,142,"Collect ore to discover recipes.",16,SteelText,540);
                if(game.Poor)
                {
                    CardAt(new Rect(674,122,400,288),digger);
                    KitImage(digger,new Rect(674,122,400,288));
                    Text(624,434,digger==Tool.Grip?name+"   /   Dig":name,25,Ivory,500);
                    Paragraph(new Rect(624,481,500,78),"Take a piece of ore to identify it on the map, then check the printer again.",16,SteelText);
                    DrawOreLead(null);
                }
            }
            if(n>0)
            {
                Holdings(goods);
                Text(36,654,state.Waiting?"Materials in the printer":home?game.Home.Aboard(goods.Yard)!=null?"Materials in the printer, your pack and the ship nearby":"Materials in the printer and your pack":goods.Guest?"Materials in your pack":"Materials in your pack and ship stores",14,SteelText,540);
            }
            if(chosenPrint>=0) DrawPrint(goods,chosenPrint,state);
            Text(36,701,"The world goes on     /     E, Tab or Esc to return",14,SteelText,560);
            if(KitButton(new Rect(950,671,174,46),"Close")) kit.Close(game);
            GUI.EndGroup();
        }

        // Ivory is there, brass is missing.
        void Cost(Crafting goods,in Print row,float x,float y,bool paid,Rect? recipe=null,int size=15)
        {
            foreach(var (what,count) in row.Cost)
            {
                bool there=paid || goods.Has(what)>=count;
                string text=$"{count} {Items.Of(Stuff.Item(what)).Name.ToLowerInvariant()}";
                Text(x,y,text,size,there?Ivory:Brass,140);
                float width=Measured(text,size);
                // A pad focuses the entire recipe. With a mouse, pointing
                // at a cost explains that ingredient beside the same row.
                var cost=new Rect(x,y,width,24);
                if(!game.Hands.OnPad && game.Hands.On(cost))
                    CardAt(recipe??cost,Stuff.Item(what),count,"Per print");
                x+=14+width;
            }
            if(row.OilGrams>0) Text(x,y,$"{row.OilGrams} g oil",size,paid || goods.MissingOil(row)==0?Ivory:Brass,140);
        }
        float Measured(string text,int size)
        {
            face.fontSize=size;
            return face.CalcSize(new GUIContent(text)).x;
        }

        // All that lies in the pack and the ship, along the lower edge.
        void Holdings(Crafting goods)
        {
            int n=0;
            for(var s=Substance.Steel;s<=Substance.Alloy;s++)
            {
                int count=goods.Has(s);
                if(count==0 && !goods.Knows(s)) continue;
                float x=36+68*n++;
                var slot=new Rect(x,588,64,64);
                game.Hands.Offer(slot);
                CardAt(slot,Stuff.Item(s),count,"Available");
                Plate(slot,Inset,5);
                var was=GUI.color;
                if(count==0) GUI.color=new Color(1,1,1,.28f);
                GUI.DrawTexture(RowIcon(new Rect(x,588,64,44)),game.Tools.Portrait(Stuff.Item(s)),ScaleMode.ScaleToFit);
                GUI.color=was;
                Text(x,630,count.ToString(),14,count>0?Ivory:SteelText,64,true);
            }
        }

        void DrawPrint(Crafting goods,int index,in MakerState state)
        {
            ref readonly var row=ref Print.Table[index];
            ref readonly var about=ref Items.Of(row.Makes);
            bool busy=state.Recipe!=0;
            string time=row.Seconds<60?$"{row.Seconds:0} s":$"{row.Seconds/60:0.#} min";
            string purpose=row.Makes==Tool.Cartridge?about.Purpose+" Comes empty.":about.Purpose;
            if(!busy && !goods.Affords(row))
            {
                Plate(new Rect(624,110,158,114),CabinLight.Raised,7);
                CardAt(new Rect(624,110,158,114),row.Makes);
                KitImage(row.Makes,new Rect(632,116,142,102));
                Text(798,110,about.Name,22,Ivory,271);
                Text(1124-Measured(time,16),114,time,16,SteelText,80);
                Paragraph(new Rect(800,151,324,73),purpose,15,SteelText);
                DrawNeeds(goods,row);
                if(row.Home && KitButton(new Rect(624,671,306,46),"Order from furnace",true)) goods.Begin(index);
                return;
            }
            Plate(new Rect(624,110,500,312),CabinLight.Raised,7);
            var picture=new Rect(674,122,400,288);
            CardAt(picture,row.Makes);
            if(busy && !state.Waiting && state.Done<1)
            {
                // It grows from the foot up, as it does in the machine.
                var was=GUI.color;
                GUI.color=new Color(1,1,1,.13f);
                GUI.DrawTexture(picture,game.Tools.Portrait(row.Makes),ScaleMode.StretchToFill);
                GUI.color=was;
                float high=picture.height*state.Done;
                GUI.DrawTextureWithTexCoords(new Rect(picture.x,picture.yMax-high,picture.width,high),game.Tools.Portrait(row.Makes),new Rect(0,0,1,state.Done));
                Fill(picture.x,picture.yMax-high-1,picture.width,2,state.Running && !state.Starved?Ivory:Brass);
            }
            else KitImage(row.Makes,picture);
            Text(624,434,about.Name,25,Ivory,360);
            Text(1124-Measured(time,16),440,time,16,SteelText,130);
            Paragraph(new Rect(624,472,500,48),purpose,15,SteelText);
            var button=new Rect(624,586,500,56);
            if(!busy)
            {
                Cost(goods,row,624,532,false);
                if(KitButton(button,"Print",true)) goods.Begin(index);
                return;
            }
            if(state.Waiting)
            {
                string need=Benches.Missing(goods.Yard.Lockers[game.Pack.Locker],state);
                Text(624,532,need,Measured(need,16)>500?14:16,Brass,500);
                if(KitButton(button,"Cancel order")) goods.CancelOrder(state.Recipe);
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
            // A home may give less than it wants, and then it takes longer.
            int left=Mathf.CeilToInt((1-state.Done)*row.Seconds/(row.Home?Mathf.Max(.05f,state.Heat):1));
            Text(button.x,button.y+12,state.Starved?row.Home?"Waits for power":"Waits for power from the ship":$"Printing     {left/60}:{left%60:00}",17,state.Starved?Brass:Ivory,button.width,true);
        }
    }
}
