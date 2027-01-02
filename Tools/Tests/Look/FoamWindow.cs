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

            // The mesh really is open. A ray sees the backstop, but the spray
            // must wet the lip, keep building there and stop the leak.
            var stop=GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                stop.transform.localScale=new Vector3(.6f,.6f,.02f);
                stop.transform.position=at+way*.3f;
                Physics.SyncTransforms();
                if(!Cast(from,way,2,out var beyond) || beyond.collider!=stop.GetComponent<Collider>())
                    throw new InvalidOperationException("Missing backstop through the opening");
                var rim=from+Vector3.right*.10f;
                if(!Cast(rim,way,2,out var edge) || edge.collider!=glass || !Drawn.Touches(edge.point,.003f,out _))
                    throw new InvalidOperationException("No glass at the rim");
                Scrub();
                float used=0;
                while(!game.damage.CanSeal && used+Gulp<=Items.Can)
                {
                    if(!StreamHit(from,way,2,out var hit,out var point,out var normal) || hit.collider==beyond.collider)
                        throw new InvalidOperationException("Spray escaped through the windscreen");
                    Splash(hit,way,Gulp,FoamTint.Blue,point,normal);
                    used+=Gulp;
                    foreach(var c in All) c.Age+=Gulp;
                }
                if(!game.damage.CanSeal || game.damage.LeakGain>0 || All.Count==0)
                    throw new InvalidOperationException("One can did not stop the leak");
                foreach(var c in All)
                    if(c.Foamy && (c.Outer || !Drawn.Touches(c.At,.035f,out _)))
                        throw new InvalidOperationException("Foam beyond or clear of the glass at "+c.At);
                Debug.Log($"LOOK windscreen sealed from inside in {used:F2} seconds");
            }
            finally { UnityEngine.Object.Destroy(stop); }
        }
    }
}
