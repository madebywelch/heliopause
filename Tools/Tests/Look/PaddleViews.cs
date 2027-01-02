using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Swift's metal paddles where a player meets them, and the lit fields on the glass of
        // her helm from the seat, from a low angle and from beside it. HELIOPAUSE_SHIP=Swift
        [LookView("metal-paddles")]
        static IEnumerator MetalPaddles(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Use Swift");
            game.enabled=true;
            yield return Home();
            Helmet(false);
            game.Pack.Reset();
            game.GetComponent<Instruments>().enabled=false;
            Stand(new Vector3(.25f,.05f,.1f),0,0);
            yield return Frames(30);
            var lamp=game.systems.Board.ControlPosition("Reading").Value;
            var fan=game.systems.Board.ControlPosition("Ventilation").Value;
            game.systems.Toggle("Reading");
            game.systems.Toggle("Ventilation");
            yield return Frames(20);
            float moved=Vector3.Distance(lamp,game.systems.Board.ControlPosition("Reading").Value);
            if(Mathf.Abs(moved-.024f)>.001f) throw new InvalidOperationException($"The paddle of the reading lamp moved {moved*1000:F1} mm, not 24");
            if(game.systems.Board.ControlPosition("Ventilation").Value!=fan) throw new InvalidOperationException("The fan at the helm is a field on the glass and must not move");
            yield return Still("paddle-door",new(1.02f,1.5f,-.42f),new(1.7178f,1.2f,-.785f),Vector3.up,42);
            yield return Still("paddle-lock",new(.40f,1.48f,.30f),new(.585f,1.2f,1.1f),Vector3.up,42);
            yield return Still("paddle-bunk",new(-1.05f,1.35f,-1.80f),new(-1.708f,.94f,-2.065f),Vector3.up,40);
            yield return Still("helm-glass-beside",new(-.35f,1.55f,2.15f),new(-1.2f,.815f,2.83f),Vector3.up,40);
            yield return Still("paddle-slings",new(2.75f,.95f,.35f),new(1.82f,.24f,.8f),Vector3.up,40);

            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            yield return Frames(60);
            var board=new Vector3(-1.24f,.815f,2.83f);
            yield return Still("helm-glass-day",game.eyes.transform.position,board,game.eyes.transform.up,36);
            yield return Still("helm-glass-low",new(-1.62f,.93f,2.68f),new(-1.33f,.815f,2.83f),Vector3.up,50);
            double noon=BinarySystem.Time;
            BinarySystem.Reset(noon+SolarSystem.Period*.5);
            yield return Frames(90);
            yield return Still("helm-glass-night",game.eyes.transform.position,board,game.eyes.transform.up,36);
            BinarySystem.Reset(noon);
        }
    }
}
