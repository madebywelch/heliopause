using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Stage the aim so that walking doesn't change which pile the next tap takes.
        static void PickupOne(Tool item)
        {
            var pile=Activator.CreateInstance(typeof(Expedition).GetField("aimedPile",Instance).FieldType,true);
            Set(pile,"Data",new DroppedPile { Stacks=new[]{ItemStack.Of(item)} });
            Set(game,"aimedPile",pile);
            Call(game,"TakePile");
        }

        [LookView("pickup-destination")]
        static IEnumerator PickupDestination(Vector3 spot,Vector3 light)
        {
            yield return VisorStage();
            SunBetween(.55f,1);
            var start=game.Hull.Side.Sill+game.Hull.Side.Out*16;
            Place(start,Mathf.Atan2(-start.x,-start.z)*Mathf.Rad2Deg);
            yield return Frames(60);
            var iron=Stuff.Lump(Matter.Iron,.75f).Item;
            foreach(bool wide in new[]{false,true})
            {
                Resize(wide?2560:1920,1080);
                typeof(Hands).GetProperty("OnPad").SetValue(game.Hands,wide);
                yield return Frames(10);
                string box=wide?"yard":null;
                game.Collected(iron,box,false);
                game.Collected(iron,box,false);
                yield return Frames(4);
                Save(wide?"pickup-box":"pickup-pack");
            }
        }

        [LookView("pickup-feed")]
        static IEnumerator PickupFeed(Vector3 spot,Vector3 light)
        {
            yield return VisorStage();
            SunBetween(.55f,1);
            var side=game.Hull.Side;
            var items=new[]{Tool.Kit,Tool.Steel,Tool.Wire,Tool.Kit,Tool.Wire,Tool.Steel,Tool.Kit,Tool.Wire};
            float prior=Time.captureDeltaTime;
            const int fps=12;
            try
            {
                Time.captureDeltaTime=1f/fps;
                foreach(bool outside in new[]{false,true})
                foreach(var (width,height) in new[]{(1920,1080),(1280,720)})
                {
                    Resize(width,height);
                    string label=$"pickup-{(outside?"ground":"cabin")}-{width}";
                    if(outside)
                    {
                        var start=side.Sill+side.Out*16;
                        Place(start,Mathf.Atan2(-start.x,-start.z)*Mathf.Rad2Deg);
                    }
                    else Stand(new Vector3(0,.05f,2),180,8);
                    yield return Frames(24);
                    // Draw or stow the lamp to see the expanded belt alongside the first receipts.
                    Press(Key.Digit1);
                    yield return Frames(2);
                    Press();
                    yield return Frames(3);
                    using var movie=Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_STILLS")=="1"?null:File.Create(Path.Combine(Folder,label+".mjpeg.txt"));
                    // Sample against the same clock that expires the receipts.
                    double startTime=Time.unscaledTimeAsDouble;
                    for(int frame=0;frame<9*fps;frame++)
                    {
                        if(frame<4*fps && frame%6==0) PickupOne(items[frame/6]);
                        if(outside ? frame<4*fps : frame%24<5) Press(Key.W);
                        else if(!outside && frame%24 is >=12 and <17) Press(Key.S);
                        else Press();
                        double next=startTime+(frame+1)/(double)fps;
                        do { yield return Frames(1); } while(Time.unscaledTimeAsDouble+1e-5<next);
                        movie?.Write(Jpeg(width,height));
                        if(frame==4*fps)
                        {
                            Save(label);
                            foreach(var row in game.Pickups) Debug.Log($"LOOK {label} {row.label}");
                        }
                    }
                    Debug.Log($"LOOK {label} remaining {game.Pickups.Count}");
                }
            }
            finally
            {
                Press();
                Time.captureDeltaTime=prior;
            }
        }
    }
}
