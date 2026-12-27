using System;
using System.Globalization;
using System.Text;

namespace Heliopause
{
    // What may stand in a line of chat, decided in one place. The writer sees it
    // while typing, the host uses it before anybody reads the line, and the reader
    // uses it again. Cleaning something clean changes nothing.
    internal static class ChatText
    {
        // About four rows. The bytes hold 240 Chinese letters.
        internal const int Letters=240, Bytes=720;
        // Two marks above one letter write every living language. A pile covers other rows.
        const int Marks=2;
        [Flags] internal enum Note { None, Symbols=1, Cut=2 }

        internal const int Nearby=0, Ship=1, Party=2, Global=3, Channels=4;
        // Has its number on the wire and is refused until there is a place to write one.
        internal const int Direct=4;
        internal static readonly string[] Names={"Nearby","Ship","Party","Global"};

        static UnicodeCategory Kind(int v) => v<0x10000 ? CharUnicodeInfo.GetUnicodeCategory((char)v) :
            CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(v),0);
        static bool Joiner(int v) => v is 0x200c or 0x200d;

        internal static bool Allowed(int v)
        {
            if(v is >=0x20 and <=0x7e) return true;
            // Letters without a shape, and punctuation that is drawn as a picture.
            if(v is 0x115f or 0x1160 or 0x3164 or 0xffa0 or 0x034f or 0x17b4 or 0x17b5 or 0x180b or 0x180c or 0x180d or 0x180f or
                0x203c or 0x2049 or 0x2139 or 0x3030 or 0x303d or >=0xfe00 and <=0xfe0f or >=0xe0100 and <=0xe01ef) return false;
            if(v is 0xac or 0xb0 or 0xb1 or 0xb2 or 0xb3 or 0xb9 or 0xbc or 0xbd or 0xbe or 0xd7 or 0xf7 or >=0x2200 and <=0x22ff) return true;
            return Kind(v) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or
                UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber or
                UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.ConnectorPunctuation or
                UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or
                UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation or
                UnicodeCategory.OtherPunctuation or UnicodeCategory.CurrencySymbol;
        }

        static int Next(string s,ref int i)
        {
            char c=s[i++];
            if(!char.IsHighSurrogate(c) || i==s.Length || !char.IsLowSurrogate(s[i])) return c;
            return char.ConvertToUtf32(c,s[i++]);
        }

        static void Add(StringBuilder text,int v)
        {
            if(v<0x10000) text.Append((char)v);
            else text.Append(char.ConvertFromUtf32(v));
        }

        static string Pass(string raw,ref Note note)
        {
            var text=new StringBuilder(raw.Length);
            for(int i=0;i<raw.Length;)
            {
                int v=Next(raw,ref i);
                if(Allowed(v) || Joiner(v)) { Add(text,v); continue; }
                var kind=Kind(v);
                // A line is one line. Two characters end one on some systems.
                if(v is '\t' or '\n' or '\r' or 0x85 || kind is UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                {
                    if(v=='\r' && i<raw.Length && raw[i]=='\n') i++;
                    text.Append(' ');
                }
                else if(kind is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.NonSpacingMark)) note|=Note.Symbols;
            }
            string whole=text.ToString();
            if(!whole.IsNormalized()) whole=whole.Normalize();
            text.Clear();
            int marks=0,bytes=0;
            bool letter=false,ground=false;
            for(int i=0;i<whole.Length;)
            {
                int from=i,v=Next(whole,ref i);
                var kind=Kind(v);
                if(Joiner(v))
                {
                    // Persian and Indian scripts need one, right behind a letter.
                    if(!letter) continue;
                    letter=false;
                }
                else if(kind is UnicodeCategory.NonSpacingMark)
                {
                    if(!ground || marks==Marks) continue;
                    marks++;
                    letter=true;
                }
                else
                {
                    letter=char.IsLetter(whole,from) || kind is UnicodeCategory.SpacingCombiningMark;
                    ground=v!=' ';
                    marks=0;
                }
                int size=v<0x80?1:v<0x800?2:v<0x10000?3:4;
                if(text.Length+i-from>Letters || bytes+size>Bytes) { note|=Note.Cut; break; }
                bytes+=size;
                text.Append(whole,from,i-from);
            }
            return text.ToString();
        }

        internal static string Clean(string raw,out Note note)
        {
            note=Note.None;
            if(string.IsNullOrEmpty(raw)) return "";
            // Something large in the clipboard must not cost a frame.
            if(raw.Length>4096) { raw=raw.Substring(0,4096); note=Note.Cut; }
            string text=Pass(raw,ref note);
            // Taking one character out can let its neighbours join into another.
            for(int i=0;i<4;i++)
            {
                string again=Pass(text,ref note);
                if(again==text) break;
                text=again;
            }
            return text;
        }

        // Ready to send: without the spaces around it.
        internal static string Fit(string raw) => Clean(raw,out _).Trim(' ');

        internal static string Say(Note note) =>
            (note&Note.Symbols)!=0 ? "Chat is text only. Emoji and symbols were left out." :
            (note&Note.Cut)!=0 ? $"Cut after {Letters} letters." : "";

        internal const int NoWord=-1, Unknown=-2;
        // "/p", "/party", anything in between, or "/3". End is where the word stops.
        internal static int Word(string text,out int end)
        {
            end=0;
            if(text.Length==0 || text[0]!='/') return NoWord;
            end=text.IndexOf(' ');
            if(end<0) end=text.Length;
            if(end==2 && text[1]>='1' && text[1]<'1'+Channels) return text[1]-'1';
            for(int i=0;i<Channels && end>1;i++)
                if(end-1<=Names[i].Length && string.Compare(Names[i],0,text,1,end-1,StringComparison.OrdinalIgnoreCase)==0) return i;
            return Unknown;
        }
    }

    // So many lines at once, then one for every so many seconds. The writer and
    // the host count with the same numbers, so an honest player hears the reason
    // before anything is sent.
    internal struct ChatPace
    {
        internal const int Close=5, Wide=2;
        internal const double CloseEvery=1.5, WideEvery=5;
        double spent,at;
        readonly double Owed(double now,double every) => Math.Max(0,spent-Math.Max(0,now-at)/every);
        internal readonly double Wait(double now,int burst,double every) => Math.Max(0,(Owed(now,every)+1-burst)*every);
        internal void Take(double now,double every) { spent=Owed(now,every)+1; at=now; }
    }
}
