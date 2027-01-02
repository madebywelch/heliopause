using UnityEngine;
using static Heliopause.Instruments;

namespace Heliopause
{
    public sealed partial class Hands
    {
        // Follow device changes through a scene gap without polling a departed pilot.
        internal static Hands LoadingInput() => new() { pad=current?.pad, OnPad=current?.OnPad==true };

        internal void ListenForBack(float dt)
        {
            step=dt;
            Find();
        }
    }

    // What stands between the menu and the cabin. The menu
    // gives way to Vesper and a short list says what is being made ready and how far it is.
    // The title outlives a change of scene, so the list does too.
    public sealed partial class TitleView
    {
        enum Stage { Menu, Loading, Black, Open }

        // Seconds for the menu to leave, for the picture to go dark, for the least
        // time in the dark and for the sound of the world to come up.
        const float Fade=.36f, Dim=.18f, Dark=.14f, Swell=.6f;
        const float Column=322;
        Stage stage;
        WayIn way;
        Hands fallback;
        Rect backButton;
        float list, black, held, idle, dimmed, orphaned;
        int steady;
        readonly float[] bars=new float[9];
        GUIStyle face, note;
        Texture2D emblem;

        internal bool Loading => stage!=Stage.Menu;
        // The menu has gone, so a change of scene can no longer be seen.
        internal bool Listed => stage==Stage.Loading && list>=1;
        internal bool Cutting => stage is Stage.Black or Stage.Open;
        internal bool Blacked => stage==Stage.Black && black>=1;
        internal bool Silent => score.Silent;
        // Seconds since the player last touched anything.
        internal float Idle => idle;
        internal float Shown => shown;

        // The menu comes a moment after the picture, leaves with a click and
        // steps back when nobody has touched it for a while. The list follows once
        // it has gone, and the name above them both never moves.
        internal float MenuAlpha => Mathf.Clamp01((shown-.3f)/.9f)*Mathf.Clamp01(1-2*list);
        float ListAlpha => Mathf.Clamp01(2*list-1);
        internal bool Named => list>0 && stage!=Stage.Open;
        // Nothing of the game may show yet, its displays included.
        internal static bool Covers => Current && Current.stage is (Stage.Loading or Stage.Black);
        internal float RestAlpha => Mathf.Lerp(1,.55f,dimmed);

        partial void Orbit(float x,float y,float w,float h);
        partial void StopOrbit();

        internal void Present(WayIn next)
        {
            StopOrbit();
            // Returning after a loss can skip the menu entirely.
            landing=landscape.isDone ? (Texture2D)landscape.asset : Resources.Load<Texture2D>("Title/Landing");
            way=next;
            fallback=null;
            stage=Stage.Loading;
            black=held=orphaned=0;
            System.Array.Clear(bars,0,bars.Length);
        }

        internal void Back()
        {
            if(stage!=Stage.Loading) return;
            StopOrbit();
            if(way.Owner)
            {
                way.Owner.Hands.LeaveMenu();
                if(way.Owner.TryGetComponent<Instruments>(out var hud)) hud.PlayMenuTap();
            }
            stage=Stage.Menu;
            way=null;
            if(!FlightSettings.Muted) AudioListener.volume=Volume;
        }

        internal void Mute()
        {
            if(!Application.isBatchMode) AudioListener.volume=0;
        }

        internal void Cut()
        {
            if(stage!=Stage.Loading) return;
            StopOrbit();
            (stage,black,held,steady)=(Stage.Black,0,0,0);
            // Every step is done. Let the bars say so before the light goes.
            System.Array.Fill(bars,1);
        }

        // Without a loading view the picture simply goes, as when a check or a
        // server starts the flight itself.
        internal void Leave()
        {
            lens.enabled=false;
            if(stage==Stage.Black) return;
            Destroy(gameObject);
        }

        void Pass(float dt)
        {
            list=Mathf.MoveTowards(list,stage==Stage.Menu ? 0 : 1,dt/Fade);
            switch(stage)
            {
                case Stage.Loading:
                    for(int i=0;i<way.Parts.Length;i++)
                        bars[i]=Mathf.MoveTowards(bars[i],way.Parts[i].Progress,dt*6);
                    // The scene that should have taken over never did.
                    if(!way.Owner && (orphaned+=dt)>4) way.Fail("The ship could not be loaded.");
                    if(way.Fault!=null) StopOrbit();
                    if(!way.Owner)
                    {
                        (fallback??=Hands.LoadingInput()).ListenForBack(dt);
                        if(way.Fault!=null && Hands.Backing) Leaving();
                    }
                    break;
                case Stage.Black:
                    if(black<1) { black=Mathf.Min(1,black+dt/Dim); break; }
                    if(lens.enabled) break;
                    // The first frames without the title may be uneven. Keep them.
                    held+=Time.unscaledDeltaTime;
                    steady=Time.unscaledDeltaTime<1.4f*way.Pace+.002f || held>.6f ? steady+1 : 0;
                    if(held>=Dark && steady>=4) (stage,black,held)=(Stage.Open,0,0);
                    break;
                case Stage.Open:
                    held+=Time.unscaledDeltaTime;
                    if(!FlightSettings.Muted) AudioListener.volume=Volume*Mathf.Clamp01(held/Swell);
                    if(held>=Swell) Destroy(gameObject);
                    break;
            }
        }

        // Back to the menu, also when no scene is left that could do it.
        void Leaving()
        {
            if(stage!=Stage.Loading || way==null || way.Left) return;
            if(way.Owner) way.Owner.LeaveWay();
            else
            {
                way.Close();
                Expedition.CancelDeparture();
                Back();
                UnityEngine.SceneManagement.SceneManager.LoadScene("Heliopause");
            }
        }

        void Listen(float dt)
        {
            idle=Hands.Stirring ? 0 : idle+dt;
            dimmed=Mathf.MoveTowards(dimmed,idle>45 ? 1 : 0,dt/(idle>45 ? 3 : .2f));
        }

        void OnGUI()
        {
            GUI.depth=-50;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(scale<=0) return;
            float w=Screen.width/scale, h=Screen.height/scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            // Looking up letters takes a fifth of a second. Draw every one of them
            // once, too faint to see, while the screen is still dark.
            if(stage==Stage.Menu && drawn is >1 and <4 && Event.current.type==EventType.Repaint)
            {
                Name(w,h,"",.001f);
                List(new WayIn(Expedition.Departure.Resume,ShipType.Kestrel,0,true),w,h,.001f);
                Text(0,0,"0123456789%",15,Faint(frost,.001f),200);
            }
            else if(Named)
            {
                // After a loss there was no menu, so it comes up with the picture.
                float risen=Mathf.Clamp01(shown*2);
                Name(w,h,(way?.Ship ?? plate.Ship).Masthead,risen);
                if(way!=null) List(way,w,h,ListAlpha*risen);
            }
            if(black>0 && stage==Stage.Black && Event.current.type==EventType.Repaint) Fill(0,0,w,h,new Color(0,0,0,black));
        }

        static void Fill(float x,float y,float w,float h,Color colour)
        {
            GUI.color=colour;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        void Text(float x,float y,string message,int size,Color colour,float width,bool right=false)
        {
            face.fontSize=size;
            face.normal.textColor=face.hover.textColor=colour;
            face.alignment=right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            GUI.Label(new Rect(x,y,width,size+14),message,face);
        }

        static Color Faint(Color colour,float alpha) => new(colour.r,colour.g,colour.b,colour.a*alpha);

        // The same place and the same letters as in the menu.
        void Name(float w,float h,string masthead,float alpha)
        {
            face??=new GUIStyle(GUI.skin.label);
            if(!emblem) emblem=Insignia();
            var mark=TitleMark(h);
            GUI.color=new Color(1,1,1,alpha);
            Masthead(mark,emblem);
            GUI.color=Color.white;
            Text(mark.x+90,mark.y+53,masthead,14,Faint(water,alpha),350);
        }

        void List(WayIn shown,float w,float h,float alpha)
        {
            if(alpha<=0) return;
            note??=new GUIStyle(GUI.skin.label){fontSize=17,wordWrap=true,alignment=TextAnchor.UpperLeft};
            float x=Mathf.Max(58,w*.063f), top=h*.335f-62;
            if(shown.Fault!=null) { Trouble(shown,x,top,w,h,alpha); return; }
            if(stage==Stage.Loading && Event.current.type==EventType.Repaint &&
                shown.Flight is Expedition.Departure.Settle or Expedition.Departure.Resume)
                Orbit(x+Column-12,top+18,w,h);
            Text(x,top,shown.Flight switch
            {
                Expedition.Departure.Resume=>"Continuing your flight",
                Expedition.Departure.Crew=>"Multiplayer",
                Expedition.Departure.Settle=>"New journey",
                Expedition.Departure.Test=>"Test flight in "+shown.Ship.Name,
                _=>"New flight"
            },23,Faint(frost,alpha),Column);
            top+=52;
            const float row=40;
            for(int i=0;i<shown.Parts.Length;i++)
            {
                var part=shown.Parts[i];
                bool begun=part.Began>=0, done=part.Done && bars[i]>=1;
                Text(x,top,part.Name,17,Faint(done || !begun ? muted : frost,begun ? alpha : .72f*alpha),Column-60);
                if(done) Tick(x+Column-9,top+16,Faint(water,alpha));
                else if(begun) Text(x+Column-70,top,$"{Mathf.FloorToInt(bars[i]*100)}%",15,Faint(frost,alpha),70,true);
                Fill(x,top+31,Column,1,Faint(muted,.30f*alpha));
                if(bars[i]>0) Fill(x,top+30.5f,Column*bars[i],2,Faint(water,done ? .55f*alpha : alpha));
                top+=row;
            }
            Escape(x,top+14,alpha);
        }

        // Show only the one action shared by both paths. Enter and Cross are
        // additional shortcuts only when a live scene handles a fault.
        void Escape(float x,float y,float alpha)
        {
            if(stage!=Stage.Loading || way==null || way.Left) return;
            bool failed=way.Fault!=null;
            if(!way.Owner && !failed) return;
            var hands=way.Owner ? way.Owner.Hands : fallback;
            bool pad=hands?.OnPad==true, sony=hands?.Sony!=false;
            string hint=way.Owner ? hands.Prompt("Esc   Back to menu") :
                (pad ? Hands.Sign(Btn.Circle).ToString() : KeyMap.Cap("Escape"))+"   Back to menu";
            face.fontSize=failed?17:15;
            face.alignment=TextAnchor.MiddleCenter;
            float width=Mathf.Ceil(PadSigns.Measure(hint,sony,face))+36;
            backButton=new Rect(x,y,width,failed?46:38);
            bool focus=pad || backButton.Contains(Event.current.mousePosition);
            GUI.color=Faint(Color.white,alpha);
            var ink=KitButtonFace(backButton,focus,failed);
            face.normal.textColor=face.hover.textColor=ink;
            PadSigns.Write(backButton,hint,sony,ink,face);
            GUI.color=Color.white;
            if(alpha>=1 && GUI.Button(backButton,GUIContent.none,GUIStyle.none)) Leaving();
        }

        static void Tick(float x,float y,Color colour)
        {
            var saved=GUI.matrix;
            GUI.matrix*=Matrix4x4.TRS(new Vector3(x-4,y+4),Quaternion.Euler(0,0,45),Vector3.one);
            Fill(-5,-.9f,6,1.8f,colour);
            Fill(-.9f,-10,1.8f,10.9f,colour);
            GUI.matrix=saved;
        }

        void Trouble(WayIn shown,float x,float top,float w,float h,float alpha)
        {
            bool starting=shown.Flight is Expedition.Departure.Settle or Expedition.Departure.Solo;
            string reason=shown.Fault;
            if(starting && Journey.Available) reason+=" Your saved flight is safe.";
            var message=new GUIContent(reason);
            float width=Column+40;
            float room=h-top-52-18-46-32;
            note.fontSize=17;
            float height=Mathf.Ceil(note.CalcHeight(message,width));
            // Keep the action with the last line, even at the shortest title height.
            while(height>room && width<w-x*2)
            {
                width=Mathf.Min(width+80,w-x*2);
                height=Mathf.Ceil(note.CalcHeight(message,width));
            }
            while(height>room && note.fontSize>12)
            {
                note.fontSize--;
                height=Mathf.Ceil(note.CalcHeight(message,width));
            }
            Fill(x,top-6,Column,2,Faint(CabinLight.Flare,alpha));
            Text(x,top+8,"The flight could not start",23,Faint(frost,alpha),Column+40);
            note.normal.textColor=note.hover.textColor=Faint(frost,alpha);
            GUI.Label(new Rect(x,top+52,width,height),message,note);
            Escape(x,top+52+height+18,alpha);
        }
    }
}
