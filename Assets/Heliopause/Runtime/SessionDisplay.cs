using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        Texture2D emblem, shade;
        float lastLimiter, revealDriveUntil;
        Expedition.Station lastStation;

        void OnDestroy()
        {
            if(emblem) Destroy(emblem);
            if(shade) Destroy(shade);
            if(aperture) Destroy(aperture);
            if(stylus) Destroy(stylus);
        }

        // A single antialiased solar limb and the boundary of its wind.
        void MakeEmblem()
        {
            const int n=256;
            var pixels=new Color32[n*n];
            var track=new Vector2(.87f,.493f);
            for(int y=0;y<n;y++)
            for(int x=0;x<n;x++)
            {
                var p=new Vector2((2*x+1f)/n-1,(2*y+1f)/n-1);
                float across=Vector2.Dot(p,track);
                float above=Vector2.Dot(p,Vector2.Perpendicular(track));
                float radius=p.magnitude;
                float rim=Mathf.Abs(radius-.78f)-.028f;
                float ray=Mathf.Max(Mathf.Abs(above)-.031f,Mathf.Abs(across)-.97f);
                float transit=(p-track*.785f).magnitude;
                float disk=Mathf.Max(radius-.5f,.086f-above);
                float crescent=Mathf.Max(Mathf.Abs(radius-.5f)-.032f,above+.086f);
                float outline=Mathf.Min(Mathf.Min(disk,crescent),Mathf.Max(Mathf.Min(ray,rim),.154f-transit));
                var tint=transit<.14f?amber:frost;
                tint.a=Mathf.Clamp01(.5f-Mathf.Min(outline,transit-.094f)*n*.5f);
                pixels[x+n*y]=tint;
            }
            emblem=new Texture2D(n,n,TextureFormat.RGBA32,true){name="Heliopause insignia",filterMode=FilterMode.Trilinear};
            emblem.SetPixels32(pixels);
            emblem.Apply(true,true);
            shade=new Texture2D(256,1,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            for(int i=0;i<256;i++) shade.SetPixel(i,0,new Color(.006f,.011f,.016f,Mathf.SmoothStep(.95f,0,Mathf.Pow(i/255f,1.6f))));
            shade.Apply(false,true);
        }

        const float MenuWidth=322, ChoiceWidth=(MenuWidth-6)/2;
        readonly GUIContent titleLine=new();
        bool confirmNew;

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
                if(Journey.Available) game.ContinueJourney();
                else RequestNew();
            }
        }

        void RequestNew()
        {
            // An unreadable save still belongs to the player.
            if(Journey.HasFlight) confirmNew=true;
            else game.RequestWorldEntry();
        }

        bool SessionItem(float x,float y,string title,bool primary=false,string detail=null)
        {
            float height=string.IsNullOrEmpty(detail)?56:78;
            var r=new Rect(x,y,MenuWidth,height);
            game.Hands.Offer(r,primary);
            bool hover=game.Hands.On(r);
            var tint=hover?water:primary?frost:muted;
            if(hover) Fill(x,y,r.width,height,new Color(.075f,.25f,.27f,.65f));
            if(hover || primary) Fill(x,y+13,3,height-26,hover?water:amber);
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
            Fill(x,r.yMax-1,r.width,1,new Color(.61f,.82f,.83f,.23f));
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

        void Title(float w,float h)
        {
            if(game.EnteringWorld) return;
            game.Hands.TitleAsks=confirmNew;
            game.Hands.Page(confirmNew?2:1);
            if(!emblem) MakeEmblem();
            GUI.DrawTexture(new Rect(0,0,w*.63f,h),shade);
            float x=Mathf.Max(58,w*.063f), y=h*.082f;
            GUI.DrawTexture(new Rect(x-5,y,78,78),emblem);
            Text(x+90,y+13,"H E L I O P A U S E",34,frost,435);
            var preview=game.PreviewShip;
            Text(x+92,y+55,preview.Masthead,14,water,350);

            bool saved=Journey.Available;
            float top=h*.335f;
            if(confirmNew)
            {
                Fill(x,top-2,MenuWidth,2,amber);
                Text(x,top+14,"Replace your saved flight?",23,frost,MenuWidth);
                TitleDetail(x,top+58,Journey.Summary,water,MenuWidth);
                Text(x,top+100,"The saved flight and cargo will be lost.",16,frost,MenuWidth);
                Text(x,top+122,"Your homes stay on the map.",16,frost,MenuWidth);
                Text(x,top+148,$"Start over on Vesper in {preview.Name}?",16,frost,MenuWidth);
                if(Button(new Rect(x,top+190,ChoiceWidth,46),"Keep save",true)) confirmNew=false;
                if(Button(new Rect(x+ChoiceWidth+6,top+190,ChoiceWidth,46),"Replace & start",false,true))
                {
                    confirmNew=false;
                    game.RequestWorldEntry();
                }
                return;
            }

            float first=saved?top-78:top;
            string problem=string.IsNullOrEmpty(game.JourneyError) && !saved ? Journey.Summary : game.JourneyError;
            TitleDetail(x,first-37,problem,amber,MenuWidth);
            Fill(x,first-1,MenuWidth,1,new Color(.61f,.82f,.83f,.23f));
            if(saved && SessionItem(x,first,"Continue",true,Journey.Summary)) { game.ContinueJourney(); return; }
            if(SessionItem(x,top,"New session",!saved)) { RequestNew(); return; }
            if(SessionItem(x,top+56,"Multiplayer")) { game.OpenCrew(); return; }
            if(SessionItem(x,top+112,"Controls & settings")) { OpenTitleSettings(); return; }
            if(SessionItem(x,top+168,"Quit")) { Quit(); return; }

            float second=x+ChoiceWidth+6;
            if(game.CanChooseShip)
            {
                Text(x,h-266,"S H I P    /    New sessions",14,water,MenuWidth);
                float at=x;
                foreach(var ship in ShipType.Offered)
                {
                    if(DepartureChoice(at,h-228,ship.Name,ship==preview,ship.Stowage)) { game.ChooseShip(ship); return; }
                    at+=ChoiceWidth+6;
                }
            }
            Text(x,h-146,"V E S P E R",14,water,ChoiceWidth);
            Text(second,h-146,$"Wind  {game.weather.Airflow.SurfaceWind.magnitude:0} m/s",14,frost,ChoiceWidth,true);
            if(DepartureChoice(x,h-110,"Fair weather",!game.StormDeparture)) game.SelectDeparture(false);
            if(DepartureChoice(second,h-110,"Storm front",game.StormDeparture)) game.SelectDeparture(true);
        }

        bool DepartureChoice(float x,float y,string label,bool selected,string detail=null)
        {
            var r=new Rect(x,y,ChoiceWidth,detail==null?44:64);
            game.Hands.Offer(r);
            bool hover=game.Hands.On(r);
            Fill(x,y,r.width,r.height,hover?new Color(.062f,.18f,.2f,.9f):new Color(.01f,.023f,.03f,.73f));
            Fill(x,r.yMax-2,r.width,2,selected?amber:hover?water:line);
            Text(x,y+(detail==null?6:4),label,detail==null?16:18,selected || hover?frost:muted,r.width,true);
            if(detail!=null) Text(x,y+29,detail,14,selected?water:muted,r.width,true);
            return game.Hands.Push(r) && !selected;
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
        void LifeDisplay(float h)
        {
            // Good air outside needs no gauge. Say so once, when the visor has opened.
            bool open=game.OpenAir;
            if(!game.OnSuit && !game.RefillingSuit && (open?Time.time>game.Visor.Opened+7:game.CabinOxygen>=85) || game.Walk.Floating) return;
            if(game.AirLine is {ShowDisplay:true} hose) { TrikeAirDisplay(h,hose); return; }
            bool suit=game.OnSuit;
            bool outside=game.Outside;
            var room=game.AirRoom;
            string reason=open?game.RefillingSuit?"Refilling suit":"Breathable":outside?"Outside":game.Bleeding?"Letting air out":game.Atmosphere.Exposed(room) ?
                game.RampUnsealed && (room==ShipAir.Room.Cargo || !game.SideHatchOpen)?"Stern ramp open":"Hatch open":
                game.Atmosphere.Leaking(room)?"Pressure leak":game.damage.Integrity<=0?"Hull failure":
                !game.Pumping?"Ventilation off":suit?"Repressurizing":game.RefillingSuit?"Refilling suit":"Restoring air";
            var color=suit?game.Air<25?new Color(1,.43f,.27f):amber:water;
            float x=31,y=game.Seat==Expedition.Station.Helm && !game.Exterior?51:h-117;
            Fill(x,y,263,87,panel);
            Fill(x,y,3,87,color);
            Text(x+16,y+5,suit?"SUIT OXYGEN":open?"OUTSIDE AIR":"LOCAL AIR",13,color,133);
            Text(x+141,y+3,suit?Avionics.TimeLeft(game.SuitSeconds):open?$"{game.OpenOxygen:0.0} kPa O2":$"{game.CabinOxygen:0}%",17,frost,115,true);
            Fill(x+16,y+37,229,3,line);
            Fill(x+16,y+37,2.29f*(suit?game.Air:game.CabinOxygen),3,color);
            Text(x+16,y+48,reason,14,frost,134);
            if(suit && outside && game.Exposure.SuitDrain>0)
                Text(x+143,y+48,$"O2 ×{1+game.Exposure.SuitDrain:0.0}",14,amber,108,true);
            if(!outside || open)
            {
                string reserve=suit?$"Local {game.CabinOxygen:0}%":$"Suit {game.Air:0}%";
                Text(x+148,y+48,reserve,14,muted,105,true);
            }
        }

        void DriveDisplay(float w,float h)
        {
            if(game.Route.Active || game.pointer.Free || (!game.Exterior && !game.Starting && !game.Boosting && !game.Cruising &&
                !game.ThrustCut && !game.LimitReached && !game.CrewOutside && Time.unscaledTime>=revealDriveUntil)) return;
            const float width=216;
            float x=w-width-40, y=h-91;
            float speed=game.PilotSpeed;
            bool engine=game.EngineOn, flying=game.InOrbit || game.Hovering || game.Afloat;
            var accent=!engine ? muted : game.Boosting || game.ThrustCut || game.CrewOutside ? amber : water;
            string status;
            if(game.Starting) status=$"Spool  {game.EngineSpool*100:0}%";
            else if(!flying)
                status=!game.Power.Live?"No power":game.Bay.Isolated?"Drive isolated":
                    game.damage.Integrity<=0?"Drive locked":!engine?"[ I ]   Start engines":
                    game.RampUnsealed?game.RampRequested && game.Crew?.Visiting!=true?"[ G ]   Close stern ramp":"Stern ramp closing":game.DoorOpen?"Close hatch":!game.damage.CanSeal?"Repair hull":
                    "Space   Lift off";
            else if(game.CrewOutside) status="Locked   Crew outside";
            else if(game.ThrustCut) status="Thrust cut   Space";
            else if(game.UpsideDown) status="Upside down   R";
            else if(game.Local.Aground) status="Aground   S   Space";
            else if(game.FacingBow && game.FlightInput!=Vector3.zero) status="Keys follow the nose";
            else status=(game.Boosting?"Boost   ":game.Cruising?"Cruise   ":"")+
                (speed>=1000?$"{speed*.001f:0.00} km/s":$"{speed:0.0} m/s");

            GUI.DrawTexture(new Rect(x-14,y,width+28,68),Texture2D.whiteTexture,
                ScaleMode.StretchToFill,true,0,panel,0,8);
            Text(x,y+1,game.Steady?"CRUISE SPEED":"SPEED LIMIT",12,accent,120);
            Text(x,y+18,status,15,frost,216);
            Text(x+126,y,game.CruiseText,17,frost,90,true);

            // Speed fills the same logarithmic scale that the wheel moves the
            // limit along, so the gap left to the marker is the speed in hand.
            Fill(x,y+50,width,4,new Color(.19f,.28f,.32f));
            if(engine && flying) Fill(x,y+50,width*Expedition.LimiterAt(speed),4,accent);
            for(int i=1;i<10;i++)
                Fill(x+width*i*.1f-.5f,y+50,1,i==5?8:4,ink);
            Fill(x+width*(game.Boosting?Expedition.LimiterAt(game.SpeedCap):game.Limiter)-1.5f,y+46,3,12,frost);
        }
    }
}
