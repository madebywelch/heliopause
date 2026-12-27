using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // Nobody needs a suit on Vesper, where most suites are flown. This mixes the
    // acid of Ochre into the sky that the game is about to read, and nothing
    // else about the place changes. The storm model puts the truth back later in
    // the same frame, so weather, rain and wind are never touched.
    [DefaultExecutionOrder(-1000)]
    public sealed class FoulAir : MonoBehaviour
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly PropertyInfo sky=typeof(Squall).GetProperty(nameof(Squall.Conditions),Any);
        static readonly FieldInfo hazard=typeof(Squall.FrontReading).GetField(nameof(Squall.FrontReading.Hazard),Any),
            acid=typeof(OchreStorms.Reading).GetField(nameof(OchreStorms.Reading.Acid),Any);
        Expedition game;

        public static void Set(Expedition game,bool foul)
        {
            if(!game.TryGetComponent<FoulAir>(out var air)) (air=game.gameObject.AddComponent<FoulAir>()).game=game;
            air.enabled=foul;
        }

        void Update() => Now(game);

        // For a check that breathes later in the frame, after the truth is back.
        public static void Now(Expedition game)
        {
            Spoil(game.weather.Airflow);
            Spoil(game.weather.LocalAir);
        }

        static void Spoil(Squall air)
        {
            object now=sky.GetValue(air), storm=hazard.GetValue(now);
            acid.SetValue(storm,.5f);
            hazard.SetValue(now,storm);
            sky.SetValue(air,now);
        }
    }
}
