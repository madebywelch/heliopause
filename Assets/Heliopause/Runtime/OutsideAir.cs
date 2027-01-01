using UnityEngine;

namespace Heliopause
{
    // One rule for every breath without a visor: in the open, in a ship and in
    // a home. Oxygen counts in percent of the air at sea level on Earth, 21.2
    // kPa, the scale of every air display.
    internal struct OutsideAir
    {
        // On Vesper and in filtered air, short breaths below 12 kPa precede
        // suit air at 10.6 kPa. Two extra points to reopen stop visor chatter.
        internal const float SeaLevel=21.2f, Least=50, Ample=Least+2, EasyKPa=12;
        // Keep the existing margin for unfiltered air on the other worlds.
        internal const float OffworldLeast=75;
        // Below half an atmosphere nitrogen comes out of the blood of somebody
        // who was at ground pressure a moment ago, however rich the gas is.
        internal const float Bends=50;

        internal bool Good { get; private set; }
        // Partial pressure in kPa, for the display.
        internal float Oxygen { get; private set; }
        // What an open door lets in, in percent. Nothing if it is not fit to breathe.
        internal float Fresh { get; private set; }

        internal static bool Breathable(float oxygen,float pressure,bool bare) =>
            oxygen>=(bare?Least:Ample) && pressure>=Bends;

        internal static bool Ambient(int world,float oxygen,float pressure,bool bare) =>
            world==0 ? Breathable(oxygen,pressure,bare) :
            oxygen>=OffworldLeast+(bare?0:2) && pressure>=Bends;

        // Acid burns the lungs and grit in such a wind fills them. These are the
        // strengths at which the forecast warns of either.
        internal static bool Foul(in OchreStorms.Reading storm) =>
            storm.Acid>.02f || storm.Tornado>=.18f || storm.Hurricane>=.38f;

        // What a room holds that is closed in on this ground, on a fair day. The
        // host and every guest reckon the same.
        internal static float Fair(int world,float level)
        {
            var gas=WorldAtmosphere.Sample(world,level,0);
            float share=100*gas.OxygenKPa/SeaLevel;
            return Ambient(world,share,gas.PressureKPa,true)?Mathf.Min(100,share):0;
        }

        // Shut is for places without any air, like the sea or a vacuum.
        internal void Read(int world,float altitude,Squall sky,bool shut,bool bare)
        {
            var gas=WorldAtmosphere.Sample(world,altitude,sky.PressureSeverity);
            float share=100*gas.OxygenKPa/SeaLevel;
            Oxygen=shut?0:gas.OxygenKPa;
            Good=!shut && !Foul(sky.Hazard) && Ambient(world,share,gas.PressureKPa,bare);
            Fresh=Good?Mathf.Min(100,share):0;
        }
    }

    // Nobody likes rain in the face. Whoever stands out in more than a drizzle for a
    // moment pulls the glass down, also where the air is good, and breathes on without
    // the suit. It stays down through the gaps of a shower.
    internal struct RainGuard
    {
        const float Heavy=.15f, Light=.08f, Patience=1.2f, Trust=4;
        float time;
        internal bool Down { get; private set; }

        internal bool Step(float dt,float rain)
        {
            bool same=Down?rain>=Light:rain<=Heavy;
            time=same?0:time+dt;
            if(rain<=0 && Down || time>=(Down?Trust:Patience)) { Down=!Down; time=0; }
            return Down;
        }
    }

    // The glass shuts at the waist and stays shut until the wearer has left the
    // water, however often the head comes up in between.
    internal struct WaterGuard
    {
        const float Deep=.85f, Left=.15f;
        internal bool Down { get; private set; }

        internal bool Step(float depth) => Down=depth>(Down?Left:Deep);
    }

    // The moving glass of one helmet. The wearer, the mirror and everybody else
    // step the same small clockwork, so nothing about it has to be sent.
    internal struct VisorHinge
    {
        // Good air has to last a moment before the glass goes up. Somebody who
        // only passes a door hears and sees nothing.
        internal const float Wait=.9f, Up=.55f, Down=.13f;
        float good;
        bool felt, shut;

        // 1 sealed, 0 up and out of sight.
        internal float Shut { get; private set; }

        // Says when the glass sets off, so its latch can be heard.
        internal bool Step(float dt,bool needed)
        {
            // Whoever joins or loads a flight finds the glass where it belongs.
            if(!felt)
            {
                (felt,shut,Shut,good)=(true,needed,needed?1:0,Wait);
                return false;
            }
            good=needed?0:good+dt;
            bool turn=needed!=shut && (needed || good>=Wait);
            if(turn) shut=needed;
            Shut=Mathf.MoveTowards(Shut,shut?1:0,dt/(shut?Down:Up));
            return turn;
        }
    }
}
