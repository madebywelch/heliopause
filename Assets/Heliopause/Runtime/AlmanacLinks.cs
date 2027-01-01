using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using static Heliopause.CabinLight;
using Step=Heliopause.Instruments.MenuStep;

namespace Heliopause
{
    internal sealed partial class Almanac
    {
        static readonly Rect ReadingArea=new(500,148,686,488);
        readonly List<(Rect box,Entry target,bool card,Picture photo)> links=new();
        int linkFocus=-1;
        Entry laidOut;
        int legendRevision;
        readonly Dictionary<string,string> printedKeys=new();
        bool measuring;
        Regex names;

        void BeginLinks(Entry e)
        {
            measuring=laidOut!=e || legendRevision!=KeyMap.LegendRevision;
            if(!measuring) return;
            laidOut=e;
            legendRevision=KeyMap.LegendRevision;
            printedKeys.Clear();
            links.Clear();
        }

        // Build the name index with the catalogue, before the first article opens.
        void PrepareLinks()
        {
            names=new Regex(@"\b(?:"+string.Join("|",entries.OrderByDescending(t=>t.name.Length)
                .Select(t=>Regex.Escape(t.name)))+@")\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }

        // Use the same font, line wrapping and cursor positions as the label.
        // Store rectangles in document coordinates so scrolling needs no new layout.
        float LinkedText(float x,float y,float width,string text,int size,Color color,bool wrap)
        {
            if(!string.IsNullOrEmpty(text))
            {
                if(!printedKeys.TryGetValue(text,out var shown)) printedKeys[text]=shown=KeyMap.Guide(text);
                text=shown;
            }
            float end=Text(x,y,width,text,size,color,wrap);
            if(!measuring || string.IsNullOrEmpty(text)) return end;
            var content=new GUIContent(text);
            var rect=new Rect(x,y+scroll,width,end-y);
            foreach(Match match in names.Matches(text))
            {
                var target=Named(match.Value);
                if(target==null || target==Page) continue;
                var start=face.GetCursorPixelPosition(rect,content,match.Index);
                int last=match.Index+match.Length;
                var finish=face.GetCursorPixelPosition(rect,content,last);
                if(finish.y>start.y+1)
                {
                    // A name may cross a soft line break.
                    int split=last-1;
                    while(split>match.Index && face.GetCursorPixelPosition(rect,content,split).y>start.y+1) split--;
                    float w=face.CalcSize(MeasureText(text.Substring(match.Index,split-match.Index+1).TrimEnd())).x;
                    links.Add((new Rect(start.x,start.y,w,face.lineHeight),target,false,null));
                    start=face.GetCursorPixelPosition(rect,content,split+1);
                }
                if(finish.x>start.x) links.Add((new Rect(start.x,start.y,finish.x-start.x,face.lineHeight),target,false,null));
            }
            return end;
        }

        void RelatedCards(Entry e,ref float y)
        {
            if(e.Related.Length==0) return;
            y=Text(0,y+20,686,"Related entries",21,Porcelain)+10;
            for(int i=0;i<e.Related.Length;i++)
            {
                var target=e.Related[i];
                var box=new Rect(i%2*348,y+i/2*154,338,144);
                if(measuring) links.Add((new Rect(box.x,box.y+scroll,box.width,box.height),target,true,null));
                if(box.yMax>0 && box.y<ReadingArea.height)
                    Card(box,target.hero,target.name,target.Label,linkFocus>=0 && linkFocus<links.Count &&
                        links[linkFocus].card && links[linkFocus].target==target,ReadingArea.height);
            }
            y+=(e.Related.Length+1)/2*154;
        }

        void DrawLinks()
        {
            for(int i=0;i<links.Count;i++)
            {
                var (box,_,card,photo)=links[i];
                if(card) continue;
                box.y-=scroll;
                if(box.yMax<0 || box.y>ReadingArea.height) continue;
                bool focus=i==linkFocus || box.Contains(Event.current.mousePosition);
                if(photo!=null)
                {
                    var badge=new Rect(box.xMax-118,box.yMax-48,106,36);
                    var ink=Instruments.KitButtonFace(badge,focus,false);
                    Text(badge.x+23,badge.y+7,86,"Enlarge",16,ink);
                    continue;
                }
                if(focus) Fill(box,Alpha(Cabin,.18f));
                Fill(new Rect(box.x,box.yMax-1,box.width,focus?2:1),focus?Cabin:Sounding);
            }
        }

        void OpenLink()
        {
            var link=links[linkFocus];
            if(link.photo!=null) enlarged=link.photo;
            else Visit(link.target,row);
        }

        bool ArticleInput(Hands k,Step step,Vector2 point,bool click)
        {
            if(laidOut!=Page) return false;
            if(!k.OnPad && (click || lastPointer!=k.Point) && ReadingArea.Contains(point))
            {
                var local=point-ReadingArea.position+Vector2.up*scroll;
                for(int i=0;i<links.Count;i++)
                    if(links[i].box.Contains(local))
                    {
                        linkFocus=i;
                        if(click) { OpenLink(); return true; }
                        break;
                    }
            }
            int n=ArticleCount;
            int count=n+links.Count;
            if(count==0) return false;
            if(step is Step.More or Step.Less)
            {
                int index=linkFocus<0?row:n+linkFocus;
                index=(index+(step==Step.More?1:-1)+count)%count;
                if(index<n) { row=index; linkFocus=-1; }
                else
                {
                    linkFocus=index-n;
                    var box=links[linkFocus].box;
                    if(box.y<scroll || box.yMax>scroll+ReadingArea.height)
                        scroll=Mathf.Clamp(box.center.y-ReadingArea.height/2,0,limit);
                }
                return true;
            }
            if(step==Step.Use && linkFocus>=0 && linkFocus<links.Count)
            {
                OpenLink();
                return true;
            }
            return false;
        }
    }
}
