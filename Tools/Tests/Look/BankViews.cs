#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // HELIOPAUSE_LOOK_VIEWS=home-bank. Replay terrain-tool strokes through the
    // ledger, including a control where the ground rises under both decks.
    public static partial class HomeViews
    {
        static IEnumerator Bank()
        {
            Clear();
            Ledger.Provision(0,50000);
            OceanWorld.World=3;
            float Land(double e,double n) => OceanWorld.IntactHeight(e,n);
            // Dry, rock-free shelf on Rime, uphill along the home's local Z.
            const double east=48124.6,north=3005855.3;
            const float heading=30.8f;
            var up=new Vector2(Mathf.Sin(heading*Mathf.Deg2Rad),Mathf.Cos(heading*Mathf.Deg2Rad));
            LandingSite ship=default;
            bool port=false;
            for(int q=0;q<90 && !port;q++)
            {
                float far=40+q%10*6, b=q*2.4f;
                double x=Math.Round((east+far*Math.Sin(b))/4)*4, z=Math.Round((north+far*Math.Cos(b))/4)*4;
                port=LandingSite.Survey(3,(int)x,(int)z,OceanWorld.Height(x,z),out ship,out _) && ship.Valid;
            }
            Require(port,"landing near the bank");
            game.enabled=false;
            BinarySystem.Reset(293387);
            game.Local.Park(ship);
            game.StopTurn(ship.Pose);
            game.Wear(Outfit.Cold);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            game.enabled=true;
            place(new Vector3(18,0,4),0);
            yield return frames(150);

            float level=Land(east-up.x*4.1,north-up.y*4.1);
            var plan=new HomeSite{Anchor=new HomeAnchor{World=3,East=east,North=north,Heading=heading,Level=level}};
            void Cut(float y,float radius)
            {
                plan.Plan(new Vector3(-1.5f,0,-1.5f),out double a,out double b);
                plan.Plan(new Vector3(4.5f,0,-1.5f),out double c,out double d);
                Require(GroundLedger.Submit(new GroundChange(GroundKind.Dig,GroundForm.Plane,new double3(a,level+y,b),new float3((float)(c-a),0,(float)(d-b)),radius,0,(uint)game.EcologyTime)),"the cut");
            }
            // A stroke clears three metres above its floor. The hill is higher at the back.
            Cut(0,3.2f);
            Cut(2.6f,4.37f);
            yield return frames(150);
            HomeSite home=null;
            Room(ref home,new HomeAnchor{World=3,East=east,North=north,Heading=heading,Level=level+.32f},0,1,0,0,new Dictionary<ushort,HomeKind>{[K(0,0,0,2)]=HomeKind.Door});
            yield return Settle(90);
            float original=home.Anchor.Level;
            void Measure(string label)
            {
                float peak=-100,back=-100;
                int dirt=0,buried=0;
                for(int i=-14;i<=44;i++) for(int j=-14;j<=23;j++)
                {
                    home.Plan(new Vector3(i*.1f,0,j*.1f),out double e,out double n);
                    float y=GroundLedger.Top(e,n,Land(e,n))-home.Anchor.Level;
                    if(j>=20) back=Mathf.Max(y,back);
                    if(j>14) continue;
                    peak=Mathf.Max(peak,y);
                    if(GroundLedger.Gap(e,original+.03,n)<0) buried++;
                    if(GroundLedger.Gap(e,home.Anchor.Level+.03,n)<0) dirt++;
                }
                Debug.Log($"LOOK bank {label} level={home.Anchor.Level:F5} peak={peak:F4} dirt={dirt}/1711 originalDirt={buried} back={back:F3} unsettled={home.Unsettled}");
            }
            Measure("before");
            void Pour(float z,float h)
            {
                plan.Plan(new Vector3(-1.5f,0,z),out double a,out double b);
                plan.Plan(new Vector3(4.5f,0,z),out double c,out double d);
                Require(GroundLedger.Submit(new GroundChange(GroundKind.Fill,GroundForm.Round,new double3(a,level+h,b),new float3((float)(c-a),0,(float)(d-b)),1.1f/math.tan(GroundField.Heap),.5f,(uint)game.EcologyTime)),"bank pour");
            }
            for(int i=1;i<=3;i++) { Pour(2.2f,i*.95f); yield return frames(90); Measure("pour"+i); }
            var near=game.transform.position;
            Stand(World(home,new Vector3(350,300,0)));
            yield return frames(8);
            Stand(near);
            yield return frames(140);
            Measure("return");
            var record=Journey.Portrait(game);
            record.Port=new Mooring { World=ship.World, East=ship.East, North=ship.North, Deck=ship.Deck, Pose=ship.Pose };
            var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(record));
            Require(copy.Valid(),"valid bank save");
            game.RestoreJourney(copy,copy.Now);
            Require(GroundLog.Capture()==copy.Ground,"bank strokes restored");
            yield return frames(180);
            home=Ledger.Sites.Single();
            Measure("reload");
            for(int i=1;i<=3;i++) { Pour(0,i*.95f); yield return frames(90); }
            Measure("burial");
        }
    }
}
#endif
