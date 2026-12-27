using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // Every engine, lift jet and control jet from close by, on the ground.
    // HELIOPAUSE_LOOK_VIEWS holds "drives" and any of main, lift and ports. Ask
    // for walk to go round the ship on foot, hover for the same in flight,
    // burn to see them lit, peer for another pilot's ship of each type and
    // preview for the other ship as the title shows it.
    public static partial class LookViews
    {
        static IEnumerator Around(string label,float eye)
        {
            foreach(int turn in new[]{0,25,55,90,130,-130,-90,-55,-25})
                yield return Pair($"{label}{turn:+000;-000}",Quaternion.Euler(0,turn,0)*new Vector3(0,0,-15)+new Vector3(0,eye,-10),
                    new(0,1.3f,-10),50,false);
        }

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
            if(Asked("walk"))
            {
                yield return Around(ship+"-walk",.2f);
                yield return Around(ship+"-high",7.5f);
            }
            if(Asked("hover"))
            {
                groundEast=game.Latitude*OceanWorld.Radius;
                groundNorth=game.SurfaceAngle*OceanWorld.Radius;
                Drop(14,0,game.Rotation,true);
                Set(game,"GearDown",false);
                Set(game,"Holding",true);
                yield return Frames(240);
                Set(game,"Output",1f);
                game.enabled=false;
                for(int i=0;i<60;i++) wash.Simulate(game,1,Vector3.zero,.05f);
                yield return Around(ship+"-hover",.2f);
                yield return Around(ship+"-hover-under",-4.5f);
            }
            if(Asked("burn"))
            {
                Set(game,"EngineOn",true);
                Set(game,"EngineSpool",1f);
                Set(game,"Output",1f);
                game.enabled=false;
                for(int i=0;i<30;i++) wash.Simulate(game,1,Vector3.zero,.05f);
                yield return Pair(ship+"-burn",new(9,4.2f,-25),new(0,1.2f,-11),44,false);
                game.enabled=false;
                yield return Pair(ship+"-burn-behind",new(0,3.4f,-34),new(0,1.2f,-11),34,false);
                game.enabled=false;
                yield return Pair(ship+"-burn-near",new(9.4f,3,-17.5f),new(4,1.5f,-13),44,false);
                Set(game,"Output",0f);
                Set(game,"EngineOn",false);
            }
            if(Asked("peer"))
            {
                var load=typeof(KestrelModel).GetMethod("Load",new[]{typeof(Transform),typeof(bool)});
                foreach(bool heavy in new[]{false,true})
                {
                    var store=new GameObject("Peer model");
                    var model=(KestrelModel)load.Invoke(null,new object[]{store.transform,heavy});
                    typeof(Expedition).Assembly.GetType("Heliopause.KestrelDrives").GetMethod("BuildPorts",Static).Invoke(null,new object[]{model,model.transform});
                    store.SetActive(false);
                    using(var other=new CrewShip(game,model))
                    {
                        var at=new Vector3(34,1,0);
                        for(int i=0;i<40;i++)
                        {
                            other.Show(at,Quaternion.identity,true,0,1,.05f,lights:true);
                            yield return Frames(1);
                        }
                        yield return Pair($"{ship}-sees-{(heavy?"Sounder":"Kestrel")}",at+new Vector3(9,4.2f,-25),at+new Vector3(0,1.2f,-11),44,false);
                    }
                    UnityEngine.Object.Destroy(store);
                }
            }
            if(Asked("preview"))
            {
                var type=typeof(Expedition).Assembly.GetType("Heliopause.TitlePreview");
                using var preview=(IDisposable)type.GetMethod("Prepare",Static).Invoke(null,new object[]{game});
                var next=Sounder.Active?ShipType.Kestrel:ShipType.Sounder;
                type.GetMethod("Select",Instance).Invoke(preview,new object[]{next});
                yield return Pair($"{ship}-title-{next.Name}",new(9,4.2f,-25),new(0,1.2f,-11),44,false);
            }
        }
    }
}
