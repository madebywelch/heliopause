using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        Texture2D emblem, still;
        Material plain;
        float lastLimiter, revealDriveUntil;
        Expedition.Station lastStation;

        void OnDestroy()
        {
            if(emblem) Destroy(emblem);
            if(plain) Destroy(plain);
            if(aperture) Destroy(aperture);
            if(stylus) Destroy(stylus);
        }

        // A single antialiased solar limb and the boundary of its wind.
        internal static Texture2D Insignia()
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
            var emblem=new Texture2D(n,n,TextureFormat.RGBA32,true){name="Heliopause insignia",filterMode=FilterMode.Trilinear};
            emblem.SetPixels32(pixels);
            emblem.Apply(true,true);
            return emblem;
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
                if(Journey.Available) game.RequestContinue();
                else RequestNew();
            }
            else if(!game.TitleSettings)
            {
                if(k.Down(Act.CaretLeft)) StepShip(-1);
                if(k.Down(Act.CaretRight)) StepShip(1);
            }
        }

        void StepShip(int way)
        {
            if(!game.CanChooseShip) return;
            var ships=ShipType.Offered;
            int now=0;
            while(now<ships.Length-1 && ships[now]!=game.PreviewShip) now++;
            game.ChooseShip(ships[(now+way+ships.Length)%ships.Length]);
        }

        void RequestNew()
        {
            // An unreadable save still belongs to the player.
            if(Journey.HasFlight) confirmNew=true;
            else game.RequestNew();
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
            bool named=picture && picture.Named;
            if(!named)
            {
                GUI.color=new Color(1,1,1,presence);
                GUI.DrawTexture(new Rect(x-5,y,78,78),emblem);
                GUI.color=Color.white;
                Text(x+90,y+13,"H E L I O P A U S E",34,frost,435);
            }
            // Left alone, the menu steps back behind the picture. The name stays.
            if(picture) presence*=picture.RestAlpha;
            var preview=game.PreviewShip;
            if(!named) Text(x+92,y+55,preview.Masthead,14,water,350);
            bool live=GUI.enabled;
            GUI.enabled=live && !game.Boarding;
            Menu(x,w,h,preview);
            if(dark) Letters(x,w,h);
            GUI.enabled=live;
        }

        // The same for what the menu says about the other ships.
        void Letters(float x,float w,float h)
        {
            foreach(var ship in ShipType.Offered)
            {
                Text(x+92,h*.082f+55,ship.Masthead,14,water,350);
                Text(x,h-122,ship.Name,18,frost,MenuWidth,true);
                Text(x,h-97,ship.Stowage,14,water,MenuWidth,true);
                Figures(x,w,h-262,ship);
            }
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

        void Menu(float x,float w,float h,ShipType preview)
        {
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
                    game.RequestNew();
                }
                return;
            }

            float first=saved?top-78:top;
            string problem=string.IsNullOrEmpty(game.JourneyError) && !saved ? Journey.Summary : game.JourneyError;
            TitleDetail(x,first-37,problem,amber,MenuWidth);
            Fill(x,first-1,MenuWidth,1,new Color(.61f,.82f,.83f,.23f));
            if(saved && SessionItem(x,first,"Continue",true,Journey.Summary)) { game.RequestContinue(); return; }
            if(SessionItem(x,top,"New session",!saved)) { RequestNew(); return; }
            if(SessionItem(x,top+56,"Multiplayer")) { game.OpenCrew(); return; }
            if(SessionItem(x,top+112,"Controls & settings")) { OpenTitleSettings(); return; }
            if(SessionItem(x,top+168,"Quit")) { Quit(); return; }

            if(game.CanChooseShip)
            {
                Text(x,h-164,"S H I P    /    New sessions",14,water,MenuWidth);
                ShipRow(x,h-126,preview);
                Figures(Mathf.Max(w*.28f,x+MenuWidth+38),w,h-262,preview);
            }
        }

        // One ship at a time, so that any number of them fits the same row.
        void ShipRow(float x,float y,ShipType ship)
        {
            const float arrow=52;
            if(Arrow(new Rect(x,y,arrow,64),-1)) StepShip(-1);
            if(Arrow(new Rect(x+MenuWidth-arrow,y,arrow,64),1)) StepShip(1);
            float left=x+arrow+4, width=MenuWidth-2*arrow-8;
            Fill(left,y,width,64,new Color(.01f,.023f,.03f,.73f));
            Fill(left,y+62,width,2,amber);
            Text(left,y+4,ship.Name,18,frost,width,true);
            Text(left,y+29,ship.Stowage,14,water,width,true);
        }

        bool Arrow(Rect r,int way)
        {
            game.Hands.Offer(r);
            bool hover=game.Hands.On(r);
            Fill(r.x,r.y,r.width,r.height,hover?new Color(.062f,.18f,.2f,.9f):new Color(.01f,.023f,.03f,.73f));
            Fill(r.x,r.yMax-2,r.width,2,hover?water:line);
            var tint=hover?frost:muted;
            var saved=GUI.matrix;
            GUI.matrix*=Matrix4x4.TRS(new Vector3(r.center.x+way*4,r.center.y),Quaternion.Euler(0,0,way>0?45:225),Vector3.one);
            Fill(-10,-.8f,10.8f,1.6f,tint);
            Fill(-.8f,-.8f,1.6f,10.8f,tint);
            GUI.matrix=saved;
            return game.Hands.Push(r);
        }

        ShipFigures[] fleet;
        (string name,string text)[] figures;
        ShipType figured;

        // The chosen ship in numbers. Each bar runs to the largest ship on offer
        // and the small marks on it are the others.
        void Figures(float x,float w,float y,ShipType ship)
        {
            if(Event.current.type!=EventType.Repaint) return;
            fleet??=System.Array.ConvertAll(ShipType.Offered.ToArray(),s=>new ShipFigures(s));
            int own=System.Array.FindIndex(fleet,f=>f.Ship==ship);
            if(own<0) return;
            if(figured!=ship)
            {
                // Made once for each choice, not in every frame.
                figured=ship;
                var f=fleet[own];
                figures=new[]{
                    ("Size",$"{f.Size.z:0.0} x {f.Size.x:0.0} x {f.Size.y:0.0} m"),
                    ("Empty weight",$"{f.EmptyKg:N0} kg"),("Full weight",$"{f.FullKg:N0} kg"),
                    ("Cargo",$"{f.Cases} {(f.Cases==1?"case":"cases")}, {f.CargoKg:0} kg"),
                    ("Vehicles",f.Vehicles==0?"None":"Trike and Drover"),("Seats",f.Seats.ToString())
                };
            }
            float width=Mathf.Clamp(w*(w>1.2f*1280?.48f:.53f)-x,226,330);
            var rail=new Color(.61f,.82f,.83f,.23f);
            for(int i=0;i<figures.Length;i++)
            {
                float top=y+i*29;
                Text(x,top-3,figures[i].name,16,muted,width*.5f);
                face.fontSize=16;
                titleLine.text=figures[i].text;
                float span=face.CalcSize(titleLine).x;
                Text(x+width-span,top-3,figures[i].text,16,frost,span+4);
                float most=0;
                foreach(var f in fleet) most=Mathf.Max(most,Measure(f,i));
                Fill(x,top+25,width,1,rail);
                if(most<=0) continue;
                Fill(x,top+24,width*Measure(fleet[own],i)/most,2,water);
                for(int k=0;k<fleet.Length;k++)
                    if(k!=own) Fill(x+Mathf.Max(0,width*Measure(fleet[k],i)/most-1.5f),top+24,1.5f,6,muted);
            }
            Text(x,y+figures.Length*29+1,ship.Purpose,16,frost,width+90);
        }

        static float Measure(in ShipFigures f,int row) => row switch
        {
            0=>f.Size.z, 1=>f.EmptyKg, 2=>f.FullKg, 3=>f.CargoKg, 4=>f.Vehicles, _=>f.Seats
        };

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
            var color=suit?game.Air<25?new Color(1,.43f,.27f):amber:water;
            float x=31,y=game.Seat==Expedition.Station.Helm && !game.Exterior?51:h-117;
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
                status=!game.Power.Live?"No power":game.Bay.Isolated?"Drive isolated":
                    game.damage.Integrity<=0?"Drive locked":!engine?"[ I ]   Start engines":
                    game.RampUnsealed?game.RampRequested && game.Crew?.Visiting!=true?"[ G ]   Close stern ramp":"Stern ramp closing":game.DoorOpen?"Close hatch":!game.damage.CanSeal?"Seal the leak":
                    "Space   Lift off";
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
