using UnityEngine;

namespace Heliopause
{
    [RequireComponent(typeof(Expedition))]
    public sealed class Instruments : MonoBehaviour
    {
        Expedition game;
        GUIStyle face;
        readonly Color frost = new(.87f,.94f,.97f);
        readonly Color amber = new(1,.72f,.41f);
        readonly Color panel = new(.021f,.045f,.065f,.84f);

        void Awake() => game = GetComponent<Expedition>();

        void Fill(float x,float y,float w,float h,Color color)
        {
            GUI.color=color;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        void Text(float x,float y,string message,int size,Color color,float width=610,bool center=false)
        {
            face.fontSize=size;
            face.normal.textColor=face.hover.textColor=face.active.textColor=face.focused.textColor=color;
            face.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            GUI.Label(new Rect(x,y,width,size+14),message,face);
        }

        void Strip(string text,float y, float w)
        {
            face.fontSize=15;
            float width=face.CalcSize(new GUIContent(text)).x+38;
            Fill((w-width)/2,y,width,35,panel);
            Text(0,y+3,text,15,frost,w,true);
        }

        readonly Color ink=new(.008f,.014f,.022f,1), muted=new(.64f,.74f,.79f),
            line=new(.075f,.12f,.145f), water=new(.46f,.86f,.88f), dim=new(.017f,.033f,.047f);
        bool confirmQuit;

        bool Button(Rect r,string label,bool primary=false,bool warn=false)
        {
            bool hover=r.Contains(Event.current.mousePosition);
            Color accent=warn?amber:water;
            Fill(r.x,r.y,r.width,r.height,hover?accent:primary?new Color(.1f,.36f,.38f):line);
            var background=warn?new Color(.081f,.034f,.016f):new Color(.018f,.075f,.092f);
            Fill(r.x+1,r.y+1,r.width-2,r.height-2,hover || primary?background:dim);
            if(hover) Fill(r.x,r.y,4,r.height,accent);
            Text(r.x,r.y+(r.height-30)/2,label,16,warn?amber:frost,r.width,true);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        void Slider(string name,ref float value,float min,float max,float y,string display)
        {
            Text(636,y,name,15,frost);
            Text(932,y,display,14,water,66,true);
            var r=new Rect(635,y+24,362,19);
            int id=GUIUtility.GetControlID(FocusType.Passive,r);
            var evt=Event.current;
            if(evt.type==EventType.MouseDown && r.Contains(evt.mousePosition))
            {
                GUIUtility.hotControl=id;
                evt.Use();
            }
            if(id==GUIUtility.hotControl)
            {
                if(evt.type==EventType.MouseUp) { GUIUtility.hotControl=0; evt.Use(); }
                else value=Mathf.Lerp(min,max,Mathf.InverseLerp(r.x,r.xMax,evt.mousePosition.x));
            }
            float amount=362*Mathf.InverseLerp(min,max,value);
            Fill(636,y+32,362,3,line);
            Fill(636,y+32,amount,3,water);
            Fill(633+amount,y+26,6,15,r.Contains(evt.mousePosition)?Color.white:water);
        }

        void Switch(string name,ref bool enabled,float y)
        {
            var r=new Rect(636,y,362,33);
            Text(636,y+1,name,15,frost);
            Text(883,y+1,enabled?"On":"Off",14,enabled?water:muted,44,true);
            Fill(946,y+6,52,20,enabled?water:line);
            Fill(946+(enabled?29:3),y+9,20,14,ink);
            if(GUI.Button(r,GUIContent.none,GUIStyle.none)) enabled=!enabled;
        }

        readonly (string keys,string action)[] Bindings={
            ("W  A  S  D","Move    /    Hold Shift to run"),("E    /    F","Use or sit    /    Stand or repair"),
            ("Click    /    Option","Use    /    Unlock helm pointer"),("Mouse    /    Arrows","Steer    /    Fine steering"),
            ("Right click","Hold to look around and inspect"),("Q    /    E","Roll left or right"),
            ("I    /    Shift    Ctrl","Ignition    /    Throttle up or down"),("Space    /    C","Climb    /    Descend"),
            ("H    /    L","Lift or brake    /    Landing gear"),("R    /    O","Orbit or shore    /    Land or sea"),
            ("V    /    T","Exterior view    /    30× orbit time"),("J","Warp, cancel guidance or reverse"),("Esc    /    Tab","Resume")
        };

        void PauseMenu(float width,float height)
        {
            Fill(0,0,width,height,new Color(.002f,.005f,.009f,.79f));
            GUI.BeginGroup(new Rect((width-1040)/2,(height-688)/2,1040,688));
            Fill(0,0,1040,688,ink);
            Fill(0,0,1040,2,line);
            Fill(0,0,128,2,water);
            Text(40,21,"H E L I O P A U S E",22,frost);
            string status=game.Route.Active?"In warp":game.InOrbit?"Orbit":game.Afloat?"Afloat":game.Hovering?"In flight":"Landed";
            Text(777,26,status+"     /     Paused",15,water,218,true);
            Text(40,63,game.Route.Active?"Warp in progress. Press J to reverse course.":
                game.Route.Assisting?"Guidance engaged. Press J or steer with the arrows to cancel.":game.InOrbit?
                $"Hold Option and click {game.Route.Destination} to plan a jump. T advances orbital time. C enters the atmosphere here.":OceanWorld.World==1?
                "Ochre  /  Press R at the helm to return to orbit.":game.Logged?"Recording archived. Explore the coast or fly to orbit.":game.HasData?
                "Return to the chart table and press F to analyze the recording.":"Retrieve the shore beacon recording and analyze it at the chart table.",16,muted,940);
            Fill(40,110,958,1,line);
            Fill(589,135,1,448,line);
            Text(40,128,"Controls",19,frost);
            Text(636,128,"Settings",19,frost);
            var s=game.Settings;
            for(int i=0;i<Bindings.Length;i++)
            {
                float y=166+i*32;
                var b=Bindings[i];
                Text(40,y,b.keys,15,water);
                Text(223,y,i==3 && !s.steer?"Look around    /    Steer":b.action,15,frost);
            }
            Slider("Look sensitivity",ref s.look,.05f,.65f,165,$"{s.look/.26f:0.00}×");
            Slider("Steering response",ref s.steering,.35f,1.8f,216,$"{s.steering:0.00}×");
            Switch("Steer with mouse",ref s.steer,272);
            Switch("Invert flight pitch",ref s.inverted,311);
            Fill(636,358,362,1,line);
            Slider("Master volume",ref s.volume,0,1,372,$"{s.volume*100:0}%");
            Slider("Engines",ref s.engine,0,1,424,$"{s.engine*100:0}%");
            Slider("Weather",ref s.ambience,0,1,476,$"{s.ambience*100:0}%");
            Slider("Switch feedback",ref s.cues,0,1,528,$"{s.cues*100:0}%");
            AudioListener.volume=s.volume;
            Fill(40,602,958,1,line);
            if(Button(new Rect(40,622,160,44),"Resume",true)) game.SetPaused(false);
            if(Button(new Rect(216,622,154,44),"Reset settings")) game.Settings=new FlightSettings();
            if(confirmQuit) Text(440,629,"This flight will be lost.",15,amber,312,true);
            if(Button(new Rect(807,622,191,44),confirmQuit?"End flight and quit":"Quit",false,confirmQuit))
            {
                if(confirmQuit)
                {
                    game.Settings.Save();
                    #if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying=false;
                    #else
                    Application.Quit();
                    #endif
                }
                confirmQuit=true;
            }
            if(confirmQuit && Button(new Rect(708,622,84,44),"Cancel")) confirmQuit=false;
            GUI.EndGroup();
        }

        void NavMarker(float scale)
        {
            var ptr=game.pointer;
            var route=game.Route;
            ptr.Project(game);
            var rect=ptr.DestinationTag;
            if(rect.width<=0) return;
            float x=rect.x/scale, y=(Screen.height-rect.yMax)/scale, width=rect.width/scale;
            float cx=ptr.Marker.x/scale, cy=(Screen.height-ptr.Marker.y)/scale;
            Color accent=ptr.OverTag || !route.Clear && !route.Active ? amber : water;
            if(ptr.DiscRadius>0)
            {
                float r=ptr.DiscRadius/scale;
                // Corner marks leave the actual body and its limb unobstructed.
                for(int i=0;i<4;i++)
                {
                    float dx=i%2==0 ? -1 : 1, dy=i<2 ? -1 : 1;
                    float px=cx+dx*r, py=cy+dy*r;
                    Fill(px-(dx>0?9:0),py,10,1.5f,accent);
                    Fill(px,py-(dy>0?9:0),1.5f,10,accent);
                }
            }
            else if(!route.Active)
            {
                var matrix=GUI.matrix;
                float angle=45-Mathf.Atan2(ptr.Cue.y,ptr.Cue.x)*Mathf.Rad2Deg;
                // Compose in logical pixels before the Game View resolution scale.
                GUI.matrix=matrix*Matrix4x4.TRS(new Vector3(cx,cy),Quaternion.Euler(0,0,angle),Vector3.one);
                Fill(-11,0,13,2,accent);
                Fill(0,0,2,13,accent);
                GUI.matrix=matrix;
            }
            string name=route.Active && route.Returning ? route.Origin : route.Destination;
            string hint;
            if(route.Active) hint=$"Warp    /    {route.SecondsLeft:0.0} s";
            else if(!game.InOrbit) hint=game.Departing ? $"Ascent    /    {game.Altitude*.001f:0.0} km" : "R    Guide to orbit";
            else if(game.PowerPercent<Transfer.WarpReserve) hint="Need 6% battery";
            else if(route.Assisting && !route.Waiting) hint="Aligning    /    J cancel";
            else if(route.Waiting) hint=$"Waiting 30×    {game.SurfaceAngle*Mathf.Rad2Deg:0.0}°";
            else if(game.Warp>1) hint=$"Orbit 30×    {game.SurfaceAngle*Mathf.Rad2Deg:0.0}°";
            else if(route.WaitRequired) hint=route.Clear ? "Lane closing" : "Blocked    /    Opt + click";
            else hint=ptr.Free ? (ptr.Selected ? "Destination selected" : "Click to select") : "Option + click";
            Fill(x,y,width,44,panel);
            Fill(x,y,2,44,accent);
            Text(x+10,y-2,name,14,frost,69);
            Text(x+79,y-2,$"{route.DistanceKm:N0} km",13,accent,width-79);
            Text(x+10,y+17,hint,13,ptr.OverTag ? frost : muted,width-10);
            var action=ptr.WarpButton;
            if(action.width<=0) return;
            float top=(Screen.height-action.yMax)/scale;
            Fill(x,top,width,32,ptr.OverWarp?water:line);
            Fill(x+1,top+1,width-2,30,dim);
            Text(x,top+2,ptr.Command(game),14,water,width,true);
        }

        void OnGUI()
        {
            if (Event.current.type!=EventType.Repaint && !game.Paused) return;
            face ??= new GUIStyle(GUI.skin.label);
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            float w=Screen.width/scale, h=Screen.height/scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            if (game.Lost)
            {
                if(game.damage.Debris && Time.time-game.damage.LossTime<4) return;
                Fill(0,0,w,h,new Color(.043f,.019f,.015f,.58f));
                Text(0,h/2-60,game.Air<=0?"OXYGEN DEPLETED":"PRESSURE HULL LOST",32,amber,w,true);
                Text(0,h/2+4,"Enter    Restart survey",18,frost,w,true);
                return;
            }
            if (game.Paused) { PauseMenu(w,h); return; }
            confirmQuit=false;
            if (game.Recovery>0) Fill(0,0,w,h,new Color(0,0,0,game.Recovery));
            bool helm=game.Seat==Expedition.Station.Helm;
            if (game.Exterior) return;
            if (game.Outside)
            {
                var c=game.Air<25?amber:frost;
                Fill(24,28,120,34,panel);
                Text(37,30,$"O2    {game.Air:0}%",15,c);
                Fill(37,56,.92f*game.Air,2,c);
            }
            if (helm) NavMarker(scale);
            if (helm && game.pointer.Free) game.pointer.Draw(scale);
            else if (game.Target!=null)
            {
                Fill(w*.5f-2,h*.5f-2,4,4,amber);
                if (!helm) Strip(game.Target,h-57,w);
            }
            else if (game.Seat==Expedition.Station.Walking && game.Prompt.Length>0 ||
                     game.Seat==Expedition.Station.Window && game.HasData && !game.Logged)
            {
                Fill(w*.5f-2,h*.5f-2,4,4,amber);
                Strip(game.Prompt,h-57,w);
            }
            if (!game.Power.Live) Strip($"Power depleted    /    O2 {game.Air:0}%",30,w);
            else if (!game.damage.CanSeal && !helm)
                Strip($"{game.damage.Fault}    /    O2 {game.Air:0}%    /    F at hatch",30,w);
            else if (!helm && game.Message.Length>0) Strip(game.Message,30,w);
            else if (!game.systems.IsOn("Ventilation") && game.Air<30)
                Strip($"Ventilation offline    /    O2 {game.Air:0}%",30,w);
        }
    }
}
