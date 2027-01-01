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
            yield return Sync("landed");
            yield return FormParty();
            if(!IsHost)
            {
                var instruments=game.GetComponent<Instruments>();
                Act(CrewAction.Board,host);
                yield return Wait("Iron at the captain's clearing",()=>crew.Visiting && instruments.StarterRock(out _));
                Act(CrewAction.Return,guest);
                yield return Wait("Iron back at the guest's clearing",()=>!crew.Visiting && instruments.StarterRock(out _));
            }
            yield return Sync("complete");
        }
    }
}
