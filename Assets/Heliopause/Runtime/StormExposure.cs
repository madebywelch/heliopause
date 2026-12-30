using UnityEngine;

namespace Heliopause
{
    // Ship and crew can be in different rain bands. Cover is evaluated in
    // the incoming direction at each site, including shelter behind the hull.
    public sealed class StormExposure
    {
        public float Acid { get; private set; }
        public float HullAcid { get; private set; }
        public float SuitDose { get; private set; }
        public float SuitDrain { get; private set; }
        public float Tornado { get; private set; }
        public float Hurricane { get; private set; }
        public bool Sheltered { get; private set; }=true;
        // Direction of the gust in deck space, scaled by its relative
        // force on the suit. Traction depends on whether a boot is planted.
        public Vector3 WindLoad { get; private set; }

        readonly RaycastHit[] hits=new RaycastHit[16];
        FloraField field;
        float gustTime;
        Vector3 gust;

        bool Covered(Vector3 point,Vector3 incoming,Transform vessel=null,HomeField homes=null)
        {
            int count=Physics.RaycastNonAlloc(point,-incoming,hits,32,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                // Wind and rain go through the bare steel of a home.
                if((!vessel || !hits[i].collider.transform.IsChildOf(vessel)) && homes?.Bare(hits[i])!=true) return true;
            return false;
        }

        // Fore, aft and upper shell can each be sheltered independently.
        float Exposed(Transform vessel,Vector3 incoming)
        {
            int count=0;
            if(Kestrel.Active)
            {
                if(!Covered(new Vector3(0,2.52f,9),incoming,vessel)) count++;
                if(!Covered(new Vector3(0,3.8f,0),incoming,vessel)) count++;
                if(!Covered(new Vector3(0,2.63f,-8),incoming,vessel)) count++;
                return count/3f;
            }
            if(!Covered(new Vector3(0,1.6f,4),incoming,vessel)) count++;
            if(!Covered(new Vector3(0,2.7f,0),incoming,vessel)) count++;
            if(!Covered(new Vector3(0,1.8f,-5),incoming,vessel)) count++;
            return count/3f;
        }

        static Vector3 Rain(Squall air,Vector3 velocity)
        {
            var incoming=air.Wind-velocity+Squall.RainSpeed*Vector3.down;
            // The corrosive rain is supplied from above, even when spray
            // is being lifted from the ground in the centre of the funnel.
            incoming.y=Mathf.Min(incoming.y,-2);
            return incoming.normalized;
        }

        public void Tick(Expedition game,float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt) || game.Halted && game.Crew?.Active!=true || game.AtTitle || game.Lost) return;
            if(game.InOrbit || game.Route.Active)
            {
                Acid=HullAcid=SuitDose=Tornado=Hurricane=gustTime=0;
                SuitDrain=game.Elements.Drain;
                WindLoad=gust=Vector3.zero;
                Sheltered=!game.Outside;
                return;
            }

            var air=game.weather.Airflow;
            var local=game.weather.LocalAir;
            var inverse=Quaternion.Inverse(game.Rotation);
            var hull=air.Hazard;
            var person=local.Hazard;
            Tornado=person.Tornado;
            Hurricane=person.Hurricane;
            HullAcid=hull.Acid>0 ? hull.Acid*Exposed(game.damage.transform,
                inverse*Rain(air,game.Local.Velocity)) : 0;

            // Suspended grit abrades the skin in proportion to excess
            // dynamic pressure. Collisions and flight forces are separate.
            float loading=Mathf.InverseLerp(40*40,110*110,hull.Wind.sqrMagnitude)
                *Mathf.InverseLerp(.22f,.95f,hull.Tornado);
            if(loading>0) loading*=Exposed(game.damage.transform,inverse*hull.Wind.normalized);
            if((HullAcid>0 || loading>0) && game.Crew?.Visiting!=true) game.damage.Corrode((.065f*HullAcid+2.1f*loading)*dt);

            // No rain or gust reaches a wearer whose dome is under water.
            bool outside=game.Outside && game.Waters.Eye<=0;
            var chest=game.transform.position+game.transform.up*(game.Feet?.Crouched==true ? .83f : 1.22f);
            var wind=local.Wind;
            wind.y=0;
            bool wet=outside && local.Rain>.005f && !Covered(chest,inverse*Rain(local,Vector3.zero),null,game.Home);
            bool exposed=outside && local.Severity>.02f && wind.sqrMagnitude>1 &&
                !Covered(chest,inverse*wind.normalized,null,game.Home);
            Sheltered=!outside || game.weather.UnderTubeRoof || !wet && !exposed && (local.Rain>.005f || local.Severity>.02f);
            Acid=wet?person.Acid:0;

            // The filter has memory of acidic spray only. Exertion in a
            // crosswind and clearing a rain-soaked intake cost breathing gas
            // independently, so shelter behind a rock or hull can help either.
            SuitDose=OceanWorld.World==OchreStorms.World ?
                Mathf.Clamp01(SuitDose+dt*(Acid>0 ? Acid/30 : outside ? -.0125f : -.05f)) : 0;
            float force=exposed ? Mathf.InverseLerp(12*12,42*42,wind.sqrMagnitude) : 0;
            // Heating or cooling the suit costs air.
            SuitDrain=Acid*(2+10*SuitDose)+local.Severity*(3*force+(wet?2.8f*local.Rain:0))+
                game.Elements.Drain;
            if(!exposed) gust=Vector3.zero;
            else
            {
                float pressure=force*Mathf.Lerp(.48f,1,person.Tornado);
                gust=Vector3.Lerp(gust,wind.normalized*pressure,1-Mathf.Exp(-6*dt));
            }
            WindLoad=inverse*gust;

            // Only trees in the contact stream can fracture. Sample wind at
            // each canopy separately so opposite sides of the vortex diverge.
            if(Mathf.Max(Tornado,hull.Tornado)<.02f) { gustTime=0; return; }
            gustTime+=dt;
            if(gustTime<.1f) return;
            if(!field) field=game.weather.GetComponent<FloraField>();
            if(field) field.Gust(air.Seconds,gustTime);
            gustTime=0;
        }
    }
}
