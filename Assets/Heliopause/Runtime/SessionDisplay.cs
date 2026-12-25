using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        Texture2D emblem, shade;
        float lastThrottle, revealDriveUntil;
        Expedition.Station lastStation;

        void OnDestroy()
        {
            if(emblem) Destroy(emblem);
            if(shade) Destroy(shade);
            if(aperture) Destroy(aperture);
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
            for(int i=0;i<256;i++) shade.SetPixel(i,0,new Color(.006f,.011f,.016f,Mathf.SmoothStep(.95f,0,i/255f)));
            shade.Apply(false,true);
        }

        bool SessionItem(float x,float y,string title,bool primary=false)
        {
            const float width=286;
            var r=new Rect(x,y,width,57);
            bool hover=r.Contains(Event.current.mousePosition);
            var tint=hover?water:primary?frost:muted;
            if(hover) Fill(x,y,width,57,new Color(.075f,.25f,.27f,.65f));
            if(hover || primary) Fill(x,y+14,3,29,hover?water:amber);
            Text(x+19,y+10,title,22,tint,width-52);
            if(primary || hover)
            {
                Fill(x+244,y+28,20,1.6f,tint);
                var saved=GUI.matrix;
                GUI.matrix*=Matrix4x4.TRS(new Vector3(x+264,y+28.8f),Quaternion.Euler(0,0,45),Vector3.one);
                Fill(-9,-.8f,10,1.6f,tint);
                Fill(-.8f,-1,1.6f,10,tint);
                GUI.matrix=saved;
            }
            Fill(x,y+56,width,1,new Color(.61f,.82f,.83f,.23f));
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        void Title(float w,float h)
        {
            if(!emblem) MakeEmblem();
            GUI.DrawTexture(new Rect(0,0,w*.63f,h),shade);
            float x=Mathf.Max(58,w*.063f), y=h*.11f;
            GUI.DrawTexture(new Rect(x-5,y,78,78),emblem);
            Text(x+90,y+14,"H E L I O P A U S E",34,frost,435);
            float top=h*.44f;
            Fill(x,top-1,286,1,new Color(.61f,.82f,.83f,.23f));
            if(SessionItem(x,top,"New session",true)) game.BeginSession();
            if(SessionItem(x,top+57,"Multiplayer")) { game.Crew.OpenMenu(); return; }
            if(SessionItem(x,top+114,"Controls & settings")) game.TitleSettings=true;
            if(SessionItem(x,top+171,"Quit")) Quit();
            var air=game.weather.Airflow;
            Text(x,h-130,"V E S P E R",14,water,134);
            Text(x+146,h-130,$"Wind  {air.SurfaceWind.magnitude:0} m/s",14,frost,140,true);
            Departure(x,h-94,"Fair weather",false);
            Departure(x+146,h-94,"Storm front",true);
        }

        void Departure(float x,float y,string label,bool storm)
        {
            var r=new Rect(x,y,140,40);
            bool selected=game.StormDeparture==storm;
            bool hover=r.Contains(Event.current.mousePosition);
            Fill(x,y,r.width,r.height,hover?new Color(.062f,.18f,.2f,.9f):new Color(.01f,.023f,.03f,.64f));
            Fill(x,y+38,r.width,2,selected?amber:hover?water:line);
            Text(x,y+5,label,16,selected || hover?frost:muted,r.width,true);
            if(GUI.Button(r,GUIContent.none,GUIStyle.none) && !selected) game.SelectDeparture(storm);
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
            if(!game.OnSuit && !game.RefillingSuit && game.CabinOxygen>=85) return;
            bool suit=game.OnSuit;
            bool outside=game.Outside;
            bool sealedCabin=!game.DoorOpen && game.damage.CanSeal;
            bool pumping=sealedCabin && game.systems.IsOn("Ventilation");
            string reason=outside ? game.Exposure.Acid>.02f?"Acid rain":game.Exposure.Sheltered?"Sheltered":"Outside":game.DoorOpen?"Hatch open":!sealedCabin?"Pressure leak":
                game.damage.Integrity<=0?"Hull failure":!pumping?"Ventilation off":suit?"Repressurizing":game.RefillingSuit?"Refilling suit":"Restoring air";
            var color=suit?game.Air<25?new Color(1,.43f,.27f):amber:water;
            float x=31,y=game.Seat==Expedition.Station.Helm && !game.Exterior?51:h-117;
            Fill(x,y,263,87,panel);
            Fill(x,y,3,87,color);
            Text(x+16,y+5,suit?"SUIT OXYGEN":"CABIN AIR",13,color,133);
            Text(x+151,y+3,suit?Avionics.TimeLeft(game.SuitSeconds):$"{game.CabinOxygen:0}%",17,frost,105,true);
            Fill(x+16,y+37,229,3,line);
            Fill(x+16,y+37,2.29f*(suit?game.Air:game.CabinOxygen),3,color);
            Text(x+16,y+48,reason,14,frost,134);
            if(outside && game.Exposure.SuitDrain>0)
                Text(x+143,y+48,$"O2 ×{1+game.Exposure.SuitDrain:0.0}",14,amber,108,true);
            if(!outside)
            {
                string reserve=suit?$"Cabin {game.CabinOxygen:0}%":$"Suit {game.Air:0}%";
                Text(x+148,y+48,reserve,14,muted,105,true);
            }
        }

        void DriveDisplay(float w,float h)
        {
            if(game.Route.Active || game.pointer.Free || (!game.Exterior && !game.AtLiftStop && Time.unscaledTime>=revealDriveUntil)) return;
            bool lift=game.Throttle>=.2f && game.EngineOn;
            var accent=lift?water:game.Hovering?amber:muted;
            float x=w-296,y=game.Exterior?h-117:51;
            Fill(x,y,265,87,panel);
            Fill(x+262,y,3,87,accent);
            Text(x+17,y+5,game.EngineOn?"THROTTLE":"ENGINES OFF",13,accent,131);
            Text(x+150,y+3,$"{game.Throttle*100:0}%",17,frost,107,true);
            Fill(x+17,y+37,229,3,line);
            Fill(x+17,y+37,229*game.Throttle,3,accent);
            Fill(x+62,y+33,2,11,amber);
            string descent=game.Settings.ctrlDescends?"Ctrl":"C";
            string reduce=game.Settings.ctrlDescends?"Z":"Ctrl";
            string hint=game.AtLiftStop?$"{descent}   Descend     {reduce} again   Cut lift":
                game.InOrbit?$"Speed   {game.PilotSpeed:0} m/s":
                !game.EngineOn?"I   Start engines":!lift?"Shift   Raise to 20% for lift":
                game.Hovering?$"Space   Climb         {descent}   Descend":"Space   Lift off";
            Text(x+17,y+48,hint,15,frost,235);
        }

        void FlightAlert(float w)
        {
            // An impending collision always takes precedence over weather advisories.
            string text=game.Warning?.Text;
            bool urgent=game.Warning?.Urgent==true;
            if(string.IsNullOrEmpty(text))
            {
                if(game.Exposure.Tornado>=.2f)
                {
                    text="TORNADO";
                    urgent=true;
                }
                else if(game.Seat==Expedition.Station.Helm && game.Exposure.HullAcid>.08f) text="ACID RAIN";
                else if(game.Seat==Expedition.Station.Helm && game.Exposure.Hurricane>=.4f) text="HURRICANE";
                else return;
            }
            Color accent=urgent?new Color(1,.39f,.21f):amber;
            Fill(w*.5f-106,76,212,42,panel);
            Fill(w*.5f-106,76,212,2,accent);
            Text(w*.5f-106,79,text,21,accent,212,true);
        }
    }
}
