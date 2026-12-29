#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    static partial class FoamTrial
    {
        // A real case tipped onto its side so that a falling clod, a raindrop
        // and the sight line to a cartridge all cross the same opening.
        static IEnumerator LooseTrial()
        {
            var job=CourierManifest.CargoFixture.Sample(OceanWorld.World,1,FreightKind.Trade);
            (job.Id,job.Slot,job.Stage,job.LoadedOnce,job.Condition,job.Rest,job.Turn)=(Guid.NewGuid().ToString("N"),0,FreightStage.Secured,true,1,new Vector3(.15f,.18f,-15.1f),Quaternion.identity);
            if(!game.Manifest.Restore(new[]{job},5000)) throw new Exception("case restore");
            game.Pack.Stow();
            Stand(job.Rest+new Vector3(0,-.13f,1));
            yield return Play(1);
            var cell=game.Cells.Sockets.First(s=>s.Place==CellPlace.Dock && s.Cell!=null).Cell;
            var ledger=game.Cells.Ledger;
            int peer=game.FreightPeer;
            if(!ledger.Take(cell.Id,cell.Revision,peer)) throw new Exception("cell take");
            yield return Play(4);
            var drawn=game.Foam.Drawn;
            var crate=game.Cargo.Body(job);
            var box=crate.GetComponent<BoxCollider>();
            var centre=new Vector3(.15f,.45f,-15.1f);
            int faults=0;
            void Check(bool pass,string name)
            {
                Debug.Log($"LOOK loose {(pass?"PASS":"MISS")} {name}");
                if(!pass) faults++;
            }
            void Pose()
            {
                crate.SetPositionAndRotation(centre,Quaternion.Euler(90,0,0));
                Physics.SyncTransforms();
            }
            Ray Sight(float y) => new(crate.TransformPoint(new Vector3(0,y,-.2f)),crate.forward+Vector3.right*.003f);
            var rain=(HatchRain)typeof(RainContact).GetField("hatch",Any).GetValue(game.weather.Contact);
            var hit=typeof(HatchRain).GetMethod("Hit",Any);
            if(rain==null || !box || !box.enabled || !crate.gameObject.activeInHierarchy || game.Foam.Ready) throw new Exception("missing live contact participants");
            var reference=new GameObject("Independent grip reference").AddComponent<MeshCollider>();
            reference.sharedMesh=crate.GetComponent<MeshFilter>().sharedMesh;
            reference.gameObject.layer=2;
            reference.transform.SetPositionAndRotation(centre,Quaternion.Euler(90,0,0));
            using var earth=new DoorEarth();
            typeof(DoorEarth).GetMethod("Ready",Any).Invoke(earth,null);
            var clods=(Array)typeof(DoorEarth).GetField("clods",Any).GetValue(earth);
            var clod=clods.GetValue(0);
            var type=clod.GetType();
            float Soil(Vector3 at)
            {
                type.GetField("p",Any).SetValue(clod,at);
                type.GetField("v",Any).SetValue(clod,Vector3.down*4);
                type.GetField("size",Any).SetValue(clod,.02f);
                type.GetField("q",Any).SetValue(clod,Quaternion.identity);
                clods.SetValue(clod,0);
                typeof(DoorEarth).GetField("count",Any).SetValue(earth,1);
                typeof(DoorEarth).GetMethod("Fall",Any).Invoke(earth,new object[]{game,.05f});
                var landed=clods.GetValue(0);
                var point=(Vector3)type.GetField("p",Any).GetValue(landed);
                return (bool)type.GetField("lies",Any).GetValue(landed)?at.y-point.y+.006f:-1;
            }
            var dropType=typeof(HatchRain).GetNestedType("Drop",Any);
            var step=typeof(HatchRain).GetMethod("Step",Any);
            bool Continues(Vector3 origin)
            {
                var drop=Activator.CreateInstance(dropType);
                dropType.GetField("point",Any).SetValue(drop,origin);
                dropType.GetField("velocity",Any).SetValue(drop,Vector3.down*4);
                dropType.GetField("life",Any).SetValue(drop,1f);
                var kind=dropType.GetField("kind",Any);
                kind.SetValue(drop,Enum.Parse(kind.FieldType,"Splash"));
                return (bool)step.Invoke(rain,new object[]{drop,.05f,Vector3.down});
            }
            var heights=new[]{.125f,FreightCase.Handle.y};
            game.enabled=false;
            try
            {
                Pose();
                yield return null;
                Debug.Log($"LOOK loose foamHeld={game.Foam.Ready} ready={drawn.Ready} enclosed={drawn.Encloses(box)} ship={game.Hull.Name}");
                foreach(float y in heights)
                {
                    bool grip=y==FreightCase.Handle.y;
                    var ray=Sight(y);
                    reference.enabled=true;
                    Physics.SyncTransforms();
                    bool mesh=reference.Raycast(ray,out var face,.4f);
                    reference.enabled=false;
                    Physics.SyncTransforms();
                    bool coarse=box.Raycast(ray,out var hull,.4f);
                    float expected=mesh?face.distance:-1;
                    Debug.Log($"LOOK loose y={y:F3} mesh={expected:F4} box={(coarse?hull.distance:-1):F4}");
                    if(mesh!=grip || grip && Mathf.Abs(expected-.182f)>.002f || !coarse) throw new Exception("invalid fixture");
                    var args=new object[]{ray.origin,ray.direction*.4f,null};
                    bool wet=(bool)hit.Invoke(rain,args);
                    float water=wet?((RaycastHit)args[2]).distance:-1;
                    float soil=Soil(ray.origin);
                    bool set=game.Cells.AimFloor(ray);
                    Check(Mathf.Abs(expected-water)<.002f,$"rain y={y:F3} distance={water:F4}");
                    Check(Continues(ray.origin)!=grip,$"drop step y={y:F3}");
                    Check(Mathf.Abs(expected-soil)<.002f,$"soil y={y:F3} distance={soil:F4}");
                    Check(set!=grip,$"cartridge floor y={y:F3} set={set} prompt={game.Cells.Prompt}");
                }
            }
            finally { reference.enabled=false; UnityEngine.Object.Destroy(reference.gameObject); game.enabled=true; }
            var spot=new FuelCell { Place=CellPlace.Deck, Ship=peer, Position=centre+new Vector3(0,.0982f-centre.y,.1435f), Rotation=Quaternion.identity };
            if(!ledger.SetDown(cell.Id,cell.Revision,peer,spot)) throw new Exception("cell set down");
            yield return Play(2);
            game.enabled=false;
            try
            {
                Pose();
                yield return null;
                foreach(float y in heights)
                {
                    var ray=Sight(y);
                    bool take=game.Cells.Aim(ray);
                    Check(take==(y<.15f),$"cartridge pickup y={y:F3} take={take} prompt={game.Cells.Prompt}");
                }
                var gap=Sight(.125f);
                var stop=new GameObject("Behind the opening").AddComponent<BoxCollider>();
                stop.transform.position=gap.GetPoint(.31f);
                stop.size=new Vector3(.12f,.02f,.12f);
                Physics.SyncTransforms();
                var args=new object[]{gap.origin,gap.direction*.4f,null};
                bool wet=(bool)hit.Invoke(rain,args);
                Check(wet && ((RaycastHit)args[2]).collider==stop,"a second obstacle behind the gap blocks rain");
                Check(!game.Cells.Aim(gap),"a second obstacle blocks pickup");
                var sight=Sight(FreightCase.Handle.y);
                stop.transform.position=sight.GetPoint(.14f);
                Physics.SyncTransforms();
                args=new object[]{sight.origin,sight.direction*.4f,null};
                wet=(bool)hit.Invoke(rain,args);
                Check(wet && ((RaycastHit)args[2]).collider==stop,"obstacle between box and grip blocks rain first");
                Check(Mathf.Abs(Soil(sight.origin)-.13f)<.002f,"obstacle between box and grip catches soil first");
                stop.transform.position=gap.GetPoint(.14f);
                for(int i=0;i<32;i++)
                {
                    var extra=stop.gameObject.AddComponent<BoxCollider>();
                    extra.size=new Vector3(.08f,.002f,.08f);
                    extra.center=Vector3.down*(.04f+.005f*i);
                }
                Physics.SyncTransforms();
                args=new object[]{gap.origin,gap.direction*.4f,null};
                wet=(bool)hit.Invoke(rain,args);
                Check(wet && ((RaycastHit)args[2]).collider==stop,"nearest of 33 obstacles catches rain");
                Check(Mathf.Abs(Soil(gap.origin)-.13f)<.002f,"nearest of 33 obstacles catches soil");
                stop.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(stop.gameObject);
                crate.position+=Vector3.right;
                Physics.SyncTransforms();
                yield return null;
                Check(game.Cells.Aim(gap),"unobstructed pickup after case moved");
                Check(Continues(gap.origin) && Soil(gap.origin)<0,"unobstructed drop and soil after case moved");
            }
            finally { game.enabled=true; }
            Debug.Log($"LOOK loose total misses={faults}");
            if(faults!=0) throw new Exception("Loose contacts diverged");
        }
    }
}
#endif
