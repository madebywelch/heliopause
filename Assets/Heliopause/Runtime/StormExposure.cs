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
        public Vector3 Drift { get; private set; }

        readonly RaycastHit[] hits=new RaycastHit[16];
        FloraField field;
        float gustTime;
        Vector3 slip;

        bool Covered(Vector3 point,Vector3 incoming,Transform vessel=null)
        {
            int count=Physics.RaycastNonAlloc(point,-incoming,hits,32,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(!vessel || !hits[i].collider.transform.IsChildOf(vessel)) return true;
            return false;
        }

        // Fore, aft and upper shell can each be sheltered independently.
        float Exposed(Transform vessel,Vector3 incoming)
        {
            int count=0;
            if(!Covered(new Vector3(0,1.6f,4),incoming,vessel)) count++;
            if(!Covered(new Vector3(0,2.7f,0),incoming,vessel)) count++;
            if(!Covered(new Vector3(0,1.8f,-5),incoming,vessel)) count++;
            return count/3f;
        }

        static Vector3 Rain(Squall air,Vector3 velocity)
        {
            var incoming=air.Wind-velocity+15*Vector3.down;
            // The corrosive rain is supplied from above, even when spray
            // is being lifted from the ground in the centre of the funnel.
            incoming.y=Mathf.Min(incoming.y,-2);
            return incoming.normalized;
        }

        public void Tick(Expedition game,float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt) || game.Paused && game.Crew?.Active!=true || game.AtTitle || game.Lost) return;
            if(game.InOrbit || OceanWorld.World!=OchreStorms.World)
            {
                Acid=HullAcid=SuitDose=SuitDrain=Tornado=Hurricane=gustTime=0;
                Drift=slip=Vector3.zero;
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
            if(game.Crew?.Visiting!=true) game.damage.Corrode((.065f*HullAcid+2.1f*loading)*dt);

            bool outside=game.Outside;
            var chest=game.transform.position+game.transform.up*(game.Feet?.Crouched==true ? .83f : 1.22f);
            Sheltered=!outside || person.Acid>0 && Covered(chest,inverse*Rain(local,Vector3.zero));
            Acid=Sheltered?0:person.Acid;
            // A contaminated filter consumes more breathing gas under spray.
            // It clears fastest on the cabin loop. Cover halts extra demand.
            SuitDose=Mathf.Clamp01(SuitDose+dt*(Acid>0 ? Acid/30 : outside ? -.0125f : -.05f));
            SuitDrain=Acid*(2+10*SuitDose);

            var wind=local.Wind;
            wind.y=0;
            float force=Mathf.InverseLerp(18*18,78*78,wind.sqrMagnitude);
            if(!outside || force==0 || Covered(chest,inverse*wind.normalized)) slip=Vector3.zero;
            else slip=Vector3.Lerp(slip,wind.normalized*(1.4f*force),1-Mathf.Exp(-6*dt));
            Drift=inverse*slip;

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
