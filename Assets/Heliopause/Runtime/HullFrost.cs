using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public sealed partial class HullDamage
    {
        internal IceLoad Ice;
        internal DriftRecord Drift;
    }

    // Driven snow on the ship, in her own axes. Known tells a hull that is bare from
    // one that nobody has looked at yet, as in every save from before this.
    [Serializable]
    internal struct DriftRecord
    {
        public bool Known;
        public DriftLoad Load;
        // Downwind while most of the snow came, and before the wind turned. Without
        // them Snow.hlsl cannot show what an older wind has left.
        public Vector3 Way, Turned;

        internal readonly bool Valid
        {
            get
            {
                for(int i=0;i<4;i++) if(!(Load.Sides[i] is >=0 and <=1)) return false;
                return Way.sqrMagnitude<1.01f && Turned.sqrMagnitude<1.01f;
            }
        }
    }

    // Coverage of the cold skin and the independently heated drive jackets.
    // Integrate deposition on bare metal and ablation on ice analytically so
    // fast-forward and long frames cannot overshoot the available surface.
    internal struct IceLoad
    {
        internal float Hull {get;private set;}
        internal float Engines {get;private set;}
        internal ushort Packed => (ushort)((int)Math.Round(Hull*255) | (int)Math.Round(Engines*255)<<8);
        internal IceLoad(ushort packed)
        {
            Hull=(packed&255)/255f;
            Engines=(packed>>8)/255f;
        }

        static float Film(float ice,float dt,float deposit,float melt)
        {
            float rate=deposit+melt;
            if(rate<=0) return ice;
            double equilibrium=deposit/rate;
            return (float)(equilibrium+(ice-equilibrium)*Math.Exp(-dt*rate));
        }

        internal void Advance(float dt,float frost,float moisture,float density,float flux,float drive,float sunlight=0)
        {
            if(!(dt>0) || !float.IsFinite(dt+frost+moisture+density+flux+drive+sunlight)) return;
            float cold=Math.Clamp(frost,0,1);
            float air=Math.Clamp(density,0,1);
            float heat=Math.Clamp(flux,0,1);
            float engines=Math.Clamp(drive,0,1);
            float deposit=.038f*cold*Math.Clamp(moisture,0,1)*air*Math.Max(0,1-heat*9);
            // At Vesper in full sun, match driven snow in vacuum (.35 * .02 per second).
            float melt=.085f*air*(1-cold)+2.5f*heat+.007f*Math.Max(0,sunlight);
            Hull=Film(Hull,dt,deposit,melt);
            Engines=Film(Engines,dt,deposit*Math.Max(0,1-4*engines),melt+.85f*engines);
        }
    }

    // Snow that the wind has driven against something. It sticks to whatever looks
    // into the wind and stays there when the wind turns, until warmth, engines or a
    // gale take it. Four sides are enough: a wall between two of them has its share
    // of both.
    [Serializable]
    internal struct DriftLoad
    {
        // To +x, -x, +z and -z, from bare to 1.
        public Vector4 Sides;

        internal float Most => Mathf.Max(Mathf.Max(Sides.x,Sides.y),Mathf.Max(Sides.z,Sides.w));
        static Vector3 Side(int i) => i switch { 0=>Vector3.right, 1=>Vector3.left, 2=>Vector3.forward, _=>Vector3.back };

        // Air is how the wind passes, seen from the thing itself, in m/s.
        internal void Advance(float dt,float fall,Vector3 air,float celsius,float heat)
        {
            if(!(dt>0) || !float.IsFinite(fall+air.sqrMagnitude+celsius+heat)) return;
            air.y=0;
            float speed=air.magnitude;
            // Close to melting it clings best, and dry powder bounces off.
            float gain=SnowCover.Gain*.5f*Mathf.Clamp01(fall)*Mathf.Min(speed/6,2)*Mathf.Lerp(1,.65f,Mathf.InverseLerp(-3,-25,celsius));
            float loss=1.4f*SnowReading.Rise(26,70,speed)+.004f*Mathf.Max(0,celsius-.5f)+.35f*Mathf.Clamp01(heat);
            for(int i=0;i<4;i++)
            {
                float hit=speed>.5f ? Mathf.Max(0,Vector3.Dot(Side(i),-air/speed)) : 0, rate=gain*hit+loss;
                if(rate>1e-7f) Sides[i]=Mathf.Clamp01((float)(gain*hit/rate+(Sides[i]-gain*hit/rate)*Math.Exp(-rate*dt)));
                if(Sides[i]<.002f && gain<=0) Sides[i]=0;
            }
        }

        // What a storm has left that was here for longer than anybody watched.
        internal static DriftLoad After(Vector3 air,float depth)
        {
            var load=new DriftLoad();
            air.y=0;
            float speed=air.magnitude;
            if(speed>.5f) for(int i=0;i<4;i++) load.Sides[i]=Mathf.Clamp01(depth*Mathf.Min(speed/9,1))*Mathf.Max(0,Vector3.Dot(Side(i),-air/speed));
            return load;
        }

        // The same snow on the sides of the scene, for something that is turned in it.
        internal Vector4 Seen(Quaternion pose)
        {
            var back=Quaternion.Inverse(pose);
            var seen=Vector4.zero;
            for(int i=0;i<4;i++)
            {
                var d=back*Side(i);
                float x=d.x*d.x, z=d.z*d.z;
                seen[i]=(x*(d.x>0?Sides.x:Sides.y)+z*(d.z>0?Sides.z:Sides.w))/Mathf.Max(.01f,x+z);
            }
            return seen;
        }

        // Five bits for each side, for the renderers of whatever travels.
        internal static uint Pack(Vector4 seen)
        {
            uint bits=0;
            for(int i=0;i<4;i++) bits|=(uint)Mathf.RoundToInt(31*Mathf.Clamp01(seen[i]))<<5*i;
            return bits;
        }
    }

    // Hoar and driven snow on the ship of this player and on everything that stands
    // on the ground. Snow.hlsl paints both into the surface itself.
    internal sealed class HullFrost : IDisposable
    {
        static readonly int Hull=Shader.PropertyToID("_HullDrift"), Hoar=Shader.PropertyToID("_HullHoar"),
            Land=Shader.PropertyToID("_LandDrift"), Old=Shader.PropertyToID("_DriftWay");
        DriftLoad land;
        Habitat climate;
        RainShelter before;
        // The older wind that the picture was taken for.
        Vector3 pictured;
        int world=-1, taken=-1;
        float refresh, warm;
        bool met;

        // Snow or ice lies on the ship, so the pictures of her from outside are needed.
        internal static bool Any { get; private set; }

        void Weather(Expedition game,float dt,float flux)
        {
            var air=game.weather.Airflow;
            float height=game.Altitude;
            float damp=0;
            float density=game.InOrbit?0:air.Density;
            if(density>0 && height<air.CloudTop+300)
            {
                refresh-=dt;
                if(refresh<=0 || world!=OceanWorld.World)
                {
                    world=OceanWorld.World;
                    refresh=.5f;
                    double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
                    float ground=Math.Max(0,OceanWorld.Height(east,north));
                    climate=Habitat.Sample(east,north,ground,Vector3.up);
                }
                float mist=air.Coverage*Mathf.InverseLerp(air.CloudBase-200,air.CloudBase+100,height);
                float dew=Mathf.InverseLerp(.27f,.72f,climate.Moisture)*(1-Mathf.InverseLerp(0,600,height-climate.Ground));
                damp=Math.Max(Math.Max(air.Rain,mist),game.Afloat?1:dew*.8f)*
                    (1-Mathf.InverseLerp(air.CloudTop,air.CloudTop+300,height));
            }
            else
            {
                // Above the wet layer the last sampled ground temperature
                // no longer applies.
                refresh=0;
                density=0;
            }
            float sunlight=game.InOrbit ? game.Sun.Flux/SolarSystem.ReferenceFlux : 0;
            game.damage.Ice.Advance(dt,climate.Zone.Frost,damp,density,flux,.25f*game.EngineSpool+.75f*game.Output,sunlight);
        }

        internal void Tick(Expedition game,float dt,float flux)
        {
            if(game.AtTitle || !game.damage) return;
            var crew=game.Crew;
            bool aboard=crew?.Visiting==true;
            if(!aboard && (!game.Halted || crew?.Active==true)) Weather(game,dt,flux);
            var captain=aboard ? crew.Get<CrewDamage>()?.For(crew.Me.Aboard) : null;
            var ice=aboard ? new IceLoad(captain?.Ice??0) : game.damage.Ice;
            Drive(game,dt,flux,aboard);
            var load=aboard ? captain?.Snow??default : game.damage.Drift.Load;
            Shelter(game,aboard ? captain?.Turned??default : game.damage.Drift.Turned);
            if(game.damage.Surveying) Show(default,default,default,0);
            else Show(ice,load.Sides,land.Seen(Quaternion.Inverse(game.Rotation)),warm);
        }

        // The deck is the scene, and the world turns around it.
        void Drive(Expedition game,float dt,float flux,bool aboard)
        {
            var snow=game.weather.Snow;
            if(snow==null) return;
            var air=game.weather.Airflow;
            var level=Quaternion.Inverse(game.Rotation);
            bool aloft=game.InOrbit || air.Density<=0, parked=game.FreightLanded;
            float fall=aloft ? 0 : snow.Air.Fall, celsius=aloft ? -40 : snow.Air.Celsius;
            var past=aloft ? Vector3.zero : level*((parked ? air.SurfaceWind : air.Wind)-game.Local.Velocity);
            ref var drift=ref game.damage.Drift;
            // Whoever wakes up or arrives in the snow finds what it has done so far.
            // A ship that came with her own snow keeps it.
            float depth=Mathf.Min(1,snow.Lying);
            if(!met && snow.Lying>0)
            {
                met=true;
                land=DriftLoad.After(air.SurfaceWind,depth);
            }
            else if(!parked) land=DriftLoad.After(air.SurfaceWind,depth);
            warm=Mathf.MoveTowards(warm,Mathf.Clamp01(.25f*game.EngineSpool+.75f*game.Output),dt/20);
            land.Advance(dt,snow.Air.Fall,air.SurfaceWind,snow.Air.Celsius,0);
            if(aboard) return;
            if(!drift.Known && snow.Lying>0)
            {
                if(parked) drift.Load=DriftLoad.After(past,depth);
                drift.Known=true;
            }
            drift.Load.Advance(dt,fall,past,celsius,aloft ? .02f : EntryHeat.Heating(past.magnitude,air.Density)*8+flux);
            // Until the ground is known, a trace of new snow says nothing about the old.
            drift.Known|=snow.Ready && drift.Load.Most>0;
            Turn(ref drift,past);
        }

        // The pictures from upwind know the wind of now. What an older one has left
        // needs the shelter of its own time.
        static void Turn(ref DriftRecord drift,Vector3 past)
        {
            past.y=0;
            if(drift.Load.Most<.01f) { drift.Way=drift.Turned=default; return; }
            if(past.sqrMagnitude>=1)
            {
                past.Normalize();
                if(drift.Way==default) drift.Way=past;
                if(Vector3.Dot(drift.Way,past)<.82f) (drift.Turned,drift.Way)=(drift.Way,past);
                else drift.Way=Vector3.Slerp(drift.Way,past,.002f).normalized;
            }
        }

        void Shelter(Expedition game,Vector3 turned)
        {
            if(turned==default)
            {
                pictured=default;
                Shader.SetGlobalVector(Old,default);
                return;
            }
            var contact=game.weather.Contact;
            if(!contact || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            before??=new RainShelter(contact.GetComponent<ParticleSystemRenderer>().sharedMaterial,"_DriftLee","_DriftToLee");
            if(taken==contact.Version && pictured==turned) return;
            (taken,pictured)=(contact.Version,turned);
            before.Draw((turned*.835f-(Quaternion.Inverse(game.Rotation)*Vector3.up)*.55f).normalized,contact.Catchment);
            Shader.SetGlobalVector(Old,new Vector4(turned.x,turned.y,turned.z,1));
        }

        internal static void Show(IceLoad ice,Vector4 hull,Vector4 land,float drives)
        {
            Any=ice.Packed!=0 || hull!=Vector4.zero;
            Shader.SetGlobalVector(Hoar,new Vector4(ice.Hull,ice.Engines,drives,0));
            Shader.SetGlobalVector(Hull,hull);
            Shader.SetGlobalVector(Land,land);
        }

        public void Dispose()
        {
            Show(default,default,default,0);
            before?.Dispose();
            before=null;
        }
    }
}
