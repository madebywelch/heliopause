using System;
using System.Collections;
using System.IO;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Supply 0212.sav beside this file. Swift over Cinder, seed 987735: no mark from
        // the height of shot 0212, a scan that finds nothing, and one 8 km below the belt.
        [LookView("belt-scan")]
        static IEnumerator BeltScan(Vector3 spot,Vector3 light)
        {
            var profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            File.Copy(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE"),"Tools/Tests/Look/0212.sav"),
                Path.Combine(profile,"Journey.sav"));
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            typeof(Journey).GetField("store",Static).SetValue(null,null);
            Set(game,"TestFlight",false);
            if(Journey.Seed!=987735 || !Journey.Resume(game)) throw new InvalidOperationException("Cannot resume 0212");
            Resize(3456,2168);
            Helmet(false);
            game.enabled=true;
            game.GetComponent<Instruments>().enabled=true;
            yield return Frames(120);
            var belt=DebrisField.Belts[1];
            IEnumerator At(double altitude)
            {
                // Straight below the nearest part of the belt, going round with it.
                var p=game.Path.RelativePosition;
                var up=math.normalize(p-belt.Pole*math.dot(p,belt.Pole));
                double r=OceanWorld.RadiusOf(belt.World)+altitude;
                game.Path.Moor(up*r,math.cross(belt.Pole,up)*Math.Sqrt(BinarySystem.Mu(belt.World)/r));
                yield return Frames(30);
            }
            IEnumerator Tab()
            {
                Press(Key.Tab);
                yield return Frames(2);
                Press();
                yield return Frames(20);
            }
            void Expect(bool marked,string when)
            {
                Log($"belt-scan {when}: {game.Altitude*.001f:F1} km up, mark {game.Debris.Beacon?.magnitude*.001f:F1} km, outside {game.Exterior}");
                if(game.Debris.Beacon.HasValue!=marked || game.Debris.Great.HasValue) throw new InvalidOperationException("Wrong mark "+when);
            }
            if(!game.InOrbit || game.Seat!=Expedition.Station.Helm) throw new InvalidOperationException("0212 is not at the helm in orbit");
            if(!game.Exterior) { Press(Key.V); yield return Frames(2); Press(); yield return Frames(30); }
            yield return At(37630);
            Expect(false,"before any scan");
            Save("belt-before");
            yield return Tab();
            Expect(false,"after a scan from too far");
            Save("belt-missed");
            yield return At(52000);
            Expect(false,"nearby without a scan");
            yield return Tab();
            Expect(true,"after a scan nearby");
            Save("belt-found");
            Press(Key.V);
            yield return Frames(2);
            Press();
            yield return Frames(40);
            Save("belt-helm");
            yield return At(37630);
            Expect(false,"out of reach again");
        }
    }
}
