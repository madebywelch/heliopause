using UnityEngine;

namespace Heliopause
{
    // Heat and cold on whoever is out there, with a suit and without one. A suit
    // holds them off and pays for it in air. Past its limit the body follows within
    // minutes: sight swims, the legs go slow, and at last he faints and wakes up in
    // safety. Shade, a tunnel, water, the ship or a home with power bring relief.
    // Nothing is forbidden.
    internal sealed class Elements
    {
        // Celsius beyond its range that keep a suit fully at work, and the part of
        // that work it can go on with for good.
        const float Heater=25, Limit=.75f;
        // Seconds from well to fainting on Ochre's noon in a suit, and back to well in comfort.
        const float Rate=1f/(1.7f*170), Relief=1f/100;
        // Degree seconds a body stands without a suit.
        const float Endurance=5700;
        // Open space, and what bare ground gives and takes where no air carries it. A
        // vacuum takes heat away slowly.
        const float Space=-25, Thin=.45f;
        internal float HullOutside { get; private set; }=ShipAir.Comfort;

        // Celsius on open ground here, what waits outside the door, and what reaches the suit or the skin.
        internal float Open { get; private set; }=12;
        internal float Outdoors { get; private set; }=12;
        internal float Felt { get; private set; }=ShipAir.Comfort;
        // From none to 3. Over Limit the suit loses.
        internal float Strain { get; private set; }
        // From -1, frozen, over 0, well, to 1, out from the heat.
        internal float Warmth { get; private set; }
        internal float Body => Mathf.Abs(Warmth);
        internal bool Hot => Warmth>0;
        // Air that cooling or heating costs, over the usual breath.
        internal float Drain => Mathf.Min(.9f,.45f*Strain);
        // Part of the usual pace that the legs still give.
        internal int Fortitude;
        internal float Vigour => Mathf.Lerp(1,.45f,Mathf.InverseLerp(PilotEffects.SlowAt(Fortitude),1,Body));
        internal float Haze => Mathf.InverseLerp(.3f,1,Body);

        float next, hush;
        bool yard;
        internal string Warning { get; private set; }

        internal static float Work(Outfit worn,float celsius) => Mathf.Min(3,Mathf.Abs(Outfits.Beyond(worn,celsius))/Heater);
        // The suit cannot go on like this.
        internal static bool Loses(Outfit worn,float celsius) => Work(worn,celsius)>Limit;

        internal void Tick(Expedition game,float dt)
        {
            if(!(dt>0) || game.AtTitle || game.Lost) return;
            Fortitude=game.PilotRanks().fortitude;
            if((next-=dt)<=0) { next=.5f; Look(game); }
            float push=Step(game.Outfit,Felt,dt);
            hush-=dt;
            bool bare=game.Outfit==Outfit.None;
            if(push<=0) Warning=null;
            else if(hush<=0 && Warning==null && (!bare || Body>.1f))
            {
                bool hot=Felt>Outfits.Of(game.Outfit).High;
                if(!game.Forewarned) Warning=bare ? hot?"You are getting too hot without a suit":"You are getting cold without a suit" :
                    (hot?"The heat":"The cold")+" is more than the suit can take. "+(!game.Outside && !yard ? "Shut the ship" : hot?"Find shade or go inside":"Find shelter or go inside");
            }
            if(Body>=1) game.Faint(Hot?"The heat was too much.":"The cold was too much.");
        }

        internal float Step(Outfit outfit,float felt,float dt)
        {
            float beyond=Outfits.Beyond(outfit,felt), push;
            bool bare=outfit==Outfit.None;
            Strain=bare ? 0 : Work(outfit,felt);
            push=bare ? Mathf.Abs(beyond)/Endurance : Mathf.Max(0,Strain-Limit)*Rate;
            if(push>0) Warmth=Mathf.Clamp(Warmth+Mathf.Sign(beyond)*push*dt,-1,1);
            else Warmth=Mathf.MoveTowards(Warmth,0,dt*Relief*(1-Strain/Limit));
            return push;
        }

        // Weak, but well enough to stay awake.
        internal void Revive()
        {
            Warmth=Mathf.Clamp(Warmth,-.5f,.5f);
            next=0;
            // First he reads what happened.
            hush=6;
            Warning=null;
        }

        void Look(Expedition game)
        {
            int world=OceanWorld.World;
            bool space=game.InOrbit, airy=!space && OceanWorld.HasAir(world);
            double radius=OceanWorld.Radius;
            var offset=game.Rotation*game.transform.position;
            double east=game.Latitude*radius+(game.Outside?offset.x:0), north=game.SurfaceAngle*radius+(game.Outside?offset.z:0);
            float altitude=game.Local.Position.y+(game.Outside?offset.y:0), ground=space ? 0 : Mathf.Max(0,OceanWorld.Height(east,north));
            Open=space ? -20 : WorldClimate.Celsius(world,east/radius,north/radius,ground,altitude,BinarySystem.Time);
            Outdoors=space ? Space : airy ? Open : 12+(Open-12)*Thin;
            // A walker can be far from the parked ship.
            HullOutside=Outdoors;
            if(game.Outside && !space)
            {
                float deck=Mathf.Max(0,OceanWorld.Height(game.Latitude*radius,game.SurfaceAngle*radius));
                float air=WorldClimate.Celsius(world,game.Latitude,game.SurfaceAngle,deck,game.Local.Position.y,BinarySystem.Time);
                HullOutside=airy ? air : 12+(air-12)*Thin;
            }
            // The drill room of the Turnstone has a roof and no floor. It is as hot as the shade.
            yard=!game.Outside && game.ObservedHull.Air.Airy && game.AirRoom==ShipAir.Room.Cargo;
            float mean=airy ? WorldClimate.Zone(world,east/radius,north/radius,ground).Celsius : 0;
            if(yard) Felt=airy ? WorldClimate.Felt(Open,mean,1,0) : Outdoors;
            else if(!game.Outside) Felt=game.Atmosphere.Pressure(game.AirRoom)<2 ? Space : game.Atmosphere.Celsius(game.AirRoom);
            else if(game.Home.Gas is HomeAir.Gas gas)
                Felt=Within((float)gas.Celsius,(float)gas.Pressure,gas.Exposed);
            else if(airy)
            {
                var sun=game.Sun;
                var chest=game.transform.position+game.transform.up*1.2f;
                bool daylight=sun.Direction.y>0;
                bool shade=daylight && Physics.Raycast(chest,Quaternion.Inverse(game.Rotation)*sun.Direction,120,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float roof=1-Mathf.Clamp01(GroundLedger.Sky(east,altitude+1.2f,north));
                float water=Mathf.InverseLerp(.3f,1.1f,Mathf.Max(game.Feet?.Water??0,game.Waters.Eye>0?2:0));
                Felt=WorldClimate.Felt(Open,Mathf.Max(mean,-60),shade?1:0,roof,daylight,water);
                if(world==2 && game.Fauna?.Hearths is { } homes)
                    Felt=Mathf.Lerp(Felt,25,homes.Warmth(game.transform.position));
            }
            else Felt=Outdoors;
        }

        // A room is as warm as its heater makes it, until the air goes or a door stands open.
        float Within(float room,float pressure,bool exposed) => pressure<2 ? Space : exposed ? Mathf.Lerp(room,Outdoors,.6f) : room;
    }
}
