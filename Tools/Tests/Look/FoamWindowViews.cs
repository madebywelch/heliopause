using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("foam-window-check")]
        static IEnumerator FoamWindow(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Use Swift for the footwell check");
            Time.timeScale=1;
            var foam=game.Foam;
            for(int i=0;i<600 && !foam.Drawn.Ready;i++)
            {
                foam.Drawn.Tick(true);
                yield return null;
            }
            if(!foam.Drawn.Ready) throw new InvalidOperationException("Cabin did not load");
            Physics.SyncTransforms();
            yield return foam.WindowCheck();
        }
    }
}
