#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Cases into the slings and out again, played with real keys and filmed from beside the ship.
    // HELIOPAUSE_LOOK_VIEWS=power-slings plays all of it, power-slings-one, -all, -fly, -hard, -save
    // one part. Needs a ship whose plan has slings.
    public static partial class HomeViews
    {
        // Looks from outside while the game runs on.
        [DefaultExecutionOrder(30000)]
        sealed class Onlooker : MonoBehaviour
        {
            internal static bool On;
            internal static Vector3 Eye, At;
            void LateUpdate() { if(On && game) { game.eyes.transform.SetPositionAndRotation(Eye,Quaternion.LookRotation(At-Eye)); game.eyes.fieldOfView=50; } }
        }

        static void Say(FormattableString text) => Debug.Log("LOOK slings "+FormattableString.Invariant(text));
        static LoadSlings Slings => game.Cargo.Slings;
        static ShipPlan.Slings Bay => Slings.Bay;
        static int film;

        // Cases on the ground beside her, as somebody would leave them.
        static void Lay(int count,bool hands=false,bool hung=false)
        {
            var jobs=new Shipment[count];
            for(int i=0;i<count;i++)
            {
                var kind=(i%3) switch { 0=>FreightKind.Dispatch, 1=>FreightKind.Trade, _=>FreightKind.Premium };
                var job=jobs[i]=CourierManifest.Offer(OceanWorld.World,(OceanWorld.World+1+i%2)%3,kind);
                (job.Id,job.Slot,job.LoadedOnce)=(Guid.NewGuid().ToString("N"),i,true);
                int row=i%Bay.Rows, away=i/Bay.Rows;
                if(hands && i==0) { (job.Stage,job.Carrier)=(FreightStage.Carried,game.FreightPeer); continue; }
                if(hung) { (job.Stage,job.Bed,job.Haul,job.Rest)=(FreightStage.Slung,i,1,new Vector3(-2.5f,Bay.Ground+.18f,0)); continue; }
                var random=new System.Random(i*31);
                float off=(float)random.NextDouble()-.5f;
                job.Stage=FreightStage.Ground;
                job.Spot=game.Ashore(new Pose(new(Bay.Side*(Bay.Flank+.5f+.36f*away),0,Bay.Row(row)+.09f*off),Quaternion.Euler(0,90+24*off,0)));
            }
            Require(game.Manifest.Restore(jobs,2000,0),"the cases are written down");
        }

        static IEnumerable<Shipment> Jobs() { for(int i=0;i<game.Manifest.Capacity;i++) if(game.Manifest[i] is { } job) yield return job; }
        static string Tally() => string.Join(" ",Jobs().GroupBy(j=>j.Stage).Select(g=>g.Key+" "+g.Count()));

        static void Watch(float x,float y,float z,float tx,float ty,float tz)
        {
            // Height over level ground.
            Page(false);
            (Onlooker.On,Onlooker.Eye,Onlooker.At)=(true,new(x*-Bay.Side,Bay.Ground+y,z),new(tx*-Bay.Side,Bay.Ground+ty,tz));
        }

        // So many seconds, with a picture every few frames.
        static IEnumerator Film(string name,float seconds,int every,Func<bool> until=null)
        {
            // The focused loading check needs a few stills. Keep the full sequence for filming.
            if(only is "power-slings-all" or "power-slings-one") every=30;
            for(int i=0;i<seconds*30;i++)
            {
                yield return frames(1);
                Overhear();
                if(i%every==0) Snap($"{name}-{film++:000}");
                if(until?.Invoke()==true) break;
            }
        }

        static string heard="";
        static void Overhear()
        {
            if(game.Message==heard) return;
            heard=game.Message;
            if(!string.IsNullOrEmpty(heard)) Say($"she says '{heard}'");
        }

        static IEnumerator Beside(float z)
        {
            Onlooker.On=false;
            Page(true);
            place(new Vector3(Bay.Side*(Bay.Flank+1.75f),0,z),0);
            yield return frames(15);
            yield return Aim(new Vector3(Bay.Side*(Bay.Flank-.7f),Bay.Rim-.02f,z));
            yield return frames(3);
        }

        static IEnumerator One()
        {
            Lay(1,true);
            var nav=game.GetComponent<Instruments>();
            place(new Vector3(Bay.Side*(Bay.Flank+8),0,.15f),0);
            yield return frames(15);
            Require(nav.FreightPin(out var marker,out var label) && label=="SLINGS" &&
                marker.x*Bay.Side>=Bay.Flank,"a carried box leads to the loading side from afar");
            yield return Beside(marker.z);
            Require(nav.FreightPin(out var near,out _) && (near-marker).sqrMagnitude<.001f,
                "the marker still points to the same free row up close");
            yield return Aim(near);
            yield return frames(3);
            Require(game.AimingAtFreight(0),"the E prompt replaces the pin at the marked row");
            Say($"with a box in hand: prompt '{game.Prompt}'");
            yield return hold("slings-prompt");
            Snap("slings-hands");
            yield return Tap(Key.E);
            var job=Jobs().First();
            Require(job.Stage==FreightStage.Slung,"E gives the box to the slings, says "+game.Message);
            Watch(-4.1f,.95f,1.9f,-1.3f,.42f,.1f);
            int from=film;
            float since=Time.time;
            yield return Film("one",6,2,()=>job.Haul>=1);
            Say($"one box in {Time.time-since:F2} s, bed {job.Bed}");
            Require(job.Haul>=1,"the box is in");
            yield return Film("one",1.6f,2);
            Watch(-3.1f,.28f,1.3f,0,.42f,.15f);
            yield return frames(20);
            Snap("slings-one-below");
            Say($"mass {game.Mass.CargoKg:F0} kg of cargo, list {game.Mass.List*1000:F2} mm, trim {game.Mass.Trim*1000:F2} mm");
            yield return Beside(marker.z);
            Say($"at the row with a box: prompt '{game.Prompt}'");
            Snap("slings-drop-prompt");
            yield return Tap(Key.E);
            Require(job.Leaving,"E lets it down, says "+game.Message);
            // He has to step back, or it waits for him.
            Watch(-4.1f,.95f,1.9f,-1.3f,.42f,.1f);
            place(new Vector3(Bay.Side*(Bay.Flank+2.6f),0,3),0);
            since=Time.time;
            yield return Film("out",7,2,()=>job.Stage==FreightStage.Ground);
            Say($"out again in {Time.time-since:F2} s, {Tally()}");
            Require(job.Stage==FreightStage.Ground,"the box stands beside her");
            yield return Film("out",1.4f,2);
            place(new Vector3(Bay.Side*(Bay.Flank+1.6f),0,.6f),0);
            Onlooker.On=false;
            yield return frames(15);
            Require(job.Spot.Locate(game,out var stands),"it has a place");
            yield return Aim(stands.position);
            yield return frames(3);
            Say($"at the box: prompt '{game.Prompt}'");
        }

        // The plate beside the door, from the ground before it.
        static IEnumerator Plate(string word)
        {
            Onlooker.On=false;
            Page(true);
            var plate=Array.Find(game.Model.Rig.Plan.touchPlates,p=>Array.IndexOf(p.fields,word)>=0);
            Require(plate!=null,$"a plate for {word} is fitted");
            var at=plate.center+Vector3.Cross(plate.normal,plate.up).normalized*(plate.fields[0]==word ? -.036f : .036f);
            place(new Vector3(at.x+plate.normal.x*1.15f,0,at.z+.25f),0);
            yield return frames(15);
            yield return Aim(at);
            yield return frames(3);
            Say($"at the plate: prompt '{game.Prompt}'");
            Snap("plate-"+word.Replace(' ','-'));
            yield return Tap(Key.E);
            yield return frames(4);
            Snap("plate-"+word.Replace(' ','-')+"-pressed");
        }

        static IEnumerator All()
        {
            Lay(16);
            yield return Beside(.15f);
            Say($"sixteen beside her, empty hands: prompt '{game.Prompt}'");
            Snap("slings-all-prompt");
            float before=game.Local.Position.y;
            yield return Plate("slings in");
            Require(Slings.Working==1,"E starts loading at the hatch plate");
            place(new Vector3(Bay.Side*(Bay.Flank+3.2f),0,3),0);
            Watch(-5.6f,1.9f,3.4f,-1.0f,.35f,-.1f);
            float since=Time.time;
            yield return Film("all",40,3,()=>Slings.Working==0 && !Slings.Moving);
            Say($"sixteen in {Time.time-since:F1} s, {Tally()}, {game.Mass.CargoKg:F0} kg");
            Require(Jobs().Count(j=>j.Stage==FreightStage.Slung && j.Haul>=1)==16,"all sixteen hang");
            yield return Film("all",1.6f,3);
            Say($"she sank {(before-game.Local.Position.y)*1000:F0} mm");
            Watch(-3.3f,.22f,2.4f,0,.45f,-.1f);
            yield return frames(20);
            Snap("slings-all-below");
            Watch(-3.0f,.9f,.2f,-.2f,.35f,-.2f);
            yield return frames(20);
            Snap("slings-all-side");
        }

        static IEnumerator Out()
        {
            yield return Plate("slings out");
            Require(Slings.Working==-1,"E starts unloading at the hatch plate");
            place(new Vector3(Bay.Side*(Bay.Flank+3.2f),0,3),0);
            Watch(-5.6f,1.9f,3.4f,-1.0f,.35f,-.1f);
            float since=Time.time;
            yield return Film("down",40,3,()=>Slings.Working==0 && !Slings.Moving);
            Say($"let down in {Time.time-since:F1} s, {Tally()}, says '{game.Message}'");
            yield return frames(30);
            Snap("slings-all-out");
            Require(Jobs().Count(j=>j.Stage==FreightStage.Ground && j.Spot.Locate(game,out var spot) &&
                spot.position.x*Bay.Side>Bay.Flank)==16,"all sixteen stand beside her");
        }

        static void Seat(Expedition.Station seat) => typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{seat});

        static IEnumerator LiftOff()
        {
            Onlooker.On=false;
            Stand(new Vector3(game.Hull.Deck.HelmExit.x,.06f,game.Hull.Deck.HelmExit.z));
            yield return frames(10);
            Seat(Expedition.Station.Helm);
            yield return frames(60);
            if(!game.EngineOn) yield return Tap(Key.I);
            for(int i=0;i<500 && !game.DriveReady;i++) yield return frames(1);
        }

        static IEnumerator Fly()
        {
            Lay(17,false,true);
            var jobs=game.Manifest.Snapshot();
            // Sixteen hang, one more is on its way when she goes.
            jobs[15].Haul=.55f;
            jobs[16]=null;
            Require(game.Manifest.Restore(jobs,2000,0),"written down");
            yield return LiftOff();
            Watch(-5.2f,.75f,2.2f,-.6f,.75f,0);
            game.Manifest[15].Haul=.5f;
            press(new[]{Key.Space});
            yield return frames(1);
            game.Manifest[15].Haul=.5f;
            press(new[]{Key.Space});
            for(int i=0;i<200 && !game.Aloft;i++) { game.Manifest[15].Haul=.5f; yield return frames(1); }
            yield return frames(3);
            Say($"off the ground: last at {game.Manifest[15].Haul:F2}, says '{game.Message}'");
            yield return Film("fly",5,3);
            press(Array.Empty<Key>());
            Say($"up {game.Local.Position.y:F1} m, {Tally()}, last at {game.Manifest[15]?.Haul:F2}, says '{game.Message}'");
            press(new[]{Key.X});
            yield return Film("fly",6,3);
            press(Array.Empty<Key>());
            Say($"after a calm while {Tally()}, last at {game.Manifest[15]?.Haul:F2}, lift {game.Mass.Lift:F2}, cargo {game.Mass.CargoKg:F0} kg");
            Watch(-6.5f,-.6f,3.2f,0,.6f,0);
            yield return frames(20);
            Snap("slings-flying");
        }

        // Down hard, from so high that her legs give.
        static IEnumerator Hard(float speed)
        {
            Lay(16,false,true);
            yield return LiftOff();
            Watch(-6.5f,1.6f,3.2f,0,.6f,0);
            float sat=game.Local.Position.y;
            var fall=new Vector3(speed>10 ? 8 : 2,-speed,0);
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,sat+4,fall);
            // The engines would catch her.
            for(int i=0;i<200 && game.Local.Position.y>sat+.25f;i++)
            {
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y,fall);
                yield return frames(1);
                Overhear();
                if(i%4==0) Snap($"hard{speed:F0}-{film++:000}");
            }
            yield return Film($"hard{speed:F0}",3,5);
            yield return frames(60);
            Snap($"slings-hard-{speed:F0}");
            Say($"down at {speed} m/s: {Tally()}, legs {game.damage.LegsIntact}, hull {game.damage.Integrity:F0}, says '{game.Message}', conditions {string.Join(" ",Jobs().Select(j=>j.Condition.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)))}");
            Seat(Expedition.Station.Walking);
            yield return frames(30);
        }

        // What a second player gets: the cases as text, only when their revision moved, and slings of
        // his own copy of the ship, here 7 m abeam of the real one.
        static IEnumerator Friend()
        {
            Lay(8);
            var root=new GameObject("Friend").transform;
            root.SetParent(game.weather.transform,false);
            root.localPosition=new(Bay.Side*7,0,0);
            var his=new LoadSlings(root,Bay,false);
            var mirror=new CourierManifest();
            var sent=new Dictionary<string,int>();
            float worst=0, late=0;
            int letters=0, most=0;
            place(new Vector3(Bay.Side*(Bay.Flank+3.2f),0,5),0);
            Watch(-13,2.1f,5.2f,-4.5f,.3f,0);
            yield return frames(5);
            Require(Slings.All(1),"she begins");
            for(int i=0;i<420;i++)
            {
                bool news=false;
                if(i%2==0) foreach(var job in Jobs()) if(!sent.TryGetValue(job.Id,out int r) || r!=job.Revision) { news=true; sent[job.Id]=job.Revision; }
                if(news)
                {
                    var copies=Jobs().Select(j=>JsonUtility.ToJson(j.Copy())).ToArray();
                    most=Mathf.Max(most,copies.Max(c=>System.Text.Encoding.UTF8.GetByteCount(c)));
                    Require(mirror.Restore(copies.Select(c=>JsonUtility.FromJson<Shipment>(c)).ToArray(),0,0),"news "+letters++);
                }
                his.Show(game,mirror,Time.deltaTime,false);
                yield return frames(1);
                foreach(var job in Jobs())
                {
                    if(job.Stage!=FreightStage.Slung) continue;
                    var a=root.Find("Slings").Cast<Transform>().Count(t=>t.name.StartsWith("Slung"));
                    late=Mathf.Max(late,Jobs().Count(j=>j.Stage==FreightStage.Slung)-a);
                    break;
                }
                if(i%30==10) Snap($"friend-{i:000}");
            }
            foreach(var job in Jobs()) if(mirror[job.Slot] is { } other) worst=Mathf.Max(worst,Mathf.Abs(job.Haul-other.Haul));
            Say($"a friend had {letters} letters of cargo, the longest case {most} bytes of 2048, at most {late:F0} cases behind, in the end {worst:F2} apart");
            Require(mirror.Snapshot().Count(j=>j is { Stage:FreightStage.Slung, Haul:>=1 })==8,"he sees all eight hang");
            his.Dispose();
        }

        static IEnumerator Kept()
        {
            Lay(6,false,true);
            var jobs=game.Manifest.Snapshot();
            (jobs[5].Haul,jobs[5].Leaving)=(.6f,true);
            game.Manifest.Restore(jobs,2000,0);
            yield return frames(2);
            var record=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
            Require(record.Cargo.Count(j=>j.Stage==FreightStage.Slung)==6,"a save keeps the slings");
            Require(new CourierManifest().Restore(record.Cargo,record.Credits,record.Focus),"and is read again");
            var wrong=record.Cargo[0];
            wrong.Bed=99;
            Require(!new CourierManifest().Restore(record.Cargo,record.Credits,record.Focus),"a place that is not there is refused");
        }

        static IEnumerator TankTerminal(Shipment job,bool fill)
        {
            var terminal=game.Depot.Terminal(job.Slot);
            Require(terminal,"terminal on the surface");
            var x=game.Depot.Across(job.Slot);
            var step=terminal.TransformPoint(x,0,-1.7f);
            place(new Vector3(step.x,0,step.z),0);
            yield return frames(20);
            yield return Aim(terminal.TransformPoint(x,1.06f,-.44f));
            yield return frames(4);
            Say($"tank at terminal: '{game.Prompt}'   hatch clear {Slings.PillowSpot(out var pos,job)}   at {pos.position}");
            Snap(fill?"tank-issue":"tank-deliver");
            Require(game.Depot.CanReach(game.transform.position,job.Slot,job.Id),"front of tank terminal is accessible");
            yield return Tap(Key.E);
            Require(job.Stage==(fill?FreightStage.Filling:FreightStage.Draining),"E at the terminal started the transfer, "+game.Prompt);
        }

        static void TankCopy(Shipment job)
        {
            var save=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
            // Batch pilots never write a real flight, so provide the surveyed
            // dry landing that a normal autosave would have captured.
            save.Port=new Mooring { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius,
                North=game.SurfaceAngle*OceanWorld.Radius, Deck=game.Local.Position.y, Pose=game.Rotation };
            Require(save.Valid() && save.Version==JourneyRecord.Schema,$"flight record validates at {job.Stage} / {job.Grams} g");
            var mirror=new CourierManifest();
            var wire=JsonUtility.ToJson(job.Copy());
            Require(System.Text.Encoding.UTF8.GetByteCount(wire)<=2048,"fits the crew record");
            Require(mirror.Restore(save.Cargo,save.Credits,save.Focus) && mirror.Focus.Grams==job.Grams && mirror.Focus.Stage==job.Stage,"saved stage and grams survive restore");
            var copy=JsonUtility.FromJson<Shipment>(wire);
            Require(mirror.Restore(new[]{copy},0,job.Slot) && mirror.Focus.Kilograms==job.Kilograms && mirror.Focus.Haul==job.Haul,"pilot mirror has the same sling position and mass");
            copy.Grams=1200001;
            Require(!mirror.Restore(new[]{copy},0) && mirror.Focus.Grams==job.Grams,"an overweight transfer is rejected atomically");
            if(job.Stage!=FreightStage.Slung) return;
            var box=CourierManifest.Offer(job.Origin,job.Destination,FreightKind.Dispatch);
            (box.Slot,box.Id,box.Stage,box.Bed,box.LoadedOnce)=(1,Guid.NewGuid().ToString("N"),FreightStage.Slung,7,true);
            Require(!mirror.Restore(new[]{job,box},0) && !mirror.Restore(new[]{box,job},0),"a case and tank cannot share the slings");
        }

        static IEnumerator ChooseTank(Vector2 point)
        {
            var state=new MouseState { position=point };
            InputSystem.QueueStateEvent(Mouse.current,state.WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return frames(1);
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=point });
            InputSystem.Update();
            yield return frames(3);
        }

        static IEnumerator TankMarket()
        {
            Onlooker.On=false;
            Page(true);
            Stand(new Vector3(game.Hull.Deck.HelmExit.x,.06f,game.Hull.Deck.HelmExit.z));
            yield return frames(10);
            Seat(Expedition.Station.Helm);
            yield return frames(60);
            var map=game.Map;
            game.Map.SetCourse(game,OchreStorms.World);
            yield return Tap(Key.M);
            yield return frames(5);
            Require(map.Open && StarMap.AtHelm(game),"orders are available at the helm");
            if(map.SelectedWorld!=OchreStorms.World)
            {
                var label=map.WorldLabel(OchreStorms.World);
                yield return ChooseTank(label.width>0?label.center:map.WorldPixel(OchreStorms.World));
            }
            yield return ChooseTank(map.FreightButton.center);
            Require(map.FreightOpen && map.SelectedWorld==OchreStorms.World,"opened the tank market");
            Snap("tank-market");
            yield return ChooseTank(map.OfferButton(FreightKind.Pillow).center);
            Snap("tank-booked");
            Require(game.Manifest.Focus is { Kind:FreightKind.Pillow, Stage:FreightStage.Pickup },"the tank row reserves a physical order");
        }

        static IEnumerator StarterTank()
        {
            yield return Tap(Key.M);
            game.Equip(true);
            Require(!game.Outside && game.Poor && game.Home.Ledger.Stock(game.FreightPeer)==180,"pilot at the helm with the starter stock");
            foreach(int world in new[]{0,OchreStorms.World})
            {
                bool oil=world==0;
                int kind=Pillow.Kind(world);
                var cargo=CourierManifest.Offer(world,oil?OchreStorms.World:0,FreightKind.Pillow);
                cargo.Id=Guid.NewGuid().ToString("N");
                (cargo.Stage,cargo.LoadedOnce,cargo.Haul,cargo.Grams)=(FreightStage.Slung,true,1,Pillow.Batch(kind));
                Require(cargo.Grams==(oil?498000:720000) && Pillow.Capacity(kind)==(oil?830000:1195000),"underfilled dispatch leaves room in the tank");
                Require(game.Manifest.Restore(new[]{cargo},1000),"sealed batch in the slings");
                var mass=game.Mass;
                double r=OceanWorld.RadiusOf(world), pull=BinarySystem.Mu(world)/(r*r);
                Say($"starter {OceanWorld.Name(world)}  load {mass.LoadKg:F1} kg, cargo {mass.CargoKg:F1}, cells {mass.CellKg:F1}, pack and stores {mass.StoreKg:F1}, lift {mass.Lift:F2} vs {pull:F2}");
                Require(mass.RatedKg==1000 && mass.CargoKg==cargo.Kilograms && mass.LoadKg<=mass.RatedKg && mass.Lift>pull,"departure inside the Swift rating on "+OceanWorld.Name(world));
            }
            if(!game.EngineOn) yield return Tap(Key.I);
            for(int i=0;i<500 && !game.DriveReady;i++) yield return frames(1);
            float deck=game.Local.Position.y;
            press(new[]{Key.Space});
            for(int i=0;i<260 && game.Local.Position.y<deck+4;i++) yield return frames(1);
            press(Array.Empty<Key>());
            Require(game.Aloft && game.Local.Position.y>deck+3 && game.Mass.CargoKg==725,"Swift lifted with brine aboard");
        }

        static void OldCargo()
        {
            var ledger=new CourierManifest();
            var dispatch=CourierManifest.Offer(0,OchreStorms.World,FreightKind.Dispatch);
            dispatch.Id=Guid.NewGuid().ToString("N");
            var ore=new Shipment { Id=Guid.NewGuid().ToString("N"), Name=Shipment.OreBox, Slot=1, Origin=-1, Destination=-1,
                Kind=FreightKind.Ore, Stage=FreightStage.Slung, Bed=3, Haul=1, Condition=0, LoadedOnce=true };
            Require(ore.Take(Stuff.Lump(Matter.Quartz,.5f))==1,"one quartz lump in a printed ore box");
            var old=Journey.Portrait(game);
            old.Port=new Mooring { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius,
                North=game.SurfaceAngle*OceanWorld.Radius, Deck=game.Local.Position.y, Pose=game.Rotation };
            foreach(int version in new[]{11,12})
            {
                old.Version=version;
                old.Cargo=version==11?new[]{dispatch}:new[]{dispatch,ore};
                var json=JsonUtility.ToJson(old).Replace("\"Grams\":0,","");
                var prior=JsonUtility.FromJson<JourneyRecord>(json);
                Require(prior.Valid() && ledger.Restore(prior.Cargo,prior.Credits,0) &&
                    ledger.Focus.Kilograms==dispatch.Kilograms && ledger.Focus.Grams==0 &&
                    (version==11 || ledger[1].Own && ledger[1].Filled==1 && ledger[1].Kilograms==8),
                    $"schema {version} freight without a liquid field is unchanged");
            }
        }

        static IEnumerator Tank()
        {
            Require(game.Hull==ShipType.Swift && OceanWorld.World==0,"Swift on Vesper");
            OldCargo();
            var ledger=game.Manifest;
            float tare=game.Mass.CargoKg;
            Require(ledger.Accept(game,OchreStorms.World,FreightKind.Pillow),"reserve an oil tank through the depot: "+ledger.Message);
            var job=ledger.Focus;
            Require(job.Kilograms==503 && job.Grams==0 && !ledger.Accept(game,OchreStorms.World,FreightKind.Pillow),"correct sealed weight and no duplicate dispatch");
            yield return frames(28);
            yield return TankTerminal(job,true);
            Require(game.Mass.CargoKg==tare && !ledger.Cancel(game,job.Slot),"no airborne weight or cancellation during pumping");
            for(int i=0;i<4;i++) ledger.PumpFreight(game,1);
            yield return frames(3);
            TankCopy(job);
            Watch(-6.2f,1.42f,3.45f,-3.15f,.5f,0);
            yield return frames(5);
            Snap("tank-filling");
            for(int i=0;i<10;i++) ledger.PumpFreight(game,1);
            yield return frames(5);
            Require(job.Stage==FreightStage.Ground && job.Grams==498000 && game.Mass.CargoKg==tare,"600 L of oil sealed beside Swift");
            Require(!ledger.Act(game,job.Slot,FreightAction.Lift,game.FreightPeer),"hands cannot lift a loaded tank");
            TankCopy(job);
            Snap("tank-ready");
            yield return Plate("slings in");
            Watch(-5.5f,.88f,2.2f,-1.9f,.48f,-.15f);
            for(int i=0;i<360 && job.Haul<.48f;i++) yield return frames(1);
            Say($"tank in transit   {job.Stage}   {job.Haul:F2}   mass {game.Mass.CargoKg:F2} kg");
            Require(job.Stage==FreightStage.Slung && job.Haul>=.48f && game.Mass.CargoKg==tare+503,"the winches carry one tank, not four");
            TankCopy(job);
            int runners=0;
            var slings=GameObject.Find(game.Hull.Name+" cargo/Slings").transform;
            foreach(Transform row in slings)
            {
                if(row.name!="Sling frame") continue;
                var tip=row.Find("Sling slide end");
                foreach(Transform runner in row)
                {
                    if(runner.name!="Sling runner" || !runner.gameObject.activeSelf) continue;
                    runners++;
                    Require(runner.localPosition.x+.037f<=tip.localPosition.x+.85f,"the outer runner remains supported by the telescoping rail");
                }
            }
            Require(runners==4,"each lifting eye has a runner");
            Snap("tank-winch");
            for(int i=0;i<300 && (job.Haul<1 || Slings.Moving);i++) yield return frames(1);
            Require(job.Haul==1 && Slings.Free(0)<0,"one tank fills every row");
            TankCopy(job);
            place(new Vector3(7,0,12),0);
            Watch(-3.4f,.3f,1.75f,0,.51f,-.1f);
            yield return frames(18);
            Snap("tank-slung");
            yield return Plate("slings out");
            Watch(-5.7f,1.35f,3.4f,-2f,.66f,-.15f);
            for(int i=0;i<420 && job.Stage!=FreightStage.Ground;i++) yield return frames(1);
            Say($"tank down   {job.Stage}   {job.Grams} g   ship cargo {game.Mass.CargoKg} kg");
            Require(job.Stage==FreightStage.Ground && job.Grams==498000 && game.Mass.CargoKg==tare,"set down intact with no residual weight");
            Require(!ledger.Act(game,job.Slot,FreightAction.Deliver,game.FreightPeer),"cannot drain at the wrong depot");
            TankCopy(job);
            Snap("tank-lowered");

            // The return leg exercises the receiver here, without a second
            // planet or a lengthy warp in this focused cargo test.
            var back=CourierManifest.Offer(OchreStorms.World,0,FreightKind.Pillow);
            back.Id=Guid.NewGuid().ToString("N");
            (back.DropEast,back.DropNorth,back.LoadedOnce,back.Spot)=(job.PickupEast,job.PickupNorth,true,job.Spot);
            (back.Grams,back.Stage)=(720000,FreightStage.Ground);
            int wallet=ledger.Credits;
            Require(ledger.Restore(new[]{back},wallet) && Mathf.Abs(ledger.Focus.Kilograms-725)<.001f,"brine respects mass limit including tare");
            job=ledger.Focus;
            Onlooker.On=false;
            yield return frames(26);
            yield return TankTerminal(job,false);
            for(int i=0;i<6;i++) ledger.PumpFreight(game,1);
            TankCopy(job);
            Require(ledger.Credits==wallet && job.Grams>0 && job.Grams<720000,"no early credit");
            Watch(-6.1f,1.82f,3.74f,-3.1f,.58f,-.12f);
            yield return frames(3);
            Snap("tank-draining");
            for(int i=0;i<18;i++) ledger.PumpFreight(game,1);
            Require(ledger.Count==0 && ledger.Credits==wallet+job.Value && game.Mass.CargoKg==tare,"receiver pays once after draining");
            Say($"PASS tank oil 498000 g, brine 720000 g, paid {job.Value} once");
        }

        static IEnumerator Slung()
        {
            Page(true);
            game.gameObject.AddComponent<Onlooker>();
            yield return frames(5);
            Require(Slings!=null,"she has slings");
            // Down again with the sun on the side where the boxes come in.
            var sun=game.Sun.Direction;
            game.Local.ManualEntry(game.Latitude+90/OceanWorld.Radius,game.SurfaceAngle,game.Local.Position.y+5,Vector3.zero);
            game.StopTurn(Quaternion.Euler(0,Mathf.Atan2(sun.x,sun.z)*Mathf.Rad2Deg-90*Bay.Side+20,0));
            yield return frames(20);
            if(!game.GearDown) yield return Tap(Key.L);
            for(int i=0;i<600 && game.Hovering;i++) { if(i==40) press(new[]{Key.C}); yield return frames(1); }
            press(Array.Empty<Key>());
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return frames(60);
            Say($"down again {!game.Hovering}, sun {Quaternion.Inverse(game.Rotation)*game.Sun.Direction}");
            yield return frames(20);
            Say($"{game.Hull.Name}, {Bay.Count} places, deck at {game.Local.Position.y:F2}");
            string part=only.Length>12 ? only[13..] : "";
            if(part=="pillow") { yield return Tank(); yield return TankMarket(); yield return StarterTank(); }
            if(part is "" or "one") yield return One();
            if(part is "" or "all") { yield return All(); yield return Out(); }
            if(part is "" or "save") yield return Kept();
            if(part is "" or "friend") yield return Friend();
            if(part is "" or "fly") yield return Fly();
            if(part is "hard") { yield return Hard(3); yield return Hard(7); yield return Hard(13); }
            Onlooker.On=false;
        }
    }
}
#endif
