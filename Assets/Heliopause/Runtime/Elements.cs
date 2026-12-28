using System;
using UnityEngine;

namespace Heliopause
{
    // Heat and cold on whoever is out there. The suit holds them off and pays for
    // it in air. Past its limit the body follows within minutes: sight swims, the
    // legs go slow, and at last the pilot passes out and wakes up aboard. Shade, a
    // tunnel, water, the ship or a home with power bring relief. Nothing is forbidden.
    internal sealed class Elements
    {
        // What the suit can carry away, on the scale of WorldClimate.Strain.
        const float Limit=.75f;
        // Seconds from well to fainting on Ochre's noon, and back to well in comfort.
        const float Rate=1f/(1.7f*170), Relief=1f/100;

        // Celsius on open ground here, and what reaches the suit or the skin.
        internal float Open { get; private set; }=12;
        internal float Felt { get; private set; }=12;
        // From none to 3, and 1 at the edge of what is deadly.
        internal float Strain { get; private set; }
        // From 0, well, to 1, out cold. Hot tells which way.
        internal float Body { get; private set; }
        internal bool Hot { get; private set; }
        // Air that cooling or heating costs, over the usual breath. A full suit lasts
        // longer than the body does, so the end is fainting and not an empty bottle.
        internal float Drain => Mathf.Min(.9f,.45f*Strain);
        // Part of the usual pace that the legs still give.
        internal float Vigour => Mathf.Lerp(1,.45f,Mathf.InverseLerp(.35f,1,Body));
        internal float Haze => Mathf.InverseLerp(.3f,1,Body);

        float next;
        bool warned, failing;

        internal void Tick(Expedition game,float dt)
        {
            if(!(dt>0) || game.AtTitle || game.Lost) return;
            if((next-=dt)<=0) { next=.5f; Look(game); }
            if(Strain>Limit) { Hot=Felt>20; Body=Mathf.Min(1,Body+dt*Rate*(Strain-Limit)); }
            else Body=Mathf.Max(0,Body-dt*Relief*(1-Strain/Limit));
            if(Strain<.4f && Body<=.02f) warned=failing=false;
            if(!warned && Strain>Limit)
            {
                warned=true;
                game.CrewNotice(Hot?"The heat is more than the suit can take. Find shade or go inside":"The cold is more than the suit can take. Find shelter or go inside");
            }
            if(!failing && Body>.55f)
            {
                failing=true;
                game.CrewNotice(Hot?"Heat stroke is close. Get out of the sun":"You are freezing. Get inside");
            }
            if(Body>=1) Faint(game);
        }

        // Somebody finds you, or the suit walks you home. An empty bottle ends the same
        // way wherever the sky costs air, so heat with acid rain never costs the flight.
        internal void Faint(Expedition game)
        {
            Body=.5f;
            game.Mounted?.ReleaseRider();
            game.Rescue();
        }

        void Look(Expedition game)
        {
            if(game.InOrbit) { Open=Felt=-20; Strain=0; return; }
            int world=OceanWorld.World;
            double radius=OceanWorld.Radius;
            var offset=game.Rotation*game.transform.position;
            double east=game.Latitude*radius+(game.Outside?offset.x:0), north=game.SurfaceAngle*radius+(game.Outside?offset.z:0);
            float altitude=game.Local.Position.y+(game.Outside?offset.y:0), ground=Mathf.Max(0,OceanWorld.Height(east,north));
            Open=WorldClimate.Celsius(world,east/radius,north/radius,ground,altitude,BinarySystem.Time);
            Felt=Open;
            // The drill room of the Turnstone has a roof and no floor. It is as hot as the shade.
            bool yard=!game.Outside && game.ObservedHull.Air.Airy && game.AirRoom==ShipAir.Room.Cargo;
            if(!game.Outside && !yard) { Strain=0; return; }
            if(yard)
            {
                if(OceanWorld.HasAir(world)) Felt=WorldClimate.Felt(Open,WorldClimate.Zone(world,east/radius,north/radius,ground).Celsius,1,0);
            }
            else if(game.Home.Indoors)
            {
                float power=game.Home.Here?.Power.Share??0;
                Felt=Mathf.Lerp(Mathf.Lerp(Open,20,.5f),20,power);
            }
            else if(OceanWorld.HasAir(world))
            {
                float mean=WorldClimate.Zone(world,east/radius,north/radius,ground).Celsius;
                var sun=game.Sun;
                var chest=game.transform.position+game.transform.up*1.2f;
                bool shade=sun.Direction.y<=0 || Physics.Raycast(chest,Quaternion.Inverse(game.Rotation)*sun.Direction,120,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float roof=1-Mathf.Clamp01(GroundLedger.Sky(east,altitude+1.2f,north));
                // Water to the hips cools the suit like a tunnel does.
                roof=Mathf.Max(roof,Mathf.InverseLerp(.3f,1.1f,Mathf.Max(game.Feet?.Water??0,game.Waters.Eye>0?2:0)));
                Felt=WorldClimate.Felt(Open,Mathf.Max(mean,-60),shade && sun.Direction.y>0?1:0,roof);
            }
            // Nothing carries heat to a suit where there is no air, only the ground
            // under the boots and the light itself.
            Strain=WorldClimate.Strain(Felt)*(OceanWorld.HasAir(world)?1:.2f);
        }
    }
}
