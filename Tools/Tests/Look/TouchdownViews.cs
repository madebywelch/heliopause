using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("touchdown-grass")]
        static IEnumerator TouchdownGrass(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            game.Settings.music=0;
            if(game.Hull!=ShipType.Swift || !RutChecks.SeekShoes(0,GroundBed.Kind.Grass,out var site))
                throw new System.InvalidOperationException("Need Swift over a grassy clearing");
            yield return Home();
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            groundEast=site.East;
            groundNorth=site.North;
            Morning(0,groundEast,groundNorth,26);
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",true);
            Helmet(false);
            yield return Frames(120);

            // Stand on the grass off the door side as the pilot holds descent.
            float level=game.Local.Position.y;
            void Watch(ScriptableRenderContext context,Camera camera)
            {
                if(camera!=game.eyes) return;
                var ground=Quaternion.Inverse(game.Rotation)*Vector3.up*(level-game.Local.Position.y);
                var eye=site.Pose*new Vector3(10.5f,.55f,-7.5f);
                var facing=Quaternion.Inverse(game.Rotation);
                camera.transform.SetPositionAndRotation(ground+facing*eye,facing*Quaternion.LookRotation(Vector3.up*.65f-eye));
                camera.fieldOfView=32;
            }
            var folder=Directory.CreateDirectory(Path.Combine(Folder,"landing")).FullName;
            RenderPipelineManager.beginCameraRendering+=Watch;
            try
            {
                yield return Frames(45);
                Drop(1.6f,1,site.Pose,true);
                Press(Key.C);
                int frame=0,contact=-1;
                yield return Minute("landing",4,t=>{
                    if(contact<0 && game.Local.Sprung) contact=frame;
                    if(contact>=0 && frame==contact+8)
                    {
                        Debug.Log($"LOOK landing frame {frame}, dust {game.weather.exhaust.DustCount}, speed {game.Local.ContactSpeed:F2}");
                        Save("touchdown-grass");
                    }
                    File.WriteAllBytes(Path.Combine(folder,$"foot{frame++:000}.jpg"),Jpeg());
                });
            }
            finally { RenderPipelineManager.beginCameraRendering-=Watch; }
        }
    }
}
