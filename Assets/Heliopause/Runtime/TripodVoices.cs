using UnityEngine;
using State=Heliopause.GroundBore.State;

namespace Heliopause
{
    // The tripod works while the player is elsewhere, so its rhythm names the ground:
    // slow dull thuds in soil, fast dry chatter in stone, even ringing blows in ore.
    // A driller reads the string the same way (Shuter and Teasdale, USGS TWRI 2-F1, 1989).
    // The motor sags under each blow, so the rhythm survives a hull that takes the treble.
    internal sealed class TripodVoices
    {
        // Its cable is 30 m long, so aboard the ship it is still well inside the reach.
        const float Near=10, Fade=80, Reach=120;
        // A shut hull takes 6 dB and the treble. Weather loses 17 there, but this has to
        // tell him at the helm what his drill is in.
        const float Hull=.5f, HullTone=2400;
        const float Hum=.3f, Start=.12f, Rundown=.25f;
        readonly Expedition game;
        readonly VesselAudio owner;
        readonly AudioSource motor, bit;
        readonly AudioLowPassFilter air;
        readonly Takes earth=new("Outdoors/BitEarth",3), rock=new("Outdoors/BitRock",3), ore=new("Outdoors/BitOre",3);
        readonly System.Random uneven=new(31);
        Takes last;
        float repeatUntil, spin, knock, next, gain;

        internal TripodVoices(Expedition game,VesselAudio owner)
        {
            this.game=game;
            this.owner=owner;
            var place=new GameObject("Tripod");
            place.transform.SetParent(owner.transform,false);
            AudioSource Voice()
            {
                var source=owner.Own(place.AddComponent<AudioSource>());
                (source.playOnAwake,source.volume,source.spatialBlend,source.dopplerLevel,source.minDistance)=(false,0,1,0,Near);
                return source;
            }
            motor=Voice();
            motor.loop=true;
            motor.clip=Resources.Load<AudioClip>("Outdoors/DrillMotor");
            bit=Voice();
            // The filter goes on last, see VesselAudio.Awake.
            air=place.AddComponent<AudioLowPassFilter>();
        }

        // Where it stands and what the air, a home or the hull leave of it.
        bool Hear(in Perch site)
        {
            gain=0;
            if(!site.Locate(game,out var pose)) return false;
            float distance=Vector3.Distance(pose.position,game.eyes.transform.position);
            float density=game.weather.LocalAir.Density;
            var home=game.Home.Reach(pose.position);
            float exposure=game.Outside || game.Exterior ? 1 : StormAudio.Aperture(game);
            gain=game.Settings.engine*Hearing.Level(density)*owner.Others*owner.Yield*Mathf.InverseLerp(Reach,Fade,distance)*
                home.Gain*Mathf.Lerp(Hull,1,exposure);
            motor.transform.position=pose.position;
            float cutoff=Hearing.Cutoff(distance,density,game.Outside?game.Visor.Worn:0);
            air.cutoffFrequency=Mathf.Min(home.Cutoff,Mathf.Lerp(Mathf.Min(HullTone,cutoff),cutoff,exposure*exposure));
            bit.volume=gain;
            return gain>0;
        }

        // Seconds between blows, their level beside the hit that ends a metre, and the motor's pace.
        (Takes family,float gap,float level,float pace) Ground(Matter contact) => contact switch
        {
            Matter.Soil=>(earth,.5f,.60f,.97f),
            Matter.Rock=>(rock,.125f,.55f,.90f),
            _=>(ore,.25f,.60f,.84f)
        };

        internal void Tick(float dt)
        {
            var tripod=game.Cutter?.Tripod;
            // A tripod left on another world keeps its last state.
            bool running=tripod!=null && tripod.Site.World==OceanWorld.World && tripod.Status is State.Feeding or State.Sorting;
            if(!running && spin==0) return;
            if(tripod!=null && !Hear(tripod.Site)) { Stop(); return; }
            spin=Mathf.MoveTowards(spin,running?1:0,dt/(running?Start:Rundown));
            if(spin==0) { motor.Stop(); return; }
            float pace=1.05f;
            // What the next metre holds is known when it is cut. Until then the bit
            // stands on the last one, as the prompt says.
            if(running && tripod.Status==State.Feeding && tripod.Bore.Contact!=Matter.Air)
            {
                var ground=Ground(tripod.Bore.Contact);
                pace=ground.pace;
                next-=dt;
                if(next<=0)
                {
                    next=ground.gap*(.9f+.2f*(float)uneven.NextDouble());
                    Blow(ground.family,ground.level);
                }
            }
            knock*=Mathf.Exp(-dt/.05f);
            motor.pitch=Mathf.Lerp(motor.pitch,pace*(.6f+.4f*spin),1-Mathf.Exp(-12*dt));
            motor.volume=Hum*gain*spin*(1-.5f*knock);
            if(!motor.isPlaying && motor.clip && owner.Playing<VesselAudio.Voices) motor.Play();
        }

        void Blow(Takes family,float level)
        {
            if(!bit.isPlaying && owner.Playing>=VesselAudio.Voices) return;
            var clip=family.Next();
            if(!clip) return;
            bit.Strike(clip,level);
            knock=1;
        }

        // A metre is through. The first of a new kind is the loudest.
        internal void Cut(int world,Unity.Mathematics.double3 collar,Matter contact)
        {
            if(!owner.Listening || game.AtTitle) return;
            var site=new Perch { World=world, East=collar.x, Level=(float)collar.y, North=collar.z, Pose=Quaternion.identity };
            if(!Hear(site)) return;
            var ground=Ground(contact);
            // One metre per second, with up to two more seconds to sort a lump.
            bool same=last==ground.family && Time.time<repeatUntil;
            last=ground.family;
            repeatUntil=Time.time+4;
            next=ground.gap;
            Blow(ground.family,same?.7f:1);
        }

        internal void Stop()
        {
            motor.Stop();
            bit.Stop();
            spin=knock=next=0;
            last=null;
        }
    }
}
