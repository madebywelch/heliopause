using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Copied into the disposable project by render.sh. Record only the Unity
    // mix. AudioRenderer replaces hardware playback during the capture.
    [InitializeOnLoad]
    public static class StormPreview
    {
        const int Hz = 30, Duration = 42;
        const string Armed = "Heliopause.StormPreview.Armed";
        static string Output => Environment.GetEnvironmentVariable("HELIOPAUSE_STORM_OUTPUT");
        static bool recording;

        static StormPreview()
        {
            if (string.IsNullOrEmpty(Output)) return;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Armed,false)) return;
                SessionState.SetBool(Armed,false);
                Time.captureFramerate = Hz;
                AudioListener.volume = 0;
                AudioListener.pause = true;
                var config = AudioSettings.GetConfiguration();
                if (config.speakerMode != AudioSpeakerMode.Stereo || !AudioRenderer.Start())
                {
                    Finish("Stereo AudioRenderer unavailable");
                    return;
                }
                recording = true;
                var game = Object.FindAnyObjectByType<Expedition>();
                game.eyes.enabled = false;
                game.sounds.score = Array.Empty<AudioClip>();
                game.StartCoroutine(Record(game));
            };
        }

        public static void Start()
        {
            if (!Application.isBatchMode || string.IsNullOrEmpty(Output) || !File.Exists(".storm-preview"))
                throw new InvalidOperationException("Use Tools/Tests/Storm/render.sh in a temporary project.");
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            SessionState.SetBool(Armed,true);
            EditorApplication.EnterPlaymode();
        }

        static void Finish(string failure = null)
        {
            AudioListener.volume = 0;
            AudioListener.pause = true;
            foreach (var voice in Object.FindObjectsByType<AudioSource>()) voice.Stop();
            if (recording) AudioRenderer.Stop();
            if (failure != null) Debug.Log("STORM FAIL " + failure);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        // Drive the walk using the game's normal input and automatic reseal.
        static void Drive(Expedition game, Keyboard keys, Mouse mouse, int frame)
        {
            float t = frame/(float)Hz;
            float x = game.transform.position.x;
            float yaw = 0, pitch = 5;
            Key key = Key.None;
            if (t >= 10 && t < 25)
            {
                yaw = t < 12 ? 84.3f : 90;
                pitch = t < 12 ? 15 : 6;
                if (frame == 11*Hz) key = Key.E;
                if (t > 13 && x < 5.6f) key = Key.W;
            }
            else if (t >= 25 && t < 32)
            {
                yaw = -90;
                pitch = 4;
                if (t >= 26 && x > 3.04f) key = Key.W;
                if (t >= 27 && t < 29)
                {
                    var target = new Vector3(1.83f,1.17f,-3.32f) - game.eyes.transform.position;
                    yaw = Mathf.Atan2(target.x,target.z)*Mathf.Rad2Deg;
                    pitch = Mathf.Atan2(-target.y,new Vector2(target.x,target.z).magnitude)*Mathf.Rad2Deg;
                }
                if (frame == 28*Hz) key = Key.E;
                if (t >= 29.35f && x > .26f) key = Key.W;
            }
            var motion = new Vector2(Mathf.DeltaAngle(game.transform.eulerAngles.y,yaw),
                -Mathf.DeltaAngle(game.eyes.transform.localEulerAngles.x,pitch));
            InputSystem.QueueStateEvent(mouse,new MouseState { delta = motion/game.Settings.look });
            InputSystem.QueueStateEvent(keys,key == Key.None ? new KeyboardState() : new KeyboardState(key));
            InputSystem.Update();
        }

        static IEnumerator Record(Expedition game)
        {
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            var keys = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            yield return null;
            game.Settings = new FlightSettings { music = 0 };
            AudioListener.volume = game.Settings.volume;
            AudioListener.pause = false;
            int rate = AudioSettings.outputSampleRate;
            File.WriteAllText(Path.Combine(Output,"rate"),rate.ToString());
            Debug.Log($"STORM {rate} Hz stereo, {Hz} fps, music off, master {AudioListener.volume:F2}");
            var voices = game.sounds.GetComponentsInChildren<AudioSource>();
            int cues = 0, footsteps = game.Feet.Contacts, flashes = 0;
            bool open = false, outside = false;
            float previousFlash = 0, peak = 0;
            long samples = 0;
            double power = 0;
            int crossings = 0;
#if !LEGACY_STORM
            var storm = game.weather.StormSound;
            int arrivals = 0;
            float expected = 0;
#endif
            using (var trace = new StreamWriter(Path.Combine(Output,"run.csv")))
            using (var output = new BinaryWriter(File.Create(Path.Combine(Output,"listener.f32"))))
            {
                trace.WriteLine("sec,sample,x,y,z,open,outside,rain,flash,peak,rms,cue,footsteps,exposure,thunder");
                for (int i = 0; i < Duration*Hz; i++)
                {
                    Drive(game,keys,mouse,i);
                    yield return null;
                    float t = i/(float)Hz;
                    var p = game.transform.position;
                    if (outside != game.Outside) crossings++;
                    if (open != game.DoorOpen || outside != game.Outside)
                        Debug.Log($"STORM {t:F3}s hatch open={game.DoorOpen} outside={game.Outside} at {p:F2}");
                    open = game.DoorOpen;
                    outside = game.Outside;
                    string cue = "", thunder = "", exposure = "";
                    var next = cues%2 == 0 ? game.sounds.hatchOpen : game.sounds.hatchClose;
                    foreach (var voice in voices)
                    {
                        if (!next || voice.clip != next || !voice.isPlaying || voice.volume <= 0) continue;
                        cue = next.name;
                        cues++;
                        Debug.Log($"STORM {t:F3}s {cue} gain={voice.volume:F3}");
                        break;
                    }

                    var air = game.weather.Airflow;
                    float flash = Shader.GetGlobalFloat("_SheetFlash");
                    if (flash > .08f && previousFlash <= .08f)
                    {
                        flashes++;
                        Debug.Log($"STORM {t:F3}s flash {flashes} strength={flash:F3} outside={outside}");
#if !LEGACY_STORM
                        expected = t + air.Discharge.magnitude/343;
#endif
                    }
                    previousFlash = flash;
#if !LEGACY_STORM
                    exposure = storm.Exposure.ToString("F4",System.Globalization.CultureInfo.InvariantCulture);
                    if (storm.ThunderCount != arrivals)
                    {
                        var source = storm.Thunder;
                        if (++arrivals != storm.ThunderCount || arrivals != flashes || Mathf.Abs(t-expected) > .05f ||
                            !source.isPlaying || !source.clip || source.volume <= 0 || outside != (arrivals == 2))
                        {
                            Finish($"Thunder {arrivals} at {t:F3}s, expected {expected:F3}s. Playing={source.isPlaying}, outside={outside}");
                            yield break;
                        }
                        thunder = source.clip.name;
                        Debug.Log($"STORM {t:F3}s {thunder} expected={expected:F3}s gain={source.volume:F3} exposure={exposure}");
                    }
#endif
                    int n = AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer = new NativeArray<float>(2*n,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                    if (n == 0 || !AudioRenderer.Render(buffer))
                    {
                        Finish($"Missing mix at frame {i}");
                        yield break;
                    }
                    float framePeak = 0;
                    double sum = 0;
                    foreach (float sample in buffer)
                    {
                        if (!float.IsFinite(sample) || Mathf.Abs(sample) >= 1)
                        {
                            Finish($"Invalid or clipping sample {sample} at frame {i}");
                            yield break;
                        }
                        output.Write(sample);
                        framePeak = Mathf.Max(framePeak,Mathf.Abs(sample));
                        sum += sample*sample;
                    }
                    trace.WriteLine(FormattableString.Invariant($"{t:F3},{samples},{p.x:F3},{p.y:F3},{p.z:F3},{open},{outside},{air.Rain:F4},{flash:F4},{framePeak:F6},{Math.Sqrt(sum/(2*n)):F7},{cue},{game.Feet.Contacts-footsteps},{exposure},{thunder}"));
                    samples += n;
                    peak = Mathf.Max(peak,framePeak);
                    power += sum;
                }
            }
#if !LEGACY_STORM
            if (arrivals != flashes)
            {
                Finish($"Heard {arrivals} thunder arrivals for {flashes} flashes");
                yield break;
            }
#endif
            string summary = $"{samples/(double)rate:F3}s peak={peak:F5} RMS={Math.Sqrt(power/(2*samples)):F6} " +
                $"flashes={flashes} hatch cues={cues} crossings={crossings} steps={game.Feet.Contacts-footsteps}";
            if (peak < .0005f || Math.Abs(samples/(double)rate-Duration) > .1 || flashes != 3 || cues != 4 ||
                crossings != 2 || game.Feet.Contacts == footsteps || open || outside || !game.seal.enabled)
            {
                Finish(summary);
                yield break;
            }
            Debug.Log("STORM PASS " + summary);
            Finish();
        }
    }
}
