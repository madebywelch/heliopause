using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // HELIOPAUSE_SHIP=Heron HELIOPAUSE_LOOK_VIEWS=heron-sea
        static IEnumerator HeronSea()
        {
            if(game.Hull!=ShipType.Heron) throw new InvalidOperationException("Select the Heron for heron-sea.");
            OceanWorld.World=0;
            if(game.EngineOn) game.HelmAction("Engine");
            var flight=game.Local;
            // Vesper's deep channel, away from the shelf that could stop a dive.
            void Ditch(ShipMass mass,int hz,bool inverted)
            {
                game.damage.Service();
                game.StopTurn(inverted ? Quaternion.Euler(0,0,180) : Quaternion.identity);
                flight.ManualEntry(0,1000/OceanWorld.Radius,32,Vector3.down*100);
                float dt=1f/hz;
                game.weather.Simulate(game,dt);
                float plunge=0,settled=-1,water=0,spray=0;
                for(int i=0;i<14*hz;i++)
                {
                    flight.Tick(game,Vector3.zero,dt,game.Rotation,mass);
                    // Measure the water above the actual bottom face, even on the roof.
                    var bottom=game.Rotation*new Vector3(0,inverted?4.80f:2.12f,9.35f);
                    water=flight.WaveHeight-OpenOcean.Draft-flight.Position.y-bottom.y;
                    plunge=Mathf.Max(plunge,water);
                    spray=Mathf.Max(spray,flight.WaterImpact);
                    if(game.Afloat && settled<0) settled=i*dt;
                }
                float expected=mass.Kilograms/(1000*3.5f*6.5f);
                string result=$"LOOK Heron sea {mass.Kilograms:F0} kg at {hz} Hz, inverted {inverted}, impact {flight.ContactSpeed:F1} m/s, dive {plunge:F2} m, afloat after {settled:F2} s, draft {water:F2} m of {expected:F2} m";
                if(game.Afloat && settled>0 && flight.ContactSpeed>90 && spray==1 && plunge>5 &&
                   Mathf.Abs(water-expected)<=.10f && game.damage.CanSeal && !game.Lost)
                    Debug.Log(result);
                else { failed=true; Debug.LogError(result); }
            }

            Ditch(game.Mass,30,true);
            Ditch(new ShipMass(game.Hull,WaterState.Full,0,15000),30,false);
            Ditch(game.Mass,60,false);
            yield return Frames(60);
            game.Feet.ShowHelmet(true);
            try { yield return Still("heron-sea",new(22,15,20),new(0,4,1),Vector3.up,37); }
            finally { game.Feet.ShowHelmet(game.Exterior); }
        }
    }
}
