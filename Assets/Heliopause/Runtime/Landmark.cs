using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    // What a place is. The kind picks its sign and colour on every display.
    // The order is saved and sent, so only ever add to the end.
    public enum PlaceKind : byte { Flag, Home, Camp, Ship, Ore, Water, Danger, View }

    // A named point on a planet. It stays in planet-fixed radians, private to
    // its owner until shared. Sharing lasts one session and is never saved.
    internal struct Landmark
    {
        internal const int NameLimit=24, Kinds=8;
        public double Latitude,Longitude;
        public string Name;
        public PlaceKind Kind;
        public bool Shared;

        internal static bool ValidKind(int kind) => (uint)kind<Kinds;

        // Others will read these names, so letters, digits and plain
        // punctuation only. That leaves out line breaks, markup, emoji,
        // characters that reverse the text and the four blank Hangul letters.
        internal static bool Allowed(char c)
        {
            if(c is ' ' or '-' or '\'' or '.' or ',' or '&' or '#' or '(' or ')' or '+' or '/' or '!' or '?' or ':') return true;
            if(c is '\u115f' or '\u1160' or '\u3164' or '\uffa0') return false;
            return char.GetUnicodeCategory(c) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or
                UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or
                UnicodeCategory.DecimalDigitNumber or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
        }

        static bool Mark(char c) =>
            char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

        // The one form of a name that is stored, sent and shown. Empty when
        // nothing readable is left. Cleaning twice changes nothing.
        internal static string Clean(string raw)
        {
            if(string.IsNullOrEmpty(raw)) return "";
            var text=new StringBuilder();
            for(int i=0;i<raw.Length && i<8*NameLimit;i++)
                if(char.IsWhiteSpace(raw[i])) text.Append(' ');
                else if(Allowed(raw[i])) text.Append(raw[i]);
            string composed=text.ToString().Normalize(NormalizationForm.FormC);
            text.Clear();
            int stacked=0;
            bool readable=false;
            foreach(char c in composed)
            {
                if(text.Length==NameLimit) break;
                // Some scripts need two marks on a letter. A pile of them
                // would cover the lines above and below.
                stacked=Mark(c)?stacked+1:0;
                if(stacked>2 || (c==' ' || stacked>0) && (text.Length==0 || text[^1]==' ')) continue;
                readable|=char.IsLetterOrDigit(c);
                text.Append(c);
            }
            return readable?text.ToString().TrimEnd():"";
        }

        internal static bool ValidName(string name) => name?.Length is >0 and <=NameLimit && Clean(name)==name;

        internal static Color Tint(PlaceKind kind) => kind switch
        {
            PlaceKind.Home=>new(.60f,1,.62f),
            PlaceKind.Camp=>new(.95f,.84f,.62f),
            PlaceKind.Ship=>new(.48f,1,.88f),
            PlaceKind.Ore=>new(.83f,.72f,1),
            PlaceKind.Water=>new(.50f,.76f,1),
            PlaceKind.Danger=>new(1,.47f,.38f),
            PlaceKind.View=>new(.88f,.94f,.96f),
            _=>new(.41f,.92f,.91f)
        };

        // Each sign is a few strokes in a square from -1 to 1. The map, the
        // visor and the ship's glass panels all draw the same strokes.
        internal static Vector2[][] Sign(PlaceKind kind) => strokes[(int)kind];
        // In the order of PlaceKind.
        static readonly Vector2[][][] strokes=
        {
            new[]{new Vector2[]{new(-.52f,-.95f),new(-.52f,.92f),new(.72f,.5f),new(-.52f,.05f)}},
            new[]{new Vector2[]{new(-.95f,-.02f),new(0,.88f),new(.95f,-.02f)},
                new Vector2[]{new(-.62f,.25f),new(-.62f,-.85f),new(.62f,-.85f),new(.62f,.25f)}},
            new[]{new Vector2[]{new(-.95f,-.78f),new(0,.85f),new(.95f,-.78f),new(-.95f,-.78f)},
                new Vector2[]{new(-.32f,-.78f),new(0,-.12f),new(.32f,-.78f)}},
            new[]{new Vector2[]{new(0,.95f),new(.82f,-.82f),new(0,-.38f),new(-.82f,-.82f),new(0,.95f)}},
            new[]{new Vector2[]{new(-.5f,.75f),new(.5f,.75f),new(.95f,.18f),new(0,-.9f),new(-.95f,.18f),new(-.5f,.75f)},
                new Vector2[]{new(-.95f,.18f),new(.95f,.18f)}},
            new[]{new Vector2[]{new(0,.95f),new(.6f,-.12f),new(.46f,-.66f),new(0,-.9f),new(-.46f,-.66f),new(-.6f,-.12f),new(0,.95f)}},
            new[]{new Vector2[]{new(-.95f,-.8f),new(0,.9f),new(.95f,-.8f),new(-.95f,-.8f)},
                new Vector2[]{new(0,.32f),new(0,-.2f)},new Vector2[]{new(0,-.5f),new(0,-.51f)}},
            new[]{new Vector2[]{new(-.98f,-.7f),new(-.36f,.62f),new(.06f,-.12f),new(.36f,.36f),new(.98f,-.7f),new(-.98f,-.7f)}}
        };
    }

    // The signs as one small sheet for IMGUI: the strokes above, and under
    // them a dark outline that keeps a sign readable against bright sky.
    internal sealed class PlaceSigns : IDisposable
    {
        const int Cell=48;
        Texture2D sheet;

        void Build()
        {
            sheet=new Texture2D(Cell*Landmark.Kinds,Cell*2,TextureFormat.RGBA32,true)
                { name="Place signs",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear };
            var pixels=new Color32[sheet.width*sheet.height];
            for(int kind=0;kind<Landmark.Kinds;kind++)
            {
                var strokes=Landmark.Sign((PlaceKind)kind);
                for(int y=0;y<Cell;y++)
                for(int x=0;x<Cell;x++)
                {
                    var p=(new Vector2(x+.5f,y+.5f)/Cell*2-Vector2.one)*1.36f;
                    float near=9;
                    foreach(var stroke in strokes)
                        for(int i=1;i<stroke.Length;i++)
                        {
                            var along=stroke[i]-stroke[i-1];
                            float t=Mathf.Clamp01(Vector2.Dot(p-stroke[i-1],along)/along.sqrMagnitude);
                            near=Mathf.Min(near,(p-stroke[i-1]-along*t).magnitude);
                        }
                    byte Cover(float half) => (byte)(255*Mathf.Clamp01((half-near)*9+.5f));
                    pixels[(Cell+y)*sheet.width+kind*Cell+x]=new Color32(255,255,255,Cover(.15f));
                    pixels[y*sheet.width+kind*Cell+x]=new Color32(255,255,255,Cover(.33f));
                }
            }
            sheet.SetPixels32(pixels);
            sheet.Apply(true,true);
        }

        internal void Draw(Vector2 center,float size,PlaceKind kind,Color tint)
        {
            if(!sheet) Build();
            var box=new Rect(center.x-size*.5f,center.y-size*.5f,size,size);
            float u=(int)kind/(float)Landmark.Kinds;
            var old=GUI.color;
            GUI.color=CabinLight.Alpha(CabinLight.Recess,.8f*tint.a);
            GUI.DrawTextureWithTexCoords(box,sheet,new Rect(u,0,1f/Landmark.Kinds,.5f));
            GUI.color=tint;
            GUI.DrawTextureWithTexCoords(box,sheet,new Rect(u,.5f,1f/Landmark.Kinds,.5f));
            GUI.color=old;
        }

        public void Dispose()
        {
            if(sheet) UnityEngine.Object.Destroy(sheet);
            sheet=null;
        }
    }
}
