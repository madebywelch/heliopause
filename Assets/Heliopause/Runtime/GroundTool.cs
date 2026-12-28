using System;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A first cutter to feel the ground with, not the final tool. Hold G to
    // cut where you look and X to pour the spoil back.
    sealed class GroundTool : IDisposable
    {
        const float Cutter=.8f, Range=4.2f, Join=2.2f, Scoop=.6f;
        internal const float Full=40, Deepest=100;
        readonly Expedition game;
        readonly AudioSource voice, slide;
        readonly AudioClip[] rock=new AudioClip[3], soil=new AudioClip[3];
        Light lamp, spot;
        double3? last;
        float next, quiet, hopper;
        // A wish that has not been answered yet. The next one can wait for it.
        bool asking;
        internal float Hopper => hopper;
        // Empty hands on open ground.
        internal bool Free => game.Outside && !game.InOrbit && game.Seat==Expedition.Station.Walking && game.Pack.Held==Inventory.Tool.None;

        internal static uint Clock(Expedition game) => (uint)Math.Max(0,game.EcologyTime);

        internal GroundTool(Expedition game)
        {
            this.game=game;
            GroundJudge.Veto=Veto;
            AudioSource Voice(string name)
            {
                var source=new GameObject(name).AddComponent<AudioSource>();
                source.playOnAwake=false;
                source.spatialBlend=1;
                source.minDistance=2;
                source.maxDistance=60;
                return source;
            }
            voice=Voice("Cutter");
            slide=Voice("Sliding earth");
            for(int i=0;i<3;i++)
            {
                rock[i]=Resources.Load<AudioClip>("Footsteps/Rock"+(i+1));
                soil[i]=Resources.Load<AudioClip>("Footsteps/ScuffLoose"+(i+1));
            }
        }

        public void Dispose()
        {
            if(voice) UnityEngine.Object.Destroy(voice.gameObject);
            if(slide) UnityEngine.Object.Destroy(slide.gameObject);
            if(lamp) UnityEngine.Object.Destroy(lamp.gameObject);
            if(spot) UnityEngine.Object.Destroy(spot.gameObject);
            GroundJudge.Veto=null;
            GroundJudge.Reset();
        }

        // What a tool in one pair of hands can do. A guest's client can send
        // anything, so the owner of the ground holds every wish against this.
        // Lag has moved the pilot on by a step or two since he aimed.
        internal static bool Allowed(in GroundChange wish,double3 eye,float hopper,int? world=null)
        {
            const float slack=1.5f;
            double turn=2*Math.PI*RadiusOf(world??World), far=wish.X+wish.Run.x-eye.x, away=Math.IEEERemainder(wish.Z+wish.Run.z-eye.z,turn);
            double near=wish.X-eye.x, beside=Math.IEEERemainder(wish.Z-eye.z,turn);
            double Length(double x,double y,double z) => Math.Sqrt(x*x+y*y+z*z);
            float run=math.length(wish.Run);
            if(Length(near,wish.Y-eye.y,beside)>Range+slack || Length(far,wish.Y+wish.Run.y-eye.y,away)>Range+Join+slack) return false;
            return wish.Kind==GroundKind.Dig ? !wish.Level && wish.Radius<=Cutter+.01f && run<=Join+.02f :
                run<.01f && GroundJudge.Volume(wish.Radius,0)<=Math.Min(Scoop*1.05f,hopper*1.02f);
        }

        // Earth must not land on a pilot, a ship or a freight terminal, and
        // nobody digs the ground away from under a terminal.
        string Veto(int world,GroundChange change)
        {
            if(LandingSite.Freight is FreightRoute depots)
            {
                // The bank of a deep cut slides from further away than its girth.
                float wide=change.Radius;
                if(change.Kind==GroundKind.Dig && depots.Clear(change.X,change.Z,GroundChange.MaxRun)) wide=Mathf.Max(wide,GroundLedger.Shape(world,change).side);
                for(int i=0;i<=4;i++)
                    if(depots.Clear(change.X+change.Run.x*.25*i,change.Z+change.Run.z*.25*i,wide)) return "Freight terminals stay clear";
            }
            if(change.Kind==GroundKind.Dig)
                return IntactHeight(change.X,change.Z)-change.Y-Mathf.Min(0,change.Run.y)>Deepest?"The cutter goes no deeper than 100 m":null;
            float tan=math.tan(GroundField.Heap);
            float Rise(double x,double y,double z)
            {
                var q=new float2((float)(x-change.X),(float)Math.IEEERemainder(z-change.Z,2*Math.PI*Radius));
                float run=math.lengthsq(change.Run.xz), t=run>0?math.saturate(math.dot(q,change.Run.xz)/run):0;
                float down=math.length(q-change.Run.xz*t);
                return down>change.Radius?float.MinValue:change.Y-down*tan-(float)y;
            }
            bool Near(double x,double z) => Math.Abs(x-change.X)<40 && Math.Abs(Math.IEEERemainder(z-change.Z,2*Math.PI*Radius))<40;
            string Around(double x,double y,double z,Quaternion pose,Vector3 feet,bool outside,ShipType ship,float ramp,float slope)
            {
                if(!Near(x,z)) return null;
                var p=pose*feet;
                // A heap that starts over his head lies on a roof.
                if(outside && Rise(x+p.x,y+p.y,z+p.z)>.35f && change.Y-change.Radius*tan<y+p.y+1.8) return "Step back to pour here";
                foreach(var station in Kestrel.Active ? ship.Form.Stations : LandingSupport.Stations)
                {
                    p=pose*station;
                    if(Rise(x+p.x,y+p.y,z+p.z)>-.15f) return "Too close to a ship";
                }
                foreach(var foot in ship.Gear?.Feet ?? LandingGear.Feet)
                {
                    p=pose*foot;
                    if(Rise(x+p.x,y+p.y,z+p.z)>.25f) return "Too close to a ship";
                }
                // Nor on a stern ramp that is down, where a heap from one pair of
                // hands is hardly a metre wide.
                var (sill,tip)=ramp>.5f ? SternGate.Line(ship,ramp,slope) : default;
                for(int i=1;i<=20 && ramp>.5f;i++)
                for(int side=-3;side<=3;side++)
                {
                    p=pose*(Vector3.Lerp(sill,tip,.05f*i)+Vector3.right*(.63f*side));
                    if(Rise(x+p.x,y+p.y,z+p.z)>.02f) return "Too close to a ship";
                }
                return null;
            }
            if(!game.InOrbit && Around(game.Latitude*Radius,game.Local.Position.y,game.SurfaceAngle*Radius,game.Rotation,
                game.transform.position,game.Outside,game.Hull,game.CargoRamp?.Progress??0,game.CargoRamp?.SlopeDegrees??0) is string own) return own;
            if(game.Crew?.Active!=true) return null;
            foreach(var pilot in game.Crew.Pilots)
            {
                if(pilot.Peer==game.Crew.LocalPeer || game.Crew.Pilot(pilot.Aboard) is not CrewPilot deck) continue;
                var f=deck.Frame;
                if(f.World==world && !f.Orbit && !f.InTransfer && Around(f.Latitude*Radius,f.Altitude,f.Longitude*Radius,f.Rotation,
                    pilot.Frame.Feet,pilot.Frame.Outside,deck.Hull,f.RampProgress,f.RampSlope) is string reason) return reason;
            }
            return null;
        }

        internal void Tick(Hands hands,float dt)
        {
            GroundJudge.Tick();
            bool free=Free;
            Lamp(free);
            if(free)
            {
                var feet=game.Rotation*game.transform.position;
                GroundLedger.Warm(game.Latitude*Radius+feet.x,game.SurfaceAngle*Radius+feet.z);
            }
            bool cut=free && hands?.Held(Act.Dig)==true, pour=free && hands?.Held(Act.Pour)==true && !cut;
            if(!cut) last=null;
            var eye=game.eyes.transform;
            RaycastHit hit=default;
            bool found=(cut || pour) && Physics.Raycast(eye.position,eye.forward,out hit,14,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                GroundBed.Terrain(hit.collider), reach=found && hit.distance<=Range;
            Aim(found,reach,eye,hit.distance);
            if(!cut && !pour || asking || Time.time<next) return;
            next=Time.time+.5f;
            if(!reach)
            {
                Hint(found?"Out of reach":"Aim at the ground");
                return;
            }
            var p=game.Rotation*(hit.point+eye.forward*(cut?.12f:0));
            double x=game.Latitude*Radius+p.x, z=game.SurfaceAngle*Radius+p.z, y=game.Local.Position.y+(double)p.y;
            bool guest=GroundLog.Guest;
            GroundChange wish;
            if(cut)
            {
                // Join up with the last bite, so a sweep of the hand is one groove.
                var here=new double3(x,y,z);
                var run=last is double3 old && math.distance(old,here)<Join?(float3)(old-here):float3.zero;
                last=here;
                wish=new GroundChange(GroundKind.Dig,x,y,z,run,Cutter,Clock(game));
            }
            else if(hopper<=.02f)
            {
                Hint("Hopper empty");
                return;
            }
            else wish=GroundJudge.Heap(x,y,z,Mathf.Min(hopper,Scoop),0,0,Clock(game));
            if(guest)
            {
                // The answer comes from the host. The tool is heard at once.
                GroundLedger.Submit(wish);
                Play(cut?voice:slide,cut?rock:soil,hit.point,.6f,cut?.55f:.8f);
                return;
            }
            asking=true;
            var at=hit.point;
            GroundJudge.Ask(World,wish,got=>
            {
                asking=false;
                Told(got,Bank(ref hopper,got),wish.Kind,at);
            });
        }

        // Firm ground takes up more room once it is broken. Spoil already does.
        internal static float Bank(ref float hopper,in GroundJudge.Yield got) =>
            hopper=Mathf.Clamp(hopper+(got.soil+got.rock+got.ore)*GroundJudge.Bulk+got.spoil-got.poured,0,Full);

        // The host has judged a stroke of this pilot and says what it gave.
        internal void Receipt(in GroundJudge.Yield got,float held,GroundKind kind)
        {
            hopper=held;
            if(got.Volume+got.poured<=0) Told(got,held,kind,game.eyes.transform.position+game.eyes.transform.forward*2);
            else if(got.ore>.01f) Find(got);
        }

        void Told(in GroundJudge.Yield got,float held,GroundKind kind,Vector3 point)
        {
            if(got.refusal!=null) { Hint(got.refusal); return; }
            if(kind==GroundKind.Fill)
            {
                if(got.poured>0) Play(slide,soil,point,.7f,.8f);
                else Hint("No room to pour here");
                return;
            }
            if(got.Volume<=0)
            {
                // The blade runs free. Say so, or the tool seems to be broken.
                Play(voice,rock,point,.25f,1.7f);
                Hint("Nothing left to cut here. Move the tool");
                return;
            }
            bool hard=got.rock+got.ore>got.soil+got.spoil;
            Play(voice,hard?rock:soil,point,hard?.8f:.65f,hard?.62f:.55f);
            // A bank that lets go is heard after the bite that undercut it.
            if(got.soil+got.spoil>.5f) Play(slide,soil,point,Mathf.Clamp01(.3f+.2f*got.soil),.42f,.25f);
            if(got.ore>.01f) Find(got);
            else if(held>=Full) Hint("Hopper full. X pours it out");
        }

        void Find(in GroundJudge.Yield got) =>
            Said?.Invoke(FormattableString.Invariant($"{Ore.Of(got.best).Name}, {got.ore:0.00} m3 at {100*got.grade:0}% grade"));

        void Hint(string text)
        {
            if(text.Length==0 || Time.time<quiet) return;
            quiet=Time.time+2.5f;
            Said?.Invoke(text);
        }

        internal event Action<string> Said;

        // A narrow beam shows how wide the cutter bites and whether it reaches.
        void Aim(bool on,bool reach,Transform eye,float distance)
        {
            if(!spot)
            {
                if(!on) return;
                spot=new GameObject("Cutter beam").AddComponent<Light>();
                spot.type=LightType.Spot;
                spot.transform.SetParent(eye,false);
            }
            if(spot.enabled!=on) spot.enabled=on;
            if(!on) return;
            spot.range=distance+4;
            spot.spotAngle=2*Mathf.Atan2(Cutter,Mathf.Max(.8f,distance))*Mathf.Rad2Deg;
            spot.innerSpotAngle=spot.spotAngle*.92f;
            spot.intensity=6*distance*distance;
            spot.color=reach?new Color(.55f,.85f,1):new Color(1,.16f,.08f);
        }

        void Play(AudioSource source,AudioClip[] set,Vector3 point,float volume,float pitch,float delay=0)
        {
            source.transform.position=point;
            source.clip=set[UnityEngine.Random.Range(0,set.Length)];
            if(!source.clip) return;
            source.pitch=pitch*UnityEngine.Random.Range(.92f,1.08f);
            source.volume=volume*game.Settings.cues;
            source.PlayDelayed(delay);
        }

        // The work light comes on by itself where the sky no longer reaches.
        void Lamp(bool free)
        {
            var eye=game.eyes.transform;
            var p=game.Rotation*eye.position;
            bool dark=free && GroundLedger.Cover(game.Latitude*Radius+p.x,game.Local.Position.y+p.y,game.SurfaceAngle*Radius+p.z)>.8f;
            if(!lamp)
            {
                if(!dark) return;
                lamp=new GameObject("Work light").AddComponent<Light>();
                lamp.type=LightType.Spot;
                lamp.range=22;
                lamp.spotAngle=112;
                lamp.innerSpotAngle=30;
                lamp.intensity=26;
                lamp.color=new Color(1,.93f,.82f);
                lamp.transform.SetParent(eye,false);
                lamp.transform.localPosition=new Vector3(.16f,.12f,.1f);
            }
            if(lamp.enabled!=dark) lamp.enabled=dark;
        }
    }
}
