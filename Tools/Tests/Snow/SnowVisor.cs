#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Ice on the glass of the helmet, played with real keys while the clock of the
    // visor runs ahead. HELIOPAUSE_LOOK_VIEWS=snow-visor-day, -rime, -night, -door,
    // -suits or -cost.
    public static partial class SnowChecks
    {
        static VisorFrost Ice => game.Visor.Frost;

        static void Tell2(string label) => Log($"visor {label} glass {Ice.Glass:F1} C inside {Ice.Inside:F2} thaw {Ice.Thaw:F2} wet {Ice.Wet:F2} rime {Ice.Rime:F2} regrown {Ice.Regrown:F2} worn {game.Visor.Worn:F2} water {game.Visor.Wetness:F2} pulse {Ice.Pulse:F2} air {game.AmbientPressure:F0} kPa outside {game.Outside} suit {game.OnSuit}");

        static readonly System.Reflection.FieldInfo coldness=typeof(Visor).GetField("warmth",Hidden), look=typeof(Visor).GetField("climate",Hidden);

        // Seconds of the visor alone, half a second at a time.
        static void Pass(float seconds,float? celsius=null)
        {
            for(float t=0;t<seconds;t+=.1f)
            {
                if(celsius is { } c) { coldness.SetValue(game.Visor,c); look.SetValue(game.Visor,1f); }
                game.Visor.Tick(game,.1f);
            }
        }

        // Ten minutes, a picture for each, breathing all the while.
        static IEnumerator Minutes(string label,int minutes,float? celsius=null,Key[] keys=null)
        {
            for(int m=0;m<=minutes;m++)
            {
                if(m>0) for(int i=0;i<30;i++) { Pass(2,celsius); Press(keys ?? Array.Empty<Key>()); yield return frames(1); }
                Press();
                save($"{label}-{m:00}");
                Tell2($"{label} {m} min");
            }
        }

        static void Thaw() => typeof(Visor).GetField("Frost",Hidden).SetValue(game.Visor,new VisorFrost{Heating=Ice.Heating});

        static float Toward(out float lit)
        {
            var light=game.Rotation*-RenderSettings.sun.transform.forward;
            light=-RenderSettings.sun.transform.forward;
            lit=light.x>0 ? 1 : -1;
            return Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg;
        }

        // Every suit that hangs in a closet, really worn, ten minutes each in the cold of
        // the place itself and the snow that brings the glass down. Then none at all.
        static IEnumerator Worn(int world,string label)
        {
            var place=world==3 ? RimeSite(1,20) : Site(world,-12,-8,1,20);
            yield return Park(place);
            yield return Sun(20);
            yield return Live();
            float toward=Toward(out _), r=toward*Mathf.Deg2Rad;
            var open=On(-19*Mathf.Sin(r)+12,-19*Mathf.Cos(r),.05f);
            Front(WeatherPreset.Rain,14);
            float last=1;
            foreach(var outfit in new[]{Outfit.Cabin,Outfit.Field,Outfit.Cold,Outfit.None})
            {
                game.Wear(outfit);
                Thaw();
                Stand(open,toward+40,3);
                yield return frames(150);
                for(int m=1;m<=10;m++)
                {
                    for(int i=0;i<30;i++) { Pass(2); yield return frames(1); }
                    if(m is 3 or 10) { save($"worn-{label}-{outfit}-{m:00}"); Tell2($"{label} {outfit} {m} min, felt {game.Elements.Felt:F1} C open {game.Elements.Open:F1} C"); }
                }
                if(outfit==Outfit.None)
                    Require(game.Visor.Worn==0 && Ice.Inside==0 && Ice.Rime==0,$"{label} bare face has no glass or frost");
                else
                {
                    Require(game.Outside && game.Visor.Worn==1 && Ice.Inside<last,$"{label} {outfit} has less frozen breath than the previous suit");
                    last=Ice.Inside;
                }
                if(outfit!=Outfit.Field) continue;
                // Carry the existing ice into the cabin. Only the visor clock is accelerated.
                Stand(new Vector3(0,.05f,3),0,4);
                yield return frames(2);
                Require(!game.Outside && Ice.Inside>0,$"{label} frost still present on entering the cabin");
                save($"worn-{label}-aboard");
                Pass(60);
                yield return frames(2);
                Tell2($"{label} warm after a minute");
                save($"worn-{label}-thawed");
                Require(!game.Outside && Ice.Glass>0 && Ice.Inside==0 && Ice.Rime==0,$"{label} cabin melts the frost");
            }
            game.Wear(Outfit.Field);
        }

        static IEnumerator Gauge()
        {
            yield return Park(RimeSite(1,20));
            yield return Sun(20);
            yield return Live();
            float yaw=Toward(out _)+36;
            Stand(On(18,-21,.05f),yaw,5);
            yield return frames(120);
            // Advance the glass and wearer together, leaving the camera live.
            for(int i=0;i<45;i++)
            {
                Pass(2);
                game.Elements.Step(game.Outfit,game.Elements.Felt,2);
                yield return frames(1);
            }
            Tell2($"field suit {game.Elements.Felt:F1} C warmth {game.Warmth:F2}");
            save("03-rime");
            typeof(Expedition).GetField("suitSeconds",Hidden).SetValue(game,46d);
            Face(yaw+32,4);
            yield return frames(32);
            save("04-low-air");
            typeof(Expedition).GetField("suitSeconds",Hidden).SetValue(game,400d);
            var bike=game.Trike;
            if(bike==null) yield break;
            if(bike.Servicing) bike.ToggleService();
            bike.Tether.Restore(TrikeTether.Capacity);
            for(int i=0;i<12;i++)
                if(bike.Park(On(14+i%4*3,-15-i/4*3,.4f),0)) break;
            foreach(float side in new[]{1.35f,-1.35f})
            {
                Stand(bike.Root.TransformPoint(side,.12f,-.4f),side>0?-90:90,23);
                yield return frames(15);
                if(bike.Connected) break;
            }
            if(bike.Connected)
            {
                Stand(bike.Root.TransformPoint(3,.12f,-1),-72,16);
                yield return frames(35);
            }
            Log($"trike connected {bike.Connected} distance {bike.Tether.Distance}");
            save("05-trike");
            bike.Return();
        }

        static IEnumerator Visors()
        {
            if(!only.Contains("snow-visor")) yield break;
            game.GetComponent<Instruments>().enabled=true;
            if(Wanted("snow-visor-vesper")) yield return Worn(0,"vesper");
            if(Wanted("snow-visor-rimeday")) yield return Worn(3,"rimeday");
            if(!Wanted("snow-visor-day") && !Wanted("snow-visor-rime") && !Wanted("snow-visor-night") && !Wanted("snow-visor-door") && !Wanted("snow-visor-suits") && !Wanted("snow-visor-cost")) yield break;
            float hour=Wanted("snow-visor-night") ? -24 : 9;
            bool rime=Wanted("snow-visor-rime") || Wanted("snow-visor-suits") || Wanted("snow-visor-cost");
            var cold=rime ? RimeSite(1,hour) : Site(0,-24,-9,1,hour);
            yield return Park(cold);
            yield return Sun(hour);
            yield return Live();
            float toward=Toward(out float lit), r=toward*Mathf.Deg2Rad;
            var open=On(-19*Mathf.Sin(r)+12,-19*Mathf.Cos(r),.05f);

            if(Wanted("snow-visor-day"))
            {
                Front(WeatherPreset.Rain,14);
                Stand(open,toward+12,3);
                yield return Reel("day-first",3,0);
                yield return Minutes("day-snow",10);
                Fair();
                yield return Reel("day-fair",2,0);
                Face(toward,1); yield return Reel("day-sun",.5f,0);
                Face(toward+40,-6); yield return Reel("day-side",.5f,0);
                Face(toward+180,4); yield return Reel("day-away",.5f,0);
                yield return Reel("day-walk",1.5f,1,()=>Press(Key.W));
                Press();
            }
            if(Wanted("snow-visor-rime"))
            {
                typeof(Instruments).GetProperty("ShowFps").SetValue(game.GetComponent<Instruments>(),false);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                // Stand across the sunlight so the ship is beside the view and cannot shelter the glass.
                Stand(On(36*Mathf.Cos(r),-36*Mathf.Sin(r),.05f),toward+12,3);
                yield return Reel("rime-first",3,0);
                yield return Minutes("rime",10);
                Face(toward,1); yield return Reel("rime-sun",.5f,0);
                Face(toward+40,-6); yield return Reel("rime-side",.5f,0);
                Face(toward+180,4); yield return Reel("rime-away",.5f,0);
                // Six seconds cover a resting breath at 13 per minute, and a turn of the head.
                Face(toward+12,3);
                for(int i=0;i<24;i++)
                {
                    yield return frames(15);
                    string label=$"rime-breath-{i:00}";
                    save(label);
                    Tell2(label);
                }
                for(int i=0;i<8;i++) { Face(toward+12+i*5,3); yield return frames(1); save($"rime-turn-{i:00}"); }
                // Warm air around a glass that stays shut.
                for(int i=0;i<14;i++) { save($"rime-thaw-{i:00}"); Tell2($"thaw {i*4} s"); for(int k=0;k<8;k++) { Pass(.5f,18); yield return frames(1); } }
                Thaw();
                Pass(400);
                // Four minutes of snow, and the glove after it.
                Front(WeatherPreset.Rain,14);
                yield return frames(60);
                Face(toward+12,3);
                yield return Minutes("rime-snow",4);
                yield return Glove("rime-wipe");
            }
            if(Wanted("snow-visor-night"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                if(!game.systems.IsOn("Landing")) game.systems.Toggle("Landing");
                Front(WeatherPreset.Rain,14);
                Stand(open,200,2);
                yield return Reel("night-first",3,0);
                yield return Minutes("night",8);
                game.Pack.Store.Slots[0]=ItemStack.Of(Tool.Lamp,1);
                yield return Tap(Key.Digit1);
                yield return frames(50);
                Log($"visor in hand {game.Tools.Current}");
                Face(150,-4);
                yield return Reel("night-lamp",1.5f,0);
                Stand(On(9,14,.05f),190,2);
                yield return Reel("night-ship",1.5f,0);
            }
            if(Wanted("snow-visor-door"))
            {
                Front(WeatherPreset.Rain,14);
                float doorZ=game.Hull==ShipType.Swift?game.Hull.Entry.Z:KestrelWalk.Entrance;
                Stand(On(8.5f,doorZ,.05f),270,0);
                yield return frames(90);
                Pass(600);
                yield return Reel("door-out",.5f,0);
                Tell2("before the door");
                string said="";
                Press(Key.W);
                for(int i=0;i<900 && game.Outside;i++)
                {
                    var way=new Vector3(1,1.35f,doorZ)-game.eyes.transform.position;
                    Face(Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg,0);
                    if(game.Prompt!=said) Log($"visor prompt {said=game.Prompt}");
                    if(game.OpenHatchOffered) { Press(); yield return Tap(Key.E); yield return frames(80); Press(Key.W); }
                    yield return frames(1);
                }
                Press();
                Require(!game.Outside,"aboard");
                for(int i=0;i<14;i++) { save($"door-in-{i:00}"); Tell2($"aboard {i*.25f:F2} s"); yield return frames(15); }
            }
            if(Wanted("snow-visor-suits"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                Stand(open,toward+12,3);
                yield return frames(120);
                foreach(var (outfit,celsius) in new[]{(Outfit.Cabin,-4f),(Outfit.Cabin,-20),(Outfit.Field,-8),(Outfit.Field,-20),(Outfit.Field,-60),(Outfit.Cold,-20),(Outfit.Cold,-60),(Outfit.Cold,-100)})
                {
                    game.Wear(outfit);
                    string name=outfit.ToString().ToLowerInvariant();
                    Thaw();
                    yield return Minutes($"suit-{name}{celsius:F0}",3,celsius);
                    Pass(420,celsius);
                    yield return frames(2);
                    save($"suit-{name}{celsius:F0}-10");
                    Tell2($"{name} {celsius:F0} C after ten minutes");
                }
                game.Wear(Outfit.Field);
            }
            if(Wanted("snow-visor-cost"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                Stand(open,toward+12,3);
                yield return frames(120);
                Pass(600,-30);
                yield return frames(3);
                yield return Prices();
            }
        }

        static IEnumerator Glove(string label)
        {
            Tell2(label);
            var visor=game.Visor;
            bool ready=visor.Icy && visor.Drenched && visor.Dry==0;
            Require(ready,$"snow on shut glass before clearing, fall {Snow.Air.Fall:F2} cover {game.weather.Surroundings?.Here.Cover:F2} rime {Ice.Rime:F2} dry {visor.Dry:F2}");
            if(!ready) yield break;
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            int n=0, wait=0;
            var wipe=(VisorWipe)typeof(HeldTools).GetField("wipe",Hidden).GetValue(game.Tools);
            while(!wipe.Active && wait++<600) yield return frames(1);
            Require(wipe.Active,$"a hand comes up after {wait/60f:F1} s, dry {visor.Dry:F2} rime {Ice.Rime:F2}");
            if(!wipe.Active) yield break;
            for(int i=0;i<150;i++) { if(i%6==0) save($"{label}-{n++:00}"); yield return frames(1); }
            Tell2(label+" done");
            Require(!wipe.Active && !Ice.Healed,"the glove leaves a clear path through the rime");
        }

        // The whole pane two hundred times, with and without ice.
        static IEnumerator Prices()
        {
            Time.timeScale=0;
            yield return frames(3);
            var pass=typeof(Visor).GetField("pass",Hidden).GetValue(game.Visor);
            var glass=(Material)pass.GetType().GetField("Glass",Hidden).GetValue(pass);
            foreach(var (wide,high) in new[]{(1920,1080),(2560,1440)})
            {
                RenderTexture target=new(wide,high,0,RenderTextureFormat.RGB111110Float), other=new(wide,high,0,RenderTextureFormat.RGB111110Float);
                var dot=new Texture2D(1,1,TextureFormat.RGBAFloat,false);
                var best=new[]{double.PositiveInfinity,double.PositiveInfinity,double.PositiveInfinity};
                for(int round=0;round<120;round++)
                {
                    int kind=round%3;
                    glass.SetVector("_VisorFrost",kind==0 ? Vector4.zero : new Vector4(.8f,.8f,0,.4f));
                    glass.SetVector("_VisorRime",kind==2 ? new Vector4(.8f,.8f,0,0) : Vector4.zero);
                    using var draw=new UnityEngine.Rendering.CommandBuffer();
                    draw.SetGlobalTexture("_BlitTexture",Texture2D.grayTexture);
                    draw.SetGlobalVector("_BlitScaleBias",new Vector4(1,1,0,0));
                    for(int i=0;i<200;i++) { draw.SetRenderTarget(i%2==0?other:target); draw.DrawProcedural(Matrix4x4.identity,glass,1,MeshTopology.Triangles,3); }
                    var before=RenderTexture.active;
                    RenderTexture.active=target;
                    dot.ReadPixels(new Rect(0,0,1,1),0,0);
                    var clock=Stopwatch.StartNew();
                    Graphics.ExecuteCommandBuffer(draw);
                    RenderTexture.active=target;
                    dot.ReadPixels(new Rect(0,0,1,1),0,0);
                    best[kind]=Math.Min(best[kind],clock.Elapsed.TotalMilliseconds/200);
                    RenderTexture.active=before;
                    yield return frames(1);
                }
                Log($"visor graphics at {wide}x{high} {best[0]:F4} ms without ice, {best[1]:F4} inside, {best[2]:F4} with rime too");
            }
            Time.timeScale=1;
        }
    }
}
#endif
