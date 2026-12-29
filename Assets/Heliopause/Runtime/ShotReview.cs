using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Snapshots
    {
        // The local record can grow without changing what appears in the review.
        internal sealed class Details
        {
            internal const int Version=1;
            internal readonly string Id=Guid.NewGuid().ToString("N");
            internal readonly string Build, Platform, Ship, Seat, World;
            internal readonly bool Title, Orbit, Landed, Exterior, Warping, Paused, Map;
            internal readonly int? FramesPerSecond, RenderScale;

            internal Details(string build,string platform,string ship,string seat,string world,
                bool title,bool orbit,bool landed,bool exterior,bool warping,bool paused,bool map,float fps,float scale)
            {
                if(build?.Length!=4 || platform is not ("Mac" or "Windows")) throw new ArgumentException();
                foreach(char ch in build) if(ch<'0' || ch>'9') throw new ArgumentException();
                Build=build;
                Platform=platform;
                Ship=ShipType.Named(ship)?.Name;
                for(int i=0;i<OceanWorld.WorldCount;i++) if(world==OceanWorld.Name(i)) World=OceanWorld.Name(i);
                if(Enum.TryParse(seat,out Expedition.Station station) && Enum.IsDefined(typeof(Expedition.Station),station) &&
                    station.ToString()==seat) Seat=station.ToString();
                (Title,Orbit,Landed,Exterior,Warping,Paused,Map)=(title,orbit,landed,exterior,warping,paused,map);
                if(fps is >=1 and <=1000) FramesPerSecond=Mathf.RoundToInt(fps);
                if(scale is >=.1f and <=4) RenderScale=Mathf.RoundToInt(scale*100);
            }
        }

        static Details Project(in Record shot)
        {
            string platform=Application.platform switch
            {
                RuntimePlatform.OSXPlayer or RuntimePlatform.OSXEditor=>"Mac",
                RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor=>"Windows",
                _=>null
            };
            if(platform==null) return null;
            try
            {
                return new Details(shot.Build,platform,shot.Ship,shot.Seat,shot.World,shot.Title,shot.Orbit,
                    shot.Landed,shot.Exterior,shot.Warping,shot.Paused,shot.Map,shot.FramesPerSecond,shot.RenderScale);
            }
            catch(ArgumentException) { return null; }
        }

        const int MaxSource=32*1024*1024, MaxImage=4*1024*1024;
        Details details;
        byte[] source;
        bool waitingForFile;
        float readUntil,nextRead;
        internal int Number => number;
        internal bool Reviewing => Preview;
        internal bool CanReview => source!=null && !Reviewing && !Sensitive;
        internal Texture2D Preview { get; private set; }
        internal Details Diagnostics => Reviewing?details:null;
        internal ReadOnlyMemory<byte> Image { get; private set; }
        internal string Note="";
        bool PrivateContent => game.Writing || game.Crew?.Connecting==true || game.Chat && game.Chat.enabled;
        bool Unsafe => PrivateContent || game.Crew?.Active==true || game.Boarding || game.Lost || game.Hands.Context==Ctx.Entry;
        bool Sensitive => Unsafe || PrivateScreen;
        bool PrivateScreen => PrivateContent || GetComponent<Instruments>() is { } ui &&
            (ui.Capturing || ui.SettingsPage==SettingsTable.Crew && (game.Paused || game.TitleSettings));

        internal bool SafeReview => Reviewing && !Unsafe;

#if UNITY_EDITOR
        internal bool TrySynthetic(Action<Details,ReadOnlyMemory<byte>,string> sink)
        {
            if(!SafeReview || Problem(Note)!="") return false;
            sink(details,Image,Note);
            return true;
        }
#endif

        internal void Dismiss()
        {
            waitingForFile=false;
            source=null;
            details=null;
            Image=default;
            Note="";
            if(Preview) Destroy(Preview);
            Preview=null;
        }

        void Saved(byte[] png)
        {
            // One deadline covers file creation and completion, including a late worker.
            readUntil=asked+Patience;
            Show($"SHOT {number}");
            if(details==null || Time.unscaledTime>=readUntil || Sensitive) { Dismiss(); return; }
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

        static bool Complete(byte[] png)
        {
            if(png==null || png.Length<57 || png.Length>MaxSource) return false;
            uint Word(int i)=>(uint)(png[i]<<24 | png[i+1]<<16 | png[i+2]<<8 | png[i+3]);
            int end=png.Length;
            return Word(0)==0x89504e47 && Word(4)==0x0d0a1a0a && Word(8)==13 && Word(12)==0x49484452 &&
                Word(16) is >0 and <=8192 && Word(20) is >0 and <=8192 && Word(16)*Word(20)<=16777216 &&
                Word(end-12)==0 && Word(end-8)==0x49454e44 && Word(end-4)==0xae426082;
        }

        byte[] ReadFrame()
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
            waitingForFile=source==null;
            if(!waitingForFile && !Complete(source)) Dismiss();
        }

        // Decode only on request. The displayed copy comes from the exact bounded JPEG.
        internal bool OpenReview()
        {
            if(!CanReview) return false;
            Texture2D picture=null;
            try
            {
                if(!source.AsSpan().SequenceEqual(ReadFrame())) return false;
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
                var jpeg=picture.EncodeToJPG(90);
                if(jpeg==null || jpeg.Length is 0 or >MaxImage || !picture.LoadImage(jpeg,true)) return false;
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
        bool focusNote;

        internal bool NoticeAvailable => !Choosing && !game.Pack.Open && !confirmNew && !game.Hands.Covering &&
            !PictureOptions.Racing && !game.weather.DebugPanel.Open && shots.CanReview;

        internal void ReviewNotice()
        {
            if(!NoticeAvailable || !shots.OpenReview()) return;
            if(game.AtTitle) OpenTitleSettings();
            else game.SetPaused(true);
            returnFocus=0;
            focusNote=true;
        }

        void CloseReview()
        {
            shots.Dismiss();
            caughtAt=Time.frameCount;
            GUIUtility.keyboardControl=returnFocus;
            foot=0;
            footHit=false;
            focusNote=false;
        }

        bool ReviewInput(Hands hands)
        {
            if(!Choosing || !shots.SafeReview || hands?.Down(Act.Menu)==true || hands?.OnPad==true && hands.Step()==MenuStep.Use)
                CloseReview();
            return true;
        }

        void DrawReview(float w,float h)
        {
            GUI.depth=-12;
            Fill(0,0,w,h,CabinLight.Hull);
            GUI.BeginGroup(new Rect((w-932)/2,(h-574)/2,932,574));
            Text(0,0,$"Review feedback   /   Shot {shots.Number}",26,frost);
            Plain(500,8,"Local only     /     Nothing is sent",16,water,432,TextAnchor.MiddleRight);
            Fill(0,52,932,1,rail);
            Fill(0,72,608,342,CabinLight.Recess);
            // IMGUI's texture material applies gamma again to an sRGB screenshot.
            if(Event.current.type==EventType.Repaint)
            {
                var frame=shots.Preview;
                float fit=Mathf.Min(608f/frame.width,342f/frame.height);
                var size=new Vector2(frame.width,frame.height)*fit;
                Graphics.DrawTexture(new Rect(new Vector2(304,243)-size*.5f,size),frame);
            }

            var info=shots.Diagnostics;
            string Yes(bool value)=>value?"Yes":"No";
            float y=66;
            void Detail(string name,string value)
            {
                if(value==null) return;
                Plain(636,y,name,15,muted,126,TextAnchor.MiddleLeft);
                Plain(766,y,value,15,frost,166,TextAnchor.MiddleRight);
                y+=24;
            }
            Detail("Build",info.Build);
            Detail("Platform",info.Platform);
            Detail("Ship",info.Ship);
            Detail("Station",info.Seat);
            Detail("World",info.World);
            Detail("Title screen",Yes(info.Title));
            Detail("In orbit",Yes(info.Orbit));
            Detail("Landed",Yes(info.Landed));
            Detail("Exterior view",Yes(info.Exterior));
            Detail("In warp",Yes(info.Warping));
            Detail("Paused",Yes(info.Paused));
            Detail("Map open",Yes(info.Map));
            Detail("Frame rate",info.FramesPerSecond is int fps?$"{fps} fps":null);
            Detail("Render scale",info.RenderScale is int scale?$"{scale}%":null);

            Plain(636,409,$"Report v{Snapshots.Details.Version}    {info.Id}",13,muted,296,TextAnchor.MiddleLeft);
            Plain(636,431,$"JPEG    {shots.Preview.width} × {shots.Preview.height}    {shots.Image.Length:N0} bytes",13,muted,296,TextAnchor.MiddleLeft);
            Text(0,426,"Note (optional)",16,frost,190);
            Plain(182,427,"The image and your words may identify you or others.",14,muted,426,TextAnchor.MiddleRight);
            noteStyle??=new GUIStyle(GUI.skin.textArea){ fontSize=16,wordWrap=true,richText=false,padding=new RectOffset(10,10,8,8) };
            GUI.SetNextControlName("Shot note");
            shots.Note=GUI.TextArea(new Rect(0,462,608,76),shots.Note,noteStyle);
            if(focusNote) { GUI.FocusControl("Shot note"); focusNote=false; }
            string issue=Snapshots.Problem(shots.Note);
            Plain(0,541,issue==""?"Closing this review discards your note. The screenshot stays in Shots.":issue,14,issue==""?muted:amber,608,TextAnchor.MiddleLeft);
            string keep=game.Hands.OnPad?$"{Hands.Sign(Btn.Cross)}  Keep local":"Keep local";
            string cancel=game.Hands.OnPad?$"{Hands.Sign(Btn.Circle)}  Cancel":"Cancel";
            bool close=Button(new Rect(636,462,296,42),keep,true);
            close|=Button(new Rect(636,516,296,42),cancel);
            GUI.EndGroup();
            if(close) CloseReview();
        }
    }
}
