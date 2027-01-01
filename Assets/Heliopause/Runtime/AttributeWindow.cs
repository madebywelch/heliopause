using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        bool attributesOpen,spendFocus,awaitingPoint;
        PilotAttribute attribute;

        string PointNotice(Quest quest,string route=null)
        {
            if(game.FreePoints<=0 || quest is not (Quest.Iron or Quest.Steel)) return "";
            if(route==null) return "A point waits in Attributes.";
            string points=game.FreePoints==1?"1 point":$"{game.FreePoints} points";
            return $"{points}   {route} > Attributes";
        }

        bool CanSpend => !awaitingPoint && game.FreePoints>0 && game.Rank(attribute)<2;
        void AttributeReply() => awaitingPoint=spendFocus=false;

        void AddPoint()
        {
            if(!CanSpend) return;
            spendFocus=false;
            // Local changes call AttributeReply synchronously. Guests wait for the host.
            awaitingPoint=true;
            if(!game.SpendPoint(attribute)) awaitingPoint=false;
        }

        void AttributeInput(MenuStep step)
        {
            if(step is MenuStep.Back or MenuStep.LastPage)
            {
                attributesOpen=false;
                return;
            }
            if(step==MenuStep.Use && spendFocus) AddPoint();
            else if(step is MenuStep.Use or MenuStep.More) spendFocus=CanSpend;
            else if(step==MenuStep.Less) spendFocus=false;
            else if(step is MenuStep.Up or MenuStep.Down)
            {
                spendFocus=false;
                attribute=(PilotAttribute)(((int)attribute+(step==MenuStep.Up?4:1))%5);
            }
        }

        // Eleven by eleven slot signs, in the same ink as the selected row.
        static readonly string[][] attributeSigns={
            new[]{"           ","           ","  #     #  "," ##     ## "," ##     ## ","###########"," ##     ## "," ##     ## ","  #     #  ","           ","           "},
            new[]{"       ##  ","       ##  ","    ###    ","   # # #   ","  # ##  ###","    ##     ","   #  ##   ","  #    #   ","##      #  ","        #  ","        ## "},
            new[]{"     #     ","  ### ###  ","##       ##","#    #    #","#    #    #","#  #####  #"," #   #   # "," #   #   # ","  #     #  ","   ## ##   ","     #     "},
            new[]{"     ##    ","    #  #   ","       #   "," ######    ","         # ","######### #","          #"," ######  # ","       #   ","    #  #   ","     ##    "},
            new[]{"          #","          #","     #    #","      #   #","       #  #","######### #","       #  #","      #   #","     #    #","          #","          #"}
        };

        void AttributeRow(PilotAttribute a,string label)
        {
            var row=new Rect(26,191+90*(int)a,566,80);
            bool selected=a==attribute;
            KitRow(row,selected,!game.Hands.OnPad && row.Contains(Event.current.mousePosition));
            SlotPlate(new Rect(37,row.y+10,60,60),false,false,false,true);
            var ink=selected?Brass:Ivory;
            var sign=attributeSigns[(int)a];
            for(int y=0;y<11;y++)
                for(int x=0;x<11;x++)
                    if(sign[y][x]=='#') Fill(50+x*3,row.y+23+y*3,3.2f,3.2f,ink);
            Text(116,row.y+9,a.ToString(),20,ink,300);
            Text(116,row.y+40,label,16,SteelText,365);
            Plain(465,row.y+24,$"Rank {game.Rank(a)} / 2",16,ink,110,TextAnchor.MiddleRight);
            if(GUI.Button(row,GUIContent.none,GUIStyle.none))
            {
                attribute=a;
                spendFocus=false;
            }
        }

        void AttributeBar(float y,string label,string value,float fraction,Color ink)
        {
            Text(664,y,label,18,ink,330);
            Plain(995,y,value,22,ink,235,TextAnchor.MiddleRight);
            Fill(664,y+44,566,9,Inset);
            Fill(664,y+44,566*Mathf.Clamp01(fraction),9,ink);
        }

        void DrawAttributes()
        {
            int free=game.FreePoints,rank=game.Rank(attribute);
            Text(26,24,"Attributes",25,Ivory,300);
            Plain(326,29,free==1?"1 point to spend":$"{free} points to spend",17,water,266,TextAnchor.MiddleRight);
            for(int x=26;x<=664;x+=638)
            {
                Fill(x,78,566,1,Lip);
                Fill(x,654,566,1,Lip);
            }
            var source=game.QuestDone(Quest.Steel)?Quest.Steel:Quest.Iron;
            bool done=game.QuestDone(source);
            KitCard(new Rect(26,95,566,78),Lip);
            QuestImage(source,new Rect(37,104,60,60));
            Text(116,100,questNames[(int)source],18,Ivory,300);
            Text(116,131,"First iron and First steel give one point each.",15,SteelText,450);
            if(done) QuestSign(558,121,true);
            AttributeRow(PilotAttribute.Strength,"Walk faster under a heavy load");
            AttributeRow(PilotAttribute.Running,"Sprint faster outdoors");
            AttributeRow(PilotAttribute.Fortitude,"Keep pace in heat or cold");
            AttributeRow(PilotAttribute.Breathing,"Make suit air last longer");
            AttributeRow(PilotAttribute.Reach,"Reach farther for fuel cells");

            Text(664,24,attribute.ToString(),25,Ivory,400);
            Plain(1040,29,$"Rank {rank} / 2",17,Brass,190,TextAnchor.MiddleRight);
            float now=game.AttributeValue(attribute),next=game.AttributeValue(attribute,true);
            string description,context,measure;
            string unit;
            float scale=next;
            switch(attribute)
            {
                case PilotAttribute.Strength:
                    description="Carry more before your load slows you down.";
                    measure=$"Full pace up to {now:0} kg"+(rank<2?$"   /   With this point  {next:0} kg":"");
                    now=game.GroundPace();
                    next=game.GroundPace(true);
                    context=$"Pack and hands   {game.Load.Kg:0.#} kg\n"+(now>=1?"Already walking at full pace for this load.":
                        now==next?"No pace change at this weight.":"Walking pace with this load.");
                    unit="%";
                    scale=1;
                    break;
                case PilotAttribute.Running:
                    description="Sprint faster on open ground outdoors.";
                    measure="Outdoor sprint speed before load and suit effects";
                    context="Walking speed stays the same.\nNo speed gain indoors.";
                    unit=" m/s";
                    break;
                case PilotAttribute.Fortitude:
                    description="Keep your pace longer in extreme heat or cold.";
                    measure="How far to fainting before you slow down";
                    context=(game.Elements.Body<=now?"No pace change at this exposure.":"Exposure is slowing you down.")+"\nFainting time stays the same.";
                    unit="%";
                    scale=1;
                    break;
                case PilotAttribute.Breathing:
                    description="Use less suit air with each breath.";
                    measure="Full field suit tank at normal demand";
                    context=(game.OnSuit?"Breathing from your suit.":"No gain while breathing ambient air.")+"\nJets and heating still cost as much air.";
                    unit=" s";
                    break;
                default:
                    description="Handle fuel cells and their mounts from farther away.";
                    measure="Distance to a visible fuel cell or mount";
                    context="Only fuel cells and mounts.\nTool and building range stay the same.";
                    unit=" m";
                    break;
            }
            Text(664,97,description,18,Ivory,566);
            var suit=game.Outfit;
            if(Outfits.Suited(suit))
            {
                KitImage(Outfits.Item(suit),new Rect(664,144,158,158));
                Text(842,151,Outfits.Of(suit).Name,18,water,380);
            }
            float left=!Outfits.Suited(suit)?664:842;
            var lines=context.Split('\n');
            WrappedLines(new Rect(left,193,1230-left,0),lines[0],16,Ivory);
            WrappedLines(new Rect(left,243,1230-left,0),lines[1],16,SteelText);
            Text(664,320,measure,18,Ivory,566);
            Fill(664,365,566,1,Lip);
            string Value(float v) => unit=="%"?$"{100*v:0.#}%":$"{v:0.#}"+unit;
            AttributeBar(383,"Now",Value(now),now/scale,Ivory);
            if(rank<2) AttributeBar(464,"With this point",Value(next),next/scale,water);
            KitCard(new Rect(664,549,566,86),Lip);
            Text(681,559,awaitingPoint?"Waiting for your crew host":rank==2?"Highest rank":free==0?"No points to spend":"Your choice is permanent.",18,Brass,530);
            Text(681,591,free>0?"You can keep your points for later.":"Spent points stay with you even after death.",16,Ivory,530);
            var later=new Rect(26,668,268,46);
            if(KitButton(later,BackKey+"   "+(free>0?"Later":"Quests"),true,game.Hands.On(later))) attributesOpen=false;
            Plain(302,675,"The world goes on",15,SteelText,290,TextAnchor.MiddleRight);
            if(!CanSpend) return;
            var add=new Rect(962,668,268,46);
            if(!spendFocus) Text(664,675,UseKey+"   Review choice",16,SteelText,284);
            if(KitButton(add,(spendFocus?UseKey+"   ":"")+"Add to "+attribute,true,spendFocus || game.Hands.On(add))) AddPoint();
        }
    }
}
