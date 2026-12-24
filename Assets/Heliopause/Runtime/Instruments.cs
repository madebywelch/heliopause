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
            face.normal.textColor=color;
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

        void OnGUI()
        {
            if (Event.current.type!=EventType.Repaint && !game.Paused) return;
            face ??= new GUIStyle(GUI.skin.label);
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            float w=Screen.width/scale, h=Screen.height/scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            if (game.Lost)
            {
                Fill(0,0,w,h,new Color(.07f,.016f,.012f,.89f));
                Text(0,h/2-60,game.Air<=0?"OXYGEN DEPLETED":"PRESSURE HULL LOST",32,amber,w,true);
                Text(0,h/2+4,"Enter    Restart survey",18,frost,w,true);
                return;
            }
            if (game.Paused)
            {
                Fill(0,0,w,h,new Color(.015f,.03f,.045f,.84f));
                float x=w/2-295, y=h/2-304;
                Text(x,y,"H E L I O P A U S E",34,frost);
                Text(x,y+62,"SURVEY   01      /      BASALT SHELF",15,amber);
                Text(x,y+110,game.Logged ? "Recording archived. Free exploration." : game.HasData ?
                    "Return to the chart table and analyze the recording with F." :
                    "Retrieve the green recorder on the shore and analyze it on board.",18,frost,710);
                string[] keys={"W A S D","Mouse   /   Click   /   RMB","E   /   F","I   /   Shift   /   Ctrl","Space   /   C   /   H","Arrows   /   Q E","L   /   V   /   Option","R   /   O   /   T","Esc   /   Tab"};
                string[] actions={"Walk, translate or burn forward and back in orbit","Look   /   Operate   /   Hold to inspect","Use   /   Leave helm, analyze at table or repair at hatch","Engine   /   Increase power   /   Decrease power","Climb   /   Descend   /   Lift or hover (20% minimum)","Yaw and pitch   /   Roll","Gear   /   Exterior camera   /   Hold for cockpit cursor","Orbit or shore guidance   /   Sea entry   /   Warp","Resume"};
                for(int i=0;i<keys.Length;i++)
                {
                    Text(x,y+172+i*39,keys[i],17,amber);
                    Text(x+195,y+172+i*39,actions[i],17,frost);
                }
                if (GUI.Button(new Rect(x,y+555,146,41),"Resume")) game.SetPaused(false);
                if (GUI.Button(new Rect(x+165,y+555,146,41),"Quit"))
                {
                    #if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying=false;
                    #else
                    Application.Quit();
                    #endif
                }
                return;
            }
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
            if (helm && game.pointer.Free) game.pointer.Draw(scale);
            else if (game.Target!=null)
            {
                Fill(w*.5f-2,h*.5f-2,4,4,amber);
                if (!helm) Strip(game.Target,h-57,w);
            }
            else if (game.Seat==Expedition.Station.Walking && game.Prompt.Length>0 ||
                     game.Seat==Expedition.Station.Window && game.HasData && !game.Logged)
                Strip(game.Prompt,h-57,w);
            if (!game.Power.Live) Strip($"Power depleted    /    O2 {game.Air:0}%",30,w);
            else if (!game.damage.CanSeal && !helm)
                Strip($"{game.damage.Fault}    /    O2 {game.Air:0}%    /    F at hatch",30,w);
            else if (!helm && game.Message.Length>0) Strip(game.Message,30,w);
            else if (!game.systems.IsOn("Ventilation") && game.Air<30)
                Strip($"Ventilation offline    /    O2 {game.Air:0}%",30,w);
        }
    }
}
