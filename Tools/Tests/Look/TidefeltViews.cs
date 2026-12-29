using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("rime-tidefelt")]
        static IEnumerator TidefeltStudy(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=LifeLake.Home;
            Set("InOrbit",false);
            double globe=OceanWorld.Radius;
            // Launch seed 1, the open bell used by rime-bell.
            var shown=LifeLake.Nearest(185473.009,-385167.234,1,out var open);
            if(shown==null || open.Tower) throw new InvalidOperationException("Tidefelt bell moved");
            var side=new Vector2(-open.Along.y,open.Along.x);
            float low=open.Height-LifeLake.Hall;
            float ebb=float.PositiveInfinity,flood=float.NegativeInfinity;
            for(double t=0;t<130000;t+=300)
            {
                float level=shown.PoolLevel(open,t);
                ebb=Mathf.Min(ebb,level);
                flood=Mathf.Max(flood,level);
            }
            var tide=new Tidefelt(shown,open);
            if(tide.Feeds(ebb-.01f) || tide.Feeds(flood+.01f) || tide.Feeds(ebb) || tide.Feeds(flood) ||
                !tide.Feeds((ebb+flood)*.5f))
                throw new InvalidOperationException("Tidefelt must receive both air and water");
            BinarySystem.Reset(tide.Ebb);
            double e=open.East+(shown.Way.x*34+open.Along.x*14),n=open.North+(shown.Way.y*34+open.Along.y*14);
            game.Local.ManualEntry(e/globe,n/globe,OceanWorld.IntactHeight(e,n)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Vector3 At(Vector2 p,float up) => Place(open.East+p.x,open.North+p.y,low+up);
            Call(game,"SetStation",Expedition.Station.Walking);
            game.GetComponent<CharacterController>().enabled=false;
            var from=-side*1.4f+open.Along*1.8f;
            game.transform.position=At(from,RimePit.Landing+.02f);
            var eye=At(from,RimePit.Landing+1.55f);
            var target=At(side*3.3f+open.Along*3.3f,2.1f);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
            game.eyes.fieldOfView=68;
            IEnumerator Settle(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    Call(game.Cutter,"Lamp",false);
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
            }
            yield return Settle(270);
            Physics.SyncTransforms();
            var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
            float floor=Felt(eye,down,3,out var contact)?contact.distance:float.PositiveInfinity;
            float depth=game.Waters.Depth(At(side*3.6f,0));
            float expected=shown.PoolLevel(open,BinarySystem.Time)-low;
            Debug.Log(FormattableString.Invariant($"LOOK rime-tidefelt {open.East:F3},{open.North:F3} shelf {low+RimePit.Landing:F2} eye above rock {floor:F2} ebb {ebb:F2} flood {flood:F2} epoch {BinarySystem.Time:F0} depth {depth:F2} expected {expected:F2}"));
            if(Mathf.Abs(floor-1.55f)>.15f || Mathf.Abs(depth-expected)>.05f || flood-ebb<.5f || game.weather.daylight.intensity>.01f)
                throw new InvalidOperationException("Bell water or darkness disagrees with the room");
            var plants=game.weather.GetComponent<FloraField>();
            var skin=(Mesh)typeof(FloraField).GetField("feltMesh",Instance).GetValue(plants);
            if(!skin || skin.vertexCount==0) throw new InvalidOperationException($"No felt on the bell wall, mesh {skin}, ground {contact.collider}, flora active {plants.isActiveAndEnabled}, ship above ground {game.OverGround}");
            Debug.Log($"LOOK Tidefelt {skin.vertexCount} vertices, {skin.GetIndexCount(0)/3} triangles");
            Save("rime-tidefelt-ebb");
            BinarySystem.Reset(tide.Flood);
            yield return Settle(90);
            if(Mathf.Abs(game.Waters.Depth(At(side*3.6f,0))+low-flood)>.05f)
                throw new InvalidOperationException("Bell did not flood");
            Save("rime-tidefelt-flood");
            game.enabled=true;
        }
    }
}
