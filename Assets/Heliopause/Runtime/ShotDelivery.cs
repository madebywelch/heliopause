using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Heliopause
{
    // Carries one report to the service that stores it, and believes only the
    // receipt. The service may be closed: then it says so, and no build changes.
    internal static class ShotDelivery
    {
        const string Endpoint="https://heliopause-reports.madebywelch.com/report";
        // The service refuses more than this for data and picture together.
        internal const int MaxBody=1500000;
        internal enum Outcome { Arrived, Again, Refused }
        internal const string Unconfirmed="Delivery unconfirmed. It may have arrived. Sending it again is safe.";
        static readonly Lazy<HttpClient> service=new(()=>
        {
            var http=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false,UseCookies=false }) { MaxResponseContentBufferSize=16384 };
            http.DefaultRequestHeaders.ExpectContinue=false;
            return http;
        });
        internal static HttpClient Service => service.Value;

        internal static async Task<(Outcome,string)> Send(HttpClient http,byte[] body,CancellationToken token,string address=Endpoint)
        {
            try
            {
                using var hash=SHA256.Create();
                string digest=ShotReport.Hex(hash.ComputeHash(body));
                using var content=new ByteArrayContent(body);
                content.Headers.ContentType=new MediaTypeHeaderValue("application/vnd.heliopause.report");
                using var response=await http.PostAsync(address,content,token).ConfigureAwait(false);
                switch((int)response.StatusCode)
                {
                    case 201:
                        var reply=JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                        // The digest covers the Id as well, it is part of the bytes.
                        return reply["receipt"] is JValue { Type:JTokenType.String } receipt && (string)receipt==digest
                            ? (Outcome.Arrived,"It arrived. Thank you.") : (Outcome.Again,Unconfirmed);
                    case 429: return (Outcome.Again,"Too many reports for now. Try again later.");
                    case 503: return (Outcome.Again,"Reports cannot be taken right now. Try again later.");
                    case 507: return (Outcome.Again,"There is no room for more reports right now. Try again another day.");
                    case 400 or 409 or 413 or 415: return (Outcome.Refused,"The service did not accept this report. The screenshot stays in Shots.");
                    default: return (Outcome.Again,Unconfirmed);
                }
            }
            catch(HttpRequestException error) { return (Outcome.Again,Unreached(error) ? "No connection to the report service. Nothing was sent." : Unconfirmed); }
            catch(Exception error) when(error is OperationCanceledException or JsonException) { return (Outcome.Again,Unconfirmed); }
        }

        // Only what fails before the first byte of the report proves that nothing left.
        static bool Unreached(Exception error)
        {
            for(;error!=null;error=error.InnerException)
                if(error is WebException { Status:WebExceptionStatus.NameResolutionFailure or WebExceptionStatus.ConnectFailure or
                    WebExceptionStatus.ProxyNameResolutionFailure or WebExceptionStatus.TrustFailure or WebExceptionStatus.SecureChannelFailure } or
                    SocketException { SocketErrorCode:SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData or SocketError.ConnectionRefused })
                    return true;
            return false;
        }
    }

    public sealed partial class Snapshots
    {
        const float SendPatience=60;
        // The first Send freezes the bytes. Every later one repeats them, so the
        // service knows a report that it already has.
        byte[] frozen;
        Task<(ShotDelivery.Outcome how,string said)> delivery;
        CancellationTokenSource stop;
        double giveUp;
        internal HttpClient Client;
        internal bool Sending => delivery!=null;
        internal bool Frozen => frozen!=null || Arrived;
        internal bool Arrived { get; private set; }
        internal bool Refused { get; private set; }
        internal string Said { get; private set; }
        internal bool CanSend => SafeReview && !Sending && !Arrived && !Refused && (Frozen || Problem(Note)=="");

        internal bool Send()
        {
            if(!CanSend) return false;
            frozen??=Report.Write(Note,Image.Span);
            if(frozen==null) return false;
            Said="Sending. If you stop now, it may arrive all the same.";
            giveUp=Time.realtimeSinceStartupAsDouble+SendPatience;
            stop=new CancellationTokenSource();
            var (http,body,token)=(Client??ShotDelivery.Service,frozen,stop.Token);
            delivery=Task.Run(()=>ShotDelivery.Send(http,body,token));
            return true;
        }

        internal void StopSending()
        {
            if(!Sending) return;
            stop.Cancel();
            EndSending();
            Said=ShotDelivery.Unconfirmed;
        }

        void EndSending()
        {
            stop.Dispose();
            stop=null;
            delivery=null;
        }

        void PollDelivery()
        {
            if(!Sending) return;
            if(!delivery.IsCompleted)
            {
                if(Time.realtimeSinceStartupAsDouble>=giveUp) StopSending();
                return;
            }
            var (how,said)=delivery.IsCompletedSuccessfully ? delivery.Result : (ShotDelivery.Outcome.Again,ShotDelivery.Unconfirmed);
            EndSending();
            Said=said;
            Arrived=how==ShotDelivery.Outcome.Arrived;
            Refused=how==ShotDelivery.Outcome.Refused;
            if(!Arrived) return;
            frozen=null;
            Note="";
        }

        void ForgetDelivery()
        {
            StopSending();
            frozen=null;
            Said=null;
            Arrived=Refused=false;
        }
    }
}
