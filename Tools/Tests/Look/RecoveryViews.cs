using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("recovery-flight")]
        static IEnumerator RecoveryFlight(Vector3 spot,Vector3 light)
        {
            Time.timeScale=1;
            yield return Frames(60);
            SitMinute(Expedition.Station.Helm);
            if(game.EngineOn) game.HelmAction("Engine");
            var hull=game.damage;
            var point=new Vector3(2,.55f,0);
            var saved=new JourneyRecord();
            hull.Capture(saved);
            saved.Integrity=0;
            saved.FrameAnchor=point;
            saved.Frames=new[]{new HullDamage.FrameRecord { Point=point }};
            hull.Service();
            hull.Restore(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved)));
            if(hull.Integrity!=10 || hull.SurveySites().Count!=0) throw new InvalidOperationException("legacy hull");
            Debug.Log("LOOK restored old hull at 10 percent with a clear survey");
            hull.Contact(point,Vector3.left,52,0);
            yield return Frames(60);
            if(hull.LeakCount!=1 || !hull.StrongestLeak.Gash.Any) throw new InvalidOperationException("missing gash");
            var state=hull.CaptureDamage(1);
            var wire=CrewDamage.Encode(state);
            using(var stream=new MemoryStream())
            {
                using var writer=new BinaryWriter(stream);
                writer.Write(wire,0,wire.Length-18);
                writer.Write((byte)1);
                writer.Write(point.x); writer.Write(point.y); writer.Write(point.z); writer.Write((byte)0);
                writer.Write(wire,wire.Length-17,17);
                stream.Position=0;
                using var reader=new BinaryReader(stream);
                var old=CrewDamage.Decode(reader);
                if(old==null || old.Holes.Length!=1 || !old.Scour.Equals(state.Scour) || CrewDamage.Encode(old).Length!=wire.Length)
                    throw new InvalidOperationException("legacy crew packet");
            }
            Debug.Log("LOOK legacy crew packet read through scour, one gash");
            yield return Plug(hull.Mouths[0]);
            if(!hull.CanSeal) throw new InvalidOperationException("foam did not seal");
            game.HelmAction("Engine");
            if(!game.EngineOn) throw new InvalidOperationException("start refused");
            yield return Frames(180);
            var start=game.Local.Position.y;
            Press(Key.Space);
            yield return Frames(260);
            Press();
            var rise=game.Local.Position.y-start;
            Debug.Log($"LOOK sealed, hull {hull.Integrity}%, engine {game.EngineOn}, climbed {rise} m");
            if(rise<2 || !game.EngineOn) throw new InvalidOperationException("no lift");
            Save("back-in-flight");
        }
    }
}
