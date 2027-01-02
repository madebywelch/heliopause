using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Heliopause.CabinLight;
using Step=Heliopause.Instruments.MenuStep;

namespace Heliopause
{
    internal sealed partial class Almanac
    {
        sealed class Shelf
        {
            internal string Name;
            internal Entry[] Books;
            internal Picture Cover;
        }

        readonly List<Shelf> shelves=new();
        Shelf shelf;
        Entry context,lastRead,gettingStarted;
        bool searching;
        bool Browsing => Page==null && !Talking && !searching && !keys && query.Length==0 && Answer==null && !Waiting;
        readonly List<(Entry book,string caption)> highlights=new();
        int BrowseCount => shelf?.Books.Length ?? highlights.Count+shelves.Count;

        void Catalogue()
        {
            void Add(string title,string cover,params string[] kinds)
            {
                var books=entries.Where(e=>kinds.Contains(e.kind)).OrderBy(e=>e.name).ToArray();
                if(books.Length==0) return;
                shelves.Add(new Shelf {Name=title,Books=books,Cover=Named(cover)?.hero??books[0].hero});
            }
            Add("Planets","Vesper","World","System");
            Add("Ships","Swift","Ship","Vehicle");
            Add("Animals","Pocketbill","Animal");
            Add("Plants","Plants of Lumen","Plant");
            Add("Machines","Furnace","Machine","Robot");
            Add("Materials","Ores","Material");
            Add("Tools","Multi-tool","Tool");
            Add("Guides","First home","Guide","Home");
            gettingStarted=entries.FirstOrDefault(e=>e.id=="getting-started");
            Highlights();
            foreach(var tile in highlights) Texture(tile.book.hero);
        }

        void Highlights()
        {
            highlights.Clear();
            void Add(Entry e,string caption)
            {
                if(e!=null && highlights.Count<3 && !highlights.Any(t=>t.book==e)) highlights.Add((e,caption));
            }
            Add(context,"In focus");
            Add(gettingStarted??Named("First flight"),"First steps");
            Add(lastRead,"Last read");
            Add(Named("First home"),"First steps");
            Add(Named("Furnace"),"First steps");
        }

        sealed class Place
        {
            internal Entry Page;
            internal Shelf Shelf;
            internal int Row,First,Link;
            internal float Scroll;
            internal Search Search;
            internal string Name => Page?.name??Shelf?.Name??(Search?.Talk!=null?"Ask":Search!=null?"Search":"Home");
        }
        readonly List<Place> history=new();
        readonly Stack<Place> forward=new();
        int trailOffset;
        static readonly Rect Ahead=new(380,678,174,42);
        Place Current() => new Place { Page=Page,Shelf=shelf,Row=row,Link=linkFocus,First=first,Scroll=scroll,
            Search=Page==null && !Browsing ? new Search { Query=query,Answer=Answer,
                Results=results.ToArray(),Sections=sectionHits,Talk=talk } : null };

        void Depart()
        {
            history.Add(Current());
            forward.Clear();
            trailOffset=0;
            linkFocus=-1;
            jumpAfterLayout=false;
            Page=null;
            shelf=null;
            searching=false;
            Filter("");
        }

        void Restore(Place place)
        {
            StopAsk();
            trailOffset=0;
            keys=false;
            linkFocus=place.Link;
            jumpAfterLayout=false;
            Page=place.Page;
            shelf=place.Shelf;
            searching=place.Search!=null;
            query=place.Search?.Query??"";
            Answer=place.Search?.Answer;
            talk=place.Search?.Talk;
            sectionHits=place.Search?.Sections;
            results.Clear();
            if(searching) results.AddRange(place.Search.Results);
            else results.AddRange(entries);
            (row,first,scroll)=(place.Row,place.First,place.Scroll);
            if(Page!=null) lastRead=Page;
            else if(Browsing && shelf==null) Highlights();
        }

        internal void Back()
        {
            if(history.Count==0) { Close(); return; }
            Jump(history.Count-1);
        }

        void Jump(int index)
        {
            forward.Push(Current());
            for(int i=history.Count-1;i>index;i--) forward.Push(history[i]);
            Restore(history[index]);
            history.RemoveRange(index,history.Count-index);
        }

        readonly List<(Rect box,int index)> crumbs=new();
        void Trail(float x)
        {
            crumbs.Clear();
            int slots=(int)((1214-x)/176);
            int end=history.Count-trailOffset;
            int begin=Math.Max(1,end-slots+2);
            void Crumb(string name,int index)
            {
                bool current=index==history.Count;
                var box=new Rect(x,94,158,34);
                bool over=!current && box.Contains(Event.current.mousePosition);
                if(!current)
                {
                    crumbs.Add((box,index));
                    Instruments.KitRow(box,false,over);
                }
                int size=17;
                face.fontSize=size;
                while(size>12 && face.CalcSize(MeasureText(name)).x>146) face.fontSize=--size;
                Text(x+7,box.y+(32-size)/2,146,name,size,current?Porcelain:Sounding);
                if(!current) Text(x+162,99,14,"›",18,Rain);
                x+=176;
            }
            if(history.Count>0) Crumb(history[0].Name,0);
            if(begin>1 || trailOffset>0)
            {
                begin=Math.Max(1,end-slots+3);
                Crumb(begin>1?"Earlier…":"Latest…",-1);
            }
            for(int i=begin;i<end;i++) Crumb(history[i].Name,i);
            Crumb(Page?.name??shelf?.Name??(Browsing?"Home":"Search"),history.Count);
        }

        bool JourneyInput(Hands k,Step step,Vector2 point,bool click)
        {
            if(keys) return false;
            if(click)
                foreach(var c in crumbs)
                    if(c.box.Contains(point))
                    {
                        if(c.index<0) trailOffset=trailOffset+1>history.Count-(crumbs.Count-1)?0:trailOffset+1;
                        else if(c.index<history.Count) Jump(c.index);
                        return true;
                    }
            if(forward.Count>0 && (click && Ahead.Contains(point) || step==Step.LastPage))
            {
                history.Add(Current());
                Restore(forward.Pop());
                return true;
            }
            if(!Browsing) return false;
            int n=highlights.Count;
            int delta=step==Step.Down?1:step==Step.Up?-1:0;
            if(k.Wheel!=0) delta=k.Wheel>0?-1:1;
            if(step==Step.More) row++;
            else if(step==Step.Less) row--;
            else if(delta!=0)
            {
                if(shelf!=null)
                {
                    if(delta>0?row/4<(BrowseCount-1)/4:row>=4) row+=4*delta;
                }
                else if(row<n) { if(delta>0) row+=n; }
                else if(row<n+4 && delta<0) row=Math.Min(n-1,row-n);
                else if(delta<0 || row<n+4) row+=4*delta;
            }
            row=Mathf.Clamp(row,0,BrowseCount-1);
            if(shelf!=null) first=4*Mathf.Clamp(first/4,Math.Max(0,row/4-2),row/4);
            bool open=step==Step.Use;
            if(!k.OnPad && (click || k.Point!=lastPointer))
                for(int i=first;i<Math.Min(first+12,BrowseCount);i++)
                    if(Tile(i).Contains(point)) { row=i; open=click; break; }
            lastPointer=k.Point;
            if(open && BrowseCount>0)
            {
                if(shelf!=null) Visit(shelf.Books[row],row);
                else if(row<n) Visit(highlights[row].book,row);
                else
                {
                    var next=shelves[row-n];
                    Depart();
                    shelf=next;
                }
            }
            return true;
        }

        Rect Tile(int i)
        {
            if(shelf!=null)
            {
                int j=i-first;
                return new Rect(26+j%4*300,140+j/4*170,288,158);
            }
            int n=highlights.Count;
            if(i<n) return new Rect(26+i*(1200/n),142,1200/n-12,126);
            i-=n;
            return new Rect(26+i%4*300,318+i/4*166,288,154);
        }

        void Card(Rect box,Picture cover,string name,string caption,bool selected,float height)
        {
            Instruments.KitRow(box,selected,selected);
            var image=new Rect(box.x+9,box.y+7,box.width-16,box.height-48);
            Fill(image,Recess);
            Photo(cover,image,height);
            face.fontSize=15;
            float w=face.CalcSize(MeasureText(caption)).x;
            float space=box.width-w-34;
            int size=19;
            face.fontSize=size;
            while(size>13 && face.CalcSize(MeasureText(name)).x>space) face.fontSize=--size;
            Text(box.x+14,box.yMax-32,space,name,size,selected?Cabin:Porcelain);
            Text(box.xMax-w-12,box.yMax-29,w+2,caption,15,Sounding);
        }

        void Browse()
        {
            if(shelf==null) Text(26,280,500,"Browse by kind",21,Porcelain);
            for(int i=first;i<Math.Min(first+12,BrowseCount);i++)
            {
                var box=Tile(i);
                if(shelf!=null)
                {
                    var e=shelf.Books[i];
                    Card(box,e.hero??shelf.Cover,e.name,e.Label,i==row,Height);
                }
                else if(i<highlights.Count)
                {
                    var t=highlights[i];
                    Card(box,t.book.hero??t.book.Related?.FirstOrDefault()?.hero,t.book.name,t.caption,i==row,Height);
                }
                else
                {
                    var group=shelves[i-highlights.Count];
                    Card(box,group.Cover,group.Name,group.Books.Length.ToString(),i==row,Height);
                }
            }
            if(shelf!=null && BrowseCount>12)
            {
                float thumb=498*12f/BrowseCount;
                Fill(new Rect(1219,140,4,498),Rule);
                Fill(new Rect(1219,140+(498-thumb)*first/(((BrowseCount+3)/4-3)*4),4,thumb),Sounding);
            }
        }
    }
}
