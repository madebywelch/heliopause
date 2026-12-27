using UnityEngine;

namespace Heliopause
{
    [RequireComponent(typeof(Expedition))]
    public sealed partial class Instruments : MonoBehaviour
    {
        Expedition game;
        GUIStyle face;
        internal static readonly Color frost = new(.87f,.94f,.97f), amber = new(1,.72f,.41f);
        readonly Color panel = new(.021f,.045f,.065f,.84f);

        public const string BuildNumber="0063";
        const string BuildLabel="Build "+BuildNumber;
        public bool ShowFps { get; private set; } = true;
        WhatsNew news; // Covers the same corner as the list of sounds
        public double FramesPerSecond { get; private set; }
        public double SampleTime { get; private set; }
        int sampleFrame;
        string fpsLabel;

        void Awake()
        {
            game=GetComponent<Expedition>();
            gameObject.AddComponent<Snapshots>();
            news=gameObject.AddComponent<WhatsNew>();
            Debug.Log("Heliopause "+BuildLabel);
        }

        void OnEnable() => sampleFrame = -1;
        void OnApplicationFocus(bool focused)
        {
            if(focused) sampleFrame = -1;
        }

        void Update()
        {
            if(game.Seat!=lastStation || game.Limiter!=lastLimiter)
            {
                lastStation=game.Seat;
                lastLimiter=game.Limiter;
                revealDriveUntil=Time.unscaledTime+4;
            }
            if(!game.AtTitle && !game.Pack.Open && !game.Writing && game.Hands.Down(Act.Layer)) ToggleLayer();

            if(game.weather.DebugPanel.Open) ShowFps=true;
            Listen();
            FollowTracks();

            // IMGUI can repaint repeatedly in one frame. Count player frames
            // against wall time, even during a pause or fixed-time capture.
            double now=Time.realtimeSinceStartupAsDouble;
            if(sampleFrame<0)
            {
                SampleTime=now;
                sampleFrame=Time.frameCount;
                return;
            }
            double elapsed=now-SampleTime;
            if(elapsed<.5) return;
            FramesPerSecond=(Time.frameCount-sampleFrame)/elapsed;
            fpsLabel=$"{FramesPerSecond:0.0} FPS";
            SampleTime=now;
            sampleFrame=Time.frameCount;
        }

        // The title fades its whole menu through this one number.
        float presence=1;

        void Fill(float x,float y,float w,float h,Color color)
        {
            color.a*=presence;
            GUI.color=color;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        void Text(float x,float y,string message,int size,Color color,float width=610,bool center=false)
        {
            face.fontSize=size;
            color.a*=presence;
            face.normal.textColor=face.hover.textColor=face.active.textColor=face.focused.textColor=color;
            face.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            var r=new Rect(x,y,width,size+14);
            if(!literal) message=game.Hands.Say(message);
            if(Hands.Signed(message)) PadSigns.Write(r,message,game.Hands.Sony,color,face);
            else GUI.Label(r,message,face);
        }

        // The list of keys stays a list of keys.
        bool literal;

        void Strip(string text,float y, float w)
        {
            face.fontSize=15;
            text=game.Hands.Say(text);
            float width=(Hands.Signed(text)?PadSigns.Measure(text,game.Hands.Sony,face):face.CalcSize(new GUIContent(text)).x)+38;
            Fill((w-width)/2,y,width,35,panel);
            Text(0,y+3,text,15,frost,w,true);
        }

        internal static readonly Color muted=new(.64f,.74f,.79f), water=new(.46f,.86f,.88f);
        readonly Color ink=new(.008f,.014f,.022f,1), line=new(.075f,.12f,.145f), dim=new(.017f,.033f,.047f);
        bool confirmQuit;

        bool Button(Rect r,string label,bool primary=false,bool warn=false)
        {
            game.Hands.Offer(r,primary);
            bool hover=game.Hands.On(r);
            Color accent=warn?amber:water;
            Fill(r.x,r.y,r.width,r.height,hover?accent:primary?new Color(.1f,.36f,.38f):line);
            var background=warn?new Color(.081f,.034f,.016f):new Color(.018f,.075f,.092f);
            Fill(r.x+1,r.y+1,r.width-2,r.height-2,hover || primary?background:dim);
            if(hover) Fill(r.x,r.y,4,r.height,accent);
            Text(r.x,r.y+(r.height-30)/2,label,16,warn?amber:frost,r.width,true);
            return game.Hands.Push(r);
        }

        void Slider(string name,ref float value,float min,float max,float y,string display)
        {
            Text(636,y,name,15,frost);
            Text(932,y,display,14,water,66,true);
            var r=new Rect(635,y+24,362,19);
            int id=GUIUtility.GetControlID(FocusType.Passive,r);
            var evt=Event.current;
            if(evt.type==EventType.MouseDown && r.Contains(evt.mousePosition))
            {
                GUIUtility.hotControl=id;
                evt.Use();
            }
            if(id==GUIUtility.hotControl)
            {
                if(evt.type==EventType.MouseUp) { GUIUtility.hotControl=0; evt.Use(); }
                else value=Mathf.Lerp(min,max,Mathf.InverseLerp(r.x,r.xMax,evt.mousePosition.x));
            }
            game.Hands.Offer(r,slider:true);
            value=Mathf.Clamp(value+(max-min)*game.Hands.Slid(r),min,max);
            float amount=362*Mathf.InverseLerp(min,max,value);
            Fill(636,y+32,362,3,line);
            Fill(636,y+32,amount,3,water);
            bool on=game.Hands.On(r);
            if(on && game.Hands.OnPad) Fill(624,y+2,4,38,water);
            Fill(633+amount,y+26,6,15,on?Color.white:water);
        }

        void Switch(string name,ref bool enabled,float y)
        {
            var r=new Rect(636,y,362,33);
            game.Hands.Offer(r);
            if(game.Hands.OnPad && game.Hands.On(r)) Fill(624,y+2,4,29,water);
            Text(636,y+1,name,15,frost);
            Text(883,y+1,enabled?"On":"Off",14,enabled?water:muted,44,true);
            Fill(946,y+6,52,20,enabled?water:line);
            Fill(946+(enabled?29:3),y+9,20,14,ink);
            if(game.Hands.Push(r)) enabled=!enabled;
        }

        const string SteeringKeys="Mouse    /    Arrows";
        readonly (string keys,string action)[] Bindings={
            ("W  A  S  D    /    Shift","On foot: walk    /    Hold to run"),
            ("Ctrl    /    Space","Hold to crouch    /    Jump"),
            ("E    /    Click","Use, sit, lie down or strap a case down"),
            ("E or F","Stand from the berth or chart table"),
            ("F","Leave helm, take a vehicle or repair at hatch"),
            ("B","Retract or deploy boarding steps"),
            ("Option    /    Right click","Helm pointer    /    Hold to look around"),
            (SteeringKeys,"Steer    /    Fine steering"),
            ("Q    /    E","Roll left or right"),
            ("W  S    /    A  D","At the helm: go or back up    /    Strafe"),
            ("Space    /    Ctrl or C","Rise    /    Descend"),
            ("Mouse wheel    /    Shift","Speed limit    /    Hold to boost"),
            ("X    /    Z","Hold to brake    /    Cruise without W"),
            ("I    /    H    /    L","Ignition    /    Hover    /    Landing gear"),
            ("R    /    G","Level ship or connect a vehicle    /    Stern ramp at the helm"),
            ("V    /    T","Exterior view    /    30× in stable orbit"),
            ("J    /    Option + click","Warp or cancel    /    Choose a world in space"),
            ("M    /    K    /    Hold O","Star map    /    Mark this spot    /    Hull scan"),
            ("P    /    F4","Sound names, debug layer or neither    /    Test menu"),
            ("Tab","Inventory on foot    /    Life pulse at helm"),
            ("1 to 8","Use or stow a hotbar item"),
            ("4    /    5","Builder: hold Q for parts, X to undo    /    Shelter kit"),
            ("Option + double click","Focus Navigation    /    Esc to return"),
            ("F2","Manage crew in multiplayer"),
            ("Shift + Esc","Windowed mode and release mouse"),
            ("Esc","Resume")
        };

        readonly (string keys,string action)[] TrikeBindings={
            ("W    /    S","Drive forward or reverse"),
            ("A    /    D","Steer left or right"),
            ("Space","Brake"),
            ("F","Dismount when stopped"),
            ("I    /    L","Ignition    /    Headlight"),
            ("Tab","Switch Navigation and Life"),
            ("N","Guide to freight, your place or the ramp"),
            ("Option    /    Click","Move pointer    /    Use display"),
            ("Right click","Hold for a closer look"),
            ("R    /    On foot","Connect or disconnect charger and O2"),
            ("M    /    K","Star map    /    Mark this spot"),
            ("F2","Manage crew in multiplayer"),
            ("Shift + Esc","Windowed mode and release mouse"),
            ("Esc","Resume")
        };

        string FlightHint()
        {
            if(game.AtTitle) return "Hold W to go and let go to stop. The mouse wheel sets top speed. Space rises, C descends and Shift boosts.";
            if(game.Seat==Expedition.Station.Riding) return "Park by the hold service port and dismount. Face the vehicle and press R to connect. Seal the hold to refill oxygen.";
            if(game.steps.Overturned) return game.Outside?Kestrel.Active?"Face the outer ledge and press Space to climb. Open the hatch from the ledge.":"Face the open hatch and press Space to climb back inside.":
                "Overturned. Use the hatch to escape or take the helm to recover the ship.";
            if(game.Walk?.Floating==true) return "Hold F to haul yourself back to the doorway. The line cannot break and the reel brings you in when the air runs low.";
            if(game.Outside) return game.OnSuit && game.Air<25 ? "Suit oxygen is low. Return to the hatch now." :
                "Aim at the hatch and press E to board. Hold Shift to run or Ctrl to crouch.";
            if(game.Route.Active && HullDamage.SolarHeat(game.Sun.Flux)>0)
                return "High solar flux. Press J at the helm to drop out of warp, then steer away from the star.";
            if(game.Sun.Flux>HullDamage.SolarLimit) return "Stellar heat is damaging the hull. Fly away from the star now.";
            if(HullDamage.SolarHeat(game.Sun.Flux)>0) return "High solar flux. Steer away from the star before the hull overheats.";
            if(game.GearDown && game.damage.GearLoad>=Avionics.GearCaution)
                return game.GearBlocked ? "Landing gear under load. Slow down and climb clear of the ground." :
                    "Airflow is straining the gear. Reduce speed until the struts finish retracting.";
            if(game.Exterior) return "Move the mouse to orbit the ship. Press V to return to first person.";
            if(game.damage.CanPatch) return $"{game.damage.Fault}. Hold O to inspect. At the hatch press F to {game.damage.PatchAction.ToLowerInvariant()}.";
            if(game.OnSuit && game.Power.Live && !game.systems.IsOn("Ventilation"))
                return "Running on suit oxygen. Turn on ventilation at the helm or at a cabin vent.";
            if(game.Seat is Expedition.Station.Window or Expedition.Station.Berth)
                return "Move the mouse to look around. Hold right click to zoom. Press E or F to stand.";
            if(game.Bay?.Isolated==true)
                return game.Seat==Expedition.Station.Helm ?
                    "Propulsion is isolated. Press F to leave the helm, walk aft and press E at the drive isolator." :
                    "Propulsion is isolated. Aim at the drive isolator in engineering and press E to reset it.";
            if(game.Seat==Expedition.Station.Walking)
            {
                if(game.InOrbit && !game.DoorOpen) return "Press E at the hatch to let the air out and open it. A line clips on by itself before you step outside.";
                if(game.RampUnsealed) return "Use E at the starboard control beside the stern opening to raise and seal the ramp.";
                if(game.SideHatchOpen) return "Aim at the hatch and press E to close it before retracting the steps with B.";
                if(game.steps.CanOpen && game.steps.Fallback) return "The steps end above uneven ground. Check the drop before stepping off.";
                if(!game.Hovering && !game.InOrbit && !game.Afloat && !game.steps.Requested)
                    return "Press B to deploy the boarding steps. Aim at the hatch and press E to open it.";
                return "Press E at the chair, chart table or berth. The drive isolator is in engineering, aft of the hatch.";
            }
            if(game.Manifest.Unsecured) return "A case is still in hand. Secure it in its rack or strap it to the Drover. One that is outside at liftoff stays behind.";
            if(game.Route.Active) return "Press J to drop out of warp here and resume free flight.";
            if(game.Route.Assisting) return "Press J or steer to cancel the warp sequence.";
            if(game.Route.OrbitalHop) return "Press J to follow the planet's curve to the depot. Press J again to exit warp.";
            if(game.Map.LocalGuidance(game))
                return game.Freight.Focus.Away ? "A case that you left behind is on this world. Follow the marker to fetch it." : game.Freight.Focus.Stage==FreightStage.Pickup ?
                    "Pickup is on this world. Follow the gold marker to the terminal and collect your case." :
                    "Delivery is on this world. Follow the marker and take the case to the terminal.";
            if(game.Warp>1) return "Time is running at 30×. Press T to restore real time.";
            if(game.InOrbit && game.Path.OrbitSafe && !game.EngineOn)
                return "Coasting in stable orbit. Press T for 30× time or I to restart the engines.";
            if(!game.InOrbit && game.Sun.Direction.y<0 && !game.DoorOpen && !game.Hovering)
                return "Hold Option at the helm to switch the porch and cabin lights. Navigation shows the bearing to daylight.";
            if(!game.EngineOn) return "Press I to start the engines. The ship is ready to lift off as soon as they catch.";
            if(game.InOrbit)
            {
                if(game.CrewOutside) return "Somebody is outside. The drives stay locked until they are back in. Move the mouse to look for them.";
                if(!game.Path.OrbitSafe && game.VerticalSpeed<0)
                    return "Descending in vacuum. H brakes and holds position. R levels pitch and bank.";
                if(!game.systems.IsOn("Instruments")) return "Switch on INST at the helm to enable warp navigation.";
                if(game.PowerPercent<Transfer.WarpReserve) return $"Warp requires {Transfer.WarpReserve:0}% battery. Check power on the habitat display.";
                if(!game.Route.DestinationSet)
                    return $"In orbit around {game.Route.Origin}. Nose down or hold C to descend. To travel, hold Option and click a world, or press M.";
                if(game.Route.Eclipsed && !game.Route.CanWait) return "Destination in eclipse. Hold a stable orbit until sunlight returns.";
                if(game.Route.WaitRequired && !game.Route.CanWait) return "The planet obstructs the route. Climb until the path clears.";
                if(game.Route.WaitRequired) return "Press J to wait in orbit until the route clears.";
                if(game.AtLimit) return "Already at the speed limit. Roll the mouse wheel up to go faster.";
                if(game.Path.OrbitSafe && !game.Holding && !game.Cruising)
                    return "Stable orbit. Let go and the ship coasts. T runs time at 30×. J aligns for warp.";
                return $"Press J to align and warp to {game.Route.Destination}, or hold Option and click the planet.";
            }
            if(game.Local.Aground) return "Aground. Hold S to back off, or Space to lift off.";
            if(game.Afloat) return "Afloat. W, A, S and D move the ship and the mouse turns it. X holds it against wind and current. Hold Space to lift off.";
            if(game.Hovering)
            {
                if(game.UpsideDown) return "The ship is upside down. Press R to level it. Space still climbs and C still descends.";
                if(game.LimitReached) return "At the speed limit. Roll the mouse wheel up to go faster.";
                if(game.GearDown) return "Hold C to descend. It slows by itself near the ground. Let go to hover. H holds position against the wind.";
                if(game.Sun.Direction.y<0)
                    return "Follow TO DAY on navigation for daylight. Hold Option to adjust cabin and porch lights at the helm.";
                return "Hold W to go. Pull the nose up or hold Space to climb. The mouse wheel limits your speed. X brakes to a stop.";
            }
            if(game.DoorOpen) return "An open door uses suit oxygen. Hold Option and select SEAL + LOCK on Habitat to pressurize.";
            return "Hold Space to lift off, then W to go. L retracts the gear. At 90 m/s it retracts by itself.";
        }

        void PauseMenu(float width,float height)
        {
            Fill(0,0,width,height,new Color(.002f,.005f,.009f,.79f));
            GUI.BeginGroup(new Rect((width-1040)/2,(height-688)/2,1040,688));
            Fill(0,0,1040,688,ink);
            Fill(0,0,1040,2,line);
            Fill(0,0,128,2,water);
            Text(40,21,"H E L I O P A U S E",22,frost);
            Text(277,26,BuildLabel,15,muted,144);
            string status=game.Route.Active?"In warp":game.InOrbit?game.Path.OrbitSafe?"In orbit":"In space":
                game.Afloat?"Afloat":game.Hovering?"In flight":"Landed";
            bool live=game.Crew?.Active==true;
            Text(777,26,game.AtTitle?"Preflight":live?"Flight continues in multiplayer":status+"     /     Paused",
                15,live?amber:water,218,true);
            game.Hands.Page(3);
            Text(40,63,game.Hands.Unplugged?"The controller is gone. Plug it in or switch it on, then press any button. The keyboard works too.":FlightHint(),16,
                game.Hands.Unplugged?amber:muted,940);
            Fill(40,110,958,1,line);
            Fill(589,135,1,448,line);
            Text(40,128,"Controls",19,frost,120);
            Text(636,128,"Settings",19,frost,120);
            var s=game.Settings;
            // Opens on the page of whatever is in the player's hands.
            if(Time.frameCount-menuDrawn>4) { padPage=game.Hands.OnPad || game.Hands.Unplugged; padOpened=true; }
            menuDrawn=Time.frameCount;
            if(Button(new Rect(812,123,186,28),padPage?"Keyboard and sound":"Controller")) padPage=!padPage;
            if(padPage) { PadPage(s); Footer(); GUI.EndGroup(); return; }
            literal=true;
            var bindings=game.Seat==Expedition.Station.Riding ? TrikeBindings : game.Walk?.Floating==true ? LineBindings : Bindings;
            for(int i=0;i<bindings.Length;i++)
            {
                float y=157+i*17.6f;
                var b=bindings[i];
                if(game.AtTitle && b.keys=="Esc") b=(b.keys,"Back to title");
                else if(game.Lost && b.keys=="Esc") b=(b.keys,"Back to flight report");
                Text(40,y,b.keys,15,water);
                Text(223,y,b.keys==SteeringKeys && !s.steer?"Look around    /    Steer":b.action,15,frost);
            }
            literal=false;
            Slider("Look sensitivity",ref s.look,.05f,.65f,163,$"{s.look/.26f:0.00}×");
            Slider("Steering response",ref s.steering,.35f,1.8f,210,$"{s.steering:0.00}×");
            Switch("Steer with mouse",ref s.steer,259);
            Switch("Invert flight pitch",ref s.inverted,293);
            Slider("Master volume",ref s.volume,0,1,364,$"{s.volume*100:0}%");
            Slider("Music",ref s.music,0,1,410,$"{s.music*100:0}%");
            Slider("Engines",ref s.engine,0,1,456,$"{s.engine*100:0}%");
            Slider("Weather",ref s.ambience,0,1,502,$"{s.ambience*100:0}%");
            Slider("Switches and warnings",ref s.cues,0,1,548,$"{s.cues*100:0}%");
            s.ApplyVolume();
            Footer();
            GUI.EndGroup();
        }

        void Footer()
        {
            Fill(40,602,958,1,line);
            if(Button(new Rect(40,622,160,44),game.AtTitle || game.Lost?"Back":"Resume",true))
            {
                if(game.AtTitle) game.TitleSettings=false;
                else game.SetPaused(false);
                confirmQuit=false;
            }
            if(Button(new Rect(216,622,154,44),"Reset settings")) game.Settings=new FlightSettings();
            if(confirmQuit && !game.AtTitle) Text(380,629,game.Crew.Active?"Leave this crew flight?":"Resume from the last dry landing.",15,amber,318,true);
            if(Button(new Rect(807,622,191,44),confirmQuit?"End flight and quit":"Quit",false,confirmQuit))
            {
                if(confirmQuit || game.AtTitle) Quit();
                confirmQuit=true;
            }
            if(confirmQuit && Button(new Rect(708,622,84,44),"Cancel")) confirmQuit=false;
        }

        void NavMarker(float scale)
        {
            var ptr=game.pointer;
            var route=game.Route;
            ptr.Project(game);
            SkyMarks(scale);
            var rect=ptr.DestinationTag;
            if(rect.width<=0) return;
            Color accent=ptr.OverTag || !route.Clear && !route.Active ? amber : water;
            if(ptr.DiscRadius>0) Brackets(ptr.Marker,ptr.DiscRadius,ptr.VisibleCorners,accent,scale);
            else if(!route.Active && cardWorld<0)
            {
                var matrix=GUI.matrix;
                float angle=45-Mathf.Atan2(ptr.Cue.y,ptr.Cue.x)*Mathf.Rad2Deg;
                // Compose in logical pixels before the Game View resolution scale.
                GUI.matrix=matrix*Matrix4x4.TRS(new Vector3(ptr.Marker.x/scale,(Screen.height-ptr.Marker.y)/scale),Quaternion.Euler(0,0,angle),Vector3.one);
                Fill(-11,0,13,2,accent);
                Fill(0,0,2,13,accent);
                GUI.matrix=matrix;
            }
            if(cardWorld>=0) return;
            Card(rect,route.Destination,Avionics.SpaceRange(route.DistanceKm),ptr.Hint(game),accent,ptr.OverTag ? frost : muted,cardGlow,scale);
            var action=ptr.WarpButton;
            if(action.width<=0 || cardGlow<1) return;
            float x=action.x/scale, top=(Screen.height-action.yMax)/scale, width=action.width/scale;
            Fill(x,top,width,32,ptr.OverWarp?water:line);
            Fill(x+1,top+1,width-2,30,dim);
            Text(x,top+2,ptr.Command(game),14,water,width,true);
        }

        void OnGUI()
        {
            Hands.Begin();
            if(game.Map.Open) { game.Map.Draw(game); return; }
            bool crew=game.Crew?.MenuOpen==true;
            if (Event.current.type!=EventType.Repaint && !game.Paused && !crew) return;
            face ??= new GUIStyle(GUI.skin.label);
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(scale<=0) return;
            float w=Screen.width/scale, h=Screen.height/scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            // Below the loading view the display is drawn off the screen, which
            // looks up its letters before the player needs them.
            if(TitleView.Covers && !game.AtTitle) GUI.matrix=Matrix4x4.Translate(new Vector3(0,4*Screen.height,0))*GUI.matrix;
            presence=1;
            if(crew) { DrawCrewMenu(w,h); return; }
            if(game.AtTitle)
            {
                if(game.TitleSettings) PauseMenu(w,h);
                else Title(w,h);
            }
            else if (game.Pack.Open) { DrawInventory(w,h); return; }
            else { DrawHud(w,h,scale); if(!game.Paused) DrawPad(w,h); }

            if(Event.current.type!=EventType.Repaint || game.TitleSettings || game.AtTitle && presence<=0) return;
            if(!game.AtTitle && (game.Paused || !ShowFps)) return;
            // The release identifier is legible even before the first FPS sample.
            bool rate=!game.AtTitle && fpsLabel!=null;
            float left=w-(rate?208:114);
            Fill(left,6,w-left-18,26,panel);
            Text(left,5,BuildLabel,14,frost,96,true);
            if(rate)
            {
                Fill(left+96,12,1,14,muted);
                Text(left+97,5,fpsLabel,14,frost,93,true);
                DrawLayer(w,h);
                DrawWeatherDebug(w);
                DrawSounds(w);
            }
        }

        void DrawHud(float w,float h,float scale)
        {
            if (game.Paused) { PauseMenu(w,h); return; }
            confirmQuit=false;
            if (game.Lost)
            {
                if(game.damage.Debris && Time.time-game.damage.LossTime<4) return;
                Fill(0,0,w,h,new Color(.043f,.019f,.015f,.58f));
                string cause=game.Air<=0?"SUIT OXYGEN DEPLETED":string.IsNullOrEmpty(game.damage.Fault)?
                    "PRESSURE HULL LOST":game.damage.Fault.ToUpperInvariant();
                Text(0,h/2-60,cause,32,amber,w,true);
                Text(0,h/2+4,"Enter    Restart flight       /       Esc    Menu",18,frost,w,true);
                return;
            }
            if(game.damage.Surveying) { DrawDamageSurvey(w,h); return; }
            if (game.Recovery>0) Fill(0,0,w,h,new Color(0,0,0,game.Recovery));
            bool helm=game.Seat==Expedition.Station.Helm;
            bool panels=helm && !game.Exterior && game.systems.IsOn("Instruments");
            if(game.Pack.Scoped && !game.Exterior) DrawMonocular(w,h);
            LifeDisplay(h);
            if(game.Pack.Scanner.Operating && !game.Exterior) DrawScanner(w,h);
            if(helm) DriveDisplay(w,h);
            DrawFreightPin(w,h,scale);
            if (game.Exterior || game.Pack.Scoped) return;
            if(game.Walk.Floating)
            {
                LineDisplay(w,h);
                if(!game.Walk.Returning && !(game.SuitSeconds<Spacewalk.Caution) && game.Message.Length>0) Strip(game.Message,30,w);
                return;
            }
            bool onFoot=Inventory.OnFoot(game), airless=false;
            if(onFoot) DrawHotbar(w,h);
            if(onFoot) DrawBuild(w,h);
            if(onFoot && game.Walk.State==Spacewalk.Phase.Clipped) airless=LineClipped(w,h,game.Target==null && game.Prompt.Length==0);
            if(helm && !game.pointer.MapFocused) NavMarker(scale);
            if ((helm || game.Seat==Expedition.Station.Riding) && game.pointer.Free) game.pointer.Draw(scale);
            else if (game.Target!=null && !game.Pack.Scanner.Aiming)
            {
                Fill(w*.5f-2,h*.5f-2,4,4,amber);
                // The switches stay in sight at the helm, so their name keeps small.
                if (helm) Text(0,h*.5f+9,game.Target,13,amber,w,true);
                else Strip(game.Target,h-(onFoot?128:57),w);
            }
            else if (helm && !game.pointer.MapFocused && !game.Route.Active)
                // Always there, or nobody learns that the screens can be used.
                Fill(w*.5f-1.5f,h*.5f-1.5f,3,3,new Color(frost.r,frost.g,frost.b,.62f));
            else if (onFoot && !game.Pack.Scanner.Aiming && game.Prompt.Length>0)
            {
                Fill(w*.5f-2,h*.5f-2,4,4,amber);
                Strip(game.Prompt,h-128,w);
            }
            if(airless) return;
            if (!helm && game.Sun.Flux>HullDamage.SolarLimit)
                Strip("Stellar heat is damaging the hull. Return to the helm.",30,w);
            else if (!panels && game.damage.CanPatch)
                Strip($"{game.damage.Fault}    /    Hold O to inspect    /    F at hatch    {game.damage.PatchAction}",30,w);
            else if (!game.Power.Live) Strip("Power depleted",30,w);
            else if (!helm && game.Message.Length>0) Strip(game.Message,30,w);
            else if (!panels && !game.Outside && !game.OpenAir && !game.systems.IsOn("Ventilation") && game.CabinOxygen<85)
                Strip("Cabin oxygen low    /    Turn on ventilation",30,w);
        }
    }
}
