using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Swift's open door from outside, first with her treads down and then with no room
        // for them. Needs HELIOPAUSE_SHIP=Swift.
        [LookView("sill-lamp")]
        static IEnumerator SillLampView(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            yield return Frames(60);
            Helmet(false);
            typeof(Expedition).GetMethod("RequestHatch",Instance).Invoke(game,new object[]{ true });
            for(int i=0;i<900 && game.HatchAperture!=1;i++) yield return Frames(1);
            var lens=GameObject.Find("Sill lamp").GetComponent<MeshRenderer>();
            bool Lit() => lens.sharedMaterial.GetColor("_EmissionColor").maxColorComponent>0;
            IEnumerator Shots(string label)
            {
                yield return Still("sill-"+label+"-near",new Vector3(3.5f,1.1f,.9f),new Vector3(1.75f,.3f,0),60);
                yield return Still("sill-"+label+"-far",new Vector3(5.2f,1.4f,1.8f),new Vector3(1.75f,.5f,0),50);
            }
            yield return Frames(5);
            Expect(game.HatchAperture==1 && game.steps.Ready && !Lit(),"with the treads down the sill is dark");
            yield return Shots("steps");
            // The state a bank at the sill leaves behind, see FitFold.
            typeof(BoardingSteps).GetField("parked",Instance).SetValue(game.steps,true);
            game.steps.Settle(1,false,0,.97f);
            yield return Frames(5);
            Expect(game.HatchAperture==1 && game.steps.FlightState=="STEPS BLOCKED" && Lit(),"without them it is lit");
            yield return Shots("blocked");
            typeof(Expedition).GetMethod("RequestHatch",Instance).Invoke(game,new object[]{ false });
            for(int i=0;i<900 && game.HatchAperture!=0;i++) yield return Frames(1);
            yield return Frames(5);
            Expect(game.HatchAperture==0 && !Lit(),"behind a shut door it is dark");
        }
    }
}
