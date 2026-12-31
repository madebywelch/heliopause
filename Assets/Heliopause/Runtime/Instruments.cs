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

        public const string BuildNumber="0380";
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
            if(game.Seat!=lastStation || game.Limiter!=lastLimiter)
            {
                lastStation=game.Seat;
                lastLimiter=game.Limiter;
                revealDriveUntil=Time.unscaledTime+4;
            }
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

        void Text(float x,float y,string message,int size,Color color,float width=610,bool center=false,bool literal=false)
        {
            face.fontSize=size;
            color.a*=presence;
            face.normal.textColor=face.hover.textColor=face.active.textColor=face.focused.textColor=color;
            face.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            var r=new Rect(x,y,width,size+14);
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
            // Only the controls were translated. A name may itself be a key.
            face.fontSize=15;
            float width=PadSigns.Measure(label,game.Hands.Sony,face)+38;
            Fill((w-width)/2,y,width,35,panel);
            Plain(0,y+3,label,15,frost,w,TextAnchor.MiddleCenter);
            face.richText=rich;
        }

        void Strip(string text,float y, float w)
        {
            StripRow(text,y,w,35);
        }

        void StripRow(string text,float y,float w,float height)
        {
            face.fontSize=15;
            text=game.Hands.Say(text);
            float width=(Hands.Signed(text)?PadSigns.Measure(text,game.Hands.Sony,face):face.CalcSize(new GUIContent(text)).x)+38;
            Fill((w-width)/2,y,width,height,panel);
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
            if(game.steps.Overturned) return game.Outside?Kestrel.Active?"Face the outer ledge and press Space to climb. Open the hatch from the ledge.":"Face the open hatch and press Space to climb back inside.":
                "Overturned. Look at an edge and press Space to climb. Use the hatch to escape or take the helm to recover the ship.";
            if(game.Walk?.Left==true) return "The ship has gone on without you. Hold E and she comes back to pick you up.";
            if(game.Fall?.Active==true) return "You have left the ship and she waits for you. Hold E to be picked up, or press E at the steps or the ramp to climb aboard.";
            if(game.Walk?.Floating==true) return "Hold F to haul yourself back to the doorway. The reel brings you in when the air runs low. In fast air the line can break at 22 kN.";
            if(game.Outside) return game.OnSuit && game.Air<25 ? "Suit oxygen is low. Return to the hatch now." :
                "Aim at the hatch and press E to board. Hold Shift to run or Ctrl to crouch.";
            if(game.Route.Active && game.Sun.Flux>HullDamage.SolarLimit)
                return "The warp field keeps the heat of the star off the hull. Stay in warp until you are past it.";
            if(game.Sun.Flux>HullDamage.SolarLimit) return "Stellar heat is damaging the hull. Fly away from the star now.";
            if(HullDamage.SolarHeat(game.Sun.Flux)>0) return "High solar flux. Steer away from the star before the hull overheats.";
            if(game.GearDown && game.damage.GearLoad>=Avionics.GearCaution)
                return game.Local.Clearance<1.8f ? "Landing gear under load. Slow down and climb clear of the ground." :
                    "Airflow is straining the legs. Slow down or press L to retract them.";
            if(game.Exterior) return "Move the mouse to orbit the ship. Press V to return to first person.";
            if(game.damage.CanPatch) return $"{game.damage.Fault}. Hold O to inspect. At the hatch press F to {game.damage.PatchAction.ToLowerInvariant()}."+(game.damage.CanSeal?"":" Seal the leaks by hand with foam.");
            if(!game.damage.CanSeal && !game.damage.Debris) return $"{game.damage.Fault}. Hold O to locate the breach. {game.Foam.Filler.CanHint()}.";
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
                if(game.Aloft && game.DoorOpen && !game.InOrbit) return game.Tethers ? "A line clips on before the wind takes you out. Hold Ctrl near an open door to stay inside." : "There is no line this low. Hold Ctrl near an open door, or the wind takes you out.";
                if(game.RampUnsealed) return "Use E at the starboard control beside the stern opening to raise and seal the ramp.";
                if(game.SideHatchOpen && !game.steps.Laddered) return "Aim at the hatch and press E to close it before retracting the steps with B.";
                if(game.steps.CanOpen && game.steps.Fallback) return "The steps end above uneven ground. Check the drop before stepping off.";
                if(!game.Hovering && !game.InOrbit && !game.Afloat && !game.steps.Requested)
                    return "Press B to deploy the boarding steps. Aim at the hatch and press E to open it.";
                return "Press E at the chair, chart table or berth. The drive isolator is in engineering, aft of the hatch.";
            }
            if(game.Manifest.Unsecured) return "A case is still in hand. Set it down on the deck or strap it to the Drover. One that is outside at liftoff stays behind.";
            if(game.Route.Active) return "Press J to drop out of warp here and resume free flight.";
            if(game.Route.Assisting) return "Press J or steer to cancel the warp sequence.";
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
                if(game.Route.Detour) return $"{OceanWorld.Name(game.Route.Obstacle)} stands before {game.Route.Destination}. Warp there first, or select another world.";
                if(game.Route.WaitRequired && !game.Route.CanWait) return "The planet obstructs the route. Climb until the path clears.";
                if(game.Route.WaitRequired) return "Press J to wait in orbit until the route clears.";
                if(game.AtLimit) return "Already at the speed limit. Roll the mouse wheel up to go faster.";
                if(game.Path.OrbitSafe && !game.Holding && !game.Cruising)
                    return "Stable orbit. Let go and the ship coasts. T runs time at 30×. J aligns for warp.";
                if(game.DoorOpen) return "Press J to warp. Everything loose in the open room goes out as it starts.";
                return $"Press J to align and warp to {game.Route.Destination}, or hold Option and click the planet.";
            }
            if(game.Local.Aground) return "Aground. Hold S to back off, or Space to lift off.";
            if(game.Afloat) return "Afloat. W, A, S and D move the ship and the mouse turns it. X holds it against wind and current. Hold Space to lift off.";
            if(game.Hovering)
            {
                if(game.UpsideDown) return "The ship is upside down. Press R to level it. Space still climbs and C still descends.";
                if(game.GearApproach) return "Press L to lower the legs. Brake with X or H before touchdown.";
                if(game.LimitReached) return "At the speed limit. Roll the mouse wheel up to go faster.";
                if(game.GearDown) return "Tap C to descend. You keep sinking when you let go. X or H brakes and holds.";
                if(game.Sun.Direction.y<0)
                    return "Follow TO DAY on navigation for daylight. Hold Option to adjust cabin and porch lights at the helm.";
                return "Hold W to go. Pull the nose up or hold Space to climb. The mouse wheel limits your speed. X brakes to a stop.";
            }
            if(game.DoorOpen) return game.ObservedHull==ShipType.Swift
                ? "Stand clear of the side hatch, aim through the opening and press E to close it. Check AIR + H2O on the left screen."
                : "An open door uses suit oxygen. Hold Option and select SEAL + LOCK on Habitat to pressurize.";
            return "Hold Space to lift off, then W to go. L raises or lowers the legs. Check for GEAR 4/4 before landing.";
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
            if(Snapshots.HidingText) return;
            if(KeyMap.ScreenEvent(Event.current)) { Event.current.Use(); return; }
            if(game.Reading) { game.Book.Draw(game.Hands); WindowMessages(); return; }
            Hands.Begin();
            if(game.Map.Open) { game.Map.Draw(game); WindowMessages(); return; }
            bool crew=game.Crew?.MenuOpen==true;
            if (Event.current.type!=EventType.Repaint && (!game.Paused || shots.Framing) && !crew) return;
            face ??= new GUIStyle(GUI.skin.label);
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            // The title and the crew menu need the whole height.
            if(!crew && !game.Pack.Open && (!game.AtTitle || game.TitleSettings)) scale*=game.Settings.Text;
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
            else
            {
                DrawHud(w,h,scale);
                if(!game.Paused) DrawPad(w,h);
                if(!game.Lost && !shots.Framing) Present(w,h,false);
            }

            if(Event.current.type!=EventType.Repaint || game.TitleSettings || game.AtTitle && presence<=0) return;
            if(!game.AtTitle && game.Paused) return;
            bool testing=!game.AtTitle && (game.weather.DebugPanel.Open || game.TestFlight);
            if(!game.AtTitle && (!ShowFps || !game.Settings.hud))
            {
                if(testing) DrawWeatherDebug(w);
                return;
            }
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
                if(game.Settings.numbers!=1) DrawSounds(w);
                DrawLinks(w);
            }
            if(rate || testing) DrawWeatherDebug(w);
        }

        readonly System.Collections.Generic.HashSet<Almanac.Entry> introduced=new();
        Almanac.Entry introducing;
        float hintLeft;

        bool Introduce(Almanac.Entry page)
        {
            if(page==null || TitleView.Covers || game.Danger!=null || game.Answer.Length>0) return false;
            if(introduced.Add(page))
            {
                introducing=page;
                hintLeft=6;
            }
            if(page!=introducing || hintLeft<=0) return false;
            hintLeft-=Time.unscaledDeltaTime;
            return true;
        }

        // World prompts use wide spaces between choices and three between key and verb.
        static readonly System.Text.RegularExpressions.Regex actionKey=
            new(@"(?:^| {4,})(?:Hold )?(?:[A-Z]|Space|Tab|Shift|Ctrl|Option|F1|Left click|Right click) {2,}");

        void WalkingAction(string prompt,float w,float y)
        {
            var first=actionKey.Match(prompt);
            if(!first.Success) { Strip(prompt,y+3,w); return; }
            var next=first.Index==0?first.NextMatch():first;
            string left=game.Hands.Say(next.Success?prompt[..next.Index]:prompt);
            string right=next.Success?game.Hands.Say(prompt[next.Index..].TrimStart()):null;
            face.fontSize=17;
            float a=PadSigns.Measure(left,game.Hands.Sony,face)+32;
            float b=right==null?0:PadSigns.Measure(right,game.Hands.Sony,face)+32;
            float width=a+(right==null?0:8+b);
            float scale=Mathf.Min(1,(w-2*VisorInset(w))/width);
            var matrix=GUI.matrix;
            GUI.matrix=matrix*Matrix4x4.TRS(new Vector3((w-width*scale)*.5f,y+21*(1-scale)),Quaternion.identity,new Vector3(scale,scale,1));
            KitButtonFace(new Rect(0,0,a,42),left,first.Index==0);
            if(right!=null) KitButtonFace(new Rect(a+8,0,b,42),right,first.Index!=0);
            GUI.matrix=matrix;
        }

        void WalkingAim(float w,float h)
        {
            string prompt=game.Target??game.Prompt;
            bool showingPrompt=game.Target==null && prompt.Length>0;
            if(showingPrompt && game.Settings.hints && Introduce(game.PromptPage))
                prompt=prompt.Contains('\n')?prompt+"      F1   Almanac":"F1   Almanac\n"+prompt;
            if(game.Build?.Active!=true && (game.Settings.dot==2 || game.Settings.dot>0 && prompt.Length>0))
            {
                Plate(new Rect(w*.5f-3,h*.5f-3,6,6),Graphite,3);
                Plate(new Rect(w*.5f-2,h*.5f-2,4,4),Ivory,2);
            }
            // Centre at 910 on the 1080 canvas. Leave the rest of the row free for results.
            float top=h-147;
            if(prompt.Length>0)
            {
                int split=prompt.IndexOf('\n');
                if(split<0) WalkingAction(prompt,w,top);
                else
                {
                    WalkingAction(prompt[(split+1)..],w,top);
                    top-=46;
                    WalkingAction(prompt[..split].TrimEnd(),w,top);
                }
            }
            if(game.FounderLabel() is string tags) FounderStrip(tags,top-39,w);
        }

        void DrawHud(float w,float h,float scale)
        {
            if (game.Paused && !shots.Framing) { SettingsPanel(w,h); return; }
            if (game.Lost)
            {
                if(game.damage.Debris && Time.time-game.damage.LossTime<4) return;
                Fill(0,0,w,h,CabinLight.Alpha(CabinLight.Danger,.80f));
                string cause=string.IsNullOrEmpty(game.damage.Fault)?
                    "PRESSURE HULL LOST":game.damage.Fault.ToUpperInvariant();
                Text(0,h/2-60,cause,32,CabinLight.Flare,w,true);
                Text(0,h/2+4,"Enter    Restart flight       /       Esc    Menu",18,frost,w,true);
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
            if(!bare || (game.OnSuit?game.Air:game.CabinOxygen)<25) LifeDisplay(w,h);
            if(bare) return;
            if(game.CraneSeen)
            {
                // Everything else on the screen belongs to a place that he does not look at.
                Strip(game.Prompt,h-57,w);
                return;
            }
            if(game.Pack.Scanner.Operating && !game.Exterior)
            {
                DrawScanner(w,h);
                var scan=game.Pack.Scanner;
                if(chosen.hints && scan.Aiming && scan.Name!=null && game.Book.Named(scan.Name) is {kind:"Animal"} animal && Introduce(animal))
                    Strip(scan.Name+"      F1   Almanac",h-128,w);
            }
            if(helm) DriveDisplay(w,h);
            else if(game.Behind) RideDisplay(w,h);
            if(chosen.markers) DrawPins(w,h,scale);
            if (game.Stuck.Length>0) Strip(game.Stuck,Inventory.OnFoot(game)?h-236:h-128,w);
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
            if(onFoot && game.Hands.ToolRing)
            {
                DrawToolRing(w,h);
                return;
            }
            if(onFoot && game.Build is { Choosing:true } build && build.Wheel.Seen>0)
            {
                DrawWheel(build.Wheel,w,h);
                return;
            }
            if(onFoot && (game.Hands.Line>=0 || game.Writing)) return;
            if(onFoot) DrawHotbar(w,h);
            if(onFoot) DrawBuild(w,h);
            if(onFoot) HoldBar(w*.5f,h,Mathf.Max(game.Uprooting,game.Fauna.SleepProgress));
            if(onFoot && game.Walk.State==Spacewalk.Phase.Clipped) LineClipped(w,h,game.Target==null && game.Prompt.Length==0);
            if(chosen.markers && helm && !game.pointer.MapFocused) NavMarker(scale);
            if ((helm || game.Seat==Expedition.Station.Riding) && game.pointer.Free) game.pointer.Draw(scale);
            else if(onFoot && !game.Pack.Scanner.Aiming) WalkingAim(w,h);
            else if (game.Target!=null && !game.Pack.Scanner.Aiming)
            {
                if(chosen.dot>0 && !game.Behind) Fill(w*.5f-2,h*.5f-2,4,4,amber);
                // The switches stay in sight at the helm, so their name keeps small.
                if (helm) Text(0,h*.5f+9,game.Target,13,amber,w,true);
                else Strip(game.Target,h-57,w);
            }
            else if (chosen.dot==2 && !game.pointer.MapFocused && !game.Route.Active && !game.Pack.Scanner.Aiming && helm)
                Fill(w*.5f-1.5f,h*.5f-1.5f,3,3,CabinLight.Alpha(frost,.62f));
        }

        void WindowMessages()
        {
            if(Event.current.type!=EventType.Repaint || game.AtTitle || game.Lost) return;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            if(scale<=0) return;
            face??=new GUIStyle(GUI.skin.label);
            presence=1;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            Present(Screen.width/scale,Screen.height/scale,true);
        }

        void Present(float w,float h,bool window)
        {
            if(Event.current.type!=EventType.Repaint || TitleView.Covers) return;
            string danger=game.Danger;
            if(danger!=null) MessagePlate(danger,w*.5f,window?5:35,w,CabinLight.Flare);
            if(game.Settings.captions && game.Warning.Text.Length>0 && danger!=game.Warning.Text)
                Strip(game.Warning.Text,window?43:112,w);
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
            if(game.Paused || !game.Settings.hud || game.damage.Surveying || game.Pack.Scoped ||
                hands.ToolRing || game.Build?.Choosing==true || hands.Line>=0 || game.Writing) return;
            bool action=game.Target!=null || game.Prompt.Length>0 || game.Stuck.Length>0 || game.CraneSeen ||
                game.Walk.State==Spacewalk.Phase.Clipped || game.Walk.Floating || game.Pack.Scanner.Aiming;
            bool build=game.Build?.Active==true;
            bool free=!action && !build && !game.Exterior && danger==null && !game.pointer.AirFocused;
            bool answer=game.Answer.Length>0 && game.AnswerAt==Expedition.Surface.World;
            // Some doors refuse with the prompt itself. Keep the sound and
            // let the result take over if the player turns away.
            bool onPrompt=answer && !game.Pack.Scanner.Aiming && !game.Exterior &&
                (game.Target==game.Answer || game.Target==null && Inventory.OnFoot(game) &&
                    (game.HatchAnswerInPrompt || game.Prompt==game.Answer));
            string text=game.ReadRow(free);
            if(string.IsNullOrEmpty(text) || onPrompt || text==danger) return;
            float above=action?168:128;
            if(Inventory.OnFoot(game) && !game.Walk.Floating)
            {
                // The 35-unit result must clear the expanded belt even after looking away.
                above=Mathf.Max(above,142);
                // Keep the two possible action lines and the preview readable.
                string prompt=game.Target??game.Prompt;
                if(prompt.Length>0) above=prompt.Contains('\n')?234:188;
                if(game.FounderLabel()!=null) above=Mathf.Max(above,188)+39;
                if(build) above=Mathf.Max(above,prompt.Length>0?268:222);
                if(game.Stuck.Length>0) above=Mathf.Max(above,276);
            }
            if(game.Walk.Floating && game.RelayHands!=null) above=175;
            MessagePlate(text,w*.5f,h-above,w,answer?water:frost);
        }

        void MessagePlate(string text,float x,float y,float w,Color tint)
        {
            text=game.Hands.Say(text);
            int size=15;
            float width;
            do
            {
                face.fontSize=size;
                width=PadSigns.Measure(text,game.Hands.Sony,face)+38;
                if(width<=w-48 || size<=11) break;
                size--;
            } while(true);
            width=Mathf.Min(width,w-48);
            float left=Mathf.Clamp(x-width/2,24,w-width-24);
            Plate(new Rect(left,y,width,35),ink);
            Plain(left,y+(21-size)*.5f,text,size,tint,width,TextAnchor.MiddleCenter);
        }
    }
}
