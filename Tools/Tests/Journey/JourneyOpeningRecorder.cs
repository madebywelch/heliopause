using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Copied only into a disposable Studio player. Read the captions in the
    // last repaint, never the pilot, inventory, targets or world coordinates.
    sealed class JourneyOpeningRecorder : MonoBehaviour
    {
        static readonly Dictionary<string,Vector2> visible=new();
        static int painted=-1;
        static string Env(string name)=>Environment.GetEnvironmentVariable(name);
        static double Wall=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()*.001;
        double offset,previous=-1,nextSample;
        double Now=>offset+Time.realtimeSinceStartupAsDouble;
        StreamWriter actions,frames,screen;
        Keyboard keys;
        Mouse mouse;
        Vector2 point;
        bool done;

        internal static void Label(string text,Rect rect)
        {
            if(Event.current.type!=EventType.Repaint || string.IsNullOrWhiteSpace(text)) return;
            if(painted!=Time.frameCount) { visible.Clear(); painted=Time.frameCount; }
            Vector2 p=GUI.matrix.MultiplyPoint3x4(rect.center);
            visible[text]=new Vector2(p.x,Screen.height-p.y);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if(Env("OPENING")==null) return;
            var obj=new GameObject("Opening recorder");
            DontDestroyOnLoad(obj);
            obj.AddComponent<JourneyOpeningRecorder>();
        }

        void Awake()
        {
            offset=Wall-double.Parse(Env("LAUNCH"),System.Globalization.CultureInfo.InvariantCulture)-Time.realtimeSinceStartupAsDouble;
            StreamWriter Open(string file)=>new StreamWriter(Path.Combine(Env("OPENING"),file+".txt"));
            actions=Open("input");
            frames=Open("frames");
            screen=Open("screen");
            screen.AutoFlush=true;
            actions.AutoFlush=true;
            keys=InputSystem.AddDevice<Keyboard>();
            mouse=InputSystem.AddDevice<Mouse>();
            point=new Vector2(Screen.width,Screen.height)*.5f;
            Application.runInBackground=true;
            StartCoroutine(Film());
            StartCoroutine(Play());
        }

        void Update()
        {
            if(done) return;
            double t=Now;
            if(previous>=0) frames.WriteLine($"{t:F6}\t{1000*(t-previous):F3}");
            previous=t;
            if(Time.frameCount-painted>1) visible.Clear();
            if(t>=nextSample)
            {
                screen.WriteLine($"{t:F3}\t{string.Join(" | ",visible.Keys)}");
                nextSample=t+.25;
            }
            if(t<900) return;
            done=true;
            StopAllCoroutines();
            actions.Close();
            screen.Close();
            frames.Close();
            Application.Quit();
        }

        IEnumerator Film()
        {
            var end=new WaitForEndOfFrame();
            Texture2D image=null;
            RenderTexture small=null;
            RenderTexture full=null;
            double next=0;
            string folder=Env("FILM");
            while(true)
            {
                yield return end;
                double t=Now;
                if(t<next || t>=900) continue;
                next=t+.25;
                if(!full || full.width!=Screen.width || full.height!=Screen.height)
                {
                    if(full) Destroy(full);
                    full=new RenderTexture(Screen.width,Screen.height,0);
                }
                if(!small)
                {
                    small=new RenderTexture(960,2*Mathf.RoundToInt(480f*Screen.height/Screen.width),0);
                    image=new Texture2D(small.width,small.height,TextureFormat.RGB24,false);
                }
                // Metal reports unsupported BGRA sRGB async readback on apm2.
                // Use the same synchronous path as LookViews.Save.
                var prior=RenderTexture.active;
                ScreenCapture.CaptureScreenshotIntoRenderTexture(full);
                if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(full,small,new Vector2(1,-1),Vector2.up);
                else Graphics.Blit(full,small);
                RenderTexture.active=small;
                image.ReadPixels(new Rect(0,0,small.width,small.height),0,0,false);
                RenderTexture.active=prior;
                File.WriteAllBytes(Path.Combine(folder,$"{(int)(1000*t):D7}.jpg"),image.EncodeToJPG(82));
            }
        }

        bool See(string words)
        {
            foreach(string line in visible.Keys)
                if(line.Contains(words,StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        IEnumerator Press(Key key,float seconds=.15f,float dx=0,float dy=0,int buttons=0)
        {
            actions.WriteLine($"{Now:F3} {key} {seconds} mouse {point} delta {dx},{dy} buttons {buttons}");
            double start=Now;
            float sent=0;
            do
            {
                float part=Mathf.Min(1,(float)(Now-start+.016)/seconds);
                InputSystem.QueueStateEvent(keys,key==Key.None?new KeyboardState():new KeyboardState(key));
                InputSystem.QueueStateEvent(mouse,new MouseState { position=point,delta=new Vector2(dx,dy)*(part-sent),buttons=(ushort)buttons });
                sent=part;
                yield return null;
            } while(Now-start<seconds);
            InputSystem.QueueStateEvent(keys,new KeyboardState());
            InputSystem.QueueStateEvent(mouse,new MouseState { position=point });
            yield return new WaitForSecondsRealtime(.25f);
        }

        IEnumerator Play()
        {
            while(!See("New journey")) yield return null;
            yield return new WaitForSecondsRealtime(5);
            // The highlighted action on a fresh title is New journey. Its
            // name also appears during loading, so retry only on the menu.
            do
            {
                yield return Press(Key.Enter);
                yield return new WaitForSecondsRealtime(3);
            } while(See("New journey") && See("Quit"));
            while(!See("Open side door") && !See("Press M") && !See("Tab to scan") && Now<70) yield return null;
            yield return new WaitForSecondsRealtime(4);
            yield return Press(Key.M);
            yield return new WaitForSecondsRealtime(5);
            if(visible.TryGetValue("Find ore",out point) || visible.TryGetValue("Find liquids and ore",out point))
            {
                yield return Press(Key.None,.2f,buttons:1);
                yield return new WaitForSecondsRealtime(9);
            }
            yield return Press(Key.M);
            yield return new WaitForSecondsRealtime(3);
            if(See("Tab to scan") || See("Wildlife"))
            {
                if(See("Wildlife")) yield return Press(Key.N);
                yield return Press(Key.Tab);
                yield return new WaitForSecondsRealtime(6);
                yield return Press(Key.F);
            }
            else yield return Press(Key.W,.6f);
            yield return new WaitForSecondsRealtime(3);
            bool open=false;
            for(int i=0;!open && Now<500;i++)
            {
                for(int j=0;j<28;j++)
                {
                    if(See("Open side door") || See("Close side door"))
                    {
                        if(!See("Close side door")) yield return Press(Key.E);
                        yield return new WaitForSecondsRealtime(2);
                        yield return Press(Key.W,2.6f);
                        open=true;
                        break;
                    }
                    if(See("Tab to scan")) { yield return Press(Key.F); yield return new WaitForSecondsRealtime(2); }
                    else if(See("E   Stand")) yield return Press(Key.E);
                    else yield return Press(Key.None,.24f,54);
                }
                if(!open) yield return Press(i%3==0?Key.S:Key.W,1);
            }
            if(!open) yield break;
            yield return Press(Key.Backquote,.85f,140);
            yield return Press(Key.None,1,0,-110);
            for(int i=0;i<8;i++)
            {
                yield return Press(Key.None,3,buttons:2);
                if(See("iron") || See("for Dig") || See("ore lies")) break;
                // Search both sides of the hatch heading and finish facing out.
                float turn=i==7?-320:(i%2==0?1:-1)*(i+1)*80;
                yield return Press(Key.None,.65f,turn);
            }
            yield return Press(Key.Backquote,.85f,0,140);
            yield return Press(Key.None,3,buttons:1);
            yield return new WaitForSecondsRealtime(5);
            yield return Press(Key.Tab);
            yield return new WaitForSecondsRealtime(6);
            yield return Press(Key.Tab);
            // Keep the approach to the shelter clear of the hole just dug.
            yield return Press(Key.D,1.4f);
            yield return Shelter();
            yield return Press(Key.M);
            yield return new WaitForSecondsRealtime(12);
            yield return Press(Key.M);
            yield return Press(Key.F1);
            yield return new WaitForSecondsRealtime(12);
            yield return Press(Key.F1);
            int turns=0;
            while(Now<900)
            {
                if(See("Take the helm"))
                {
                    yield return Press(Key.E);
                    yield return new WaitForSecondsRealtime(4);
                    if(See("Ignition")) yield return Press(Key.I);
                    yield return Press(Key.Space,45);
                    yield return Press(Key.X,8);
                    yield return Press(Key.F);
                    yield return new WaitForSecondsRealtime(3);
                }
                else if(See("Open side door") || See("Open door"))
                {
                    yield return Press(Key.E);
                    yield return new WaitForSecondsRealtime(2);
                    yield return Press(Key.W,1.5f);
                }
                else if(See("Close side door") || See("Close door")) yield return Press(Key.W,1.5f);
                else if(See("Tab to scan"))
                {
                    yield return Press(Key.Tab);
                    yield return Press(Key.C,12);
                    yield return Press(Key.X,4);
                    yield return Press(Key.F);
                }
                else
                {
                    yield return Press(Key.None,.55f,65);
                    if(See("Take the helm") || See("hatch") || See("door")) continue;
                    yield return Press(Key.W,++turns%18==0?2f:.45f);
                }
            }
        }

        IEnumerator Shelter()
        {
            yield return Press(Key.Digit2);
            // A failed scan sweep can leave us looking back at the Swift.
            for(int i=0;i<24 && !See("Click unfold");i++)
            {
                if(See("Too close to the ship") && i%3==2) yield return Press(Key.W,.8f);
                else yield return Press(Key.None,.5f,90);
            }
            if(!See("Click unfold")) { yield return Press(Key.Digit1); yield break; }
            yield return Press(Key.None,.4f,buttons:1);
            yield return Press(Key.None,.6f,0,110);
            yield return new WaitForSecondsRealtime(6);
            for(int i=0;i<8 && !See("Open door");i++) yield return Press(Key.W,.35f);
            if(!See("Open door")) yield return Seek("Open door","Close door");
            if(See("Open door"))
            {
                yield return Press(Key.E);
                yield return new WaitForSecondsRealtime(2);
                yield return Press(Key.W,.65f);
            }
            yield return Press(Key.Digit1);
            yield return new WaitForSecondsRealtime(6);
            yield return Press(Key.Backquote,1,0,-140);
            yield return Press(Key.None,.8f,0,-145);
            // Living page, left. The wheel opens on the suggested part's page.
            yield return Press(Key.Q,3,-140);
            if(!See("Furnace    ")) { yield return Press(Key.Digit1); yield break; }
            yield return PlacePart();
            yield return Press(Key.Digit1);
            yield return Seek("Open the furnace");
            if(See("Open the furnace"))
            {
                yield return Press(Key.E);
                yield return new WaitForSecondsRealtime(10);
                yield return Press(Key.Escape);
            }
            yield return Press(Key.Backquote,1,0,-140);
            yield return Press(Key.Q,3,0,-140);
            bool post=See("Power post    ");
            if(post) yield return PlacePart();
            yield return Press(Key.Digit1);
            if(post)
            {
                yield return Seek("Take the power cable");
                if(See("Take the power cable"))
                {
                    yield return Press(Key.E);
                    yield return Seek("Connect the power cable");
                    if(See("Connect the power cable")) yield return Press(Key.E);
                }
            }
        }

        IEnumerator PlacePart()
        {
            for(int i=0;i<36;i++)
            {
                if(See("Click set"))
                {
                    yield return new WaitForSecondsRealtime(2);
                    if(!See("Click set")) continue;
                    yield return Press(Key.None,.3f,buttons:1);
                    yield return new WaitForSecondsRealtime(3);
                    yield break;
                }
                if(i==18) yield return Press(Key.S,.35f);
                yield return Press(Key.None,.5f,65,i==18?-70:0);
            }
        }

        IEnumerator Seek(string cue,string other=null)
        {
            for(int pass=0;pass<5;pass++)
            {
                for(int i=0;i<30;i++)
                {
                    if(See(cue) || other!=null && See(other)) yield break;
                    yield return Press(Key.None,.45f,55);
                }
                yield return Press(pass%2==0?Key.S:Key.W,.5f,0,pass%2==0?110:-110);
            }
        }
    }
}
