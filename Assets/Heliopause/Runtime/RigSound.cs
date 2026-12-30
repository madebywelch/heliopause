using System;

namespace Heliopause
{
    // One observer of a drill string. Only changes on that string count.
    // The bed is shared, so a rising Used alone might be another ship.
    internal struct RigSound
    {
        WellState last;
        int owner;
        float age, tower, still;
        internal float Ram;
        internal bool StartRam, Strain, Upright, SeatedMast;
        internal bool Strike, Lock;
        internal float Feed, Stone, Oil, Draw, Pitch;
        internal bool Watching => last.Attached;
        internal bool Same(in WellState well,int peer) =>
            Watching && owner==peer && well.Bed.Key==last.Bed.Key;

        static int Seated(in WellState well) => well.Rod+(well.FeedTime>=WellState.Joint?1:0);

        internal void Tick(in WellState well,int peer,float dt,bool stone=false,float height=0)
        {
            var before=last;
            bool continuous=Same(well,peer) && dt>0 && dt<.6f;
            // Follow the rendered hinge, including the last frame of travel.
            // Never replay contacts on joining a crew or snapping to a new pose.
            // SmoothStep peaks at 1.5 strokes per seven seconds in either direction.
            const float peak=1.5f/7;
            float travel=height-tower;
            bool mastMoving=continuous && Math.Abs(well.Clock-before.Clock)<=1 &&
                Math.Abs(travel)<=peak*dt+.00001f &&
                (well.Phase==Pump.Sinking && travel>0 || well.Phase==Pump.Lifting && travel<0);
            Strain=mastMoving && tower<.5f && height>=.5f;
            Upright=mastMoving && height==1;
            SeatedMast=mastMoving && height==0;
            StartRam=mastMoving && (Ram==0 || well.Phase!=before.Phase);
            still=mastMoving ? 0 : still+dt;
            if(mastMoving && !Upright && !SeatedMast)
                Ram=.16f+.42f*Math.Min(1,Math.Abs(travel)/(peak*dt));
            else if(!continuous || travel!=0 || still>=.55f || well.Phase!=before.Phase)
                Ram=0;
            tower=height;
            last=well;
            owner=peer;
            Strike=false;
            bool lifting=well.Phase==Pump.Lifting;
            if(!continuous || well.Phase is not (Pump.Sinking or Pump.Drawing or Pump.Lifting) ||
                !lifting && well.Clock<before.Clock)
            {
                age=0;
                Feed=Stone=Oil=Draw=0;
                return;
            }

            // Work advances in quarter seconds. Bridge repeated render frames and
            // one late packet, without letting a stale snapshot play forever.
            age+=dt;
            if(age>.55f) Feed=Stone=Oil=Draw=0;
            // A short last stroke can seat and reach bottom in one update.
            if(well.Phase==Pump.Sinking || well.Phase==Pump.Drawing && well.Clock>before.Clock && well.Front<1)
            {
                if(well.Clock==before.Clock) return;
                bool forward=well.Clock-before.Clock<=1 && age<.8f;
                age=0;
                Strike=forward && Seated(well)==Seated(before)+1;
                // Alternate the two fittings from a stable starting point per bed.
                int key=unchecked(well.Bed.East*31+well.Bed.North*17+well.Bed.Kind+well.Rod);
                Lock=(key&1)!=0;
                Pitch=.94f+.008f*(unchecked(key*11)&15);
                bool pressing=well.StrokeShare>0 && well.Rod+well.StrokeShare>before.Rod+before.StrokeShare;
                // Stone chatters and hammers harder than soil. It takes the place
                // of the soft feed, so a stroke is still one voice.
                bool cutting=pressing && well.Phase==Pump.Sinking;
                Feed=cutting && !stone ? .14f : 0;
                Stone=cutting && stone ? .20f : 0;
                if(well.Phase==Pump.Sinking || well.Front==0) return;
            }

            Feed=Stone=0;
            int received=well.Returning ? before.Grams-well.Grams : well.Grams-before.Grams;
            if(well.Bed.Kind!=Pool.Oil || well.Front==0 || received<0)
            {
                Oil=Draw=0;
                return;
            }
            // The glass moves before the first transfer. Keep the same blend
            // through that handoff and fade it with the column on withdrawal.
            bool moving=lifting ? well.Front<before.Front : well.Front>before.Front;
            if(!moving && received==0) return;
            age=0;
            // Multiple steps can arrive together. Bound the observed intake by
            // the open valve's rate, never by render time.
            float rate=received>0 ? Math.Min(well.Rate,received/WellState.Step) : well.Rate;
            float flow=Math.Clamp(rate/well.Bed.Rate,0,1);
            float full=Math.Clamp((flow-.04f)/.95f,0,1);
            // Leave enough attack through the emitter fade, even at half flow.
            float power=lifting ? well.Front : .25f+.75f*well.Front;
            float gain=.31f*MathF.Sqrt(power*Math.Min(1,flow/.04f))*(.7f+.3f*full);
            Oil=gain*MathF.Sqrt(full);
            Draw=gain*MathF.Sqrt(1-full);
            // At the same delivery, a throttled fresh bed sounds steadier
            // than a depleted one. The slow pulse follows actual litres.
            Pitch=.75f+.19f*flow+.10f*well.Head+(.012f+.04f*(1-well.Head))*MathF.Sin(well.Volume*.025f);
        }
    }
}
