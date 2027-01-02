using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The lit treads as one comes home on foot at night. Needs HELIOPAUSE_SHIP=Swift.
        [LookView("tread-lamp")]
        static IEnumerator TreadLampView(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            yield return Frames(60);
            Helmet(false);
            BinarySystem.Reset(BinarySystem.Time+SolarSystem.Period*.35);
            yield return Frames(90);
            typeof(Expedition).GetMethod("RequestHatch",Instance).Invoke(game,new object[]{ true });
            for(int i=0;i<900 && game.HatchAperture!=1;i++) yield return Frames(1);
            var lens=GameObject.Find("Step lower lamp").GetComponent<MeshRenderer>();
            bool Lit() => Array.Find(lens.sharedMaterials,m=>m.name=="Tread lamp").GetColor("_EmissionColor").maxColorComponent>0;
            if(!game.systems.IsOn("Porch")) game.systems.Toggle("Porch");
            yield return Frames(5);
            Expect(game.HatchAperture==1 && game.steps.Ready && Lit(),"with the treads down and the porch light on they are lit");
            yield return Still("tread-lamp-home",new Vector3(8.6f,.7f,9.6f),new Vector3(1.9f,.15f,0),22);
            yield return Still("tread-lamp-near",new Vector3(4.2f,.7f,1.7f),new Vector3(2.1f,-.35f,0),50);
            yield return Still("tread-lamp-edge",new Vector3(3.3f,-.1f,.9f),new Vector3(2.35f,-.5f,.15f),40);
            yield return Still("tread-lamp-far",new Vector3(20,.7f,22),new Vector3(1.9f,.3f,0),30);
            game.systems.Toggle("Porch");
            yield return Frames(5);
            Expect(!Lit(),"the porch switch puts them out");
            game.systems.Toggle("Porch");
            // The state a bank at the sill leaves behind, see FitFold.
            typeof(BoardingSteps).GetField("parked",Instance).SetValue(game.steps,true);
            game.steps.Settle(1,false,0,.97f);
            yield return Frames(5);
            Expect(game.systems.IsOn("Porch") && !Lit(),"folded they are dark");
        }
    }
}
