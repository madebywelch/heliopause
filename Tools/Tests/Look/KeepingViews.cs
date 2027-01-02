#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Debug=UnityEngine.Debug;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // What went wrong for the first people who lived in a home, played again
    // with real keys, on real ground and among real animals.
    // HELIOPAUSE_LOOK_VIEWS=home-keep runs it, home-lived takes the pictures.
    public static partial class HomeViews
    {
        static IEnumerator Keeping()
        {
            var hud=game.GetComponent<Instruments>();
            yield return Joining(hud);
            yield return Lifting();
            yield return OutAndIn();
            yield return Underfoot();
            yield return Risen();
            yield return Fenced();
            yield return Behind();
            Debug.Log("LOOK home-keep completed");
        }

        static string F(FormattableString s) => FormattableString.Invariant(s);

        static IEnumerator Joining(Instruments hud)
        {
            Clear(); BinarySystem.Reset(0); Ledger.Provision(0,1200); game.Pack.Reset();
            var a=Find(4,2,1,0,30);
            HomeSite site=null;
            Must(ref site,a,HomeKind.Deck,K(0,0));
            place(World(site,new Vector3(7.5f,0,-3.5f)),0);
            yield return Settle(40);
            yield return Tap(Key.Digit8);
            yield return Choose(0);
            yield return Aim(World(site,new Vector3(6.5f,-.15f,0)));
            yield return frames(8);
            Require(game.Build.Ready && game.Build.Note.StartsWith("Joins"),"five metres from the edge a deck still belongs to the home, "+game.Build.Note);
            hud.enabled=true;
            only+=",home-join";
            yield return hold("home-join");
            hud.enabled=false;
            yield return Click();
            Require(Ledger.Sites.Count==1 && site.Parts.Count==2,"and the click adds it there");
            press(new[]{Key.LeftAlt});
            yield return Aim(World(site,new Vector3(9.5f,-.15f,-1)));
            yield return frames(20);
            Require(game.Build.Note.StartsWith("Starts a new home"),"with Option held the card says that a new home begins, "+game.Build.Note);
            press(Array.Empty<Key>());
            // Eye level, the way everybody looks at first.
            Clear();
            place(World(site,new Vector3(7.5f,0,-3.5f)),0);
            int found=0;
            for(int i=0;i<8;i++)
            {
                face(i*45,0);
                yield return frames(6);
                if(game.Build.Aimed) found++;
            }
            Require(found>=6,$"looking straight ahead shows a deck in {found} of 8 directions");
            game.Pack.Stow();
        }

        static IEnumerator Lifting()
        {
            Clear(); Ledger.Provision(0,300); game.Pack.Reset();
            var anchor=Find(3,2,1.3f,0,0);
            Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=anchor, Amount=2|3<<2 },Free,out var tent);
            place(World(tent,new Vector3(0,0,-5)),0);
            yield return Settle(300);
            yield return Tap(Key.Digit8);
            yield return Choose(1);
            yield return Aim(World(tent,new Vector3(-1,1.2f,-1.5f)));
            yield return Tap(Key.F);
            Require(game.Build.Moving && game.Build.Kind==HomeKind.FieldDoor,"F lifts the shelter's door");
            yield return Tap(Key.F);
            Require(!game.Build.Moving && game.Build.Kind==HomeKind.Wall,"and F again leaves the wall in the hand that was there before");
            game.Pack.Stow();
        }

        static IEnumerator OutAndIn()
        {
            Clear(); Ledger.Provision(0); game.Pack.Reset();
            var anchor=Find(1,1,1.2f,0,0);
            Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=anchor, Amount=2|3<<2 },Free,out var site);
            place(World(site,new Vector3(0,0,-5)),0);
            yield return Settle(320);
            Stand(World(site,new Vector3(0,.05f,.3f)));
            site.Air.Set(site.Air.Rooms[0].Room.Id,101.3,100);
            yield return frames(30);
            var view=game.Home.Of(site);
            var hull=view.Shell.sharedMesh;
            yield return Aim(World(site,new Vector3(0,1.2f,-1.5f)));
            float began=Time.time;
            yield return Tap(Key.E);
            yield return frames(18);
            press(new[]{Key.W});
            for(int i=0;i<150 && game.Home.Into(site,game.transform.position).z>-4.6f;i++) { Look(World(site,new Vector3(0,1.2f,-9))); yield return frames(1); }
            press(Array.Empty<Key>());
            for(int i=0;i<400 && view.Doors[0].Aperture>0;i++) yield return frames(1);
            double left=site.Air.Rooms[0].Oxygen;
            Require(left>=HomeAir.Breathable,F($"one trip through the door leaves {left:F0} percent in a shelter, closed {Time.time-began:F1} s after E"));
            Require(view.Shell.sharedMesh==hull && !view.Stale,"and a door rebuilds nothing");
        }

        static IEnumerator Underfoot()
        {
            Clear(); Ledger.Provision(0,5000); game.Pack.Reset();
            var anchor=Find(2,2,1.3f,0,0);
            HomeSite site=null;
            Room(ref site,anchor,0,1,0,1,new Dictionary<ushort,HomeKind>{ [K(1,0,0,2)]=HomeKind.Door });
            // Beside it until it stands. A floor does not turn solid round somebody's shins.
            place(World(site,new Vector3(1.5f,0,-6)),0);
            yield return Settle(50);
            Stand(World(site,new Vector3(1.5f,.05f,1.5f)));
            yield return Settle(10);
            Require(game.Home.Of(site).Rising.Count==0,"everything that has unfolded is solid");
            // A shell without holes, wherever a boot or a shoulder may meet it.
            int holes=0;
            string where="";
            for(float x=-1.35f;x<4.4f;x+=.35f) for(float z=-1.35f;z<4.4f;z+=.35f)
                if(!Physics.Raycast(World(site,new Vector3(x,1.4f,z)),World(site,Vector3.down)-World(site,Vector3.zero),out var floor,3) || Mathf.Abs(game.Home.Into(site,floor.point).y)>.01f) { holes++; where+=$" floor {x:F2},{z:F2}"; }
            for(int i=0;i<720;i++)
            {
                var way=Quaternion.Euler(i%3*18-12,i*.5f,0)*Vector3.forward;
                if(!Physics.Raycast(World(site,new Vector3(1.5f,1.4f,1.5f)),World(site,way)-World(site,Vector3.zero),out var skin,12) || skin.collider.transform.parent!=game.Home.Of(site).Root) { holes++; where+=$" side {i*.5f:F1},{i%3*18-12}"; }
            }
            Require(holes==0,$"the room is solid all round, {holes} holes{(where.Length>400?where[..400]:where)}");
            yield return HoldCase(HomeKind.Locker);
            face(0,86);
            yield return frames(8);
            Require(game.Build.Aimed && game.Build.Why==HomeRefusal.Occupied,$"no locker on my own boots, {game.Build.Why}");
            yield return Aim(World(site,new Vector3(4.4f,.02f,3)));
            yield return frames(4);
            Require(game.Build.Ready,$"a locker fits by the wall at {game.Build.Spot.Position:F2} {game.Build.Spot.Mount}, {game.Build.Why} {game.Build.Note}");
            yield return Click();
            Require(site.Fittings.Count==1 && site.Fittings.Values.All(f=>f.Position.x<4.21f && f.Position.x>-1.21f),"a cabinet by the wall stands before it, not in it, "+string.Join(" ",site.Fittings.Values.Select(f=>f.Position)));
            game.Pack.Stow();
        }

        // The save of a home that stood on lower ground.
        static IEnumerator Risen()
        {
            Clear(); Ledger.Provision(0,5000);
            var anchor=Find(3,2,1.3f,0,0);
            HomeSite site=null;
            Room(ref site,anchor,0,1,0,1);
            // Nobody is lifted with the floor under them, so stand beside it.
            place(World(site,new Vector3(1.5f,0,-7)),0);
            yield return Settle(40);
            foreach(float up in new[]{-.05f,-.12f,-.2f,-.3f,-1.2f})
            {
                var saved=HomeRecord.Capture(Ledger,0);
                saved.Sites[0].Anchor.Level=anchor.Level+up;
                HomeRecord.Restore(saved,Ledger,0,game.Home);
                yield return Settle(20);
                site=Ledger.Sites[0];
                int held=site.Bearing.Count;
                var deck=Put(ref site,anchor,HomeKind.Deck,K(2,0));
                var window=Put(ref site,anchor,site.Parts[K(0,0,0,1)].Kind==HomeKind.Window?HomeKind.Wall:HomeKind.Window,K(0,0,0,1));
                Require(held==site.Parts.Count-(deck==HomeRefusal.None?1:0) && deck==HomeRefusal.None && window==HomeRefusal.None,F($"with the ground {-up:F2} m higher a saved home holds and grows, {held} parts, {deck}, {window}, level {site.Anchor.Level-anchor.Level:F2}"));
                Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Key=K(2,0) },Free,out _);
            }
            // One that this version does not know goes round and comes back.
            var odd=HomeRecord.Capture(Ledger,0);
            odd.Sites[0].Panels="////";
            HomeRecord.Restore(odd,Ledger,0,game.Home);
            Require(Ledger.Sites.Count==0 && HomeRecord.Capture(Ledger,0).Sites.Length==1,"a home that cannot be read stays in the save");
            Ledger.Unread.Clear();
        }

        // A glass house where the herd grazes.
        static IEnumerator Fenced()
        {
            Clear(); BinarySystem.Reset(0);
            yield return Settle(120);
            int near=-1;
            double gap=1e9;
            for(int i=0;i<game.Fauna.Count;i++)
            {
                double d=FreightRoute.Offset(game,game.Fauna[i].East,game.Fauna[i].North).magnitude;
                if(d>28 && d<gap) (near,gap)=(i,d);
            }
            if(near<0) { Debug.Log("LOOK home-keep no herd near this landing"); yield break; }
            var beast=game.Fauna[near];
            var anchor=new HomeAnchor { World=OceanWorld.World, East=beast.East-9, North=beast.North-9 };
            var draft=new HomeSite { Anchor=anchor };
            float top=-99;
            for(int x=0;x<7;x++) for(int z=0;z<7;z++) if(HomeLedger.Relief(draft,K(x,z),game.Home,out _,out float h)) top=Mathf.Max(top,h);
            anchor.Level=top+.18f;
            var site=new HomeSite { Id=1, Anchor=anchor, Revision=1 };
            for(int x=0;x<7;x++) for(int z=0;z<7;z++) site.Parts[K(x,z)]=new HomePart(K(x,z),HomeKind.Deck);
            for(int i=0;i<7;i++)
                foreach(var (key,state) in new[]{(K(i,0,0,2),0),(K(i,7,0,2),1),(K(0,i,0,1),0),(K(7,i,0,1),1)}) site.Parts[key]=new HomePart(key,HomeKind.Window,(byte)state);
            Ledger.Adopt(site,game.Home);
            place(new Vector3(18,0,4),0);
            var inside=new HashSet<uint>();
            for(int i=0;i<game.Fauna.Count;i++) if(site.Covers(game.Fauna[i].East,game.Fauna[i].North,0)) inside.Add(game.Fauna[i].Id);
            int caught=inside.Count, entered=0, left=0, seen=0;
            for(int i=0;i<3600;i++)
            {
                yield return frames(1);
                seen=Mathf.Max(seen,game.Fauna.Count);
                for(int n=0;n<game.Fauna.Count;n++)
                {
                    var p=game.Fauna[n];
                    bool now=site.Covers(p.East,p.North,0);
                    if(now && inside.Add(p.Id)) entered++;
                    if(!now && inside.Remove(p.Id)) left++;
                }
            }
            Require(entered==0,$"in a minute none of {seen} animals went in through a closed wall, and {left} of the {caught} that were built over left");
        }

        // What an autosave asks of the main thread.
        static IEnumerator Behind()
        {
            string folder=System.IO.Path.Combine(Application.temporaryCachePath,"homes-behind");
            if(System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder,true);
            var store=new JourneyStore(folder);
            JourneyRecord Now()
            {
                var now=Journey.Portrait(game);
                now.Port=new Mooring { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius, North=game.SurfaceAngle*OceanWorld.Radius, Deck=game.Local.Position.y, Pose=game.Rotation };
                return now;
            }
            var record=Now();
            var times=new List<double>();
            var waits=new List<double>();
            for(int i=0;i<12;i++)
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                if(!store.Queue(Now())) throw new InvalidOperationException("No save on its way: "+store.Problem);
                times.Add(watch.Elapsed.TotalMilliseconds);
                yield return frames(4);
                if(!store.Poll()) throw new InvalidOperationException("The save did not arrive: "+store.Problem);
                watch.Restart();
                if(!store.Write(record)) throw new InvalidOperationException("Not written: "+store.Problem);
                waits.Add(watch.Elapsed.TotalMilliseconds);
            }
            times.Sort(); waits.Sort();
            Require(new JourneyStore(folder).Latest!=null,F($"an autosave holds the game for {times[6]:F2} ms, {times[^1]:F2} at worst. Waiting for the disk took {waits[6]:F2}, {waits[^1]:F2} at worst"));
        }

        // A home that somebody lives in: colours, furniture, a press at work and
        // the last light on the gutters.
        // Five lamps spread over one room. Wherever somebody stands or walks,
        // every one of them gives its whole light.
        static IEnumerator Lamps()
        {
            Clear(); BinarySystem.Reset(0); Ledger.Provision(0,50000);
            HomeSite site=null;
            var anchor=Find(4,4,1.6f,0,30);
            Room(ref site,anchor,0,2,0,2,new Dictionary<ushort,HomeKind> { [K(1,0,0,2)]=HomeKind.Door });
            foreach(var at in new[]{new Vector3(0,2.75f,0),new Vector3(6,2.75f,0),new Vector3(3,2.75f,3),new Vector3(0,2.75f,6),new Vector3(6,2.75f,6)})
                Fit(site,HomeKind.Lamp,at,0,HomeMount.Ceiling);
            Fit(site,HomeKind.Battery,new Vector3(6.6f,0,4.2f),0,HomeMount.Floor);
            Fit(site,HomeKind.Table,new Vector3(1.6f,0,6.6f),180,HomeMount.Floor);
            Fill(site,9);
            float Light() => UnityEngine.Object.FindObjectsByType<Light>().Where(l=>l.name=="Home light" && l.enabled).Sum(l=>l.intensity);
            float least=float.PositiveInfinity, most=0;
            int casts=0;
            Stand(World(site,new Vector3(0,.05f,0)));
            yield return Settle(90);
            var path=new[]{new Vector3(0,.05f,0),new Vector3(6,.05f,0),new Vector3(3,.05f,3),new Vector3(6,.05f,6),new Vector3(0,.05f,3),new Vector3(3,.05f,0)};
            for(int leg=1;leg<path.Length;leg++)
                for(int step=0;step<=50;step++)
                {
                    Stand(World(site,Vector3.Lerp(path[leg-1],path[leg],step/50f)));
                    yield return frames(1);
                    float light=Light();
                    least=Mathf.Min(least,light);
                    most=Mathf.Max(most,light);
                    casts=Mathf.Max(casts,UnityEngine.Object.FindObjectsByType<Light>().Count(l=>l.name=="Home light" && l.enabled && l.shadows!=LightShadows.None));
                }
            Debug.Log(F($"LOOK home-lamps light of five lamps while walking {least:F1} to {most:F1}, at most {casts} with shadows"));
            Require(least>5*24*.98f && most<5*24*1.02f,F($"five lamps give their whole light all the way, {least:F0} to {most:F0} of 120"));
            Require(casts<=3,"and at most three throw shadows, "+casts);
            only+=",home-lamps-middle,home-lamps-corner,home-lamps-out";
            Stand(World(site,new Vector3(3,.05f,1.5f)));
            yield return Settle(60);
            yield return View("home-lamps-middle",site,new Vector3(3,1.62f,1.5f),new Vector3(1,1.3f,7),64,false);
            Stand(World(site,new Vector3(6,.05f,0)));
            yield return Settle(60);
            yield return View("home-lamps-corner",site,new Vector3(6.3f,1.62f,-.4f),new Vector3(0,1.2f,6),64,false);
            BinarySystem.Reset(Dark());
            Fill(site,9);
            yield return Settle(60);
            yield return View("home-lamps-out",site,new Vector3(-5,0,-6),new Vector3(4,1.3f,1),50);
            Clear();
            yield return frames(5);
        }

        // Nothing in a closed room moves, so no surface may change from one
        // frame to the next. Each effect is switched off in turn to name the one
        // that crawls. The numbers are steps of 255.
        static IEnumerator Calm()
        {
            Clear(); BinarySystem.Reset(0); Ledger.Provision(0,50000);
            HomeSite site=null;
            var anchor=Find(4,4,1.6f,0,30);
            Room(ref site,anchor,0,1,0,1,new Dictionary<ushort,HomeKind> { [K(1,0,0,2)]=HomeKind.Door });
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,2.4f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Battery,new Vector3(1.6f,0,4.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Locker,new Vector3(3.2f,0,4.2f),180,HomeMount.Floor);
            Fill(site,9);
            Stand(World(site,new Vector3(1.6f,.05f,2.2f)));
            yield return Settle(120);
            yield return Aim(World(site,new Vector3(1.7f,.8f,4.2f)));
            game.enabled=false;
            yield return frames(30);
            var features=Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.Universal.ScriptableRendererFeature>().Where(f=>f.isActive).ToArray();
            yield return Crawl("everything",null);
            foreach(var f in features) yield return Crawl("without "+f.name,f);
            foreach(var f in features) f.SetActive(false);
            yield return Crawl("without all of them",null);
            foreach(var f in features) f.SetActive(true);
            only+=",home-calm-room,home-calm-turned";
            yield return hold("home-calm-room");
            foreach(var f in features)
            {
                f.SetActive(false);
                yield return frames(20);
                only+=",home-calm-no-"+f.name;
                yield return hold("home-calm-no-"+f.name);
                f.SetActive(true);
            }
            // A pattern of the screen stays where it is when the head turns, one of the surface goes along.
            var turned=game.eyes.transform.rotation;
            game.eyes.transform.rotation=turned*Quaternion.Euler(0,.6f,0);
            yield return frames(20);
            yield return hold("home-calm-turned");
            game.eyes.transform.rotation=turned;
            game.enabled=true;
            yield return Crawl("while the game runs",null);
            Clear();
            yield return frames(5);
        }

        static float crawl;
        static IEnumerator Crawl(string name,UnityEngine.Rendering.Universal.ScriptableRendererFeature off)
        {
            off?.SetActive(false);
            yield return frames(20);
            Color32[] was=null;
            double sum=0;
            var steps=new int[256];
            for(int i=0;i<9;i++)
            {
                yield return new WaitForEndOfFrame();
                var shot=ScreenCapture.CaptureScreenshotAsTexture();
                var now=shot.GetPixels32();
                // The instruments and the hand keep to the edges.
                int w=shot.width, h=shot.height;
                UnityEngine.Object.DestroyImmediate(shot);
                if(was!=null) for(int y=h/4;y<h*3/4;y++) for(int x=w/5;x<w*3/5;x++)
                {
                    int d=Mathf.Abs(now[y*w+x].g-was[y*w+x].g);
                    sum+=d; steps[d]++;
                }
                was=now;
            }
            int all=steps.Sum(), left=all/100, most=255;
            while((left-=steps[most])>0 && most>0) most--;
            crawl=(float)(sum/all);
            Debug.Log(F($"LOOK home-calm {name}: mean {crawl:F3}, one pixel in a hundred {most} or more"));
            off?.SetActive(true);
        }

        // The large printer as a player uses it: open, pay, watch, take the suit.
        // Lamps and drives of both printers follow the supply. A print that waits can still say so.
        static IEnumerator DeadPrinters(HomeSite site,ushort id,Vector3 printer)
        {
            Transform At(Vector3 near) => UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include)
                .Where(r=>r.name=="Bed" && r.transform.parent.Find("Upper pane")).OrderBy(r=>(r.transform.position-near).sqrMagnitude).First().transform;
            float Glow(Transform bed) => bed.parent.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r=>r.sharedMaterials)
                .First(m=>m && m.name=="Printer work light").GetColor("_EmissionColor").maxColorComponent;
            void Bank(double each)
            {
                Fill(site,each);
                foreach(var small in site.Power.Reserves.ToArray()) site.Power.Set(small.Id,false,0);
            }
            IEnumerator Look(string name) => View(name,site,printer+new Vector3(-.55f,1.45f,-1.55f),printer+new Vector3(.05f,.85f,0),50,false);
            only+=",home-printer-waits,home-printer-dark";
            int suit=Heliopause.Print.Row(Tool.ColdSuit);
            Benches.Restore(site,id,(int)Tool.ColdSuit,.55f,false);
            var bed=At(World(site,printer));

            Bank(HomePower.Battery*HomePower.Keep);
            yield return frames(120);
            Require(!site.Power.Dark && Benches.State(site,id).Starved && Glow(bed)>.1f,$"a waiting print shows its strip, {Glow(bed):0.00}");
            yield return Look("home-printer-waits");
            Bank(0);
            yield return frames(120);
            Require(site.Power.Dark && Benches.State(site,id).Starved && Glow(bed)==0,$"a dead home leaves a waiting print dark, {Glow(bed):0.00}");
            yield return Look("home-printer-dark");

            // Finished in the last moment before the bank ran out.
            float shut=bed.localPosition.z;
            Require(site.Lockers[id].Add(Heliopause.Print.Table[suit-1].Thing),"the suit lies in the tray");
            Benches.Of(site,id).State=new MakerState { Kind=MakerState.HomePrinter, Recipe=(byte)suit, Done=1 };
            yield return frames(240);
            Require(Benches.State(site,id).Finished && Glow(bed)==0 && bed.localPosition.z==shut,"a dead home neither lights nor moves a finished print");
            Fill(site,9);
            for(int i=0;i<3000 && (site.Power.Dark || bed.localPosition.z<shut+.17f);i++) yield return frames(1);
            Require(Glow(bed)>.1f && bed.localPosition.z>shut+.17f,"with power back the bed brings it out");

            var ship=At(game.Goods.Machine.position);
            int lamp=Heliopause.Print.Row(Tool.Lamp);
            // In creative a ship prints at once and never waits.
            bool free=Ledger.Creative;
            Ledger.Creative=false;
            Require(ship!=bed && game.Goods.Start(lamp,0),"the ship prints a lamp");
            game.Power.Follow(new CrewFrame { Power=.5f });
            yield return frames(120);
            Require(game.Power.Live && game.Goods.Own.Starved && Glow(ship)>.1f,$"the last of the pack still lights the ship printer, {Glow(ship):0.00}");
            game.Power.Follow(new CrewFrame());
            yield return frames(120);
            Require(!game.Power.Live && game.Goods.Own.Starved && Glow(ship)==0,$"a dead ship leaves it dark, {Glow(ship):0.00}");
            Ledger.Creative=free;
        }

        static IEnumerator LargePrinter()
        {
            Clear(); BinarySystem.Reset(0); Ledger.Provision(0,50000);
            place(new Vector3(18,0,4),0);
            HomeSite site=null;
            Room(ref site,Find(3,3,2.2f),0,2,0,1,new Dictionary<ushort,HomeKind> { [K(0,0,0,2)]=HomeKind.Door, [K(0,1,0,1)]=HomeKind.Window, [K(2,0,0,2)]=HomeKind.Window });
            foreach(var at in new[]{new Vector3(0,2.75f,1.5f),new Vector3(4.5f,2.75f,1.5f)}) Fit(site,HomeKind.Lamp,at,0,HomeMount.Ceiling);
            Fit(site,HomeKind.Printer,new Vector3(3,0,4.05f),180,HomeMount.Floor);
            Fit(site,HomeKind.Furnace,new Vector3(4.7f,0,3.95f),180,HomeMount.Floor);
            if(only=="home-suit-stand")
            {
                Fit(site,HomeKind.SuitStand,new Vector3(1.2f,0,4.1f),180,HomeMount.Floor);
                var stand=site.Fittings.Values.Single(f=>f.Kind==HomeKind.SuitStand);
                site.Lockers[stand.Id].Add(ItemStack.Of(Tool.FieldSuit));
            }
            else Fit(site,HomeKind.Closet,new Vector3(1.2f,0,4.1f),180,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(6.6f,0,-1.1f),0,HomeMount.Floor);
            Fit(site,HomeKind.AirUnit,new Vector3(5.4f,0,-1.1f),0,HomeMount.Floor);
            Fill(site,9);
            for(int i=0;i<600;i++) site.Air.Step(.25,94,Array.Empty<HomeAir.Door>(),1);
            yield return Settle(150);
            Stand(World(site,new Vector3(3,.05f,2.1f)));
            yield return Settle(20);
            if(only=="home-suit-stand")
            {
                yield return View(only,site,new Vector3(.45f,1.58f,1.55f),new Vector3(1.55f,1.03f,4.1f),52,false);
                Clear();
                yield break;
            }
            // Room for the bars and, afterwards, for the suit.
            for(int i=0;i<game.Pack.Store.Slots.Length;i++) game.Pack.Store.Draw(i,255);
            foreach(var (item,n) in new[]{(Inventory.Tool.Carbon,22),(Inventory.Tool.Alloy,8),(Inventory.Tool.Aluminium,3),(Inventory.Tool.Glass,4),(Inventory.Tool.Wire,6),(Inventory.Tool.Steel,2)})
                game.Pack.Store.Put(item,n,-1,Inventory.BeltSize);
            yield return frames(3);
            var printer=At(site,HomeKind.Printer);
            ushort id=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Printer).Id;
            if(only=="home-printer-dead") { yield return DeadPrinters(site,id,printer); Clear(); yield break; }
            bool doorOnly=only=="home-printer-door";
            if(!doorOnly) only+=",home-printer-work,home-printer-room,home-printer-done";
            game.GetComponent<Instruments>().enabled=true;
            yield return Aim(World(site,printer+Vector3.up*.9f));
            Require(game.AtPrinter(site,id) && game.Prompt.Contains("E   Open") && game.ActionChoices &&
                game.ActionLabel(1).StartsWith("Storage"),"printer actions, "+game.Prompt);
            if(doorOnly)
            {
                yield return frames(30);
                keepsake("home-printer-door");
            }
            yield return ChooseOther(doorOnly?"home-printer-wheel":null);
            Require(game.Pack.Open && game.Pack.LockerSite==site && game.Pack.Printer==null,"wheel opens its storage");
            game.Pack.Close(game);
            if(doorOnly) { Clear(); yield break; }
            // Creative printing skips both payment and the time on the bench.
            bool creative=Ledger.Creative;
            Ledger.Creative=false;
            // The centre of the glass on the double-size, south-facing machine.
            yield return Aim(World(site,printer+new Vector3(-.18f,1.1f,-.41f)));
            yield return Tap(Key.E);
            Require(game.Pack.Open && game.Goods.Yard==site,"E opens its page");
            yield return frames(20);
            yield return hold("home-printer-page");
            int carbon=game.Goods.Has(Substance.Carbon);
            Require(game.Goods.Begin(Heliopause.Print.Row(Inventory.Tool.ColdSuit)-1),"the deep cold suit begins");
            Require(game.Goods.Has(Substance.Carbon)==carbon-14 && !game.Goods.Begin(Heliopause.Print.Row(Inventory.Tool.ColdSuit)-1),"it is paid once");
            for(int i=0;i<3000 && Benches.State(site,id).Done<.55f;i++) yield return frames(1);
            Debug.Log($"LOOK home-printer done {Benches.State(site,id).Done:F2} heat {Benches.State(site,id).Heat:F2} bank {site.Power.Full:F2}");
            yield return hold("home-printer-page-work");
            game.Pack.Close(game);
            yield return Aim(World(site,printer+Vector3.up*.9f));
            yield return frames(30);
            yield return hold("home-printer-door");
            yield return View("home-printer-work",site,printer+new Vector3(-.55f,1.45f,-1.55f),printer+new Vector3(.05f,.85f,0),50,false);
            yield return View("home-printer-room",site,new Vector3(.2f,1.62f,-.9f),new Vector3(3.6f,.95f,4),62,false);
            for(int i=0;i<3000 && !Benches.State(site,id).Finished;i++) yield return frames(1);
            yield return frames(150);
            yield return View("home-printer-done",site,printer+new Vector3(-.55f,1.45f,-1.55f),printer+new Vector3(.05f,.85f,0),50,false);
            yield return Aim(World(site,printer+Vector3.up*.9f));
            Require(game.AtPrinter(site,id) && game.Prompt.StartsWith("E   Take"),"it is ready, "+game.Prompt);
            yield return Tap(Key.E);
            Require(game.Pack.Store.Holds(Inventory.Tool.ColdSuit)==1 && site.Lockers[id].Empty && Benches.State(site,id).Recipe==0,"the suit is in the pack and the printer is free");
            Ledger.Creative=creative;
            // A closet looks for its home a few times a second only, so it goes before the home does.
            ushort closet=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Closet).Id;
            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=closet, Found=HomeKind.Closet },Free,out _)==HomeRefusal.None,"the closet comes down");
            yield return frames(30);
            Clear();
            yield return frames(5);
        }

        static IEnumerator Lived()
        {
            Clear(); BinarySystem.Reset(0); Ledger.Provision(0,50000);
            place(new Vector3(18,0,4),0);
            clock(dusk());
            yield return frames(20);
            var low=game.Sun.Direction;
            float heading=Mathf.Repeat(Mathf.Round(Mathf.Atan2(low.x,low.z)*Mathf.Rad2Deg/5)*5+90,360);
            var anchor=Find(4,3,2.2f,0,heading);
            HomeSite site=null;
            var openings=new Dictionary<ushort,HomeKind>
            {
                [K(1,0,0,2)]=HomeKind.Door, [K(0,0,0,2)]=HomeKind.Window, [K(2,0,0,2)]=HomeKind.Window, [K(0,1,0,1)]=HomeKind.Window, [K(0,0,0,1)]=HomeKind.Window,
                [K(2,2,0,2)]=HomeKind.Window, [K(4,1,0,1)]=HomeKind.Window
            };
            bool rack=only=="home-tool-rack";
            if(rack) openings[K(1,2,0,2)]=HomeKind.Window;
            Room(ref site,anchor,0,3,0,1,openings);
            // The living side in rust, the work side in slate, a moss roof.
            void Paint(ushort key,int colour)
            {
                var p=site.Parts[key];
                var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Key=key, Kind=p.Kind, State=(byte)(p.State&HomePart.Flipped|HomePart.Coat(colour)) },Free,out _);
                Require(no==HomeRefusal.None,"paint goes on");
            }
            foreach(var p in site.Parts.Values.ToArray())
                if(HomeShape.Painted(p.Kind)) { if(HomeShape.Slot(p.Key)==0) Paint(p.Key,2); else if(HomeShape.X(p.Key)<18) Paint(p.Key,1); }
            foreach(var at in new[]{new Vector3(0,2.75f,1.5f),new Vector3(4.5f,2.75f,1.5f),new Vector3(9,2.75f,1.5f)}) Fit(site,HomeKind.Lamp,at,0,HomeMount.Ceiling);
            Fit(site,HomeKind.AirUnit,new Vector3(9.8f,0,-1.2f),0,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(8.6f,0,-1.2f),0,HomeMount.Floor);
            Fit(site,HomeKind.Locker,new Vector3(6.9f,0,4.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Bunk,new Vector3(0,0,4),180,HomeMount.Floor);
            Fit(site,HomeKind.Table,new Vector3(3.2f,0,3.8f),180,HomeMount.Floor);
            Fit(site,HomeKind.Chair,new Vector3(3.1f,0,3),15,HomeMount.Floor);
            Fit(site,HomeKind.Chair,new Vector3(4.4f,0,3.6f),285,HomeMount.Floor);
            if(!rack) Fit(site,HomeKind.Shelf,new Vector3(3.2f,1.35f,4.45f),180,HomeMount.Wall);
            Fit(site,HomeKind.Panel,new Vector3(7.9f,1.65f,-1.45f),0,HomeMount.Wall);
            Stand(site,HomeKind.Solar,new Vector3(-6.5f,0,5.5f),0,out _);
            Stand(site,HomeKind.Turbine,new Vector3(5,0,12.5f),0,out _);
            Require(Stand(site,HomeKind.Press,new Vector3(13.6f,0,-1.5f),180,out _,5),"a press finds its place");
            Ledger.Commit(new HomeEdit { Action=HomeAction.Name, Site=site.Id, Name="Low Harbour" },Free,out _);
            Fill(site,9);
            Ledger.Commit(new HomeEdit { Action=HomeAction.Haul, Site=site.Id, Revision=site.Revision, Amount=420 },Free,out _);
            for(int i=0;i<600;i++) site.Air.Step(.25,94,Array.Empty<HomeAir.Door>(),1);
            place(World(site,new Vector3(3,0,-7.5f)),0);
            yield return Settle(150);
            if(rack)
            {
                // View moves the camera independently. Keep the pilot outside.
                yield return View("home-tool-rack",site,new Vector3(2.4f,1.62f,2.35f),new Vector3(2.74f,1.23f,4.4f),46,false);
                Clear();
                yield break;
            }
            if(only=="home-chair")
            {
                Stand(World(site,new Vector3(4.6f,.05f,2.3f)));
                yield return Settle(30);
                game.GetComponent<Instruments>().enabled=true;
                yield return Aim(World(site,new Vector3(4.4f,.4f,3.6f)));
                Require(game.Prompt.Contains("Sit down"),"chair in reach: "+game.Prompt);
                var before=game.eyes.transform.position;
                yield return Tap(Key.E);
                Require(game.Prompt.Contains("Stand"),"sit at the table");
                yield return hold("home-chair");
                yield return Tap(Key.E);
                Require(Vector3.Distance(before,game.eyes.transform.position)<.15f,"stand beside the chair");
                Clear();
                yield break;
            }
            only+=site.Power.Now.Press>0?"":",still";
            Debug.Log(F($"LOOK home-lived press {site.Power.Now.Press:F2} kW, sun {site.Power.Now.Sun:F2}, wind {site.Power.Now.Wind:F2}, stock {site.Stock}, dark {site.Power.Dark}"));
            foreach(string name in new[]{"dusk","corner","wide","roof","room","bed","press","night","night-room"}) only+=",home-lived-"+name;
            yield return View("home-lived-dusk",site,new Vector3(-7.5f,0,-7),new Vector3(4,1.3f,1),46);
            yield return View("home-lived-corner",site,new Vector3(-3.8f,0,-4.2f),new Vector3(.6f,1.7f,0),58);
            yield return View("home-lived-wide",site,new Vector3(-13,0,-15),new Vector3(5,2,1),46);
            yield return View("home-lived-roof",site,new Vector3(-6,7.5f,-9),new Vector3(5,2,1.5f),50,false);
            yield return View("home-lived-room",site,new Vector3(6.6f,1.62f,-.9f),new Vector3(2,1.05f,3.4f),64,false);
            yield return View("home-lived-bed",site,new Vector3(3.4f,1.62f,-.6f),new Vector3(-.4f,.8f,3.4f),62,false);
            var press_=At(site,HomeKind.Press);
            yield return View("home-lived-press",site,press_+new Vector3(-2.8f,1.55f,-3.4f),press_+new Vector3(-.4f,.75f,0),50,false);
            BinarySystem.Reset(Dark());
            Fill(site,9);
            yield return Settle(60);
            yield return View("home-lived-night",site,new Vector3(-7.5f,0,-7),new Vector3(4,1.3f,1),46);
            yield return View("home-lived-night-room",site,new Vector3(6.6f,1.62f,-.9f),new Vector3(2,1.05f,3.4f),64,false);
            Clear();
            yield return frames(5);
        }
    }
}
#endif
