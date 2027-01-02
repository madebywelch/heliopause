using System;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // One ship at her berth between the dunes, as the game itself drew it. The
    // picture comes with the depth behind every pixel, so that a camera can move
    // a little in front of it. Tools/Title/bake.sh makes both files.
    public sealed class TitlePlate : IDisposable
    {
        // The lens that took it: degrees from top to bottom, width over height, metres
        // to the ship, on which the slow camera turns, and what the nearest depth means.
        public const float Aspect=3584f/1936, Berth=54, Nearest=4;
        // Swift fills a third of the opening view. Bake at this angle so the
        // windows and landing gear keep the full resolution of the picture.
        public static float Lens(ShipType ship) => ship==ShipType.Swift ? 17.4f : 37.95f;
        public static Vector2 Aim(ShipType ship) => ship==ShipType.Swift ? new(.625f,.5f) : new(.665f,.531f);

        // Height of the lens over the sand at the ship and how far it looks down.
        public const float Eye=7.2f;
        public float Fall => Ship==ShipType.Swift ? 5f : 3.8f;

        public readonly ShipType Ship;
        internal readonly Texture2D Colour, Depth;

        internal static (ResourceRequest colour,ResourceRequest depth) Request(ShipType ship) =>
            (Resources.LoadAsync<Texture2D>("Title/"+ship.Name),Resources.LoadAsync<Texture2D>("Title/"+ship.Name+"Depth"));

        // At once, for the ship that the title opens with.
        internal TitlePlate(ShipType ship) : this(ship,Resources.Load<Texture2D>("Title/"+ship.Name),Resources.Load<Texture2D>("Title/"+ship.Name+"Depth")) { }

        internal TitlePlate(ShipType ship,Texture2D colour,Texture2D depth)
        {
            (Ship,Colour,Depth)=(ship,colour,depth);
            // A missing picture is a build fault.
            if(!Colour || !Depth) throw new FileNotFoundException($"Missing Resources/Title/{ship.Name}. Run Tools/Title/bake.sh.");
        }

        public void Dispose()
        {
            Resources.UnloadAsset(Colour);
            Resources.UnloadAsset(Depth);
        }
    }
}
