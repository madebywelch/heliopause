using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What a pilot carries rather than works with, built like the Builder in
    // ToolCasting.cs. Millimetres in the frame of the grip, Z ahead and Y up.
    public sealed partial class HeldTools
    {
        // On the ground and in a bed the box wears the finishes of a case. Their
        // first five are in the same order as those of the tools.
        internal static FreightCasting DrawCrate() { var c=new Casting(); c.OreCrate(); return c; }

        // The refill as the socket swallows it, outlet first along Z, and the open head
        // of the glass it goes through, which is painted like the ship.
        internal static FreightCasting DrawCharge() { var c=new Casting(); c.Charge(default,Quaternion.identity); return c; }
        internal static FreightCasting DrawFoamHead(Vector3 at) { var c=new Casting(); c.FoamHead(at); return c; }

        const int LampIndicator=14;

        sealed partial class Casting
        {
            // Lights the way. After cordless work lights and the hand lamps of railway men:
            // seven lenses on a finned head that carries off their heat, set back behind a
            // rubber lip, and a hook on top to hang it by.
            void Lantern()
            {
                var axis=new Vector3(0,118,0);
                Battery();
                Trigger(false);
                Neck(4,82);
                Shells(new Vector3[]{new(-46,99,12),new(-30,82,16),new(36,82,8),new(36,154,8),new(-30,154,16),new(-46,139,12)},35,8);
                for(int s=-1;s<=1;s+=2)
                {
                    var out_=Quaternion.Euler(0,s*90,0);
                    // It lies on these when it is put down.
                    Loft(Rubber,new Vector3(s*34.6f,118,-5),out_,Rect(38,38,8),true,new(0,-1),new(0,3,1.4f),new(-3,3));
                    for(int i=-2;i<=2;i++) Body(Rubber,new(s*37.6f,118+i*7,-5),2.2f,3.2f,28,1,.8f);
                    foreach(var (z,y) in new[]{(-31f,96f),(25f,93f),(25f,143f),(-31f,140f)}) Sunk(new(s*34.8f,y,z),out_);
                }

                // The head, turned from one piece: flange, fins, bell.
                var head=new List<Vector3>{new(30,34),new(45,34,1.4f),new(45,40,1),new(37,41,.8f)};
                for(int i=0;i<5;i++) { float z=44+i*5.6f; head.AddRange(new Vector3[]{new(37,z,.7f),new(45,z+.5f,.7f),new(45,z+2.6f,.7f),new(37,z+3.1f,.7f)}); }
                head.AddRange(new Vector3[]{new(37,71),new(47.5f,74,3),new(47.5f,86)});
                Turned(Alloy,axis,Ahead,head.ToArray());
                Turned(AmberSeal,axis,Ahead,new(46,80),new(48.6f,80,.6f),new(48.6f,83,.6f),new(46,83));
                Turned(Rubber,axis,Ahead,new(46,85),new(51,85.6f,1.4f),new(52,95,3),new(52,103,2.6f),new(46,105,1.6f),new(43,99,1),new(42.5f,92));
                for(int i=0;i<4;i++) Screw(axis+Quaternion.Euler(0,0,90*i+45)*new Vector3(0,41,34.2f),Back,5.4f);

                // Seven lenses in their plate.
                Turned(Alloy,axis,Ahead,new(43.4f,90),new(43.4f,94,.6f),new(39,94,.8f),new(37.6f,91.4f,.6f),new(0,91.4f));
                for(int i=0;i<7;i++)
                {
                    var at=i==0?axis:axis+Quaternion.Euler(0,0,60*i)*new Vector3(0,24.6f,0);
                    Turned(Steel,at,Ahead,new(12,91),new(12,93.4f,.7f),new(10.4f,93.4f,.5f),new(10.2f,92));
                    Turned(Shine,at,Ahead,new(10.4f,92),new(9,94.4f,3),new(5,95.6f,3),new(0,95.8f));
                }

                // The driver board sits behind this cover. A light pipe through it tells the
                // one who holds the lamp that it burns.
                Loft(Rubber,axis,Back,Rect(50,40,7),true,new(-1.4f,44),new(-1.4f,47.2f));
                Loft(Alloy,axis,Back,Rect(50,40,7),true,new(0,46.6f),new(0,50,1.4f),new(-2.4f,50));
                for(int s=-1;s<=1;s+=2) for(int h=-1;h<=1;h+=2) Screw(axis+new Vector3(s*19.6f,h*14.6f,-50),Back,5);
                Loft(Rubber,axis+Vector3.up*4,Back,Rect(20,6,3),true,new(0,49),new(0,50.7f,.5f));
                Loft(LampIndicator,axis+Vector3.up*4,Back,Rect(15,2,1),true,new(0,50),new(0,51,.4f));

                // The hook, folded down on the shell.
                for(int s=-1;s<=1;s+=2) Loft(Alloy,default,Side,Round(outline,true,new Vector3[]{new(-30,152,1),new(-10,152,1),new(-13,163,5),new(-27,163,5)}),true,
                    new(-1,s*15-3),new(0,s*15-3,1),new(0,s*15+3,1),new(-1,s*15+3));
                Ring(Steel,new(0,158.6f,-20),Quaternion.Euler(0,90,0),2.6f,-20,20,.8f);
                Bent(Steel,2.4f,9,new(-9.4f,158.6f,-20),new(-9.4f,158.6f,26),new(9.4f,158.6f,26),new(9.4f,158.6f,-20));
                Loft(Rubber,new(0,153.4f,20),Vertical,Rect(26,8,2),true,new(0,0),new(0,3.4f,1));
            }

            // One more suit of air. After the pony bottles of divers and the escape sets of
            // ship crews: a boot under the bottle, a cage round the valve, a handwheel, and
            // a gauge that hangs on two clamps with its line up to the valve.
            void Flask()
            {
                Turned(Alloy,default,Vertical,new(20,61.6f),new(33,63,3),new(38,69,3),new(38,74));
                Turned(Rubber,default,Vertical,new(34,67),new(41,68,3),new(43.6f,73,3),new(43.6f,88,1.6f),new(39,89.4f));
                for(int i=0;i<8;i++) Body(Rubber,Quaternion.Euler(0,45*i+22.5f,0)*new Vector3(0,79,43),9,11,2.6f,1.6f,1,Quaternion.Euler(0,45*i+22.5f,0));

                // The bottle is spun shut at the shoulder. Blue there is oxygen.
                Turned(Pale,default,Vertical,new(39.8f,84),new(39.8f,176));
                Turned(Blue,default,Vertical,new(39.8f,174),new(39.8f,186,14),new(32,196,14),new(19,201,5),new(17,204));
                Turned(Steel,default,Vertical,new(39.4f,173),new(40.7f,173.2f,.5f),new(40.7f,175.4f,.5f),new(39.4f,175.6f));

                // Neck ring, and the valve screwed into it.
                Knurl(Alloy,default,Vertical,16,21,1.6f,new(-.5f,199.4f),new(0,200,.4f),new(0,207,.4f),new(-.5f,207.6f));
                Turned(Steel,default,Vertical,new(14,205),new(14,211,1),new(11.6f,212),new(11.6f,228,2),new(8,230));
                Loft(Steel,default,Vertical,Circle(6),false,new(10,207.6f),new(15.4f,207.6f,.6f),new(15.4f,213.4f,1),new(10,213.4f));
                // The coupling that the suit draws from, under its cap ring.
                Turned(Steel,default,Vertical,new(8,228),new(12.6f,229,1),new(12.6f,234,1),new(10.4f,235),new(10.4f,243,.8f),new(7,243,.6f),new(6.6f,237),new(0,237));
                Turned(AmberSeal,default,Vertical,new(10,236),new(11.8f,236,.5f),new(11.8f,239,.5f),new(10,239));

                // The handwheel on its spindle, a relief plug across from it.
                var right=Quaternion.Euler(0,90,0);
                Ring(Steel,new(0,220,0),right,5,10,18,.6f);
                Knurl(AmberSeal,new(0,220,0),right,9,12.4f,1.8f,new(-.5f,16.4f),new(0,17,.4f),new(0,25.4f,.4f),new(-.5f,26));
                Loft(Steel,new(23,220,0),right,Circle(6),false,new(4.4f,2),new(4.4f,5,.6f),new(0,5));
                Loft(Steel,new(0,220,0),Quaternion.Euler(0,-90,0),Circle(6),false,new(7,10),new(7,17,.8f),new(4,17),new(3,15.6f),new(0,15.6f));

                // The cage: a clamp on the shoulder, four posts and a rolled ring.
                Turned(Alloy,default,Vertical,new(33,189),new(37.4f,189,1),new(37.4f,196,1.4f),new(30,199,1),new(28,197));
                for(int i=0;i<4;i++)
                {
                    var foot=Quaternion.Euler(0,90*i+45,0)*Vector3.forward*32.4f;
                    Ring(Steel,foot,Vertical,3,192,240,.6f);
                    Loft(Steel,foot,Vertical,Circle(6),false,new(5,196),new(5,201,.7f),new(3,201));
                }
                Turned(Alloy,default,Vertical,new(28,240),new(29,236,2),new(35.6f,236,2.6f),new(36.4f,246,3),new(29,247,2.6f),new(28,240));

                // Two clamps hold the gauge.
                foreach(float y in new[]{115f,163})
                {
                    Turned(Steel,default,Vertical,new(39.4f,y-3.6f),new(40.8f,y-3.6f,.4f),new(40.8f,y+3.6f,.4f),new(39.4f,y+3.6f));
                    Body(Steel,new(0,y,41.4f),13,8,5,1.6f,.8f);
                    Loft(Steel,new(6,y,41.4f),right,Circle(6),false,new(2.6f,0),new(2.6f,4.4f,.5f),new(0,4.4f));
                }
                Vector3 dial=new(0,138.5f,0);
                Loft(Alloy,dial,Back,Rect(43,56,8),true,new(-1,34),new(0,35,1),new(0,42,2),new(-2,45.6f,.7f),new(-3.4f,45.6f,.5f),new(-4,43.6f));
                Loft(Glass,dial,Back,Rect(43,56,8),true,new(-3.8f,42),new(-3.8f,44.8f));
                // Its line, steel at both ends.
                Bent(Rubber,2.6f,12,new(-13,166,-39),new(-13,186,-43),new(-12,214,-26),new(-4,218,-8));
                Turned(Steel,new(-13,164,-38.8f),Vertical,new(3,1),new(4.6f,2,.5f),new(4.6f,8,.6f),new(2.6f,9));
                Ring(Steel,new(0,218,0),Quaternion.LookRotation(new(-8,-4,-18)),4.4f,8,17,.8f);
            }

            // A shelter, folded. After the flat packed huts of relief camps, foam between two
            // skins in an edge channel: six panels on hinges, strapped to a carrier plate. The
            // locks in the corners are the ones the Builder turns. The bracket keeps the
            // fingers clear of the panels.
            void Bundle()
            {
                const float mid=-16, first=61, pitch=10.3f;
                for(int i=0;i<6;i++)
                {
                    var at=new Vector3(0,mid,first+i*pitch);
                    Loft(Alloy,at,Ahead,Rect(164,164,7),false,new(-3,.6f),new(0,.6f,1),new(0,9.2f,1),new(-3,9.2f));
                    Loft(Laminate,at,Ahead,Rect(164,164,7),true,new(-2.6f,.2f),new(-2.6f,9.6f));
                    if(i==5) break;
                    // They fold like a screen, so the hinges change sides.
                    float s=i%2==0?1:-1;
                    for(int h=-1;h<=1;h+=2)
                    {
                        var pin=at+new Vector3(s*81.6f,h*46,pitch-.4f);
                        for(int k=-1;k<=1;k++) Ring(Steel,pin,Vertical,3.2f,k*10-4.6f,k*10+4.6f,.6f);
                    }
                }
                for(int s=-1;s<=1;s+=2) for(int h=-1;h<=1;h+=2)
                {
                    var at=new Vector3(s*70,mid+h*70,first+5*pitch+9.6f);
                    Turned(Steel,at,Ahead,new(7.6f,-1),new(7.6f,1.2f,.6f),new(5.6f,1.2f,.4f),new(5.2f,.2f));
                    Turned(Rubber,at,Ahead,new(5.6f,.3f),new(0,.3f));
                }

                // Carrier plate with a rolled edge, and the bracket screwed to it.
                Loft(Alloy,new(0,mid,0),Ahead,Rect(136,150,14),true,new(-7,57),new(-4,54.6f,1.6f),new(0,54.6f,2),new(0,61));
                for(int h=-1;h<=1;h+=2)
                {
                    var arm=new Vector3[]{new(-20,59.4f,3),new(57,59.4f,2),new(57,75,2),new(49,75,5),new(38,71,8),new(-12,71,9),new(-20,67,5)};
                    if(h<0) { for(int i=0;i<arm.Length;i++) arm[i].y=-arm[i].y; System.Array.Reverse(arm); }
                    Loft(Alloy,default,Side,Round(outline,true,arm),true,new(-1.6f,-11),new(0,-11,1.6f),new(0,11,1.6f),new(-1.6f,11));
                    // Bolted right through the handle.
                    Screw(new(0,h*71,0),h>0?Vertical:Quaternion.Euler(90,0,0),9);
                    if(h<0) Loft(Alloy,new(0,-68,0),Back,Rect(48,16,5),true,new(0,-58),new(0,-51.6f,1.4f),new(-1.4f,-51.6f));
                    else Loft(Alloy,new(0,54,0),Back,Rect(48,14,5),true,new(0,-58),new(0,-52.6f,1.4f),new(-1.4f,-52.6f));
                }
                for(int s=-1;s<=1;s+=2)
                {
                    Screw(new(s*17,-68,51.6f),Back,7);
                    Screw(new(s*17,54,52.6f),Back,7);
                    // Webbing round the lot, drawn tight in a cam buckle.
                    float x=s*40;
                    Loft(AmberSeal,new(x,0,0),Side,Round(outline,true,new Vector3[]{new(54.2f,-98.4f,4),new(122.4f,-98.4f,4),new(122.4f,66.4f,4),new(54.2f,66.4f,4)}),false,
                        new(-.4f,-9),new(1.5f,-9,.5f),new(1.5f,9,.5f),new(-.4f,9));
                    var buckle=new Vector3(x,-44,51.6f);
                    for(int k=-1;k<=1;k+=2) Body(Steel,buckle+new Vector3(k*11.4f,0,0),2.6f,25,7,1.2f,.7f);
                    for(int k=-1;k<=1;k++) Ring(Steel,buckle+new Vector3(0,k*9.6f,-1),Quaternion.Euler(0,90,0),1.8f,-11.4f,11.4f,.4f);
                    Loft(Alloy,buckle+new Vector3(0,-1,-3),Back*Quaternion.Euler(-8,0,0),Rect(19,20,3),true,new(-1,-1),new(0,-1,.6f),new(0,1.8f,.8f),new(-1,1.8f));
                    Body(AmberSeal,buckle+new Vector3(0,-26,.6f),18,34,1.6f,.8f,.5f,Quaternion.Euler(-3,0,0));
                }
            }

            // Twenty litres of oil. After the pressed steel jerry can: two half shells welded
            // in a sunk seam, a cross in each flank so that it does not bulge, thin enough to
            // hang beside the leg. On top sits the head of a drum pump. Here X is the front,
            // and the origin is the middle of the bar. OilCan.cs knows where the readout, the
            // port, the filler and the strainer are.
            void Canister()
            {
                var along=Quaternion.Euler(0,90,0);
                var tank=new Vector3(0,-272,0);
                Loft(Alloy,tank,Ahead,Rect(330,400,46),false,new(-7,-5),new(-1.6f,-2,1.4f),new(-1.6f,2,1.4f),new(-7,5));
                for(int s=-1;s<=1;s+=2)
                {
                    var out_=s>0?Ahead:Back;
                    Loft(Pale,tank,out_,Rect(330,400,46),true,new(-7,.5f),new(-7,4,1.5f),new(0,7,3),new(0,80,20),new(-27,80,4),new(-32,75,4),new(-36,75));
                    foreach(int lean in new[]{-52,52}) Loft(Pale,tank,out_*Quaternion.Euler(0,0,lean),Rect(350,30,14),true,new(3,74),new(-1,80,3),new(-6,80));
                    // It lies on this, and it keeps the steel off the leg.
                    Turned(Pale,tank,out_,new(52,74),new(47,80.6f,4),new(38,80.6f));
                    Turned(AmberSeal,tank,out_,new(40,79),new(40,83,1.4f),new(33,83));
                    Turned(Rubber,tank,out_,new(34,80),new(34,86.5f,2.4f),new(23,86.5f,1.4f),new(21,83.4f,1),new(0,83.4f));
                    // Shoes round the lower corners.
                    var shoe=new Vector3[]{new(70,-476.4f,2.4f),new(169.4f,-476.4f,50),new(169.4f,-404,2.4f),new(163.6f,-404,2.4f),new(163.6f,-470.6f,44),new(70,-470.6f,2.4f)};
                    if(s<0) { for(int i=0;i<shoe.Length;i++) shoe[i].x=-shoe[i].x; System.Array.Reverse(shoe); }
                    Loft(Rubber,default,Ahead,Round(outline,true,shoe),true,new(-1.6f,-58),new(0,-58,1.6f),new(0,58,1.6f),new(-1.6f,58));
                }

                // One carrier for grip and pump, bolted down between the seams.
                Loft(Alloy,new(12,0,0),Vertical,Rect(212,66,10),true,new(0,-80),new(0,-66,2.4f),new(-3,-66));
                for(int s=-1;s<=1;s+=2) foreach(int x in new[]{-44,50}) Screw(new(x,-66,s*24),Vertical,9);
                void Post(float half,params Vector3[] plan) => Loft(Alloy,default,Ahead,Round(outline,true,plan),true,new(-1.8f,-half),new(0,-half,1.8f),new(0,half,1.8f),new(-1.8f,half));
                Post(19,new(-92,-72,2),new(-57,-72,2),new(-57,-68,2),new(-66,-56,10),new(-66,18,8),new(-90,18,12));
                Post(19,new(58,-72,2),new(98,-72,2),new(98,6,6),new(88,18,8),new(66,18,8),new(66,-56,10),new(58,-68,2));
                Ring(Steel,default,along,9,-90,90,1);
                Turned(Steel,default,Quaternion.Euler(0,-90,0),new(13,88),new(13,91.4f,1),new(9,91.4f));
                Screw(new(-91.4f,0,0),Quaternion.Euler(0,-90,0),12);
                for(int s=-1;s<=1;s+=2)
                {
                    var side=s>0?Ahead:Back;
                    foreach(int x in new[]{-78,78}) Screw(new(x,0,s*19),side,8);
                    Body(AmberSeal,new(s*61.4f,0,0),38,37,5,17,1.4f,along);
                }
                Body(Rubber,default,36,34,120,15,4,along);

                // Where it is poured from: a boss drawn out of the tank, a neck, a collar and
                // a sprung flap in the mouth. It opens inward, so nothing slops out on the way.
                var neck=new Vector3(-127,0,0);
                Turned(Pale,neck,Vertical,new(32,-100),new(29,-78,6),new(24,-73.4f,2),new(18,-73.4f));
                Turned(Steel,neck,Vertical,new(19.6f,-76),new(19.6f,-66));
                Knurl(AmberSeal,neck,Vertical,18,27,1.6f,new(-3,-69),new(0,-68,.8f),new(0,-57,1),new(-3.4f,-55.6f));
                Turned(Steel,neck,Vertical,new(22,-57),new(22,-47.4f,1.6f),new(20,-46,1),new(17.4f,-46,1),new(16.6f,-54));
                Turned(Rubber,neck,Vertical,new(17,-52.4f),new(15,-52.4f,1),new(13.6f,-53.6f,.6f),new(0,-53.6f));
                Ring(Steel,neck+new Vector3(-13.4f,-51.6f,0),default,1.8f,-7,7,.4f);

                // The pump: a turned housing, cooled by its ribs, the cover held by six screws.
                var pump=new Vector3(0,-38,0);
                Loft(Alloy,new(123,0,0),Vertical,Rect(50,66,6),true,new(0,-80),new(0,-60,2),new(-3,-60));
                var ribs=new List<Vector3>{new(20,92),new(33,92.6f,3)};
                for(int i=0;i<5;i++) { float x=98+i*7.2f; ribs.AddRange(new Vector3[]{new(33,x,.7f),new(37,x+.6f,.8f),new(37,x+3.2f,.8f),new(33,x+3.8f,.7f)}); }
                ribs.AddRange(new Vector3[]{new(33,136,1),new(37.4f,137,1),new(37.4f,143,1)});
                ribs.Add(new(30,143));
                Turned(Alloy,pump,along,ribs.ToArray());
                Turned(Rubber,pump,along,new(30,142),new(36.4f,142.6f,.4f),new(36.4f,144.2f,.4f),new(30,145));
                Turned(Alloy,pump,along,new(30,144),new(37.4f,144,1),new(37.4f,149,1.4f),new(24,151,1),new(0,151));
                for(int i=0;i<6;i++) Screw(pump+Quaternion.Euler(60*i,0,0)*new Vector3(149.6f,0,31.4f),along,6.4f);

                // The port. A nut holds the end of the hose.
                var port=new Vector3(0,-30,0);
                Loft(Steel,port,along,Circle(6),false,new(16,149),new(19.4f,150,.6f),new(19.4f,157,1),new(14,158.4f));
                Turned(Steel,port,along,new(15.6f,156),new(15.6f,164));
                Knurl(AmberSeal,port,along,14,19.6f,1.5f,new(-2.4f,160.6f),new(0,161.6f,.7f),new(0,172,.7f),new(-2.4f,173));
                Turned(Steel,port,along,new(16.4f,172),new(16.4f,183,1),new(14.2f,183,.4f),new(14.2f,176));
                Ring(Rubber,port,along,14.6f,174,177,.4f);

                // The readout in a yoke on the pump, tilted up to whoever carries it.
                var look=Quaternion.Euler(0,0,-38)*along;
                var face=new Vector3(128,30,0); var into=look*Vector3.forward;
                var off=look*Back;
                Loft(Pale,face,look,Rect(135,86,16),true,new(-2,-2),new(0,-1,1),new(0,22,9),new(-7,27,4),new(-10,27));
                Loft(Rubber,face,off,Rect(139,90,18),true,new(-3,-3),new(0,-2,2),new(0,16,3.4f),new(-5.4f,18.6f,1),new(-7,18.6f,.6f),new(-8,16.6f));
                Loft(Glass,face,off,Rect(123,74,10),true,new(-.2f,15),new(-.2f,18.8f,.5f),new(-1,18.8f));
                for(int s=-1;s<=1;s+=2)
                {
                    foreach(int h in new[]{-1,1}) Sunk(face+into*27+look*new Vector3(s*44,h*23,0),look);
                    var cheek=new Vector3[]{new(108,-52,8),new(140,-52,8),new(153,2,8),new(146,20,8),new(128,22,8)};
                    Loft(Alloy,default,Ahead,Round(outline,true,cheek),true,s>0?new Vector3[]{new(-1.2f,35),new(0,35),new(0,41,1.2f),new(-1.2f,41)}:new Vector3[]{new(-1.2f,-41),new(0,-41,1.2f),new(0,-35),new(-1.2f,-35)});
                    Screw(new(124,-38,s*41),s>0?Ahead:Back,10);
                }

                // Where the strainer rides: its weight on a ledge, a spring clip round it.
                Loft(Alloy,default,along,Round(outline,true,new Vector3[]{new(-37,-276,6),new(37,-276,6),new(37,-206,6),new(-37,-206,6)}),true,new(0,160),new(0,166,1),new(-1,166));
                for(int s=-1;s<=1;s+=2) foreach(int y in new[]{-216,-266}) Screw(new(166,y,s*30),along,6);
                var clip=new List<Vector3>();
                for(int i=0;i<=16;i++) { float a=(52+i*16f)*Deg2Rad; clip.Add(new(196+34.4f*Cos(a),34.4f*Sin(a),i%16==0?1:30)); }
                for(int i=16;i>=0;i--) { float a=(52+i*16f)*Deg2Rad; clip.Add(new(196+31*Cos(a),31*Sin(a),i%16==0?1:30)); }
                Loft(Steel,default,Vertical,Round(outline,true,clip.ToArray()),true,new(-.4f,-240),new(0,-240,.4f),new(0,-226,.4f),new(-.4f,-226));
                Loft(Rubber,new(188,0,0),Vertical,Rect(48,46,8),true,new(-1,-270),new(0,-270,1),new(0,-263,1.6f),new(-2,-263));
            }

            // Foam for one can, pressed solid. After the cartridges that soda makers and
            // anchor guns take: a drawn sleeve with rolled beads, crimped shut at the foot,
            // and a valve at the other end that the socket pushes open. As blue as the foam, 38 mm wide,
            // the glass of the socket is 40.
            internal void Charge(Vector3 at,Quaternion q)
            {
                Turned(Steel,at,q,new(0,-34.6f),new(14.4f,-34.6f,1),new(15.6f,-37,1),new(18.9f,-37,1.2f),new(18.9f,-32.4f,1),new(17.6f,-31.4f));
                var sleeve=new List<Vector3>{new(18.3f,-33)};
                foreach(float z in new[]{-25f,-18.5f,3.5f,10}) sleeve.AddRange(new Vector3[]{new(18.3f,z,.7f),new(17.1f,z+1,.7f),new(17.1f,z+2,.7f),new(18.3f,z+3,.7f)});
                sleeve.AddRange(new Vector3[]{new(18.3f,28,4),new(14.6f,32,2),new(13,32)});
                Turned(FoamBlue,at,q,sleeve.ToArray());
                // The seal that wipes the glass.
                Turned(AmberSeal,at,q,new(18,18),new(19,18.6f,.7f),new(19,23.4f,.7f),new(18,24));
                Turned(Alloy,at,q,new(14,31),new(14,33.4f,.7f),new(9.4f,33.8f,.8f),new(9.4f,37.4f,.7f),new(6.6f,37.4f,.5f),new(6.2f,35));
                Turned(Rubber,at,q,new(9,34.6f),new(10.4f,34.8f,.5f),new(10.4f,36.2f,.5f),new(9,36.4f));
                Turned(Steel,at,q,new(6.4f,35),new(3,35,.4f),new(2.4f,36.6f,.4f),new(0,36.6f));
            }

            // The refill in a cup on the handle, held by three springs until the socket has it.
            void Refill()
            {
                Turned(Alloy,default,Vertical,new(18,61.6f),new(25,62.8f,2),new(27,68,3),new(27,87,1.6f),new(20,87,.8f),new(19.4f,82));
                Knurl(AmberSeal,default,Vertical,14,28.4f,1.6f,new(-2.4f,69),new(0,70,.7f),new(0,79,.7f),new(-2.4f,80));
                for(int i=0;i<3;i++)
                {
                    var turn=Quaternion.Euler(0,120*i,0);
                    Loft(Steel,default,turn*Side,Round(outline,true,new Vector3[]{new(19.6f,80,.3f),new(21.4f,80,.3f),new(21.4f,99,1),new(23.4f,106,.6f),new(21.8f,106.4f,.4f),new(19.6f,99.4f,1)}),true,
                        new(-.3f,-4.5f),new(0,-4.5f,.3f),new(0,4.5f,.3f),new(-.3f,4.5f));
                }
                Charge(new(0,120,0),Vertical);
            }

            // The upper end of the glass on the wall, open for a refill.
            internal void FoamHead(Vector3 at)
            {
                Turned(Alloy,at,Vertical,new(20.2f,150),new(26,150,2),new(26,170,2.4f),new(23.4f,170,1),new(20.2f,166,.6f),new(20.2f,150));
                Turned(Steel,at,Vertical,new(20.4f,147),new(23.5f,147,.8f),new(23.5f,151,.8f),new(20.4f,151));
            }

            // A corner that wraps two walls, one of four. Drawn for the right and the far one.
            void Wrap(int mat,int s,int k,float from,float to,float bevel,params Vector3[] plan)
            {
                for(int i=0;i<plan.Length;i++) plan[i]=Vector3.Scale(plan[i],new(s,k,1));
                if(s*k<0) System.Array.Reverse(plan);
                Loft(mat,default,Vertical,Round(outline,true,plan),true,new(-bevel,from),new(0,from,bevel),new(0,to,bevel),new(-bevel,to));
            }

            // The same feet, corners and grip as a case, so that every bed, stack and crane
            // takes it. After the pressed steel stacking bins of workshops: ribs drawn out of
            // the sheet, a rolled rim, folded angles in the corners, shoes where it is set down
            // hard. The orange line is as high as the ore may lie.
            internal void OreCrate()
            {
                var across=Quaternion.Euler(0,90,0);
                Body(Alloy,new(0,-160,0),418,226,10,12,3,Vertical);
                // Ribs in the floor keep the lumps off the water, which runs out between them.
                for(int i=-2;i<=2;i++) Loft(Alloy,new(i*70,-156,0),Vertical,Rect(26,196,12),true,new(0,0),new(-5,6,3),new(-8,6));
                for(int i=0;i<4;i++) Loft(Rubber,new((i-1.5f)*70,-155,i%2==0?60:-60),Vertical,Circle(12),false,new(7,-1),new(7,.3f),new(0,.3f));
                for(int s=-1;s<=1;s+=2)
                {
                    var ahead=s>0?Ahead:Back;
                    var out_=Quaternion.Euler(0,s*90,0);
                    Body(Pale,new(0,-40,114*s),418,234,8,8,2);
                    Body(Pale,new(211*s,-40,0),222,234,8,8,2,across);
                    foreach(int x in new[]{-120,-48,48,120}) Loft(Pale,new(x,-50,117.4f*s),ahead,Rect(40,176,16),true,new(0,0),new(-1,.6f,1),new(-7,5.6f,3),new(-9,5.6f));
                    foreach(int z in new[]{-27,27}) Loft(Pale,new(214.4f*s,-50,z),out_,Rect(34,176,14),true,new(0,0),new(-1,.6f,1),new(-7,5.6f,3),new(-9,5.6f));
                    Loft(AmberSeal,new(0,56,117.4f*s),ahead,Rect(312,6,2),true,new(0,0),new(0,1.4f,.5f));
                    // A rail for the feet of the next case, on two posts.
                    Loft(Alloy,new(188*s,0,0),Vertical,Rect(40,222,6),true,new(-6,158),new(0,160,2),new(0,180,3),new(-3,180));
                    for(int k=-1;k<=1;k+=2)
                    {
                        Loft(Alloy,new(188*s,0,88*k),Vertical,Rect(28,30,5),false,new(0,80),new(0,162));
                        Loft(Alloy,new(188*s,0,88*k),Vertical,Rect(38,42,7),true,new(0,78),new(0,90,2),new(-5,94,2),new(-6,94));
                        for(int h=0;h<2;h++) Screw(new(188*s,102+h*48,k*103),k>0?Ahead:Back,8);
                        Wrap(Alloy,s,k,-165,79,1.2f,new(224,62,1.8f),new(224,124,12),new(158,124,1.8f),new(158,116.6f,1.8f),new(213.6f,116.6f,4),new(213.6f,62,1.8f));
                        Wrap(Rubber,s,k,-168,-104,2.4f,new(230,72,3.4f),new(230,130,15),new(170,130,3.4f),new(170,122,3.4f),new(222,122,8),new(222,72,3.4f));
                        Wrap(Rubber,s,k,34,82,2.4f,new(230,72,3.4f),new(230,130,15),new(170,130,3.4f),new(170,122,3.4f),new(222,122,8),new(222,72,3.4f));
                        foreach(int y in new[]{-84,-35,14})
                        {
                            Screw(new(172*s,y,124*k),k>0?Ahead:Back,9);
                            Screw(new(224*s,y,76*k),out_,9);
                        }
                    }
                    Loft(Rubber,new(s*158,0,0),Vertical,Rect(82,222,12),true,new(-5,-180),new(0,-176,3),new(0,-160));
                    // The bail ends in a boss on each rail.
                    Turned(Alloy,new(0,162,0),out_,new(10,158),new(17,160,2),new(17,170));
                    Turned(Steel,new(0,162,0),out_,new(9,151),new(14,151.6f,1),new(14,158,1),new(9,158.6f));
                    Turned(AmberSeal,new(0,162,0),out_,new(10,64),new(18,64.6f,1.4f),new(18,69,1.4f),new(10,70));
                }
                Loft(Alloy,default,Vertical,Rect(430,236,9),false,new(-1,66),new(5,66,1.4f),new(5,83,3),new(-8.6f,83,3),new(-8.6f,72));
                // Seat of the lamp that tells whether its feet hold.
                Loft(Alloy,new(0,-120,0),Back,Rect(50,22,5),true,new(0,117),new(0,119.6f,.8f),new(-1,119.6f));
                for(int s=-1;s<=1;s+=2) Screw(new(s*20.6f,-120,-119.6f),Back,4.4f);

                Ring(Steel,new(0,162,0),across,10,-186,186,1);
                Body(Rubber,new(0,162,0),36,34,128,15,4,across);
            }
        }
    }
}
