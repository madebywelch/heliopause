using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Heliopause
{
    // All player builders ship the same authored scene. Add the launch
    // decision to its build copy so it runs before Expedition.Awake.
    [DefaultExecutionOrder(-10000)]
    internal sealed partial class CrewServer : MonoBehaviour
    {
        CrewSession session;

#if UNITY_EDITOR
        sealed class Install : UnityEditor.Build.IProcessSceneWithReport
        {
            public int callbackOrder => 0;
            public void OnProcessScene(Scene scene,UnityEditor.Build.Reporting.BuildReport report)
            {
                if(report==null || scene.path!="Assets/Scenes/Heliopause.unity") return;
                var root=new GameObject("Crew server");
                SceneManager.MoveGameObjectToScene(root,scene);
                root.AddComponent<CrewServer>();
            }
        }
#endif

        void Awake()
        {
            if(!Application.isBatchMode || !Array.Exists(Environment.GetCommandLineArgs(),arg=>arg=="-crew-server"))
            {
                enabled=false;
                Destroy(gameObject);
                return;
            }
            foreach(var root in gameObject.scene.GetRootGameObjects())
            {
                if(root==gameObject) continue;
                root.SetActive(false);
                Destroy(root);
            }
        }

        void Start()
        {
            Application.targetFrameRate=60;
            session=new CrewSession(null);
            session.Listen();
        }

        void Update()
        {
            session.Tick();
            if(!session.Active && !session.Connecting)
            {
                Debug.LogError("Crew server stopped. "+session.Status);
                enabled=false;
                Application.Quit(1);
                return;
            }
            // No pilot runs GroundHand here. Finish the last stroke even after release.
            if(!GroundJudge.Idle) GroundJudge.Tick();
            // No DugGround renderer here to tend the block lists for late guests.
            GroundLedger.Tend();
            GroundLedger.Release();
            session.Present(Time.unscaledDeltaTime);
        }

        void OnDestroy() => session?.Dispose();
    }

    public sealed partial class CrewSession
    {
        internal void Listen()
        {
            Address="127.0.0.1";
            wasRunning=Application.runInBackground;
            Application.runInBackground=true;
            deadline=Time.unscaledTime+CrewHost.JoinTimeout;
            link=new CrewTransport();
            link.Host(Address,Port);
        }

        void OpenServer()
        {
            seed=FreshSeed();
            UseGravity(BinarySystem.DefaultGravity);
            GroundLog.Reset();
            ReliefMap.Use(ReliefMap.NewFlight);
            LandingSite.ReserveServer(0,seed);
            BinarySystem.Reset();
            sky.Start(0,Time.unscaledTimeAsDouble);
            StartReplicas();
            Debug.Log($"Crew server listening on {Address}:{Port}, pilots={Pilots.Length}");
        }
    }
}
