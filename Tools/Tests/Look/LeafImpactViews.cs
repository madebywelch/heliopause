using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("leaf-impact")]
        static IEnumerator LeafImpact(Vector3 spot,Vector3 light)
        {
            if(!game.steps.Kestrel) throw new System.InvalidOperationException("Choose Kestrel for leaf-impact");
            var door=game.Hull.Entry;
            Stand(new Vector3(door.Seal-.94f,.04f,door.Z),90,19);
            game.Feet.Reset();
            game.SetHabit(ShipAir.Control.Hatch,false);
            yield return Frames(90);
            var leaf=game.steps.OuterLeaf;
            var foam=game.Foam;
            yield return Until("foam faces",()=>foam.Drawn.Ready,360);
            bool hit=foam.Drawn.Cast(new Vector3(6,1.3f,door.Z),Vector3.left,3,out var face);
            bool panel=hit && foam.Drawn.Of(face.collider,out var hold) && hold.Body==leaf;
            Expect(panel,"foam hits the closed leaf");
            Expect(game.Model.Parts.Any(p=>p.Parent=="Side door" && game.Model.Type.Skin.Outer(p)),
                "the damage view and entry heat include the door skin");
            foam.Take(FoamClump.Mine,new(){ At=face.point,Normal=Vector3.right,Seconds=.06f,Outer=true,Cold=true,Tint=FoamYard.Usual });

            IEnumerator Strike(Vector3 point)
            {
                float before=game.damage.Integrity;
                game.damage.Contact(point,Vector3.left,18,HullDamage.OuterDoor);
                yield return Frames(30);
                Expect(game.damage.Integrity<before && game.damage.LeakCount==0,
                    $"a blow at {point:F3} loads the frame without piercing the pressure door");
            }
            yield return Strike(face.point);
            yield return Tap(Key.E);
            yield return Until("ladder down",()=>game.steps.Ladder.Out==1,240);
            yield return Frames(30);
            Expect(foam.All.Any(c=>c.Riding && c.Carrier.Body==leaf),"cold foam travels with the leaf");
            yield return Strike(face.point+leaf.localPosition);
            Expect(game.damage.skin.Surface(new Vector3(8,1.2f,-1.65f),Vector3.left,out var plate),"plate beside the open door");
            game.damage.Contact(plate,Vector3.left,43,0);
            yield return Frames(120);
            Expect(game.damage.LeakCount==1 && game.damage.Mouths.Count==1,"one puncture beside the leaf");
            var target=new Vector3(4.2f,.56f,-3.34f);
            yield return Film("leaf-impact",target+new Vector3(7.4f,.35f,2.7f),target,40);
        }
    }
}
