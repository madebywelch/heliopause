#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // The sea against the ship. HELIOPAUSE_LOOK_VIEWS=dry-shots stands the owner's
    // The hull where it floated in shots 11 to 13, at the same second of the sea clock.
    // Compiled beside the game by Look/render.sh.
    public static partial class DryChecks
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static Expedition game;
        static Func<int,IEnumerator> frames;
        static Action<string> save;
        static string only;

        // Keep the familiar station when the bed clears both ends of the
        // hull and the swimmer off the beam. Survey before the first drop.
        internal static double SeaStation(int preferred=2800)
        {
            OceanWorld.World=0;
            var survey=new System.Random(17);
            for(int i=0;i<40000;i++)
            {
                int north=i==0 ? preferred : survey.Next(1,2000000);
                if(OceanWorld.ChartHeight(0,north)<-35 && OceanWorld.ChartHeight(0,north-18)<-35 &&
                    OceanWorld.ChartHeight(0,north+18)<-35 && OceanWorld.ChartHeight(30,north)<-6)
                {
                    Debug.Log($"LOOK Vesper {ReliefMap.Revision} sea north {north}, bed {OceanWorld.ChartHeight(0,north):F1} m");
                    return north/OceanWorld.Radius;
                }
            }
            throw new InvalidOperationException($"No deep channel on Vesper {ReliefMap.Revision}");
        }

        struct Stance
        {
            internal string name;
            internal double latitude, longitude, epoch;
            internal float height, clock;
            internal Vector3 velocity, eye;
            internal Quaternion attitude, look;
        }

        static readonly Stance[] Shots={
            new(){ name="0011", latitude=.0327580272326856, longitude=.029321864873869345, epoch=58.651531804353,
                height=-.1453430950641632f, clock=82896.6484375f, velocity=new(-1.0098525285720825f,-.5102343559265137f,.5130890607833862f),
                attitude=new(.01640884019434452f,.0014073370257392526f,-.08544029295444489f,.9962071776390076f),
                eye=new(-.5574016571044922f,1.6634999513626099f,10.75700569152832f),
                look=new(-.17918790876865387f,-.0645521879196167f,.01178350392729044f,-.9816241264343262f) },
            new(){ name="0012", latitude=.03275443585050203, longitude=.029323724859500962, epoch=64.61782021448016,
                height=-.3790762424468994f, clock=82902.6171875f, velocity=new(-1.146115779876709f,.3568607270717621f,.4957013726234436f),
                attitude=new(-.0059157609939575195f,.00037135908496566117f,.06263063848018646f,.9980191588401794f),
                eye=new(-.5574016571044922f,1.6634999513626099f,10.75700569152832f),
                look=new(-.17918790876865387f,-.0645521879196167f,.01178350392729044f,-.9816241264343262f) },
            new(){ name="0013", latitude=.0327484683754204, longitude=.029326668272621873, epoch=74.6994988694787,
                height=-.8640245199203491f, clock=82912.703125f, velocity=new(-.884931743144989f,-.03483845293521881f,.5290046334266663f),
                attitude=new(.021012796089053154f,.0005108063924126327f,-.02429550513625145f,.9994838237762451f),
                eye=new(-.5572779178619385f,1.6634999513626099f,10.756989479064941f),
                look=new(-.1775105595588684f,-.06512908637523651f,.011774323880672455f,-.981890857219696f) }
        };

        public static IEnumerator Run(Expedition owner,string views,Func<int,IEnumerator> step,Action<string> picture)
        {
            // The camera hangs anywhere, also a hand above the deck.
            Sightlines.Culling=false;
            (game,only,frames,save)=(owner,views,step,picture);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.enabled=false;
            if(Wanted("dry-shots")) yield return Shoot();
            if(Wanted("dry-checks")) yield return Check();
        }

        static bool Wanted(string view) => only=="dry" || Array.IndexOf(only.Split(','),view)>=0;

        static void Call(object on,string name,params object[] with) => on.GetType().GetMethod(name,Any).Invoke(on,with);

        // Between two known moments the hull is carried along a smooth path, so
        // water that takes seconds to run over a deck has had those seconds.
        static void Stand(in Stance s,float ahead)
        {
            double latitude=s.latitude+s.velocity.x*ahead/OceanWorld.Radius;
            double longitude=s.longitude+s.velocity.z*ahead/OceanWorld.Radius;
            game.Local.ManualEntry(latitude,longitude,s.height,s.velocity);
            game.StopTurn(s.attitude);
            game.weather.Airflow.Follow(s.clock+ahead,0,OceanWorld.Point(latitude,longitude));
            BinarySystem.Reset(s.epoch+ahead);
        }

        static void Settle(float dt)
        {
            Call(game.Local,"Surface",game);
            Call(game.Local,"Waterplane",game,Vector3.zero);
            game.weather.Simulate(game,dt);
        }

        static IEnumerator Shoot()
        {
            const float Lead=6, Step=1/30f;
            foreach(var shot in Shots)
            {
                float bed=OceanWorld.ChartHeight(shot.latitude*OceanWorld.Radius,shot.longitude*OceanWorld.Radius);
                if(!(bed<shot.height-OpenOcean.Draft))
                    throw new InvalidOperationException($"Shot {shot.name} over bed {bed} on Vesper {ReliefMap.Revision}");
                game.eyes.transform.SetPositionAndRotation(shot.eye,shot.look);
                game.eyes.fieldOfView=64;
                for(int i=Mathf.RoundToInt(Lead/Step);i>=0;i--)
                {
                    Stand(shot,-(i+1)*Step);
                    Settle(Step);
                    yield return frames(1);
                }
                Survey(shot.name);
                // The clock stands while exposure and clouds gather.
                Time.timeScale=0;
                yield return frames(40);
                save("shot-"+shot.name);
                Time.timeScale=1;
            }
        }

        // How far the open sea would stand above the bow deck, were there no ship.
        static void Survey(string label)
        {
            var sea=new SeaState();
            var air=game.weather.Airflow;
            sea.Sample(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,air,air.SeaTime);
            var pose=game.Rotation;
            var up=Quaternion.Inverse(pose)*Vector3.up;
            string text="";
            for(float z=15.75f;z>=11.5f;z-=.25f)
            {
                text+=$"\nDRY {label} z {z:F2} ";
                for(float x=-3.5f;x<=3.51f;x+=.5f)
                {
                    float y=.3f;
                    for(int k=0;k<4;k++)
                    {
                        var p=pose*new Vector3(x,y,z);
                        y+=(sea.Surface(p)-game.Local.Position.y-OpenOcean.Draft-p.y)/up.y;
                    }
                    text+=FormattableString.Invariant($"{y,6:F2}");
                }
            }
            Debug.Log($"LOOK sea level in ship metres, port to starboard{text}");
        }
    }
}
#endif
