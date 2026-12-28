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
        // The menu keeps to the newest build, so that its picture stays free.
        bool older;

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
            if(!game.Hands.Down(Act.News) || game.Boarding || game.Writing || GetComponent<Instruments>()?.Capturing==true) return;
            if(!game.AtTitle) Open=!Open;
            else if(!game.TitleSettings && game.Crew?.MenuOpen!=true) older=!older;
        }

        void OnGUI()
        {
            // Only the line in the menu can be pressed. The list itself is drawn and no more.
            bool paint=Event.current.type==EventType.Repaint;
            if(!(paint || game.AtTitle) || !(Open || game.AtTitle && !game.TitleSettings) || game.Crew?.MenuOpen==true) return;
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
            float bottom=Lay(left,40,false)+10;
            const float row=30;
            bool more=game.AtTitle && !game.Boarding && !game.Hands.TitleAsks && builds.Count>1;
            if(paint)
            {
                GUI.color=new Color(Panel.r,Panel.g,Panel.b,Panel.a*seen);
                GUI.DrawTexture(new Rect(left,40,Width,bottom-40+(more ? row : 0)),Texture2D.whiteTexture);
                GUI.color=new Color(1,1,1,seen);
                Lay(left,40,true);
                GUI.color=Color.white;
            }
            if(!more) return;
            var r=new Rect(left,bottom,Width,row);
            game.Hands.Offer(r);
            if(paint)
            {
                bool hover=game.Hands.On(r);
                string words=older ? "Newest build only" : "Older builds";
                if(!game.Hands.OnPad) words=KeyMap.Tell(words+"   /   Y");
                GUI.color=new Color(Water.r,Water.g,Water.b,(hover ? .16f : .05f)*seen);
                GUI.DrawTexture(r,Texture2D.whiteTexture);
                GUI.color=new Color(1,1,1,seen);
                Line(left+14,bottom+4,words,14,hover ? Frost : Water,true);
                GUI.color=Color.white;
            }
            if(game.Hands.Push(r)) older=!older;
        }

        float Lay(float left,float y,bool draw)
        {
            y=Line(left+14,y+9,game.AtTitle?"What is new":game.Hands.Say("What is new   /   Y closes"),15,Water,draw)+3;
            for(int i=0;i<builds.Count && i<(game.AtTitle && !older ? 1 : Shown);i++)
            {
                y=Line(left+14,y+4,"Build "+builds[i].build,14,i==0?Frost:Water,draw);
                foreach(var line in builds[i].lines) y=Line(left+24,y,"·  "+KeyMap.Alt(line),14,Frost,draw);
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
