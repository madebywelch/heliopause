using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // Every engine, lift jet and control jet from close by, on the ground.
    // HELIOPAUSE_LOOK_VIEWS holds "drives" and any of main, lift and ports.
    public static partial class LookViews
    {
        static IEnumerator Drives()
        {
            yield return Frames(60);
            bool all=Only=="drives";
            var wash=game.weather.exhaust;
            var bells=(Array)Get(wash,"bells");
            var banks=(Array)Get(wash,"controls");
            string ship=Fleet.Active.Name;
            if(all || Asked("main"))
            {
                yield return Pair(ship+"-stern",new(9,4.2f,-25),new(0,1.2f,-11),44,false);
                yield return Pair(ship+"-behind",new(0,3.4f,-34),new(0,1.2f,-11),34,false);
                yield return Pair(ship+"-side",new(17,2.2f,-15.5f),new(0,1.4f,-12.5f),40,false);
                yield return Pair(ship+"-stern-port",new(-9,4.2f,-25),new(0,1.2f,-11),44,false);
                foreach(int side in new[]{-1,1})
                {
                    var inner=((Transform)Get(bells.GetValue(side<0?1:2),"exit")).position;
                    var outer=((Transform)Get(bells.GetValue(side<0?0:3),"exit")).position;
                    var pair=(inner+outer)*.5f;
                    string name=ship+(side<0?"-port":"-starboard");
                    yield return Pair(name+"-axis",pair+Vector3.back*7,pair,38,false);
                    yield return Pair(name+"-outside",pair+new Vector3(side*6.2f,1.6f,-3.4f),pair+Vector3.forward,40,false);
                    yield return Pair(name+"-above",pair+new Vector3(side*1.4f,5.6f,-3.6f),pair+Vector3.forward,40,false);
                    yield return Pair(name+"-below",pair+new Vector3(side*1.8f,-2.7f,-4.2f),pair+Vector3.forward,44,false);
                }
            }
            if(all || Asked("lift")) for(int i=4;i<bells.Length;i++)
            {
                var exit=(Transform)Get(bells.GetValue(i),"exit");
                var p=exit.position;
                float out_=Mathf.Sign(p.x);
                yield return Pair($"{ship}-{exit.name.Replace(' ','-')}",p+new Vector3(out_*.55f,-1.12f,1.1f),p,62,false);
                yield return Pair($"{ship}-{exit.name.Replace(' ','-')}-side",p+new Vector3(out_*3.1f,-.75f,2.1f),p,34,false);
            }
            if(all || Asked("ports")) foreach(var bank in banks)
            {
                var flame=((Renderer[])Get(bank,"outlets"))[0].transform;
                var root=flame.parent;
                var axis=flame.localPosition.normalized;
                var aside=Vector3.Cross(axis,Mathf.Abs(axis.z)<.5f?Vector3.forward:Vector3.up).normalized;
                yield return Pair($"{ship}-{root.name.Replace(' ','-')}",root.position+axis*.9f+aside*.55f,root.position,40,false);
            }
        }
    }
}
