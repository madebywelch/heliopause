using UnityEngine;
using static Heliopause.TurnstoneModel;

namespace Heliopause
{
    // One reversible movement for packing, drilling and making up the string.
    // Pausing halfway through a joint leaves the pipe in the same hand.
    internal sealed class WellMotion
    {
        float clock,front;
        internal WellCopy Remote;
        int stock=-1;
        Held stringLoad,port,starboard,head=Held.Head;
        bool active;

        static float Share(float time,float start,float length) => Mathf.Clamp01((time-start)/length);
        static float Ease(float time,float start,float length) => Mathf.SmoothStep(0,1,Share(time,start,length));

        internal void Show(ShipRig ship,TurnstoneModel model,in WellState well,float dt)
        {
            if(!well.Attached && well.Grams==0 && !active) return;
            active=well.Attached || well.Grams>0;
            var rig=ship.Works;
            float fill=well.Volume/WellState.Litres;
            rig["tank 1"]=rig["tank 2"]=fill;
            if(!well.Attached && clock==0 && stock>=0) { rig.Pose(); return; }
            clock=!well.Running || Mathf.Abs(clock-well.Clock)>1 ? well.Clock :
                Mathf.MoveTowards(clock,well.Clock,dt*(well.Phase==Pump.Lifting?2:1));
            // The foot screws hold before the seal comes down. Only then
            // can the chute clear, the hose seat and the drill descend.
            rig["screws"]=1-Share(clock,0,5);
            rig["shutters"]=1-Share(clock,5,5);
            rig["slats"]=1-Share(clock,5,4);
            rig["tower"]=Share(clock,10,7);
            rig["belly doors"]=Share(clock,17,3);
            rig["well"]=1-Share(clock,21,4);
            rig["chute"]=1-Share(clock,25,3);
            rig["well hose"]=Share(clock,28,2);
            var stroke=well;
            stroke.Clock=clock;
            int rod=stroke.Rod;
            float t=stroke.FeedTime;
            bool given=t>=WellState.Joint;
            float next=Share(t,5.9f,1.35f);
            float y=5.22f-WellState.Stroke*stroke.StrokeShare;
            rig["drive"]=rod==0 ? Mathf.Lerp(2.95f,5.46f,Share(clock,20,1))-.24f*Share(t,1.85f,.15f)-WellState.Stroke*stroke.StrokeShare :
                t<1.85f ? Mathf.Lerp(1.62f,5.46f,Share(t,0,1.35f)) : y+.24f*(1-Share(t,1.85f,.15f));
            rig["string"]=given ? y : 1.62f;
            rig["string turn"]=Mathf.Repeat(stroke.StrokeShare*1800,360);
            rig["jaws"]=clock<WellState.Raise ? 0 : 1-Share(t,2,.25f)+Share(t,7,.25f);
            int hand=rod%2;
            bool taken=t>=.24f;
            Held passing=!taken || given ? Held.Nothing : rod==0 ? Held.Head : Held.Pipe;
            // 13 inner and 25 outer pipe bays per drum. The first starboard
            // bay holds the head, and the first pipe comes from port.
            float Arm(bool star,string reach,string lift,string drum,string bar)
            {
                int side=star?0:1;
                int number=rod+(hand==side?0:1);
                int index=number/2;
                int k=number==0 ? 0 : 25-index+(star?1:0);
                float advance=number==0 ? 0 : k>0 ? 360f*k/26 : 360f*(12+k)/13;
                float swap=hand==side?Share(t,3,2):0;
                int j=k-1;
                float following=j>0 ? 360f*j/26 : 360f*(12+j)/13;
                if(number==0) following=360f*25/26;
                rig[drum]=(star?-1:1)*Mathf.LerpAngle(advance,following,swap);
                rig[bar]=Share(clock,29,1);
                float ready=Mathf.Lerp(118,55,Ease(clock,29,.5f));
                if(hand!=side)
                {
                    rig[lift]=rig[reach]=0;
                    return Mathf.Lerp(ready,145.37f,next);
                }
                rig[lift]=.1f*(Share(t,.24f,.14f)-Share(t,1.85f,.15f));
                float slot=k>0 || number==0 ? .2257f : .3707f;
                rig[reach]=slot*(Share(t,0,.24f)-Share(t,.38f,.23f))+
                    .38f*(Share(t,1.6f,.25f)-Share(t,2,.25f));
                return Mathf.Lerp(ready,145.37f,Ease(clock,29.5f,1.5f))-
                    156.23f*Ease(t,.61f,.99f)+65.86f*Ease(t,2.25f,.52f);
            }
            rig["arm starboard"]=Arm(true,"reach starboard","lift starboard","drum starboard","bar starboard");
            rig["arm port"]=Arm(false,"reach port","lift port","drum port","bar port");
            rig.Pose();

            Remote?.Draw(ship);
            int remaining=stroke.Stock;
            if(stock!=remaining) {
                stock=remaining;
                if(model) model.Pipes(stock);
                Remote?.Pipes(stock);
            }
            void Put(string place,ref Held before,Held after)
            {
                if(before==after) return;
                if(model) model.Hold(place,after);
                Remote?.Hold(place,after);
                before=after;
            }
            Put("Drum starboard",ref head,rod==0 && !taken?Held.Head:Held.Nothing);
            Put("Arm hand starboard",ref starboard,hand==0?passing:Held.Nothing);
            Put("Arm hand port",ref port,hand==1?passing:Held.Nothing);
            int joined=rod+(given?1:0);
            Put("String",ref stringLoad,joined==0?Held.Nothing:joined==1?Held.Head:Held.Pipe);

            front=well.Attached?Mathf.MoveTowards(front,well.Front,dt/WellState.Prime):0;
            float velocity=well.Phase==Pump.Drawing ? well.Rate/(float)Pool.Density(well.Bed.Kind)/4.418f : 0;
            var tint=well.Bed.Kind==Pool.Brine?new Color(.16f,.64f,.63f):new Color(.29f,.11f,.034f);
            if(well.Returning) velocity=-velocity;
            if(model) model.Flow(tint,front,velocity);
            Remote?.Flow(tint,front,velocity,dt);
        }
    }
}
