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

        // Leave the strip between the point balance and the rows for level progress.
        internal static Rect AttributeLine(PilotAttribute a) => new(648,136+37*(int)a,554,36);
        internal static Rect PointButton(PilotAttribute a) => new(1134,AttributeLine(a).y+2,68,32);
        internal PilotAttribute? ExplainedAttribute { get; private set; }

        internal void DrawAttributes(Inventory kit)
        {
            int free=game.FreePoints;
            Text(648,84,free==1?"1 free point":$"{free} free points",21,free>0?Brass:Ivory,200);
            Plain(856,89,awaitingPoint?"Waiting for host":free>0?"Spending is permanent":"First iron and First steel earn points",
                15,SteelText,346,TextAnchor.MiddleRight);
            ExplainedAttribute=null;

            void Row(PilotAttribute a,string benefit,string unit,float factor=1)
            {
                int points=game.Rank(a);
                bool spend=free>0 && points<2 && !awaitingPoint && kit.Dragging<0;
                var row=AttributeLine(a);
                var add=PointButton(a);
                bool over=kit.Dragging<0 && game.Hands.On(row);
                if(!spend) game.Hands.Offer(row);
                if(over) WindowRow(row,hover:true);
                else Fill(row.x,row.yMax,row.width,1,Lip);
                var sign=attributeSigns[(int)a];
                for(int y=0;y<11;y++)
                    for(int x=0;x<11;x++)
                        if(sign[y][x]=='#') Fill(row.x+9+x*2,row.y+7+y*2,2,2,Brass);
                Plain(692,row.y+2,a.ToString(),17,Ivory,255,TextAnchor.MiddleLeft);
                Plain(954,row.y+3,points==1?"1 point":$"{points} points",16,points>0?Brass:SteelText,162,TextAnchor.MiddleRight);
                if(over)
                {
                    ExplainedAttribute=a;
                    string Value(bool next) => $"{game.AttributeValue(a,next)*factor:0.#}"+unit;
                    KitCard(new Rect(648,340,554,116),Lip);
                    Text(666,351,a.ToString(),18,Ivory,510);
                    Text(666,382,benefit,16,SteelText,510);
                    Text(666,414,"Now   "+Value(false),16,Ivory,235);
                    Text(928,414,points<2?"Next   "+Value(true):"Maximum",16,water,250);
                }
                if(!spend) return;
                string key=game.Hands.OnPad && game.Hands.On(add)?Hands.Sign(game.Settings.Physical(Ctx.Pack,Btn.Cross))+"  ":"";
                if(!KitButton(add,key+"+1",!game.Hands.OnPad,first:false,size:16)) return;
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
