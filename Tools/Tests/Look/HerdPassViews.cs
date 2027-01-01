using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("herd-pass")]
        static IEnumerator HerdPass(Vector3 spot,Vector3 light)
        {
            deadline+=1000;
            Helmet(false);
            game.Pack.Stow();
            yield return Berth(0);
            if(game.Hull!=ShipType.Swift) throw new Exception("Expected Swift");
            var site=HomeViews.Cabin(game);
            yield return Frames(120);
            double x=game.Latitude*OceanWorld.Radius,z=game.SurfaceAngle*OceanWorld.Radius;
            Vector2 Offset(double e,double n)=>new((float)(e-x),(float)(n-z));
            var house=Offset(site.Anchor.East+4.5,site.Anchor.North+1.5);
            var way=house.normalized;
            var side=new Vector2(-way.y,way.x);
            var pit=house*.52f;
            float Height(Vector2 at)=>OceanWorld.IntactHeight(x+at.x,z+at.y);
            float land=Height(pit);
            GroundLedger.Submit(new GroundChange(GroundKind.Dig,x+pit.x,land-.45f,z+pit.y,default,1.5f));
            yield return Frames(100);
            Physics.SyncTransforms();
            game.enabled=false;
            using var s=new Scene{East=x,North=z,Inland=way,Field=new FaunaField(game)};
            var field=s.Field;
            using var log=new StreamWriter(Path.Combine(Folder,"pass.txt"));
            var start=house+way*20;
            var feed=-way*23;
            for(int k=1;k<=12 && Height(feed)<1;k++)
                feed=(-way*Mathf.Cos(k*.25f)+side*Mathf.Sin(k*.25f))*23;
            var water=feed;
            for(int r=12;r<=240 && water==feed;r+=4)
            for(int j=0;j<48;j++)
            {
                var ray=new Vector2(Mathf.Sin(j*Mathf.PI/24),Mathf.Cos(j*Mathf.PI/24));
                var at=feed+ray*r;
                if(Height(at)<-.55f) { water=at-ray*6; break; }
            }
            log.WriteLine($"Swift {x} {z} house {house} pit {pit} depth {land-OceanWorld.Height(x+pit.x,z+pit.y)} start {start} feed {feed} water {water}");
            RunChecks.Leg Leg(Vector2 at,float until,bool wet=false)=>new(wet?LifeStation.Water:LifeStation.Feed,x+at.x,z+at.y,until,wet?FaunaAct.Drink:FaunaAct.Graze);
            if(water==feed)
            {
                log.WriteLine("No shore within 240 m. Feeding only.");
                Direct(s,LifeSeason.Plenty,Leg(start,3),Leg(feed,9999));
            }
            else Direct(s,LifeSeason.Plenty,Leg(start,3),Leg(feed,135),Leg(water,9999,true));
            RunChecks.Family(field,904,FaunaKinds.Reedhart,x+start.x,z+start.y,7,2);
            // Find a pair whose own first browse is across the cut.
            var den=pit+side*10;
            uint pair=905;
            float best=float.PositiveInfinity;
            for(uint id=905;id<1600;id++)
            {
                FaunaField.ShyPlan(id,0,x+den.x,z+den.y,LifeClock.Now,5,out var e,out var n,out var act);
                if(act!=FaunaAct.Graze) continue;
                float error=(Offset(e,n)-(pit-side*12)).magnitude;
                if(error<best) (best,pair)=(error,id);
            }
            var keep=new uint[]{904,pair};
            for(int i=0;i<2;i++)
            {
                var from=den+way*i*1.6f;
                field.Put(pair,FaunaKinds.Ferndiver,i,x+from.x,z+from.y,0,i==0,.4f,-1);
            }
            log.WriteLine($"pair {pair} den {den} miss {best}");
            const float dt=.05f;
            var hart=new Sheet(28,4);
            var fern=new Sheet(12,4);
            Vector3 Up()=>Quaternion.Inverse(game.Rotation)*Vector3.up;
            IEnumerator Photo(int index,Sheet sheet,float range)
            {
                var p=field[index];
                var at=Offset(p.East,p.North);
                if(index<0) yield break;
                var aim=p.Position+Up()*(range*.042f);
                Vector3 eye=default;
                for(int j=0;j<12;j++)
                {
                    float angle=j*2.4f;
                    var v=at+range*(side*Mathf.Cos(angle)+way*Mathf.Sin(angle));
                    eye=s.At(x+v.x,z+v.y,range>8?3.8f:1.55f);
                    if(!Physics.Linecast(eye,aim,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) break;
                }
                game.eyes.fieldOfView=44;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,Up()));
                for(int k=0;k<5;k++)
                {
                    game.weather.Simulate(game,dt);
                    field.Tick(0);
                    yield return Frames(1);
                }
                sheet.Add();
            }
            for(int i=0;i<7200;i++)
            {
                BinarySystem.Advance(dt);
                field.Only(keep);
                field.Tick(dt,i%100==0);
                var hit=Trespass(field,dt);
                if(hit.home+hit.ship>0) log.WriteLine($"HIT {i} {hit.what}");
                for(int j=0;j<field.Count;j++)
                {
                    var p=field[j];
                    float cut=0;
                    if(GroundLedger.Open(p.East,p.North))
                    {
                        float y=GroundLedger.Land(0,p.East,p.North);
                        cut=y-GroundLedger.Top(p.East,p.North,y);
                    }
                    var m=field.Mind(j);
                    log.WriteLine(FormattableString.Invariant($"{i} {p.Herd} {p.Seat} {p.East-x:F3} {p.North-z:F3} {p.Act} {p.Feeding} {m.Pace:F2} {m.Goal.magnitude:F2} {cut:F3}"));
                }
                if(i%100!=0) continue;
                int t=i/20;
                if(t<60) yield return Photo(s.Who(p=>p.Herd==pair),fern,4);
                if(t<100 || t%30==0 && t>=120)
                    yield return Photo(s.Who(p=>p.Herd==904),hart,12);
                if(t==55) fern.Write("pass-fern");
                if(t==330) hart.Write("pass-hart");
                log.WriteLine($"TIME {t} {field.Trace(904)} {field.Pools()}");
                log.Flush();
                yield return Frames(1);
            }
            game.enabled=true;
        }
    }
}
