using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Ice on the glass of the helmet. The glass takes a temperature between the air
    // outside and the warmth inside. Breath freezes on the inside of it, low at the
    // rim first, and needs warmth to go. Snow, cloud and drops freeze on the outside,
    // where a glove can reach.
    internal sealed class VisorFrost
    {
        // Celsius in the helmet, in a ship, and on glass without air in shade and sun.
        const float Warmth=30, Room=20, Shade=-90, Sunlit=45;
        // How far the suit lifts its glass in still air, from the cold outside at 0
        // to the warmth of the helmet at 1. This is all that a heavier suit changes.
        internal float Heating { get; set; }=.17f;
        // Celsius on the inside of the glass.
        internal float Glass { get; private set; }=Warmth;
        // Breath frozen inside, from none to 1, and how far it reached before it thawed.
        internal float Inside { get; private set; }
        internal float Wet { get; private set; }
        internal float Thaw { get; private set; }
        // The breath of this moment, as it freezes out along the edge.
        internal float Pulse { get; private set; }
        // Ice on the outside, and what has grown where a glove was.
        internal float Rime { get; private set; }
        internal float Regrown { get; private set; }
        // How readily a drop or a flake freezes to the outside.
        internal float Grip { get; private set; }
        float next;
        bool sunlit;

        // The air around the helmet in Celsius. Open is what reaches the suit, aboard too.
        static float Around(Expedition game,float open)
        {
            // Without air aboard the glass keeps its warmth.
            return game.Outside || game.Atmosphere.Pressure(game.AirRoom)>=2 ? open : Room;
        }

        static bool InSun(Expedition game)
        {
            var sun=game.Sun;
            return sun.Visibility>.3f && !Physics.Raycast(game.eyes.transform.position,Quaternion.Inverse(game.Rotation)*sun.Direction,60,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        // Worn is 1 with the glass shut. Drops is the water that stands on it.
        internal void Tick(Expedition game,float dt,float open,float worn,in Respiration lungs,float flakes,float drops)
        {
            bool outside=game.Outside, under=game.Waters.Head>.06f;
            float air=outside ? Clamp01(game.AmbientPressure/25) : 1;
            float around=Around(game,open), heating=Heating;
            if(air<1)
            {
                // Without air the glass answers to the sun and to nothing else, and it
                // loses its warmth slowly.
                if((next-=dt)<=0) { next=1; sunlit=InSun(game); }
                around=Lerp(sunlit ? Sunlit : Shade,around,air);
                heating=1-(1-heating)*Lerp(.45f,1,air);
            }
            if(under) (around,heating)=(Max(1,around),Min(heating,.3f));
            var local=game.weather.LocalAir;
            float wind=outside && !game.InOrbit && !game.Exposure.Sheltered ? local.Wind.magnitude : 0;
            // Wind carries off what the suit gives.
            float glass=around+(Warmth-around)*heating/(1+.03f*wind*(1-heating));
            Glass=Lerp(Glass,glass,1-Exp(-dt/(glass>Glass ? 9 : 25)));

            // The warm air that a suit blows over its glass also keeps the ice low.
            float most=worn==1 ? Pow(InverseLerp(0,-16,Glass),.7f)*.88f*(1-1.1f*Heating) : 0;
            float thaw=.0011f*Max(0,Glass)+(worn<1 && Glass>0 ? .02f : 0);
            if(most>Inside) Inside+=(most-Inside)*(1-Exp(-dt/210*Lerp(1,2.6f,lungs.Effort)*(1+.05f*wind)*Lerp(.4f,1,air)));
            else Inside=MoveTowards(Inside,Glass>0 ? 0 : most,dt*(.0008f+thaw));
            Wet=Glass>0 ? Max(Inside,MoveTowards(Wet,0,dt*.012f)) : Max(Inside,MoveTowards(Wet,0,dt*.004f));
            Thaw=MoveTowards(Thaw,Glass>0 ? 1 : 0,dt/5);
            Pulse=Lerp(Pulse,worn*Sqrt(Clamp01(lungs.Flow/2.5f)),1-Exp(-3*dt));

            float skin=Lerp(Glass,around,.35f);
            Grip=air*InverseLerp(0,-4,skin);
            float cloud=outside && !game.InOrbit ? InverseLerp(400,40,local.Visibility) : 0;
            float arrives=worn==1 && !under ? Grip*(flakes+.4f*cloud+.8f*drops)*(1+.06f*wind) : 0;
            float grown=1-Exp(-dt*arrives/110), most2=.9f*(1-.9f*Heating);
            float gone=under ? 1 : .0014f*Max(0,skin)+(worn<1 && skin>0 ? .02f : 0);
            Rime=Max(0,Rime+Max(0,most2-Rime)*grown-dt*gone);
            Regrown=Min(Rime,Max(0,Regrown+Max(0,most2-Regrown)*grown-dt*gone));
        }

        // A glove has just been over it.
        internal void Wiped() => Regrown=0;
        // Nothing is left to see of where it was.
        internal bool Healed => Rime-Regrown<.02f;
    }
}
