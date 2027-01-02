using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        bool awaitingPoint;

        string PointNotice(Quest quest)
        {
            if(game.FreePoints<=0 || quest is not (Quest.Iron or Quest.Steel)) return "";
            return game.FreePoints==1?"1 point":$"{game.FreePoints} points";
        }

        void AttributeReply() => awaitingPoint=false;

        void PointMark(float x,float y)
        {
            Plate(new Rect(x-12,y-12,24,24),Graphite,12);
            Plate(new Rect(x-10,y-10,20,20),Brass,10);
            Fill(x-6,y-1.5f,12,3,Graphite);
            Fill(x-1.5f,y-6,3,12,Graphite);
        }

        // Eleven by eleven slot signs, in the same ink as the selected row.
        static readonly string[][] attributeSigns={
            new[]{"           ","           ","  #     #  "," ##     ## "," ##     ## ","###########"," ##     ## "," ##     ## ","  #     #  ","           ","           "},
            new[]{"       ##  ","       ##  ","    ###    ","   # # #   ","  # ##  ###","    ##     ","   #  ##   ","  #    #   ","##      #  ","        #  ","        ## "},
            new[]{"     #     ","  ### ###  ","##       ##","#    #    #","#    #    #","#  #####  #"," #   #   # "," #   #   # ","  #     #  ","   ## ##   ","     #     "},
            new[]{"     ##    ","    #  #   ","       #   "," ######    ","         # ","######### #","          #"," ######  # ","       #   ","    #  #   ","     ##    "},
            new[]{"          #","          #","     #    #","      #   #","       #  #","######### #","       #  #","      #   #","     #    #","          #","          #"}
        };

        void DrawAttributes(Inventory kit)
        {
            int free=game.FreePoints;
            Text(648,84,free==1?"1 free point":$"{free} free points",21,free>0?Brass:Ivory,200);
            Plain(842,89,awaitingPoint?"Waiting for host":free>0?"Spending is permanent":"First iron and First steel earn points",
                15,SteelText,298,TextAnchor.MiddleRight);

            void Row(PilotAttribute a,string benefit,string unit,float factor=1)
            {
                int rank=game.Rank(a);
                bool spend=free>0 && rank<2 && !awaitingPoint && kit.Dragging<0;
                var row=new Rect(648,132+117*(int)a,492,106);
                var add=new Rect(1054,row.y+47,72,44);
                bool over=spend && game.Hands.On(add);
                WindowRow(row,false,over);
                SlotPlate(new Rect(662,row.y+23,60,60),false,false,false,true);
                var sign=attributeSigns[(int)a];
                for(int y=0;y<11;y++)
                    for(int x=0;x<11;x++)
                        if(sign[y][x]=='#') Fill(675+x*3,row.y+36+y*3,3.2f,3.2f,Brass);
                Text(738,row.y+6,a.ToString(),20,Ivory,265);
                Plain(1000,row.y+10,$"Rank {rank} / 2",16,Brass,126,TextAnchor.MiddleRight);
                Text(738,row.y+38,benefit,16,SteelText,310);
                string Value(bool next) => $"{game.AttributeValue(a,next)*factor:0.#}"+unit;
                Text(738,row.y+67,Value(false)+(spend?"   to   "+Value(true):""),16,spend?water:Ivory,306);
                if(!spend) return;
                string key=game.Hands.OnPad && over?Hands.Sign(game.Settings.Physical(Ctx.Pack,Btn.Cross))+"  ":"";
                if(!KitButton(add,key+"+1",!game.Hands.OnPad,first:false)) return;
                // Solo replies during SpendPoint. Guests wait for confirmed ranks.
                awaitingPoint=true;
                if(!game.SpendPoint(a)) awaitingPoint=false;
            }

            Row(PilotAttribute.Strength,"Carry at full walking pace"," kg");
            Row(PilotAttribute.Running,"Sprint faster outdoors"," m/s");
            Row(PilotAttribute.Fortitude,"Heat or cold before slowing","%",100);
            Row(PilotAttribute.Breathing,"Air in a full field suit"," s");
            Row(PilotAttribute.Reach,"Handle fuel cells from farther away"," m");
        }
    }
}
