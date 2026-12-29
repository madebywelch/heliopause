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

            if(species==BroomSlot)
            {
                foreach(var frame in CheckHoarbroom(folder)) yield return frame;
                yield break;
            }
            float Warm(float light,float moisture) => Thawfold.Opening(light,moisture,6);
            if(Warm(.25f,.5f)!=1 || Thawfold.Opening(.25f,.5f,0)!=0 ||
                Thawfold.Opening(.25f,.5f,3)!=.5f || Warm(.25f,.05f)!=0 ||
                Warm(0,.5f)!=0 || Warm(.25f,.5f)!=1)
                throw new InvalidOperationException("Thawfold climate response failed.");

            // Names after the folder limit the run to those pictures.
            var args=Environment.GetCommandLineArgs();
            var named=args.Skip(Array.IndexOf(args,"--viewer-check")+2).TakeWhile(a=>!a.StartsWith("-")).ToArray();
            if(named.Length==0) foreach(var frame in Survey()) yield return frame;

            // All stills include the native Player composition. In
            // particular, rendering the stage camera alone would skip IMGUI.
            var shots=new (string name,int world,int species,int variant,int population,FaunaPose pose)[]
            {
                ("tidewillow",0,0,2,0,default),
                ("amber-cushion",1,2,2,1,default),
                ("crown-spire",1,0,0,1,default),
                ("vesper-fungi",0,4,2,0,default),
                ("backsilver-young",0,SurfSlot,0,0,default),
                ("backsilver-old",0,SurfSlot,0,0,default),
                ("hollowheath-young",0,HeathSlot,1,0,default),
                ("hollowheath-old",0,HeathSlot,1,0,default),
                ("thawfold-open",2,ThawfoldSlot,2,0,default),
                ("thawfold-half",2,ThawfoldSlot,1,0,default),
                ("thawfold-closed",2,ThawfoldSlot,0,0,default),
                ("ship",0,ShipSlot,0,0,default),
                ("entry",0,ShipSlot,0,0,default),
                ("closed",0,ShipSlot,0,0,default),
                ("sounder",0,ShipSlot,0,0,default),
                ("hold",0,ShipSlot,0,0,default),
                ("young",0,FaunaSlot,0,0,FaunaPose.Walk),
                ("elder",0,FaunaSlot,0,0,FaunaPose.Watch),
                ("riftstalker",0,FaunaSlot,0,0,FaunaPose.Walk),
                ("sprout",0,1,1,0,default),
                ("broad",0,1,1,0,default),
                ("pale",0,1,1,0,default),
                ("dwarf",0,1,1,0,default),
                ("reedhart",0,FaunaSlot,0,0,FaunaPose.Walk),
                ("reedhart-watch",0,FaunaSlot,0,0,FaunaPose.Watch),
                ("reedhart-graze",0,FaunaSlot,0,0,FaunaPose.Graze),
                ("reedhart-step-left",0,FaunaSlot,0,0,FaunaPose.StepLeft),
                ("sailback",1,FaunaSlot,0,0,FaunaPose.Flee),
                ("sailback-graze",1,FaunaSlot,0,0,FaunaPose.Graze),
                ("sailback-reverse",1,FaunaSlot,0,0,FaunaPose.Reverse),
                ("tidecrown",2,FaunaSlot,0,0,FaunaPose.Flee),
                ("tidecrown-turn-right",2,FaunaSlot,0,0,FaunaPose.TurnRight),
                ("frostback",3,FaunaSlot,0,0,FaunaPose.Flee),
                ("frostback-lying",3,FaunaSlot,0,0,FaunaPose.LieDown),
                ("frostback-rising",3,FaunaSlot,0,0,FaunaPose.Rise),
                ("lumen-tree",2,0,1,0,default),
                ("rime-tree",3,0,0,1,default),
                ("storm",0,0,2,0,default),
                ("hidden",0,0,2,0,default)
            };
            byte[] visible=null;
            foreach (var (name,w,s,v,p,pose) in shots)
            {
                if(named.Length>0 && !named.Contains(name)) continue;
                hidden=name=="hidden";
                if (!hidden)
                {
                    paused=false;
                    sounder=name is "sounder" or "hold";
                    stairs=name is "closed" or "sounder"?0:1;
                    ramp=name=="hold"?1:0;
                    hunter=name=="riftstalker";
                    age=name switch { "sprout" or "young" or "backsilver-young" or "hollowheath-young"=>0, "elder" or "backsilver-old" or "hollowheath-old"=>3, _=>2 };
                    mutation=name switch {
                        "broad"=>FloraMutation.Broad,"pale"=>FloraMutation.Pale,
                        "dwarf"=>FloraMutation.Dwarf,_=>FloraMutation.None
                    };
                    // Capture the rise on the same animal just seen resting.
                    if(pose!=FaunaPose.Rise) Select(w,s,v,p);
                    if(name is "entry" or "closed") EntryView();
                    if(name=="hold") VesselView(126,10,0,1.38f);
                    if(name is "sounder" or "sprout" or "young" or "riftstalker" or "reedhart") ResetView();
                    if (Animal)
                    {
                        SetMotion((int)pose);
                        float time=pose switch { FaunaPose.LieDown=>2.5f, FaunaPose.Rise=>.7f, _=>.85f };
                        while(time>0)
                        {
                            yield return null;
                            time-=Mathf.Min(.05f,Time.unscaledDeltaTime);
                        }
                    }
                    if (name=="storm")
                    {
                        speed=22;
                        bearing=90;
                        rain=1;
                    }
                    if(!Animal) for (int i=0;i<25;i++) yield return null;
                    paused=name=="storm";
                }
                // Freeze the same storm twice so the second still exercises
                // hiding the controls without switching subjects or weather.
                yield return null;
                CheckSelection(w,s,v,p);
                if(Folding || Heath) Debug.Log($"FLORA CHECK {name} {stage.Triangles} triangles");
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

        IEnumerable Survey()
        {
            int plants=0;
            for (int w=0;w<OceanWorld.PlanetCount;w++)
            for (int s=0;s<=4;s++)
            for (int v=0;v<FloraLineage.Varieties;v++)
            for (int p=0;p<(s==4 ? 1 : FloraLineage.Populations);p++)
            {
                Select(w,s,v,p);
                yield return null;
                CheckSelection(w,s,v,p);
                plants++;
            }
            for(age=0;age<4;age++)
            {
                Select(0,SurfSlot,0,0);
                yield return null;
                CheckSelection(0,SurfSlot,0,0);
                Debug.Log($"FLORA CHECK Backsilver {StageName} {stage.Triangles} triangles");
            }
            age=2;
            Select(0,ShipSlot,0,0);
            yield return null;
            CheckSelection(0,ShipSlot,0,0);
            for (int w=0;w<OceanWorld.PlanetCount;w++)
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
                    CheckMotion(w,stage.Motion);
                }
                Select(w,favorite,0,0);
                yield return null;
                CheckSelection(w,favorite,0,0);
            }
            Debug.Log($"FLORA CHECK surveyed {plants} plants, the ship and {OceanWorld.PlanetCount} animals in {Motions.Length} poses with favorite plants");
        }

        // Validate the actual steering and posture channels independent of
        // display refresh, including the full descent of a standalone Rise.
        static void CheckMotion(int world,FaunaPose pose)
        {
            var preview=new FaunaPreview();
            preview.Show(world);
            preview.Play(pose);
            float deepest=0;
            const float dt=1f/60;
            for(int i=0;i<270;i++)
            {
                float previous=preview.Subject.Rest;
                preview.Step(dt,i*dt);
                float rest=preview.Subject.Rest;
                if(!float.IsFinite(rest) || Mathf.Abs(rest-previous)>.03f)
                    throw new InvalidOperationException($"Discontinuous posture in {world}/{pose} at {i}");
                deepest=Mathf.Max(deepest,rest);
            }
            var p=preview.Subject;
            bool valid=pose switch {
                FaunaPose.Graze=>p.Feeding && p.Graze==1,
                FaunaPose.Watch=>p.Watching && p.Vigilance==1,
                FaunaPose.Stand=>p.Rest==0 && p.Speed==0 && p.Graze==0,
                FaunaPose.Flee=>p.Running && p.Speed>3 && p.Travel.y>.99f,
                FaunaPose.Walk=>p.Speed>1 && p.Travel.y>.99f,
                FaunaPose.Reverse=>p.Speed>0 && p.Travel.y<-.99f,
                FaunaPose.StepLeft=>p.Speed>0 && p.Travel.x<-.99f,
                FaunaPose.StepRight=>p.Speed>0 && p.Travel.x>.99f,
                FaunaPose.TurnLeft=>p.Speed==0 && p.TurnRate<-.1f,
                FaunaPose.TurnRight=>p.Speed==0 && p.TurnRate>.1f,
                FaunaPose.LieDown=>p.Rest==1,
                FaunaPose.Rise=>deepest==1 && p.Rest==0,
                _=>false
            };
            if(!valid || !float.IsFinite(p.Phase))
                throw new InvalidOperationException($"Unexpected motion in {world}/{pose}: speed {p.Speed}, travel {p.Travel}, turn {p.TurnRate}, rest {p.Rest}");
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
