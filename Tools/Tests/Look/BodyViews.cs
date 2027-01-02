using System;
using System.Collections;
using System.IO;
using UnityEditor;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The man under the suit in the real game: his face in the sun and in cabin
    // light, all of him from every side, at work in every seat, and what he sees
    // of himself. "body" takes all, or name some: body-face, body-whole, body-walk,
    // body-eyes, body-helm, body-trike, body-rover, body-mirror, body-crew, body-suit.
    // Run body-lap alone aboard Kestrel for seated suit contact checks,
    // body-grip for the builder, body-crewlook for a guest beside Swift, body-turn for a walking turn, body-pivot for a standing turn,
    // body-fit aboard Dray for the collar, or body-swap to check the rail.
    public static partial class LookViews
    {
        static void Strip(Transform figure,Outfit outfit)
        {
            if(figure) PilotBody.Wear(figure,outfit);
        }

        // Sample both sides of the actual dressed mesh in seat coordinates. The
        // bumpy knee caps, cuffs and fingers do not fill their bounding boxes.
        static void CheckLap(Transform pilot,string wearer,string hand)
        {
            const int width=320,depth=540; // One sample per square millimetre.
            var lap=new float[width*depth];
            var glove=new float[lap.Length];
            var sleeve=new float[lap.Length];
            Array.Fill(lap,float.NegativeInfinity);
            Array.Fill(glove,float.PositiveInfinity);
            Array.Fill(sleeve,float.PositiveInfinity);
            // One triangle in seat millimetres: the top of the lap, or the underside of what lies on it.
            void Draw(float[] onto,Vector3 a,Vector3 b,Vector3 c)
            {
                int x0=Math.Max(0,Mathf.CeilToInt(Math.Min(a.x,Math.Min(b.x,c.x))));
                int x1=Math.Min(width-1,Mathf.FloorToInt(Math.Max(a.x,Math.Max(b.x,c.x))));
                int z0=Math.Max(0,Mathf.CeilToInt(Math.Min(a.z,Math.Min(b.z,c.z))));
                int z1=Math.Min(depth-1,Mathf.FloorToInt(Math.Max(a.z,Math.Max(b.z,c.z))));
                b-=a;
                c-=a;
                float area=b.x*c.z-b.z*c.x;
                if(Math.Abs(area)<1e-5f) return;
                for(int z=z0;z<=z1;z++)
                for(int x=x0;x<=x1;x++)
                {
                    float u=((x-a.x)*c.z-(z-a.z)*c.x)/area;
                    float v=((z-a.z)*b.x-(x-a.x)*b.z)/area;
                    if(u<0 || v<0 || u+v>1) continue;
                    float y=a.y+b.y*u+c.y*v;
                    int at=z*width+x;
                    onto[at]=onto==lap?Math.Max(onto[at],y):Math.Min(onto[at],y);
                }
            }
            Vector3 Seen(Vector3 p) => new Vector3(hand=="Left"?-p.x:p.x,p.y,p.z)*1000;
            var digits=new float[ManModel.Digits][];
            if(wearer==nameof(Outfit.None))
            {
                // The man is one skin on many joints. Its first joint says what a triangle belongs to.
                int side=hand=="Left"?-1:1, first=ManModel.Of(side,0);
                for(int d=0;d<digits.Length;d++) Array.Fill(digits[d]=new float[lap.Length],float.PositiveInfinity);
                var man=ManModel.Get();
                var bones=Array.Find(pilot.GetComponentsInChildren<SkinnedMeshRenderer>(true),r => r.name=="Man body").bones;
                var place=new Matrix4x4[bones.Length];
                for(int i=0;i<bones.Length;i++) place[i]=pilot.worldToLocalMatrix*bones[i].localToWorldMatrix*Matrix4x4.Translate(-man.Pivot[i]);
                foreach(var part in ((ManModel.Part[][])Get(man,"bodies"))[0])
                {
                    var points=new Vector3[part.At.Length];
                    for(int i=0;i<points.Length;i++)
                    {
                        var w=part.Weights[i];
                        Vector3 Moved(int bone,float share) => share*place[bone].MultiplyPoint3x4(part.At[i]);
                        points[i]=Seen(Moved(w.boneIndex0,w.weight0)+Moved(w.boneIndex1,w.weight1)+Moved(w.boneIndex2,w.weight2)+Moved(w.boneIndex3,w.weight3));
                    }
                    for(int i=0;i<part.Faces.Length;i+=3)
                    {
                        int bone=part.Weights[part.Faces[i]].boneIndex0-first;
                        var onto=bone is ManModel.Thigh or ManModel.Shin?lap:bone is ManModel.Fore or ManModel.Roll?sleeve:bone>=ManModel.Hand && bone<ManModel.Thigh?glove:null;
                        if(onto==null) continue;
                        Vector3 a=points[part.Faces[i]], b=points[part.Faces[i+1]], c=points[part.Faces[i+2]];
                        Draw(onto,a,b,c);
                        if(bone>=ManModel.Finger && bone<ManModel.Thigh) Draw(digits[(bone-ManModel.Finger)/3],a,b,c);
                    }
                }
            }
            else foreach(var piece in pilot.Find("Suit").GetComponentsInChildren<MeshFilter>(true))
            {
                bool thigh=piece.name==hand+"Leg" || piece.name==hand+"Shin";
                var onto=thigh?lap:piece.name==hand+"Glove"?glove:piece.name==hand+"Forearm"?sleeve:null;
                if(onto==null) continue;
                var into=pilot.worldToLocalMatrix*piece.transform.localToWorldMatrix;
                using var mesh=MeshUtility.AcquireReadOnlyMeshData(piece.sharedMesh);
                var data=mesh[0];
                using var vertices=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
                data.GetVertices(vertices);
                var points=vertices;
                for(int i=0;i<points.Length;i++) points[i]=Seen(into.MultiplyPoint3x4(points[i]));
                for(int s=0;s<data.subMeshCount;s++)
                {
                    using var corners=new NativeArray<int>(data.GetSubMesh(s).indexCount,Allocator.Temp);
                    data.GetIndices(corners,s);
                    for(int i=0;i<corners.Length;i+=3) Draw(onto,points[corners[i]],points[corners[i+1]],points[corners[i+2]]);
                }
            }
            float gloveGap=float.PositiveInfinity,sleeveGap=float.PositiveInfinity;
            for(int i=0;i<lap.Length;i++)
            {
                gloveGap=Math.Min(gloveGap,glove[i]-lap[i]);
                sleeveGap=Math.Min(sleeveGap,sleeve[i]-lap[i]);
            }
            string line=$"LAP {wearer} {hand} glove {gloveGap:F2} mm, sleeve {sleeveGap:F2} mm";
            for(int d=0;d<digits.Length && digits[d]!=null;d++)
            {
                float gap=float.PositiveInfinity;
                for(int i=0;i<lap.Length;i++) gap=Math.Min(gap,digits[d][i]-lap[i]);
                line+=$", {new[]{"index","middle","ring","little","thumb"}[d]} {gap:F2}";
            }
            // A finger must actually touch the padding. Neither it nor the cuff may enter it.
            if(!(gloveGap>=0 && gloveGap<=3 && sleeveGap>=0 && float.IsFinite(sleeveGap))) Debug.LogError(line);
            else Debug.Log(line);
        }

        static void CheckSwap()
        {
            static void Check(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException("Suit exchange: "+message);
            }
            var store=game.Closet;
            var bag=game.Pack.Store;
            var turn=game.eyes.transform.rotation;
            game.SpendAir(123);
            double field=game.CrewSuitSeconds;
            const double cold=814.25;
            store.Slots[2].Charge=cold;
            void Worn(Outfit outfit,double air)
            {
                Check(game.Outfit==outfit && game.CrewSuitSeconds==air && !game.Dressing,"wrong suit or air on the same input");
                Check(game.eyes.transform.rotation==turn,"camera turned");
                foreach(var suit in new[]{Outfit.Field,Outfit.Cold,Outfit.Cabin})
                {
                    int count=suit==outfit?1:0;
                    foreach(var slot in store.Slots) if(slot.Item==Outfits.Item(suit)) count+=slot.Count;
                    foreach(var slot in bag.Slots) if(slot.Item==Outfits.Item(suit)) count+=slot.Count;
                    Check(count==1,$"{count} copies of {suit}");
                }
                var before=game.Pack.CaptureGear(game);
                using var wire=new MemoryStream();
                before.Write(new BinaryWriter(wire));
                wire.Position=0;
                Check(before.Valid && CrewGear.State.Read(new BinaryReader(wire),out var after) && before.Same(after),"gear did not round trip");
            }
            Check(!game.ChangeInto(store,-1) && !game.ChangeInto(bag,bag.Slots.Length-1,true),"invalid choice accepted");
            Worn(Outfit.Field,field);
            for(int i=0;i<3;i++)
            {
                Check(game.ChangeInto(store,2) && store.Slots[2].Charge==field,"lost field tank");
                Worn(Outfit.Cold,cold);
                Check(game.ChangeInto(store,2) && store.Slots[2].Charge==cold,"lost cold tank");
                Worn(Outfit.Field,field);
            }
            Check(game.ChangeInto(store,0),"cabin suit refused");
            Worn(Outfit.Cabin,Outfits.Of(Outfit.Cabin).Tank);
            Check(game.ChangeInto(store,0) && game.ChangeInto(store,1),"free hanger refused");
            Worn(Outfit.Clothes,0);
            Check(game.ChangeInto(store,1),"failed to take field suit back");
            Worn(Outfit.Field,field);
            int slot=bag.Room(Inventory.Tool.ColdSuit,Inventory.BeltSize);
            Check(Items.Move(store,2,store.Revision,bag,slot,bag.Revision),"failed to pack a suit");
            game.ChangeInto(bag,slot,true);
            Worn(Outfit.Cold,cold);
            var save=Journey.Portrait(game);
            Check(save.Worn==1+(int)Outfit.Cold && save.Suit==cold && save.Closet[2].Empty &&
                save.Pack[slot].Item==Inventory.Tool.FieldSuit && save.Pack[slot].Charge==field,"inconsistent save");
            game.ChangeInto(bag,slot,true);
            Worn(Outfit.Field,field);

            // An isolated remote closet. Exercise the real replica reader without
            // opening a socket. Only the keeper can complete one outstanding trade.
            using var channel=new CrewClosets(game.Crew,game);
            Check(Items.Move(bag,slot,bag.Revision,store,2,store.Revision),"return cold suit to the closet");
            var rail=new SuitCloset(game,game.transform,default,0,store,false) { Ship=4 };
            var wanted=store.Slots[2];
            var offered=ItemStack.Of(Inventory.Tool.FieldSuit);
            offered.Charge=field;
            bool Ask() => channel.Ask(rail,2,wanted,offered);
            Verdict Reply(int peer,byte serial,bool ok)
            {
                using var wire=new MemoryStream();
                var w=new BinaryWriter(wire);
                w.Write((byte)2); // Answer
                w.Write(game.Crew.LocalPeer);
                w.Write(serial);
                w.Write(ok);
                CrewGear.State.Write(w,ok?wanted:default);
                wire.Position=0;
                return channel.Receive(peer,new BinaryReader(wire));
            }
            Check(Ask() && !Ask() && Reply(3,1,true)==Verdict.Ignored && Reply(4,2,true)==Verdict.Ignored && channel.Waiting,"foreign or stale answer accepted");
            Check(Reply(4,1,false)==Verdict.Applied && !channel.Waiting,"keeper refusal");
            Worn(Outfit.Field,field);
            Check(Ask(),"second request");
            channel.Left(4);
            Check(!channel.Waiting && Reply(4,2,true)==Verdict.Ignored,"late answer after departure");
            Check(Ask(),"third request");
            store.Slots[2]=offered;
            Check(Reply(4,3,true)==Verdict.Applied && !channel.Waiting,"keeper acceptance");
            Worn(Outfit.Cold,cold);
            Check(Reply(4,3,true)==Verdict.Ignored,"duplicate answer accepted");
            UnityEngine.Object.Destroy(rail.Root.gameObject);
            Debug.Log("SWAP PASS closet, empty hanger, bag, charges, counts, save, gear packets, owner, refusal, departure, replay");
        }

        // The suit lies in Swift's hold. What an old journey left on her rack goes there
        // with its air, and on and off again makes neither a second suit nor none.
        static IEnumerator HoldSuits()
        {
            static void Check(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException("Swift hold: "+what);
            }
            Check(game.Hull==ShipType.Swift,"use Swift");
            Board(new(-.2f,.05f,-2.75f),0,0);
            yield return Frames(60);
            var bag=game.Pack.Store;
            var hold=game.Stores;
            const Inventory.Tool suit=Inventory.Tool.CabinSuit, scope=Inventory.Tool.Monocular;
            int Suits() => (game.Outfit==Outfit.Cabin?1:0)+bag.Holds(suit)+hold.Holds(suit)+game.Closet.Holds(suit);
            Check(Suits()==1 && hold.Holds(suit)==1 && game.Closet.Empty,"a new journey has one suit in the hold");

            // A full hold sends the suit to the pack, and what fits nowhere stays saved.
            var old=Journey.Portrait(game);
            old.Port=new Mooring { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius, North=game.SurfaceAngle*OceanWorld.Radius, Deck=game.Local.Position.y, Pose=game.Rotation };
            old.Poor=true;
            old.Worn=1+(int)Outfit.Clothes;
            Array.Clear(old.Pack,0,old.Pack.Length);
            // With the belt taken the pack has 20 places for 24 places of gear.
            for(int i=0;i<Inventory.BeltSize;i++) old.Pack[i]=ItemStack.Of(scope);
            for(int i=0;i<old.Stores.Length;i++) old.Stores[i]=ItemStack.Of(scope);
            Array.Clear(old.Closet,0,old.Closet.Length);
            old.Closet[0]=ItemStack.Of(suit);
            old.Closet[0].Charge=77.5;
            for(int i=3;i<old.Closet.Length;i++) old.Closet[i]=ItemStack.Of(Inventory.Tool.Cartridge);
            old.Closet[23]=ItemStack.Of(Inventory.Tool.ColdSuit);
            var folder=Path.Combine(Application.temporaryCachePath,"swift-hold-"+Guid.NewGuid().ToString("N"));
            var disk=new JourneyStore(folder);
            Check(disk.Write(old),disk.Problem);
            game.RestoreJourney(new JourneyStore(folder).Latest);
            int Bottles() => bag.Holds(Inventory.Tool.Cartridge)+hold.Holds(Inventory.Tool.Cartridge)+game.Closet.Holds(Inventory.Tool.Cartridge);
            int Cold() => bag.Holds(Inventory.Tool.ColdSuit)+hold.Holds(Inventory.Tool.ColdSuit)+game.Closet.Holds(Inventory.Tool.ColdSuit);
            Board(new(-.2f,.05f,-2.75f),0,0);
            yield return Frames(60);
            int at=Array.FindIndex(bag.Slots,s=>s.Item==suit);
            Check(at>=0 && bag.Slots[at].Charge==77.5 && Suits()==1,"old suit and its air");
            Check(Bottles()==20 && Cold()==1 && !game.Closet.Empty,$"gear without room waits: {Bottles()} bottles, {Cold()} cold suit, {game.Closet.Used} left");
            // RestoreJourney bypasses Journey.Resume, so Portrait still lacks the saved port.
            var migrated=Journey.Portrait(game);
            migrated.Port=old.Port;
            Check(disk.Write(migrated),disk.Problem);
            hold.Clear();
            yield return Frames(60);
            Check(game.Closet.Empty && Bottles()==20 && Cold()==1 && Suits()==1,"the rest follows into free places");
            Directory.Delete(folder,true);

            // On from the hold, off into it, through the window a player uses.
            bag.Clear();
            hold.Clear();
            hold.Slots[0]=ItemStack.Of(suit);
            hold.Revision++;
            yield return Frames(2);
            yield return Tap(Key.Tab);
            Check(game.Pack.Open && game.Pack.Beside==hold,"Tab opens the hold");
            game.Pack.Use(game,Inventory.SlotCount);
            Check(game.Outfit==Outfit.Cabin && hold.Empty && Suits()==1 && !game.Pack.Open,"put on from the hold");
            yield return Tap(Key.Tab);
            double air=game.SuitSeconds;
            Check(game.TakeOff() && game.Outfit==Outfit.Clothes && hold.Slots[0].Item==suit && hold.Slots[0].Charge==air && Suits()==1,"taken off into the hold");
            Layer(true);
            yield return Frames(4);
            Save("swift-hold-suit");
            Layer(false);
            yield return Tap(Key.Tab);
            Debug.Log("HOLD PASS new journey, full hold, old rack, on and off");
        }

        // The handle occupies a 34 x 43 x 112 mm box in the grip frame, the battery
        // below it 66 x 46 x 83 mm.
        // Measure the closest sleeve vertex against that box, including the cuff.
        static float HandleMargin(Transform grip,MeshFilter sleeve)
        {
            float gap=float.PositiveInfinity;
            var into=grip.worldToLocalMatrix*sleeve.transform.localToWorldMatrix;
            using var mesh=MeshUtility.AcquireReadOnlyMeshData(sleeve.sharedMesh);
            using var vertices=new NativeArray<Vector3>(mesh[0].vertexCount,Allocator.Temp);
            mesh[0].GetVertices(vertices);
            foreach(var point in vertices)
            {
                var p=into.MultiplyPoint3x4(point)*1000;
                float margin=Math.Max(Math.Max(Math.Abs(p.x)-17,Math.Abs(p.z)-21.5f),Math.Abs(p.y)-56);
                float pack=Math.Max(Math.Max(Math.Abs(p.x)-33,Math.Abs(p.z-7.5f)-41.5f),Math.Abs(p.y+81)-23);
                gap=Math.Min(gap,Math.Min(margin,pack));
            }
            return gap*grip.lossyScale.x;
        }

        // Both edges of the live lettering must fit to the right of the aiming point.
        static float ReadoutHeight(MeshFilter card)
        {
            var bounds=card.sharedMesh.bounds;
            float Edge(float x)
            {
                var lo=game.eyes.WorldToViewportPoint(card.transform.TransformPoint(x,bounds.min.y,0));
                var hi=game.eyes.WorldToViewportPoint(card.transform.TransformPoint(x,bounds.max.y,0));
                if(lo.x<=.5f || hi.x<=.5f || lo.x>=1 || hi.x>=1 || lo.y<=0 || hi.y>=1 || lo.z<=0 || hi.z<=0) return 0;
                return hi.y-lo.y;
            }
            return Math.Min(Edge(bounds.min.x),Edge(bounds.max.x));
        }

        static IEnumerator BuilderGrip(float yaw)
        {
            game.Wear(Outfit.Field);
            yield return Tap(Key.Digit8);
            var mount=game.eyes.transform.Find("Hand instruments");
            var grip=mount.Find("Right grip");
            var card=mount.Find("Builder/Part in hand").GetComponent<MeshFilter>();
            var wrist=game.Feet.RightWrist;
            var elbow=wrist.parent;
            var sleeve=elbow.Find("Right sleeve axis/RightForearm").GetComponent<MeshFilter>();
            foreach(var outfit in new[]{Outfit.Field,Outfit.Cold,Outfit.Cabin})
            {
                game.Wear(outfit);
                foreach(var (state,key,view) in new[]{("stand",Key.None,64),("crouch",Key.LeftCtrl,64),
                    ("wheel",Key.Q,64),("narrow",Key.None,50),("wide",Key.None,85)})
                {
                    if(view!=64 && outfit!=Outfit.Field) continue;
                    game.Settings.viewFoot=view;
                    if(key==Key.None) Press(); else Press(key);
                    yield return Frames(32);
                    foreach(var pitch in new[]{-65,0,20,45,60,75,85})
                    {
                        Face(yaw,pitch);
                        yield return Frames(4);
                        // Walking resets the arm in Update. The tool takes it in LateUpdate.
                        yield return new WaitForEndOfFrame();
                        var id=$"grip-{outfit}-{state}-{pitch}";
                        if(game.Tools.Current!=Inventory.Tool.Builder || !grip.GetComponent<MeshRenderer>().enabled ||
                            game.Build.Wheel.Open!=(key==Key.Q) || game.Feet.Crouched!=(key==Key.LeftCtrl))
                            throw new InvalidOperationException($"Missed builder pose {id}");
                        var lower=wrist.position-elbow.position;
                        float socket=1000*Vector3.Distance(wrist.position,grip.TransformPoint(ToolGrip.Cuff));
                        float bend=Vector3.Angle(grip.forward,lower);
                        float angle=Vector3.Angle(lower,elbow.parent.position-elbow.position);
                        float gap=HandleMargin(grip,sleeve);
                        // The wheel deliberately lowers the display. Otherwise its text
                        // stays in view and occupies at least 5% of the picture height.
                        float height=ReadoutHeight(card);
                        string line=$"GRIP {id} socket {socket:F2} mm, wrist {bend:F1}, elbow {angle:F1}, sleeve margin {gap:F1} mm, display {100*height:F1}%";
                        if(!(socket<1 && bend<80 && angle>35 && gap>0 && float.IsFinite(gap) && (height>.05f || key==Key.Q))) Debug.LogError(line);
                        else Debug.Log(line);
                        if(pitch!=85 && !(outfit==Outfit.Field && view==64 && pitch is 0 or 45)) continue;
                        Save(id);
                        if(key==Key.Q || view!=64) continue;
                        var body=game.transform;
                        var centre=elbow.parent.position+body.forward*.18f-body.up*.08f;
                        var from=centre+body.right*1.24f+body.forward*.45f;
                        // Observe the same pose. The hand must stay with the arm when the camera moves.
                        mount.SetParent(null,true);
                        Helmet(true);
                        try { yield return Still(id+"-side",from,centre,body.up,52); }
                        finally { Helmet(false); mount.SetParent(game.eyes.transform,true); }
                    }
                    Press();
                    yield return Frames(16);
                }
            }
        }

        // Play a working crewmate at a fixed spot so each lens sees the same
        // gesture. CrewDisplay chooses the suit, arms and grip as it does live.
        // A friend in the cabin suit outside, hood shut, as the crew and the crowd draw him.
        static IEnumerator Hood(Vector3 at,float yaw)
        {
            game.Wear(Outfit.Cabin);
            yield return Frames(32);
            var gear=game.Pack.CaptureGear(game);
            gear.Outfit=Outfit.Cabin;
            gear.VisorNeeded=true;
            using var display=new CrewDisplay(game);
            using var channel=new CrewGear(game.Crew,game);
            var channels=typeof(CrewSession).GetField("channels",Instance);
            var saved=channels.GetValue(game.Crew);
            ((IDictionary)typeof(CrewGear).GetField("active",Instance).GetValue(channel))[3]=gear;
            var pilots=new[]{new CrewPilot{Peer=0,Heard=true},new CrewPilot{Peer=3,Heard=true}};
            foreach(var pilot in pilots) pilot.Ship=game.Hull.Id;
            channels.SetValue(game.Crew,new CrewReplica[]{channel});
            var local=game.eyes.transform.Find("Hand instruments").gameObject;
            try
            {
                var heading=Quaternion.Euler(0,yaw,0);
                var face=at+Vector3.up*1.57f;
                foreach(var (name,eye,fov) in new[]{("front",new Vector3(.25f,.03f,1.05f),34f),("side",new Vector3(.95f,.06f,.45f),34f),("whole",new Vector3(.9f,.05f,2.6f),42f),("crowd",new Vector3(3,.3f,26),3.2f),("away",new Vector3(3,.3f,26),24f)})
                {
                    pilots[0].Frame=game.CaptureShip();
                    var from=pilots[0].Frame;
                    (from.Feet,from.Facing,from.Walking,from.Seated,from.Grounded,from.Outside,from.Pitch)=(at,heading,Vector3.zero,false,false,true,0);
                    pilots[1].Frame=from;
                    game.enabled=false;
                    game.eyes.transform.SetPositionAndRotation(face+heading*eye,Quaternion.LookRotation(-(heading*eye)));
                    for(int i=0;i<90;i++)
                    {
                        display.Tick(pilots,pilots[0],1f/30);
                        display.Crowd(1f/30);
                        yield return Frames(1);
                    }
                    if(name=="front" && GameObject.Find("Crew 3")?.GetComponentInChildren<BubbleHelmet>()?.Head.enabled!=true)
                        throw new InvalidOperationException("No face in the hood.");
                    if(name=="crowd" && GameObject.Find("Crew 3")) throw new InvalidOperationException("The crowd does not draw him.");
                    local.SetActive(false);
                    game.suit.gameObject.SetActive(false);
                    if(name is "crowd" or "away")
                    {
                        // The crowd is only there in a frame that draws it.
                        game.eyes.transform.rotation=Quaternion.LookRotation(face-Vector3.up*(name=="away"?.5f:0)-game.eyes.transform.position);
                        game.eyes.fieldOfView=fov;
                        for(int i=0;i<60 || ShaderUtil.anythingCompiling;i++)
                        {
                            display.Tick(pilots,pilots[0],1f/30);
                            display.Crowd(1f/30);
                            yield return Frames(1);
                        }
                        Save("body-hood-"+name);
                        game.suit.gameObject.SetActive(true);
                        continue;
                    }
                    yield return Still("body-hood-"+name,face+heading*eye,name=="whole"?face-Vector3.up*.35f:face,Vector3.up,fov);
                }
            }
            finally
            {
                local.SetActive(true);
                game.suit.gameObject.SetActive(true);
                game.enabled=true;
                channels.SetValue(game.Crew,saved);
            }
            // The own figure, which keeps its single parts.
            var me=game.transform.position+Vector3.up*1.57f;
            yield return Photograph("body-hood-own",me+game.transform.forward*1.1f+game.transform.right*.3f,me,34,true);
        }

        static IEnumerator CrewLook(Vector3 at,float yaw)
        {
            game.Wear(Outfit.Field);
            yield return Tap(Key.Digit8);
            yield return Frames(32);
            var gear=game.Pack.CaptureGear(game);
            if(!gear.Valid || gear.Held!=Inventory.Tool.Builder) throw new InvalidOperationException("Equip the builder.");
            using var display=new CrewDisplay(game);
            using var channel=new CrewGear(game.Crew,game);
            var channels=typeof(CrewSession).GetField("channels",Instance);
            var saved=channels.GetValue(game.Crew);
            var active=(IDictionary)typeof(CrewGear).GetField("active",Instance).GetValue(channel);
            var pilots=new[]{new CrewPilot{Peer=0,Heard=true},new CrewPilot{Peer=3,Heard=true}};
            foreach(var pilot in pilots) pilot.Ship=game.Hull.Id;
            var heading=game.transform.rotation;
            var write=CrewWire.Writer(256);
            var read=new CrewWire();
            var local=game.eyes.transform.Find("Hand instruments").gameObject;
            IEnumerator Show(int steps)
            {
                for(int i=0;i<steps;i++)
                {
                    display.Tick(pilots,pilots[0],1f/30);
                    display.Crowd(1f/30);
                    yield return Frames(1);
                }
                yield return new WaitForEndOfFrame();
            }
            channels.SetValue(game.Crew,new CrewReplica[]{channel});
            try
            {
                foreach(var state in new[]{"stand","walk","crouch","seated","sealed"})
                {
                    bool seated=state=="seated", shut=state=="sealed";
                    if(state=="crouch") Press(Key.LeftCtrl); else Press();
                    yield return Frames(22);
                    gear.VisorNeeded=shut;
                    active[3]=gear;
                    foreach(int pitch in new[]{0,12,40,85,-60})
                    {
                        Face(yaw,pitch);
                        yield return Frames(3);
                        pilots[0].Frame=game.CaptureShip();
                        var from=pilots[0].Frame;
                        from.Feet=at;
                        from.Facing=heading;
                        from.Walking=state=="walk"?heading*Vector3.forward*1.3f:Vector3.zero;
                        from.Seated=seated;
                        from.Grounded=false;
                        from.Outside=!seated;
                        CrewFrame.Body(write.Write(),ref from);
                        CrewFrame.Body(read.Read(write.Written.ToArray()),ref pilots[1].Frame);
                        pilots[1].Frame.Lost=true; // Only one ship on this stage.
                        yield return Show(24);
                        var crew=GameObject.Find("Crew 3").transform;
                        var bubble=crew.Find(seated?"Seated suit/PilotHelmet":"Walking suit/SuitHelmet").GetComponent<BubbleHelmet>();
                        var rest=bubble.Dome.sharedMaterial.GetMatrix("_Rest");
                        var forward=rest.inverse.MultiplyVector(Vector3.forward).normalized;
                        float Angle(Transform part)=>-Mathf.Asin((Quaternion.Inverse(heading)*part.TransformDirection(forward)).y)*Mathf.Rad2Deg;
                        float gaze=Angle(bubble.Head.transform);
                        bool visible=bubble.Head.enabled && !bubble.Head.forceRenderingOff;
                        bool follows=pitch switch { 0=>Mathf.Abs(gaze)<5, 12=>gaze is >7 and <18, -60=>gaze is <-12 and >-42, _=>gaze is >28 and <48 };
                        var tool=crew.Find("Tool grip");
                        var line=$"GLANCE {state} {pitch} face {gaze:F2} dome {Angle(bubble.transform):F2} visible {visible}";
                        if(!follows || visible==shut || tool.gameObject.activeInHierarchy==seated ||
                            pilots[1].Frame.Crouched!=(state=="crouch") || Mathf.Abs(pilots[1].Frame.Pitch-pitch)>.02f) Debug.LogError(line);
                        else Debug.Log(line);
                        if(state!="stand" && pitch!=85) continue;
                        var centre=at+heading*new Vector3(.16f,(pitch<0?1.39f:1.26f)-(from.Crouched?.40f:seated?.21f:0),.17f);
                        var lens=centre+heading*new Vector3(1.13f,.17f,.43f);
                        local.SetActive(false);
                        yield return Still($"look-{state}-{pitch}",lens,centre,game.transform.up,50);
                    }
                }
                // A worker switches to the crowd beyond the held-item range.
                gear.VisorNeeded=false;
                active[3]=gear;
                pilots[1].Frame.Pitch=85;
                foreach(int metres in new[]{52,30})
                {
                    pilots[1].Frame.Feet=at+heading*Vector3.forward*metres;
                    yield return Show(60);
                    var grip=GameObject.Find("Crew grip 3");
                    if(!game.Throng.Gait(3,out var stride) || Mathf.Abs(stride.Look-41)>1 || GameObject.Find("Crew 3") || (grip!=null)!=(metres==30))
                        throw new InvalidOperationException($"Lost the working pose at {metres} m.");
                }
            }
            finally
            {
                local.SetActive(true);
                channels.SetValue(game.Crew,saved);
            }
        }

        static IEnumerator Bodies(float sunward)
        {
            bool Pick(string name) => Only=="body" || Array.IndexOf(Only.Split(','),name)>=0;
            var body=game.transform;
            var start=new Vector3(15,0,-4);
            if(Only=="body-swap" && game.Hull==ShipType.Swift)
            {
                // Batch views start on the ground without going through the title.
                game.Wear(game.StartingOutfit);
                Place(start,sunward+32);
                yield return Frames(60);
                var middle=body.position+Vector3.up*.93f;
                yield return Photograph("everyday",middle+body.forward*3.15f+body.right*1.25f+Vector3.up*.52f,middle,37,true);
                yield return Photograph("day-pack",middle-body.forward*2.45f-body.right*1.65f+Vector3.up*.59f,middle+Vector3.up*.17f,34,true);
                Helmet(false);
                Board(new(-.2f,.05f,-2.75f),0,0);
                yield return Frames(38);
                foreach(var next in new[]{Outfit.Cabin,Outfit.Clothes})
                {
                    if(next==Outfit.Cabin) game.ChangeInto(game.Stores,Array.FindIndex(game.Stores.Slots,s=>s.Item==Inventory.Tool.CabinSuit),true);
                    else game.TakeOff();
                    if(game.Outfit!=next || game.Dressing)
                        throw new InvalidOperationException($"Swift expected {next}, wearing {game.Outfit}.");
                    var gear=game.Pack.CaptureGear(game);
                    using var wire=new MemoryStream();
                    gear.Write(new BinaryWriter(wire));
                    wire.Position=0;
                    if(!CrewGear.State.Read(new BinaryReader(wire),out var read) || !gear.Same(read))
                        throw new InvalidOperationException($"Swift crew gear lost {next}");
                }
                yield return Frames(12);
                Save("cabin-suit");
                yield break;
            }
            if(Only=="body-wave")
            {
                if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Use Swift for the greeting.");
                game.Wear(Outfit.Field);
                Helmet(false);
                Place(start,sunward+38);
                yield return Frames(60);
                var facing=Quaternion.Euler(0,sunward+28,0);
                var stand=Ground(facing*Vector3.forward*7);
                using var friend=new CrewSuit(game,3);
                var greeting=new CrewSuit.Tie { WaveAge=.65f, Outside=true };
                friend.Show(stand,facing,0,Vector3.zero,false,false,1f/30,default,false,greeting,true,1);
                yield return Still("body-wave",stand+facing*new Vector3(.38f,1.60f,3.1f),
                    stand+facing*new Vector3(.12f,1.06f,0),Vector3.up,45);
                yield break;
            }
            if(Only=="body-uphill")
            {
                // The landing clearing can be flat for the whole loaded area. Scout
                // nearby slopes by height, then judge only their streamed colliders.
                double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
                float Height(int x,int z) => OceanWorld.IntactHeight(east+x,north+z);
                bool Land(Vector3 at,out RaycastHit hit) =>
                    Physics.Raycast(at+Vector3.up*35,Vector3.down,out hit,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    && GroundBed.Terrain(hit.collider) && !GroundBed.Stone(hit.collider) && hit.normal.y>=.78f;
                Vector3 Offset(Vector3 forward) =>
                    Vector3.Cross(Vector3.up,forward)*3.35f+forward*.4f+Vector3.up*.65f;
                float Grade(Vector3 at,Vector3 along)
                {
                    var across=Vector3.Cross(Vector3.up,along);
                    float low=1,previous=0;
                    // Three seconds at 2.65 m/s, plus room for the leading boot.
                    for(int j=0;j<=18;j++)
                    {
                        var p=at+along*(j*.5f);
                        if(!Land(p,out var floor)) return 0;
                        float grade=-Vector3.Dot(floor.normal,along)/floor.normal.y;
                        if(grade<.30f || j>0 && (floor.point.y-previous is <.13f or >.39f)) return 0;
                        previous=floor.point.y;
                        low=Mathf.Min(low,grade);
                        var eye=floor.point+Vector3.up*.94f+Offset(along);
                        for(int side=-1;side<=1;side+=2)
                        {
                            if(!Land(p+across*(side*.23f),out var boot) || Mathf.Abs(boot.point.y-previous)>.09f ||
                                -Vector3.Dot(boot.normal,along)<.24f*boot.normal.y ||
                                Physics.Linecast(boot.point+Vector3.up*.06f,eye,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                                return 0;
                        }
                        if(Physics.Linecast(floor.point+Vector3.up*1.8f,eye,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            return 0;
                    }
                    return low;
                }
                float best=0;
                Vector3 foot=default,way=default;
                for(int radius=32;radius<=1536 && best==0;radius+=32)
                for(int k=0;k<16 && best==0;k++)
                {
                    float angle=k*Mathf.PI/8;
                    int x=Mathf.RoundToInt(radius*Mathf.Cos(angle)),z=Mathf.RoundToInt(radius*Mathf.Sin(angle));
                    float y=Height(x,z);
                    if(y<2) continue;
                    float slope=new Vector2(Height(x+6,z)-Height(x-6,z),Height(x,z+6)-Height(x,z-6)).magnitude/12;
                    if(slope is <.42f or >.68f) continue;
                    var centre=Place(east+x,north+z,y);
                    game.enabled=false;
                    body.position=centre+Vector3.up;
                    game.eyes.transform.position=centre+Vector3.up*2.6f;
                    // With walking paused the weather still has to stream the islands around the eye.
                    for(int frame=0;frame<90;frame++)
                    {
                        game.weather.Simulate(game,1f/30);
                        yield return Frames(1);
                    }
                    Physics.SyncTransforms();
                    for(int i=-18;i<=18;i++)
                    for(int j=-18;j<=18;j++)
                    {
                        if(!Land(centre+new Vector3(i,0,j),out var floor) || floor.normal.y>.96f) continue;
                        var along=Vector3.ProjectOnPlane(-floor.normal,Vector3.up).normalized;
                        float grade=Grade(floor.point,along);
                        if(grade>best) (best,foot,way)=(grade,floor.point,along);
                    }
                    game.enabled=true;
                }
                if(best==0) throw new InvalidOperationException("No clear nine metre uphill walk");
                game.Feet.Reset();
                game.Pack.Reset();
                game.Wear(Outfit.Field);
                Place(foot,Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg);
                yield return Frames(40);
                using var film=File.Create(Path.Combine(Folder,"uphill.mjpeg.txt"));
                using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"uphill.pcm.txt")));
                float volume=AudioListener.volume, step=Time.captureDeltaTime;
                Time.captureDeltaTime=1f/30;
                bool recording=AudioRenderer.Start();
                AudioListener.volume=game.Settings.volume;
                Debug.Log($"LOOK uphill audio {AudioSettings.outputSampleRate} minimum grade {best} start {foot} way {way}");
                Press(Key.W);
                try
                {
                    var from=body.position;
                    int steps=0,last=(int)game.Feet.StridePhase;
                    bool saved=false;
                    for(int i=0;i<90;i++)
                    {
                        yield return null;
                        var middle=body.position+Vector3.up*.94f;
                        var offset=Offset(way);
                        int stance=(int)game.Feet.StridePhase;
                        if(game.Feet.Grounded && stance!=last)
                        {
                            steps++;
                            last=stance;
                        }
                        game.eyes.transform.SetPositionAndRotation(middle+offset,Quaternion.LookRotation(-offset));
                        game.eyes.fieldOfView=39;
                        // FitCollar runs in LateUpdate. A sideline camera treated as
                        // the wearer's eye pulls the chest down past the boots.
                        // Restore the walking view before the next input update.
                        bool exterior=game.Exterior;
                        Set(game,"Exterior",true);
                        Helmet(true);
                        try
                        {
                            view.Repaint();
                            yield return new WaitForEndOfFrame();
                        }
                        finally
                        {
                            Set(game,"Exterior",exterior);
                            Helmet(exterior);
                        }
                        if(recording)
                        {
                            int n=AudioRenderer.GetSampleCountForCaptureFrame();
                            using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                            if(n>0 && AudioRenderer.Render(buffer))
                                foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        }
                        film.Write(Jpeg());
                        // The fifth step clears the foreground fern on the Vesper slope.
                        if(!saved && steps>=5 && game.Feet.Grounded && Mathf.Abs(Mathf.Cos(game.Feet.StridePhase*Mathf.PI))>.94f)
                        {
                            Save("body-uphill");
                            saved=true;
                        }
                    }
                    var travel=body.position-from;
                    float run=Vector3.Dot(travel,way);
                    Debug.Log($"LOOK uphill {steps} steps over {run:F2} m, rise {travel.y:F2} m");
                    if(!saved || steps<5 || run<3 || travel.y<run*.22f)
                        throw new InvalidOperationException("Uphill walk too short or flat");
                }
                finally
                {
                    Press();
                    if(recording) AudioRenderer.Stop();
                    AudioListener.volume=volume;
                    Time.captureDeltaTime=step;
                }
                yield break;
            }
            if(Only=="body-draw")
            {
                Helmet(false);
                game.Pack.Reset();
                game.Pack.Store.Slots[1]=ItemStack.Of(Inventory.Tool.Lamp);
                var wrist=game.Feet.RightWrist;
                var elbow=wrist.parent;
                var grip=game.eyes.transform.Find("Hand instruments/Right grip");
                using var film=File.Create(Path.Combine(Folder,"draw.mjpeg.txt"));
                using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"draw.pcm.txt")));
                float volume=AudioListener.volume, step=Time.captureDeltaTime;
                Time.captureDeltaTime=1f/30;
                bool recording=AudioRenderer.Start();
                AudioListener.volume=game.Settings.volume;
                Debug.Log($"LOOK draw audio {AudioSettings.outputSampleRate}");
                try
                {
                    foreach(var gait in new[]{"stand","walk","sprint"})
                    {
                        Press();
                        Place(start,sunward+38);
                        Face(sunward+38,65);
                        yield return Frames(25);
                        if(gait=="walk") Press(Key.W);
                        if(gait=="sprint") Press(Key.W,Key.LeftShift);
                        yield return Frames(18);
                        var last=body.position;
                        for(int i=0;i<66;i++)
                        {
                            if(i==8) game.Pack.Use(game,game.Pack.GripIndex);
                            if(i==28 || i==48) game.Pack.Use(game,1);
                            view.Repaint();
                            yield return new WaitForEndOfFrame();
                            var fore=wrist.position-elbow.position;
                            float gap=Vector3.Distance(wrist.position,grip.TransformPoint(ToolGrip.Cuff))*1000;
                            float bend=Vector3.Angle(grip.forward,fore);
                            float angle=Vector3.Angle(fore,elbow.parent.position-elbow.position);
                            var w=body.InverseTransformPoint(wrist.position);
                            var e=body.InverseTransformPoint(elbow.position);
                            Debug.Log($"DRAW {gait} {i} {game.Tools.Current} {30*Vector3.Distance(last,body.position):F2} {gap:F2} {bend:F1} {angle:F1} {w.ToString("F4")} {e.ToString("F4")}");
                            last=body.position;
                            if(recording)
                            {
                                int n=AudioRenderer.GetSampleCountForCaptureFrame();
                                using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                                if(n>0 && AudioRenderer.Render(buffer))
                                    foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                            }
                            film.Write(Jpeg());
                            if(i==21 && gait=="stand") Save("body-draw");
                        }
                    }
                }
                finally
                {
                    Press();
                    if(recording) AudioRenderer.Stop();
                    AudioListener.volume=volume;
                    Time.captureDeltaTime=step;
                }
                yield break;
            }
            if(Only=="body-rest")
            {
                Place(start,sunward+38);
                Helmet(false);
                game.Pack.Reset();
                Face(sunward+38,84);
                yield return Frames(60);
                Save("body-rest");
                Press(Key.W);
                yield return Frames(34);
                Save("body-rest-walk");
                Press();
                Face(sunward+38,33);
                yield return Grip(Inventory.Tool.Grip);
                yield return Frames(35);
                Save("body-rest-tool");
                yield break;
            }
            Strip(game.suit,Outfit.None);
            Strip(game.pilot,Outfit.None);
            Place(start,sunward+38);
            yield return Frames(60);
            Vector3 Of(float right,float up,float ahead) => body.position+body.right*right+Vector3.up*up+body.forward*ahead;

            if(Only=="body-hold")
            {
                yield return HoldSuits();
                yield break;
            }
            if(Only=="body-fit")
            {
                // Looking straight down on the Dray vehicle deck. Standing and
                // crouching, the opening at the neck must stay below the frame.
                const float yaw=34.985f;
                var mark=new Vector3(.176f,.04f,1.269f);
                Board(mark,yaw,85);
                yield return Frames(38);
                foreach(var (worn,label) in new[]{(Outfit.Cold,"cold"),(Outfit.Field,"field"),(Outfit.Cabin,"cabin")})
                {
                    game.Wear(worn);
                    foreach(var (key,name) in new[]{(Key.None,"stand"),(Key.LeftCtrl,"crouch")})
                    {
                        if(key==Key.None) Press(); else Press(key);
                        yield return Frames(24);
                        foreach(int down in new[]{62,85})
                        {
                            Face(yaw,down);
                            yield return Frames(6);
                            Save($"body-fit-{label}-{name}-{down}");
                            Debug.Log($"FIT {name} {worn} {down} eye {game.eyes.transform.position:F3} view {game.eyes.fieldOfView:F2} near {game.eyes.nearClipPlane:F3} suit {game.suit.position:F3} pitch {game.eyes.transform.eulerAngles.x:F2}");
                        }
                    }
                    game.Settings.viewFoot=85;
                    yield return Frames(28);
                    Save($"body-fit-{label}-wide-low");
                    game.Settings.viewFoot=64;
                    Press();
                    yield return Frames(30);
                }
                game.Wear(Outfit.Cold);
                game.Settings.viewFoot=85;
                yield return Frames(30);
                Save("body-fit-wide");
                Press(Key.W);
                yield return Frames(18);
                Save("body-fit-step");
                Press(Key.W,Key.LeftCtrl);
                yield return Frames(16);
                Save("body-fit-low");
                Press();
                yield return Frames(25);
                Place(start,sunward+200);
                yield return Frames(30);
                Face(sunward+200,85);
                Press(Key.Space);
                yield return Frames(6);
                Press();
                Save("body-fit-jump");
                yield return Frames(60);
                Helmet(true);
                yield return Photograph("body-fit-outside",Of(1.3f,1.6f,1),Of(0,1.22f,.1f),38,true);
                yield break;
            }
            if(Only=="body-swap")
            {
                Board(new(.176f,.04f,1.269f),34.985f,85);
                yield return Frames(38);
                CheckSwap();
                yield return Frames(2);
                Save("body-swap");
                yield break;
            }
            if(Only=="body-cold-mirror")
            {
                if(!UnityEngine.Object.FindAnyObjectByType<WetMirror>()) throw new InvalidOperationException("Use Kestrel for the mirror.");
                game.Wear(Outfit.Cold);
                Washroom(true);
                yield return Frames(60);
                StandFacing(new(-2.35f,.05f,-3.55f),Vanity);
                yield return Frames(40);
                Save("body-cold-mirror");
                Washroom(false);
                yield break;
            }
            if(Only=="body-grip")
            {
                yield return BuilderGrip(sunward+38);
                yield break;
            }
            if(Only=="body-hood")
            {
                yield return Hood(Ground(start+body.forward*4-body.right*2),sunward+38);
                yield break;
            }
            if(Only=="body-landing")
            {
                Place(start,sunward+200);
                yield return Frames(24);
                var spot=Ground(start+body.forward*3);
                var turn=Quaternion.Euler(0,sunward-24,0);
                using var friend=new CrewSuit(game,3);
                // Drop from a low ledge, then catch the deepest frame of the dip.
                for(int i=0;i<=9;i++)
                {
                    float t=i*.04f;
                    friend.Show(spot+Vector3.up*Mathf.Max(0,.5f-4.9f*t*t),turn,0,
                        t<.32f ? Vector3.down*(9.8f*t) : Vector3.zero,false,false,.04f,outside:true);
                }
                yield return Photograph("body-landing",spot+turn*new Vector3(2.55f,1.45f,1.55f),
                    spot+Vector3.up*.79f,36);
                yield break;
            }
            if(Only=="body-crewlook")
            {
                yield return CrewLook(Ground(start+body.forward*4-body.right*2),sunward+38);
                yield break;
            }
            if(Only is "body-turn" or "body-pivot")
            {
                // A level pad beside the ship.
                game.Wear(Outfit.Field);
                var pad=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                var centre=Ground(start)+Vector3.up;
                pad.SetPositionAndRotation(centre-Vector3.up*.1f,Quaternion.identity);
                pad.localScale=new Vector3(15,.2f,15);
                Physics.SyncTransforms();
                var feet=game.Feet;
                if(Only=="body-pivot")
                {
                    Time.captureDeltaTime=1f/60;
                    Place(start,sunward);
                    yield return Frames(60);
                    Vector3 Sole(bool left) => feet.TryLeg(left,out _,out var p) ? p : throw new InvalidOperationException("No visible boots");
                    var l=Sole(true);
                    var r=Sole(false);
                    var lt=feet.Toe(true);
                    var rt=feet.Toe(false);
                    float slide=0,twist=0;
                    bool first=false,second=false;
                    // Use actual contact, since a view can advance more than one
                    // simulation tick between samples. Check again after touchdown.
                    void Check(bool left,ref Vector3 anchor,ref Vector3 toe,out float height)
                    {
                        var sole=Sole(left);
                        var ahead=feet.Toe(left);
                        height=sole.y-centre.y;
                        if(height<=.002f && anchor.y-centre.y<=.002f)
                        {
                            slide=Mathf.Max(slide,Vector3.Distance(sole,anchor));
                            twist=Mathf.Max(twist,Vector3.Angle(ahead,toe));
                        }
                        else
                        {
                            anchor=sole;
                            toe=ahead;
                        }
                    }
                    for(int i=1;i<=100;i++)
                    {
                        Face(sunward+Mathf.Min(35,i*.5f),82);
                        yield return Frames(1);
                        Check(true,ref l,ref lt,out float leftHeight);
                        Check(false,ref r,ref rt,out float rightHeight);
                        if(i>=60 && rightHeight>.025f && leftHeight<=.002f) first=true;
                        if(first && leftHeight>.025f && rightHeight<=.002f) second=true;
                    }
                    Face(sunward-145,82);
                    yield return Frames(1);
                    bool crossed=Vector3.Dot(Sole(false)-Sole(true),body.right)<.15f;
                    string result=$"PIVOT slide {slide*1000:F2} mm, twist {twist:F2} degrees, first {first}, second {second}, crossed {crossed}";
                    if(slide>.003f || twist>.5f || !second || crossed) Debug.LogError(result);
                    else Debug.Log(result);
                    UnityEngine.Object.Destroy(pad.gameObject);
                    yield return Frames(1);
                    Place(start,sunward);
                    yield return Frames(60);
                    for(int i=1;i<=80;i++)
                    {
                        Face(sunward-i*.5f,84);
                        yield return Frames(1);
                        if(i==65 || i==75) Save("body-pivot-"+i);
                    }
                    yield break;
                }
                foreach(int rate in new[]{30,60,120})
                {
                    Time.captureDeltaTime=1f/rate;
                    Press();
                    Place(start,sunward);
                    yield return Frames(rate);
                    Press(Key.W);
                    float maxSlide=0,maxTurn=0,maxHeight=0,swing=0;
                    int samples=0,steps=0;
                    int last=-1;
                    Vector3 anchor=default,toe=default;
                    for(int i=0;i<rate*3;i++)
                    {
                        Face(sunward+(rate==60?-60f:60f)*i/rate,78);
                        yield return Frames(1);
                        int foot=(int)feet.StridePhase;
                        float part=feet.StridePhase-foot;
                        if(i<rate/2 || !feet.Grounded || feet.Gait<.99f) { last=-1; continue; }
                        // The opposite boot must have left the ground. Exclude the heel roll
                        // at the end of a stride from the measurement of the loaded one.
                        if(feet.TryLeg(foot!=0,out _,out var free)) swing=Mathf.Max(swing,free.y-centre.y);
                        if(part>.38f) { last=-1; continue; }
                        if(!feet.TryLeg(foot==0,out _,out var sole)) throw new InvalidOperationException("No visible pressure suit");
                        var ahead=feet.Toe(foot==0);
                        if(last!=foot)
                        {
                            (anchor,toe,last)=(sole,ahead,foot);
                            steps++;
                        }
                        else
                        {
                            float shift=Vector3.ProjectOnPlane(sole-anchor,Vector3.up).magnitude;
                            maxSlide=Mathf.Max(maxSlide,shift);
                            maxTurn=Mathf.Max(maxTurn,Vector3.Angle(ahead,toe));
                            samples++;
                        }
                        maxHeight=Mathf.Max(maxHeight,Mathf.Abs(sole.y-centre.y));
                        if(rate==30 && steps==3)
                        {
                            Save("body-turn-eyes-"+i);
                            var camera=anchor+Vector3.up*.24f+Vector3.Cross(Vector3.up,toe)*(foot==0?-.95f:.95f);
                            yield return Still("body-turn-boot-"+i,camera,anchor+Vector3.up*.19f,Vector3.up,36);
                        }
                    }
                    Press();
                    string line=$"PLANT {rate} Hz: {samples} samples on {steps} steps, {maxSlide*1000:F2} mm slide, {maxTurn:F2} degrees twist, "+
                        $"{maxHeight*1000:F2} mm floor gap, {swing*1000:F1} mm swing";
                    if(samples<10 || steps<4 || maxSlide>.003f || maxTurn>.5f || maxHeight>.002f || swing<.07f) Debug.LogError(line);
                    else Debug.Log(line);
                }
                Time.captureDeltaTime=1f/30;
                UnityEngine.Object.Destroy(pad.gameObject);
                yield return Frames(1);
                Place(start,sunward+38);
                yield return Frames(36);
                Press(Key.W);
                for(int i=0;i<30;i++) { Face(sunward+38+2*i,78); yield return Frames(1); }
                Press();
                Save("body-turn-ground");
                Helmet(true);
                yield return Still("body-turn-outside",Of(2,.65f,.3f),Of(0,.72f,0),body.up,48);
                yield break;
            }
            if(Only=="body-window")
            {
                if(game.Model) throw new InvalidOperationException("Run body-window on Surveyor.");
                typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Window});
                yield return Frames(40);
                Save("body-window-eyes");
                Face(90,52);
                yield return Frames(20);
                Save("body-window-down");
                var frame=game.CaptureShip();
                var at=new Vector3(-.7f,1,-1.6f);
                var target=body.position+Vector3.up*.75f;
                game.enabled=false;
                game.DeskPilot.gameObject.SetActive(false);
                game.eyes.transform.position=at;
                using var guest=new CrewSuit(game,3);
                guest.Show(frame.Feet,frame.Facing,frame.Pitch,frame.Walking,frame.Seated,false,1f/30,frame.Feet);
                yield return Still("body-window",at,target,62);
                yield return Still("body-window-side",new Vector3(.18f,1.18f,-2.65f),target,65);
                yield break;
            }
            if(Only=="body-table")
            {
                if(game.Hull!=ShipType.Dray) throw new InvalidOperationException("Run body-table on Dray.");
                typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Window});
                yield return Frames(40);
                Face(KestrelLounge.Yaw(KestrelLounge.Aft),52);
                var fittings=new byte[game.joinery.FittingCount];
                game.joinery.CaptureFittings(fittings);
                var keys=(System.Collections.Generic.Dictionary<string,int>)Get(game.joinery,"keys");
                Vector3 SeatPoint(float x,float y,float z) => game.pilot.TransformPoint(x,y,z);
                foreach(bool folded in new[]{false,true})
                {
                    fittings[keys["Table"]]=folded?(byte)255:(byte)0;
                    game.joinery.FollowFittings(fittings,true);
                    yield return Frames(40);
                    foreach(var outfit in new[]{Outfit.None,Outfit.Field})
                    {
                        game.Suits.Dress(game.pilot,outfit);
                        yield return Frames(24);
                        string label=$"body-table-{(folded?"lap":"out")}-{outfit}";
                        Save(label+"-eyes");
                        var target=SeatPoint(0,folded?.73f:.82f,.35f);
                        yield return Still(label+"-side",SeatPoint(-.88f,folded?.8f:.86f,.34f),target,31);
                        if(folded) foreach(string side in new[]{"Left","Right"}) CheckLap(game.pilot,outfit.ToString(),side);
                    }
                }
                yield break;
            }
            if(Only=="body-passenger")
            {
                if(game.Hull!=ShipType.Kestrel) throw new InvalidOperationException("Use Kestrel to watch Swift.");
                using var display=new CrewDisplay(game);
                var swift=ShipType.Swift;
                using var ship=new CrewShip(game,display.Vessel(swift));
                using var peer=new CrewSuit(game,3);
                var origin=start+Vector3.up*1.2f;
                var frame=new CrewFrame { Gear=true, Door=1, Landed=true };
                ship.Show(origin,Quaternion.identity,frame.Gear,frame.Door,0,1f/30);
                ship.Aft(3,frame,game.Manifest,1f/30,null);
                var tie=new CrewSuit.Tie { Ship=swift, Deck=origin, Turn=Quaternion.identity, SwiftLift=ship.SwiftLift };
                void Sit(Vector3 seat) => peer.Show(origin+seat,Quaternion.identity,0,Vector3.zero,true,false,1f/30,seat,true,tie,false,1);
                Sit(swift.Deck.Helm);
                var rider=GameObject.Find("Crew 3").transform.Find("Seated suit");
                var passenger=swift.Deck.LoungeAft;
                Sit(passenger);
                yield return Frames(5);
                foreach(string side in new[]{"Left","Right"})
                {
                    if(rider.Find(side+" grip").gameObject.activeSelf) throw new InvalidOperationException(side+" grip still held");
                    CheckLap(rider,"Swift passenger",side);
                }
                yield return Still("body-passenger",origin+swift.Deck.Helm+swift.Deck.Eye+Vector3.forward*.2f,
                    origin+passenger+new Vector3(0,1,.18f),Vector3.up,51);
                yield break;
            }
            if(Only=="body-lap")
            {
                if(Fleet.Active!=ShipType.Kestrel) throw new InvalidOperationException("Run body-lap on Kestrel, away from a dining table.");
                typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Window});
                yield return Frames(40);
                Face(KestrelLounge.Yaw(KestrelLounge.Aft),52);
                foreach(var outfit in new[]{Outfit.Field,Outfit.Cabin,Outfit.Cold})
                {
                    game.Suits.Dress(game.pilot,outfit);
                    yield return Frames(14);
                    Save("body-lap-"+outfit);
                    foreach(string side in new[]{"Left","Right"}) CheckLap(game.pilot,outfit.ToString(),side);
                    var toward=game.pilot.TransformPoint(.14f,.774f,.30f);
                    var at=game.pilot.TransformPoint(.75f,.84f,.45f);
                    yield return Still("body-lap-profile-"+outfit,at,toward,game.pilot.up,38);
                }
                // A replicated pilot clones the player's rig, then dresses for the remote peer.
                using var peer=new CrewSuit(game,3);
                peer.Show(game.pilot.position+game.pilot.right*3,game.pilot.rotation,0,Vector3.zero,true,false,1f/30,KestrelLounge.Aft,true);
                var crew=GameObject.Find("Crew 3").transform.Find("Seated suit");
                foreach(string side in new[]{"Left","Right"}) CheckLap(crew,"Crew",side);
                yield break;
            }
            if(Pick("body-face"))
            {
                var eyes=Of(0,1.62f,.09f);
                yield return Photograph("body-face-sun",eyes+body.forward*.86f+body.right*.34f,eyes-Vector3.up*.05f,34,true);
                yield return Photograph("body-face-front",eyes+body.forward*.92f,eyes-Vector3.up*.05f,34,true);
                yield return Photograph("body-face-shade",eyes+body.forward*.62f-body.right*.70f,eyes-Vector3.up*.05f,34,true);
                yield return Photograph("body-face-side",eyes-body.forward*.05f+body.right*.92f,eyes-Vector3.up*.05f-body.forward*.05f,34,true);
                yield return Photograph("body-face-near",eyes+body.forward*.40f+body.right*.08f,eyes,34,true);
                yield return Photograph("body-face-back",eyes-body.forward*1.05f-body.right*.3f,eyes-body.forward*.05f,34,true);
            }
            if(Pick("body-whole"))
            {
                var middle=Of(0,.90f,0);
                yield return Photograph("body-front",middle+body.forward*3.3f+body.right*.5f+Vector3.up*.2f,middle,38,true);
                yield return Photograph("body-side",middle+body.right*3.3f+Vector3.up*.2f,middle,38,true);
                yield return Photograph("body-back",middle-body.forward*3.3f-body.right*.6f+Vector3.up*.2f,middle,38,true);
                yield return Photograph("body-hand",Of(.95f,1.02f,.55f),Of(.26f,.82f,.05f),30,true);
                yield return Photograph("body-feet",Of(.7f,.55f,1.1f),Of(0,.14f,.05f),36,true);
                yield return Photograph("body-chest",Of(.45f,1.45f,1.05f),Of(0,1.28f,0),36,true);
                // Beside the ship, to judge his size.
                Place(new Vector3(7.2f,0,5.5f),sunward+20);
                yield return Frames(20);
                yield return Photograph("body-ship",Of(1.6f,1.6f,7.5f),Of(-1.2f,1.7f,0),50,true);
                Place(start,sunward+38);
            }
            if(Pick("body-walk"))
            {
                foreach(var (name,keys_,count) in new[]{("walk",new[]{Key.W},47),("run",new[]{Key.W,Key.LeftShift},44),("crouch",new[]{Key.LeftCtrl},20)})
                {
                    Place(start,sunward+60);
                    Helmet(false);
                    yield return Frames(12);
                    Press(keys_);
                    for(int i=0;i<count;i++) yield return Frames(1);
                    for(int k=0;k<3;k++)
                    {
                        var middle=Of(0,.88f,0);
                        yield return Photograph("body-"+name+k,middle+body.right*2.9f+body.forward*1.4f+Vector3.up*.15f,middle,38,true);
                        Helmet(false);
                        for(int i=0;i<5;i++) yield return Frames(1);
                    }
                    Press();
                    yield return Frames(20);
                }
            }
            if(Pick("body-feet"))
            {
                // Boards, a sill, a step and a wedge under one foot, the other, or both.
                var stage=new GameObject("Footholds").transform;
                Place(start,sunward+38);
                Helmet(true);
                yield return Frames(20);
                var (feet,turn)=(body.position-Vector3.up*.03f,body.rotation);
                Transform Block(Vector3 at,Vector3 size,Quaternion lean)
                {
                    var block=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                    block.SetParent(stage,false);
                    block.SetPositionAndRotation(feet+turn*at,turn*lean);
                    block.localScale=size;
                    return block;
                }
                foreach(var (name,at,size,lean) in new[]{
                    ("board",new Vector3(.156f,.06f,.05f),new Vector3(.22f,.12f,.5f),0f), ("high",new(.156f,.11f,.05f),new(.22f,.22f,.5f),0f),
                    ("toe",new(.156f,.03f,.30f),new(.22f,.09f,.28f),0f), ("heel",new(-.156f,.03f,-.12f),new(.22f,.08f,.16f),0f),
                    ("wedge",new(.156f,.05f,.05f),new(.24f,.04f,.5f),-18f), ("sill",new(0,.04f,.10f),new(1,.10f,.07f),0f) })
                foreach(var outfit in new[]{Outfit.None,Outfit.Field})
                {
                    Strip(game.suit,outfit);
                    var block=Block(at,size,Quaternion.Euler(lean,0,0));
                    Physics.SyncTransforms();
                    Physics.IgnoreCollision(game.GetComponent<CharacterController>(),block.GetComponent<Collider>());
                    yield return Frames(20);
                    yield return Still("body-feet-"+name+(outfit==Outfit.None?"":"-suit"),feet+turn*new Vector3(1.1f,.50f,.75f),feet+turn*new Vector3(0,.26f,.05f),Vector3.up,44);
                    UnityEngine.Object.Destroy(block.gameObject);
                }
                Strip(game.suit,Outfit.None);
                UnityEngine.Object.Destroy(stage.gameObject);
            }
            if(Pick("body-eyes"))
            {
                Place(start,sunward+38);
                Helmet(false);
                foreach(float down in new[]{30f,58f,80f})
                {
                    Face(sunward+38,down);
                    yield return Frames(20);
                    Save("body-eyes-"+down);
                }
                Face(sunward+38,45);
                Press(Key.W);
                for(int i=0;i<40;i++) { yield return Frames(1); if(i is 30 or 36) Save("body-eyes-walk"+i); }
                Press();
                yield return Frames(20);
                // Whatever is on the belt, one after the other.
                foreach(var key in new[]{Key.Digit1,Key.Digit2,Key.Digit3,Key.Digit4})
                {
                    Face(sunward+38,8);
                    yield return Tap(key);
                    yield return Frames(45);
                    Save("body-eyes-"+key);
                    yield return Photograph("body-tool-"+key,Of(.9f,1.5f,1.5f),Of(0,1.2f,.1f),40,true);
                    Helmet(false);
                    yield return Tap(key);
                    yield return Frames(30);
                }
            }
            // Stand at a machine and look at it, or it will not let anybody on.
            void Beside(Vehicle machine)
            {
                game.GetComponent<CharacterController>().enabled=false;
                body.position=machine.Root.position-machine.Root.right*1.2f;
                game.eyes.transform.SetPositionAndRotation(body.position+Vector3.up*1.6f,Quaternion.LookRotation(machine.Root.position+Vector3.up*.6f-body.position-Vector3.up*1.6f));
                Physics.SyncTransforms();
                game.Mount(machine);
                if(!machine.Riding) throw new InvalidOperationException("Could not mount");
            }
            if(Pick("body-trike"))
            {
                Beside(game.Trike);
                yield return Frames(3);
                var rider=game.Trike.Root.GetComponentInChildren<PilotBody>(true);
                Strip(rider.transform,Outfit.None);
                Vector3 On(float x,float y,float z) => game.Trike.Root.TransformPoint(x,y,z);
                yield return Frames(30);
                Save("body-trike-eyes");
                Face(game.Trike.Root.eulerAngles.y,50);
                yield return Frames(20);
                Save("body-trike-down");
                var dome=rider.transform.parent.Find("PilotHelmet").GetComponent<MeshRenderer>();
                SuitRig.SetHelmetView(dome,true);
                yield return Photograph("body-trike-front",On(1.7f,1.5f,2.6f),On(0,.95f,0),42);
                yield return Photograph("body-trike-side",On(2.7f,1.2f,.1f),On(0,.85f,0),42);
                yield return Photograph("body-trike-hands",On(.75f,1.45f,1.15f),On(0,1.0f,.35f),40);
                SuitRig.SetHelmetView(dome,false);
                game.Trike.ReleaseRider();
                yield return Frames(20);
            }
            if(Pick("body-rover") && VehicleChecks.Outside(game,game.Drover))
            {
                Beside(game.Drover);
                yield return Frames(3);
                var rider=game.Drover.Root.GetComponentInChildren<PilotBody>(true);
                Strip(rider.transform,Outfit.None);
                Vector3 On(float x,float y,float z) => game.Drover.Root.TransformPoint(x,y,z);
                yield return Frames(30);
                var dome=rider.transform.parent.Find("PilotHelmet").GetComponent<MeshRenderer>();
                SuitRig.SetHelmetView(dome,true);
                yield return Photograph("body-rover-front",On(-1.6f,1.6f,2.2f),On(0,.9f,0),44);
                yield return Photograph("body-rover-side",On(-2.3f,1.3f,-.1f),On(0,.85f,0),44);
                SuitRig.SetHelmetView(dome,false);
                game.Drover.ReleaseRider();
                yield return Frames(20);
            }
            if(Pick("body-suit"))
            {
                // On again, then one arm of it off, as when he changes.
                Place(start,sunward+38);
                Helmet(true);
                foreach(var (name,left,right) in new[]{("on",false,false),("arm",true,false),("arms",true,true)})
                {
                    Strip(game.suit,Outfit.Field);
                    PilotBody.Bare(game.suit,true,left);
                    PilotBody.Bare(game.suit,false,right);
                    foreach(var part in game.suit.GetComponentsInChildren<MeshRenderer>(true))
                        if(part.name is "LeftGlove" or "LeftForearm" && left || part.name is "RightGlove" or "RightForearm" && right) part.enabled=false;
                    yield return Frames(20);
                    yield return Photograph("body-suit-"+name,Of(.5f,1.35f,2.2f),Of(0,1.05f,0),40,true);
                }
                foreach(var part in game.suit.GetComponentsInChildren<MeshRenderer>(true)) if(part.name is "LeftGlove" or "LeftForearm" or "RightGlove" or "RightForearm") part.enabled=true;
                PilotBody.Bare(game.suit,true,false);
                PilotBody.Bare(game.suit,false,false);
                Strip(game.suit,Outfit.None);
            }
            if(Pick("body-crew"))
            {
                Place(start,sunward+200);
                yield return Frames(10);
                var spot=Ground(start+Quaternion.Euler(0,sunward+200,0)*new Vector3(.4f,0,1.9f));
                var one=new CrewSuit(game,1);
                var two=new CrewSuit(game,2);
                for(int i=0;i<40;i++)
                {
                    var turn=Quaternion.Euler(0,sunward+20,0);
                    one.Show(spot+turn*Vector3.forward*(i*.01f),turn,-4,turn*Vector3.forward*.9f,false,false,1f/30);
                    two.Show(spot+turn*new Vector3(1.1f,0,.2f),turn,6,Vector3.zero,false,false,1f/30);
                    if(i==0) { Strip(GameObject.Find("Crew 1").transform,Outfit.None); Strip(GameObject.Find("Crew 2").transform,Outfit.Field); }
                    yield return Frames(1);
                }
                Helmet(false);
                Look(spot+Vector3.up*1.2f+Quaternion.Euler(0,sunward+20,0)*new Vector3(.5f,0,0));
                yield return Frames(2);
                Save("body-crew");
                two.Show(spot+Quaternion.Euler(0,sunward+20,0)*new Vector3(1.1f,0,.2f),Quaternion.Euler(0,sunward+20,0),6,Vector3.zero,false,false,1f/30,shut:0);
                yield return Photograph("body-visor-up",spot+Quaternion.Euler(0,sunward+20,0)*new Vector3(1.2f,1.62f,1.15f),spot+Quaternion.Euler(0,sunward+20,0)*new Vector3(1.1f,1.56f,.2f),36);
                one.Dispose();
                two.Dispose();
                // The same two as the crowd draws them, a few steps on.
                using var crowd=Throng.Create(game);
                for(int i=0;i<240;i++)
                {
                    var turn=Quaternion.Euler(0,sunward+20,0);
                    for(int k=0;k<5;k++) crowd.Walk(500+k,k,Ground(spot-turn*new Vector3(-.4f-1.2f*k,0,4+5*k)),turn,k%2==0?turn*Vector3.forward*1.2f:Vector3.zero,0,false,true,true,true,1,k==1?Outfit.Field:Outfit.None);
                    crowd.Draw(game.eyes,1f/30);
                    yield return Frames(1);
                    if(i==239) Save("body-crowd");
                }
            }
            if(Pick("body-helm") || Pick("body-cabin") || Pick("body-mirror"))
            {
                if(Pick("body-cabin"))
                {
                    Board(new(0,.05f,2.0f),180,0);
                    yield return Frames(40);
                    var eyes=Of(0,1.62f,.09f);
                    yield return Photograph("body-face-cabin",eyes+body.forward*.80f+body.right*.35f,eyes-Vector3.up*.05f,36,true);
                    yield return Photograph("body-cabin",eyes+body.forward*2.0f+body.right*.5f-Vector3.up*.2f,eyes-Vector3.up*.65f,52,true);
                    Helmet(false);
                }
                if(Pick("body-mirror") && UnityEngine.Object.FindAnyObjectByType<WetMirror>())
                {
                    Washroom(true);
                    yield return Frames(60);
                    foreach(var (place,feet) in new[]{("basin",new Vector3(-2.35f,.05f,-3.55f)),("door",new Vector3(-1.35f,.05f,-3.4f)),("near",new Vector3(-2.72f,.05f,-3.4f))})
                    {
                        StandFacing(feet,Vanity);
                        yield return Frames(40);
                        Save("body-mirror-"+place);
                    }
                    Washroom(false);
                }
                if(Pick("body-helm"))
                {
                    typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
                    Strip(game.pilot,Outfit.None);
                    yield return Frames(40);
                    Save("body-helm-eyes");
                    Face(0,48);
                    yield return Frames(20);
                    Save("body-helm-down");
                    var dome=game.pilot.Find("PilotHelmet").GetComponent<MeshRenderer>();
                    SuitRig.SetHelmetView(dome,true);
                    Vector3 On(float x,float y,float z) => game.pilot.TransformPoint(x,y,z);
                    yield return Photograph("body-helm-side",On(1.05f,1.35f,.75f),On(0,.95f,.05f),58);
                    yield return Photograph("body-helm-front",On(-.45f,1.35f,1.05f),On(0,1.0f,0),58);
                    yield return Photograph("body-helm-hand",On(.05f,1.35f,.45f),On(.33f,.85f,.25f),50);
                    SuitRig.SetHelmetView(dome,false);
                    if(float.IsFinite(KestrelLounge.Aft.x))
                    {
                        // From the aisle, whichever side of the seat that is. His own eyes first,
                        // because nothing brings them back into the chair.
                        var exit=(Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeExits[0];
                        SuitRig.SetHelmetView(dome,false);
                        typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Window});
                        yield return Frames(40);
                        Face(KestrelLounge.Yaw(KestrelLounge.Aft),52);
                        foreach(var outfit in new[]{Outfit.None,Outfit.Field})
                        {
                            Strip(game.pilot,outfit);
                            yield return Frames(20);
                            Save("body-lounge-eyes"+(outfit==Outfit.None?"":"-suit"));
                        }
                        SuitRig.SetHelmetView(dome,true);
                        foreach(var outfit in new[]{Outfit.None,Outfit.Field})
                        {
                            Strip(game.pilot,outfit);
                            string name="body-lounge"+(outfit==Outfit.None?"":"-suit");
                            var toward=On(0,.82f,.25f);
                            yield return Photograph(name,exit+Vector3.up*1.35f+(exit-toward).normalized*.1f,toward,64);
                            yield return Photograph(name+"-side",Vector3.Lerp(exit+Vector3.up*.95f,toward,.12f),toward,48);
                        }
                        Strip(game.pilot,Outfit.None);
                    }
                }
            }
        }
    }
}
