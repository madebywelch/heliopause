using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class HeldTools
    {
        internal ClawRig DisplayClaw(Transform parent,ClawMode mode,List<Panel> gone)
        {
            var rig=TakeClaw(parent);
            rig.Rest(mode);
            rig.Glow(0);
            rig.Fill(game.Cutter.Level);
            Letters();
            var panel=new Panel(rig.Screen,game.avionics.Typeface,ink);
            ReadClaw(panel,mode);
            gone.Add(panel);
            return rig;
        }
    }
}
