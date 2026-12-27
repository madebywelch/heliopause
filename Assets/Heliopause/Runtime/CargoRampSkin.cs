using UnityEngine;

namespace Heliopause
{
    public sealed partial class CargoRamp
    {
        static void Frame(FreightCasting c)
        {
            c.Body(Alloy,new(0,-76,-17450),4440,192,300,27,7);
            c.Body(Rubber,new(0,11,-17597),3834,48,49,14,6);
            c.Body(Chrome,new(0,12,-17625),67,67,3776,33.5f,5,Across);
            c.Body(Rubber,new(0,2655,-17461),4400,130,250,32,8);
            c.Body(Shell,new(0,2670,-17334),4390,118,62,25,6);
            for(int i=0;i<5;i++)
                c.Body(Chrome,new(0,21,-17338-44*i),3810,2,17,.95f,.6f);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Alloy,new(s*2069,1307,-17454),342,2616,280,29,12);
                c.Body(Shell,new(s*2080,1320,-17334),307,2560,56,24,7);
                c.Body(Rubber,new(s*1927,1310,-17596),54,2505,26,13,6);
                c.Body(Alloy,new(s*2146,1330,-17645),150,2674,126,42,14);
                c.Body(Shell,new(s*2146,1330,-17720),140,2584,38,24,6);
                c.Body(Rubber,new(s*2146,1340,-17744),78,2038,14,28,4);
                for(int j=0;j<6;j++)
                    c.Body(Alloy,new(s*2146,510+j*327,-17752),68,292,16,24,3);
                foreach(int y in new[]{118,2575})
                {
                    c.Body(Rescue,new(s*2102,y,-17640),200,189,214,43,9);
                    c.Body(Chrome,new(s*2118,y,-17753),67,67,28,33.5f,6);
                    c.Body(Dark,new(s*2118,y,-17770),37,37,12,18.5f,2);
                }
                foreach(int y in new[]{1490,1720})
                {
                    c.Body(Alloy,new(s*2055,y,-17665),34,144,182,16,6);
                    c.Body(Chrome,new(s*1998,y,-17707),57,57,178,28.5f,5,Across);
                }
                foreach(int y in new[]{20,2650})
                {
                    c.Body(Alloy,new(s*2010,y,-17600),180,180,267,90,13,Across);
                    c.Body(Chrome,new(s*1933,y,-17600),144,144,232,72,9,Across);
                }
                c.Body(Dark,new(s*2065,1320,-17303),104,2266,11,28,4);
                for(int i=0;i<4;i++)
                    c.Body(Chrome,new(s*2065,475+i*556,-17296),14,435,5,6,2);
                c.Body(Rescue,new(s*1980,1320,-17299),29,2230,13,13,4);
            }
            // Somewhere to clip a safety line, inside the frame and clear of the leaves.
            c.Body(Chrome,new(1795,1160,-17400),28,28,540,14,5,Quaternion.Euler(-90,0,0));
            foreach(int y in new[]{915,1405})
            {
                c.Body(Alloy,new(1846,y,-17400),34,34,104,17,5,Across);
                c.Body(Rescue,new(1890,y,-17400),78,92,18,16,4,Across);
            }
        }

        static void Console(FreightCasting c)
        {
            c.Body(Rubber,new(0,39,-6),240,356,14,27,4);
            c.Body(Alloy,new(0,39,-37),228,346,52,22,10);
            c.Body(Dark,new(0,37,-67),202,314,11,15,4);
            c.Body(Chrome,new(0,0,-74),172,172,10,86,4);
            c.Body(Rubber,new(0,0,-81),160,160,12,80,3);
            c.Body(Rescue,new(0,0,-92),132,132,18,66,6);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Alloy,new(s*101,6,-84),17,215,60,8,4);
                c.Body(Dark,new(s*29,-3,-102),7,48,3,3,1);
                c.Body(Dark,new(s*16,3,-102),34,7,3,3,1,Quaternion.Euler(0,0,s*39));
                foreach(int y in new[]{-111,189})
                    c.Body(Chrome,new(s*94,y,-65),11,11,8,5.5f,1);
            }
            c.Body(Dark,new(0,-26,-102),62,7,3,3,1);
            c.Body(Dark,new(0,11,-102),7,39,3,3,1);
        }

        static void Upper(FreightCasting c)
        {
            c.Body(Alloy,new(0,-448,-102),3830,817,204,32,12);
            c.Body(Rubber,new(0,-866,-107),3830,26,202,11,5);
            c.Body(Rubber,new(0,-497,-290),2430,118,14,41,6);
            c.Body(Rescue,new(0,-497,-299),2290,38,8,16,3);
            for(int side=-1;side<=1;side+=2)
                c.Body(Alloy,new(side*1922,-300,-105),42,160,152,21,6);
            c.Body(Rubber,new(0,-409,5),3560,563,16,40,6);
            for(int i=-1;i<=1;i++)
            {
                float x=i*1175;
                c.Body(Alloy,new(x,-414,19),1158,530,18,36,6);
                c.Body(Dark,new(x,-408,35),970,148,22,37,7);
            }
        }

        // The load surface faces the hold while stowed. The running lips
        // nest under one another in depth. The end ribs remain clear.
        static void Tread(FreightCasting c,int index)
        {
            float half=1918-index*32.5f;
            c.Body(Alloy,new(0,912,-22),2*half,1696,32,23,5);
            c.Body(Chrome,new(0,1739,-7),2*half-84,40,12,10,3);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*(half-85);
                c.Body(Rubber,new(x,930,-4),142,1558,7,23,2);
                c.Body(Rescue,new(x,933,0),35,1516,3,14,1);
                for(int i=0;i<4;i++)
                    c.Body(Chrome,new(s*(half-131),337+i*417,0),20,20,5,10,2);
            }
            float width=(half-211)*.66f;
            for(int col=-1;col<=1;col++)
            {
                float x=col*(width+9);
                c.Body(Rubber,new(x,1024,-4),width,1328,5,22,2);
                for(int row=0;row<12;row++)
                    c.Body(Alloy,new(x,417+row*109,-.5f),width-51,29,5,13,2);
            }
            if(index==4)
            {
                for(int i=-12;i<=12;i++)
                    c.Body(Rescue,new(i*127,1729,-2),82,30,7,5,2,Quaternion.Euler(0,0,14));
            }
            if(index!=0) return;
            c.Body(Alloy,new(0,37,-17),3800,69,34,16,5);
            for(int s=-1;s<=1;s+=2)
                c.Body(Alloy,new(s*1901,915,-125),28,1572,178,12,5);
        }

        static void OutsideSkin(FreightCasting c)
        {
            c.Body(Alloy,new(0,966,-225),3830,1568,22,21,6);
            c.Body(Alloy,new(0,40,-86),3760,48,102,18,7);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Alloy,new(s*1921,370,-107),44,148,158,22,7);
                c.Body(Dark,new(s*1244,960,-317),178,616,11,69,4);
                c.Body(Alloy,new(s*1244,960,-326),155,568,11,65,4);
                for(int i=-1;i<=1;i++)
                    c.Body(Chrome,new(s*1244,960+i*170,-334),59,59,10,29.5f,4);
                foreach(int y in new[]{356,1568})
                    c.Body(Alloy,new(s*1070,y,-298),42,42,11,21,4);
                c.Body(Rescue,new(s*1471,443,-298),346,54,12,17,4,Quaternion.Euler(0,0,s*31));
                c.Body(Rubber,new(s*674,660,-321),960,120,20,38,7);
                c.Body(Chrome,new(s*674,660,-336),851,62,16,28,6);
            }
        }
    }
}
