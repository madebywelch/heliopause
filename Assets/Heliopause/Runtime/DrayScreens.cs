using System;
using UnityEngine;

namespace Heliopause
{
    // Local readouts outside the primary flight displays. Drawn four times
    // a second and only when somebody is near.
    internal sealed class DrayScreens : IDisposable
    {
        static readonly Color White=CabinLight.Porcelain, Muted=CabinLight.Rain, Teal=CabinLight.Sounding, Gold=CabinLight.Cabin, Rule=CabinLight.Rule;
        readonly Expedition game;
        readonly Font typeface;
        readonly Material ink;
        readonly (Panel panel,string page,Vector2 half)[] screens;
        float next;
        bool dark;

        internal DrayScreens(Expedition game,KestrelModel vessel,Font typeface,Material ink)
        {
            this.game=game;
            this.typeface=typeface;
            this.ink=ink;
            var rig=vessel.Rig;
            screens=Array.ConvertAll(vessel.Type.Boards,entry=>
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
                        case "frame": Frame(panel,half); break;
                        case "payload": Payload(panel,half); break;
                        case "jacks": Jacks(panel,half); break;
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

        // Weight against what the lift engines hold up here, and what stands in the hold.
        void Load(Panel p,Vector2 half)
        {
            Title(p,half,"LOAD");
            // Hours of the ship, from the same clock as the planets.
            long minutes=(long)(BinarySystem.Time/60);
            p.Text(half.x-52,half.y-20,$"{minutes/60%24:00}:{minutes%60:00}",15,White);
            var mass=game.Mass;
            float share=mass.LoadKg/mass.RatedKg;
            var tint=share>1 ? CabinLight.Flare : share>.9f ? Gold : Teal;
            Row(p,half,half.y-44,"WEIGHT",$"{mass.Kilograms/1000:0.0} T",White);
            Row(p,half,half.y-60,"LOAD",$"{mass.LoadKg/1000:0.0} / {mass.RatedKg/1000:0} T",share>1 ? CabinLight.Flare : White);
            Gauge(p,-half.x+10,half.y-72,2*half.x-20,6,Mathf.Min(1,share),tint);
            Row(p,half,half.y-94,"FREIGHT",$"{mass.CargoKg:0} KG",White);
            Row(p,half,half.y-110,"VEHICLES",$"{mass.TrikeKg:0} KG",White);
            var freight=game.Freight;
            int loose=0;
            for(int i=0;i<(freight?.Capacity??0);i++) if(game.Cargo.Loose(freight[i])) loose++;
            Row(p,half,half.y-126,loose>0 ? "CASES LOOSE" : "CASES ABOARD",$"{(loose>0 ? loose : freight?.SecuredCount??0)}",loose>0 ? Gold : White);
            float list=mass.List;
            Row(p,half,half.y-142,"BALANCE",Mathf.Abs(list)<.005f ? "EVEN" : $"{Mathf.Abs(list)*100:0} CM {(list<0 ? "PORT" : "STARBOARD")}",White);
        }

        void Stern(Panel p,Vector2 half)
        {
            Title(p,half,"STERN");
            var gate=game.ObservedRamp;
            float progress=gate?.Progress??game.ObserverShip.RampProgress;
            float slope=gate?.SlopeDegrees??game.ObserverShip.RampSlope;
            string ramp=progress==0 ? "SHUT" : progress==1 ? "DOWN" : $"{100*progress:0}%";
            Row(p,half,half.y-52,"RAMP",ramp,progress>0 ? Gold : Teal);
            Row(p,half,half.y-76,"SLOPE",progress==0 ? "-" : $"{slope:0}",White);
            Row(p,half,half.y-100,"HOLD KPA",$"{game.Atmosphere.Pressure(ShipAir.Room.Cargo):0}",White);
            // The crane load and local garage belong to the parked ship.
            if(game.Crew?.Visiting==true) return;
            var crane=game.Cargo.Crane;
            Row(p,half,half.y-124,"CRANE",crane==null ? "-" : crane.Moving ? "MOVING" : crane.Load>0 ? "LOADED" : "FREE",White);
            for(int i=0;i<game.Vehicles.Count;i++)
            {
                var vehicle=game.Vehicles[i];
                Row(p,half,half.y-158-24*i,vehicle.Spec.Callsign.ToUpperInvariant(),vehicle.Aboard ? "ABOARD" : vehicle.Here ? "OUTSIDE" : "LEFT",vehicle.Aboard ? Teal : Gold);
            }
        }

        void Doors(Panel p,Vector2 half)
        {
            Title(p,half,"DOORS");
            void Leaf(int row,string name,bool shut) => Row(p,half,half.y-52-24*row,name,shut ? "SHUT" : "OPEN",shut ? Teal : Gold);
            Leaf(0,"CREW",game.HatchAperture==0);
            Leaf(1,"HOLD",game.Crew?.Visiting==true ? game.ObserverShip.CargoDoorProgress==0 : game.Bay.CargoDoor?.Progress is null or 0);
            Leaf(2,"CELL",game.Bay.Door.Progress==0);
            Row(p,half,half.y-134,"LEGS",game.GearDown ? "DOWN" : "UP",White);
            Row(p,half,half.y-158,"LOCK KPA",$"{game.Atmosphere.Pressure(ShipAir.Room.Engineering):0}",White);
            Row(p,half,half.y-182,"OUT KPA",$"{game.AmbientPressure:0}",White);
            Row(p,half,half.y-216,"HULL",$"{game.damage.Integrity:0}%",game.damage.Integrity<100 ? Gold : Teal);
        }

        // The crane operator looks aft. Positive ship X is to their left.
        void Frame(Panel p,Vector2 half)
        {
            var rig=game.Model.Rig.Works;
            // The inboard armrest covers the low corner of the broad left screen.
            var inset=new Vector2(half.x-15,half.y);
            string state=rig.Working ? "MOVING" : rig["pins"]>.99f ? "PINNED" : rig["jaws"]<.01f ? "STOWED" : "RELEASED";
            Title(p,inset,"FRAME");
            p.Text(0,half.y-20,state,12,rig.Working ? Gold : Teal);
            Row(p,inset,half.y-42,"LINE",$"{rig["lines"]:0.00} M",White);
            Row(p,inset,half.y-59,"OFFSET",$"{-rig["trolley across"]:0.00} / {-rig["trolley along"]:0.00}",White);
            Row(p,inset,half.y-76,"ROTATION",$"{rig["slew"]:0} DEG",White);
        }

        void Payload(Panel p,Vector2 half)
        {
            var mass=game.Mass;
            Title(p,half,"MASS");
            Row(p,half,half.y-50,"GROSS",$"{mass.Kilograms/1000:0.00} T",White);
            Row(p,half,half.y-75,"STOCK",$"{mass.StoreKg:0} KG",White);
            Row(p,half,half.y-100,"WATER",$"{mass.WaterKg:0} KG",White);
            Row(p,half,half.y-125,"PAYLOAD",$"{mass.PayloadKg:0} KG",White);
            float share=mass.LoadKg/mass.RatedKg;
            Row(p,half,half.y-150,"LIMIT",$"{mass.RatedKg/1000:0} T",White);
            Gauge(p,-half.x+10,half.y-166,2*half.x-20,6,share,share>1 ? CabinLight.Flare : share>.9f ? Gold : Teal);
        }

        static readonly string[] arms={"FORE PORT","FORE STBD","AFT PORT","AFT STBD"};
        static readonly string[] strokes={"leg Fore port","leg Fore starboard","leg Aft port","leg Aft starboard"};

        void Jacks(Panel p,Vector2 half)
        {
            var rig=game.Model.Rig.Works;
            Title(p,half,"SUPPORTS");
            for(int i=0;i<strokes.Length;i++)
            {
                bool intact=game.damage.LegIntact(i);
                float fraction=rig[strokes[i]];
                string state=!intact ? "MISSING" : fraction<.01f ? "DOWN" : fraction>.99f ? "UP" : $"{100*(1-fraction):0}%";
                Row(p,half,half.y-49-21*i,arms[i],state,!intact ? CabinLight.Flare : game.Jacking ? Gold : Teal);
            }
            Row(p,half,half.y-140,"LADDER",game.steps.Stowed ? "UP" : game.steps.Deployment==1 ? "DOWN" : "MOVING",White);
            Row(p,half,half.y-161,"LOCK",$"{game.Atmosphere.Pressure(ShipAir.Room.Engineering):0} KPA",White);
        }

        public void Dispose()
        {
            foreach(var (panel,_,_) in screens)
            {
                panel.Dispose();
                if(!panel.Mount) continue;
                panel.Mount.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(panel.Mount.gameObject);
            }
        }
    }
}
