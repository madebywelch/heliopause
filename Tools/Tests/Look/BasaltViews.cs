using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Read the active renderer, including the copied faces on ore tiles.
        // Mirror RockLift using the clock and TEXCOORD0 sent to the shader.
        static float DrawnCrown(MeshCollider rock, Vector3 peak, List<Vector3> points, List<Vector4> tags)
        {
            var renderer = rock.GetComponentsInChildren<MeshRenderer>().First(r => r.enabled && r.gameObject.activeInHierarchy);
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            mesh.GetVertices(points);
            mesh.GetUVs(0, tags);
            int index = points.FindIndex(p => p.x == peak.x && p.z == peak.z && p.y == peak.y);
            if (index < 0) throw new InvalidOperationException($"Missing basalt peak in {mesh.name}");
            var ore = tags[index];
            float t = Mathf.Max(0, Shader.GetGlobalVector("_GroundClock").x + ore.x + 2);
            float lift = ore.x < -1 && ore.y == 0 ? Mathf.Max(0, -ore.z + t*(ore.w - 4.9f*t)) : 0;
            return points[index].y + lift;
        }

        [LookView("basalt-fall")]
        static IEnumerator BasaltFall(Vector3 spot, Vector3 light)
        {
            yield return Home();
            if (game.Hull != ShipType.Swift) throw new InvalidOperationException("Swift required");
            game.Settings.music = 0;
            game.Pack.Reset();
            Helmet(false);
            game.GetComponent<Instruments>().enabled = false;
            Place(spot, 0);
            yield return Frames(60);
            yield return TakeMultiTool();
            SetMode(HeldTools.ClawMode.Dig);
            yield return Frames(45);
            var sites = game.weather.Islands.DigSites();
            var sun = SolarSystem.Observe(game).Direction;
            var used = new List<Vector3>();
            float prior = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f/30;
            using var film = File.Create(Path.Combine(Folder,"basalt.mjpeg.txt"));
            using var sound = File.Create(Path.Combine(Folder,"basalt.pcm.txt"));
            var points = new List<Vector3>();
            var tags = new List<Vector4>();
            int offset = 0;
            Debug.Log($"LOOK basalt terrain {ReliefMap.Revision}, {sites.Count} sides, audio {AudioSettings.outputSampleRate} Hz");
            foreach (int size in new[]{2,5,2})
            {
                bool beside = film.Length > 0 && size == 2;
                bool done = false;
                int tries = 0;
                foreach (var s in sites.Where(s => Mathf.Abs(s.width-size)<.25f && s.height>.7f && s.half<1.85f)
                    .OrderBy(s => Mathf.Abs(s.width-size)*3 + s.half - Vector3.Dot(s.side,sun)*.6f
                        - Mathf.Min(2,s.height)*.6f + s.centre.magnitude*.003f))
                {
                    if (used.Any(p => Vector3.Distance(p,s.centre)<9)) continue;
                    var stand = s.centre+s.side*(beside ? 2.15f : size==5 ? 4.7f : 3.6f);
                    if (Mathf.Abs(Ground(stand).y-s.centre.y)>1) continue;
                    var aim = s.centre+s.side*(s.half+.08f);
                    Place(stand,0);
                    yield return Frames(20);
                    Look(aim);
                    typeof(GroundTool).GetProperty("Brush",Instance).SetValue(game.Cutter,size==5 ? 1.5f : .9f);
                    yield return Frames(25);
                    var eye = game.eyes.transform;
                    if (!Physics.Raycast(eye.position,eye.forward,out var hit,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                        || !GroundBed.Terrain(hit.collider) || Vector3.Distance(hit.point,aim)>.7f) continue;
                    if (++tries>8) break;
                    used.Add(s.centre);
                    using var frames = new MemoryStream();
                    using var audio = new MemoryStream();
                    using var pcm = new BinaryWriter(audio);
                    if (!AudioRenderer.Start()) throw new InvalidOperationException("No sound");
                    float drop = 0, drawn = 0, largest = 0;
                    var heights = new List<float>();
                    int fell = -1;
                    var start = game.transform.position;
                    try
                    {
                        for (int frame=0; frame<115; frame++)
                        {
                            Squeeze(frame>=15 && fell<0 ? MouseButton.Left : null);
                            if (beside && fell>=0 && frame>fell+30) Press(Key.S); else Press();
                            yield return Frames(1);
                            int n = AudioRenderer.GetSampleCountForCaptureFrame();
                            using var samples = new NativeArray<float>(n*2,Allocator.Temp);
                            if (n>0 && AudioRenderer.Render(samples))
                                foreach (float v in samples) pcm.Write((short)Mathf.Clamp(v*32767,-32768,32767));
                            frames.Write(Jpeg());
                            s.rock.sharedMesh.GetVertices(points);
                            var peak = points[s.peak];
                            drop = s.crown - peak.y;
                            float next = s.crown - DrawnCrown(s.rock, peak, points, tags);
                            largest = Mathf.Max(largest, Mathf.Abs(next - drawn));
                            drawn = next;
                            heights.Add(drawn);
                            if (fell<0 && drop>.14f) fell=frame;
                            if (fell>=0 && frame>=fell+(beside ? 53 : 40) || fell<0 && frame>=60) break;
                        }
                    }
                    finally
                    {
                        AudioRenderer.Stop();
                        Squeeze(null);
                        Press();
                    }
                    float away = Vector3.Dot(game.transform.position-start,s.side);
                    Debug.Log($"LOOK basalt width {s.width:F2} height {s.height:F2} half {s.half:F2} at {s.centre} fell frame {fell} drop {drop:F3} beside {beside} stepped {away:F2} m");
                    if (fell<0) continue;
                    // At 30 fps even a two metre fall ends below .22 m per frame.
                    bool smooth = largest < .25f && Mathf.Abs(drawn-drop) < .01f && heights.Any(h => h>.02f && h<drop-.02f);
                    Debug.Log($"LOOK basalt smooth {smooth} max step {largest:F3} drawn drop (m) from frame {offset}: " +
                        string.Join(" ", heights.Select(h => h.ToString("F3"))));
                    offset += heights.Count;
                    frames.WriteTo(film);
                    audio.WriteTo(sound);
                    done = true;
                    break;
                }
                if (!done) throw new InvalidOperationException($"No {size} m fall after {tries} attempts");
            }
            Time.captureDeltaTime = prior;
        }
    }
}
