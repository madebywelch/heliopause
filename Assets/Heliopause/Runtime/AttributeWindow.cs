using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        bool awaitingPoint;

        void DrawExperience(float w,float h)
        {
            if(game.ExperienceLeft<=0 || game.Exterior || game.Pack.Open || TitleView.Covers) return;
            if(Event.current.type==EventType.Repaint) game.PaintedExperience();
            if(game.LevelUp && Inventory.OnFoot(game))
            {
                DrawLevelChange(VisorInset(w),h-(Outfits.Suited(game.Outfit)?154:90));
                return;
            }
            float y=questCard.width>0?questCard.yMax+6:HelmGauge?137:36;
            var line=new Rect(36,y,342,game.LevelUp?76:42);
            KitCard(line,game.LevelUp?Brass:Lip);
            if(game.LevelUp)
            {
                Text(52,y+3,$"Level {game.Attributes.Level}    +1 point in Attributes",21,Brass,310);
                y+=32;
            }
            Text(52,y+6,game.ExperienceLine,16,Ivory,310);
        }

        void DrawLevelChange(float x,float y)
        {
            using var type=Printed();
            VisorStrip(new Rect(x,y-23,263,46));
            Text(x+10,y-18,$"Level {game.LevelBeforeNotice}",22,SteelText,92);
            Text(x+166,y-18,$"Level {game.Attributes.Level}",22,Brass,94);
            Fill(x+102,y-1,50,2,Brass);
            var matrix=GUI.matrix;
            var tip=new Vector3(x+152,y);
            for(int side=-1;side<=1;side+=2)
            {
                GUI.matrix=matrix*Matrix4x4.TRS(tip,Quaternion.Euler(0,0,side*40),Vector3.one);
                Fill(-13,-1.5f,14,3,Brass);
            }
            GUI.matrix=matrix;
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
            var pilot=game.Attributes;
            int floor=Rewards.Threshold(pilot.Level), next=Rewards.Threshold(pilot.Level+1);
            bool full=pilot.Level==5*PilotProgress.Max;
            string level=full?$"Level {pilot.Level}":$"Level {pilot.Level}    {pilot.XP-floor} / {next-floor} XP";
            Plain(856,86,awaitingPoint?"Waiting for host":level,16,Ivory,346,TextAnchor.MiddleRight);
            Fill(648,120,554,4,Lip);
            Fill(648,120,full?554:554f*(pilot.XP-floor)/(next-floor),4,Brass);

            ExplainedAttribute=null;

            void Row(PilotAttribute a,string benefit,string unit,float factor=1)
            {
                int points=game.Rank(a);
                bool spend=free>0 && points<PilotProgress.Max && !awaitingPoint && kit.Dragging<0;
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
                    string Value(bool next) => $"{game.AttributeValue(a,next)*factor:0.##}"+unit;
                    KitCard(new Rect(648,340,554,116),Lip);
                    Text(666,351,a.ToString(),18,Ivory,250);
                    if(spend) Plain(928,351,"Spending is permanent",15,SteelText,250,TextAnchor.MiddleRight);
                    Text(666,382,benefit,16,SteelText,510);
                    Text(666,414,"Now   "+Value(false),16,Ivory,235);
                    Text(928,414,points<PilotProgress.Max?"Next   "+Value(true):"Maximum",16,water,250);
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
