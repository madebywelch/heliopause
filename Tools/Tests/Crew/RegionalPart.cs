using System.Collections;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        // FirstPart checks the fixed bay, where regional ore marks never apply.
        IEnumerator RegionalPart()
        {
            Verify(Strata.Regional(0) && game.Poor && game.QuestPin==Quest.Iron,
                "a new journey starts with Iron on regional terrain");
            yield return Wait("landed at the regional clearing",()=>!game.Boarding && crew.Me.Frame.Landed && game.Local.Settled,240);
            if(!IsHost)
                Verify(game.GetComponent<Instruments>().StarterRock(out _),"guest has an Iron mark from the landing");
            yield return Sync("complete");
        }
    }
}
