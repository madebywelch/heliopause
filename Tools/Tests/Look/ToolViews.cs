using System;
using System.Collections;
using UnityEngine;
using Unity.Collections;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The tools of the belt as a player meets them: at rest and at work in the hand,
    // close up from both sides, in the pack and lying on the ground.
    // HELIOPAUSE_LOOK_VIEWS=tool-builder, tool-hose, tool-monocular, tool-scanner, tool-foam,
    // tool-lamp, tool-air, tool-kit, tool-box, tool-canister or tool-refill.
    public static partial class LookViews
    {
        [LookView("oil-canister")]
        static IEnumerator OilCanister(Vector3 spot,Vector3 light) => OilTrip(false);

        [LookView("oil-crew")]
        static IEnumerator OilCrew(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var vent=game.Drill.Seep(OceanWorld.World,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
            var at=Quaternion.Inverse(game.Rotation)*new Vector3(vent.x,0,vent.y);
            var flat=Daylight();
            Place(at-flat*Vector3.forward*4,flat.eulerAngles.y);
            yield return Frames(60);
            var facing=flat*Quaternion.Euler(0,135,0);
            var stand=Ground(at-facing*new Vector3(.35f,0,1.15f));
            using var crew=new CrewSuit(game,3);
            for(int i=0;i<12;i++)
            {
                crew.Show(stand,facing,48,Vector3.zero,false,false,1/30f,outside:true);
                crew.CarryLoad(null,null,false);
                yield return Frames(1);
            }
            crew.Hold(Tool.Canister,false);
            if(!Physics.Raycast(at+Vector3.up*5,Vector3.down,out var hit,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("No ground at the seep");
            for(int i=0;i<45;i++) crew.Can.Suck(true,1/30f,hit.point,hit.normal);
            var middle=Vector3.Lerp(stand,hit.point,.5f)+Vector3.up*.56f;
            yield return Still("oil-crew",middle+facing*new Vector3(1.55f,.77f,1.05f),middle,Vector3.up,46);
        }

        [LookView("oil-pour")]
        static IEnumerator OilPour(Vector3 spot,Vector3 light) => OilTrip(true);

        [LookView("oil-crew-pour")]
        static IEnumerator OilCrewPour(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            game.Pack.Reset();
            var flat=Daylight();
            Place(spot-flat*Vector3.forward*1.85f,flat.eulerAngles.y);
            Face(flat.eulerAngles.y,8);
            yield return Frames(60);
            var facing=flat*Quaternion.Euler(0,120,0);
            var stand=Ground(spot-facing*new Vector3(.23f,0,.35f));
            game.Pack.Store.Slots[1]=ItemStack.Of(Tool.Tripod);
            game.Cutter.Deploy(Perch.Capture(game,Ground(spot),facing));
            using var crew=new CrewSuit(game,3);
            Time.captureDeltaTime=1f/30;
            using var film=System.IO.File.Create(System.IO.Path.Combine(Folder,"crew-pour.mjpeg.txt"));
            using var sound=new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(Folder,"crew-pour.pcm.txt")));
            float volume=AudioListener.volume;
            if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio");
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int frame=-30;frame<90;frame++)
                {
                    if(frame==30) game.Cutter.Tripod.Watch(3);
                    crew.Show(stand,facing,8,Vector3.zero,false,false,1/30f,outside:true);
                    crew.CarryLoad(null,null,false);
                    crew.Hold(Tool.Canister,false);
                    yield return Frames(1);
                    int n=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                    if(n==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio");
                    if(frame<0) continue;
                    foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    film.Write(Jpeg());
                    if(frame==45) Save("oil-crew-pour");
                }
            }
            finally
            {
                AudioRenderer.Stop();
                AudioListener.volume=volume;
                Time.captureDeltaTime=0;
            }
        }

        static IEnumerator OilTrip(bool pour)
        {
            yield return Home();
            Helmet(false);
            game.Pack.Reset();
            var pack=game.Pack.Store;
            var ship=game.Stores;
            var drill=game.Drill;
            var bed=drill.Finder.First;
            int before=drill.Store.Used(bed);
            var vent=drill.Seep(OceanWorld.World,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
            var at=Quaternion.Inverse(game.Rotation)*new Vector3(vent.x,0,vent.y);
            float yaw=Mathf.Atan2(-at.x,-at.z)*Mathf.Rad2Deg;
            Place(at+at.normalized*1.4f,yaw);
            yield return Frames(60);
            var can=Print.Table[Print.Row(Tool.Canister)-1].Thing;
            pack.Slots[0]=can;
            pack.Revision++;
            float empty=pack.Kg;
            yield return Grip(Tool.Canister);
            Face(yaw,54);
            yield return Frames(40);
            if(!pour)
            {
                Press(Key.E);
                yield return Frames(1);
                Press();
                yield return Frames(3);
                if(drill.Portable.Set || pack.Slots[0].Charge!=0 || !game.Cutter.FillOilOffered)
                    throw new InvalidOperationException("At the seep after E: "+game.Prompt);
            }
            Gamepad pad=null;
            Squeeze(MouseButton.Left);
            bool half=false;
            for(int i=0;i<600 && pack.Slots[0].OilLevel<1;i++)
            {
                Press();
                yield return Frames(1);
                if(half || pack.Slots[0].OilLevel<.45f) continue;
                half=true;
                if(!pour)
                {
                    Save("oil-canister-filling");
                    Squeeze(null);
                    pad=InputSystem.AddDevice<Gamepad>();
                    InputSystem.QueueStateEvent(pad,new GamepadState { rightTrigger=1 });
                }
                var saved=new JourneyRecord();
                game.Pack.Capture(saved);
                var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved));
                var wells=JsonUtility.FromJson<WellRecord>(JsonUtility.ToJson(drill.Capture()));
                var field=new PoolStore();
                if(!Inventory.ValidPack(copy) || !field.Restore(wells.Beds) ||
                    field.Used(bed)-before!=copy.Pack[0].Charge) throw new InvalidOperationException("Oil lost in snapshot");
            }
            if(pad!=null)
            {
                Debug.Log($"LOOK trigger {game.Hands.OnPad} at {pack.Slots[0].Charge} g: {game.Prompt}");
                // Return to mouse before disconnecting the active pad would pause the game.
                InputSystem.QueueStateEvent(pad,new GamepadState());
                Squeeze(MouseButton.Left);
                Press();
                yield return Frames(2);
                InputSystem.RemoveDevice(pad);
            }
            Squeeze(null);
            Press();
            yield return Frames(4);
            if(!pour) Save("oil-canister-full");
            Face(yaw,12);
            yield return Frames(40);
            int slot=ship.Room(Tool.Canister);
            if(!half || drill.Store.Used(bed)-before!=ItemStack.OilCapacity || Mathf.Abs(pack.Kg-empty-16.6f)>.001f ||
                !Items.Move(pack,0,pack.Revision,ship,slot,ship.Revision) ||
                !Items.Move(ship,slot,ship.Revision,pack,0,pack.Revision) || pack.Slots[0].Charge!=ItemStack.OilCapacity)
                throw new InvalidOperationException($"Oil trip failed, vent {vent}, oil {pack.Slots[0].Charge}, ship slot {slot}");
            Debug.Log($"LOOK canister {pack.Slots[0].Charge} g on return, {drill.Store.Used(bed)-before} g taken");
            if(!pour) yield break;

            pack.Slots[1]=ItemStack.Of(Tool.Tripod);
            pack.Revision++;
            yield return Grip(Tool.Canister);
            Face(yaw,3);
            yield return Frames(30);
            var eye=game.eyes.transform;
            var forward=Vector3.ProjectOnPlane(eye.forward,Vector3.up).normalized;
            var hole=Ground(game.transform.position+forward*1.15f);
            game.Cutter.Deploy(Perch.Capture(game,hole,Quaternion.LookRotation(-forward)));
            yield return Frames(45);
            var tripod=game.Cutter.Tripod;
            string prompt=game.Cutter.AimDrill(new Ray(eye.position,(tripod.Lip-eye.position).normalized));
            if(prompt==null || !prompt.Contains("83 g")) throw new InvalidOperationException("Pour aim failed "+prompt);
            game.Cutter.UseDrill();
            for(int i=0;i<120 && tripod.PourTime>.53f;i++) yield return Frames(1);
            if(tripod.PourTime<.25f) throw new InvalidOperationException("No pour");
            Save("oil-pour");
            var snapshot=new JourneyRecord();
            game.Pack.Capture(snapshot);
            var restored=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(snapshot));
            if(!Inventory.ValidPack(restored) || restored.Pack[1].Charge!=100 ||
                restored.Pack[0].Charge+83!=drill.Store.Used(bed)-before)
                throw new InvalidOperationException("Oil lost pouring into tripod");
            Debug.Log($"LOOK pour {restored.Pack[0].Charge} g left, {restored.Pack[1].Charge} mL in tripod");
        }

        // The whole job as a player sees it, thirty pictures a second: carry it to the
        // oil, fill it, let go and look up.
        [LookView("oil-canister-film")]
        static IEnumerator OilCanisterFilm(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            game.Pack.Reset();
            // Somebody else stands in the sun with one.
            var flat=Daylight();
            Place(spot-flat*Vector3.forward*9,flat.eulerAngles.y);
            yield return Frames(60);
            using(var crew=new CrewSuit(game,3))
            {
                var stand=Ground(spot);
                var facing=flat*Quaternion.Euler(0,150,0);
                for(int i=0;i<12;i++)
                {
                    crew.Show(stand,facing,0,Vector3.zero,false,false,1/30f,outside:true);
                    crew.CarryLoad(null,null,false);
                    crew.Hold(Tool.Canister,false);
                    yield return Frames(1);
                }
                var middle=stand+Vector3.up*.9f;
                yield return Still("oil-canister-crew",middle+facing*new Vector3(1.9f,.35f,1.5f),middle,Vector3.up,48);
            }

            var pack=game.Pack.Store;
            var vent=game.Drill.Seep(OceanWorld.World,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
            var at=Quaternion.Inverse(game.Rotation)*new Vector3(vent.x,0,vent.y);
            float yaw=Mathf.Atan2(-at.x,-at.z)*Mathf.Rad2Deg;
            Place(at+at.normalized*3.2f,yaw);
            yield return Frames(60);
            pack.Slots[0]=ItemStack.Of(Tool.Canister);
            pack.Revision++;
            yield return Grip(Tool.Canister);
            Time.captureDeltaTime=1f/30;
            // All pictures in one file. ffmpeg -f mjpeg -r 30 reads it.
            using var film=System.IO.File.Create(System.IO.Path.Combine(Folder,"oil-film.mjpeg.txt"));
            int shot=0, begun=-1, full=-1, there=-1;
            for(;shot<400 && (full<0 || shot<full+60);shot++)
            {
                var gap=at-game.transform.position;
                gap.y=0;
                if(there<0 && gap.magnitude<1.5f) there=shot;
                if(full<0 && pack.Slots[0].OilLevel>=1) full=shot;
                float down=there<0?0:Mathf.SmoothStep(0,1,(shot-there)/22f)*(full<0?1:1-Mathf.SmoothStep(0,1,(shot-full-12)/25f));
                Face(yaw,10+44*down);
                bool fill=there>=0 && shot>there+30 && full<0;
                if(fill && begun<0) begun=shot;
                Squeeze(fill?MouseButton.Left:null);
                if(there<0) Press(Key.W); else Press();
                yield return Frames(1);
                film.Write(Jpeg());
            }
            Squeeze(null);
            Press();
            Debug.Log($"LOOK canister film {shot} pictures, there {there}, fill {begun} to {full}, {pack.Slots[0].Charge} g");
        }

        static byte[] Jpeg(int width=1280,int height=720)
        {
            var source=GameViewTarget();
            var small=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(source,small,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(source,small);
            var prior=RenderTexture.active;
            RenderTexture.active=small;
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,width,height),0,0);
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(small);
            var bytes=image.EncodeToJPG(90);
            UnityEngine.Object.Destroy(image);
            return bytes;
        }

        [LookView("tool-builder")]
        static IEnumerator ToolBuilder(Vector3 spot,Vector3 light) => ToolSheet("tool-builder",Tool.Builder,spot);

        [LookView("tool-hose")]
        static IEnumerator ToolHose(Vector3 spot,Vector3 light) => ToolSheet("tool-hose",Tool.Mover,spot);

        [LookView("tool-monocular")]
        static IEnumerator ToolMonocular(Vector3 spot,Vector3 light) => ToolSheet("tool-monocular",Tool.Monocular,spot);

        [LookView("scanner-glass")]
        static IEnumerator ScannerGlass(Vector3 spot,Vector3 light) => ToolSheet("scanner-glass",Tool.Detector,spot,true);

        [LookView("tool-scanner")]
        static IEnumerator ToolScanner(Vector3 spot,Vector3 light) => ToolSheet("tool-scanner",Tool.Detector,spot);

        [LookView("foam-porthole")]
        static IEnumerator FoamPorthole(Vector3 spot,Vector3 light) => ToolSheet("foam-porthole",Tool.Foam,spot);

        [LookView("tool-foam")]
        static IEnumerator ToolFoam(Vector3 spot,Vector3 light) => ToolSheet("tool-foam",Tool.Foam,spot);

        [LookView("box-night")]
        static IEnumerator BoxNight(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            game.Pack.Stow();
            game.Pack.Store.Slots[0]=ItemStack.Of(Tool.Lamp);
            game.Pack.Store.Revision++;
            Helmet(false);
            game.GetComponent<Instruments>().enabled=true;
            for(int t=0;t<400000;t+=120)
                if(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+t).Direction.y<-.28f)
                {
                    BinarySystem.Advance(t);
                    break;
                }
            var flat=Daylight();
            float yaw=flat.eulerAngles.y;
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            if(!game.Manifest.Box(game.FreightPeer)) throw new InvalidOperationException("no box in the hand");
            var job=game.Manifest.CarriedBy(game.FreightPeer);
            for(int i=0;i<Shipment.Most;i++)
                if(job.Take(Stuff.Lump(Matter.Copper,.6f))!=1) throw new InvalidOperationException("cannot fill box");
            Face(yaw,19);
            yield return Frames(100);
            Save("box-night");
        }

        [LookView("lamp-switch")]
        static IEnumerator LampSwitch(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            game.Pack.Store.Slots[0]=ItemStack.Of(Tool.Lamp);
            game.Pack.Store.Revision++;
            Helmet(false);
            game.GetComponent<Instruments>().enabled=true;
            for(int t=0;t<400000;t+=120)
                if(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+t).Direction.y is >-.14f and <-.09f)
                {
                    BinarySystem.Advance(t);
                    break;
                }
            var flat=Daylight();
            float yaw=flat.eulerAngles.y;
            Place(spot-flat*Vector3.forward*6,yaw);
            yield return Frames(60);
            yield return Grip(Tool.Lamp);
            Face(yaw,18);
            Time.captureDeltaTime=1f/30;
            yield return Frames(105);
            using var film=System.IO.File.Create(System.IO.Path.Combine(Folder,"lamp.mjpeg.txt"));
            yield return Minute("lamp",4,t=>
            {
                int frame=Mathf.RoundToInt(t*30);
                if(frame is 30 or 78) Press(Key.E);
                else Press();
                if(frame==55) Save("lamp-off");
                film.Write(Jpeg());
            });
        }

        [LookView("tool-lamp")]
        static IEnumerator ToolLamp(Vector3 spot,Vector3 light) => ToolSheet("tool-lamp",Tool.Lamp,spot);

        [LookView("tool-air")]
        static IEnumerator ToolAir(Vector3 spot,Vector3 light) => ToolSheet("tool-air",Tool.Cartridge,spot);

        [LookView("tool-kit")]
        static IEnumerator ToolKit(Vector3 spot,Vector3 light) => ToolSheet("tool-kit",Tool.Kit,spot);

        // In the hand, on the ground empty and full, and the building crate on the back of a climber.
        [LookView("tool-box")]
        static IEnumerator ToolBox(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            game.Pack.Stow();
            Helmet(false);
            var sun=SolarSystem.Observe(game).Direction;
            float yaw=Mathf.Atan2(-sun.x,-sun.z)*Mathf.Rad2Deg+40;
            var flat=Quaternion.Euler(0,yaw,0);
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            if(!game.Manifest.Box(game.FreightPeer)) throw new InvalidOperationException("no box in the hand");
            var job=game.Manifest.CarriedBy(game.FreightPeer);
            Face(yaw,12);
            yield return Frames(80);
            Save("tool-box-rest");
            while(job.Filled<50) if(job.Take(Stuff.Lump(Matter.Copper,.6f))==0) break;
            Face(yaw,24);
            yield return Frames(30);
            Save("tool-box-work");
            var hud=game.GetComponent<Instruments>();
            var mount=game.eyes.transform.Find("Hand instruments").gameObject;
            hud.enabled=false;
            mount.SetActive(false);

            var full=FreightCase.Build(null);
            FreightCase.Condition(full,job);
            var bare=FreightCase.Build(null);
            FreightCase.Condition(bare,Shipment.EmptyBox());
            foreach(var (box,x) in new[]{(full,4.2f),(bare,4.9f)})
                box.SetPositionAndRotation(Ground(spot+flat*new Vector3(x,0,0))+Vector3.up*.18f,flat*Quaternion.Euler(0,24,0));
            var seen=.5f*(full.position+bare.position);
            yield return Still("tool-box-ground",seen+flat*new Vector3(-.35f,.85f,-1.35f),seen,Vector3.up,42);
            UnityEngine.Object.Destroy(full.gameObject);
            UnityEngine.Object.Destroy(bare.gameObject);

            var load=new LadderLoad();
            load.Show(game,game.Feet.LoadRig,null,null,Tool.Kit,true,1,true);
            var spine=game.Feet.Spine;
            foreach(var (name,way) in new[]{("behind",new Vector3(.45f,.25f,-1)),("beside",new Vector3(1,.15f,-.25f))})
                yield return Still("tool-kit-back-"+name,spine.TransformPoint(new Vector3(0,.3f,-.3f)+way.normalized*.95f),spine.TransformPoint(new Vector3(0,.3f,-.3f)),Vector3.up,42);
            load.Dispose();
            hud.enabled=true;
            mount.SetActive(true);
        }

        // In the hand, on the ground and on the back of a climber.
        [LookView("tool-canister")]
        static IEnumerator ToolCanister(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            var can=ItemStack.Of(Tool.Canister);
            can.Charge=ItemStack.OilCapacity*.6;
            game.Pack.Store.Slots[0]=can;
            game.Pack.Store.Revision++;
            var flat=Daylight();
            float yaw=flat.eulerAngles.y;
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            yield return Grip(Tool.Canister);
            Face(yaw,24);
            yield return Frames(60);
            Save("tool-canister-rest");
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            var mount=game.eyes.transform.Find("Hand instruments").gameObject;
            mount.SetActive(false);

            var (mesh,finish)=game.Tools.Real(Tool.Canister);
            var thing=new GameObject("Canister on the ground");
            thing.AddComponent<MeshFilter>().sharedMesh=mesh;
            thing.AddComponent<MeshRenderer>().sharedMaterials=finish;
            thing.transform.SetPositionAndRotation(Ground(spot+flat*new Vector3(4.5f,0,0))+Vector3.up*.476f,flat*Quaternion.Euler(0,205,0));
            var seen=thing.transform.TransformPoint(0,-.2f,0);
            foreach(var (name,way) in new[]{("front",new Vector3(-.75f,.4f,-1)),("back",new Vector3(.9f,.5f,-.8f))})
                yield return Still("tool-canister-"+name,seen+flat*way.normalized*1.05f,seen,Vector3.up,42);
            UnityEngine.Object.Destroy(thing);

            var load=new LadderLoad();
            load.Show(game,game.Feet.LoadRig,null,null,Tool.Canister,true,1,true);
            var spine=game.Feet.Spine;
            foreach(var (name,way) in new[]{("behind",new Vector3(.45f,.25f,-1)),("beside",new Vector3(1,.15f,-.25f))})
                yield return Still("tool-canister-back-"+name,spine.TransformPoint(new Vector3(0,.2f,-.3f)+way.normalized*1.1f),spine.TransformPoint(new Vector3(0,.2f,-.3f)),Vector3.up,42);
            load.Dispose();
            hud.enabled=true;
            mount.SetActive(true);
        }

        // In the hand like any tool, then half way into the glass of the socket on board.
        [LookView("tool-refill")]
        static IEnumerator ToolRefill(Vector3 spot,Vector3 light)
        {
            yield return ToolSheet("tool-refill",Tool.FoamCharge,spot);
            var filler=game.Foam.Filler;
            var plate=Array.Find(game.Model.GetComponentsInChildren<Transform>(true),t=>t.name=="Foam socket");
            if(!plate) throw new InvalidOperationException("no foam socket on board");
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=plate.position-plate.forward*.8f-Vector3.up*1.2f;
            motor.enabled=true;
            game.Pack.Stow();
            filler.Reserve=6;
            game.GetComponent<Instruments>().enabled=false;
            yield return Frames(60);
            var way=typeof(FoamFiller).GetField("push",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            foreach(var (name,at) in new[]{("above",.12f),("half",.5f)})
            {
                way.SetValue(filler,at);
                yield return Frames(1);
                var head=plate.TransformPoint(.1f,.17f,-.05f);
                yield return Still("tool-refill-"+name,head+plate.rotation*new Vector3(-.16f,.16f,-.42f),head,Vector3.up,42);
            }
            game.GetComponent<Instruments>().enabled=true;
        }

        static IEnumerator ToolSheet(string label,Tool tool,Vector3 spot,bool inHandOnly=false)
        {
            yield return Home();
            game.Pack.Reset();
            if(game.Pack.Store.Holds(tool)==0) { game.Pack.Store.Slots[0]=ItemStack.Of(tool); game.Pack.Store.Revision++; }
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            // The sun over the left shoulder, so both runs stand in the same light.
            var sun=SolarSystem.Observe(game).Direction;
            float yaw=Mathf.Atan2(-sun.x,-sun.z)*Mathf.Rad2Deg+40;
            var flat=Quaternion.Euler(0,yaw,0);
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            // Spare air is in the hand only while it runs into the suit.
            if(tool==Tool.Cartridge) typeof(Inventory).GetField("transferEnd",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(game.Pack,Time.time+600);
            else yield return Grip(tool);
            Face(yaw,8);
            yield return Frames(60);
            if(label=="foam-porthole")
            {
                game.Pack.Store.Slots[game.BeltTool(tool)].Charge=Items.Can*.5;
                hud.enabled=false;
                yield return Frames(10);
                Save(label);
                hud.enabled=true;
                yield break;
            }
            Save(label+"-rest");
            Face(yaw,30);
            yield return Frames(30);
            if(tool is Tool.Mover or Tool.Foam) Squeeze(MouseButton.Left);
            if(tool==Tool.Detector) Squeeze(MouseButton.Right);
            for(int i=0;i<75;i++) { Face(yaw+i*.2f,30); Press(); yield return Frames(1); }
            Save(label+"-work");
            Squeeze(null);
            Press();
            if(inHandOnly) yield break;
            Face(yaw,0);
            yield return Frames(60);

            hud.enabled=false;
            // Off the camera, so that the lens can walk round hand and tool as they are.
            var mount=game.eyes.transform.Find("Hand instruments");
            var (at,turn)=(mount.localPosition,mount.localRotation);
            float size=mount.localScale.x;
            mount.SetParent(null,true);
            var other=game.eyes.transform.Find("Left hand");
            if(other) other.SetParent(mount,true);
            var middle=tool==Tool.Mover?new Vector3(-.03f,.09f,.09f):new Vector3(0,.09f,.07f);
            float away=tool==Tool.Mover?.62f:.44f;
            foreach(var (name,way) in new[]{("left",new Vector3(-1,.35f,-.25f)),("right",new Vector3(1,.35f,.1f)),("front",new Vector3(-.55f,.3f,1)),("back",new Vector3(-.45f,.55f,-1)),("under",new Vector3(.8f,-.55f,.55f))})
                yield return Still(label+"-"+name,mount.TransformPoint(middle+way.normalized*away),mount.TransformPoint(middle),Vector3.up,42);
            if(other) other.SetParent(game.eyes.transform,true);
            mount.gameObject.SetActive(false);
            mount.SetParent(game.eyes.transform,true);
            mount.SetLocalPositionAndRotation(at,turn);
            mount.localScale=Vector3.one*size;

            // The same mesh on the ground, as a maker's tray and a box show it.
            var (mesh,finish)=game.Tools.Real(tool);
            long triangles=0;
            for(int i=0;i<mesh.subMeshCount;i++) triangles+=mesh.GetIndexCount(i)/3;
            Debug.Log($"LOOK {label} triangles {triangles} vertices {mesh.vertexCount} finishes {finish.Length} bounds {mesh.bounds.min*1000:F0} {mesh.bounds.max*1000:F0}");
            var thing=new GameObject("Tool on the ground");
            thing.AddComponent<MeshFilter>().sharedMesh=mesh;
            thing.AddComponent<MeshRenderer>().sharedMaterials=finish;
            var ground=Ground(spot+flat*new Vector3(4.5f,0,0));
            thing.transform.rotation=flat*Quaternion.Euler(0,60,-90);
            thing.transform.position=ground+Vector3.up*(mesh.bounds.max.x+.004f);
            var seen=thing.transform.TransformPoint(mesh.bounds.center);
            yield return Still(label+"-ground",seen+flat*new Vector3(-.12f,.62f,-.72f),seen,Vector3.up,40);
            UnityEngine.Object.Destroy(thing);
            mount.gameObject.SetActive(true);
            hud.enabled=true;

            Press(Key.Tab); yield return Frames(3); Press();
            yield return Frames(50);
            Save(label+"-pack");
            Press(Key.Tab); yield return Frames(3); Press();
            yield return Frames(20);
        }
    }
}
