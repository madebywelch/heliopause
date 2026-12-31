#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // HELIOPAUSE_FREIGHT_TEST=clumsy bash Tools/Tests/Freight/freight-tests.sh
    // HELIOPAUSE_SHIP=Swift HELIOPAUSE_FLIGHT=boost selects a single approach.
    // HELIOPAUSE_SHIP=Swift HELIOPAUSE_FLIGHT=ridge flies the 60 cruise approaches.
    // HELIOPAUSE_FLIGHT=landings checks just the twenty ordinary arrivals per hull.
    public static partial class HelmChecks
    {
        static void LayPad(double x,double z,float level)
        {
            var site=new HomeSite { Id=1,Owner=game.FreightPeer,Revision=1,
                Anchor=new HomeAnchor { World=0,East=x,North=z,Level=level } };
            ushort id=0;
            for(int i=-2;i<=2;i++)
            for(int j=-2;j<=2;j++)
            {
                var tile=new HomeFitting { Id=++id,Kind=HomeKind.Pad,Mount=HomeMount.Ground };
                tile.Set(new Vector3(i*6,0,j*6),0);
                site.Fittings.Add(id,tile);
                site.Pads.Add(id,new PadWork { Lift=500,Laid=ushort.MaxValue });
            }
            game.Home.Ledger.Adopt(site,game.Home);
        }

        static IEnumerator Clumsy()
        {
            var site=LandingSite.Current;
            if((uint)typeof(Expedition).GetField("siteSeed",Hidden).GetValue(game)!=987735)
                throw new InvalidOperationException("Expected the first journey at seed 987735");
            var selected=Environment.GetEnvironmentVariable("HELIOPAUSE_FLIGHT");
            bool storm=Environment.GetEnvironmentVariable("HELIOPAUSE_STORM")=="1";
            bool ridge=selected=="ridge",landings=selected=="landings";
            string mode="";
            bool Want(string name) => string.IsNullOrEmpty(selected) || selected==name ||
                landings && (name.StartsWith("pad") || name.StartsWith("slope") || name.StartsWith("open") || name.StartsWith("water"));
            // Also compile on the baseline, before the autopilot exists.
            var braking=Array.Find(typeof(Expedition).GetProperties(Hidden),p=>p.Name=="SafeBraking");
            var safe=Environment.GetEnvironmentVariable("HELIOPAUSE_SAFE");
            if(safe!=null)
            {
                if(braking==null || safe!="0" && safe!="1")
                    throw new ArgumentException("HELIOPAUSE_SAFE needs the autopilot build and 0 or 1");
                Put(game.Settings,"safeAutopilot",safe=="1");
            }
            game.enabled=false;
            var forest=game.weather.GetComponent<FloraField>();
            int flown=0,crashes=0,interventions=0;
            void Scenery()
            {
                game.weather.Simulate(game,Dt);
                forest.Refresh(true);
                game.Home.Tick(Dt);
                Physics.SyncTransforms();
            }

            void FlyIn(string name,double x,double z,float y,Quaternion pose,Vector3 v,params Key[] held)
            {
                if(!ridge && !Want(name)) return;
                bool walking=mode is "walking" or "walking-map";
                bool chart=mode is "map" or "walking-map";
                GroundLog.Reset();
                BinarySystem.Reset();
                var f=new ProximityFlight();
                Put(game,"Local",f);
                UnityEngine.Object.Destroy(game.Warning.Voice);
                Put(game,"Warning",new TerrainWarning(game));
                Reset(pose,x,z,y,v);
                if(name=="launch") f.Park(site);
                if(name=="off") game.HelmAction("Engine");
                game.weather.Airflow.StartAt(storm,game.Latitude,game.SurfaceAngle);
                for(int i=0;i<4;i++) Scenery();
                if(ridge)
                {
                    Put(game,"FlightInput",Vector3.forward);
                    game.HelmAction("Cruise");
                    if(walking)
                    {
                        typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{Expedition.Station.Walking});
                        // Fixed flight steps skip the camera animation that unlocks the chart.
                        Put(game,"standing",0f);
                    }
                    if(chart) game.Map.Show(game);
                    Check(game.Cruising && game.Map.Open==chart,"cruise and chart set for "+name);
                }
                Press(held);
                bool boosted=false;
                int pull=-1,hit=-1;
                float speed=0;
                string what="air";
                bool armed=name!="launch",crash=false,tookOver=false;
                // The approach lasts at most 15 seconds. Release on first touch
                // and include the next second of damage in the same arrival.
                for(int step=1;step<=(hit<0?900:hit+60);step++)
                {
                    if(name=="launch" && step==61) Press(Key.W);
                    if(name=="release" && step==31) Press();
                    flight(chart?null:game.Hands,Dt);
                    boosted|=game.Boosting;
                    tookOver|=braking?.GetValue(game) is true;
                    Scenery();
                    game.Warning.Tick(Dt);
                    if(ridge && (f.Contacts.Count>0 || f.HardLanding || game.Lost ||
                        tookOver && !game.SafeBraking && game.PilotSpeed<.4f)) break;
                    if(!armed)
                    {
                        armed=f.Active && !f.Lifting && !f.Sprung;
                        continue;
                    }
                    if(hit<0 && (f.Contacts.Count>0 || f.Sprung || f.Waterborne || f.HullRest || f.HardLanding))
                    {
                        hit=step;
                        if(f.Contacts.Count>0)
                        {
                            var touches=f.Contacts.Latest();
                            var first=touches[touches.Length-1];
                            speed=first.Speed;
                            what=first.What.Replace(' ','_');
                        }
                        else
                        {
                            speed=f.ContactSpeed;
                            what=f.Waterborne?"Water":"Ground";
                        }
                        Press();
                    }
                    if(hit<0 && pull<0 && game.Warning.Urgent) pull=step;
                    crash|=f.HardLanding || game.damage.Integrity<100 || game.damage.LegsIntact<4;
                }
                if(ridge)
                {
                    bool stopped=boosted==(mode=="boost") && tookOver && !game.Cruising && game.Holding && game.PilotSpeed<.4f &&
                        f.Contacts.Count==0 && !f.HardLanding && !crash && !game.Lost && f.Clearance>0;
                    Check(stopped,$"{name} boost={boosted} brake={tookOver} speed={game.PilotSpeed:F1} gap={f.Clearance:F1} touches={f.Contacts.Count}");
                    if(chart) game.Map.Close();
                    if(walking) SeatPilot();
                    flown++;
                    return;
                }
                if(!armed) throw new InvalidOperationException("Did not lift off");
                flown++;
                if(crash) crashes++;
                if(tookOver) interventions++;
                // HELM row: hull, flight, crash, first closing m/s, integrity,
                // legs, PULL UP lead seconds, object, contact tick, takeover.
                string lead=pull>=0 && hit>=0 ? ((hit-pull)*Dt).ToString("F2",System.Globalization.CultureInfo.InvariantCulture) : "-";
                Debug.Log(FormattableString.Invariant($"HELM row {game.Hull.Name} {name} {(crash?1:0)} {speed:F2} {game.damage.Integrity:F1} {game.damage.LegsIntact} {lead} {what} {hit} {(tookOver?1:0)}"));
            }

            if(ridge)
            {
                Put(game,"GearDown",false);
                game.damage.skin.GetComponent<LandingGear>().Restore(false);
                // Three seconds back along clear approaches to the recorded
                // face. Gear stowed to isolate terrain from air load damage.
                foreach(int bearing in new[]{30,75,135})
                foreach(int speed in new[]{200,500,811,900})
                foreach(string controls in new[]{"helm","boost","map","walking","walking-map"})
                {
                    mode=controls;
                    var pose=Quaternion.Euler(0,bearing,0);
                    var direction=pose*Vector3.forward;
                    FlyIn($"ridge-{bearing}-{speed}-{mode}",28692.56-speed*3*direction.x,72197.38-speed*3*direction.z,
                        933,pose,direction*speed,mode=="boost"?new[]{Key.LeftShift}:Array.Empty<Key>());
                }
                Check(flown==60,"60 cruise approaches");
                yield break;
            }

            double east=site.East,north=site.North;
            float deck=site.Deck,sole=LandingGear.Feet[0].y;
            var level=Quaternion.identity;
            var still=Vector3.zero;
            var down=Vector3.down;
            Debug.Log($"HELM start {east},{north} {deck} {site.Normal:F4}");
            FlyIn("launch",east,north,deck,site.Pose,still,Key.Space,Key.W);
            // Aim across the clearing at the trunk east of the first berth.
            // Which stems have streamed in at boarding varies with the hull.
            var target=new Vector3(46.27f,0,10.32f).normalized;
            FlyIn("trees",east,north,deck+1,Quaternion.LookRotation(target),target*16,Key.W);
            void Land(string surface,double x,double z,float rest,Quaternion pose)
            {
                for(int i=1;i<=5;i++)
                    FlyIn(surface+i,x,z,rest+2+i*.25f,pose,down*(.9f+.32f*i));
            }
            Land("open",east,north,deck,level);
            FlyIn("release",east,north,deck+90,level,down*25,Key.C);
            FlyIn("boost",east,north,deck+140,level,still,Key.C,Key.LeftShift);
            FlyIn("off",east,north,deck+65,level,still);
            FlyIn("dive",east,north,deck+3500,Quaternion.Euler(90,0,0),down*3900,Key.W);
            // Surveyed on Vesper. The east face rises 86 m in 140 m,
            // the bank slopes 3.4%, and the water is 40 m deep.
            FlyIn("side",-14240,1560,OceanWorld.Height(-14240,1560)+40,level,Vector3.right*32,Key.D);
            var bank=Quaternion.FromToRotation(Vector3.up,new Vector3(.0127f,.9994f,.0311f));
            Land("slope",-17160,1640,OceanWorld.Height(-17160,1640)-sole,bank);
            Land("water",-13320,6920,0,level);
            FlyIn("splash",-13320,6920,100,level,down*16,Key.C);
            if(landings || Want("fast") || selected.StartsWith("pad",StringComparison.Ordinal))
            {
                float floor=OceanWorld.Height(east,north);
                LayPad(east,north,floor);
                Land("pad",east,north,floor+.5f-sole,level);
                FlyIn("fast",east,north,floor+.5f-sole+35,level,down*15,Key.C);
            }
            if(landings) Check(flown==20 && crashes==0 && interventions==0,$"{game.Hull.Name} ordinary landings {flown}, crashes {crashes}, interventions {interventions}");
            else Check(flown==(string.IsNullOrEmpty(selected)?29:1),$"{game.Hull.Name} crashed {crashes}/{flown}, autopilot intervened {interventions}");
            yield break;
        }
    }
}
#endif
