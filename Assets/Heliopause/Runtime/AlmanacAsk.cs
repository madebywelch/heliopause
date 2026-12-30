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

namespace Heliopause
{
    internal sealed partial class Almanac
    {
        readonly HttpClient client;
        readonly List<string> turns=new();
        string[] suggestions=Array.Empty<string>();
        int choice=-1;
        float nextTop;
        Rect NextBox(int i) => new(376,nextTop+46*i,676,40);
        bool askSelected;
        internal string Answer { get; private set; }
#if HELIOPAUSE_STEAM
        static bool Online => false;
        internal bool Waiting => false;
        void Ask() { }
        void StopAsk() { }
        void PollAnswer() { }
#else
        static bool Online => true;
        const string Endpoint="https://heliopause-almanac.madebywelch.com/ask";
        const string Offline="Cannot reach the Almanac. Search still works.";
        const string Limited="Answer limit reached. Try these entries.";
        static readonly Lazy<HttpClient> service=new(()=>new HttpClient(new HttpClientHandler
            { AllowAutoRedirect=false,UseCookies=false }) { MaxResponseContentBufferSize=16384 });
        const string Unavailable="Answers are unavailable right now. Try these entries.";
        const string TimedOut="Answer timed out. Search still works.";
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

        void Ask()
        {
            string question=query.Trim();
            if(Waiting || question.Length==0) return;
            keys=false;
            Filter(question);
            // A whole question rarely matches the exact local filter. Keep the closest entries available.
            if(Count==0)
            {
                var terms=question.Split(new[]{' ','?','.',',','!'},StringSplitOptions.RemoveEmptyEntries)
                    .Where(t=>t.Length>2).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                results.AddRange(entries.Select(e=>(entry:e,hits:terms.Count(t=>e.Search.Contains(t,StringComparison.OrdinalIgnoreCase))))
                    .Where(x=>x.hits>0).OrderByDescending(x=>x.hits).Select(x=>x.entry));
            }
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
                Answer=TimedOut;
                return;
            }
            if(!pending.IsCompleted) return;
            var (text,ids,next)=pending.IsCompletedSuccessfully ? pending.Result : (Unavailable,null,null);
            StopAsk();
            Answer=string.Join(" ",text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
            if(ids==null) return;
            var sources=ids.Distinct().Select(id=>entries.FirstOrDefault(e=>e.id==id)).Where(e=>e!=null).ToArray();
            if(sources.Length==0)
            {
                if(ids.Length>0 || text!="The Almanac does not know that yet." && text!=Unavailable && text!=Limited) Answer=Unavailable;
                return;
            }
            if(next!=null)
            {
                suggestions=next;
                string turn=query+"\n"+Answer;
                if(turn.Length>600) turn=turn[..(char.IsHighSurrogate(turn[599])?599:600)];
                if(turns.Count==3) turns.RemoveAt(0);
                turns.Add(turn);
            }
            results.Clear();
            results.AddRange(sources);
            row=0;
        }
#endif
    }
}
