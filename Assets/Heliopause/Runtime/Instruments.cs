using UnityEngine;

namespace Heliopause
{
    [RequireComponent(typeof(Expedition))]
    public sealed partial class Instruments : MonoBehaviour
    {
        Expedition game;
        GUIStyle face;
        internal static readonly Color frost = CabinLight.Porcelain, amber = CabinLight.Cabin;
        readonly Color panel = CabinLight.Overlay;

        public const string BuildNumber="0558";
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
            shots=gameObject.AddComponent<Snapshots>();
            news=gameObject.AddComponent<WhatsNew>();
            gameObject.AddComponent<ChatPanel>();
            game.QuestCompleted+=QuestFinished;
            game.AttributesChanged+=AttributeReply;
            game.Book=new Almanac(Resources.Load<TextAsset>("almanac")?.text);
            Debug.Log("Heliopause "+BuildLabel);
        }

        void OnEnable() => sampleFrame = -1;
        void OnApplicationFocus(bool focused)
        {
            if(focused) sampleFrame = -1;
        }

        void Update()
        {
            SettingsClock();
            if(!Capturing && !game.AtTitle && !game.Pack.Open && !game.Writing && game.Hands.Down(Act.Layer)) ToggleLayer();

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

        void Text(float x,float y,string message,int size,Color color,float width=610,bool center=false,bool literal=false,float? height=null)
        {
            face.fontSize=size;
            color.a*=presence;
            face.normal.textColor=face.hover.textColor=face.active.textColor=face.focused.textColor=color;
            face.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            var r=new Rect(x,y,width,height??(size+14));
            if(literal) { GUI.Label(r,message,face); return; }
            message=game.Hands.Say(message);
            if(Hands.Signed(message)) PadSigns.Write(r,message,game.Hands.Sony,color,face);
            else GUI.Label(r,message,face);
        }

        // Player text must bypass both controller glyph substitution and markup.
        void FounderStrip(string label,float y,float w)
        {
            bool rich=face.richText;
            face.richText=false;
            using var type=Printed();
            // Only the controls were translated. A name may itself be a key.
            face.fontSize=15;
            float width=PadSigns.Measure(label,game.Hands.Sony,face)+38;
            VisorStrip(new Rect((w-width)/2,y,width,35));
            Plain(0,y+3,label,15,frost,w,TextAnchor.MiddleCenter);
            face.richText=rich;
        }

        void Strip(string text,float y,float w) => StripRow(game.Hands.Prompt(text),y,w);

        void Banner(string text,float y,float w) => StripRow(NoticeLine(game.Hands.Prompt(text)),y,w);

        void StripRow(string text,float y,float w)
        {
            const float height=35;
            using var type=Printed();
            face.fontSize=15;
            float width=(Hands.Signed(text)?PadSigns.Measure(text,game.Hands.Sony,face):face.CalcSize(new GUIContent(text)).x)+38;
            VisorStrip(new Rect((w-width)/2,y,width,height));
            Plain(0,y+(height-29)*.5f,text,15,frost,w,TextAnchor.MiddleCenter);
        }

        internal static readonly Color muted=CabinLight.Rain, water=CabinLight.Sounding;
        readonly Color ink=CabinLight.Hull, line=CabinLight.Rule, dim=CabinLight.Raised;
        bool confirmQuit;

        bool Button(Rect r,string label,bool primary=false,bool warn=false)
        {
            game.Hands.Offer(r,primary);
            bool hover=GUI.enabled && game.Hands.On(r);
            Color accent=warn?CabinLight.Flare:amber;
            Fill(r.x,r.y,r.width,r.height,hover || primary?accent:line);
            var background=warn?CabinLight.Danger:CabinLight.Focus;
            Fill(r.x+1,r.y+1,r.width-2,r.height-2,hover || primary?background:dim);
            if(hover) Fill(r.x,r.y,4,r.height,accent);
            Text(r.x,r.y+(r.height-30)/2,label,16,!GUI.enabled?muted:warn || primary?accent:frost,r.width,true);
            return game.Hands.Push(r);
        }

        string FlightHint()
        {
            if(!game.Settings.hints || game.Danger!=null) return "";
            if(game.Seat==Expedition.Station.Riding) return "Park by the hold service port and dismount. Face the vehicle and press R to connect. Seal the hold to refill oxygen.";
            if(game.Seat==Expedition.Station.Helm && game.SwiftUnloadHint is string unload) return unload;
            if(game.steps.Overturned && game.Seat==Expedition.Station.Helm)
                return game.EngineOn?"Hold Space to pull free.":"Press I to start the engines.";
            if(game.steps.Overturned) return game.Outside?Kestrel.Active?"Face the outer ledge and press Space to climb. Open the side door from the ledge.":"Face the open side door and press Space to climb back inside.":
                "Overturned. Look at an edge and press Space to climb. Use the side door to escape or take the helm to recover the ship.";
            if(game.Walk?.Left==true) return "The ship has gone on without you. Hold E and she comes back to pick you up.";
            if(game.Fall?.Active==true) return "You have left the ship and she waits for you. Hold E to be picked up, or press E at the steps or the ramp to climb aboard.";
            if(game.Walk?.Floating==true) return "Hold F to haul yourself back to the doorway. The reel brings you in when the air runs low. In fast air the line can break at 22 kN.";
            if(game.Outside && game.ObservedHull==ShipType.Swift)
                return game.SideHatchOpen?"Walk up the steps through the open side door.":"Press E at the side door to open it.";
            if(game.Outside) return "Aim at the side door and press E to board. Hold Shift to run or Ctrl to crouch.";
            if(game.Exterior) return "Move the mouse to orbit the ship. Press V to return to first person.";
            if(game.Seat is Expedition.Station.Window or Expedition.Station.Berth)
                return "Move the mouse to look around. Hold right click to zoom. Press E or F to stand.";
            if(game.Bay?.Isolated==true || game.damage.Integrity<=0 || !game.Power.Live) return "";
            if(game.Seat==Expedition.Station.Walking)
            {
                if(game.InOrbit && !game.DoorOpen) return "Press E at the side door to let the air out and open it. A line clips on by itself before you step outside.";
                if(game.Aloft && game.DoorOpen && !game.InOrbit) return game.Tethers ? "A line clips on before the wind takes you out. Hold Ctrl near an open door to stay inside." : "There is no line this low. Hold Ctrl near an open door, or the wind takes you out.";
                if(game.RampUnsealed) return "Use E at the starboard control beside the stern opening to raise and seal the ramp.";
                if(game.SideHatchOpen && !game.steps.Laddered) return "Aim at the side door and press E to close it before retracting the steps with B.";
                if(game.steps.CanOpen && game.steps.Fallback) return "The steps end above uneven ground. Check the drop before stepping off.";
                if(!game.Hovering && !game.InOrbit && !game.Afloat && !game.steps.Requested)
                    return "Press B to deploy the boarding steps. Aim at the side door and press E to open it.";
                if(game.ObservedHull==ShipType.Swift) return "Press E at the pilot seat to take the helm.";
                return "Press E at the chair, chart table or berth. The drive isolator is in engineering, aft of the side door.";
            }
            if(game.Manifest.Unsecured) return "A case is still in hand. Set it down on the deck or strap it to the Drover. One that is outside at liftoff stays behind.";
            if(game.Route.Active) return "Press J to drop out of warp here and resume free flight.";
            if(game.Route.Assisting) return "Press J or steer to cancel the warp sequence.";
            if(game.Warp>1) return "Time is running at 30×. Press T to restore real time.";
            if(game.InOrbit && game.Path.OrbitSafe && !game.EngineOn)
                return "Coasting in stable orbit. Press T for 30× time or I to restart the engines.";
            if(!game.InOrbit && game.Sun.Direction.y<0 && !game.DoorOpen && !game.Hovering)
                return "Hold Option at the helm to switch the porch and cabin lights. Navigation shows the bearing to daylight.";
            if(!game.EngineOn) return "Press I to start the engines.";
            if(game.InOrbit)
            {
                if(game.CrewOutside) return "Move the mouse to look for crew outside.";
                if(!game.Path.OrbitSafe && game.VerticalSpeed<0)
                    return "Descending in vacuum. H brakes and holds position. R levels pitch and bank.";
                if(!game.systems.IsOn("Instruments")) return "Switch on INST at the helm to enable warp navigation.";
                if(game.PowerPercent<Transfer.WarpReserve) return "Check power before warp.";
                if(!game.Route.DestinationSet)
                    return $"In orbit around {game.Route.Origin}. Nose down or hold C to descend. To travel, hold Option and click a world, or press M.";
                if(game.Route.Eclipsed && !game.Route.CanWait) return "Destination in eclipse. Hold a stable orbit until sunlight returns.";
                if(game.Route.Detour) return $"{OceanWorld.Name(game.Route.Obstacle)} stands before {game.Route.Destination}. Warp there first, or select another world.";
                if(game.Route.WaitRequired && !game.Route.CanWait) return "The planet obstructs the route. Climb until the path clears.";
                if(game.Route.WaitRequired) return "Press J to wait in orbit until the route clears.";
                if(game.AtLimit) return "Roll the mouse wheel up to go faster.";
                if(game.Path.OrbitSafe && !game.Holding && !game.Cruising)
                    return "Stable orbit. Let go and the ship coasts. T runs time at 30×. J aligns for warp.";
                if(game.DoorOpen) return "Press J to warp. Everything loose in the open room goes out as it starts.";
                return $"Press J to align and warp to {game.Route.Destination}, or hold Option and click the planet.";
            }
            if(game.Local.Aground) return "Aground. Hold S to back off, or Space to lift off.";
            if(game.Afloat) return "Afloat. W, A, S and D move the ship and the mouse turns it. X holds it against wind and current. Hold Space to lift off.";
            if(game.Hovering)
            {
                if(game.TippedOver) return "The ship is tipped over. Press R to level it. Space still climbs and C still descends.";
                if(game.GearApproach) return "Press L to lower the landing gear. Brake with X or H before touchdown.";
                if(game.LimitReached) return "Roll the mouse wheel up to go faster.";
                if(game.LandingHoldAvailable)
                    return game.SoftSink || game.Holding && game.PilotSpeed<=HullDamage.GearLimit
                        ? "Hold C to land. Release to hover."
                        : game.Holding ? "Wait for Swift to slow down." : "Tap X to brake before landing.";
                if(game.GearDown) return "Tap C to descend. You keep sinking when you let go. X or H brakes and holds.";
                if(game.Sun.Direction.y<0)
                    return "Follow TO DAY on navigation for daylight. Hold Option to adjust cabin and porch lights at the helm.";
                return "Hold W to go. Pull the nose up or hold Space to climb. The mouse wheel limits your speed. X brakes to a stop.";
            }
            if(game.DoorOpen) return game.ObservedHull==ShipType.Swift
                ? "Stand clear of the side door, aim through the opening and press E to close it. Check AIR + H2O on the left screen."
                : "An open door uses suit oxygen. Hold Option and select SEAL + LOCK on Habitat to pressurize.";
            return "Hold Space to lift off, then W to go. L raises or lowers the landing gear. Check for GEAR 4/4 before landing.";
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

        Rect BuildReading(float w)
        {
            if(!ShowFps || !game.Settings.hud || game.Paused) return default;
            float width=fpsLabel==null?96:190;
            return new Rect(w-18-width,6,width,26);
        }

        void OnGUI()
        {
            if(Snapshots.HidingText) return;
            if(KeyMap.ScreenEvent(Event.current)) { Event.current.Use(); return; }
            KeyMap.ReadLegends(GUI.skin.label.font ?? GUI.skin.font);
            if(game.Reading) { game.Book.Draw(game); WindowMessages(); return; }
            Hands.Begin();
            if(game.QuestsOpen) { DrawQuests(); WindowMessages(); return; }
            if(game.Map.Open) { game.Map.Draw(game); WindowMessages(); return; }
            bool crew=game.Crew?.MenuOpen==true;
            bool creative=game.weather.DebugPanel.Open;
            if (!creative && Event.current.type!=EventType.Repaint && (!game.Paused || shots.Framing) && !crew) return;
            face ??= new GUIStyle(GUI.skin.label);
            float scale=(game.Pack.Open || creative) && !crew?WindowScale:Mathf.Min(Screen.width/1280f,Screen.height/800f);
            // The title and the crew menu need the whole height.
            if(!creative && !crew && !game.Pack.Open && (!game.AtTitle || game.TitleSettings)) scale*=game.Settings.Text;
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
                if(game.TitleSettings) SettingsPanel(w,h);
                else Title(w,h);
            }
            else if (game.Pack.Open) { DrawInventory(w,h); WindowMessages(); return; }
            else if(creative) { DrawCreative(w,h); WindowMessages(); return; }
            else if(game.weather.DebugPanel.Aiming) { DrawPlacement(w,h); WindowMessages(); return; }
            else
            {
                if(game.Bunk?.Waking==true && !game.Paused && !game.Lost)
                {
                    float shade=game.Bunk.Shade;
                    if(shade>0) Fill(0,0,w,h,new Color(0,0,0,shade));
                    return;
                }
                DrawHud(w,h,scale);
                if(!game.Paused && !game.ReadingPanel) DrawPad(w,h);
                if(!game.Lost && !shots.Framing) Present(w,h,false);
            }

            if(Event.current.type!=EventType.Repaint || game.AtTitle || game.Paused) return;
            bool testing=game.TestFlight;
            var build=BuildReading(w);
            if(build.width==0)
            {
                if(testing) DrawWeatherDebug(w);
                return;
            }
            // The release identifier is legible even before the first FPS sample.
            bool rate=fpsLabel!=null;
            float left=build.x;
            Fill(left,build.y,build.width,build.height,panel);
            Text(left,5,BuildLabel,14,frost,96,true);
            if(rate)
            {
                Fill(left+96,12,1,14,muted);
                Text(left+97,5,fpsLabel,14,frost,93,true);
                DrawLayer(w,h);
                if(game.Settings.numbers!=1) DrawSounds(w);
                DrawLinks(w);
            }
            if(rate || testing) DrawWeatherDebug(w);
        }

        // Simulation prompts also feed other readers. Pick the first action before
        // translating its key, even when a machine puts a reading ahead of it.
        static readonly System.Text.RegularExpressions.Regex actionKey=
            new(@"(?:^|\n| {3,})(?:Hold )?(?:[A-Z]|Space|Tab|Shift|Ctrl|Option|F1|Left click|Right click|[Cc]lick) {2,}");
        static readonly System.Text.RegularExpressions.Regex detail=
            new(@"\n| {3,}| +[·/] +");
        const int AimLimit=40;
        const string HoldHint="Hold for options";
        const string Options=" · "+HoldHint;

        static string ShortAction(string act) => act switch
        {
            "E   Open it anyway by hand" => "E   Open anyway",
            "E   Open side door and unlock by hand" => "E   Unlock and open by hand",
            "E   Open now and hold on by hand" => "E   Open now by hand",
            _ when act.StartsWith("E   Open ") && act.EndsWith(" by hand") => "E   Open by hand",
            _ when act.StartsWith("E   Close ") && act.EndsWith(" by hand") => "E   Close by hand",
            "E   Open side door" or "E   Open the side door" or "E   Open the printer" or
                "E   Open the large printer" or "E   Open the furnace" or "E   Open the stern" => "E   Open",
            "E   Squeeze out through the gap" => "E   Squeeze out",
            "E   Squeeze in through the gap" => "E   Squeeze in",
            "E   Close side door" => "E   Close",
            "E   Lay hose on wet oil or lower into hole" => "E   Lay hose on seep or in hole",
            "E   Compost bin" => "E   Open compost bin",
            "E   Open it anyway" => "E   Open anyway",
            "E   Open now and hold on" => "E   Open now",
            "E   Open side door and unlock" => "E   Unlock and open",
            "E   Lower stern ramp and unlock" => "E   Unlock and lower ramp",
            "E   Take the helm" => "E   Take helm",
            "E   Load sealed Cellarers onto Drover and take tray" => "E   Load Cellarers and take tray",
            "E   Press a refill into the ship's foam" => "E   Refill ship foam",
            "No foam left. It fills at a home or a port" => "Refill foam at home or port",
            "The hose does not reach. Park nearer to a reel" => "Park nearer to the reel",
            "Bring the power cable from your shelter or power post" => "Bring the shelter or post power cable",
            "Oil pump connected. Stow the power cable at the shelter socket." => "Pump connected. Stow at shelter socket",
            "Oil pump connected. Stow the power cable at the power post." => "Pump connected. Stow at power post",
            "Oil pump connected. Use another ship socket" => "Pump connected. Use another ship socket",
            "Bring the Dray cable from the port side door" => "Bring Dray cable from port door",
            "No power. Connect the shelter’s power cable to Swift" => "Connect shelter power cable to Swift",
            "No power. Connect the power post to the ship" => "Connect the power post to the ship",
            "No power. Use the power post lever until the ship is charging your home" => "Set power post to draw from ship",
            _ when act.StartsWith("E   Set down sealed ") => "E   Set down case and connect power",
            _ when act.StartsWith("Fit the fuel cell ") => "Fit or set down the fuel cell",
            _ when act.StartsWith("Hold click   Fell ") => "Hold click   Fell tree",
            "Hold E   Put both Cellarers and their starter into cold sleep" => "Hold E   Put Cellarers in cold sleep",
            _ when act.StartsWith("E   Pick up sealed ") && act.Length>AimLimit => "E   Pick up sealed case",
            _ when act.StartsWith("Hold E   Lift ") && act.Length>AimLimit => "Hold E   Lift with soil",
            _ when act.StartsWith("E   Open case and set ") && act.Length>AimLimit => "E   Open case and set plant",
            _ when act.StartsWith("Needs power.") => "Needs power",
            _ when act.StartsWith("Outlet blocked.") => "Clear the outlet grille",
            _ => act
        };

        internal static string AimText(string prompt,string door,bool vacuum,bool teach)
        {
            var key=actionKey.Match(prompt);
            var split=detail.Match(prompt,key.Success?key.Index+key.Length:0);
            string action=prompt[key.Index..(split.Success?split.Index:prompt.Length)].Trim();
            bool use=action.StartsWith("E   ");
            string label=ShortAction(action);
            if(use && door!=null && !action.Contains("unlock") && !action.Contains("anyway") &&
                !action.Contains("Open now") && !action.Contains("by hand"))
                label="E   "+door;

            // A warning always displaces the lesson. Never append a second fact.
            string warning=null;
            if(use)
            {
                if(prompt.Contains("m/s outside")) warning=vacuum?"No air outside":"Fast flight";
                else if(prompt.Contains("Only ") && prompt.Contains("of suit air")) warning="Low suit air";
                else if(prompt.Contains("Everything loose")) warning="Loose items fly out";
                else if(prompt.Contains("The air goes out") || action.Contains("Open now"))
                    warning=vacuum && action.Contains("side door")?"No air outside":"Air escapes";
                else if(prompt.Contains("Open water outside")) warning="Water outside";
                else if(prompt.Contains("wind will bend")) warning="Wind can bend door";
                else if(prompt.Contains("Hard wind")) warning="High winds";
                else if(prompt.Contains("Check drop")) warning="Check drop";
                else if(prompt.Contains("behind it")) warning="Buried door";
                else if(prompt.Contains("Boarding drops the plug")) warning="Drops cable";
                else if(prompt.Contains("needs power") || prompt.Contains("Needs power") || prompt.Contains("needs ship power")) warning="No power";
            }
            else if(!key.Success && split.Success && action is ("Soil press" or "Wind turbine" or "Solar panel" or "Air unit" or "Thermometer" or "Foam socket"))
            {
                // On a machine without a switch keep the reason it stopped.
                string state=prompt[(split.Index+split.Length)..];
                var next=detail.Match(state);
                if(next.Success)
                    state=state.Contains(" kW")?state[(next.Index+next.Length)..]:state[..next.Index];
                label=action.Length+3+state.Length<=AimLimit?action+" · "+state:state;
            }
            else if(action=="Oil tank" && split.Success)
            {
                int last=prompt.LastIndexOf("    ",System.StringComparison.Ordinal);
                if(last>split.Index) label=prompt[(last+4)..].Trim();
            }
            else if(action=="Pillow tank" && prompt.EndsWith("   Empty")) label="Pillow tank empty";
            else if(action=="Pillow tank" && prompt.EndsWith("   Canister full")) label="Canister full";
            else if(prompt.Contains("Put a canister on your belt")) label="Equip an oil canister";
            else if(prompt.Contains("Empty the pillow tank")) label="Empty the pillow tank to pack";
            else if(action=="Hull tear") label="Fit a hull plate or seal with foam";
            if(warning!=null)
            {
                if(label.Length+3+warning.Length>AimLimit && label.EndsWith(" by hand"))
                    label=label[..^8];
                if(label.Length+3+warning.Length>AimLimit && warning=="Loose items fly out")
                    warning="Items fly out";
                return label+" · "+warning;
            }
            return use && teach && label.Length+Options.Length<=AimLimit ? label+Options : label;
        }

        // Check before the safety net for custom names, including the translated key.
        internal static bool ValidAim(string label) => label.Length<=AimLimit &&
            !label.Contains('\n') && !label.Contains("    ") && label.IndexOf('·')==label.LastIndexOf('·');

        void AimLine(string label,float w,float top,int size,Color ink,bool wheel=false,bool doorHint=false,float walkingHeight=0)
        {
#if UNITY_EDITOR
            if(!ValidAim(label) && UnityEditor.SessionState.GetBool(FlightSettings.FlightChecksSession,false))
                Debug.LogError($"Aim line ({label.Length}): {label}");
#endif
            // A player or cargo name can be longer than a stock label.
            if(label.Length>AimLimit) label=label[..(AimLimit-1)].TrimEnd()+"…";
            using var type=Printed();
            face.fontSize=size;
            float actionWidth=PadSigns.Measure(label,game.Hands.Sony,face)+12;
            float width=actionWidth+(wheel?22:0);
            if(doorHint)
            {
                face.fontSize=size-1;
                width+=12+PadSigns.Measure(HoldHint,game.Hands.Sony,face);
            }
            float scale=Mathf.Min(1,(w-2*VisorInset(w))/width);
            float left=(w-width*scale)*.5f;
            if(walkingHeight>0)
            {
                var glass=FurnaceGlass(w,walkingHeight);
                float height=(size+12)*scale;
                if(glass.Overlaps(new Rect(left,top,width*scale,height)))
                    top=glass.yMax+height<=walkingHeight?glass.yMax:Mathf.Max(0,glass.yMin-height-6);
            }
            var matrix=GUI.matrix;
            GUI.matrix=matrix*Matrix4x4.TRS(new Vector3(left,top),Quaternion.identity,new Vector3(scale,scale,1));
            VisorStrip(new Rect(0,2,width,size+10));
            if(wheel)
            {
                GUI.color=Brass;
                GUI.DrawTexture(new Rect(6,7,17,17),SignFor(4));
                GUI.color=Color.white;
            }
            Plain(wheel?22:0,0,label,size,ink,actionWidth,TextAnchor.MiddleCenter);
            if(doorHint)
                Plain(actionWidth,0.5f,HoldHint,size-1,muted,width-actionWidth,TextAnchor.MiddleCenter);
            GUI.matrix=matrix;
        }

        // Keep the prompt below the tilted glass even when the aim rests on the count.
        Rect FurnaceGlass(float w,float h)
        {
            if(!game.AtFurnace(out var view,out var fitting) ||
                !view.Stoves.TryGetValue(fitting.Id,out var stove) ||
                stove.model is not MakerFurnace furnace || !furnace.PoweredGlass) return default;
            var glass=furnace.PoweredGlass;
            if(glass.InverseTransformPoint(game.eyes.transform.position).z>=0) return default;
            Vector2 min=Vector2.positiveInfinity,max=Vector2.negativeInfinity;
            for(int x=-1;x<=1;x+=2)
            for(int y=-1;y<=1;y+=2)
            {
                var point=game.eyes.WorldToViewportPoint(glass.TransformPoint(.340f*x,.112f*y,0));
                if(point.z<=0) return default;
                Vector2 corner=new(point.x*w,(1-point.y)*h);
                min=Vector2.Min(min,corner);
                max=Vector2.Max(max,corner);
            }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y+6);
        }

        (string prompt,string verb,bool vacuum,bool teach) lastWalkingInputs;
        string walkingLabel;
        bool walkingDoorHint;

        void WalkingAction(string prompt,float w,float h)
        {
            bool choices=game.ActionChoices;
            bool door=game.DoorChoices;
            string verb=door?game.DoorVerb:null;
            bool vacuum=game.AmbientPressure<Expedition.Vacuum;
            bool teach=choices && (door?game.Settings.hints:game.Hands.TeachWheel);
            var inputs=(prompt,verb,vacuum,teach);
            if(inputs!=lastWalkingInputs)
            {
                string label=AimText(prompt,verb,vacuum,teach);
                // Split only after AimText has given warnings and the length limit priority.
                walkingDoorHint=door && label.EndsWith(Options,System.StringComparison.Ordinal);
                walkingLabel=walkingDoorHint?label[..^Options.Length]:label;
                lastWalkingInputs=inputs;
            }
            bool wheel=choices && !door && walkingLabel.StartsWith("E   ");
            AimLine(game.Hands.Prompt(walkingLabel),w,WalkingActionTop(h),17,Ivory,wheel,walkingDoorHint,h);
        }

        float WalkingActionTop(float h)
        {
            float centre=h*.5f, top=centre+14;
            if(!game.AtPrinter() || game.Goods.SwiftScreen is not Transform glass) return top;

            // Project the lit pane in HUD units so zoom and text size can change independently.
            float upper=h, lower=0;
            for(int x=-1;x<=1;x+=2)
            for(int y=-1;y<=1;y+=2)
            {
                var corner=glass.TransformPoint(x*.247f,y*.082f,0);
                var point=game.eyes.WorldToViewportPoint(corner);
                if(point.z<=0) return top;
                float edge=(1-point.y)*h;
                upper=Mathf.Min(upper,edge);
                lower=Mathf.Max(lower,edge);
            }
            const float gap=8, line=30;
            if(top>=lower+gap || top+line<=upper-gap) return top;
            // Prefer the usual side at centre. Near the top rim, stay close to the aim.
            if(upper>line+gap && (lower+gap+line>h || centre-upper+14<lower-centre))
                return Mathf.Min(centre-14,upper-gap)-line;
            return Mathf.Min(h-line,lower+gap);
        }

        void WalkingAim(float w,float h)
        {
            string prompt=game.Target??game.Prompt;
            if(game.Build?.Active!=true && (game.Settings.dot==2 || game.Settings.dot>0 && prompt.Length>0))
            {
                Plate(new Rect(w*.5f-3,h*.5f-3,6,6),Graphite,3);
                Plate(new Rect(w*.5f-2,h*.5f-2,4,4),Ivory,2);
            }
            if(game.CallingShip) Banner(prompt,h-147,w);
            else if(prompt.Length>0) WalkingAction(prompt,w,h);
            if(game.FounderLabel() is string tags) FounderStrip(tags,h-186,w);
        }

        void DrawHud(float w,float h,float scale)
        {
            if (game.Paused && !shots.Framing) { SettingsPanel(w,h); return; }
            if (game.Lost)
            {
                if(!game.ShowingRestart) return;
                Fill(0,0,w,h,new Color(.006f,.009f,.014f,.88f));
                using var type=Printed();
                string cause=string.IsNullOrEmpty(game.damage.Fault)?"Pressure hull lost":game.damage.Fault;
                bool landing=!game.TestFlight && !game.Crew.Active && Journey.SavedShip!=null;
                Plain(0,h/2-(landing?122:87),cause,38,Color.Lerp(CabinLight.Flare,Ivory,.45f),w,TextAnchor.MiddleCenter);
                if(landing) Plain(0,h/2-53,"Restart at your last landing",28,Ivory,w,TextAnchor.MiddleCenter);
                bool pad=game.Hands.OnPad;
                string restart=pad?Hands.Sign(Btn.Cross).ToString():KeyMap.Cap("Enter");
                string menu=pad?Hands.Sign(Btn.Options).ToString():KeyMap.Cap("Escape");
                Plain(0,h/2+(landing?48:13),$"{restart}  Restart flight         {menu}  Menu",26,Ivory,w,TextAnchor.MiddleCenter);
                return;
            }
            if(game.damage.Surveying) { DrawDamageSurvey(w,h); return; }
            if(!game.Exterior) DrawBody(w,h);
            if (game.Recovery>0) Fill(0,0,w,h,new Color(0,0,0,game.Recovery));
            bool helm=game.Seat==Expedition.Station.Helm;
            var chosen=game.Settings;
            if(game.Pack.Scoped && !game.Exterior) DrawMonocular(w,h);
            // Somebody drifting outside always sees the line and the air that is left.
            bool bare=!chosen.hud && !game.Walk.Floating;
            if(!bare || game.AirWarning || game.OnSuit && game.Air<25) LifeDisplay(w,h,!game.Paused && !game.Exterior);
            if(bare || game.ReadingPanel) return;
            if(game.CraneSeen)
            {
                // Everything else on the screen belongs to a place that he does not look at.
                Strip(game.Prompt,h-57,w);
                return;
            }
            if(game.Pack.Scanner.Operating && !game.Exterior)
                DrawScanner(w,h);
            if(!helm && game.Behind) RideDisplay(w,h);
            questWorkshop=null;
            questCard=default;
            // Under sees Square and Circle as soon as the pointer toggles this frame.
            bool aimingAtHelm=helm && game.Hands.OnPad && game.Hands.Under(game)==Ctx.Aim;
            if(chosen.hud && !game.Exterior && !game.Writing && game.Hands.Line<0 && !game.pointer.MapFocused &&
                !aimingAtHelm && (!game.Walk.Floating || game.QuestPin==Quest.Nose) && (!game.Hands.ToolRing || game.Pack.ScannedOre!=null) && !game.Build.Choosing)
                DrawQuestPin();
            if(chosen.hud && !game.Writing) DrawExperience(w,h);
            if(helm) LandedHint(w,h);
            if(chosen.markers) DrawPins(w,h,scale);
            else
            {
                placeTags.Clear();
                if(questCard.width>0) placeTags.Add(questCard);
            }
            if (game.Stuck.Length>0) Banner(game.Stuck,Inventory.OnFoot(game)?h-236:h-128,w);
            // From outside no panel can say it.
            else if(helm && game.Exterior && game.avionics.NoRocks) Banner($"NO ROCKS WITHIN {RockFinds.Reach*.001:0} KM",h-128,w);
            if(game.Exterior) return;
            if(game.Pack.Scoped) { AimMode(w,h); return; }
            if(game.Walk.Floating)
            {
                LineDisplay(w,h);
                return;
            }
            bool onFoot=Inventory.OnFoot(game);
            // The wheel owns the digits and the aim. At large type sizes its
            // footer meets the belt, but a low air warning still has priority.
            if(onFoot && game.Hands.ActionWheel)
            {
                DrawActionWheel(w,h);
                return;
            }
            if(onFoot && game.Hands.ToolRing)
            {
                DrawToolRing(w,h);
                return;
            }
            if(onFoot && !pageEdge) PrepareWheel();
            if(onFoot && game.Build is { Choosing:true } build && build.Wheel.Seen>0)
            {
                DrawWheel(build.Wheel,w,h);
                return;
            }
            if(onFoot && (game.Hands.Line>=0 || game.Writing)) return;
            if(chosen.hud && !shots.Framing && !game.Pack.Scanner.Aiming && !game.pointer.MapFocused &&
                game.Crew?.Display is CrewDisplay crew) DrawNames(crew,w,h);
            if(onFoot) DrawHotbar(w,h,scale);
            if(onFoot) DrawBuild(w,h);
            if(onFoot && game.BareHands)
            {
                float work=Mathf.Max(Hands.HoldProgress(game.Uprooting,Expedition.Digging),
                    Hands.HoldProgress(game.Fauna.SleepProgress,FaunaField.PairSeconds));
                HoldBar(w*.5f,h,Mathf.Max(work,game.Feet.BoardingProgress));
            }
            if(onFoot && game.Walk.State==Spacewalk.Phase.Clipped) LineClipped(w,h,game.Target==null && game.Prompt.Length==0);
            if(chosen.markers && helm && !game.pointer.MapFocused) NavMarker(scale);
            if ((helm || game.Seat==Expedition.Station.Riding) && game.pointer.Free) game.pointer.Draw(scale);
            else if(onFoot && !game.Pack.Scanner.Aiming) WalkingAim(w,h);
            else if (game.Target!=null && !game.Pack.Scanner.Aiming)
            {
                if(chosen.dot>0 && !game.Behind) Fill(w*.5f-2,h*.5f-2,4,4,amber);
                // The switches stay in sight at the helm, so their name keeps small.
                if (helm) AimLine(game.Hands.Say(AimText(game.Target,null,false,false)),w,h*.5f+9,13,amber);
                else Strip(game.Target,h-57,w);
            }
            else if (chosen.dot==2 && !game.pointer.MapFocused && !game.Route.Active && !game.Pack.Scanner.Aiming && helm)
                Fill(w*.5f-1.5f,h*.5f-1.5f,3,3,CabinLight.Alpha(frost,.62f));
        }

        void DrawNames(CrewDisplay crew,float w,float h)
        {
            var names=crew.NearbyNames(w,h);
            if(names.Count==0) return;
            var aim=new Rect(w*.5f-32,h*.5f-32,64,64);
            var prompt=new Rect(w*.5f-200,h*.5f+8,400,44);
            int drawn=0,checks=0;
            var chat=game.Crew.Get<CrewChat>();
            using var type=Printed();
            bool TryName(CrewDisplay.NameTag tag)
            {
                string name=tag.pilot.Name;
                if(string.IsNullOrEmpty(name)) return false;
                bool help=tag.pilot.Help!=null && Time.unscaledTime<tag.pilot.HelpUntil;
                if(help) name+="  •  "+tag.pilot.Help;
                face.fontSize=15;
                float width=StarMap.Measure(face,name)+20;
                var box=new Rect(tag.at.x-width*.5f,tag.at.y-28,width,26);
                if(box.Overlaps(aim)) box.y=aim.y-32;
                var space=new Rect(box.x-4,box.y-4,width+8,34);
                if(space.x<0 || space.xMax>w || space.y<54 || space.yMax>h-112 ||
                    space.Overlaps(prompt) || StarMap.Overlaps(placeTags,space)) return false;
                checks++;
                if(Physics.Linecast(game.eyes.transform.position,tag.head,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
                placeTags.Add(box);
                VisorStrip(box);
                Plain(box.x,box.y-2,name,15,help?amber:tag.party?water:frost,width,TextAnchor.MiddleCenter);
                float glow=chat?.Glow(tag.pilot.Peer)??0;
                if(glow>0)
                {
                    var rim=CabinLight.Alpha(water,glow);
                    Fill(box.x,box.y,width,2,rim);
                    Fill(box.x,box.yMax-2,width,2,rim);
                    Fill(box.x,box.y+2,2,box.height-4,rim);
                    Fill(box.xMax-2,box.y+2,2,box.height-4,rim);
                }
                drawn++;
                return true;
            }
            // One deliberate look, the two nearest, then room for party members.
            int focus=-1;
            float best=52*52;
            for(int i=0;i<names.Count;i++)
                if(names[i].aim<best) { best=names[i].aim; focus=i; }
            if(focus>=0) TryName(names[focus]);
            for(int i=0;i<names.Count && drawn<4 && checks<8;i++)
            {
                var tag=names[i];
                if(i!=focus && tag.distance<=CrewDisplay.NamesWithin && (tag.party || i<2)) TryName(tag);
            }
        }

        void WindowMessages()
        {
            if(Event.current.type!=EventType.Repaint || game.AtTitle || game.Lost) return;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(scale<=0) return;
            face??=new GUIStyle(GUI.skin.label);
            presence=1;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            LifeDisplay(Screen.width/scale,Screen.height/scale);
            Present(Screen.width/scale,Screen.height/scale,true);
        }

        void Present(float w,float h,bool window)
        {
            if(Event.current.type!=EventType.Repaint || TitleView.Covers) return;
            string danger=game.Danger;
            // A danger or a painted quest completion owns the transient slot.
            // ReadRow only spends visible time, so other results can wait.
            if(danger!=null)
            {
                MessagePlate(danger,w*.5f,window?5:35,w,CabinLight.Flare);
                return;
            }
            if(replyFrame==Time.frameCount) return;
            if(window)
            {
                string result=game.ReadRow(false);
                if(!string.IsNullOrEmpty(result))
                {
                    var point=game.AnswerPoint/GUI.matrix.m00;
                    float y=h-point.y;
                    MessagePlate(result,point.x,y<148?y+46:y-80,w,water);
                }
                return;
            }
            var hands=game.Hands;
            if(game.ReadingPanel || game.Paused || !game.Settings.hud || game.damage.Surveying || game.Pack.Scoped ||
                hands.ToolRing || game.Build?.Choosing==true || hands.Line>=0 || game.Writing) return;
            bool action=game.Target!=null || game.Prompt.Length>0 || game.Stuck.Length>0 || game.CraneSeen ||
                game.Walk.State==Spacewalk.Phase.Clipped || game.Walk.Floating || game.Pack.Scanner.Aiming;
            bool build=game.Build?.Active==true;
            bool free=!action && !build && !game.Exterior && !game.pointer.AirFocused;
            bool answer=game.Answer.Length>0 && game.AnswerAt==Expedition.Surface.World;
            // Some doors refuse with the prompt itself. Keep the sound and
            // let the result take over if the player turns away.
            bool onPrompt=answer && !game.Pack.Scanner.Aiming && !game.Exterior &&
                (game.Target==game.Answer || game.Target==null && Inventory.OnFoot(game) &&
                    (game.HatchAnswerInPrompt || game.Prompt==game.Answer ||
                        game.Answer==Expedition.ConfirmOpen && game.Prompt.Contains("Open it anyway")));
            bool scanHint=!game.Exterior && game.Pack.Scanner.Aiming && game.ScanAdvice();
            string text=game.ReadRow(free || scanHint,questCard.width>0 &&
                (visorQuest==Quest.Power || visorPlan.Machine==HomeKind.PowerPost));
            if(string.IsNullOrEmpty(text) || onPrompt || text==game.Stuck ||
                questCard.width>0 && (text==visorPlan.Current || text==visorPlan.Missing)) return;
            float above=action?168:128;
            if(Inventory.OnFoot(game) && !game.Walk.Floating)
            {
                // The 35-unit result must clear the expanded belt even after looking away.
                above=Mathf.Max(above,142);
                // Keep the action and the preview readable.
                string prompt=game.Target??game.Prompt;
                if(prompt.Length>0) above=prompt.Contains('\n')?234:188;
                if(game.FounderLabel()!=null) above=Mathf.Max(above,188)+39;
                if(build) above=Mathf.Max(above,prompt.Length>0?268:222);
                if(game.Stuck.Length>0) above=Mathf.Max(above,276);
            }
            if(game.Walk.Floating && game.RelayHands!=null) above=175;
            if(text==Expedition.CrateRefusal) CrateWarning(w*.5f,h-above+35);
            else if(answer && Stuff.IsOre(game.Pickup)) PickupPlate(w*.5f,h-above);
            else MessagePlate(text,w*.5f,h-above,w,answer?water:frost);
        }

        void PickupPlate(float center,float y)
        {
            using var type=Printed();
            var item=game.Pickup;
            var (weight,target)=game.PickupParts;
            string name=Items.Of(item).Name;
            var style=face.fontStyle;
            face.fontSize=14;
            float label=face.CalcSize(new GUIContent(name)).x+10;
            float amount=face.CalcSize(new GUIContent(weight)).x+14;
            face.fontStyle=FontStyle.Bold;
            face.fontSize=17;
            float end=face.CalcSize(new GUIContent(target)).x+26;
            float width=36+label+amount+end;
            var card=new Rect(center-width/2,y,width,35);
            var cell=new Rect(card.xMax-end,y,end,35);
            VisorStrip(card);
            KitCard(card,Lip);
            Plate(cell,CabinLight.Selected,8);
            Plate(cell,CabinLight.Sounding,8,1);
            Plain(cell.x,y+2,target,17,CabinLight.Sounding,end,TextAnchor.MiddleCenter);
            face.fontStyle=style;
            game.Map.Signs.Draw(new Vector2(card.x+18,card.center.y),19,PlaceKind.Ore,
                Landmark.Tint(PlaceKind.Ore),Crafting.Plain(Stuff.Ore(item)));
            Plain(card.x+36,y+3.5f,name,14,Ivory,label,TextAnchor.MiddleLeft);
            Plain(card.x+36+label,y+3.5f,weight,14,CabinLight.Sounding,amount,TextAnchor.MiddleLeft);
        }

        static Texture2D warningTriangle;

        void CrateWarning(float center,float bottom)
        {
            using var type=Printed();
            face.fontSize=13;
            float width=face.CalcSize(new GUIContent(Expedition.CrateLeft)).x+24;
            var card=new Rect(center-(width+56)/2,bottom-52,width+56,52);
            VisorStrip(card);
            Plate(card,Graphite,6);
            Plate(card,Brass,6,1);
            float x=card.x,y=card.y;
            if(!warningTriangle)
                warningTriangle=Bake(36*Fine,32*Fine,"Pickup warning",(i,j)=>
                    new Color(1,1,1,Mathf.Clamp01(.5f+j*18/32-Mathf.Abs(i-18*Fine))));
            GUI.DrawTexture(new Rect(x+11,y+9,36,32),warningTriangle,ScaleMode.StretchToFill,true,0,Brass,0,0);
            Plate(new Rect(x+27,y+19,4,12),Graphite,2);
            Plate(new Rect(x+27,y+34,4,4),Graphite,2);
            Plate(new Rect(x+55,y+9,1,34),CabinLight.Alpha(Brass,.4f),0);
            var style=face.fontStyle;
            face.fontStyle=FontStyle.Bold;
            Plain(x+56,y,"Pack full",17,Brass,width,TextAnchor.MiddleCenter);
            face.fontStyle=style;
            Plain(x+56,y+23,Expedition.CrateLeft,13,Ivory,width,TextAnchor.MiddleCenter);
        }

        const int NoticeLimit=40;
        internal static bool ValidNotice(string text) =>
            text.Length<=NoticeLimit && !text.Contains('\n') && !text.Contains('\r');

        // Keep the full breakdown for the Builder and the flight record.
        internal static string BriefNotice(string text)
        {
            if(text.Length<=NoticeLimit) return text;
            if(text.StartsWith("Still ") && text.EndsWith(" again to leave the helm"))
                return text[6..].Replace("   "," ").Replace(" again to leave the helm"," again to leave");
            int missing=text.IndexOf(" missing",System.StringComparison.Ordinal);
            if(missing>0)
            {
                string need=text[..missing];
                if(need.Length>NoticeLimit-8 && need.Contains(" + ")) need=need[..need.IndexOf(" + ",System.StringComparison.Ordinal)];
                string route=text.Contains("SITE")?" · Map > Ship":"";
                return need.Length+8+route.Length<=NoticeLimit?need+" missing"+route:need+" missing";
            }
            return text;
        }

        bool SwiftJourney => game.Hull==ShipType.Swift && !game.Creative && game.Crew?.Active!=true;

        string NoticeLine(string text)
        {
            if(!SwiftJourney) return text;
#if UNITY_EDITOR
            if(!ValidNotice(text) && UnityEditor.SessionState.GetBool(FlightSettings.FlightChecksSession,false))
                Debug.LogError($"Notice ({text.Length}): {text}");
#endif
            if(text.Contains('\n') || text.Contains('\r')) text=text.Replace('\r',' ').Replace('\n',' ');
            if(text.Length<=NoticeLimit) return text;
            int end=NoticeLimit-1;
            if(char.IsHighSurrogate(text[end-1])) end--;
            return text[..end].TrimEnd()+"…";
        }

        void MessagePlate(string text,float x,float y,float w,Color tint)
        {
            text=NoticeLine(game.Hands.Prompt(SwiftJourney?BriefNotice(text):text));
            int size=15;
            float width;
            using var type=Printed();
            do
            {
                face.fontSize=size;
                width=PadSigns.Measure(text,game.Hands.Sony,face)+38;
                if(width<=w-48 || size<=11) break;
                size--;
            } while(true);
            width=Mathf.Min(width,w-48);
            float left=Mathf.Clamp(x-width/2,24,w-width-24);
            VisorStrip(new Rect(left,y,width,35));
            Plain(left,y+(21-size)*.5f,text,size,tint,width,TextAnchor.MiddleCenter);
        }
    }
}
