using System;

namespace Heliopause
{
    // Grey drains and the toilet share a supply but cannot fill one another's waste tank.
    [Serializable]
    public struct WaterState
    {
        public const int FreshCapacity=160, GreyCapacity=120, BlackCapacity=40;
        public const int ShowerRate=4, GalleyRate=3, BasinRate=2; // litres per minute
        public const double FlushLitres=1.25;
        public double Fresh, Grey, Black;

        public static WaterState Full => new() { Fresh=FreshCapacity };
        public bool Valid => Fresh>=0 && Fresh<=FreshCapacity && Grey>=0 && Grey<=GreyCapacity &&
            Black>=0 && Black<=BlackCapacity && Math.Abs(Fresh+Grey+Black-FreshCapacity)<.001;
        public bool CanDraw => Fresh>0 && Grey<GreyCapacity;
        public bool CanFlush => Fresh>=FlushLitres && BlackCapacity-Black>=FlushLitres;

        // Reserve the whole flush before starting the pump. An interrupted
        // cycle cannot be used to reclaim the water from the bowl.
        public bool TryFlush()
        {
            if(!CanFlush) return false;
            Fresh-=FlushLitres;
            Black+=FlushLitres;
            return true;
        }

        public void Draw(double seconds,bool galley,bool basin,bool shower)
        {
            if(!CanDraw || !(seconds>0) || !double.IsFinite(seconds)) return;
            int rate=(galley?GalleyRate:0)+(basin?BasinRate:0)+(shower?ShowerRate:0);
            if(rate==0) return;
            Grey+=Math.Min(Math.Min(Fresh,GreyCapacity-Grey),seconds*rate/60);
            if(GreyCapacity-Grey<1e-8) Grey=GreyCapacity;
            // Subtracting tiny frame draws twice can leave the final full
            // flush a fraction short after the grey tank fills.
            Fresh=Math.Max(0,FreshCapacity-Grey-Black);
        }
    }
}
