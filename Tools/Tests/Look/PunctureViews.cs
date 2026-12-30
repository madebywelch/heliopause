using System;
using System.Collections;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // One hole through the wall of a room, seen from both sides, on the ground by day
    // and in orbit, open and foamed.
    // HELIOPAUSE_SHIP=Dray HELIOPAUSE_LOOK_VIEWS=puncture-day bash Tools/Tests/Look/render.sh . "$OUT"
    public static partial class LookViews
    {
        // A wall with nothing standing before it, on the sunny side when there is one.
        static IEnumerator FindWall(float lit,Action<HullDamage.Mouth> found)
        {
            var damage=game.damage;
            foreach(float side in new[]{ lit,-lit })
            foreach(float up in new[]{ 1.45f,1.75f,1.2f })
            for(int step=0;step<44;step++)
            {
                float z=1+(step%2==0 ? .5f : -.5f)*.45f*(step+step%2);
                var from=new Vector3(9*side,game.Hull==ShipType.Turnstone ? up+1.2f : up,z);
                if(!damage.skin.Surface(from,Vector3.left*side,out var skin)) continue;
                damage.Service();
                damage.Contact(skin,Vector3.left*side,40,0);
                if(damage.LeakCount!=1 || damage.StrongestLeak.Hatch || damage.StrongestLeak.Pane!=HullDamage.Pane.None) continue;
                yield return Frames(20);
                if(damage.Mouths.Count==0) continue;
                var mouth=damage.Mouths[0];
                if(mouth.Front || (mouth.Inner-mouth.Lining).magnitude>.05f || (mouth.Lining-mouth.Hole.Point).magnitude>.6f) continue;
                Debug.Log(FormattableString.Invariant($"LOOK puncture {game.Hull.Name} skin {skin:F2} hole {mouth.Hole.Point:F3} lining {mouth.Lining:F3} in {game.ObservedHull.Air.At(mouth.Hole.Point)}"));
                found(mouth);
                yield break;
            }
            throw new InvalidOperationException("No bare wall to pierce");
        }

        static IEnumerator Hole(string label,HullDamage.Mouth m)
        {
            // A pane is one sheet, and its two mouths are one place.
            var into=m.Hole.Pane!=HullDamage.Pane.None ? m.Into : (m.Lining-m.Hole.Point).normalized;
            var aside=Vector3.Cross(Vector3.up,into).normalized;
            void Air() => game.Atmosphere.Reset(game.InOrbit ? 101.3f : game.AmbientPressure,100);
            string name=$"puncture-{game.Hull.Name.ToLowerInvariant()}-{label}";
            Air(); yield return Still(name+"-inside",m.Lining+into*.62f+aside*.10f+Vector3.up*.06f,m.Lining,48);
            Air(); yield return Still(name+"-through",m.Lining+into*.34f+aside*.03f,m.Lining,46);
            Air(); yield return Still(name+"-room",m.Lining+into*1.25f+aside*.35f+Vector3.up*.12f,m.Lining,62);
            Air(); yield return Still(name+"-outside",m.Hole.Point-into*.75f-aside*.28f+Vector3.up*.12f,m.Hole.Point,46);
            Air(); yield return Still(name+"-beside",m.Hole.Point-into*2.6f-aside*1.2f+Vector3.up*.3f,m.Hole.Point,50);
        }

        static IEnumerator Plug(HullDamage.Mouth m)
        {
            int left=game.damage.LeakCount;
            for(int i=0;i<200 && game.damage.LeakCount==left;i++)
            {
                var spot=m.Cells[i%m.Cells.Length]+UnityEngine.Random.insideUnitSphere*.03f;
                game.Foam.Take(FoamClump.Mine,new() { At=m.Inner+spot+m.Into*.02f,Normal=m.Into,Seconds=.07f });
                if(i%3==0) game.Foam.Take(FoamClump.Mine,new() { At=m.Hole.Point+spot*.7f-m.Hole.Normal*.04f,Normal=-m.Hole.Normal,Seconds=.05f,Outer=true,Cold=game.InOrbit });
                if(i%5==0) yield return Frames(1);
            }
            Expect(game.damage.LeakCount<left,"foam closes the hole");
            yield return Frames(60);
        }

        // puncture-day and puncture-orbit can run at the same time, on two machines.
        [LookView("puncture-day")]
        static IEnumerator PunctureDay(Vector3 spot,Vector3 light) => Pierced("day");

        [LookView("puncture-orbit")]
        static IEnumerator PunctureOrbit(Vector3 spot,Vector3 light)
        {
            Aloft(300000,Vector3.zero,Quaternion.identity);
            return Pierced("orbit");
        }

        // Three tears and a broken window, as a crash leaves them: a straight blow, a flat
        // slide and a hard one. The slide is given, for the ship stands still here. The
        // three views need nothing of each other and can run on three machines.
        [LookView("gash-metal")]
        static IEnumerator GashMetal(Vector3 spot,Vector3 light) => Gashes(false,"small","medium","large");
        [LookView("gash-glass")]
        static IEnumerator GashGlass(Vector3 spot,Vector3 light) => Gashes(false,"window","sidewindow");
        [LookView("gash-foam")]
        static IEnumerator GashFoam(Vector3 spot,Vector3 light) => Gashes(true,"large","window");

        // Blows that a window holds: cracks, and no air lost.
        [LookView("gash-cracks")]
        static IEnumerator GashCracks(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            yield return Frames(60);
            Helmet(false);
            var damage=game.damage;
            var inward=new Vector3(0,-.45f,-.9f).normalized;
            foreach(var (label,speed) in new[]{ ("light",5.5f),("hard",12f) })
            {
                damage.Service();
                if(!damage.skin.Plating.Touch(new Vector3(.45f,1.45f,3.75f),inward,1.2f,out var at) ||
                    !damage.skin.Plating.Glazed(at,inward,out var glass)) throw new InvalidOperationException("No window to strike");
                damage.Contact(at,inward,speed,0);
                while(!(bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(damage.skin)) yield return Frames(1);
                yield return Frames(30);
                Expect(damage.LeakCount==0 && damage.skin.ContactGlass,"a window holds a blow of "+speed+" and cracks");
                yield return Still("cracks-"+label+"-inside",glass+inward*.9f+Vector3.right*.12f,glass,55);
                yield return Still("cracks-"+label+"-outside",glass-inward*1.6f+Vector3.right*.5f,glass,50);
            }
        }

        static IEnumerator Gashes(bool foam,params string[] wanted)
        {
            deadline+=900;
            yield return Frames(60);
            Helmet(false);
            var damage=game.damage;
            float lit=-RenderSettings.sun.transform.forward.x>0 ? 1 : -1;
            var strike=typeof(HullDamage).GetMethod("Strike",Instance);
            HullDamage.Mouth bare=null;
            yield return FindWall(lit,m=>bare=m);
            var wall=bare.Hole.Source;
            var side=Vector3.left*lit;
            foreach(var (label,from,inward,speed,slide) in new[]{
                ("small",wall,side,14f,Vector3.zero), ("medium",wall,side,12f,new Vector3(0,-9,34)), ("large",wall,side,44f,new Vector3(0,16,68)),
                ("window",new Vector3(.45f,1.45f,3.75f),new Vector3(0,-.45f,-.9f).normalized,20f,new Vector3(24,0,0)),
                ("sidewindow",new Vector3(1.75f*lit,1.45f,2.05f),side,16f,new Vector3(0,0,18)) })
            {
                if(Array.IndexOf(wanted,label)<0) continue;
                damage.Service();
                var at=from;
                if(!damage.skin.Plating.Touch(from,inward,1.2f,out at)) throw new InvalidOperationException("Nothing to strike for "+label);
                bool glass=damage.skin.Plating.Glazed(at,inward,out _);
                strike.Invoke(damage,new object[]{ new HullDamage.StrikeRecord { Point=at,Normal=inward,Speed=speed,Slide=slide,Direct=true,Torn=true,Ground=2 },true });
                while(!(bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(damage.skin)) yield return Frames(1);
                yield return Frames(30);
                Expect(damage.LeakCount==1 && (damage.Leaks[0].Pane!=HullDamage.Pane.None)==glass,"one tear for "+label);
                var m=damage.Mouths[0];
                var hole=damage.Leaks[0];
                Debug.Log(FormattableString.Invariant($"LOOK gash {label} glass {glass} at {hole.Point:F3} long {200*hole.Gash.Along.magnitude:F0} cm wide {200*hole.Gash.Wide:F0} cm rate {hole.Rate:F1} cells {m.Cells.Length}"));
                Expect(!label.Contains("window") || glass,label+" is glass");
                if(!foam) { yield return Hole("gash-"+label,m); continue; }
                yield return Plug(m);
                yield return Hole("gash-"+label+"-foam",m);
            }
        }

        // The rim of the side door, with the leaf shut.
        [LookView("puncture-gasket")]
        static IEnumerator PunctureGasket(Vector3 spot,Vector3 light)
        {
            yield return Frames(60);
            Helmet(false);
            game.damage.RackHatch();
            yield return Frames(90);
            yield return Hole("gasket",game.damage.Mouths[0]);
            yield return Plug(game.damage.Mouths[0]);
            yield return Frames(30);
        }

        // Seven seconds of climb at the torn gasket, silent, for a clip. The eye drifts a
        // little, so that the land outside moves behind the hole.
        [LookView("puncture-climb")]
        static IEnumerator PunctureClimb(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            yield return Frames(60);
            Helmet(false);
            var site=LandingSite.Current;
            double r=OceanWorld.Radius;
            Cruise(2,0);
            game.damage.RackHatch();
            yield return Frames(90);
            var m=game.damage.Mouths[0];
            var into=(m.Lining-m.Hole.Point).normalized;
            var aside=Vector3.Cross(Vector3.up,into).normalized;
            game.enabled=false;
            game.eyes.fieldOfView=50;
            float air=game.AmbientPressure;
            for(int i=-30;i<210;i++)
            {
                float t=Mathf.Max(0,i/30f), h=t<1 ? 0 : 6000*Mathf.Pow((t-1)/6,2);
                game.Local.ManualEntry(site.East/r,site.North/r,site.Deck+2+h,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.Simulate(game,1e-4f);
                float outside=WorldAtmosphere.Pressure(0,h,0);
                air=t<=0 ? outside : air-10/30f*Mathf.Sqrt(Mathf.Max(0,air-outside)/101.3f);
                game.Atmosphere.Reset(air,100);
                game.damage.ReadPressure(air,outside);
                var eye=m.Lining+into*.55f+aside*(.16f*Mathf.Cos(t*.9f))+Vector3.up*(.05f+.05f*Mathf.Sin(t*.9f));
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(m.Lining-eye));
                yield return Frames(1);
                if(i<0) continue;
                Save($"climb-{i:000}");
            }
            game.enabled=true;
        }

        static IEnumerator Pierced(string label)
        {
            yield return Frames(60);
            Helmet(false);
            float lit=-RenderSettings.sun.transform.forward.x>0 ? 1 : -1;
            HullDamage.Mouth mouth=null;
            yield return FindWall(lit,m=>mouth=m);
            while(!(bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(game.damage.skin)) yield return Frames(1);
            yield return Frames(20);
            yield return Hole(label,mouth);
            yield return Plug(mouth);
            yield return Hole(label+"-foam",mouth);
        }
    }
}
