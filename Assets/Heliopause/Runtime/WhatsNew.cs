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
        int Pages => Math.Min(Shown,builds?.Count??0);
        readonly List<(int build,int first,int end)> sheets=new();
        int page;
        (int build,int line) anchor;
        float room=-1;
        internal (int build,int first,int end) CurrentPage => sheets.Count==0?default:sheets[page];
        internal bool Latest => page==0;
        internal bool HasNext => page+1<sheets.Count;
        internal void FirstPage()
        {
            page=0;
            anchor=default;
            room=-1;
        }

        internal bool Turn(int direction)
        {
            int target=page+direction;
            if(target<0 || target>=sheets.Count) return false;
            page=target;
            anchor=(CurrentPage.build,CurrentPage.first);
            return true;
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
            if(game.AtTitle) return;
            if(!Latest) FirstPage();
            if(!game.Hands.Down(Act.News) || game.Boarding || game.QuestsOpen || game.Writing || GetComponent<Instruments>()?.Capturing==true) return;
            Open=!Open;
        }

        void Prepare()
        {
            if(builds==null)
            {
                builds=Read(Source);
                if(FlightSettings.Windows)
                    foreach(var (_,lines) in builds)
                        for(int i=0;i<lines.Count;i++) lines[i]=KeyMap.WindowsHint(lines[i]);
            }
            text??=new GUIStyle(GUI.skin.label){ wordWrap=true, alignment=TextAnchor.UpperLeft };
        }

        // Both directions use the same breaks. On resize, follow the first
        // change on the old page into its new place in the list.
        void Paginate(float available)
        {
            if(room==available) return;
            sheets.Clear();
            room=available;
            page=0;
            for(int i=0;i<Pages;i++)
            {
                var lines=builds[i].lines;
                int first=0;
                float y=0;
                for(int j=0;j<lines.Count;j++)
                {
                    float height=Line(0,0,"·   "+lines[j],17,Frost,false,width:510);
                    if(j>first && y+height>room)
                    {
                        sheets.Add((i,first,j));
                        first=j;
                        y=0;
                    }
                    if(i==anchor.build && j==anchor.line) page=sheets.Count;
                    y+=height+10;
                }
                if(first<lines.Count) sheets.Add((i,first,lines.Count));
            }
        }

        internal void TitleChanges(float x,float y,float limit,float alpha)
        {
            if(Event.current.type!=EventType.Repaint) return;
            Prepare();
            GUI.color=new Color(1,1,1,alpha);
            float top=Line(x,y,"What is new",23,Water,false,width:510)+18;
            Paginate(limit-top);
            string build=sheets.Count==0?Instruments.BuildNumber:builds[CurrentPage.build].build;
            string position=sheets.Count>1?$"   ·   Page {page+1} of {sheets.Count}":"";
            Line(x,y,"What is new   ·   Build "+build+position,23,Water,true,width:510);
            if(sheets.Count>0)
            {
                var (index,first,end)=CurrentPage;
                for(int j=first;j<end;j++)
                    top=Line(x,top,"·   "+builds[index].lines[j],17,Frost,true,width:510)+10;
            }
            GUI.color=Color.white;
        }

        void OnGUI()
        {
            if(game.AtTitle || !Open || game.Reading || game.QuestsOpen || game.Boarding || game.Crew?.MenuOpen==true || Event.current.type!=EventType.Repaint) return;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(!(scale>0)) return;
            Prepare();
            GUI.depth=-5;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float left=Screen.width/scale-18-372;
            float bottom=Lay(left,false)+10;
            GUI.color=Panel;
            GUI.DrawTexture(new Rect(left,40,372,bottom-40),Texture2D.whiteTexture);
            GUI.color=Color.white;
            Lay(left,true);
        }

        float Lay(float left,bool draw)
        {
            float y=Line(left+14,49,game.Hands.Say("What is new   /   Y closes"),15,Water,draw)+3;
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
                    float bottom=Line(left+24,top,"·  "+entry.lines[j],14,Frost,draw,limit);
                    if(bottom>limit) return y;
                    if(j==0 && draw) Line(left+14,y+4,heading,14,color,true);
                    y=top=bottom;
                }
            }
            return y;
        }

        float Line(float x,float y,string message,int size,Color color,bool draw,float limit=float.PositiveInfinity,float width=0)
        {
            text.fontSize=size;
            text.normal.textColor=color;
            if(width==0) width=Screen.width/GUI.matrix.m00-18-x-12;
            float height=text.CalcHeight(new GUIContent(message),width);
            if(y+height>limit) return y+height;
            if(draw && Hands.Signed(message)) PadSigns.Write(new Rect(x,y,width,height),message,game.Hands.Sony,color,text);
            else if(draw) GUI.Label(new Rect(x,y,width,height),message,text);
            return y+height;
        }
    }
}
