using System;
using Unity.Jobs.LowLevel.Unsafe;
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
            try { RunServer(); }
            catch(Exception e)
            {
                // Never keep serving a partially restored or unwritable world.
                Debug.LogException(e);
                enabled=false;
                Application.Quit(1);
            }
        }

        void RunServer()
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
            GroundLedger.Serve();
            session.Present(Time.unscaledDeltaTime);
            GroundLog.Order.File?.Commit();
        }

        void OnDestroy()
        {
            if(session==null) return;
            if(enabled) session.Get<CrewHomes>()?.KeepServerHomes();
            session.Dispose();
            GroundLog.Order.Clear();
        }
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
            var args=Environment.GetCommandLineArgs();
            int option=Array.IndexOf(args,"-crew-ground");
            if(option>=0)
            {
                if(option+1>=args.Length || args[option+1].StartsWith("-"))
                    throw new ArgumentException("-crew-ground requires a file path");
                GroundLog.Order.File=new GroundJournal(args[option+1],seed,ReliefMap.NewFlight);
                seed=GroundLog.Order.File.Seed;
            }
            ReliefMap.Use(GroundLog.Order.File?.Terrain??ReliefMap.NewFlight);
            LandingSite.ReserveServer(0,seed);
            BinarySystem.Reset();
            sky.Start(0,Time.unscaledTimeAsDouble);
            StartReplicas();
            if(GroundLog.Order.File is GroundJournal journal)
            {
                journal.Restore();
                core.GroundAccounts=journal.Crew;
                if(!core.Restore(journal.Crew.Hashes.ToArray(),null))
                    throw new System.IO.InvalidDataException("Duplicate crew pilot");
                BinarySystem.Reset(journal.Crew.Epoch);
                sky.Start(journal.Crew.Epoch,Time.unscaledTimeAsDouble);
                Get<CrewHomes>().OpenJournal(journal);
                Debug.Log($"Crew ground seed={seed} terrain={journal.Terrain} records={GroundLog.Order.Count} cold={journal.Cold} resident order={journal.Resident} {GroundLedger.ResidentHistory()}");
            }
            Debug.Log($"Crew server listening on {Address}:{Port}, pilots={Pilots.Length}, processors={SystemInfo.processorCount}, jobWorkers={JobsUtility.JobWorkerCount}");
        }
    }
}
