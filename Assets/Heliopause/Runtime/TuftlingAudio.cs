using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        sealed partial class TuftlingFlock
        {
            PocketbillAudio.Cue snow,peck;

            // Two quiet -34 LUFS contacts shared by the flock. The alarm carries alone at distance.
            void ContactAudio(Expedition game,Bird b,in FaunaContact a,float dt)
            {
                if(b.landed==0)
                {
                    var ground=Habitat.Sample(a.East,a.North,b.ground,Vector3.up);
                    float depth=game.weather.Snow?.On(a.East,a.North,b.ground,Vector3.up,ground.Rock).depth ?? 0;
                    if(Max(Hearing.Snow(ground),depth)>.5f)
                        (snow??=new(bank.transform,"TuftlingHop",6)).Play(game,a.Position);
                }
                // TuftlingMotion closes the bill at the trough of the cosine, even across bouts.
                if(a.Gaze.Bow>0 && Mathf.Floor(a.ActAge*TuftlingMotion.Beat+.5f)>Mathf.Floor((a.ActAge-dt)*TuftlingMotion.Beat+.5f))
                    (peck??=new(bank.transform,"PocketbillTamp",3)).Play(game,a.Position+a.Forward*a.Scale);
            }
        }
    }
}
