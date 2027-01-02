using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Life support has its say in Update. Hold the reading until the frame is painted.
        [DefaultExecutionOrder(-32000)]
        sealed class HeldAir : MonoBehaviour
        {
            internal Expedition Ship;
            internal float Percent=100;
            void LateUpdate()
            {
                if(Percent<100) typeof(Expedition).GetProperty("OnSuit").SetValue(Ship,true);
                LookViews.Set(Ship,"suitSeconds",Convert.ToDouble(Get(Ship,"SuitCapacity"))*Percent/100);
            }
        }

        // Paints the whole visor many times in one frame, so that its share stands
        // out from a machine that does other work as well.
        sealed class VisorCost : MonoBehaviour
        {
            internal Action Paint;
            internal int Times;
            internal double Milliseconds;
            internal int Count;
            void OnGUI()
            {
                if(Event.current.type!=EventType.Repaint || Times==0) return;
                var clock=Stopwatch.StartNew();
                for(int i=0;i<Times;i++) Paint();
                Milliseconds+=clock.Elapsed.TotalMilliseconds;
                Count+=Times;
            }
        }

        static HeldAir heldAir;

        static IEnumerator VisorStage()
        {
            deadline+=1800;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=true;
            game.Settings.celsius=false;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Wear(Outfit.Field);
            yield return Home();
            Helmet(false);
            heldAir=game.gameObject.AddComponent<HeldAir>();
            heldAir.Ship=game;
            game.Pack.Reset();
            game.Pack.Store.Slots[0]=ItemStack.Of(Tool.Lamp);
            game.Pack.Store.Revision++;
            game.BeginQuests(null);
            yield return Grip(Tool.Lamp);
        }

        static IEnumerator Shoot(string label,float percent=100)
        {
            var hud=game.GetComponent<Instruments>();
            heldAir.Percent=percent;
            foreach(int h in new[]{720,1080})
            {
                Resize(h*16/9,h);
                yield return Frames(12);
                typeof(Instruments).GetField("visorPlan",Instance).SetValue(hud,
                    new QuestPlan(false,"Copper by air","",null,"","","",(false,new QuestStep("Sit down at Swift’s helm."))));
                typeof(Instruments).GetField("refreshQuest",Instance).SetValue(hud,float.PositiveInfinity);
                yield return Frames(4);
                Save($"visor-{label}-{h}");
            }
        }

        static void SunBetween(float low,float high)
        {
            for(int t=0;t<400000;t+=120)
                if(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+t).Direction.y is var y && y>low && y<high)
                {
                    BinarySystem.Advance(t);
                    return;
                }
            throw new InvalidOperationException("No such sun");
        }

        // Snow under a white sky. SnowChecks takes the game over, so it stands alone.
        [LookView("visor-print-snow")]
        static IEnumerator VisorPrintSnow(Vector3 spot,Vector3 light)
        {
            yield return VisorStage();
            Resize(1920,1080);
            yield return SnowChecks.Run(game,"snow-visor-gauge",Frames,label=>{});
            yield return Shoot("snow-100");
            yield return Shoot("snow-020",20);
        }

        // HELIOPAUSE_LOOK_VIEWS=visor-print. The walking visor by day over ferns, at
        // night and in the lit cabin, with a full, a low and a last suit, and its cost.
        [LookView("visor-print")]
        static IEnumerator VisorPrint(Vector3 spot,Vector3 light)
        {
            yield return VisorStage();
            var hud=game.GetComponent<Instruments>();
            // Noon, one step from the tallest low plant in the sun.
            SunBetween(.6f,1);
            yield return Frames(200);
            var field=game.weather.GetComponent<FloraField>();
            var inverse=Quaternion.Inverse(game.Rotation);
            var low=field.Portraits(1,Vector3.zero,70).Where(p=>(inverse*p.at).magnitude>12).OrderByDescending(p=>p.tall).ToList();
            if(low.Count==0) throw new InvalidOperationException("No plants by the ship");
            var leaf=inverse*low[0].at;
            var away=Vector3.ProjectOnPlane(-leaf,Vector3.up).normalized;
            var flat=away*-1;
            Place(leaf+away*1.7f,Mathf.Atan2(flat.x,flat.z)*Mathf.Rad2Deg);
            Face(Mathf.Atan2(flat.x,flat.z)*Mathf.Rad2Deg,14);
            yield return Frames(90);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Shoot("noon-100");
            yield return Shoot("noon-020",20);
            yield return Shoot("noon-005",5);

            // The two strengths that are a matter of taste. The old look has neither.
            const BindingFlags shared=BindingFlags.Static|BindingFlags.NonPublic;
            var curve=typeof(Instruments).GetField("VisorCurve",shared);
            var shade=typeof(Instruments).GetField("VisorShade",shared);
            if(curve!=null)
            {
                float bend=(float)curve.GetValue(null),dark=(float)shade.GetValue(null);
                foreach(var (name,amount) in new[]{("slight",3f),("strong",20f)})
                {
                    curve.SetValue(null,amount);
                    yield return Shoot("curve-"+name);
                }
                curve.SetValue(null,bend);
                foreach(var (name,amount) in new[]{("light",.68f),("dark",.97f)})
                {
                    shade.SetValue(null,amount);
                    yield return Shoot("shade-"+name);
                }
                shade.SetValue(null,dark);
            }

            // CPU and graphics time of the visor alone, 200 times over.
            heldAir.Percent=20;
            Resize(1920,1080);
            yield return Frames(30);
            var cost=game.gameObject.AddComponent<VisorCost>();
            cost.Paint=(Action)Delegate.CreateDelegate(typeof(Action),hud,typeof(Instruments).GetMethod("OnGUI",Instance));
            var timing=new FrameTiming[1];
            var gpu=new double[2];
            for(int round=0;round<6;round++)
            {
                int on=round%2;
                cost.Times=on*200;
                yield return Frames(10);
                double sum=0;
                int n=0;
                for(int i=0;i<15;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) { sum+=timing[0].gpuFrameTime; n++; }
                }
                if(n>0) gpu[on]+=sum/n/3;
            }
            Debug.Log(FormattableString.Invariant($"LOOK visor cost 1080p cpu {cost.Milliseconds/cost.Count:F4} ms gpu {(gpu[1]-gpu[0])/200:F4} ms, frame {gpu[0]:F2} to {gpu[1]:F2} ms"));
            UnityEngine.Object.Destroy(cost);
        }

        // The lit cabin behind the cards, seen from the steps and from inside.
        [LookView("visor-print-cabin")]
        static IEnumerator VisorPrintCabin(Vector3 spot,Vector3 light)
        {
            yield return VisorStage();
            SunBetween(-1,-.3f);
            var side=game.Hull.Side;
            Place(side.Sill+side.Out*6,0);
            Call(game,"RequestHatch",true);
            yield return Frames(200);
            var look=side.Sill-game.transform.position;
            float yaw=Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
            Face(yaw+24,2);
            yield return Frames(90);
            yield return Shoot("night-100");
            yield return Shoot("night-005",5);
            Place(side.Sill+side.Out*2.4f,0);
            Face(yaw+33,10);
            yield return Frames(90);
            yield return Shoot("door-100");
            Stand(new Vector3(0,.05f,2),180,4);
            yield return Frames(90);
            yield return Shoot("cabin-100");
        }
    }
}
