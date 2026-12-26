using UnityEngine;

namespace Heliopause
{
    public sealed partial class CargoInterior
    {
        internal static (Transform frame,Transform left,Transform right) Gate(Transform parent)
        {
            kit??=new Kit();
            var frame=kit.Guideway.Instance(parent);
            return (frame,kit.Leaf.Instance(frame),kit.Leaf.Instance(frame));
        }

        static void GuidewayCasting(FreightCasting c)
        {
            // Continue the Blender sill at deck height across the gap to
            // the first nonskid panel. The lower seals ride on this plate.
            c.Body(Track,new(0,16,-175),1530,8,450,3,1);
            // In section, each 58 mm leaf clears the pocket skins by 4 mm.
            // The outboard webs land on the raised cargo-side liner.
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Frame,new(s*1581,1019,-8),70,1998,122,16,6);
                c.Body(Grip,new(s*1148,1019,-47),796,1998,28,14,5);
                c.Body(Petrol,new(s*1161,1019,-65),770,1994,8,25,3);
                c.Body(Frame,new(s*1163,1025,-70),602,1818,2,84,1);
                c.Body(Liner,new(s*1163,1025,-73),584,1800,4,78,2);
                c.Body(Track,new(s*763,1019,-65),26,1996,8,9,3);
                c.Body(Grip,new(s*767,1019,43),32,1996,18,8,3);
                for(int i=0;i<4;i++)
                    c.Body(Track,new(s*1508,137+i*590,-71),14,14,4,7,1);
            }
            c.Body(Frame,new(0,2060,-9),3190,84,114,23,8);
            c.Body(Grip,new(0,2060,-68),2980,60,4,21,2);
            c.Body(Track,new(0,2060,-72),2960,50,4,18,2);
            c.Body(Guide,new(0,2060,-75),1200,10,2,5,1);

            // A narrow rocker sits on the engine-side flange. Its opposite
            // number lands on the cargo pocket, aft of the travel channel.
            void Pad(Vector3 at,int s)
            {
                var p=(at-Vector3.forward*CargoDoor.Plane)*1000;
                Vector3 Point(float x,float y,float z) => p+new Vector3(x,y,s*z);
                c.Body(Frame,Point(0,0,-12),60,180,36,15,5);
                c.Body(Grip,Point(0,0,9),52,168,6,12,3);
                c.Body(Track,Point(0,0,15),40,93,6,12,3);
                c.Body(Orange,Point(0,0,22),34,82,8,10,3);
                for(int i=-2;i<=2;i++) c.Body(Frame,Point(0,i*6,26.5f),22,2,1,1,.4f);
                for(int t=-1;t<=1;t+=2)
                {
                    c.Body(Guide,Point(0,t*55,13),30,5,2,2,1);
                    c.Body(Track,Point(0,t*72,13),8,8,2,4,1);
                }
            }
            Pad(CargoDoor.ForwardPad,1);
            Pad(CargoDoor.AftPad,-1);
        }

        static void LeafCasting(FreightCasting c)
        {
            // Mirrored about the keel. The centre seal and lower shoe are
            // separate from the rigid cassette and mate at the centreline.
            c.Body(Grip,new(5,1018,0),10,1996,40,4,2);
            c.Body(Grip,new(395,28,0),770,16,42,7,3);
            c.Body(Frame,new(395,1026,0),770,1980,36,13,6);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Track,new(31,1026,s*21),42,1960,6,12,3);
                c.Body(Petrol,new(409,1026,s*20),710,1954,4,68,2);
                c.Body(Liner,new(409,1331,s*24),674,1304,4,76,2);
                c.Body(Frame,new(409,366,s*24),674,578,4,75,2);
                c.Body(Orange,new(409,667,s*23),522,12,2,6,1);
                c.Body(Grip,new(119,1210,s*27),46,248,2,23,1);
                c.Body(Guide,new(119,1210,s*28.5f),8,174,1,4,.5f);
                foreach(int x in new[]{106,711})
                    foreach(int y in new[]{149,582,768,1893})
                        c.Body(Track,new(x,y,s*27),12,12,2,6,1);
            }
        }
    }
}
