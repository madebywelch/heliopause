using System.Collections;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator CheckSeparateHolds()
        {
            yield return Wait("separate holds",()=>game.FreightLanded && !crew.Visiting && game.Manifest.Count==0);
            int credits=game.Manifest.Credits;
            Verify(game.Manifest.Box(crew.LocalPeer),"each captain prints a box");
            var mine=game.Manifest[0];
            yield return Wait("both boxes visible",()=>Find(Other).Mirror?[0]?.Carrier==Other);
            Verify(Find(Other).Mirror[0].Id!=mine.Id && !crew.RequestFreight(0,FreightAction.SetDown) &&
                game.Manifest[0]==mine && mine.Carrier==crew.LocalPeer,"matching slots give no permission");
            yield return Sync("separate-holds");
            Verify(game.Manifest.Restore(System.Array.Empty<Shipment>(),credits),"clear the fixture");
            yield return Wait("both holds cleared",()=>Find(Other).Mirror?.Count==0);
            yield return Sync("holds-cleared");
        }
    }
}
