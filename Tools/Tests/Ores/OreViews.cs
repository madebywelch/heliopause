using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // The deposits of every world, photographed where they are. ores visits
    // all, ores-ochre-iron one of them, ore-cut-vesper-quartz lifts one out of
    // the ground, and ore-map only writes the lists and maps.
    public static partial class LookViews
    {
        static readonly (int world,string ore,bool main)[] Showpieces=
        {
            (0,"Copper",false),(0,"Quartz",false),(0,"Gold",false),(0,"Tin",false),(0,"Copper",true),(0,"Titanium",false),
            (1,"Iron",true),(1,"Copper",false),(1,"Uranium",false),(1,"RareEarth",true),(1,"Opal",false),
            (2,"Zinc",false),(2,"Nickel",true),(2,"Aluminium",true),
            (3,"Silver",false),(3,"Chromite",true),(3,"Lithium",false),(3,"Meteorite",false),(3,"Diamond",true),(3,"Graphite",true),
            // Whatever a walker comes across first, without looking for the best.
            (0,"any1",false),(0,"any2",false),(0,"any1",true),(0,"any2",true),(1,"any1",false),(1,"any2",false),(1,"any1",true),(1,"any2",true),
            (2,"any1",false),(2,"any2",false),(2,"any1",true),(2,"any2",true),(3,"any1",false),(3,"any2",false),(3,"any1",true),(3,"any2",true)
        };

        static Vector3 Local3(double x,float y,double z) => Quaternion.Inverse(game.Rotation)*
            new Vector3((float)(x-game.Latitude*OceanWorld.Radius),y-game.Local.Position.y,(float)(z-game.SurfaceAngle*OceanWorld.Radius));

        static IEnumerator SwiftLiquid()
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Set HELIOPAUSE_SHIP=Swift");
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            game.GetComponent<Instruments>().enabled=true;
            yield return Frames(60);
            var seep=game.Drill.Finder.First;
            double level=OceanWorld.Height(seep.East,seep.North)+30;
            void Hover()
            {
                game.Local.ManualEntry(seep.East/OceanWorld.Radius,(seep.North-55)/OceanWorld.Radius,level,Vector3.zero);
                game.StopTurn(Quaternion.Euler(15,0,0));
            }
            for(int i=0;i<90;i++) { Hover(); yield return Frames(1); }
            game.avionics.SwitchScan();
            var sweep=game.avionics.Minerals;
            if(!game.avionics.LifeMap || !sweep.Start(game)) throw new InvalidOperationException("Swift could not scan");
            for(int i=0;i<600 && sweep.Age<4;i++) { Hover(); yield return Frames(1); }
            int index=0;
            while(index<sweep.Count && !sweep[index].Pool.Seep) index++;
            if(index==sweep.Count) throw new InvalidOperationException($"Missing starter seep among {sweep.Count} echoes");
            sweep.Select(index);
            yield return Frames(6);
            Time.timeScale=0;
            Look(game.avionics.MapMount.position);
            game.eyes.fieldOfView=44;
            yield return Frames(20);
            Save("swift-liquid");
            Time.timeScale=1;
        }

        static IEnumerator OilSeep()
        {
            Call(game,"MoveSite",LandingSite.First);
            var drill=game.Drill;
            drill.Open(LandingSite.Current);
            yield return Frames(150);
            var bed=drill.Finder.First;
            Vector4 Read(Drilling rig) => rig.Seep(0,bed.East,bed.North);
            var full=Read(drill);
            if(full.z!=3 || Shader.GetGlobalVector("_OilSeep").z!=3)
                throw new InvalidOperationException("Missing wet seep at first landing");
            double x=bed.East+full.x,z=bed.North+full.y;
            var centre=Local3(x,OceanWorld.Height(x,z),z);
            Vector3 Eye(double dx,double dz) => Local3(x+dx,OceanWorld.Height(x+dx,z+dz)+1.65f,z+dz);
            yield return Still("ore-seep-landing",Eye(2,-8),centre+Vector3.up*.52f,Plumb,59);
            yield return Still("ore-seep-ten",Eye(10,0),centre+Vector3.up*.36f,Plumb,48);
            yield return Still("ore-seep-rim",Eye(3,-1),centre,Plumb,64);

            drill.Store.SetUsed(bed,bed.Stock*3/4);
            var half=Read(drill);
            var restored=new Drilling();
            restored.Open(LandingSite.Current,drill.Capture());
            if(half.z!=1.5f || Read(restored)!=half) throw new InvalidOperationException("Seep drawdown lost");
            restored.Store.Survey=PoolStore.Replay.Receiving;
            if(Read(restored)!=default) throw new InvalidOperationException("Seep visible during replay");
            restored.Store.Survey=PoolStore.Replay.Complete;
            if(Read(restored)!=half) throw new InvalidOperationException("Guest seep differs");
            float before=GroundLedger.Land(0,x,z);
            if(!GroundLedger.Submit(new GroundChange(GroundKind.Dig,x,before,z,default,1)))
                throw new InvalidOperationException("Seep cut rejected");
            yield return Frames(60);
            if(GroundLedger.Top(x,z,before)>=before || Shader.GetGlobalVector("_OilSeep").z!=half.z)
                throw new InvalidOperationException("Cut failed or changed the bed");
            drill.Store.SetUsed(bed,bed.Stock);
            if(Read(drill).z!=0) throw new InvalidOperationException("Dry seep still wet");
            Debug.Log("LOOK seep landed, drawdown, restore, replay visibility, cut and dry passed");
        }

        static OreSurvey.Site SwiftOutcrop(Matter ore)
        {
            if(ore==Matter.Graphite) Strata.BaySchist=true;
            var home=LandingSite.Find(LandingSite.First);
            var bodies=new System.Collections.Generic.List<Lode>();
            PulseVeins.Search(0,home.East,home.North,1200,bodies);
            foreach(var body in bodies)
            {
                if(body.ore!=ore || !PulseVeins.Outcrop(0,body,out double x,out double z)) continue;
                body.Axes(out var strike,out _);
                Debug.Log($"LOOK Swift {ore} terrain {ReliefMap.Revision} rise {body.rise} at {x},{z}");
                for(int i=0;i<48;i++)
                {
                    double sx=x+48*Math.Cos(i*.14), sz=z+48*Math.Sin(i*.14);
                    if(!OceanWorld.TryLand(0,sx,sz,out float deck,out var up) || up.y<.99f || deck<1) continue;
                    return new OreSurvey.Site { x=x,z=z,height=OceanWorld.IntactHeight(0,x,z,0),strike=strike,
                        shipX=sx,shipZ=sz,deck=deck,lode=body };
                }
            }
            throw new InvalidOperationException($"No {ore} in Swift's pulse");
        }

        static IEnumerator SwiftIronScan()
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Set HELIOPAUSE_SHIP=Swift");
            Call(game,"MoveSite",LandingSite.First);
            var site=SwiftOutcrop(Matter.Iron);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(150);
            if(!game.EngineOn) game.HelmAction("Engine");
            for(int i=0;i<1200 && (!game.DriveReady || game.Starting);i++) yield return Frames(1);
            double level=Math.Max(site.height,OceanWorld.Ground(site.x,site.z-110))+55;
            void Hover()
            {
                game.Local.ManualEntry(site.x/OceanWorld.Radius,(site.z-110)/OceanWorld.Radius,level,Vector3.zero);
                game.StopTurn(Quaternion.Euler(24,0,0));
            }
            for(int i=0;i<150 || i<1800 && !game.weather.TerrainReady;i++) { Hover(); yield return Frames(1); }
            if(!game.avionics.OreMode) game.avionics.SwitchScan();
            var sweep=game.avionics.Minerals;
            if(!sweep.Start(game)) throw new InvalidOperationException("Swift could not scan");
            for(int i=0;i<1800 && (sweep.Running || sweep.Age<4);i++) { Hover(); yield return Frames(1); }
            Save("swift-iron-scan");
        }

        static IEnumerator Ores()
        {
            deadline=EditorApplication.timeSinceStartup+2400;
            using var reefs=Unity.Profiling.ProfilerRecorder.StartNew(new Unity.Profiling.ProfilerMarker("Heliopause.Groundwork"),4096);
            if(Only=="ore-swift-scan") { yield return SwiftIronScan(); yield break; }
            if(Only=="ore-deep") { OreSurvey.ScannerChecks(); yield break; }
            if(Only=="ore-seep") { yield return OilSeep(); yield break; }
            if(Only=="ore-reservoir") throw new ArgumentException("Shot 148 retired. Use ore-swift-liquid for the Swift scanner.");
            if(Only=="ore-swift-liquid" || Only.Contains("ore-truth")) OreSurvey.ScannerChecks();
            if(Only=="ore-swift-liquid") yield return SwiftLiquid();
            if(Only.Contains("ore-map"))
            {
                OreSurvey.Parity();
                OreSurvey.Cost();
                OreSurvey.Report(Folder);
            }
            if(Only.Contains("ore-truth"))
            {
                OreSurvey.Parity();
                OreSurvey.Cost();
                OreSurvey.Truth();
                foreach(var r in ReefChecks.Stand(game,200))
                    Log($"ore blocks {r.ore}: {r.outcrops} outcrops, {r.blocks} blocks, {r.hanging} hang by over 5 cm, highest foot {r.worst:F2} m, {r.strays} without their ore below, {r.stones} loose stones, {r.adrift} of them in the air");
            }
            if(Only.Contains("ore-steps"))
            {
                foreach(var (world,ore,main) in new[]{(0,"",false),(0,"Copper",true),(1,"RareEarth",true),(1,"Iron",true),(3,"Iron",true),(2,"Tin",true),(2,"Zinc",true)})
                {
                    OreSurvey.Site at;
                    if(ore=="") at=new OreSurvey.Site{x=game.Latitude*OceanWorld.Radius,z=game.SurfaceAngle*OceanWorld.Radius};
                    else if(!OreSurvey.Find(world,ore,main,out at)) continue;
                    game.enabled=false;
                    foreach(float speed in new[]{80f,300})
                        yield return ReefChecks.Flight(game,world,at.x,at.z,speed,speed*14,text=>Log($"ore steps {OceanWorld.Name(world)} {ore} at {speed} m/s: {text}"));
                    game.enabled=true;
                    yield return Frames(3);
                }
                OceanWorld.World=0;
            }
            if(Only.Contains("ore-land")) yield return OreLandings();
            bool Asked(string prefix,string label) => Array.IndexOf(Only.Split(','),prefix)>=0 && !label.Contains("any") || Array.IndexOf(Only.Split(','),prefix+"-any")>=0 && label.Contains("any") || Array.IndexOf(Only.Split(','),prefix+"-"+label)>=0;
            bool iron=Only is "ore-swift-iron" or "ore-loose-iron";
            bool loose=Only is "ore-loose-copper" or "ore-loose-iron";
            bool rim=Only=="ore-graphite-rim";
            bool swift=iron || loose || rim || Only=="ore-swift-graphite";
            var mineral=iron?Matter.Iron:loose?Matter.Copper:Matter.Graphite;
            foreach(var (world,ore,main) in swift || Only=="ores-vesper-graphite"?new[]{(0,mineral.ToString(),false)}:Showpieces)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant()+"-"+ore.ToLowerInvariant()+(main?"-main":"");
                bool shoot=swift || Asked("ores",name), cut=Asked("ore-cut",name);
                if(!shoot && !cut) continue;
                OceanWorld.World=world;
                bool any=ore.StartsWith("any",StringComparison.Ordinal);
                OreSurvey.Site site;
                if(swift) site=SwiftOutcrop(mineral);
                else if(!(any?OreSurvey.Any(world,ore[3]-'0',main,out site):OreSurvey.Find(world,ore,main,out site))) continue;
                if(cut && site.lode==null)
                {
                    Log($"Skipping cut for {name}: surface sand has no ore body");
                    if(!shoot) continue;
                    cut=false;
                }
                if(any) name+="-"+site.label;
                if(loose) BinarySystem.Reset(Hour(new Strand{East=site.x,North=site.z,Out=Vector2.right},.55f,.78f,.4f));
                game.Local.ManualEntry(site.shipX/OceanWorld.Radius,site.shipZ/OceanWorld.Radius,site.deck+3,Vector3.zero);
                typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
                game.StopTurn(Quaternion.identity);
                yield return Frames(20);
                if(!game.GearDown) yield return Tap(Key.L);
                for(int i=0;i<500 && game.Hovering;i++) { if(i==40) Press(Key.C); yield return Frames(1); }
                Press();
                // Another part of the planet has its own weather.
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                yield return Frames(60);
                var sun=game.weather.transform.InverseTransformDirection(-RenderSettings.sun.transform.forward);
                var light=new Vector3(sun.x,0,sun.z).normalized;
                var heart=Local3(site.x,site.height,site.z);
                var strike=Quaternion.Inverse(game.Rotation)*site.strike;
                // Stand on the lit side, a little along the strike.
                var face=Vector3.Cross(Vector3.up,strike).normalized;
                if(Vector3.Dot(face,light)<0) face=-face;
                if(Vector3.Dot(strike,light)<0) strike=-strike;
                float back=Mathf.Clamp(site.width*1.1f,0,26);
                Place(heart+face*(6.5f+back)+strike*3.5f,0);
                yield return Frames(150);
                Vector3 On(Vector3 p,float up) { try { return Ground(p)+Vector3.up*up; } catch(InvalidOperationException) { return p+Vector3.up*up; } }
                if(loose)
                {
                    var offset=iron?light*.72f+Vector3.up*.53f:light*.36f+Vector3.up*.61f;
                    var stone=LooseStone(heart,light,mineral,offset);
                    game.transform.position=On(heart-light*70,.05f);
                    yield return OreStill(iron?"loose-iron":"loose-copper",stone+offset,stone,39);
                    yield break;
                }
                if(rim)
                {
                    heart=Local3(site.x,site.height,site.z);
                    var target=Nearest(heart,light,back,out var normal,Matter.Graphite);
                    var side=new Vector3(normal.x+light.x*.6f,0,normal.z+light.z*.6f).normalized;
                    bool Graphite(Vector3 eye,Vector3 direction,out RaycastHit hit) =>
                        Physics.Raycast(eye,direction,out hit,GroundTool.Range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                        GroundBed.Stone(hit.collider) && Mathf.RoundToInt(GroundBed.OreTag(hit).y)==(int)Matter.Graphite;
                    Transform rock=null;
                    Vector3 local=default;
                    // Keep a clear line to the tagged face from walking height.
                    for(int i=0;i<24;i++)
                    {
                        var feet=target+Quaternion.Euler(0,(i%2==0?1:-1)*((i+1)/2)*15,0)*side*3.2f;
                        var eye=Ground(feet)+Vector3.up*1.68f;
                        if(!Graphite(eye,target-eye,out var hit)) continue;
                        Place(feet,0);
                        rock=hit.transform;
                        local=rock.InverseTransformPoint(hit.point);
                        break;
                    }
                    if(!rock) throw new InvalidOperationException("No walking view of tagged graphite");
                    var hud=game.GetComponent<Instruments>();
                    hud.enabled=true;
                    game.Settings.hud=game.Settings.markers=true;
                    typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
                    game.Map.ClearSurfacePins();
                    int pin=game.Map.AddPlace(world,site.x/OceanWorld.Radius,site.z/OceanWorld.Radius,"Graphite",PlaceKind.Ore);
                    game.Map.Follow(game,world,pin);
                    game.DrawChoice(Inventory.Tool.Detector);
                    for(int i=0;i<40;i++) { Look(rock.TransformPoint(local)); yield return Frames(1); }
                    // From the settled walking eye, favour the middle of a broad
                    // face. A ray grazing the edge can read the bed through soil.
                    var lens=game.eyes.transform;
                    var aim=rock.TransformPoint(local)-lens.position;
                    int best=-1;
                    for(int i=0;i<400 && best<16;i++)
                    {
                        var direction=aim+Quaternion.AngleAxis(i*137.5f,lens.forward)*lens.right*(.08f*Mathf.Sqrt(i));
                        if(!Graphite(lens.position,direction,out var hit)) continue;
                        int score=0;
                        for(int j=0;j<16;j++)
                        {
                            var offset=Quaternion.AngleAxis(j*45,lens.forward)*lens.right*(j<8?.12f:.32f);
                            if(Graphite(lens.position,direction+offset,out _)) score++;
                        }
                        if(score<=best) continue;
                        best=score;
                        rock=hit.transform;
                        local=rock.InverseTransformPoint(hit.point);
                    }
                    // Correct for the offset between the head and the turn axis.
                    var correction=Vector3.zero;
                    void AimAtFace()
                    {
                        var facePoint=rock.TransformPoint(local);
                        var delta=facePoint-lens.position;
                        correction+=.3f*(delta-lens.forward*delta.magnitude);
                        Look(facePoint+correction);
                    }
                    for(int i=0;i<24;i++) { AimAtFace(); yield return Frames(1); }
                    if(!game.Outside || !Graphite(lens.position,lens.forward,out var direct))
                        throw new InvalidOperationException($"Graphite outside aim, coverage {best}/16, outside {game.Outside}");
                    Log($"Graphite face at {direct.distance} m, coverage {best}/16");
                    for(int i=0;i<8;i++)
                    {
                        AimAtFace();
                        InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Right));
                        InputSystem.Update();
                        yield return Frames(1);
                    }
                    var reading=game.Pack.Scanner;
                    if(!reading.RimRock || reading.RimOre!=Matter.Graphite)
                        throw new InvalidOperationException($"Expected exposed graphite, read {reading.Name} at {reading.Distance} m");
                    InputSystem.QueueStateEvent(Mouse.current,new MouseState());
                    InputSystem.Update();
                    yield return Frames(7);
                    Save("ore-graphite-rim");
                    yield break;
                }
                if(iron)
                {
                    var rock=Nearest(heart,light,back,out _);
                    heart=new Vector3(rock.x,heart.y,rock.z);
                }
                // Walk around it until nothing stands between the eye and the rock.
                Vector3 View(float range,float eye)
                {
                    Vector3 best=On(heart+light*range,eye);
                    float score=float.MinValue;
                    for(int i=0;i<24;i++)
                    {
                        var way=Quaternion.Euler(0,i*15,0)*light;
                        var from=On(heart+way*range,eye);
                        var at=heart+Vector3.up*.7f;
                        float s=Vector3.Dot(way,light)*.7f+.8f*Mathf.Abs(Vector3.Dot(way,face))-2.4f*Mathf.Abs(from.y-heart.y-1.4f)/range;
                        if(Physics.SphereCast(from,.35f,at-from,out _,(at-from).magnitude-2.5f)) s-=3;
                        if(s>score) { score=s; best=from; }
                    }
                    return best;
                }
                if(shoot)
                {
                    var eye=View(swift?5:8.5f+back,1.68f);
                    game.transform.position=On(heart-(eye-heart).normalized*70,.05f);
                    var aimAt=iron?heart+Vector3.up*.3f:On(heart,.35f);
                    yield return OreStill(name+"-eye",eye,aimAt,58);
                    if(iron) yield return OreStill(name+"-30m",View(30,1.68f),aimAt,48);
                    if(swift || Only=="ores-vesper-graphite") yield break;
                    var target=Nearest(heart,light,back,out var normal);
                    yield return OreStill(name+"-near",target+(normal*.7f+light*.55f+Vector3.up*.45f).normalized*1.1f,target,44);
                    // Point the hand scanner at the same spot, as a player would.
                    Place(target+new Vector3(normal.x+light.x*.6f,0,normal.z+light.z*.6f).normalized*2.1f,0);
                    game.DrawChoice(Inventory.Tool.Detector);
                    if(!game.Pack.ScannerEquipped) throw new InvalidOperationException($"Could not equip scanner at {name}");
                    // The head does not sit where the body turns. Correct for what it sees.
                    var aim=target;
                    for(int i=0;i<50;i++)
                    {
                        var seen=game.eyes.transform;
                        if(i>8) aim+=.3f*(target-seen.position-seen.forward*Vector3.Distance(target,seen.position));
                        Look(aim);
                        InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Right));
                        InputSystem.Update();
                        yield return Frames(1);
                    }
                    bool checkScan="ores-"+name=="ores-vesper-copper";
                    if(checkScan) Save("ore-"+name+"-scan");
                    var scan=game.Pack.Scanner;
                    Log($"ore scanner at {name} reads {scan.Name}, {scan.Detail}, grade {scan.Assay ?? -1:F2} at {scan.Distance:F1} m");
                    if(checkScan && scan.Assay==null) Debug.LogError("The scanner does not know its ore");
                    InputSystem.QueueStateEvent(Mouse.current,new MouseState());
                    InputSystem.Update();
                    game.Pack.Stow();
                    yield return Frames(2);
                    game.transform.position=On(heart-(eye-heart).normalized*70,.05f);
                    yield return OreStill(name+"-wide",View(26+back*1.5f,7),On(heart,1),56);
                    yield return OreStill(name+"-air",heart+(face+strike*.45f).normalized*115+Vector3.up*100,heart-face*8,50);
                }
                var spent=new System.Collections.Generic.List<long>();
                for(int i=0;i<reefs.Count;i++) if(reefs.GetSample(i).Value>0) spent.Add(reefs.GetSample(i).Value);
                spent.Sort();
                if(spent.Count>0) Log($"ore {name} blocks in {spent.Count} frames, {spent[spent.Count/2]/1e6:F2} ms median, {spent[spent.Count*19/20]/1e6:F2} ms in the slowest twentieth, {spent[^1]/1e6:F2} ms at most");
                reefs.Reset();
                reefs.Start();
                if(cut)
                {
                    var at=heart+Vector3.up*400;
                    var facing=Quaternion.LookRotation(-new Vector3(light.x,0,light.z));
                    var block=OreSurvey.Cut(site,at,facing*Quaternion.Euler(0,24,0),Shader.Find("Universal Render Pipeline/Lit"),out var size,out var top);
                    float reach=Mathf.Max(size.x,size.y*1.45f);
                    var middle=at-Vector3.up*size.y*.44f+block.transform.forward*size.z*.3f;
                    yield return OreStill(name+"-cut",middle+facing*new Vector3(-.34f,.30f,-1).normalized*reach*1.42f,middle,42);
                    var tip=block.transform.TransformPoint(top)+Vector3.up;
                    yield return OreStill(name+"-cut-tip",tip+facing*new Vector3(-.4f,.30f,-1).normalized*Mathf.Max(13,site.width*3.5f),tip-Vector3.up*2,46);
                    UnityEngine.Object.Destroy(block);
                }
            }
        }

        // Set the ship down on hills of ore: in the clearings that they keep, among
        // the blocks, and at the same places without any blocks.
        static IEnumerator OreLandings()
        {
            // Many more on the first two hills, set down as low as a hurried pilot would.
            bool many=Only.Contains("ore-land-many");
            foreach(var (world,ore) in new[]{(0,"Copper"),(1,"RareEarth"),(1,"Iron"),(2,"Tin"),(3,"Iron")})
            {
                if(many && ore is not ("Copper" or "RareEarth")) continue;
                if(!OreSurvey.Find(world,ore,true,out var site)) continue;
                OceanWorld.World=world;
                var spots=new System.Collections.Generic.List<(double x,double z,string kind)>();
                var open=ReefChecks.Openings(game,site.x,site.z);
                foreach(var (x,z) in open) if(spots.Count<4 && !many) spots.Add((x,z,"clearing"));
                Log($"ore landing {OceanWorld.Name(world)} {ore}: {open.Count} of 49 tiles around the outcrop keep a clearing");
                var random=new System.Random(4);
                for(int t=0,n=0;t<4000 && n<(many?40:4);t++)
                {
                    double x=site.x+(random.NextDouble()-.5)*(many?600:160), z=site.z+(random.NextDouble()-.5)*(many?600:160);
                    if(!OceanWorld.TryLand(x,z,out _,out var up) || up.y<(many?.985f:.992f)) continue;
                    n++;
                    spots.Add((x,z,"blocks"));
                    spots.Add((x,z,"bare"));
                }
                foreach(var (x,z,kind) in spots)
                {
                    OceanWorld.TryLand(x,z,out float deck,out var up);
                    game.damage.Service();
                    game.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck+(many?3:9),Vector3.zero);
                    game.StopTurn(Quaternion.identity);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    yield return Frames(20);
                    if(!game.GearDown) yield return Tap(Key.L);
                    ReefChecks.Settle(game);
                    var rocks=new System.Collections.Generic.List<Collider>();
                    if(kind=="bare")
                        foreach(var c in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
                            if(c.name=="Fractured basalt" && c.enabled) { c.enabled=false; rocks.Add(c); }
                    // The tallest rock under the hull.
                    float tall=0;
                    int under=0, country=0;
                    for(int a=-7;a<=7;a++)
                    for(int b=-12;b<=12;b++)
                    {
                        var from=new Vector3(a,-1,b);
                        if(!Physics.Raycast(game.damage.transform.TransformPoint(from),Vector3.down,out var hit,30) || hit.collider.name!="Fractured basalt") continue;
                        under++;
                        if(GroundBed.OreTag(hit).y<3.5f) country++;
                        var p=game.Rotation*hit.point;
                        OceanWorld.TryFloor(x+p.x,z+p.z,out float floor);
                        tall=Mathf.Max(tall,p.y+game.Local.Position.y-floor);
                    }
                    float worst=0;
                    int frames=0;
                    for(;frames<900 && (game.Hovering || game.Local.Active);frames++)
                    {
                        if(frames==5) Press(Key.C);
                        if(!game.Hovering) Press();
                        worst=Mathf.Max(worst,Vector3.Angle(game.Rotation*Vector3.up,up));
                        yield return Frames(1);
                    }
                    Press();
                    Log($"ore landing {OceanWorld.Name(world)} {ore} {kind}: ground {Vector3.Angle(up,Vector3.up):F0} degrees, {under} square metres of rock below, {country} of them not ore, tallest {tall:F1} m, down after {frames} frames, off the ground by {Vector3.Angle(game.Rotation*Vector3.up,up):F0} degrees, {worst:F0} at worst, height {game.Local.Position.y-deck:F1} m, active {game.Local.Active}, legs {game.damage.LegsIntact}, hull {game.damage.Integrity:F0}%");
                    if(kind=="clearing" && Vector3.Angle(game.Rotation*Vector3.up,up)>6) Debug.LogError("A ship does not stand straight in a clearing");
                    float lean=Vector3.Angle(game.Rotation*Vector3.up,up);
                    if(kind!="bare" && (many ? lean>20 : spots.IndexOf((x,z,kind)) is 0 or 5))
                    {
                        Vector3 Up(float a,float b,float c) => Quaternion.Inverse(game.Rotation)*new Vector3(a,b,c);
                        yield return OreStill($"landing-{OceanWorld.Name(world).ToLowerInvariant()}-{ore.ToLowerInvariant()}-{kind}{(many?spots.IndexOf((x,z,kind)).ToString():"")}",Up(26,14,-24),Up(0,0,0),56);
                    }
                    foreach(var c in rocks) if(c) c.enabled=true;
                }
            }
        }

        // On older terrain only the close display mesh has the quarter tag.
        // Identify loose stones by their block on the collision mesh.
        static Vector3 LooseStone(Vector3 heart,Vector3 light,Matter mineral,Vector3 offset)
        {
            bool Loose(Vector3 from,out RaycastHit hit) =>
                Physics.Raycast(from,Vector3.down,out hit,24,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                GroundBed.Stone(hit.collider) && game.weather.Islands.Block(hit,out var rock) &&
                rock.ore==mineral && !rock.rooted && !rock.Gone;
            float best=float.NegativeInfinity;
            Vector3 target=default;
            for(int i=0;i<24000;i++)
            {
                float a=i*2.39996f, r=.105f*Mathf.Sqrt(i);
                var from=heart+Vector3.up*12+new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r);
                if(!Loose(from,out var hit)) continue;
                var aim=hit.point;
                if(mineral==Matter.Iron && game.weather.Islands.Block(hit,out var piece))
                    aim=hit.transform.TransformPoint(piece.centre)+Vector3.up*(.18f*piece.size);
                if(Physics.Linecast(hit.point+Vector3.up*.015f,aim+offset)) continue;
                float score=Vector3.Dot(hit.normal,Vector3.up+light*.55f);
                for(int j=0;j<8;j++)
                    if(Loose(from+Quaternion.Euler(0,j*45,0)*Vector3.right*.14f,out _)) score++;
                if(score<=best) continue;
                best=score;
                target=aim;
            }
            if(float.IsNegativeInfinity(best)) throw new InvalidOperationException($"No loose {mineral} in view");
            return target;
        }

        // The block nearest the heart of the outcrop, or the ground itself.
        static Vector3 Nearest(Vector3 heart,Vector3 light,float back,out Vector3 normal,Matter wanted=Matter.Air)
        {
            var best=Ground(heart);
            normal=Vector3.up;
            float nearest=float.MaxValue;
            // Look for a sunlit face from the sunny side, at every height.
            var toward=(light+Vector3.up*.6f).normalized;
            for(int i=0;i<2600;i++)
            {
                float a=i*2.39996f, r=(back>4?.42f:.17f)*Mathf.Sqrt(i);
                var from=heart+new Vector3(Mathf.Cos(a)*r,.6f,Mathf.Sin(a)*r)+toward*5;
                if(!Physics.Raycast(from,-toward,out var hit,9) || hit.collider.name!="Fractured basalt" || GroundBed.OreTag(hit).y<3.5f) continue;
                if(wanted!=Matter.Air && Mathf.RoundToInt(GroundBed.OreTag(hit).y)!=(int)wanted) continue;
                float score=r-2*Vector3.Dot(hit.normal,toward)-1.5f*Mathf.Min(1,hit.point.y-Ground(hit.point+Vector3.up*.01f-toward*.0f).y+.5f);
                if(score>=nearest) continue;
                nearest=score;
                best=hit.point;
                normal=hit.normal;
            }
            return best;
        }

        static IEnumerator OreStill(string label,Vector3 eye,Vector3 target,float fov)
        {
            game.enabled=false;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=fov;
            yield return Frames(40);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Frames(30);
            Save("ore-"+label);
            Debug.Log($"LOOK ore-{label} saved");
            if(Only.Contains("ore-cost") && (label.EndsWith("-eye") || label.EndsWith("-air")))
            {
                // The same picture without the field, without the weathered faces and
                // without any rocks, for the price of each. Other work comes and goes on
                // a shared machine, so take turns and keep the calm frames.
                var spent=new System.Collections.Generic.List<double>[4];
                for(int i=0;i<4;i++) spent[i]=new System.Collections.Generic.List<double>();
                int corners=0;
                for(int pass=0;pass<32;pass++)
                {
                    game.enabled=true;
                    yield return Frames(3);
                    game.enabled=false;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    int less=pass%4;
                    if(less==1) { Shader.SetGlobalInteger("_LodeCount",0); Shader.SetGlobalInteger("_LodeMains",0); Shader.SetGlobalFloat("_BlackSand",0); }
                    var hidden=new System.Collections.Generic.List<MeshRenderer>();
                    corners=0;
                    foreach(var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    {
                        if(!r.enabled || r.name is not ("Weathered faces" or "Fractured basalt")) continue;
                        if(r.name=="Weathered faces") corners+=r.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                        if(less==3 || less==2 && r.name=="Weathered faces") { r.enabled=false; hidden.Add(r); }
                    }
                    yield return Frames(6);
                    var timing=new FrameTiming[1];
                    for(int i=0;i<50;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) spent[less].Add(timing[0].gpuFrameTime);
                    }
                    foreach(var r in hidden) r.enabled=true;
                }
                string Calm(System.Collections.Generic.List<double> s) { s.Sort(); return s.Count<60?"none":FormattableString.Invariant($"{s[s.Count/50]:F2} / {s[s.Count/4]:F2} / {s[s.Count/2]:F2}"); }
                Log($"ore gpu {label}, least / quarter / middle: all {Calm(spent[0])}, without the field {Calm(spent[1])}, without {corners} corners of weathered faces {Calm(spent[2])}, without rocks {Calm(spent[3])} ms");
                game.enabled=true;
                yield return Frames(3);
            }
            game.enabled=true;
        }
    }
}
