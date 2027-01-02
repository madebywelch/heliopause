using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator HomesPart()
        {
            yield return World();
            if(HostHull.Plan!=GuestHull.Plan) yield return MixedPlans();
            yield return Reconnect();
            yield return ReplayedWorld();
            yield return Sync("complete");
        }

        void PacketChecks()
        {
            stage="replication packet checks";
            // In a window the title stands at the captain's saved port on Ochre.
            // The packets below come from Vesper, whose size and calendar differ.
            int world=OceanWorld.World;
            try
            {
                OceanWorld.World=0;
                NetChecks.Run(Verify);
                CheckPlantPackets();
                WildlifeChecks();
                MortalityChecks();
                CheckMarinePackets();
                CheckGear();
                CheckPlacePackets();
                CheckTransport();
                CheckDamageWire();
                TracksChecks();
                TouchChecks();
                HoseChecks();
                ClockChecks();
                TrikePackets();
                RoverPackets();
                StrapRecords();
            }
            finally { OceanWorld.World=world; }
            CheckCells();
            CheckCellAuthority(game);
        }

        IEnumerator World()
        {
            yield return Strangers();
            yield return SharedWeather();
            yield return SharedTerrain();
            yield return SharedOre();
            yield return WildlifePair();
            yield return CheckPlants();
            yield return CheckTread();
            yield return CheckSeparateHolds();
            yield return CheckRovers();
            yield return SharedHome();
        }

        IEnumerator SharedWeather()
        {
            var weather=game.weather;
            var panel=weather.DebugPanel;
            Verify(crew.Active && panel.Available(game)==IsHost && !game.CanTestShip,
                "only the host controls weather and neither pilot can start a test flight");
            if(IsHost)
                Verify(panel.Set(game,WeatherPreset.Rain),"host starts a shared rain cell");
            else
            {
                Verify(!panel.Set(game,WeatherPreset.Clear) && !panel.Set(game,WeatherPreset.Live),
                    "guest cannot displace or clear the host's front");
                weather.Airflow.Seek(weather.Airflow.Seconds+90,0,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            }
            yield return Wait("both vessels sample the host rain cell and clock",()=>
                panel.Selected==WeatherPreset.Rain && weather.Airflow.Rain>0 &&
                Math.Abs(weather.Airflow.Seconds-crew.WeatherTime)<.15);
            var front=crew.SharedWeather;
            var source=Find(host).Frame;
            Verify(front.Valid(crew.WeatherTime-game.EcologyTime,crew.WeatherTime) && front.World==source.World &&
                Math.Abs(front.East-source.Latitude*OceanWorld.Radius)<5 &&
                Math.Abs(front.North-source.Longitude*OceanWorld.Radius)<5,"rain centred on host berth");
            double orbital=BinarySystem.Time, age=game.EcologyTime;
            Verify(age==orbital && age>=0,"planets, growth and herds read one session clock");
            Verify(!front.Valid(front.Start+3,1e10) && !front.Valid(0,front.Start-1),
                "reject a storm that predates the session or has not started");
            var private30=new Orbit();
            private30.Advance(30*60);
            Verify(private30.Epoch>1700 && BinarySystem.Time==orbital && game.EcologyTime==age,
                "a pilot's own 30x orbit never moves the shared clock");
            yield return Sync("shared-rain");
            if(IsHost) Verify(panel.Set(game,WeatherPreset.Live),"host restores procedural weather");
            yield return Wait("shared rain cell cleared",()=>panel.Selected==WeatherPreset.Live);
            yield return Sync("live-weather");
        }

        IEnumerator ReplayedWorld()
        {
            yield return ReplayedTerrain();
            yield return ReplayedPlants();
            yield return ReplayedTread();
            yield return ReplayedHomes();
        }
    }
}
