using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraView
    {
        // Only the explicitly requested Player check may drive the gallery
        // or close the process. A viewer launched normally stays interactive.
        IEnumerator Verify(string output)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(),"--viewer-check")<0) yield break;

            bool failed=false;
            void OnLog(string message,string stack,LogType type)
            {
                if (type is LogType.Error or LogType.Exception or LogType.Assert) failed=true;
            }
            Application.logMessageReceived+=OnLog;
            var frames=CheckGallery(output);
            try
            {
                // Advance here so a bad mesh, missing directory permission or
                // failed screenshot returns an exit code even in batch mode.
                while (!failed)
                {
                    try
                    {
                        if (!frames.MoveNext()) break;
                    }
                    catch (Exception error)
                    {
                        Debug.LogException(error);
                        failed=true;
                        break;
                    }
                    yield return null;
                }
            }
            finally
            {
                Application.logMessageReceived-=OnLog;
                (frames as IDisposable)?.Dispose();
            }
            if (failed) Debug.LogError("FLORA CHECK failed");
            else Debug.Log("FLORA CHECK PASS");
            Application.Quit(failed ? 1 : 0);
        }

        IEnumerator CheckGallery(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
                throw new ArgumentException("--viewer-check requires an output directory.");
            string folder=Path.GetFullPath(output);
            Directory.CreateDirectory(folder);
            if (Directory.EnumerateFileSystemEntries(folder).Any())
                throw new IOException($"Refusing to overwrite viewer captures in {folder}");
            if (SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Viewer capture requires a graphics device. Remove -nographics.");

            int plants=0;
            for (int w=0;w<2;w++)
            for (int s=0;s<=4;s++)
            for (int v=0;v<FloraLineage.Varieties;v++)
            for (int p=0;p<(s==4 ? 1 : FloraLineage.Populations);p++)
            {
                Select(w,s,v,p);
                yield return null;
                CheckSelection(w,s,v,p);
                plants++;
            }
            Select(0,ShipSlot,0,0);
            yield return null;
            CheckSelection(0,ShipSlot,0,0);
            for (int w=0;w<2;w++)
            {
                Select(w,FaunaSlot,0,0);
                int favorite=Forage.Favorite(w);
                if(favorite<0 || favorite>=4 || string.IsNullOrEmpty(forage))
                    throw new InvalidOperationException($"Invalid forage for {w}");
                for(int m=0;m<Motions.Length;m++)
                {
                    SetMotion(m);
                    yield return null;
                    CheckSelection(w,FaunaSlot,0,0);
                    if(motion!=m || paused) throw new InvalidOperationException($"Pose {m} unavailable");
                }
                Select(w,favorite,0,0);
                yield return null;
                CheckSelection(w,favorite,0,0);
            }
            Debug.Log($"FLORA CHECK surveyed {plants} plants, the ship and two animals in {Motions.Length} poses with favorite plants");

            // All stills include the native Player composition. In
            // particular, rendering the stage camera alone would skip IMGUI.
            var shots=new[]
            {
                ("tidewillow",0,0,2,0),
                ("amber-cushion",1,2,2,1),
                ("crown-spire",1,0,0,1),
                ("vesper-fungi",0,4,2,0),
                ("ship",0,ShipSlot,0,0),
                ("reedhart",0,FaunaSlot,0,0),
                ("reedhart-watch",0,FaunaSlot,0,0),
                ("reedhart-graze",0,FaunaSlot,0,0),
                ("sailback",1,FaunaSlot,0,0),
                ("sailback-graze",1,FaunaSlot,0,0),
                ("storm",0,0,2,0),
                ("hidden",0,0,2,0)
            };
            byte[] visible=null;
            foreach (var (name,w,s,v,p) in shots)
            {
                hidden=name=="hidden";
                if (!hidden)
                {
                    paused=false;
                    Select(w,s,v,p);
                    if (Animal)
                    {
                        SetMotion((int)(name=="reedhart-watch" ? FaunaPose.Watch : name.EndsWith("-graze",StringComparison.Ordinal) ?
                            FaunaPose.Graze : w==0 ? FaunaPose.Walk : FaunaPose.Flee));
                        float settle=Time.unscaledTime+.5f;
                        while(Time.unscaledTime<settle) yield return null;
                    }
                    if (name=="storm")
                    {
                        speed=22;
                        bearing=90;
                        rain=1;
                    }
                    for (int i=0;i<25;i++) yield return null;
                    paused=name=="storm";
                }
                // Freeze the same storm twice so the second still exercises
                // hiding the controls without switching subjects or weather.
                yield return null;
                CheckSelection(w,s,v,p);
                string file=Path.Combine(folder,name+".png");
                double begin=Time.realtimeSinceStartupAsDouble;
                ScreenCapture.CaptureScreenshot(file);
                bool retried=false;
                while (!PngComplete(file))
                {
                    yield return null;
                    double elapsed=Time.realtimeSinceStartupAsDouble-begin;
                    if (elapsed>12) throw new TimeoutException($"No complete screenshot at {file}");
                    if (!retried && elapsed>4 && !File.Exists(file))
                    {
                        Debug.LogWarning($"FLORA CHECK retry {name}");
                        ScreenCapture.CaptureScreenshot(file);
                        retried=true;
                    }
                }
                var samples=InspectCapture(file,Sidebar/Screen.width);
                if (name=="storm") visible=samples;
                if (hidden && samples.SequenceEqual(visible))
                    throw new InvalidOperationException("Hiding the controls left the frozen screen unchanged.");
            }
        }

        void CheckSelection(int w,int s,int v,int p)
        {
            if (world!=w || species!=s || variant!=v || population!=p)
                throw new InvalidOperationException($"Expected {w}/{s}/{v}/{p}, selected {world}/{species}/{variant}/{population}");
            if (!stage.Camera || stage.Triangles<=0 || !(stage.Height>0) || !float.IsFinite(stage.Height))
                throw new InvalidOperationException($"Invalid stage {w}/{s}/{v}/{p}, triangles={stage.Triangles}, height={stage.Height}");
        }

        static bool PngComplete(string file)
        {
            if (!File.Exists(file)) return false;
            try
            {
                using var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                if (stream.Length<45) return false;
                // IEND including its fixed CRC. Existence alone races Unity's
                // asynchronous writer, especially during high resolution captures.
                stream.Seek(-8,SeekOrigin.End);
                using var reader=new BinaryReader(stream);
                return reader.ReadUInt64()==0x826042ae444e4549UL;
            }
            catch (IOException) { return false; }
        }

        static byte[] InspectCapture(string file,float panel)
        {
            var image=new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                if (!image.LoadImage(File.ReadAllBytes(file)) || image.width<64 || image.height<64)
                    throw new InvalidDataException($"Unreadable viewer screenshot at {file}");
                var samples=new byte[128*72];
                int min=255,max=0,sidebarMin=255,sidebarMax=0;
                for (int i=0;i<samples.Length;i++)
                {
                    Color32 pixel=image.GetPixel((i%128)*image.width/128,(i/128)*image.height/72);
                    byte value=(byte)((pixel.r+2*pixel.g+pixel.b)/4);
                    min=Math.Min(min,value);
                    max=Math.Max(max,value);
                    if ((i%128)/128f>1-panel)
                    {
                        sidebarMin=Math.Min(sidebarMin,value);
                        sidebarMax=Math.Max(sidebarMax,value);
                    }
                    samples[i]=value;
                }
                if (max-min<12) throw new InvalidDataException($"Blank viewer screenshot at {file}");
                if (panel>0 && sidebarMax-sidebarMin<20)
                    throw new InvalidDataException($"Missing IMGUI controls in {file}");
                Debug.Log($"FLORA CHECK {Path.GetFileName(file)} {image.width}x{image.height} range={min}..{max}");
                return samples;
            }
            finally { Destroy(image); }
        }
    }
}
