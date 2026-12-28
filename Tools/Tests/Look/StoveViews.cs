using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        static void CheckStoveLineage()
        {
            if(Stovecushion.Gain(.9f,1,0,0) is <10 or >15 || Stovecushion.Gain(.9f,1,0,12)>3 ||
                Stovecushion.Gain(-.4f,1,0,0)!=0 || Stovecushion.Gain(.9f,0,0,0)!=0)
                throw new InvalidOperationException("Cushion heating does not follow wind, night and eclipse.");
            Vector3[] Points(FloraLineage family,int lod)
            {
                var mesh=FloraGeometry.Build(family,lod);
                try
                {
                    var vertices=mesh.vertices;
                    if(vertices.Length==0 || vertices.Any(v=>!float.IsFinite(v.sqrMagnitude)))
                        throw new InvalidOperationException("Empty or corrupt Stovecushion.");
                    return vertices;
                }
                finally { UnityEngine.Object.Destroy(mesh); }
            }
            for(int v=0;v<FloraLineage.Varieties;v++)
            for(int p=0;p<FloraLineage.Populations;p++)
            {
                var family=FloraLineage.For(2,1,v,p);
                var near=Points(family,0);
                var mid=Points(family,1);
                var far=Points(family,2);
                if(near.Length>=65535 || near.Length<=mid.Length || mid.Length<=far.Length ||
                    !mid.SequenceEqual(Points(family,1)) ||
                    mid.SequenceEqual(Points(FloraLineage.For(2,1,v,1-p),1)) ||
                    mid.SequenceEqual(Points(FloraLineage.FromSeed(2,OceanWorld.Seed(2)+17,1,v,p),1)))
                    throw new InvalidOperationException($"Broken Stovecushion lineage {v}/{p}");
                Debug.Log($"LOOK {family.Name} population {p} vertices {near.Length}/{mid.Length}/{far.Length}");
            }
        }

        [LookView("lumen-stove")]
        static IEnumerator LumenStove(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=2;
            CheckStoveLineage();
            Helmet(false);
            Set("InOrbit",false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            game.StopTurn(Quaternion.identity);
            BinarySystem.Reset();
            var field=game.weather.GetComponent<FloraField>();
            double radius=OceanWorld.Radius;
            bool Bank(double x,double z)
            {
                if(!Bare(x,z,out float y) || Grade(x,z)>7) return false;
                var h=Habitat.Sample(x,z,y,Vector3.up);
                return h.Suitable(1) && h.Abundance(1)>.20f && h.Zone.Celsius is > -2 and <3;
            }
            double east=0,north=0;
            yield return Settle(91107,Bank,26,5,(x,z)=>(east,north)=(x,z));
            if(!OceanWorld.TryFloor(east,north,out var floor)) throw new InvalidOperationException("No peat bank.");
            var mark=Place(east,north,floor);
            game.eyes.transform.SetPositionAndRotation(mark+Vector3.up*2,Quaternion.LookRotation(Vector3.forward-Vector3.up));
            IEnumerator Wait(int frames)
            {
                for(int i=0;i<frames;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    field.Refresh(false);
                    yield return Frames(1);
                }
                field.Refresh(true);
                Physics.SyncTransforms();
            }
            yield return Wait(100);
            field.CheckLumenRoots();
            var forest=GameObject.Find("Vegetation contacts");
            var contacts=forest.GetComponentsInChildren<MeshCollider>().Where(c=>c.enabled && c.name==FloraField.CushionName)
                .OrderByDescending(c=>c.transform.localScale.x).ToArray();
            Debug.Log($"LOOK stove {contacts.Length} contacts {field.Count(1)} visible");
            if(contacts.Length==0) throw new InvalidOperationException("No cushions near seeded peat bank.");
            var shell=contacts[0].transform;
            var root=shell.position;
            var up=shell.up;
            float r=shell.localScale.x;
            var tangent=Vector3.ProjectOnPlane(Vector3.forward,up).normalized;
            var across=Vector3.Cross(up,tangent);
            var eye=root+r*(up*1.38f+tangent*1.53f+across*.68f);
            var aim=root+up*(.33f*r);
            east=game.Latitude*radius+root.x;
            north=game.SurfaceAngle*radius+root.z;
            float y=game.Local.Position.y+root.y;
            var habitat=Habitat.Sample(east,north,y,up);
            Debug.Log(FormattableString.Invariant($"LOOK stove root {east:F7},{north:F7},{y:F4} r {r:F4} mean {habitat.Zone.Celsius:F2} turf {habitat.Grass:F2} up {up}"));
            if(!habitat.Suitable(1) || habitat.Sand!=0 || habitat.Wind>=.49f || r is <.15f or >1.25f)
                throw new InvalidOperationException("Stovecushion escaped its climate or size range.");
            var origin=WorldClimate.DayAt(2,east/radius,north/radius,y,0);
            double At(double turn)
            {
                double t=(turn+origin.Sunrise/origin.Length)*SolarSystem.DayOf(2);
                for(int k=0;k<5;k++)
                {
                    var day=WorldClimate.DayAt(2,east/radius,north/radius,y,t);
                    t+=Math.IEEERemainder(turn+day.Sunrise/day.Length,1)*day.Length;
                }
                return t;
            }
            var ripe=new HashSet<int>();
            for(int i=0;i<9;i++)
            {
                Stovecushion.Day Sky(double turn) => new(east,north,y,50000,At(turn+i),origin.Sunrise/origin.Length);
                var start=Sky(.25);
                var dusk=Sky(.49);
                var dark=Sky(.79);
                if(start.Colour!=0 || dusk.Colour<=.92f || dusk.Ripe!=start.Ripe || dark.Ripe!=dusk.Ripe ||
                    dark.Heat!=0 || i<8 && !ripe.Add(start.Ripe) || i==8 && start.Ripe!=Sky(-7.75).Ripe)
                    throw new InvalidOperationException($"Broken Lumen fruit cohort {i} at {start.Ripe} {dusk.Ripe} {dark.Ripe}");
            }
            Debug.Log($"LOOK {ripe.Count} cohorts ripen once each over eight local sunsets");
            IEnumerator Pose(string label,double turn,WeatherPreset weather=WeatherPreset.Clear)
            {
                double epoch=At(turn);
                BinarySystem.Reset(epoch);
                game.weather.DebugPanel.Follow(new CrewWeather {
                    World=2,Preset=weather,Start=0,East=east,North=north,Direction=Vector2.up
                });
                float clock=50000;
                if(turn==.25)
                    for(int k=0;k<500;k++)
                    {
                        var reading=new Stovecushion.Day(east,north,y,clock,epoch,origin.Sunrise/origin.Length);
                        if(reading.Heat>10.8f) break;
                        clock+=100;
                    }
                game.weather.Airflow.Seek(clock,game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,up));
                yield return Wait(200);
                var day=new Stovecushion.Day(east,north,y,game.weather.LocalAir.Seconds,BinarySystem.Time,origin.Sunrise/origin.Length);
                Debug.Log($"LOOK {label} epoch {epoch:F1} air {day.Air:F2} gain {day.Heat:F2} sun {day.Sun} ripe {day.Ripe} colour {day.Colour:F2}");
                Debug.Log($"LOOK {label} clock {clock} precipitation {game.weather.LocalAir.Rain:F2} snow {game.weather.Snow.Lying:F3}");
                if(label=="stove-snow" && game.weather.Snow.Lying<.6f ||
                    label=="stove-frost" && day.Air>=0 ||
                    label=="stove-night" && day.Heat>0 ||
                    turn==.25 && day.Heat is <9.5f or >15)
                    throw new InvalidOperationException("Unexpected Lumen weather at "+label);
                yield return Still(label,eye,aim,up,58);
                field.Refresh(true);
                var ray=new Ray(root+up*(r+1),-up);
                if(!field.Identify(ray,r+2,out var name,out var variety,out float d,out var ecology,out _,out float ripe) ||
                    name!="Stovecushion" || ecology.Role!=FloraRole.Cushion || ecology.Forage<=0 ||
                    Mathf.Abs(ripe-day.Colour)>.01f)
                    throw new InvalidOperationException($"No Stovecushion scan at {label} found {name}");
                if(!Physics.Raycast(ray,out var hit,r+2) || hit.collider.name!=FloraField.CushionName || Mathf.Abs(hit.distance-d)>.05f)
                    throw new InvalidOperationException($"No support at {label} distance {d} vs {hit.distance} ({hit.collider?.name})");
                Debug.Log($"LOOK {label} {variety} support {hit.distance:F4} skin {d:F4}");
            }
            yield return Pose("stove-noon",.25);
            yield return Still("stove-guard",root+r*(up*.96f+tangent*.30f),root+r*(up*.55f+tangent*.23f),up,45);
            yield return Still("stove-bank",root+.9f*Vector3.up+tangent*9,aim,Vector3.up,54);
            yield return Pose("stove-dusk",.467);
            yield return Pose("stove-wine",.489);
            // Several sunsets later, a bunch near the pole should be red
            // instead. Keep the macro view on the same fruit across noon.
            yield return Pose("stove-late",4.477);
            var cluster=root+r*(tangent*.311f+across*.508f);
            var overhead=cluster+up*(r*.99f);
            yield return Still("stove-ripe",overhead,cluster,tangent,36);
            yield return Pose("stove-night",.82);
            yield return Pose("stove-snow",.058,WeatherPreset.Rain);
            yield return Pose("stove-frost",.068);
            yield return Pose("stove-sun",.25);
            yield return Still("stove-green",overhead,cluster,tangent,36);
            game.GetType().GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Walking});
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.SetPositionAndRotation(eye-Vector3.up*1.5f,Quaternion.Euler(0,Quaternion.LookRotation(aim-eye).eulerAngles.y,0));
            game.Pack.Use(game,2);
            game.eyes.fieldOfView=Inventory.Zoomed;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,up));
            field.Refresh(true);
            Physics.SyncTransforms();
            var receiver=game.Pack.Scanner;
            typeof(HandheldScanner).GetMethod("Identify",Instance).Invoke(receiver,new object[]{game,new Ray(eye,aim-eye),true});
            for(int i=0;i<20;i++)
            {
                game.Tools.Tick(1f/30);
                yield return Frames(1);
            }
            Save("stove-scan");
            Debug.Log($"LOOK stove field ID {game.Tools.Reading} {receiver.Name} {receiver.Detail}");
            if(!game.Tools.Screen.gameObject.activeInHierarchy || game.Tools.Reading!="Stovecushion" ||
                receiver.Name!="Stovecushion" || receiver.Plant?.Role!=FloraRole.Cushion || receiver.Ripeness!=0)
                throw new InvalidOperationException($"Wrong tool {game.Tools.Current} {receiver.Notice} {receiver.Reason}");
            game.Pack.Use(game,2);
            game.transform.SetPositionAndRotation(root+up*(.62f*r)+Vector3.up*.19f,Quaternion.identity);
            game.Feet.Reset();
            motor.enabled=true;
            Physics.SyncTransforms();
            for(int i=0;i<92;i++) game.Feet.Walk(Vector3.zero,false,false,false,1f/60,true);
            float stand=Vector3.Dot(game.transform.position-root,up);
            Debug.Log($"LOOK standing {stand:F3} on crown of height {r*.62f:F3} grounded {game.Feet.Grounded}");
            if(!game.Feet.Grounded || Mathf.Abs(stand-r*.62f)>.10f)
                throw new InvalidOperationException("Boots did not rest on the cushion.");
            CheckStoveRoots(east,north);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,up));
            yield return Wait(80);
            bool Living() => field.SamplePlant(east,north,.03f,out var sample,out _) && sample.Role==FloraRole.Cushion;
            bool Standing() => forest.GetComponentsInChildren<MeshCollider>().Any(c=>c.enabled &&
                c.name==FloraField.CushionName && (c.transform.position-root).sqrMagnitude<.01f);
            bool Scanned() => field.Identify(new Ray(root+up*(r+1),-up),r+2,out var name,out _,out _,out _,out _,out _) &&
                name=="Stovecushion";
            if(!Living() || !Standing() || !Scanned())
                throw new InvalidOperationException("A restored live crown was missing before the last cut.");
            var prior=GroundLog.Capture();
            try
            {
                var centre=new Unity.Mathematics.double3(east,GroundLedger.Land(2,east,north),north);
                if(!GroundLedger.Submit(new GroundChange(GroundKind.Dig,GroundForm.Round,centre,default,.68f,0,(uint)game.EcologyTime)))
                    throw new InvalidOperationException("Crown cut rejected.");
                yield return Wait(80);
                if(Living() || Standing() || Scanned())
                    throw new InvalidOperationException("An excavated cushion still supports feet.");
                Debug.Log("LOOK removed excavated crown from active field and contacts");
            }
            finally { GroundLog.Restore(prior); }
            game.weather.DebugPanel.Clear();
            game.enabled=true;
        }
    }
}
