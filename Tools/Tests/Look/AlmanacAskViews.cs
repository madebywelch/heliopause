using System;
using System.Collections;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        const string Question="What can I lift with the Dray crane?";
        const string Crane="Use the overhead crane in the hold to move cases or lift a trike or a loaded Drover.";
        const string Next="How fast is Dray?";
        sealed class Answers : HttpMessageHandler
        {
            internal int calls;
            internal volatile bool wrongRequest;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                int n=Interlocked.Increment(ref calls);
                string expected=n==7 ? "{\"question\":\""+Next+"\",\"history\":[\""+Question+"\\n"+Crane+"\"]}" :
                    "{\"question\":\""+Question+"\",\"history\":[]}";
                if(request.Headers.Contains("Origin") || request.Method!=HttpMethod.Post ||
                    request.RequestUri.AbsoluteUri!="https://heliopause-almanac.madebywelch.com/ask" ||
                    await request.Content.ReadAsStringAsync()!=expected) wrongRequest=true;
                if(n==1) throw new HttpRequestException();
                if(n==2) await Task.Delay(30000,token);
                string json=n switch
                {
                    3=>"not json",
                    4=>"{\"answer\":\"Try later.\",\"entries\":[\"dray\"]}",
                    5=>"{\"answer\":\"The Almanac does not know that yet.\",\"entries\":[]}",
                    _=>"{\"answer\":\""+Crane+"\",\"suggestions\":[\""+Next+"\",\"How heavy is Dray?\"],\"entries\":[\"dray\"]}"
                };
                return new HttpResponseMessage(n==4?(HttpStatusCode)429:HttpStatusCode.OK){Content=new StringContent(json)};
            }
        }

        static IEnumerator AskAlmanac(Vector3 light)
        {
            game.GetComponent<Instruments>().enabled=true;
            Place(new Vector3(light.x>0?15:-15,0,-4),Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+140);
            var handler=new Answers();
            using var http=new HttpClient(handler);
            var book=game.Book=new Almanac(Resources.Load<TextAsset>("almanac").text,http);
            Resize(1280,800);
            yield return Frames(60);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Tap(Key.F1);
            foreach(char c in Question)
            {
                InputSystem.QueueTextEvent(keys,c);
                InputSystem.Update();
                yield return Frames(1);
                if(book.Waiting || handler.calls!=0) throw new InvalidOperationException("Sent while typing");
            }
            int count=0;
            foreach(string expected in new[]{"Cannot reach","Answer timed out","Answers are unavailable","Answer limit","The Almanac does not know","Use the overhead"})
            {
                yield return Tap(Key.RightArrow);
                if(handler.calls!=count || book.Waiting) throw new InvalidOperationException("Sent before Ask");
                double start=Time.realtimeSinceStartupAsDouble;
                int frame=Time.frameCount;
                yield return Tap(Key.Enter);
                while(book.Waiting && Time.realtimeSinceStartupAsDouble-start<12) yield return Frames(1);
                double elapsed=Time.realtimeSinceStartupAsDouble-start;
                int frames=Time.frameCount-frame;
                if(handler.calls!=++count || handler.wrongRequest || book.Answer?.StartsWith(expected)!=true || book.Count==0)
                    throw new InvalidOperationException("Almanac failed "+expected+" calls "+handler.calls);
                if(count==2 && (frames<30 || elapsed<9.9 || elapsed>10.5)) throw new InvalidOperationException("Almanac blocked or missed timeout");
                Debug.Log($"LOOK Ask {expected} {elapsed:F2}s {frames} frames");
            }
            yield return Frames(5);
            Save("almanac-answer");
            yield return Tap(Key.Enter);
            if(book.Page?.id!="dray") throw new InvalidOperationException("Answer link");
            yield return Tap(Key.Escape);
            if(book.Page!=null || book.Answer==null || handler.calls!=6) throw new InvalidOperationException("Back to answer");
            yield return Tap(Key.RightArrow);
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            while(book.Waiting) yield return Frames(1);
            if(handler.calls!=7 || handler.wrongRequest) throw new InvalidOperationException("Follow-up question");
            yield return Tap(Key.F1);
        }
    }
}
