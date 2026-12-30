using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What a pilot looks through, searches with and seals with, built like the Builder
    // in ToolCasting.cs. Millimetres in the frame of the grip, Z to the work and Y up.
    public sealed partial class HeldTools
    {
        sealed partial class Casting
        {
            static readonly Quaternion Ahead=Quaternion.identity;

            // A fuel can after the twenty litre jerry can: thin, so that it hangs beside the
            // leg, with a pressed cross on each flank and the grip above the middle. Here X is
            // the front, and the origin is the middle of the bar. The pump head looks back at
            // whoever carries it.
            void Canister()
            {
                var along=Quaternion.Euler(0,90,0);
                Body(Pale,new(0,-272,0),330,400,160,46,20);
                Body(Alloy,new(0,-272,0),336,406,7,49,2);
                for(int s=-1;s<=1;s+=2)
                {
                    foreach(int lean in new[]{-50,50}) Body(Pale,new(0,-272,s*80),330,24,14,11,6,Quaternion.Euler(0,0,lean));
                    Body(AmberSeal,new(0,-272,s*83),66,66,12,32,4);
                    Body(Rubber,new(s*112,-468,0),84,16,136,7,5);
                    Body(AmberSeal,new(s*61,0,0),39,38,5,18,1.4f,along);
                }
                // The bar, and what it stands on.
                Body(Alloy,new(-6,-71,0),220,14,62,6,4);
                Body(Rubber,default,36,34,128,15,4,along);
                Body(Alloy,new(-77,-34,0),26,88,44,11,6);
                Body(Alloy,new(80,-34,0),30,88,50,11,6);
                for(int s=-1;s<=1;s+=2) foreach(int x in new[]{-77,80}) Screw(new(x,0,s*(x<0?22:25)),Quaternion.Euler(0,s<0?180:0,0),9);
                // Filler neck at the back, for pouring.
                Turned(Steel,new(-127,-76,0),Vertical,new(24,0),new(24,12,1),new(18,12));
                Knurl(AmberSeal,new(-127,-76,0),Vertical,18,28,1.6f,new(-2,10),new(0,11,1),new(0,27,2),new(-5,30));

                // Pump head. Behind it the drum the hose runs off.
                Body(Alloy,new(126,-38,0),64,76,84,14,7);
                var look=Quaternion.Euler(0,0,-38)*along;
                var face=new Vector3(128,30,0); var into=look*Vector3.forward;
                Body(Pale,face+into*12,134,84,30,18,9,look);
                Body(Rubber,face-into*7,139,90,20,16,6,look);
                Body(Glass,face-into*18,123,73,3,12,1,look);
                Turned(Steel,new(150,-30,0),along,new(24,0),new(24,9,1.5f),new(17,11,1),new(17,19),new(0,19));
                Knurl(AmberSeal,new(150,-30,0),along,14,20,1.4f,new(-2,14),new(0,15,.8f),new(0,27,1),new(-6,28));
                // The clip the strainer rests in.
                Body(Alloy,new(170,-228,0),14,34,58,5,3);
                for(int s=-1;s<=1;s+=2) Body(Rubber,new(187,-228,s*26),34,22,7,3,2);
            }

            // A weighted foot with slots, stood on its end. Origin where it meets the ground.
            internal Mesh Strainer(Material[] finishes,out Material[] used)
            {
                Turned(Steel,default,Vertical,new(0,0),new(27,0,4),new(30,7,2),new(30,46,4),new(16,56,3),new(16,60));
                for(int i=0;i<10;i++)
                {
                    var q=Quaternion.Euler(0,36*i,0);
                    Body(Rubber,q*new Vector3(0,27,29.4f),7,28,2.4f,2.4f,.6f,q);
                }
                Turned(AmberSeal,default,Vertical,new(15,54),new(18,55,1),new(18,63,1),new(14,64));
                Turned(Rubber,default,Vertical,new(16,62),new(16,76,1.5f),new(12,82));
                return Finish("Oil strainer",finishes,out used);
            }

            // A ground lens, so wide, from where it sits to its crown.
            void Dome(Vector3 at,Quaternion q,float wide,float from,float rise) => Dome(Lens,at,q,wide,from,rise,8);

            void Dome(int mat,Vector3 at,Quaternion q,float wide,float from,float rise,int cuts)
            {
                float ball=(wide*wide+rise*rise)/(2*rise), open=Asin(wide/ball);
                var arc=new Vector3[cuts+1];
                for(int i=0;i<=cuts;i++)
                {
                    float a=open*(cuts-i)/cuts;
                    arc[i]=new Vector3(Sin(a)*ball,from+rise-ball*(1-Cos(a)),ball);
                }
                Turned(mat,at,q,arc);
            }

            // A monocular whose prisms float in a gimbal, so that six times stays still in the
            // hand. After stabilised binoculars and spotting scopes: focus ring in front of the
            // housing, dioptre ring and folding eyecup behind it, a peep tube on top to find
            // the place first. The trigger lets the gimbal go.
            void Scope()
            {
                var axis=new Vector3(0,115,0);
                Battery();
                Trigger(false);
                Neck(4,80);
                Shells(new Vector3[]{new(-46,93,14),new(-28,77,16),new(26,77,16),new(42,90,14),new(42,140,14),new(26,153,16),new(-28,153,16),new(-46,139,14)},36,8);
                for(int s=-1;s<=1;s+=2)
                {
                    var out_=Quaternion.Euler(0,s*90,0);
                    // The bearing of the gimbal under its cover.
                    var hub=new Vector3(s*35,115,-2);
                    Turned(Rubber,hub,out_,new(24.5f,0),new(24.5f,1.4f),new(20,1.4f));
                    Turned(Alloy,hub,out_,new(23.4f,0),new(23.4f,4,1.2f),new(14.5f,4,.8f),new(13.5f,2.6f,.6f),new(0,2.6f));
                    for(int i=0;i<4;i++) Screw(hub+Quaternion.Euler(90*i+45,0,0)*new Vector3(s*4,19,0),out_,5.4f);
                    Loft(Steel,hub,out_,Circle(6),false,new(6,2),new(6,5,.8f),new(0,5));
                    foreach(var (z,y) in new[]{(-28f,92f),(25f,92f),(25f,138f),(-28f,138f)}) Sunk(new(s*35.8f,y,z),out_);
                }

                // The peep tube on its foot.
                Loft(Alloy,default,Side,Round(outline,true,new Vector3[]{new(-24,150,1),new(20,150,1),new(14,162,3),new(-18,162,3)}),true,new(-1,-4),new(0,-4,1),new(0,4,1),new(-1,4));
                Turned(Alloy,new(0,164,0),Ahead,new(4,-28),new(6.4f,-28,.8f),new(6.4f,24,.8f),new(4,24),new(4,-28));

                // Objective: focus ring, bell and a boot that hides the glass from knocks.
                Turned(Alloy,axis,Ahead,new(34,38),new(39,40,1.4f),new(39,47,1.4f),new(36,48),new(36,72));
                for(int i=0;i<6;i++) { var q=Quaternion.Euler(0,0,60*i+30); Loft(Rubber,axis+q*new Vector3(0,39.2f,43.5f),q*Quaternion.Euler(-90,0,0),Circle(12),false,new(1.8f,-1),new(1.8f,.05f),new(0,.05f)); }
                Knurl(Rubber,axis,Ahead,26,42.4f,1.8f,new(-3,49),new(-.8f,49,.6f),new(0,51,1),new(0,64,1),new(-.8f,66,.6f),new(-3,66));
                Turned(AmberSeal,axis,Ahead,new(36,67),new(41,67,.7f),new(41,69.6f,.7f),new(36,69.6f));
                Turned(Pale,axis,Ahead,new(36,70.6f),new(41,70.6f,1),new(44.5f,82,7),new(44.5f,94));
                Turned(Rubber,axis,Ahead,new(44,87),new(47.6f,87.6f,1.4f),new(48.6f,97,4),new(48.6f,105,3),new(45,108.6f,2),new(39.5f,108.6f,1.4f),new(37,101,1),new(36.5f,95));
                Turned(Alloy,axis,Ahead,new(37.4f,96),new(37.4f,99.6f,.4f),new(33.2f,99.6f,.8f),new(32,94));
                // Two slots for the key that turns the ring out.
                for(int s=-1;s<=1;s+=2) Body(Rubber,axis+new Vector3(s*35.2f,0,99.3f),2.8f,3.4f,1,.5f,.2f);
                Dome(axis,Ahead,33.4f,94.4f,4.4f);

                // Eyepiece, seen by its owner all day.
                Turned(Alloy,axis,Back,new(33,42),new(33,49,2),new(29,53,2),new(27,54),new(27,74));
                Knurl(Rubber,axis,Back,18,31,1.7f,new(-3,55),new(-.6f,55,.6f),new(0,57,1),new(0,64,1),new(-.6f,66,.6f),new(-3,66));
                Turned(AmberSeal,axis,Back,new(27,67),new(29.4f,67,.6f),new(29.4f,69,.6f),new(27,69));
                Turned(Rubber,axis,Back,new(26,70),new(30,70.6f,1.4f),new(30,75,1.6f),new(27.4f,78,1.2f),new(31.4f,81,1.8f),new(28.6f,84.5f,1.2f),new(32.6f,88,2),new(36,103,4),new(34.6f,107,1.6f),new(31.4f,106,1.4f),new(26.4f,95,2),new(25,90));
                Turned(Alloy,axis,Back,new(26.6f,91),new(26.6f,94,.5f),new(21.6f,94,.8f),new(20,89));
                Dome(axis,Back,21.4f,89.4f,3.4f);
            }

            // Finds what lives and names what it sees. After thermal cameras on a pistol grip and
            // the turning laser eyes of survey robots: the eye on top looks all round, the lens
            // in front looks where the hand points, the flat aerial beside it hears through grass.
            void Receiver()
            {
                var c=new Vector3(0,124,0);
                static Vector3[] Box(float w,float h,float r) => new Vector3[]{new(-w,-h,r),new(w,-h,r),new(w,h,r),new(-w,h,r)};
                Battery();
                Trigger(false);
                Neck(7,74);

                // Back and front shell on a gasket.
                Loft(Pale,c,Ahead,Round(outline,true,Box(98,57,16)),true,new(-10,-27),new(-2,-27,2),new(0,-23,3),new(0,4,.8f),new(-3,4));
                Loft(Rubber,c,Ahead,Round(outline,true,Box(98,57,16)),true,new(-2.2f,3),new(-2.2f,7.4f));
                Loft(Pale,c,Ahead,Round(outline,true,Box(98,57,16)),true,new(-3,6.4f),new(0,6.4f,.8f),new(0,20,9),new(-13,34,8),new(-15.8f,34));
                foreach(var (x,y) in new[]{(-70f,-33f),(70f,-33f),(70f,33f),(-70f,33f)}) Sunk(c+new Vector3(x,y,33.8f),Ahead);

                // Boots on the corners reach past the glass on both sides.
                for(int s=-1;s<=1;s+=2)
                for(int h=-1;h<=1;h+=2)
                {
                    var boot=new Vector3[]{new(105,24,3),new(105,64,17),new(66,64,3),new(66,54.6f,3),new(95.6f,54.6f,9),new(95.6f,24,3)};
                    for(int i=0;i<boot.Length;i++) boot[i]=Vector3.Scale(boot[i],new(s,h,1));
                    if(s*h<0) System.Array.Reverse(boot);
                    Loft(Rubber,c,Ahead,Round(outline,true,boot),true,new(-2.4f,-39),new(0,-39,2.4f),new(0,23,2.4f),new(-2.4f,23));
                    // A screw through each into the shell.
                    Screw(c+new Vector3(s*105,h*36,-8),Quaternion.Euler(0,s*90,0),6.5f);
                }

                // The glass lies under the edge of its frame.
                Loft(Alloy,c,Back,Round(outline,true,Box(88.6f,47,7)),true,new(4.8f,25),new(4.8f,34,2),new(3,36.6f,1),new(1.4f,36.6f,.6f),new(0,33.2f));
                Loft(Glass,c,Back,Round(outline,true,Box(88.6f,47,7)),true,new(.6f,30),new(.6f,33.7f));

                // The eye that looks all round, a window between two castings.
                var eye=new Vector3(0,180,4);
                Turned(Alloy,eye,Vertical,new(33,-2),new(33,3,1.4f),new(29,5,1),new(27.6f,5));
                Turned(Lens,eye,Vertical,new(27.4f,4),new(27.4f,14));
                Turned(Alloy,eye,Vertical,new(27.4f,13.4f),new(29.6f,13.4f,.6f),new(29.6f,17,2),new(24,20,3),new(17,20,.8f),new(16,18.6f,.6f),new(0,18.6f));
                for(int i=0;i<3;i++) Screw(eye+Quaternion.Euler(0,120*i,0)*new Vector3(0,20,20.6f),Vertical,4.6f);

                // The lens that names what it is held at.
                var look=c+new Vector3(0,2,0);
                Turned(Alloy,look,Ahead,new(33,33),new(33,37.4f,1.4f),new(25,38.4f,1.6f),new(25,50));
                for(int i=0;i<4;i++) Screw(look+Quaternion.Euler(0,0,90*i+45)*new Vector3(0,28.8f,37.4f),Ahead,5.4f);
                Turned(AmberSeal,look,Ahead,new(25,42),new(26.2f,42,.6f),new(26.2f,44.6f,.6f),new(25,44.6f));
                Turned(Rubber,look,Ahead,new(24,46),new(28,46.6f,1.4f),new(28.6f,60,2.6f),new(23.6f,60,1.4f),new(21,52,1),new(21,49));
                Turned(Alloy,look,Ahead,new(21.4f,50),new(21.4f,52.6f,.4f),new(17.6f,52.6f,.6f),new(16.6f,49));
                Dome(look,Ahead,17.6f,49.4f,2.4f);

                // The radio cools in fins on one side, its aerial lies under a cover on the other.
                Loft(Alloy,c+new Vector3(-56,0,0),Ahead,Round(outline,true,Box(17,23,3)),true,new(0,33),new(0,35.6f,.8f),new(-1,35.6f));
                for(int i=0;i<6;i++) Loft(Alloy,c+new Vector3(-56,0,0),Side,Round(outline,true,new Vector3[]{new(34,-21,1),new(43,-18,3),new(43,18,3),new(34,21,1)}),true,new(-.6f,-13.9f+5.4f*i),new(0,-13.9f+5.4f*i,.6f),new(0,-11.7f+5.4f*i,.6f),new(-.6f,-11.7f+5.4f*i));
                Loft(Rubber,c+new Vector3(56,0,0),Ahead,Round(outline,true,Box(17,23,5)),true,new(0,33),new(0,36.6f,1.4f),new(-3,38.6f,2),new(-6,38.6f));
                for(int s=-1;s<=1;s+=2) for(int h=-1;h<=1;h+=2) Screw(c+new Vector3(56+s*12.2f,h*18.2f,38.4f),Ahead,4.4f);
            }

            // A can of foam under a pump. After the pistol guns of window fitters, flow screw
            // behind and a nozzle that is thrown away when it clogs, and battery sprayers that
            // carry their cup in a frame.
            void Sprayer()
            {
                Battery();
                Trigger(false);
                Neck(8,68);

                // The can stands in a cup, its neck is drawn into the pump.
                Turned(Alloy,default,Vertical,new(20,62),new(36,63.4f,3),new(45,69,4),new(45,79,1.2f),new(42,79));
                Turned(Pale,default,Vertical,new(42.4f,76),new(42.4f,149));
                Turned(AmberSeal,default,Vertical,new(42,80),new(43.6f,80,.6f),new(43.6f,83.4f,.6f),new(42,83.4f));
                Turned(Steel,default,Vertical,new(42,148),new(43.8f,148,.9f),new(43.8f,151.4f,.9f),new(41.6f,151.8f));
                Turned(Pale,default,Vertical,new(42,150),new(41.6f,152.4f,1),new(35,162,12),new(25,166,4),new(22,168));
                Knurl(Alloy,default,Vertical,16,26,1.6f,new(-3,163),new(0,164,.8f),new(0,170,.8f),new(-2,171));

                // One casting from the cup to the pump. It carries the push of the nozzle.
                Loft(Alloy,default,Side,Round(outline,true,new Vector3[]{new(28,64,2),new(46,64,8),new(56,78,14),new(56,160,14),new(48,175,4),new(30,175,2),new(30,170,2),new(46,154,14),new(46,82,12),new(38,72,6),new(28,72,2)}),true,
                    new(-1.6f,-8),new(0,-8,1.6f),new(0,8,1.6f),new(-1.6f,8));
                for(int s=-1;s<=1;s+=2)
                {
                    // Milled lighter on both sides.
                    Loft(Rubber,default,Quaternion.Euler(0,s*90,0),Round(outline,true,new Vector3[]{new(-s*51-2.2f,88,2.2f),new(-s*51+2.2f,88,2.2f),new(-s*51+2.2f,148,2.2f),new(-s*51-2.2f,148,2.2f)}),true,new(0,7),new(0,8.15f));
                    foreach(var (z,y) in new[]{(50f,79f),(50f,158f)}) Screw(new(s*8,y,z),Quaternion.Euler(0,s*90,0),6);
                }

                // The pump in its two shells.
                Shells(new Vector3[]{new(-28,169,11),new(48,169,11),new(48,194,10),new(36,204,10),new(-28,204,14)},18,5);
                for(int s=-1;s<=1;s+=2) foreach(var (z,y) in new[]{(-17f,193f),(37f,194f),(37f,179f)}) Sunk(new(s*17.8f,y,z),Quaternion.Euler(0,s*90,0));
                // The motor sheds its heat through the back of the pump.
                for(int i=0;i<5;i++) Body(Rubber,new(0,204,-8+i*8),20,1.2f,3.6f,.5f,.4f);

                // How much runs, set by a screw at the back.
                Turned(Steel,new(0,188,0),Back,new(5,26),new(5,33));
                Knurl(Rubber,new(0,188,0),Back,10,10.6f,1.5f,new(-2.5f,31),new(0,32.4f,1),new(0,42,1.4f),new(-2.5f,43.4f));
                Turned(AmberSeal,new(0,188,0),Back,new(6,43),new(6,44.2f,.5f),new(0,44.2f));

                // Air from the blower in the cup drives the foam out.
                var low=new Vector3(-43,74,-10); var high=new Vector3(-17,184,-4);
                var left=Quaternion.Euler(0,-90,0);
                Bent(Rubber,4.6f,20,low,low+Vector3.right*-9,new(-52,124,-14),new(-50,184,-6),high+Vector3.right*-6);
                foreach(var at in new[]{low,high})
                {
                    Loft(Steel,at,left,Circle(6),false,new(7.4f,-1),new(7.4f,4,.8f),new(5,4));
                    Turned(Steel,at,left,new(5,3),new(6.2f,4,.5f),new(6.2f,8.6f,.6f),new(4,8.6f));
                }

                // The barrel leaves by a gland nut. Its sleeve is for the second hand.
                var axis=new Vector3(0,184,0);
                Turned(Alloy,axis,Ahead,new(15,46),new(15,49.4f,1),new(11,50));
                Loft(Steel,axis,Ahead,Circle(6),false,new(12,49),new(14.6f,49,.6f),new(14.6f,57,1.4f),new(9,58.4f));
                Turned(Steel,axis,Ahead,new(9.4f,56),new(9.4f,112));
                var sleeve=new System.Collections.Generic.List<Vector3>{new(9,63),new(14,63.4f,1.2f)};
                for(int i=0;i<6;i++) { float z=67+i*5.6f; sleeve.AddRange(new Vector3[]{new(14,z,.8f),new(12.4f,z+.8f,.6f),new(12.4f,z+2.2f,.6f),new(14,z+3,.8f)}); }
                sleeve.AddRange(new Vector3[]{new(14,103,1.6f),new(9,103.6f)});
                Turned(Rubber,axis,Ahead,sleeve.ToArray());

                // The nozzle: a collar that locks it, a cone, and a soft tip with a real mouth.
                Knurl(AmberSeal,axis,Ahead,12,14.4f,1.4f,new(-3,107),new(0,108,.8f),new(0,115,.8f),new(-3,116));
                Turned(Alloy,axis,Ahead,new(12.4f,114),new(12.4f,120,1),new(8.6f,134,3),new(8.6f,152));
                Turned(Steel,axis,Ahead,new(8.4f,141),new(10,141.4f,.6f),new(10,145,.6f),new(8.4f,145.4f));
                Turned(Rubber,axis,Ahead,new(8,150),new(10.6f,150.6f,1.2f),new(10.6f,159,2),new(9,174,2.4f),new(7.6f,176,1),new(6,176,.8f),new(4.6f,170,1),new(4.6f,156),new(0,156));

                // The window that shows how full it is.
                static Vector3[] Plan(float w,float h,float r) => new Vector3[]{new(-w,-h,r),new(w,-h,r),new(w,h,r),new(-w,h,r)};
                var level=new Vector3(0,118,0);
                Loft(Alloy,level,Back,Round(outline,true,Plan(12,33,4)),true,new(0,38),new(0,45,1.4f),new(-2,45));
                Loft(Alloy,level,Back,Round(outline,true,Plan(6.2f,25.4f,3)),true,new(3,44),new(3,48,1.2f),new(2,49.8f,.6f),new(1,49.8f,.5f),new(0,47.4f));
                Loft(Glass,level,Back,Round(outline,true,Plan(6.2f,25.4f,3)),true,new(.4f,46),new(.4f,48.2f));
                for(int s=-1;s<=1;s+=2) for(int h=-1;h<=1;h+=2) Screw(level+new Vector3(s*8.2f,h*29.6f,-45),Back,3.8f);
            }
        }
    }
}
