using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The body of the multi-tool: one round ceramic shell that narrows over the forefinger and
    // bends towards its owner at the end, where it wraps the glass. Everything in front of
    // the ring at Joint is another part, see Front in ClawCasting.cs. Millimetres in the frame
    // of the grip. Tools/ToolView paints the wear of the shell from the same lines.
    public sealed partial class HeldTools
    {
        sealed partial class Casting
        {
            internal const int Resting=16, Ceramic=17, Seam=18;
            // The shell is measured along its middle, from the ring back to the glass.
            internal const float Joint=60, Straight=55, Long=105, Cap=86, Whole=115;
            static readonly Quaternion Faced=Quaternion.Euler(20,46,0);
            // The pocket of the side plate, on the left where its owner sees it.
            internal const float PocketAt=28.5f, PocketLong=22, PocketHigh=14.5f, PocketRound=8;
            const float PocketFloor=33;

            internal static float Ease(float a,float b,float x) { x=Clamp01((x-a)/(b-a)); return x*x*(3-2*x); }

            internal static float Girth(float l) => 40-2.8f*Ease(0,22,l)+3.3f*Ease(22,55,l)+6*Ease(48,88,l);

            static (Vector3 at,Quaternion turn) Hoop(float l)
            {
                static Quaternion Turn(float l) { float t=Clamp01((l-Straight)/(Long-Straight)); return Quaternion.Euler(20*t,46*t,0); }
                var at=Bore+Vector3.forward*(Joint-Min(l,Straight));
                const int steps=12;
                float d=(l-Straight)/steps;
                if(d>0) for(int i=0;i<steps;i++) at-=Turn(Straight+(i+.5f)*d)*Vector3.forward*d;
                return (at,Turn(l));
            }

            // How far outside the pocket a place on the shell lies.
            internal static float Pocket(float l,float angle)
            {
                float off=angle-PI;
                if(Abs(off)>1) return 30;
                float x=Abs(l-PocketAt)-PocketLong+PocketRound, y=Abs(Girth(l)*Sin(off))-PocketHigh+PocketRound;
                return new Vector2(Max(x,0),Max(y,0)).magnitude+Min(0,Max(x,y))-PocketRound;
            }

            // How far from the nearest line where two parts of the shell meet.
            internal static float Gap(float l,float angle) =>
                Min(Abs(l-Cap),l<Cap?Abs(angle-PI*.5f)*Girth(l):30);

            // From the rolled edge at the ring to the lip that holds the glass.
            static Vector3 Shell((Vector3 at,Quaternion turn) hoop,float u,float angle)
            {
                float r=Girth(Min(u,Long));
                if(u<2.5f) r-=2.5f*(1-Cos((2.5f-u)/4*PI*.5f));
                if(u>Long) r-=6.5f*(1-Cos(Min(1,(u-Long)/7)*PI*.5f));
                r-=1.2f*(1-Ease(.45f,1.2f,Gap(u,angle)));
                float dip=r-PocketFloor/Max(.5f,Cos(angle-PI));
                if(dip>0) r-=dip*(1-Ease(0,3.2f,Pocket(u,angle)));
                return hoop.at+hoop.turn*new Vector3(Cos(angle)*r,Sin(angle)*r,0);
            }

            static float Station(float u) => u<2.5f?2.5f-2.5f*Sin((2.5f-u)/4*PI*.5f):u<=Long?u:u<Long+7?Long+5*Sin((u-Long)/7*PI*.5f):2*Long+12-u;

            // A screw or a slot sits square on the shell.
            static (Vector3 at,Quaternion turn) Seat(float l,float angle)
            {
                static Vector3 On(float l,float angle) { var h=Hoop(l); return h.at+h.turn*new Vector3(Cos(angle),Sin(angle),0)*Girth(l); }
                // The shell flares and bends, so straight out from its middle is not square to it.
                var along=On(l+.5f,angle)-On(l-.5f,angle);
                var round=On(l,angle+.01f)-On(l,angle-.01f);
                return (On(l,angle),Quaternion.LookRotation(Vector3.Cross(along,round),-along));
            }

            // Even lines, closer where something happens.
            static List<float> Ruled(float from,float to,float step,float scale,params float[] fine)
            {
                var lines=new List<float>();
                int n=CeilToInt((to-from)/step);
                for(int i=0;i<=n;i++)
                {
                    float at=from+(to-from)*i/n;
                    bool free=true;
                    foreach(float f in fine) free&=i==0 || i==n || Abs(f*scale-at)>.55f*step;
                    if(free) lines.Add(at);
                }
                foreach(float f in fine) lines.Add(f*scale);
                lines.Sort();
                return lines;
            }

            void Ceramics()
            {
                var rows=Ruled(-1.5f,Whole,7,1,-.5f,.6f,1.6f,2.5f,4,5.4f,7,9,12,45.5f,48.3f,50.3f,51.9f,53.7f,
                    Cap-1.2f,Cap-.8f,Cap-.45f,Cap+.45f,Cap+.8f,Cap+1.2f,Long,Long+1.8f,Long+3.6f,Long+5.3f,Long+7);
                // The top seam is a few tenths wide, in degrees round a neck of 37 mm.
                var turns=Ruled(-PI*.5f,PI*1.5f,7.5f*Deg2Rad,Deg2Rad,88.15f,88.75f,89.3f,90.7f,91.25f,91.85f,
                    151,153,155,157,160,164,196,200,203,205,207,209);
                int wide=turns.Count, start=vertices.Count;
                const float d=.04f;
                foreach(float u in rows)
                {
                    var h=Hoop(Station(u)); var h0=Hoop(Station(u-d)); var h1=Hoop(Station(u+d));
                    foreach(float a in turns)
                    {
                        var along=Shell(h1,u+d,a)-Shell(h0,u-d,a);
                        var round=Shell(h,u,a+.0008f)-Shell(h,u,a-.0008f);
                        Point(Shell(h,u,a),Vector3.Cross(along*20,round*20).normalized);
                        batch[^1]=new Vector2(Clamp01(u/Whole),.04f+.96f*(a+PI*.5f)/(2*PI));
                    }
                }
                List<int> shell=Faces(Ceramic), tongue=Faces(Rubber);
                for(int i=0;i+1<rows.Count;i++)
                for(int k=0;k+1<wide;k++)
                {
                    int a=start+i*wide+k, b=a+wide;
                    bool dark=Gap((rows[i]+rows[i+1])*.5f,(turns[k]+turns[k+1])*.5f)<.4f;
                    var index=dark?tongue:shell;
                    Face(index,a,b,a+1);
                    Face(index,b,b+1,a+1);
                }
            }

            // All of the tool behind the ring.
            internal void ShellBody(bool finned)
            {
                Body(Rubber,new(0,0,0),34,43,112,14,4,Vertical);
                // Below the little finger, which would sink into a higher collar.
                Body(Alloy,new(0,-58.5f,0),37,47,4,13,1.6f,Vertical);
                Body(Alloy,new(0,55,0),40,50,12,15,3,Vertical);
                Battery(Ceramic);
                Trigger(true);

                // The grip flares into the shell. A line of light runs round its neck.
                Vector3[] neck={new(-19,-24,10),new(19,-24,10),new(19,19,10),new(-19,19,10)};
                Loft(Alloy,default,Vertical,Round(outline,true,neck),false,new(0,58),new(0,63,4),new(1.6f,69,1),new(1.6f,70.3f,.5f),new(0,70.3f));
                Loft(Alloy,default,Vertical,Round(outline,true,neck),false,new(0,72.3f),new(1.6f,72.3f,.5f),new(2.6f,77,8),new(9,89,4),new(9,100));

                Ceramics();
                // Where the shell is hollow along its length, on the left, a screw stands a little higher.
                foreach(var (l,turn,lift) in new[]{(61f,140f,.7f),(61f,221f,.7f),(13f,38f,0f),(13f,-38f,0f),(68f,42f,0f)})
                {
                    var (at,q)=Seat(l,turn*Deg2Rad);
                    Sunk(at+q*Vector3.forward*lift,q);
                }
                // The motor breathes on the far side, above the way of the hose.
                for(int i=0;i<5;i++)
                {
                    var (at,q)=Seat(22+i*7,14*Deg2Rad);
                    Body(Rubber,at,13,3.2f,1.6f,1.5f,.5f,q);
                }

                SidePlate(finned);

                // The joint: a ring with a seal and three lugs, which any front turns home on.
                Turned(Steel,Bore,Ahead,new(36,53),new(41,53.6f,.8f),new(41,61,1),new(34,61,.8f),new(34,45));
                Turned(Rubber,Bore,Ahead,new(36.4f,60.5f),new(36.4f,61.7f,.5f),new(38.4f,61.7f,.5f),new(38.4f,60.5f));
                Turned(Rubber,Bore,Ahead,new(34.4f,46),new(0,46));
                for(int i=0;i<3;i++) Body(Alloy,Bore+Quaternion.Euler(0,0,120*i)*new Vector3(0,32,57),13,5,4,1.4f,.8f,Quaternion.Euler(0,0,120*i));

                // Where the hose is plugged in, below the glass: a cam coupling.
                var plug=Quaternion.LookRotation(Plug);
                Turned(Ceramic,PlugRoot,plug,new(22.5f,-14),new(22.5f,7,1.8f),new(18,8),new(18,24));
                Turned(Steel,PlugRoot,plug,new(17,18),new(20.6f,18,1),new(20.6f,34,1.4f),new(14,35),new(14,28),new(0,28));
                Turned(AmberSeal,PlugRoot,plug,new(20,24),new(21.6f,24,.6f),new(21.6f,27,.6f),new(20,27));

                // The glass lies in the lip of the shell, on a dark ring.
                var (rim,_)=Hoop(Long);
                var face=Faced*Back;
                Turned(Alloy,rim,face,new(40.2f,0),new(40.2f,3.8f,.7f),new(37.2f,2.5f,.6f),new(36.8f,.4f));
                Turned(Glass,rim,face,new(37.1f,.8f),new(0,.8f));
            }

            // What the upgrade replaces. Soil passes behind the slot on its way to the hose.
            static readonly Vector3 Inlay=new(0,122,Joint-PocketAt);
            static readonly Vector3 Window=new(0,114,Joint-PocketAt);
            void SidePlate(bool finned)
            {
                Loft(Alloy,Inlay,Side,Round(outline,true,Plan(PocketLong-.7f,PocketHigh-.7f,PocketRound-.6f)),true,new(0,31),new(0,34.8f,1),new(-1.5f,34.8f));
                Loft(Steel,Window,Side,Round(outline,true,Plan(15,4.2f,4)),false,new(1.5f,34),new(1.5f,36.9f,.6f),new(0,36.9f,.5f),new(0,35));
                Loft(Rubber,Window,Side,Round(outline,true,Plan(15,4.2f,4)),true,new(0,34),new(0,35.2f));
                Loft(Pane,Window,Side,Round(outline,true,Plan(15,4.2f,4)),true,new(.2f,36),new(.2f,36.4f));
                if(!finned)
                    for(int i=-1;i<=1;i++) Screw(Inlay+new Vector3(-34.8f,2.4f,i*11),Side,5);
                else
                {
                    for(int i=0;i<9;i++) Body(AmberSeal,Inlay+new Vector3(-36.6f,2.6f,(i-4)*3.9f),1.7f,8.6f,6,.8f,.7f,Side);
                    for(int s=-1;s<=1;s+=2) Screw(Inlay+new Vector3(-34.8f,2.4f,s*18.9f),Side,3.2f);
                }
            }

            // As it comes out of the printer: on its back before the collar of the new jaws, on the
            // side of the door.
            void PrintedPlate()
            {
                float floor=CollarAt(At(ClawMode.Dig).open*Spread(ClawMode.Dig,ClawFit.Upgraded)).position.z*1000-9;
                Put(Placed(new(-64-Inlay.y,floor-31,-Bore.y-Inlay.z),Quaternion.Euler(0,0,-90)),()=>SidePlate(true));
            }

            // The lines that light while the tool works.
            internal void Seams(int light)
            {
                Turned(light,Bore,Ahead,new(40,54.6f),new(41.6f,54.6f,.5f),new(41.6f,57.2f,.5f),new(40,57.2f));
                Vector3 On(float along,float up) => Inlay+new Vector3(-35,up,along);
                Bent(light,1,3,On(-18,5),On(-13.5f,9.4f),On(18,9.4f));
                Vector3[] neck={new(-19,-24,10),new(19,-24,10),new(19,19,10),new(-19,19,10)};
                Loft(light,default,Vertical,Round(outline,true,neck),false,new(.9f,69.8f),new(.9f,72.8f));
            }

            // What lies behind the slot. ClawRig cuts it off at the level of the load.
            internal const float Bed=.1096f, Heap=.0088f;
            internal void Soil() => Loft(Earth,Window,Side,Round(outline,true,Plan(14.8f,4,3.8f)),true,new(0,35),new(0,35.8f));

            // Where the letters lie on the glass.
            internal static Pose Letters { get { var (at,turn)=Hoop(Long); return Placed(at-turn*Vector3.forward*1.3f,turn); } }

            static readonly Vector3 Plug=new Vector3(.85f,-.20f,-.12f).normalized, PlugRoot=new(30,109,-38);
        }
    }
}
