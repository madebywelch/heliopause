using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;
using Key=UnityEngine.InputSystem.Key;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Things put by hand on the lit shelf at the head of Swift's bunk, and one taken back.
        [LookView("bunk-shelf")]
        static IEnumerator BunkShelf(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
            yield return Home();
            game.LoadPiles(null);
            var store=game.Pack.Store;
            store.Clear();
            var shelf=DroppedPile.Shelf(game.Hull);
            Expect(shelf.Length==4,$"{shelf.Length} places on the shelf");
            if(!game.systems.IsOn("Cabin")) game.systems.Toggle("Cabin");

            void Aim(Vector3 at)
            {
                var feet=new Vector3(-.42f,.06f,-1.78f);
                Stand(feet,0,0);
                var way=at-game.eyes.transform.position;
                Stand(feet,Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg,-Mathf.Asin(way.normalized.y)*Mathf.Rad2Deg);
            }

            var things=new[]{Tool.Canister,Tool.Lamp,Tool.Grip,Tool.Detector};
            for(int i=0;i<things.Length;i++)
            {
                Aim(shelf[i]+Vector3.up*.12f);
                store.Slots[0]=ItemStack.Of(things[i]);
                store.Revision++;
                game.Pack.Use(game,0);
                yield return Frames(40);
                Debug.Log($"SHELF {things[i]} prompt {game.Prompt}");
                Press(Key.E);
                yield return Frames(2);
                Press();
                yield return Frames(10);
                var piles=game.SavePiles();
                Expect(piles.Length==i+1 && piles[^1].Shelved && piles[^1].Local==shelf[i] && store.Slots[0].Empty,
                    $"{things[i]} stands at place {i}, {piles.Length} piles");
            }
            store.Slots[0]=ItemStack.Of(Tool.Kit,2);
            store.Revision++;
            Expect(!game.Pack.GroundDrop(0,2,out string full) && store.Slots[0].Count==2,"a full shelf takes no fifth thing: "+full);
            store.Clear();
            // Out of the picture, behind the camera.
            Stand(new Vector3(-.10f,.06f,-3.45f),0,0);
            yield return Frames(20);
            Vector3 At(float x,float y,float z) => game.Model.transform.TransformPoint(new(x,y,z));
            yield return Photograph("bunk-shelf",At(-.30f,1.52f,-2.75f),At(-1.02f,1.40f,-1.16f),62);
            yield return Photograph("bunk-shelf-near",At(-.72f,1.56f,-1.95f),At(-1.10f,1.62f,-1.16f),58);
            game.enabled=true;
            BinarySystem.Reset(BinarySystem.Time+SolarSystem.Period*.35);
            yield return Frames(90);
            yield return Photograph("bunk-shelf-night",At(-.30f,1.52f,-2.75f),At(-1.02f,1.40f,-1.16f),62);
            game.enabled=true;

            // The eyes are still where the camera stood until the game has run.
            Stand(new Vector3(-.42f,.06f,-1.78f),0,0);
            yield return Frames(20);
            Aim(shelf[2]+Vector3.up*.10f);
            yield return Frames(20);
            Debug.Log($"SHELF take prompt {game.Prompt}");
            Press(Key.E);
            yield return Frames(2);
            Press();
            yield return Frames(5);
            Expect(store.Holds(Tool.Grip)==1 && game.SavePiles().Length==3,"the multi-tool is back in the pack");
        }

        [LookView("crate-refusal")]
        static IEnumerator CrateRefusal(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=game.Settings.hud=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Pack.Reset();
            game.LoadPiles(null);
            var store=game.Pack.Store;
            store.Clear();
            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*2,yaw);
            yield return Frames(55);
            store.Slots[0]=ItemStack.Of(Tool.Kit);
            store.Revision++;
            if(!game.Pack.GroundDrop(0,1,out string reason)) throw new InvalidOperationException(reason);
            Array.Fill(store.Slots,ItemStack.Of(Tool.Steel));
            store.Revision++;
            game.Pack.Recount();
            Face(yaw,58);
            yield return Frames(40);
            // Keep the real dropped crate targeted even if the slope shifts the reticle.
            Set(game,"aimedPile",Part<IList>(game,"piles")[0]);
            Call(game,"TakePile");
            yield return Frames(5);
            Expect(game.Answer==Expedition.CrateRefusal && game.SavePiles()[0].Count==1,"full pack leaves the crate");
            Save("crate-refusal");
        }

        [LookView("ground-goods")]
        static IEnumerator GroundGoods(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            game.Pack.Reset();
            game.Pack.Store.Clear();
            var day=WorldClimate.DayAt(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time);
            BinarySystem.Reset(BinarySystem.Time+day.Sunset-day.Length*.015);
            yield return Frames(60);
            var (flat,yaw)=ClawLight();
            var forward=flat*Vector3.forward;
            var right=flat*Vector3.right;
            var centre=Ground(spot-forward);
            var goods=new List<ItemStack>();
            foreach(var kind in HomeRecipe.Choices) goods.Add(ItemStack.Case(kind));
            foreach(var row in Print.Table) if(row.Fitting!=HomeKind.None) goods.Add(ItemStack.Case(row.Fitting));
            Debug.Log($"GROUND {goods.Count} fittings");
            foreach(var t in new[]{Tool.Kit,Tool.Grip,Tool.Lamp,Tool.Canister,Tool.Box,Tool.Foam,Tool.Cartridge,Tool.OilPump})
                goods.Add(ItemStack.Of(t));
            for(int id=1;id<Stuff.Range;id++)
            {
                var t=(Tool)id;
                if(!Items.Known(t) || t is Tool.Fitting or Tool.Satellite || goods.Exists(s=>s.Item==t)) continue;
                goods.Add(ItemStack.Of(t,Items.Of(t).Limit>1?3:1));
            }
            goods.Add(ItemStack.Of(Tool.Kit,2));
            Debug.Log($"GROUND {goods.Count} samples");

            DroppedPile At(float x,float z,ItemStack stack)
            {
                var p=Ground(centre+right*x+forward*z);
                var up=Physics.Raycast(p+Vector3.up*.3f,Vector3.down,out var hit,.6f,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)?hit.normal:Vector3.up;
                return new DroppedPile { Spot=Perch.Capture(game,p,Quaternion.FromToRotation(Vector3.up,up)*flat),Stacks=new[]{stack} };
            }

            for(int start=0;start<goods.Count;start+=8)
            {
                var group=goods.GetRange(start,Math.Min(8,goods.Count-start));
                var samples=new DroppedPile[group.Count];
                for(int i=0;i<samples.Length;i++)
                    samples[i]=At((i%4-1.5f)*.49f,(i/4-.5f)*.5f,group[i]);
                game.LoadPiles(samples);
                Debug.Log($"GROUND {start/8+1} "+string.Join(", ",group.ConvertAll(s=>s.Item==Tool.Fitting?
                    HomeShape.Name(s.Fitting):Items.Of(s.Item).Name+" x"+s.Count)));
                foreach(int metres in new[]{1,5})
                {
                    Place(centre-forward*metres,yaw);
                    Face(yaw,metres==1?56:17);
                    yield return Frames(36);
                    Save($"grass-{start/8+1:D2}-{metres}m");
                }
            }

            // Same camera and frozen scene with and without the fifty piles.
            var fifty=new DroppedPile[50];
            for(int i=0;i<fifty.Length;i++) fifty[i]=At((i%10-4.5f)*.5f,(i/10-2)*.55f,goods[i]);
            game.LoadPiles(fifty);
            foreach(int metres in new[]{5,13})
            {
                Place(centre-forward*metres,yaw);
                Face(yaw,metres==5?17:7);
                yield return Frames(45);
                game.enabled=false;
                yield return Frames(8);
                Save($"grass-fifty-{metres}m");
                var pieces=new List<MeshRenderer>();
                long triangles=0;
                foreach(var filter in UnityEngine.Object.FindObjectsByType<MeshFilter>())
                {
                    var parent=filter.transform.parent;
                    if(!parent || !parent.name.StartsWith("Dropped ")) continue;
                    pieces.Add(filter.GetComponent<MeshRenderer>());
                    var mesh=filter.sharedMesh;
                    for(int i=0;i<mesh.subMeshCount;i++) triangles+=mesh.GetIndexCount(i)/3;
                }
                int draws=UnityStats.drawCalls;
                long total=UnityStats.triangles;
                foreach(var r in pieces) r.enabled=false;
                yield return Frames(8);
                Debug.Log($"GROUND fifty {metres}m {pieces.Count} renderers {triangles} mesh triangles, frame delta {draws-UnityStats.drawCalls} draws {total-UnityStats.triangles} triangles");
                foreach(var r in pieces) r.enabled=true;
                game.enabled=true;
            }
        }

        [LookView("loose-window")]
        static IEnumerator LooseWindow(Vector3 spot,Vector3 light)
        {
            float prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            game.Settings.music=0;
            Ajar(false,false);
            Aloft(300000,Vector3.zero,Quaternion.identity);
            Press();
            var damage=game.damage;
            damage.Service();
            game.Atmosphere.Reset(101.3f,100);
            Call(game,"SetStation",Expedition.Station.Helm);
            yield return Frames(30);
            Call(game,"SetStation",Expedition.Station.Walking);
            yield return Frames(18);
            // Start clear of the closed cabin door at z 1.13, between the seats.
            Board(new Vector3(0,.04f,1.65f),0,29);
            yield return Frames(15);
            var inward=new Vector3(0,-.9f,-.6f).normalized;
            if(!damage.skin.Plating.Glazed(new Vector3(.12f,1.8f,3.8f),inward,out var at))
                throw new InvalidOperationException("No windscreen to pierce");
            if(!Physics.Raycast(new Vector3(0,.45f,2.62f),Vector3.down,out var floor,.6f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("No deck between the seats");
            game.LoadPiles(new[]{new DroppedPile { Ship=ShipType.Swift.Id,Local=floor.point,
                Facing=Quaternion.identity,Stacks=new[]{ItemStack.Of(Tool.Kit,3)} }});
            yield return Frames(10);
            var item=GameObject.Find("Dropped "+Tool.Kit).GetComponentInChildren<MeshRenderer>();
            var start=item.bounds.center;
            float peak=start.y;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"loose-window.txt"));
            yield return Minute("loose-window",9,t=>
            {
                if(t==1)
                {
                    var hit=new HullDamage.StrikeRecord { Point=at,Normal=inward,Speed=45,
                        Slide=Vector3.right*140,Direct=true,Torn=true };
                    typeof(HullDamage).GetMethod("Strike",Instance).Invoke(damage,new object[]{hit,true,false});
                    Expect(damage.LeakCount==1,"one opening over the aisle");
                    Debug.Log($"LOOK loose window at {damage.StrongestLeak.Point:F2}");
                }
                var pos=item.bounds.center;
                peak=Mathf.Max(peak,pos.y);
                if(t%1==0) Debug.Log($"LOOK loose {t:F0}s item {pos:F2} deck {game.SavePiles()[0].Local:F2}");
                Grab(image);
                var frame=image.EncodeToJPG(88);
                film.Write(frame,0,frame.Length);
            });
            Time.captureDeltaTime=prior;
            UnityEngine.Object.Destroy(image);
            var saved=game.SavePiles();
            Debug.Log($"LOOK loose peak {peak:F2} final {item.bounds.center:F2}");
            Expect(saved.Length==1 && saved[0].Count==3 && saved[0].First.Item==Tool.Kit &&
                saved[0].Local.z>floor.point.z+.05f && peak>start.y+.1f &&
                Mathf.Abs(item.bounds.min.y-saved[0].Local.y)<.02f,"three crates rise and land closer to the window");
        }

        [LookView("dropped-items")]
        static IEnumerator DroppedItems(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Pack.Reset();
            game.LoadPiles(null);
            var store=game.Pack.Store;
            store.Clear();

            IEnumerator Show(string label,ItemStack stack,float yaw)
            {
                yield return Frames(55);
                store.Slots[0]=stack;
                store.Revision++;
                if(!game.Pack.GroundDrop(0,stack.Count,out string reason))
                    throw new InvalidOperationException($"Drop at {label} {game.transform.position} failed: {reason}");
                var pile=game.SavePiles()[^1];
                Debug.Log($"DROP {label} ship {pile.Ship} home {pile.Home} at {pile.Local}");
                Face(yaw,58);
                yield return Frames(40);
                Debug.Log($"DROP {label} prompt {game.Prompt}");
                Save("drop-"+label);
            }

            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*2,yaw);
            yield return Show("grass",ItemStack.Of(Tool.Kit,3),yaw);
            var site=HomeViews.FirstNightShelter(game);
            game.Home.Locate(site,out var origin,out var axes);
            Stand(origin+axes*new Vector3(0,.07f,-.66f),axes.eulerAngles.y,0);
            yield return Show("shelter",ItemStack.Of(Tool.Canister),axes.eulerAngles.y);
            Stand(new Vector3(-.48f,.06f,0),90,0);
            yield return Show("swift",ItemStack.Of(Tool.Grip),90);
            var before=game.SavePiles();
            Expect(before[1].Home==site.Id && before[2].Ship==ShipType.Swift.Id,"floor ownership");

            game.Home.Settle();
            typeof(Expedition).GetMethod("Lift",Instance).Invoke(game,new object[]{true,false});
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+20,Vector3.down);
            yield return Frames(12);
            var record=Journey.Portrait(game);
            var sitePort=LandingSite.Current;
            record.Port=new Mooring { World=sitePort.World, East=sitePort.East, North=sitePort.North, Deck=sitePort.Deck, Pose=sitePort.Pose };
            var folder=Path.Combine(Folder,"flight");
            if(!new JourneyStore(folder).Write(record)) throw new InvalidOperationException("Drop checkpoint failed");
            game.LoadPiles(null);
            var read=new JourneyStore(folder).Latest;
            if(read==null || !game.Manifest.RestoreSaved(read)) throw new InvalidOperationException("Drop reload failed");
            game.RestoreJourney(read,read.Now);
            var after=game.SavePiles();
            if(after.Length!=3) throw new InvalidOperationException($"Restored {after.Length} piles instead of 3");
            var a=before[0].Spot;
            var b=after[0].Spot;
            // JsonUtility moved East by one double step (1.82e-12 m) at 15 km.
            const double jsonMetres=2e-12;
            Expect(b.World==a.World && Math.Abs(b.East-a.East)<=jsonMetres && Math.Abs(b.North-a.North)<=jsonMetres &&
                b.Level==a.Level && b.Pose==a.Pose && after[0].Count==3,
                $"grass count {after[0].Count} east {b.East-a.East:R} north {b.North-a.North:R} level {b.Level-a.Level:R} turn {Quaternion.Angle(a.Pose,b.Pose)}");
            Expect(after[1].Home==site.Id && after[1].Local==before[1].Local,
                $"shelter {after[1].Home} offset {after[1].Local-before[1].Local:F6}");
            Expect(after[2].Ship==ShipType.Swift.Id && after[2].Local==before[2].Local,
                $"ship {after[2].Ship} offset {after[2].Local-before[2].Local:F6}");
            Expect(game.Hovering,$"restored flight {read.Now.Lies} at {game.Altitude}");
            SitMinute(Expedition.Station.Walking);
            Stand(new Vector3(-.48f,.06f,0),90,58);
            yield return Frames(20);
            Press(Key.E);
            yield return Frames(2);
            Press();
            yield return Frames(5);
            Expect(store.Holds(Tool.Grip)==1 && game.SavePiles().Length==2,"take the same claw after Continue");
            Debug.Log($"DROP restored schema {read.Version}, after E {game.SavePiles().Length} piles, {store.Holds(Tool.Grip)} claws");
        }
    }
}
