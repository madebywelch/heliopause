using System;
using UnityEngine;

namespace Heliopause
{
    // The screens of the hauler that belong to no flight instrument: what she
    // carries, her stern, the power board in the lock and the clock. All of them
    // only read. Drawn four times a second and only with somebody near.
    internal sealed class DrayScreens : IDisposable
    {
        static readonly Color White=new(.81f,.93f,.98f), Muted=new(.36f,.57f,.64f), Teal=new(.23f,.88f,.80f), Gold=new(1,.50f,.15f), Rule=new(.05f,.13f,.17f);
        readonly Expedition game;
        readonly Font typeface;
        readonly Material ink;
        readonly (Panel panel,string page,Vector2 half)[] screens;
        float next;
        bool dark;

        internal DrayScreens(Expedition game,ShipRig rig,Font typeface,Material ink)
        {
            this.game=game;
            this.typeface=typeface;
            this.ink=ink;
            (string screen,string page)[] pages={ ("Screen port 1","load"),("Rear view port","stern"),("Rear view starboard","doors"),("Power board screen","power"),("Clock","clock") };
            screens=Array.ConvertAll(pages,entry=>
            {
                var glass=rig.Plan.Find(rig.Plan.screens,s=>s.name==entry.screen,entry.screen);
                var mount=new GameObject(entry.screen).transform;
                mount.SetParent(rig.Body(glass.body),false);
                mount.localPosition=glass.center+glass.normal*.004f;
                mount.localRotation=Quaternion.LookRotation(-glass.normal,glass.up);
                // Every page is drawn 200 units wide, whatever the glass measures.
                mount.localScale=Vector3.one*(glass.width/.2f);
                return (new Panel(mount,typeface,ink),entry.page,new Vector2(100,100*glass.height/glass.width));
            });
        }

        internal void Tick()
        {
            if(Time.time<next) return;
            next=Time.time+.25f;
            bool live=game.Power.Live && game.systems.IsOn("Instruments");
            // The ship's axes are the scene's, so the eye needs no conversion.
            var eye=game.eyes.transform.position;
            bool near=!game.Exterior && Mathf.Abs(eye.x)<3 && eye.z is >4 and <17;
            if(!live ? dark : !near) return;
            dark=!live;
            if(live) typeface.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .,:/%-",64);
            foreach(var (panel,page,half) in screens)
            {
                if(live)
                    switch(page)
                    {
                        case "load": Load(panel,half); break;
                        case "stern": Stern(panel,half); break;
                        case "doors": Doors(panel,half); break;
                        case "power": Power(panel,half); break;
                        case "clock":
                            // Hours of the ship, from the same clock as the planets.
                            long minutes=(long)(BinarySystem.Time/60);
                            panel.Text(0,-13,$"{minutes/60%24:00}:{minutes%60:00}",38,White,true);
                            break;
                    }
                panel.Present();
            }
        }

        static void Title(Panel p,Vector2 half,string text)
        {
            p.Text(-half.x+10,half.y-20,text,13,Muted);
            p.Bar(-half.x+10,half.y-26,2*half.x-20,1,Rule);
        }

        static void Row(Panel p,Vector2 half,float y,string name,string value,Color color)
        {
            p.Text(-half.x+10,y,name,11,Muted,false,76);
            p.Text(0,y,value,12,color,false,half.x-8);
        }

        static void Gauge(Panel p,float x,float y,float width,float height,float share,Color color)
        {
            p.Bar(x,y,width,height,Rule);
            share=Mathf.Clamp01(share);
            if(share>0) p.Bar(x,y,width*share,height,color);
        }

        // Weight against what the lift engines hold up here, and the three stands.
        void Load(Panel p,Vector2 half)
        {
            Title(p,half,"LOAD");
            var mass=game.Mass;
            float gravity=Mathf.Max(.1f,Orbit.GravityAt(game.Altitude)), most=mass.Lift*mass.Kilograms/gravity, share=mass.Kilograms/most;
            var tint=share>1 ? Gold : share>.9f ? Gold : Teal;
            Row(p,half,half.y-44,"WEIGHT",$"{mass.Kilograms/1000:0.0} T",White);
            Row(p,half,half.y-60,"LIFTS HERE",$"{Mathf.Min(999,most/1000):0} T",share>1 ? Gold : White);
            Gauge(p,-half.x+10,half.y-72,2*half.x-20,6,share,tint);
            Row(p,half,half.y-94,"FREIGHT",$"{mass.CargoKg:0} KG",White);
            Row(p,half,half.y-110,"VEHICLES",$"{mass.TrikeKg:0} KG",White);
            var freight=game.Freight;
            for(int i=0;i<game.Hull.Bays;i++)
            {
                var job=freight?[i];
                bool full=job?.Stage==FreightStage.Secured;
                float x=-half.x+10+i*62;
                p.Bar(x,-half.y+20,56,22,full ? Teal*.35f : Rule);
                p.Text(x+28,-half.y+15.5f,$"{i+1}  {(full ? "FULL" : job==null ? "FREE" : "DUE")}",10,full ? White : Muted,true,52);
            }
        }

        void Stern(Panel p,Vector2 half)
        {
            Title(p,half,"STERN");
            var gate=game.ObservedRamp;
            string ramp=gate==null || gate.Safe ? "SHUT" : gate.Open ? "DOWN" : $"{100*gate.Progress:0}%";
            Row(p,half,half.y-52,"RAMP",ramp,gate?.Safe==false ? Gold : Teal);
            Row(p,half,half.y-76,"SLOPE",gate==null || gate.Safe ? "-" : $"{gate.SlopeDegrees:0}",White);
            Row(p,half,half.y-100,"HOLD KPA",$"{game.Atmosphere.Pressure(ShipAir.Room.Cargo):0}",White);
            var crane=game.Rack.Crane;
            Row(p,half,half.y-124,"CRANE",crane==null ? "-" : crane.Moving ? "MOVING" : crane.Name(crane.Stop).ToUpperInvariant(),White);
            for(int i=0;i<game.Vehicles.Count;i++)
            {
                var vehicle=game.Vehicles[i];
                Row(p,half,half.y-158-24*i,vehicle.Spec.Callsign.ToUpperInvariant(),vehicle.Inside ? "ABOARD" : vehicle.Here ? "OUTSIDE" : "LEFT",vehicle.Inside ? Teal : Gold);
            }
        }

        void Doors(Panel p,Vector2 half)
        {
            Title(p,half,"DOORS");
            void Leaf(int row,string name,bool shut) => Row(p,half,half.y-52-24*row,name,shut ? "SHUT" : "OPEN",shut ? Teal : Gold);
            Leaf(0,"CREW",game.HatchAperture==0);
            Leaf(1,"HOLD",game.Bay.CargoDoor?.Progress is null or 0);
            Leaf(2,"CELL",game.Bay.Door.Progress==0);
            Row(p,half,half.y-134,"LEGS",game.GearDown ? "DOWN" : "UP",White);
            Row(p,half,half.y-158,"LOCK KPA",$"{game.Atmosphere.Pressure(ShipAir.Room.Engineering):0}",White);
            Row(p,half,half.y-182,"OUT KPA",$"{game.AmbientPressure:0}",White);
            Row(p,half,half.y-216,"HULL",$"{game.damage.Integrity:0}%",game.damage.Integrity<100 ? Gold : Teal);
        }

        void Power(Panel p,Vector2 half)
        {
            Title(p,half,"POWER");
            var core=game.Power.Reactor;
            (string name,float share,string text,Color tint)[] bars={
                ("CORE",(core?.OutputKW??0)/Reactor.BoostKW,$"{core?.OutputKW??0:0} KW",Teal),
                ("BATTERY",game.PowerPercent/100,$"{game.PowerPercent:0}%",game.PowerPercent<20 ? Gold : Teal),
                ("DRIVE",game.EngineOn ? game.Output : 0,game.EngineOn ? $"{100*game.Output:0}%" : "OFF",Teal),
                ("HEAT",core?.Heat??0,$"{100*(core?.Heat??0):0}%",core?.Heat>.7f ? Gold : Teal) };
            for(int i=0;i<bars.Length;i++)
            {
                float y=half.y-42-22*i;
                p.Text(-half.x+10,y-4,bars[i].name,11,Muted,false,46);
                Gauge(p,-38,y,82,8,bars[i].share,bars[i].tint);
                p.Text(51,y-4,bars[i].text,11,White,false,44);
            }
        }

        public void Dispose() { foreach(var (panel,_,_) in screens) panel.Dispose(); }
    }
}
