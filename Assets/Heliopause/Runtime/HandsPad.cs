using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

namespace Heliopause
{
    // The controller, read once a frame before anybody asks.
    public sealed partial class Hands
    {
        struct Finger
        {
            internal bool Down, Spent;
            internal float Since,LastHeld;
            internal int A, B; // Rows this press belongs to, counted from one.
        }

        const int Count=(int)Btn.Touch+1;
        readonly Finger[] fingers=new Finger[Count];
        readonly bool[] fired=new bool[Acts], kept=new bool[Acts], freed=new bool[Acts];
        Gamepad pad;
        bool disconnected;
        Expedition game;
        int frame=-1;
        float step;             // Seconds since the last frame, also while the game is paused.
        Vector2 left,right;     // Past the dead zone, up to one.
        float left2,right2;
        Vector2 leftWas;
        bool blurred,crouch,run,boost,point,firm,cruising,steering,assisting,leftStale,rightStale,triggersStale;
        Act? stay;              // Chosen from the list and held until Circle.
        // The controller was the last thing used. Hints and the pointer follow.
        public bool OnPad { get; private set; }
        internal bool Sony { get; private set; }=true;
        internal bool Touchpad => pad==null || pad is DualShockGamepad;
        // The one in use went away in this frame.
        internal bool Vanished { get; private set; }
        // Said in the menu until something is pressed.
        internal bool Unplugged { get; private set; }
        internal Ctx Context { get; private set; }
        // A press that has to last, for the ring on the screen.
        internal float Charge { get; private set; }
        internal int Charging { get; private set; }=-1;
        static Hands current;
        // The checks run without a window and stand in for one.
        internal static Func<bool> Awake=() => Application.isFocused || Application.isBatchMode;

        static ButtonControl Control(Gamepad g,Btn b) => b switch
        {
            Btn.Cross=>g.buttonSouth, Btn.Circle=>g.buttonEast, Btn.Square=>g.buttonWest, Btn.Triangle=>g.buttonNorth,
            Btn.L1=>g.leftShoulder, Btn.R1=>g.rightShoulder, Btn.L2=>g.leftTrigger, Btn.R2=>g.rightTrigger,
            Btn.L3=>g.leftStickButton, Btn.R3=>g.rightStickButton,
            Btn.Up=>g.dpad.up, Btn.Down=>g.dpad.down, Btn.Left=>g.dpad.left, Btn.Right=>g.dpad.right, Btn.Options=>g.startButton,
            // Without a touchpad the map is worth more than the picture.
            Btn.Touch=>g is DualShockGamepad sony ? sony.touchpadButton : g.selectButton,
            Btn.Create=>g is DualShockGamepad ? g.selectButton : null, _=>null
        };

        // A new touch, not a stick that lies tilted or a trigger that does not close.
        static bool Touched(Gamepad g)
        {
            for(var b=Btn.Cross;b<=Btn.Touch;b++) if(Control(g,b)?.wasPressedThisFrame==true) return true;
            static bool Pushed(StickControl s) => s.ReadValue().magnitude>.4f && s.ReadValueFromPreviousFrame().magnitude<=.4f;
            return Pushed(g.leftStick) || Pushed(g.rightStick);
        }

        // Nothing inside the dead zone, then a start from zero without a jump.
        internal static Vector2 Shape(Vector2 raw,float dead=.11f,float full=.96f)
        {
            float m=raw.magnitude;
            return !(m>dead) ? Vector2.zero : raw*(Mathf.Clamp01((m-dead)/(full-dead))/m);
        }
        // Fine around the middle, all of it at the rim. Bend is how much of the travel is a cube.
        internal static Vector2 Curve(Vector2 stick,float bend)
        {
            float m=stick.magnitude;
            return stick*(1-bend+bend*m*m);
        }

        // A palm on the trackpad or a knock against the desk is not a hand on the mouse.
        const float Travel=24;
        float nudged;
        internal bool ReviewShot => Mouse.current?.middleButton.wasPressedThisFrame==true ||
            Sony && fired[(int)Act.Picture];

        bool Used()
        {
            if(Keyboard.current is Keyboard k && k.anyKey.wasPressedThisFrame) return true;
            if(Mouse.current is not Mouse m) return false;
            nudged=Mathf.Max(0,nudged-120*step)+m.delta.ReadValue().magnitude;
            if(!m.leftButton.wasPressedThisFrame && !m.rightButton.wasPressedThisFrame && !m.middleButton.wasPressedThisFrame && m.scroll.ReadValue().y==0 && nudged<Travel) return false;
            nudged=0;
            return true;
        }

        internal void Tick(Expedition game)
        {
            if(frame==Time.frameCount) return;
            frame=Time.frameCount;
            current=this;
            this.game=game;
            step=Mathf.Min(Time.unscaledDeltaTime,.1f);
            Array.Clear(fired,0,Acts);
            Array.Clear(kept,0,Acts);
            Array.Clear(freed,0,Acts);
            Vanished=false;
            Charge=0;
            Charging=-1;
            bool reconnect=Find();
            var was=Context;
            Context=Where(game);
            // A pointer that was let go of by a menu, the map or another seat stays gone.
            if((Context & (Ctx.Aim|Ctx.Dash))==0) point=false;
            if(was!=Context) Arrive(was);
            if(readingLastFrame && !game.Reading) arriving=false;
            readingLastFrame=game.Reading;
            // The game in the background does not feel the controller, and what
            // is still held when it comes back has to be let go of first.
            bool awake=Awake(), live=pad!=null && awake;
            Sticks(game,live);
            if(live) Press(game,blurred);
            else Array.Clear(fingers,0,Count);
            ChooseTool(awake && !blurred && !Vanished && !reconnect);
            ReadWalk(awake);
            blurred=!awake;
            Latch(game,live);
            Steps();
            // Buttons can change what a stick does, so this comes last.
            // A stick that looked around has to be let go of before it steers again.
            bool looking=Context==Ctx.Flight && (kept[(int)Act.Inspect] || Held(Act.Survey));
            if(looking) looked=true;
            else if(right==Vector2.zero) looked=false;
            else if(looked) right=Vector2.zero;
            steering=live && !looking && game.Steerable && Context==Ctx.Flight;
        }

        bool looked;

        bool Find()
        {
            if(pad!=null && !pad.added)
            {
                disconnected=true;
                pad=null;
                Array.Clear(fingers,0,Count);
                Vanished=Unplugged=OnPad;
                OnPad=false;
                run=boost=false;
                stay=null;
            }
            bool taken=OnPad;
            if(Used()) { OnPad=false; Unplugged=false; }
            foreach(var g in Gamepad.all)
            {
                if(!Touched(g)) continue;
                if(pad!=g) { pad=g; Array.Clear(fingers,0,Count); }
                OnPad=true;
                Unplugged=false;
            }
            if(pad!=null) Sony=pad is DualShockGamepad;
            // With a mouse the arrow shows. With a stick the game draws its own.
            if(taken!=OnPad) Changed=true;
            if(!disconnected || pad==null) return false;
            disconnected=false;
            return true;
        }
        internal bool Changed { get; set; }

        Ctx Where(Expedition game)
        {
            if(game.Reading || game.QuestsOpen) return Ctx.Menu;
            if(game.Boarding || TitleView.Covers) return Ctx.Entry;
            if(game.Crew?.MenuOpen==true) return Ctx.Menu;
            if(game.AtTitle) return game.TitleSettings || TitleAsks ? Ctx.Menu : Ctx.Title;
            if(game.Board?.Typing==true || game.Chat && game.Chat.Open) return Ctx.Typing;
            if(game.Map.Open) return game.Map.Naming ? Ctx.Card : Ctx.Map;
            if(game.Pack.Open) return Ctx.Pack;
            if(game.Paused) return Ctx.Menu;
            if(game.weather.DebugPanel.Open) return Ctx.Panel;
            if(game.weather.DebugPanel.Aiming) return Ctx.Placement;
            return game.Lost ? Ctx.Lost : Under(game);
        }
        // The title asks whether to replace a flight.
        internal bool TitleAsks { get; set; }

        // Where the player is, whatever menu lies over it.
        internal Ctx Under(Expedition game) => game.Seat switch
        {
            Expedition.Station.Helm=>(point || game.pointer.AirFocused) && !game.Exterior ? Ctx.Aim : Ctx.Flight,
            Expedition.Station.Riding=>point && !game.Behind ? Ctx.Dash : Ctx.Trike,
            Expedition.Station.Walking=>game.Walk?.Floating==true ? Ctx.Space : game.CraneDriving ? Ctx.Crane : game.Cutter?.Ready==true ? Ctx.Earth : !HomeBuild.InHand(game) ? Ctx.Foot : game.Pack.Held==Inventory.Tool.Kit ? Ctx.Kit : Ctx.Build,
            _=>Ctx.Seat
        };

        bool readingLastFrame;

        void Arrive(Ctx was)
        {
            if((Context & Ctx.Listed)==0 || (Context & was & (Ctx.Feet|Ctx.Helm|Ctx.Bike))==0) { list=-1; stay=null; }
            if((Context & Ctx.Feet)==0) crouch=run=false;
            if((Context & Ctx.Helm)==0) boost=false;
            // A menu opens at its first choice, never on a slider that was left there.
            if((Context & Ctx.Focus)!=0) arriving=true;
        }

        const float TriggerDead=.06f;

        internal Vector2 RawLeft,RawRight,ShapedLeft,ShapedRight;
        internal int Devices => (Board!=null?1:0)|(Mouse.current!=null?2:0)|(Math.Min(31,Gamepad.all.Count)<<2);

        void Sticks(Expedition game,bool live)
        {
            leftWas=left;
            var observed=pad??Gamepad.current;
            RawLeft=observed?.leftStick.ReadUnprocessedValue()??Vector2.zero;
            RawRight=observed?.rightStick.ReadUnprocessedValue()??Vector2.zero;
            ShapedLeft=Shape(RawLeft);
            ShapedRight=Shape(RawRight);
            left=live?ShapedLeft:Vector2.zero;
            right=live?ShapedRight:Vector2.zero;
            float Trigger(ButtonControl t) => live ? Mathf.InverseLerp(TriggerDead,.98f,t.ReadValue()) : 0;
            left2=pad!=null?Trigger(pad.leftTrigger):0;
            right2=pad!=null?Trigger(pad.rightTrigger):0;
            // A stick that is still tilted from flying must not cancel the
            // approach that the pilot has just asked for.
            bool guided=game.Route.Assisting;
            if(guided && !assisting) leftStale=rightStale=triggersStale=true;
            assisting=guided;
            if(!guided || left==Vector2.zero) leftStale=false;
            if(!guided || right==Vector2.zero) rightStale=false;
            if(right==Vector2.zero) borrowed=false;
            if(!guided || left2+right2==0) triggersStale=false;
            if(leftStale) left=Vector2.zero;
            if(rightStale) right=Vector2.zero;
            if(triggersStale) left2=right2=0;
            firm=guided;
            cruising=game.Cruising;
        }

        // The list and the weather panel take the directions, Cross and Circle.
        // Sticks, triggers and shoulders keep on flying underneath.
        static bool Taken(Btn b) => b is Btn.Cross or Btn.Circle or >=Btn.Up and <=Btn.Right;
        internal bool Covering => list>=0 || panel || stay!=null;
        Ctx For(Btn b) => !Covering || !Taken(b) ? Context : panel ? Ctx.Panel : Ctx.None;
        bool panel;

        bool Closed(Btn b)
        {
            var c=Control(pad,b);
            if(c==null) return false;
            // At the helm a held trigger releases when it reaches the dead zone.
            if(b is Btn.L2 or Btn.R2)
            {
                if(fingers[(int)b].Down) return c.ReadValue()>((Context & Ctx.Helm)!=0?TriggerDead:.12f);
                return c.ReadValue()>((Context & (Ctx.Helm|Ctx.Bike|Ctx.Crane))!=0?.08f:.38f);
            }
            // A tap can begin and end between two frames.
            return c.isPressed || c.wasPressedThisFrame;
        }

        void Press(Expedition game,bool returning)
        {
            bool was=panel;
            panel=!game.Reading && game.weather.DebugPanel.Open;
            arriving|=panel && !was;
            for(var b=Btn.Cross;b<=Btn.Touch;b++)
            {
                ref var f=ref fingers[(int)b];
                bool now=Closed(b);
                if(now && !f.Down)
                {
                    var paused=f;
                    f=new Finger { Down=true, Spent=returning };
                    if(!returning)
                    {
                        if(Covering && !panel && Taken(b)) Overlay(b);
                        else Claim(game,b,ref f);
                        if(f.A!=0 && f.A==paused.A && CanResume(paused.Since,paused.LastHeld))
                            f.Since=paused.Since;
                    }
                }
                if(!f.Spent && (f.A|f.B)!=0)
                {
                    float before=f.Since;
                    if(now) { f.Since+=step; f.LastHeld=Time.time; }
                    Work(b,f.A,before,f.Since,now);
                    Work(b,f.B,before,f.Since,now);
                }
                if(now) continue;
                // Only a single unfinished flight command can pause. A button with
                // a tap action has already made its choice on release.
                if(!f.Spent && f.A>0 && f.B==0 && game.Hull==ShipType.Swift && For(b)==Ctx.Flight &&
                    Rows[f.A-1].On==Ctx.Flight && f.Since<Rows[f.A-1].Hold && CanResume(f.Since,f.LastHeld) &&
                    Rows[f.A-1].When?.Invoke(game)!=false)
                {
                    f.Down=false;
                    if(Charging<0) { Charging=f.A-1; Charge=f.Since/Rows[Charging].Hold; }
                }
                else f=default;
            }
        }

        void Claim(Expedition game,Btn b,ref Finger f)
        {
            var on=For(b);
            for(int i=0;i<Rows.Length;i++)
            {
                ref readonly var r=ref Rows[i];
                if((r.On & on)==0 || game.Settings.Physical(on,r.Btn)!=b || r.When?.Invoke(game)==false) continue;
                if(f.A==0) f.A=i+1;
                else { f.B=i+1; break; }
            }
            if(f.A>0 && Rows[f.A-1].Hold==0) fired[(int)Rows[f.A-1].Act]=true;
            if(f.B>0 && Rows[f.B-1].Hold==0) fired[(int)Rows[f.B-1].Act]=true;
        }

        void Work(Btn b,int claim,float before,float since,bool now)
        {
            if(claim==0) return;
            ref readonly var r=ref Rows[claim-1];
            // The game moved on underneath the thumb.
            var on=For(b);
            if((r.On & on)==0 || game.Settings.Physical(on,r.Btn)!=b) return;
            int act=(int)r.Act;
            if(r.Hold<0)
            {
                if(!now && since<Quick && !(r.Act==Act.TakeBack && game.Build.RemovalHold)) fired[act]=true;
                return;
            }
            if(!now) { if(r.Hold==0) freed[act]=true; return; }
            if(since>=r.Hold) kept[act]=true;
            if(r.Hold<=0) return;
            if(before<r.Hold && since>=r.Hold) fired[act]=true;
            else if(since<r.Hold) { Charge=since/r.Hold; Charging=claim-1; }
        }

        // What stays on after the button is up.
        void Latch(Expedition game,bool live)
        {
            if(fired[(int)Act.Pointer] && !game.pointer.AirFocused) point=!point;
            // Hands off from the moment the approach is asked for, not a frame later.
            if(fired[(int)Act.Warp]) { left=right=Vector2.zero; left2=right2=0; }
            if(fired[(int)Act.More]) Open(game);
            if(fired[(int)Act.Crouch]) crouch=!crouch;
            if(fired[(int)Act.Run]) { run=!run; if(run) crouch=false; }
            if(fired[(int)Act.Jump]) crouch=false;
            if(left.magnitude<.25f) run=false;
            // Boost lasts until the stick or the trigger is let go of.
            if(fired[(int)Act.Boost]) boost=!boost;
            if(left.magnitude<.25f && left2<.25f && right2<.25f) boost=false;
            if(live && Context==Ctx.Seat && left.magnitude>.5f && leftWas.magnitude<=.5f) fired[(int)Act.Stir]=true;
            kept[(int)Act.Crouch]=crouch;
            kept[(int)Act.Run]=run;
            kept[(int)Act.Boost]|=boost;
            kept[(int)Act.Pointer]=point;
            if(stay is Act held) kept[(int)held]=true;
            int turn=(kept[(int)Act.TurnRight]?1:0)-(kept[(int)Act.TurnLeft]?1:0);
            bool fresh=fired[(int)Act.TurnRight] || fired[(int)Act.TurnLeft];
            TurnStep=fresh?turn:Repeat(ref turns,turn,step);
            if(fresh) turns=Rest;
        }
        float turns;
        // Notches of the part in hand, for this frame.
        internal int TurnStep { get; private set; }

        const float Rest=.36f, Each=.09f;
        // A button that stays down goes on by itself, after a rest.
        static int Repeat(ref float wait,int way,float dt)
        {
            if(way==0) { wait=Rest; return 0; }
            wait-=dt;
            if(wait>0) return 0;
            wait=Each;
            return way;
        }
    }
}
