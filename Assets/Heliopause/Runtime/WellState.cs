using System;

namespace Heliopause
{
    internal enum WellOrder : byte { Start, Halt, Resume, Pull, Rate, Return }
    internal enum Pump : byte { Stowed, Sinking, Drawing, Lifting, Stopped, Full, Dry }

    // The drive crosses 3.6 m between joints. Two seconds of every stroke
    // are spent handing over the next length. The drill head takes the same
    // route as the first pipe but starts above grade.
    [Serializable]
    internal struct WellState
    {
        internal const int Litres=14000, Load=12000000;
        internal const float Reach=275, Stroke=3.6f, Raise=31, Feed=7.25f, Joint=2, Prime=3;
        public Pool Bed;
        public int Kind, Grams, Used;
        public float Clock, Front;
        // Clock winds back during recovery. Keep the deepest cut through stops and saves.
        public float Drilled;
        public Pump Phase;
        public bool Throttled, Returning;
        public readonly float Kg => Grams*.001f;
        internal readonly float Volume => (float)Grams/Pool.Density(Kind);
        internal readonly int Room(int kind) => Kind!=0 && Kind!=kind ? 0 : Math.Min(Load,Litres*Pool.Density(kind))-Grams;
        // A full tank can still reconnect to pump back into a drawn bed.
        internal readonly bool TankAllows(in Pool bed,PoolStore field) =>
            Room(bed.Kind)>0 || Kind==bed.Kind && field.Used(bed)>0;
        internal readonly bool Attached => Phase!=Pump.Stowed;
        internal readonly bool Running => Phase is Pump.Sinking or Pump.Drawing or Pump.Lifting;
        internal readonly float Head => 1-(float)Used/Bed.Stock;
        internal readonly int Rate => (int)(Bed.Rate*(Returning?1:Math.Max(.04f,Head))*(Throttled?.5f:1));
        internal readonly float KW => Phase switch
        {
            Pump.Sinking when Clock>Raise => 460,
            Pump.Sinking or Pump.Lifting => 65,
            Pump.Drawing => 40+460*(float)Rate/Bed.Rate,
            _ => 0
        };
        internal readonly int Rod => Math.Max(0,(int)((Clock-Raise)/Feed));
        internal readonly float FeedTime => Math.Max(0,Clock-Raise-Rod*Feed);
        internal readonly int Stock => 76-Math.Max(0,Rod-(FeedTime>=.24f?0:1));
        internal readonly float StrokeShare => Math.Clamp((FeedTime-Joint)/(Feed-Joint),0,1);
        internal readonly float Depth => Math.Clamp((Rod+StrokeShare)*Stroke-1.62f,0,Bed.Depth);
        internal readonly float Deepest => Math.Max(Drilled,Depth);
        internal readonly float Bottom
        {
            get
            {
                // The head begins 1.62 m above the shoe plane. Count whole
                // millimetres so exact pipe lengths agree across runtimes.
                int mm=(int)Math.Round(Bed.Depth*1000)+1620;
                int rods=(mm-1)/3600;
                return Raise+rods*Feed+Joint+(mm-rods*3600)/3600f*(Feed-Joint);
            }
        }
        internal readonly bool Valid =>
            Kind is >=0 and <=Pool.Oil && Grams>=0 && Room(Kind)>=0 && (Grams==0)==(Kind==0) &&
            Drilled>=0 && Drilled<=(Attached?Bed.Depth:0) && Phase is >=Pump.Stowed and <=Pump.Dry && Front is >=0 and <=1 &&
            (Attached ? Bed.Valid && Bed.Depth<=Reach && (Kind==0 || Kind==Bed.Kind) && Clock>=0 && Clock<=Bottom &&
                Used>=0 && Used<=Bed.Stock && (Phase is not (Pump.Drawing or Pump.Full or Pump.Dry) || Clock==Bottom) :
                Bed.Kind==0 && Clock==0 && Front==0 && Used==0);

        // Only a settled, powered ship over a bed can start. Rewinding the
        // same stroke lets the pilot recover even half way through a joint.
        internal bool Order(WellOrder order,PoolStore field,in Pool here,bool ready)
        {
            switch(order)
            {
                case WellOrder.Start when !Attached && ready && here.Valid && here.Depth<=Reach && TankAllows(here,field):
                    Bed=here;
                    Used=field.Used(here);
                    Phase=Pump.Sinking;
                    return true;
                case WellOrder.Halt when Running:
                    Phase=Pump.Stopped;
                    return true;
                case WellOrder.Resume when Phase==Pump.Stopped && ready && Bed.Key==here.Key:
                    Returning=false;
                    Phase=Clock==Bottom ? Pump.Drawing : Pump.Sinking;
                    return true;
                case WellOrder.Pull when Attached && Phase!=Pump.Lifting:
                    Phase=Pump.Lifting;
                    return true;
                case WellOrder.Rate when Phase==Pump.Drawing:
                    Throttled=!Throttled;
                    return true;
                case WellOrder.Return when Attached && Clock==Bottom && Grams>0 && Used>0 && ready && Bed.Key==here.Key:
                    Returning=true;
                    Phase=Pump.Drawing;
                    return true;
                default: return false;
            }
        }

        internal void Stow() => this=new WellState { Kind=Kind, Grams=Grams };

        internal const float Step=.25f;
        internal readonly float ClockSpeed => Phase==Pump.Lifting && Clock>Raise ? 2 : 1;
        internal void Advance(PoolStore field,bool fixedDown,bool live)
        {
            if(!Attached) return;
            Used=field.Used(Bed);
            if(!Running) return;
            if(!live || !fixedDown && Phase!=Pump.Lifting)
            {
                Phase=Pump.Stopped;
                return;
            }
            if(Phase==Pump.Lifting)
            {
                Drilled=Deepest;
                Front=Math.Max(0,Front-Step/Prime);
                Clock=Math.Max(0,Clock-Step*ClockSpeed);
                if(Clock==0) Stow();
                return;
            }
            if(Phase==Pump.Sinking)
            {
                Clock=Math.Min(Bottom,Clock+Step);
                if(Clock==Bottom) Phase=Pump.Drawing;
                return;
            }

            if(!Returning && Used>=Bed.Stock) { Phase=Pump.Dry; return; }
            if(Front<1) { Front=Math.Min(1,Front+Step/Prime); return; }
            int amount=(int)(Rate*Step);
            if(Returning)
            {
                field.Return(Bed,amount,ref this);
                Used=field.Used(Bed);
                if(Grams==0 || Used==0)
                {
                    Returning=false;
                    Phase=Pump.Stopped;
                }
                return;
            }
            field.Move(Bed,amount,ref this);
            Used=field.Used(Bed);
            if(Room(Kind)==0) Phase=Pump.Full;
            else if(Used>=Bed.Stock) Phase=Pump.Dry;
        }
    }
}
