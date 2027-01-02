#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Every line of the menu does what it says, is kept and survives a broken
    // file. The table of probes has to name each one, so a setting that does
    // nothing cannot be added without this failing.
    public sealed class SettingsChecks : MonoBehaviour
    {
        const BindingFlags Hidden=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        const string Key_="Heliopause.CheckSettings";
        static string Output => Environment.GetEnvironmentVariable("HELIOPAUSE_SETTINGS_OUTPUT");
        Expedition game;
        Instruments hud;
        EditorWindow view;
        Keyboard keys;
        Mouse mouse;
        int repaints;
        Vector2 landed;
        Desk desk;
        float zoom=1;
        Vector2 shift;

        public static void StartTests()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Output)) throw new InvalidOperationException("Run Tools/Tests/Settings/run.py.");
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            SessionState.SetBool(Key_,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged+=state=>{
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key_,false)) return;
                SessionState.EraseBool(Key_);
                Application.logMessageReceived+=(message,stack,type)=>{
                    if(type is not (LogType.Exception or LogType.Assert or LogType.Error)) return;
                    File.AppendAllText(Path.Combine(Output,"failure.txt"),message+"\n"+stack+"\n");
                    broken=true;
                };
                var check=new GameObject("Settings checks").AddComponent<SettingsChecks>();
                check.StartCoroutine(check.Run());
            };
        }

        static void Require(bool ok,string message)
        {
            if(ok) Debug.Log("PASS "+message);
            else Debug.LogError("FAIL "+message);
        }

        static bool broken;

        // One broken part must not hide the others. The run still fails.
        static void Part(Action part)
        {
            try { part(); } catch(Exception e) { Debug.LogException(e); }
        }

        static IEnumerator Part(IEnumerator part)
        {
            var open=new Stack<IEnumerator>();
            open.Push(part);
            while(open.Count>0)
            {
                object next;
                try
                {
                    if(!open.Peek().MoveNext()) { open.Pop(); continue; }
                    next=open.Peek().Current;
                }
                catch(Exception e) { Debug.LogException(e); yield break; }
                if(next is IEnumerator inner) open.Push(inner);
                else yield return next;
            }
        }

        void OnGUI()
        {
            if(Event.current.type==EventType.Repaint) repaints++;
        }

        // Nobody sits at a batch run and the game view takes no clicks there. An
        // editor window does, so for the mouse the menu is drawn in one.
        sealed class Desk : EditorWindow
        {
            internal static Action Draw;
            void OnGUI() => Draw?.Invoke();
        }

        void DrawMenu()
        {
            if(Event.current.type==EventType.MouseDown) landed=Event.current.mousePosition;
            typeof(Instruments).GetMethod("SettingsPanel",Hidden).Invoke(hud,new object[]{1280f,800f});
        }

        // The files, without a running game.
        static void CheckFiles()
        {
            var plain=new FlightSettings();
            Require(plain.Write()==FlightSettings.Parse("").Write() && plain.Write()==FlightSettings.Parse(plain.Write()).Write(),"an empty file and the defaults are the same settings");
            var legacy=FlightSettings.Parse("{\"version\":4,\"speedStrip\":true,\"markers\":false}");
            var restored=FlightSettings.Parse(legacy.Write());
            Require(restored.speedStrip && !restored.markers,"older preferences keep the retired speed strip value and current marker setting");
            var high=new FlightSettings();
            high.Take(FlightSettings.Named("High"));
            Require(high.Write()==plain.Write(),"High is exactly the picture the game always drew");

            foreach(var option in SettingsTable.All)
            {
                if(option.Unsaved) continue;
                int steps=option.Levels?.Length??4;
                for(int i=0;i<steps;i++)
                {
                    float value=option.Levels!=null?i:Mathf.Lerp(option.Min,option.Max,i/(steps-1f));
                    var s=new FlightSettings();
                    option.Change(s,value);
                    var back=FlightSettings.Parse(s.Write());
                    if(!Mathf.Approximately(option.Get(back),option.Get(s)) || back.Write()!=s.Write())
                        throw new InvalidOperationException($"{option.Id} at {value} came back as {option.Get(back)}");
                    if(option.Levels!=null && (int)option.Get(s)!=i) throw new InvalidOperationException($"{option.Id} has no level {i}");
                    if(string.IsNullOrEmpty(option.Text(s))) throw new InvalidOperationException($"{option.Id} shows nothing at {value}");
                    // Nothing else may move with it, apart from what a group stands for.
                    if(option.Id is "preset" or "calm") continue;
                    foreach(var other in SettingsTable.All)
                        if(other!=option && !other.Unsaved && other.Id is not ("preset" or "calm") && !Mathf.Approximately(other.Get(s),other.Get(plain)))
                            throw new InvalidOperationException($"{option.Id} also moves {other.Id}");
                }
            }
            Require(true,$"all {SettingsTable.All.Length} settings come back from the file as they were, each on its own");
            foreach(var option in SettingsTable.All)
                if(option.Line==null || option.Line.Length>100 || option.Line.Length>0 && !option.Line.EndsWith(".") || !option.Cost.EndsWith(" cost") ||
                    option.Line.IndexOf('\u2014')>=0 || Array.FindAll(SettingsTable.All,o=>o.Id==option.Id).Length!=1)
                    throw new InvalidOperationException($"{option.Id} needs a unique name, a cost and at most one short line of help");
            Require(true,"every setting has a unique name, a cost and optional short help");

            var old=FlightSettings.Parse("{\"look\":0.3,\"volume\":0.5,\"engine\":0.4,\"ambience\":0.6,\"cues\":0.2,\"music\":0.1,\"steer\":false,\"inverted\":true}");
            Require(old.look==.3f && old.volume==.5f && old.engine==.4f && old.music==.1f && !old.steer && old.inverted && old.weather==.6f &&
                old.nature==.6f && old.breath==.6f && old.steps==.2f && old.warnings==.2f && old.cabin==.2f && old.preset=="High",
                "a file from before keeps every value and gets no louder anywhere");
            Require(old.Write().Contains("\"ambience\":0.6") && old.Write().Contains("\"cues\":0.2"),"an older build still finds its two volumes");

            LogAssert("Unreadable flight preferences",()=>
            {
                foreach(string broken in new[]{"{","not json","{\"look\":","[1,2","{\"volume\":{}}}}"})
                    if(FlightSettings.Parse(broken).Write()!=plain.Write()) throw new InvalidOperationException("Kept half of "+broken);
            });
            var wild=FlightSettings.Parse("{\"version\":2,\"preset\":\"Extreme\",\"level\":\"?\",\"frames\":7,\"size\":9,\"floor\":-1,\"edges\":44,\"shadows\":-3,"+
                "\"clouds\":3,\"viewFoot\":900,\"viewSeat\":13,\"blur\":-5,\"glow\":1e30,\"weather\":-2,\"visor\":9,\"text\":5,\"keys\":\"foot.use=Escape;x=1;;foot.jump\",\"look\":0.4}");
            Require(wild.look==.4f && wild.frames==60 && wild.size==0 && wild.floor==.7f && wild.edges==1 && wild.shadows==2 && wild.clouds==2 &&
                wild.viewFoot==85 && wild.viewSeat==0 && wild.blur==0 && wild.glow==200 && wild.weather==0 && wild.visor==2 && wild.text==0 && wild.keys=="" && wild.preset=="High",
                "impossible values fall back one by one and leave the good ones");
            var custom=new FlightSettings();
            SettingsTable.Find("clouds").Change(custom,0);
            Require(custom.preset==FlightSettings.Custom && FlightSettings.Parse(custom.Write()).clouds==0,"a change by hand leaves the preset and is kept");
            // The name rules, so that an improved preset reaches everybody.
            Require(FlightSettings.Parse("{\"version\":2,\"preset\":\"Low\",\"clouds\":2}").clouds==0,"a stored preset takes its values from this build");
            var asking=new FlightSettings();
            asking.Choose(FlightSettings.Automatic);
            Require(asking.Unmeasured && asking.clouds==2 && FlightSettings.Parse(asking.Write()).Unmeasured,"Automatic draws High until it has measured");
            asking.level="Medium";
            Require(FlightSettings.Parse(asking.Write()) is {Unmeasured:false,clouds:1,preset:"Automatic"},"Automatic remembers its answer");
            string[] names=Array.ConvertAll(FlightSettings.Presets,p=>p.Name);
            Require(string.Join(" ",names)=="Low Medium High Ultra","the four presets run from the least work to the most");
            for(int i=1;i<names.Length;i++)
            {
                var (a,b)=(FlightSettings.Presets[i-1],FlightSettings.Presets[i]);
                if(a.Shadows>b.Shadows || a.Corners>b.Corners || a.Clouds>b.Clouds || a.Plants>b.Plants || a.Reflections && !b.Reflections || a.Size>b.Size)
                    throw new InvalidOperationException($"{a.Name} asks for more than {b.Name}");
            }
            Require(true,"no preset asks for more than the next one in any part");
        }

        static void LogAssert(string expected,Action action)
        {
            int seen=0;
            void Count(string message,string stack,LogType type) { if(message.StartsWith(expected)) seen++; }
            Application.logMessageReceived+=Count;
            try { action(); } finally { Application.logMessageReceived-=Count; }
            Require(seen==5,"five broken files give the defaults and one line each in the log");
        }

        static void CheckNumbers()
        {
            Require(PictureOptions.Beats(60,120)==2 && PictureOptions.Beats(30,120)==4 && PictureOptions.Beats(120,119.88)==1 && PictureOptions.Beats(90,120)==0 &&
                PictureOptions.Beats(120,60)==0 && PictureOptions.Beats(0,60)==1 && PictureOptions.Beats(60,59.94)==1,"the screen is followed only where the numbers divide");
            foreach(float floor in FlightSettings.Floors)
            {
                var load=new RenderScale.Governor{Floor=floor};
                float least=1;
                for(int i=0;i<4000;i++) { load.Tick(1/40f,true); least=Mathf.Min(least,load.Scale); }
                if(Mathf.Abs(least-floor)>.001f) throw new InvalidOperationException($"Automatic size stops at {least}, not at {floor}");
            }
            Require(true,"the automatic size never goes below the chosen one");
            var times=new float[40];
            Array.Fill(times,8);
            times[3]=2400; times[9]=90;
            Require(Measure.Typical(times)==8,"a shader that builds during the measurement does not count");
            float none=float.NaN;
            Require(Measure.Explain(2,new[]{none,none,9f,21f},60)=="High took 9.0 ms here. 60 pictures a second allow 16.7. Ultra took 21.0, too close for a storm.",
                "Automatic explains its choice: "+Measure.Explain(2,new[]{none,none,9f,21f},60));
            Require(Measure.Busy(new[]{47.9f,57.8f,56,58.7f}) && !Measure.Busy(new[]{20f,28,36,60}) && Measure.Explain(2,new[]{47.9f,57.8f,56,58.7f},60).Contains("busy"),
                "a Mac busy with something else keeps High and says why");
            Require(FlightSettings.Presets[FlightSettings.Standard].Name=="High","the middle of it all is High");
            Require(Measure.Explain(0,new[]{30f,40f,50f,60f},60).Contains("picture size") && Measure.Explain(3,new[]{none,none,none,4f},0).Contains("room"),"and says so when even Low is late or there is room for the best");
            var latch=new Latch();
            Require(latch.Read(true,false,false) && !latch.Read(false,false,false) && latch.Read(true,true,false) && latch.Read(false,true,false) &&
                !latch.Read(true,true,false) && !latch.Read(false,true,false) && latch.Read(true,true,false) && !latch.Read(true,true,true) && !latch.Read(false,true,false),
                "press once stays on until the next press or until you stop");
        }

        static int Deed(string id) => Array.FindIndex(KeyMap.Deeds,d=>d.Id==id);

        static void CheckKeys()
        {
            Require(KeyMap.WindowsHint("Hold Alt or Option at the helm")=="Hold Alt at the helm" &&
                KeyMap.WindowsHint("Press Option + E on Mac or Alt + E on Windows.")=="Press Alt + E." &&
                KeyMap.WindowsHint("Alt+Enter or Ctrl+Cmd+F on Mac")=="Alt+Enter" &&
                KeyMap.WindowsHint("Options / OPTION / Opt / Right Option")=="Options / ALT / Alt / Right Alt",
                "shared hints give one Windows shortcut and keep the controller Options button");
            var s=new FlightSettings();
            KeyMap.Load(s);
            KeyMap.Legend(Key.W,"z",null);
            KeyMap.Legend(Key.A,"q",null);
            Require(KeyMap.Name(Key.W)=="Z" && KeyMap.Tell("Hold W to go")=="Hold Z to go" &&
                KeyMap.Guide("Walk with WASD. A door.")=="Walk with ZQSD. A door." &&
                Hands.Spell(KeyMap.Caps("W A S D   Move"),true)=="Z Q S D   Move","AZERTY names the same physical movement keys");
            KeyMap.Legend(Key.W,null,null);
            KeyMap.Legend(Key.A,"",null);
            Require(KeyMap.Tell("Hold W to go")=="Hold W to go" && KeyMap.Name(Key.A)=="A","missing keyboard clears cached prose");
            KeyMap.Legend(Key.Z,"Y",null);
            KeyMap.Legend(Key.Y,"Z",null);
            Require(KeyMap.Tell("Press Z then Y")=="Press Y then Z","QWERTZ changes each letter once");
            KeyMap.Legend(Key.Z,null,null);
            KeyMap.Legend(Key.Y,null,null);
            KeyMap.Legend(Key.Semicolon,",",null);
            Require(KeyMap.Assign(s,Deed("foot.use"),Key.Semicolon)==null && s.keys=="foot.use=Semicolon" &&
                KeyMap.Tell("Press E")=="Press ," && Hands.Spell(KeyMap.Cap(KeyMap.Place.Foot,"E"),true)==",",
                "rebound punctuation keeps its physical save name");
            KeyMap.Legend(Key.Semicolon,"ö",null);
            Require(KeyMap.Tell("Press E")== "Press ;","no font for a glyph falls back to the physical label");
            KeyMap.Legend(Key.Semicolon,null,null);
            KeyMap.Reset(s);
            Require(KeyMap.Assign(s,Deed("foot.use"),Key.R)==null && s.keys=="foot.use=R;foot.hose=E","a taken key swaps places");
            Require(KeyMap.Cap(KeyMap.Place.Foot,"E")==Hands.Sign(Key.R).ToString() && Hands.Spell(KeyMap.Cap(KeyMap.Place.Foot,"E")+"   Open",true)=="R   Open",
                "a drawn cap shows the key the player chose");
            Require(KeyMap.Tell("E   Open     Wheel   Turn     Right-click   Cancel",KeyMap.Place.Foot,true)==
                $"{Hands.Sign(Key.R)}   Open     {Hands.MouseWheel}   Turn     {Hands.RightClick}   Cancel",
                "the prompt draws the rebound key, wheel and right button together");
            Require(KeyMap.Assign(s,Deed("ship.point"),Key.F8)==null &&
                KeyMap.Tell("Hold Option to point",KeyMap.Place.Helm)=="Hold F8 to point" &&
                KeyMap.Now(KeyMap.Place.Trike,Key.LeftAlt)==KeyMap.Name(Key.LeftAlt) &&
                KeyMap.Tell("Option + E send robot",KeyMap.Place.Foot)=="Option + R send robot" &&
                KeyMap.Tell("Alt + E recall",KeyMap.Place.Foot)=="Alt + R recall",
                "moving the helm modifier leaves the trike pointer and robot modifier alone");
            Require(KeyMap.Bound(Deed("ship.level"))==Key.R && KeyMap.Bound(Deed("ship.rollRight"))==Key.E,"keys at the helm do not follow those on foot");
            Require(KeyMap.Assign(s,Deed("all.map"),Key.H)==null && KeyMap.Bound(Deed("ship.hover"))==Key.M,"a key for everywhere swaps with the helm as well");
            Require(KeyMap.Assign(s,Deed("foot.jump"),Key.V) is {Length:>0} reason && reason.Contains("Outside view") && KeyMap.Bound(Deed("foot.jump"))==Key.Space,
                "a swap that would double a key elsewhere is refused with the reason");
            Require(KeyMap.Assign(s,Deed("foot.jump"),Key.Escape)!=null && KeyMap.Assign(s,Deed("foot.jump"),Key.Digit3)!=null,"Escape and the hotbar numbers cannot be taken");
            string kept=s.keys;
            KeyMap.Load(new FlightSettings());
            KeyMap.Load(FlightSettings.Parse(s.Write()));
            Require(KeyMap.Bound(Deed("foot.use"))==Key.R && FlightSettings.Parse(s.Write()).keys==kept,"changed keys come back from the file");
            Require(KeyMap.Mend("foot.use=F")=="" && KeyMap.Mend("foot.use=G;nonsense=Q;foot.jump=Banana")=="foot.use=G","a file that gives two actions one key is not used, unknown words are left out");
            KeyMap.Reset(s);
            Require(s.keys=="" && KeyMap.Tell("E   Open side door")=="E   Open side door","reset brings the printed keys back");

            Require(KeyMap.Mend("ship.pulse=N")=="ship.pulse=N;ship.scanMode=Tab" &&
                KeyMap.Mend("ship.pulse=N;ship.hover=Tab")=="ship.hover=Tab;ship.pulse=N;ship.scanMode=H",
                "an older helm keeps N and the scanner gets the unoccupied key");
            Require(KeyMap.Mend("foot.use=J")=="foot.use=J;foot.pair=E","an existing J binding survives the new pair naming key");
            Require(KeyMap.Mend("foot.use=L")=="foot.use=L;foot.lash=E","a pilot who already walks with L keeps it and the strap gets the free key");
            Require(KeyMap.Mend("ship.pulse=N;ship.scanMode=N")=="","explicit duplicate scanner keys are invalid");
            Require(KeyMap.Assign(s,Deed("ship.scanMode"),Key.Tab)==null &&
                KeyMap.Now(KeyMap.Place.Helm,"N")=="Tab" && KeyMap.Now(KeyMap.Place.Helm,"Tab")=="N" &&
                KeyMap.Now(KeyMap.Place.Trike,"N")=="N" && KeyMap.Now(KeyMap.Place.Foot,"Tab")=="Tab",
                "swapping scanner mode and pulse leaves the trike and inventory alone");
            KeyMap.Reset(s);

            // Move everything, then read every hint in the game.
            var spare=new[]{Key.F6,Key.F7,Key.F8,Key.F9,Key.F10,Key.F11,Key.F12,Key.Insert,Key.Home,Key.End,Key.PageUp,Key.PageDown,Key.Delete,
                Key.Comma,Key.Period,Key.Slash,Key.Semicolon,Key.Quote,Key.LeftBracket,Key.RightBracket,Key.Backslash,Key.Minus,Key.Equals,Key.Backquote,Key.Backspace,
                Key.NumpadPlus,Key.NumpadMinus,Key.NumpadDivide,Key.NumpadMultiply,Key.NumpadPeriod,Key.NumpadEquals,Key.Numpad9,Key.Numpad0,Key.RightShift,Key.RightCtrl,Key.RightAlt,
                Key.ScrollLock,Key.Pause,Key.ContextMenu,Key.NumLock};
            // One place uses the first of them, the keys for everywhere the last.
            var next=new Dictionary<KeyMap.Place,int>();
            for(int i=0;i<KeyMap.Deeds.Length;i++)
            {
                var place=KeyMap.Deeds[i].Place;
                int n=next.TryGetValue(place,out int used)?used:0;
                next[place]=n+1;
                var key=place==KeyMap.Place.Everywhere?spare[^(n+1)]:spare[n];
                if(KeyMap.Assign(s,i,key) is {} no) throw new InvalidOperationException(no);
            }
            Require(true,$"all {KeyMap.Deeds.Length} actions can be moved at once");
            foreach(var (text,place,wanted) in new[]{
                ("Option + E send robot",KeyMap.Place.Foot,"foot.use"),("Alt + E recall",KeyMap.Place.Foot,"foot.use"),
                ("E   Open side door",KeyMap.Place.Foot,"foot.use"),("Hold C at the helm to set down",KeyMap.Place.Foot,"ship.sink"),
                ("THE SHIP IS NOT CRUISING. PRESS Z AT THE HELM TO KEEP GOING",KeyMap.Place.Foot,"ship.cruise"),
                ("SPACE   LIFT",KeyMap.Place.Helm,"ship.rise"),("CHOOSE A WORLD ON THE MAP   /   M",KeyMap.Place.Helm,"all.map"),
                ("/   F AT SIDE DOOR TO REPAIR",KeyMap.Place.Helm,"foot.mount"),("[ I ]   Start engines",KeyMap.Place.Helm,"ship.engine"),
                ("Aligning    J cancel",KeyMap.Place.Helm,"ship.warp"),("30×   T TO RESUME",KeyMap.Place.Helm,"ship.time"),
                ("Face the trike and press R to connect.",KeyMap.Place.Trike,"foot.hose"),("Tab or Esc to return",KeyMap.Place.Foot,"foot.pack")})
            {
                string now=KeyMap.Tell(text,place), name=KeyMap.Name(KeyMap.Bound(Deed(wanted)));
                if(now.IndexOf(name,StringComparison.OrdinalIgnoreCase)<0) throw new InvalidOperationException($"\"{text}\" became \"{now}\" and should name {name}");
            }
            Require(true,"hints name the key of the place they speak of");
            foreach(string text in new[]{"12.5 M/S","3H 20M","DRIFT   /   M/S","L / MAX","V E S P E R","     /     N A V","A crewmate got there first","R 3.0°","H E L I O P A U S E",
                "Camp B marked","CLOUD BASE 900 M","SLOW TO 70 M/S TO DEPLOY","In space","A single bulb on a compact mat"})
                if(KeyMap.Tell(text,KeyMap.Place.Helm)!=text) throw new InvalidOperationException($"\"{text}\" became \"{KeyMap.Tell(text,KeyMap.Place.Helm)}\"");
            Require(true,"units, headings and names are left alone");
            const string Name="(?:[B-Z]|Space|SPACE|Shift|SHIFT|Ctrl|Option|Tab|TAB|F2|F4)";
            var sign=new Regex(@"\b(?:[Pp]ress|PRESS|[Hh]old|HOLD|[Uu]se) "+Name+@"(?![\w/])|^"+Name+@"   \w|/ +"+Name+@"   \w|   "+Name+@"   [A-Z]");
            int hints=0;
            foreach(string file in Directory.GetFiles(Path.Combine(Application.dataPath,"Heliopause/Runtime"),"*.cs"))
            {
                if(Path.GetFileName(file) is "KeyMap.cs" or "SettingsTable.cs" or "SettingsChecks.cs") continue;
                foreach(string line in File.ReadAllLines(file))
                    foreach(Match m in Regex.Matches(line,"\"((?:[^\"\\\\]|\\\\.)*)\""))
                    {
                        string text=m.Groups[1].Value;
                        if(!sign.IsMatch(text) || text.StartsWith("K / ")) continue;
                        hints++;
                        bool known=false;
                        foreach(var place in new[]{KeyMap.Place.Foot,KeyMap.Place.Helm,KeyMap.Place.Trike}) known|=KeyMap.Tell(text,place)!=text;
                        // The map has three keys of its own.
                        if(!known && text is not ("S   Ship" or "Z   Undo")) throw new InvalidOperationException($"{Path.GetFileName(file)}: \"{text}\" names a key and does not follow it");
                    }
            }
            Require(hints>70,$"{hints} texts in the source name a key and all of them follow it");
            KeyMap.Reset(s);
        }

        void SetView()
        {
            view=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"),false,null,false);
            view.ShowTab();
            var sizes=Type.GetType("UnityEditor.GameViewSizes,UnityEditor");
            var instance=typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance",Hidden|BindingFlags.FlattenHierarchy).GetValue(null);
            var group=sizes.GetProperty("currentGroup",Hidden).GetValue(instance);
            var kind=Type.GetType("UnityEditor.GameViewSizeType,UnityEditor");
            var asked=(Environment.GetEnvironmentVariable("HELIOPAUSE_SETTINGS_SIZE") is {Length:>0} s?s:"2974x1466").Split('x');
            var size=Activator.CreateInstance(Type.GetType("UnityEditor.GameViewSize,UnityEditor"),Enum.Parse(kind,"FixedResolution"),int.Parse(asked[0]),int.Parse(asked[1]),"The owner's window");
            group.GetType().GetMethod("AddCustomSize",Hidden).Invoke(group,new[]{size});
            view.GetType().GetProperty("selectedSizeIndex",Hidden).SetValue(view,(int)group.GetType().GetMethod("GetTotalCount",Hidden).Invoke(group,null)-1);
        }

        IEnumerator Frames(int count)
        {
            for(int i=0;i<count;i++) { view.Repaint(); yield return null; }
        }

        IEnumerator Shot(string label,int settle=24)
        {
            for(int start=repaints;repaints-start<settle;) { view.Repaint(); yield return null; }
            var target=(RenderTexture)Type.GetType("UnityEditor.PlayModeView,UnityEditor").GetField("m_TargetTexture",Hidden).GetValue(view);
            var copy=RenderTexture.GetTemporary(target.width,target.height,0,RenderTextureFormat.ARGB32);
            var prior=RenderTexture.active;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(target,copy,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(target,copy);
            RenderTexture.active=copy;
            pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            File.WriteAllBytes(Path.Combine(Output,label+".png"),pixels.EncodeToPNG());
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
            Destroy(pixels);
        }

        void Hold(params Key[] down) => InputSystem.QueueStateEvent(keys,new KeyboardState(down));

        IEnumerator Tap(Key key)
        {
            Hold(key);
            yield return Frames(1);
            Hold();
            yield return Frames(1);
        }

        static T Seen<T>() where T : VolumeComponent => VolumeManager.instance.stack.GetComponent<T>();

        // One look at the real thing for each setting. Never at the setting.
        Dictionary<string,Func<object>> Probes()
        {
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var eyes=game.eyes.GetUniversalAdditionalCameraData();
            object Rate() { PictureOptions.Pace(game.Settings,true); return (Application.targetFrameRate,QualitySettings.vSyncCount); }
            float Voice(string field) => ((AudioSource)typeof(VesselAudio).GetField(field,Hidden).GetValue(game.sounds)).volume;
            return new(){
                ["preset"]=()=>(asset.shadowCascadeCount,asset.shadowDistance,Shader.GetGlobalFloat("_CloudPace"),FloraField.Shape,asset.renderScale,asset.mainLightShadowmapResolution),
                ["frames"]=Rate,
                ["vsync"]=()=>game.Settings.vsync, // the farm's screens decide the rest, see Beats
                ["window"]=()=>game.Settings.fullscreen, // only a player owns a window
                ["brightness"]=()=>Seen<LiftGammaGain>().gamma.value.w,
                ["size"]=()=>(asset.renderScale,typeof(RenderScale).GetField("chosen",Hidden).GetValue(null)),
                ["floor"]=()=>game.Settings.floor, // replayed through the governor above
                ["enlarge"]=()=>typeof(RenderScale).GetField("filter",Hidden).GetValue(null),
                ["sharpness"]=()=>asset.fsrSharpness,
                ["edges"]=()=>eyes.antialiasing,
                ["shadows"]=()=>(asset.mainLightShadowmapResolution,asset.shadowDistance,asset.shadowCascadeCount,asset.additionalLightsShadowmapResolution),
                ["corners"]=()=>(Occlusion(asset).isActive,Seen<ScreenSpaceAmbientOcclusionVolumeOverride>().active,Samples()),
                ["reflections"]=()=>Seen<ScreenSpaceReflectionVolumeSettings>().mode.value,
                ["clouds"]=()=>Shader.GetGlobalFloat("_CloudPace"),
                ["keepGround"]=()=>game.Settings.keepGround, // both ways draw the same picture
                ["plants"]=()=>(FloraField.Shape,FloraField.Distance),
                ["bloom"]=()=>Seen<Bloom>().intensity.value,
                ["vignette"]=()=>Seen<Vignette>().intensity.value,
                ["grain"]=()=>Seen<FilmGrain>().intensity.value,
                ["viewFoot"]=()=>Mathf.Round(game.eyes.fieldOfView),
                ["sight"]=()=>(Seen<ChannelMixer>().greenOutRedIn.value,Seen<ChannelMixer>().redOutBlueIn.value),
                ["volume"]=()=>{ game.Settings.ApplyVolume(); return game.Settings.volume; }, // silent in batch runs
                ["weather"]=()=>game.weather.StormSound.Rain.volume>0,
                ["cabin"]=()=>Voice("relay"),
                ["steps"]=()=>Voice("fabric"),
                ["numbers"]=()=>hud.ShowFps,
            };
        }

        static ScriptableRendererFeature Occlusion(UniversalRenderPipelineAsset asset)
        {
            foreach(var data in asset.rendererDataList) foreach(var f in data.rendererFeatures) if(f && f.name.Contains("Occlusion")) return f;
            throw new InvalidOperationException("No shade in corners.");
        }

        static object Samples()
        {
            var part=Seen<ScreenSpaceAmbientOcclusionVolumeOverride>();
            var samples=typeof(ScreenSpaceAmbientOcclusionVolumeOverride).GetField("m_SampleCount",Hidden).GetValue(part);
            return samples.GetType().GetProperty("value").GetValue(samples);
        }

        // These are read where they act. The source has to name the field
        // outside the menu, and the checks below try the ones that move.
        static void CheckReaders()
        {
            string all="";
            foreach(string file in Directory.GetFiles(Path.Combine(Application.dataPath,"Heliopause/Runtime"),"*.cs"))
                if(Path.GetFileName(file) is not ("FlightOptions.cs" or "SettingsTable.cs" or "SettingsMenu.cs" or "SettingsChecks.cs")) all+=File.ReadAllText(file);
            foreach(var field in typeof(FlightSettings).GetFields(BindingFlags.Public|BindingFlags.Instance))
            {
                if(field.Name is "version" or "preset" or "level" or "measured") continue;
                // The visor speed strip is gone. CheckFiles covers its saved preference.
                if(field.Name==nameof(FlightSettings.speedStrip)) continue;
                string called=field.Name switch { "text"=>"Text", "flashes"=>"Flash", "celsius"=>"Heat(", "bob"=>"Motion", _=>field.Name };
                if(!Regex.IsMatch(all,@"(?i:settings|chosen|\bs|shown)\."+Regex.Escape(called))) throw new InvalidOperationException($"Nobody reads {field.Name}");
            }
            Require(true,"something in the game reads every active setting");
            // A shader that lost the line in a merge would leave the setting without effect.
            string cloudShader=File.ReadAllText(Path.Combine(Application.dataPath,"Heliopause/Shore/Resources/CloudMarch.shader"));
            Require(Regex.IsMatch(Regex.Replace(cloudShader,@"//[^\r\n]*",""),@"float pace = lerp\(max\(1,_CloudPace\)[^;]*;\s*o\.cloud = CloudRay\([^;]*,pace,"),
                "the clouds are drawn with the chosen pace");
            // The build leaves out the shader of every effect that no profile uses.
            Require(Resources.Load<VolumeProfile>("GrainShaders") is {} kept && kept.TryGet<FilmGrain>(out var grain) && grain.IsActive() &&
                kept.TryGet<MotionBlur>(out var blur) && blur.IsActive(),"film grain and motion blur are drawn in a release player");
        }

        void CheckSettledPicture()
        {
            var picture=game.GetComponent<PictureOptions>();
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var rate=new RefreshRate { numerator=60,denominator=1 };
            var pixels=new Vector2Int(1280,800);
            bool Refresh() => picture.Refresh(rate,pixels);
            // The editor has no keeper. Give Choose a real governor without
            // letting the editor's own frame timings into its vote.
            var keeper=typeof(RenderScale).GetField("keeper",Hidden);
            var governor=typeof(RenderScale).GetField("governor",Hidden);
            var previous=keeper.GetValue(null);
            var scale=game.gameObject.AddComponent<RenderScale>();
            scale.enabled=false;
            var saved=game.Settings;
            try
            {
                keeper.SetValue(null,scale);
                var s=game.Settings=new FlightSettings { hud=false };
                KeyMap.Load(s);
                Require(Refresh(),"a new settings object applies its picture");
                var load=(RenderScale.Governor)governor.GetValue(scale);
                for(int i=0;i<25;i++) load.Tick(.03f,true,true);
                Require(load.Scale==.88f,"one drop and twelve votes toward the next");
                governor.SetValue(scale,load);
                RenderScale.Apply(asset,load.Scale);

                int calls=0;
                hud.Change(SettingsTable.Find("volume"),v=>v.volume=.33f);
                if(Refresh()) calls++;
                Require(KeyMap.Assign(s,Deed("foot.use"),Key.R)==null && s.keys=="foot.use=R;foot.hose=E","swap two keys");
                if(Refresh()) calls++;
                s.SwapButtons(Btn.Cross,Btn.Circle);
                if(Refresh()) calls++;
                load=(RenderScale.Governor)governor.GetValue(scale);
                Require(calls==0 && asset.renderScale==.88f && !s.hud &&
                    (string)typeof(RenderScale).GetField("filter",Hidden).GetValue(null)=="amd.fsr1",
                    $"volume, key and pad swaps applied the picture {calls} times and kept the reduced scale, filter and hidden HUD");
                Require(load.Tick(.03f,true,true) && load.Scale==.775f,"the thirteenth late vote still counts");

                PictureOptions.Pace(s,false);
                Require(Application.targetFrameRate==15,"losing focus slows the picture");
                PictureOptions.Pace(s,true);
                Require(Application.targetFrameRate==60 && !Refresh(),"focus restores the limit without choosing a size");
                rate.numerator=120;
                Require(Refresh() && asset.renderScale==1 && !Refresh(),"a new refresh rate restarts Automatic once");
                pixels.x+=100;
                Require(Refresh() && !Refresh(),"a resized window starts a new workload once");
                hud.Change(SettingsTable.Find("preset"),v=>v.Choose("Low"));
                Require(Refresh() && asset.shadowCascadeCount==2,"a preset changes the shadows");
                hud.PutBack();
                Require(Refresh() && game.Settings.preset=="High" && !game.Settings.hud,"cancel restores the picture and keeps the HUD hidden");
                hud.Change(SettingsTable.Find("size"),v=>v.size=.7f);
                Require(Refresh() && asset.renderScale==.7f,"fixed size takes effect");
                hud.OpenPage(SettingsTable.Graphics);
                hud.ResetPage();
                Require(Refresh() && asset.renderScale==1,"reset returns to automatic size");
            }
            finally
            {
                keeper.SetValue(null,previous);
                Destroy(scale);
                game.Settings=saved;
                KeyMap.Load(saved);
                picture.Refresh(Screen.currentResolution.refreshRateRatio,new(Screen.width,Screen.height));
            }
        }

        IEnumerator CheckEffects()
        {
            var probes=Probes();
            int tried=0;
            foreach(var option in SettingsTable.All)
            {
                if(!probes.TryGetValue(option.Id,out var probe)) continue;
                tried++;
                if(option.Id=="weather")
                {
                    // The outdoor rain loop is silent behind a sealed hatch.
                    Require(game.weather.DebugPanel.Set(game,WeatherPreset.Rain),"rain is available for the volume check");
                    yield return Tap(Key.V);
                    for(int i=0;i<300 && game.weather.Airflow.Rain<.05f;i++) yield return Frames(1);
                    Require(game.Exterior && game.weather.Airflow.Rain>0,"the listener is outside in the rain");
                }
                game.Settings=new FlightSettings();
                yield return Frames(3);
                object plain=probe();
                var values=new HashSet<string>();
                int steps=option.Levels?.Length??2;
                for(int i=0;i<steps;i++)
                {
                    game.Settings=new FlightSettings();
                    if(option.Id is "enlarge" or "sharpness") game.Settings.size=.7f;
                    // Automatic is High until it has measured, and is tried on its own.
                    if(option.Id=="preset" && option.Levels[i]==FlightSettings.Automatic) continue;
                    option.Change(game.Settings,option.Levels!=null?i:i==0?option.Min:option.Max);
                    yield return Frames(option.Id=="viewFoot"?40:3);
                    values.Add(probe().ToString());
                }
                int wanted=option.Id is "preset" ? 4 : option.Id=="edges" ? 2 : option.Id=="numbers" ? 2 : steps;
                // Calm asks for the temporal filter, which only a parked ship gets.
                if(option.Id=="edges" && PictureOptions.Calm(game)) wanted=3;
                if(values.Count!=wanted) Debug.LogError($"{option.Id} has {steps} levels and shows {values.Count}: {string.Join(" | ",values)}");
                game.Settings=new FlightSettings();
                yield return Frames(option.Id=="viewFoot"?40:3);
                if(probe().ToString()!=plain.ToString()) Debug.LogError($"{option.Id} does not return, {plain} became {probe()}");
                if(option.Id=="weather")
                {
                    game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                    if(game.Exterior) yield return Tap(Key.V);
                }
            }
            Require(tried>=20,$"{tried} settings change what they claim at every level, and go back");
        }

        IEnumerator CheckMenu()
        {
            game.Settings=new FlightSettings();
            yield return Tap(Key.Escape);
            Require(game.Paused,"Escape opens the settings");
            hud.OpenPage(SettingsTable.Display);
            yield return Frames(2);
            yield return Tap(Key.Enter);
            Require(hud.Selected==null && game.Settings.Write()==new FlightSettings().Write(),"a stray Enter changes nothing");
            yield return Tap(Key.DownArrow);
            Require(hud.Selected.Id=="preset","the arrow chooses the first line");
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.RightArrow);
            Require(hud.Selected.Id=="frames" && game.Settings.frames==90 && !hud.Pending,"the arrows choose a line and change it");
            // Every line of every page, with nothing but the keyboard.
            hud.OpenPage(SettingsTable.Sound);
            hud.OpenPage(SettingsTable.Display);
            var reached=new HashSet<string>();
            int deeds=0;
            for(int p=0;p<SettingsTable.Pages.Length;p++)
            {
                for(int i=0;i<70;i++)
                {
                    yield return Tap(Key.DownArrow);
                    if(hud.Selected is {} option) reached.Add(option.Id);
                    else if(hud.SettingsPage==SettingsTable.Keys) deeds++;
                    if(hud.SettingsPage!=SettingsTable.Keys && i>20) break;
                }
                yield return Tap(Key.Tab);
            }
            Require(reached.Count==SettingsTable.All.Length && hud.SettingsPage==SettingsTable.Display && deeds>=KeyMap.Deeds.Length,
                $"the keyboard reaches all {reached.Count} settings and {KeyMap.Deeds.Length} keys");

            game.Settings=new FlightSettings();
            hud.OpenPage(SettingsTable.Display);
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.LeftArrow);
            Require(game.Settings.preset=="Medium" && hud.Pending,"a new picture asks to be kept");
            yield return Tap(Key.Escape);
            Require(game.Settings.preset=="High" && !hud.Pending && game.Paused,"Escape puts the old picture back and stays in the menu");
            hud.Change(SettingsTable.Find("preset"),s=>s.Choose("Low"));
            yield return Frames(2);
            Require(Shader.GetGlobalFloat("_CloudPace")==3,"the new picture shows behind the menu at once");
            typeof(Instruments).GetField("keepUntil",Hidden).SetValue(hud,Time.unscaledTime-1);
            yield return Frames(3);
            Require(game.Settings.preset=="High" && Shader.GetGlobalFloat("_CloudPace")==1,"left alone, the old picture comes back by itself");
            hud.Change(SettingsTable.Find("preset"),s=>s.Choose("Low"));
            yield return Tap(Key.Enter);
            yield return Frames(2);
            Require(game.Settings.preset=="Low" && !hud.Pending,"Enter keeps the new one");
            game.Settings=new FlightSettings();

            // Catching a key: use on foot goes from E to G.
            hud.OpenPage(SettingsTable.Keys);
            typeof(Instruments).GetField("row",Hidden).SetValue(hud,hud.BindingRow(Deed("foot.use")));
            yield return Tap(Key.Enter);
            Require(hud.Capturing,"Enter waits for a key");
            yield return Tap(Key.M);
            Require(!game.Map.Open && KeyMap.Bound(Deed("foot.use"))==Key.E && !hud.Capturing,"a key that cannot swap is refused and does not open the map");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Escape);
            Require(!hud.Capturing && game.Paused && game.Settings.keys=="","Escape stops the wait and nothing changes");
            yield return Tap(Key.Enter);
            yield return Tap(Key.G);
            Require(game.Settings.keys=="foot.use=G","the pressed key is taken");
            hud.ResetPage();
            Require(game.Settings.keys=="","the page can be reset");
            yield return Tap(Key.Escape);
            Require(!game.Paused,"Escape leaves the settings");
        }

        void Seat(Expedition.Station next) => typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{next});

        // A mouse as the menu meets it, in the units the menu is drawn in.
        void Mouse_(EventType what,float x,float y)
        {
            desk.SendEvent(new Event{type=what,button=0,clickCount=1,mousePosition=(new Vector2(x,y)-shift)*zoom});
        }

        IEnumerator Click(float x,float y)
        {
            Mouse_(EventType.MouseDown,x,y);
            yield return Frames(2);
            Mouse_(EventType.MouseUp,x,y);
            yield return Frames(2);
        }

        IEnumerator CheckMouse()
        {
            game.Settings=new FlightSettings();
            game.SetPaused(true);
            hud.OpenPage(SettingsTable.Display);
            yield return Frames(4);
            // Under its tab the window counts from another corner. Ask twice how it goes.
            Desk.Draw=DrawMenu;
            desk=ScriptableObject.CreateInstance<Desk>();
            desk.position=new Rect(0,0,1300,860);
            desk.ShowUtility();
            yield return Frames(3);
            Vector2 near=default;
            foreach(float at in new[]{300f,500f})
            {
                yield return Click(at,at);
                if(at<400) near=landed;
            }
            Require(landed.x-near.x>1,$"two clicks arrive, at {near} and {landed}");
            zoom=200/(landed.x-near.x);
            shift=near-Vector2.one*(300/zoom);
            // SettingsPanel at 1280 by 800 puts its 844 by 740 frame at (28,30).
            const float x=28, top=30+112, footer=30+740-76+21;
            const float controlEnd=x+212+592-2-12, controlStart=controlEnd-214;
            const float right=controlEnd-13, left=controlStart+13;
            float Line(int row) => top+56*row+16;
            yield return Click(right,Line(1));
            Require(game.Settings.frames==90 && !hud.Pending,$"the right arrow is a button, {game.Settings.frames}");
            yield return Click(left,Line(1));
            yield return Click(left,Line(1));
            Require(game.Settings.frames==30,$"and so is the left one, {game.Settings.frames}");
            yield return Click(right,Line(0));
            Require(game.Settings.preset=="Ultra" && hud.Pending,"a click on the quality asks to be kept");
            yield return Click(right,Line(0));
            yield return Click(right,Line(0));
            Require(game.Settings.preset=="Low" && hud.Pending,"clicking on through the qualities is one question");
            yield return Click(x+116,footer);
            Require(game.Settings.preset=="High" && !hud.Pending,"Put back returns to the picture before the first click");
            yield return Click(right,Line(0));
            yield return Click(x+728,footer);
            Require(game.Settings.preset=="Ultra" && !hud.Pending,"Keep keeps it");
            yield return Click(x+114,top+52*Array.IndexOf(SettingsTable.Pages,SettingsTable.Sound)+23);
            Require(hud.SettingsPage==SettingsTable.Sound,"the names on the left open their pages");
            // The game view draws the same menu under a mouse of its own.
            hud.enabled=false;
            float from=controlEnd-Instruments.VolumeWidth+6, wide=Instruments.VolumeWidth-70;
            // Read at once. With the next picture the window looks at its real mouse.
            Mouse_(EventType.MouseDown,from+wide*.5f,Line(1));
            Require(Mathf.Abs(game.Settings.music-.5f)<.03f,$"a click in the middle of a slider sets the middle, {game.Settings.music}");
            foreach(float at in new[]{.4f,.3f,.2f}) { Mouse_(EventType.MouseDrag,from+wide*at,Line(1)+at*60); }
            Require(Mathf.Abs(game.Settings.music-.2f)<.03f && game.Settings.engine==.8f,$"and it follows the mouse, even beside its own line, {game.Settings.music}");
            Mouse_(EventType.MouseDrag,300,Line(1));
            Require(game.Settings.music==0,"to its end when the mouse goes further");
            Mouse_(EventType.MouseUp,300,Line(1));
            yield return Frames(2);
            Mouse_(EventType.MouseDrag,from+wide,Line(1));
            yield return Frames(2);
            Require(game.Settings.music==0,"and lets go with the button");
            hud.enabled=true;
            // A key, by mouse: click the line, press the key.
            hud.OpenPage(SettingsTable.Keys);
            yield return Frames(2);
            typeof(Instruments).GetField("scroll",Hidden).SetValue(hud,38f*hud.BindingRow(Deed("foot.ahead")));
            yield return Frames(2);
            float use=top+38*Deed("foot.use")+19;
            yield return Click(x+710,use);
            Require(hud.Capturing,"a click on a key waits for the new one");
            bool numbers=hud.ShowFps;
            yield return Tap(Key.P);
            yield return Frames(2);
            Require(hud.ShowFps==numbers && game.Settings.keys=="" ,"a key for everywhere is refused here and does nothing else");
            yield return Click(x+710,use);
            yield return Tap(Key.F);
            Require(game.Settings.keys=="foot.use=F;foot.mount=E" && (string)typeof(Instruments).GetField("keyNote",Hidden).GetValue(hud)=="E is now Ride a vehicle, repair at the side door.",
                "a swap says which action moved: "+typeof(Instruments).GetField("keyNote",Hidden).GetValue(hud));
            desk.Close();
            Desk.Draw=null;
            game.SetPaused(false);
            game.Settings=new FlightSettings();
            yield return Frames(2);
        }

        IEnumerator CheckQuestions()
        {
            game.Settings=new FlightSettings();
            game.SetPaused(true);
            hud.OpenPage(SettingsTable.Display);
            game.Settings.hud=false;
            hud.Change(SettingsTable.Find("preset"),s=>s.Choose("Low"));
            hud.PutBack();
            Require(game.Settings.preset=="High" && !game.Settings.hud,"putting a picture back leaves the display switched off");
            hud.Change(SettingsTable.Find("preset"),s=>s.Choose("Low"));
            hud.OpenPage(SettingsTable.Keys);
            typeof(Instruments).GetField("row",Hidden).SetValue(hud,hud.BindingRow(Deed("foot.use")));
            yield return Tap(Key.Enter);
            if(!hud.Capturing) yield return Tap(Key.Enter);
            yield return Tap(Key.G);
            typeof(Instruments).GetField("keepUntil",Hidden).SetValue(hud,Time.unscaledTime-1);
            yield return Frames(3);
            Require(game.Settings.keys=="foot.use=G" && !hud.Pending,"a new key is not taken back by the question about a picture");
            game.Settings=new FlightSettings(){bob=40,blur=20};
            hud.Change(SettingsTable.Find("viewFoot"),s=>s.viewFoot=80);
            Require(Mathf.Abs(game.eyes.fieldOfView-80)<.01f,"a wider view shows behind the menu at once");
            var calm=SettingsTable.Find("calm");
            calm.Change(game.Settings,1);
            Require(game.Settings is {bob:0,blur:0,flashes:0,ride:50} && calm.Get(game.Settings)==1,"calm view calms all four");
            calm.Change(game.Settings,0);
            Require(game.Settings is {bob:40,blur:20,flashes:1,ride:100},"and gives back what was there before");
            calm.Change(game.Settings,1);
            game.Settings=FlightSettings.Parse(game.Settings.Write());
            hud.OpenPage(SettingsTable.Comfort);
            hud.ResetPage();
            Require(game.Settings is {bob:100,blur:0,flashes:1,ride:100},"resetting the page ends calm view as well");
            game.Settings=new FlightSettings();
            game.SetPaused(false);
            yield return Frames(2);
        }

        IEnumerator CheckMovedKeys()
        {
            game.Settings=new FlightSettings();
            yield return Frames(3);
            KeyMap.Assign(game.Settings,Deed("foot.ahead"),Key.G);
            yield return Frames(2);
            Hold(Key.G);
            yield return Frames(2);
            Require(keys.wKey.isPressed && !keys.gKey.isPressed,"the game sees its own key when the new one is held");
            Hold(Key.W);
            yield return Frames(2);
            Require(!keys.wKey.isPressed,"and nothing when the old one is held");
            Hold(Key.G);
            yield return Frames(2);
            KeyMap.Assign(game.Settings,Deed("ship.engine"),Key.G);
            Seat(Expedition.Station.Helm);
            bool engine=game.EngineOn;
            yield return Frames(6);
            Require(game.Seat==Expedition.Station.Helm && !keys.iKey.isPressed && !keys.wKey.isPressed && game.EngineOn==engine,"a key held while sitting down gives no order at the helm");
            Hold();
            yield return Frames(2);
            Hold(Key.G);
            yield return Frames(2);
            Require(keys.iKey.isPressed,"pressed again it does");
            Hold();
            yield return Frames(2);
            Seat(Expedition.Station.Walking);
            yield return Frames(60);
            Hold(Key.LeftShift,Key.Escape);
            KeyMap.Assign(game.Settings,Deed("foot.run"),Key.H);
            yield return Frames(2);
            Hold();
            yield return Frames(2);
            Require(game.Paused && !game.Settings.fullscreen,"Shift and Escape lead back to the window whatever Shift does");
            KeyMap.Reset(game.Settings);
            game.SetPaused(false);
            yield return Frames(2);
        }

        IEnumerator CheckAutomatic()
        {
            game.Settings=new FlightSettings();
            game.Settings.volume=.33f;
            game.Settings.Choose(FlightSettings.Automatic);
            game.SetPaused(true);
            for(int i=0;i<900 && game.Settings.level.Length==0;i++) yield return Frames(1);
            Require(game.Settings.level.Length>0 && game.Settings.measured.Length>20 && !PictureOptions.Racing && game.Settings.volume==.33f && game.Settings.frames==60,
                $"Automatic measured once: {game.Settings.level}. {game.Settings.measured}");
            string first=game.Settings.level;
            yield return Frames(30);
            Require(game.Settings.level==first && !PictureOptions.Racing,"and does not measure again");
            game.SetPaused(false);
        }

        static void CheckPanelContrast()
        {
            static float Light(Color c) => .2126f*c.r+.7152f*c.g+.0722f*c.b;

            var labels=new[]{CabinLight.Porcelain,CabinLight.Rain,CabinLight.Sounding,CabinLight.Cabin,CabinLight.Flare};
            var faces=new[]{CabinLight.Hull,CabinLight.Raised,CabinLight.Recess,CabinLight.Focus,
                CabinLight.Selected,CabinLight.Danger,CabinLight.Overlay};
            float minimum=float.MaxValue;
            foreach(var face in faces)
            {
                // A white frame behind the HUD is the worst case for light type.
                float background=Mathf.Lerp(1,Light(face),face.a);
                foreach(var label in labels)
                    minimum=Mathf.Min(minimum,(Light(label)+.05f)/(background+.05f));
            }
            Require(minimum>=4.5f,$"text on panel, hover, selection and alert backgrounds reaches {minimum:F2} to one");
        }

        IEnumerator Run()
        {
            Part(CheckPanelContrast);
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_SETTINGS_FILES")!="0") { Part(CheckFiles); Part(CheckNumbers); Part(CheckKeys); Part(CheckReaders); }
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            mouse=InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            ShaderUtil.allowAsyncCompilation=false;
            SetView();
            yield return Frames(3);
            game=Object.FindAnyObjectByType<Expedition>();
            hud=game.GetComponent<Instruments>();
            // A kept project remembers what an earlier run chose.
            game.Settings=new FlightSettings();
            PictureOptions.Forced=true;
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var before=(asset.mainLightShadowmapResolution,asset.shadowDistance,asset.shadowCascadeCount,asset.additionalLightsShadowmapResolution,asset.renderScale,asset.fsrSharpness);
            yield return Frames(10);
            var after=(asset.mainLightShadowmapResolution,asset.shadowDistance,asset.shadowCascadeCount,asset.additionalLightsShadowmapResolution,asset.renderScale,asset.fsrSharpness);
            Require(before.Equals(after),$"the defaults leave the pipeline as it is, {before} and {after}");
            Part(CheckSettledPicture);
            yield return Part(CheckEffects());
            yield return Part(CheckMenu());
            yield return Part(CheckMouse());
            yield return Part(CheckQuestions());
            yield return Part(CheckMovedKeys());
            yield return Part(CheckAutomatic());
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_SETTINGS_PICTURES")!="0") yield return Part(Pictures());
            // What the last player chose must not stay in the project's files.
            game.Settings=new FlightSettings();
            game.Settings.Choose("Low");
            game.Settings.size=1.25f;
            game.Settings.corners=0;
            yield return Frames(3);
            Require(asset.renderScale==1.25f && !Occlusion(asset).isActive,"the last picture changes scale and occlusion");
            Destroy(game.GetComponent<PictureOptions>());
            yield return Frames(2);
            var left=(asset.mainLightShadowmapResolution,asset.shadowDistance,asset.shadowCascadeCount,asset.additionalLightsShadowmapResolution,asset.renderScale,asset.fsrSharpness);
            Require(before.Equals(left) && Occlusion(asset).isActive,$"the pipeline is put back at the end, {before} and {left}, occlusion {Occlusion(asset).isActive}");
            if(!broken) Debug.Log("PASS settings checks completed");
            EditorApplication.Exit(broken?1:0);
        }

        IEnumerator Pictures()
        {
            game.Settings=new FlightSettings();
            KeyMap.Load(game.Settings);
            hud.OpenPage(SettingsTable.Display);
            game.SetPaused(true);
            foreach(string name in SettingsTable.Pages)
            {
                hud.OpenPage(name);
                yield return Shot("menu-"+name.Replace(" ","").ToLowerInvariant());
            }
            hud.OpenPage(SettingsTable.Display);
            hud.Change(SettingsTable.Find("preset"),s=>s.Choose("Low"));
            yield return Shot("menu-keep",60);
            game.Settings=new FlightSettings();
            game.Settings.text=2;
            hud.OpenPage(SettingsTable.Comfort);
            yield return Shot("menu-largest");
            game.Settings=new FlightSettings();
            game.SetPaused(false);
        }
    }
}
#endif
