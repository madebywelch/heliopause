using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // What changed in the last builds, in the words of a player who wants to try it.
    // Changes.txt is the one place it is written. The menu shows it, Y shows it in flight.
    [DisallowMultipleComponent]
    public sealed class WhatsNew : MonoBehaviour
    {
        const int Shown=3;
        const float Width=372;
        static readonly Color Frost=new(.87f,.94f,.97f), Water=new(.49f,.86f,.86f), Panel=new(.021f,.045f,.065f,.84f);
        Expedition game;
        GUIStyle text;
        List<(string build,List<string> lines)> builds;
        internal bool Open { get; private set; }

        public static List<(string build,List<string> lines)> Read(string source)
        {
            var found=new List<(string build,List<string> lines)>();
            foreach(var raw in source.Split('\n',StringSplitOptions.RemoveEmptyEntries))
            {
                string line=raw.Trim();
                if(line.StartsWith("- ",StringComparison.Ordinal)) { if(found.Count>0) found[^1].lines.Add(line[2..]); }
                else if(line.Length>0) found.Add((line,new List<string>()));
            }
            return found;
        }

        public static string Source => Resources.Load<TextAsset>("Changes")?.text ?? "";

        void Awake() => game=GetComponent<Expedition>();

        void Update()
        {
            if(game.Hands.Down(Act.News) && !game.AtTitle && !game.Boarding && !game.Writing && GetComponent<Instruments>()?.Capturing!=true)
                Open=!Open;
        }

        void OnGUI()
        {
            if(Event.current.type!=EventType.Repaint || !(Open || game.AtTitle && !game.TitleSettings) ||
                game.Crew?.MenuOpen==true) return;
            var picture=game.AtTitle ? game.Picture : null;
            float seen=picture ? picture.MenuAlpha*picture.RestAlpha : game.Boarding ? 0 : 1;
            if(seen<=0) return;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(!(scale>0)) return;
            builds??=Read(Source);
            text??=new GUIStyle(GUI.skin.label){ wordWrap=true, alignment=TextAnchor.UpperLeft };
            GUI.depth=-5;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float left=Screen.width/scale-Width-18;
            // Once without drawing, to size the panel to its text.
            float bottom=Lay(left,40,false);
            GUI.color=new Color(Panel.r,Panel.g,Panel.b,Panel.a*seen);
            GUI.DrawTexture(new Rect(left,40,Width,bottom-40+10),Texture2D.whiteTexture);
            GUI.color=new Color(1,1,1,seen);
            Lay(left,40,true);
            GUI.color=Color.white;
        }

        float Lay(float left,float y,bool draw)
        {
            y=Line(left+14,y+9,game.AtTitle?"What is new":game.Hands.Say("What is new   /   Y closes"),15,Water,draw)+3;
            for(int i=0;i<builds.Count && i<Shown;i++)
            {
                y=Line(left+14,y+4,"Build "+builds[i].build,14,i==0?Frost:Water,draw);
                foreach(var line in builds[i].lines) y=Line(left+24,y,"·  "+line,14,Frost,draw);
            }
            return y;
        }

        float Line(float x,float y,string message,int size,Color color,bool draw)
        {
            text.fontSize=size;
            text.normal.textColor=color;
            float width=Width-(x-(Screen.width/GUI.matrix.m00-Width-18))-12, height=text.CalcHeight(new GUIContent(message),width);
            if(draw && Hands.Signed(message)) PadSigns.Write(new Rect(x,y,width,height),message,game.Hands.Sony,color,text);
            else if(draw) GUI.Label(new Rect(x,y,width,height),message,text);
            return y+height;
        }
    }
}
