#if UNITY_EDITOR
namespace Heliopause
{
    public static partial class RunChecks
    {
        [EcologyCheck]
        static void PipereedMouth(Expedition game)
        {
            // Downstream station in hp-qklul, using the coldest water on the reach.
            static bool Site(float depth=.749f,float mean=10.03f,double cold=4.66,
                double flow=.47108,double salt=.124658,bool connected=true,bool breakers=false,
                int world=0,int revision=2) =>
                Pipereed.Site(world,revision,connected,depth,mean,cold,flow,salt,breakers);

            bool arrived=PipereedPair.Arrived;
            try
            {
                PipereedPair.Arrived=false;
                Check(!Site() && Pipereed.LitterMg(1,0)==0,"Pipereed pair disabled");
                PipereedPair.Arrived=true;
                Check(!Site(world:1) && !Site(revision:1) && !Site(connected:false) && !Site(breakers:true),
                    "Pipereed requires a sheltered Vesper outlet");
                Check(!Site(0) && !Site(-.1f) && !Site(.801f),"Pipereed depth");
                Check(!Site(mean:1) && !Site(cold:0) && !Site(cold:-1),"Pipereed frost");
                Check(!Site(flow:0) && !Site(flow:-1) && !Site(flow:double.PositiveInfinity),"Pipereed flow");
                Check(!Site(salt:-.01) && !Site(salt:.501) && !Site(salt:double.NaN),"Pipereed salt");
                Check(Site() && Site(.8f,salt:.5) && Site(.107f,salt:.000846) && Site(.277f,salt:.017322),
                    "Pipereed outlet controls and limits");
                Check(Pipereed.LitterMg(0,0)==0 && Pipereed.LitterMg(1,-1)==0 &&
                    Pipereed.LitterMg(1,10001)==0,"no invented submerged stems");
                long host=Pipereed.LitterMg(30,0);
                Check(host==300000,"Stitchcase bank budget");
                for(int larvae=1;larvae<=3000;larvae++)
                {
                    host-=100;
                    Check(Pipereed.LitterMg(30,larvae*100)==host,"guest reconstructs remaining stem mass");
                }
            }
            finally { PipereedPair.Arrived=arrived; }
        }
    }
}
#endif
