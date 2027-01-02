using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // Fixed Nearby phrases double as short-lived name tags. Never put
    // arbitrary chat text over a pilot, or revive calls from chat history.
    internal static class CrewHelp
    {
        const string Mining="Help with mining",Scanning="Help with scanning",Building="Help with building",
            Sealing="Help with sealing leaks",Oil="Help with pumping oil";

        internal static string Call(Inventory.Tool tool) => tool switch
        {
            Inventory.Tool.Mover => Mining,
            Inventory.Tool.Detector => Scanning,
            Inventory.Tool.Builder or Inventory.Tool.Kit or Inventory.Tool.Fitting => Building,
            Inventory.Tool.Foam => Sealing,
            Inventory.Tool.OilPump => Oil,
            _ => null
        };

        internal static void Show(CrewPilot pilot,string text)
        {
            if(pilot==null || text is not (Mining or Scanning or Building or Sealing or Oil)) return;
            pilot.Help=text;
            pilot.HelpUntil=Time.unscaledTime+20;
        }
    }

    // One line as this player sees it.
    internal sealed class ChatLine
    {
        // Below zero: the game speaks, not a person.
        internal int Channel=-1, Speaker=-1, Number;
        internal string Name="", Where="", Text="", Clock="";
        internal DateTime At;
        internal float Bright=1;
        // On its way to the host. Unheard: it arrived and nobody was there.
        internal bool Own, Waiting, Unheard, Seen;
        // Seconds in the closed feed, and the heights once they were measured.
        internal float Shown, FeedHeight, Height;
        internal string Short;
    }

    // Everything of the chat that is kept on disk: one's own choices.
    [Serializable]
    internal sealed class ChatSettings
    {
        const string Key="Heliopause.Chat.";
        public int Last=ChatText.Global, Hidden;
        public bool GlobalOff;
        public List<string> Muted=new(), Blocked=new();

        internal static ChatSettings Read(string shelf)
        {
            var settings=new ChatSettings();
            try { JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(Key+shelf,"{}"),settings); }
            catch(ArgumentException e) { Debug.LogWarning("The chat settings could not be read. "+e.Message); }
            settings.Last=Math.Clamp(settings.Last,0,ChatText.Channels-1);
            settings.Hidden&=(1<<ChatText.Channels)-1;
            settings.Muted??=new();
            settings.Blocked??=new();
            return settings;
        }

        internal void Save(string shelf)
        {
            PlayerPrefs.SetString(Key+shelf,JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }
    }

    // Everybody who comes within a minute shares one line, and everybody who
    // goes another. One line each, and three hundred arrivals would roll all
    // that was said out of the history.
    internal sealed class ChatTally
    {
        internal const double Span=60;
        readonly string what;
        readonly string[] names=new string[3];
        double until=double.NegativeInfinity;
        int count;
        internal ChatLine Line;
        internal ChatTally(string what) => this.what=what;

        internal string Add(string name,double now)
        {
            if(now>=until) { until=now+Span; count=0; Line=null; }
            if(count<names.Length) names[count]=name;
            count++;
            return count switch
            {
                1 => names[0],
                2 => $"{names[0]} and {names[1]}",
                3 => $"{names[0]}, {names[1]} and {names[2]}",
                _ => $"{names[0]}, {names[1]} and {count-2} more"
            }+what;
        }
    }

    // Chat in a crew flight. The host decides who hears a line and sends it to
    // nobody else. A guest asks with target 0 and is answered in a receipt.
    internal sealed class CrewChat : CrewReplica
    {
        // A link that hung for a dozen seconds delivers everything at once.
        const int Kept=300, Queued=32;
        struct Known { internal int Aboard,Leader; internal string Name; }

        internal readonly List<ChatLine> Lines=new();
        // Grows with every line, so the panel can keep its place.
        internal int Added { get; private set; }
        internal bool GlobalOn { get; private set; }=true;
        internal double Every { get; private set; }=ChatPace.WideEvery;
        internal readonly ChatSettings Settings;
        readonly ChatHall hall;
        readonly Func<int,bool> absent;
        readonly Queue<(int peer,ChatWire.Say say)> said=new();
        readonly Dictionary<int,int> queued=new();
        readonly Dictionary<int,Known> known=new();
        readonly HashSet<int> muted=new(),blocked=new();
        // When each pilot was last heard nearby. Their name lights up for a moment.
        readonly Dictionary<int,double> heard=new();
        const float Lit=2.5f, Fading=.6f;
        internal float Glow(int peer) => heard.TryGetValue(peer,out double at) ?
            Mathf.Clamp01((float)(at+Lit-Time.unscaledTimeAsDouble)/Fading) : 0;
        readonly ChatTally came=new(" joined the session."),went=new(" left the session.");
        readonly CrewWire wire=new();
        readonly ChatComposer composer;
        int number;
        double earsAt;
        bool earsDue=true;
        ChatWire.State told=new() { Global=true,Every=(int)ChatPace.WideEvery };

        internal CrewChat(CrewSession crew,Expedition game):base(crew,game)
        {
            Settings=crew.Me==null ? new ChatSettings() : ChatSettings.Read(crew.Shelf);
            composer=game?.Chat?.Composer;
            if(!crew.IsHost) return;
            absent=crew.Absent;
            hall=new(Apart,crew.Stuck,Give,(peer,lines)=>
            {
                if(peer==crew.LocalPeer) Skipped(lines);
                else Send(ChatWire.Encode(new ChatWire.Missed { Lines=Math.Min(lines,65535) }),peer);
            },absent);
            hall.GlobalOn=GlobalOn=!Settings.GlobalOff;
        }

        // Metres between two people, by where they stand and not by where their
        // ships are. Infinity on different planets and in a warp.
        internal double Apart(int a,int b)
        {
            CrewPilot first=Pilot(a),second=Pilot(b),x=Vessel(a),y=Vessel(b);
            return x!=null && y!=null && !x.Frame.Lost && !y.Frame.Lost &&
                first.Frame.Stands(x.Frame,out var here) && second.Frame.Stands(y.Frame,out var there) ? Place.Distance(here,there) : double.PositiveInfinity;
        }

        ChatLine Add(ChatLine line)
        {
            line.At=DateTime.Now;
            line.Clock=line.At.ToString("HH:mm");
            // A line still on its way is needed when its receipt comes.
            if(Lines.Count>=Kept) Lines.RemoveAt(Lines[0].Waiting?1:0);
            Lines.Add(line);
            Added++;
            return line;
        }

        void Tell(string text) => Add(new ChatLine { Text=text });

        // The line moves to the end as it grows, where a new one would stand.
        void Passed(ChatTally tally,string name)
        {
            string text=tally.Add(name,Time.unscaledTimeAsDouble);
            if(tally.Line!=null) Lines.Remove(tally.Line);
            tally.Line=Add(new ChatLine { Text=text });
        }

        void Skipped(int lines) => Tell((lines==1?"One line":lines+" lines")+" did not reach you. Your connection was slow or too many people spoke at once.");

        // Who will hear this, counted with the host's own rule. The host judges
        // again when the line is sent, because people walk.
        internal int Listeners(int channel,List<(string name,double metres,string where)> names=null)
        {
            names?.Clear();
            if(crew.Me==null) return 0;
            int count=0;
            foreach(var p in crew.Pilots)
            {
                if(p==crew.Me || blocked.Contains(p.Peer) || !ChatHall.Live(p,absent)) continue;
                double metres=channel!=ChatText.Global?Apart(crew.LocalPeer,p.Peer):0;
                if(!ChatHall.Hears(channel,crew.Me,p,metres)) continue;
                count++;
                names?.Add((p.Name,metres,channel is ChatText.Nearby or ChatText.Party?Stay(p,metres):""));
            }
            return count;
        }

        static string Metres(double metres) => metres<0?"aboard":
            metres>=1000?(metres/1000).ToString("0.0")+" km":metres.ToString("0")+" m";

        string Where(int channel,int speaker,int metres)
        {
            if(channel==ChatText.Nearby) return Metres(metres);
            var p=Pilot(speaker);
            if(p==null || channel==ChatText.Global) return "";
            if(channel==ChatText.Ship) return Vessel(speaker)?.Hull.Name ?? "";
            return Stay(p,Apart(crew.LocalPeer,speaker));
        }

        string Stay(CrewPilot p,double apart) => ChatHall.Together(crew.Me,p)?"aboard":!double.IsInfinity(apart)?Metres(apart):
            p.Frame.InTransfer?"in a warp":p.Heard?"on "+OceanWorld.Name(p.Frame.World):"";

        internal void Say(int channel,string text)
        {
            if(crew.Me==null) return;
            number=(number+1)&65535;
            if(channel==ChatText.Global) composer?.NumberGlobal(text,number);
            var say=new ChatWire.Say { Number=number,Channel=channel,Text=text };
            Add(new ChatLine { Channel=channel,Speaker=crew.LocalPeer,Name=crew.Me.Name,Text=text,Own=true,Waiting=true,Seen=true,Number=number });
            if(crew.IsHost) said.Enqueue((crew.LocalPeer,say));
            else Send(ChatWire.Encode(say),0);
        }

        // Host.
        void Give(int reader,ChatWire.Line line)
        {
            if(reader==crew.LocalPeer) Read(line);
            else Send(ChatWire.Encode(line),reader);
        }

        void Read(in ChatWire.Line line)
        {
            Watch();
            string text=ChatText.Fit(line.Text);
            if(text.Length==0) return;
            var shown=new ChatLine { Channel=line.Channel,Speaker=line.Speaker,Name=line.Name,Text=text,Own=line.Speaker==crew.LocalPeer };
            shown.Where=line.Earlier?"before you came":Where(line.Channel,line.Speaker,line.Metres);
            // Letters only. The plate behind them stays, so it can still be read.
            if(line.Channel==ChatText.Nearby) shown.Bright=1-.4f*Mathf.InverseLerp(40,100,line.Metres);
            if(line.Channel==ChatText.Nearby && !line.Earlier && !shown.Own &&
                !Hidden(line.Channel) && !muted.Contains(line.Speaker) && !blocked.Contains(line.Speaker))
            {
                CrewHelp.Show(Pilot(line.Speaker),text);
                heard[line.Speaker]=Time.unscaledTimeAsDouble;
            }
            Add(shown);
            if(!shown.Own) composer?.Arrived(line.Channel);
        }

        void Answer(in ChatWire.Receipt receipt)
        {
            for(int i=Lines.Count-1;i>=0;i--)
            {
                var line=Lines[i];
                if(!line.Waiting || line.Number!=receipt.Number) continue;
                line.Waiting=false;
                composer?.Answer(receipt,line.Channel,line.Text,Every);
                if(receipt.Result==ChatResult.Said) { line.Unheard=receipt.Heard==0; return; }
                Lines.RemoveAt(i);
                string why=ChatComposer.Reason(receipt,line.Channel,Every);
                // Sending closed the composer, so its note would wait unread.
                if(composer?.Open!=true) Tell($"Your line to {ChatText.Names[line.Channel]} was not sent. {why} Press Enter to get it back.");
                return;
            }
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var stream=reader.BaseStream;
            var bytes=reader.ReadBytes((int)(stream.Length-stream.Position));
            if(!ChatWire.Open(wire,bytes,out var kind)) return Verdict.Malformed;
            if(crew.IsHost)
            {
                if(kind==ChatWire.Kind.Say)
                {
                    var say=new ChatWire.Say();
                    say.Walk(wire);
                    if(!wire.Finished) return Verdict.Malformed;
                    // Nobody types this many lines between two sends.
                    queued.TryGetValue(source,out int count);
                    if(count>=Queued) return Verdict.Ignored;
                    queued[source]=count+1;
                    said.Enqueue((source,say));
                    return Verdict.Applied;
                }
                if(kind!=ChatWire.Kind.Ears) return Verdict.Malformed;
                var ears=new ChatWire.Ears();
                ears.Walk(wire);
                if(!wire.Finished) return Verdict.Malformed;
                hall.Listen(source,ears);
                return Verdict.Applied;
            }
            switch(kind)
            {
                case ChatWire.Kind.Line:
                {
                    var line=new ChatWire.Line();
                    line.Walk(wire);
                    if(!wire.Finished || line.Name.Length is <1 or >20 || ChatText.Fit(line.Name)!=line.Name) return Verdict.Malformed;
                    Read(line);
                    return Verdict.Applied;
                }
                case ChatWire.Kind.Receipt:
                {
                    var receipt=new ChatWire.Receipt();
                    receipt.Walk(wire);
                    if(!wire.Finished) return Verdict.Malformed;
                    Answer(receipt);
                    return Verdict.Applied;
                }
                case ChatWire.Kind.State:
                {
                    var state=new ChatWire.State();
                    state.Walk(wire);
                    if(!wire.Finished) return Verdict.Malformed;
                    if(state.Global!=GlobalOn) Tell(state.Global?"The host has switched Global on.":"The host has switched Global off.");
                    GlobalOn=state.Global;
                    Every=state.Every;
                    return Verdict.Applied;
                }
                case ChatWire.Kind.Missed:
                {
                    var gone=new ChatWire.Missed();
                    gone.Walk(wire);
                    if(!wire.Finished) return Verdict.Malformed;
                    Skipped(gone.Lines);
                    return Verdict.Applied;
                }
                default: return Verdict.Malformed;
            }
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!publish) return;
            if(crew.Me!=null) Watch();
            double now=Time.unscaledTimeAsDouble;
            if(!crew.IsHost)
            {
                if(!earsDue || now<earsAt) return;
                earsDue=false;
                earsAt=now+1;
                Send(ChatWire.Encode(Ears()),0);
                return;
            }
            if(crew.Me!=null && earsDue) { earsDue=false; hall.Listen(crew.LocalPeer,Ears()); }
            hall.Tick(crew.Pilots,now);
            // After the roster of this round, so nobody hears of a stranger.
            while(said.TryDequeue(out var next))
            {
                if(!hall.Say(next.peer,next.say,now,out var receipt)) continue;
                if(next.peer==crew.LocalPeer) Answer(receipt);
                else Send(ChatWire.Encode(receipt),next.peer);
            }
            queued.Clear();
            Every=Math.Ceiling(hall.WideEvery(now));
            if(told.Global==hall.GlobalOn && told.Every==(int)Every) return;
            told=new() { Global=hall.GlobalOn,Every=(int)Every };
            foreach(var p in crew.Pilots) if(p!=crew.Me && ChatHall.Live(p,absent)) Send(ChatWire.Encode(told),p.Peer);
        }

        internal override void Joined(int peer) => Send(ChatWire.Encode(new ChatWire.State { Global=hall.GlobalOn,Every=(int)Every }),peer);

        internal override void Left(int peer)
        {
            if(known.Remove(peer,out var gone))
            {
                // Somebody of the own party is not one of many.
                if(known.TryGetValue(crew.LocalPeer,out var me) && me.Leader==gone.Leader) Tell(gone.Name+" left the session.");
                else Passed(went,gone.Name);
            }
            muted.Remove(peer);
            blocked.Remove(peer);
            heard.Remove(peer);
            hall?.Left(peer);
        }

        // The system lines. Every machine works them out from the roster, so
        // they cost nothing on the wire.
        void Watch()
        {
            var me=crew.Me;
            bool first=known.Count==0;
            var before=first?default:known[me.Peer];
            bool party=!first && before.Leader!=me.Leader,moved=!first && before.Aboard!=me.Aboard;
            if(party || moved) known[me.Peer]=new() { Name=me.Name,Leader=me.Leader,Aboard=me.Aboard };
            if(party) Tell(me.Leader==me.Peer?"You are no longer in a party.":$"You joined the party of {Pilot(me.Leader)?.Name}.");
            if(moved) Tell(me.Aboard==me.Peer?"You are back on your own ship.":$"You are aboard the ship of {Pilot(me.Aboard)?.Name}.");
            foreach(var p in crew.Pilots)
            {
                if(known.TryGetValue(p.Peer,out var was) && was.Leader==p.Leader && was.Aboard==p.Aboard) continue;
                known[p.Peer]=new() { Name=p.Name,Leader=p.Leader,Aboard=p.Aboard };
                if(was.Name==null)
                {
                    Close(p);
                    if(!first) Passed(came,p.Name);
                    continue;
                }
                if(p==me) continue;
                if(!party && was.Leader!=p.Leader && (was.Leader==me.Leader || p.Leader==me.Leader))
                    Tell(p.Leader==me.Leader?$"{p.Name} joined the party and can read its last {ChatHall.Recall} lines.":p.Name+" left the party.");
                if(!moved && was.Aboard!=p.Aboard && (was.Aboard==me.Aboard || p.Aboard==me.Aboard))
                    Tell(p.Aboard==me.Aboard?$"{p.Name} came aboard and can read the last {ChatHall.Recall} lines of this ship.":p.Name+" left the ship.");
            }
            if(first) Tell("Press Enter to write. Esc closes the chat and keeps your text.");
        }

        // Between sessions there is only a name to know somebody by.
        void Close(CrewPilot p)
        {
            if(p==crew.Me) return;
            if(Settings.Muted.Contains(p.Name)) { muted.Add(p.Peer); earsDue=true; }
            if(Settings.Blocked.Contains(p.Name)) { blocked.Add(p.Peer); earsDue=true; }
        }

        ChatWire.Ears Ears()
        {
            var ears=new ChatWire.Ears { Hidden=Settings.Hidden,Closed=new() };
            foreach(int peer in blocked) if(ears.Closed.Count<ChatWire.EarsLimit) ears.Closed.Add((peer,true));
            foreach(int peer in muted) if(ears.Closed.Count<ChatWire.EarsLimit && !blocked.Contains(peer)) ears.Closed.Add((peer,false));
            return ears;
        }

        void Change()
        {
            earsDue=true;
            Settings.Save(crew.Shelf);
        }

        internal void Mute(int speaker,string name,bool block)
        {
            if(speaker==crew.LocalPeer) return;
            if(Pilot(speaker) is CrewPilot pilot) pilot.Help=null;
            (block?blocked:muted).Add(speaker);
            var names=block?Settings.Blocked:Settings.Muted;
            if(!names.Contains(name)) names.Add(name);
            Change();
            Tell(block?$"You blocked {name}. You do not read each other.":$"You muted {name}. They can still read you.");
        }

        internal void Allow(string name)
        {
            Settings.Muted.Remove(name);
            Settings.Blocked.Remove(name);
            foreach(var p in crew.Pilots) if(p.Name==name) { muted.Remove(p.Peer); blocked.Remove(p.Peer); }
            Change();
            Tell($"You read {name} again.");
        }

        internal bool Hidden(int channel) => (Settings.Hidden>>channel&1)!=0;
        internal void Hide(int channel) { Settings.Hidden^=1<<channel; Change(); }

        internal void SwitchGlobal()
        {
            if(!crew.IsHost) return;
            hall.GlobalOn=GlobalOn=!GlobalOn;
            Settings.GlobalOff=!GlobalOn;
            Change();
            Tell(GlobalOn?"You switched Global on.":"You switched Global off for everyone.");
        }

        // Nobody knows whether these arrived, so the writer decides.
        public override void Dispose()
        {
            foreach(var line in Lines) if(line.Waiting) composer?.Return(line.Channel,line.Text,"This may not have arrived.");
        }
    }

    public sealed partial class CrewSession
    {
        internal bool Stuck(int peer) => core.members.TryGetValue(peer,out var member) && member.Frames.Stalled;
    }
}
