namespace Heliopause
{
    internal static class FreightDepot
    {
        static bool AtLandingSite(Expedition game)
        {
            var site=LandingSite.Current;
            return site.Valid && FreightRoute.Offset(game,site.East,site.North).sqrMagnitude<=CourierManifest.Reach*CourierManifest.Reach;
        }

        internal static bool Attending(Expedition game)
        {
            return game.FreightLanded && game.Crew?.Visiting!=true && AtLandingSite(game);
        }
    }
}
