using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The same bill by its parts, at one landing of each world.
        [LookView("life-bill")]
        static IEnumerator Parts(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                OceanWorld.World=world;
                game.Local.Park(LandingSite.Find(1));
                game.StopTurn(LandingSite.Current.Pose);
                yield return Frames(150);
                game.enabled=false;
                Debug.Log($"LOOK bill on {OceanWorld.Name(world)}, {game.Fauna.Count} acting: "+game.Fauna.Bill(900,1/60f));
                game.enabled=true;
            }
        }

        [LookView("life-cost")] static IEnumerator Bill(Vector3 spot,Vector3 light) => LifeCost();

        // What all the animals take of a frame beside the first landing of each
        // world, thought, posing and submission together. The log holds the numbers.
        [LookView("nature-cost")]
        static IEnumerator NatureCost(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                OceanWorld.World=world;
                game.Local.Park(LandingSite.Find(1));
                game.StopTurn(LandingSite.Current.Pose);
                game.enabled=false;
                for(int i=0;i<240;i++) { BinarySystem.Advance(1/60d); game.weather.Simulate(game,1f/60); game.Fauna.Tick(1f/60); yield return Frames(1); }
                var spent=new List<double>();
                var watch=new System.Diagnostics.Stopwatch();
                int drawn=0,most=0;
                long bytes=0;
                for(int i=0;i<900;i++)
                {
                    // Turn slowly on the spot, so that every side has its share.
                    game.eyes.transform.SetPositionAndRotation(new Vector3(0,2.4f,-14),Quaternion.Euler(0,i*.4f,0));
                    BinarySystem.Advance(1/60d);
                    game.weather.Simulate(game,1f/60);
                    long before=GC.GetAllocatedBytesForCurrentThread();
                    watch.Restart();
                    game.Fauna.Tick(1f/60);
                    spent.Add(watch.Elapsed.TotalMilliseconds);
                    bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
                    drawn+=game.Fauna.Rendered;
                    most=Mathf.Max(most,game.Fauna.Count);
                    yield return Frames(1);
                }
                spent.Sort();
                Debug.Log(FormattableString.Invariant($"LOOK cost on {OceanWorld.Name(world)}: up to {most} acting, {drawn/900f:F1} drawn, median {spent[450]:F3} ms, 95% under {spent[855]:F3}, worst {spent[899]:F3}, {bytes/900} bytes a frame"));
                game.enabled=true;
            }
        }
    }
}
