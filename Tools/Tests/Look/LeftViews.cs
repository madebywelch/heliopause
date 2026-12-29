#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // What a pilot sees of a trike and a case that the ship left behind:
    // left-near beside them, left-marker from 70 m, left-map and left-system on
    // the chart, left-board on the orders and left-helm from the air.
    // Copied beside the runtime by Look/render.sh, whose internals it needs.
    public static class LeftViews
    {
        public static IEnumerator Run(Expedition game,Func<string,IEnumerator> Hold,Func<int,IEnumerator> Frames,Action<Key[]> Press,Action<Vector3,float> Place,Action<Vector3> Look)
        {
            IEnumerator Tap(Key key)
            {
                Press(new[]{key});
                yield return Frames(1);
                Press(Array.Empty<Key>());
                yield return Frames(1);
            }
            var hud=game.GetComponent<Instruments>();
            var ledger=game.Manifest;
            var trike=game.Trike;
            void Must(bool good,string what) { if(!good) throw new InvalidOperationException("left: "+what); }
            Must(CourierManifest.CargoFixture.RestorePickup(game,1,FreightKind.Dispatch) && CourierManifest.CargoFixture.RestorePickup(game,2,FreightKind.Trade),"orders");
            var jobs=ledger.Snapshot();
            foreach(var j in jobs) if(j!=null) (j.Stage,j.LoadedOnce)=(FreightStage.Secured,true);
            (jobs[0].Stage,jobs[0].Carrier)=(FreightStage.Carried,game.FreightPeer);
            Must(ledger.Restore(jobs,ledger.Credits,3),"cargo");
            bool placed=false;
            for(int i=0;i<80 && !placed;i++) placed=trike.Park(new Vector3(12+.4f*i,0,-14-.2f*i),35);
            Must(placed,"trike outside");
            trike.Leave();
            var spot=game.Spot(trike.Root.TransformPoint(1.5f,0,-.3f),Quaternion.Euler(0,60,0));
            ledger.Drop(ledger[0],spot);
            yield return Frames(30);
            Must(spot.Locate(game,out var box),"case");
            Place(trike.Root.TransformPoint(1.2f,0,3.4f),0);
            yield return Frames(20);
            Look((box.position+trike.Root.position)*.5f+Vector3.up*.4f);
            hud.enabled=true;
            yield return Hold("left-near");
            var away=trike.Root.position+new Vector3(48,0,-46);
            Place(away,0);
            yield return Frames(30);
            Look(trike.Root.position+Vector3.up);
            yield return Hold("left-marker");
            yield return Tap(Key.M);
            yield return Frames(10);
            yield return Hold("left-map");
            yield return Tap(Key.M);
            typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(60);
            yield return Tap(Key.M);
            yield return Frames(10);
            yield return Hold("left-system");
            ledger.Select(0);
            typeof(StarMap).GetProperty("FreightOpen").SetValue(game.Map,true);
            yield return Frames(5);
            yield return Hold("left-board");
            typeof(StarMap).GetProperty("FreightOpen").SetValue(game.Map,false);
            yield return Tap(Key.M);
            var at=trike.Left.Value;
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle-360/OceanWorld.Radius,game.Local.Position.y+90,Vector3.zero);
            game.StopTurn(Quaternion.LookRotation(new Vector3((float)(at.East-game.Latitude*OceanWorld.Radius),-60,360)));
            typeof(Expedition).GetProperty("Holding").SetValue(game,true);
            yield return Frames(40);
            yield return Hold("left-helm");
            hud.enabled=false;
        }
    }
}
#endif
