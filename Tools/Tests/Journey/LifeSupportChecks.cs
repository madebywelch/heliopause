using System;
using UnityEngine;

namespace Heliopause
{
    public static partial class JourneyPlayChecks
    {
        static void CheckOxygenGauge()
        {
            var gauge=new Instruments.OxygenGauge();
            const Outfit suit=Outfit.Field;
            float tank=(float)Outfits.Of(suit).Tank, charge=tank;
            gauge.Step(suit,charge,1,0);
            Expect(gauge.Seconds(charge)==tank,"full tank starts at the current breathing rate");

            // Standing, walking and running share the same regulator. Vary exposure independently.
            const float dt=1f/60;
            foreach(float load in new[]{0f,.75f,.25f,0f})
            {
                float rate=PilotEffects.AirRate(0,load), largest=0;
                for(int frame=0;frame<720;frame++)
                {
                    float before=gauge.Seconds(charge);
                    charge-=rate*dt;
                    gauge.Step(suit,charge,rate,dt);
                    largest=Mathf.Max(largest,Mathf.Abs(gauge.Seconds(charge)-before));
                }
                Expect(largest<3 && Mathf.Abs(gauge.Seconds(charge)-charge/rate)<1,
                    $"visor eases into load {load} and follows the countdown");
                float percent=100*charge/tank;
                float bar=100*Instruments.OxygenGauge.Width(percent);
                Expect(Mathf.Approximately(bar,percent) && Instruments.OxygenGauge.Reserve(percent)==$"{bar:0}%",
                    "oxygen bar and percent follow remaining charge through rate changes");
            }
            gauge.Step(suit,charge,4,dt);
            Expect(gauge.Seconds(charge)==charge/4 && gauge.Seconds(0)==0 &&
                Instruments.OxygenGauge.Reserve(.5f)=="<1%","caution and the final breath have no lag");
        }

        static void CheckPilotEffects()
        {
            foreach(var (rank,threshold,seconds,reach) in new[]{(0,.35f,600,2f),(1,.4f,660,2.25f),(2,.45f,720,2.5f),(3,.5f,780,2.7f),(4,.55f,840,2.9f)})
            {
                foreach(float felt in new[]{-53.75f,93.75f})
                {
                    var body=new Elements { Fortitude=rank };
                    body.Step(Outfit.Field,felt,289*threshold-1);
                    Expect(body.Vigour==1 && body.Haze>0,$"Fortitude {rank} keeps full pace at {felt} C despite haze");
                    body.Step(Outfit.Field,felt,2);
                    Expect(body.Vigour<1 && body.Body<1,$"Fortitude {rank} slows just past {threshold:P0}");
                    body.Step(Outfit.Field,felt,289*(1-threshold));
                    Expect(body.Body==1 && Mathf.Approximately(body.Vigour,.45f),"same fainting point and final pace");
                }
                float rate=PilotEffects.AirRate(rank,0);
                Expect(Mathf.Approximately((float)Outfits.Of(Outfit.Field).Tank/rate,seconds) &&
                    Mathf.Approximately(PilotEffects.AirRate(rank,.75f),rate+.75f),
                    $"Breathing {rank} gives {seconds} seconds and pays full extra demand");
                Expect(PilotEffects.CellReach(rank)==reach,$"Reach {rank} aims at cells and mounts up to {reach} m");
            }
        }

        // Run after the last write. Exhausting both bottles must leave Continue's cargo and air alone.
        static void CheckLifeSupport(Expedition game,JourneyRecord initial)
        {
            CheckPilotEffects();
            CheckOxygenGauge();
            game.damage.Service();
            game.RestoreJourney(initial,initial.Now);
            Orbiting(game);
            Doors(game,false,false);
            Call(game,"EnterAisle",Vector3.zero,false);
            var cabin=game.systems;
            foreach(var (name,kw) in new[]{("Landing",.56f),("Porch",.04f),("Ventilation",.12f)})
            {
                bool on=cabin.IsOn(name);
                if(on) cabin.Toggle(name);
                float off=cabin.LoadKW;
                cabin.Toggle(name);
                float draw=cabin.LoadKW-off;
                Expect(cabin.IsOn(name) && Mathf.Abs(draw-kw)<.0001f,$"{name} draws {draw:F3} kW when switched on");
                if(!on) cabin.Toggle(name);
            }

            // Air and heat, each by its own switch.
            void Switch(string name,bool on) { if(cabin.IsOn(name)!=on) cabin.Toggle(name); }
            var chill=new ShipAir.Temperatures { Cabin=-3,Engineering=-3,Cargo=-3,Wet=-3 };
            game.Atmosphere.Reset(101.3f,100);
            game.Atmosphere.FollowHeat(chill);
            Switch("Ventilation",false);
            Switch("Heater",false);
            float idle=cabin.LoadKW;
            Switch("Heater",true);
            game.LifeSupport(1);
            Expect(cabin.Heating && Mathf.Abs(cabin.LoadKW-idle-1.6f)<.0001f && game.Atmosphere.Celsius(ShipAir.Room.Cabin)>-2.9f,
                "the heater warms a cold cabin with the fan off and draws 1.6 kW");
            Switch("Ventilation",true);
            Switch("Heater",false);
            game.Atmosphere.FollowHeat(chill);
            game.LifeSupport(60);
            Expect(!cabin.Heating && game.Atmosphere.Celsius(ShipAir.Room.Cabin)<-2.5f,"the fan alone leaves the cabin cold");
            Switch("Heater",true);
            game.Atmosphere.WarmStart();
            game.LifeSupport(1);
            cabin.Apply();

            float lit=cabin.LoadKW;
            cabin.Toggle("Reading");
            Expect(!game.weather.readingLight.enabled && cabin.LoadKW<lit,"switching off the reading lamp cuts its draw");
            cabin.Toggle("Reading");
            Expect(game.weather.readingLight.enabled && cabin.LoadKW==lit,"the reading lamp comes back on");
            cabin.Toggle("Tap");
            cabin.Toggle("Aft hob");
            Expect(cabin.stream.activeSelf && cabin.hotplates[0].enabled && cabin.LoadKW>lit+1,
                "the galley tap and hob run under load");
            cabin.Toggle("Aft hob");
            var water=cabin.Water;
            cabin.RestoreWater(new WaterState { Fresh=WaterState.FreshCapacity-WaterState.GreyCapacity-WaterState.FlushLitres,
                Grey=WaterState.GreyCapacity,Black=WaterState.FlushLitres });
            Expect(!cabin.IsOn("Tap") && !cabin.stream.activeSelf && cabin.Water.Black==WaterState.FlushLitres,
                "a full grey tank closes the tap and preserves existing black water");
            cabin.Toggle("Tap");
            Expect(!cabin.IsOn("Tap") && cabin.Describe("Tap")=="Grey tank full","the blocked drain prevents reopening");
            cabin.RestoreWater(water);

            var hull=game.damage;
            game.Atmosphere.Reset(101.3f,100);
            Puncture(hull);
            game.LifeSupport(.1f);
            void UpdateAudio() => typeof(VesselAudio).GetMethod("LateUpdate",Hidden).Invoke(game.sounds,null);
            UpdateAudio();
            Expect(hull.Pressure<101.3f && hull.LeakGain>.1f && hull.vent.spatialBlend==1 &&
                Vector3.Distance(hull.vent.transform.position,hull.LeakPoint)<.01f &&
                Mathf.Abs(hull.vent.volume-hull.LeakGain*game.Settings.cabin)<.05f,
                $"the starboard leak sounds at the hole, {hull.Pressure:F2} kPa, gain {hull.LeakGain:F2}, volume {hull.vent.volume:F2}");
            for(int i=0;i<600 && !game.OnSuit;i++) game.LifeSupport(.1f);
            float bottle=game.SuitSeconds;
            Expect(game.OnSuit && bottle>598 && !game.Lost,"the suit takes over as the cabin vents");
            for(int i=0;i<600;i++) game.LifeSupport(.1f);
            UpdateAudio();
            Expect(game.OnSuit && Mathf.Abs(bottle-game.SuitSeconds-60)<.01f,
                $"a minute costs {bottle-game.SuitSeconds:F2} seconds of suit air");
            Expect(cabin.IsOn("Ventilation") && !hull.CanSeal && hull.Pressure is >5 and <7 &&
                hull.LeakGain>0 && hull.vent.volume>0,
                $"the fan keeps the open pane hissing at {hull.Pressure:F2} kPa, volume {hull.vent.volume:F3}");
            var pack=game.Pack;
            double total=pack.Reserve+game.SuitSeconds;
            int slot=Array.FindIndex(pack.Store.Slots,0,Inventory.BeltSize,s=>s.Item==Inventory.Tool.Cartridge);
            Require(slot>=0,"the spare is within reach");
            Expect(pack.CanDraw(game) && pack.Reserve==600,$"ready to use the spare, seat {game.Seat}, changing {game.ChangingSeat}, exterior {game.Exterior}, spare {pack.Reserve:F3}, hand free {pack.CanDraw(game)}");
            pack.Use(game,slot);
            Expect(game.SuitSeconds==600 && pack.Reserve is >0 and <600 && Math.Abs(pack.Reserve+600-total)<.001,
                $"topping up takes only the missing air from the spare, {total:F3} s becomes {game.SuitSeconds:F3} + {pack.Reserve:F3} s");
            cabin.Toggle("Ventilation");
            CheckSilentLeak(game,"with the fan off");
            cabin.Toggle("Ventilation");
            hull.Service();
            float low=game.SuitSeconds;
            game.LifeSupport(.1f);
            var voices=game.sounds.GetComponentsInChildren<AudioSource>();
            bool Audible(string name,bool loop) => Array.Exists(voices,v=>v.clip && v.clip.name==name && v.loop==loop && v.volume>0);
            Expect(game.OnSuit && game.SuitSeconds<low && Audible("Compressor",true),
                "the compressor starts after repair while the pilot still spends suit air");
            for(int i=0;i<600 && game.SuitSeconds<=low;i++) game.LifeSupport(.1f);
            Expect(!game.OnSuit && game.CabinOxygen>=80 && game.SuitSeconds>low && game.SuitSeconds<600,
                $"the suit starts refilling at {game.CabinOxygen:F1}% cabin oxygen");
            for(int i=0;i<600;i++) game.LifeSupport(.1f);
            Expect(game.CabinOxygen==100 && game.Air==100 && pack.Reserve==600 && !game.OnSuit &&
                !Audible("Compressor",true) && Audible("Sealed",false),"the valve seats and both bottles refill to capacity");
            CheckBlackout(game);
            Require(wrong.Count==0,"life support "+string.Join(", ",wrong));
        }

        static void CheckSilentLeak(Expedition game,string condition)
        {
            var hull=game.damage;
            for(int i=0;i<600;i++) game.LifeSupport(.1f);
            typeof(VesselAudio).GetMethod("LateUpdate",Hidden).Invoke(game.sounds,null);
            Expect(!game.systems.IsOn("Ventilation") && !hull.CanSeal && hull.Pressure<.01f &&
                hull.LeakGain==0 && hull.vent.volume==0,
                $"the open pane falls silent {condition} at {hull.Pressure:F2} kPa, volume {hull.vent.volume:F3}");
        }

        static void CheckBlackout(Expedition game)
        {
            var bay=game.Bay;
            var door=bay.Door;
            Set(game,"Seat",Expedition.Station.Helm);
            game.HelmAction("Engine");
            door.Toggle();
            door.Tick(1);
            Expect(door.Aperture==1 && game.EngineOn,"opening engineering leaves propulsion running");
            bay.Toggle();
            game.HelmAction("Engine");
            Expect(bay.Isolated && !game.EngineOn && game.SpeedCap==0 && game.systems.IsOn("Instruments"),
                "the isolator blocks ignition and leaves instruments live");
            bay.Tick(1);
            bay.Toggle();
            Expect(!bay.Isolated && !game.EngineOn && door.Open,"reset leaves the drive off and the door open");
            game.HelmAction("Engine");
            var power=game.Power;
            power.Reactor.TogglePower();
            Call(game,"Flight",null,Tick);
            Expect(game.EngineOn && power.Live && game.systems.IsOn("Ventilation"),"the battery alone runs the ship");
            // Leave the last millisecond to the flight loop so it has to detect the transition.
            power.Tick(power.HoursLeft*3600-.001,power.Draw,false,0,0);
            Expect(power.Live,"the battery has one last fraction of a second");
            Call(game,"Flight",null,Tick);
            Expect(!power.Live && !game.EngineOn && game.SpeedCap==0 && power.Draw==0 &&
                !game.systems.IsOn("Ventilation") && !game.weather.readingLight.enabled && game.VesselLights.LoadKW==0,"depletion cuts engines, lights and ventilation together");
            game.HelmAction("Engine");
            Expect(!game.EngineOn,"a flat battery blocks ignition");
            door.Toggle();
            door.Tick(1);
            Expect(!door.Open && door.Aperture==0,"the engineering door shuts without power");
            game.LifeSupport(1);
            Expect(game.CabinOxygen<100 && !game.OnSuit && game.SuitSeconds==600,"the sealed cabin spends its air first");
            int seconds=1;
            while(!game.OnSuit && seconds<610) { game.LifeSupport(1); seconds++; }
            Expect(game.OnSuit && seconds is >=600 and <=601 && game.SuitSeconds==599,
                $"after {seconds} seconds the pilot switches to the suit with {game.SuitSeconds:F1} seconds left");
            for(int i=0;i<598;i++) game.LifeSupport(1);
            Expect(!game.Fainting && game.SuitSeconds==1 && game.Pack.Reserve==600,"the last second still belongs to the suit");
            game.LifeSupport(1);
            Expect(!game.Fainting && game.SuitSeconds==600 && game.Pack.Reserve==0,"the spare opens at the last breath");
            for(int i=0;i<599;i++) game.LifeSupport(1);
            Expect(!game.Fainting && game.SuitSeconds==1,"the spare keeps the pilot awake for its full charge");
            game.LifeSupport(1);
            Expect(game.Fainting && !game.Lost && game.SuitSeconds==0 && !game.damage.Debris,"the pilot faints with the ship intact");
            for(int i=0;i<180 && game.Fainting;i++) Call(game,"Swoon",Tick);
            Expect(!game.Fainting && !game.Lost && !game.Outside && game.Seat==Expedition.Station.Walking &&
                game.Air>=50 && game.Pack.Reserve==0 && !game.damage.Debris,"the pilot wakes aboard with emergency air and no spare");
            game.SetPaused(true);
            Expect(game.Paused && !game.Lost,"the recovered pilot can pause");
            game.SetPaused(false);
            Expect(!game.Paused && !game.Lost,"the recovered pilot can resume");
            Puncture(game.damage);
            Expect(!power.Live && game.damage.Pressure>0,"the cabin still holds pressure without power");
            CheckSilentLeak(game,"without power");

            // No air in the ship and an empty rail. Rescue must not leave a
            // second cabin suit behind, even in the last pocket of a full pack.
            game.Closet.Clear();
            game.Stores.Clear();
            var bag=game.Pack.Store;
            foreach(var source in new[]{bag,game.Stores})
            {
                game.Wear(Outfit.Clothes);
                bag.Clear();
                int tools=source==bag?26:28; // A packed suit takes two places.
                for(int i=0;i<tools;i++) bag.Slots[i]=ItemStack.Of(Inventory.Tool.Monocular);
                int slot=source==bag?27:0;
                source.Slots[slot]=ItemStack.Of(Inventory.Tool.CabinSuit);
                source.Slots[slot].Charge=171.25;
                source.Revision++;
                game.Pack.Fit(game.Outfit);
                game.RefreshAir();
                Expect(game.Choking,"the pilot in clothes has no cabin air");
                game.Faint("No air");
                Call(game,"Swoon",2f);
                Expect(game.Outfit==Outfit.Cabin && game.SuitSeconds==171.25f && !game.Choking &&
                    source.Slots[slot].Empty && game.Closet.Empty && bag.Holds(Inventory.Tool.Monocular)==tools,
                    $"rescue takes one suit from {(source==bag?"pack":"ship stores")} with its air and keeps other gear");
            }
        }
    }
}
