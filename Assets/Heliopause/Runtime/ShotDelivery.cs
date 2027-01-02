using System;
using System.IO;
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
        const string Endpoint="https://reports.playheliopause.com/report";
        // The service refuses more than this for data and picture together.
        internal const int MaxBody=1500000;
        internal enum Outcome { Arrived, Again, Refused }
        internal const string Queued="Report saved. We’ll send it automatically later.";
        internal const string Unconfirmed="No receipt. It may have arrived. Retrying is safe.";
        static readonly Lazy<HttpClient> service=new(()=>
        {
            var http=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false,UseCookies=false }) { MaxResponseContentBufferSize=16384 };
            http.DefaultRequestHeaders.ExpectContinue=false;
            return http;
        });
        internal static HttpClient Service => service.Value;

        internal static async Task<(Outcome,string,TimeSpan)> Send(HttpClient http,byte[] body,CancellationToken token,string address=Endpoint)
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
                            ? (Outcome.Arrived,"It arrived. Thank you.",TimeSpan.Zero) : (Outcome.Again,Unconfirmed,TimeSpan.FromMinutes(1));
                    case 429:
                        var retry=response.Headers.RetryAfter;
                        var wait=retry?.Delta ?? (retry?.Date-DateTimeOffset.UtcNow) ?? TimeSpan.FromMinutes(1);
                        return (Outcome.Again,Queued,wait>TimeSpan.Zero?wait:TimeSpan.FromSeconds(1));
                    case 503: return (Outcome.Again,"Reports are closed for now. Try again later.",TimeSpan.FromMinutes(5));
                    case 507: return (Outcome.Again,"There is no room for more reports right now. Try again another day.",TimeSpan.FromHours(1));
                    case 400 or 409 or 413 or 415: return (Outcome.Refused,"The service did not accept this report. The screenshot stays in Shots.",TimeSpan.Zero);
                    default: return (Outcome.Again,Unconfirmed,TimeSpan.FromMinutes(1));
                }
            }
            catch(HttpRequestException error) { return (Outcome.Again,Unreached(error) ? "No connection to the report service." : Unconfirmed,TimeSpan.FromMinutes(1)); }
            catch(Exception error) when(error is OperationCanceledException or JsonException) { return (Outcome.Again,Unconfirmed,TimeSpan.FromMinutes(1)); }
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
        // Only Send moves the draft into the outbox. Keep the exact reviewed
        // bytes and Id until the receiver confirms them, even across restarts.
        static string Outbox => Path.Combine(Path.GetDirectoryName(Folder),"ReportOutbox");
        byte[] frozen;
        string reviewed,head;
        bool scanned;
        DateTime retryAt;
        Task<(ShotDelivery.Outcome how,string said,TimeSpan delay)> delivery;
        CancellationTokenSource stop;
        double giveUp;
        internal HttpClient Client;
        internal bool Sending => reviewed!=null && reviewed==head && delivery!=null;
        internal bool Queued => reviewed!=null && !Sending;
        internal bool Frozen => frozen!=null || Arrived || reviewed!=null;
        internal bool Arrived { get; private set; }
        internal bool Refused { get; private set; }
        internal string Said { get; private set; }
        internal bool CanSend => SafeReview && reviewed==null && !Arrived && !Refused && (Frozen || NoteIssue=="");

        string[] Entries()
        {
            if(!Directory.Exists(Outbox)) return Array.Empty<string>();
            var paths=Directory.GetFiles(Outbox,"*.report");
            Array.Sort(paths,StringComparer.Ordinal);
            return paths;
        }

        internal bool Send()
        {
            if(!CanSend) return false;
            var bytes=frozen??Report.Write(Note,Image.Span);
            if(!Keep(bytes,true)) return false;
            frozen=bytes;
            if(!string.IsNullOrWhiteSpace(Note) && !Publish(ShotPath+".txt",writer=>writer.Write(Strict.GetBytes(Note))))
                return false;
            try
            {
                Directory.CreateDirectory(Outbox);
                var entries=Entries();
                long next=DateTime.UtcNow.Ticks;
                if(entries.Length>0) next=Math.Max(next,long.Parse(Path.GetFileNameWithoutExtension(entries[^1]))+1);
                string path=Path.Combine(Outbox,next.ToString("D19")+".report");
                File.Move(PendingPath,path);
                pendingFrame=-1;
                reviewed=path;
                Said=ShotDelivery.Queued;
                scanned=false;
                PollDelivery();
                return true;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or FormatException or OverflowException)
            {
                Said="Could not queue the report. Check disk space and try again.";
                return false;
            }
        }

        internal void StopSending()
        {
            if(!Sending) return;
            try { File.Move(head,PendingPath); }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {
                Said="Could not stop sending.";
                return;
            }
            pendingFrame=-1;
            stop.Cancel();
            EndSending();
            reviewed=head=null;
            scanned=false;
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
            if(delivery==null && ((scanned && head==null) || DateTime.UtcNow<retryAt)) return;
            try
            {
                if(delivery==null)
                {
                    if(head==null)
                    {
                        var entries=Entries();
                        scanned=true;
                        if(entries.Length==0) return;
                        head=entries[0];
                        // A future modification time records Retry-After across launches.
                        retryAt=File.GetLastWriteTimeUtc(head);
                        if(DateTime.UtcNow<retryAt) return;
                    }
                    using var reader=new BinaryReader(File.OpenRead(head));
                    bool valid=reader.BaseStream.Length>5 && reader.BaseStream.Length<=ShotDelivery.MaxBody+5 &&
                        reader.ReadInt32()>0 && reader.ReadBoolean();
                    if(!valid)
                    {
                        reader.Dispose();
                        File.Move(head,head+".invalid");
                        head=null;
                        scanned=false;
                        return;
                    }
                    byte[] body=reader.ReadBytes(ShotDelivery.MaxBody);
                    giveUp=Time.realtimeSinceStartupAsDouble+SendPatience;
                    stop=new CancellationTokenSource();
                    var (http,token)=(Client??ShotDelivery.Service,stop.Token);
                    delivery=Task.Run(()=>ShotDelivery.Send(http,body,token));
                    if(head==reviewed) Said="Sending. If you stop now, it may arrive all the same.";
                    return;
                }
                if(!delivery.IsCompleted)
                {
                    if(Time.realtimeSinceStartupAsDouble<giveUp) return;
                    stop.Cancel();
                }
                var (how,said,delay)=delivery.IsCompletedSuccessfully ? delivery.Result :
                    (ShotDelivery.Outcome.Again,ShotDelivery.Queued,TimeSpan.FromMinutes(1));
                EndSending();
                if(how==ShotDelivery.Outcome.Again)
                {
                    if(head==reviewed) Said=ShotDelivery.Queued;
                    retryAt=DateTime.UtcNow+delay;
                    File.SetLastWriteTimeUtc(head,retryAt);
                    return;
                }
                if(how==ShotDelivery.Outcome.Arrived) File.Delete(head);
                else File.Move(head,head+".refused");
                if(head==reviewed)
                {
                    reviewed=null;
                    Said=said;
                    Arrived=how==ShotDelivery.Outcome.Arrived;
                    Refused=!Arrived;
                    if(Arrived) { frozen=null; Note=""; }
                }
                head=null;
                scanned=false;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {
                if(reviewed!=null) Said=ShotDelivery.Queued;
                retryAt=DateTime.UtcNow.AddMinutes(1);
            }
        }

        // One slot per local profile, separate from journey saves and numbered shots.
        // Write before posting so even a quit during the request leaves the exact retry.
        static string PendingPath => Path.Combine(Path.GetDirectoryName(Folder),"Pending.report");
        // Layout, input and repaint all ask about the same button. Probe once
        // per frame unless we write or remove a draft in between.
        int pendingFrame=-1;
        bool pendingReport;
        internal bool Pending
        {
            get
            {
                if(pendingFrame!=Time.frameCount)
                {
                    pendingReport=File.Exists(PendingPath);
                    pendingFrame=Time.frameCount;
                }
                return pendingReport;
            }
        }

        bool Keep(byte[] bytes,bool sent)
        {
            pendingFrame=-1;
            return Publish(PendingPath,writer=>
            {
                if(bytes==null || bytes.Length>ShotDelivery.MaxBody) throw new IOException();
                writer.Write(number);
                writer.Write(sent);
                writer.Write(bytes);
            });
        }

        bool Publish(string path,Action<BinaryWriter> write)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var writer=new BinaryWriter(File.Create(path+".tmp"))) write(writer);
                if(File.Exists(path)) File.Replace(path+".tmp",path,null);
                else File.Move(path+".tmp",path);
                return true;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {
                try { File.Delete(path+".tmp"); }
                catch(Exception cleanup) when(cleanup is IOException or UnauthorizedAccessException) { }
                Said="Could not save the report. Check disk space and try again.";
                return false;
            }
        }

        internal bool RemovePending()
        {
            pendingFrame=-1;
            try { File.Delete(PendingPath); return true; }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {
                Said="Could not delete the local report.";
                return false;
            }
        }

        bool Restore()
        {
            using var reader=new BinaryReader(File.OpenRead(PendingPath));
            int shot=reader.ReadInt32();
            bool sent=reader.ReadBoolean();
            byte[] body=reader.ReadBytes(ShotDelivery.MaxBody+1);
            int split=Array.IndexOf(body,(byte)'\n');
            if(body.Length>ShotDelivery.MaxBody || split is <=0 or >ShotReport.MaxText) return false;
            using var json=new JsonTextReader(new StringReader(Strict.GetString(body,0,split))) { DateParseHandling=DateParseHandling.None };
            var facts=JObject.Load(json);
            var schema=ShotReport.Schema();
            if(json.Read() || !ShotReport.Fits(facts,schema,schema)) return false;
            string note=(string)facts["Note"];
            if(Problem(note)!="") return false;
            var jpeg=body.AsSpan(split+1).ToArray();
            var info=facts["Picture"];
            using var hash=SHA256.Create();
            if(jpeg.Length!=(int)info["Bytes"] || ShotReport.Hex(hash.ComputeHash(jpeg))!=(string)info["Sha256"]) return false;
            var picture=new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                if(!picture.LoadImage(jpeg,true) || picture.width!=(int)info["Width"] || picture.height!=(int)info["Height"]) return false;
                facts.Remove("Note");
                Report=new ShotReport(facts,schema);
                number=shot;
                Note=note;
                Image=jpeg;
                frozen=sent?body:null;
                Said=sent?"No receipt yet. Retrying is safe.":null;
                Preview=picture;
                source=null;
                until=0;
                return true;
            }
            finally { if(!Reviewing) Destroy(picture); }
        }

        void ForgetDelivery()
        {
            reviewed=null;
            frozen=null;
            Said=null;
            Arrived=Refused=false;
        }
    }
}
