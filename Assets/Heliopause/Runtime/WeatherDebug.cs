using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    public enum WeatherPreset { Live, Clear, Rain, Gusts, Squall, Downburst, Hurricane, Tornado }

    // A test front occupies one patch of the current planet. The surface,
    // forecast and remote globe all sample it on the normal weather clock.
    [AutoStaticsCleanup]
    public sealed partial class WeatherDebug
    {
        public bool Open { get; private set; }
        public WeatherPreset Selected { get; private set; }
        // Main thread owns the panel. Snow workers hold the same immutable
        // front from Blend through Apply even if the planet changes meanwhile.
        static volatile Front active;
        Front placed;
        // Main-thread caches invalidate only after publication.
        internal static int Version { get; private set; }
        Vector3 site;
        Vector4 profile;

        internal static Front On(int planet,float seconds)
        {
            var front=active;
            return front!=null && front.Data.World==planet && seconds>=front.Data.Start-1 ? front : null;
        }

        internal static int CountFor(int planet) => planet==OchreStorms.World ? 8 : OceanWorld.HasAir(planet) ? 6 : 1;
        internal int Count => CountFor(OceanWorld.World);
        public bool Supports(WeatherPreset value) => (uint)value<Count;
        static bool FollowsHost(Expedition game) => game.Crew is { Active:true, IsHost:false };
        internal bool Available(Expedition game) => !game.AtTitle && !game.Lost && (!game.InOrbit || game.TestFlight) &&
            !game.Route.Active && game.Crew?.Visiting!=true && !FollowsHost(game);

        bool CanSetWeather(Expedition game) => !game.InOrbit && Available(game);

        public bool Set(Expedition game,WeatherPreset value)
        {
            if(FollowsHost(game) || !Supports(value) || value!=WeatherPreset.Live && !CanSetWeather(game)) return false;
            if(value==WeatherPreset.Live) { Clear(); return true; }
            var observer=game.Outside ? game.Rotation*game.eyes.transform.position : Vector3.zero;
            var look=game.Rotation*game.eyes.transform.forward;
            var heading=new Vector2(look.x,look.z).normalized;
            Follow(new CrewWeather {
                World=OceanWorld.World, Preset=value, Start=game.weather.Airflow.Seconds,
                East=game.Latitude*OceanWorld.Radius+observer.x,
                North=game.SurfaceAngle*OceanWorld.Radius+observer.z,
                Direction=heading.sqrMagnitude<.5f ? Vector2.up : heading
            });
            return true;
        }

        internal CrewWeather Capture() => Selected==WeatherPreset.Live ? default : placed.Data;

        internal void Follow(in CrewWeather front)
        {
            if(front.Preset==WeatherPreset.Live) { Clear(); return; }
            if(placed!=null && placed==active && Selected==front.Preset && placed.Data.Same(front)) return;
            double r=OceanWorld.RadiusOf(front.World);
            site=OceanWorld.PointOn(front.World,front.East/r,front.North/r);
            // Pressure, lower/upper bank cover, minimum gust. Keep the
            // underlying wind direction, turbulence and altitude falloff.
            profile=front.Preset switch
            {
                WeatherPreset.Clear => new(.03f,0,.08f,0),
                WeatherPreset.Rain => new(.56f,.90f,1,0),
                WeatherPreset.Gusts => new(.33f,.15f,.54f,.45f),
                WeatherPreset.Squall => new(.77f,.95f,1,.58f),
                WeatherPreset.Downburst => new(.97f,.98f,1,.84f),
                // A shaded parent bank above the funnel, with enough
                // separation from the rain shaft to see it approaching.
                WeatherPreset.Tornado => new(.68f,.70f,.73f,0),
                _ => default
            };
            placed=new Front(front,site,profile);
            Selected=front.Preset;
            active=placed;
            Version++;
            OchreStorms.Invalidate();
        }

        internal void Clear()
        {
            if(placed==null || active!=placed) return;
            Selected=WeatherPreset.Live;
            placed=null;
            active=null;
            Version++;
            OchreStorms.Invalidate();
            Shader.SetGlobalVector("_TestSite",Vector4.zero);
        }

        internal void Refresh(Expedition game,Vector3 origin)
        {
            if(Selected==WeatherPreset.Live) return;
            // A guest may be looking at the host's planet from another one.
            int world=placed.Data.World;
            if(!FollowsHost(game) && (!CanSetWeather(game) || world!=OceanWorld.World || (site-origin).sqrMagnitude>16000*16000))
            {
                Clear();
                return;
            }
            Shader.SetGlobalVector("_TestSite",Selected==WeatherPreset.Hurricane ? default : new Vector4(site.x,site.y,site.z,world+1));
            Shader.SetGlobalVector("_TestFront",profile);
        }

        internal sealed class Front
        {
            internal readonly CrewWeather Data;
            readonly Vector3 site;
            readonly Vector4 profile;

            internal Front(in CrewWeather data,Vector3 site,Vector4 profile)
            {
                Data=data;
                this.site=site;
                this.profile=profile;
            }

            internal WeatherPreset Selected => Data.Preset;
            bool Cyclone => Selected is WeatherPreset.Hurricane or WeatherPreset.Tornado;

            internal float Blend(Vector3 position,ref float storm)
            {
                if(Selected==WeatherPreset.Hurricane) return 0;
                float t=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(5000,16000,(position-site).magnitude));
                storm=Mathf.Lerp(storm,profile.x,t);
                return t;
            }

            // Room for the low heaps. A clear front keeps them out as well.
            internal float Open(Vector3 position)
            {
                float storm=0;
                return 1-Blend(position,ref storm)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.2f,.5f,profile.z)));
            }

            internal void Apply(float t,ref float cover,ref float gust,ref Vector3 wind)
            {
                if(t<=0) return;
                cover=Mathf.Lerp(cover,Mathf.Clamp(cover,profile.y,profile.z),t);
                gust=Mathf.Lerp(gust,Mathf.Max(gust,profile.w),t);
                if(Selected==WeatherPreset.Gusts)
                    wind=Vector3.Lerp(wind,wind.normalized*(20+17*gust),t);
            }

            // Use the existing vortex and satellite model so the WX chart,
            // rain, exposure, GPU spiral, debris and flight loads agree.
            internal void Place(int i,float time,ref double latitude,ref double longitude,float radius,float eye)
            {
                int world=Data.World;
                double east=Data.East;
                double r=OceanWorld.RadiusOf(world);
                double sign=east<0 ? 1 : -1;
                if(Cyclone && i==0)
                {
                    double offset=Selected==WeatherPreset.Hurricane ? radius*eye*1.08 : radius*.73;
                    latitude=(east+sign*offset)/r;
                    longitude=(Data.North+6*(time-Data.Start))/r;
                }
                else if((OceanWorld.PointOn(world,latitude,longitude)-site).sqrMagnitude<(radius+18000)*(radius+18000))
                {
                    // Keep a naturally passing eye from suppressing test rain.
                    latitude=(east+sign*(radius+19000))/r;
                }
            }

            internal OchreStorms.Vortex Funnel(float time)
            {
                // Starts ahead of the camera, sweeps past the ship and circles
                // back. Repeating the same crossing makes contact tests comparable.
                float age=time-Data.Start;
                float phase=age*.038f;
                var direction=Data.Direction;
                var travel=direction*(520*Mathf.Cos(phase)-330*Mathf.Sin(phase));
                var across=new Vector2(-direction.y,direction.x)*(90+190*(1-Mathf.Cos(phase)));
                var p=travel+across;
                return new OchreStorms.Vortex(Data.East+p.x,Data.North+p.y,90,1,1,age,90);
            }
        }

        internal void Close(Expedition game)
        {
            if(!Open) return;
            Open=false;
            game.CrewPointer(false);
        }

        internal static Rect Slot(float w,int i) => new(w-202+91*(i%2),69+31*(i/2),87,27);
        internal static Rect Header(float w) => new(w-208,36,190,28);
        internal static Rect Supply(float w,int count) => new(w-202,69+31*((count+1)/2),178,27);
        // Old, New and Heavy side by side, so that one hand can stay on W.
        internal static Rect Gait(float w,int count,int i) => new(w-158+42*i,Supply(w,count).y+31,i==2?50:40,27);

        internal static Rect Ship(float w,int count,int i) => new(w-202,Supply(w,count).y+126+31*i,178,27);
        internal static Rect Return(float w,int count) => new(w-202,count==0?96:Ship(w,count,ShipCount).y,178,27);
        internal const int ShipCount=5;
        internal static ShipType Choice(int i) => i switch
        {
            0=>ShipType.Swift, 1=>ShipType.Kestrel, 2=>ShipType.Dray, 3=>ShipType.Turnstone, 4=>ShipType.Heron,
            _=>throw new System.ArgumentOutOfRangeException(nameof(i))
        };

        // Building stock for playtests. ShipMass ignores what the racks could
        // never hold, so the ship still flies.
        internal const int SupplyKg=10000, MostKg=100000;
        internal static void Deliver(Expedition game)
        {
            var ledger=game.Home.Ledger;
            ledger.Provision(game.FreightPeer,Mathf.Min(MostKg,ledger.Stock(game.FreightPeer)+SupplyKg));
        }

        // Keep keyboard flight controls live. The UI exclusively owns mouse
        // look and clicks until dismissed, including the closing click.
        internal bool Input(Expedition game,Hands k)
        {
            if(game.Paused || !Available(game) || game.Crew?.MenuOpen==true ||
                game.Pack.Open || game.Map.Open || game.damage.Surveying || game.pointer.MapFocused ||
                k==null || k.Down(Act.Crew) || k.Down(Act.Pack) || k.Down(Act.Map) || k.Down(Act.Layer))
            {
                Close(game);
                return false;
            }
            if(Open && (k.Down(Act.Menu) || k.Down(Act.Weather)))
            {
                Close(game);
                return true;
            }
            if(!Open && k.Down(Act.Weather))
            {
                game.CrewPointer(true);
                Open=true;
                return true;
            }
            if(!Open) return false;
            if(k.Pointing && k.Down(Act.Click))
            {
                float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f)*game.Settings.Text;
                if(scale<=0) return true;
                float w=Screen.width/scale;
                var p=k.Point;
                p=new Vector2(p.x,Screen.height-p.y)/scale;
                if(Header(w).Contains(p)) Close(game);
                else if(game.TestFlight && Return(w,game.InOrbit?0:Count).Contains(p))
                {
                    Close(game);
                    game.ReturnFromTest();
                }
                else if(game.InOrbit) return true;
                else if(Supply(w,Count).Contains(p)) Deliver(game);
                else
                {
                    if(game.CanTestShip)
                        for(int i=0;i<ShipCount;i++)
                            if(Ship(w,Count,i).Contains(p))
                            {
                                Close(game);
                                game.TestShip(Choice(i));
                                return true;
                            }
                    for(int i=0;i<3;i++) if(Gait(w,Count,i).Contains(p)) game.Feet.Style=(WalkStyle)i;
                    for(int i=0;i<Count;i++)
                    {
                        if(!Slot(w,i).Contains(p)) continue;
                        Set(game,Selected==(WeatherPreset)i ? WeatherPreset.Live : (WeatherPreset)i);
                        break;
                    }
                }
            }
            return true;
        }
    }

    public sealed partial class Instruments
    {
        static string WeatherName(WeatherPreset preset,bool cold) => preset switch
        {
            WeatherPreset.Rain when OceanWorld.World==OchreStorms.World => "Acid rain",
            WeatherPreset.Clear => "Clear",
            WeatherPreset.Rain => cold ? "Snow" : "Rain",
            WeatherPreset.Gusts => "Gusts",
            WeatherPreset.Squall => "Squall",
            WeatherPreset.Downburst => "Downburst",
            WeatherPreset.Hurricane => "Hurricane",
            WeatherPreset.Tornado => "Tornado",
            _ => "Live"
        };

        void DrawWeatherDebug(float w)
        {
            var debug=game.weather.DebugPanel;
            bool test=game.TestFlight;
            bool available=debug.Available(game) && !game.damage.Surveying && !game.pointer.MapFocused;
            if(!available && !test) return;
            bool active=debug.Selected!=WeatherPreset.Live;
            bool cold=game.weather.Snow is { } snow && snow.Air.Celsius<.8f;
            float x=w-208;
            var head=WeatherDebug.Header(w);
            Fill(x,head.y,head.width,head.height,debug.Open?ink:panel);
            // The place of two letters. A longer name is found with the keys.
            string opens=KeyMap.Now(KeyMap.Place.Everywhere,"F4");
            if(game.Hands.OnPad) Text(x+8,36,"F4",13,water,26);
            else if(opens.Length<4) Plain(x+8,36,opens,13,water,26,TextAnchor.MiddleLeft);
            Text(x+35,36,test?"TEST":debug.Open?OceanWorld.Name(OceanWorld.World):"Test menu",13,test?amber:frost,72);
            Text(x+106,36,debug.Open?"Close":test?game.Hull.Name:WeatherName(debug.Selected,cold),13,
                active&&!debug.Open&&!test?amber:muted,82,true);
            if(!debug.Open || !available) return;
            bool ships=!game.InOrbit && game.CanTestShip;
            var back=WeatherDebug.Return(w,game.InOrbit?0:debug.Count);
            float bottom=test?back.yMax:ships?WeatherDebug.Ship(w,debug.Count,WeatherDebug.ShipCount-1).yMax:WeatherDebug.Gait(w,debug.Count,0).yMax;
            Fill(x,64,190,bottom+7-64,ink);
            if(test)
            {
                game.Hands.Offer(back,game.InOrbit);
                bool hot=game.Hands.On(back);
                Fill(back.x,back.y,back.width,back.height,hot?CabinLight.Focus:dim);
                if(hot) Fill(back.x,back.y,2,back.height,water);
                Text(back.x,back.y-1,Journey.Available?"Return to journey":"Return to title",14,amber,back.width,true);
            }
            if(game.InOrbit)
            {
                Text(x,65,"Test progress isn't saved",13,muted,190,true);
                return;
            }
            for(int i=0;i<debug.Count;i++)
            {
                var slot=WeatherDebug.Slot(w,i);
                var mode=(WeatherPreset)i;
                bool selected=debug.Selected==mode;
                game.Hands.Offer(slot,i==0);
                bool hot=game.Hands.On(slot);
                Fill(slot.x,slot.y,slot.width,slot.height,selected?CabinLight.Selected:hot?CabinLight.Focus:dim);
                if(selected || hot) Fill(slot.x,slot.y,2,slot.height,water);
                Text(slot.x,slot.y-1,WeatherName(mode,cold),14,selected?water:frost,slot.width,true);
            }
            var supply=WeatherDebug.Supply(w,debug.Count);
            game.Hands.Offer(supply);
            bool over=game.Hands.On(supply);
            Fill(supply.x,supply.y,supply.width,supply.height,over?line:dim);
            if(over) Fill(supply.x,supply.y,2,supply.height,water);
            Text(supply.x+8,supply.y-1,"Stock +10 t",14,frost,90);
            Text(supply.x+90,supply.y-1,$"{game.Home.Ledger.Stock(game.FreightPeer):N0} kg",14,muted,80,true);
            for(int i=0;i<3;i++)
            {
                var style=(WalkStyle)i;
                var slot=WeatherDebug.Gait(w,debug.Count,i);
                if(i==0) Text(supply.x+8,slot.y-1,"Walk",14,frost,40);
                game.Hands.Offer(slot);
                bool selected=game.Feet.Style==style, hot=game.Hands.On(slot);
                Fill(slot.x,slot.y,slot.width,slot.height,selected?CabinLight.Selected:hot?CabinLight.Focus:dim);
                if(selected || hot) Fill(slot.x,slot.y,2,slot.height,water);
                Text(slot.x,slot.y-1,style switch { WalkStyle.Old=>"Old",WalkStyle.New=>"New",_=>"Heavy" },14,selected?water:frost,slot.width,true);
            }
            if(!ships) return;
            var first=WeatherDebug.Ship(w,debug.Count,0);
            Fill(first.x,first.y-61,first.width,1,line);
            Text(first.x+6,first.y-59,"Test flight",14,water,166);
            Text(first.x+6,first.y-30,"Test progress isn't saved",13,muted,172);
            for(int i=0;i<WeatherDebug.ShipCount;i++)
            {
                var ship=WeatherDebug.Choice(i);
                var row=WeatherDebug.Ship(w,debug.Count,i);
                game.Hands.Offer(row);
                bool hot=game.Hands.On(row);
                Fill(row.x,row.y,row.width,row.height,hot?CabinLight.Focus:dim);
                if(hot) Fill(row.x,row.y,2,row.height,water);
                Text(row.x+8,row.y-1,ship.Name,14,hot?water:frost,75);
                Plain(row.x+84,row.y,ship.Role,13,muted,86,TextAnchor.MiddleRight);
            }
        }
    }
}
