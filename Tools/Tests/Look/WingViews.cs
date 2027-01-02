using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    // The Galekite and the Ferndiver, posed by their own movers before a still camera.
    public static partial class LookViews
    {
        static FaunaContact Kite(Vector3 at,Vector3 forward,uint id=7) => new() {
            Species=FaunaKinds.Galekite,Id=id,Scale=1,Normal=Vector3.up,Up=Vector3.up,Travel=Vector2.up,Position=at,Forward=forward,
            Direction=new Vector2(forward.x,forward.z),Maturity=1,AgeYears=7,LifespanYears=20,Speed=9,Leap=1,Clearance=50,Air=new Vector4(1,0,0,0)
        };

        // Run a motion past the camera and save ten frames of it, label-0 to label-9.
        static IEnumerator Strip(string label,FaunaContact pose,float span,float lead,Func<float,FaunaContact,FaunaContact> direct,Func<FaunaContact,(Vector3 eye,Vector3 target)> see,float fov,int frames=10)
        {
            const float step=1f/60;
            using var models=new Disposer(new FaunaModels());
            game.enabled=false;
            Time.timeScale=1;
            float clock=20;
            int saved=0;
            for(int k=0;k<Mathf.CeilToInt((lead+span)/step);k++)
            {
                float t=k*step-lead;
                pose=direct(t,pose);
                pose.Forward=Quaternion.Euler(0,pose.TurnRate*step*Mathf.Rad2Deg,0)*pose.Forward;
                pose.Direction=new Vector2(pose.Forward.x,pose.Forward.z);
                pose.Position+=pose.Forward*pose.Speed*step;
                clock+=step;
                var (eye,target)=see(pose);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.eyes.fieldOfView=fov;
                models.All.Draw(in pose,true,clock);
                models.All.Flush();
                yield return Frames(1);
                if(t>=span*saved/frames && saved<frames) Save(label+"-"+saved++);
            }
            Debug.Log("LOOK "+label);
            game.enabled=true;
        }

        sealed class Disposer : IDisposable
        {
            internal readonly FaunaModels All;
            internal Disposer(FaunaModels all) => All=all;
            public void Dispose() => All.Dispose();
        }

        [LookView("galekite-soar")]
        static IEnumerator KiteSoar(Vector3 spot,Vector3 light)
        {
            var flank=new Vector3(light.x,0,light.z).normalized;
            var way=Quaternion.Euler(0,90,0)*flank;
            var at=Ground(spot)+Vector3.up*9;
            yield return Strip("galekite-soar",Kite(at,way),6,2,(t,p)=>{
                float turn=.22f+.10f*Mathf.Sin(t);
                p.Phase=(p.Phase+.02f)%6.283f; p.TurnRate=turn; p.Air=new Vector4(1,0,Mathf.Atan(9*turn/1.8f)*.8f,.03f);
                return p; },p=>(p.Position+flank*3.4f+way*2.0f+Vector3.up*(-1.5f),p.Position+Vector3.up*.3f),52);
        }

        [LookView("galekite-flap")]
        static IEnumerator KiteFlap(Vector3 spot,Vector3 light)
        {
            var flank=new Vector3(light.x,0,light.z).normalized;
            var way=Quaternion.Euler(0,60,0)*flank;
            var at=Ground(spot)+Vector3.up*9;
            yield return Strip("galekite-flap",Kite(at,way),.91f,3,(t,p)=>{
                p.Phase=(p.Phase+2*Mathf.PI*1.1f/60)%6.283f; p.Speed=7; p.Air=new Vector4(1,1,0,.06f);
                return p; },p=>(p.Position+flank*2.6f+way*2.9f+Vector3.up*.7f,p.Position+Vector3.up*.3f),58);
        }

        // From the ground, straight up its belly with the sun behind it.
        [LookView("galekite-sun")]
        static IEnumerator KiteSun(Vector3 spot,Vector3 light)
        {
            var eye=Ground(spot)+Vector3.up*1.7f;
            var to=light.normalized;
            var way=Vector3.Cross(Vector3.up,to).normalized;
            Debug.Log($"LOOK sun {Mathf.Asin(to.y)*Mathf.Rad2Deg:F0} degrees up");
            float far=5.2f;
            yield return Strip("galekite-sun",Kite(eye+to*far-way*1.5f,way),1.2f,.5f,(t,p)=>{
                p.Speed=0; p.Position=eye+to*far+way*((t-.6f)*2.6f); p.Phase=(p.Phase+.03f)%6.283f;
                p.Air=new Vector4(1,.1f,-Mathf.Deg2Rad*Mathf.Lerp(0,34,1-to.y)*Mathf.Sign(1),.04f); return p; },
                p=>(eye,eye+to*far+Vector3.up*.3f),46,6);
        }

        [LookView("galekite-landing")]
        static IEnumerator KiteLanding(Vector3 spot,Vector3 light)
        {
            var flank=new Vector3(light.x,0,light.z).normalized;
            var way=Quaternion.Euler(0,90,0)*flank;
            var ground=Ground(spot);
            var stand=ground;
            yield return Strip("galekite-landing",Kite(ground,way),3.4f,1,(t,p)=>{
                var landing=KiteField.Touchdown(2.2f-t);
                p.Position=stand-way*landing.back; p.Position.y=Ground(p.Position).y+landing.rise; p.Speed=0;
                p.Clearance=landing.rise; p.Leap=landing.rise>.02f?1:0; p.Air=landing.air;
                p.Phase=(p.Phase+landing.rate/60)%6.283f;
                return p; },p=>(stand+flank*5.2f+Vector3.up*1.5f,stand-way*.6f+Vector3.up*1.1f),56);
        }

        [LookView("galekite")]
        static IEnumerator KiteGround(Vector3 spot,Vector3 light)
        {
            var flank=new Vector3(light.x,0,light.z).normalized;
            var ground=Ground(spot);
            FaunaContact Sit(float turn,FaunaAct act)
            {
                var p=Kite(ground,Quaternion.Euler(0,turn,0)*flank);
                p.Leap=p.Clearance=p.Speed=0; p.Air=default; p.Act=act;
                return p;
            }
            (Vector3,Vector3) From(float side,float ahead,float up,float aim) => (ground+Quaternion.Euler(0,side,0)*flank*ahead+Vector3.up*up,ground+Vector3.up*aim);
            yield return Strip("galekite-side",Sit(90,FaunaAct.Stand),1,2,(t,p)=>p,p=>From(0,2.6f,.7f,.45f),40,1);
            yield return Strip("galekite-front",Sit(35,FaunaAct.Stand),1,2,(t,p)=>p,p=>From(0,2.2f,.6f,.45f),40,1);
            yield return Strip("galekite-perch",Sit(60,FaunaAct.Perch),1,2,(t,p)=>p,p=>From(0,2.2f,.6f,.45f),40,1);
            yield return Strip("galekite-face",Sit(50,FaunaAct.Stand),1,2,(t,p)=>p,p=>(ground+Quaternion.Euler(0,20,0)*flank*.95f+Vector3.up*.72f,ground+Quaternion.Euler(0,50,0)*flank*.30f+Vector3.up*.58f),30,1);
            yield return Strip("galekite-mantle",Sit(50,FaunaAct.Guard),3,2,(t,p)=>{ p.Graze=1; p.Soles.x=.12f; return p; },p=>From(0,3.2f,1.0f,.40f),44,4);
            yield return Strip("galekite-walk",Sit(90,FaunaAct.Walk),1.2f,1.5f,(t,p)=>{ p.Speed=.40f; p.Phase=(p.Phase+2*Mathf.PI*.40f/60/FlightMotion.Stride)%6.283f; p.Position.y=Ground(p.Position).y; return p; },
                p=>(p.Position+flank*2.8f+Vector3.up*.7f,p.Position+Vector3.up*.45f),40,6);
        }

        // A body on open ground, two cliffs of the test and the birds that find it.
        // Returns the place of the body once the clock has run on.
        static IEnumerator Feast(Vector3 at,float minutes,float beyond,Action<Vector3> laid)
        {
            var field=game.Fauna;
            field.Tick(0,false);
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            var remains=(Array)Get(field,"remains");
            object body=Activator.CreateInstance(remains.GetType().GetElementType());
            var world=game.Rotation*at;
            double x=east+world.x,z=north+world.z;
            OceanWorld.TryFloor(x,z,out float ground);
            Set(body,"pose",new FaunaContact{Id=0xfeed,Herd=0xfeed,Species=0,Scale=1,East=x,North=z,Dead=true,DeathTime=2,Direction=Vector2.up,Travel=Vector2.up,Impact=new Vector2(3,0),
                Clearance=float.PositiveInfinity,Scuffs=new Vector2[6],AgeYears=9,LifespanYears=15,Maturity=1});
            Set(body,"ground",ground); Set(body,"normal",Vector3.up);
            remains.SetValue(body,0);
            typeof(FaunaField).GetProperty("CarcassCount").SetValue(field,1);
            var kites=field.Kites;
            // Ahead of a storm they sit on their ledges. Wait for a fair hour by daylight.
            void Colonies() { for(int i=0;i<2;i++) kites.Found(new LifeSite{East=x+650-1300*i,North=z+300,Score=1,Species=FaunaKinds.Galekite,Heading=1+i}); }
            Colonies();
            for(int k=0;k<200;k++) { BinarySystem.Advance(.05); field.Tick(.05f,false); }
            for(int wait=0;wait<80;wait++)
            {
                int sits=0;
                for(int k=3;k>=0;k--) for(int i=0;i<kites.Count;i++) { kites.Probe(i,LifeClock.Now+k*300,out _,out _); if(kites.Roosts(i)) sits++; }
                if(sits==0 && SolarSystem.Surface(OceanWorld.World,x/OceanWorld.Radius,z/OceanWorld.Radius,ground,LifeClock.Now+300).Direction.y>.35f) { Debug.Log($"LOOK fair after {wait} waits of twenty minutes"); break; }
                BinarySystem.Advance(1200);
            }
            remains.SetValue(body,0);
            typeof(FaunaField).GetProperty("CarcassCount").SetValue(field,1);
            for(int i=0;i<2;i++) kites.Found(new LifeSite{East=x+650-1300*i,North=z+300,Score=1,Species=FaunaKinds.Galekite,Heading=1+i});
            for(int i=0;i<120;i++) { BinarySystem.Advance(.05); field.Tick(.05f,false); }
            if(beyond>0)
            {
                // The same table on the ridge behind.
                object table=null;
                foreach(object one in (Array)Get(kites,"tables")) if((uint)Get(one,"id")==0xfeed) table=one;
                double e=x,n=z,top=-1;
                for(int i=0;i<48;i++)
                {
                    double u=x+beyond*Math.Sin(i*.1309),v=z+beyond*Math.Cos(i*.1309),h=OceanWorld.IntactHeight(u,v);
                    if(h>top) (e,n,top)=(u,v,h);
                }
                Set(table,"east",e); Set(table,"north",n); Set(table,"ground",(float)top);
                laid(Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-east),(float)top-game.Local.Position.y,(float)(n-north)));
            }
            else laid(Quaternion.Inverse(game.Rotation)*new Vector3((float)(x-east),ground-game.Local.Position.y,(float)(z-north)));
            for(int i=0;i<minutes*60*2;i++) { BinarySystem.Advance(.5); field.Tick(.1f,false); if(i%60==0) yield return Frames(1); }
            kites.Census(out int above,out int down,out int eating);
            Debug.Log($"LOOK feast after {minutes} minutes: {kites.Count} kites in the sky, {above} in the column, {down} on the ground, {eating} eating,{kites.Laid()}");
        }

        // Bare ground well away from the ship.
        static Vector3 Clearing()
        {
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float best=float.NegativeInfinity;
            var at=Vector3.zero;
            for(int i=0;i<500;i++)
            {
                float r=34+62*((i*.618034f)%1),a=i*2.399963f,score=0;
                var p=Ground(new Vector3(r*Mathf.Sin(a),0,r*Mathf.Cos(a)));
                for(int k=0;k<9;k++)
                {
                    var w=game.Rotation*(p+(k==0?Vector3.zero:Quaternion.Euler(0,k*45,0)*Vector3.forward*(k%2==0?6:12)));
                    if(!OceanWorld.TryFloor(east+w.x,north+w.z,out float y) || y<.6f) { score-=2; continue; }
                    var h=Habitat.Sample(east+w.x,north+w.z,y,Vector3.up);
                    score-=h.Grass+.6f*h.Abundance(1);
                }
                if(Physics.CheckSphere(p+Vector3.up*3,2.5f)) score-=3;
                if(score>best) (best,at)=(score,p);
            }
            Debug.Log($"LOOK clearing {best:F1} at {at}");
            return at;
        }

        static IEnumerator Live(string label,int frames,int every,Func<int,(Vector3 eye,Vector3 target,float fov)> see)
        {
            for(int k=0;k<frames;k++)
            {
                var (eye,target,fov)=see(k);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.eyes.fieldOfView=fov;
                BinarySystem.Advance(1/30d);
                game.weather.Simulate(game,1f/30);
                game.Fauna.Tick(1f/30);
                yield return Frames(1);
                if(k%every==every-1) Save(label+"-"+k/every);
            }
        }

        [LookView("galekite-table")]
        static IEnumerator KiteTable(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            var flank=new Vector3(light.x,0,light.z).normalized;
            var at=Vector3.zero;
            var from=game.transform.position;
            var place=Clearing();
            game.transform.position=place-place.normalized*95;
            yield return Feast(place,8.5f,0,p=>at=p);
            var eye=Ground(at+flank*16+Vector3.Cross(Vector3.up,flank)*6)+Vector3.up*1.7f;
            yield return Live("galekite-table",300,60,k=>(eye,at+Vector3.up*.45f,k<180?22:40));
            // Someone walks in on them.
            game.transform.position=Ground(at+flank*24)+Vector3.up;
            yield return Live("galekite-rise",150,15,k=>(eye,at+Vector3.up*(.8f+k*.035f),44));
            game.transform.position=from;
            game.enabled=true;
        }

        [LookView("galekite-far")]
        static IEnumerator KiteFar(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            var at=Vector3.zero;
            yield return Feast(Clearing(),4.2f,1000,p=>at=p);
            var eye=Vector3.up*(Ground(spot).y+16)+spot;
            yield return Live("galekite-far",240,60,k=>(eye,at+Vector3.up*(k<120?62:75),k<60?60:k<120?22:9));
            Debug.Log($"LOOK far: {game.Fauna.Kites.Shown} kites drawn, the ridge is {(at-eye).magnitude:F0} m away, {game.Fauna.Kites.Whereabouts(0xfeed)}");
            game.enabled=true;
        }

        // Processor time of the whole sky: 40 far birds, then 12 near ones at a table.
        [LookView("galekite-cost")]
        static IEnumerator KiteCost(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            var at=Vector3.zero;
            yield return Feast(Clearing(),6.5f,0,p=>at=p);
            var field=game.Fauna;
            var models=(FaunaModels)Get(field,"models");
            foreach(bool near in new[]{false,true})
            {
                var eye=near?Ground(at+new Vector3(14,0,9))+Vector3.up*1.7f:spot+Vector3.up*30;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(near?at-eye:new Vector3(.3f,.5f,1)));
                game.eyes.fieldOfView=near?60:120;
                double least=double.MaxValue,sum=0;
                int shown=0;
                for(int k=0;k<200;k++)
                {
                    BinarySystem.Advance(1/60d);
                    field.Tick(1/60f);
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    typeof(FaunaField).GetMethod("TickKites",Instance).Invoke(field,new object[]{1/60f,true});
                    double spent=watch.Elapsed.TotalMilliseconds;
                    models.Flush();
                    shown=Math.Max(shown,field.Kites.Shown);
                    if(k>=50) { sum+=spent; least=Math.Min(least,spent); }
                    yield return Frames(1);
                }
                Debug.Log(FormattableString.Invariant($"LOOK galekite-cost {(near?"near":"far")} {shown} of {field.Kites.Count} drawn, {sum/150:F3} ms, least {least:F3} ms"));
            }
            game.enabled=true;
        }

        // The Ferndiver at its true size.
        static FaunaContact Diver(Vector3 at,Vector3 forward) => new() {
            Species=FaunaKinds.Ferndiver,Id=7,Scale=FaunaBuild.All[FaunaKinds.Ferndiver].Size,Normal=Vector3.up,Up=Vector3.up,Travel=Vector2.up,Position=at,Forward=forward,
            Direction=new Vector2(forward.x,forward.z),Maturity=1,AgeYears=5,LifespanYears=12
        };

        [LookView("ferndiver")]
        static IEnumerator DiverStills(Vector3 spot,Vector3 light)
        {
            var flank=new Vector3(light.x,0,light.z).normalized;
            var ground=Ground(spot);
            FaunaContact Stand(float turn) => Diver(ground,Quaternion.Euler(0,turn,0)*flank);
            var way=Quaternion.Euler(0,70,0)*flank;
            FaunaContact Wake(float t,FaunaContact p) { p.Vigilance=1; return p; }
            yield return Strip("ferndiver-side",Stand(82),1,2,(t,p)=>p,p=>(ground+flank*1.75f+Vector3.up*.55f,ground+Vector3.up*.33f),40,1);
            yield return Strip("ferndiver-front",Stand(25),1,2,Wake,p=>(ground+flank*1.5f+Vector3.up*.5f,ground+Vector3.up*.34f),40,1);
            yield return Strip("ferndiver-rear",Stand(150),1,2,(t,p)=>{ p.Alarm=1; p.Vigilance=1; return p; },p=>(ground+flank*1.6f+Vector3.up*.55f,ground+Vector3.up*.36f),40,1);
            yield return Strip("ferndiver-face",Stand(70),1,2,Wake,p=>(ground+way*.75f+flank*.42f+Vector3.up*.58f,ground+way*.42f+Vector3.up*.53f),26,1);
            yield return Strip("ferndiver-foot",Stand(70),1,2,(t,p)=>p,p=>(ground+way*.55f+flank*.55f+Vector3.up*.22f,ground+way*.20f+Vector3.up*.07f),26,1);
            yield return Strip("ferndiver-graze",Stand(80),2.4f,3,(t,p)=>{ p.Graze=1; p.Feeding=true; return p; },p=>(ground+flank*1.7f+Vector3.up*.5f,ground+way*.12f+Vector3.up*.28f),42,3);
            yield return Strip("ferndiver-walk",Stand(90),1.0f,1.5f,(t,p)=>{ p.Speed=.6f; p.AdvanceStride(1/60f); p.Position.y=Ground(p.Position).y; return p; },p=>(p.Position+flank*1.75f+Vector3.up*.5f,p.Position+Vector3.up*.32f),40,6);
            yield return Strip("ferndiver-bound",Stand(90),.42f,1.2f,(t,p)=>{ p.Speed=6.6f; p.Alarm=1; p.Running=true; p.AdvanceStride(1/60f); p.Position.y=Ground(p.Position).y; return p; },p=>(p.Position+flank*2.1f+Vector3.up*.5f,p.Position+Vector3.up*.32f),44,8);
        }

        // The deepest green near the ship.
        static Vector3 Thicket()
        {
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float best=-1;
            var at=Vector3.zero;
            for(int i=0;i<240;i++)
            {
                float r=20+26*((i*.618034f)%1),a=i*2.399963f;
                var p=Ground(new Vector3(r*Mathf.Sin(a),0,r*Mathf.Cos(a)));
                var w=game.Rotation*p;
                float c=FaunaField.Cover(east+w.x,north+w.z)+.5f*FaunaField.Cover(east+w.x+4,north+w.z)+.5f*FaunaField.Cover(east+w.x,north+w.z-4);
                if(Physics.CheckSphere(p+Vector3.up*.6f,.5f)) c-=1;
                if(c>best) (best,at)=(c,p);
            }
            Debug.Log($"LOOK thicket {best:F2} at {at}");
            return at;
        }

        // A gap in the green with ferns close on every side and none in the line of sight.
        static Vector3 Edge(Vector3 way)
        {
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float At(Vector3 p) { var w=game.Rotation*p; return FaunaField.Cover(east+w.x,north+w.z); }
            float best=float.NegativeInfinity;
            var at=Vector3.zero;
            for(int i=0;i<900;i++)
            {
                float r=16+36*((i*.618034f)%1),a=i*2.399963f,score=0;
                var p=Ground(new Vector3(r*Mathf.Sin(a),0,r*Mathf.Cos(a)));
                for(int k=1;k<8;k++) score+=.35f*At(p+Quaternion.Euler(0,k*45,0)*way*4.5f);
                for(int k=0;k<10;k++) score-=.6f*At(p+way*(1.8f*k));
                if(Physics.CheckCapsule(p+Vector3.up*.7f,p+way*18+Vector3.up*1.2f,.5f)) score-=3;
                if(score>best) (best,at)=(score,p);
            }
            Debug.Log($"LOOK edge {best:F2} at {at}");
            return at;
        }

        [LookView("ferndiver-freeze")]
        static IEnumerator DiverFreeze(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            var way=new Vector3(light.x,0,light.z).normalized;
            var at=Edge(way);
            for(int i=0;i<12 && Physics.Raycast(at+Vector3.up*.5f,Quaternion.Euler(0,30*i,0)*way,19);i++) if(!Physics.Raycast(at+Vector3.up*.5f,Quaternion.Euler(0,30*i+30,0)*way,19)) { way=Quaternion.Euler(0,30*i+30,0)*way; break; }
            var eye=Ground(at+way*20)+Vector3.up*1.7f;
            var pose=Diver(at,Quaternion.Euler(0,72,0)*way);
            yield return Strip("ferndiver-freeze",pose,1.5f,2.5f,(t,p)=>{ p.Act=FaunaAct.Freeze; p.Vigilance=1; p.Attention=-1; return p; },p=>(eye,at+Vector3.up*.45f),t20,2);
            yield return Strip("ferndiver-freeze-near",pose,1.5f,2.5f,(t,p)=>{ p.Act=FaunaAct.Freeze; p.Vigilance=1; p.Attention=-1; return p; },p=>(eye,at+Vector3.up*.38f),5.2f,2);
        }
        const float t20=34;

        // The white flag from a walker's eyes, up in alarm and down at rest.
        [LookView("ferndiver-tail")]
        static IEnumerator DiverTail(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            var way=new Vector3(light.x,0,light.z).normalized;
            var at=Edge(way);
            var pose=Diver(at,Quaternion.Euler(0,105,0)*way);
            foreach(int metres in new[]{3,10})
            foreach(bool up in new[]{true,false})
            {
                var eye=Ground(at+way*metres)+Vector3.up*1.65f;
                yield return Strip($"ferndiver-tail-{metres}m-{(up?"up":"rest")}",pose,.1f,2.5f,(t,p)=>{ if(up) { p.Act=FaunaAct.Freeze; p.Alarm=p.Vigilance=1; p.Attention=-1; } return p; },p=>(eye,at+Vector3.up*.35f),60,1);
            }
        }

        // A live one, met by a walker.
        [LookView("ferndiver-dive")]
        static IEnumerator DiverDive(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            var field=game.Fauna;
            field.Tick(0,false);
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            var at=Thicket();
            var w=game.Rotation*at;
            var p=new FaunaContact{Id=77,Herd=77,Species=FaunaKinds.Ferndiver,FullScale=.5f,Scale=.5f,LifespanYears=12,PaceFactor=1,Vitality=1,Maturity=1,AgeYears=5,Born=game.EcologyTime-5*FaunaPopulation.YearSeconds};
            while(field.Count>12) typeof(FaunaField).GetMethod("Remove",Instance).Invoke(field,new object[]{field.Count-1});
            OceanWorld.TryFloor(east+w.x,north+w.z,out float ground);
            typeof(FaunaField).GetMethod("Introduce",Instance).Invoke(field,new object[]{p,east+w.x,north+w.z,ground,Vector3.up,1.2f});
            int Mine() { for(int i=0;i<field.Count;i++) if(field[i].Id==77) return i; return -1; }
            var from=game.transform.position;
            var way=Quaternion.Euler(0,40,0)*new Vector3(light.x,0,light.z).normalized;
            float far=31;
            var seen=at;
            bool gone=false;
            int shot=0;
            for(int k=0;k<30*50 && shot<14;k++)
            {
                if(!gone || far>10) far-=1.5f/30;
                var feet=Ground(at+way*far);
                game.transform.position=feet+Vector3.up;
                int i=Mine();
                if(i<0) { Debug.Log("LOOK the ferndiver is gone"); break; }
                var pose=field[i];
                if(!gone && pose.Alarm>.4f && pose.Speed>1) { gone=true; Debug.Log($"LOOK dives at {far:F1} m"); }
                if(k%30==0 || gone && pose.Speed>.3f && k%8==0) Debug.Log($"LOOK {k/30f:F1} s, walker {far:F1} m, {pose.Act} {pose.Speed:F1} m/s at {(pose.Position-at).magnitude:F1} m, brush {field.Brushed(pose.East,pose.North):F2}");
                seen=Vector3.Lerp(seen,pose.Position,.2f);
                var eye=feet+Vector3.up*1.7f+Vector3.Cross(Vector3.up,way)*.6f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(seen+Vector3.up*.3f-eye));
                game.eyes.fieldOfView=22;
                BinarySystem.Advance(1/30d);
                game.weather.Simulate(game,1f/30);
                field.Tick(1f/30);
                yield return Frames(1);
                if(!gone && k%150==149 && shot<3 || gone && k%7==0) Save("ferndiver-dive-"+shot++);
            }
            game.transform.position=from;
            game.enabled=true;
        }

        [LookView("ferndiver-walker")]
        static IEnumerator DiverWalker(Vector3 spot,Vector3 light)=>WalkerFilm(spot,light,FaunaKinds.Ferndiver);

        [LookView("reedhart-walker")]
        static IEnumerator HartWalker(Vector3 spot,Vector3 light)=>WalkerFilm(spot,light,FaunaKinds.Reedhart);

        [LookView("riftstalker-walker")]
        static IEnumerator StalkerWalker(Vector3 spot,Vector3 light)=>WalkerFilm(spot,light,FaunaKinds.Riftstalker);

        static IEnumerator WalkerFilm(Vector3 spot,Vector3 light,int species)
        {
            bool still=species!=FaunaKinds.Ferndiver;
            deadline+=400;
            game.enabled=false;
            Time.timeScale=1;
            Helmet(false);
            var field=game.Fauna;
            field.Tick(0,false);
            var plants=game.weather.GetComponent<FloraField>();
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var way=Vector3.ProjectOnPlane(light,up).normalized;
            var side=Vector3.Cross(up,way);
            var at=plants.DiverSite(way,spot);
            if(still) field.StartWatcher(at,way+side*.7f,species);
            else field.StartDiver(at,side);
            using var models=new Disposer(new FaunaModels());
            using var film=File.Create(Path.Combine(Folder,"walk.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"ear.txt")));
            using var notes=new StreamWriter(Path.Combine(Folder,"steps.txt"));
            var image=new Texture2D(1920,1080,TextureFormat.RGB24,false);
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            notes.WriteLine($"{AudioSettings.outputSampleRate} {recording} {at} {game.Sun.Direction}");
            float owed=0;
            const float dt=1f/24;
            Time.captureDeltaTime=dt;
            for(int k=0;k<312;k++)
            {
                BinarySystem.Advance(dt);
                var foot=at+way*(still?23:Mathf.Max(15,26-1.65f*k*dt));
                var w=game.Rotation*foot;
                double x=game.Latitude*OceanWorld.Radius+w.x,z=game.SurfaceAngle*OceanWorld.Radius+w.z;
                OceanWorld.TryFloor(x,z,out var ground);
                foot=Place(x,z,ground);
                // Cut out the middle of the wait, but let the animal live
                // through it with the same walker standing in the same place.
                if(k==8*24)
                {
                    notes.WriteLine("43 seconds standing still");
                    for(int tick=0;tick<43*24;tick++)
                    {
                        BinarySystem.Advance(dt);
                        field.WalkerStep(foot,dt);
                    }
                }
                game.transform.position=foot;
                var eye=foot+up*1.65f;
                game.eyes.fieldOfView=game.Settings.viewFoot;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at+up*(still?1.25f:.65f)-eye,up));
                game.weather.Simulate(game,dt);
                plants.Refresh(false);
                var p=field.WalkerStep(foot,dt);
                models.All.Look(game.eyes);
                models.All.Draw(in p,true,20+k*dt);
                models.All.Flush();
                notes.WriteLine($"{k} {(foot-p.Position).magnitude:F2} {p.Act} {p.Speed:F2} {p.Vigilance:F2} {field.Brushed(p.East,p.North):F3} {p.Position:F2} sight={FaunaSight.See(in p,p.Focus,0):F2} reverse={p.Reverse:F2} trust={p.Trust:F2}");
                yield return Frames(1);
                if(recording)
                {
                    owed+=AudioSettings.outputSampleRate*dt;
                    int n=(int)owed/1024*1024;
                    owed-=n;
                    using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                    if(n>0 && AudioRenderer.Render(buffer))
                        foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                }
                Grab(image);
                var frame=image.EncodeToJPG(91);
                film.Write(frame,0,frame.Length);
            }
            if(recording) AudioRenderer.Stop();
            Time.captureDeltaTime=0;
            game.enabled=true;
        }
    }
}
