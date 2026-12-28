using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // Launch with the ship of the saved flight, so that Continue finds its ship
    // already standing where it was left.
    public static partial class Fleet
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Resume()
        {
            if(!Application.isBatchMode && Chosen==null && Journey.Available) Select(Journey.SavedShip);
        }
    }

    // The landing site gets ready behind the title picture, one kind of work in
    // a frame, and then stands still until the player starts.
    public sealed partial class Expedition
    {
        const int Patches=25, Rehearsals=3;
        // Seconds with a ship before she is read ahead, and before the site goes on.
        // The menu itself opens with a shorter rest, and a machine that knows the
        // shaders needs hardly any.
        const double Look=1, Browse=3.5, Opening=2, Known=.5;
        TitleView view;
        ShipType chosen;
        double chosenAt=double.NegativeInfinity;
        FloraField plants;
        // The site stands at the port of the saved flight, not at a new landing.
        bool atPort;
        // A session has begun in this scene. The next one needs a fresh scene.
        bool spent, opened;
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
            chosen=null;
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
            double until=Time.realtimeSinceStartupAsDouble+(hurry ? .009 : 0);
            if(view)
            {
                eyes.enabled=false;
                (view.Music,view.Volume)=(Settings.music,Settings.volume);
                // What cannot be cut into small steps happens before the first
                // picture: the voices, and the first ground and plants.
                view.Waiting=!hurry && (!GroundLaid && ground.ready<3 || sounds && !sounds.Prepared);
                if(!hurry && view.Idle<.3f && view.Shown>0) return;
                // A few steps in the dark tell whether this machine knows the shaders.
                if(!hurry && view.Shown<=0) Pipelines.Build(0);
                else if(!opened)
                {
                    opened=true;
                    if(Pipelines.Cold && !Pipelines.Ready) chosenAt=Time.realtimeSinceStartupAsDouble-Browse+Opening;
                }
            }
            // Whoever goes through the ships is about to press again. A shader that this
            // machine has not met holds the picture for up to seconds, so all of that
            // waits, and a longer look at another ship is the time to read her.
            double now=Time.realtimeSinceStartupAsDouble, look=now-chosenAt, rest=Pipelines.Cold ? Browse : Known;
            if(!hurry && (look<rest || PreviewShip!=Fleet.Active))
            {
                if(PreviewShip!=Fleet.Active && look>Math.Min(Look,rest)) ShipPack.Ahead.Fetch(PreviewShip,now+.002,false);
                // She brings a site of her own, but the shaders and the animals are for
                // every ship. Shaders that have to be compiled take longest, so they lead.
                if(look<rest || SiteStands || Pipelines.Cold && !Pipelines.Build(until)) return;
            }
            if(hurry) Pipelines.Hurry();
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
            var site=LandingSite.Find(seed);
            siteSeed=seed;
            Local.Park(site);
            StopTurn(site.Pose);
            Sun=SolarSystem.Observe(this);
            MeetWeather();
            Forget();
            atPort=false;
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
