using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Heliopause
{
    // Everything a player can do. A new action gets its keys in Hands.Keys and
    // its button in Hands.Rows. Tools/Tests/Pad fails when one of them is missing.
    public enum Act : byte
    {
        Menu, Window, Crew, Chat, Weather, Layer, Picture, News, More,
        PrevPage, NextPage, Map, Mark, MarkShip, Undo, Edit, NextWorld, PrevWorld, ZoomIn, ZoomOut,
        Click, Inspect, Pointer, Enter, Restart, Erase, CaretLeft, CaretRight,
        Move, Look, Run, Jump, Crouch, Stir, Use, Mount, Steps, View, Survey, Pack, Service, NextTool, PrevTool, Refill,
        Equip, Lift, Send, Across, SendKind, SendAll,
        Place, TakeDown, TakeBack, Parts, NextPlace, TurnLeft, TurnRight, Colour, Copy, Free, Away,
        Steer, RollLeft, RollRight, Rise, Sink, Boost, Brake, Hover, Cruise, Leave, Gear, Engine, Warp, Level, Time, Pulse, LimitUp, LimitDown, Ramp,
        Reel, Still, SendOff,
        Drive, Reverse, TrikeBrake, Dismount, Power, Lamp, Page, Goal, Distance,
        Dig, Pour, Even, Wider, Narrower,
        Grab, FoamColour, ScanMode, Lash, Almanac, Tools, PlantCase, NamePair, Quests, Drop
    }

    // Named by the place on a PlayStation controller. PadSigns.cs has the Xbox names.
    public enum Btn : byte
    {
        None, Cross, Circle, Square, Triangle, L1, R1, L2, R2, L3, R3, Up, Down, Left, Right, Options, Create, Touch, LS, RS,
        // Not a button of its own: a line in the list that Down opens.
        List
    }

    // What the player is doing decides what a button means.
    [Flags]
    public enum Ctx
    {
        None=0, Foot=1, Build=2, Kit=4, Flight=8, Aim=16, Trike=32, Dash=64, Seat=128, Map=256, Card=512, Typing=1024,
        Pack=2048, Menu=4096, Title=8192, Lost=16384, Entry=32768, Panel=65536, Space=131072, Crane=262144, Earth=524288, Placement=1048576,
        Feet=Foot|Build|Kit|Earth, Helm=Flight|Aim, Bike=Trike|Dash, World=Feet|Helm|Bike|Seat|Space|Crane, Listed=Feet|Flight|Trike|Seat|Space,
        Focus=Menu|Title|Pack|Panel, Any=Placement|World|Map|Card|Typing|Focus|Lost|Entry
    }

    // The one place that reads keyboard, mouse and controller. The game asks for
    // actions. Keys and buttons work side by side, and whichever was used last
    // decides what the hints show.
    public sealed partial class Hands
    {
        internal readonly struct Row
        {
            internal readonly Act Act;
            internal readonly Ctx On;
            internal readonly Btn Btn;
            // Seconds to hold. Zero acts at once, below zero on a short press.
            internal readonly float Hold;
            internal readonly string Label;
            internal readonly Func<Expedition,bool> When;
            internal Row(Act act,Ctx on,Btn btn,string label,float hold=0,Func<Expedition,bool> when=null) =>
                (Act,On,Btn,Label,Hold,When)=(act,on,btn,label,hold,when);
        }
        internal const float Tap=-1, Quick=.28f;

        // Keep the tap interval out of the bar without delaying the action.
        internal static float HoldProgress(float share,float duration) =>
            Mathf.InverseLerp(Quick,duration,share*duration);

        // A slip pauses work on the same target. Don't add a string of taps together.
        internal static bool CanResume(float worked,float lastHeld,float minimum=.1f) =>
            worked>=minimum && Time.time-lastHeld<=.25f;

        // The first row that fits wins where hints name a button.
        internal static readonly Row[] Rows=
        {
            // Everywhere
            new(Act.Menu,Ctx.Map|Ctx.Card|Ctx.Typing|Ctx.Pack|Ctx.Menu|Ctx.Entry|Ctx.Panel|Ctx.Placement,Btn.Circle,"Back"),
            new(Act.Menu,Ctx.Aim|Ctx.Dash,Btn.Circle,"Back",0,g=>g.pointer.MapFocused),
            new(Act.Menu,Ctx.Any,Btn.Options,"Pause"),
            new(Act.Map,Ctx.World|Ctx.Map|Ctx.Card,Btn.Touch,"Map",Tap),
            new(Act.Almanac,Ctx.Any,Btn.Touch,"Almanac",Quick),
            new(Act.Picture,Ctx.Any&~(Ctx.Card|Ctx.Typing),Btn.Create,"Take a picture"),
            new(Act.More,Ctx.Listed&~Ctx.Feet,Btn.Down,"More"),
            new(Act.More,Ctx.Feet,Btn.Down,"More",Tap),
            new(Act.Tools,Ctx.Feet,Btn.Down,"Choose mode",Quick),
            new(Act.Move,Ctx.World&~Ctx.Space,Btn.LS,"Move"),
            new(Act.Look,Ctx.World,Btn.RS,"Look"),
            // Menus and the map
            new(Act.Click,Ctx.Menu|Ctx.Title|Ctx.Panel|Ctx.Map|Ctx.Card,Btn.Cross,"Choose"),
            new(Act.PrevPage,Ctx.Menu|Ctx.Panel,Btn.L1,"Previous page"),
            new(Act.NextPage,Ctx.Menu|Ctx.Panel,Btn.R1,"Next page"),
            new(Act.Restart,Ctx.Lost,Btn.Cross,"Restart the flight"),
            new(Act.Enter,Ctx.Typing,Btn.Cross,"Keep the name"),
            new(Act.Enter,Ctx.Entry,Btn.Cross,"Back to the menu after a fault"),
            new(Act.Enter,Ctx.Card,Btn.Square,"Save"),
            new(Act.Edit,Ctx.Map,Btn.Square,"Name or change a place"),
            new(Act.Mark,Ctx.Map,Btn.Triangle,"Mark where you stand"),
            new(Act.ZoomIn,Ctx.Map,Btn.R2,"Closer"),
            new(Act.ZoomOut,Ctx.Map,Btn.L2,"Farther"),
            new(Act.PrevWorld,Ctx.Map,Btn.L1,"Previous world"),
            new(Act.NextWorld,Ctx.Map,Btn.R1,"Next world"),
            new(Act.Time,Ctx.Map,Btn.Right,"Hold to run the map ahead"),
            new(Act.Equip,Ctx.Pack,Btn.Cross,"Use"),
            new(Act.Lift,Ctx.Pack,Btn.Square,"Pick up, put down"),
            new(Act.Drop,Ctx.Pack,Btn.R3,"Drop stack or lifted amount"),
            new(Act.Send,Ctx.Pack,Btn.Triangle,"Send the stack across"),
            new(Act.SendKind,Ctx.Pack,Btn.L2,"Send all of a kind"),
            new(Act.SendAll,Ctx.Pack,Btn.R2,"Send everything"),
            new(Act.PrevTool,Ctx.Pack,Btn.L1,"Send one, or lift one less"),
            new(Act.NextTool,Ctx.Pack,Btn.R1,"Send half, or lift one more"),
            // On foot
            new(Act.Run,Ctx.Feet,Btn.L3,"Run"),
            new(Act.Jump,Ctx.Feet,Btn.Cross,"Jump, swim up"),
            new(Act.Jump,Ctx.Seat,Btn.Cross,"Jump"),
            new(Act.Crouch,Ctx.Foot|Ctx.Earth,Btn.Circle,"Crouch, sink"),
            new(Act.Use,Ctx.Foot|Ctx.Kit|Ctx.Seat|Ctx.Earth,Btn.Square,"Use"),
            new(Act.Use,Ctx.Build,Btn.Square,"Use. Hold to close the frames"),
            new(Act.Use,Ctx.Seat,Btn.Circle,"Stand up"),
            new(Act.Mount,Ctx.Foot|Ctx.Seat|Ctx.Earth,Btn.Triangle,"Ride, brace frame",0,g=>!g.Toppled),
            new(Act.Mount,Ctx.Build|Ctx.Kit,Btn.Triangle,"Move a part, ride, brace frame",0,g=>!g.Toppled),
            new(Act.Mount,Ctx.Feet,Btn.Triangle,"Right a vehicle",.5f,g=>g.Toppled),
            new(Act.Place,Ctx.Placement,Btn.R2,"Place"),
            new(Act.TakeDown,Ctx.Placement,Btn.L2,"Remove"),
            new(Act.TakeBack,Ctx.Placement,Btn.Square,"Undo"),
            new(Act.TurnLeft,Ctx.Placement,Btn.Left,"Turn left"),
            new(Act.TurnRight,Ctx.Placement,Btn.Right,"Turn right"),
            new(Act.Click,Ctx.Foot,Btn.R2,"Use what you aim at"),
            new(Act.Inspect,Ctx.Foot|Ctx.Seat,Btn.L2,"Look closely"),
            new(Act.PrevTool,Ctx.Foot|Ctx.Kit|Ctx.Earth,Btn.L1,"Previous tool"),
            new(Act.NextTool,Ctx.Foot|Ctx.Kit|Ctx.Earth,Btn.R1,"Next tool"),
            new(Act.Pack,Ctx.Feet|Ctx.Space,Btn.Up,"Inventory"),
            new(Act.TurnLeft,Ctx.Foot,Btn.Left,"Turn the case",0,g=>g.Stowing),
            new(Act.TurnRight,Ctx.Foot,Btn.Right,"Turn the case",0,g=>g.Stowing),
            new(Act.PlantCase,Ctx.Foot|Ctx.Space,Btn.Left,"Cold sleep, wake or open plant case",0,g=>!g.Stowing && (g.PlantInGlove || g.AtPairBed)),
            new(Act.Survey,Ctx.Foot|Ctx.Space,Btn.Left,"Hold to scan hull",0,g=>!g.Stowing && !g.PlantInGlove && !g.AtPairBed),
            // Where a strap is offered the button has two meanings. A short press still finds the hose.
            new(Act.Lash,Ctx.Foot,Btn.Right,"Lash down, undo the strap",.4f,g=>g.Lashing),
            new(Act.Service,Ctx.Foot,Btn.Right,"Charger and air",Tap,g=>g.Lashing),
            new(Act.Service,Ctx.Foot,Btn.Right,"Charger, winch, move case or take bread",0,g=>!g.Stowing && !g.Lashing),
            new(Act.View,Ctx.Foot|Ctx.Seat|Ctx.Trike,Btn.R3,"Outside camera"),
            // Earth mover
            new(Act.Dig,Ctx.Earth,Btn.R2,"Dig"),
            new(Act.Pour,Ctx.Earth,Btn.L2,"Pour soil"),
            new(Act.Even,Ctx.Earth,Btn.R3,"Level, or dig again"),
            new(Act.Narrower,Ctx.Earth,Btn.Left,"Narrower"),
            new(Act.Wider,Ctx.Earth,Btn.Right,"Wider"),
            // Builder and shelter kit
            new(Act.Place,Ctx.Build|Ctx.Kit,Btn.R2,"Set. Hold to draw a room"),
            new(Act.TakeDown,Ctx.Build|Ctx.Kit,Btn.L2,"Hold to take down"),
            // Let go of between the two, nothing happens. A take down that was given up takes nothing back.
            new(Act.TakeBack,Ctx.Build,Btn.L2,"Take back",Tap),
            new(Act.Parts,Ctx.Build,Btn.L1,"Hold for all parts"),
            new(Act.NextPlace,Ctx.Build,Btn.R1,"Next place"),
            new(Act.TurnLeft,Ctx.Build|Ctx.Kit,Btn.Left,"Turn left"),
            new(Act.TurnRight,Ctx.Build|Ctx.Kit,Btn.Right,"Turn right"),
            new(Act.Copy,Ctx.Build,Btn.R3,"Copy a part"),
            new(Act.Away,Ctx.Build|Ctx.Kit,Btn.Circle,"Put the tool away",Tap),
            new(Act.Free,Ctx.Build|Ctx.Kit,Btn.Circle,"Hold for a new home"),
            // At the helm
            new(Act.Steer,Ctx.Flight,Btn.RS,"Steer"),
            // The same thumb looks around while it presses the stick.
            new(Act.Inspect,Ctx.Flight,Btn.R3,"Hold to look around",0,g=>!g.Exterior),
            new(Act.View,Ctx.Flight,Btn.R3,"Outside camera",Tap),
            new(Act.Rise,Ctx.Helm,Btn.R2,"Lift off or rise"),
            new(Act.Sink,Ctx.Helm,Btn.L2,"Down"),
            new(Act.RollLeft,Ctx.Flight,Btn.L1,"Roll left"),
            new(Act.RollRight,Ctx.Flight,Btn.R1,"Roll right"),
            new(Act.Boost,Ctx.Helm,Btn.L3,"Boost"),
            new(Act.Brake,Ctx.Flight,Btn.Circle,"Brake and hold",0,g=>!g.Holding),
            new(Act.Hover,Ctx.Flight,Btn.Circle,"Let go of the hold",0,g=>g.Holding),
            new(Act.Hover,Ctx.Flight,Btn.List,"Lift off and hover",0,g=>!g.Flying),
            new(Act.Cruise,Ctx.Flight,Btn.Cross,"Cruise"),
            // On the ground nothing is lost by getting up or cutting the engines.
            new(Act.Leave,Ctx.Flight,Btn.Triangle,"Leave the helm",0,g=>!g.Flying),
            new(Act.Leave,Ctx.Flight,Btn.Triangle,"Leave the helm",.6f,g=>g.Flying),
            new(Act.Gear,Ctx.Flight,Btn.Up,"Raise or lower gear"),
            new(Act.Engine,Ctx.Flight,Btn.Left,"Start or stop engines",0,g=>!g.EngineOn || !g.Flying),
            new(Act.Engine,Ctx.Flight,Btn.Left,"Cut the engines",.8f,g=>g.EngineOn && g.Flying),
            new(Act.Warp,Ctx.Flight,Btn.Right,"Cancel the approach",0,g=>g.Route.Assisting),
            new(Act.Warp,Ctx.Flight,Btn.Right,"Warp",.6f,g=>!g.Route.Assisting),
            new(Act.Pointer,Ctx.Helm|Ctx.Bike,Btn.Square,"Use the screens",0,g=>!g.pointer.Hot && !g.Behind),
            new(Act.Pointer,Ctx.Aim|Ctx.Dash,Btn.Circle,"Back",0,g=>!g.pointer.MapFocused),
            new(Act.Click,Ctx.Aim|Ctx.Dash,Btn.Cross,"Press"),
            new(Act.Click,Ctx.Aim|Ctx.Dash,Btn.R1,"Press"),
            new(Act.Click,Ctx.Aim|Ctx.Dash,Btn.Square,"Press",0,g=>g.pointer.Hot),
            // Outside in orbit. The triggers are the hands, one on the line and one
            // on the hull. Circle brakes and the shoulders roll, as at the helm.
            new(Act.Move,Ctx.Space,Btn.LS,"Air jets, or climb the hull"),
            new(Act.Lash,Ctx.Space,Btn.L3,"Unlatch a case",0,g=>g.SlingLatch()!=null),
            new(Act.Reel,Ctx.Space,Btn.L2,"Haul in along the line"),
            new(Act.Click,Ctx.Space,Btn.R2,"Hold on to the hull"),
            new(Act.Rise,Ctx.Space,Btn.Cross,"Push off the hull, or up"),
            new(Act.Sink,Ctx.Space,Btn.Square,"Down",0,g=>g.Hull!=ShipType.Swift || !g.Walk.Left),
            new(Act.Use,Ctx.Space,Btn.Square,"Hold to call the ship",0,g=>g.Hull==ShipType.Swift && g.Walk.Left),
            new(Act.Still,Ctx.Space,Btn.Circle,"Brake with air"),
            new(Act.Level,Ctx.Space,Btn.Triangle,"Level with the ship"),
            new(Act.RollLeft,Ctx.Space,Btn.L1,"Roll left"),
            new(Act.RollRight,Ctx.Space,Btn.R1,"Roll right"),
            new(Act.Lamp,Ctx.Space,Btn.L3,"Open satellite leaves or refill gas",0,g=>g.RelayHands is { Open:false } or { Caught:{ NeedsGas:true } }),
            new(Act.Ramp,Ctx.Space,Btn.R3,"Catch or release satellite",0,g=>g.RelayHands!=null || g.CatchPrompt!=null),
            new(Act.Inspect,Ctx.Space,Btn.Right,"Look closely"),
            // At the control of the crane
            new(Act.Grab,Ctx.Crane,Btn.Square,"Hold to grab, to set down"),
            new(Act.Rise,Ctx.Crane,Btn.R2,"Hook up"),
            new(Act.Sink,Ctx.Crane,Btn.L2,"Hook down"),
            new(Act.Use,Ctx.Crane,Btn.Circle,"Put the control back"),
            new(Act.View,Ctx.Crane,Btn.R3,"Your own eyes, to walk"),
            new(Act.TurnLeft,Ctx.Crane,Btn.Left,"Rotate frame left",0,g=>g.ObservedHull==ShipType.Heron),
            new(Act.TurnRight,Ctx.Crane,Btn.Right,"Rotate frame right",0,g=>g.ObservedHull==ShipType.Heron),
            // Trike and Drover
            new(Act.Drive,Ctx.Bike,Btn.R2,"Go"),
            new(Act.Reverse,Ctx.Bike,Btn.L2,"Back up"),
            new(Act.TrikeBrake,Ctx.Trike,Btn.Circle,"Brake"),
            new(Act.Dismount,Ctx.Trike,Btn.Triangle,"Get off"),
            new(Act.Power,Ctx.Trike,Btn.Left,"Motor"),
            new(Act.Lamp,Ctx.Trike,Btn.Up,"Headlight"),
            new(Act.Goal,Ctx.Trike,Btn.Right,"Next target"),
            new(Act.Page,Ctx.Trike,Btn.L1,"Navigation or life"),
            new(Act.Distance,Ctx.Trike,Btn.Square,"Outside camera nearer, farther",0,g=>g.Behind),
            new(Act.Inspect,Ctx.Trike,Btn.R1,"Look closely"),
            // The list
            new(Act.Drop,Ctx.Feet|Ctx.Space,Btn.List,"Drop held item",0,g=>g.Pack.CanDropHeld),
            new(Act.NamePair,Ctx.Foot,Btn.List,"Name Cellarers",0,g=>g.AtPair && g.CanTag),
            new(Act.FoamColour,Ctx.Foot|Ctx.Space,Btn.List,"Change foam colour",0,g=>g.Foam?.Ready==true),
            new(Act.LimitUp,Ctx.Flight,Btn.List,"Speed limit up"),
            new(Act.LimitDown,Ctx.Flight,Btn.List,"Speed limit down"),
            new(Act.Level,Ctx.Flight,Btn.List,"Level the ship",0,g=>g.Flying),
            new(Act.Ramp,Ctx.Flight,Btn.List,"Stern ramp",0,g=>g.CargoRamp!=null && !g.Crew.Visiting),
            new(Act.Time,Ctx.Flight,Btn.List,"Time 30×",0,g=>g.InOrbit),
            new(Act.Pulse,Ctx.Flight,Btn.List,"Scan pulse"),
            new(Act.ScanMode,Ctx.Flight,Btn.List,"Scanner mode"),
            new(Act.Survey,Ctx.Flight|Ctx.Seat|Ctx.Trike|Ctx.Build|Ctx.Kit|Ctx.Earth,Btn.List,"Hull scan"),
            new(Act.Service,Ctx.Earth,Btn.List,"Charger and air, winch"),
            new(Act.View,Ctx.Earth,Btn.List,"Outside camera"),
            new(Act.SendOff,Ctx.Foot|Ctx.Space|Ctx.Earth,Btn.List,"Send the ship on without you",0,g=>g.InOrbit && g.Outside && !g.Walk.Left && !g.Crew.Visiting),
            new(Act.Refill,Ctx.Foot|Ctx.Space|Ctx.Earth,Btn.List,"Refill the suit from a bottle",0,g=>g.Pack.Reserve>0 && g.Air<99),
            new(Act.Colour,Ctx.Build,Btn.List,"Colour"),
            new(Act.Steps,Ctx.Foot|Ctx.Flight,Btn.List,"Boarding steps",0,g=>!g.Outside && !g.Flying && !g.steps.Laddered),
            new(Act.Mark,Ctx.Listed,Btn.List,"Mark this spot"),
            new(Act.Crew,Ctx.Listed,Btn.List,"Crew",0,g=>g.Crew?.Active==true),
            new(Act.Chat,Ctx.Listed,Btn.List,"Chat"),
            new(Act.Picture,Ctx.Listed,Btn.List,"Take a picture",0,g=>!g.Hands.Touchpad),
            new(Act.Quests,Ctx.Listed,Btn.List,"Quests"),
            new(Act.Quests,Ctx.Menu,Btn.Triangle,"Quests",0,g=>g.Halted && !g.AtTitle && !g.Reading && !g.QuestsOpen),
            new(Act.News,Ctx.Listed,Btn.List,"What is new"),
            new(Act.Weather,Ctx.Listed,Btn.List,"Creative",0,g=>g.weather.DebugPanel.Browsable(g)),
            new(Act.Layer,Ctx.Listed,Btn.List,"Sound names, debug layer"),
            new(Act.Window,Ctx.Listed,Btn.List,"Back to a window"),
        };

        // A few keys need no button of their own, because another action does
        // their work on a controller. The last ones only edit a typed name.
        internal static readonly (Act act,Act by,Ctx on)[] Covered=
        {
            (Act.Undo,Act.Click,Ctx.Map|Ctx.Card), (Act.MarkShip,Act.Click,Ctx.Map|Ctx.Card), (Act.Warp,Act.Click,Ctx.Map|Ctx.Card),
            (Act.Stir,Act.Move,Ctx.World), (Act.Across,Act.Send,Ctx.Pack),
            (Act.Erase,Act.Enter,Ctx.Typing), (Act.CaretLeft,Act.Enter,Ctx.Card), (Act.CaretRight,Act.Enter,Ctx.Card)
        };

        internal static readonly (Act act,Key[] keys)[] Keys=
        {
            (Act.Menu,new[]{Key.Escape}), (Act.NextPage,new[]{Key.Tab}), (Act.Crew,new[]{Key.F2}), (Act.Chat,new[]{Key.Enter,Key.NumpadEnter}), (Act.Weather,new[]{Key.F4}), (Act.Layer,new[]{Key.P}),
            (Act.Picture,new[]{Key.U}), (Act.News,new[]{Key.Y}), (Act.Quests,new[]{Key.F5}), (Act.Almanac,new[]{Key.F1}), (Act.Map,new[]{Key.M}), (Act.Mark,new[]{Key.K}),
            (Act.MarkShip,new[]{Key.S}), (Act.Undo,new[]{Key.Z}), (Act.Pointer,new[]{Key.LeftAlt,Key.RightAlt}),
            (Act.Enter,new[]{Key.Enter,Key.NumpadEnter}), (Act.Restart,new[]{Key.Enter}), (Act.Erase,new[]{Key.Backspace}),
            (Act.CaretLeft,new[]{Key.LeftArrow}), (Act.CaretRight,new[]{Key.RightArrow}),
            (Act.Run,new[]{Key.LeftShift,Key.RightShift}), (Act.Jump,new[]{Key.Space}), (Act.Crouch,new[]{Key.LeftCtrl,Key.RightCtrl}),
            (Act.Stir,new[]{Key.W,Key.S,Key.A,Key.D}), (Act.Use,new[]{Key.E}), (Act.Mount,new[]{Key.F}), (Act.Steps,new[]{Key.B}),
            (Act.NamePair,new[]{Key.J}), (Act.PlantCase,new[]{Key.N}), (Act.View,new[]{Key.V}), (Act.Survey,new[]{Key.O}), (Act.Pack,new[]{Key.Tab}), (Act.Service,new[]{Key.R}), (Act.Lash,new[]{Key.L}),
            (Act.Drop,new[]{Key.Q}), (Act.Send,new[]{Key.T}), (Act.SendKind,new[]{Key.G}), (Act.Across,new[]{Key.LeftShift,Key.RightShift}), (Act.TakeDown,new[]{Key.X}), (Act.TakeBack,new[]{Key.Z}), (Act.NextPlace,new[]{Key.T}), (Act.FoamColour,new[]{Key.T}), (Act.Parts,new[]{Key.Q}), (Act.Tools,new[]{Key.Backquote}),
            (Act.Colour,new[]{Key.R}), (Act.Copy,new[]{Key.C}), (Act.Free,new[]{Key.LeftAlt,Key.RightAlt}),
            (Act.RollLeft,new[]{Key.Q}), (Act.RollRight,new[]{Key.E}), (Act.Rise,new[]{Key.Space}), (Act.Sink,new[]{Key.C,Key.LeftCtrl}),
            (Act.Boost,new[]{Key.LeftShift}), (Act.Brake,new[]{Key.X}), (Act.Hover,new[]{Key.H}), (Act.Cruise,new[]{Key.Z}),
            (Act.Leave,new[]{Key.F}), (Act.Gear,new[]{Key.L}), (Act.Engine,new[]{Key.I}), (Act.Warp,new[]{Key.J}),
            (Act.Level,new[]{Key.R}), (Act.Time,new[]{Key.T}), (Act.Pulse,new[]{Key.Tab}), (Act.ScanMode,new[]{Key.N}), (Act.Drive,new[]{Key.W}),
            (Act.Reverse,new[]{Key.S}), (Act.TrikeBrake,new[]{Key.Space}), (Act.Dismount,new[]{Key.F}), (Act.Power,new[]{Key.I}),
            (Act.Lamp,new[]{Key.L}), (Act.Page,new[]{Key.Tab}), (Act.Goal,new[]{Key.N}), (Act.Distance,new[]{Key.C}),
            (Act.Even,new[]{Key.R}), (Act.Wider,new[]{Key.RightBracket}), (Act.Narrower,new[]{Key.LeftBracket}), (Act.Grab,new[]{Key.F}),
            (Act.Ramp,new[]{Key.G}), (Act.Reel,new[]{Key.F}), (Act.SendOff,new[]{Key.Z}), (Act.Still,new[]{Key.LeftShift,Key.RightShift})
        };
        internal static readonly int Acts=Enum.GetValues(typeof(Act)).Length;
        static readonly Key[][] byAct=Table();
        static Key[][] Table()
        {
            var table=new Key[Acts][];
            foreach(var (act,keys) in Keys) table[(int)act]=keys;
            return table;
        }

        static Keyboard Board => Keyboard.current;

        // For the title, which outlives every scene and has no game to ask.
        internal static bool Stirring => Board?.anyKey.isPressed==true ||
            Mouse.current is Mouse m && (m.delta.ReadValue().sqrMagnitude>.2f || m.leftButton.isPressed || m.rightButton.isPressed) ||
            Gamepad.current is Gamepad g && (g.leftStick.ReadValue().sqrMagnitude>.1f || g.dpad.IsActuated() || g.buttonSouth.isPressed || g.buttonEast.isPressed);
        internal static bool Backing => Board?.escapeKey.wasPressedThisFrame==true || Gamepad.current?.buttonEast.wasPressedThisFrame==true;

        static ButtonControl MouseButton(Act act) => Mouse.current is not Mouse mouse ? null : act switch
        {
            Act.Click or Act.Place or Act.Grab or Act.Dig=>mouse.leftButton, Act.Inspect or Act.Edit or Act.Pour=>mouse.rightButton, _=>null
        };

        static bool Shift => Board is Keyboard k && KeyMap.Shift(k);

        // Without any device nobody is at the controls.
        public bool Any => Board!=null || pad!=null;
        // Somebody can point at things. A keyboard alone cannot.
        internal static string ToolsKey => KeyMap.Now(KeyMap.Place.Foot,Key.Backquote);
        public bool Pointing => Mouse.current!=null || OnPad;

        public bool Down(Act act)
        {
            if(ToolInput || waiting[(int)act]) return false;
            // The keyboard and mouse also serve tools that poll outside the pilot's update.
            if(Context==Ctx.Entry && act is not (Act.Menu or Act.Enter or Act.Window or Act.Picture)) return false;
            if(act==Act.ScanMode && Context!=Ctx.Flight) return false;
            if(fired[(int)act]) return true;
            if(act==Act.Window) return Shift && Board.escapeKey.wasPressedThisFrame;
            if(MouseButton(act)?.wasPressedThisFrame==true) return true;
            if(act==Act.Quests) return Board?[KeyMap.QuestKey].wasPressedThisFrame==true;
            if(act==Act.Almanac) return Board?[Reading?AlmanacCloseKey:KeyMap.AlmanacKey].wasPressedThisFrame==true;
            if(Board is Keyboard k && byAct[(int)act] is Key[] keys)
                foreach(var key in keys) if(k[key].wasPressedThisFrame) return true;
            return false;
        }

        public bool Held(Act act) => !ToolInput && !waiting[(int)act] && Pressed(act);

        bool Pressed(Act act)
        {
            if(Context==Ctx.Entry || act==Act.ScanMode && Context!=Ctx.Flight) return false;
            if(kept[(int)act]) return true;
            if(MouseButton(act)?.isPressed==true) return true;
            if(Board is Keyboard k && byAct[(int)act] is Key[] keys)
                foreach(var key in keys) if(k[key].isPressed) return true;
            return false;
        }

        public bool Up(Act act) => !ToolInput && !waiting[(int)act] && (freed[(int)act] || MouseButton(act)?.wasReleasedThisFrame==true);

        // The digit along the top row or on the number pad, or -1.
        public static int Digit(int count)
        {
            if(Board is not Keyboard k) return -1;
            for(int i=0;i<count;i++)
                if(k[i==9?Key.Digit0:Key.Digit1+i].wasPressedThisFrame || k[i==9?Key.Numpad0:Key.Numpad1+i].wasPressedThisFrame) return i;
            return -1;
        }

        // Two opposite keys, as a stick at full tilt.
        static float Pair(Key more,Key less) => Board is Keyboard k ? (k[more].isPressed?1:0)-(k[less].isPressed?1:0) : 0;

        int waitingForRelease;
        internal int MoveKeys { get; private set; }
        public Vector3 Walk { get; private set; }

        internal void LostFocus()
        {
            blurred=true;
            Walk=Vector3.zero;
        }

        void ReadWalk(bool awake)
        {
            int keys=Board is Keyboard k ? (k.wKey.isPressed?1:0)|(k.aKey.isPressed?2:0)|
                (k.sKey.isPressed?4:0)|(k.dKey.isPressed?8:0) : 0;
            MoveKeys=awake && (Context & Ctx.World)!=0 && !game.Writing ? keys : 0;
            // A held flight or menu key must come up before it can start a stride.
            // A stride ends the first wake. Keep that very key down into the walk.
            bool waking=Context==Ctx.Seat && game.Bunk?.Waking==true;
            bool ready=awake && (waking || (Context & Ctx.Feet)!=0 && !game.ChangingSeat) && !game.Exterior &&
                !game.weather.DebugPanel.Open && !Down(Act.Weather);
            waitingForRelease=waking && ready ? 0 : ready && !blurred ? waitingForRelease & keys : keys;
            Walk=Vector3.zero;
            if(!ready) return;
            int fresh=keys & ~waitingForRelease;
            int Bit(int bit) => (fresh>>bit)&1;
            var stride=new Vector3(Bit(3)-Bit(1),0,Bit(0)-Bit(2));
            if(stride!=Vector3.zero) Walk=stride.normalized;
            else if(OnPad) Walk=new Vector3(left.x,0,left.y);
        }

        // The crane: across and away in the plane of the deck, the hook up and down.
        internal Vector3 Haul
        {
            get
            {
                bool stick=(Context & Ctx.Crane)!=0;
                var go=stick ? Curve(left,.5f) : Vector2.zero;
                float keys=(Board is Keyboard k && k[Key.Space].isPressed?1:0)-(Board is Keyboard b && (b[Key.LeftCtrl].isPressed || b[Key.C].isPressed)?1:0);
                return new(Either(Pair(Key.D,Key.A),go.x),Either(keys,stick?right2-left2:0),Either(Pair(Key.W,Key.S),go.y));
            }
        }
        // To the side somebody steps to when they leave the chair.
        internal bool Leftward => Pair(Key.D,Key.A)<0 || left.x<-.5f;

        // A drifting suit is flown with the same stick.
        bool Flying => (Context & (Ctx.Helm|Ctx.Space))!=0;
        static float Either(float keys,float stick) => keys!=0 ? keys : stick;
        // Little by accident must not end a cruise or a warp approach.
        static float Firm(float v,bool firm) => firm && Mathf.Abs(v)<.35f ? 0 : v;
        float Push(float v) => Firm(v,firm || cruising);
        // A thumb never pushes straight. Give the stronger direction a lane.
        static float Lane(float v,float other) => Mathf.Sign(v)*Mathf.Max(0,Mathf.Abs(v)-.22f*Mathf.Abs(other))/Mathf.Max(.01f,1-.22f*Mathf.Abs(other));
        public float Go => Either(Pair(Key.W,Key.S),Flying?Push(Lane(left.y,left.x)):0);
        public float Side => Either(Pair(Key.D,Key.A),Flying?Push(Lane(left.x,left.y)):0);
        public float Climb
        {
            get
            {
                float keys=(Board?.spaceKey.isPressed==true?1:0)-(Board is Keyboard k && (k.cKey.isPressed || k.leftCtrlKey.isPressed)?1:0);
                return Either(keys,Flying?Push(right2-left2):0);
            }
        }
        // To the right and nose down. The arrow keys ask for 25 degrees a
        // second, a stick at full tilt for as much as the mouse can get.
        public Vector2 Steer(FlightSettings settings)
        {
            var keys=new Vector2(Pair(Key.RightArrow,Key.LeftArrow),Pair(Key.DownArrow,Key.UpArrow));
            if(keys!=Vector2.zero || !steering) return keys;
            var stick=Curve(right,.55f)*(1.36f*settings.padSteer);
            return new Vector2(Firm(stick.x,firm),Firm(stick.y,firm)*(settings.padInvertSteer?1:-1));
        }
        public float Roll => (Held(Act.RollLeft)?1:0)-(Held(Act.RollRight)?1:0);
        public float Throttle => Either(Pair(Key.W,Key.S),(Context & Ctx.Bike)!=0?right2-left2:0);
        public float Turn => Either(Pair(Key.D,Key.A),(Context & Ctx.Bike)!=0?Curve(left,.4f).x:0);

        // Mouse travel in pixels.
        public static Vector2 Swing => Mouse.current?.delta.ReadValue() ?? Vector2.zero;

        // Notches of the wheel. A platform reports 1 or 120, a trackpad fractions.
        public float Wheel
        {
            get
            {
                float wheel=Mouse.current?.scroll.ReadValue().y ?? 0;
                if(Mathf.Abs(wheel)>12) wheel/=120;
                return wheel!=0 ? wheel : (Context & Ctx.Map)!=0 ? (right2-left2)*8*step : 0;
            }
        }
        internal static float Scroll => Mouse.current?.scroll.ReadValue().y ?? 0;

        // Context is sampled before a tool change. The notch that equips the
        // earth mover must not also widen the brush later in the same frame.
        internal bool BeltWheel => (Context&Ctx.Feet)!=0 && (Context==Ctx.Foot || Shift && !Held(Act.Parts))
            && !Held(Act.Click) && !Held(Act.Inspect);
        internal float ToolScroll => BeltWheel ? 0 : Scroll;

        // Degrees this frame while the right stick moves the head or the camera.
        const float LookAcross=205, LookUp=135;
        public Vector2 Gaze(FlightSettings settings,float dt)
        {
            if(steering || borrowed || (Context & (Ctx.Feet|Ctx.Flight|Ctx.Trike|Ctx.Seat|Ctx.Space|Ctx.Crane|Ctx.Placement))==0) return Vector2.zero;
            var look=Curve(right,.62f)*(settings.padLook*dt);
            return new Vector2(look.x*LookAcross,look.y*LookUp*(settings.padInvertLook?-1:1));
        }
        // Mouse and stick together, each with its own sense of up.
        public Vector2 Glance(FlightSettings settings,float dt)
        {
            var swing=Swing*settings.look;
            if(settings.lookInverted) swing.y=-swing.y;
            return swing+Gaze(settings,dt);
        }
        // The right stick for a wheel that lies over the view. It moves the head again
        // only after it has been let go of, or the last push would turn it.
        bool borrowed;
        internal Vector2 Borrow()
        {
            borrowed=true;
            return right;
        }
        // The same for the globe of the map.
        internal Vector2 Spin => Context==Ctx.Map ? Curve(right,.5f)*(620*step) : Vector2.zero;

        // Typed characters come from the keyboard alone. Every name has a default.
        internal static void Listen(Action<char> typed) { if(Board!=null) (typist=Board).onTextInput+=typed; }
        internal static void Ignore(Action<char> typed) { if(typist!=null) typist.onTextInput-=typed; }
        static Keyboard typist;
        internal bool Reading => game && game.Reading;
        // Told true while an input method of the system puts a word together.
        internal static void Compose(Action<bool> told)
        {
            if(composing!=null) composing.onIMECompositionChange-=Composed;
            composing=told==null?null:Board;
            composer=told;
            if(composing!=null) composing.onIMECompositionChange+=Composed;
        }
        static void Composed(UnityEngine.InputSystem.LowLevel.IMECompositionString text) => composer?.Invoke(text.Count>0);
        static Keyboard composing;
        static Action<bool> composer;
        internal static bool Command => Board is Keyboard k && (k.leftCommandKey.isPressed || k.rightCommandKey.isPressed || k.ctrlKey.isPressed);
        internal static bool Paste => Command && Board.vKey.wasPressedThisFrame;
    }

    public sealed partial class Expedition
    {
        readonly Hands hands=new();
        public Hands Hands { get { hands.Tick(this); return hands; } }
        internal bool Flying => InOrbit || Hovering;
        // The right stick turns the ship, not the head. It looks about while somebody is outside.
        internal bool Steerable => Seat==Station.Helm && !Exterior && (Flying || Waterborne) && EngineOn && !Route.Active && !CrewOutside;
    }
}
