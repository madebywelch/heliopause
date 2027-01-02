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
    // Drawing rooms in steel and closing them, with the keys and the mouse that a
    // player has. home-frame checks every step, home-mend what goes wrong while drawing, home-count
    // counts presses and seconds, home-grating walks towards a steel floor, home-close closes a house of 200 parts and times it, home-steel takes the pictures.
    public static partial class HomeViews
    {
        static void Pointer(bool down,Vector2 travel=default)
        {
            var state=new MouseState { delta=travel };
            if(down) state=state.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(Mouse.current,state);
            InputSystem.Update();
        }

        // Input is stepped by hand, so what goes down is new until it is sent once more.
        static IEnumerator Down(params Key[] keys) { press(keys); yield return frames(1); press(keys); }
        static IEnumerator Push() { Pointer(true); yield return frames(1); Pointer(true); }

        // Hold Q, turn the page, push the mouse towards the part, let go.
        static IEnumerator Take(HomeKind kind,params Key[] with)
        {
            HomeWheel.Find(kind,out int page,out int place);
            press(with.Append(Key.Q).ToArray());
            yield return frames(1);
            Require(game.Build.Choosing,"Q opens the wheel");
            for(int i=0;i<HomeWheel.Pages.Length && game.Build.Wheel.Page!=page;i++) yield return Click();
            float way=place*Mathf.PI*2/HomeWheel.Places;
            for(int i=0;i<3;i++) { Pointer(false,new Vector2(Mathf.Sin(way),Mathf.Cos(way))*30); yield return frames(1); }
            Pointer(false);
            Require(game.Build.Wheel.Choice==kind,$"the wheel offers {HomeWheel.Name(kind)}");
            press(with);
            yield return frames(1);
            Require(game.Build.Kind==kind,$"and gives {HomeWheel.Name(kind)}");
        }

        // Press at one point, look to the other, let go.
        static IEnumerator Draw(Vector3 from,Vector3 to,int slow=6)
        {
            yield return Aim(from);
            yield return frames(3);
            Require(game.Build.Ready,$"a room may begin here, {game.Build.Why} {game.Build.Note}");
            yield return Push();
            for(int i=1;i<=slow;i++) { Look(Vector3.Lerp(from,to,i/(float)slow)); yield return frames(1); }
            yield return frames(2);
        }
        static IEnumerator Drop()
        {
            Pointer(false);
            yield return frames(2);
        }

        static int FrameBars => game.Pack.Store.Holds(Tool.Steel)+game.Stores.Holds(Tool.Steel);

        static void SupplyFrames(int steel)
        {
            while(FrameBars>steel && game.Stores.Take(Tool.Steel)) { }
            game.Stores.Put(Tool.Steel,steel-FrameBars,-1);
            Require(FrameBars==steel,"steel for drawing rooms");
        }

        static IEnumerator Steel()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,1200);
            game.Pack.Reset();
            SupplyFrames(200);
            var anchor=Find(3,2,1.2f,0,0);
            var draft=new HomeSite { Anchor=anchor };
            place(World(draft,new Vector3(3,0,-5.2f)),0);
            yield return Settle(30);
            yield return Tap(Key.Digit8);
            Require(game.Build.Kind==HomeWheel.Room,"the builder comes with a room in the hand");
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            only+=",home-frame-draw,home-frame-stands,home-frame-inside,home-frame-short,home-frame-half,home-frame-closed,home-frame-room";
            // A room that is given up costs nothing.
            Vector3 a=World(draft,new Vector3(0,-.2f,0)), b=World(draft,new Vector3(6,-.2f,3));
            yield return Draw(a,b);
            yield return Tap(Key.Z);
            yield return Drop();
            Require(Ledger.Sites.Count==0 && Ledger.Stock(0)==1200,"Z gives up a room before it is set");
            yield return Draw(a,b,20);
            Require(game.Build.Size==(3,2) && game.Build.Card=="3 x 2 cells    5 steel per frame    840 blocks + 110 steel total",$"the card says what the room will take, {game.Build.Card}");
            yield return hold("home-frame-draw");
            yield return Drop();
            Require(Ledger.Sites.Count==1 && Ledger.Sites[0].Parts.Count==22 && Ledger.Stock(0)==1200 && FrameBars==90,"letting go sets 22 frames for 110 kg");
            var site=Ledger.Sites[0];
            yield return frames(60);
            yield return Tap(Key.Z);
            yield return frames(3);
            Require(Ledger.Sites.Count==0 && Ledger.Stock(0)==1200 && FrameBars==200,"and one press takes all of it back");
            yield return Draw(a,b);
            yield return Drop();
            site=Ledger.Sites[0];
            yield return frames(45);
            // Windows and a door for walls, still in steel and for nothing.
            IEnumerator Swap(HomeKind kind,params ushort[] walls)
            {
                yield return Take(kind);
                foreach(ushort wall in walls)
                {
                    yield return Aim(World(site,HomeShape.Centre(wall)+Vector3.up*1.2f));
                    yield return frames(2);
                    Require(game.Build.Ready && game.Build.Price.Kg==0,$"a {kind} frame for a wall frame costs nothing, {game.Build.Why} {game.Build.Note}");
                    yield return Click();
                    yield return frames(3);
                    Require(site.Parts[wall].Kind==kind && site.Parts[wall].Framed,$"and stands where the look ended");
                }
            }
            yield return Swap(HomeKind.Door,K(1,0,0,2));
            yield return Swap(HomeKind.Window,K(0,0,0,2),K(2,0,0,2));
            // The first look goes through the steel in front and ends on it. From inside the far wall is the next one.
            yield return Walk(site,new Vector3(3,1.5f,.2f),1.2f);
            var feet=game.Home.Into(site,game.transform.position);
            Require(feet.z>-1.1f && Mathf.Abs(feet.y)<.15f,$"a boot goes through the frame of the door and stands on the grating, {feet:F2}");
            yield return Swap(HomeKind.Window,K(1,2,0,2));
            yield return frames(20);
            yield return hold("home-frame-inside");
            Require(site.StandingKg==110 && Ledger.Stock(0)==1200 && FrameBars==90 && site.Rooms.Count==0 && !game.Home.Indoors,"nothing of that has cost anything, and it holds no air");
            game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
            yield return Settle(200);
            Debug.Log($"LOOK home rain in a frame: sheltered {game.Exposure.Sheltered}, rain {game.weather.LocalAir.Rain:F2}");
            Require(!(game.weather.LocalAir.Rain>.02f) || !game.Exposure.Sheltered,"rain falls through the steel of the roof");
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Settle(60);
            // Closing by itself: no aim, and it stops where the stock does.
            Ledger.Provision(0,500);
            Look(World(site,new Vector3(3,1.6f,8)));
            yield return Down(Key.E);
            for(int i=0;i<400 && !game.Build.ShowingShortage(site);i++) yield return frames(1);
            int waits=site.Waiting(out _), due=site.Owed.Blocks;
            Require(waits is >6 and <20 && game.Message.StartsWith($"{due-Ledger.Stock(0)} blocks missing. {waits} frames wait. ") &&
                game.Message.Contains("SITE") && game.Message.Contains("Helm map > Ship") &&
                game.Message.EndsWith("10 crates (300 blocks) for 360 cr"),$"the shortage points to the block offer, {game.Message}");
            yield return hold("home-frame-short");
            press(Array.Empty<Key>());
            yield return frames(3);
            yield return View("home-frame-half",site,new Vector3(-5.6f,2.9f,-6.6f),new Vector3(3,.9f,1.6f),54,false);
            Ledger.Provision(0,1200);
            float began=Time.time;
            yield return Down(Key.E);
            while(site.Waiting(out _)>0 && Time.time-began<20) yield return frames(1);
            float took=Time.time-began;
            press(Array.Empty<Key>());
            Require(site.Waiting(out _)==0 && took<waits*.15f+.8f,F($"{waits} frames close in {took:F1} s around the player"));
            yield return frames(40);
            Require(site.Rooms.Count==1 && game.Home.Indoors && !game.OnSuit,"the last panel holds the air and the visor is open");
            Require(site.StandingKg==975 && Ledger.Stock(0)==1200-due,"for the weight that the card has told");
            yield return hold("home-frame-room");
            // Everything that E has closed goes back to steel.
            yield return Tap(Key.Z);
            yield return frames(6);
            Require(site.Waiting(out _)==waits && Ledger.Stock(0)==1200,"Z opens what E has just closed");
            yield return Down(Key.E);
            for(int i=0;i<300 && site.Waiting(out _)>0;i++) yield return frames(1);
            press(Array.Empty<Key>());
            yield return frames(30);
            // On a door E opens it, whatever is in the hand.
            yield return Walk(site,new Vector3(3,1.5f,-1.5f),1.9f);
            yield return Aim(World(site,new Vector3(3,1.2f,-1.5f)));
            yield return Tap(Key.E);
            yield return frames(30);
            Require(game.Home.Of(site).Doors[0].Aperture>.9f && site.Waiting(out _)==0,"on a door E opens the door");
            game.Pack.Stow();
            yield return View("home-frame-closed",site,new Vector3(-5.6f,2.9f,-6.6f),new Vector3(3,.9f,1.6f),54,false);
            // One more cell, drawn beside the house. The wall between them stays.
            Ledger.Provision(0,1200);
            place(World(site,new Vector3(-3,0,-5)),0);
            yield return Settle(30);
            yield return Tap(Key.Digit8);
            yield return Take(HomeWheel.Room);
            yield return Aim(World(site,new Vector3(-3,-.1f,0)));
            yield return frames(3);
            Require(game.Build.Ready && game.Build.Card.StartsWith("1 x 1 cells    5 steel per frame    180 blocks + 25 steel"),$"one more cell needs three walls, a deck and a roof, {game.Build.Card}");
            yield return Click();
            yield return frames(3);
            Require(site.Parts.Count==27 && !site.Parts[K(0,0,0,1)].Framed,"and leaves the wall of the house alone");
            // E held and a click: finished at once.
            yield return Take(HomeKind.Window);
            yield return Down(Key.E);
            yield return Aim(World(site,new Vector3(-3,1.2f,-1.5f)));
            yield return Click();
            yield return frames(2);
            Require(site.Parts[K(-1,0,0,2)] is { Kind:HomeKind.Window, Framed:false },"with E held a click sets it finished");
            yield return frames(90);
            press(Array.Empty<Key>());
            yield return frames(2);
            Require(site.Waiting(out _)==4,"and nothing else closes for as long as E is down");
            yield return Down(Key.E);
            for(int i=0;i<120 && site.Waiting(out _)>0;i++) yield return frames(1);
            press(Array.Empty<Key>());
            yield return frames(20);
            Require(site.Rooms.Count==2,"until it is pressed again");
            hud.enabled=false;
            Clear();
            Ledger.Provision(0,50000);
        }

        static int Inside(HomeSite site) => site.Parts.Values.Count(p=>HomeShape.Upright(p.Kind) && HomeShape.Beside(p.Key,0,out var a) && site.Parts.ContainsKey(a) && HomeShape.Beside(p.Key,1,out var b) && site.Parts.ContainsKey(b));
        static IEnumerator Fresh(int stock,Vector3 feet,int steel=200)
        {
            Clear();
            press(Array.Empty<Key>());
            Pointer(false);
            game.Pack.Reset();
            Ledger.Creative=false; // HomeViews starts in free flight. These rooms must charge for steel.
            SupplyFrames(steel);
            Ledger.Provision(0,stock);
            yield return frames(3);
            place(feet,0);
            yield return Settle(30);
            yield return Tap(Key.Digit8);
            yield return Take(HomeWheel.Room);
        }

        static IEnumerator MendFilm()
        {
            BinarySystem.Reset(0);
            game.Settings=new FlightSettings { music=0, hud=true };
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var draft=new HomeSite { Anchor=Find(4,4,1.4f,0,0,20,50) };
            yield return Fresh(70,World(draft,new Vector3(3,0,-5)),7);
            var floor=World(draft,new Vector3(0,-.2f,0));
            yield return Aim(floor);
            yield return frames(24);
            HomeSite site=null;
            ushort key=0;
            string last="";
            bool offer=false;
            yield return ArrayFilm("home-mend",576,i=>
            {
                if(i==122)
                {
                    site=Ledger.Sites.Single();
                    key=site.Parts.Keys.Single();
                    floor=World(site,HomeShape.Centre(key));
                    Look(floor);
                }
                if(i>=193 && i<=229)
                    Look(floor+Vector3.up*(6*Mathf.Sin((i-193)*Mathf.PI/36)));
                if(i==298)
                {
                    Require(site.Parts.Count==1 && FrameBars==2 && !game.Build.Keys.Contains("Hold click"),"refused retry leaves floor");
                    SupplyFrames(25);
                }
                if(i==365) Require(game.Build.Keys.Contains("Hold click to draw"),"steel restores draw");
                if(i==440) Require(site.Parts.Count==6 && site.Parts.ContainsKey(key) && FrameBars==0,"same floor and five new frames");
                if(i==456 || i==457) press(new[]{Key.E});
                if(i==490) press(Array.Empty<Key>());
                if(i<=414) Pointer(i is >=60 and <120 or >=171 and <178 or >=250 and <257 or >=365 and <414);
                offer|=game.Message.Contains("SITE") && game.Message.Contains("Helm map > Ship") && game.Message.Contains("300 blocks");
                string shown=$"{game.Build.Card} | {game.Build.Note} | {game.Build.Keys} | {game.Message}";
                if(last!=shown) Debug.Log($"LOOK mend {i} steel={FrameBars} parts={site?.Parts.Count} {shown}");
                last=shown;
            },quality:76);
            Require(offer && site.Waiting(out _) is >0 and <6,"holding E stops at the block offer");
        }

        // Rooms drawn too small, over steel, out of reach and with too little stock, and clicks that
        // come too fast.
        static IEnumerator Mended()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            BinarySystem.Reset(0);
            bool creative=Ledger.Creative;
            only+=",home-mend-first,home-mend-outline,home-mend-larger,home-mend-stands,home-mend-short,home-mend-door,home-mend-reach,home-mend-line";
            var anchor=Find(4,4,1.4f,0,0,20,50);
            var draft=new HomeSite { Anchor=anchor };
            Vector3 D(float x,float y,float z) => World(draft,new Vector3(x,y,z));
            yield return Fresh(5000,D(1.5f,0,-5));
            yield return Aim(D(0,-.2f,0));
            yield return frames(6);
            yield return hold("home-mend-first");
            yield return Draw(D(0,-.2f,0),D(3,-.2f,3));
            yield return Drop();
            yield return frames(45);
            var site=Ledger.Sites[0];
            Require(site.Parts.Count==16,$"two by two stands, {site.Parts.Count}");
            yield return Aim(World(site,new Vector3(1.5f,1,6)));
            yield return frames(4);
            yield return hold("home-mend-outline");
            // Through the bars, from the same corner, to a larger one.
            Vector3 S(float x,float y,float z) => World(site,new Vector3(x,y,z));
            yield return Draw(S(0,-.02f,0),S(6,-.02f,6),12);
            Require(game.Build.Size==(3,3) && game.Build.Note=="4 steel walls inside go away",$"from the same corner over the steel it is three by three, {game.Build.Size} {game.Build.Note}");
            yield return hold("home-mend-larger");
            yield return Drop();
            yield return frames(45);
            Require(site.Parts.Count==30 && Inside(site)==0 && Ledger.Stock(0)==5000 && FrameBars+site.StandingKg==200,$"and no old wall is left in the middle, {site.Parts.Count} parts, {Inside(site)} inside");
            Require(game.Build.Note.EndsWith("No door yet"),$"the card says that there is no door, {game.Build.Note}");
            yield return hold("home-mend-stands");
            yield return Tap(Key.Z);
            yield return frames(6);
            Require(site.Parts.Count==16 && Inside(site)==0 && Ledger.Stock(0)==5000 && FrameBars+site.StandingKg==200,"Z brings the smaller one back");
            yield return Draw(S(0,-.02f,0),S(6,-.02f,6),12);
            yield return Drop();
            yield return frames(45);
            // Two windows in the same hold of E, as fast as a hand does it.
            yield return Take(HomeKind.Window);
            Stand(S(3,.05f,3));
            yield return Settle(10);
            yield return Aim(S(3,1.3f,7.5f));
            int stock=Ledger.Stock(0);
            yield return Down(Key.E);
            yield return Pause(.35f);
            yield return Click();
            yield return Pause(.3f);
            yield return Glide(S(0,1.3f,7.5f),.6f);
            yield return Click();
            yield return Pause(1);
            press(Array.Empty<Key>());
            yield return frames(4);
            Require(site.Parts.Values.Count(p=>!p.Framed)==2 && site.Parts.Values.Count(p=>p.Kind==HomeKind.Window && !p.Framed)==2 && stock-Ledger.Stock(0)==50,$"E and two clicks finish two windows and nothing else, {30-site.Waiting(out _)} for {stock-Ledger.Stock(0)} kg");
            yield return Tap(Key.Z);
            yield return frames(6);
            Require(site.Waiting(out _)==30 && site.Parts.Values.All(p=>p.Kind!=HomeKind.Window) && Ledger.Stock(0)==stock,"and one Z takes both back");
            // A double click, .1 s down and up.
            foreach(var way in new[]{new Vector3(3,1.3f,7.5f),new(7.5f,1.3f,3),new(-1.5f,1.6f,3)})
            {
                int had=site.Parts.Count, windows=site.Parts.Values.Count(p=>p.Kind==HomeKind.Window);
                yield return Aim(S(way.x,way.y,way.z));
                yield return Click();
                yield return Pause(.1f);
                yield return Click();
                yield return Pause(.1f);
                yield return Click();
                yield return frames(3);
                Require(site.Parts.Count==had && site.Parts.Values.Count(p=>p.Kind==HomeKind.Window)==windows+1,$"three quick clicks set one window, {site.Parts.Count-had} more parts");
            }
            // Taken down again, the place is free for the same look.
            ushort west=K(0,1,0,1);
            press(new[]{Key.X});
            yield return Pause(.8f);
            press(Array.Empty<Key>());
            yield return frames(2);
            Require(!site.Parts.ContainsKey(west),"X takes the last window down");
            yield return Click();
            yield return frames(3);
            Require(site.Parts[west] is { Kind:HomeKind.Window, Framed:true },"and a click with the same look sets it again");
            // On a frame of the kind in the hand E and a click close that one, if there is stock for it.
            int left=Ledger.Stock(0), open=site.Waiting(out _);
            foreach(int kg in new[]{10,left})
            {
                Ledger.Provision(0,kg);
                yield return Down(Key.E);
                yield return Pause(.2f);
                yield return Click();
                yield return frames(3);
                if(kg==10) Require(site.Parts[west].Framed && game.Message==HomeLedger.Explain(HomeRefusal.Stock),$"without stock it says so, {game.Message}");
                press(Array.Empty<Key>());
                yield return frames(2);
            }
            Require(!site.Parts[west].Framed && site.Waiting(out _)==open-1,$"with it the window closes alone, {site.Parts[west].Kind} framed {site.Parts[west].Framed}, {open-site.Waiting(out _)} closed, {game.Build.Why} {game.Build.Note}, {game.Message}");
            // The line on the floor of the room, for a wall inside.
            yield return Take(HomeKind.Wall);
            foreach(float x in new[]{0f,3f,6f})
            {
                yield return Aim(S(x,.02f,4.5f));
                yield return frames(3);
                if(x==3) yield return hold("home-mend-line");
                yield return Click();
                yield return Pause(.1f);
                yield return Click();
                yield return frames(3);
                Require(site.Parts.ContainsKey(K((int)x/3,2,0,2)) && Inside(site)==(int)x/3+1,$"a wall inside goes to the line that is looked at, {x}, and a second click sets no other");
            }
            // One wall is missing when the last frame closes.
            ushort gap=K(0,0,0,2);
            foreach(ushort key in site.Parts.Keys.Where(k=>k==gap || Inner(site,k)).ToArray())
                Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Key=key, Found=site.Parts[key].Kind, FoundState=site.Parts[key].State },Free,out _);
            yield return Take(HomeWheel.Room);
            yield return Down(Key.E);
            for(int i=0;i<700 && site.Waiting(out _)>0;i++) yield return frames(1);
            yield return frames(3);
            press(Array.Empty<Key>());
            Require(site.Waiting(out _)==0 && site.Rooms.Count==0 && game.Message=="One side is still open",$"when the last frame closes and it is no room, one line says why, {game.Message}");

            // As long as the reach allows and no longer, with every wall.
            yield return Fresh(5000,D(-6.4f,0,0));
            yield return Aim(D(0,-.2f,0));
            yield return Draw(D(0,-.2f,0),D(9,-.2f,0),12);
            var size=game.Build.Size;
            Require(size.w<4 && size.d==1 && game.Build.Note=="It ends here. Out of reach",$"the room ends where the reach does and says so, {size} {game.Build.Note}");
            yield return hold("home-mend-reach");
            yield return Drop();
            yield return frames(30);
            site=Ledger.Sites[0];
            Require(site.Parts.Count==4*size.w+2,$"with every wall of it, {site.Parts.Count} parts for {size.w} cells");
            yield return Down(Key.E);
            for(int i=0;i<400 && site.Waiting(out _)>0;i++) yield return frames(1);
            yield return frames(3);
            press(Array.Empty<Key>());
            Require(site.Rooms.Count==1,"so it closes to a room");

            // Too little for the steel itself.
            foreach(int kg in new[]{100,40})
            {
                yield return Fresh(5000,D(3,0,-5),kg);
                yield return Draw(D(0,-.2f,0),D(6,-.2f,6),12);
                Require(game.Build.Note==$"Steel for {kg/5} of 30 frames. Make {150-kg} more steel in the furnace, then draw the room again",$"with {kg} kg the card counts the frames before anybody lets go, {game.Build.Note}");
                if(kg==100) yield return hold("home-mend-short");
                yield return Drop();
                yield return frames(20);
                Require(Ledger.Sites[0].Parts.Count==kg/5,"and so many stand");
            }
            yield return Aim(D(3,20,-30));
            yield return frames(3);
            Require(!game.Build.Aimed && !game.Build.Keys.StartsWith("Hold click"),$"nothing is offered to be set where nothing is aimed at, {game.Build.Keys}");

            // Seven steel buys only the floor. A quick look away must not clear the refusal.
            yield return Fresh(5000,D(3,0,-5),7);
            yield return Draw(D(0,-.2f,0),D(0,-.2f,0));
            yield return Drop();
            yield return frames(20);
            site=Ledger.Sites[0];
            var floor=World(site,HomeShape.Centre(site.Parts.Keys.Single()));
            yield return Aim(floor);
            Require(game.Build.Why==HomeRefusal.Steel && !game.Build.Keys.Contains("Hold click to draw"),"two steel cannot start another frame");
            yield return Push();
            yield return Drop();
            Look(D(3,20,-30));
            yield return frames(1);
            Require(!game.Build.Aimed && !game.Build.Keys.Contains("Hold click to draw"),"looking away clears the draw key");
            Look(floor);
            yield return frames(1);
            Require(site.Parts.Count==1 && FrameBars==2 && game.Build.Why==HomeRefusal.Steel && !game.Build.Keys.Contains("Hold click to draw"),"moving off the floor and back still refuses without spending");
            SupplyFrames(25);
            yield return frames(1);
            Require(game.Build.Ready && game.Build.Keys.Contains("Hold click to draw"),"the draw key returns with steel for the walls and roof");
            yield return Push();
            Require(game.Build.Keys.Contains("Let go to set it"),"the retry starts a drawing");
            yield return Drop();
            Require(site.Parts.Count==6 && FrameBars==0,"the retry pays only for the five missing frames");

            // The ship stands too far away.
            anchor=Find(2,2,1.4f,0,0,72,110);
            draft=new HomeSite { Anchor=anchor };
            yield return Fresh(1200,D(1.5f,0,-5));
            yield return Aim(D(0,-.2f,0));
            yield return frames(4);
            Require(game.Build.Why==HomeRefusal.Steel && game.Build.Note=="Steel for 0 of 6 frames. Your ship is too far away",$"far from the ship the card says why there is no stock, {game.Build.Note}");
            hud.enabled=false;
            Clear();
            Ledger.Creative=creative;
            Ledger.Provision(0,50000);
        }
        static bool Inner(HomeSite site,ushort key) => HomeShape.Slot(key)!=0 && HomeShape.Beside(key,0,out var a) && site.Parts.ContainsKey(a) && HomeShape.Beside(key,1,out var b) && site.Parts.ContainsKey(b);

        // Somebody walks round a steel floor in small steps. Each picture is taken with the plate over
        // the bars and without it, by day, in low sun and at night, so that arcs show, and any
        // difference in brightness.
        static IEnumerator Gratings()
        {
            Clear();
            game.Pack.Reset();
            Ledger.Provision(0,50000);
            BinarySystem.Reset(0);
            var anchor=Find(4,4,1.4f,0,0);
            HomeSite site=null;
            var run=new List<HomeWish>();
            for(int x=0;x<4;x++) for(int z=0;z<4;z++) run.Add(new HomeWish(new HomePart(K(x,z),HomeKind.Deck,HomePart.Frame),new HomePart(K(x,z),HomeKind.None)));
            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Set, Anchor=anchor, Run=run.ToArray() },Free,out site)==HomeRefusal.None,"a steel floor");
            game.Pack.Stow();
            place(World(site,new Vector3(4.5f,0,-6)),0);
            yield return Settle(90);
            IEnumerator Pair(string label,Vector3 eye,Vector3 to,float fov=60)
            {
                foreach(bool plate in new[]{true,false})
                {
                    HomeParts.Grating.SetShaderPassEnabled("UniversalForwardOnly",plate);
                    string name=$"home-grating-{label}-{(plate?"on":"off")}";
                    only+=","+name;
                    yield return View(name,site,eye,to,fov,false);
                }
                HomeParts.Grating.SetShaderPassEnabled("UniversalForwardOnly",true);
            }
            foreach(var (name,time) in new (string,double)[]{("day",0),("low",dusk()),("night",Dark())})
            {
                if(name=="low") clock(time); else BinarySystem.Reset(time);
                yield return Settle(40);
                yield return Pair(name+"-along",new Vector3(4.5f,1.6f,-4),new Vector3(4.5f,0,5));
                yield return Pair(name+"-across",new Vector3(-4,1.6f,4.5f),new Vector3(5,0,4.5f));
                yield return Pair(name+"-corner",new Vector3(-3,1.6f,-3),new Vector3(5,0,5));
                yield return Pair(name+"-above",new Vector3(-6,7,-6),new Vector3(4.5f,0,4.5f));
                if(name=="day") for(int i=0;i<10;i++) yield return Pair("day-step"+i,new Vector3(4.5f+.02f*i,1.6f,-4+.03f*i),new Vector3(4.5f+.02f*i,0,5+.03f*i));
            }
            BinarySystem.Reset(0);
            Clear();
        }

        // A room drawn on a real hillside, called from home-slopes.
        static IEnumerator Slope(HomeAnchor anchor,int degrees)
        {
            Clear();
            Ledger.Provision(0,3000);
            game.Pack.Reset();
            SupplyFrames(50);
            var draft=new HomeSite { Anchor=anchor };
            place(World(draft,new Vector3(1.5f,0,-4.4f)),0);
            yield return Settle(40);
            yield return Tap(Key.Digit8);
            yield return Take(HomeWheel.Room);
            yield return Aim(World(draft,new Vector3(0,-.2f,0)));
            yield return frames(3);
            if(!game.Build.Ready) { Debug.Log($"LOOK home slope {degrees}: {game.Build.Why}"); yield break; }
            yield return Push();
            yield return Aim(World(draft,new Vector3(3.4f,-.2f,0)));
            yield return frames(3);
            string card=game.Build.Card;
            yield return Drop();
            Require(Ledger.Sites.Count==1 && Ledger.Sites[0].Parts.Count>=6,$"a room stands on a slope of {degrees} degrees, {card}");
            var site=Ledger.Sites[0];
            Require(site.Bearing.Count==site.Parts.Count,"with all of its legs on the ground");
            game.Pack.Stow();
            Clear();
            Ledger.Provision(0,50000);
            yield return frames(5);
        }

        // How many times a hand presses and how long it takes, with the pauses that hands
        // have on the average: .28 s for a press, 1.1 s to aim, 1.35 s to decide, .7 s for the wheel.
        static int presses;
        static float clockFrom;
        static IEnumerator Pause(float seconds) { float end=Time.time+seconds; while(Time.time<end-.001f) yield return frames(1); }
        static IEnumerator Glide(Vector3 to,float seconds)
        {
            var from=game.eyes.transform.position+game.eyes.transform.forward*(to-game.eyes.transform.position).magnitude;
            float began=Time.time;
            while(Time.time-began<seconds) { Look(Vector3.Lerp(from,to,Mathf.SmoothStep(0,1,(Time.time-began)/seconds))); yield return frames(1); }
            Look(to);
            yield return frames(1);
        }
        static IEnumerator Strike(Key key) { presses++; press(new[]{key}); yield return Pause(.14f); press(Array.Empty<Key>()); yield return Pause(.14f); }
        static IEnumerator Button() { presses++; yield return Push(); yield return Pause(.07f); Pointer(false); yield return Pause(.18f); }
        static IEnumerator Flick(HomeKind kind)
        {
            yield return Pause(1.35f);
            HomeWheel.Find(kind,out int page,out int place);
            presses++;
            press(new[]{Key.Q});
            yield return Pause(.28f);
            while(game.Build.Wheel.Page!=page) yield return Button();
            float way=place*Mathf.PI*2/HomeWheel.Places;
            for(int i=0;i<9;i++) { Pointer(false,new Vector2(Mathf.Sin(way),Mathf.Cos(way))*10); yield return frames(1); }
            Pointer(false);
            press(Array.Empty<Key>());
            yield return Pause(.1f);
            Require(game.Build.Kind==kind,$"a flick takes {HomeWheel.Name(kind)}");
        }
        static void Counted(string what) => Debug.Log(F($"LOOK COUNT {what}: {presses} presses, {Time.time-clockFrom:F1} s"));

        static IEnumerator Count()
        {
            foreach(var (w,d) in new[]{(3,3),(3,2)})
            {
                Clear();
                BinarySystem.Reset(0);
                Ledger.Provision(0,5000);
                game.Pack.Reset();
                SupplyFrames(200);
                var anchor=Find(w,d,1.4f,0,0);
                var draft=new HomeSite { Anchor=anchor };
                place(World(draft,new Vector3(3,0,-4.8f)),0);
                yield return Settle(40);
                // The tool keeps what was last in the hand, and a new one comes with a room.
                yield return Tap(Key.Digit8);
                yield return Take(HomeWheel.Room);
                yield return Tap(Key.Digit8);
                yield return frames(20);
                (presses,clockFrom)=(0,Time.time);
                yield return Strike(Key.Digit8);
                yield return Pause(1.35f);
                yield return Glide(World(draft,new Vector3(0,-.2f,0)),1.1f);
                presses++;
                yield return Push();
                yield return Pause(.25f);
                yield return Glide(World(draft,new Vector3(3*w-3,-.2f,3*d-3)),1.1f);
                Require(game.Build.Size==(w,d),$"the room is {w} by {d}, {game.Build.Size}");
                Pointer(false);
                yield return frames(2);
                var site=Ledger.Sites[0];
                // Through the steel to the middle of it.
                yield return Walk(site,new Vector3(3,1.6f,d==3?3:1.5f),.5f);
                yield return Flick(HomeKind.Door);
                IEnumerator Set(HomeKind kind,ushort wall)
                {
                    yield return Glide(World(site,HomeShape.Centre(wall)+Vector3.up*1.3f),1.1f);
                    yield return Button();
                    Require(site.Parts[wall].Kind==kind,$"{kind} for that wall, {game.Build.Note}");
                }
                yield return Set(HomeKind.Door,K(1,0,0,2));
                yield return Flick(HomeKind.Window);
                yield return Set(HomeKind.Window,K(0,d-1,0,1));
                yield return Set(HomeKind.Window,K(1,d,0,2));
                yield return Set(HomeKind.Window,K(w,d-1,0,1));
                yield return Pause(1.35f);
                presses++;
                yield return Down(Key.E);
                while(site.Waiting(out _)>0) yield return frames(1);
                press(Array.Empty<Key>());
                yield return Pause(.5f);
                Require(site.Rooms.Count==1 && site.Rooms[0].Cells.Count==w*d,"a closed room");
                Counted($"new, room of {w} x {d} with a door and three windows");
                if(d==2) yield return More(site);
            }
            Clear();
            Ledger.Provision(0,50000);
        }

        // One more cell on the finished house, with a door between them.
        static IEnumerator More(HomeSite site)
        {
            game.Pack.Stow();
            place(World(site,new Vector3(9,0,-4.6f)),0);
            yield return Settle(30);
            yield return Tap(Key.Digit8);
            yield return Take(HomeWheel.Room);
            yield return Tap(Key.Digit8);
            yield return frames(20);
            (presses,clockFrom)=(0,Time.time);
            int rooms=site.Rooms.Count;
            yield return Strike(Key.Digit8);
            yield return Pause(1.35f);
            yield return Glide(World(site,new Vector3(9,-.1f,0)),1.1f);
            yield return Button();
            yield return frames(2);
            yield return Flick(HomeKind.Door);
            // Through the steel in front, which is offered first.
            yield return Glide(World(site,new Vector3(7.5f,1.3f,.2f)),1.1f);
            yield return Strike(Key.T);
            yield return Button();
            Require(site.Parts[K(3,0,0,1)].Kind==HomeKind.Door,$"the wall between them becomes a door, {game.Build.Note}");
            presses++;
            yield return Down(Key.E);
            while(site.Waiting(out _)>0) yield return frames(1);
            press(Array.Empty<Key>());
            yield return Pause(.5f);
            Require(site.Rooms.Count==rooms+1,"another closed room");
            Counted("new, one more cell with a door between");
        }

        // A house of 200 frames and more, closed in one go. What the game does on its main
        // thread is timed, on whatever machine this is.
        static IEnumerator Closing()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,100000);
            game.Pack.Reset();
            var anchor=Find(4,4,2.2f,0,30,24,70,true);
            HomeSite site=null;
            // Four storeys of four by four, so that all of it is in reach of one place.
            for(int s=0;s<4;s++)
            {
                var run=new List<HomeWish>();
                void Want(ushort key,HomeKind kind,bool turned=false) { if(site==null || !site.Parts.ContainsKey(key)) run.Add(new HomeWish(new HomePart(key,kind,(byte)(HomePart.Frame|(turned?1:0))),new HomePart(key,HomeKind.None))); }
                for(int x=0;x<4;x++) for(int z=0;z<4;z++)
                {
                    Want(K(x,z,s),HomeKind.Deck);
                    if(x==0) Want(K(0,z,s,1),z%2==0?HomeKind.Window:HomeKind.Wall);
                    if(x==3) Want(K(4,z,s,1),z%2==1?HomeKind.Window:HomeKind.Wall,true);
                    if(z==0) Want(K(x,0,s,2),x==1 && s==0?HomeKind.Door:x%2==0?HomeKind.Window:HomeKind.Wall);
                    if(z==3) Want(K(x,4,s,2),HomeKind.Wall,true);
                    if(x is 1 or 2) Want(K(x,z,s,1),HomeKind.Wall);
                    if(z is 1 or 2) Want(K(x,z,s,2),HomeKind.Wall);
                    Want(K(x,z,s+1),HomeKind.Roof);
                }
                for(int i=0;i<run.Count;i+=60)
                {
                    var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Set, Site=site?.Id??0, Revision=site?.Revision??0, Anchor=anchor, Run=run.Skip(i).Take(60).ToArray() },Free,out var at);
                    if(no==HomeRefusal.None) site=at;
                    if(Ledger.Left!=HomeRefusal.None) Debug.Log($"LOOK home-close storey {s}: {Ledger.Faces} set, {Ledger.Left}");
                }
            }
            place(World(site,new Vector3(4.5f,0,-7)),30);
            yield return Settle(90);
            // Far from the ship it closes from a stock of its own.
            site.Stock=40000;
            Stand(World(site,new Vector3(4.5f,3.05f,4.5f)));
            yield return Settle(20);
            yield return Tap(Key.Digit8);
            int all=site.Parts.Count, reach=site.Parts.Values.Count(p=>game.Home.Reaches(0,site,HomeShape.Centre(p.Key)));
            Debug.Log($"LOOK home-close {all} parts, {reach} in reach");
            Require(all>=200 && reach>=190,"a house of 200 parts");
            only+=",home-close-start,home-close-middle,home-close-end";
            yield return View("home-close-start",site,new Vector3(-10,9,-13),new Vector3(4.5f,5,4),54,false);
            var quiet=new List<double>();
            var busy=new List<double>();
            var watch=new System.Diagnostics.Stopwatch();
            for(int i=0;i<60;i++) { watch.Restart(); yield return frames(1); quiet.Add(watch.Elapsed.TotalMilliseconds); }
            yield return Down(Key.E);
            int before=site.Waiting(out _), gc=GC.CollectionCount(0), dump=gc;
            float began=Time.time;
            bool half=false;
            var slow=new List<string>();
            var steel=site.Parts.Values.Where(p=>p.Framed).ToDictionary(p=>p.Key,p=>p.Kind);
            while(site.Waiting(out _) is int left && left>all-reach && Time.time-began<60)
            {
                watch.Restart();
                yield return frames(1);
                double took=watch.Elapsed.TotalMilliseconds;
                busy.Add(took);
                // What went on in a frame that was much longer than the others.
                var done=steel.Where(p=>!site.Parts[p.Key].Framed).ToArray();
                foreach(var p in done) steel.Remove(p.Key);
                if(took>60) slow.Add(F($"{took:F0} ms at frame {busy.Count} closing {string.Join(" ",done.Select(p=>p.Value))} collected {GC.CollectionCount(0)-dump} baking {game.Home.Of(site).Bake!=null}"));
                dump=GC.CollectionCount(0);
                if(half || left>before/2) continue;
                half=true;
                press(Array.Empty<Key>());
                yield return View("home-close-middle",site,new Vector3(-10,9,-13),new Vector3(4.5f,5,4),54,false);
                yield return Down(Key.E);
            }
            press(Array.Empty<Key>());
            Require(site.Waiting(out _)<=all-reach,$"all of it closes in one go, {site.Waiting(out _)} left");
            string Spread(List<double> ms) { ms.Sort(); return F($"half {ms[ms.Count/2]:F1}, 95 of 100 {ms[ms.Count*95/100]:F1}, longest {ms[^1]:F1} ms"); }
            Debug.Log($"LOOK home-close slow frames: {string.Join(", ",slow.Take(12))}");
            Debug.Log(F($"LOOK home-close closed {before-site.Waiting(out _)} of {before} in {Time.time-began:F1} s of play. Frame before {Spread(quiet)}. While closing {Spread(busy)}. Collections {GC.CollectionCount(0)-gc}"));
            // The same work without the rest of the frame: one panel, the plan of it, and its picture.
            double[] sum=new double[3], most=new double[3];
            var some=site.Parts.Values.Where(p=>HomeShape.Framable(p.Kind)).Take(60).ToArray();
            var home=game.Home;
            foreach(var p in some)
            {
                var other=new HomePart(p.Key,p.Kind,(byte)(p.State^HomePart.Frame));
                void Time_(int i,Action work) { watch.Restart(); work(); double ms=watch.Elapsed.TotalMilliseconds; sum[i]+=ms; most[i]=Math.Max(most[i],ms); }
                Time_(0,()=>Ledger.Commit(new HomeEdit { Action=HomeAction.Set, Site=site.Id, Revision=site.Revision, Run=new[]{new HomeWish(other,p)} },Free,out _));
                Time_(1,()=>home.Tick(1/60f));
                Time_(2,()=>home.Draw());
                yield return frames(1);
            }
            Debug.Log(F($"LOOK home-close work with {all} parts: ledger {sum[0]/some.Length:F2} ms, at most {most[0]:F2}. Plan and ground {sum[1]/some.Length:F2}, at most {most[1]:F2}. Drawing {sum[2]/some.Length:F2}, at most {most[2]:F2}"));
            yield return Settle(60);
            yield return View("home-close-end",site,new Vector3(-10,9,-13),new Vector3(4.5f,5,4),54,false);
            Clear();
            Ledger.Provision(0,50000);
        }

        // The pictures: steel by day, in low sun and at night, and the wheel over sand, snow and in the dark.
        static IEnumerator SteelPictures()
        {
            Clear();
            Ledger.Provision(0,50000);
            game.Pack.Reset();
            foreach(var (world,name) in new[]{(0,"vesper"),(1,"sand"),(2,"third"),(3,"fourth")})
            {
                if(world>0 && !Wanted("home-steel-"+name)) continue;
                if(world>0)
                {
                    OceanWorld.World=world;
                    var spot=LandingSite.Find(7);
                    game.enabled=false;
                    game.Local.Park(spot);
                    game.StopTurn(spot.Pose);
                    game.enabled=true;
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    yield return frames(120);
                }
                BinarySystem.Reset(0);
                var low=dusk();
                clock(low);
                yield return frames(20);
                var sun=game.Sun.Direction;
                float heading=Mathf.Repeat(Mathf.Round(Mathf.Atan2(sun.x,sun.z)*Mathf.Rad2Deg/5)*5+90,360);
                HomeAnchor anchor;
                try { anchor=Find(3,2,2.2f,0,heading); } catch(InvalidOperationException) { Debug.Log("LOOK home-steel no ground on "+name); continue; }
                HomeSite site=null;
                var run=new List<HomeWish>();
                void Want(ushort key,HomeKind kind,bool turned=false) => run.Add(new HomeWish(new HomePart(key,kind,(byte)(HomePart.Frame|(turned?1:0))),new HomePart(key,HomeKind.None)));
                for(int x=0;x<3;x++) for(int z=0;z<2;z++) { Want(K(x,z),HomeKind.Deck); Want(K(x,z,1),HomeKind.Roof); }
                for(int x=0;x<3;x++) { Want(K(x,0,0,2),x==1?HomeKind.Door:HomeKind.Window); Want(K(x,2,0,2),x==1?HomeKind.Window:HomeKind.Wall,true); }
                for(int z=0;z<2;z++) { Want(K(0,z,0,1),HomeKind.Wall); Want(K(3,z,0,1),HomeKind.Wall,true); }
                Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Set, Anchor=anchor, Run=run.ToArray() },Free,out site)==HomeRefusal.None,"a room for the pictures");
                place(World(site,new Vector3(3,0,-5.4f)),0);
                yield return Settle(60);
                bool neutral=only=="home-steel-choose";
                bool stock=only=="home-steel-stock" || neutral;
                bool habitat=only=="home-steel-vesper-habitat" || stock;
                if(stock)
                {
                    Ledger.Creative=false;
                    Ledger.Provision(0,0);
                    site.Stock=10; // Reachable even when the ship is far from the room.
                    while(game.Pack.Store.Take(Tool.Kit)) { }
                }
                if(!habitat) only+=$",home-steel-{name}-day,home-steel-{name}-low,home-steel-{name}-night,home-steel-{name}-close,home-steel-{name}-in,home-steel-{name}-wheel,home-steel-{name}-wheel-night,home-steel-{name}-half,home-steel-{name}-robots";
                yield return View($"home-steel-{name}-low",site,new Vector3(-5.6f,0,-6),new Vector3(3,1.2f,1),50);
                yield return View($"home-steel-{name}-in",site,new Vector3(-.6f,1.62f,-.7f),new Vector3(5.2f,1.2f,3.2f),68,false);
                yield return View($"home-steel-{name}-close",site,new Vector3(1.6f,1.5f,-3.4f),new Vector3(3.6f,1.35f,-1),46,false);
                BinarySystem.Reset(0);
                yield return frames(30);
                yield return View($"home-steel-{name}-day",site,new Vector3(-5.6f,0,-6),new Vector3(3,1.2f,1),50);
                var hud=game.GetComponent<Instruments>();
                hud.enabled=true;
                // The wheel as a player sees it, without build, FPS and test menu.
                bool numbers=hud.ShowFps;
                var showFps=typeof(Instruments).GetProperty("ShowFps");
                showFps.SetValue(hud,false);
                yield return Tap(Key.Digit8);
                IEnumerator Ring(string label,int page,int part)
                {
                    yield return Aim(World(site,new Vector3(3,.9f,-1.5f)));
                    press(new[]{Key.Q});
                    yield return frames(2);
                    for(int i=0;i<HomeWheel.Pages.Length && game.Build.Wheel.Page!=page;i++) yield return Click();
                    Require(game.Build.Choosing && game.Build.Wheel.Page==page,"the chosen build page opens");
                    if(neutral)
                    {
                        yield return frames(60);
                        Require(game.Build.Wheel.Choice==HomeKind.None,"changing categories alone selects no part");
                        yield return hold(label);
                        press(Array.Empty<Key>());
                        yield return frames(2);
                        Require(game.Build.Kind==HomeWheel.Room,"release without a selection keeps Room");
                        yield return Take(HomeKind.Wall);
                        yield break;
                    }
                    float way=part*Mathf.PI*2/HomeWheel.Places;
                    for(int i=0;i<4;i++) { Pointer(false,new Vector2(Mathf.Sin(way),Mathf.Cos(way))*24); yield return frames(1); }
                    Pointer(false);
                    // The pictures of the parts are drawn one a frame.
                    yield return frames(60);
                    yield return hold(label);
                    press(new[]{Key.Q,Key.Digit1});
                    yield return frames(1);
                    press(Array.Empty<Key>());
                    yield return frames(2);
                }
                if(habitat)
                {
                    yield return Ring(only,stock?1:2,stock?6:3);
                    showFps.SetValue(hud,numbers);
                    yield break;
                }
                yield return Ring($"home-steel-{name}-wheel",0,2);
                if(world==0) { yield return Ring("home-steel-vesper-robots",1,1); }
                BinarySystem.Reset(Dark());
                yield return Settle(60);
                yield return Ring($"home-steel-{name}-wheel-night",world==0?2:0,world==0?0:2);
                hud.enabled=false;
                showFps.SetValue(hud,numbers);
                game.Pack.Stow();
                yield return View($"home-steel-{name}-night",site,new Vector3(-5.6f,0,-6),new Vector3(3,1.2f,1),50);
                BinarySystem.Reset(0);
                foreach(ushort key in site.Parts.Keys.OrderBy(k=>k).Where((k,i)=>HomeShape.Storey(k)==2 || HomeShape.X(k)==16).ToArray())
                {
                    var p=site.Parts[key];
                    Ledger.Commit(new HomeEdit { Action=HomeAction.Set, Site=site.Id, Revision=site.Revision, Run=new[]{new HomeWish(new HomePart(key,p.Kind,(byte)(p.State&~HomePart.Frame)),p)} },Free,out _);
                    if(site.Waiting(out _)==8) break;
                }
                yield return Settle(6);
                yield return View($"home-steel-{name}-half",site,new Vector3(-5.6f,2.8f,-6),new Vector3(3,1.2f,1),50,false);
                Clear();
                yield return frames(5);
            }
        }
    }
}
#endif
