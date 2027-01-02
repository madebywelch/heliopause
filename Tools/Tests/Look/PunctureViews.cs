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

        [LookView("leak-pull")]
        static IEnumerator LeakPullFilm(Vector3 spot,Vector3 light)
        {
            deadline+=1800;
            float prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            game.Settings.music=0;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            var inward=new Vector3(0,-.9f,-.6f).normalized;
            var damage=game.damage;
            Ajar(false,false);
            foreach(var (where,speed) in new[]{("vesper",45f),("small",14f),("large",45f)})
            {
                if(where=="small") Aloft(300000,Vector3.zero,Quaternion.identity);
                foreach(string pose in new[]{"helm","stand","back"})
                {
                    Press();
                    damage.Service();
                    game.Atmosphere.Reset(101.3f,100);
                    Call(game,"SetStation",Expedition.Station.Helm);
                    yield return Frames(30);
                    // One metre behind the low glass puts the boots against the
                    // footwell. Aim higher so there is room to slide down the aisle.
                    if(!damage.skin.Plating.Glazed(new Vector3(.16f,2,3.55f),inward,out var at))
                        throw new InvalidOperationException("No windscreen to pierce");
                    if(pose!="helm")
                    {
                        Call(game,"SetStation",Expedition.Station.Walking);
                        yield return Frames(18);
                        Board(new Vector3(-.05f,.04f,at.z-1),0,-16);
                        yield return Frames(15);
                    }
                    else Face(20,-18);
                    yield return Frames(8);
                    string name="pull-"+where+"-"+pose;
                    using var film=System.IO.File.Create(System.IO.Path.Combine(Folder,name+".txt"));
                    yield return Minute(name,6,t=>
                    {
                        if(t==.5f)
                        {
                            // A glancing strike tears a long opening. As in
                            // Gashes, replay the slide without moving the ship.
                            var hit=new HullDamage.StrikeRecord { Point=at,Normal=inward,Speed=speed,
                                Slide=Vector3.right*(speed>20 ? 140 : 0),Direct=true,Torn=true };
                            typeof(HullDamage).GetMethod("Strike",Instance).Invoke(damage,new object[]{hit,true,false});
                            Expect(damage.LeakCount==1,"one opening in "+name);
                            var hole=damage.StrongestLeak;
                            Debug.Log($"LOOK {name} size {hole.Size:F2} rate {hole.Rate:F2} at {hole.Point:F2}");
                            foreach(float d in new[]{.3f,1,2,2.5f,3})
                                Debug.Log($"LOOK {name} {d:F1} m draw {game.LeakPull(hole.Point-Vector3.forward*d).z:F3} m/s");
                        }
                        if(pose=="back" && t>=1 && game.transform.position.z>1.65f)
                            Press(UnityEngine.InputSystem.Key.S);
                        else Press();
                        if(t%1==0) Debug.Log($"LOOK {name} {t:F0}s {game.transform.position:F2} {game.Atmosphere.Pressure(game.AirRoom):F1} kPa");
                        Grab(image);
                        var frame=image.EncodeToJPG(88);
                        film.Write(frame,0,frame.Length);
                    });
                }
            }
            Time.captureDeltaTime=prior;
            UnityEngine.Object.Destroy(image);
        }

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
                strike.Invoke(damage,new object[]{ new HullDamage.StrikeRecord { Point=at,Normal=inward,Speed=speed,Slide=slide,Direct=true,Torn=true,Ground=2 },true,false });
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

        // The leaf of the Swift's side door and its window: torn, open, foamed and open again.
        [LookView("gash-door")]
        static IEnumerator GashDoor(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            yield return Frames(60);
            Helmet(false);
            var damage=game.damage;
            var door=game.Model.Rig.Body("Door");
            var strike=typeof(HullDamage).GetMethod("Strike",Instance);
            // The way the switch does it, for the game sets the leaf anew in every frame.
            IEnumerator Slide(bool open)
            {
                typeof(Expedition).GetMethod("RequestHatch",Instance).Invoke(game,new object[]{ open });
                for(int i=0;i<600 && game.HatchAperture!=(open ? 1 : 0);i++) yield return Frames(1);
                yield return Frames(5);
                Expect(open==door.localPosition.magnitude>1,open ? "the door opens" : "the door shuts");
            }
            IEnumerator Settle()
            {
                while(!(bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(damage.skin)) yield return Frames(1);
                yield return Frames(30);
            }
            foreach(var (label,from,speed,slide) in new[]{ ("metal",new Vector3(2,.55f,-.05f),40f,new Vector3(0,6,40)), ("window",new Vector3(2,1.45f,.05f),18f,new Vector3(0,0,14)) })
            {
                damage.Service();
                if(!damage.skin.Plating.OnLeaf(from,Vector3.left,.42f,out var at,out bool glass)) throw new InvalidOperationException("No leaf to strike for "+label);
                Expect(glass==(label=="window"),label+" is what it says");
                strike.Invoke(damage,new object[]{ new HullDamage.StrikeRecord { Point=at,Normal=Vector3.left,Speed=speed,Slide=slide,Direct=true,Torn=true,OuterDoor=true },true,false });
                yield return Settle();
                Expect(damage.LeakCount==1,"one tear in the "+label);
                var m=damage.Mouths[0];
                Debug.Log(FormattableString.Invariant($"LOOK door {label} at {m.Hole.Point:F3} long {200*m.Hole.Gash.Along.magnitude:F0} cm wide {200*m.Hole.Gash.Wide:F0} cm cells {m.Cells.Length}"));
                yield return Hole("door-"+label,m);
                yield return Slide(true);
                yield return Settle();
                var shift=door.localPosition;
                Expect(shift.magnitude>1 && (damage.Mouths[0].Shift-shift).magnitude<.001f,"the hole goes with the door");
                Expect(damage.VentFlow(damage.Leaks[0],out _)==0,"an open door loses nothing through its hole");
                yield return Still("door-"+label+"-open",m.Hole.Point+shift+new Vector3(2.6f,.5f,1.3f),m.Hole.Point+shift,55);
                yield return Slide(false);
                yield return Settle();
                yield return Plug(damage.Mouths[0]);
                yield return Hole("door-"+label+"-foam",m);
                yield return Slide(true);
                yield return Settle();
                yield return Still("door-"+label+"-foam-open",m.Hole.Point+shift+new Vector3(2.6f,.5f,1.3f),m.Hole.Point+shift,55);
                yield return Slide(false);
            }
            // As a crash does it, and a blow at the open door finds the leaf where it stands.
            damage.Service();
            yield return Slide(true);
            yield return Settle();
            damage.Contact(new Vector3(2,.55f,0)+door.localPosition,Vector3.left,40,0);
            yield return Settle();
            Expect(damage.LeakCount==1 && Mathf.Abs(damage.Leaks[0].Point.z)<.1f && damage.Carried(damage.Leaks[0])!=Vector3.zero,"a blow at the open leaf is kept in the pose of the shut one");
            yield return Slide(false);
            damage.Service();
        }

        // Blows that the metal of the Swift's side door holds: a dent, and no air lost.
        [LookView("gash-dent")]
        static IEnumerator DentDoor(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            yield return Frames(60);
            Helmet(false);
            var damage=game.damage;
            var door=game.Model.Rig.Body("Door");
            // How far the paint came in, and whether the rim and the window frame held.
            float Deepest(out float held)
            {
                float most=held=0;
                foreach(var part in game.Model.Parts)
                {
                    if(part.Parent!="Door" || !part.Renderer.GetComponent<MeshFilter>().sharedMesh.name.EndsWith(" dent",StringComparison.Ordinal)) continue;
                    var data=new System.Collections.Generic.List<Vector3>();
                    var rest=new System.Collections.Generic.List<Vector3>();
                    var mesh=part.Renderer.GetComponent<MeshFilter>().sharedMesh;
                    mesh.GetVertices(data);
                    mesh.GetUVs(2,rest);
                    for(int i=0;i<data.Count;i++)
                    {
                        float moved=(data[i]-rest[i]).magnitude;
                        most=Mathf.Max(most,moved);
                        if(VanWalls.LeafFree(rest[i])<=0) held=Mathf.Max(held,moved);
                    }
                }
                return most;
            }
            foreach(var (label,speed,at) in new[]{ ("light",5f,new Vector3(2,.55f,0)),("hard",12f,new Vector3(2,.55f,0)),("fast",25f,new Vector3(2,.45f,.15f)) })
            {
                damage.Service();
                damage.Contact(at,Vector3.left,speed,0);
                while(!(bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(damage.skin)) yield return Frames(1);
                yield return Frames(30);
                float deep=Deepest(out float held);
                Debug.Log(FormattableString.Invariant($"LOOK dent {label} {1000*deep:F1} mm deep, rim {1000*held:F2} mm"));
                Expect(damage.LeakCount==0,"the door holds a blow of "+speed);
                Expect(deep is >.008f and <.037f && held<.0005f,"the metal of the door is dented and its rim is not");
                var middle=new Vector3(1.85f,at.y,at.z);
                yield return Still("dent-"+label+"-near",middle+new Vector3(.9f,.25f,.75f),middle,50);
                yield return Still("dent-"+label+"-far",middle+new Vector3(2.6f,.9f,1.5f),middle+Vector3.up*.5f,50);
            }
            typeof(Expedition).GetMethod("RequestHatch",Instance).Invoke(game,new object[]{ true });
            for(int i=0;i<600 && game.HatchAperture!=1;i++) yield return Frames(1);
            yield return Frames(5);
            var open=new Vector3(1.85f,.8f,0)+door.localPosition;
            yield return Still("dent-open",open+new Vector3(2.4f,.6f,1.6f),open,55);
            damage.Service();
            yield return Frames(30);
            Expect(Deepest(out _)==0,"a repaired door is smooth again");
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
