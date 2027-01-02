using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    // The rules of the chat without a game around them: letters, records, who
    // hears what, limits and keys. All of it runs in memory.
    internal static class ChatChecks
    {
        static Action<bool,string> verify;
        const int N=ChatText.Nearby,S=ChatText.Ship,P=ChatText.Party,G=ChatText.Global;

        internal static void Run(Action<bool,string> check)
        {
            verify=check;
            Letters();
            Words();
            Records();
            Readers();
            Newcomers();
            RecallWork();
            Comings();
            Limits();
            Loss();
            Drafts();
            GlobalRetry();
            Keys();
        }

        static string Clean(string s) => ChatText.Clean(s,out _);

        static void Letters()
        {
            int kept=0;
            for(int v=0;v<=0x10ffff;v++)
            {
                if(v is >=0xd800 and <=0xdfff) continue;
                bool ok=ChatText.Allowed(v);
                if(ok) kept++;
                bool picture=v is >=0x1f000 and <=0x1faff or >=0x2190 and <=0x21ff or >=0x2600 and <=0x2767 or >=0x2794 and <=0x27bf or >=0x2b00 and <=0x2bff or
                    0x203c or 0x2049 or 0x2122 or 0x2139 or 0x231a or 0x23f0 or 0x24c2 or 0x3030 or 0x303d or 0x3297 or 0x3299 or 0xa9 or 0xae or 0x20e3 or >=0xfe00 and <=0xfe0f;
                bool unseen=v is <0x20 or >=0x7f and <=0x9f or 0xad or 0x061c or >=0x200b and <=0x200f or >=0x2028 and <=0x202e or >=0x2060 and <=0x206f or
                    0xfeff or >=0xe000 and <=0xf8ff or >=0xe0000 and <=0x10ffff or 0x3164 or 0x115f or 0xffa0;
                if(ok && (picture || unseen)) throw new InvalidOperationException($"chat lets U+{v:X4} through");
            }
            verify(kept>100000,$"{kept} letters may stand in the chat, no emoji, control or direction character among them");
            // The sample lines are written as they are typed, in the languages people use.
            foreach(string line in new[]{ "Shall I drive? 100 % sure: 3 m² at -40 °C, 5 € <b>bold</b> [x] {y} #1 @you ~^`|\\","Où est l'été, œuvre, ça «va»?","Füße, größer – „gut“ …",
                "Ελλάδα, Привет, Ђорђе","你们好，有人在水边吗？","こんにちは。カメラ「はい」","안녕하세요, 물가에 있어요","مرحبا، كيف الحال؟","שלום, מה שלומך?","नमस्ते, ज़िंदगी में क्या हो रहा है?","สวัสดีครับ น้ำใสไหม","Việt Nam đẹp quá","می‌خواهم",":-) <3 :D" })
            {
                string clean=ChatText.Clean(line,out var note);
                if(clean!=line.Normalize() || note!=ChatText.Note.None) throw new InvalidOperationException("chat changed plain writing: "+line+" to "+clean);
            }
            verify(true,"fourteen ways of writing pass unchanged, with tags left as plain letters");
            void Same(string raw,string wanted,ChatText.Note says)
            {
                string clean=ChatText.Clean(raw,out var note);
                if(clean!=wanted || note!=says) throw new InvalidOperationException($"chat made \"{clean}\" with {note} of \"{raw}\"");
            }
            const ChatText.Note none=ChatText.Note.None,left=ChatText.Note.Symbols;
            Same("hi \U0001F600!","hi !",left);
            Same("\U0001F469\u200d\U0001F680 up","  up".Substring(1),left);
            Same("1\ufe0f\u20e3","1",left);
            Same("\u2764\ufe0fok","ok",left);
            Same("\U0001F1E9\U0001F1EAx","x",left);
            Same("one\r\ntwo\tthree\u2028four","one two three four",none);
            Same("a\u202eb\u2066c\u200bd\0e\u001b[31m","abcde[31m",none);
            Same("e\u0301","\u00e9",none);
            Same("a\u0316\u0317\u0318\u0319\u031ab","a\u0316\u0317b",none);
            Same("\u0301 \u0301x"," x",none);
            Same("a\ud83d","a",left);
            Same("=\u200d\u0338","\u2260",none);
            Same("\u3164\u115f","",left);
            Same(new string('a',300),new string('a',240),ChatText.Note.Cut);
            string wide=string.Concat(Enumerable.Repeat("\U00020000",200));
            verify(Clean(wide).Length==240 && !char.IsHighSurrogate(Clean("a"+wide)[^1]) && Encoding.UTF8.GetByteCount(Clean(new string('你',400)))==720,
                "a line is cut at 240 letters or 720 bytes and never inside a character");
            var r=new System.Random(5);
            int[] pool={ 'a','e','=','1',' ','/',0x301,0x338,0x316,0x93c,0x915,0x940,0x200c,0x200d,0xfe0f,0x1f600,0x1100,0x1161,0x11a8,0xac00,0x3164,0x20e3,0x5e9,0x5c1,0x202e,'\n',0x20000,0x344,0x958 };
            for(int n=0;n<20000;n++)
            {
                var text=new StringBuilder();
                for(int k=r.Next(1,12);k>0;k--) text.Append(char.ConvertFromUtf32(pool[r.Next(pool.Length)]));
                string once=Clean(text.ToString()),fit=ChatText.Fit(text.ToString());
                if(Clean(once)!=once || ChatText.Fit(fit)!=fit || !once.IsNormalized()) throw new InvalidOperationException("cleaning twice changed "+string.Join(" ",text.ToString().Select(c=>((int)c).ToString("X4"))));
            }
            verify(true,"cleaning twice changes nothing, 20000 mixtures");
        }

        static void Words()
        {
            int Of(string s) => ChatText.Word(s,out _);
            verify(Of("/n")==N && Of("/ship hold on")==S && Of("/PAR")==P && Of("/4 hello")==G && Of("/1")==N &&
                Of("2 minutes")==ChatText.NoWord && Of(" /p")==ChatText.NoWord && Of("")==ChatText.NoWord &&
                Of("/w Anna")==ChatText.Unknown && Of("/")==ChatText.Unknown && Of("/5")==ChatText.Unknown && Of("/partyx")==ChatText.Unknown && Of("/12")==ChatText.Unknown,
                "slash words name a channel, a bare number is text and anything else is unknown");
        }

        static uint Hash(IEnumerable<byte[]> records)
        {
            uint h=2166136261;
            foreach(var bytes in records) foreach(byte b in bytes) h=unchecked((h^b)*16777619);
            return h;
        }

        static bool Read(byte[] bytes)
        {
            var w=new CrewWire();
            if(!ChatWire.Open(w,bytes,out var kind)) return false;
            switch(kind)
            {
                case ChatWire.Kind.Say: new ChatWire.Say().Walk(w); break;
                case ChatWire.Kind.Ears: new ChatWire.Ears().Walk(w); break;
                case ChatWire.Kind.Line: new ChatWire.Line().Walk(w); break;
                case ChatWire.Kind.Receipt: new ChatWire.Receipt().Walk(w); break;
                case ChatWire.Kind.State: new ChatWire.State().Walk(w); break;
                default: new ChatWire.Missed().Walk(w); break;
            }
            return w.Finished;
        }

        static void Records()
        {
            const string words="The trike is charged. Shall I drive?";
            var line=new ChatWire.Line { Channel=N,Speaker=2,Metres=12,Name="Anna",Text=words };
            var records=new List<byte[]>
            {
                ChatWire.Encode(new ChatWire.Say { Number=9,Channel=P,Text=words }),
                ChatWire.Encode(new ChatWire.Ears { Hidden=8,Closed=new() { (3,true),(700,false) } }),
                ChatWire.Encode(line),
                ChatWire.Encode(new ChatWire.Line { Channel=S,Speaker=65535,Earlier=true,Ago=44,Name="李明",Text="你好" }),
                ChatWire.Encode(new ChatWire.Receipt { Number=9,Result=ChatResult.Fast,Heard=3,Wait=5 }),
                ChatWire.Encode(new ChatWire.State { Global=true,Every=5 }),
                ChatWire.Encode(new ChatWire.Missed { Lines=7 })
            };
            var w=new CrewWire();
            ChatWire.Open(w,records[3],out _);
            var back=new ChatWire.Line();
            back.Walk(w);
            verify(records.All(Read) && back.Name=="李明" && back.Text=="你好" && back.Earlier && back.Ago==44 && back.Speaker==65535 && back.Channel==S,
                $"chat records survive the wire, {string.Join(" ",records.Select(b=>b.Length))} bytes");
            // Raise the version of Chat in the contract, then paste the new value.
            const uint golden=0x2cd64f23;
            uint now=Hash(records);
            verify(now==golden,$"chat bytes match their version number, {now:x8}");
            var closed=Enumerable.Range(1,ChatWire.EarsLimit).Select(i=>(i,i%2==0)).ToList();
            var full=ChatWire.Encode(new ChatWire.Ears { Closed=closed });
            var ears=new ChatWire.Ears();
            ChatWire.Open(w,full,out var kind);
            ears.Walk(w);
            verify(kind==ChatWire.Kind.Ears && w.Finished && closed.Count>=301 && closed.SequenceEqual(ears.Closed),
                $"a crowded square can mute or block {closed.Count} pilots in {full.Length} bytes");
            // Ordinary mistakes: cut short, too long, a kind that does not exist.
            foreach(var good in records)
            {
                for(int n=0;n<good.Length;n++) if(Read(good.AsSpan(0,n).ToArray())) throw new InvalidOperationException("a chat record that was cut short passed");
                if(Read(good.Concat(new byte[]{0}).ToArray())) throw new InvalidOperationException("a chat record with something behind it passed");
            }
            bool Refused(Action write) { try { write(); return false; } catch(ArgumentException) { return true; } }
            verify(!Read(new byte[]{7,0,0,0}) && Refused(()=>ChatWire.Encode(new ChatWire.Say { Text=new string('a',721) })) && Refused(()=>ChatWire.Encode(new ChatWire.Say { Number=-1,Text="a" })),
                "cut, long, unknown and unnumbered records are refused");
        }

        // A hall with five people. Metres are what the check says they are.
        sealed class Room
        {
            internal readonly List<CrewPilot> People=new();
            internal readonly Dictionary<(int,int),double> Metres=new();
            internal readonly HashSet<int> Stuck=new();
            internal readonly List<(int reader,ChatWire.Line line)> Given=new();
            internal readonly List<(int reader,int lines)> Missed=new();
            internal readonly ChatHall Hall;
            internal double Now;
            readonly Dictionary<int,int> numbers=new();

            internal Room(params string[] names)
            {
                Hall=new((a,b)=>Metres.TryGetValue((Math.Min(a,b),Math.Max(a,b)),out double m)?m:double.PositiveInfinity,
                    Stuck.Contains,(reader,line)=>Given.Add((reader,line)),(reader,lines)=>Missed.Add((reader,lines)));
                for(int i=0;i<names.Length;i++) People.Add(new CrewPilot { Peer=i,Leader=i,Aboard=i,Name=names[i] });
                Tick();
            }
            internal void Tick() => Hall.Tick(People.ToArray(),Now);
            internal ChatWire.Receipt Say(int who,int channel,string text,int number=-1)
            {
                Given.Clear();
                Tick();
                Given.Clear();
                numbers[who]=number>=0?number:numbers.TryGetValue(who,out int n)?n+1:1;
                return Hall.Say(who,new() { Number=numbers[who],Channel=channel,Text=text },Now,out var receipt)?receipt:new() { Result=(ChatResult)99 };
            }
            // The readers, in order.
            internal string Who(int who,int channel)
            {
                // Enough time for any limit.
                Now+=600;
                var receipt=Say(who,channel,"line "+Now);
                if(receipt.Result!=ChatResult.Said) return receipt.Result.ToString();
                return string.Concat(Given.Select(g=>g.reader).OrderBy(n=>n))+"/"+receipt.Heard;
            }
        }

        static void Readers()
        {
            var room=new Room("Anna","Ben","Cleo","Dara","Emil");
            var p=room.People;
            room.Metres[(0,1)]=99; room.Metres[(0,2)]=101; room.Metres[(1,2)]=12;
            verify(room.Who(0,N)=="1/1" && room.Who(1,N)=="02/2" && room.Who(2,N)=="1/1" && room.Who(3,N)=="/0","Nearby carries 99 m and not 101, and nobody on another planet reads it");
            verify(room.Who(0,S)=="/0" && room.Who(0,P)=="/0" && room.Who(4,G)=="0123/4" && room.Who(0,ChatText.Direct)=="Unfit",
                "alone on a ship and without a party nobody reads, Global reaches everyone and direct lines are refused");

            // Ben boards Anna's ship. In a warp nobody has a place, and a deck is a deck.
            p[1].Aboard=0;
            room.Metres.Clear();
            verify(room.Who(0,S)=="1/1" && room.Who(1,S)=="0/1" && room.Who(0,N)=="1/1" && room.Who(2,S)=="/0","two on one deck hear each other in a warp, by Ship and by Nearby");
            p[1].Frame.Outside=true;
            room.Metres[(0,1)]=2500;
            verify(room.Who(1,N)=="/0" && room.Who(1,S)=="0/1","outside and 2.5 km away only Ship carries");
            p[1].Frame.Outside=false;
            p[1].Aboard=1;
            verify(room.Who(1,S)=="/0","leaving the ship ends its channel at once");

            p[3].Leader=p[4].Leader=2;
            verify(room.Who(2,P)=="34/2" && room.Who(4,P)=="23/2" && room.Who(0,P)=="/0","a party is heard on any planet and by nobody else");
            p[3].Leader=3;
            verify(room.Who(2,P)=="4/1" && room.Who(3,P)=="/0","whoever leaves the party stops reading at once");

            void Ears(int who,int hidden,params (int,bool)[] closed) => room.Hall.Listen(who,new() { Hidden=hidden,Closed=closed.ToList() });
            Ears(1,1<<G);
            Ears(2,0,(4,false));
            Ears(3,0,(4,true));
            verify(room.Who(4,G)=="0/4","a hidden channel, a mute and a block send nothing, and the writer is not told");
            verify(room.Who(3,G)=="02/3" && room.Who(2,G)=="034/4","who blocks somebody is not read by them, who mutes is");
            room.Hall.GlobalOn=false;
            verify(room.Who(0,G)=="Off","the host can switch Global off");
            room.Hall.GlobalOn=true;
            room.Hall.Left(3);
            verify(room.Who(4,G)=="03/4","the choices of somebody who left are gone");
        }

        static void Newcomers()
        {
            var room=new Room("Anna","Ben","Cleo");
            var p=room.People;
            string Read(int who) { room.Given.Clear(); room.Tick(); return string.Join(",",room.Given.Where(g=>g.reader==who).Select(g=>(g.line.Earlier?"old ":"new ")+g.line.Text)); }
            p[1].Leader=0;
            for(int i=1;i<=7;i++) { room.Now+=10; room.Say(0,P,"party "+i); }
            room.Say(0,N,"near"); room.Say(0,G,"wide"); room.Say(0,S,"ship");
            verify(Read(2)=="","somebody outside gets nothing of a party");
            p[2].Leader=0;
            verify(Read(2)=="old party 3,old party 4,old party 5,old party 6,old party 7" && Read(2)=="" && Read(1)=="",
                "who joins a party reads its last five lines once, in order, and those who heard them do not get them again");
            p[2].Aboard=0;
            verify(Read(2)=="old ship","who comes aboard reads the last lines of the ship, never Nearby or Global");
            p[2].Leader=2; Read(2); p[2].Leader=0;
            verify(Read(2)=="","leaving and joining again repeats nothing");
            room.Hall.Left(2);
            p[2].Leader=p[2].Aboard=2;
            Read(2);
            p[2].Leader=0;
            verify(Read(2).Split(',').Length==5,"somebody who lost the connection starts with an empty page and reads them again");
            room.Now+=301;
            room.Tick();
            p[2].Leader=2; Read(2); p[2].Leader=0; room.Hall.Left(2);
            verify(Read(2)=="","after five minutes they are gone");
            room.Say(0,P,"last");
            p[1].Leader=1; p[2].Leader=2;
            room.Tick();
            p[1].Leader=0;
            room.Hall.Left(1);
            verify(Read(1)=="","a party that ended takes its lines with it");
            room.Say(1,P,"blocked");
            room.Hall.Listen(0,new() { Closed=new() { (2,true) } });
            room.Now+=60;
            room.Say(0,P,"not for Cleo");
            p[2].Leader=0;
            verify(Read(2)=="old blocked","a newcomer does not read somebody who blocked them");
        }

        static void RecallWork()
        {
            void Measure(int groups,bool paired)
            {
                int pilots=paired?groups*2:groups;
                var room=new Room(Enumerable.Range(0,pilots).Select(i=>"Pilot"+i).ToArray());
                var hall=room.Hall;
                if(paired)
                    for(int i=0;i<groups;i++)
                        room.People[i+groups].Aboard=room.People[i+groups].Leader=i;

                // Publish once after the burst. Say itself is outside the tick counts.
                int lines=paired?10:5;
                for(int n=0;n<lines;n++)
                    for(int i=0;i<groups;i++)
                    {
                        int channel=paired && n%2==1?P:S;
                        if(!hall.Say(i,new() { Number=n,Channel=channel,Text="line "+n },2*n,out var r) || r.Result!=ChatResult.Said)
                            throw new InvalidOperationException("recall fixture failed to fill history");
                    }
                room.Now=20;
                room.Given.Clear();
                room.Tick();
                // Previously both membership and delivery walked every pilot for every line.
                int before=2*pilots*groups*lines;
                verify(hall.RecallVisits==(pilots,pilots*lines) && room.Given.Count==0,
                    $"{groups} groups of {pilots/groups}, {before} roster visits become {hall.RecallVisits.roster} roster and {hall.RecallVisits.members} matching visits");
                if(!paired) return;

                for(int i=0;i<groups;i++)
                    room.People[i+groups].Aboard=room.People[i+groups].Leader=(i+1)%groups;
                room.Tick();
                verify(room.Given.Count==groups*lines && room.Given.Select((g,k)=>
                    g.reader==groups+(k%groups+groups-1)%groups && g.line.Speaker==k%groups &&
                    g.line.Channel==(k/groups%2==0?S:P) && g.line.Text=="line "+(k/groups) &&
                    g.line.Earlier && g.line.Ago==20-2*(k/groups)).All(ok=>ok),
                    "moving between decks and parties gives the last five of each in original order with their ages");
                room.Given.Clear();
                room.Tick();
                verify(room.Given.Count==0,"the next publish repeats no history");
            }
            Measure(150,false);
            Measure(300,false);
            Measure(300,true);

            var cut=new Room("Pilot0","Pilot1","Pilot2","Pilot3","Pilot4");
            var people=cut.People;
            people[1].Leader=0;
            people[1].Away=true;
            cut.Say(0,P,"party");
            cut.Say(0,S,"ship");
            for(int i=2;i<5;i++) people[i].Leader=people[i].Aboard=0;
            cut.Hall.Listen(2,new() { Hidden=1<<S,Closed=new() });
            cut.Hall.Listen(3,new() { Closed=new() { (0,false) } });
            cut.Hall.Listen(4,new() { Closed=new() { (0,true) } });
            cut.Tick();
            verify(cut.Given.Count==1 && cut.Given[0].reader==2 && cut.Given[0].line.Channel==P,
                "away seats keep a party alive and hidden, muted and blocked history stays private");
            cut.Given.Clear();
            for(int i=2;i<5;i++) cut.Hall.Listen(i,new() { Closed=new() });
            people[1].Away=false;
            cut.Now=300;
            cut.Tick();
            verify(cut.Given.Count==1 && cut.Given[0].reader==1 && cut.Given[0].line.Earlier && cut.Given[0].line.Ago==300,
                "the returning reader gets history at five minutes and clearing filters does not recover skipped lines");
            cut.Given.Clear();
            cut.Hall.Left(1);
            people[1].Aboard=0;
            cut.Now=301;
            cut.Tick();
            verify(cut.Given.Count==0 && cut.Hall.RecallVisits.members==0,"expired history visits no members on reconnect");
        }

        // Three hundred who join within a minute are one line, not three hundred.
        static void Comings()
        {
            var tally=new ChatTally(" joined.");
            string[] few=Enumerable.Range(0,4).Select(i=>tally.Add("P"+i,i)).ToArray();
            string last="";
            for(int i=4;i<300;i++) last=tally.Add("P"+i,i*.19);
            tally.Line=new ChatLine();
            string next=tally.Add("Late",ChatTally.Span);
            verify(few.SequenceEqual(new[]{"P0 joined.","P0 and P1 joined.","P0, P1 and P2 joined.","P0, P1 and 2 more joined."}) &&
                last=="P0, P1 and 298 more joined." && next=="Late joined." && tally.Line==null,
                "300 who come within a minute share one line, the next minute starts another");
        }

        static void Limits()
        {
            var room=new Room("Anna","Ben");
            room.Metres[(0,1)]=5;
            string Results(int channel,int count,double step)
            {
                var text=new StringBuilder();
                for(int i=0;i<count;i++,room.Now+=step) text.Append(room.Say(0,channel,"line "+room.Now+i).Result.ToString()[0]);
                return text.ToString();
            }
            room.Now=100;
            verify(Results(N,7,.01)=="SSSSSFF","five lines at once, then the writer waits");
            var slow=room.Say(0,N,"again");
            verify(slow.Result==ChatResult.Fast && slow.Wait is 1 or 2,"the answer says how long");
            room.Now+=60;
            verify(Results(N,12,1.5)=="SSSSSSSSSSSS","one line every 1.5 s is never refused");
            room.Now+=60;
            verify(Results(G,4,.01)=="SSFF","Global takes two at once");
            room.Now+=60;
            verify(room.Say(0,G,"hello").Result==ChatResult.Said && room.Say(0,G,"hello").Result==ChatResult.Repeat && room.Say(0,N,"hello").Result==ChatResult.Said,
                "the same line in Global counts once a minute");
            room.Now+=61;
            verify(room.Say(0,G,"hello").Result==ChatResult.Said,"and may be said again later");
            verify((int)room.Say(1,N,"late",40).Result==0 && (int)room.Say(1,N,"late",40).Result==99 && (int)room.Say(1,N,"late",39).Result==99 && (int)room.Say(1,N,"next",41).Result==0,
                "a number that is not newer is not said twice");
            verify(room.Say(0,N," \u200b ").Result==ChatResult.Unfit && room.Say(0,9,"x").Result==ChatResult.Unfit,"nothing to say and no such channel are refused with a receipt");
            room.Say(0,N,"a\u202e\U0001F600b");
            verify(room.Given[0].line.Text=="ab","the host cleans what a changed client sends");

            var crowd=new Room(Enumerable.Range(0,40).Select(i=>"P"+i).ToArray());
            crowd.Now=1000;
            for(int i=0;i<40;i++) crowd.Say(i,G,"hi from "+i);
            verify(crowd.Hall.WideEvery(crowd.Now)==20 && crowd.Hall.WideEvery(crowd.Now+61)==5,"forty people in Global wait 20 s each, about two lines a second");

            // A reader who stopped reading.
            var bad=new Room("Anna","Ben");
            bad.Metres[(0,1)]=5;
            bad.People[1].Leader=0;
            bad.Stuck.Add(1);
            string first="",got="";
            for(int i=0;i<4;i++) first+=bad.Who(0,N)+" "+bad.Who(0,G)+" ";
            got=bad.Who(0,N)+" "+bad.Who(0,G)+" "+bad.Who(0,P);
            bad.Stuck.Clear();
            bad.Tick(); bad.Tick();
            var square=new Room(Enumerable.Range(0,61).Select(i=>"P"+i).ToArray());
            for(int i=1;i<61;i++) square.Metres[(0,i)]=20;
            int heard=0;
            for(int i=0;i<600;i++)
            {
                square.Now=1000+i*.05;
                square.Say(1+i%60,N,"line "+i);
                heard+=square.Given.Count(g=>g.reader==0);
            }
            verify(heard is >=90 and <=99 && square.Missed.Count(m=>m.reader==0)==3,$"in a crowd of sixty a reader gets {heard} lines in 30 s and is told now and then what was left out");
            verify(first==string.Concat(Enumerable.Repeat("1/1 ",8)) && got=="/1 /1 1/1" && bad.Missed.Count==1 && bad.Missed[0]==(1,2),
                "a link that is stuck for a moment costs no line, and after eight of them only the party goes on and the reader is told once how many passed");
        }

        // Order and no doubles between real records and links that are slow, lose
        // packets and send them again, as TCP does.
        static void Loss()
        {
            var weather=new BadLink.Weather { Delay=.1,Jitter=.08,Loss=.05,Ordered=true,Retry=.3 };
            var room=new Room("Anna","Ben","Cleo");
            var down=new[]{ new BadLink(1,weather),new BadLink(2,weather),new BadLink(3,weather) };
            var up=new[]{ new BadLink(4,weather),new BadLink(5,weather),new BadLink(6,weather) };
            var read=new List<string>[]{ new(),new(),new() };
            var said=new List<string>();
            var w=new CrewWire();
            int asked=0;
            for(int tick=0;tick<15*400;tick++)
            {
                double now=tick/15d;
                room.Now=now;
                room.Given.Clear();
                room.Tick();
                if(now<360 && tick%25<3)
                {
                    int who=tick%25;
                    up[who].Send(now,ChatWire.Encode(new ChatWire.Say { Number=(65500+tick/25)&65535,Channel=G,Text=$"{who}:{tick/25}" }));
                    asked++;
                }
                for(int who=0;who<3;who++)
                    while(up[who].Receive(now,out var packet))
                    {
                        ChatWire.Open(w,packet,out _);
                        var say=new ChatWire.Say();
                        say.Walk(w);
                        // A second copy, as after a resend, must not be said again.
                        for(int copy=0;copy<2;copy++)
                            if(room.Hall.Say(who,say,now,out var receipt) && receipt.Result==ChatResult.Said) said.Add(say.Text);
                    }
                foreach(var (reader,line) in room.Given) down[reader].Send(now,ChatWire.Encode(line));
                for(int who=0;who<3;who++)
                    while(down[who].Receive(now,out var packet))
                    {
                        ChatWire.Open(w,packet,out _);
                        var line=new ChatWire.Line();
                        line.Walk(w);
                        read[who].Add(line.Text);
                    }
            }
            bool Right(int who) => read[who].SequenceEqual(said.Where(t=>t[0]!=(char)('0'+who)));
            verify(said.Count>200 && said.Distinct().Count()==said.Count && Right(0) && Right(1) && Right(2),
                $"{said.Count} of {asked} lines over links with loss and delay arrive once and in one order for all");
        }

        static readonly Func<ChatComposer,int,string> Send=(c,listeners)=>c.Send(listeners,false,false,5,1000,out _);

        static void Drafts()
        {
            void Is(ChatComposer c,int channel,string text,string what)
            {
                if(c.Channel!=channel || c.Text!=text) throw new InvalidOperationException($"{what}: {ChatText.Names[c.Channel]} \"{c.Text}\"");
            }
            var c=new ChatComposer();
            c.Begin(P);
            c.Typed("wrong place",11);
            c.Go(G); Is(c,G,"wrong place","Tab carries the text");
            c.Go(N); Is(c,N,"wrong place","over several tabs");
            c.Typed("wrong place now",15);
            c.Go(P); Is(c,P,"wrong place now","picked up again");
            c.Go(N);
            c.Close(); c.Begin(N); Is(c,N,"wrong place now","the draft stays where it was closed");
            verify(c.Draft(P)=="" && c.Draft(G)=="","text taken along leaves nothing behind");

            c=new ChatComposer();
            c.Begin(S); c.Typed("ship draft",10); c.Close();
            c.Begin(P); // Opened somewhere else: the text comes along and shows.
            Is(c,P,"ship draft","opening on another channel");
            c.Go(S);
            c.Close();
            c.Begin(S); c.Close();
            c=new ChatComposer();
            c.Return(G,"global draft","");
            c.Begin(N); c.Typed("near",4);
            c.Go(S); c.Go(P); c.Go(G);
            Is(c,G,"global draft","a tab with its own draft shows that");
            c.Go(N); Is(c,N,"near","and the carried text comes back");
            c.Go(G); c.Typed("global draft!",13);
            verify(c.Draft(N)=="near" && c.Draft(G)=="global draft!" && c.Draft(S)=="" && c.Draft(P)=="","typing sends the carried text home, and no draft was overwritten");

            c.Go(N);
            c.Typed("/g",2);
            verify(c.Aim==G && c.Channel==N,"a complete slash word lights its tab before anything is sent");
            c.Typed("/g ",3);
            verify(c.Channel==G && c.Text=="" && c.Caret==0 && c.Note.Contains("under Up"),"a space takes the word away and says where the older draft went");
            c.Key(KeyCode.UpArrow,'\0',false,false,true,true);
            verify(c.Text=="global draft!","Up brings that draft back");
            c.Typed("/p on my way",12);
            verify(c.Channel==P && c.Text=="on my way" && Send(c,2)=="on my way" && c.Channel==P && c.Text=="","a pasted line with its word goes to that channel, and the channel stays");
            c.Typed("/w Anna the code",16);
            verify(Send(c,2)==null && c.Text=="/w Anna the code" && c.Note.StartsWith("No channel is called /w."),"an unknown slash word is never sent");
            c.Typed(" /w Anna",8);
            verify(Send(c,2)=="/w Anna","a space in front sends it as it is");
            c.Typed("anyone?",7);
            verify(Send(c,0)==null && c.Text=="anyone?" && c.Note.Contains("Nobody would hear"),"an empty channel keeps the text and says so");
            c.Return(P,"lost line","This may not have arrived.");
            verify(c.Text=="anyone?" && c.Note.Contains("under Up"),"a line that comes back never replaces a draft");
            c.Go(S); c.Go(N);
            c.Typed("",0);
            c.Close();
            c.Return(N,"too quick","Too fast. Ready in 2 s.");
            c.Begin(N);
            verify(c.Text=="too quick" && c.Note=="Too fast. Ready in 2 s.","a line refused after the chat was closed waits there with the reason");
            c.Typed("",0);
            c.Close();
            c.Return(G,"far away","This may not have arrived.");
            c.Begin(N);
            verify(c.Text=="" && c.Draft(G)=="far away" && c.Note.Contains("on the Global tab"),"and names its tab when the chat opens on another");
            c.Go(G); c.Typed("",0); c.Go(N);
            verify(c.Send(1,false,false,5,1000,out bool empty)==null && empty,"Enter without text only closes");
            c.Typed("hi \U0001F600",5);
            verify(c.Text=="hi " && c.Note.Contains("text only"),"an emoji is left out with a note");
            c.Typed("one",3); Send(c,1); c.Typed("two",3); Send(c,1); c.Typed("three",5); Send(c,1); c.Typed("four",4);
            verify(Send(c,1)==null || c.Text=="" ,"limits are counted while writing");
            verify(c.Note.Contains("Too fast. Ready in") && c.Text=="four","too fast keeps the text and says how long");
        }

        static void GlobalRetry()
        {
            var room=new Room("Pilot A","Pilot B") { Now=1000 };
            var c=new ChatComposer();
            const double every=ChatPace.WideEvery;
            string SendGlobal(int number)
            {
                string text=c.Send(1,false,!room.Hall.GlobalOn,every,room.Now,out _);
                if(text!=null) c.NumberGlobal(text,number);
                return text;
            }

            c.Begin(G);
            c.Typed("ready",5);
            string first=SendGlobal(1);
            c.Close();
            room.Hall.GlobalOn=false;
            var off=room.Say(0,G,first,1);
            c.Answer(off,G,first,every);
            c.Begin(G);
            verify(off.Result==ChatResult.Off && room.Given.Count==0 && c.Text=="ready" &&
                c.Note=="The host has switched Global off.","Global switched off in flight returns the line and reason");
            room.Hall.GlobalOn=true;
            room.Now+=every;
            room.Tick();
            verify(room.Given.Count==0 && c.Text=="ready","switching Global on leaves sending to the pilot");
            string retry=SendGlobal(2);
            verify(retry=="ready","the refused line can be sent again before a minute passes");
            if(retry==null) return;
            var sent=room.Say(0,G,retry,2);
            c.Answer(sent,G,retry,every);
            verify(sent.Result==ChatResult.Said && room.Given.Count==1 && room.Given[0].reader==1 &&
                room.Given[0].line.Text==retry,"the manual retry reaches the other pilot once");

            // Refusing a different line must expose the last confirmed one again.
            c.Typed("later",5);
            string later=SendGlobal(3);
            room.Hall.GlobalOn=false;
            off=room.Say(0,G,later,3);
            c.Answer(off,G,later,every);
            room.Hall.GlobalOn=true;
            verify(SendGlobal(4)==null && c.Note.Contains("Ready in"),"a refusal does not refund pacing");
            room.Now+=every;
            c.Typed("ready",5);
            verify(SendGlobal(4)==null && c.Note=="You just said that.","the confirmed line is still a repeat");

            room.Now+=every;
            c.Typed("first",5);
            string older=SendGlobal(4);
            room.Hall.GlobalOn=false;
            off=room.Say(0,G,older,4);
            room.Hall.GlobalOn=true;
            c.Typed("second",6);
            string newer=SendGlobal(5);
            c.Typed("draft",5);
            c.Answer(off,G,older,every);
            verify(c.Text=="draft" && c.Note.Contains("under Up"),"a late refusal leaves the active draft alone");
            room.Now+=every;
            c.Typed("second",6);
            verify(newer=="second" && SendGlobal(6)==null && c.Note=="You just said that.",
                "an older refusal cannot clear a newer send whose receipt is missing");
        }

        static void Keys()
        {
            var c=new ChatComposer();
            c.Begin(N);
            ChatComposer.Press Key(KeyCode key,char letter='\0',bool shift=false,bool command=false,bool first=true,bool last=true) => c.Key(key,letter,shift,command,first,last);
            verify(Key(KeyCode.Return)==ChatComposer.Press.Used,"the Enter that opened the chat does not send");
            c.Armed=true;
            verify(Key(KeyCode.Return)==ChatComposer.Press.Send && Key(KeyCode.Return)==ChatComposer.Press.Used && Key(KeyCode.None,'\n')==ChatComposer.Press.Used,"a held Enter counts once and never writes a line break");
            c.Armed=true;
            verify(Key(KeyCode.KeypadEnter,command:true)==ChatComposer.Press.SendAndStay,"Command and Enter sends and stays");
            c.Composing=c.Armed=true;
            verify(new[]{KeyCode.Return,KeyCode.Escape,KeyCode.Tab,KeyCode.UpArrow,KeyCode.PageUp}.All(k=>Key(k)==ChatComposer.Press.Text) && c.Channel==N,
                "while a word is put together every key belongs to the input method");
            c.Composing=false;
            Key(KeyCode.Tab); Key(KeyCode.Tab);
            verify(c.Channel==P && Key(KeyCode.Tab,shift:true)==ChatComposer.Press.Used && c.Channel==S,"Tab and Shift Tab step through the channels");
            Key(KeyCode.Tab,shift:true); Key(KeyCode.Tab,shift:true);
            verify(c.Channel==G,"around the end");
            Key(KeyCode.Alpha2,command:true);
            verify(c.Channel==S && Key(KeyCode.Alpha3)==ChatComposer.Press.Text && c.Channel==S,"Command 2 goes straight to Ship, a bare 3 is text");
            verify(Key(KeyCode.Escape)==ChatComposer.Press.Close && Key(KeyCode.PageUp)==ChatComposer.Press.Older && Key(KeyCode.PageDown)==ChatComposer.Press.Newer,"Escape closes and the page keys scroll");
            foreach(var key in new[]{KeyCode.A,KeyCode.C,KeyCode.V,KeyCode.X,KeyCode.LeftArrow,KeyCode.Home,KeyCode.Backspace,KeyCode.Space})
                if(Key(key)!=ChatComposer.Press.Text || Key(key,command:true)!=ChatComposer.Press.Text) throw new InvalidOperationException(key+" never reached the text field");
            c.Typed("first",5); Send(c,1);
            c.Typed("second",6); Send(c,1);
            c.Typed("half",4);
            Key(KeyCode.UpArrow);
            string one=c.Text;
            Key(KeyCode.UpArrow);
            string two=c.Text;
            Key(KeyCode.UpArrow); Key(KeyCode.DownArrow); Key(KeyCode.DownArrow);
            verify(one=="second" && two=="first" && c.Text=="half","Up brings one's own lines back, Down past the newest what was being written");
            foreach(string way in new[]{"typing","Escape","Tab","Enter"})
            {
                c.Typed("unsent "+way,1);
                Key(KeyCode.UpArrow);
                if(way=="typing") c.Typed(c.Text+"!",1);
                else if(way=="Escape") { c.Close(); c.Begin(c.Channel); }
                else if(way=="Tab") c.Go(P);
                // Long enough for any limit.
                else c.Send(1,false,false,5,9000,out _);
                // The line that was sent is the newest.
                if(way=="Enter") Key(KeyCode.UpArrow);
                Key(KeyCode.UpArrow);
                if(c.Text!="unsent "+way) throw new InvalidOperationException($"after Up and {way} the unsent line is gone, \"{c.Text}\"");
                c.Go(S);
                c.Typed("",0);
            }
            verify(true,"a line somebody was writing is still under Up after going on with an older one");
            verify(Key(KeyCode.UpArrow,first:false)==ChatComposer.Press.Text && Key(KeyCode.DownArrow)==ChatComposer.Press.Text && Key(KeyCode.UpArrow,shift:true)==ChatComposer.Press.Text,
                "inside longer text the arrows move the caret");
        }
    }
}
