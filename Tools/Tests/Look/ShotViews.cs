using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("shot-review")]
        static IEnumerator ShotReview(Vector3 spot,Vector3 light)
        {
            void Require(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException(message);
                Debug.Log("LOOK review "+message);
            }
            var ui=game.GetComponent<Instruments>();
            ui.enabled=true;
            var shots=game.GetComponent<Snapshots>();
            var type=typeof(Snapshots);
            yield return Frames(5);
            // Use the actual Game view as the saved frame. Batch capture has no desktop.
            Save("source");
            string file=Path.Combine(Folder,"source.png");
            var bytes=File.ReadAllBytes(file);
            File.Delete(file);
            file=Path.Combine(Application.temporaryCachePath,Guid.NewGuid()+".png");
            File.WriteAllBytes(file,bytes);
            var record=type.GetMethod("Describe",Instance).Invoke(shots,null);
            void Set(string field,object value)=>record.GetType().GetField(field).SetValue(record,value);
            // A real path of this machine, so none has to stand in the source.
            string home=Path.Combine(Application.persistentDataPath,"canary.sav");
            foreach(string field in new[]{"Player","Time","Screen","Graphics","Message","Ship","Seat","World"})
                Set(field,home+" 192.0.2.1");
            Set("Seed",123456789u);
            Set("Before",new[]{new Snapshots.Moment{ Frames=123456789 }});
            Set("FramesPerSecond",float.NaN);
            Set("RenderScale",float.PositiveInfinity);
            Snapshots.Details Project()=>(Snapshots.Details)type.GetMethod("Project",Static).Invoke(null,new[]{record});
            var restricted=Project();
            Require(restricted!=null && restricted.Ship==null && restricted.Seat==null && restricted.World==null &&
                restricted.FramesPerSecond==null && restricted.RenderScale==null,"unknown IDs and nonfinite samples omitted");
            Set("Build","123x");
            Require(Project()==null,"bad build rejected");
            Set("Build","0183");
            int calls=0;
            void Sink(Snapshots.Details info,ReadOnlyMemory<byte> image,string note)
            {
                calls++;
                string[] allowed={"Build","Platform","Id","Ship","Seat","World","Title","Orbit","Landed","Exterior","Warping","Paused","Map","FramesPerSecond","RenderScale"};
                var fields=info.GetType().GetFields(Instance);
                Require(fields.Length==allowed.Length && fields.All(f=>allowed.Contains(f.Name) && f.IsInitOnly &&
                    f.GetValue(info)?.ToString().Contains("canary")!=true),"only v1 fields leave the record");
                Require(info==restricted && Guid.TryParseExact(info.Id,"N",out _) && note=="" && image.Equals(shots.Image) &&
                    image.Length<=4194304 && image.Span[0]==255 && image.Span[1]==216 &&
                    shots.Preview.width<=1920 && shots.Preview.height<=1080,"one bounded preview JPEG and blank note");
            }
            void Saved(Snapshots.Details info)
            {
                void Put(string key,object value)=>type.GetField(key,Instance).SetValue(shots,value);
                Put("file",file);
                Put("number",12);
                Put("details",info);
                Put("asked",Time.unscaledTime);
                type.GetMethod("Saved",Instance).Invoke(shots,new object[]{bytes});
            }
            Saved(restricted);
            yield return Frames(3);
            Require(ui.NoticeAvailable && !game.Paused && !shots.TrySynthetic(Sink),"ignored notice leaves play alone");
            InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Middle));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            yield return Frames(2);
            Require(game.Paused && shots.Reviewing && shots.Number==12 && !shots.Busy,"middle click opens without recapture");
            foreach(var bad in new[]{"a@b.org","127.0.0.1","fe80::1",home,"C:\\canary","access_token=x","\ud800",new string('é',1025)})
            {
                shots.Note=bad;
                Require(!shots.TrySynthetic(Sink),"unsafe note blocked");
            }
            Require(Snapshots.Problem(new string('é',1024))=="","2048 UTF-8 bytes accepted");
            shots.Note="";
            game.Chat.enabled=true;
            Require(!shots.TrySynthetic(Sink),"chat blocks sink");
            game.Chat.enabled=false;
            Require(shots.TrySynthetic(Sink) && calls==1,"explicit synthetic review only");
            Press(Key.Escape);
            yield return null;
            Press();
            yield return Frames(2);
            Require(!shots.Reviewing && !shots.TrySynthetic(Sink) && calls==1,"cancel discards review");
            game.SetPaused(false);
            yield return Frames(4);
            record=type.GetMethod("Describe",Instance).Invoke(shots,null);
            Saved(Project());
            var pad=InputSystem.AddDevice<DualSenseGamepadHID>();
            void Create(float value)
            {
                using(StateEvent.From(pad,out var ev))
                {
                    pad.selectButton.WriteValueIntoEvent(value,ev);
                    InputSystem.QueueEvent(ev);
                }
                InputSystem.Update();
            }
            Create(0);
            yield return Frames(2);
            Create(1);
            yield return null;
            Create(0);
            yield return Frames(4);
            File.Delete(file);
            Require(game.Hands.OnPad && game.Paused && shots.Reviewing && shots.Number==12 && !shots.Busy && calls==1,
                "DualSense Create opens without recapture or sink");
            Save("shot-review");
        }
    }
}
