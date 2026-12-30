using UnityEngine;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // A moving visitor just inside the bird's sight. Use the ordinary
        // cue and let the flock decide whether to break off its trip.
        internal void ApproachBill(FaunaContact bird)
        {
            cueCount=0;
            var way=bird.Gaze.Facing*1.5f;
            Notice(new FaunaCue{Kind=FaunaCueKind.Person,East=bird.East+way.x,North=bird.North+way.y,
                Height=height+(game.Rotation*bird.Position).y+1.5f});
        }
    }
}
