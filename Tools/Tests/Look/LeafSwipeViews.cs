using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("leaf-swipe")]
        static IEnumerator LeafSwipe(Vector3 spot,Vector3 light)
        {
            if(!game.steps.Kestrel) throw new System.InvalidOperationException("Choose Kestrel for leaf-swipe");
            var door=game.Hull.Entry;
            Stand(new Vector3(door.Seal-.94f,.04f,door.Z),90,19);
            game.Feet.Reset();
            game.SetHabit(ShipAir.Control.Hatch,false);
            yield return Frames(90);
            var sweep=new HullSweep();
            float Swipe()
            {
                // The inboard face at x=4.55 clears the fixed shoulder (4.35)
                // for the full 10 cm sideways and 40 cm forward stroke.
                var rock=GameObject.CreatePrimitive(PrimitiveType.Cube);
                rock.name="Swipe";
                rock.GetComponent<BoxCollider>().enabled=false;
                rock.transform.position=new(4.60f,1.3f,-2.64f);
                rock.transform.localScale=new(.1f,.1f,.1f);
                rock.AddComponent<MeshCollider>().sharedMesh=rock.GetComponent<MeshFilter>().sharedMesh;
                Physics.SyncTransforms();
                var velocity=game.Rotation*new Vector3(10,0,40);
                var move=velocity*.01f;
                float before=game.damage.Integrity;
                float impact=sweep.Resolve(game,game.Rotation,ref velocity,ref move,.01f);
                rock.SetActive(false);
                Object.Destroy(rock);
                Debug.Log($"Leaf swipe impact {impact:F3}, travel {Quaternion.Inverse(game.Rotation)*move:F3}, integrity {game.damage.Integrity:F2}, leaks {game.damage.LeakCount}");
                return before-game.damage.Integrity;
            }
            Expect(Swipe()==0,"shut door clears the obstacle");
            yield return Tap(Key.E);
            yield return Until("ladder down",()=>game.steps.Ladder.Out==1,240);
            yield return Frames(30);
            Expect(Swipe()>0 && game.damage.CanSeal,"only the projected door takes the blow");
            game.damage.skin.Pump(true);
            bool Bent(KestrelModel.Part part) => game.damage.skin.Whole(part.Renderer,out _,out _);
            var bent=game.Model.Parts.Where(Bent).ToArray();
            Expect(bent.Length>0 && bent.All(p=>p.Parent=="Side door"),"only the moving plate is dented");
            var plate=game.steps.OuterPlate;
            var offset=plate.transform.localPosition;
            Vector3 Mark() => game.damage.SurveySites().Single(s=>s.Label=="Door dented").Point;
            var hit=Mark();
            var saved=new JourneyRecord();
            game.damage.Capture(saved);
            Debug.Log($"LOOK Leaf swipe {hit:F3}, travel {offset:F3}, bent finishes {bent.Length}");
            yield return Tap(Key.E);
            yield return Until("damaged door closes",()=>game.HatchAperture==0 && plate.transform.localPosition==Vector3.zero,300);
            Expect(!plate.enabled && (Mark()-hit+offset).magnitude<.001f && game.damage.CanSeal,
                "dent travels home and the pressure door seals");
            game.damage.Service();
            game.damage.skin.Pump(true);
            Expect(!game.Model.Parts.Any(Bent),"service clears the dent");
            game.damage.Restore(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved)));
            game.damage.skin.Pump(true);
            Expect(bent.All(Bent) && (Mark()-hit+offset).magnitude<.001f,"saved open-door hit replays shut");
            yield return Tap(Key.E);
            yield return Until("ladder usable again",()=>game.steps.Ladder.Out==1,300);
            Expect(plate.enabled && (Mark()-hit).magnitude<.001f,"damaged cover parks clear of the ladder");
            yield return Frames(30);
            var target=new Vector3(4.28f,1.08f,-3.40f);
            yield return Film("leaf-swipe",target+new Vector3(3.7f,.32f,1.38f),target,42);
            game.damage.RackHatch();
            Expect(game.damage.LeakCount==1 && game.damage.Leaks[0].Hatch,"the actual gasket can still rupture");
        }
    }
}
