using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [DefaultExecutionOrder(32000)]
        sealed class WalkingCrowd : MonoBehaviour
        {
            internal CrewDisplay display;
            internal CrewPilot[] pilots;
            void LateUpdate()
            {
                pilots[0].Frame=game.CaptureShip();
                display.Tick(pilots,pilots[0],Time.deltaTime);
                display.Crowd(Time.deltaTime);
            }
        }

        [LookView("quest-fifty")]
        static IEnumerator CrowdNames(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Resize(1920,1080);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Settings.hud=game.Settings.markers=true;
            Helmet(false);
            game.Equip(true);
            game.BeginQuests(null);
            Place(game.Hull.Side.Sill+game.Hull.Side.Out*7,135);
            yield return Frames(75);
            var start=game.transform.position;
            var direction=hud.StarterRock(out var iron)?iron-start:game.Hull.Side.Out;
            float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg-12;
            Face(yaw,6);
            var turn=Quaternion.Euler(0,yaw,0);
            void Mark(float x,PlaceKind kind,string label)
            {
                var offset=game.Rotation*(start+turn*new Vector3(x,0,32));
                game.Map.AddPlace(OceanWorld.World,game.Latitude+offset.x/OceanWorld.Radius,
                    game.SurfaceAngle+offset.z/OceanWorld.Radius,label,kind);
            }
            Mark(-16,PlaceKind.Home,"Home");
            Mark(21,PlaceKind.Ship,"Swift");
            var pilots=new CrewPilot[51];
            var mine=game.CaptureShip();
            string[] names={"Robin","Ada","Finn","Mira","Ivo","Sol","Kai","Lin","Sam","Jules"};
            var random=new System.Random(42);
            for(int i=0;i<pilots.Length;i++)
            {
                var pilot=pilots[i]=new CrewPilot { Peer=i,Leader=i==3 || i==4?0:i,Aboard=0,
                    Name=i<names.Length?names[i]:"Pilot "+i,Ship=game.Hull.Id,Heard=true,Frame=mine };
                if(i==0) continue;
                int j=i-5;
                float z=6.5f+j/10*2.2f+(float)random.NextDouble();
                float x=(j%10-4.5f)*z*.18f+(float)random.NextDouble()-.5f;
                var offset=i switch {
                    1=>new Vector3(-1.7f,0,3),2=>new Vector3(2,0,3.5f),
                    3=>new Vector3(-.9f,0,5),4=>new Vector3(3.9f,0,5.3f),
                    _=>new Vector3(x,0,z)
                };
                var frame=mine;
                frame.Lost=true; // No other hulls in the clearing.
                frame.Deck=0;
                frame.Outside=true;
                frame.Seated=false;
                frame.Feet=Ground(start+turn*offset);
                frame.Facing=turn*Quaternion.Euler(0,110+(float)random.NextDouble()*160,0);
                frame.Walking=Vector3.zero;
                frame.Stand(mine,false);
                pilot.Frame=frame;
            }
            var stage=game.gameObject.AddComponent<WalkingCrowd>();
            stage.pilots=pilots;
            stage.display=new CrewDisplay(game);
            var field=typeof(CrewSession).GetField("display",Instance);
            field.SetValue(game.Crew,stage.display);
            yield return Frames(60);
            Save("quest-fifty");
            field.SetValue(game.Crew,null);
            stage.enabled=false;
            stage.display.Dispose();
            UnityEngine.Object.Destroy(stage);
        }
    }
}
