#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug=UnityEngine.Debug;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Whether the player needs the visor, and how it comes and goes.
    // HELIOPAUSE_LOOK_VIEWS=home-breathe checks it on all four planets, home-visor
    // takes a strip of it going up and one of somebody else's.
    public static partial class HomeViews
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        static void Glass(float shut,float haste)
        {
            typeof(Visor).GetProperty("Worn",Any).SetValue(game.Visor,shut);
            typeof(Visor).GetField("haste",Any).SetValue(game.Visor,Mathf.Min(.09f,haste));
        }

        static IEnumerator VisorStrip()
        {
            // Shut to open in half a second is nine pictures at 60 ms.
            float[] steps={1,.89f,.78f,.67f,.56f,.45f,.34f,.23f,0};
            place(new Vector3(15,0,-4),0);
            yield return frames(40);
            var light=-RenderSettings.sun.transform.forward;
            float sunward=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg;
            foreach(var (name,yaw,pitch,rain) in new[]{("open",sunward+70,2f,0f),("sun",sunward+12,-4f,0f),("wet",sunward+70,2f,.7f)})
            {
                face(yaw,pitch);
                yield return frames(30);
                typeof(Visor).GetProperty("Wetness",Any).SetValue(game.Visor,rain);
                Time.timeScale=0;
                for(int i=0;i<steps.Length;i++)
                {
                    float slope=6*steps[i]*(1-steps[i])/VisorHinge.Up*3.05f/150;
                    Glass(steps[i],slope);
                    yield return hold("home-visor-"+name+i);
                }
                // Down again takes an eighth of a second.
                if(name=="open")
                    for(int i=0;i<5;i++)
                    {
                        float shut=i/4f;
                        Glass(shut,6*shut*(1-shut)/VisorHinge.Down*3.05f/150);
                        yield return hold("home-visor-down"+i);
                    }
                Time.timeScale=1;
                yield return frames(3);
            }
            var spot=game.transform.position+game.transform.right*2.4f;
            var crew=new CrewSuit(game,1);
            var facing=Quaternion.Euler(0,sunward+38,0);
            float[] others={1,.7f,.5f,.3f,0};
            for(int i=0;i<others.Length;i++)
            {
                for(int n=0;n<8;n++) { crew.Show(spot,facing,0,Vector3.zero,false,false,1/30f,outside:true,shut:others[i]); yield return frames(1); }
                var head=spot+Vector3.up*1.57f;
                yield return shot("home-visor-front"+i,head+facing*new Vector3(-.30f,.04f,1.02f),head-Vector3.up*.02f,30);
                yield return shot("home-visor-side"+i,head+facing*new Vector3(1.0f,.05f,.30f),head-Vector3.up*.02f,30);
            }
            crew.Dispose();
        }

        // Which planets, how high, and never back and forth.
        static void Limits()
        {
            var sky=new Squall();
            foreach(var (world,name,good) in new[]{(0,"Vesper",true),(1,"Ochre",false),(2,"Lumen",true),(3,"Rime",false)})
            {
                var gas=WorldAtmosphere.Sample(world,0,0);
                var air=new OutsideAir();
                air.Read(world,0,sky,false,false);
                Require(air.Good==good,F($"{name} at sea level has {gas.OxygenKPa:F1} kPa of oxygen in {gas.PressureKPa:F0} kPa, breathable {air.Good}"));
                air.Read(world,3000,sky,false,true);
                Require(air.Good==(world==0) && (air.Fresh>0)==air.Good,name+" at 3,000 m");
                if(!good) continue;
                // A path that climbs and falls by 80 m on its way over a pass.
                float shut=0, open=0;
                int turns=0;
                air.Read(world,0,sky,false,true);
                for(int i=0;i<=6000;i++)
                {
                    float h=(world==0?5200:2200)*Mathf.Sin(Mathf.PI*i/6000)+40*Mathf.Sin(i*.13f);
                    bool before=air.Good;
                    air.Read(world,h,sky,false,before);
                    if(air.Good==before) continue;
                    turns++;
                    if(before) shut=h; else open=h;
                }
                Require(turns==2 && shut>open+150,F($"over a pass on {name} the visor shuts once at {shut:F0} m and opens once at {open:F0} m"));
                air.Read(world,0,sky,true,true);
                Require(!air.Good && air.Oxygen==0 && air.Fresh==0,"there is no air under water");
            }
            OchreStorms.Reading Storm(float hurricane,float tornado,float acid) => new(hurricane,tornado,0,0,acid,default,default,0,0);
            Require(!OutsideAir.Foul(Storm(0,0,0)) && OutsideAir.Foul(Storm(0,0,.3f)) && OutsideAir.Foul(Storm(0,.5f,0)) && OutsideAir.Foul(Storm(.6f,0,0)),
                "acid rain and blowing grit shut the visor whatever the air holds");
            Require(OutsideAir.Breathable(100,29,true)==false && OutsideAir.Breathable(49.9f,100,true)==false && OutsideAir.Breathable(51,100,true) && !OutsideAir.Breathable(51,100,false),
                "it takes pressure as well as oxygen, and a little more to open than to stay open");
        }

        static void Hinge()
        {
            const float dt=1/60f;
            var glass=new VisorHinge();
            Require(!glass.Step(dt,true) && glass.Shut==1,"a flight that begins on the suit begins with the visor shut");
            int turns=0;
            for(int i=0;i<600;i++) if(glass.Step(dt,i/30%2==0)) turns++;
            Require(turns==0 && glass.Shut==1,"good air for half a second at a time moves nothing");
            glass.Step(dt,true);
            float open=0;
            while(glass.Shut>0 && open<5) { if(glass.Step(dt,false)) turns++; open+=dt; }
            Require(turns==1 && Mathf.Abs(open-VisorHinge.Wait-VisorHinge.Up)<.05f,F($"it is up {open:F2} s after the air is good"));
            float shut=0;
            while(glass.Shut<1 && shut<5) { if(glass.Step(dt,true)) turns++; shut+=dt; }
            Require(turns==2 && shut<.16f,F($"and shut {1000*shut:F0} ms after it is not"));
        }

        static float Worn => game.Visor.Worn;
        static readonly FieldInfo Metres=typeof(ProximityFlight).GetField("altitudeMetres",Any);
        static void Climb(float metres) => Metres.SetValue(game.Local,Convert.ChangeType(metres,Metres.FieldType));

        static IEnumerator Board(Vector3 feet)
        {
            Stand(feet);
            yield return frames(2);
        }

        static IEnumerator Land(int world)
        {
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            OceanWorld.World=world;
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear weather unavailable");
            Stand(new Vector3(0,.05f,-2));
            game.Atmosphere.Reset(101.3f,100);
            yield return frames(60);
        }

        static IEnumerator Breathing()
        {
            Limits();
            Hinge();
            var spare=typeof(Expedition).GetField("suitSeconds",Any);
            var slide=typeof(Expedition).GetMethod("RequestHatch",Any);
            foreach(var (world,name,good) in new[]{(1,"Ochre",false),(2,"Lumen",true),(3,"Rime",false),(0,"Vesper",true)})
            {
                yield return Land(world);
                Require(!game.Outside && !game.OnSuit && !game.OpenAir && Worn==0,name+": aboard the sealed ship the visor is off");
                slide.Invoke(game,new object[]{true});
                float after=0;
                for(int i=0;i<90 && game.HatchAperture<1;i++) yield return frames(1);
                yield return frames(45);
                float air=game.Atmosphere.Oxygen(ShipAir.Room.Cabin);
                Require(game.HatchAperture>0 && game.OnSuit==!good && Worn==(good?0:1) && game.OpenAir==good && (good?air>=OutsideAir.Least:air<1),
                    F($"{name}: with the hatch open the visor is {(good?"still off":"shut")}, cabin air {air:F0} percent"));
                place(new Vector3(game.steps.RampTip.x+4,0,-4),0);
                yield return frames(8);
                Require(game.Outside && game.OnSuit==!good && Worn==(good?0:1),F($"{name}: outside at {game.Altitude:F0} m the visor is {(good?"off":"shut")}, {game.OpenOxygen:F1} kPa of oxygen"));
                spare.SetValue(game,300d);
                yield return frames(300);
                after=game.SuitSeconds;
                Require(good?after is >318 and <322:after is <291 and >285,F($"{name}: ten seconds take the bottle from 300 to {after:F0} s"));
                spare.SetValue(game,600d);
                slide.Invoke(game,new object[]{false});
                Stand(new Vector3(0,.05f,-2));
                for(int i=0;i<900 && (game.HatchAperture>0 || Worn>0);i++) yield return frames(1);
                Require(!game.OnSuit && Worn==0 && game.CabinOxygen>=OutsideAir.Ample,name+": back aboard behind a closed hatch it is off again");
            }

            // On from here on Vesper: ship, home, mountain and sea.
            yield return Settle(20);
            Clear();
            Ledger.Provision(0,50000);
            var anchor=Find(2,2,1.3f,0,0);
            HomeSite site=null;
            Room(ref site,anchor,0,1,0,1,new Dictionary<ushort,HomeKind>{ [K(1,0,0,2)]=HomeKind.Door });
            place(World(site,new Vector3(3,0,-4)),0);
            yield return Settle(60);
            Require(site.Air.Rooms.Count==1 && Worn==0,"the visor stays off on the way to the home");
            int moved=0;
            IEnumerator Watch(int n) { for(int i=0;i<n;i++) { yield return frames(1); if(game.Visor.Moving) moved++; } }
            Stand(World(site,new Vector3(1.5f,.05f,1.5f)));
            yield return Watch(60);
            float inside=game.CabinOxygen;
            Require(game.Home.Indoors && !game.OnSuit && moved==0 && Mathf.Abs(inside-game.HullAir.Fresh)<3,F($"a room closed on Vesper holds Vesper's own air, {inside:F0} percent, and the visor stays off"));
            // The same room with gas that nobody can breathe, then with its own.
            site.Air.Set(site.Rooms[0].Id,94,0);
            yield return frames(8);
            Require(game.OnSuit && Worn==1,"spent air in a closed room shuts it at once");
            site.Air.Set(site.Rooms[0].Id,101.3,100);
            yield return frames(10);
            Require(!game.OnSuit && Worn==1,"good air does not open it in the same moment");
            yield return frames(40);
            Require(Worn==0,"but soon after");
            // Up a mountain: the ground of the ship and the home rises with it.
            Clear();
            place(new Vector3(game.steps.RampTip.x+4,0,-4),0);
            yield return frames(60);
            float ground=game.Local.Position.y;
            foreach(var (height,open) in new[]{(300f,true),(3000f,true),(4000f,true),(4800f,false),(4400f,false),(3700f,true),(4000f,true)})
            {
                Climb(height);
                game.enabled=false;
                for(int i=0;i<100;i++)
                {
                    game.weather.Simulate(game,1/30f);
                    game.LifeSupport(1/30f);
                    game.Visor.Tick(game,1/30f);
                }
                Require(game.OnSuit==!open && Worn==(open?0:1),F($"at {height:F0} m on Vesper the visor is {(open?"off":"shut")}, {game.OpenOxygen:F1} kPa of oxygen"));
            }
            Climb(ground);
            // The sea. The head goes under, not only the boots.
            game.Local.ManualEntry(0,DryChecks.SeaStation(),2,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            foreach(var (depth,dry) in new[]{(.9f,true),(1.6f,false),(3f,false)})
            {
                game.transform.position=new Vector3(30,-game.Local.Position.y-OpenOcean.Draft-depth,0);
                for(int i=0;i<60;i++) { game.weather.Simulate(game,1/30f); game.LifeSupport(1/30f); game.Visor.Tick(game,1/30f); }
                Require(game.Outside && game.OnSuit==!dry && Worn==(dry?0:1),F($"{depth:F1} m of water over the boots, visor {(dry?"off":"shut")}"));
            }
            game.enabled=true;
            yield return Land(0);

            // A flight kept with the hatch open on Vesper comes back as it was.
            slide.Invoke(game,new object[]{true});
            yield return frames(90);
            var kept=game.Atmosphere.Capture();
            Require(kept.Valid && kept.CabinOxygen>=OutsideAir.Least,F($"the open cabin can be saved with {kept.CabinOxygen:F0} percent"));
            game.Atmosphere.Reset(101.3f,100);
            game.RestoreAir(kept);
            Require(!game.OnSuit && Mathf.Abs(game.CabinOxygen-kept.CabinOxygen)<.1f,"and loads without reaching for the suit");
            slide.Invoke(game,new object[]{false});
            yield return frames(120);

            // Quiet with the visor off. A few breaths after a hard run.
            var voice=game.sounds.Suit;
            var effort=typeof(Respiration).GetProperty("Effort",Any);
            void Work(float hard) { object lungs=game.Visor.Lungs; effort.SetValue(lungs,hard); game.Visor.Lungs=(Respiration)lungs; }
            foreach(var (hard,name) in new[]{(0f,"at rest"),(.4f,"walking"),(1f,"after a sprint")})
            {
                float breath=0, hiss=0;
                for(int i=0;i<200;i++)
                {
                    Work(hard);
                    yield return frames(1);
                    if(i>30) (breath,hiss)=(Mathf.Max(breath,voice.Breath),Mathf.Max(hiss,voice.Regulator));
                }
                Require(hiss==0 && (hard<1?breath<.001f:breath is >.01f and <.12f),F($"{name} with the visor off the breath peaks at {breath:F3} and nothing hisses"));
            }
            Work(1);
            int taken=0;
            float last=0;
            AudioClip heard=null;
            for(float t=0;t<45;t+=1/30f)
            {
                yield return frames(1);
                if(voice.Breath<.004f) continue;
                last=t;
                if(voice.Current!=heard) { heard=voice.Current; taken++; }
            }
            Require(taken is >=2 and <=16 && last<20,F($"{taken} takes in and out are heard after the sprint, the last at {last:F0} s"));
            Work(0);
        }
    }
}
#endif
