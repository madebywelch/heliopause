using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        internal void ChatRoster(params CrewPilot[] pilots)
        {
            Pilots=pilots;
            Me=pilots[0];
        }
    }

    // The chat between the two players, along the way they walk, board, land,
    // warp, leave and come back.
    public sealed partial class TwoPilots
    {
        CrewChat Chat => crew.Get<CrewChat>();
        ChatLine Line(string text) => Chat.Lines.LastOrDefault(l=>l.Text==text);

        // Both say a line at the same moment. A second line and its receipt
        // prove that everything the host sent before has arrived, so a line
        // that is missing then was never sent.
        IEnumerator Exchange(string id,int channel,bool heard)
        {
            yield return new WaitForSeconds(3.1f);
            yield return Sync("chat-"+id);
            string mine=$"{id} from {Role}",theirs=$"{id} from {(IsHost?"guest":"host")}";
            Chat.Say(channel,mine);
            yield return Wait("receipt "+id,()=>Line(mine) is { Waiting:false });
            yield return Sync("said-"+id);
            Chat.Say(ChatText.Nearby,"then "+mine);
            yield return Wait("second receipt "+id,()=>Line("then "+mine) is { Waiting:false });
            int count=Chat.Lines.Count(l=>l.Text==theirs);
            Verify(count==(heard?1:0) && Line(mine).Unheard==!heard,
                $"{ChatText.Names[channel]} {id}: {(heard?"heard once":"not sent to the other")}, apart {Chat.Apart(host,guest):F0} m");
        }

        IEnumerator ChatBefore()
        {
            ChatSilence();
            if(IsHost) ChatCut();
            yield return Exchange("session",ChatText.Global,true);
            // The guest walks up to the host's ship, and then far away.
            Verify(CrewCoordinates.Relative(crew.Berth,Find(Other).Frame,out var there,out _),"the other ship has a place");
            Vector3 feet=there+new Vector3(12,6,9);
            bool hold=!IsHost;
            IEnumerator Hold()
            {
                var motor=game.GetComponent<CharacterController>();
                while(hold)
                {
                    motor.enabled=false;
                    game.transform.position=feet;
                    yield return null;
                }
                Place(new Vector3(0,.09f,1));
            }
            var before=crew.Me.Frame;
            if(hold) StartCoroutine(Hold());
            yield return Wait("guest beside the host's ship",()=>Find(guest).Frame.Outside && Chat.Apart(host,guest)<40);
            yield return Exchange("near",ChatText.Nearby,true);
            Verify(Line("near from "+(IsHost?"guest":"host")).Where.EndsWith(" m"),"the line says how far, "+Line("near from "+(IsHost?"guest":"host")).Where);
            feet+=new Vector3(300,40,0);
            yield return Wait("guest far away",()=>Chat.Apart(host,guest)>200);
            yield return Exchange("far",ChatText.Nearby,false);
            yield return Sync("chat-walked");
            hold=false;
            yield return Wait("guest home",()=>!Find(guest).Frame.Outside);
            yield return Exchange("ships",ChatText.Ship,false);
            yield return Exchange("strangers",ChatText.Party,false);
            // Said to an empty ship. Whoever boards later reads it.
            if(IsHost)
            {
                Chat.Say(ChatText.Ship,"the kettle is on");
                yield return Wait("nobody aboard yet",()=>Line("the kettle is on") is { Waiting:false,Unheard:true });
            }
            yield return Sync("chat-before");
        }

        static void ChatCut()
        {
            using var session=new CrewSession(null);
            using var preview=new CrewChat(session,null);
            var writer=new CrewPilot { Peer=0,Name="Pilot A" };
            var reader=new CrewPilot { Peer=1,Name="Pilot B" };
            var other=new CrewPilot { Peer=2,Name="Pilot C" };
            var packets=new List<(int peer,ChatWire.Line line)>();
            for(int channel=0;channel<ChatText.Channels;channel++)
            {
                session.ChatRoster(writer,reader);
                reader.Away=false;
                bool cut=false;
                var hall=new ChatHall((a,b)=>double.PositiveInfinity,p=>false,
                    (p,line)=>packets.Add((p,line)),(p,n)=>throw new InvalidOperationException("unexpected missed lines"),
                    p=>cut && p==reader.Peer);
                packets.Clear();
                int number=0;
                ChatWire.Receipt Say(string text)
                {
                    number++;
                    hall.Tick(session.Pilots,number*6);
                    if(!hall.Say(writer.Peer,new() { Channel=channel,Text=text,Number=number },number*6,out var receipt)
                        || receipt.Result!=ChatResult.Said) throw new InvalidOperationException("synthetic chat refused");
                    return receipt;
                }

                var draft=new ChatComposer();
                draft.Begin(channel);
                draft.Typed("ready",5);
                int listeners=preview.Listeners(channel);
                string first=draft.Send(listeners,false,false,ChatPace.WideEvery,0,out _);
                cut=true; // The host knows before the roster arrives.
                string name=ChatText.Names[channel];
                Verify(listeners==1 && first=="ready" && Say(first).Heard==0 && packets.Count==0,
                    name+" cut after preview gives an unheard receipt");
                reader.Away=true;
                cut=false; // Exercise the roster flag on its own.
                draft.Begin(channel);
                draft.Typed("wait",4);
                listeners=preview.Listeners(channel);
                Verify(listeners==0 && draft.Send(listeners,false,false,ChatPace.WideEvery,6,out _)==null && draft.Text=="wait",
                    name+" keeps the draft while the only reader is away");
                for(int i=1;i<=5;i++)
                    if(Say("line "+i).Heard!=0) throw new InvalidOperationException("away pilot counted");
                hall.Tick(session.Pilots,37);
                Verify(packets.Count==0,name+" sends nothing to a reserved seat");
                reader.Away=false;
                hall.Tick(session.Pilots,38);
                hall.Tick(session.Pilots,39);
                bool history=channel is ChatText.Ship or ChatText.Party;
                Verify(preview.Listeners(channel)==1 && packets.Count==(history?5:0) &&
                    packets.Select((p,i)=>p.peer==reader.Peer && p.line.Earlier && p.line.Text=="line "+(i+1)).All(ok=>ok),
                    name+" returns only eligible history once");

                reader.Away=true;
                session.ChatRoster(writer,reader,other);
                hall.Tick(session.Pilots,40); // The new reader gets their history first.
                packets.Clear();
                Verify(preview.Listeners(channel)==1 && Say("live").Heard==1 && packets.Count==1 &&
                    packets[0].peer==other.Peer && !packets[0].line.Earlier,name+" reaches the one live reader");
                packets.Clear();
                hall.Listen(other.Peer,new ChatWire.Ears { Closed=new() { (writer.Peer,false) } });
                Verify(Say("quiet").Heard==1 && packets.Count==0,name+" keeps the live reader's mute private");
            }
        }

        // Nothing is said, so nothing is written, drawn or left for the collector.
        void ChatSilence()
        {
            foreach(var line in Chat.Lines) line.Shown=99;
            long Cost()
            {
                long before=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<1000;i++) { game.Chat.Tick(null); Chat.Tick(.02f,true); }
                return GC.GetAllocatedBytesForCurrentThread()-before;
            }
            Cost();
            long cost=Cost();
            // Some players do not count. ChatStage counts in the editor.
            long counted=GC.GetAllocatedBytesForCurrentThread();
            var probe=new byte[100000];
            bool counts=GC.GetAllocatedBytesForCurrentThread()-counted>=probe.Length;
            Verify(cost==0 && !game.Chat.enabled,$"a thousand silent frames of chat allocate {(counts?cost+" bytes":"an amount this player cannot measure")}, and the panel is off");
        }

        // Every key the ship knows, pressed while somebody writes.
        IEnumerator ChatKeys(bool helm)
        {
            string id=helm?"helm":"deck";
            yield return Tap(Key.Enter);
            Verify(game.Chat.Open && game.Writing && !game.Paused,"Enter opens the chat, "+id);
            // Give the hover a moment to come to rest without a pilot.
            if(helm) yield return Wait("the ship holds still by itself",()=>game.PilotSpeed<.3f);
            yield return new WaitForSeconds(.5f);
            var feet=game.transform.position;
            var place=game.Local.Position;
            var look=game.eyes.transform.rotation;
            string State() => $"{game.EngineOn} {game.GearDown} {game.Seat} {game.Exterior} {game.Map.Open} {game.Pack.Open} {game.Paused} {game.Hovering} {game.Holding} {game.Cruising} {game.DoorsLocked} {game.HatchRequested} {game.RampRequested} {game.Pack.Held} {game.damage.Surveying} {game.Limiter:F3} {game.steps.Requested} {crew.MenuOpen} {game.weather.DebugPanel.Open} {game.GetComponent<Instruments>().ShowFps}";
            string state=State();
            int shots=Snapshots.Next(ShotFolder);
            foreach(Key key in new[]{Key.W,Key.A,Key.S,Key.D,Key.Q,Key.E,Key.R,Key.T,Key.Y,Key.U,Key.I,Key.O,Key.P,Key.F,Key.G,Key.H,Key.J,Key.K,Key.L,Key.Z,Key.X,Key.C,Key.V,Key.B,Key.N,Key.M,
                Key.Digit1,Key.Digit2,Key.Digit3,Key.Tab,Key.Space,Key.LeftCtrl,Key.LeftShift,Key.UpArrow,Key.DownArrow,Key.F2,Key.F4,Key.LeftAlt})
            {
                KeyState(key);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState { delta=new Vector2(40,25) }.WithButton(MouseButton.Left));
                InputSystem.Update();
                yield return null;
                yield return null;
                KeyState();
                InputSystem.QueueStateEvent(Mouse.current,new MouseState());
                InputSystem.Update();
                yield return null;
                if(State()!=state) throw new InvalidOperationException($"{key} reached the ship while writing at the {id}: {state} became {State()}");
            }
            Verify((game.transform.position-feet).magnitude<.05f && (game.Local.Position-place).magnitude<1.5f &&
                Quaternion.Angle(look,game.eyes.transform.rotation)<2 && Snapshots.Next(ShotFolder)==shots,
                $"thirty-eight keys and the mouse reach nothing while writing, {id}, moved {(game.Local.Position-place).magnitude:F2} m");
            Verify(game.Chat.Open,"and the chat is still open");
            // Written and sent with the same calls the text field makes.
            var draft=game.Chat.Composer;
            draft.Typed("/g ",3);
            draft.Typed($"typed at the {id} by {Role}",3);
            Verify(game.Chat.Keys(new Event { type=EventType.KeyDown,keyCode=KeyCode.Return,character='\n' }) && !game.Chat.Open && draft.Text=="","Enter sends and closes, "+id);
            yield return Wait("the typed line has its receipt",()=>Line($"typed at the {id} by {Role}") is { Waiting:false,Unheard:false });
            yield return null;
            yield return Tap(Key.Enter);
            Verify(game.Chat.Open && draft.Channel==ChatText.Global,"it opens again on the last channel");
            draft.Typed("half a thought",3);
            KeyState(Key.Escape);
            game.Chat.Keys(new Event { type=EventType.KeyDown,keyCode=KeyCode.Escape });
            yield return null;
            KeyState();
            yield return null;
            Verify(!game.Chat.Open && !game.Paused && draft.Text=="half a thought","Escape closes the chat, keeps the draft and does not pause");
            draft.Typed("",0);
        }

        static string ShotFolder => System.IO.Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"),"Shots");

        IEnumerator ChatAboard()
        {
            if(!IsHost)
                yield return Wait("who boards reads what was said on this ship before",()=>Line("the kettle is on") is { Where:"before you came" });
            yield return Exchange("aboard",ChatText.Ship,true);
            yield return Exchange("cabin",ChatText.Nearby,true);
            Verify(Line("cabin from "+(IsHost?"guest":"host")).Where=="aboard","a line from the same deck says aboard");
        }

        // Muting and blocking, seen from both sides.
        IEnumerator ChatChoices()
        {
            if(!IsHost) Chat.Mute(host,Captain,false);
            yield return new WaitForSeconds(1.5f);
            yield return Sync("chat-muted");
            Chat.Say(ChatText.Party,"muted "+Role);
            yield return Wait("receipt while muted",()=>Line("muted "+Role) is { Waiting:false });
            yield return Sync("chat-muted-said");
            yield return new WaitForSeconds(.5f);
            Verify(IsHost ? Line("muted guest")!=null && !Line("muted host").Unheard : Line("muted host")==null,"a muted person is not sent, reads on and is not told");
            if(!IsHost) Chat.Allow(Captain);
            yield return new WaitForSeconds(1.5f);
            yield return Exchange("allowed",ChatText.Party,true);
        }

        void ChatReturned()
        {
            Verify(Chat.Lines.All(l=>l.Channel<0) || IsHost,"a returning guest starts with an empty page");
        }
    }
}
