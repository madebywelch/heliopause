#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class WalkChecks
    {
        static IEnumerator OnFoot()
        {
            var settings=InputSystem.settings;
            settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            void Press(params Key[] keys) => InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys));
            float before=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            var aisle=Fleet.Active.Deck.Spawn;
            game.Alight(aisle,0,0);
            yield return new WaitForSeconds(.4f);
            Check(!game.AtTitle && !game.Halted && feet.Grounded,$"walking on Kestrel at {body.position}, title {game.AtTitle}, halted {game.Halted}");
            float standing=motor.height;
            foreach(var key in new[]{Key.LeftCtrl,Key.RightCtrl})
            {
                Press(key);
                yield return new WaitForSeconds(.4f);
                float eye=Eye-body.position.y;
                Check(feet.Crouched && feet.Grounded && eye is >1 and <1.25f && motor.height<standing-.25f,
                    $"{key} lowers the eye to {eye:F2} m and capsule to {motor.height:F2} m");
                if(key==Key.LeftCtrl)
                {
                    Box(aisle+new Vector3(-.5f,1.34f,-.5f),aisle+new Vector3(.5f,1.44f,.5f));
                    Physics.SyncTransforms();
                    Press();
                    yield return new WaitForSeconds(.6f);
                    Check(feet.Crouched && motor.height<standing-.25f,"low overhead prevents standing");
                    UnityEngine.Object.DestroyImmediate(boxes[0]);
                    boxes.Clear();
                }
                Press();
                yield return new WaitForSeconds(.8f);
                Check(!feet.Crouched && feet.Grounded && Mathf.Abs(motor.height-standing)<.01f,$"standing again after {key}");
            }

            game.Alight(aisle,-90,0);
            Press(Key.D);
            yield return new WaitForSeconds(.2f);
            int jumps=feet.Jumps;
            Press(Key.D,Key.Space);
            for(float end=Time.time+.35f;feet.Jumps==jumps && Time.time<end;) yield return null;
            int contacts=feet.Contacts;
            float launch=body.position.z;
            Press(Key.A);
            yield return null;
            float reverse=body.position.z;
            Press();
            yield return null;
            Check(!feet.Grounded && reverse>launch && body.position.z>reverse,"opposite strafe and release preserve takeoff direction");
            Press(Key.Space);
            yield return null;
            Press();
            Check(!feet.Grounded && feet.Jumps==jumps+1 && feet.Contacts==contacts,"no second jump or footfall in the air");
            for(float end=Time.time+2;!feet.Grounded && Time.time<end;) yield return null;
            float landed=body.position.z;
            Press(Key.A);
            yield return new WaitForSeconds(.25f);
            Press();
            Check(feet.Grounded && body.position.z<landed,"opposite strafe takes effect on landing");

            var dial=game.GetComponent<Instruments>();
            bool audio=SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
            AudioClip previous=null;
            float pace=0;
            foreach(var key in new[]{Key.None,Key.LeftShift,Key.RightShift})
            {
                game.Alight(aisle,0,0);
                yield return new WaitForSeconds(.2f);
                if(key==Key.None) Press(Key.W); else Press(Key.W,key);
                int count=feet.Contacts;
                int startCount=count;
                float from=0;
                for(int i=0;i<20;i++)
                {
                    if(i==12) from=body.position.z;
                    yield return null;
                    if(feet.Contacts==count) continue;
                    count=feet.Contacts;
                    previous=Heel("Cabin",previous,audio);
                }
                Press();
                float speed=(body.position.z-from)*30/8;
                Check(count>startCount && !game.Outside && !game.Boosting && (key==Key.None ? speed>1.5f : speed>pace*1.5f),
                    $"deck footsteps at {speed:F2} m/s with {key}, no boost");
                if(key==Key.None) pace=speed;
                yield return new WaitForSeconds(.2f);
            }
            if(audio) Check(dial.Listed("Footstep deck")==1,"one row for all deck steps");

            bool Fabric(float pitch) => Array.Exists(game.sounds.GetComponentsInChildren<AudioSource>(),v=>
                v.clip && v.clip.name.StartsWith("Bunk",StringComparison.Ordinal) && v.isPlaying && v.volume>0 && Mathf.Abs(v.pitch-pitch)<.01f);
            foreach(var key in new[]{Key.E,Key.F})
            {
                game.Alight(KestrelWalk.BerthApproach,-90,46);
                yield return new WaitForSeconds(.3f);
                string prompt=game.Prompt;
                Press(Key.E);
                yield return null;
                Press();
                for(float end=Time.time+.3f;!game.Bunk.Moving && Time.time<end;) yield return null;
                Check(game.Seat==Expedition.Station.Berth && game.Bunk.Moving && (!audio || Fabric(1)),
                    $"lying down from '{prompt}' starts the fabric cue");
                if(audio)
                {
                    ListenNow();
                    Check(dial.Listed("Bunk")==1,"sound list names the bunk");
                }
                yield return new WaitForSeconds(.81f);
                var eye=game.eyes.transform;
                Check(!game.Bunk.Moving && Vector3.Distance(eye.position,Fleet.Active.Deck.Pillow)<.05f && eye.forward.x<0 && eye.forward.z<0,
                    $"resting at the pillow at {eye.position} facing {eye.forward}");
                Press(key);
                yield return null;
                Press();
                Check(game.Bunk.Moving && (!audio || Fabric(.93f)),$"{key} starts rising with the fabric cue");
                yield return new WaitForSeconds(.8f);
                Check(game.Seat==Expedition.Station.Walking && !game.Bunk.Moving && feet.Grounded && !game.Outside,
                    $"{key} returns to the deck at {body.position}");
            }

            if(Crossing(out var start))
            {
                game.Alight(start,0,0);
                yield return new WaitForSeconds(.4f);
                var track=game.GetComponent<Footprints>();
                int left=track?track.Left:0,right=track?track.Right:0;
                int count=feet.Contacts;
                AudioClip last=null;
                var surfaces=new HashSet<string>();
                Press(Key.W);
                for(int i=0;i<63;i++)
                {
                    yield return null;
                    if(count==feet.Contacts) continue;
                    count=feet.Contacts;
                    if(!feet.TryLeg(true,out _,out var l) || !feet.TryLeg(false,out _,out var r))
                    { Check(false,"missing sole pose at contact"); break; }
                    var sole=Vector3.Dot(l-r,body.forward)>0?l:r;
                    if(!Ground(sole,out var hit)) { Check(false,$"unsupported boot at {sole}"); break; }
                    string surface=Surface(hit);
                    surfaces.Add(surface);
                    last=Heel(surface,last,audio);
                }
                Press();
                Check(surfaces.Contains("Grass") && surfaces.Count>1,$"crossed {string.Join(", ",surfaces)} from {start} to {body.position}");
                track=game.GetComponent<Footprints>();
                Check(track && track.Left>left && track.Right>right && track.Count>0,"both boots leave tracks on shore");
                // Let the last swinging boot plant before timing recovery.
                yield return new WaitForSeconds(.4f);
                if(audio)
                {
                    foreach(string surface in surfaces)
                        Check(dial.Listed("Footstep "+surface.ToLowerInvariant())==1,$"one row for {surface} steps");
                    foreach(string cue in new[]{"Scuff loose","Scuff grass","Scuff hard","Scuff wet"})
                        Check(dial.Listed(cue)<=1,$"no duplicated {cue} rows");
                }
                if(track) yield return Shore(track,aisle);
            }
            else Check(false,"no bare ground to grass crossing");
            yield return Valley(keyboard);
            game.Alight(aisle,0,0);
            yield return new WaitForSeconds(.3f);
            Time.captureDeltaTime=before;
            InputSystem.RemoveDevice(keyboard);
        }

        // Audio advances in real time. A busy Studio can finish a short cue
        // before the next tenth of a simulated second when the list polls.
        static void ListenNow()
        {
            var dial=game.GetComponent<Instruments>();
            typeof(Instruments).GetField("nextListen",Hidden).SetValue(dial,0f);
            typeof(Instruments).GetMethod("Listen",Hidden).Invoke(dial,null);
        }

        static AudioClip Heel(string surface,AudioClip previous,bool audio)
        {
            if(audio) ListenNow();
            var clip=feet.LastFootfall;
            var voice=Array.Find(game.GetComponentsInChildren<AudioSource>(),v=>v.clip==clip && !v.loop && v.isPlaying);
            bool thunder=game.Outside && game.weather.StormSound?.HeelGain<.02f;
            Check(clip && clip!=previous && clip.name.StartsWith(surface,StringComparison.Ordinal) &&
                clip==Resources.Load<AudioClip>("Footsteps/"+clip.name) && (!audio || voice && (voice.volume>0 || thunder)),
                $"{surface} at {body.position} plays {clip} after {previous}");
            return clip;
        }

        static bool Ground(Vector3 at,out RaycastHit hit) =>
            Physics.Raycast(at+Vector3.up*.17f,Vector3.down,out hit,.34f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            GroundBed.Terrain(hit.collider);

        static string Surface(RaycastHit hit) => GroundBed.Read(game,hit).Surface switch
        {
            GroundBed.Kind.Sand => "Soil",
            GroundBed.Kind.Scree => "Rock",
            var kind => kind.ToString()
        };

        static bool LandAt(Vector3 p,out RaycastHit hit) =>
            Physics.Raycast(p+Vector3.up*30,Vector3.down,out hit,60,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            GroundBed.Terrain(hit.collider) && hit.normal.y>.94f;

        static bool Crossing(out Vector3 start)
        {
            for(int radius=16;radius<=80;radius+=8)
            for(int x=-radius;x<=radius;x+=2)
            for(int z=-radius;z<=radius;z++)
            {
                if(Math.Abs(x)<radius-8 && Math.Abs(z)<radius-8 || x*x+z*z<225) continue;
                var p=new Vector3(x,0,z);
                if(!LandAt(p,out var a) || !LandAt(p+Vector3.forward*4,out var b) ||
                    a.textureCoord2.x>.1f || b.textureCoord2.x<.32f) continue;
                bool clear=true;
                for(int i=0;i<=15 && clear;i++)
                for(int j=-1;j<=1;j++)
                    if(!LandAt(p+new Vector3(j*.3f,0,i*.4f),out var h) ||
                        i<=4 && Surface(h)=="Grass" || i>=8 && Surface(h)!="Grass")
                    { clear=false; break; }
                if(clear) { start=a.point+Vector3.up*.035f; return true; }
            }
            start=default;
            return false;
        }

        static IEnumerator Shore(Footprints track,Vector3 deck)
        {
            var flora=game.weather.GetComponent<FloraField>();
            flora.Refresh(true);
            var walker=Shader.GetGlobalVector("_FloraWalker");
            var marks=Shader.GetGlobalVectorArray("_FloraPrints");
            bool Leg(bool left,string side) => feet.TryLeg(left,out var knee,out var sole) &&
                Vector3.Distance(Shader.GetGlobalVector("_FloraKnee"+side),knee)<.01f &&
                Vector3.Distance(Shader.GetGlobalVector("_FloraSole"+side),sole)<.01f;
            var contact=Shader.GetGlobalVector("_FloraContact");
            Check(walker.w>1 && Vector3.Distance(walker,body.position)<.05f && contact.w==1 && Leg(true,"L") && Leg(false,"R"),
                "foliage follows the walker, knees and soles");
            Check(contact.y>0 && marks is {Length:>0} && marks[0].w>0 && Vector3.Distance(marks[0],body.position)<1.5f,
                "the last footfall bends vegetation at the boot");
            int total=track.Total, standing=track.Count;
            Footprints.Stamp(game,deck,Vector3.forward,true);
            Check(track.Total==total,"metal deck takes no soil print");
            yield return new WaitForSeconds(2.1f);
            flora.Refresh(true);
            Check(Shader.GetGlobalVector("_FloraContact").y==0 && standing>0 && track.Count==standing+track.Total-total,
                $"vegetation springs back, live {Shader.GetGlobalVector("_FloraContact").y}, prints {standing} to {track.Count}, new contacts {track.Total-total}");
            yield return CheckTreadDepth(game);
        }

        // Read the height map back. A print has to be a recess with a raised
        // rim at the place the boot struck, and its depth must match the boot.
        static IEnumerator CheckTreadDepth(Expedition e)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var up=e.transform.up;
            var toe=Vector3.ProjectOnPlane(e.transform.forward,up).normalized;
            float depth=0;
            Vector3 strike=default;
            for(int i=0;i<24 && depth<.012f;i++)
            {
                strike=e.transform.position+Quaternion.AngleAxis(i*47,up)*toe*(.5f+.1f*i);
                if(Physics.Raycast(strike+up*2,-up,out var bed,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    depth=Footprints.Stamp(e,strike=bed.point,toe,true);
            }
            Check(depth>=.012f,$"soft ground on shore takes a {1000*depth:F0} mm print");
            yield return null;
            yield return null;
            var map=(RenderTexture)Shader.GetGlobalTexture("_TreadNearMap");
            var frame=Shader.GetGlobalVector("_TreadNear");
            int reach=Mathf.CeilToInt(.3f/frame.w);
            var p=e.Rotation*strike;
            int x=Mathf.RoundToInt(((p.x-frame.x)*frame.z+.5f)*map.width)-reach;
            int y=Mathf.RoundToInt(((p.z-frame.y)*frame.z+.5f)*map.height)-reach;
            var read=UnityEngine.Rendering.AsyncGPUReadback.Request(map,0,x,2*reach,y,2*reach,0,1,TextureFormat.RGFloat);
            read.WaitForCompletion();
            if(read.hasError) { Check(false,"tread map readback failed"); yield break; }
            float low=0, high=0, packed=0;
            foreach(var h in read.GetData<Vector2>())
            {
                low=Mathf.Min(low,h.x);
                high=Mathf.Max(high,h.x);
                packed=Mathf.Max(packed,h.y);
            }
            Check(low<-.8f*depth && low>-1.6f*depth && high>.1f*depth && high<depth && packed>.5f,
                $"the print is cut {-1000*low:F0} mm into the ground with a {1000*high:F0} mm rim");
        }

        static IEnumerator LandingKnock(Keyboard keyboard,Vector3 ground,Vector3 up)
        {
            var pad=InputSystem.AddDevice<Gamepad>();
            var hands=game.Hands;
            bool saved=game.Settings.rumble;
            InputSystem.QueueStateEvent(pad,new GamepadState { rightStick=Vector2.right });
            yield return null;
            InputSystem.QueueStateEvent(pad,new GamepadState());
            yield return null;
            Check(hands.OnPad && game.Outside,"virtual controller active in the valley");

            // Advance the feet and the motors together, independent of editor frame time.
            foreach(var (height,enabled) in new[]{(.3f,true),(.9f,true),(4f,false),(4f,true)})
            {
                game.Settings.rumble=enabled;
                game.Alight(ground+up*height,0,0);
                Physics.SyncTransforms();
                int pulses=0,frames=0,jumps=feet.Jumps;
                bool aligned=true;
                float peak=0;
                for(int i=0;i<240;i++)
                {
                    int contacts=feet.Contacts;
                    bool quiet=hands.Motors==Vector2.zero;
                    // Follow the small step with an ordinary hop and a blow to the parked ship.
                    Step(Vector3.zero,jump:height==.3f && i==60);
                    if(height==.3f && i==180) hands.Bump(9);
                    hands.Feel(game,Tick);
                    if(hands.Motors==Vector2.zero) continue;
                    frames++;
                    peak=Mathf.Max(peak,hands.Motors.x);
                    if(!quiet) continue;
                    pulses++;
                    aligned &= feet.Grounded && feet.Contacts>contacts && feet.LastFootfall;
                }
                bool hard=height==4 && enabled;
                Check(feet.Grounded && aligned && hands.Motors==Vector2.zero && (height!=.3f || feet.Jumps>jumps) &&
                    (hard ? pulses==1 && frames<=10 && peak is >0 and <=.25f : frames==0),
                    $"drop {height} m, vibration {enabled}, {pulses} knocks over {frames} ticks, peak {peak:F2}");
            }
            game.Settings.rumble=saved;
            // Switch back before unplugging so the game does not pause.
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.A));
            yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            InputSystem.RemoveDevice(pad);
        }

        static IEnumerator Valley(Keyboard keyboard)
        {
            var home=LandingSite.Current;
            // The old recall threshold was six metres below deck, even on dry land.
            const int x=-53436,z=-52164;
            if(!LandingSite.Survey(OceanWorld.World,x,z,OceanWorld.Height(x,z),out var site,out _))
            { Check(false,$"no clearing above the valley at {x},{z}"); yield break; }
            game.Alight(Fleet.Active.Deck.Spawn,0,0);
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            yield return new WaitForSeconds(1.5f);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            RaycastHit ground=default;
            for(int i=0;i<3000;i++)
            {
                var p=new Vector3(Mathf.Cos(i*2.39996f),0,Mathf.Sin(i*2.39996f))*(15+i*.02f);
                if(!LandAt(p,out var h) || h.point.y>=-6.65f || Vector3.Dot(h.point,up)+site.Deck<2 ||
                    Physics.CheckCapsule(h.point+up*.45f,h.point+up*2.2f,.35f)) continue;
                ground=h;
                break;
            }
            Check(ground.collider,$"dry valley below {site.East},{site.North} deck {site.Deck} at {ground.point}");
            if(ground.collider)
            {
                game.Alight(ground.point+up*.035f,0,0);
                yield return new WaitForSeconds(.45f);
                Check(game.Outside && feet.Grounded && body.position.y< -6 && game.Recovery==0,$"standing below deck at {body.position}");
                int jumps=feet.Jumps;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Space));
                for(float end=Time.time+.35f;feet.Jumps==jumps && Time.time<end;) yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                float top=0;
                bool safe=true;
                for(float end=Time.time+2.5f;!feet.Grounded && Time.time<end;)
                {
                    float gap=Vector3.Dot(up,body.position-ground.point);
                    safe &= game.Outside && gap>=-.06f && game.Recovery==0;
                    top=Mathf.Max(top,gap);
                    yield return null;
                }
                Check(safe && game.Outside && feet.Grounded && feet.Jumps==jumps+1 && top>.4f && game.Recovery==0 &&
                    Vector3.Distance(body.position,ground.point)<.15f,$"jump rises {top:F2} m and returns to {body.position} without recall");
                yield return LandingKnock(keyboard,ground.point,up);
            }
            game.Local.Park(home);
            game.StopTurn(home.Pose);
        }
    }
}
#endif
