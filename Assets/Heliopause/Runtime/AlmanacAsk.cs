using System;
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
        const string Endpoint="https://heliopause-almanac.madebywelch.com/ask";
        const string Offline="Cannot reach the Almanac. Search still works.";
        const string Unavailable="Answers are unavailable right now. Try these entries.";
        const string Limited="Answer limit reached. Try these entries.";
        const string TimedOut="Answer timed out. Search still works.";
        static readonly Lazy<HttpClient> service=new(()=>new HttpClient(new HttpClientHandler
            { AllowAutoRedirect=false,UseCookies=false }) { MaxResponseContentBufferSize=16384 });
        readonly HttpClient client;
        CancellationTokenSource cancel;
        Task<(string text,string[] ids)> pending;
        double deadline;
        bool askSelected;
        internal string Answer { get; private set; }
        internal bool Waiting => pending!=null;

        static async Task<(string,string[])> Send(HttpClient http,string question,CancellationToken token)
        {
            try
            {
                using var body=new StringContent(JsonConvert.SerializeObject(new { question }),Encoding.UTF8,"application/json");
                using var response=await http.PostAsync(Endpoint,body,token).ConfigureAwait(false);
                bool limited=(int)response.StatusCode==429;
                if(!limited && response.StatusCode!=HttpStatusCode.OK) return (Unavailable,null);
                var reply=JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                if(reply["answer"]?.Type!=JTokenType.String || reply["entries"] is not JArray links ||
                    links.Any(id=>id.Type!=JTokenType.String)) return (Unavailable,null);
                string text=((string)reply["answer"]).Trim();
                if(text.Length is 0 or >900 || text.Contains('<') || text.Contains('>') || text.Contains("://"))
                    return (Unavailable,null);
                return (limited?Limited:text,links.Values<string>().ToArray());
            }
            catch(OperationCanceledException) { return (TimedOut,null); }
            catch(HttpRequestException) { return (Offline,null); }
            catch(JsonException) { return (Unavailable,null); }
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
            pending=Task.Run(()=>Send(client??service.Value,question,token));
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
            var (text,ids)=pending.IsCompletedSuccessfully ? pending.Result : (Unavailable,null);
            StopAsk();
            Answer=string.Join(" ",text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
            if(ids==null) return;
            var sources=ids.Distinct().Select(id=>entries.FirstOrDefault(e=>e.id==id)).Where(e=>e!=null).ToArray();
            if(sources.Length==0)
            {
                if(ids.Length>0 || text!="The Almanac does not know that yet." && text!=Unavailable && text!=Limited) Answer=Unavailable;
                return;
            }
            results.Clear();
            results.AddRange(sources);
            row=0;
        }
    }
}
