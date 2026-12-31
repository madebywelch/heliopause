using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using static Heliopause.CabinLight;
using Step=Heliopause.Instruments.MenuStep;

namespace Heliopause
{
    public sealed partial class Hands
    {
        internal bool AskPressed => OnPad && pad!=null &&
            Control(pad,game.Settings.Physical(Ctx.Menu,Btn.Triangle))?.wasPressedThisFrame==true;
    }

    internal sealed partial class Almanac
    {
        readonly HttpClient client;
        readonly List<string> turns=new();
        internal string Answer { get; private set; }
#if HELIOPAUSE_STEAM
        static bool Online => false;
        internal bool Waiting => false;
        void Ask(string question) { }
        void StopAsk() { }
        void PollAnswer() { }
#else
        static bool Online => true;
        const string Endpoint="https://playheliopause.com/almanac/ask";
        const string Offline="Cannot reach the Almanac. These entries work offline.";
        const string Limited="Answer limit reached. Try these entries.";
        static readonly Lazy<HttpClient> service=new(()=>new HttpClient(new HttpClientHandler
            { AllowAutoRedirect=false,UseCookies=false }) { MaxResponseContentBufferSize=16384 });
        const string Unavailable="Answers are unavailable right now. Try these entries.";
        const string TimedOut="Answer timed out after 10 seconds. Try these entries.";
        CancellationTokenSource cancel;
        Task<(string text,string[] ids,string[] next)> pending;
        double deadline;
        internal bool Waiting => pending!=null;

        static async Task<(string,string[],string[])> Send(HttpClient http,string question,List<string> history,CancellationToken token)
        {
            try
            {
                string json=JsonConvert.SerializeObject(new { question,history });
                while(history.Count>0 && Encoding.UTF8.GetByteCount(json)>2048)
                {
                    history.RemoveAt(0);
                    json=JsonConvert.SerializeObject(new { question,history });
                }
                using var body=new StringContent(json,Encoding.UTF8,"application/json");
                using var response=await http.PostAsync(Endpoint,body,token).ConfigureAwait(false);
                bool limited=(int)response.StatusCode==429;
                if(!limited && response.StatusCode!=HttpStatusCode.OK) return (Unavailable,null,null);
                var reply=JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                if(reply["answer"]?.Type!=JTokenType.String || reply["entries"] is not JArray links ||
                    links.Any(id=>id.Type!=JTokenType.String)) return (Unavailable,null,null);
                string text=((string)reply["answer"]).Trim();
                if(text.Length is 0 or >900 || text.Contains('<') || text.Contains('>') || text.Contains("://"))
                    return (Unavailable,null,null);
                var next=!limited && reply["suggestions"] is JArray questions && questions.Count==2 &&
                    questions.All(q=>q.Type==JTokenType.String && ((string)q).Length is >0 and <=80)
                    ? questions.Values<string>().ToArray() : null;
                return (limited?Limited:text,links.Values<string>().ToArray(),next);
            }
            catch(OperationCanceledException) { return (TimedOut,null,null); }
            catch(HttpRequestException) { return (Offline,null,null); }
            catch(JsonException) { return (Unavailable,null,null); }
        }

        void Ask(string question)
        {
            question=question.Trim();
            if(Waiting || question.Length==0) return;
            keys=false;
            talk.Draft="";
            talk.Question=question;
            talk.Focus=0;
            Answer=null;
            scroll=0;
            forward.Clear();
            Match(question);
            // A whole question rarely matches the exact local filter. Keep the closest entries available.
            if(Count==0)
            {
                var terms=question.Split(new[]{' ','?','.',',','!'},StringSplitOptions.RemoveEmptyEntries)
                    .Select(t=>t.ToLowerInvariant())
                    .Where(t=>t.Length>2 && t is not ("the" or "how" or "what" or "can" or "where" or "does" or "are" or "with"))
                    .Distinct().ToArray();
                results.AddRange(entries.Select(e=>(entry:e,hits:terms.Count(t=>e.Search.Contains(t,StringComparison.OrdinalIgnoreCase))))
                    .Where(x=>x.hits>0).OrderByDescending(x=>x.hits)
                    .ThenByDescending(x=>x.entry==talk.Topic).Select(x=>x.entry));
            }
            if(Count==0) results.Add(talk.Topic);
            deadline=Time.realtimeSinceStartupAsDouble+10;
            cancel=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var token=cancel.Token;
            var history=new List<string>(turns);
            pending=Task.Run(()=>Send(client??service.Value,question,history,token));
        }

        void StopAsk()
        {
            if(!Waiting) return;
            cancel.Cancel();
            cancel.Dispose();
            pending=null;
        }

        void PollAnswer()
        {
            if(!Waiting) return;
            if(Time.realtimeSinceStartupAsDouble>=deadline)
            {
                StopAsk();
                Finish(TimedOut);
                return;
            }
            if(!pending.IsCompleted) return;
            var (text,ids,next)=pending.IsCompletedSuccessfully ? pending.Result : (Unavailable,null,null);
            StopAsk();
            text=string.Join(" ",text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
            if(ids==null) { Finish(text); return; }
            var sources=ids.Distinct().Select(id=>entries.FirstOrDefault(e=>e.id==id)).Where(e=>e!=null).ToArray();
            if(sources.Length==0)
            {
                Finish(ids.Length==0 && (text=="The Almanac does not know that yet." || text==Limited)?text:Unavailable);
                return;
            }
            results.Clear();
            results.AddRange(sources);
            Finish(text,next,text!=Limited);
            if(next!=null)
            {
                string turn=talk.Question+"\n"+Answer;
                if(turn.Length>600) turn=turn[..(char.IsHighSurrogate(turn[599])?599:600)];
                if(turns.Count==3) turns.RemoveAt(0);
                turns.Add(turn);
            }
        }
#endif
        sealed class Conversation
        {
            internal Entry Topic;
            internal string[] Starters;
            internal string Draft="",Question;
            internal int Focus;
            internal bool OnLeft=true;
            internal float Reveal;
        }

        sealed class Reply
        {
            internal string Question,Text;
            internal Entry[] Cards;
            internal string[] Next;
            internal bool Cited;
        }

        Expedition reader;
        Conversation talk;
        readonly List<Reply> replies=new();
        bool Talking => Page==null && talk!=null;
        static Key AskKey => CloseKey==Key.F3?Key.F6:Key.F3;
        static bool AskShortcut(Hands k) => k.OnPad ? k.AskPressed :
            Keyboard.current?[AskKey].wasPressedThisFrame==true;

        void StartTalk()
        {
            var topic=Page??context;
            string draft=Page==null?query:"";
            bool stock=topic?.name is "Building stock" or "Soil press" ||
                reader!=null && !reader.AtTitle && reader.Build?.Stock==0;
            bool furnace=topic?.name=="Furnace";
            Depart();
            keys=false;
            talk=new Conversation {
                Draft=draft,Topic=furnace?topic:(Named(stock?"Soil press":"First home")??entries[0]),
                Starters=furnace?new[]{"How do I turn ore into bars?","How much power does a furnace need?","How do I send bars to a printer?"}:
                    stock?new[]{"What is building stock?","Where can I get more blocks?","How do I use a soil press?"}:
                    new[]{"What should I do after landing?","How do I find ore?","How do I build my first home?"}
            };
            if(replies.Count>0) Answer=replies[^1].Text;
        }

        void Finish(string text,string[] next=null,bool cited=false)
        {
            Answer=text;
            if(replies.Count==6) replies.RemoveAt(0);
            replies.Add(new Reply { Question=talk.Question,Text=text,Cited=cited,
                Cards=(cited?results.AsEnumerable():results.Take(4)).ToArray(),Next=next??Array.Empty<string>() });
            talk.OnLeft=false;
            talk.Focus=0;
            talk.Reveal=cited?Time.unscaledTime:float.NegativeInfinity;
            scroll=0;
        }

        static Rect Starter(int i) => new(26,440+66*i,428,58);
        static readonly Rect ThreadBox=new(500,106,704,534);
        readonly List<Rect> actions=new();
        bool revealing;
        bool InputTalk(Hands k,Step step,Vector2 point,bool click)
        {
            if(Waiting)
            {
                if(step==Step.Back || click && (Return.Contains(point) || AskBox.Contains(point)))
                {
                    StopAsk();
                    talk.Draft=talk.Question;
                    Answer=replies.Count>0?replies[^1].Text:null;
                }
                else PollAnswer();
                return true;
            }
            if(step==Step.Back || click && Return.Contains(point)) return false;
            if(click && AskBox.Contains(point) || !keys && AskShortcut(k))
            {
                if(!string.IsNullOrWhiteSpace(talk.Draft)) Ask(talk.Draft);
                else if(talk.OnLeft && !keys) Ask(talk.Starters[talk.Focus]);
                else { talk.OnLeft=true; talk.Focus=0; keys=false; }
                return true;
            }
            if(!keys && forward.Count>0 && (step==Step.LastPage || click && Ahead.Contains(point)))
                return JourneyInput(k,step,point,click);
            if(keys || step==Step.NextPage || k.Down(Act.Erase)) return false;
            bool use=step==Step.Use || click && ReadBox.Contains(point);
            if(revealing && (use || click && ThreadBox.Contains(point)))
            {
                talk.Reveal=float.NegativeInfinity;
                revealing=false;
                return true;
            }
            if(use && !string.IsNullOrWhiteSpace(talk.Draft)) { Ask(talk.Draft); return true; }
            float delta=k.Wheel*52+k.Borrow().y*Time.unscaledDeltaTime*630;
            if(Keyboard.current?.pageUpKey.wasPressedThisFrame==true) delta+=400;
            if(Keyboard.current?.pageDownKey.wasPressedThisFrame==true) delta-=400;
            scroll=Mathf.Clamp(scroll+delta,0,limit);
            if(click)
            {
                for(int i=0;i<3;i++) if(Starter(i).Contains(point)) { Ask(talk.Starters[i]); return true; }
                if(!ThreadBox.Contains(point)) return true;
                int index=actions.FindIndex(box=>box.Contains(point-ThreadBox.position));
                if(index<0) return true;
                talk.OnLeft=false;
                talk.Focus=index;
                use=true;
            }
            if(step==Step.Less) { talk.OnLeft=true; talk.Focus=0; }
            if(step==Step.More && actions.Count>0) { talk.OnLeft=false; talk.Focus=0; }
            if(step is Step.Up or Step.Down)
                talk.Focus=Mathf.Clamp(talk.Focus+(step==Step.Up?-1:1),0,talk.OnLeft?2:Math.Max(0,actions.Count-1));
            if(talk.OnLeft)
            {
                if(use) Ask(talk.Starters[talk.Focus]);
                return true;
            }
            if(talk.Focus>=actions.Count || replies.Count==0) return true;
            var box=actions[talk.Focus];
            if(step is Step.Up or Step.Down or Step.More)
                scroll=Mathf.Clamp(scroll+Mathf.Max(0,box.yMax-ThreadBox.height)+Mathf.Min(0,box.y),0,limit);
            if(use)
            {
                var reply=replies[^1];
                if(talk.Focus<reply.Cards.Length) Visit(reply.Cards[talk.Focus],0);
                else Ask(reply.Next[talk.Focus-reply.Cards.Length]);
            }
            return true;
        }

        void DrawTalk(Hands k,Func<Btn,string> sign,Action<Rect,string,Color,int> label,
            Action<Rect,string,bool,bool> button)
        {
            Fill(new Rect(474,108,1,528),Rule);
            if(keys)
            {
                Text(26,136,420,"Keyboard",20,Porcelain);
                for(int i=0;i<Letters.Length;i++)
                    button(KeyBox(i),Letters[i]==' '?"_":Letters[i].ToString(),i==letter,false);
            }
            else
            {
                Text(26,136,428,talk.Topic.name,23,Porcelain);
                Photo(talk.Topic.hero,new Rect(26,178,428,206),Height);
                Text(26,398,428,"Questions to try",19,Sounding);
                for(int i=0;i<3;i++)
                {
                    var r=Starter(i);
                    bool focus=talk.OnLeft && i==talk.Focus && !Waiting && talk.Draft.Length==0;
                    Instruments.KitRow(r,focus,focus || !k.OnPad && r.Contains(Event.current.mousePosition));
                    Text(42,r.y+15,398,talk.Starters[i],17,focus?Cabin:Porcelain);
                }
            }
            actions.Clear();
            revealing=false;
            GUI.BeginGroup(ThreadBox);
            if(replies.Count==0 && !Waiting)
            {
                Text(0,22,700,"Ask the Almanac",30,Porcelain);
                Text(0,76,670,"Choose a question or write your own. Answers come from the online Almanac.",20,Rain,true);
                var section=talk.Topic.sections.FirstOrDefault(s=>s.picture!=null);
                if(section!=null)
                {
                    Photo(section.picture,new Rect(0,160,700,286),ThreadBox.height);
                    Text(0,458,700,talk.Topic.summary,18,Sounding,true);
                }
            }
            else DrawThread(k);
            GUI.EndGroup();
            if(limit>0 && (Waiting || replies.Count>0))
            {
                float h=ThreadBox.height,thumb=h*h/(h+limit);
                Fill(new Rect(1210,106,4,h),Rule);
                Fill(new Rect(1210,106+(h-thumb)*(1-scroll/limit),4,thumb),Sounding);
            }
            if(Waiting) return;
            string hint=keys?k.OnPad?$"{sign(Btn.L1)}   Erase       {sign(Btn.R1)}   Done":"Arrows   Choose       Backspace   Erase       Tab   Done":
                k.OnPad?$"{sign(Btn.R1)}   Keyboard       {Hands.Sign(Btn.RS)}   Scroll       {sign(Btn.Left)} {sign(Btn.Right)}   Switch":
                "Arrows   Choose       Page Up / Down   Scroll       Tab   Keyboard";
            label(!keys && forward.Count>0?new Rect(558,678,456,42):new Rect(378,678,634,42),hint,Rain,16);
            bool read=!talk.OnLeft && replies.Count>0 && talk.Focus<replies[^1].Cards.Length && talk.Draft.Length==0;
            button(ReadBox,(k.OnPad?sign(Btn.Cross):"Enter")+(keys?"   Type":revealing?"   Show all":read?"   Read":"   Ask"),true,false);
        }

        float Lines(string text,int size)
        {
            face.fontSize=size;
            face.wordWrap=true;
            return face.CalcHeight(new GUIContent(text),700);
        }

        void DrawThread(Hands k)
        {
            const float gap=16;
            float height=ThreadBox.height;
            var latest=Waiting?null:replies[^1];
            string question=latest?.Question??talk.Question;
            float answerHeight=Waiting?68:Lines(latest.Text,19);
            float cards=Waiting?0:42+80*((latest.Cards.Length+1)/2)+60*latest.Next.Length;
            float current=Lines(question,21)+gap+answerHeight+cards;
            int past=replies.Count-(Waiting?0:1);
            float before=0;
            for(int i=0;i<past;i++)
                before+=Lines(replies[i].Question,18)+Lines(replies[i].Text,17)+52;
            limit=Mathf.Max(0,before+current-height);
            // Measure from the end so returning from an entry keeps the same part in view.
            face.fontSize=19;
            float visible=(1+Mathf.Floor((Time.unscaledTime-talk.Reveal)*11))*face.lineHeight;
            revealing=!Waiting && visible<answerHeight;
            float y=Mathf.Min(0,height-before-current)+scroll;
            if(revealing) y=Mathf.Max(y,-before);
            for(int i=0;i<past;i++)
            {
                var old=replies[i];
                y=Text(0,y,700,old.Question,18,Sounding,true)+8;
                y=Text(0,y,700,old.Text,17,Rain,true)+20;
                Fill(new Rect(0,y,700,1),Rule);
                y+=24;
            }
            y=Text(0,y,700,question,21,Sounding,true)+gap;
            if(Waiting)
            {
                // A planet and its trailing points orbit a fixed sun.
                Fill(new Rect(26,y+27,8,8),Sounding);
                for(int i=0;i<16;i++)
                {
                    float angle=Time.unscaledTime*2.6f-i*.16f;
                    float size=i==0?7:3;
                    Fill(new Rect(30+22*Mathf.Cos(angle)-size/2,y+31+22*Mathf.Sin(angle)-size/2,size,size),
                        Color.Lerp(Porcelain,Recess,i/16f));
                }
                Text(76,y+17,610,"Waiting for an answer from the Almanac…",19,Porcelain);
                return;
            }
            if(revealing)
            {
                GUI.BeginGroup(new Rect(0,y,700,visible));
                Text(0,0,700,latest.Text,19,Porcelain,true);
                GUI.EndGroup();
                return;
            }
            y=Text(0,y,700,latest.Text,19,Porcelain,true)+14;
            y=Text(0,y,700,latest.Cited?"From the Almanac":"Entries to try",17,Rain)+2;
            bool ActionBox(Rect box)
            {
                bool focus=!keys && !talk.OnLeft && talk.Draft.Length==0 && talk.Focus==actions.Count;
                actions.Add(box);
                Instruments.KitRow(box,focus,focus || !k.OnPad && box.Contains(Event.current.mousePosition));
                return focus;
            }
            for(int i=0;i<latest.Cards.Length;i++)
            {
                var e=latest.Cards[i];
                var box=new Rect(i%2*354,y+i/2*80,346,72);
                bool focus=ActionBox(box);
                Photo(e.hero,new Rect(box.x+9,box.y+6,90,60),height);
                Text(box.x+112,box.y+10,226,e.name,17,focus?Cabin:Porcelain,true);
            }
            y+=80*((latest.Cards.Length+1)/2);
            foreach(string next in latest.Next)
            {
                bool focus=ActionBox(new Rect(0,y,700,54));
                Text(15,y+6,670,next,16,focus?Cabin:Porcelain,true);
                y+=60;
            }
        }
    }
}
