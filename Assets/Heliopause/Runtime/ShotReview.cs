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
            internal string Build, Platform, Ship, Seat, World;
            internal bool Title, Orbit, Landed, Exterior, Warping, Paused, Map;
            internal int? FramesPerSecond, ScalePercent;
        }

        static Details Project(in Record shot)
        {
            string platform=Application.platform switch
            {
                RuntimePlatform.OSXPlayer or RuntimePlatform.OSXEditor=>"Mac",
                RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor=>"Windows",
                _=>null
            };
            if(platform==null || shot.Build?.Length!=4) return null;
            foreach(char ch in shot.Build) if(ch<'0' || ch>'9') return null;
            string world=null;
            for(int i=0;i<OceanWorld.WorldCount;i++) if(shot.World==OceanWorld.Name(i)) world=OceanWorld.Name(i);
            return new Details
            {
                Build=shot.Build, Platform=platform, Ship=ShipType.Named(shot.Ship)?.Name, World=world,
                Seat=Enum.TryParse(shot.Seat,out Expedition.Station seat) && Enum.IsDefined(typeof(Expedition.Station),seat) && seat.ToString()==shot.Seat?seat.ToString():null,
                Title=shot.Title, Orbit=shot.Orbit, Landed=shot.Landed, Exterior=shot.Exterior, Warping=shot.Warping, Paused=shot.Paused, Map=shot.Map,
                FramesPerSecond=shot.FramesPerSecond is >=1 and <=1000 ? Mathf.RoundToInt(shot.FramesPerSecond) : null,
                ScalePercent=shot.RenderScale is >=.1f and <=4 ? Mathf.RoundToInt(shot.RenderScale*100) : null
            };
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
        bool Sensitive => game.Crew?.Active==true || PrivateScreen;
        bool PrivateScreen => game.Writing || game.Crew?.Connecting==true ||
            game.Chat && game.Chat.enabled || GetComponent<Instruments>() is { } ui &&
            (ui.Capturing || ui.SettingsPage==SettingsTable.Crew && (game.Paused || game.TitleSettings));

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
        static readonly Regex Personal=new(@"@|://|[a-z]:[\/]|\\|(?:^|\s)~?/|\b(?:\d{1,3}\.){3}\d{1,3}\b|(?:[a-f\d]{0,4}:){2,}[a-f\d]{0,4}|\b(?:password|passphrase|token|secret|api[ _-]?key|bearer)\b|[a-z0-9_\-]{32,}",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

        internal static string Problem(string text)
        {
            try
            {
                if(text.Length>2048 || Strict.GetByteCount(text)>2048) return "Shorten the note to 2 KB or less.";
            }
            catch(EncoderFallbackException) { return "Remove invalid characters from the note."; }
            foreach(char ch in text) if(char.IsControl(ch) && ch!='\r' && ch!='\n') return "Use plain text in the note.";
            return Personal.IsMatch(text)?"Remove addresses, paths and private codes.":"";
        }
    }

    public sealed partial class Instruments
    {
        Snapshots shots;
        GUIStyle noteStyle;
        int returnFocus;
        bool focusNote;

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
            if(!Choosing || hands?.Down(Act.Menu)==true || hands?.OnPad==true && hands.Step()==MenuStep.Use)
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
                y+=25;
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
            Detail("Render scale",info.ScalePercent is int scale?$"{scale}%":null);

            Text(0,426,"Note (optional)",16,frost,190);
            Plain(182,427,"Check the image and note for names, addresses or chat.",14,muted,426,TextAnchor.MiddleRight);
            noteStyle??=new GUIStyle(GUI.skin.textArea){ fontSize=16,wordWrap=true,richText=false,padding=new RectOffset(10,10,8,8) };
            GUI.SetNextControlName("Shot note");
            shots.Note=GUI.TextArea(new Rect(0,462,608,76),shots.Note,2048,noteStyle);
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
