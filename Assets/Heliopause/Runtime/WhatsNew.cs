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
        static readonly Color Frost=CabinLight.Porcelain, Water=CabinLight.Sounding, Panel=CabinLight.Overlay;
        Expedition game;
        GUIStyle text;
        List<(string build,List<string> lines)> builds;
        internal bool Open { get; private set; }
        int page,startLine,nextLine;
        int Pages => Math.Min(Shown,builds?.Count??0);
        internal bool Latest => page==0 && startLine==0;

        string ActionLabel()
        {
            if(nextLine>0) return "More changes";
            if(page+1<Pages) return "Older build";
            return Pages>1 ? "Latest build" : "First page";
        }

        void Next()
        {
            startLine=nextLine;
            if(startLine==0) page=page+1<Pages?page+1:0;
        }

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
            if(!game.AtTitle && !Latest) page=startLine=nextLine=0;
            if(!game.Hands.Down(Act.News) || game.Boarding || game.QuestsOpen || game.Writing || GetComponent<Instruments>()?.Capturing==true) return;
            if(!game.AtTitle) Open=!Open;
            else if(!game.TitleSettings && game.Crew?.MenuOpen!=true && !game.Hands.TitleAsks) Next();
        }

        void OnGUI()
        {
            if(game.Reading || game.QuestsOpen) return;
            // Only the line in the menu can be pressed. The list itself is drawn and no more.
            bool paint=Event.current.type==EventType.Repaint;
            if(game.Crew?.MenuOpen==true || (game.AtTitle ? game.TitleSettings : !Open || !paint)) return;
            var picture=game.AtTitle ? game.Picture : null;
            float seen=picture ? picture.MenuAlpha*picture.RestAlpha : game.Boarding ? 0 : 1;
            if(seen<=0) return;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(!(scale>0)) return;
            builds??=Read(Source);
            text??=new GUIStyle(GUI.skin.label){ wordWrap=true, alignment=TextAnchor.UpperLeft };
            GUI.depth=-5;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float right=Screen.width/scale-18;
            if(paint)
            {
                float width=game.AtTitle ? 480 : 372, left=right-width;
                float bottom=Lay(left,false)+10;
                GUI.color=CabinLight.Alpha(Panel,Panel.a*seen);
                GUI.DrawTexture(new Rect(left,40,width,bottom-40),Texture2D.whiteTexture);
                GUI.color=new Color(1,1,1,seen);
                Lay(left,true);
                GUI.color=Color.white;
            }
            if(!game.AtTitle || game.Boarding || game.Hands.TitleAsks) return;
            if(Pages<2 && Latest && nextLine==0) return;
            // A remapped shortcut can take the width of "Right Option".
            float button=KeyMap.Changed?228:156;
            var r=new Rect(right-button,40,button,36);
            game.Hands.Offer(r,name:"What is new");
            if(paint)
            {
                bool hover=game.Hands.On(r);
                string words=ActionLabel();
                if(!game.Hands.OnPad) words=KeyMap.Tell(words+"   /   Y");
                GUI.color=CabinLight.Alpha(CabinLight.Cabin,(hover ? .12f : .05f)*seen);
                GUI.DrawTexture(r,Texture2D.whiteTexture);
                GUI.color=new Color(1,1,1,seen);
                Line(r.x+14,r.y+7,words,14,hover ? Frost : Water,true);
                GUI.color=Color.white;
            }
            if(game.Hands.Push(r)) Next();
        }

        float Lay(float left,bool draw)
        {
            float y;
            if(game.AtTitle)
            {
                y=Line(left+14,49,"What is new",15,Water,draw)+8;
                if(Pages==0) return y;
                var entry=builds[page];
                Line(left+134,49,"Build "+entry.build,14,Frost,draw);
                // Keep even the longest notes above the ship at the title's 400-unit horizon.
                // Break only between changes. The button stays still as the body shrinks.
                if(!draw) nextLine=0;
                int end=nextLine>0?nextLine:entry.lines.Count;
                for(int j=startLine;j<end;j++)
                {
                    float bottom=Line(left+36,y,KeyMap.Alt(entry.lines[j]),14,Frost,draw);
                    if(!draw && bottom>360 && j>startLine) { nextLine=j; break; }
                    if(draw) GUI.Label(new Rect(left+24,y,12,bottom-y),"·",text);
                    y=bottom;
                }
                return y;
            }
            y=Line(left+14,49,game.Hands.Say("What is new   /   Y closes"),15,Water,draw)+3;
            float limit=Screen.height/GUI.matrix.m11-40-10;
            for(int i=0;i<Pages;i++)
            {
                // Keep the build heading with its first complete change.
                var entry=builds[i];
                if(entry.lines.Count==0) continue;
                string heading="Build "+entry.build;
                Color color=i==0?Frost:Water;
                float top=Line(left+14,y+4,heading,14,color,false);
                for(int j=0;j<entry.lines.Count;j++)
                {
                    float bottom=Line(left+24,top,"·  "+KeyMap.Alt(entry.lines[j]),14,Frost,draw,limit);
                    if(bottom>limit) return y;
                    if(j==0 && draw) Line(left+14,y+4,heading,14,color,true);
                    y=top=bottom;
                }
            }
            return y;
        }

        float Line(float x,float y,string message,int size,Color color,bool draw,float limit=float.PositiveInfinity)
        {
            text.fontSize=size;
            text.normal.textColor=color;
            float width=Screen.width/GUI.matrix.m00-18-x-12, height=text.CalcHeight(new GUIContent(message),width);
            if(y+height>limit) return y+height;
            if(draw && Hands.Signed(message)) PadSigns.Write(new Rect(x,y,width,height),message,game.Hands.Sony,color,text);
            else if(draw) GUI.Label(new Rect(x,y,width,height),message,text);
            return y+height;
        }
    }
}
