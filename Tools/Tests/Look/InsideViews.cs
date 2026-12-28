#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Copied beside the runtime by render.sh. "doors" watches every frame while
    // each inside door moves and reports light that jumps and returns. "turn"
    // prices each heading aboard and says which part of the view it pays for.
    public static class InsideViews
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const int Wide=640, High=360, Cell=10;
        static Expedition game;
        static string folder;
        static Func<RenderTexture> screen;

        public static IEnumerator Visit(Expedition owner,string output,Func<RenderTexture> target,string part)
        {
            game=owner;
            folder=output;
            screen=target;
            yield return part switch { "turn"=>Turn(), "sight"=>Sight(), "shade"=>Shade(), "washroom"=>Washroom(), _=>Doors() };
        }

        // Every picture aboard must be the same with and without the culling,
        // whatever stands open. The clock stops so nothing else can differ.
        static IEnumerator Sight()
        {
            var into=new Texture2D(Wide,High,TextureFormat.RGB24,false);
            int compared=0, wrong=0, closed=0;
            var hatch=typeof(Expedition).GetMethod("ToggleHatch",Hidden);
            var lens=game.eyes.GetComponent<CameraResponse>();
            var places=new List<Vector3>{
                new(0,.05f,8.5f),new(-2.4f,.05f,3.2f),new(.6f,.05f,1.5f),new(0,.05f,-2.4f),new(-2.6f,.05f,-3.4f),
                new(1.2f,.05f,KestrelWalk.Entrance),new(2.35f,.05f,-4.4f),new(0,.05f,-5.1f),new(0,.05f,-5.62f),new(.4f,.05f,-6.3f),new(0,.05f,-8.6f)};
            if(Fleet.Active.Stern) places.AddRange(new Vector3[]{new(0,.05f,-9.65f),new(-.4f,.05f,-11),new(0,.05f,-13.6f),new(.8f,.05f,-16.6f)});
            yield return Sea();
            // Low sun reaches deepest into the rooms and throws the longest
            // shadows of things that stand out of view.
            foreach(string hour in new[]{"high","evening","morning"})
            foreach(string open in new[]{"nothing","bay","bay+hatch","bay+hatch+cargo+ramp"})
            {
                if(open=="nothing") yield return Shut(hour);
                Stand(new Vector3(0,.045f,1),180,0);
                game.enabled=lens.enabled=true;
                Time.timeScale=1;
                if(open=="bay") game.Bay.Door.Toggle();
                if(open=="bay+hatch") hatch.Invoke(game,null);
                if(open.EndsWith("ramp"))
                {
                    if(!Fleet.Active.Stern) continue;
                    game.Bay.CargoDoor.Toggle();
                    if(!game.ToggleCargoRamp()) throw new InvalidOperationException("The ramp did not lower");
                }
                yield return Frames(open.EndsWith("ramp")?500:140);
                if(open.Contains("hatch") && !game.SideHatchOpen) throw new InvalidOperationException("The hatch did not open");
                Time.timeScale=0;
                game.enabled=false;
                // The iris follows real time. Hold it, or its drift looks like a
                // difference, and mask the eyes here in its place.
                lens.enabled=false;
                game.eyes.fieldOfView=64;
                foreach(var feet in places)
                for(int h=0;h<24;h+=hour=="high"?1:2)
                {
                    game.eyes.transform.SetPositionAndRotation(feet+Vector3.up*1.62f,Quaternion.Euler(h%2==0?4:h%4==1?-22:28,h*15,0));
                    var pictures=new List<Color32[]>();
                    float most=9;
                    // The editor can show a stand-in the first time it meets a
                    // material. A real fault is still there on a second look.
                    for(int look=0;look<2 && most>=5;look++)
                    {
                        pictures.Clear();
                        foreach(bool culling in new[]{false,true})
                        {
                            Sightlines.Culling=culling;
                            Sightlines.Mask(game,game.eyes);
                            yield return Frames(3);
                            yield return new WaitForEndOfFrame();
                            pictures.Add(Grab(into));
                        }
                        float[] a=Cells(pictures[0]), b=Cells(pictures[1]);
                        most=0;
                        for(int c=0;c<a.Length;c++) most=Mathf.Max(most,Mathf.Abs(a[c]-b[c]));
                    }
                    if(Sightlines.Of(game,game.eyes).Empty) closed++;
                    compared++;
                    if(most<5) continue;
                    wrong++;
                    Debug.Log(FormattableString.Invariant($"LOOK sight {hour} {open} at {feet} heading {15*h}: differs by {most:F0}"));
                    if(wrong<=12) Sheet($"sight-{wrong}",pictures,new[]{0,1},2);
                }
            }
            UnityEngine.Object.Destroy(into);
            Debug.Log($"LOOK sight compared {compared} views aboard, {closed} show nothing outside, {wrong} differ");
            if(wrong>0) Debug.LogError("Culling changed a view from inside the ship");
        }

        // One mesh casts for a whole group of fittings. The light must fall
        // exactly as it did when each of them cast alone, inside and out.
        static IEnumerator Shade()
        {
            var into=new Texture2D(Wide,High,TextureFormat.RGB24,false);
            var lights=game.VesselLights;
            int compared=0, wrong=0;
            foreach(string hour in new[]{"high","evening"})
            {
                yield return Shut(hour);
                game.Bay.Door.Toggle();
                typeof(Expedition).GetMethod("ToggleHatch",Hidden).Invoke(game,null);
                yield return Frames(200);
                game.enabled=false;
                Time.timeScale=0;
                game.eyes.GetComponent<CameraResponse>().enabled=false;
                foreach(var (place,eye,target) in new[]{
                    ("belly",new Vector3(9,-.2f,6),new Vector3(0,-1,0)),("aft",new(7,2,-19),new(0,.8f,-8)),("port",new(-14,1.5f,-3),new(0,.5f,-3)),
                    ("stairs",new(9,1.2f,-6),new(4,-.4f,-4)),("quarter",new(17,5.5f,21),new(0,.8f,0)),("sill",new(5.4f,1.4f,-4.1f),new(0,1,-4)),
                    ("salon-fore",new(0,1.62f,-.4f),new(0,1.2f,9)),("salon-aft",new(.5f,1.62f,7),new(0,1,-2)),("floor",new(-.4f,1.62f,5),new(1,.1f,1)),
                    ("galley",new(1,1.62f,2.4f),new(-2.8f,.9f,.6f)),("helm",new(.8f,1.62f,6.4f),new(0,.9f,10)),("lobby",new(0,1.62f,-1.2f),new(2,.8f,-4.4f)),
                    ("engine",new(0,1.62f,-5.9f),new(-1.3f,.7f,-8)),("doorway",new(0,1.62f,-8.4f),new(0,1,-4)),("washroom",new(-1.2f,1.62f,-3.4f),new(-2.8f,1,-4.3f))})
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    game.eyes.fieldOfView=62;
                    Sightlines.Mask(game,game.eyes);
                    var pictures=new List<Color32[]>();
                    float most=9;
                    for(int look=0;look<2 && most>=4;look++)
                    {
                        pictures.Clear();
                        foreach(bool merged in new[]{false,true})
                        {
                            lights.Shade?.Dispose();
                            lights.Shade=merged?new HullShade(game.Model):null;
                            yield return Frames(12);
                            yield return new WaitForEndOfFrame();
                            pictures.Add(Grab(into));
                        }
                        float[] a=Cells(pictures[0]), b=Cells(pictures[1]);
                        most=0;
                        for(int c=0;c<a.Length;c++) most=Mathf.Max(most,Mathf.Abs(a[c]-b[c]));
                    }
                    compared++;
                    Debug.Log(FormattableString.Invariant($"LOOK shade {hour} {place}: differs by {most:F1}"));
                    if(most<4) continue;
                    wrong++;
                    Sheet($"shade-{hour}-{place}",pictures,new[]{0,1},2);
                }
                game.eyes.GetComponent<CameraResponse>().enabled=true;
            }
            UnityEngine.Object.Destroy(into);
            Debug.Log($"LOOK shade compared {compared} views, {wrong} differ");
            if(wrong>0) Debug.LogError("Merged shadows changed the light");
        }

        static IEnumerator Shut(string hour)
        {
            Time.timeScale=1;
            game.enabled=true;
            Stand(new Vector3(0,.045f,1),180,0);
            if(game.Bay.Door.Open) game.Bay.Door.Toggle();
            if(game.Bay.CargoDoor?.Open==true) game.Bay.CargoDoor.Toggle();
            if(game.SideHatchOpen) typeof(Expedition).GetMethod("ToggleHatch",Hidden).Invoke(game,null);
            if(game.RampUnsealed) game.ToggleCargoRamp();
            if(hour!="high")
            {
                float last=0;
                double t=0;
                for(;t<SolarSystem.Period;t+=SolarSystem.Period/2000)
                {
                    float y=SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time+t).Direction.y;
                    if(t>0 && y is >.10f and <.16f && y>last==(hour=="morning")) break;
                    last=y;
                }
                BinarySystem.Reset(BinarySystem.Time+t);
            }
            yield return Frames(500);
            Debug.Log($"LOOK sight {hour} sun {-RenderSettings.sun.transform.forward:F2}");
            if(game.DoorOpen) throw new InvalidOperationException("The ship did not close");
        }

        // The near sea has its own pass in some versions, which no layer stops.
        static IEnumerator Sea()
        {
            game.enabled=false;
            var sea=game.weather.sea.gameObject;
            game.eyes.transform.SetPositionAndRotation(new(0,1.67f,-7.4f),Quaternion.Euler(3,180,0));
            game.eyes.fieldOfView=64;
            var triangles=new int[2];
            for(int i=0;i<2;i++)
            {
                sea.SetActive(i==0);
                yield return Frames(12);
                triangles[i]=UnityStats.triangles;
            }
            sea.SetActive(true);
            Debug.Log($"LOOK sight sealed engine room: {triangles[0]} triangles, {triangles[1]} without a sea");
            if(triangles[0]-triangles[1]>2000) Debug.LogError("The sea is drawn behind closed doors");
        }

        static void Stand(Vector3 feet,float yaw,float pitch)
        {
            var body=game.GetComponent<CharacterController>();
            body.enabled=false;
            game.transform.position=feet;
            body.enabled=true;
            Physics.SyncTransforms();
            typeof(Expedition).GetField("yaw",Hidden).SetValue(game,yaw);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(game,pitch);
        }

        static IEnumerator Frames(int count)
        {
            for(int i=0;i<count;i++) yield return null;
        }

        static T Setting<T>() where T:VolumeComponent
        {
            var volume=GameObject.Find("Exposure").GetComponent<Volume>();
            if(!volume.profile.TryGet<T>(out var part)) throw new InvalidOperationException("Missing "+typeof(T).Name);
            return part;
        }

        // Small copies keep a whole stroke in memory. A flicker worth fixing
        // covers more than one cell of a 640 pixel picture.
        static Color32[] Grab(Texture2D into)
        {
            var source=screen();
            var small=RenderTexture.GetTemporary(Wide,High,0,RenderTextureFormat.ARGB32);
            source.filterMode=FilterMode.Bilinear;
            var prior=RenderTexture.active;
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(source,small,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(source,small);
            RenderTexture.active=small;
            into.ReadPixels(new Rect(0,0,Wide,High),0,0);
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(small);
            return into.GetPixels32();
        }

        static float[] Cells(Color32[] picture)
        {
            int columns=Wide/Cell, rows=High/Cell;
            var cells=new float[columns*rows];
            for(int y=0;y<High;y++)
            for(int x=0;x<Wide;x++)
            {
                var c=picture[y*Wide+x];
                cells[y/Cell*columns+x/Cell]+=(.299f*c.r+.587f*c.g+.114f*c.b)/(Cell*Cell);
            }
            return cells;
        }

        static void Sheet(string name,List<Color32[]> pictures,IList<int> chosen,int across)
        {
            int down=(chosen.Count+across-1)/across;
            var sheet=new Texture2D(across*Wide,down*High,TextureFormat.RGB24,false);
            for(int i=0;i<chosen.Count;i++)
                sheet.SetPixels32(i%across*Wide,(down-1-i/across)*High,Wide,High,pictures[chosen[i]]);
            File.WriteAllBytes(Path.Combine(folder,name+".png"),sheet.EncodeToPNG());
            UnityEngine.Object.Destroy(sheet);
        }

        // Film a door and a walking eye, then pose the same frames again and let
        // each one settle. Whatever differs is light that lagged, jumped or
        // flashed, because the geometry is identical.
        static IEnumerator Film(string label,Vector3 from,Vector3 to,Vector3 target,Action<float> tick,Action toggle,Func<float> read,Action<float> pose,float worst)
        {
            const int stroke=36, total=2*stroke+14;
            var into=new Texture2D(Wide,High,TextureFormat.RGB24,false);
            var live=new List<Color32[]>();
            var strokes=new List<float>();
            void Look(int frame)
            {
                var eye=Vector3.Lerp(from,to,Mathf.SmoothStep(0,1,frame/(float)(total-1)));
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            }
            Look(0);
            yield return Frames(20);
            for(int frame=0;frame<total;frame++)
            {
                if(frame is 4 or stroke+8) toggle();
                tick(1f/45);
                Look(frame);
                yield return null;
                yield return new WaitForEndOfFrame();
                live.Add(Grab(into));
                strokes.Add(read());
            }
            var pictures=new List<Color32[]>();
            float peak=0, sum=0;
            int at=0, seen=0;
            for(int frame=0;frame<total;frame+=2)
            {
                pose(strokes[frame]);
                Look(frame);
                yield return Frames(6);
                yield return new WaitForEndOfFrame();
                var settled=Grab(into);
                float[] a=Cells(live[frame]), b=Cells(settled);
                float most=0;
                int moved=0;
                for(int c=0;c<a.Length;c++)
                {
                    float d=Mathf.Abs(a[c]-b[c]);
                    most=Mathf.Max(most,d);
                    if(d>5) moved++;
                    sum+=d;
                    seen++;
                }
                if(moved>8) Debug.Log(FormattableString.Invariant($"LOOK doors   {label} frame {frame} stroke {strokes[frame]:F2}: {moved} cells off, most {most:F0}"));
                if(most<=peak) continue;
                peak=most;
                at=frame;
                pictures.Clear();
                pictures.Add(live[frame]);
                pictures.Add(settled);
            }
            UnityEngine.Object.Destroy(into);
            Debug.Log(FormattableString.Invariant($"LOOK doors {label}: worst {peak:F1} at frame {at} stroke {strokes[at]:F2} mean {sum/seen:F3}"));
            if(peak>worst) Sheet("doors-"+label,pictures,new[]{0,1},2);
        }

        // Hold the camera and the door still while the room images catch up with
        // a change of light. Each step should bring the picture closer.
        static IEnumerator Radiance(string label,Vector3 eye,Vector3 target)
        {
            game.enabled=true;
            game.systems.Toggle("Cabin");
            yield return Frames(120);
            game.enabled=false;
            game.systems.Toggle("Cabin");
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            yield return Frames(20);
            var into=new Texture2D(Wide,High,TextureFormat.RGB24,false);
            var live=new List<Color32[]>();
            for(int frame=0;frame<48;frame++)
            {
                if(frame>4) game.VesselLights.Update(game,1f/45);
                yield return null;
                yield return new WaitForEndOfFrame();
                live.Add(Grab(into));
            }
            var end=Cells(live[^1]);
            var line=new StringBuilder($"LOOK doors radiance {label}, distance from the final picture by frame:");
            float last=float.PositiveInfinity;
            int steps=0;
            for(int frame=0;frame<live.Count;frame++)
            {
                var cells=Cells(live[frame]);
                float off=0;
                for(int c=0;c<cells.Length;c++) off+=Mathf.Abs(cells[c]-end[c]);
                off/=cells.Length;
                if(Mathf.Abs(off-last)>.15f) steps++;
                last=off;
                line.Append(FormattableString.Invariant($" {off:F2}"));
            }
            UnityEngine.Object.Destroy(into);
            Debug.Log(line.Append($" in {steps-1} steps").ToString());
            Sheet("radiance-"+label,live,new[]{0,8,10,12,14,16,20,40},4);
        }

        // Turn on the spot opposite the washroom, two steps from the engineering
        // door, where the vanity mirror wakes its own camera. A picture that
        // stands still while the eye turns is a lost frame.
        static IEnumerator Washroom()
        {
            var into=new Texture2D(Wide,High,TextureFormat.RGB24,false);
            foreach(bool open in new[]{false,true})
            {
                Stand(new Vector3(-.2f,.045f,-3.4f),180,3);
                if(open) typeof(Joinery).GetMethod("SetWet",Hidden).Invoke(game.joinery,new object[]{true});
                yield return Frames(90);
                int errors=0, lost=0, dark=0;
                void Count(string message,string trace,LogType type) { if(type is LogType.Error or LogType.Exception) errors++; }
                Application.logMessageReceived+=Count;
                var pictures=new List<Color32[]>();
                float[] last=null;
                for(int frame=0;frame<120;frame++)
                {
                    Stand(new Vector3(-.2f,.045f,-3.4f),180+3*frame,3);
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    pictures.Add(Grab(into));
                    var cells=Cells(pictures[^1]);
                    float change=0, light=0;
                    for(int c=0;c<cells.Length;c++) { light+=cells[c]; if(last!=null) change+=Mathf.Abs(cells[c]-last[c]); }
                    if(last!=null && change/cells.Length<.2f) lost++;
                    if(light/cells.Length<2) dark++;
                    last=cells;
                }
                Application.logMessageReceived-=Count;
                Debug.Log($"LOOK doors washroom {(open?"open":"shut")}, one full turn of 120 frames: {lost} lost, {dark} black, {errors} render errors, wash door {game.joinery.WetAperture:F1}");
                var some=new int[24];
                for(int i=0;i<some.Length;i++) some[i]=24+i;
                if(open) Sheet("washroom-turn",pictures,some,6);
            }
            UnityEngine.Object.Destroy(into);
        }

        // Shut the hatch behind you while facing the engineering door. The room
        // images are redrawn for the new light, and must not arrive as a jump.
        static IEnumerator Sealing()
        {
            var lens=game.eyes.GetComponent<CameraResponse>();
            Stand(new Vector3(.2f,.045f,-3.6f),180,2);
            yield return Frames(30);
            lens.enabled=false;
            var hatch=typeof(Expedition).GetMethod("ToggleHatch",Hidden);
            var visor=typeof(Expedition).GetProperty("Visor",Hidden).GetValue(game);
            hatch.Invoke(game,null);
            yield return Frames(150);
            if(!game.SideHatchOpen) throw new InvalidOperationException("The hatch did not open");
            hatch.Invoke(game,null);
            var into=new Texture2D(Wide,High,TextureFormat.RGB24,false);
            float[] last=null;
            var line=new StringBuilder("LOOK doors sealing, mean change by frame:");
            float worst=0;
            for(int frame=0;frame<120;frame++)
            {
                visor.GetType().GetProperty("Worn",Hidden).SetValue(visor,0f);
                yield return null;
                yield return new WaitForEndOfFrame();
                var cells=Cells(Grab(into));
                if(last!=null)
                {
                    float step=0;
                    for(int c=0;c<cells.Length;c++) step+=Mathf.Abs(cells[c]-last[c]);
                    step/=cells.Length;
                    worst=Mathf.Max(worst,step);
                    line.Append(FormattableString.Invariant($" {step:F2}"));
                }
                last=cells;
            }
            UnityEngine.Object.Destroy(into);
            Debug.Log(line.Append(FormattableString.Invariant($" worst {worst:F2}")).ToString());
            lens.enabled=true;
        }

        // Come aboard, let the hatch seal, then open the engineering door and
        // walk through while the vented cabin is still being filled.
        static IEnumerator Boarding(float wait)
        {
            float plane=EngineeringDoor.PlaneFor(true);
            var bay=game.Bay.Door;
            var into=new Texture2D(Wide,High,TextureFormat.RGB24,false);
            var pictures=new List<Color32[]>();
            Stand(new Vector3(.05f,.045f,plane+1),180,3);
            game.Atmosphere.Reset(101,100);
            game.Atmosphere.Step(1.6f,game.AmbientPressure,false,game.Hull.Air,hatch:1);
            yield return Frames(Mathf.RoundToInt(wait*45));
            float arrived=game.Atmosphere.Oxygen(ShipAir.Room.Cabin);
            var line=new StringBuilder();
            bool suited=game.OnSuit;
            int changes=0;
            bay.Toggle();
            for(int frame=0;frame<180;frame++)
            {
                Stand(new Vector3(.05f,.045f,plane+1-1.9f*Mathf.Clamp01((frame-20)/30f)),180,3);
                if(frame==120) bay.Toggle();
                yield return null;
                yield return new WaitForEndOfFrame();
                if(frame%6==0 && frame<96) pictures.Add(Grab(into));
                if(game.OnSuit==suited) continue;
                suited=!suited;
                changes++;
                line.Append(FormattableString.Invariant($" {(suited?"down":"up")} at {frame/45f:F2}s with {game.CabinOxygen:F0}%"));
            }
            UnityEngine.Object.Destroy(into);
            Debug.Log(FormattableString.Invariant($"LOOK doors boarding, door opened {wait:F1}s after the hatch with the cabin at {arrived:F0}%: visor moved {changes} times{line}"));
            if(changes>1)
            {
                var all=new int[pictures.Count];
                for(int i=0;i<all.Length;i++) all[i]=i;
                Sheet(FormattableString.Invariant($"boarding-{wait:F1}s"),pictures,all,4);
            }
        }

        static IEnumerator Doors()
        {
            Time.captureDeltaTime=1f/45;
            yield return Washroom();
            yield return Sealing();
            foreach(float wait in new[]{2f,4,5,6,7,8,9,11}) yield return Boarding(wait);
            float plane=EngineeringDoor.PlaneFor(true);
            var bay=game.Bay.Door;
            var lens=game.eyes.GetComponent<CameraResponse>();
            foreach(var (place,eye,target) in new[]{
                ("engine",new Vector3(0,1.6f,plane-.3f),new Vector3(.25f,1,plane-3)),("vestibule",new Vector3(.2f,1.6f,-3.4f),new Vector3(0,1.3f,plane))})
                yield return Radiance(place,eye,target);
            game.enabled=true;
            foreach(bool lit in new[]{true,false})
            {
                if(!lit) foreach(string circuit in new[]{"Cabin","Galley","Deck","Porch"}) game.systems.Toggle(circuit);
                Stand(new Vector3(0,.045f,0),180,0);
                // Every room image is redrawn a face at a time after a switch.
                yield return Frames(240);
                // Metering is a slow response to the view. Hold it to compare.
                lens.enabled=false;
                game.enabled=false;
                string night=lit?"":"-dark";
                Vector3 V(float x,float z) => new(x,1.62f,plane+z);
                var ahead=new Vector3(0,1.35f,plane);
                foreach(var (place,from,to,target) in new[]{
                    ("cabin-near",V(.15f,1.15f),V(.15f,1.1f),ahead-Vector3.forward),
                    ("cabin-far",V(.3f,7),V(.3f,6.6f),ahead),
                    ("cabin-walk",V(.05f,2.4f),V(.05f,.75f),ahead-Vector3.forward*3),
                    ("through",V(.05f,1.4f),V(.05f,-1.3f),ahead-Vector3.forward*4),
                    ("engine-near",V(-.1f,-1.1f),V(-.1f,-1.05f),ahead+Vector3.forward),
                    ("engine-far",V(.1f,-3.1f),V(.1f,-3),ahead)})
                    yield return Film(place+night,from,to,target,bay.Tick,bay.Toggle,()=>bay.Progress,s=>bay.Follow(s>0,s,true),4);
                if(game.Bay.CargoDoor is CargoDoor cargo)
                    foreach(var (place,z) in new[]{("cargo-bay",1.9f),("cargo-hold",-1.9f)})
                        yield return Film(place+night,new(.1f,1.62f,CargoDoor.Plane+z),new(.1f,1.62f,CargoDoor.Plane+z*.8f),
                            new(0,1.3f,CargoDoor.Plane),cargo.Tick,cargo.Toggle,()=>cargo.Progress,s=>cargo.Follow(s>0,s,true),4);
                yield return Fittings(night);
                game.enabled=true;
                lens.enabled=true;
            }
        }

        static void Rest()
        {
            if(!game.VesselLights.Shade.Still) throw new InvalidOperationException("A part moved away from its merged shadow");
        }

        // The same comparison for the hatch, the ramp, the washroom leaves and
        // every drawer and locker, which all move together here.
        static IEnumerator Fittings(string night)
        {
            var slide=typeof(Expedition).GetField("slide",Hidden);
            var carry=typeof(Expedition).GetMethod("MoveHatch",Hidden);
            var move=typeof(Joinery).GetMethod("Move",BindingFlags.Static|BindingFlags.NonPublic);
            var panels=(Array)typeof(Joinery).GetField("panels",Hidden).GetValue(game.joinery);
            var fittings=(Array)typeof(Joinery).GetField("fittings",Hidden).GetValue(game.joinery);
            float at=0;
            bool open=false;
            IEnumerator One(string label,Vector3 eye,Vector3 target,Action<float> pose)
            {
                at=0;
                open=false;
                yield return Film(label+night,eye,Vector3.Lerp(eye,target,.05f),target,
                    dt=>{ pose(at=Mathf.MoveTowards(at,open?1:0,dt/.78f)); Rest(); },()=>open=!open,()=>at,pose,4);
                pose(0);
            }
            void Joints(Array parts,float s) { foreach(var part in parts) move.Invoke(null,new[]{part,(object)s}); }
            game.joinery.enabled=false;
            yield return One("washroom",new(.2f,1.62f,-3.2f),new(-2,1.2f,-3.4f),s=>Joints(panels,s));
            yield return One("lockers",new(.8f,1.62f,-1.6f),new(2.8f,1.1f,-2),s=>Joints(fittings,s));
            yield return One("galley",new(-1.1f,1.62f,.4f),new(-2.8f,.7f,2.4f),s=>Joints(fittings,s));
            game.joinery.enabled=true;
            yield return One("hatch",new(.9f,1.62f,-3.9f),new(3,1.1f,-4.1f),s=>{ slide.SetValue(game,s); carry.Invoke(game,null); });
            if(game.CargoRamp is CargoRamp ramp)
                yield return One("ramp",new(.2f,1.62f,-12),new(0,1.1f,-17.6f),s=>ramp.Pose(s,2));
        }

        struct Price { public float gpu,main,render,triangles,draws,shadows; }

        // Medians, because the machine is shared.
        static IEnumerator Measure(int settle,int frames,Action<Price> done)
        {
            yield return Frames(settle);
            var timing=new FrameTiming[1];
            var parts=new[]{new List<float>(),new List<float>(),new List<float>()};
            for(int i=0;i<frames;i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
                if(FrameTimingManager.GetLatestTimings(1,timing)==0 || timing[0].gpuFrameTime<=0) continue;
                parts[0].Add((float)timing[0].gpuFrameTime);
                parts[1].Add((float)timing[0].cpuMainThreadFrameTime);
                parts[2].Add((float)timing[0].cpuRenderThreadFrameTime);
            }
            float Middle(List<float> all) { all.Sort(); return all.Count>0?all[all.Count/2]:0; }
            done(new Price{gpu=Middle(parts[0]),main=Middle(parts[1]),render=Middle(parts[2]),
                triangles=UnityStats.triangles/1e6f,draws=UnityStats.drawCalls,shadows=UnityStats.shadowCasters});
        }

        static IEnumerator Turn()
        {
            var cuts=new (string name,Action<bool> set)[]{
                ("now",_=>{}),
                ("no sightlines",on=>Sightlines.Culling=on),
                ("no merged shade",on=>{ game.VesselLights.Shade?.Dispose(); game.VesselLights.Shade=on?new HullShade(game.Model):null; }),
                ("no ship",on=>{ foreach(var part in game.Model.Parts) part.Renderer.forceRenderingOff=!on; }),
                ("no lamp shadow",on=>{ foreach(var lamp in game.weather.cabin) if(lamp && lamp.name=="Overhead") lamp.shadows=on?LightShadows.Soft:LightShadows.None; })
            };
            var places=new List<(string name,Vector3 feet)>{
                ("stairs",new(6.2f,-1.22f,KestrelWalk.Entrance)),("sill",new(2.9f,.05f,KestrelWalk.Entrance)),
                ("vestibule",new(1.2f,.045f,KestrelWalk.Entrance)),("salon",new(.6f,.045f,1.5f)),
                ("helm",new(0,.045f,8.5f)),("engine",new(0,.045f,-7.4f))};
            if(Fleet.Active.Stern) places.Add(("hold",new(0,.05f,-13)));
            foreach(var lamp in UnityEngine.Object.FindObjectsByType<Light>())
                if(lamp.isActiveAndEnabled && lamp.shadows!=LightShadows.None)
                    Debug.Log($"LOOK turn shadows from {lamp.name} at {lamp.transform.position} range {lamp.range}");
            typeof(Expedition).GetMethod("ToggleHatch",Hidden).Invoke(game,null);
            yield return Frames(200);
            Debug.Log($"LOOK turn {game.VesselLights.Shade.Count} parts cast as {game.VesselLights.Shade.Draws}, all still {game.VesselLights.Shade.Still}");
            game.enabled=false;
            var sums=new Price[cuts.Length];
            foreach(var (place,feet) in places)
            for(int h=0;h<8;h++)
            {
                game.eyes.transform.SetPositionAndRotation(feet+Vector3.up*1.62f,Quaternion.Euler(3,45*h,0));
                game.eyes.fieldOfView=64;
                var line=new StringBuilder($"LOOK turn {place} {45*h}:");
                for(int c=0;c<cuts.Length;c++)
                {
                    cuts[c].set(false);
                    Price p=default;
                    yield return Measure(5,15,q=>p=q);
                    cuts[c].set(true);
                    sums[c].gpu+=p.gpu;
                    sums[c].main+=p.main;
                    sums[c].render+=p.render;
                    line.Append(FormattableString.Invariant(
                        $" | {cuts[c].name} main {p.main:F1} render {p.render:F1} gpu {p.gpu:F1} {p.triangles:F1}M {p.draws} draws {p.shadows} casters"));
                }
                Debug.Log(line.ToString());
            }
            for(int c=0;c<cuts.Length;c++)
                Debug.Log(FormattableString.Invariant($"LOOK turn mean {cuts[c].name}: main {sums[c].main/(8*places.Count):F2} render {sums[c].render/(8*places.Count):F2} gpu {sums[c].gpu/(8*places.Count):F2}"));
            game.enabled=true;
        }
    }
}
#endif
