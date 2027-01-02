using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Mode=Heliopause.HeldTools.ClawMode;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Everyday clothes wherever one meets them: one's own hands on the multi-tool, a friend at
    // three metres, over the rim of a pit, and in the seat of Swift.
    public static partial class LookViews
    {
        [LookView("clothes")]
        static IEnumerator Clothes(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            yield return Home();
            game.Wear(Outfit.Clothes);
            game.Pack.Reset();
            Helmet(false);
            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            foreach(int down in new[]{40,80})
            {
                Face(yaw,down);
                yield return Frames(20);
                Save("clothes-own-"+down);
            }
            Face(yaw,8);
            yield return TakeMultiTool();
            foreach(var mode in new[]{Mode.Scan,Mode.Dig})
            {
                SetMode(mode);
                Face(yaw,mode==Mode.Dig?30:8);
                yield return Frames(70);
                Save("clothes-hand-"+mode.ToString().ToLowerInvariant());
            }
            yield return Friend(Ground(game.transform.position+flat*Vector3.forward*4),flat);

            climber=Outfit.Clothes;
            yield return RimHold(spot,light);
            climber=Outfit.Field;

            yield return Home();
            game.Wear(Outfit.Clothes);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(40);
            Save("clothes-seat-eyes");
            Face(0,48);
            yield return Frames(20);
            Save("clothes-seat-down");
            var dome=game.pilot.Find("PilotHelmet").GetComponent<MeshRenderer>();
            SuitRig.SetHelmetView(dome,true);
            Vector3 On(float x,float y,float z) => game.pilot.TransformPoint(x,y,z);
            yield return Photograph("clothes-seat-side",On(.85f,1.30f,.50f),On(0,1.0f,.08f),58);
            yield return Photograph("clothes-seat-front",On(.45f,1.40f,1.0f),On(0,1.05f,0),58);
            SuitRig.SetHelmetView(dome,false);
        }

        [LookView("crew-help")]
        static IEnumerator HelpBySwift(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Resize(1920,1080);
            game.Wear(Outfit.Clothes);
            game.Pack.Reset();
            Helmet(false);
            var side=game.Hull.Side;
            float yaw=Mathf.Atan2(-side.Out.x,-side.Out.z)*Mathf.Rad2Deg;
            var flat=Quaternion.Euler(0,yaw,0);
            Place(side.Sill+side.Out*9,yaw);
            yield return Frames(60);
            yield return TakeMultiTool();
            SetMode(Mode.Dig);
            Face(yaw,9);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Settings.hud=true;
            yield return Frames(40);
            yield return Friend(Ground(game.transform.position+flat*new Vector3(-.8f,0,4)),flat,true);
        }

        // The live way of a crew mate, from the gear that is sent to the suit that is drawn.
        static IEnumerator Friend(Vector3 at,Quaternion flat,bool help=false)
        {
            var gear=game.Pack.CaptureGear(game);
            if(!gear.Valid || gear.Outfit!=Outfit.Clothes) throw new InvalidOperationException("The gear lost the clothes");
            using var display=new CrewDisplay(game);
            using var channel=new CrewGear(game.Crew,game);
            var channels=typeof(CrewSession).GetField("channels",Instance);
            var saved=channels.GetValue(game.Crew);
            var active=(IDictionary)typeof(CrewGear).GetField("active",Instance).GetValue(channel);
            var pilots=new[]{new CrewPilot{Peer=0,Heard=true},new CrewPilot{Peer=3,Heard=true}};
            foreach(var pilot in pilots) pilot.Ship=game.Hull.Id;
            var local=game.eyes.transform.Find("Hand instruments").gameObject;
            var write=CrewWire.Writer(256);
            var read=new CrewWire();
            channels.SetValue(game.Crew,new CrewReplica[]{channel});
            active[3]=gear;
            var field=typeof(CrewSession).GetField("display",Instance);
            var prior=field.GetValue(game.Crew);
            if(help)
            {
                pilots[1].Name="Kit";
                CrewHelp.Show(pilots[1],CrewHelp.Call(game.Pack.Function));
                field.SetValue(game.Crew,display);
            }
            try
            {
                foreach(var (label,turned,pitch,lens,aim,fov) in new[]
                {
                    ("front",180f,0f,new Vector3(.9f,1.45f,2.86f),new Vector3(0,.93f,0),40f),
                    ("back",0f,0f,new Vector3(-1.1f,1.5f,-2.8f),new Vector3(0,.95f,0),40f),
                    ("neck",180f,0f,new Vector3(.38f,1.62f,.85f),new Vector3(0,1.42f,0),36f),
                    ("nod",180f,45f,new Vector3(-.55f,1.66f,.75f),new Vector3(0,1.42f,0),36f),
                    ("wrist",180f,0f,new Vector3(.75f,1.35f,1.0f),new Vector3(.22f,1.12f,.32f),30f),
                    ("nape",0f,45f,new Vector3(-.4f,1.95f,-.75f),new Vector3(0,1.42f,0),36f)
                })
                {
                    var heading=flat*Quaternion.Euler(0,turned,0);
                    pilots[0].Frame=game.CaptureShip();
                    var from=pilots[0].Frame;
                    (from.Feet,from.Facing,from.Walking,from.Pitch)=(at,heading,Vector3.zero,pitch);
                    (from.Seated,from.Grounded,from.Outside)=(false,false,true);
                    CrewFrame.Body(write.Write(),ref from);
                    CrewFrame.Body(read.Read(write.Written.ToArray()),ref pilots[1].Frame);
                    pilots[1].Frame.Lost=true; // Only one ship on this stage.
                    for(int i=0;i<40;i++)
                    {
                        display.Tick(pilots,pilots[0],1f/30);
                        display.Crowd(1f/30);
                        yield return Frames(1);
                    }
                    if(help)
                    {
                        Save("crew-help");
                        yield break;
                    }
                    local.SetActive(false);
                    yield return Still("clothes-friend-"+label,at+heading*lens,at+heading*aim,game.transform.up,fov);
                    local.SetActive(true);
                }
            }
            finally
            {
                local.SetActive(true);
                if(help) field.SetValue(game.Crew,prior);
                channels.SetValue(game.Crew,saved);
            }
        }
    }
}
