using UnityEngine;

namespace Heliopause
{
    public abstract partial class Vehicle
    {
        TrikeDash dash;
        Instruments guidance;
        float guidanceDelay;
        Vector3? delivery,place;
        enum Goal { Job, Place, Ramp }
        Goal goal;
        bool lifePage;
        LifeDetector receiver;
        internal TrikeDash.Scan Scope {get;private set;}
        bool Offers(Goal g) => g==Goal.Ramp || (g==Goal.Job?delivery:place).HasValue;
        // The chosen target while it exists, otherwise the first that does.
        Goal Shown => Offers(goal)?goal:Offers(Goal.Job)?Goal.Job:Offers(Goal.Place)?Goal.Place:Goal.Ramp;
        internal bool FreightSelected => Shown==Goal.Job && !lifePage;
        internal bool PlaceSelected => Shown==Goal.Place && !lifePage;
        Vector3 ReturnPoint => Ramp.Walkable?Ramp.Tip:Hold.Hinge;
        internal Vector3 NavTarget => FreightSelected?delivery.Value:ReturnPoint;
        public bool Headlamp {get;internal set;}

        void OnDash(Hands k,float dt)
        {
            if(!Riding) return;
            dash??=new TrikeDash(Frame,game);
            if(!guidance) guidance=game.GetComponent<Instruments>();
            var home=ReturnPoint;
            guidanceDelay-=dt;
            if(guidanceDelay<=0)
            {
                guidanceDelay=.1f;
                delivery=guidance && game.Manifest?.Focus!=null && guidance.FreightPin(out var point,out _) &&
                    (point-home).sqrMagnitude>1?point:null;
                place=guidance && guidance.SurfacePin(out var pin)?pin:null;
            }
            if(delivery==null && place==null) goal=Goal.Job;
            bool controls=k!=null && CanDrive && !game.weather.DebugPanel.Open;
            var hit=dash.Aim(controls && !game.Behind?k:null);
            bool click=controls && k.Down(Act.Click);
            bool Pressed(Act act,TrikeDash.Key pad) => controls && (k.Down(act) || click && hit==pad);

            if(Pressed(Act.Power,TrikeDash.Key.Power)) TogglePower();
            if(Powered && Pressed(Act.Lamp,TrikeDash.Key.Lamp))
            {
                Headlamp=!Headlamp;
                game.SwitchSound(Headlamp);
            }
            if(Pressed(Act.Page,TrikeDash.Key.Page))
            {
                lifePage=!lifePage;
                game.SwitchSound(lifePage);
            }
            else if(lifePage ? controls && k.Down(Act.Goal) : Pressed(Act.Goal,TrikeDash.Key.Route))
            {
                if(lifePage)
                {
                    lifePage=false;
                    game.SwitchSound(false);
                }
                else if(delivery.HasValue || place.HasValue)
                {
                    goal=Next(Shown);
                    game.SwitchSound(goal!=Goal.Ramp);
                }
            }
            game.pointer.DashHover(hit switch
            {
                TrikeDash.Key.Power=>ChargeKWh>0 && flood.Runs,
                TrikeDash.Key.Lamp=>Powered,
                TrikeDash.Key.Route=>(delivery.HasValue || place.HasValue) && !lifePage,
                TrikeDash.Key.Page=>true,
                _=>false
            });
            Scope=ReadLife(dt);
            string Label(Goal g) => g==Goal.Job?"JOB":g==Goal.Ramp?"RAMP":game.Map.ShortName(OceanWorld.World,10);
            var next=Next(Shown);
            dash.Render(Powered,Headlamp,Gauges,Speed,100*Air/TrikeTether.Capacity,
                Shown switch { Goal.Job=>delivery.Value, Goal.Place=>place.Value, _=>home },Label(Shown),Shown==Goal.Job,
                next==Shown?null:next==Goal.Ramp?"RAMP":next==Goal.Job?"JOB":"PLACE",hit,controls,Inside,Scope,tracks:receiver,water:flood.State);
        }

        Goal Next(Goal from)
        {
            do from=(Goal)(((int)from+1)%3); while(!Offers(from));
            return from;
        }

        TrikeDash.Scan ReadLife(float dt)
        {
            if(!lifePage || game.InOrbit || game.Route.Active || game.Fauna==null)
            {
                if(receiver?.Operating==true) receiver.Reset();
                return new TrikeDash.Scan { Active=lifePage };
            }
            // This is a separate receiver. A rider can leave the parked hull's
            // sensor footprint and the ship may have its own scanner switched off.
            receiver??=new LifeDetector();
            var forward=game.Rotation*Root.forward;
            float heading=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
            receiver.Sweep(game,game.Fauna,dt,heading,Frame.Console.TransformPoint(0,Spec.Seat.Panel.y-.006f,0),true);
            return TrikeDash.Scan.Read(receiver);
        }

        internal void ServiceDisplay()
        {
            if(!Servicing) { dash?.Hide(); return; }
            dash??=new TrikeDash(Frame,game);
            dash.Render(false,false,Gauges,0,100*Air/TrikeTether.Capacity,
                Hold.Hinge,controls:false,inside:true,servicing:true);
        }

        void ReleaseDash()
        {
            dash?.Hide();
            game.pointer.Release();
            lifePage=false;
            goal=Goal.Job;
            guidanceDelay=0;
            delivery=place=null;
            Scope=default;
            receiver?.Reset();
        }

        void DisposeDash() => dash?.Dispose();
    }

    // The panel hangs on the fork or the dash and shares the helm's depth-tested glyph shader.
    // Its low-voltage instrument supply remains available with traction off.
    internal sealed class TrikeDash : System.IDisposable
    {
        internal enum Key { None, Power, Lamp, Route, Page }

        // The nearest echo and current beam fit in a compact peer update.
        // Local contacts remain ordered by range in the receiver.
        internal struct Scan
        {
            public bool Active;
            public byte Count,Kind;
            public ushort Bearing,Range,Sweep;

            internal static ushort Degrees(float angle) =>
                (ushort)(Mathf.RoundToInt(Mathf.Repeat(angle,360))%360);

            internal static Scan Read(LifeDetector receiver)
            {
                var scan=new Scan {Active=true,Sweep=Degrees(receiver.Bearing),
                    Count=(byte)Mathf.Min(255,receiver.Count)};
                if(scan.Count==0) return scan;
                var nearest=receiver[0];
                scan.Kind=(byte)(nearest.Marine?2:nearest.Animal?.Predator==true?3:1);
                scan.Range=(ushort)Mathf.RoundToInt(Mathf.Clamp(nearest.Range,0,LifeDetector.IdentificationRange)*10);
                scan.Bearing=Degrees(nearest.Bearing);
                return scan;
            }
        }

        // What each fuel cell bay holds, as a fraction. Below zero is empty.
        internal struct Bays
        {
            internal float Port,Starboard;
            internal readonly bool Charged => Port>0 || Starboard>0;
            internal readonly bool Fitted => Port>=0 || Starboard>=0;
            // Of the cells that are fitted, as the service line counts it.
            internal readonly float Level => !Fitted?0:Port<0?Starboard:Starboard<0?Port:(Port+Starboard)*.5f;

            internal static Bays Read(CellLedger ledger,int ship,int vehicle=0) => new()
            {
                Port=ledger.At(CellPlace.Bay,ship,vehicle*CellLedger.Bays)?.Level??-1,
                Starboard=ledger.At(CellPlace.Bay,ship,vehicle*CellLedger.Bays+1)?.Level??-1
            };
        }

        readonly Panel panel;
        readonly Transform bike;
        readonly Expedition game;
        readonly Font font;
        readonly Material ink;
        static readonly Color white=CabinLight.Porcelain, cyan=CabinLight.Sounding,
            amber=CabinLight.Cabin,muted=CabinLight.Rain,rail=CabinLight.Rule;
        float next;
        Key hover;
        bool running,lit,life,service;
        string shown;

        internal TrikeDash(VehicleModel model,Expedition game)
        {
            this.game=game;
            bike=model.Root;
            var screen=new GameObject(model.Spec.Callsign+" instruments").transform;
            screen.SetParent(model.Console,false);
            var tilt=Quaternion.Euler(model.Spec.Seat.Tilt,0,0);
            screen.SetLocalPositionAndRotation(model.Spec.Seat.Panel+tilt*Vector3.back*.0015f,tilt);
            ink=new Material(game.avionics.Graphics);
            font=game.avionics.Typeface;
            panel=new Panel(screen,font,ink);
            Font.textureRebuilt+=Invalidate;
        }

        void Invalidate(Font changed)
        {
            if(changed==font) next=0;
        }

        internal static Key At(Vector2 mm)
        {
            if(mm.y is >=26 and <=51 && mm.x is >=37 and <=102) return Key.Page;
            if(!(mm.y is >=-51 and <=-26)) return Key.None;
            if(mm.x is >=-102 and <=-37) return Key.Power;
            if(mm.x is >=-32 and <=32) return Key.Lamp;
            if(mm.x is >=37 and <=102) return Key.Route;
            return Key.None;
        }

        // The mark at the start keeps the panel from renaming the key again.
        string Tag(string key,string word,KeyMap.Place place=KeyMap.Place.Trike) =>
            game.Hands.OnPad || !KeyMap.Changed ? key+" "+word : KeyMap.Told+KeyMap.Now(place,key).ToUpperInvariant()+" "+word;

        // The middle of each touch key, for a pointer that is moved by a stick.
        void Marks(Camera eye,System.Collections.Generic.List<Vector2> into)
        {
            foreach(var key in new Vector2[]{new(69,38),new(-69,-38),new(0,-38),new(69,-38)})
                into.Add(eye.WorldToScreenPoint(panel.Mount.TransformPoint(key*.001f)));
        }

        internal Key Aim(Hands k)
        {
            var ray=game.pointer.DashRay(game.eyes,k,panel.Mount.position,Marks);
            return k!=null && panel.Hit(ray.origin,ray.direction,out var p)?At(p):Key.None;
        }

        // Forward is always up. A tilted deck must not turn a grade into a
        // lateral navigation error for the rider or a nearby observer.
        internal static Vector2 Direction(Vector3 forward,Vector3 delta)
        {
            var axis=new Vector2(forward.x,forward.z);
            if(axis.sqrMagnitude<1e-6f) axis=Vector2.up;
            axis.Normalize();
            return new(delta.x*axis.y-delta.z*axis.x,delta.x*axis.x+delta.z*axis.y);
        }

        internal void Render(bool powered,bool lamp,Bays cells,float speedMS,float oxygenPercent,
            Vector3 target,string label="RAMP",bool job=false,string other=null,Key focus=Key.None,bool controls=true,
            bool inside=false,Scan scan=default,bool servicing=false,LifeDetector tracks=null,TrikeFlood.Stage water=TrikeFlood.Stage.Dry)
        {
            // Drowned glass stays dark. Damp contacts drop the picture.
            if(TrikeFlood.Flicker(water,game.weather.Airflow.SeaTime) is var steady && steady<(water==TrikeFlood.Stage.Tripped?.04f:.45f))
            {
                Hide();
                return;
            }
            if(!panel.Mount.gameObject.activeSelf) panel.Mount.gameObject.SetActive(true);
            bool light=powered && lamp;
            if(Time.unscaledTime<next && powered==running && light==lit && hover==focus && label==shown &&
                life==scan.Active && service==servicing) return;
            next=Time.unscaledTime+.1f;
            running=powered;
            lit=light;
            hover=focus;
            shown=label;
            life=scan.Active;
            service=servicing;
            font.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,-%/° "+KeyMap.Signs,64);
            font.RequestCharactersInTexture(label,64);
            ink.mainTexture=font.material.mainTexture;
            Gauge(9,"O2",oxygenPercent*.01f,$"{oxygenPercent:0}%");
            Cells(-12,cells);
            panel.Bar(-25,14,1,69,rail);
            if(service)
            {
                panel.Text(-65,17,"DOCKED",14,white,true,72);
                panel.Text(-18,30,"SERVICE LINE",16,cyan,false,118);
                panel.Text(0,-43,"R   DISCONNECT HOSE",13,white,true,190);
                panel.Present();
                return;
            }

            var level=game.Rotation;
            var forward=level*bike.forward;
            if(life) Life(scan,tracks);
            else
            {
                var relative=Direction(forward,level*(target-bike.position));
                Compass(relative,Direction(forward,Vector3.forward),label,job);
            }
            panel.Text(-19,30,$"{speedMS*3.6f:0}",21,white,false,29);
            panel.Text(11,31,"KM/H",9,muted,false,24);
            Pad(69,Key.Page,Tag("TAB",life?"NAV":"LIFE"),controls,life,38);
            Pad(-69,Key.Power,!cells.Fitted?"NO CELL":!cells.Charged?"FLAT":water>=TrikeFlood.Stage.Tripped?"FLOODED":Tag("I",running?"STOP":"START"),controls && cells.Charged && water<TrikeFlood.Stage.Tripped,running);
            Pad(0,Key.Lamp,Tag("L","LAMP"),controls && powered,lit);
            if(life)
            {
                string closest=tracks?.Count>0 ? tracks[0].Name : null;
                panel.Text(69,-36,closest??"LIFE",11,scan.Kind==3?CabinLight.Flare:white,true,63);
                panel.Text(69,-48,scan.Count==1?"1 CONTACT":$"{scan.Count} CONTACTS",10,cyan,true,63);
            }
            else if(other!=null) Pad(69,Key.Route,Tag("N",other),controls,false);
            else if(inside && cells.Level<.15f)
            {
                panel.Text(69,-36,Tag("F","DISMOUNT"),10,white,true,62);
                panel.Text(69,-48,Tag("R","SERVICE",KeyMap.Place.Foot),10,amber,true,62);
            }
            else
            {
                var heading=Scan.Degrees(Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg);
                panel.Text(69,-43,$"HDG {heading:000}°",12,muted,true,60);
            }
            if(water!=TrikeFlood.Stage.Dry && Time.unscaledTime%1.1f<.75f)
            {
                panel.Bar(-98,2,196,25,CabinLight.Flare);
                panel.Text(0,-4,water==TrikeFlood.Stage.Leaking?"WATER IN MOTORS":"MOTORS FLOODED",17,CabinLight.Hull,true,188);
            }
            panel.Present();
        }

        void Life(Scan scan,LifeDetector tracks)
        {
            var centre=new Vector2(-65,20);
            Vector2 Ray(float angle)
            {
                float t=angle*Mathf.Deg2Rad;
                return new(Mathf.Sin(t),Mathf.Cos(t));
            }
            Vector2 Point(float bearing,float metres) =>
                centre+Ray(bearing)*(metres*24/LifeDetector.IdentificationRange);
            panel.Circle(centre,26,1.4f,muted);
            panel.Circle(centre,13,1,rail);
            panel.Line(centre+new Vector2(-3,0),centre+Vector2.up*4,1.4f,white);
            panel.Line(centre+new Vector2(3,0),centre+Vector2.up*4,1.4f,white);
            if(game.InOrbit || game.Route.Active)
            {
                panel.Text(-65,-20,"NO SURFACE",11,muted,true,75);
                return;
            }
            for(int i=0;i<4;i++)
                panel.Line(centre,centre+Ray(scan.Sweep-i*4)*25,1.3f,Color.Lerp(cyan,rail,.24f*i));
            if(tracks!=null)
                for(int i=1;i<tracks.Count;i++)
                {
                    var fix=tracks[i];
                    var dot=Point(fix.Bearing,fix.Range);
                    var tint=fix.Animal?.Predator==true?CabinLight.Flare:cyan;
                    panel.Bar(dot.x-1.4f,dot.y,2.8f,2.8f,tint);
                }
            if(scan.Count==0)
            {
                panel.Text(-65,-20,$"SCAN {LifeDetector.IdentificationRange:0} M",11,muted,true,75);
                return;
            }
            var color=scan.Kind==3?CabinLight.Flare:cyan;
            float metres=scan.Range*.1f;
            panel.Circle(Point(scan.Bearing,metres),3.2f,1.6f,color);
            string kind=scan.Kind==3?"HUNTER":scan.Kind==2?"MARINE":"LAND";
            panel.Text(-65,-20,$"{kind} {metres:0} M",11,color,true,75);
        }

        void Compass(Vector2 delta,Vector2 north,string label,bool job)
        {
            var centre=new Vector2(-65,20);
            panel.Circle(centre,26,1.4f,rail);
            for(int i=0;i<12;i++)
            {
                float theta=i*Mathf.PI/6;
                var axis=new Vector2(Mathf.Sin(theta),Mathf.Cos(theta));
                panel.Line(centre+axis*22,centre+axis*25,1.4f,muted);
            }
            var mark=centre+north.normalized*25;
            panel.Text(mark.x,mark.y-3,"N",9,white,true);
            float range=delta.magnitude;
            Color color=job?amber:cyan;
            if(range<1.5f) panel.Circle(centre,4,8,color);
            else
            {
                var dir=delta.normalized;
                var side=Vector2.Perpendicular(dir)*7;
                var tip=centre+dir*16;
                panel.Line(centre-dir*13,tip,3.4f,color);
                panel.Line(tip,centre+dir*4+side,3.4f,color);
                panel.Line(tip,centre+dir*4-side,3.4f,color);
            }
            string distance=range<1000?$"{range:0} M":$"{range*.001f:0.0} KM";
            panel.Text(-65,-20,label+" "+distance,12,color,true,75);
        }

        void Gauge(float y,string label,float fraction,string value)
        {
            Color color=fraction<=.15f?amber:cyan;
            panel.Text(-18,y-4,label,11,muted,false,30);
            panel.Bar(16,y,43,5,rail);
            panel.Bar(16,y,43*Mathf.Clamp01(fraction),5,color);
            panel.Text(82,y-4,value,12,color,true,39);
        }

        // One bar for each side. An empty bay is an open frame.
        void Cells(float y,in Bays cells)
        {
            panel.Text(-18,y-4,"CELLS",9.5f,muted,false,32);
            for(int i=0;i<2;i++)
            {
                float x=16+i*23, level=i==0?cells.Port:cells.Starboard;
                if(level<0)
                {
                    panel.Bar(x,y+2.2f,20,.6f,muted);
                    panel.Bar(x,y-2.2f,20,.6f,muted);
                    panel.Bar(x,y,.6f,5,muted);
                    panel.Bar(x+19.4f,y,.6f,5,muted);
                    continue;
                }
                panel.Bar(x,y,20,5,rail);
                panel.Bar(x,y,20*Mathf.Clamp01(level),5,level<=.15f?amber:cyan);
            }
            panel.Text(82,y-4,cells.Fitted?$"{100*cells.Level:0}%":"NONE",12,cells.Level<=.15f?amber:cyan,true,39);
        }

        void Pad(float x,Key key,string text,bool available,bool active,float y=-38)
        {
            bool over=available && hover==key;
            panel.Bar(x-32,y,64,23,over?amber:rail);
            panel.Text(x,y-4,game.Hands.Bare(text),12,over?CabinLight.Hull:active?cyan:available?white:muted,true,58);
        }

        internal void Hide()
        {
            if(panel.Mount && panel.Mount.gameObject.activeSelf) panel.Mount.gameObject.SetActive(false);
            next=0;
        }

        public void Dispose()
        {
            Font.textureRebuilt-=Invalidate;
            panel.Dispose();
            if(panel.Mount) Object.Destroy(panel.Mount.gameObject);
            Object.Destroy(ink);
        }
    }
}
