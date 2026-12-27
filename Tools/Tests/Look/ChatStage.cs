using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // An editor without a window drops key events. This draws the panel in its
    // place and hands it one event a frame, so the text field handles the same
    // events as in a player.
    public sealed class ChatHands : MonoBehaviour
    {
        internal readonly Queue<Event> Events=new();
        // One part of the panel, clicked. Unity moves the mouse of an event
        // back when the matrix is set, so a click goes to the part itself.
        internal readonly Queue<(Action part,Vector2 at)> Clicks=new();
        ChatPanel panel;
        Action draw;
        bool wanted;

        void Awake()
        {
            panel=GetComponent<ChatPanel>();
            draw=(Action)typeof(ChatPanel).GetMethod("OnGUI",BindingFlags.Instance|BindingFlags.NonPublic).CreateDelegate(typeof(Action),panel);
            useGUILayout=false;
        }

        void LateUpdate()
        {
            wanted=panel.enabled;
            panel.enabled=false;
        }

        void OnGUI()
        {
            if(!wanted || Event.current.type!=EventType.Repaint) return;
            var frame=Event.current;
            if(Clicks.Count!=0)
            {
                var (part,at)=Clicks.Dequeue();
                Event.current=new Event { type=EventType.MouseDown,button=0,clickCount=1,mousePosition=at };
                part();
                Event.current=frame;
                return;
            }
            if(Events.Count==0) { draw(); return; }
            Event.current=Events.Dequeue();
            draw();
            Event.current=frame;
        }
    }

    // The chat as a player sees it, at the size of a small window and of a
    // large screen, and the real text field typed into with real key events.
    // The other people are pilots without a connection. What they say takes the
    // way of every line: through the host's rules and into the panel. It needs
    // the game's internals, so render.sh compiles it beside them.
    public sealed class ChatStage
    {
        const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        public Expedition game;
        public Func<string,IEnumerator> Both;
        public Func<int,IEnumerator> Frames;
        public Func<Key,IEnumerator> Tap;
        public Action<Key[]> Press;
        public Action Stand;
        ChatHands hands;
        int wrong;

        ChatPanel Panel => game.Chat;
        ChatComposer Draft => game.Chat.Composer;

        IEnumerator Send(KeyCode key,char letter='\0',EventModifiers with=EventModifiers.None)
        {
            // Unity marks these keys, and the text field looks for the mark.
            if(key is KeyCode.Backspace or KeyCode.LeftArrow or KeyCode.RightArrow or KeyCode.UpArrow or KeyCode.DownArrow or KeyCode.PageUp or KeyCode.PageDown) with|=EventModifiers.FunctionKey;
            hands.Events.Enqueue(new Event { type=EventType.KeyDown,keyCode=key,character=letter,modifiers=with });
            yield return Handled();
        }
        IEnumerator Type(string text)
        {
            foreach(char c in text) hands.Events.Enqueue(new Event { type=EventType.KeyDown,character=c });
            yield return Handled();
        }
        IEnumerator Handled()
        {
            for(int i=0;i<600 && hands.Events.Count!=0;i++) yield return Frames(1);
            yield return Frames(2);
        }
        IEnumerator Click(float x,float y,string part,params object[] with)
        {
            hands.Clicks.Enqueue((()=>typeof(ChatPanel).GetMethod(part,Instance).Invoke(Panel,with),new Vector2(x,y)));
            yield return Frames(3);
        }
        void Marked(string what,int from,int to)
        {
            int Field(string name) => (int)typeof(ChatPanel).GetField(name,Instance).GetValue(Panel);
            Check(Field("cursor")==to && Field("anchor")==from,$"{what}: caret {Field("cursor")}, selection from {Field("anchor")}");
        }
        void Check(bool right,string what)
        {
            if(!right) wrong++;
            Debug.Log("LOOK chat "+(right?"PASS ":"FAIL ")+what);
        }
        int Caret => (int)typeof(ChatPanel).GetField("cursor",Instance).GetValue(Panel);
        void Same(string what,string wanted)
        {
            bool right=Draft.Text==wanted;
            Check(right,right?what:$"{what}: \"{Draft.Text}\", not \"{wanted}\", clipboard \"{GUIUtility.systemCopyBuffer}\", keyboard control {GUIUtility.keyboardControl}");
        }

        readonly Dictionary<int,int> chatNumbers=new();
        void Speak(int who,int channel,string text)
        {
            chatNumbers.TryGetValue(who,out int n);
            chatNumbers[who]=++n;
            var bytes=ChatWire.Encode(new ChatWire.Say { Number=n,Channel=channel,Text=text });
            if(game.Crew.Get<CrewChat>().Receive(who,new BinaryReader(new MemoryStream(bytes)))!=Verdict.Applied) throw new InvalidOperationException("LOOK chat line refused");
        }

        // What the chat costs in a frame while nobody speaks.
        void Silent()
        {
            var count=UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            int Cost(Action work)
            {
                count.FilterToCurrentThread();
                count.enabled=false;
                count.enabled=true;
                work();
                count.enabled=false;
                count.CollectFromAllThreads();
                return count.sampleBlockCount;
            }
            var chat=game.Crew.Get<CrewChat>();
            void Quiet() { for(int i=0;i<1000;i++) { Panel.Tick(null); chat.Tick(.02f,true); } }
            Quiet();
            object kept=null;
            int silent=Cost(Quiet),known=Cost(()=>kept=new byte[64]);
            if(silent!=0 || known<1 || kept==null || Panel.enabled) throw new InvalidOperationException($"LOOK chat: {silent} allocations in a thousand silent frames, {known} for one known, panel {Panel.enabled}");
            var clock=System.Diagnostics.Stopwatch.StartNew();
            Quiet();
            Debug.Log(FormattableString.Invariant($"LOOK chat PASS a thousand silent frames allocate nothing and take {clock.Elapsed.TotalMilliseconds:F2} ms"));
        }

        IEnumerator Open()
        {
            yield return Tap(Key.Enter);
            yield return Frames(4);
            if(!Panel.Open) throw new InvalidOperationException("LOOK chat: Enter did not open it");
        }

        public IEnumerator Play()
        {
            hands=game.gameObject.AddComponent<ChatHands>();
            // Somebody who plays alone.
            Stand();
            yield return Frames(60);
            yield return Open();
            yield return Both("01-alone");
            yield return Type("Is anybody here?");
            Draft.Armed=true;
            yield return Send(KeyCode.Return,'\n');
            Same("alone, Enter keeps the text","Is anybody here?");
            Marked("and nothing is selected",16,16);
            yield return Both("02-alone-enter");

            // The real text field.
            yield return Send(KeyCode.A,'\0',EventModifiers.Command);
            yield return Type("one two three");
            Same("typing over a selection replaces it","one two three");
            yield return Send(KeyCode.LeftArrow,'\0',EventModifiers.Shift|EventModifiers.Alt);
            yield return Send(KeyCode.C,'\0',EventModifiers.Command);
            yield return Send(KeyCode.Backspace);
            Same("a word selected backwards and deleted","one two ");
            yield return Send(KeyCode.LeftArrow,'\0',EventModifiers.Command);
            yield return Send(KeyCode.V,'\0',EventModifiers.Command);
            Same("pasted at the start of the line","threeone two ");
            GUIUtility.systemCopyBuffer=" a\U0001F600b\nc ";
            yield return Send(KeyCode.V,'\0',EventModifiers.Command);
            Same("an emoji and a line break are taken out of what is pasted","three ab c one two ");
            Check(Draft.Note.Contains("text only"),"a note tells about the emoji");
            yield return Type("X");
            Same("the caret stays behind the pasted words","three ab c Xone two ");
            yield return Send(KeyCode.Tab,'\t');
            Same("Tab carries it and types nothing","three ab c Xone two ");
            yield return Send(KeyCode.A,'\0',EventModifiers.Command);
            yield return Type("/p on my way 你好 é");
            Same("a slash word typed letter by letter is taken away","on my way 你好 é");
            Check(Draft.Channel==ChatText.Party,"and its channel is chosen");
            yield return Send(KeyCode.A,'\0',EventModifiers.Command);
            yield return Send(KeyCode.Backspace);
            Same("everything selected and deleted","");
            yield return Send(KeyCode.Escape,'\u001b');
            Check(!Panel.Open && !game.Paused,"Escape closes the chat and nothing else");
            if(Panel.Open) throw new InvalidOperationException("LOOK chat: it cannot be closed");

            // A session with four more people.
            game.OpenTitle();
            yield return Frames(10);
            game.Crew.Shelf="look.";
            game.Crew.OpenMenu();
            game.Crew.Name="Robin";
            game.Crew.Address="127.0.0.1";
            // Another run on this machine may hold the port for a while.
            for(double until=Time.realtimeSinceStartupAsDouble+900;!game.Crew.Active && Time.realtimeSinceStartupAsDouble<until;)
            {
                if(!game.Crew.Connecting) game.Crew.Host();
                for(double pause=Time.realtimeSinceStartupAsDouble+3;!game.Crew.Active && Time.realtimeSinceStartupAsDouble<pause;) yield return Frames(1);
            }
            if(!game.Crew.Active) throw new InvalidOperationException("LOOK chat: no session. "+game.Crew.Status);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            // The ground of a new landing arrives over some frames.
            bool Stood() { try { Stand(); return true; } catch(InvalidOperationException) { return false; } }
            for(int i=0;i<900 && !Stood();i++) yield return Frames(1);
            yield return Frames(30);
            Stand();
            yield return Frames(30);
            var crew=game.Crew;
            var me=crew.Me;
            CrewPilot Person(int number,string name,double east,double north,int world=0)
            {
                var p=new CrewPilot { Peer=number,Leader=number,Aboard=number,Dock=number,Name=name,Ship=ShipType.Kestrel.Id,Heard=true,Frame=me.Frame };
                p.Frame.Latitude+=east/OceanWorld.Radius;
                p.Frame.Longitude+=north/OceanWorld.Radius;
                p.Frame.World=world;
                p.Frame.Deck=number;
                p.Frame.Outside=p.Frame.Grounded=false;
                p.Frame.Feet=new Vector3(.1f,.04f,2.5f);
                return p;
            }
            var anna=Person(1,"Anna",0,0);
            var ben=Person(2,"Ben",1700,1200);
            typeof(CrewSession).GetProperty("Pilots").SetValue(crew,new[]{me,anna,Person(3,"李明",60,30),ben});
            yield return Frames(8);
            ben.Leader=0;
            anna.Aboard=0;
            anna.Frame.Deck=0;
            yield return Frames(8);
            foreach(var line in crew.Get<CrewChat>().Lines) line.Shown=99;
            yield return Frames(3);
            Silent();
            IEnumerator Say(int who,int channel,string text) { Speak(who,channel,text); yield return Frames(6); }
            yield return Say(3,3,"你们好，有人在水边吗？ Is anybody near the water?");
            yield return Say(2,2,"Thanks for the invite. I am coming over with two fuel cells, so keep a slot free in the hold please.");
            yield return Say(1,1,"Ramp is down.");
            yield return Say(1,1,"Air is good in the cabin again.");
            yield return Say(3,0,"Does your scanner see the herd behind the ridge?");
            yield return Say(2,2,"I can see your lights now.");
            yield return Say(1,0,"The trike is charged. Shall I drive? <b>No tags</b> here, and <color=red>no colours</color>.");
            yield return Both("03-feed-on-foot");
            yield return Open();
            for(int i=0;i<4 && Draft.Channel!=0;i++) yield return Send(KeyCode.Tab,'\t');
            Check(Draft.Channel==0,"Tab reaches Nearby");
            yield return Type("Yes please. Drive around the pond first, the ground is soft there and I want to look at the reeds on the way.");
            yield return Both("04-typing");
            Draft.Armed=true;
            yield return Send(KeyCode.Return,'\n');
            yield return Frames(8);
            Check(!Panel.Open,"Enter sends and closes");
            Check(crew.Get<CrewChat>().Lines.Find(l=>l.Text=="Ramp is down.").Shown>100,"a line that newer ones pushed out of the feed does not come back");
            yield return Both("05-sent");

            yield return Open();
            yield return Send(KeyCode.PageUp);
            yield return Send(KeyCode.Tab,'\t');
            yield return Send(KeyCode.Tab,'\t');
            for(int i=0;i<5;i++) { yield return Say(3,i%2==0?3:0,"More from the water, line "+(i+1)); yield return Frames(170); }
            yield return Both("06-full-view");
            // Tab 1, then the word that shows one channel only.
            yield return Click(110,559,"Tabs",543f);
            Check(Draft.Channel==ChatText.Nearby,"a click on a tab chooses it");
            yield return Click(222,167,"Header",158f,0);
            Check((bool)typeof(ChatPanel).GetField("only",Instance).GetValue(Panel),"a click shows one channel only");
            yield return Both("06b-only-nearby");
            yield return Click(126,167,"Header",158f,0);
            yield return Click(376,559,"Tabs",543f);
            Check(Draft.Channel==ChatText.Party,"a click on the third tab chooses the party");
            var spoken=crew.Get<CrewChat>().Lines.FindLast(l=>l.Channel==ChatText.Global);
            object[] row={spoken,14f,0f,532f,40f,true,true,true};
            yield return Click(200,30,"Drawn",row);
            Check(Draft.Channel==ChatText.Global && Draft.Text=="","a click on a line goes to its channel");
            yield return Click(376,559,"Tabs",543f);
            yield return Click(388,12,"Drawn",row);
            Check(Draft.Channel==ChatText.Global && Draft.Text=="李明, ","Reply goes there with the name");
            Draft.Typed("",0);
            yield return Click(452,12,"Drawn",row);
            Check(crew.Get<CrewChat>().Settings.Muted.Contains("李明"),"Mute mutes");
            crew.Get<CrewChat>().Allow("李明");
            yield return Click(376,559,"Tabs",543f);
            yield return Type("/w");
            Draft.Armed=true;
            yield return Send(KeyCode.Return,'\n');
            yield return Both("07-unknown-word");
            yield return Send(KeyCode.A,'\0',EventModifiers.Command);
            yield return Type("/g");
            yield return Both("08-slash-word");
            yield return Type(" ");
            for(int i=0;i<3;i++) { yield return Type("Global line "+i); Draft.Armed=true; yield return Send(KeyCode.Return,'\n'); }
            yield return Both("09-too-fast");
            yield return Send(KeyCode.A,'\0',EventModifiers.Command);
            yield return Type(string.Concat(System.Linq.Enumerable.Repeat("A long line that goes on and on. ",9)));
            Marked("a line that is too long leaves the caret at its end",240,240);
            yield return Both("10-long-line");
            yield return Send(KeyCode.UpArrow);
            Check(Draft.Text.Length==240,"inside a long line Up moves the caret");
            yield return Send(KeyCode.PageDown);
            yield return Send(KeyCode.PageUp);
            Marked("Page Up leaves the caret alone",Caret,Caret);
            yield return Send(KeyCode.A,'\0',EventModifiers.Command);
            yield return Send(KeyCode.Backspace);
            crew.Get<CrewChat>().Mute(3,"李明",false);
            crew.Get<CrewChat>().Mute(1,"Anna",true);
            crew.Get<CrewChat>().Hide(ChatText.Global);
            typeof(ChatPanel).GetField("people",Instance).SetValue(Panel,true);
            yield return Both("11-muted-people");
            crew.Get<CrewChat>().Allow("李明");
            crew.Get<CrewChat>().Allow("Anna");
            crew.Get<CrewChat>().Hide(ChatText.Global);
            // Long names, a friend on another planet and writing from the right.
            var before=crew.Pilots;
            var party=new[]{me,Person(4,"Wilhelmina Vanderbil",300,0),Person(5,"نورة",0,0,1),ben};
            // The game has berths for four.
            for(int i=1;i<3;i++) (party[i].Leader,party[i].Dock)=(0,i);
            typeof(CrewSession).GetProperty("Pilots").SetValue(crew,party);
            yield return Frames(8);
            yield return Say(5,2,"مرحبا، كيف الحال؟ Hello 12 m");
            yield return Say(4,2,"שלום, מה שלומך?");
            yield return Send(KeyCode.PageDown);
            yield return Click(376,559,"Tabs",543f);
            yield return Both("11b-party-across-planets");
            string who=(string)typeof(ChatPanel).GetField("who",Instance).GetValue(Panel);
            Check(who.StartsWith("Party, 3 people") && who.EndsWith(" more"),"a row without room for all names says how many are left out: "+who);
            typeof(CrewSession).GetProperty("Pilots").SetValue(crew,before);
            // A line that the host refuses after the chat was closed.
            yield return Send(KeyCode.Escape,'\u001b');
            crew.Get<CrewChat>().Say(ChatText.Global,"too quick 1");
            crew.Get<CrewChat>().Say(ChatText.Global,"too quick 2");
            crew.Get<CrewChat>().Say(ChatText.Global,"too quick 3");
            yield return Frames(8);
            yield return Both("11c-refused-later");
            yield return Open();
            Check(Draft.Draft(ChatText.Global)=="too quick 3" && Draft.Note.StartsWith("Global is slowed"),"the refused line is back with its reason: "+Draft.Note);
            Draft.Go(ChatText.Global);
            Draft.Typed("",0);
            yield return Send(KeyCode.Escape,'\u001b');

            // At the helm, hovering.
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(30);
            yield return Tap(Key.I);
            yield return Frames(100);
            Press(new[]{Key.Space});
            yield return Frames(120);
            Press(Array.Empty<Key>());
            yield return Tap(Key.H);
            yield return Frames(70);
            yield return Say(2,2,"Your landing light is on.");
            yield return Say(1,1,"Hold on, I am still at the hatch.");
            yield return Both("12-feed-at-helm");
            yield return Open();
            yield return Type("Landing next to you");
            yield return Both("13-typing-at-helm");
            yield return Send(KeyCode.PageUp);
            yield return Both("14-full-view-at-helm");
            yield return Send(KeyCode.Escape,'\u001b');
            yield return Tap(Key.V);
            yield return Frames(20);
            yield return Say(1,1,"The gear looks fine from here.");
            yield return Open();
            yield return Both("15-outside-view");
            yield return Send(KeyCode.Escape,'\u001b');
            if(wrong!=0) throw new InvalidOperationException($"LOOK chat: {wrong} checks failed");
        }
    }
}
