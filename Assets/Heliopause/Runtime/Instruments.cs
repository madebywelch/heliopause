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
            face.fontSize=17;
            float width=face.CalcSize(new GUIContent(text)).x+38;
            Fill((w-width)/2,y,width,41,panel);
            Text(0,y+5,text,17,frost,w,true);
        }

        void OnGUI()
        {
            if (Event.current.type!=EventType.Repaint && !game.Paused) return;
            face ??= new GUIStyle(GUI.skin.label);
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            float w=Screen.width/scale, h=Screen.height/scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            if (game.Paused)
            {
                Fill(0,0,w,h,new Color(.015f,.03f,.045f,.84f));
                float x=w/2-295, y=h/2-304;
                Text(x,y,"H E L I O P A U S E",34,frost);
                Text(x,y+62,"SURVEY   01      /      BASALT SHELF",15,amber);
                Text(x,y+110,game.Logged ? "Recording archived. Free exploration." : game.HasData ?
                    "Return to the chart table and analyze the recording with F." :
                    "Retrieve the green recorder on the shore and analyze it on board.",18,frost,710);
                string[] keys={"W A S D   /   Shift","Mouse","E","L","F","R","W   /   S   at helm","T   at helm","Esc   /   Tab"};
                string[] actions={"Walk   /   Run outside","Look around","Hatch, recorder, sit or stand","Switch the reading light","Analyze the recorder at the table","Launch or land from the pilot seat","Prograde or retrograde thrust","Toggle 30× orbital time","Resume"};
                for(int i=0;i<keys.Length;i++)
                {
                    Text(x,y+172+i*39,keys[i],17,amber);
                    Text(x+205,y+172+i*39,actions[i],17,frost);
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
            if (game.Outside)
            {
                var c=game.Air<25?amber:frost;
                Fill(32,32,266,78,panel);
                Text(48,39,$"SUIT O2     {Mathf.CeilToInt(game.Air)}%     /     {Vector3.Distance(transform.position,new Vector3(2,0,-3.32f)):0} m to hatch",15,c);
                Fill(49,72,229,2,new Color(1,1,1,.22f));
                Fill(49,72,2.29f*game.Air,2,c);
                Text(48,75,game.HasData?"Return to the cabin":$"Recorder     {Vector3.Distance(transform.position,game.probe.position):0} m",14,frost);
            }
            if (game.Seat==Expedition.Station.Helm)
            {
                float x=w/2-328;
                Fill(x,h-152,656,98,panel);
                Fill(x,h-152,3,98,amber);
                string state = game.InTransit ? (game.Departing?"ASCENT":"DESCENT") :
                    game.InOrbit ? $"ORBIT   /   {game.Warp}×" : "LANDED   /   BASALT SHELF";
                Text(x+21,h-143,state,15,amber);
                if (game.InOrbit)
                {
                    var (low,high) = game.Path.Apsides();
                    Text(x+178,h-143,$"{game.Path.Altitude/1000:0.0} km      {game.Path.Speed:0.0} m/s      Pe {low/1000:0}     Ap {high/1000:0} km",16,frost);
                }
                else
                {
                    var air=game.weather.Airflow;
                    Text(x+302,h-143,$"Wind {air.Wind.magnitude:0.0} m/s      Drift {air.Velocity.x:0.0} m/s",16,frost);
                }
                Text(x+21,h-105,game.InTransit ? "Automatic guidance engaged" : game.InOrbit ?
                      "W / S   Burn        T   Time warp        R   Land        E   Stand" :
                      "R   Launch to orbit         E   Stand",18,frost);
            }
            else if (!string.IsNullOrEmpty(game.Prompt) && (!game.Quiet || game.HasData && !game.Logged))
                Strip(game.Prompt,h-87,w);
            if (game.Message.Length>0) Strip(game.Message,37,w);
        }
    }
}
