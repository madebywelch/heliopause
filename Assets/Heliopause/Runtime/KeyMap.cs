using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Lets the player move every key. The game keeps reading the keys it always
    // read. Each keyboard event is rewritten before anybody sees it, so that a
    // new reader works without knowing about this, and so do texts naming keys.
    [AutoStaticsCleanup]
    public static partial class KeyMap
    {
        public enum Place { Foot, Helm, Trike, Everywhere, Off }

        internal sealed class Deed
        {
            internal readonly Place Place;
            internal readonly string Id, Title;
            internal readonly Key Normal;
            internal Deed(Place place,string id,string title,Key normal) => (Place,Id,Title,Normal)=(place,id,title,normal);
        }

        [NoAutoStaticsCleanup] // Fixed definitions. Only bound changes when a key moves.
        internal static readonly Deed[] Deeds={
            new(Place.Foot,"foot.ahead","Walk forward",Key.W),
            new(Place.Foot,"foot.back","Walk back",Key.S),
            new(Place.Foot,"foot.left","Step left",Key.A),
            new(Place.Foot,"foot.right","Step right",Key.D),
            new(Place.Foot,"foot.run","Run, transfer half or everything modifier",Key.LeftShift),
            new(Place.Foot,"foot.crouch","Crouch or sink, transfer one modifier",Key.LeftCtrl),
            new(Place.Foot,"foot.jump","Jump, climb or swim up",Key.Space),
            new(Place.Foot,"foot.use","Use, sit or lie down",Key.E),
            new(Place.Foot,"foot.mount","Ride a vehicle, brace a failed frame at the side door",Key.F),
            new(Place.Foot,"foot.hose","Charger, air, case or bread, Builder: colour, Dig: level",Key.R),
            new(Place.Foot,"foot.plant","Cold sleep, wake or open plant case",Key.N),
            new(Place.Foot,"foot.pair","Name Cellarers",Key.J),
            new(Place.Foot,"foot.lash","Lash down, undo the strap",Key.L),
            new(Place.Foot,"foot.pack","Inventory",Key.Tab),
            new(Place.Foot,"foot.tools","Hold to choose a multi-tool mode",Key.Backquote),
            new(Place.Foot,"foot.parts","Builder: all parts",Key.Q),
            new(Place.Foot,"foot.drop","Drop",Key.Q),
            new(Place.Foot,"foot.next","Next place, foam colour, transfer stack",Key.T),
            new(Place.Foot,"foot.kind","Transfer all of a kind",Key.G),
            new(Place.Foot,"foot.takeBack","Builder: take back, send the ship on",Key.Z),
            new(Place.Foot,"foot.undo","Builder: take down",Key.X),
            new(Place.Foot,"foot.copy","Builder: copy",Key.C),
            new(Place.Helm,"ship.ahead","Go",Key.W),
            new(Place.Helm,"ship.back","Back up",Key.S),
            new(Place.Helm,"ship.left","Strafe left",Key.A),
            new(Place.Helm,"ship.right","Strafe right",Key.D),
            new(Place.Helm,"ship.rise","Lift off or rise",Key.Space),
            new(Place.Helm,"ship.sink","Descend",Key.C),
            new(Place.Helm,"ship.boost","Boost",Key.LeftShift),
            new(Place.Helm,"ship.rollLeft","Roll left",Key.Q),
            new(Place.Helm,"ship.rollRight","Roll right",Key.E),
            new(Place.Helm,"ship.brake","Brake and hold",Key.X),
            new(Place.Helm,"ship.cruise","Cruise",Key.Z),
            new(Place.Helm,"ship.engine","Start or stop engines",Key.I),
            new(Place.Helm,"ship.hover","Brake / release hold",Key.H),
            new(Place.Helm,"ship.gear","Raise or lower gear",Key.L),
            new(Place.Helm,"ship.ramp","Stern ramp",Key.G),
            new(Place.Helm,"ship.level","Level the ship",Key.R),
            new(Place.Helm,"ship.warp","Warp",Key.J),
            new(Place.Helm,"ship.time","Fast time in orbit",Key.T),
            new(Place.Helm,"ship.stand","Leave the helm",Key.F),
            new(Place.Helm,"ship.pulse","Scan pulse",Key.Tab),
            new(Place.Helm,"ship.scanMode","Scanner mode",Key.N),
            new(Place.Helm,"ship.point","Pointer for the screens",Key.LeftAlt),
            new(Place.Trike,"trike.ahead","Drive forward",Key.W),
            new(Place.Trike,"trike.back","Reverse",Key.S),
            new(Place.Trike,"trike.left","Steer left",Key.A),
            new(Place.Trike,"trike.right","Steer right",Key.D),
            new(Place.Trike,"trike.brake","Brake",Key.Space),
            new(Place.Trike,"trike.leave","Get off",Key.F),
            new(Place.Trike,"trike.power","Power",Key.I),
            new(Place.Trike,"trike.lamp","Headlight",Key.L),
            new(Place.Trike,"trike.guide","Next target",Key.N),
            new(Place.Trike,"trike.page","Switch the display",Key.Tab),
            new(Place.Trike,"trike.distance","Outside view nearer or farther",Key.C),
            new(Place.Trike,"trike.point","Pointer for the display",Key.LeftAlt),
            new(Place.Everywhere,"all.map","Star map",Key.M),
            new(Place.Everywhere,"all.mark","Mark this spot",Key.K),
            new(Place.Everywhere,"all.scan","Hold to scan hull",Key.O),
            new(Place.Everywhere,"all.outside","Outside view",Key.V),
            new(Place.Everywhere,"all.steps","Boarding steps",Key.B),
            new(Place.Everywhere,"all.numbers","Sound names and debug layer",Key.P),
            new(Place.Everywhere,"all.almanac","Almanac",Key.F1),
            new(Place.Everywhere,"all.quests","Quests",Key.F5),
            new(Place.Everywhere,"all.news","What is new",Key.Y),
            new(Place.Everywhere,"all.shot","Take a picture",Key.U),
            new(Place.Everywhere,"all.crew","Crew in multiplayer",Key.F2),
            new(Place.Everywhere,"all.weather","Creative",Key.F4)
        };

        const int Size=(int)Key.OEM5+64;
        static Key[] bound=Normals();
        static readonly bool[] held=new bool[Size], quiet=new bool[Size], heard=new bool[Size];
        static Key[] goes;
        static readonly Dictionary<string,string> told=new(), caps=new();
        static Place here=Place.Off, seat=Place.Foot;
        static string saved="";
        static bool listening;

        internal static bool Changed => saved.Length>0;
        static Key[] Normals() => Array.ConvertAll(Deeds,d=>d.Normal);
        internal static Key Bound(int deed) => bound[deed];

        // Menus read physical keys. In flight Rewrite already routes this to F1.
        internal static Key QuestKey => here==Place.Off && Changed
            ? bound[Array.FindIndex(Deeds,d=>d.Normal==Key.F5)] : Key.F5;
        internal static Key AlmanacKey => here==Place.Off && Changed
            ? bound[Array.FindIndex(Deeds,d=>d.Normal==Key.F1)] : Key.F1;

        // Escape always leads out, Enter and the arrows work the menus and the
        // numbers belong to the hotbar.
        internal static bool Allowed(Key key) => key is not (Key.None or Key.Escape or Key.Enter or Key.NumpadEnter or
            Key.LeftArrow or Key.RightArrow or Key.UpArrow or Key.DownArrow or Key.CapsLock or Key.LeftMeta or Key.RightMeta or
            (>=Key.Digit1 and <=Key.Digit0) or (>=Key.Numpad1 and <=Key.Numpad8) or Key.IMESelected or Key.PrintScreen) && (int)key<Size;

        static bool Meet(Place a,Place b) => a==b || a==Place.Everywhere || b==Place.Everywhere;

        static readonly int parts=Array.FindIndex(Deeds,d=>d.Id=="foot.parts");
        static readonly int drop=Array.FindIndex(Deeds,d=>d.Id=="foot.drop");
        internal static string DropCap => Hands.Sign(bound[drop]).ToString();
        static bool Shared(int a,int b) => a==parts && b==drop || a==drop && b==parts;

        static int Holder(Key[] keys,Key key,Place place,int except)
        {
            for(int i=0;i<keys.Length;i++) if(i!=except && !Shared(i,except) && keys[i]==key && Meet(Deeds[i].Place,place)) return i;
            return -1;
        }

        // A key that is taken swaps places. Returns what stands in the way.
        internal static string Assign(FlightSettings settings,int deed,Key key) => Assign(settings,deed,key,out _);

        internal static string Assign(FlightSettings settings,int deed,Key key,out string swapped)
        {
            swapped=null;
            if(!Allowed(key)) return $"{Name(key)} cannot be moved.";
            var next=(Key[])bound.Clone();
            var old=next[deed];
            if(old==key) return null;
            for(int other;(other=Holder(next,key,Deeds[deed].Place,deed))>=0;)
            {
                if(Holder(next,old,Deeds[other].Place,deed) is var third && third>=0 && third!=other)
                    return $"{Name(key)} is {Deeds[other].Title}. Change that one first.";
                next[other]=old;
                swapped=$"{Name(old)} is now {Deeds[other].Title}.";
            }
            next[deed]=key;
            // Swapping away from a shared key must not leave a third action on it.
            for(int i=0;i<next.Length;i++)
                if(Holder(next,next[i],Deeds[i].Place,i)>=0) return "Move one of the shared keys first.";
            Use(next);
            settings.keys=saved;
            settings.Revision++;
            return null;
        }

        internal static void Reset(FlightSettings settings)
        {
            Use(Normals());
            settings.keys="";
            settings.Revision++;
        }

        static string Describe(Key[] keys)
        {
            var text=new StringBuilder();
            for(int i=0;i<keys.Length;i++)
                if(keys[i]!=Deeds[i].Normal) text.Append(text.Length>0?";":"").Append(Deeds[i].Id).Append('=').Append(keys[i]);
            return text.ToString();
        }

        // Unknown names are left out. If two actions still share a key, the
        // whole list is, because guessing could leave an action without one.
        static Key[] Decode(string text)
        {
            var keys=Normals();
            // Came later than the list of some pilots, who may have given the key away.
            var late=new[]{ Array.FindIndex(Deeds,d=>d.Id=="ship.scanMode"),Array.FindIndex(Deeds,d=>d.Id=="foot.lash"),Array.FindIndex(Deeds,d=>d.Id=="foot.tools"),
                Array.FindIndex(Deeds,d=>d.Id=="foot.plant"),Array.FindIndex(Deeds,d=>d.Id=="foot.pair"),Array.FindIndex(Deeds,d=>d.Id=="foot.kind"),drop,Array.FindIndex(Deeds,d=>d.Id=="all.quests") };
            foreach(int deed in late) keys[deed]=Key.None;
            foreach(var part in (text??"").Split(';'))
            {
                int at=part.IndexOf('=');
                int deed=at<0?-1:Array.FindIndex(Deeds,d=>d.Id==part[..at]);
                if(deed>=0 && Enum.TryParse(part[(at+1)..],out Key key) && Enum.IsDefined(typeof(Key),key) && Allowed(key)) keys[deed]=key;
            }
            bool migrateQuests=keys[late[^1]]==Key.None;
            // Follow the displaced defaults to the key they left free.
            foreach(int mode in late)
            {
                if(keys[mode]!=Key.None) continue;
                keys[mode]=Deeds[mode].Normal;
                for(int i=0;i<keys.Length;i++)
                {
                    int taken=Holder(keys,keys[mode],Deeds[mode].Place,mode);
                    if(taken<0) break;
                    keys[mode]=Deeds[taken].Normal;
                }
            }
            // A displaced seat key may still be occupied in another seat.
            int quests=late[^1];
            if(migrateQuests && Holder(keys,keys[quests],Place.Everywhere,quests)>=0)
                for(Key spare=Key.F6;(int)spare<Size;spare++)
                    if(Allowed(spare) && Enum.IsDefined(typeof(Key),spare) && Holder(keys,spare,Place.Everywhere,quests)<0) { keys[quests]=spare; break; }
            for(int i=0;i<keys.Length;i++) if(Holder(keys,keys[i],Deeds[i].Place,i)>=0) return Normals();
            return keys;
        }

        internal static string Mend(string text) => Describe(Decode(text));

        internal static void Load(FlightSettings settings)
        {
            if(settings.keys!=saved || FlightSettings.Desktop && !listening) Use(Decode(settings.keys));
        }

        static void Use(Key[] keys)
        {
            bound=keys;
            saved=Describe(keys);
            told.Clear();
            caps.Clear();
            Route();
            bool listen=Changed || FlightSettings.Desktop;
            if(listen==listening) return;
            listening=listen;
            if(listening) InputSystem.onEvent+=Rewrite;
            else InputSystem.onEvent-=Rewrite;
            Forget();
        }

        // Called every frame with where the player is. Naming a place and the
        // settings read the keyboard as it is printed, and the map has keys of
        // its own that only the ones for everywhere can touch.
        internal static void Follow(Expedition game)
        {
            seat=game.Seat switch
            {
                Expedition.Station.Helm => Place.Helm,
                Expedition.Station.Riding => Place.Trike,
                _ => Place.Foot
            };
            bool builder=!game.Pack.Open && game.Pack.Function==Inventory.Tool.Builder;
            bool changed=builder!=building;
            building=builder;
            Enter(game.Reading || game.QuestsOpen || game.Map.Naming || game.Board?.Typing==true || game.Chat?.Open==true || game.Paused && !game.Pack.Open && game.Crew?.MenuOpen!=true ? Place.Off :
                game.Map.Open || game.Crew?.MenuOpen==true ? Place.Everywhere : seat,changed);
        }

        static bool building;
        internal static void Enter(Place place,bool refresh=false)
        {
            if(place==here && !refresh) return;
            here=place;
            told.Clear();
            caps.Clear();
            if(!Changed) { Route(); return; }
            // A key held while sitting down must not become an order at the
            // helm. It stays silent until it has been let go once.
            var before=goes;
            Route();
            for(int i=0;i<Size;i++) quiet[i]=held[i] && (quiet[i] || before[i]!=goes[i]);
            var board=Keyboard.current;
            if(board==null) return;
            var down=new List<Key>();
            for(int i=0;i<Size;i++) if(held[i]) down.Add((Key)i);
            if(down.Count>0) InputSystem.QueueStateEvent(board,new KeyboardState(down.ToArray()));
        }

#if UNITY_EDITOR
        // Generated cleanup resets listening and goes but cannot detach the input callback.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void BeginPlay() => Application.quitting+=EndPlay;

        static void EndPlay()
        {
            Application.quitting-=EndPlay;
            InputSystem.onEvent-=Rewrite;
            Forget();
        }
#endif

        // Another program has the keyboard. Nobody will say what is let go.
        internal static void Forget()
        {
            toggle=false;
            Array.Clear(held,0,Size);
            Array.Clear(quiet,0,Size);
        }

        // From the key pressed to the key the game listens for.
        static void Route()
        {
            goes=new Key[Size];
            for(int i=0;i<Size;i++) goes[i]=(Key)i;
            if(here==Place.Off) return;
            for(int i=0;i<Deeds.Length;i++)
                if(Deeds[i].Place==here || Deeds[i].Place==Place.Everywhere) goes[(int)Deeds[i].Normal]=Key.None;
            for(int i=0;i<Deeds.Length;i++)
                if(Deeds[i].Place==here || Deeds[i].Place==Place.Everywhere)
                {
                    // Only one action listens to logical Q in each context.
                    if(i==(building?drop:parts)) continue;
                    goes[(int)bound[i]]=Deeds[i].Normal;
                }
        }

        static bool toggle;
        internal static bool TakeScreenToggle()
        {
            bool pressed=toggle;
            toggle=false;
            return pressed;
        }

        // Read the physical chord before mapping F or Enter to another action.
        // Keep the trigger silent until release, even if the modifiers go up first.
        static void Shortcut(InputEventPtr e,Keyboard board)
        {
            bool Down(Key key) => board[key].ReadValueFromEvent(e,out float value)?value>.5f:held[(int)key];
            bool windows=FlightSettings.Windows;
            Key trigger=windows?Key.Enter:Key.F;
            if(held[(int)trigger] || !Down(trigger)) return;
            if(windows ? Down(Key.LeftAlt) || Down(Key.RightAlt) :
                (Down(Key.LeftCtrl) || Down(Key.RightCtrl)) && (Down(Key.LeftMeta) || Down(Key.RightMeta)))
                toggle=quiet[(int)trigger]=true;
        }

        internal static bool ScreenEvent(Event e) => e.type==EventType.KeyDown && (FlightSettings.Windows ?
            e.alt && (e.keyCode==KeyCode.Return || e.character is '\r' or '\n') :
            e.control && e.command && e.keyCode==KeyCode.F);

        static void Rewrite(InputEventPtr e,InputDevice device)
        {
            if(device is not Keyboard board || !e.IsA<StateEvent>() && !e.IsA<DeltaStateEvent>()) return;
            if(FlightSettings.Desktop) Shortcut(e,board);
            Array.Clear(heard,0,Size);
            foreach(var key in board.allKeys)
            {
                if(key==null) continue;
                int i=(int)key.keyCode;
                if(i<=0 || i>=Size) continue;
                if(key.ReadValueFromEvent(e,out float value)) held[i]=value>.5f;
                if(!held[i]) quiet[i]=false;
                else if(!quiet[i] && goes[i]!=Key.None) heard[(int)goes[i]]=true;
            }
            foreach(var key in board.allKeys)
            {
                if(key==null) continue;
                int i=(int)key.keyCode;
                if(i>0 && i<Size && heard[i]!=held[i]) key.WriteValueIntoEvent(heard[i]?1f:0f,e);
            }
        }

        // The way back to a window works whatever became of Shift.
        internal static bool Shift(Keyboard board) =>
            board.shiftKey.isPressed || held[(int)Key.LeftShift] || held[(int)Key.RightShift];

        // Key is a physical position. Unity refreshes KeyControl.displayName
        // when the OS layout changes, even on the same keyboard.
        static readonly Dictionary<Key,string> legends=new();
        static readonly string[] printed=new string[Size];
        static Font legendFont;
        static int legendFrame=-1;
        internal static int LegendRevision { get; private set; }

        internal static void ReadLegends(Font font)
        {
            if(legendFrame==Time.frameCount) return;
            legendFrame=Time.frameCount;
            var board=Keyboard.current;
            bool refresh=legendFont!=font;
            legendFont=font;
            for(Key key=Key.A;key<=Key.Z;key++) Read(key);
            for(Key key=Key.Backquote;key<=Key.Equals;key++) Read(key);

            void Read(Key key)
            {
                string label=board?[key]?.displayName;
                if(!refresh && printed[(int)key]==label) return;
                printed[(int)key]=label;
                Legend(key,label,font);
            }
        }

        internal static void Legend(Key key,string label,Font font)
        {
            // Ignore descriptive names, dead keys without a mark and missing glyphs.
            string name=null;
            if(label?.Length==1)
            {
                char c=char.ToUpperInvariant(label[0]);
                if(c is >= '!' and <= '~' || (char.IsLetterOrDigit(c) || char.IsPunctuation(c) || char.IsSymbol(c))
                    && c!='\uFFFD' && font && font.HasCharacter(c))
                    name=c.ToString();
            }
            if(name==null || name==DefaultName(key)) legends.Remove(key);
            else legends[key]=name;
            told.Clear();
            LegendRevision++;
        }

        internal static string Name(Key key) => legends.TryGetValue(key,out var name)?name:DefaultName(key);

        static string DefaultName(Key key) => key switch
        {
            Key.LeftShift => "Shift", Key.RightShift => "Right Shift",
            Key.LeftCtrl => "Ctrl", Key.RightCtrl => "Right Ctrl",
            Key.LeftAlt => FlightSettings.Windows?"Alt":"Option", Key.RightAlt => FlightSettings.Windows?"Right Alt":"Right Option",
            Key.LeftBracket => "[", Key.RightBracket => "]", Key.Backslash => "\\", Key.Slash => "/",
            Key.Semicolon => ";", Key.Quote => "'", Key.Comma => ",", Key.Period => ".",
            Key.Minus => "-", Key.Equals => "=", Key.Backquote => "`",
            // Short, because it has to fit where one letter was.
            >=Key.Numpad0 and <=Key.Numpad9 => $"Num {(int)key-(int)Key.Numpad0}",
            Key.NumpadPlus => "Num +", Key.NumpadMinus => "Num -", Key.NumpadMultiply => "Num *", Key.NumpadDivide => "Num /",
            Key.NumpadPeriod => "Num .", Key.NumpadEquals => "Num =", Key.ScrollLock => "Scroll", Key.ContextMenu => "Menu", Key.NumLock => FlightSettings.Windows?"Num Lock":"Clear",
            Key.PageUp => "Page up", Key.PageDown => "Page down", Key.Escape => "Esc",
            >=Key.Digit1 and <=Key.Digit9 => ((int)key-(int)Key.Digit1+1).ToString(), Key.Digit0 => "0",
            _ => key.ToString()
        };

        static Key Under(Place place,Key normal)
        {
            for(int i=0;i<Deeds.Length;i++)
                if(Deeds[i].Normal==normal && (Deeds[i].Place==place || Deeds[i].Place==Place.Everywhere)) return bound[i];
            return normal;
        }

        // The key that does this now, for a text that puts its own together.
        internal static string Now(Place place,Key normal) => Name(Under(place,normal));

        // The same key as a drawn cap, for texts that go through PadSigns. Without
        // a place it is a key that nobody can move, or one that a window reads itself.
        internal static string Cap(Place place,string key) => Hands.Sign(Under(place,Enum.Parse<Key>(key))).ToString();
        internal static string Cap(string key) => Hands.Sign(Enum.Parse<Key>(key)).ToString();

        internal static readonly string VerticalArrows=Cap("UpArrow")+Cap("DownArrow");
        internal static readonly string HorizontalArrows=Cap("LeftArrow")+Cap("RightArrow");
        internal static readonly string Arrows=VerticalArrows+HorizontalArrows;

        // For the glass panels, which know their keys by name.
        internal static string Now(Place place,string key) => Now(place,Enum.Parse<Key>(key,true));

        // A key in a hint stands alone: after a verb, at the start, or behind a
        // slash or a gap, and before a gap, a slash or what it does. Single
        // letters that mean something else, such as N 040, never look like that.
        const string After=@"(?<=\b(?:[Pp]ress|PRESS|[Tt]ap|TAP|[Hh]old|HOLD|[Uu]se|[Tt]hen|[Oo]r|[Aa]nd|[Ww]ith) )",
            Before=@"(?<=^|[/\[] +|  |[.,:] |\b(?:Option|Alt) \+ )", Word="(?:Space|SPACE|Shift|SHIFT|Ctrl|Option|Opt|Tab|TAB|F1|F2|F4)";
        internal const char Told='\u2060';
        // What key names need beyond the letters every screen has.
        internal const string Signs="[]\\;',.-=`/+*";
        static string Pattern(string words) => @"(?<movement>\bW *A *S *D\b)|"+After+@"(?:[A-Z`]|"+words+@")(?![\w/])|"+Before+words+@"(?![\w])|"+
            Before+@"(?:[B-Z](?=  | /| \]|$(?<=/ *.)| [a-z]| TO | AT | BRAKES)(?! / MAX)|A(?=  | / ))";
        static readonly Regex hint=new(Pattern(Word),RegexOptions.CultureInvariant);
        static readonly Regex drawnHint=new(Pattern("(?:"+Word+"|F5|Esc|Enter|Wheel|[Cc]lick|[Ll]eft[- ](?:click|button)|[Rr]ight[- ](?:click|button))"),RegexOptions.CultureInvariant);
        // Some hints speak of the place the player has to go to.
        static readonly Regex atHelm=new(@"(?i)\bat the helm\b",RegexOptions.CultureInvariant);
        static readonly Regex onFoot=new(@"(?i)\bside door\b|\bwalk aft\b|\bface the\b|hose|\bconnect|service|marked place|set down|pick up|any free floor|on the floor",RegexOptions.CultureInvariant);

        // The text as it should read with the keys the player chose.
        internal static string Tell(string text)
        {
            if(string.IsNullOrEmpty(text) || text[0]==Told) return text;
            if(!Changed && legends.Count==0) return Alt(text);
            if(told.TryGetValue(text,out var known)) return known;
            // Hints with running numbers in them would fill the memory.
            if(told.Count>400) told.Clear();
            return told[text]=Alt(Tell(text,here==Place.Off ? seat : here));
        }

        internal static string Caps(string text)
        {
            if(string.IsNullOrEmpty(text) || text[0]==Told) return text;
            if(caps.TryGetValue(text,out var known)) return known;
            if(caps.Count>400) caps.Clear();
            return caps[text]=Alt(Tell(text,here==Place.Off ? seat : here,true));
        }

        internal static string Tell(string text,Place place,bool draw=false) => (draw?drawnHint:hint).Replace(text,m =>
        {
            if(m.Groups["movement"].Success)
            {
                var movement=new StringBuilder();
                foreach(char c in m.Value)
                {
                    if(c==' ') { movement.Append(c); continue; }
                    var physical=Under(place,Key.A+(c-'A'));
                    movement.Append(draw?Hands.Sign(physical).ToString():Name(physical));
                }
                return movement.ToString();
            }
            if(draw)
            {
                switch(m.Value.ToLowerInvariant())
                {
                    case "click": case "left click": case "left-click": case "left button": return Hands.LeftClick.ToString();
                    case "right click": case "right-click": case "right button": return Hands.RightClick.ToString();
                    case "wheel": return Hands.MouseWheel.ToString();
                    case "esc": return Cap("Escape");
                    case "enter": return Cap("Enter");
                }
            }
            int from=m.Index, to=m.Index+m.Length;
            while(from>0 && !Ends(text,from-1)) from--;
            while(to<text.Length && !Ends(text,to)) to++;
            string about=text[from..to];
            var there=atHelm.IsMatch(about) ? seat==Place.Trike?Place.Trike:Place.Helm : onFoot.IsMatch(about) ? Place.Foot :
                place==Place.Everywhere && about.EndsWith("to stand") ? seat : place;
            var key=m.Value.ToUpperInvariant() switch
            {
                "`" => Key.Backquote, "SPACE" => Key.Space, "SHIFT" => Key.LeftShift, "CTRL" => Key.LeftCtrl, "OPTION" or "OPT" => Key.LeftAlt,
                "TAB" => Key.Tab, "F1" => Key.F1, "F2" => Key.F2, "F4" => Key.F4, "F5" => Key.F5, var letter => Key.A+(letter[0]-'A')
            };
            if(draw) return Hands.Sign(Under(there,key)).ToString();
            var actual=Under(there,key);
            if(actual==key && !legends.ContainsKey(key)) return m.Value;
            string name=Name(actual);
            // Painted labels are in capitals, sentences are not.
            return m.Length>1 && m.Value==m.Value.ToUpperInvariant() || text==text.ToUpperInvariant() ? name.ToUpperInvariant() : name;
        });

        // An article can cover several seats. Translate its default positions
        // without applying the bindings of whichever seat opened the book.
        static readonly Regex guideKeys=new(@"\bWASD\b|(?<=\b(?:[Pp]ress|[Hh]old|[Tt]ap|[Rr]elease|[Ww]ith|[Uu]se|[Tt]hen|[Oo]n|Alt \+|Option \+) )[A-Z]\b",
            RegexOptions.CultureInvariant);
        internal static string Guide(string text) => legends.Count==0 || string.IsNullOrEmpty(text)?text:
            guideKeys.Replace(text,m=>m.Value=="WASD"?Name(Key.W)+Name(Key.A)+Name(Key.S)+Name(Key.D):Name(Key.A+(m.Value[0]-'A')));

        // The hints are written for a Mac. A keyboard for Windows prints Alt on
        // that key. Most texts do not name it and cost one search.
        static readonly Regex option=new(@"\b(?:Option|OPTION|Opt)\b",RegexOptions.CultureInvariant);
        static string Alt(string text) => FlightSettings.Windows ? WindowsAlt(text) : text;
        static string WindowsAlt(string text) => text.IndexOf("opt",StringComparison.OrdinalIgnoreCase)<0 ? text :
            option.Replace(text,m=>m.Value=="OPTION"?"ALT":"Alt");

        // The shared guide and change log sometimes give both shortcuts.
        // Choose the Windows one before replacing standalone key names.
        internal static string WindowsHint(string text) => WindowsAlt(text
            .Replace("Alt+Enter or Ctrl+Cmd+F on Mac","Alt+Enter")
            .Replace("Option+E on Mac or Alt+E on Windows","Alt+E")
            .Replace("Option + E on Mac or Alt + E on Windows","Alt + E")
            .Replace("Option + E or Alt + E","Alt + E")
            .Replace("Alt or Option","Alt")
            .Replace("Option or Alt","Alt"));

        static bool Ends(string text,int at) => text[at] is '/' or ',' || text[at]=='.' && (at+1==text.Length || text[at+1]==' ');
    }
}
