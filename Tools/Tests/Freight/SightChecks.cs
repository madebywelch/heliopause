using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Instruments behind glass. What the scanner may read is compared with the
    // drawn ship itself, triangle by triangle, on both hulls.
    public static partial class FreightChecks
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly (string name,Vector3 eye)[] Posts={
            ("galley",new(-2,1.62f,2)),("aisle",new(0,1.62f,4.4f)),("bridge",new(0,1.62f,7.5f)),("helm",new(.91f,1.35f,8.92f)),
            ("lounge aft",new(2.674f,1.27f,2.87f)),("lounge fore",new(2.674f,1.27f,3.67f)),("berth",new(-1.28f,1.62f,6.8f))
        };

        // The first drawn thing in the way, trying every triangle of the ship.
        static KestrelModel.Part Drawn(Ray ray,Dictionary<KestrelModel.Part,(Vector3[],int[])> cache,out bool glass,out float nearest)
        {
            KestrelModel.Part first=null;
            glass=false;
            nearest=40;
            foreach(var part in game.Model.Parts)
            {
                bool pane=part.Material is "K / silica laminate" or "Kestrel  /  Low iron privacy screen";
                if(pane && part.Material!="K / silica laminate" || !part.Renderer.gameObject.activeInHierarchy) continue;
                var local=new Ray(part.Transform.InverseTransformPoint(ray.origin),part.Transform.InverseTransformDirection(ray.direction));
                var box=part.Bounds;
                box.Expand(.01f);
                if(!box.IntersectRay(local)) continue;
                if(!cache.TryGetValue(part,out var shape)) cache[part]=shape=(part.Mesh.vertices,part.Mesh.triangles);
                var (points,corners)=shape;
                for(int i=0;i<corners.Length;i+=3)
                {
                    var a=points[corners[i]];
                    var ab=points[corners[i+1]]-a;
                    var ac=points[corners[i+2]]-a;
                    var h=Vector3.Cross(local.direction,ac);
                    float det=Vector3.Dot(ab,h);
                    if(Mathf.Abs(det)<1e-12f) continue;
                    var from=local.origin-a;
                    float u=Vector3.Dot(from,h)/det;
                    if(u<0 || u>1) continue;
                    var q=Vector3.Cross(from,ab);
                    float v=Vector3.Dot(local.direction,q)/det,t=Vector3.Dot(ac,q)/det;
                    if(v<0 || u+v>1 || t<=0 || t>=40) continue;
                    if(pane) glass=true;
                    else if(t<nearest) (nearest,first)=(t,part);
                }
            }
            return first;
        }

        static HandheldScanner Scan(Ray ray,float steady=1,float view=28)
        {
            var scanner=new HandheldScanner();
            typeof(HandheldScanner).GetProperty("Steadiness").SetValue(scanner,steady);
            float normal=game.eyes.fieldOfView;
            game.eyes.fieldOfView=view;
            typeof(HandheldScanner).GetMethod("Identify",Hidden).Invoke(scanner,new object[]{game,ray,true});
            game.eyes.fieldOfView=normal;
            return scanner;
        }

        // The landing site may have no herd. Borrow the first slot for the
        // synchronous scans and restore it before the next simulation step.
        sealed class Decoy : IDisposable
        {
            readonly Array herd=(Array)typeof(FaunaField).GetField("animals",Hidden).GetValue(game.Fauna);
            readonly PropertyInfo count=typeof(FaunaField).GetProperty(nameof(FaunaField.Count));
            readonly int size=game.Fauna.Count;
            readonly FieldInfo pose;
            readonly object before;
            internal Decoy()
            {
                pose=herd.GetType().GetElementType().GetField("pose",Hidden);
                before=herd.GetValue(0);
                count.SetValue(game.Fauna,0);
            }
            internal void Stand(Ray ray,float distance,int species=0,float scale=1)
            {
                var build=typeof(FaunaModels).GetMethod("Build",Hidden).Invoke(null,new object[]{species});
                var chest=(Vector3)build.GetType().GetField("Chest").GetValue(build);
                var animal=new FaunaContact{Species=species,Scale=scale,Normal=Vector3.up};
                animal.Forward=Vector3.Cross(Vector3.up,ray.direction).normalized;
                var turn=Quaternion.LookRotation(animal.Forward,animal.Normal);
                animal.Position=ray.GetPoint(distance)-turn*chest*scale;
                var slot=herd.GetValue(0);
                pose.SetValue(slot,animal);
                herd.SetValue(slot,0);
                count.SetValue(game.Fauna,1);
            }
            public void Dispose()
            {
                herd.SetValue(before,0);
                count.SetValue(game.Fauna,size);
            }
        }

        static readonly Ray HatchView=new(new Vector3(1.5f,1.47f,KestrelWalk.Entrance),new Vector3(1.18f,.08f,.08f).normalized);

        static void CheckGlass()
        {
            var cache=new Dictionary<KestrelModel.Part,(Vector3[],int[])>();
            var random=new System.Random(31);
            // Uprights from the bow aft on each side. They part six windows.
            var uprights=new List<KestrelModel.Part>[]{new(),new()};
            foreach(var part in game.Model.Parts)
                if(part.Name.StartsWith("Glazing spline",StringComparison.Ordinal)) uprights[part.Bounds.center.x<0?0:1].Add(part);
            foreach(var side in uprights) side.Sort((a,b)=>b.Bounds.center.z.CompareTo(a.Bounds.center.z));
            var views=new List<Ray>[2,6];
            int seen=0,refused=0,hidden=0,through=0;
            var worst=new Dictionary<string,int>();
            var clock=new System.Diagnostics.Stopwatch();
            game.Lookout.Look(new Ray(Posts[0].eye,Vector3.left),40);
            foreach(var (name,eye) in Posts)
                for(int i=0;i<320;i++)
                {
                    float turn=(float)random.NextDouble()*2*Mathf.PI,rise=(float)random.NextDouble()*.6f-.35f;
                    var ray=new Ray(eye,new Vector3(Mathf.Sin(turn),rise,Mathf.Cos(turn)).normalized);
                    var part=Drawn(ray,cache,out bool glass,out _);
                    if(!glass) continue;
                    clock.Start();
                    var sight=game.Lookout.Look(ray,40);
                    clock.Stop();
                    bool blocked=sight.Obstacle==Lookout.Obstacle.Ship;
                    if(part==null)
                    {
                        seen++;
                        if(blocked) refused++;
                        float reach=(ray.direction.x<0?-3.6f:3.6f)-eye.x;
                        var pane=ray.GetPoint(Mathf.Min(Mathf.Abs(reach/ray.direction.x),ray.direction.z>0?(13-eye.z)/ray.direction.z:99));
                        int side=pane.x<0?0:1,bay=0;
                        while(bay<5 && pane.z<uprights[side][bay].Bounds.center.z) bay++;
                        if(!blocked && ray.direction.y>.015f) (views[side,bay]??=new()).Add(ray);
                    }
                    else
                    {
                        hidden++;
                        if(blocked) continue;
                        through++;
                        worst[part.Name]=worst.GetValueOrDefault(part.Name)+1;
                    }
                }
            double cost=clock.Elapsed.TotalMilliseconds/(seen+hidden);
            string leaks=string.Join(", ",System.Linq.Enumerable.Select(worst,w=>w.Key+" "+w.Value));
            Require(seen>400 && refused<=seen/200,$"{seen} open lines through the glass, {refused} refused, {cost:F3} ms each");
            Require(hidden>100 && through<=(seen+hidden)/50,$"{hidden} lines behind glass meet frames and fittings, {through} read past them ({leaks})");

            using var decoy=new Decoy();
            // No hill, and no crown of a tree either.
            static bool Empty(Ray ray) => game.Lookout.Look(ray,240).Clear && Scan(ray).State==HandheldScanner.Verdict.None;
            for(int side=0;side<2;side++)
            for(int bay=0;bay<6;bay++)
            {
                string window=(side==0?"port":"starboard")+" window "+(bay+1);
                var ray=views[side,bay]?.Find(Empty)??default;
                Require(ray.direction!=Vector3.zero,window+" has an open view");
                decoy.Stand(ray,90);
                var scan=Scan(ray);
                Require(scan.State==HandheldScanner.Verdict.Read && scan.Name=="REEDHART" && Mathf.Abs(scan.Distance-90)<1,
                    $"{window} reads {scan.Name} at {scan.Distance:F1} m, {scan.State}");
            }
            for(int side=0;side<2;side++)
                foreach(var upright in uprights[side])
                {
                    var points=upright.Mesh.vertices;
                    var middle=upright.Bounds.center;
                    var target=points[0];
                    foreach(var p in points) if(Mathf.Abs(p.y-1.3f)<Mathf.Abs(target.y-1.3f)) target=p;
                    // Aim at the metal's own middle, not at an edge of it.
                    var centre=Vector3.zero;
                    int near=0;
                    foreach(var p in points) if(Mathf.Abs(p.y-target.y)<.06f) { centre+=p; near++; }
                    centre/=near;
                    var eye=new Vector3(middle.x*.45f,1.55f,Mathf.Clamp(middle.z-.4f,1.5f,10.8f));
                    var ray=new Ray(eye,(centre-eye).normalized);
                    decoy.Stand(ray,40);
                    var part=Drawn(ray,cache,out _,out float distance);
                    var scan=Scan(ray);
                    Require(part!=null && scan.State==HandheldScanner.Verdict.Blocked && scan.Name==null && scan.Away<=distance+.05f &&
                        scan.Notice=="BLOCKED" && scan.Reason=="Hull in the way",
                        $"{(side==0?"port":"starboard")} upright at {middle.z:F1} m blocks at {scan.Away:F2} m, {scan.State}");
                }

            var open=views[0,3].Find(Empty);
            // The shut side door is visible through the pressure door's pane.
            var cover=Drawn(HatchView,cache,out _,out _);
            Require(cover!=null && cover.Parent=="Side door",
                $"the closed hatch looks onto the side door, saw {cover?.Name}");
            decoy.Stand(HatchView,60);
            Require(Scan(HatchView).State==HandheldScanner.Verdict.Blocked,"the side door blocks scanning through the pane");
            var solid=new Ray(HatchView.origin,new Vector3(1.18f,-.55f,0).normalized);
            decoy.Stand(solid,6);
            Require(Scan(solid).State==HandheldScanner.Verdict.Blocked,"the door below its glass blocks");
            // Panes in the engine room doors, and the metal between them.
            foreach(float x in new[]{-.4f,.4f,0})
            {
                var aft=game.Lookout.Look(new Ray(new(x,1.6f,-4.4f),Vector3.back),30);
                Require(x==0?aft.Distance<1.3f:aft.Distance>1.3f,$"engine room door at {x:F1} m stops the view at {aft.Distance:F2} m");
            }
            CheckReach(views[0,3].Find(ray=>Empty(ray) && game.Lookout.Look(ray,300).Clear),decoy);
            CheckCracks(open,decoy);
            // Everything else in the cabin is still in the way.
            foreach(var (what,from,to) in new (string,Vector3,Vector3)[]{
                ("galley cabinet",new(-1.6f,1.2f,2.4f),new(-3.1f,.4f,2.4f)),("cold store",new(-1.5f,1.6f,1.4f),new(-2.4f,1.2f,-.6f)),
                ("aft arch",new(1.8f,1.6f,1),new(2.2f,1.4f,-1.5f)),("deck",new(0,1.6f,4),new(-1,0,4.5f)),("helm console",new(0,1.6f,8.2f),new(.1f,.5f,9.8f))})
            {
                var ray=new Ray(from,(to-from).normalized);
                decoy.Stand(ray,30);
                var scan=Scan(ray);
                Require(scan.State==HandheldScanner.Verdict.Blocked && scan.Name==null,$"{what} blocks at {scan.Away:F2} m");
            }
        }

        static void CheckSwiftGlass()
        {
            using var decoy=new Decoy();
            var eye=game.eyes.transform.position;
            var floor=new Ray(eye,new Vector3(.3f,-1,0).normalized);
            decoy.Stand(floor,20);
            Require(Scan(floor).State==HandheldScanner.Verdict.Blocked,"Swift deck blocks the scanner");
            // Find a clear line through the windscreen above the terrain.
            for(int pitch=5;pitch<=35;pitch+=5)
            for(int yaw=-25;yaw<=25;yaw+=5)
            {
                var ray=new Ray(eye,Quaternion.Euler(-pitch,yaw,0)*Vector3.forward);
                if(!game.Lookout.Look(ray,300).Clear || Scan(ray).State!=HandheldScanner.Verdict.None) continue;
                CheckReach(ray,decoy);
                return;
            }
            Require(false,"a clear view through Swift's windscreen");
        }

        static void CheckOpenHatch()
        {
            using var decoy=new Decoy();
            var ray=HatchView;
            Require(Drawn(ray,new(),out _,out _)==null,"the open hatch clears the view");
            decoy.Stand(ray,60);
            var scan=Scan(ray);
            Require(scan.Name=="REEDHART",$"the open hatch reads {scan.Name} at {scan.Distance:F1} m, {scan.State}");
        }

        static void CheckReach(Ray ray,Decoy decoy)
        {
            float Limit(int species,float scale)
            {
                decoy.Stand(ray,60,species,scale);
                return Scan(ray).Limit;
            }
            float goat=Limit(0,1),calf=Limit(0,.55f);
            Require(goat is >150 and <210 && calf>=64 && calf<.7f*goat && Limit(3,1.2f)>goat,
                $"a steady lens reads a grown Reedhart to {goat:F0} m, a calf to {calf:F0} m and a Frostback to {Limit(3,1.2f):F0} m");
            string log="";
            foreach(var (distance,steady,view,state,detail) in new (float,float,float,HandheldScanner.Verdict,int)[]{
                (60,0,64,HandheldScanner.Verdict.Read,2),(90,0,64,HandheldScanner.Verdict.Steady,2),(80,0,28,HandheldScanner.Verdict.Read,2),
                (120,0,28,HandheldScanner.Verdict.Steady,2),(120,1,28,HandheldScanner.Verdict.Read,1),(goat-6,1,28,HandheldScanner.Verdict.Read,0),
                (goat+12,1,28,HandheldScanner.Verdict.TooFar,2),(270,1,28,HandheldScanner.Verdict.TooFar,2)})
            {
                decoy.Stand(ray,distance);
                var scan=Scan(ray,steady,view);
                Require(scan.State==state && (state!=HandheldScanner.Verdict.Read || scan.Detailed==detail && scan.Name=="REEDHART") &&
                    (state==HandheldScanner.Verdict.Read)==(scan.Name!=null) && Mathf.Abs(scan.Away-distance)<1.2f,
                    $"at {distance:F0} m, steady {steady:F0}, view {view:F0} the scanner says {scan.Notice??scan.Name}, detail {scan.Detailed}");
                if(state==HandheldScanner.Verdict.TooFar) log=scan.Notice+" / "+scan.Reason;
                if(state==HandheldScanner.Verdict.Steady) Require(scan.Notice=="HOLD STEADY","it asks for a steady hand");
            }
            Require(log==$"TOO FAR / Reads within {goat:0} m","the far notice reads "+log);
            decoy.Stand(ray,20);
            Require(!(Scan(new Ray(ray.origin,Quaternion.Euler(0,12,0)*ray.direction)).Name=="REEDHART"),"a miss of twelve degrees reads no animal");
        }

        static void CheckCracks(Ray ray,Decoy decoy)
        {
            var pane=typeof(HullDamage).GetField("forward",Hidden).GetValue(game.damage);
            var trace=pane.GetType().GetMethod("Trace");
            var outside=new object[]{ray.GetPoint(12),-ray.direction,12f,null};
            var zone=(HullDamage.Pane)trace.Invoke(pane,outside);
            Require(zone!=HullDamage.Pane.None,"the port glass is on the line");
            float before=game.damage.PaneClarity((Vector3)outside[3]);
            pane.GetType().GetMethod("Fracture").Invoke(pane,new[]{zone,outside[3],1f,false,null});
            float after=game.damage.PaneClarity((Vector3)outside[3]);
            decoy.Stand(ray,95);
            var scan=Scan(ray);
            pane.GetType().GetMethod("Repair").Invoke(pane,null);
            Require(after<.75f*before && after>=.5f*before && scan.State==HandheldScanner.Verdict.Read && scan.Certainty<.75f &&
                game.damage.PaneClarity((Vector3)outside[3])==before,
                $"cracked glass costs some certainty, {before:P0} to {after:P0}, and still reads at {scan.Certainty:P0}");
        }

        static void Hold(bool aim,float wheel=0)
        {
            InputSystem.QueueStateEvent(mouse,aim?new MouseState{scroll=Vector2.up*wheel}.WithButton(MouseButton.Right):new MouseState());
            InputSystem.Update();
        }

        static void CheckTree()
        {
            var flora=game.weather.GetComponent<FloraField>();
            flora.Refresh(true);
            Physics.SyncTransforms();
            foreach(var tree in UnityEngine.Object.FindObjectsByType<FloraTrunk>())
            {
                var bark=tree.GetComponent<MeshCollider>();
                if(!bark.enabled) continue;
                var stem=tree.transform.position+tree.transform.up*.82f;
                var ray=new Ray(stem-tree.transform.forward*1.65f,tree.transform.forward);
                if(!bark.Raycast(ray,out var hit,3)) continue;
                var scan=Scan(ray);
                // A frond or another plant can be in front of the stem.
                if(scan.Distance<hit.distance-.35f) continue;
                var family=flora.Lineage(tree);
                Require(scan.Name==family.SpeciesName && scan.Detail==family.Name &&
                    scan.Plant is FloraEcology plant && plant.Role==FloraRole.Canopy && plant.Age is >=0 and <1 &&
                    scan.Remaining==1 && !scan.Animal.HasValue && !scan.MarineDepth.HasValue &&
                    Mathf.Abs(scan.Distance-hit.distance)<.35f,
                    $"trunk of {family.Name} reads {scan.Name}, {scan.Detail} at {scan.Distance:F2} m");
                return;
            }
            Require(false,"a mature tree has a clear view of its trunk");
        }

        static IEnumerator CheckDetector()
        {
            CheckTree();
            bool swift=game.Hull==ShipType.Swift;
            if(swift) yield return Aim(game.eyes.transform.position+new Vector3(5,1,0));
            else
            {
                yield return Walk(0,5.88f);
                yield return Aim(new Vector3(2.11f,1.43f,5.88f));
            }
            var pack=game.Pack;
            var scanner=pack.Scanner;
            bool Clear() => !scanner.Aiming && scanner.Name==null && scanner.Detail==null && scanner.Distance==0 &&
                !scanner.Plant.HasValue && scanner.Remaining==0 && !scanner.Animal.HasValue &&
                !scanner.MarineDepth.HasValue && !scanner.MarineJuvenile;
            bool powered=game.systems.IsOn("Instruments");
            if(powered) game.systems.Toggle("Instruments");
            try
            {
                yield return Tap(Key.Digit3);
                var eye=game.eyes.transform;
                var forward=game.Rotation*eye.forward;
                float heading=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
                Require(pack.ScannerEquipped && scanner.Operating && Clear() && !game.Fauna.Detector.Operating &&
                    Mathf.Abs(Mathf.DeltaAngle(heading,scanner.Heading))<.1f,
                    $"passive scanner on heading {scanner.Heading:F1} with ship instruments off");
                // Sweep once before the herd moves. A real landing can have no visible animals.
                using(var decoy=new Decoy())
                {
                    decoy.Stand(new Ray(eye.position,eye.forward),1.2f);
                    typeof(HandheldScanner).GetMethod("Tick",Hidden).Invoke(scanner,new object[]{game,LifeDetector.SweepSeconds});
                    Require(scanner.Focus>=0 && scanner.Focus<scanner.Count,"the portable sweep focuses a return");
                    float nearest=Mathf.Abs(Mathf.DeltaAngle(scanner[scanner.Focus].Bearing,0));
                    bool found=false;
                    for(int i=0;i<scanner.Count;i++)
                    {
                        var hit=scanner[i];
                        var offset=game.Rotation*(hit.Position-eye.position);
                        float bearing=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg-heading;
                        float range=new Vector2(offset.x,offset.z).magnitude;
                        Require(offset.magnitude<=HandheldScanner.Range+.01f && Mathf.Abs(range-hit.Range)<.03f &&
                            Mathf.Abs(Mathf.DeltaAngle(hit.Bearing,bearing))<.2f &&
                            Mathf.Abs(Mathf.DeltaAngle(0,bearing))+.2f>=nearest && !string.IsNullOrEmpty(hit.Activity),
                            $"portable fix for {hit.Name} at {hit.Range:F2} m and {hit.Bearing:F1} degrees");
                        if(!hit.Marine && hit.Id==game.Fauna[0].Id)
                            found=hit.Name==game.Fauna[0].Name && hit.Animal?.Predator==game.Fauna[0].Predator;
                    }
                    Require(found,"the sweep identifies the visible animal and its diet");
                }
                Hold(true);
                yield return new WaitForSeconds(.6f);
                if(swift)
                {
                    // Outside Swift there is no cultivated fern. Read a nearby animal
                    // and refresh the display before the next fauna update.
                    using var decoy=new Decoy();
                    decoy.Stand(new Ray(eye.position,eye.forward),3);
                    scanner.Tick(game,LifeDetector.SweepSeconds);
                    game.Tools.Tick(0);
                }
                var screen=game.Tools.Screen;
                var view=game.eyes.WorldToViewportPoint(screen.position);
                Require(scanner.Aiming && (swift ? scanner.Name=="REEDHART" && scanner.Animal.HasValue :
                    scanner.Name=="Atrium fern" && scanner.Detail=="Cultivated") &&
                    game.eyes.fieldOfView<29 && screen.gameObject.activeInHierarchy &&
                    view.x is >0 and <1 && view.y is >0 and <1 && view.z>game.eyes.nearClipPlane &&
                    screen.GetComponent<MeshFilter>().sharedMesh.vertexCount>50 && game.Tools.Reading==scanner.Name,
                    $"held detector at {view:F3} shows {game.Tools.Reading} for {scanner.Name}, view {game.eyes.fieldOfView:F1}");
                Hold(false);
                yield return new WaitForSeconds(.6f);
                Require(Clear() && game.eyes.fieldOfView>29,"releasing aim clears the specimen and zoom");
                yield return Tap(Key.Tab);
                yield return Tap(Key.Digit2);
                Require(pack.Equipped && !scanner.Operating && scanner.Count==0,"switching to the monocular clears the detector");
                yield return Tap(Key.Digit2);
            }
            finally { if(powered) game.systems.Toggle("Instruments"); }
        }

        static IEnumerator RaiseScanner()
        {
            var pack=game.Pack;
            var station=typeof(Expedition).GetMethod("SetStation",Hidden);
            yield return Tap(Key.Digit3);
            Require(pack.ScannerEquipped && game.Tools.Current==Inventory.Tool.Detector,"the scanner comes to hand in the cabin");
            foreach(var seat in new[]{Expedition.Station.Window,Expedition.Station.Helm})
            {
                station.Invoke(game,new object[]{seat});
                yield return null;
                yield return null;
                Require(game.Seat==seat && pack.Held==Inventory.Tool.None && !game.Tools.Visible,$"sitting down at the {seat} puts the scanner away");
                yield return Tap(Key.Digit3);
                // At the helm, holding inspect frees the head. The wheel zooms in.
                if(seat==Expedition.Station.Helm)
                    for(int i=0;i<2;i++) { Hold(true,3); yield return null; }
                Hold(true);
                for(int i=0;i<30;i++) yield return null;
                Require(pack.Scanner.Aiming && game.Tools.Current==Inventory.Tool.Detector && pack.Scanner.Steadiness==1 && game.eyes.fieldOfView<29,
                    $"the scanner reads from the {seat}, {pack.Scanner.State}");
                Hold(false);
                yield return Tap(Key.Digit2);
                Hold(true);
                for(int i=0;i<30;i++) yield return null;
                Require(pack.Scoped && game.eyes.fieldOfView<14,$"the monocular works from the {seat}");
                Hold(false);
                yield return Tap(Key.Digit2);
                Require(!game.Tools.Visible,"the same key puts it away");
                for(int i=0;i<30;i++) yield return null;
                station.Invoke(game,new object[]{Expedition.Station.Walking});
                for(int i=0;i<30;i++) yield return null;
                Require(game.Seat==Expedition.Station.Walking && !game.ChangingSeat,"back on foot");
                yield return Tap(Key.Digit3);
            }
            yield return Tap(Key.Digit3);
        }
    }
}
