using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One breath drives the fog on the glass, the chest and the hands, so
    // none of them can drift out of step. Stepped with game time only.
    internal struct Respiration
    {
        const float Inhale=.4f;
        // The fan keeps up with any work lighter than this.
        internal const float Easy=.4f;
        float phase, body, held, exertion;
        bool felt, suited;
        // Exertion from 0 at rest to 1 at a full sprint, lagging the legs.
        internal float Effort { get; private set; }
        // Air in the lungs as a fraction of this breath.
        internal float Volume { get; private set; }
        // Fresh fog under the mouth, and the film that builds over many breaths.
        internal float Bloom { get; private set; }
        internal float Film { get; private set; }
        // Litres a second leaving the mouth. Zero while inhaling.
        internal float Flow { get; private set; }
        // How recently the air around the glass changed, from 1 at the moment.
        internal float Shock { get; private set; }
        // Heavy breathing lifts the ribs about twice as far.
        internal float Swell => Volume*Lerp(1,2,Effort);

        internal Respiration(int peer) : this() => phase=Repeat(peer*.618f,1);

        // Work is relative to a full sprint. Chill is how readily breath
        // condenses, and draught is the relative strength of the visor fan.
        internal void Step(float dt,float work,float chill,float draught=1) =>
            StepBody(dt,work,chill,draught,0,false);

        internal void StepBody(float dt,float work,float chill,float draught,float pant,bool heldBreath)
        {
            if(!(dt>0)) return;
            dt=Min(dt,.25f);
            work=Clamp01(work);
            exertion=Lerp(exertion,work,1-Exp(-dt/(work>exertion?12:35)));
            Effort=Max(exertion,pant);
            if(heldBreath)
            {
                phase=Flow=Volume=0;
                return;
            }
            phase=Repeat(phase+dt*Lerp(13,38,Effort)/60,1);
            // Hard breathing leaves no pause before the next inhalation.
            float exhale=Lerp(.5f,.6f,Effort);
            float before=Volume;
            Volume=phase<Inhale?SmoothStep(0,1,phase/Inhale):1-SmoothStep(0,1,(phase-Inhale)/exhale);
            float litres=Max(0,before-Volume)*Lerp(.5f,2.1f,Effort);
            Flow=litres/dt;
            // The fan carries off an easy breath. Only sustained work or a
            // sudden change of air leaves more than it can clear.
            litres*=chill*Max(SmoothStep(0,1,InverseLerp(Easy,.85f,Effort)),Shock);
            Shock=Max(Shock*Exp(-dt/14),Min(Shock,held));
            Bloom+=4*litres*(1-Bloom);
            Film+=.25f*litres*(1-Film);
            Bloom*=Exp(-dt*draught/Lerp(1.5f,4,chill));
            Film*=Exp(-dt*draught/Lerp(8,24,chill));
        }

        // Pressures in kPa. The body settles to thinner air over seconds, so
        // what counts is how far the pressure around it has just fallen. Air
        // that is merely spent, or a door between equal pressures, is no shock.
        internal void Feel(float dt,float around,float outside,bool suit,bool holed)
        {
            if(!(dt>0) || !float.IsFinite(around+outside)) return;
            // A restored journey opens in air the wearer is already used to.
            if(!felt) (felt,body,suited)=(true,around,suit);
            body=around>body?around:Lerp(body,around,1-Exp(-dt/8));
            if(suit) Startle(holed && !suited?1:Loss(body-around));
            suited=suit;
            // An open hole keeps the breath close for as long as it can drain
            // the room. Ground level air outside lets it settle.
            held=suit && holed?Loss(101.3f-outside):0;
        }

        // Air let out slowly and on purpose, with the wearer sealed and waiting,
        // startles nobody.
        internal void Settle(float around) { if(felt) body=Min(body,around); }

        static float Loss(float fall) => InverseLerp(12,70,fall);

        // Moist air expands and cools as pressure falls, so it fogs at once
        // instead of waiting for the next breath.
        internal void Startle(float amount)
        {
            if(!(amount>Shock)) return;
            Shock=Min(amount,1);
            Bloom=Max(Bloom,.75f*Shock);
            Film=Max(Film,.55f*Shock);
        }

        // Glass sits between the outside air and a 30 degree helmet. Even on
        // a mild day hard breathing can beat the fan.
        internal float Chill(float outside)
        {
            float glass=Lerp(outside,30,.45f), dew=22+8*Effort;
            return Clamp((dew-glass)/22,.42f,1);
        }
    }
}
