using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The text being written and where it will go. No drawing and no network.
    // Every channel has its own draft. The usual reason to press Tab is a line
    // typed in the wrong channel, so Tab carries the text along, and no draft
    // ever replaces another.
    internal sealed class ChatComposer
    {
        internal enum View { Closed, Typing, Full }
        // What a key asks of the panel. Text: it belongs to the text field.
        internal enum Press { Text, Used, Send, SendAndStay, Close, Older, Newer }

        const int Remembered=20;
        internal View Shown { get; private set; }
        internal bool Open => Shown!=View.Closed;
        internal int Channel { get; private set; }
        internal string Text { get; private set; }="";
        // Where the text goes once the slash word is taken away.
        internal int Aim { get; private set; }
        internal string Note { get; private set; }="";
        // Set when the text was changed from here. The panel then moves the caret.
        internal int Caret=-1;
        // Enter counts again once the key that opened or sent was let go, and
        // never while an input method is putting a word together.
        internal bool Armed;
        internal bool Composing;
        internal readonly int[] Unread=new int[ChatText.Channels];

        readonly string[] drafts={"","","",""};
        readonly List<string> own=new();
        ChatPace near,wide;
        // Keep the previous line until the host accepts its successor. Silence
        // leaves a send uncertain. Pacing bounds this list to a minute of sends.
        const double RepeatFor=60;
        readonly List<(string text,double at,int number)> recentWide=new();
        // Text taken along by Tab. Held: it is the text on screen.
        string carried;
        int home;
        bool held;
        int back;
        string present="";
        // Why a line came back. Nobody may be looking when it does.
        string late="";

        internal string Draft(int channel) => channel==Channel?Text:drafts[channel];

        internal void Begin(int channel)
        {
            if(Shown==View.Closed) { Shown=View.Typing; Armed=false; Composing=false; }
            Go(channel);
            Note=late;
            late="";
            Caret=Text.Length;
            Unread[Channel]=0;
        }

        internal void Close()
        {
            Leave();
            Settle();
            Shown=View.Closed;
            Note="";
            Composing=false;
        }

        internal void Expand(bool full) { if(Open) Shown=full?View.Full:View.Typing; }

        // Typing, sending or closing decides where carried text belongs: to the
        // tab it is seen on, or back to the one it came from.
        void Settle()
        {
            if(carried!=null && !held) drafts[home]=carried;
            carried=null;
            held=false;
        }

        void Put(string text)
        {
            Text=text;
            Caret=text.Length;
            Aim=Channel;
        }

        internal void Go(int channel)
        {
            Note="";
            Leave();
            if(channel==Channel) { Aim=channel; return; }
            bool take=carried==null && Text.Length!=0;
            if(take) { carried=Text; home=Channel; }
            drafts[Channel]=take || held?"":Text;
            Channel=channel;
            held=carried!=null && drafts[channel].Length==0;
            Put(held?carried:drafts[channel]);
            Unread[channel]=0;
        }

        // The text field gave back something else than it was given.
        internal void Typed(string raw,int caret)
        {
            Settle();
            Leave();
            string text=ChatText.Clean(raw,out var note);
            Note=ChatText.Say(note);
            late="";
            if(text!=raw) Caret=ChatText.Clean(raw.Substring(0,Math.Clamp(caret,0,raw.Length)),out _).Length;
            Text=text;
            int word=ChatText.Word(text,out int end);
            Aim=word>=0?word:Channel;
            if(word>=0 && end<text.Length) Switch(word,text.Substring(end+1));
        }

        // A slash word starts a new line. A draft already waiting there moves to
        // the lines that Up brings back, or the two would run together.
        void Switch(int channel,string rest)
        {
            drafts[Channel]="";
            string waiting=drafts[channel];
            drafts[channel]="";
            Channel=Aim=channel;
            Unread[channel]=0;
            if(waiting.Length!=0) { Remember(waiting); Note=$"Your earlier text for {ChatText.Names[channel]} is under Up."; }
            Text=rest;
            Caret=0;
        }

        void Remember(string text)
        {
            own.Remove(text);
            own.Add(text);
            if(own.Count>Remembered) own.RemoveAt(0);
        }

        // Going on with a line that Up brought back. What was being written
        // before is the next one that Up brings.
        void Leave()
        {
            if(back>0 && present.Length!=0) Remember(present);
            back=0;
        }

        void Recall(int step)
        {
            int next=Math.Clamp(back+step,0,own.Count);
            if(next==back) return;
            Settle();
            if(back==0) present=Text;
            back=next;
            Put(back==0?present:own[own.Count-back]);
        }

        internal Press Key(KeyCode key,char letter,bool shift,bool command,bool firstRow,bool lastRow)
        {
            // The input method owns every key while it is putting a word together.
            if(Composing) return Press.Text;
            switch(key)
            {
                case KeyCode.Return or KeyCode.KeypadEnter:
                    if(!Armed) return Press.Used;
                    Armed=false;
                    return command?Press.SendAndStay:Press.Send;
                case KeyCode.Escape: return Press.Close;
                case KeyCode.Tab:
                    // Command and Tab leaves the game.
                    if(!command) Go((Channel+(shift?ChatText.Channels-1:1))%ChatText.Channels);
                    return Press.Used;
                case KeyCode.PageUp: return Press.Older;
                case KeyCode.PageDown: return Press.Newer;
                case KeyCode.UpArrow when firstRow && !shift && !command: Recall(1); return Press.Used;
                case KeyCode.DownArrow when lastRow && !shift && !command && back>0: Recall(-1); return Press.Used;
                case >=KeyCode.Alpha1 and <KeyCode.Alpha1+ChatText.Channels when command:
                    Go(key-KeyCode.Alpha1);
                    return Press.Used;
            }
            // The same key arrives a second time as a letter.
            return key==KeyCode.None && letter is >'\0' and <' '?Press.Used:Press.Text;
        }

        internal bool Wave(Expedition game)
        {
            if(!Text.TrimEnd().Equals("/wave",StringComparison.OrdinalIgnoreCase)) return false;
            Note=game.WaveHello();
            if(Note.Length==0)
            {
                Settle();
                Leave();
                Remember("/wave");
                Put("");
                late="";
            }
            return true;
        }

        // The line to send, or null with the reason in Note. Nothing is ever
        // sent later by itself.
        internal string Send(int listeners,bool hidden,bool off,double every,double now,out bool empty)
        {
            empty=false;
            Settle();
            int word=ChatText.Word(Text,out int end);
            if(word==ChatText.Unknown)
            {
                Note=$"No channel is called {Text.Substring(0,Math.Min(end,16))}. Put a space in front to send it as it is.";
                return null;
            }
            if(word>=0) { Switch(word,""); return null; }
            string text=ChatText.Fit(Text);
            if(text.Length==0) { empty=true; return null; }
            string name=ChatText.Names[Channel];
            bool global=Channel==ChatText.Global;
            while(recentWide.Count>0 && now-recentWide[0].at>=RepeatFor) recentWide.RemoveAt(0);
            double wait=global?wide.Wait(now,ChatPace.Wide,every):near.Wait(now,ChatPace.Close,ChatPace.CloseEvery);
            Note=hidden ? $"You have hidden {name}. Show it again before you write there." :
                global && off ? "The host has switched Global off." :
                listeners==0 ? "Nobody would hear this. Your text stays here." :
                wait>0 ? Slow(Channel,(int)Math.Ceiling(wait),every) :
                global && recentWide.Count>0 && text==recentWide[^1].text ? "You just said that." : "";
            if(Note.Length!=0) return null;
            if(global) { wide.Take(now,every); recentWide.Add((text,now,-1)); }
            else near.Take(now,ChatPace.CloseEvery);
            Leave();
            Remember(text);
            Put("");
            late="";
            return text;
        }

        // CrewChat assigns the wire number immediately after Send.
        internal void NumberGlobal(string text,int number)
        {
            if(recentWide.Count==0) return;
            var last=recentWide[^1];
            if(last.number<0 && last.text==text) recentWide[^1]=(text,last.at,number);
        }

        internal void Answer(in ChatWire.Receipt receipt,int channel,string text,double every)
        {
            if(channel==ChatText.Global)
                for(int i=recentWide.Count-1;i>=0;i--)
                {
                    if(recentWide[i].number!=receipt.Number) continue;
                    if(receipt.Result==ChatResult.Said) recentWide.RemoveRange(0,i);
                    else recentWide.RemoveAt(i);
                    break;
                }
            if(receipt.Result!=ChatResult.Said) Return(channel,text,Reason(receipt,channel,every));
        }

        static string Slow(int channel,int wait,double every) => channel==ChatText.Global ?
            $"Global is slowed to one line every {Math.Ceiling(every):0} s. Ready in {wait} s." : $"Too fast. Ready in {wait} s.";

        // A line that did not go out comes back, if there is room for it.
        internal void Return(int channel,string text,string reason)
        {
            bool room=Draft(channel).Length==0 && (carried==null || home!=channel);
            if(!room) Remember(text);
            else if(channel==Channel) Put(text);
            else drafts[channel]=text;
            Note=late=!room?reason+" Your line is under Up.":channel!=Channel?reason+$" Your line is on the {ChatText.Names[channel]} tab.":reason;
        }

        internal static string Reason(in ChatWire.Receipt r,int channel,double every) => r.Result switch
        {
            ChatResult.Fast => Slow(channel,r.Wait,every),
            ChatResult.Off => "The host has switched Global off.",
            ChatResult.Repeat => "You just said that.",
            _ => "The host could not send this."
        };

        internal void Say(string note) => Note=note;
        internal void Arrived(int channel) { if(!Open || channel!=Channel) Unread[channel]=Math.Min(Unread[channel]+1,1000); }
    }
}
