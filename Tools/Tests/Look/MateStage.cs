using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // Looks at a frame once everything in it has its final place.
    [DefaultExecutionOrder(32000)]
    public sealed class Afterwards : MonoBehaviour
    {
        public Action Then;
        void LateUpdate() { var then=Then; Then=null; then?.Invoke(); }
    }

    // A crew mate outside, as another player sees them. One pilot plays the
    // walk and every frame of it is kept. Then it comes back through the wire
    // format as somebody else, while the player looks on from their own suit.
    // Compiled beside the game by render.sh.
    public sealed class MateStage : MonoBehaviour
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const int Mate=1, Others=4;
        Expedition game;
        readonly List<CrewFrame> reel=new();
        readonly Dictionary<string,int> marks=new();
        CrewDisplay display;
        CrewPilot[] pilots;
        bool taking;
        // Metres the mate's own ship stands off. Zero means they ride with the player.
        float apart;
        internal int At;
        public bool Playing;
        public string Trouble="";
        public int Length => reel.Count;
        public int Now => At;
        public int Mark(string name) => marks.TryGetValue(name,out int at)?at:-1;

        public static MateStage Open(Expedition game)
        {
            var stage=new GameObject("Mate stage").AddComponent<MateStage>();
            stage.game=game;
            return stage;
        }

        public void Take(bool on) => taking=on;
        public void Name(string mark) => marks[mark]=reel.Count;

        public void Play(string mark,float metres=0,int before=0)
        {
            At=Mathf.Clamp(marks[mark]-before,0,reel.Count-1);
            if(display==null)
            {
                display=new CrewDisplay(game);
                pilots=new CrewPilot[1+Mate+Others];
                for(int i=0;i<pilots.Length;i++) pilots[i]=new CrewPilot{Peer=i,Dock=i,Name="Pilot "+i,Ship=game.Hull.Id,Heard=true};
            }
            apart=metres;
        }

        static readonly CrewWire write=CrewWire.Writer(256), read=new();
        static CrewFrame Sent(CrewFrame from)
        {
            var to=new CrewFrame{Epoch=from.Epoch};
            for(int i=0;i<CrewFrame.Parts;i++)
            {
                CrewFrame.Walk((CrewFrame.Part)i,write.Write(),ref from);
                CrewFrame.Walk((CrewFrame.Part)i,read.Read(write.Written.ToArray()),ref to);
            }
            return to;
        }

        void LateUpdate()
        {
            if(taking) { reel.Add(game.CaptureShip()); return; }
            if(display==null) return;
            if(Playing) At=Mathf.Min(At+1,reel.Count-1);
            // A picture stops this ship. Another one would go on along its orbit.
            if(apart!=0 && !game.enabled) { display.Crowd(0); return; }
            Present(Playing?Time.captureDeltaTime>0?Time.captureDeltaTime:Time.unscaledDeltaTime:0);
        }

        void Present(float dt)
        {
            var mine=game.CaptureShip();
            mine.Deck=0;
            pilots[0].Frame=mine;
            for(int i=1;i<pilots.Length;i++)
            {
                CrewFrame f;
                if(i==Mate)
                {
                    f=reel[At];
                    if(apart!=0)
                    {
                        // Their ship keeps station on this one, doors as they were.
                        var drives=(mine.Latitude,mine.Longitude,mine.Altitude,mine.Rotation,mine.Velocity,mine.World);
                        (f.Latitude,f.Longitude,f.Altitude,f.Rotation,f.Velocity,f.World)=drives;
                        f.Latitude+=apart/(OceanWorld.Radius+f.Altitude);
                        // Face the two hatches so the hull never hides the mate.
                        f.Rotation*=Quaternion.Euler(0,180,0);
                    }
                }
                else
                {
                    // Two close by, who take the places of the nearest, and two farther in.
                    f=mine;
                    f.Feet=i switch { 2=>new(1.1f,.04f,-3.2f), 3=>new(.4f,.04f,-4.5f), 4=>new(0,.04f,-.6f), _=>new(-.5f,.04f,1.6f) };
                    f.Facing=Quaternion.Euler(0,95-14*i,0);
                    f.Walking=Vector3.zero;
                    f.Seated=f.Outside=f.Crouched=f.Floating=f.Hauling=f.Gripping=false;
                    f.Rail=0;
                    f.Line=0;
                }
                pilots[i].Aboard=i==Mate && apart!=0?Mate:0;
                f.Deck=pilots[i].Aboard;
                // The staged ship has no network delay. Timestamp each live pose
                // on the playback clock, even when capture advances in fixed steps.
                f.Epoch=i==Mate && apart!=0 ? Time.unscaledTimeAsDouble : mine.Epoch;
                pilots[i].Frame=Sent(f);
            }
            display.Tick(pilots,pilots[0],dt);
            display.Crowd(dt);
            Check();
        }

        object View(int peer)
        {
            foreach(var view in (IEnumerable)typeof(CrewDisplay).GetField("views",Hidden).GetValue(display))
                if((int)view.GetType().GetField("Peer",Hidden).GetValue(view)==peer) return view;
            return null;
        }

        CrewSuit Suit(int peer) => View(peer) is object view ? (CrewSuit)view.GetType().GetField("suit",Hidden).GetValue(view) : null;

        // The arms, the hands and the line of the mate, for whoever measures them.
        public (object,object,object) Hands
        {
            get
            {
                object Of(string name) => typeof(CrewSuit).GetField(name,Hidden).GetValue(Suit(Mate));
                return Suit(Mate)==null ? default : (Of("rig"),Of("rope"),Of("line"));
            }
        }

        public bool Crowded => game.Throng?.Ready(Throng.People)==true;
        public Vector3 Where { get { var v=View(Mate); return v==null?default:(Vector3)v.GetType().GetField("drawn",Hidden).GetValue(v); } }
        public Quaternion Turned { get { var v=View(Mate); return v==null?default:(Quaternion)v.GetType().GetField("heading",Hidden).GetValue(v); } }
        // Culling leaves the last drawn feet in place. Measure this frame's
        // target on the deck before deciding whether a whole suit is due.
        public float Distance
        {
            get
            {
                var f=pilots[Mate].Frame;
                if(!display.DeckPose(f.Deck,out var at,out var turn)) throw new InvalidOperationException("Mate has no deck");
                return Vector3.Distance(game.eyes.transform.position,at+turn*f.Feet);
            }
        }
        public bool Visible => Suit(Mate)?.Shown==true;

        public string State
        {
            get
            {
                var f=pilots[Mate].Frame;
                string who="";
                for(int i=1;i<pilots.Length;i++) who+=$" {i}:{(Suit(i)!=null?"suit":game.Throng?.Gait(i,out _)==true?"crowd":"culled")}";
                return FormattableString.Invariant($"{(f.Gripping?"gripping":f.Hauling?"hauling":f.Floating?"adrift":f.Rail!=0?"on the line":"aboard")} line {f.Line:F1} m, {Distance:F1} m from the eye, crowd {(Crowded?"ready":"not ready")},{who}");
            }
        }

        // Only walkers can use the crowd. A floating pilot either wears a suit or is out of range.
        void Check()
        {
            var f=pilots[Mate].Frame;
            if(!f.Floating && f.Rail==0) return;
            var suit=Suit(Mate);
            if(f.Floating && game.Throng?.Gait(Mate,out _)==true) Trouble=$"frame {At}: the crowd still walks somebody who floats";
            if(suit==null)
            {
                if(Distance<=350) Trouble=$"frame {At}: no suit on a line at {Distance:F1} m";
                return;
            }
            if(suit.Shown && f.Rail!=0 && typeof(CrewSuit).GetField("line",Hidden).GetValue(suit) is not Lifeline { On:not Lifeline.Rail.None })
                Trouble=$"frame {At}: no line on somebody clipped to one";
        }

        // For the helm the people on the stage are the ship's own crew, so the ship
        // knows that one of them is outside. There is no session behind it, and the
        // game may not try to publish one at the end of the frame.
        public void Enlist(bool on)
        {
            foreach(var old in GetComponents<Roll>()) DestroyImmediate(old);
            Sign(on);
            if(!on) return;
            gameObject.AddComponent<Before>().Stage=this;
            gameObject.AddComponent<After>().Stage=this;
        }

        void Sign(bool on)
        {
            var crew=typeof(CrewSession);
            crew.GetProperty("Pilots").SetValue(game.Crew,on?pilots:Array.Empty<CrewPilot>());
            crew.GetProperty("Me").SetValue(game.Crew,on?pilots[0]:null);
        }

        abstract class Roll : MonoBehaviour { internal MateStage Stage; }
        [DefaultExecutionOrder(-3000)] sealed class Before : Roll { void LateUpdate() => Stage.Sign(false); }
        [DefaultExecutionOrder(3000)] sealed class After : Roll { void LateUpdate() => Stage.Sign(true); }

        void OnDestroy()
        {
            display?.Dispose();
        }
    }
}
