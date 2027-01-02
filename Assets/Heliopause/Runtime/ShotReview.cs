using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Snapshots
    {
        // Everything of the record that a report may carry. The install path, the
        // message on screen, the number of pilots and the local time stay here.
        // What a field may hold stands in ShotReport.json, not here.
        static JObject Facts(in Record shot,string[] lines,IReadOnlyCollection<string> folders,IReadOnlyCollection<string> names)
        {
            static JValue Num(double v,int digits=3) => ShotReport.Num(v,digits);
            static JArray Stick(Vector2 v) => new(Num(v.x),Num(v.y));
            static JArray At(Vector3 v) => ShotReport.Vector(v);
            string Clean(string text) => GameLog.Clean(text??"",folders,names);
            var s=shot.Settings;
            return new JObject
            {
                ["Build"]=shot.Build,
                ["Platform"]=Application.platform switch
                {
                    RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor => "Windows",
                    RuntimePlatform.LinuxPlayer or RuntimePlatform.LinuxEditor => "Linux",
                    _ => "Mac"
                },
                ["System"]=Clean(shot.System), ["MemoryMb"]=shot.MemoryMb, ["Graphics"]=Clean(shot.Graphics), ["GraphicsMemoryMb"]=shot.GraphicsMemoryMb,
                ["Width"]=shot.Width, ["Height"]=shot.Height, ["RefreshHz"]=Num(shot.RefreshHz), ["VSyncCount"]=shot.VSyncCount,
                ["TargetFrameRate"]=shot.TargetFrameRate, ["RenderScale"]=Num(shot.RenderScale), ["FramesPerSecond"]=Num(shot.FramesPerSecond,1),
                ["Settings"]=new JObject
                {
                    ["Preset"]=s.Preset, ["Level"]=s.Level, ["Frames"]=s.Frames, ["MatchScreen"]=s.MatchScreen, ["FullScreen"]=s.FullScreen,
                    ["Brightness"]=Num(s.Brightness), ["Size"]=Num(s.Size), ["Floor"]=Num(s.Floor), ["Enlarge"]=s.Enlarge, ["Edges"]=s.Edges,
                    ["Shadows"]=s.Shadows, ["Corners"]=s.Corners, ["Clouds"]=s.Clouds, ["Plants"]=s.Plants, ["Visor"]=s.Visor,
                    ["Sharpness"]=Num(s.Sharpness), ["Blur"]=Num(s.Blur), ["Glow"]=Num(s.Glow), ["Grain"]=Num(s.Grain),
                    ["Reflections"]=s.Reflections, ["Haze"]=s.Haze, ["Vignette"]=s.Vignette, ["ViewFoot"]=Num(s.ViewFoot), ["ViewSeat"]=Num(s.ViewSeat)
                },
                ["Ship"]=shot.Ship, ["Seat"]=shot.Seat, ["World"]=shot.World, ["Seed"]=shot.Seed, ["Clock"]=Num(shot.Epoch), ["TimeWarp"]=shot.TimeWarp,
                ["Latitude"]=Num(shot.Latitude,9), ["Longitude"]=Num(shot.Longitude,9), ["Altitude"]=Num(shot.Altitude),
                ["Title"]=shot.Title, ["Orbit"]=shot.Orbit, ["Landed"]=shot.Landed, ["Exterior"]=shot.Exterior, ["Warping"]=shot.Warping,
                ["Paused"]=shot.Paused, ["Map"]=shot.Map, ["Engine"]=shot.Engine, ["Gear"]=shot.Gear, ["Holding"]=shot.Holding,
                ["Cruising"]=shot.Cruising, ["Boosting"]=shot.Boosting, ["Afloat"]=shot.Afloat,
                ["Position"]=At(shot.Position), ["Velocity"]=At(shot.Velocity), ["Attitude"]=ShotReport.Turn(shot.Attitude),
                ["Eye"]=At(shot.Eye), ["Look"]=ShotReport.Turn(shot.Look), ["View"]=Num(shot.View),
                ["Speed"]=Num(shot.Speed), ["Climb"]=Num(shot.Climb), ["Clearance"]=Num(shot.Clearance), ["SpeedCap"]=Num(shot.SpeedCap),
                ["Battery"]=Num(shot.Battery), ["Hull"]=Num(shot.Hull), ["Trike"]=At(shot.Trike),
                ["Cloud"]=Num(shot.Cloud), ["Rain"]=Num(shot.Rain), ["Snow"]=Num(shot.Snow), ["Lying"]=Num(shot.Lying), ["Celsius"]=Num(shot.Celsius,1),
                ["Weather"]=Num(shot.Weather), ["SunHeight"]=Num(shot.SunHeight),
                ["Log"]=new JArray((lines??Array.Empty<string>()).Select(Clean)),
                ["Contacts"]=new JArray((shot.Contacts??Array.Empty<HullContacts.Touch>()).Select(t=>new JObject
                {
                    ["What"]=Clean(t.What), ["World"]=t.World, ["Ago"]=Num(t.Ago), ["East"]=Num(t.East), ["North"]=Num(t.North),
                    ["Height"]=Num(t.Height), ["Speed"]=Num(t.Speed), ["Cover"]=Num(t.Cover)
                })),
                ["Before"]=new JArray((shot.Before??Array.Empty<Moment>()).Select(m=>
                {
                    var moment=new JObject
                    {
                        ["Ago"]=Num(m.Ago), ["Seconds"]=Num(m.Seconds), ["Frames"]=m.Frames, ["Milliseconds"]=Num(m.Milliseconds,1),
                        ["RenderScale"]=Num(m.RenderScale), ["Unfocused"]=m.Unfocused, ["Paused"]=m.Paused, ["Walking"]=m.Walking,
                        ["RawLeft"]=Stick(m.RawLeft), ["RawRight"]=Stick(m.RawRight),
                        ["ShapedLeft"]=Stick(m.ShapedLeft), ["ShapedRight"]=Stick(m.ShapedRight),
                        ["MoveKeys"]=m.MoveKeys, ["Devices"]=m.Devices, ["OnPad"]=m.OnPad, ["Causes"]=m.Causes,
                        ["Position"]=At(m.Position), ["Velocity"]=At(m.Velocity), ["Attitude"]=ShotReport.Turn(m.Attitude)
                    };
                    if(m.Walking) moment["Feet"]=At(m.Feet);
                    return moment;
                })),
                ["FrameCosts"]=new JArray((shot.FrameCosts??Array.Empty<FrameCost>()).Select(c=>new JObject
                {
                    ["ObservedAgo"]=Num(c.ObservedAgo), ["FrameMs"]=Num(c.FrameMs), ["MainMs"]=Num(c.MainMs), ["RenderMs"]=Num(c.RenderMs),
                    ["GpuMs"]=Num(c.GpuMs), ["PresentWaitMs"]=Num(c.PresentWaitMs)
                }))
            };
        }

        const int MaxSource=32*1024*1024, MaxImage=ShotDelivery.MaxBody-ShotReport.MaxText-1;
        // The shot as it was taken. It becomes a report only when somebody opens the review.
        Record? held;
        string[] lines;
        byte[] source;
        bool waitingForFile;
        float readUntil,nextRead;
        internal int Number => number;
        internal bool Reviewing => Preview;
        internal bool CanReview => !Reviewing && !Sensitive && (source!=null && crewShot==WithCrew || !Busy && !waitingForFile && Pending);
        internal bool Unreadable { get; private set; }
        // The last shot is saved in full, but is more than a report may read.
        internal bool TooLarge { get; private set; }
        internal void DiscardUnreadable() { if(Unreadable && RemovePending()) Unreadable=false; }
        internal Texture2D Preview { get; private set; }
        internal ShotReport Report { get; private set; }
        internal ReadOnlyMemory<byte> Image { get; private set; }
        string note="";
        internal string Note
        {
            get => note;
            set
            {
                if(note==value) return;
                note=value;
                NoteIssue=Problem(value);
            }
        }
        internal string NoteIssue { get; private set; }="";
        bool PrivateContent => game.Writing || game.Crew?.Connecting==true || (!WithCrew && game.Chat && game.Chat.enabled);
        bool WithCrew => game.Crew?.Active==true;
        bool Unsafe => PrivateContent || game.Boarding || game.Lost || game.Hands.Context==Ctx.Entry || (Busy && crewShot!=WithCrew);
        bool Sensitive => Unsafe || PrivateScreen;
        // A picture for a report is taken without the menu, so its pages show nothing.
        bool PrivateScreen => PrivateContent || !Framing && GetComponent<Instruments>() is { } ui &&
            (ui.Capturing || ui.SettingsPage==SettingsTable.Crew && (game.Paused || game.TitleSettings));

        internal bool SafeReview => Reviewing && !Unsafe;

        // Somebody asked in the menu to report a problem and there is no shot yet.
        // The menu stays away until the game took one.
        internal bool Framing { get; private set; }
        bool framed;
        internal bool CanFrame => !Reviewing && !Framing && !Busy && !waitingForFile && !Unsafe;

        internal void Frame()
        {
            if(!CanFrame) return;
            Framing=true;
            framed=false;
        }

        void AdvanceFrame()
        {
            if(!framed)
            {
                framed=true;
                Take();
                return;
            }
            Framing=false;
            GetComponent<Instruments>().OpenReport();
        }

        internal bool Dismiss(bool discard=false,bool allowStay=false)
        {
            // A draft stays editable. Clearing a reopened draft's note also updates the file.
            // A note that breaks a rule is never written, so only staying open keeps it.
            if(!discard && Reviewing && !Frozen)
            {
                bool kept=Problem(Note)=="" && (Note=="" && !Pending || Keep(Report.Write(Note,Image.Span),false));
                if(!kept && allowStay) return false;
            }
            ForgetDelivery();
            waitingForFile=false;
            TooLarge=false;
            source=null;
            held=null;
            lines=null;
            Report=null;
            Image=default;
            Note="";
            if(Preview) Destroy(Preview);
            Preview=null;
            return true;
        }

        void Saved(byte[] png)
        {
            // One deadline covers file creation and completion, including a late worker.
            readUntil=asked+Patience;
            Show($"SHOT {number}");
            if(held==null || Time.unscaledTime>=readUntil || Sensitive) { Dismiss(); return; }
            // The size is known before the file is complete, so a slow disk cannot hide the reason.
            if(!Fits(held.Value.Width,held.Value.Height) || png?.Length>MaxSource) { Oversized(); return; }
            if(png!=null)
            {
                if(Complete(png)) source=png;
                else Dismiss();
                return;
            }
            // Native capture can create the file before the last rows are on disk.
            waitingForFile=true;
            nextRead=0;
            ReadNative();
        }

        void Oversized()
        {
            Dismiss();
            TooLarge=true;
            Show("Too large to report. Use smaller window.");
        }

        // The menu says it in its own place and for longer.
        internal void HideNotice() => until=0;

        internal static bool Fits(long width,long height) => width is >0 and <=8192 && height is >0 and <=8192 && width*height<=16777216;

        static bool Complete(byte[] png)
        {
            if(png==null || png.Length<57 || png.Length>MaxSource) return false;
            uint Word(int i)=>(uint)(png[i]<<24 | png[i+1]<<16 | png[i+2]<<8 | png[i+3]);
            int end=png.Length;
            return Word(0)==0x89504e47 && Word(4)==0x0d0a1a0a && Word(8)==13 && Word(12)==0x49484452 &&
                Fits(Word(16),Word(20)) &&
                Word(end-12)==0 && Word(end-8)==0x49454e44 && Word(end-4)==0xae426082;
        }

        byte[] ReadFrame(byte[] expected=null)
        {
            try
            {
                using var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
                long length=stream.Length;
                if(length>MaxSource) return Array.Empty<byte>();
                if(length<57) return null;
                using var reader=new BinaryReader(stream);
                stream.Seek(-12,SeekOrigin.End);
                if(reader.ReadUInt32()!=0 || reader.ReadUInt32()!=0x444e4549 || reader.ReadUInt32()!=0x826042ae) return null;
                stream.Position=0;
                // On review we already hold a complete capture. Compare every
                // byte without allocating a second PNG alongside the decode.
                if(expected!=null)
                {
                    if(expected.Length!=length) return null;
                    var buffer=new byte[Math.Min(32768,expected.Length)];
                    for(int offset=0;offset<expected.Length;)
                    {
                        int read=stream.Read(buffer,0,Math.Min(buffer.Length,expected.Length-offset));
                        if(read==0 || !expected.AsSpan(offset,read).SequenceEqual(buffer.AsSpan(0,read))) return null;
                        offset+=read;
                    }
                    return stream.Length==length?expected:null;
                }
                var bytes=reader.ReadBytes((int)length);
                return bytes.Length==length && stream.Length==length?bytes:null;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException) { return null; }
        }

        void ReadNative()
        {
            if(Time.unscaledTime>=readUntil || Sensitive) { Dismiss(); return; }
            if(Time.unscaledTime<nextRead) return;
            nextRead=Time.unscaledTime+.1f;
            source=ReadFrame();
            // Only a file above the limit comes back empty.
            if(source?.Length==0) { Oversized(); return; }
            waitingForFile=source==null;
            if(!waitingForFile && !Complete(source)) Dismiss();
        }

        // Decode only on request. The displayed copy comes from the exact bounded JPEG.
        internal bool OpenReview()
        {
            if(!CanReview) return false;
            if(Pending)
            {
                if(Unreadable) return false;
                try { if(Restore()) return true; }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException or UnityException or
                    ArgumentException or Newtonsoft.Json.JsonException or OverflowException) { }
                Unreadable=true;
                return false;
            }
            Texture2D picture=null;
            try
            {
                if(source==null || ReadFrame(source)!=source) return false;
                picture=new Texture2D(2,2,TextureFormat.RGB24,false);
                if(!picture.LoadImage(source)) return false;
                float fit=Mathf.Min(1,Mathf.Min(1920f/picture.width,1080f/picture.height));
                int w=Mathf.Max(1,Mathf.RoundToInt(picture.width*fit)), h=Mathf.Max(1,Mathf.RoundToInt(picture.height*fit));
                if(fit<1)
                {
                    var previous=RenderTexture.active;
                    var target=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
                    try
                    {
                        Graphics.Blit(picture,target);
                        RenderTexture.active=target;
                        if(!picture.Reinitialize(w,h,TextureFormat.RGB24,false)) return false;
                        picture.ReadPixels(new Rect(0,0,w,h),0,0);
                        picture.Apply();
                    }
                    finally { RenderTexture.active=previous; RenderTexture.ReleaseTemporary(target); }
                }
                byte[] jpeg=null;
                for(int quality=90;quality>=30 && (jpeg==null || jpeg.Length>MaxImage);quality-=15) jpeg=picture.EncodeToJPG(quality);
                if(jpeg==null || jpeg.Length is 0 or >MaxImage || !picture.LoadImage(jpeg,true)) return false;
                var folders=GameLog.Folders();
                var report=ShotReport.From(Facts(held.Value,lines,folders,GameLog.Names(game.Crew?.Name)),jpeg,w,h);
                if(report==null) return false;
                Report=report;
                Image=jpeg;
                Preview=picture;
                source=null;
                until=0;
                return true;
            }
            catch(Exception error) when(error is UnityException or ArgumentException) { return false; }
            finally
            {
                if(!Reviewing)
                {
                    if(picture) Destroy(picture);
                    Dismiss();
                    Show("Preview unavailable. Take a new shot.");
                }
            }
        }

        static readonly UTF8Encoding Strict=new(false,true);
        static readonly Regex Personal=new(@"@|://|[a-z]:[\/]|\\|(?:^|[\s=:""(])~?/|/(?:users|home|private|var|tmp)/|\b(?:[a-z0-9-]+\.)+(?:com|net|org|io|dev|local|co|uk|app|test)\b|\b(?:\d{1,3}\.){3}\d{1,3}\b|(?:[a-f\d]{0,4}:){2,}[a-f\d]{0,4}|\b(?:password|passphrase|passwd|authorization|(?:access[ _-]?|refresh[ _-]?|auth[ _-]?)?token|secret|(?:api|private)[ _-]?key|bearer|sk-[a-z0-9-]+|gh[pousr]_[a-z0-9]+|AKIA[A-Z0-9]{16})\b|[a-z0-9_\-]{32,}",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

        internal static string Problem(string text)
        {
            try
            {
                if(text==null) return "Use plain text in the note.";
                if(text.Length>2048 || Strict.GetByteCount(text)>2048) return "Shorten the note to 2 KB or less.";
            }
            catch(EncoderFallbackException) { return "Remove invalid characters from the note."; }
            foreach(char ch in text) if(char.GetUnicodeCategory(ch)==System.Globalization.UnicodeCategory.Format || char.IsControl(ch) && ch!='\r' && ch!='\n') return "Use plain text in the note.";
            return Personal.IsMatch(text)?"Remove addresses, paths and private codes.":"";
        }
    }

    public sealed partial class Instruments
    {
        Snapshots shots;
        GUIStyle noteStyle;
        int returnFocus;
        bool focusNote,confirmDiscard,reportTooLarge,closeRefused;
        float openedAt;
        (string name,string value)[] summary;
        string[] everything;
        int firstLine;
        GUIStyle reportStyle;

        internal bool NoticeAvailable => !Choosing && !game.Pack.Open && !confirmNew && !game.Hands.Covering &&
            !PictureOptions.Racing && !game.weather.DebugPanel.Open && shots.CanReview && !shots.Pending;

        internal void ReviewNotice()
        {
            if(!NoticeAvailable || !shots.OpenReview()) return;
            if(game.AtTitle) OpenTitleSettings();
            else game.SetPaused(true);
            BeginReview(0);
        }

        internal void OpenReport()
        {
            if(!Choosing) return;
            if(shots.OpenReview()) BeginReview(0);
            else if(shots.TooLarge)
            {
                reportTooLarge=true;
                shots.HideNotice();
            }
        }

        void BeginReview(int focus)
        {
            returnFocus=focus;
            confirmDiscard=closeRefused=false;
            focusNote=!shots.Frozen;
            openedAt=Time.unscaledTime;
        }

        // The press that opened the review must not send it as well.
        bool Settled => Time.unscaledTime-openedAt>.5f;

        void LeaveReview()
        {
            if(shots.Sending) shots.StopSending();
            else CloseReview();
        }

        void DiscardReview()
        {
            if(shots.Queued || shots.Sending || shots.Arrived) return;
            if(!confirmDiscard) { confirmDiscard=true; return; }
            confirmDiscard=false;
            // With a refused note Close is no way out, so a file that cannot be deleted must not block this one.
            if(shots.RemovePending() || Snapshots.Problem(shots.Note)!="") CloseReview(true);
        }

        void CloseReview(bool discard=false)
        {
            if(!shots.Dismiss(discard,Choosing && shots.SafeReview))
            {
                closeRefused=true;
                confirmDiscard=false;
                return;
            }
            summary=null;
            everything=null;
            caughtAt=Time.frameCount;
            GUIUtility.keyboardControl=returnFocus;
            foot=0;
            footHit=false;
            focusNote=false;
        }

        bool ReviewInput(Hands hands)
        {
            var step=hands?.OnPad==true ? hands.Step() : MenuStep.None;
            if(!Choosing || !shots.SafeReview) CloseReview();
            else if(hands?.Down(Act.Menu)==true) LeaveReview();
            else if(step==MenuStep.LastPage) DiscardReview();
            else if(step==MenuStep.Use)
            {
                if(shots.Queued || shots.Arrived || shots.Refused) CloseReview();
                else if(Settled) shots.Send();
            }
            else if(step==MenuStep.NextPage) ReadEverything();
            else if(step is MenuStep.Up or MenuStep.Down) firstLine+=step==MenuStep.Down?PageLines/2:-PageLines/2;
            return true;
        }

        const int PageLines=19;

        void ReadEverything()
        {
            everything=everything==null ? shots.Report.Everything(94) : null;
            firstLine=0;
        }

        void DrawEverything()
        {
            // Words from the log are never markup.
            reportStyle??=new GUIStyle(GUI.skin.label){ fontSize=12,wordWrap=false,richText=false,clipping=TextClipping.Clip,
                alignment=TextAnchor.MiddleLeft,padding=new RectOffset(),normal={ textColor=frost } };
            var wheel=Event.current;
            if(wheel.type==EventType.ScrollWheel && new Rect(0,72,608,342).Contains(wheel.mousePosition))
            {
                firstLine+=wheel.delta.y>0?3:-3;
                wheel.Use();
            }
            int last=Mathf.Max(0,everything.Length-PageLines);
            firstLine=Mathf.Clamp(firstLine,0,last);
            for(int i=0;i<PageLines && firstLine+i<everything.Length;i++)
                GUI.Label(new Rect(12,76+i*17.5f,580,18),everything[firstLine+i],reportStyle);
            float thumb=Mathf.Max(18,342f*PageLines/Mathf.Max(PageLines,everything.Length));
            Fill(603,72+(last>0?(342-thumb)*firstLine/last:0),5,thumb,rail);
        }

        void DrawReportDetails()
        {
            Text(0,0,$"Report a problem   /   Shot {shots.Number}",26,frost);
            Plain(500,8,shots.Arrived?"Arrived":shots.Sending?"Sending":shots.Frozen?"Saved on this device":"Nothing is sent yet",16,water,432,TextAnchor.MiddleRight);
            Fill(0,52,932,1,rail);
            Fill(0,72,608,342,CabinLight.Recess);
            if(everything!=null) DrawEverything();
            // IMGUI's texture material applies gamma again to an sRGB screenshot.
            else if(Event.current.type==EventType.Repaint)
            {
                var frame=shots.Preview;
                float fit=Mathf.Min(608f/frame.width,342f/frame.height);
                var size=new Vector2(frame.width,frame.height)*fit;
                Graphics.DrawTexture(new Rect(new Vector2(304,243)-size*.5f,size),frame);
            }

            float y=60;
            summary??=shots.Report.Plain().Where(row=>row.value!=null).ToArray();
            foreach(var (name,value) in summary)
            {
                Plain(636,y,name,13,muted,104,TextAnchor.MiddleLeft);
                Plain(736,y,value,13,frost,196,TextAnchor.MiddleRight);
                y+=20;
            }

            Plain(636,409,$"Report    {shots.Report.Id}",13,muted,296,TextAnchor.MiddleLeft);
            Plain(636,431,$"JPEG    {shots.Preview.width} × {shots.Preview.height}    {shots.Image.Length:N0} bytes",13,muted,296,TextAnchor.MiddleLeft);
            Text(0,426,"Note (optional)",16,frost,190);
            Plain(182,427,"The image and your words may identify you or others.",14,muted,426,TextAnchor.MiddleRight);
        }

        void DrawReview(float w,float h)
        {
            GUI.depth=-12;
            Fill(0,0,w,h,CabinLight.Hull);
            GUI.BeginGroup(new Rect((w-932)/2,(h-676)/2,932,676));
            noteStyle??=new GUIStyle(GUI.skin.textArea){ fontSize=16,wordWrap=true,richText=false,padding=new RectOffset(10,10,8,8) };
            GUI.SetNextControlName("Shot note");
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && !shots.Frozen;
            shots.Note=GUI.TextArea(new Rect(0,462,608,76),shots.Note,noteStyle);
            GUI.enabled=enabled;
            if(focusNote) { GUI.FocusControl("Shot note"); focusNote=false; }
            // Keep the text control first on every pass, including when
            // switching between the picture and the scrollable log.
            if(Event.current.type==EventType.Used) { GUI.EndGroup(); return; }
            if(Event.current.type is EventType.Repaint or EventType.ScrollWheel) DrawReportDetails();
            string issue=shots.NoteIssue;
            string say=shots.Said ?? (issue==""?"Closing keeps one report with a note on this device.":issue);
            if(closeRefused && issue!="") say=issue+" Or choose Discard report.";
            if(confirmDiscard) say="Discard this report? The screenshot stays in Shots.";
            Plain(0,542,say,16,confirmDiscard?CabinLight.Flare:shots.Arrived || shots.Sending?water:shots.Said!=null || issue!=""?amber:muted,932,TextAnchor.MiddleLeft);
            if(shots.Frozen && !shots.Queued && !shots.Arrived && !shots.Sending && !shots.Refused && !confirmDiscard)
                Plain(0,568,"Report kept on this device. Press Send again to retry.",15,frost,932,TextAnchor.MiddleLeft);
            else Plain(0,568,"We store your report privately and delete it when we no longer need it. You won't get a reply.",14,frost,932,TextAnchor.MiddleLeft);
            Fill(0,608,932,1,rail);
            bool pad=game.Hands.OnPad, over=shots.Queued || shots.Arrived || shots.Refused;
            string Signed(Btn button,string label) => pad?$"{Hands.Sign(button)}  {label}":label;
            bool close=KitButton(new Rect(0,626,176,42),Signed(over?Btn.Cross:Btn.Circle,shots.Sending?"Stop":"Close"),over);
            bool discard=!shots.Queued && !shots.Arrived && !shots.Sending && KitButton(new Rect(190,626,200,42),
                Signed(Btn.L1,confirmDiscard?"Confirm discard":"Discard report"));
            if(KitButton(new Rect(404,626,240,42),Signed(Btn.R1,everything!=null?"Show the picture":"Read everything"))) ReadEverything();
            bool send=shots.CanSend && KitButton(new Rect(658,626,274,42),Signed(Btn.Cross,shots.Frozen?"Send again":"Send"),true);
            GUI.EndGroup();
            if(send && Settled) { confirmDiscard=false; shots.Send(); }
            else if(close) LeaveReview();
            else if(discard) DiscardReview();
        }
    }
}
