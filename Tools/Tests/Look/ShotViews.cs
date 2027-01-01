using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The service that stores reports, and every way it can fail. Nothing here leaves the machine.
        sealed class Mailbox : HttpMessageHandler
        {
            internal readonly List<byte[]> Bodies=new();
            internal volatile string Fault="";
            internal Func<HttpResponseMessage> Next;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                var body=await request.Content.ReadAsByteArrayAsync();
                if(request.Method!=HttpMethod.Post || request.RequestUri.AbsoluteUri!="https://reports.playheliopause.com/report" ||
                    request.Headers.Any() || request.Content.Headers.ContentType.ToString()!="application/vnd.heliopause.report") Fault="a wrong request";
                Bodies.Add(body);
                if(Next!=null) return Next();
                await Task.Delay(30000,token);
                return null;
            }
        }

        // A window that draws the review and takes real clicks.
        sealed class ReviewDesk : EditorWindow
        {
            internal Action Draw;
            internal Vector2 Landed;
            void OnGUI()
            {
                if(Event.current.type==EventType.MouseDown) Landed=Event.current.mousePosition;
                Draw?.Invoke();
            }
        }

        [LookView("report-typing")]
        static IEnumerator ReportTyping(Vector3 spot,Vector3 light)
        {
            const string key="HELIOPAUSE_SAVE_ROOT";
            string root=Environment.GetEnvironmentVariable(key);
            string profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            var ui=game.GetComponent<Instruments>();
            var shots=game.GetComponent<Snapshots>();
            var desk=ScriptableObject.CreateInstance<ReviewDesk>();
            var mail=new Mailbox();
            using var http=new HttpClient(mail);
            Environment.SetEnvironmentVariable(key,profile);
            shots.Client=http;
            try
            {
                ui.enabled=true;
                yield return Frames(6);
                game.SetPaused(true);
                yield return Frames(4);
                shots.Frame();
                for(int i=0;i<600 && !shots.Reviewing;i++) yield return null;
                if(!shots.Reviewing || shots.Frozen || shots.Note!="") throw new InvalidOperationException("No empty report");
                var draw=typeof(Instruments).GetMethod("DrawReview",Instance);
                desk.position=new Rect(0,0,1280,840);
                desk.Draw=()=>draw.Invoke(ui,new object[]{1280f,800f});
                desk.ShowUtility();
                desk.Focus();
                yield return Frames(3);
                // Click inside the empty text area, allowing for the window border.
                foreach(var type in new[]{EventType.MouseDown,EventType.MouseUp})
                    desk.SendEvent(new Event{type=type,button=0,clickCount=1,mousePosition=new Vector2(240,560)});
                const string phrase="the view shook when i landed ";
                string expected="";
                double start=Time.realtimeSinceStartupAsDouble;
                for(int i=0;i<200;i++)
                {
                    while(Time.realtimeSinceStartupAsDouble<start+i/15d) yield return null;
                    char letter=phrase[i%phrase.Length];
                    expected+=letter;
                    desk.SendEvent(new Event{type=EventType.KeyDown,character=letter});
                    desk.Repaint();
                    yield return null;
                    if(!shots.Reviewing || shots.Note!=expected || !shots.CanSend || mail.Bodies.Count!=0)
                        throw new InvalidOperationException($"Report diverged on the frame after character {i+1}");
                }
                Debug.Log($"LOOK report 200 ordered characters checked next frame at 15/s in {Time.realtimeSinceStartupAsDouble-start:F2}s");
            }
            finally
            {
                desk.Close();
                shots.Dismiss(true);
                shots.Client=null;
                Environment.SetEnvironmentVariable(key,root);
                Directory.Delete(profile,true);
            }
        }

        [LookView("report-delivery")]
        static IEnumerator ReportDelivery(Vector3 spot,Vector3 light)
        {
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
            string profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            var ui=game.GetComponent<Instruments>();
            ui.enabled=true;
            game.Settings.numbers=0;
            var shots=game.GetComponent<Snapshots>();
            var mail=new Mailbox();
            using var http=new HttpClient(mail);
            shots.Client=http;
            yield return Frames(6);
            game.SetPaused(true);
            yield return Frames(4);
            shots.Frame();
            for(int i=0;i<600 && !shots.Reviewing;i++) yield return null;
            if(!shots.Reviewing) throw new InvalidOperationException("No review");
            const string words="  The view shook when I landed.\nCafé  ";
            string note=Path.Combine(profile,"Shots","0001.txt");
            shots.Note=words;
            yield return Frames(4);
            HttpResponseMessage Limited()
            {
                var answer=new HttpResponseMessage((HttpStatusCode)429);
                answer.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(5));
                return answer;
            }
            HttpResponseMessage Receipt()
            {
                using var hash=SHA256.Create();
                string digest=string.Concat(hash.ComputeHash(mail.Bodies[0]).Select(x=>x.ToString("x2")));
                return new HttpResponseMessage((HttpStatusCode)201){ Content=new StringContent("{\"receipt\":\""+digest+"\"}") };
            }
            foreach(var (label,reply,message) in new (string,Func<HttpResponseMessage>,string)[]
            {
                ("no-host",()=>throw new HttpRequestException("No host",new WebException("DNS",WebExceptionStatus.NameResolutionFailure)),"No connection"),
                ("closed",()=>new HttpResponseMessage((HttpStatusCode)503),"Reports are closed"),
                ("limit",Limited,"Too many reports. Try again in 5 min."),
                ("timeout",null,"No reply after a minute"),
                ("arrived",Receipt,"It arrived")
            })
            {
                mail.Next=reply;
                if(!shots.Send()) throw new InvalidOperationException("Cannot send "+label+" "+shots.Said);
                yield return Frames(6);
                if(reply==null) typeof(Snapshots).GetField("giveUp",Instance).SetValue(shots,0d);
                for(int i=0;i<300 && shots.Sending;i++) yield return null;
                yield return Frames(4);
                if(mail.Fault!="" || !shots.Said.StartsWith(message) || shots.Pending==shots.Arrived ||
                    !mail.Bodies[^1].SequenceEqual(mail.Bodies[0])) throw new InvalidOperationException(label+" "+shots.Said+" "+mail.Fault);
                if(!File.ReadAllBytes(note).SequenceEqual(System.Text.Encoding.UTF8.GetBytes(words)))
                    throw new InvalidOperationException(label+" changed the local note");
                Save("report-"+label);
                if(label=="no-host")
                {
                    typeof(Instruments).GetMethod("CloseReview",Instance).Invoke(ui,new object[]{false});
                    yield return Frames(4);
                    File.Delete(note); // Simulate a pending report from before local notes.
                    ui.OpenReport();
                    yield return Frames(4);
                    if(!shots.CanSend || !shots.Frozen || shots.Note!=words)
                        throw new InvalidOperationException("Report did not reopen");
                }
            }
            shots.Client=null;
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",root);
            Directory.Delete(profile,true);
        }

        [LookView("shot-review")]
        static IEnumerator ShotReview(Vector3 spot,Vector3 light)
        {
            void Require(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException(message);
                Debug.Log("LOOK review "+message);
            }
            var ui=game.GetComponent<Instruments>();
            ui.enabled=true;
            // A view a player would have, without the numbers of the test flight.
            game.Settings.numbers=0;
            var shots=game.GetComponent<Snapshots>();
            var type=typeof(Snapshots);
            yield return Frames(5);
            // Use the actual Game view as the saved frame. Batch capture has no desktop.
            Save("source");
            string file=Path.Combine(Folder,"source.png");
            var bytes=File.ReadAllBytes(file);
            File.Delete(file);
            file=Path.Combine(Application.temporaryCachePath,Guid.NewGuid()+".png");
            File.WriteAllBytes(file,bytes);
            var record=type.GetMethod("Describe",Instance).Invoke(shots,null);
            void Set(string field,object value)=>record.GetType().GetField(field).SetValue(record,value);
            // A real path of this machine, so none has to stand in the source.
            string home=Path.Combine(Application.persistentDataPath,"canary.sav");
            foreach(string field in new[]{"Player","Time","Screen","Graphics","Message","Ship","Seat","World"})
                Set(field,home+" 192.0.2.1");
            Set("FramesPerSecond",float.NaN);
            Set("RenderScale",float.PositiveInfinity);
            var mail=new Mailbox();
            using var http=new HttpClient(mail);
            shots.Client=http;
            HttpResponseMessage Say(int status,string json="{}") => new((HttpStatusCode)status){ Content=new StringContent(json) };
            string Digest(byte[] body)
            {
                using var hash=SHA256.Create();
                return string.Concat(hash.ComputeHash(body).Select(x=>x.ToString("x2")));
            }
            IEnumerator Answered()
            {
                double end=Time.realtimeSinceStartupAsDouble+10;
                while(shots.Sending && Time.realtimeSinceStartupAsDouble<end) yield return null;
                Require(!shots.Sending,"an answer ends the sending");
            }
            IEnumerator Settle(float seconds=.7f)
            {
                double end=Time.realtimeSinceStartupAsDouble+seconds;
                while(Time.realtimeSinceStartupAsDouble<end) yield return null;
            }
            void Inspect(byte[] body)
            {
                int end=Array.IndexOf(body,(byte)'\n');
                string text=System.Text.Encoding.UTF8.GetString(body,0,end);
                // The graphics field keeps the name of the file, never its folder.
                string rest=text.Replace("\"Graphics\":\"[folder]/canary.sav [address]\"","");
                int leak=rest.IndexOf("canary",StringComparison.Ordinal);
                Require(rest!=text && leak<0 && !rest.Contains(Application.persistentDataPath) && !rest.Contains("192.0.2.1"),
                    leak<0 ? "nothing private leaves the record" : "found "+rest.Substring(leak,Math.Min(40,rest.Length-leak)));
                Require(text.EndsWith("\"Note\":\"\"}") && !text.Contains("\"Ship\"") && !text.Contains("\"World\":\"/") && text.Contains("\"Id\":\""+shots.Report.Id),
                    "unknown names are left out");
                Require(body.AsSpan(end+1).SequenceEqual(shots.Image.Span) && body.Length<=ShotDelivery.MaxBody && body[end+1]==255 && body[end+2]==216 &&
                    shots.Preview.width<=1920 && shots.Preview.height<=1080,"one bounded preview JPEG and blank note");
            }
            void Saved()
            {
                void Put(string key,object value)=>type.GetField(key,Instance).SetValue(shots,value);
                Put("file",file);
                Put("number",12);
                type.GetMethod("Hold",Instance).Invoke(shots,new[]{record});
                Put("asked",Time.unscaledTime);
                type.GetMethod("Saved",Instance).Invoke(shots,new object[]{bytes});
            }
            // Keep the invented roster within one frame, away from the network tick.
            var crew=game.Crew;
            var pilots=crew.Pilots;
            var me=new CrewPilot { Name="PilotCanary" };
            var friend=new CrewPilot { Peer=1,Name="GuestCanary" };
            try
            {
                typeof(CrewSession).GetProperty("Me").SetValue(crew,me);
                typeof(CrewSession).GetProperty("Pilots").SetValue(crew,new[]{me,friend});
                game.Chat.enabled=true;
                Set("Message","GuestCanary joined");
                Debug.Log("GuestCanary ChatCanary");
                Saved();
                Require(Snapshots.HidingText && Shader.GetGlobalFloat("_HideInstrumentText")==1,"crew capture masks HUD, feed and cockpit text");
                Require(ui.NoticeAvailable && shots.OpenReview() && shots.SafeReview,"two pilots can review during a chat feed");
                string facts=shots.Report.Facts.ToString();
                Require(!facts.Contains("PilotCanary") && !facts.Contains("GuestCanary") && !facts.Contains("ChatCanary"),"crew report excludes names and chat");
            }
            finally
            {
                shots.Dismiss();
                game.Chat.enabled=false;
                typeof(CrewSession).GetProperty("Pilots").SetValue(crew,pilots);
                typeof(CrewSession).GetProperty("Me").SetValue(crew,null);
            }
            yield return Frames(2);
            Require(!Snapshots.HidingText && Shader.GetGlobalFloat("_HideInstrumentText")==0,"text returns after capture");
            Saved();
            yield return Frames(3);
            Require(ui.NoticeAvailable && !game.Paused && !shots.Send(),"ignored notice leaves play alone");
            InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Middle));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            yield return Frames(2);
            Require(game.Paused && shots.Reviewing && shots.Number==12 && !shots.Busy,"middle click opens without recapture");
            foreach(var bad in new[]{"a@b.org","127.0.0.1","fe80::1",home,"C:\\canary","access_token=x","\ud800",new string('é',1025)})
            {
                shots.Note=bad;
                Require(!shots.Send(),"unsafe note blocked");
            }
            Require(Snapshots.Problem(new string('é',1024))=="","2048 UTF-8 bytes accepted");
            string tooLong=new string('a',2049);
            bool pending=shots.Pending;
            shots.Note=tooLong;
            Press(Key.Escape);
            yield return null;
            Press();
            yield return Frames(2);
            Require(shots.Reviewing && shots.Note==tooLong && shots.Pending==pending && mail.Bodies.Count==0,"Escape keeps a refused note open and unsaved");
            shots.Note="";
            game.Chat.enabled=true;
            Require(!shots.Send(),"chat blocks sending");
            game.Chat.enabled=false;
            Inspect(shots.Report.Write("",shots.Image.Span));
            Press(Key.Escape);
            yield return null;
            Press();
            yield return Frames(2);
            Require(!shots.Reviewing && !shots.Send() && mail.Bodies.Count==0,"cancel discards the review and sent nothing");
            game.SetPaused(false);
            yield return Frames(4);
            record=type.GetMethod("Describe",Instance).Invoke(shots,null);
            Saved();
            var pad=(DualSenseGamepadHID)InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
                capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5, usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
            });
            void Create(float value)
            {
                using(StateEvent.From(pad,out var ev))
                {
                    pad.selectButton.WriteValueIntoEvent(value,ev);
                    InputSystem.QueueEvent(ev);
                }
                InputSystem.Update();
            }
            Create(0);
            yield return Frames(2);
            Create(1);
            yield return null;
            Create(0);
            yield return Frames(4);
            File.Delete(file);
            Require(game.Hands.OnPad && game.Paused && shots.Reviewing && shots.Number==12 && !shots.Busy && mail.Bodies.Count==0,
                "DualSense Create opens without recapture or sending");
            Save("shot-review");
            void Shoulder(float value)
            {
                using(StateEvent.From(pad,out var ev))
                {
                    pad.rightShoulder.WriteValueIntoEvent(value,ev);
                    InputSystem.QueueEvent(ev);
                }
                InputSystem.Update();
            }
            Shoulder(1);
            yield return null;
            Shoulder(0);
            yield return Frames(3);
            Require(shots.Reviewing && mail.Bodies.Count==0,"R1 reads everything and sends nothing");
            Save("shot-everything");

            // Every failure keeps the same bytes, and only a press sends them again.
            void Cross(float value)
            {
                using(StateEvent.From(pad,out var ev))
                {
                    pad.buttonSouth.WriteValueIntoEvent(value,ev);
                    InputSystem.QueueEvent(ev);
                }
                InputSystem.Update();
            }
            IEnumerator Tapped()
            {
                Cross(1);
                yield return null;
                Cross(0);
                yield return Frames(2);
            }
            yield return Settle();
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"), profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            mail.Next=null;
            yield return Tapped();
            Require(shots.Sending,"Cross sends");
            yield return Tapped();
            yield return Settle(.2f);
            Require(shots.Sending && mail.Bodies.Count==1 && !shots.Send(),"a second press while sending does nothing");
            Require(mail.Bodies[0].AsSpan().SequenceEqual(shots.Report.Write("",shots.Image.Span)),"what goes out is the report under review");
            Press(Key.Escape);
            yield return null;
            Press();
            yield return Frames(2);
            Require(shots.Reviewing && !shots.Sending && shots.Said==ShotDelivery.Unconfirmed,"stopping says that it may have arrived");
            int sent=1;
            foreach(var (what,next,said) in new (string,Func<HttpResponseMessage>,string)[]
            {
                ("a broken line",()=>throw new HttpRequestException("lost"),ShotDelivery.Unconfirmed),
                ("a receipt for something else",()=>Say(201,"{\"receipt\":\""+new string('0',64)+"\"}"),ShotDelivery.Unconfirmed),
                ("no receipt",()=>Say(201,"thanks"),ShotDelivery.Unconfirmed),
                ("a redirect",()=>Say(302),ShotDelivery.Unconfirmed),
                ("a closed service",()=>Say(503),"Reports are closed for now. Try again later."),
                ("a limit",()=>Say(429),"Too many reports. Try again in 1 min.")
            })
            {
                mail.Next=next;
                yield return Tapped();
                yield return Answered();
                yield return Settle(.2f);
                Require(shots.Reviewing && !shots.Arrived && !shots.Refused && shots.Said==said && mail.Bodies.Count==++sent &&
                    mail.Bodies[^1].AsSpan().SequenceEqual(mail.Bodies[0]),what+" keeps the same bytes and waits for a press");
            }
            Save("shot-again");
            mail.Next=()=>Say(201,"{\"receipt\":\""+Digest(mail.Bodies[^1])+"\"}");
            yield return Tapped();
            yield return Answered();
            yield return Frames(2);
            Require(shots.Arrived && !shots.Send() && mail.Bodies.Count==sent+1 && mail.Bodies[^1].AsSpan().SequenceEqual(mail.Bodies[0]) && mail.Fault=="",
                "the right receipt says that it arrived"+mail.Fault);
            Require(!File.Exists(Path.Combine(profile,"Shots","0012.txt")),"a wordless send and retries leave no note");
            Save("shot-arrived");
            yield return Tapped();
            Require(!shots.Reviewing && game.Paused,"Cross closes what has arrived");

            // The real line, without anybody at the other end.
            foreach(string nowhere in new[]{"https://127.0.0.1:9/report","https://reports.invalid/report"})
            {
                var lost=Task.Run(()=>ShotDelivery.Send(ShotDelivery.Service,mail.Bodies[0],new CancellationTokenSource(20000).Token,nowhere));
                while(!lost.IsCompleted) yield return null;
                Require(lost.Result==(ShotDelivery.Outcome.Again,"No connection to the report service."),nowhere+" says that nothing was sent, "+lost.Result);
            }

            // From the pause menu without a shot: the game takes one without the menu.
            Save("pause-report");
            Require(!shots.CanReview && shots.CanFrame,"the pause menu offers a report without a shot");
            shots.Frame();
            yield return Frames(2);
            Save("report-frame");
            string taken=(string)type.GetField("file",Instance).GetValue(shots);
            Require(taken.StartsWith(profile),"one shot is asked for while the menu stays away");
            for(int i=0;i<600 && !shots.Reviewing;i++) yield return null;
            Require(shots.Reviewing && !shots.Framing && shots.Number==1 && File.Exists(taken) && mail.Bodies.Count==sent+1,"its review opens by itself and sends nothing");

            // A click with the mouse, and a refusal that no further press can change.
            shots.Note="It shook.";
            yield return Settle();
            string note=Path.ChangeExtension(taken,".txt");
            Require(!File.Exists(note),"an unsent note stays out of Shots");
            mail.Next=()=>Say(409);
            var desk=ScriptableObject.CreateInstance<ReviewDesk>();
            var draw=typeof(Instruments).GetMethod("DrawReview",Instance);
            desk.position=new Rect(0,0,1280,840);
            desk.Draw=()=>{ if(shots.Reviewing) draw.Invoke(ui,new object[]{1280f,800f}); };
            desk.ShowUtility();
            yield return Frames(3);
            void Mouse_(EventType what,Vector2 at) => desk.SendEvent(new Event{type=what,button=0,clickCount=1,mousePosition=at});
            Mouse_(EventType.MouseDown,Vector2.one*20);
            Mouse_(EventType.MouseUp,Vector2.one*20);
            var shift=desk.Landed-Vector2.one*20;
            for(int i=0;i<2;i++)
            {
                Mouse_(EventType.MouseDown,new Vector2(968,709)-shift);
                Mouse_(EventType.MouseUp,new Vector2(968,709)-shift);
            }
            yield return Answered();
            Require(mail.Bodies.Count==sent+2 && shots.Refused && !shots.Send(),"two quick clicks send once, and a refusal ends it");
            Require(System.Text.Encoding.UTF8.GetString(mail.Bodies[^1]).Contains("\"Note\":\"It shook.\"}\n"),"the note goes along");
            desk.Close();
            Require(File.Exists(taken),"the screenshot stays in Shots");
            Require(File.ReadAllBytes(note).SequenceEqual(System.Text.Encoding.UTF8.GetBytes("It shook.")),
                "the exact note stays beside the refused shot");
            Press(Key.Escape);
            yield return null;
            Press();
            yield return Frames(2);
            Require(!shots.Reviewing,"Escape closes it");
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",root);
            Directory.Delete(profile,true);

            // Grain makes the picture too large for quality 90.
            var grain=new Texture2D(2,2,TextureFormat.RGB24,false);
            grain.LoadImage(bytes);
            var pixels=grain.GetPixels32();
            var dice=new System.Random(7);
            for(int i=0;i<pixels.Length;i++)
            {
                byte Rough(byte v) => (byte)Mathf.Clamp(v+dice.Next(-60,61),0,255);
                pixels[i]=new Color32(Rough(pixels[i].r),Rough(pixels[i].g),Rough(pixels[i].b),255);
            }
            grain.SetPixels32(pixels);
            int fine=grain.EncodeToJPG(90).Length, room=ShotDelivery.MaxBody-ShotReport.MaxText-1;
            bytes=grain.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(grain);
            File.WriteAllBytes(file,bytes);
            Saved();
            bool opened=shots.OpenReview();
            File.Delete(file);
            Require(opened && fine>room && shots.Image.Length<=room && shots.Report.Write("",shots.Image.Span)!=null,
                $"{fine} bytes of picture at quality 90 became {shots.Image.Length}");

            // A refused note leaves only by a confirmed discard, and never reaches the disk.
            profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            shots.Note=new string('a',2049);
            void Discard()=>typeof(Instruments).GetMethod("DiscardReview",Instance).Invoke(ui,null);
            Discard();
            Require(game.Paused && shots.Reviewing && shots.Note.Length==2049,"the first discard only asks");
            Discard();
            Require(!shots.Reviewing && shots.Note=="" && !shots.Pending,"the second discard leaves and saves nothing");
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",root);
            Directory.Delete(profile,true);
        }
    }
}
