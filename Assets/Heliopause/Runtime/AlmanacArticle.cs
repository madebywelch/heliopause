using System;
using System.Linq;
using UnityEngine;
using static Heliopause.CabinLight;

namespace Heliopause
{
    internal sealed partial class Almanac
    {
        Picture enlarged;
        float[] anchors;
        bool jumpAfterLayout;
        int? Destination
        {
            get
            {
                if(!reader || !StarMap.CanShow(reader)) return null;
                if(Page.id=="system") return -1;
                if(Page.kind=="World")
                    for(int i=0;i<OceanWorld.WorldCount;i++)
                        if(string.Equals(Page.name,OceanWorld.Name(i),StringComparison.OrdinalIgnoreCase)) return i;
                return null;
            }
        }
        int SectionStart => Destination.HasValue?2:1;
        int ContentsCount => SectionStart+Page.sections.Length;
        int ArticleCount => ContentsCount+Page.Related.Length;
        string ArticleAction => linkFocus>=0 && linkFocus<links.Count ?
            links[linkFocus].photo!=null?"Enlarge":"Read" :
            row>=ContentsCount?"Read":row==1 && Destination.HasValue?"Show on map":"Jump";

        void Choose(int index)
        {
            if(Page==null) { Visit(index); return; }
            if(index>=ContentsCount) { Visit(Page.Related[index-ContentsCount],index); return; }
            row=index;
            linkFocus=-1;
            if(index==1 && Destination is int world)
            {
                Close();
                if(reader.Map.Open) reader.Map.Close();
                reader.Map.OpenChart(reader,world);
            }
            else if(laidOut==Page)
                scroll=index==0?0:Mathf.Min(limit,anchors[index-SectionStart]);
        }

        void ContentsRow(int i)
        {
            var box=Row(i-first);
            bool selected=i==row && linkFocus<0;
            Instruments.KitRow(box,selected,selected);
            int index=i-SectionStart;
            bool map=i==1 && index<0;
            string title=i==0?"Overview":map?"Show on map":Page.sections[index].heading;
            if(index>=0 && Page.sections[index].id=="drawing") title=Page.sections[index].picture!=null?"Illustration":"Notes";
            if(i==0 && Page.ore!=Matter.Air)
                reader.Map.Signs.Draw(new Vector2(box.x+26,box.y+25),28,PlaceKind.Ore,Sounding,Page.name);
            else Text(box.x+12,box.y+13,40,map?"›":i==0?"↑":(index+1).ToString("00"),16,Sounding);
            face.fontSize=17;
            face.wordWrap=true;
            float height=face.CalcHeight(MeasureText(title),358);
            Text(box.x+56,box.y+Mathf.Max(2,(50-height)/2),358,title,height>46?14:17,selected?Cabin:Porcelain,true);
        }

        sealed class Grid
        {
            internal string[][] rows;
            internal bool header;
            internal float height;
        }
        Grid facts;
        Grid[] tables;

        void LayoutTables(Entry e)
        {
            anchors=new float[e.sections.Length+1];
            facts=new Grid { rows=e.facts.Select(f=>new[]{f[0],string.Join(" ",f,1,f.Length-1)}).ToArray() };
            tables=e.sections.Select(SectionTable).ToArray();
        }

        // A ship per column keeps all seven readings aligned within the page.
        static Grid Comparison(string id,string[] columns,string[][] cells)
        {
            var rows=new[]{columns}.Concat(cells).ToArray();
            if(id=="ships")
                rows=Enumerable.Range(0,columns.Length).Select(j=>rows.Select(r=>r[j]).ToArray()).ToArray();
            return new Grid { rows=rows,header=true };
        }

        static Grid SectionTable(Section section)
        {
            var table=section.table;
            if(table?.columns is { Length: >0 } && table.rows is { Length: >0 } &&
                table.rows.All(r=>r?.Length==table.columns.Length))
                return Comparison(section.id,table.columns,table.rows);

            // Earlier format 1 exports only have lines. Preserve labelled
            // values when a missing cell makes a comparison ambiguous.
            if(section.id is not ("compare" or "temperature" or "ships" or "all-ores" or "recipes" or
                "printer" or "suits" or "air" or "dangers") && section.id?.StartsWith("keys-")!=true) return null;
            var lines=section.text.Split('\n');
            if(section.id is "compare" or "temperature" or "ships")
            {
                var cells=lines.Select(line=>line.Split(" · ")).ToArray();
                int n=cells[0].Length;
                if(n>1 && cells.All(r=>r.Length==n))
                {
                    var labels=new string[n];
                    labels[0]="";
                    for(int j=1;j<n;j++)
                    {
                        // World names and hours are single words. Ship
                        // headings may have two words, followed by a figure.
                        string cell=cells[0][j];
                        int split=cell.IndexOf(' ');
                        if(split<1) break;
                        if(section.id=="ships" && cell[..split] is "Dry" or "Main" or "Ore" or "Crew")
                            split=cell.IndexOf(' ',split+1);
                        if(split<1) break;
                        string label=cell[..split];
                        if(cells.All(r=>r[j].StartsWith(label+" ",StringComparison.Ordinal))) labels[j]=label;
                    }
                    if(labels.All(label=>label!=null))
                    {
                        foreach(var r in cells)
                            for(int j=1;j<n;j++) r[j]=r[j][(labels[j].Length+1)..];
                        return Comparison(section.id,labels,cells);
                    }
                }
            }
            string separator=section.id is "all-ores" or "ships" or "compare" or "temperature"?" · ":": ";
            if(lines.All(line=>line.Contains(separator)))
                return new Grid { rows=lines.Select(line=>line.Split(new[]{separator},2,StringSplitOptions.None)).ToArray() };
            if(section.id=="dangers") return new Grid { rows=lines.Select(line=>new[]{line}).ToArray() };
            return null;
        }

        float Table(Grid grid,float y,bool ores=false)
        {
            if(!measuring && (y>ReadingArea.height || y+grid.height<0)) return y+grid.height;
            float top=y;
            for(int i=0;i<grid.rows.Length;i++)
            {
                var cells=grid.rows[i];
                bool heading=grid.header && i==0;
                float label=cells.Length switch { 1=>686,2=>244,>=6=>116,_=>202 };
                float x=0,end=y;
                Fill(new Rect(0,y,686,1),Rule);
                for(int j=0;j<cells.Length;j++)
                {
                    float width=j==0?label:(686-label)/(cells.Length-1);
                    var ink=heading?Sounding:j==0 && cells.Length>1?Rain:Porcelain;
                    bool sign=ores && !heading && j==0 && DepositSigns.Column(PlaceKind.Ore,cells[j])>=Landmark.Kinds;
                    if(sign) reader.Map.Signs.Draw(new Vector2(x+14,y+17),21,PlaceKind.Ore,ink,cells[j]);
                    float inset=sign?24:0;
                    end=Mathf.Max(end,LinkedText(x+6+inset,y+7,width-12-inset,sign?DepositSigns.Label(cells[j]):cells[j],16,ink,true));
                    x+=width;
                }
                y=end+7;
            }
            grid.height=y-top;
            return y;
        }
    }
}
