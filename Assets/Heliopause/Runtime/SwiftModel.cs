using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The Swift as she is drawn: quiet paint, the lamps by circuit, and the fans that
    // turn in her four engines.
    sealed class SwiftModel : ChannelHull
    {
        PlanLamps lamps;
        float turn, speed;
        internal override IReadOnlyList<(Light light,ChannelPlan.Lamp fitting)> Lights => lamps.Lights;
        internal override void Glow(string circuit,bool on) => lamps.Glow(circuit,on);

        private protected override void Fit()
        {
            foreach(var level in levels)
            {
                QuietPaint.Apply(level.Parts,"");
                SwiftPaint.Apply(level);
            }
            for(int level=0;level<levels.Length;level++)
                foreach(var part in levels[level].Parts)
                {
                    // Too small to throw a shadow that anybody sees.
                    if(part.Name=="fine" || HullSkin.Clear(part)) part.Renderer.shadowCastingMode=ShadowCastingMode.Off;
                    var body=Rig.At(part.Parent);
                    if(!body) throw new System.IO.InvalidDataException("Swift plan has no body "+part.Parent);
                    Draw(level,part.Path,body,part.Renderer);
                }
            lamps=new(Rig,Parts,Array.Empty<string>());
        }

        // The fans run on for a while when the engines are cut.
        private protected override void Tend()
        {
            speed=Mathf.MoveTowards(speed,game.EngineOn && !game.Lost ? 340+900*game.EngineSpool : 0,220*Time.deltaTime);
            if(speed==0) return;
            turn=Mathf.Repeat(turn+speed*Time.deltaTime,360);
            Rig["fans"]=turn;
            Rig.Pose();
        }
    }
}
