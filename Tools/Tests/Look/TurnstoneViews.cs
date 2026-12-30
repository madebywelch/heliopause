#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // The Turnstone on real ground, in the place of the ship that landed there. Copied beside the runtime by
    // Look/render.sh. HELIOPAUSE_LOOK_VIEWS=turnstone takes every picture, turnstone-checks compares the model
    // with its drawing. Numbers after a name are those of the drawing in work/turnstone/built.
    public static class TurnstoneViews
    {
        static Expedition game;
        static Func<string,Vector3,Vector3,float,IEnumerator> shot;
        static Func<int,IEnumerator> frames;
        static string only;
        static TurnstoneModel ship;

        static bool Wanted(string label) => only=="turnstone" || Array.IndexOf(only.Split(','),label)>=0 ||
            only.Contains("turnstone-sides") && (label.StartsWith("turnstone-side-",StringComparison.Ordinal) || label.StartsWith("turnstone-room-",StringComparison.Ordinal));

        public static IEnumerator Run(Expedition owner,string views,Func<string,Vector3,Vector3,float,IEnumerator> photograph,Func<int,IEnumerator> wait,Func<double> dusk)
        {
            (game,only,shot,frames)=(owner,views,photograph,wait);
            if(only is "turnstone-well" or "turnstone-heap") { yield return Drill(); yield break; }
            if(only!="turnstone-checks") yield return Pictures(dusk);
            if(only=="turnstone" || only.Contains("turnstone-checks")) yield return TurnstoneChecks.Run(game);
        }


        static IEnumerator Drill()
        {
            TurnstoneChecks.Wells();
            if(game.Hull!=ShipType.Turnstone) throw new InvalidOperationException("Use HELIOPAUSE_SHIP=Turnstone");
            typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .Invoke(game,new object[]{Expedition.Station.Helm});
            yield return frames(36);
            var display=game.avionics.transform.Find("MFD 1");
            TurnstoneChecks.CrewWell(game);
            TurnstoneChecks.Grips(game);
            string Press(float x,float y)
            {
                var eye=game.eyes.transform.position;
                var at=display.TransformPoint(new Vector3(x,y,0)*.001f);
                return game.avionics.PointAt(eye,(at-eye).normalized,true,false);
            }
            var tab=Press(-171,123);
            yield return frames(12);
            if(Press(158,-126)!=null) throw new InvalidOperationException("A blank key accepted an order");
            var hint=Press(-151,-126);
            Debug.Log($"LOOK turnstone approach {game.Hull.Name} {tab} / {hint} settled {game.FreightLanded}, first {game.Drill.Finder.First.Kind}");
            if(!game.DrillLocked) throw new InvalidOperationException("Helm did not engage the oil well");
            game.HelmAction("Gear");
            if(!game.GearDown) throw new InvalidOperationException("Gear folded while the drill was attached");
            float initial=game.Mass.Kilograms;
            yield return Shaking();
            for(int i=0;i<120 && game.Well.Phase!=Pump.Drawing;i++) game.Drill.Power(game,1);
            for(int i=0;i<90;i++) game.Drill.Power(game,1);
            yield return frames(30);
            var stroke=game.Model.Rig.Works;
            if(game.Well.Grams<=0 || game.Mass.Kilograms-initial<1000 || game.Power.Draw<200 ||
                stroke["tower"]!=1 || stroke["well"]!=0 || stroke["screws"]!=0 || stroke["tank 1"]<=0)
                throw new InvalidOperationException($"Drill under load {game.Well.Grams} g, {game.Power.Draw} kW, {stroke["tank 1"]} in glass");
            Debug.Log($"LOOK turnstone PASS helm, interlock, drive, glass, power and payload {game.Well.Grams} g / {game.Power.Draw} kW");
            Inspection(stroke);
            if(only=="turnstone-well")
            {
                yield return shot("turnstone-well-readout",display.position-display.forward*.58f,display.position,31);
                yield return shot("turnstone-well-pumping",new(16.6f,5.1f,17.4f),new(0,3.1f,.62f),47);
            }
            var at=Drilling.Chute(game.WellFrame);
            float Floor() => GroundLedger.Top(at.World,at.East,at.North,Strata.Layers(at.World,at.East,at.North).x);
            float before=Floor();
            game.WellAction(WellOrder.Pull);
            for(int i=0;i<120 && game.DrillLocked;i++) game.Drill.Power(game,1);
            yield return frames(12);
            if(game.DrillLocked || stroke["screws"]!=1 || stroke["tower"]!=0 ||
                stroke["well"]!=1 || game.Well.Grams!=game.Drill.Store.Used(game.Drill.Finder.First))
                throw new InvalidOperationException("Recovery left a screw down or lost liquid");
            float rise=Floor()-before;
            if(!(rise>.1f)) throw new InvalidOperationException($"Cuttings raised ground by only {rise} m");
            Debug.Log($"LOOK turnstone PASS recovered with load aboard, heap {rise} m");
            if(only=="turnstone-heap")
            {
                yield return frames(90);
                yield return shot("turnstone-heap",new(5.4f,.35f,.3f),new(1.3f,-.95f,2.4f),44);
            }
        }

        // Follows the first strokes in game time: rock shakes the string more than soil,
        // the joint stays in line, and all is still while the jaws hold.
        static IEnumerator Shaking()
        {
            var rig=game.Model.Rig.Works;
            var hull=(TurnstoneModel)game.Model.Works;
            for(int i=0;i<40 && game.Well.Clock<WellState.Raise;i++) game.Drill.Power(game,1);
            yield return frames(2);
            float soft=0, rock=0, apart=0, held=0;
            int soils=0, rocks=0;
            for(int i=0;i<9000 && game.Well.Phase==Pump.Sinking;i++)
            {
                yield return frames(1);
                Transform drive=rig.At("Drive"), pipe=rig.At("String");
                var tip=new Vector3(0,.4f,2.35f);
                // Drive and string are drawn with their joint in the same place.
                if(rig["string"]==rig["drive"]) apart=Mathf.Max(apart,(drive.TransformPoint(tip)-pipe.TransformPoint(tip)).magnitude);
                float off=(rig.Root.InverseTransformPoint(drive.TransformPoint(tip))-tip-Vector3.up*(rig["drive"]-1.62f)).magnitude;
                if(rig["jaws"]==1) held=Mathf.Max(held,off);
                else if(hull.Cuttings=="ROCK") { rock=Mathf.Max(rock,off); rocks++; }
                else if(hull.Cuttings is "SOIL" or "SAND") { soft=Mathf.Max(soft,off); soils++; }
            }
            Debug.Log(FormattableString.Invariant($"LOOK turnstone shake soil {soft*1000:F2} mm in {soils}, rock {rock*1000:F2} mm in {rocks}, joint {apart*1000:F3} mm, held {held*1000:F3} mm"));
            if(rocks==0 || rock<=.002f || rock>.015f || soils>0 && soft>=rock || apart>.0005f || held>.0005f)
                throw new InvalidOperationException("The drill does not shake with its ground");
        }

        static void Inspection(ChannelRig stroke)
        {
            var hull=game.Model.Works;
            var skins=hull.All.Select(part=>part.Skin).Distinct().ToDictionary(r=>r,r=>r.sharedMaterials);
            var shader=Resources.Load<Shader>("DamageSurvey");
            try
            {
                hull.Detail.Force(3);
                game.damage.SetSurvey(game,true);
                if(!shader || !game.damage.Surveying) throw new InvalidOperationException("Inspection unavailable");
                foreach(int level in new[]{4,5,2,1,0,3})
                {
                    hull.Detail.Force(level);
                    int seen=0;
                    foreach(var skin in skins.Keys)
                    {
                        if(!skin.enabled || !skin.gameObject.activeInHierarchy || skin.forceRenderingOff) continue;
                        if(skin.sharedMaterial.shader!=shader) throw new InvalidOperationException($"Inspection missed {skin.name} at {level}");
                        seen++;
                    }
                    if(seen==0) throw new InvalidOperationException($"Empty inspection level {level}");
                }
                using var peer=new CrewShip(game);
                peer.Show(new(60,0,0),Quaternion.identity,true,0,0,.016f);
                var root=(Transform)typeof(CrewShip).GetField("root",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(peer);
                if(root.GetComponentsInChildren<MeshRenderer>(true).Any(r=>r.sharedMaterial && r.sharedMaterial.shader==shader))
                    throw new InvalidOperationException("A peer copied inspection paint");
                if(stroke["tower"]!=1 || stroke["tank 1"]<=0) throw new InvalidOperationException("A visitor changed the owner's rig");
            }
            finally { game.damage.SetSurvey(game,false); }
            hull.Detail.Force(0);
            foreach(var (skin,original) in skins)
                if(!skin.sharedMaterials.SequenceEqual(original)) throw new InvalidOperationException("Inspection changed "+skin.name);
            Debug.Log("LOOK turnstone PASS remote ship assembled without changing the working rig");
            Debug.Log("LOOK turnstone PASS all inspection levels, untouched peer and restored paint");
        }

        static IEnumerator Pictures(Func<double> dusk)
        {
            BinarySystem.Reset(BinarySystem.Time+dusk());
            yield return frames(20);
            var other=Landed();
            Land(new(.80f,0,.60f));
            yield return frames(30);
            if(Wanted("turnstone-cost")) yield return Turns(other);
            Vacate(other);
            yield return frames(5);
            Light("site",true); Light("tower",true); Light("cab",true); Light("shop",true); Light("lock",true);
            yield return Look("turnstone-3-low-sun",new(23.5f,1.55f,9.6f),new(0,3.05f,.45f),33.2f);
            yield return Look("turnstone-quarter",new(15.5f,3.2f,21),new(0,2.4f,.8f),36);
            yield return Look("turnstone-stern",new(-14,3.4f,-19),new(0,2.4f,-1.5f),40);
            yield return Look("turnstone-leg",new(8.9f,1.55f,10.4f),new(4.7f,1.4f,7.0f),34);
            yield return Look("turnstone-16-way-in",new(8.9f,1.62f,4.3f),new(2.0f,2.05f,4.15f),44,r=>r["crew door"]=1);
            yield return Look("turnstone-8-tanks",new(5.9f,5.15f,.75f),new(.35f,4.2f,-3.75f),38.5f);
            yield return Look("turnstone-30m",new(28.5f,1.7f,16.5f),new(0,2.9f,.5f),30);
            yield return Look("turnstone-30m-other-level",new(28.5f,1.7f,16.5f),new(0,2.9f,.5f),30,null,2);
            // Over the trees. Once as a pilot sees it and once through glasses.
            yield return Look("turnstone-200m",new(168,34,112),new(0,4,0),60);
            yield return Look("turnstone-200m-other-level",new(168,34,112),new(0,4,0),60,null,2);
            yield return Look("turnstone-200m-near",new(168,34,112),new(0,3,0),8);
            yield return Look("turnstone-parked",new(17,2.0f,17),new(0,2.4f,.6f),36,r=>{ r.Set("parked"); Dry(); });
            yield return Look("turnstone-10-flight",new(20.5f,9.6f,18),new(.1f,3,-.5f),31,r=>{ r.Set("flight"); Dry(); });
            yield return Look("turnstone-1-side",new(44,3.6f,.1f),new(0,3.4f,.1f),18.5f);
            // The places from which the drawing was judged before anybody built it. HELIOPAUSE_LOOK_VIEWS=turnstone-sides takes them all.
            yield return Look("turnstone-side-seal",new(2.9f,.75f,4.5f),new(0,.75f,2.35f),37.3f);
            yield return Look("turnstone-side-under",new(5.6f,.9f,6),new(0,1,2),37.3f);
            yield return Look("turnstone-side-locker",new(5.3f,1.62f,-1.05f),new(2.5f,1.6f,-.78f),41,r=>{ Raise(3); r["hose lid starboard"]=1; });
            // The rooms at noon, when the sun reaches through the glass.
            BinarySystem.Reset(0);
            Light("sight glass",true); Light("well",true); Light("toilet",true);
            yield return frames(30);
            yield return Look("turnstone-5-drill-room",new(1.42f,3.02f,3.98f),new(-.30f,2.46f,1.95f),63,r=>{ r["pool door"]=1; r["drive"]=r["string"]=3.75f; });
            // Where Robert stood in shot 161, between the wall and the screen of the well.
            yield return Look("turnstone-well-stand",new(-1.504f,3.032f,3.755f),new(-.053f,1.943f,2.913f),64,r=>{ r["pool door"]=1; });
            yield return Look("turnstone-17-drill-head",new(1.18f,2.40f,3.55f),new(-.06f,2.12f,2.24f),46,r=>{ r["drive"]=5.46f; r["jaws"]=1;
                r["arm starboard"]=-10.9f; r["reach starboard"]=.38f; r["lift starboard"]=.10f; r["arm port"]=118;
                ship.Hold("String",TurnstoneModel.Held.Nothing); ship.Hold("Arm hand starboard",TurnstoneModel.Held.Head); ship.Hold("Arm hand port",TurnstoneModel.Held.Nothing); });
            yield return Look("turnstone-6-drill-seat",new(0,4.67f,5.50f),new(0,2.75f,2.75f),60,r=>{ r["drive"]=r["string"]=4.9f; r["drill seat"]=1; });
            yield return Look("turnstone-7-cab",new(0,3.76f,9.23f),new(0,2.62f,12.2f),63);
            yield return Look("turnstone-cab-aft",new(.2f,4.1f,9.9f),new(-.2f,3.5f,6.2f),64);
            yield return Look("turnstone-workshop",new(.05f,2.84f,4.45f),new(-1.5f,2.35f,6.6f),64);
            yield return Look("turnstone-lock",new(.65f,2.84f,4.45f),new(1.7f,2.2f,6.6f),64);
            yield return Look("turnstone-day",new(23.5f,1.75f,9.6f),new(0,3.05f,.45f),33.2f);
            yield return Look("turnstone-side-front",new(15.5f,5.2f,21),new(.2f,2.9f,.8f),28.4f);
            yield return Look("turnstone-side-nose",new(3.5f,2.2f,19.5f),new(0,2.9f,10),28.4f);
            yield return Look("turnstone-side-tower",new(6.5f,6.6f,-4.5f),new(0,4.2f,1.9f),33.2f);
            yield return Look("turnstone-side-cab",new(7.5f,5.6f,10.5f),new(1,3.4f,5),33.2f);
            yield return Look("turnstone-side-engine",new(10.2f,3.9f,-1.2f),new(4.4f,3.4f,-5.6f),33.2f,Rest);
            yield return Look("turnstone-side-top",new(9,15,14),new(0,3.2f,1.2f),25.9f,r=>{ r.Set("flight"); Dry(); });
            // The sun behind her other shoulder.
            yield return Look("turnstone-side-port",new(-23.5f,1.75f,9.6f),new(0,3.05f,.45f),33.2f,r=>Turn(100));
            yield return Look("turnstone-side-rear",new(-15,6.2f,-20),new(0,2.8f,-1.5f),28.4f,r=>{ Turn(180); Rest(r); });
            yield return Look("turnstone-side-stern",new(5,5.2f,-15.5f),new(0,3.6f,-8.9f),31.4f,r=>Turn(120));
            yield return Look("turnstone-side-nozzle",new(-7.6f,3.9f,-14.5f),new(-4.2f,3.5f,-9.6f),34,r=>Turn(180));
            yield return Look("turnstone-side-search",new(-9,-1.5f,-17),new(0,3,-7),44,r=>{ Turn(180); Raise(8); r.Set("search"); Dry(); });
            yield return Look("turnstone-side-belly",new(6.5f,-3.2f,9),new(0,1.2f,.8f),42.6f,r=>{ Raise(8); Rest(r); });
            yield return Look("turnstone-room-stand",new(-1.53f,3.02f,2.8f),new(.3f,2.3f,1.5f),66);
            yield return Look("turnstone-room-port-aft",new(-1.53f,3.02f,.95f),new(.5f,2.2f,3.2f),66);
            yield return Look("turnstone-room-shop-aft",new(-1,2.84f,5.85f),new(-.6f,2.2f,3),64.6f,r=>r["shop door"]=1);
            yield return Look("turnstone-room-lock-side",new(2,2.84f,4.5f),new(.9f,2.1f,6.5f),61.6f);
            yield return Look("turnstone-room-toilet",new(1,4.1f,8.15f),new(1.3f,3.3f,6.8f),64.6f,r=>r["toilet door"]=1);
            yield return Look("turnstone-room-toilet-shut",new(1.2f,4.1f,7.1f),new(.75f,3.7f,7.75f),70);
            yield return Look("turnstone-room-bunk",new(-.2f,4.5f,6.45f),new(1.3f,3.9f,5.3f),64.6f);
            yield return Look("turnstone-room-loft",new(-.19f,4.12f,6.95f),new(.12f,3.95f,5),61.6f);
            if(Wanted("turnstone-frost"))
            {
                var coat=game.gameObject.AddComponent<Coat>();
                yield return Look("turnstone-frost",new(15.5f,3.2f,21),new(0,2.4f,.8f),36);
                UnityEngine.Object.Destroy(coat);
            }
            if(Wanted("turnstone-rain") || Wanted("turnstone-rain-near"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
                yield return frames(260);
                yield return Look("turnstone-rain",new(17,1.7f,13),new(0,2.9f,.5f),42);
                yield return Look("turnstone-rain-near",new(6.6f,1.7f,6.4f),new(1.5f,2.1f,2.6f),58);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                yield return frames(120);
            }
            if(Wanted("turnstone-11-night") || Wanted("turnstone-night-well") || Wanted("turnstone-night-port") || Wanted("turnstone-night-drill") || Wanted("turnstone-night-cab"))
            {
                BinarySystem.Reset(Dark());
                Light("head",true); Light("red",true);
                yield return frames(60);
                yield return Look("turnstone-11-night",new(18.6f,1.7f,12.4f),new(-.2f,3.3f,.8f),34);
                yield return Look("turnstone-night-well",new(6.6f,1.7f,2.9f),new(0,2.3f,2.3f),50);
                yield return Look("turnstone-night-port",new(-15,1.7f,15),new(0,2.9f,.5f),44);
                yield return Look("turnstone-night-drill",new(1.42f,3.02f,3.98f),new(-.30f,2.46f,1.95f),63);
                yield return Look("turnstone-night-cab",new(0,3.76f,9.23f),new(0,2.62f,12.2f),63);
            }
        }

        // Nothing hangs in the hole and nothing runs through the glass.
        static void Dry()
        {
            ship.Flow(default,0,0);
            ship.Hold("String",TurnstoneModel.Held.Nothing);
            ship.Hold("Arm hand port",TurnstoneModel.Held.Nothing);
            ship.Hold("Drum starboard",TurnstoneModel.Held.Head);
        }

        static double Dark()
        {
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/2000)
                if(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,t).Direction.y is <-.12f and >-.3f) return t;
            throw new InvalidOperationException("No night over this site.");
        }

        // Both ships stand on one site and take turns, each once drawn and once not, from the same three places beside
        // it. Counts are Unity's over all passes, shadows included. Times are medians of many short turns, because
        // other work shares the machine.
        static IEnumerator Turns(Renderer[] kestrel)
        {
            var mine=ship.GetComponentsInChildren<Renderer>(true);
            var kst=kestrel.Where(s=>s.GetComponentInParent<KestrelModel>()).ToArray();
            Debug.Log($"LOOK turnstone cost: {kestrel.Length} renderers stand where the Kestrel does, {kst.Length} of them from its model file");
            Memory("Kestrel, all that stands there",kestrel);
            Memory("Kestrel, model file",kst);
            Memory("Turnstone, every level",mine);
            Light("site",true); Light("tower",true); Light("cab",true); Light("shop",true); Light("lock",true); Light("well",true);
            void Draw(Renderer[] skins,bool on) { foreach(var skin in skins) if(skin) skin.forceRenderingOff=!on; }
            var timing=new UnityEngine.FrameTiming[1];
            foreach(float away in new[]{4f,20,80})
            {
                var gpu=new List<double>[4];
                var cpu=new List<double>[4];
                var drawn=new (int triangles,int draws)[4];
                for(int i=0;i<4;i++) (gpu[i],cpu[i])=(new(),new());
                for(int turn=0;turn<40;turn++)
                {
                    int side=turn%4;
                    Draw(kestrel,side==0);
                    Draw(mine,side==2);
                    var eye=new Vector3(5+away,.2f,4);
                    if(side>1) yield return Stand(ship.transform.TransformPoint(eye),ship.transform.TransformPoint(Vector3.up),turn<4 ? 40 : 10);
                    else yield return Stand(eye,Vector3.up,turn<4 ? 40 : 10);
                    for(int i=0;i<16;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return frames(1);
                        if(FrameTimingManager.GetLatestTimings(1,timing)==0 || timing[0].gpuFrameTime<=0) continue;
                        gpu[side].Add(timing[0].gpuFrameTime);
                        cpu[side].Add(timing[0].cpuRenderThreadFrameTime);
                    }
                    drawn[side]=(UnityEditor.UnityStats.triangles,UnityEditor.UnityStats.drawCalls);
                }
                double Middle(List<double> list) { list.Sort(); return list.Count>0 ? list[list.Count/2] : 0; }
                for(int i=0;i<4;i+=2)
                    Debug.Log(FormattableString.Invariant($"LOOK turnstone cost {(i==0?"Kestrel":"Turnstone")} from {away} m: {drawn[i].triangles-drawn[i+1].triangles} triangles, {drawn[i].draws-drawn[i+1].draws} draws, gpu {Middle(gpu[i]):F2} ms with and {Middle(gpu[i+1]):F2} without, render thread {Middle(cpu[i]):F2} and {Middle(cpu[i+1]):F2}, {gpu[i].Count} frames"));
            }
            Draw(kestrel,true);
            Draw(mine,true);
            game.enabled=true;
        }

        static void Memory(string label,Renderer[] skins)
        {
            var meshes=new HashSet<Mesh>();
            var pictures=new HashSet<Texture>();
            var paints=new HashSet<Material>();
            foreach(var skin in skins)
            {
                if(skin.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh) meshes.Add(filter.sharedMesh);
                foreach(var paint in skin.sharedMaterials)
                    if(paint && paints.Add(paint))
                        foreach(int id in paint.GetTexturePropertyNameIDs()) if(paint.GetTexture(id) is Texture2D picture) pictures.Add(picture);
            }
            long Sum(IEnumerable<UnityEngine.Object> all) => all.Sum(o=>UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(o));
            Debug.Log(FormattableString.Invariant($"LOOK turnstone memory {label}: {meshes.Count} meshes {Sum(meshes)/1048576f:F1} MB, {meshes.Sum(m=>(long)m.vertexCount)} corners, {pictures.Count} pictures {Sum(pictures)/1048576f:F1} MB, {paints.Count} finishes"));
        }

        static IEnumerator Stand(Vector3 eye,Vector3 target,int wait)
        {
            game.enabled=false;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=60;
            yield return frames(wait);
        }

        sealed class Coat : MonoBehaviour
        {
            void LateUpdate() => HullFrost.Show(new IceLoad(0x9090),default,default,0);
        }

        static void Light(string circuit,bool on) => ship.Lit(circuit,on);

        // Everything of the ship that stands here, except the pilot and the ground.
        static Renderer[] Landed()
        {
            var found=new List<Renderer>();
            foreach(var skin in UnityEngine.Object.FindObjectsByType<Renderer>())
            {
                if(skin.transform.IsChildOf(game.transform)) continue;
                var box=skin.bounds;
                if(Mathf.Abs(box.center.x)>8 || Mathf.Abs(box.center.z)>18 || box.center.y is <-4 or >6 || box.size.magnitude>45 || skin.GetComponent<MeshCollider>()) continue;
                found.Add(skin);
            }
            return found.ToArray();
        }

        static void Vacate(Renderer[] hidden)
        {
            foreach(var skin in hidden) skin.forceRenderingOff=true;
            foreach(var light in UnityEngine.Object.FindObjectsByType<Light>())
                if(light.type!=LightType.Directional && !light.transform.IsChildOf(ship.transform) && light.transform.position.magnitude<20) light.gameObject.SetActive(false);
            foreach(var solid in UnityEngine.Object.FindObjectsByType<Collider>())
                if(solid is not MeshCollider && !solid.transform.IsChildOf(game.transform) && solid.transform.position.magnitude<20) solid.enabled=false;
            Debug.Log($"LOOK turnstone hides {hidden.Length} parts of the ship that landed here");
        }

        static bool Ground(Vector3 p,out float height)
        {
            var hits=Physics.RaycastAll(new Vector3(p.x,30,p.z),Vector3.down,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits) if(hit.collider is MeshCollider) { height=hit.point.y; return true; }
            height=0;
            return false;
        }

        // Turned so that the sun stands where the drawing has it, level, with each leg run out to its ground.
        static void Land(Vector3 sunward)
        {
            var light=-RenderSettings.sun.transform.forward;
            float yaw=(Mathf.Atan2(light.x,light.z)-Mathf.Atan2(sunward.x,sunward.z))*Mathf.Rad2Deg;
            var root=new GameObject("Turnstone berth").transform;
            root.rotation=Quaternion.Euler(0,yaw,0);
            ship=TurnstoneModel.Build(root);
            var legs=ship.Rig.Plan.legs;
            var under=legs.Select(l=>Ground(root.TransformPoint(l.sole),out float y) ? y : -2.25f).ToArray();
            float level=(under.Max()+under.Min())*.5f;
            root.position=new Vector3(0,level-legs[0].sole.y,0);
            home=(root.position,root.rotation);
            Work();
            ship.Rig.Pose();
            Debug.Log(FormattableString.Invariant($"LOOK turnstone lands at yaw {yaw:F0} on ground from {under.Min():F2} to {under.Max():F2}"));
            // The pilot stands beside the hose locker, for the size of things.
            var motor=game.GetComponent<CharacterController>();
            var stand=root.TransformPoint(new(4.4f,0,-1.1f));
            Ground(stand,out float floor);
            motor.enabled=false;
            game.transform.SetPositionAndRotation(new(stand.x,floor+.05f,stand.z),Quaternion.Euler(0,yaw-70,0));
            motor.enabled=true;
            stance=legs.Select((l,i)=>("leg "+l.name,under[i]-level)).ToArray();
            Stand();
        }

        static (Vector3 position,Quaternion rotation) home;
        // To bring the sun to another side, and to look at her from below.
        static void Turn(float degrees) => ship.transform.parent.rotation=home.rotation*Quaternion.Euler(0,degrees,0);
        static void Raise(float metres) => ship.transform.parent.position=home.position+Vector3.up*metres;
        static void Rest(ChannelRig rig) { rig.Set("parked"); Dry(); }

        static (string leg,float rise)[] stance;
        static void Stand()
        {
            foreach(var (leg,rise) in stance) ship.Rig[leg]=rise<0 ? rise : rise/.8f;
            ship.Rig.Pose();
        }

        static void Work()
        {
            var rig=ship.Rig;
            ship.transform.parent.SetPositionAndRotation(home.position,home.rotation);
            rig.Set("work");
            Light("sight glass",true); Light("tell-tale",true);
            rig["drive"]=rig["string"]=4.3f;
            rig["arm port"]=55;
            rig["tank 1"]=1;
            rig["tank 2"]=.35f;
            ship.Pipes(44);
            ship.Hold("String",TurnstoneModel.Held.Pipe);
            ship.Hold("Drum starboard",TurnstoneModel.Held.Nothing);
            ship.Hold("Arm hand port",TurnstoneModel.Held.Pipe);
            ship.Hold("Arm hand starboard",TurnstoneModel.Held.Nothing);
            ship.Flow(new Color(.18f,.73f,.65f),1,2.4f);
        }

        static IEnumerator Look(string label,Vector3 eye,Vector3 target,float fov,Action<ChannelRig> pose=null,int coarser=0)
        {
            if(!Wanted(label)) yield break;
            // Camera and ship in the drawing's metres: up is counted from level ground.
            Vector3 At(Vector3 p) => ship.transform.TransformPoint(p+Vector3.down*1.22f);
            Work();
            Stand();
            pose?.Invoke(ship.Rig);
            if(ship.Rig["leg Fore port"]<.9f) Stand();
            ship.Rig.Pose();
            ship.enabled=true;
            ship.Detail.Frozen=false;
            yield return frames(3);
            if(coarser>0)
            {
                // The level before the one that belongs here, to compare.
                int now=ship.Detail.Whole;
                game.eyes.transform.position=At(eye);
                game.eyes.fieldOfView=fov;
                ship.Detail.Refresh(At(eye),2000*Mathf.Tan(.5f*Mathf.Deg2Rad*fov)/game.eyes.pixelHeight);
                now=ship.Detail.Whole;
                ship.Detail.Force(now>=0 ? now-1 : 2);
                ship.Detail.Frozen=true;
            }
            yield return shot(label,At(eye),At(target),fov);
            var (triangles,batches)=ship.Detail.Cost();
            Debug.Log($"LOOK {label} draws {triangles} triangles in {batches} batches of the ship, level {(ship.Detail.Whole<0 ? "by group" : ship.Rig.Plan.levels[ship.Detail.Whole].asset)}");
        }
    }
}
#endif
