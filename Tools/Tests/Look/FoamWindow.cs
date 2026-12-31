using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    internal sealed partial class FoamYard
    {
        internal IEnumerator WindowCheck()
        {
            // Shot 0185. The walking guard stood between the gun and the glass.
            var eye=new Vector3(-.391f,1.632f,2.941f);
            foreach(var guard in new[]{ new Vector3(.71f,.745f,3.33f),new Vector3(1.051f,.826f,3.33f),new Vector3(.887f,.9f,3.332f) })
            {
                var direction=(guard-eye).normalized;
                if(Cast(guard-.04f*direction,direction,.08f,out var wall))
                    throw new InvalidOperationException("Foam stopped on "+wall.collider.name+" at "+wall.point);
            }

            // Find intact glass from the cabin and break it after the foam meshes were baked.
            var way=Vector3.forward;
            var from=new Vector3(.25f,.7f,3.4f);
            if(!Cast(from,way,2,out var pane) || pane.collider is not MeshCollider glass ||
                !game.damage.skin.Plating.Glazed(pane.point,-way,out var at))
                throw new InvalidOperationException("Missing intact windscreen at "+pane.point);
            game.damage.Contact(at,-way,32,0);
            game.damage.skin.Pump(true);
            yield return null;
            if(game.damage.LeakCount==0)
                throw new InvalidOperationException("Expected a new breach");
            float range=pane.distance+.16f;
            if(Cast(from,way,range,out var blocked))
                throw new InvalidOperationException("Foam stopped inside the opening on "+blocked.collider.name+" at "+blocked.point);

            // A drawn backstop must catch the through shot. The next shot catches the rim.
            var stop=GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                stop.transform.localScale=new Vector3(.6f,.6f,.02f);
                stop.transform.position=at+way*.3f;
                Physics.SyncTransforms();
                void SprayAt(Vector3 start,Collider expected)
                {
                    Scrub();
                    if(!Cast(start,way,2,out var hit) || hit.collider!=expected)
                        throw new InvalidOperationException("Missed "+expected.name+" at "+start);
                    Splash(hit,way,Gulp,FoamTint.Blue);
                    if(expected==glass && !Drawn.Touches(hit.point,.003f,out _))
                        throw new InvalidOperationException("No pane at the rim contact");
                    if(All.Count!=1 || (All[0].At-hit.point).sqrMagnitude>1e-6f)
                        throw new InvalidOperationException("Foam lost contact with "+expected.name);
                    Debug.Log($"LOOK foam touches {expected.name} at {hit.point}");
                }
                SprayAt(from,stop.GetComponent<Collider>());
                SprayAt(from+Vector3.right*.10f,glass);
            }
            finally { UnityEngine.Object.Destroy(stop); }
        }
    }
}
