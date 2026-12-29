using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Seed 1869699390, sheltered rock at 602685.5641, -2579165.1333.
    internal static class HoarbroomPlace
    {
        internal static (FloraField.Broom root,double night,double thaw,double hot) Site()
        {
            World=Ochre;
            var root=FloraField.Broom.Survey(30134,-128959) ?? throw new InvalidOperationException("No Hoarbroom at the pan");
            const double night=472200;
            // Day.Until extrapolates the orbit at nightfall. Read the actual
            // morning air instead, to the same minute as the visible plant.
            double Crossing(float air)
            {
                double low=night,high=511020;
                while(high-low>60)
                {
                    double t=60*Math.Floor((high+low)/120);
                    if(root.air.At(t,t).Air>=air) high=t;
                    else low=t;
                }
                return high;
            }
            double thaw=Crossing(4),hot=Crossing(31.5f);
            double x=root.x,z=root.z;
            var guest=FloraField.Broom.Survey(30134,-128959);
            foreach(double t in new[]{night,thaw,hot})
            {
                var dew=root.air.At(t,t);
                var state=root.Weather(t,0,double.NegativeInfinity);
                Debug.Log($"RELIEF Hoarbroom {x:F4} {z:F4} epoch {t} air {dew.Air:F2} fog {dew.FreezingFog} ice {state.Ice:F3} leaves {state.Leaves:F3}");
                if(!state.Equals(guest.Weather(t,0,double.NegativeInfinity)) ||
                    (t==night ? !dew.FreezingFog || state.Ice<=0 : t==thaw ? state.Leaves<=0 : state.Leaves>0 || dew.Air>=32))
                    throw new InvalidOperationException("Hoarbroom state mismatch at "+t);
            }
            var marks=new FloraTread();
            int tick=FloraTread.Tick(night);
            marks.Disc(World,Seed(World),x,z,.5f,FloraTread.Full,0,false,tick);
            var records=new List<byte[]>();
            marks.Write(records,FloraTread.Tick(hot),128*1024);
            var restored=new FloraTread();
            if(records.Count!=1 || !restored.Read(records[0],FloraTread.Tick(hot)) ||
                restored.Look(World,Seed(World),x,z,.48f).last!=tick)
                throw new InvalidOperationException("Lost axle strike after thaw");
            Debug.Log("RELIEF Hoarbroom shared tread snapshot restored");
            return (root,night,thaw,hot);
        }
    }

    public static partial class LookViews
    {
        [LookView("hoarbroom")]
        static IEnumerator Hoarbroom(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            World=Ochre;
            var field=game.weather.GetComponent<FloraField>();
            var (root,night,thaw,hot)=HoarbroomPlace.Site();
            double x=root.x,z=root.z;
            float bed=root.air.Floor;
            Debug.Log($"LOOK Hoarbroom at {x:F4} {z:F4} seed {Seed(World)} night {night} thaw {thaw} hot {hot}");
            var forward=root.turn*Vector3.forward;
            var side=root.turn*Vector3.right;
            var lamp=UnityEngine.Object.Instantiate(Part<Light>(game.Tools,"beam"),game.eyes.transform);
            lamp.transform.localPosition=new Vector3(.26f,-.24f,.4f);
            lamp.transform.localRotation=Quaternion.identity;
            lamp.intensity=100;
            foreach(var (label,time) in new[]{("night",night),("thaw",thaw),("shade",hot)})
            {
                BinarySystem.Reset(time);
                game.Local.ManualEntry((x-forward.x*36)/Radius,(z-forward.z*36)/Radius,bed+6,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.Airflow.Seek((float)time,bed,Point(x/Radius,z/Radius));
                var inv=Quaternion.Inverse(game.Rotation);
                var p=Place(x,z,bed);
                var eye=p+inv*(Vector3.up*(label=="night"?1.45f:.67f)-forward*(label=="night"?2.95f:1.55f)+side*.28f);
                var target=p+inv*(Vector3.up*(label=="night"?1:.44f)+side*.19f);
                game.transform.position=eye-inv*(forward*6+Vector3.up);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Plumb));
                game.eyes.fieldOfView=51;
                lamp.gameObject.SetActive(label=="night");
                for(int k=0;k<150 || UnityEditor.ShaderUtil.anythingCompiling;k++)
                {
                    game.weather.Simulate(game,1f/60);
                    game.weather.Airflow.Seek((float)time,bed,Point(x/Radius,z/Radius));
                    yield return Frames(1);
                }
                var live=Array.Find(field.brooms,b=>b!=null && b.x==x && b.z==z);
                if(live==null || !live.mesh) throw new InvalidOperationException($"Root absent at {x} {z}, rock {OverlapsRock(x,z,.16f)} floor {TryFloor(x,z,out _)}");
                var again=root.Weather(time,0,double.NegativeInfinity);
                var dew=root.air.At(time,time);
                Debug.Log($"LOOK Hoarbroom {label} air {dew.Air:F2} fog {dew.FreezingFog} ice {live.state.Ice:F3} leaves {live.state.Leaves:F3} triangles {live.mesh.GetIndexCount(0)/3}");
                if(!again.Equals(live.state) || (label=="night" ? live.state.Ice<=0 : label=="thaw" ? live.state.Leaves<=0 : live.state.Leaves>0 || dew.Air>=32))
                    throw new InvalidOperationException("Hoarbroom state mismatch at "+label);
                Save("hoarbroom-"+label);
            }
        }
    }
}
