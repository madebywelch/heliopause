using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        Texture2D emblem, still, shade;
        Material plain;
        void OnDestroy()
        {
            if(game) game.QuestCompleted-=QuestFinished;
            if(game) game.AttributesChanged-=AttributeReply;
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
        // The one that waits for a yes, and whether it is a new journey or Creative.
        bool confirmNew, journey, titleNews;

        internal void OpenTitleSettings()
        {
            confirmNew=false;
            game.TitleSettings=true;
        }

        string titleReturn;

        internal void TitleInput(Hands k)
        {
            if(k.Down(Act.Menu))
            {
                if(titleNews) titleNews=false;
                else if(confirmNew) confirmNew=false;
                else if(game.TitleSettings) game.TitleSettings=false;
                else OpenTitleSettings();
                return;
            }
            if(game.TitleSettings) return;
            if(!confirmNew && !game.Boarding && k.Down(Act.News))
            {
                if(titleNews) TurnNews(1);
                else OpenNews();
                return;
            }
            if(titleNews)
            {
                int step=k.OnPad ? (k.Down(Act.PrevPage)?-1:k.Down(Act.NextPage)?1:0) : -k.PageScroll;
                if(step!=0) { TurnNews(step); return; }
            }
            k.TitleKeys();
        }

        void OpenNews()
        {
            titleReturn=NewsTitle;
            titleNews=true;
            news.FirstPage();
        }

        void TurnNews(int direction,bool tapped=false)
        {
            if(!news.Turn(direction)) return;
            if(!tapped && menuTap && menuTap.clip) menuTap.PlayOneShot(menuTap.clip);
            // At either end the selected direction disappears. Let the first
            // remaining action take focus on the next repaint.
            if(news.Latest || !news.HasNext) game.Hands.Page(0);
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

        const string NewsTitle="What is new";
        float arrowY;
        AudioSource menuTap;

        // Confirm an accepted press while the world is paused, independent of music.
        // CellLatch1, low-pass at 550 Hz, 3 ms in and 6 ms out, -34 LUFS.
        void PrepareMenuTap()
        {
            menuTap=gameObject.AddComponent<AudioSource>();
            menuTap.playOnAwake=false;
            menuTap.spatialBlend=0;
            menuTap.ignoreListenerPause=menuTap.bypassListenerEffects=true;
            menuTap.clip=Resources.Load<AudioClip>("Flight/MenuTap");
        }

        internal void PlayMenuTap()
        {
            if(menuTap && menuTap.clip) menuTap.PlayOneShot(menuTap.clip);
        }

        // All rows share a centre line with their chevron and input sign.
        bool SessionItem(float x,float y,string title,bool primary=false,string detail=null)
        {
            bool footer=title==NewsTitle;
            var r=new Rect(x-34,y-26.5f,MenuWidth,53);
            var hands=game.Hands;
            bool first=titleNews || titleReturn==null ? primary : titleReturn==title;
            hands.Offer(r,first,title);
            bool on=hands.On(r);
            if(on || primary && arrowY==0) arrowY=y;
            int size=footer?18:primary?32:28;
            var tint=on || primary && !hands.Directional ? amber : footer?water:frost;
            Text(x,y-size*.5f-7,title,size,tint,MenuWidth);
            titleLine.text=title;
            float end=x+face.CalcSize(titleLine).x+16;
            if(footer)
            {
                Text(x+128,y-15,"·   "+BuildLabel,16,muted,140);
                end=x+260;
            }
            if(on && hands.Directional)
            {
                Text(end,y-15,UseKey,16,amber,90);
                end+=hands.OnPad?32:76;
            }
            if(detail!=null) TitleDetail(end,y-13,detail,muted,x+530-end,16);
            bool click=hands.Push(r);
            if(click) PlayMenuTap();
            if(!titleNews && (click || on && hands.Directional && Event.current.type==EventType.Repaint)) titleReturn=title;
            return click;
        }

        void Chevron(float x,float y)
        {
            var saved=GUI.matrix;
            GUI.matrix*=Matrix4x4.TRS(new Vector3(x-20,y),Quaternion.Euler(0,0,45),Vector3.one);
            Fill(-13,-1.2f,14.2f,2.4f,amber);
            Fill(-1.2f,-1.2f,2.4f,14.2f,amber);
            GUI.matrix=saved;
        }

        void TitleDetail(float x,float y,string message,Color tint,float width,int size=15)
        {
            if(string.IsNullOrEmpty(message)) return;
            titleLine.text=message;
            face.fontSize=size;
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

        internal static Rect TitleMark(float h) => new(83,h*.095f,69,69);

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
                game.Hands.TitleAsks=confirmNew || titleNews;
                game.Hands.Page(game.Hands.TitleAsks?2:1);
            }
            const float x=91;
            ShadeMenu(820,h,presence*(picture?picture.RestAlpha:1));
            bool named=picture && picture.Named;
            if(!named)
            {
                GUI.color=new Color(1,1,1,presence);
                Masthead(TitleMark(h),emblem);
                GUI.color=Color.white;
            }
            // Left alone, the menu steps back behind the picture. The name stays.
            if(picture) presence*=picture.RestAlpha;
            bool live=GUI.enabled;
            GUI.enabled=live && !game.Boarding;
            arrowY=0;
            Menu(x,h);
            if(arrowY>0) Chevron(x,arrowY);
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
            if(!menuTap) PrepareMenuTap();
            bool saved=Journey.Available;
            float top=h*.315f;
            if(titleNews)
            {
                news.TitleChanges(x,top-42,h-230,presence);
                bool next=news.HasNext, previous=!news.Latest;
                if(next && SessionItem(x,h-178,"Next",true)) TurnNews(1,true);
                if(previous && SessionItem(x,h-125,"Previous",!next)) TurnNews(-1,true);
                if(SessionItem(x,h-72,BackKey+"   Back",!next && !previous)) titleNews=false;
                return;
            }
            if(Journey.SaveError!=null)
            {
                TitleDetail(x,top-60,Journey.SaveError,CabinLight.Flare,MenuWidth);
                if(SessionItem(x,top,"Quit",true)) Quit();
                return;
            }
            if(confirmNew)
            {
                Fill(x,top-2,MenuWidth,2,CabinLight.Flare);
                Text(x,top+14,"Replace your saved flight?",23,frost,MenuWidth);
                if(journey)
                {
                    TitleDetail(x,top+64,"Your cargo and homes stay in the old save.",frost,MenuWidth,16);
                    Text(x,top+90,"A copy stays beside your saves.",16,water,MenuWidth);
                }
                else
                {
                    TitleDetail(x,top+58,Journey.Summary,water,MenuWidth);
                    Text(x,top+100,"It ends here, with its cargo and its homes.",16,frost,MenuWidth);
                    Text(x,top+122,"A copy stays beside your saves.",16,frost,MenuWidth);
                    Text(x,top+148,$"Start Creative in {Fleet.Starter.Name}?",16,frost,MenuWidth);
                }
                float actions=top+(journey?136:190);
                if(KitButton(new Rect(x,actions,ChoiceWidth,44),BackKey+"   Keep save",first:true)) { confirmNew=false; return; }
                if(KitButton(new Rect(x+ChoiceWidth+6,actions,ChoiceWidth,44),"Replace & start",true,warn:true,first:false))
                {
                    confirmNew=false;
                    StartNew();
                }
                return;
            }

            string problem=string.IsNullOrEmpty(game.JourneyError) && !saved ? Journey.Summary : game.JourneyError;
            TitleDetail(x,top-60,problem,CabinLight.Flare,530);

            if(saved && SessionItem(x,top,"Continue",true,Journey.Summary)) { game.RequestContinue(); return; }
            float start=saved?top+53:top;
            if(SessionItem(x,start,"New journey",!saved)) { RequestNew(true); return; }
            if(SessionItem(x,start+53,"Creative")) { RequestNew(false); return; }
            if(SessionItem(x,start+106,"Multiplayer",detail:shots.Busy || shots.Framing?null:game.Crew?.Account.PilotName)) { game.OpenCrew(); return; }
            float manage=top+(saved?234:181);
            if(SessionItem(x,manage,"Settings")) { OpenTitleSettings(); return; }
            if(SessionItem(x,manage+53,"Almanac")) { game.OpenBook(); return; }
            if(SessionItem(x,manage+106,"Quit")) { Quit(); return; }
            if(SessionItem(x,h-68,NewsTitle)) OpenNews();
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

        // Keep a clear strip under live windows for the visor, including its
        // connection row. Pointer and drawing coordinates use the same space.
        internal static float VisorScale => Mathf.Min(Screen.width/1280f,Screen.height/800f);
        internal static float WindowHeight => Screen.height-122*VisorScale;
        internal static float WindowScale => Mathf.Min(VisorScale,WindowHeight/760f);

        internal static Color OxygenTint(Expedition game) =>
            game.AirWarning || game.Air<25 && game.OnSuit ? CabinLight.Flare : water;

        bool HelmGauge => game.Seat==Expedition.Station.Helm && Outfits.Suited(game.Outfit) &&
            (game.OnSuit || game.RefillingSuit || game.Elements.Body>.02f || Elements.Loses(game.Outfit,game.Elements.Felt));

        readonly System.Collections.Generic.List<Vector2> helmSwitches=new();

        // Looking down can bring even the lower row up to the top of the visor.
        Vector2 HelmGaugePosition(float w,float h)
        {
            var eye=game.eyes;
            float sx=Screen.width/w, sy=Screen.height/h;
            helmSwitches.Clear();
            game.systems.Panel?.Marks(eye,helmSwitches);
            game.systems.Board?.Marks(eye,helmSwitches);
            bool Clear(float left,float bottom)
            {
                var corner=new Rect(left*sx,bottom*sy,340*sx,165*sy);
                foreach(var point in helmSwitches)
                    if(corner.Contains(point)) return false;
                return !game.avionics.OverlapsPanel(eye,corner);
            }
            if(Clear(0,h-165)) return new Vector2(36,50);
            if(Clear(0,0)) return new Vector2(36,h-90);
            // Leave the build and flight readouts at the far right.
            return new Vector2(w-490,50);
        }

        // Filter endurance per unit of air so spending or replacing air shows at once.
        internal struct OxygenGauge
        {
            float endurance;
            int reserveKey, timeKey;
            string reserveLabel, timeLabel;
            Outfit worn;
            internal void Step(Outfit suit,float charge,float rate,float dt)
            {
                float target=1/rate;
                if(worn!=suit || charge/rate<=Spacewalk.Caution(suit))
                    endurance=target;
                else
                    endurance=Mathf.Lerp(endurance,target,1-Mathf.Exp(-dt/2));
                worn=suit;
            }

            internal float Seconds(float charge) => charge*endurance;
            static int ReserveKey(float percent) => percent is >0 and <1?-1:Mathf.FloorToInt(percent+.5f);
            internal static string Reserve(float percent) => FormatReserve(ReserveKey(percent));
            static string FormatReserve(int value) => value<0?"<1%":$"{value}%";
            internal static float Width(float percent) => .01f*percent;

            internal string ReserveLabel(float percent)
            {
                // The custom "0" format rounds halves up. Keep the last breath distinct from zero.
                int key=ReserveKey(percent);
                if(reserveLabel==null || reserveKey!=key)
                {
                    reserveKey=key;
                    reserveLabel="Oxygen "+FormatReserve(key);
                }
                return reserveLabel;
            }

            internal string TimeLabel(float seconds)
            {
                // Match TimeLeft: whole seconds, then whole minutes, then tenths of a day.
                int key=Mathf.CeilToInt(seconds);
                if(seconds>=86400) key=-Mathf.FloorToInt(seconds/86400*10+.5f);
                else if(key>=3600) key=key/60*60;
                if(timeLabel==null || timeKey!=key)
                {
                    timeKey=key;
                    timeLabel="~"+Avionics.TimeLeft(seconds);
                }
                return timeLabel;
            }
        }

        OxygenGauge oxygen;
        readonly VisorFigures airFigures=new();

        // Once per frame after life support, independent of IMGUI repaint count.
        void LateUpdate()
        {
            if(game.AtTitle || !Outfits.Suited(game.Outfit)) oxygen=default;
            else oxygen.Step(game.Outfit,game.SuitSeconds,game.SuitRate,game.Paused?0:Time.deltaTime);
        }

        void LifeDisplay(float w,float h,bool cockpit=false)
        {
            bool helm=game.Seat==Expedition.Station.Helm;
            if(!Outfits.Suited(game.Outfit) || helm && !HelmGauge) return;
            var walk=game.Walk;
            var climate=game.Elements;
            var hose=game.AirLine;
            bool lineOut=!walk.Left && (walk.Floating || walk.State==Spacewalk.Phase.Clipped);
            bool linked=hose is {ShowDisplay:true};
            float load=game.OnSuit?game.SuitLoad:0;
            bool extra=lineOut || linked || game.RefillingSuit || load>0;
            float x=VisorInset(w), y=h-90;
            if(helm && cockpit)
            {
                var position=HelmGaugePosition(w,h);
                x=position.x;
                y=position.y;
            }
            using var type=Printed();
            var air=OxygenTint(game);
            float percent=game.Air;
            // The last tenth colours the whole card. It never blinks.
            bool last=percent<10 && air!=water;
            var card=new Rect(x,y-(extra?26:0),263,74+(extra?26:0));
            VisorCard(card,false,true,last?air:SteelText,last?CabinLight.Danger:Graphite);
            string reserve=oxygen.ReserveLabel(percent);
            string left=oxygen.TimeLabel(oxygen.Seconds(game.SuitSeconds));
            Text(x+12,y+1,reserve,13,air==water?SteelText:air,106);
            Figures(airFigures,x+12,y+22,left,left.Length>6?18:27,air);
            VisorGauge(card,OxygenGauge.Width(percent),air);

            bool losing=Elements.Loses(game.Outfit,climate.Felt);
            var danger=CabinLight.Flare;
            string Heat(float c) => game.Settings.Heat(c*1.8f+32);
            void Temperature(float top,string label,float c,bool warning)
            {
                Text(x+122,top+2,label,13,SteelText,56);
                Plain(x+178,top,Heat(c),17,warning?danger:Ivory,73,TextAnchor.MiddleRight);
            }
            Temperature(y,"Outside",climate.Felt,losing);
            Fill(x+122,y+27,129,1,CabinLight.Alpha(SteelText,.35f));
            Temperature(y+24,"In suit",climate.SuitCelsius,climate.Body>.02f);
            // A moving marker shows both the direction and extent of exposure.
            Fill(x+191,y+56,58,1,SteelText);
            float shift=27*climate.Warmth;
            Fill(x+220+Mathf.Min(0,shift),y+55,Mathf.Abs(shift),3,danger);
            Fill(x+218.5f+shift,y+53,3,7,climate.Body>.02f?danger:SteelText);

            if(!extra) return;
            Fill(x+14,y,235,1,CabinLight.Alpha(SteelText,.35f));
            void Row(string label,string value,Color tint)
            {
                Text(x+12,y-27,label,14,tint,143);
                Plain(x+153,y-27,value,14,tint,98,TextAnchor.MiddleRight);
            }
            if(lineOut)
            {
                bool tied=walk.Line.On!=Lifeline.Rail.None;
                float way=walk.Line.Way;
                Row(tied?$"Line {way:0.0} / {Spacewalk.Reach:0} m":"No line",
                    walk.Load>500?$"{walk.Load*.001f:0.0} / {Spacewalk.Strength*.001f:0} kN":$"{walk.Velocity.magnitude:0.0} m/s",
                    !tied || way>Spacewalk.Reach-4 || walk.Load>.6f*Spacewalk.Strength?amber:water);
            }
            else if(linked)
            {
                if(!hose.Connected)
                    Text(x+12,y-27,hose.Seconds<=0?"R   Connect in sealed hold":
                        hose.Distance<=TrikeTether.Couple?"Air line obstructed":$"Within {TrikeTether.Couple} m to reconnect",14,amber,239);
                else
                {
                    float time=game.AirTime(hose.Seconds);
                    Row($"{hose.Source}  {hose.Distance:0.0} / {TrikeTether.Reach} m",Avionics.TimeLeft(time),
                        hose.Distance<TrikeTether.Reach-2 && time>60?water:amber);
                }
            }
            else if(game.RefillingSuit) Text(x+12,y-27,"Refilling suit",14,water,239);
            else
            {
                // Show the largest extra cost and the total increase over this pilot's usual breath.
                float depth=load-game.Exposure.SuitDrain;
                float weather=game.Exposure.SuitDrain-climate.Drain;
                string cause=depth>Mathf.Max(weather,climate.Drain)?"Water pressure":
                    weather>climate.Drain?"Weather":
                    Outfits.Beyond(game.Outfit,climate.Felt)<0?"Suit heating":"Suit cooling";
                float increase=100*load/PilotEffects.AirRate(game.PilotRanks().breathing,0);
                Row(cause,increase<1?"<1% more air":$"Air use +{increase:0}%",SteelText);
            }
        }

        void LandedHint(float w,float h)
        {
            if(!game.Settings.hints || game.Exterior || game.pointer.Free || game.Route.Active || game.Flying || game.Afloat) return;
            if(game.Stuck.Length>0 || game.Answer.Length>0 || replyFrame==Time.frameCount ||
                questCard.width>0 && visorPlan.LeaveHelm) return;

            // Leaving the chair still works when a door or a fault prevents launch.
            const string leave="F   Leave the helm";
            bool launch=(questCard.width==0 || game.QuestPin!=Quest.Graphite) && game.LearningLaunch &&
                !game.Local.Embedded && !game.Starting && game.SwiftUnloadHint==null && game.Power.Live && !game.Bay.Isolated &&
                game.damage.Integrity>0 && !game.CrewOutside &&
                (!game.EngineOn || !(game.RampUnsealed || game.DoorOpen || !game.damage.CanSeal));
            string action=game.EngineOn?"Hold Space to lift off":"I   Start engines";
            Banner(launch?action+"   F Leave helm":leave,h-57,w);
        }
    }
}
