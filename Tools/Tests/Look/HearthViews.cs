using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // The hearths of Lumen, their keepers and what the scanner says of them.
    public static partial class LookViews
    {
        [LookView("lumen-hearth")]
        static IEnumerator HearthStudy(Vector3 spot,Vector3 light) => HearthStudy(false);

        // A keeper with a load before, during and after Rime covers the sun.
        [LookView("lumen-eclipse")]
        static IEnumerator EclipseStudy(Vector3 spot,Vector3 light) => HearthStudy(false,false,true);

        [LookView("lumen-scan")]
        static IEnumerator KeeperScan(Vector3 spot,Vector3 light) => HearthStudy(true);

        [LookView("lumen-glints")]
        static IEnumerator GlintStudy(Vector3 spot,Vector3 light)
        {
            yield return HearthStudy(false,true);
            yield return LumenBank(false,true,true);
            yield return LumenBank(true,false,true);
        }

        static IEnumerator HearthStudy(bool scanner,bool glints=false,bool eclipse=false)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=2;
            Set("InOrbit",false);
            BinarySystem.Reset(eclipse?99533:0);
            if(!HearthRange.Find(eclipse?-883:1322,eclipse?9842:13980,out var site)) throw new InvalidOperationException("No colony on the bank");
            double e=0,n=0;
            var plants=game.weather.GetComponent<FloraField>();
            Vector3 Move(HearthRange next)
            {
                site=next;
                e=site.East;
                n=site.North;
                double shipE=e+22,shipN=n-30;
                float deck=OceanWorld.IntactHeight(shipE,shipN);
                deck=LandingSite.Survey(2,(int)shipE,(int)shipN,deck,out var land,out _)?
                    land.Deck:deck-LandingGear.Feet[0].y;
                game.Local.ManualEntry(shipE/OceanWorld.Radius,shipN/OceanWorld.Radius,deck,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                return Place(e,n,site.Height);
            }
            var first=site;
            var root=Move(site);
            IEnumerator Picture(string name,Vector3 eye,Vector3 aim,float fov,int settle=36)
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
                game.eyes.fieldOfView=fov;
                for(int i=0;i<settle || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    game.Fauna.Tick(1f/30);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                Save(name);
                var h=game.Fauna.Hearths;
                Debug.Log($"LOOK {name} at {e},{n} epoch {BinarySystem.Time:F1} hour {site.Hour(BinarySystem.Time):F2} sun {game.Sun.Direction.y:F2}, sites {h?.Active}, workers {h?.Count}, snow {game.weather.Snow?.Lying}");
            }

            yield return Picture(eclipse?"lumen-eclipse-before":"lumen-hearth",root+new Vector3(7,2.35f,-10),root+Vector3.up,51,145);
            var family=game.Fauna.Hearths;
            if(family==null || family.Count==0) throw new InvalidOperationException("No workers on the trails");
            if(eclipse)
            {
                BinarySystem.Reset(99600);
                yield return Picture("lumen-eclipse",root+new Vector3(7,2.35f,-10),root+Vector3.up,51);
                int held=-1;
                for(int i=0;i<family.Count;i++)
                {
                    Debug.Log($"LOOK shadow {family[i].Id} {family[i].Pose} offset {family[i].Position-root}");
                    if(family[i].Pose==KeeperPose.Hold) held=i;
                    else if(family[i].Pose!=KeeperPose.Sit) throw new InvalidOperationException($"{family[i].Pose} in totality");
                }
                if(held<0) throw new InvalidOperationException("Nobody holds a load in totality");
                var keeper=family[held];
                var beside=Vector3.Cross(Vector3.up,keeper.Forward).normalized;
                var close=keeper.Position+beside*.6f+keeper.Forward*.6f+Vector3.up*.18f;
                yield return Picture("lumen-eclipse-hold",close,keeper.Position,36,20);
                BinarySystem.Reset(101630);
                yield return Picture("lumen-eclipse-after",close,keeper.Position,36,20);
                bool back=false;
                for(int i=0;i<family.Count;i++) back|=family[i].Id==keeper.Id && family[i].Pose==KeeperPose.Carry;
                if(!back) throw new InvalidOperationException("The held load was not carried on");
                BinarySystem.Reset();
                game.enabled=true;
                yield break;
            }
            if(glints)
            {
                var lip=root+new HearthShell(site).Vent(0);
                yield return Picture("lumen-rim",lip+new Vector3(.12f,.29f,-.44f),lip+new Vector3(0,.08f,-.24f),39);
                family.Springs.CheckGlints(false,BinarySystem.Time);
                var day=WorldClimate.DayAt(2,e/OceanWorld.Radius,n/OceanWorld.Radius,site.Height,0);
                BinarySystem.Reset((222-site.Hour(0))*day.Length/308);
                yield return Picture("lumen-cap",lip+new Vector3(.05f,.21f,-.09f),lip+new Vector3(.06f,-.08f,.15f),25,82);
                family.Springs.CheckGlints(true,BinarySystem.Time);
                BinarySystem.Reset();
                game.enabled=true;
                yield break;
            }
            if(scanner)
            {
                var original=game.Book;
                try
                {
                    game.Book=ScannerBook();
                    yield return ScanHearth(family,root+new HearthShell(site).Vent(0));
                }
                finally { game.Book=original; }
                game.enabled=true;
                yield break;
            }
            if(OceanWorld.OverlapsRock(e,n,site.Radius+.38f)) throw new InvalidOperationException("Basalt through the hearth");
            int tread=0;
            for(int trail=0;trail<8;trail++)
                for(float d=0;d<site.Length(trail);d+=.5f)
                {
                    var p=site.Trail(trail,d);
                    if(OceanWorld.OverlapsRock(e+p.x,n+p.z,.18f)) throw new InvalidOperationException($"Buried trail {trail} at {d}");
                    if(family.Worn(e+p.x,n+p.z)) tread++;
                }
            if(tread<480) throw new InvalidOperationException($"Insufficient worn paths {tread}");
            Debug.Log($"LOOK mound and 8 routes clear of basalt, {tread} worn trail samples");
            yield return Picture("lumen-paths",root+new Vector3(6,32,-20),root+Vector3.up,68);
            for(int i=0;i<family.Count;i++) Debug.Log($"LOOK member {i} {family[i].Id} {family[i].Pose} offset {family[i].Position-root}");
            int chosen=0;
            for(int i=0;i<family.Count;i++) if(family[i].Pose==KeeperPose.Rake) { chosen=i; break; }
            var worker=family[chosen];
            var right=Vector3.Cross(Vector3.up,worker.Forward).normalized;
            if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
            yield return Picture("lumen-keeper",worker.Position+right*.85f+worker.Forward*.45f+Vector3.up*.18f,
                worker.Position,36,20);
            Physics.SyncTransforms();
            worker=family[chosen];
            var vent=root+new HearthShell(site).Vent(0);
            if(!family.Read(new Ray(vent+Vector3.up*2,Vector3.down),3,out int k,out _,out string detail) ||
                k>=0 || detail!="Warm air vent" || family.Warmth(vent)<.9f || family.Warmth(root+Vector3.right*7)>0)
                throw new InvalidOperationException($"Incorrect vent reading {detail} {family.Warmth(vent)}");
            if(game.Fauna.Count>0 || !family.Read(new Ray(worker.Position+Vector3.up*.5f,Vector3.down),.7f,
                out k,out _,out detail) || k!=chosen || detail!=worker.Activity)
                throw new InvalidOperationException($"Incorrect worker reading {k} {detail}");
            var detector=new LifeDetector { Enabled=true };
            detector.Sweep(game,game.Fauna,LifeDetector.SweepSeconds,0,worker.Position+Vector3.up*1.5f,true);
            int found=0;
            for(int i=0;i<detector.Count;i++)
            {
                var track=detector[i];
                if(track.Id==worker.Id && track.Name=="Hearthkeeper" && track.Activity==worker.Activity) found++;
            }
            if(found!=1) throw new InvalidOperationException($"Expected one Hearthkeeper fix, found {found}");
            detector.Reset();
            detector.Sweep(game,game.Fauna,LifeDetector.SweepSeconds,0,Vector3.zero,false);
            if(detector.Count<1) throw new InvalidOperationException("No visible cockpit contacts");
            for(int i=0;i<detector.Count;i++)
            {
                bool present=false;
                for(int j=0;j<family.Count;j++) if(detector[i].Id==family[j].Id) present=true;
                if(!present) throw new InvalidOperationException("Nonexistent cockpit contact");
            }
            Debug.Log($"LOOK vent warmth, containment, Keeper scan and identity pass for {worker.Id}, cockpit {detector.Count}");
            for(int i=0;i<family.Count;i++)
            {
                var rake=family[i];
                if(rake.Pose!=KeeperPose.Rake) continue;
                right=Vector3.Cross(Vector3.up,rake.Forward).normalized;
                if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
                var touch=rake.Position+rake.Forward*.17f-Vector3.up*.079f;
                yield return Picture("lumen-paws",touch+right*.32f+rake.Forward*.66f+Vector3.up*.23f,
                    touch+Vector3.up*.024f,36,5);
                break;
            }
            bool returned=false;
            for(int i=0;i<family.Count;i++) if(family[i].Pose==KeeperPose.Carry)
            {
                var carrier=family[i];
                right=Vector3.Cross(Vector3.up,carrier.Forward).normalized;
                if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
                yield return Picture("lumen-carry",carrier.Position+right*.77f+carrier.Forward*.82f+Vector3.up*.15f,
                    carrier.Position,36,5);
                returned=true;
                break;
            }
            if(!returned) throw new InvalidOperationException("No visible moss return");
            // Find a sunward worker on this same bank. Use its actual work
            // clock so the region, arms and combs all see the same light.
            uint facing=0;
            double epoch=0;
            float alignment=-2;
            for(int t=60;t<=1800 && alignment<.59f;t+=30)
            {
                BinarySystem.Reset(t);
                game.Fauna.Tick(1f/30,false);
                for(int j=0;j<family.Count;j++)
                {
                    var rake=family[j];
                    float sun=Vector3.Dot(rake.Forward,game.Sun.Direction);
                    if(rake.Pose!=KeeperPose.Rake || sun<=alignment) continue;
                    alignment=sun;
                    facing=rake.Id;
                    epoch=t;
                }
            }
            BinarySystem.Reset(epoch);
            game.Fauna.Tick(1f/30,false);
            bool combs=false;
            for(int j=0;j<family.Count;j++)
            {
                var raker=family[j];
                if(raker.Id!=facing || raker.Pose!=KeeperPose.Rake) continue;
                right=Vector3.Cross(Vector3.up,raker.Forward).normalized;
                if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
                var hands=raker.Position+raker.Forward*.13f-Vector3.up*.06f;
                yield return Picture("lumen-combs",hands+right*.49f+raker.Forward*.65f+Vector3.up*.16f,
                    hands+Vector3.up*.043f,36,4);
                combs=true;
                break;
            }
            if(!combs) throw new InvalidOperationException("No raking contact for comb study");
            double dusk=(222-site.Hour(0))*WorldClimate.DayAt(2,e/OceanWorld.Radius,n/OceanWorld.Radius,site.Height,0).Length/308;
            for(int i=0;i<1000;i++,dusk+=30)
            {
                float hour=site.Hour(dusk);
                if(hour>173 && hour<294 && site.Breath(0,dusk)>.8f) break;
            }
            BinarySystem.Reset(dusk);
            yield return Picture("lumen-watch",root+new Vector3(4,3.6f,-4),root+Vector3.up*2.05f,49,80);
            for(int i=0;i<family.Count;i++)
                if(family[i].Pose!=KeeperPose.Watch) throw new InvalidOperationException("Worker behind a closed door");
            if(family.Count==0) throw new InvalidOperationException("No keeper on watch");
            var watcher=family[0];
            right=Vector3.Cross(Vector3.up,watcher.Forward).normalized;
            yield return Picture("lumen-lamp",watcher.Position+watcher.Forward*.78f+right*.47f+Vector3.up*.43f,
                watcher.Position,45);
            BinarySystem.Reset();
            if(!HearthRange.Find(-1550,10512,out var other) || other.Seed==first.Seed)
                throw new InvalidOperationException("Missing second Lumen family");
            root=Move(other);
            yield return Picture("lumen-second",root+new Vector3(-9,4,-6),root+Vector3.up,58,140);
            if(other.Relic(4,out var bud))
            {
                yield return Picture("lumen-bud",root+bud+new Vector3(-4,2.04f,-2),root+bud+Vector3.up*.35f,52,45);
                Physics.SyncTransforms();
                var probe=new Ray(root+bud+Vector3.up*2,Vector3.down);
                if(!family.Read(probe,3,out _,out _,out detail) ||
                   detail!="Young heap, not yet warm" || family.Warmth(root+bud)>0)
                    throw new InvalidOperationException("No cold unheated bud reading");
                var saved=GroundLog.Capture();
                try
                {
                    var fill=new GroundChange(GroundKind.Fill,e+bud.x,other.Height+bud.y+.18f,n+bud.z,
                        default,.4f,(uint)game.EcologyTime,added:Matter.Spoil);
                    if(!GroundLedger.Submit(fill) || !GroundLedger.Opened(2,fill.X,fill.Z,2) || other.Relic(4,out _))
                        throw new InvalidOperationException("Fill did not cover the young heap");
                    yield return Picture("lumen-covered",root+bud+new Vector3(-4,2.04f,-2),root+bud+Vector3.up*.35f,52,45);
                    using var arrival=new HearthField(game);
                    arrival.Tick(1f/30,false);
                    Physics.SyncTransforms();
                    var mouth=root+new HearthShell(other).Vent(0);
                    foreach(var observer in new[]{arrival,family})
                    {
                        if(observer.Read(probe,3,out k,out _,out detail) && k<0)
                            throw new InvalidOperationException($"Covered heap still reads {detail}");
                        if(observer.Warmth(mouth)<.9f)
                            throw new InvalidOperationException("Covering the bud cooled the parent hearth");
                    }
                    Debug.Log("LOOK loaded and newly arrived observers agree on covered bud and warm parent");
                }
                finally { GroundLog.Restore(saved); }
            }
            else throw new InvalidOperationException("Expected a cold bud nearby");
            root=Move(first);
            var throat=root+new HearthShell(first).Vent(0);
            yield return Picture("lumen-return",throat+new Vector3(.85f,.93f,-.72f),throat,52,140);
            if(!family.Read(new Ray(throat+Vector3.up*2,Vector3.down),3,out _,out _,out detail) || detail!="Warm air vent")
                throw new InvalidOperationException("Changed vent on returning to the family");
            game.enabled=true;
        }

        static Almanac ScannerBook()
        {
            var book=new Almanac(@"{
                ""format"":1,""entries"":[
                {""id"":""hearthkeeper"",""kind"":""Animal"",""name"":""Hearthkeeper"",""summary"":""""},
                {""id"":""ores"",""kind"":""Material"",""name"":""Ores"",""summary"":""""},
                {""id"":""dray"",""kind"":""Ship"",""name"":""Dray"",""summary"":""""},
                {""id"":""furnace"",""kind"":""Machine"",""name"":""Furnace"",""summary"":""""}]}");
            void Expect(string id)
            {
                if(book.Page?.id!=id) throw new InvalidOperationException($"Expected {id}, opened {book.Page?.id}");
            }
            book.Follow(book.Named(ShipType.Dray.Name));
            Expect("dray");
            book.Follow(book.Machine(HomeKind.Furnace));
            Expect("furnace");
            book.Back();
            Expect("dray");
            var scan=new HandheldScanner();
            typeof(HandheldScanner).GetProperty("Name").SetValue(scan,Ore.Of(Matter.Iron).Name);
            typeof(HandheldScanner).GetProperty("Assay").SetValue(scan,.6f);
            book.Remember(scan);
            scan.Reset();
            book.Follow(null);
            Expect("ores");
            book.Back();
            book.Follow(book.Machine(HomeKind.Chair));
            Expect("dray");
            Debug.Log("LOOK Almanac ship, furnace, stowed iron scan, Back and missing page pass");
            return book;
        }

        static IEnumerator ScanHearth(HearthField family,Vector3 vent)
        {
            var eye=game.eyes.transform;
            var identify=typeof(HandheldScanner).GetMethod("Identify",Instance);
            var scan=game.Pack.Scanner;
            game.Pack.Store.Slots[2]=ItemStack.Of(Inventory.Tool.Detector);
            game.Pack.Store.Revision++;
            game.Pack.Use(game,2);
            game.eyes.fieldOfView=Inventory.Zoomed;
            var failures=new List<string>();
            IEnumerator Read(string label,Vector3 from,Vector3 at,string name,string heading)
            {
                // Keep the sleeve attached and make the cabin check follow the observer.
                var view=Quaternion.LookRotation(at-from);
                game.transform.SetPositionAndRotation(from-Vector3.up*1.5f,Quaternion.Euler(0,view.eulerAngles.y,0));
                eye.SetPositionAndRotation(from,view);
                Physics.SyncTransforms();
                identify.Invoke(scan,new object[]{game,new Ray(from,at-from),true});
                for(int i=0;i<20;i++)
                {
                    game.Fauna.Tick(0);
                    game.Tools.Tick(1f/30);
                    yield return Frames(1);
                }
                Save("lumen-scan-"+label);
                var glass=game.Tools.Screen;
                if(!glass.gameObject.activeInHierarchy || game.Tools.Reading!=name || scan.Name!=name)
                    throw new InvalidOperationException($"{label} got {game.Tools.Current} {scan.Name} {scan.Notice} {scan.Reason}");
                // Read glyphs on the actual glass, independently of the receiver's data.
                var uv=glass.GetComponent<MeshFilter>().sharedMesh.uv;
                var font=game.avionics.Typeface;
                string title="";
                for(int i=0;i<uv.Length && title.Length<heading.Length;i+=4)
                {
                    if(uv[i].x<0) continue;
                    char letter="ABCDEFGHIJKLMNOPQRSTUVWXYZ".FirstOrDefault(c=>font.GetCharacterInfo(c,out var g,64) && g.uvTopLeft==uv[i]);
                    if(letter==0) break;
                    title+=letter;
                }
                Debug.Log($"LOOK {label} on glass {title} {scan.Name} {scan.Detail}");
                if(title!=heading) failures.Add($"{label} displayed {title}, wanted {heading}");
            }
            int chosen=0;
            for(int i=0;i<family.Count;i++) if(family[i].Pose==KeeperPose.Rake) { chosen=i; break; }
            var worker=family[chosen];
            var right=Vector3.Cross(Vector3.up,worker.Forward).normalized;
            if(Vector3.Dot(right,game.Sun.Direction)<0) right=-right;
            var from=worker.Position+right*1.6f+worker.Forward*.6f+Vector3.up*1.4f;
            yield return Read("worker",from,worker.Position,"Hearthkeeper","FAUNA");
            game.Book.Remember(scan);
            scan.Reset();
            game.Book.Follow(null);
            if(game.Book.Page?.id!="hearthkeeper") throw new InvalidOperationException("Lost the named worker");
            yield return Read("vent",vent+new Vector3(1.65f,1.55f,-1.4f),vent,"Keeper hearth","HABITAT");
            if(game.Book.Scan(scan)!=null) throw new InvalidOperationException("Unnamed animal revealed by its habitat");
            yield return Read("fern",new Vector3(.15f,1.52f,5.88f),new Vector3(2.11f,1.43f,5.88f),"Atrium fern","FLORA");
            yield return Read("clear",vent+Vector3.up*2,vent+Vector3.up*5+Vector3.right,null,"FIELDID");
            if(failures.Count!=0) throw new InvalidOperationException(string.Join(", ",failures));
            game.Pack.Use(game,2);
        }
    }
}
