using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        Texture2D emblem, still, shade;
        Material plain;
        float lastLimiter, revealDriveUntil;
        Expedition.Station lastStation;

        void OnDestroy()
        {
            if(blockSign) Destroy(blockSign);
            if(shade) Destroy(shade);
            if(plain) Destroy(plain);
            if(aperture) Destroy(aperture);
            pulseMask?.Dispose();
            if(stylus) Destroy(stylus);
        }

        // The mark of the game, drawn from Tools/Mark/Mark.svg.
        internal static Texture2D Insignia() => Resources.Load<Texture2D>("Mark");

        static Texture2D letters;

        // Mark and name together, spaced as in Tools/Mark/Name.svg.
        internal static void Masthead(Rect mark,Texture2D emblem)
        {
            if(!letters) letters=Resources.Load<Texture2D>("Name");
            float unit=mark.height/64;
            GUI.DrawTexture(mark,emblem);
            GUI.DrawTexture(new Rect(mark.x+84*unit,mark.y+16*unit,380*unit,32*unit),letters);
        }

        const float MenuWidth=322, ChoiceWidth=(MenuWidth-6)/2;
        readonly GUIContent titleLine=new();
        // The one that waits for a yes, and whether it is a new journey or a free flight.
        bool confirmNew, journey;

        internal void OpenTitleSettings()
        {
            confirmNew=false;
            game.TitleSettings=true;
        }

        // Opening a save is the safe default. Overwriting one always takes an
        // explicit click, away from the button that requested the new flight.
        internal void TitleInput(Hands k)
        {
            bool escape=k.Down(Act.Menu);
            bool enter=k.Down(Act.Enter);
            if(confirmNew)
            {
                if(escape || enter) confirmNew=false;
                return;
            }
            if(escape) game.TitleSettings=!game.TitleSettings;
            else if(enter && !game.TitleSettings)
            {
                if(Journey.Available) game.RequestContinue();
                else if(Journey.SaveError==null) RequestNew(true);
            }
        }

        void RequestNew(bool poor)
        {
            journey=poor;
            // An unreadable save still belongs to the player.
            if(Journey.HasFlight) confirmNew=true;
            else StartNew();
        }
        void StartNew()
        {
            if(journey) game.RequestJourney();
            else game.RequestNew();
        }

        bool SessionItem(float x,float y,string title,bool primary=false,string detail=null)
        {
            float height=string.IsNullOrEmpty(detail)?56:78;
            var r=new Rect(x,y,MenuWidth,height);
            game.Hands.Offer(r,primary,title);
            bool hover=game.Hands.On(r);
            var tint=hover?frost:primary?amber:muted;
            if(hover) Fill(x,y,r.width,height,CabinLight.Focus);
            if(hover || primary) Fill(x,y+13,3,height-26,amber);
            Text(x+18,y+9,title,22,tint,r.width-52);
            if(!string.IsNullOrEmpty(detail)) TitleDetail(x+18,y+39,detail,muted,r.width-37);
            if(primary || hover)
            {
                float right=r.xMax-21;
                Fill(right-20,y+27,20,1.6f,tint);
                var saved=GUI.matrix;
                GUI.matrix*=Matrix4x4.TRS(new Vector3(right,y+27.8f),Quaternion.Euler(0,0,45),Vector3.one);
                Fill(-9,-.8f,10,1.6f,tint);
                Fill(-.8f,-1,1.6f,10,tint);
                GUI.matrix=saved;
            }
            Fill(x,r.yMax-1,r.width,1,CabinLight.Alpha(muted,.30f));
            return game.Hands.Push(r);
        }

        void TitleDetail(float x,float y,string message,Color tint,float width)
        {
            if(string.IsNullOrEmpty(message)) return;
            titleLine.text=message;
            face.fontSize=15;
            while(face.fontSize>12 && face.CalcSize(titleLine).x>width) face.fontSize--;
            Text(x,y,message,face.fontSize,tint,width);
        }

        // Pale dunes move behind the labels. Keep a soft shadow under the text
        // column regardless of aspect ratio, leaving the ship in direct light.
        void ShadeMenu(float width,float height,float alpha)
        {
            if(Event.current.type!=EventType.Repaint || alpha<=0) return;
            if(!shade)
            {
                const int n=128;
                shade=new Texture2D(n,1,TextureFormat.RGBA32,false,true) {wrapMode=TextureWrapMode.Clamp};
                for(int i=0;i<n;i++)
                    shade.SetPixel(i,0,CabinLight.Alpha(Color.white,Mathf.SmoothStep(.88f,0,Mathf.InverseLerp(.42f,1,(float)i/(n-1)))));
                shade.Apply(false,true);
            }
            GUI.color=CabinLight.Alpha(CabinLight.Hull,alpha);
            GUI.DrawTexture(new Rect(0,0,width,height),shade);
            GUI.color=Color.white;
        }

        void Title(float w,float h)
        {
            var picture=game.Picture;
            if(!game.Pictured && !(game.Boarding && picture)) Still(w,h);
            presence=picture ? picture.MenuAlpha : game.Boarding ? 0 : 1;
            // Looking up the letters for the first time takes a fifth of a second.
            // Draw the menu once, too faint to see, while the screen is still dark.
            bool dark=picture && picture.Shown<=0 && !game.Boarding;
            if(dark) presence=.001f;
            if(presence<=0) return;
            if(!emblem) emblem=Insignia();
            if(!game.Boarding)
            {
                game.Hands.TitleAsks=confirmNew;
                game.Hands.Page(confirmNew?2:1);
            }
            float x=Mathf.Max(58,w*.063f), y=h*.082f;
            ShadeMenu((x+MenuWidth)*2,h,presence*(picture?picture.RestAlpha:1));
            bool named=picture && picture.Named;
            if(!named)
            {
                GUI.color=new Color(1,1,1,presence);
                Masthead(new Rect(x-5,y,78,78),emblem);
                GUI.color=Color.white;
            }
            // Left alone, the menu steps back behind the picture. The name stays.
            if(picture) presence*=picture.RestAlpha;
            bool live=GUI.enabled;
            GUI.enabled=live && !game.Boarding;
            Menu(x,h);
            GUI.enabled=live;
        }

        // Shown only where the picture cannot be drawn. The landing site never is.
        void Still(float w,float h)
        {
            if(!still) still=Resources.Load<Texture2D>("Title/Opening");
            Fill(0,0,w,h,Color.black);
            if(!still || Event.current.type!=EventType.Repaint) return;
            // The interface brightens every texture it draws. A plain copy keeps
            // the photograph's own colours.
            if(!plain) plain=new Material(Shader.Find("Hidden/BlitCopy"));
            float across=w/h*still.height/still.width, tall=1/Mathf.Max(1,across), wide=Mathf.Min(1,across);
            Graphics.DrawTexture(new Rect(0,0,w,h),still,new Rect((1-wide)*.5f,(1-tall)*.5f,wide,tall),0,0,0,0,plain);
        }

        void Menu(float x,float h)
        {
            bool saved=Journey.Available;
            float top=h*.335f;
            if(Journey.SaveError!=null)
            {
                TitleDetail(x,top-37,Journey.SaveError,CabinLight.Flare,MenuWidth);
                if(SessionItem(x,top,"Quit",true)) Quit();
                return;
            }
            if(confirmNew)
            {
                Fill(x,top-2,MenuWidth,2,CabinLight.Flare);
                Text(x,top+14,"Replace your saved flight?",23,frost,MenuWidth);
                TitleDetail(x,top+58,Journey.Summary,water,MenuWidth);
                Text(x,top+100,"It ends here, with its cargo and its homes.",16,frost,MenuWidth);
                Text(x,top+122,"A copy stays beside your saves.",16,frost,MenuWidth);
                Text(x,top+148,journey?"Begin a journey on Vesper with little?":$"Start a free flight in {Fleet.Starter.Name}?",16,frost,MenuWidth);
                if(Button(new Rect(x,top+190,ChoiceWidth,46),"Keep save",true)) confirmNew=false;
                if(Button(new Rect(x+ChoiceWidth+6,top+190,ChoiceWidth,46),"Replace & start",false,true))
                {
                    confirmNew=false;
                    StartNew();
                }
                return;
            }

            float first=saved?top-78:top;
            string problem=string.IsNullOrEmpty(game.JourneyError) && !saved ? Journey.Summary : game.JourneyError;
            if(string.IsNullOrEmpty(problem))
                TitleDetail(x,first-37,"New flights get new land. Saves keep theirs.",muted,MenuWidth);
            else TitleDetail(x,first-37,problem,CabinLight.Flare,MenuWidth);
            Fill(x,first-1,MenuWidth,1,CabinLight.Alpha(muted,.30f));
            if(saved && SessionItem(x,first,"Continue",true,Journey.Summary)) { game.RequestContinue(); return; }
            if(SessionItem(x,top,"New journey",!saved,"Begin with little and make the rest")) { RequestNew(true); return; }
            if(SessionItem(x,top+78,"Free flight",false,"Start with a full pack and building stock")) { RequestNew(false); return; }
            if(SessionItem(x,top+156,"Multiplayer")) { game.OpenCrew(); return; }
            // Leave a little space between starting a flight and managing the game.
            float manage=top+212+Mathf.Clamp(h*.04f,18,42);
            Fill(x,manage-1,MenuWidth,1,CabinLight.Alpha(muted,.30f));
            if(SessionItem(x,manage,"Controls & settings")) { OpenTitleSettings(); return; }
            if(SessionItem(x,manage+56,"F1   Almanac")) { game.OpenBook(); return; }
            if(SessionItem(x,manage+112,"Quit")) { Quit(); return; }
        }

        void Quit()
        {
            game.Settings.Save();
            #if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
            #else
            Application.Quit();
            #endif
        }

        // Distinguish the source of the next breath from the cabin fill level.
        void LifeDisplay(float w,float h)
        {
            // Good air outside needs no gauge. Say so once, when the visor has opened.
            bool open=game.OpenAir;
            // The gauge is part of the suit.
            if(game.Outfit==Outfit.None) return;
            if(!game.OnSuit && !game.RefillingSuit && (open?Time.time>game.Visor.Opened+7:game.CabinOxygen>=85) || game.Walk.Floating && !game.Walk.Left) return;
            if(game.AirLine is {ShowDisplay:true} hose) { TrikeAirDisplay(h,hose); return; }
            bool suit=game.OnSuit;
            bool outside=game.Outside;
            var room=game.AirRoom;
            string reason=open?game.RefillingSuit?"Refilling suit":"Breathable":outside?game.Home.Indoors?(game.Home.Here?.Name is {Length:>0} home?home:"Inside"):game.InOrbit?"Outside":"Outside "+game.Settings.Heat((OceanWorld.HasAir(OceanWorld.World)?game.Elements.Felt:game.Elements.Open)*1.8f+32):game.Bleeding?"Letting air out":room==ShipAir.Room.Cargo && game.ObservedHull.Air.Airy?"Open to the outside":game.Atmosphere.Exposed(room) ?
                game.RampUnsealed && (room==ShipAir.Room.Cargo || !game.SideHatchOpen)?"Stern ramp open":"Hatch open":
                game.Atmosphere.Leaking(room)?"Pressure leak":game.damage.Integrity<=0?"Hull failure":
                !game.Pumping?"Ventilation off":suit?"Repressurizing":game.RefillingSuit?"Refilling suit":"Restoring air";
            var color=suit?game.Air<25?CabinLight.Flare:amber:water;
            float x=31,y=game.Seat==Expedition.Station.Helm && !game.Exterior?51:h-117;
            if(Inventory.OnFoot(game) && !game.Walk.Floating)
            {
                x=VisorInset(w);
                y=h-123;
                if(suit && outside && !open && game.SuitLoad<=.04f && !game.Home.Indoors)
                {
                    var tint=game.Air<25?CabinLight.Flare:water;
                    Plate(new Rect(x,h-100,250,64),Graphite);
                    Text(x+16,h-91,"Suit oxygen",15,SteelText,126);
                    Text(x+144,h-92,Avionics.TimeLeft(game.Walk.AirLeft),17,tint,90,true);
                    Fill(x+16,h-56,218,4,Lip);
                    Fill(x+16,h-56,2.18f*game.Air,4,tint);
                    return;
                }
            }
            Fill(x,y,263,87,panel);
            Fill(x,y,3,87,color);
            Text(x+16,y+5,suit?"SUIT OXYGEN":open?"OUTSIDE AIR":"LOCAL AIR",13,color,133);
            Text(x+141,y+3,suit?Avionics.TimeLeft(game.Walk.AirLeft):open?$"{game.OpenOxygen:0.0} kPa O2":$"{game.CabinOxygen:0}%",17,frost,115,true);
            Fill(x+16,y+37,229,3,line);
            Fill(x+16,y+37,2.29f*(suit?game.Air:game.CabinOxygen),3,color);
            Text(x+16,y+48,reason,14,frost,134);
            if(suit && game.SuitLoad>.04f)
                Text(x+143,y+48,$"O2 ×{1+game.SuitLoad:0.0}",14,amber,108,true);
            if((!outside || open) && !(suit && game.SuitLoad>.04f))
            {
                string reserve=suit?$"Local {game.CabinOxygen:0}%":$"Suit {game.Air:0}%";
                Text(x+148,y+48,reserve,14,muted,105,true);
            }
        }

        void DriveDisplay(float w,float h)
        {
            // With its screens dark a hull with a plan has no other speed and height, and
            // neither has one whose screens lie below the view.
            // On the ground the line says what to do next.
            bool hauler=game.ObservedHull.Plan!=null, still=!(game.InOrbit || game.Hovering || game.Afloat);
            bool blind=hauler && (still || ShipPlan.Load(game.ObservedHull.Plan).Binnacle==null || game.Exterior || !game.Power.Live || !game.systems.IsOn("Instruments"));
            if(game.Route.Active || game.pointer.Free || (!blind && !game.Exterior && !game.Starting && !game.Boosting && !game.Cruising &&
                !game.ThrustCut && !game.LimitReached && !game.CrewOutside && !game.Settings.speedStrip && Time.unscaledTime>=revealDriveUntil)) return;
            const float width=216;
            // Her screens fill both lower corners, so it stands between them.
            float x=hauler && !game.Exterior ? (w-width)*.5f : w-width-40, y=h-91;
            float speed=game.PilotSpeed;
            bool engine=game.EngineOn, flying=game.InOrbit || game.Hovering || game.Afloat;
            var accent=!engine ? muted : game.Boosting || game.ThrustCut || game.CrewOutside ? amber : water;
            string status;
            if(game.Starting) status=$"Spool  {game.EngineSpool*100:0}%";
            else if(!flying)
            {
                if(!game.Power.Live) status="No power";
                else if(game.Bay.Isolated) status="Drive isolated";
                else if(game.damage.Integrity<=0) status="Drive locked";
                else if(engine && game.RampUnsealed) status=game.RampRequested && game.Crew?.Visiting!=true?"[ G ]   Close stern ramp":"Stern ramp closing";
                else if(engine && game.DoorOpen) status="Close hatch";
                else if(engine && !game.damage.CanSeal) status="Seal the leak";
                else
                {
                    var command=engine?Avionics.LaunchCue.Lift:Avionics.LaunchCue.Start;
                    if(!game.Settings.speedStrip && game.avionics && game.avionics.ShowsLaunch(command)) return;
                    status=engine?"Space   Lift off":"[ I ]   Start engines";
                }
            }
            else if(game.CrewOutside) status="Locked   Crew outside";
            else if(game.ThrustCut) status="Thrust cut   Space";
            else if(game.UpsideDown) status="Upside down   R";
            else if(game.Local.Aground) status="Aground   S   Space";
            else if(!game.InOrbit && !game.GearDown && !game.WaterSite && game.Local.Clearance<60) status="Legs up   L";
            else if(game.FacingBow && game.FlightInput!=Vector3.zero) status="Keys follow the nose";
            else status=(game.Boosting?"Boost   ":game.Cruising?"Cruise   ":"")+
                (speed>=1000?$"{speed*.001f:0.00} km/s":$"{speed:0.0} m/s");
            string height=!blind || !flying ? "" : game.Altitude>=10000?$"{game.Altitude*.001:0} km":$"{game.Altitude:0} m";

            GUI.DrawTexture(new Rect(x-14,y,width+28,68),Texture2D.whiteTexture,
                ScaleMode.StretchToFill,true,0,panel,0,8);
            Text(x,y+1,game.Steady?"CRUISE SPEED":"SPEED LIMIT",12,accent,120);
            Text(x,y+18,status,15,frost,216);
            Text(x+126,y+18,height,15,frost,90,true);
            Text(x+126,y,game.CruiseText,17,water,90,true);

            // Speed fills the same logarithmic scale that the wheel moves the
            // limit along, so the gap left to the marker is the speed in hand.
            Fill(x,y+50,width,4,line);
            if(engine && flying) Fill(x,y+50,width*Expedition.LimiterAt(speed),4,accent);
            for(int i=1;i<10;i++)
                Fill(x+width*i*.1f-.5f,y+50,1,i==5?8:4,ink);
            Fill(x+width*(game.Boosting?Expedition.LimiterAt(game.SpeedCap):game.Limiter)-1.5f,y+46,3,12,frost);
        }
    }
}
