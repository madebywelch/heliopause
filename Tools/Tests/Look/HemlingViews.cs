using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("hemling")]
        static IEnumerator HemlingStudy(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        static IEnumerator HemlingWall(Vector3 start,Vector3 outward,Vector3 down)
        {
            var along=Vector3.Cross(-down,outward);
            if(!Felt(start,outward,1.4f,out var wall)) throw new InvalidOperationException("No Hemling wall");
            var hem=new List<FaunaContact>();
            for(int i=-3;i<=3;i++)
            {
                var ray=start+along*(i*.125f)-down*(.062f*Mathf.Sin(i*2.1f));
                if(!Felt(ray,outward,1.4f,out var hit)) continue;
                hem.Add(new FaunaContact {Species=FaunaKinds.Hemling,Id=(uint)(i+5),Scale=1-.08f*Mathf.Abs(i),
                    Position=hit.point,Normal=hit.normal,Up=hit.normal,Forward=-down+along*(.45f*Mathf.Sin(i+1)),
                    Maturity=1,Vitality=1,Travel=Vector2.up,Phase=i});
            }
            var aim=wall.point+wall.normal*.018f;
            var camera=aim+wall.normal*1.45f+along*.85f-down*.14f;
            game.eyes.transform.SetPositionAndRotation(camera,Quaternion.LookRotation(aim-camera,-down));
            game.eyes.fieldOfView=11;
            var models=new FaunaModels();
            models.Look(game.eyes);
            for(int frame=0;frame<105;frame++)
            {
                Call(game.Cutter,"Lamp",false);
                foreach(var body in hem)
                {
                    var a=body;
                    a.Rest=Mathf.Clamp01((frame-80)/8f);
                    a.Graze=1;
                    a.Speed=.0005f;
                    a.Phase+=frame/40f;
                    models.Draw(in a,true,frame/30f);
                }
                models.Flush();
                yield return Frames(1);
                if(frame==79) Save("hemling-awake");
                if(frame==104) Save("hemling-clamped");
            }
            models.Dispose();
        }
    }
}
