using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // Prepare the saved ship for Continue. A new pilot starts in Swift.
    public static partial class Fleet
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Resume()
        {
            // Unforced editor flight replays use the original four contact patches.
            fallback=Application.isEditor && Application.isBatchMode && Chosen==null ? ShipType.Surveyor : ShipType.Kestrel;
            if(Application.isBatchMode) return;
            if(Chosen==null) Select(Journey.Available ? Journey.SavedShip : Starter);
            Debug.Log($"Title ship: {Active.Name}");
        }
    }

    // The landing site gets ready behind the title picture, one kind of work in
    // a frame, and then stands still until the player starts.
    public sealed partial class Expedition
    {
        const int Patches=25, Rehearsals=3;
        const double Opening=2;
        TitleView view;
        double warmAt;
        FloraField plants;
        // The site stands at the port of the saved flight, not at a new landing.
        bool atPort;
        // A session has begun in this scene. The next one needs a fresh scene.
        bool spent, opened, siteFirst;
        int patches, quiet, rehearsed;
        (int ready,int all) ground;

        // The picture behind the menu is up. Without one the menu shows a still.
        internal bool Pictured => view && view.Drawing;
        internal TitleView Picture => view;
        bool GroundLaid => Groundless || ground.all>0 && ground.ready==ground.all;
        bool SiteGrown => GroundLaid && quiet>=4 && patches>=Patches && Fauna.Rigged;
        // Nothing of the site moves or is drawn any more.
        internal bool SiteStands => AtTitle && (spent || SiteGrown && rehearsed>=Rehearsals);
        // The mirrors draw their first pictures here once their shaders exist.
        internal bool MayRehearse => !AtTitle || SiteStands && Pipelines.Ready;

        void Forget()
        {
            patches=quiet=rehearsed=0;
            ground=default;
        }

        void OpenPicture()
        {
            Forget();
            // The picture stays through a change of scene.
            if(TitleView.Current && TitleView.Current.Drawing)
            {
                view=TitleView.Current;
                view.Choose(Fleet.Active);
            }
            else if(Model) view=TitleView.Open(Fleet.Active);
            if(!view) return;
            // The site prepares around the cabin, where the flight begins.
            eyes.enabled=false;
        }

        void ClosePicture()
        {
            eyes.enabled=true;
            if(view) view.Leave();
            view=null;
        }

        // Prepare the site behind the menu, or as fast as the picture allows once
        // the player waits for it. The picture has a rest after any input, so a
        // slow step never answers a click.
        void PrepareSite(float dt)
        {
            bool hurry=Boarding;
            double start=Time.realtimeSinceStartupAsDouble;
            double until=start+(hurry ? .009 : 0);
            if(view)
            {
                eyes.enabled=false;
                (view.Music,view.Volume)=(Settings.music,Settings.volume);
                // What cannot be cut into small steps happens before the first
                // picture: the voices, and the first ground and plants.
                view.Waiting=!hurry && (!GroundLaid && ground.ready<3 || sounds && !sounds.Prepared);
                if(!hurry && view.Idle<.3f && view.Shown>0) return;
            }
            // Keep music and camera settings live while a pilot reads or types.
            if(!hurry && (Reading || TitleSettings || Crew?.MenuOpen==true)) return;
            if(view)
            {
                // A few steps in the dark tell whether this machine knows the shaders.
                if(!hurry && view.Shown<=0) Pipelines.Build(0);
                else if(!opened)
                {
                    opened=true;
                    if(Pipelines.Cold && !Pipelines.Ready) warmAt=Time.realtimeSinceStartupAsDouble+Opening;
                }
            }
            bool windows=Application.platform==RuntimePlatform.WindowsPlayer;
            if(!windows) WayIn.CompileUntil(Time.realtimeSinceStartupAsDouble+(hurry ? .012 : .002));
            else if(!hurry) WayIn.CompileUntil(start+.002);
            if(!hurry && Pipelines.Cold && Time.realtimeSinceStartupAsDouble<warmAt) return;
            if(hurry)
            {
                if(windows && Time.realtimeSinceStartupAsDouble>=until) return;
                way.PrepareShaders();
                if(windows)
                {
                    // Leave at least a millisecond for the site. A single Mono
                    // method can run past the deadline. Give the next turn to
                    // the site in that case, even if every method is slow.
                    double now=Time.realtimeSinceStartupAsDouble;
                    if(now>=until) return;
                    if(!siteFirst) WayIn.CompileUntil(Math.Min(now+.002,until-.001));
                    siteFirst=Time.realtimeSinceStartupAsDouble>=until;
                    if(siteFirst) return;
                }
            }
            AdvanceSite(dt,hurry,until);
            // A short site step leaves more room for the same list, with no
            // catch-up work required at reveal.
            if(windows && hurry) WayIn.CompileUntil(until);
        }

        void AdvanceSite(float dt,bool hurry,double until)
        {
            if(spent) { if(!hurry) Pipelines.Build(until); return; }
            // The heavy parts of the weather one by one, before it first runs.
            if(!weather.Fit(this)) return;
            if(!GroundLaid || patches>=Patches && quiet<4)
            {
                // Each step publishes one tile of ground at least.
                weather.Simulate(this,Mathf.Clamp(dt,.0001f,.05f));
                if(hurry && !PlantsTurn) weather.LayGround(until);
                ground=weather.Ground;
                quiet=GroundLaid && !Plants.Growing ? quiet+1 : 0;
                if(!GroundLaid || !hurry) return;
            }
            if(patches<Patches || !Fauna.Rigged)
            {
                bool more=true;
                do if(patches<Patches) Fauna.WarmLanding(ref patches); else more=Fauna.Rig();
                while(hurry && more && !Fauna.Rigged && Time.realtimeSinceStartupAsDouble<until);
                if(!hurry) return;
            }
            if(hurry || !Pipelines.Build(until+.002) || rehearsed>=Rehearsals) return;
            // Now that their shaders exist, the images that the cabin reflects.
            if(!weather.Mirrored) { weather.Simulate(this,.0001f); return; }
            // Draw the cabin a few times below the picture, which covers it. That
            // uploads its textures and builds what the list of states cannot hold.
            rehearsed++;
            weather.Simulate(this,.0001f);
            if(view) eyes.enabled=true;
        }

        // Tiles and patches share the time until the ground is complete. Both in one
        // frame would hold the picture up.
        internal bool PlantsTurn => !AtTitle || GroundLaid || (Time.frameCount&1)==1;
        FloraField Plants => plants ? plants : plants=weather.GetComponent<FloraField>();

        // Where the saved flight goes on, or false without one for this ship.
        bool StandAtPort()
        {
            if(!Journey.Available || Journey.SavedShip!=Hull) return false;
            siteSeed=Journey.Seed;
            Journey.Stand(this);
            Sun=SolarSystem.Observe(this);
            Forget();
            return atPort=true;
        }

        // Another landing in the same scene, for a new flight after a save.
        void MoveSite(uint seed)
        {
            ImpactField.Reset();
            OceanWorld.World=0;
            InOrbit=false;
            BinarySystem.Reset();
            Strata.StandingSchist=ReliefMap.Revision is 2 or 3;
            var site=LandingSite.Find(seed);
            siteSeed=seed;
            Local.Park(site);
            StopTurn(site.Pose);
            Sun=SolarSystem.Observe(this);
            MeetWeather();
            Forget();
            atPort=false;
        }

        // Reuse the fresh landing warming behind the title. A port or an
        // already played scene belongs to a previous journey.
        uint JourneySeed()
        {
            if(!LandingSite.Varied) return LandingSite.First;
            if(uint.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED"),out uint fixedSeed)) return fixedSeed;
            if(!atPort && !spent && siteSeed!=LandingSite.First) return siteSeed;
            return FreshSeed();
        }

        static uint FreshSeed() => unchecked((uint)Guid.NewGuid().GetHashCode());
    }

    public sealed partial class FaunaField
    {
        // Every animal has its meshes on the GPU. The files are read elsewhere, so
        // Rig is false while there is only waiting to do.
        internal bool Rigged => models.Opened==FaunaBuild.All.Length;
        internal (int ready,int all) Rigs => (models.Opened,FaunaBuild.All.Length);
        internal bool Rig() => models.OpenNext();
    }
}
