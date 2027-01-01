using System;
using System.Collections.Generic;

namespace Heliopause
{
    internal enum ChatResult { Said, Fast, Off, Repeat, Unfit }

    // The records of the Chat channel. One walk each checks, writes and reads.
    // Raise the version in CrewSession.Contract when a byte changes.
    internal static class ChatWire
    {
        // Say and Ears go to the host. The rest comes from it, to one reader each.
        internal enum Kind { Say, Ears, Line, Receipt, State, Missed }
        internal const int NameBytes=80, EarsLimit=320, LongestWait=600, Aboard=-1, Farthest=126;
        static readonly CrewWire writer=CrewWire.Writer(ChatText.Bytes+NameBytes+16);

        internal struct Say
        {
            internal int Number,Channel;
            internal string Text;
            internal void Walk(CrewWire w)
            {
                w.Int(ref Number,0,65535);
                w.Int(ref Channel,0,7);
                w.Text(ref Text,ChatText.Bytes);
            }
        }

        // What somebody does not want to read. The host has to know, because it
        // sends nobody a line that they would throw away.
        internal struct Ears
        {
            internal int Hidden;
            internal List<(int pilot,bool block)> Closed;
            internal void Walk(CrewWire w)
            {
                w.Int(ref Hidden,0,(1<<ChatText.Channels)-1);
                Closed??=new();
                int count=Closed.Count;
                w.Int(ref count,0,EarsLimit);
                for(int i=0;i<count && w.Ok;i++)
                {
                    var (pilot,block)=w.Reading?default:Closed[i];
                    w.Int(ref pilot,0,65535);
                    w.Flag(ref block);
                    if(w.Reading) Closed.Add((pilot,block));
                }
            }
        }

        internal struct Line
        {
            internal int Channel,Speaker;
            // Nearby only. Aboard stands for the reader's own deck.
            internal int Metres;
            // Said before this reader came.
            internal bool Earlier;
            internal int Ago;
            // The name comes along, so a line never waits for a roster.
            internal string Name,Text;
            internal void Walk(CrewWire w)
            {
                w.Int(ref Channel,0,ChatText.Channels-1);
                w.Int(ref Speaker,0,65535);
                if(Channel==ChatText.Nearby) w.Int(ref Metres,Aboard,Farthest);
                w.Flag(ref Earlier);
                if(Earlier) w.Int(ref Ago,0,LongestWait);
                w.Text(ref Name,NameBytes);
                w.Text(ref Text,ChatText.Bytes);
            }
        }

        internal struct Receipt
        {
            internal int Number;
            internal ChatResult Result;
            internal int Heard,Wait;
            internal void Walk(CrewWire w)
            {
                int result=(int)Result;
                w.Int(ref Number,0,65535);
                w.Int(ref result,0,(int)ChatResult.Unfit);
                w.Int(ref Heard,0,65535);
                w.Int(ref Wait,0,LongestWait);
                Result=(ChatResult)result;
            }
        }

        internal struct State
        {
            internal bool Global;
            internal int Every;
            internal void Walk(CrewWire w)
            {
                w.Flag(ref Global);
                w.Int(ref Every,0,LongestWait);
            }
        }

        internal struct Missed
        {
            internal int Lines;
            internal void Walk(CrewWire w) => w.Int(ref Lines,1,65535);
        }

        static CrewWire Begin(Kind kind)
        {
            var w=writer.Write();
            int k=(int)kind;
            w.Int(ref k,0,(int)Kind.Missed);
            return w;
        }
        static byte[] End(CrewWire w) => w.Ok ? w.Written.ToArray() : throw new ArgumentException("A chat record is out of range.");
        internal static byte[] Encode(Say r) { var w=Begin(Kind.Say); r.Walk(w); return End(w); }
        internal static byte[] Encode(Ears r) { var w=Begin(Kind.Ears); r.Walk(w); return End(w); }
        internal static byte[] Encode(Line r) { var w=Begin(Kind.Line); r.Walk(w); return End(w); }
        internal static byte[] Encode(Receipt r) { var w=Begin(Kind.Receipt); r.Walk(w); return End(w); }
        internal static byte[] Encode(State r) { var w=Begin(Kind.State); r.Walk(w); return End(w); }
        internal static byte[] Encode(Missed r) { var w=Begin(Kind.Missed); r.Walk(w); return End(w); }

        // False if the bytes name no kind of record.
        internal static bool Open(CrewWire w,byte[] bytes,out Kind kind)
        {
            int k=0;
            w.Read(bytes).Int(ref k,0,(int)Kind.Missed);
            kind=(Kind)k;
            return w.Ok;
        }
    }
}
