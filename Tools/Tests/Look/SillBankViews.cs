using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("sill-bank")]
        static IEnumerator SillBank(Vector3 spot,Vector3 light)
        {
            yield return Frames(60);
            Helmet(false);
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            float deck=game.Local.Position.y;
            typeof(Expedition).GetMethod("RequestHatch",Instance).Invoke(game,new object[]{ true });
            for(int i=0;i<900 && game.HatchAperture!=1;i++) yield return Frames(1);
            yield return Frames(20);
            var lens=GameObject.Find("Sill lamp").GetComponent<MeshRenderer>();
            IEnumerator Views(string time)
            {
                // Reproduce FitFold's blocked result without depending on streamed soil.
                typeof(BoardingSteps).GetField("parked",Instance).SetValue(game.steps,true);
                game.steps.Settle(1,false,0,.97f);
                yield return Frames(5);
                Expect(game.HatchAperture==1 && game.steps.FlightState=="STEPS BLOCKED" &&
                    lens.sharedMaterial.GetColor("_EmissionColor").maxColorComponent>0,$"{time} aperture={game.HatchAperture} state={game.steps.FlightState} power={game.Power.Live} emission={lens.sharedMaterial.GetColor("_EmissionColor")}");
                foreach(int distance in new[]{10,3})
                {
                    var eye=new Vector3(1.74f,0,0)+new Vector3(1,0,.18f).normalized*distance;
                    var at=game.Rotation*eye;
                    double x=east+at.x,z=north+at.z;
                    eye.y=OceanWorld.Height(x,z)+1.62f-deck-at.y;
                    game.eyes.GetComponent<CameraResponse>().Snap();
                    yield return Still($"sill-{time}-{distance}m",eye,new Vector3(1.74f,.65f,0),Vector3.up,58);
                }
            }
            yield return Views("day");
            double noon=BinarySystem.Time, night=noon;
            while(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,deck,night).Direction.y>-.4f)
                if((night+=SolarSystem.Period/2000)>noon+SolarSystem.Period) throw new InvalidOperationException("No sunset");
            BinarySystem.Reset(night);
            yield return Frames(240);
            yield return Views("night");
        }
    }
}
