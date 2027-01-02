using static Heliopause.CrewHost;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    internal enum CrewAsk : byte { Gate, Hatch, Bay, Cargo, Wet, Fitting, Circuit, Valve, Freight, Habit, Party, Satellite, Hold }

    // Every request gets exactly one of these. Pending never travels: it means
    // another machine owns the decision and will give it.
    internal enum CrewAnswer : byte
    {
        Pending, Done, Stale, Reach, Locked, Blocked, Moving, Aboard, Unfit, Busy, Gone,
        Party, Invited, Distance, Landing, Trike, Passenger, NotReceived
    }

    // Ask for an end state, never a toggle, and say what was seen. Asking twice
    // is then harmless. The asker's own body travels along, so nothing depends
    // on a pose or a roster having arrived first.
    internal partial struct CrewRequest
    {
        internal const int Layout=13;
        // Seconds without an answer before the player is told so.
        internal const float Patience=3;
        internal static readonly string[] Circuits={ "Forward hob","Aft hob","Reading","Galley","Washroom","Porch","Ventilation","Heater",
            "Deck","Chart","Hold","Cab","Work","Landing" };
        internal static readonly string[] Valves={ "Tap","Basin tap","Basin heater","Shower","Toilet lid","Flush","Shower temperature",TouchBoard.Room };

        internal long Transfer;
        internal ItemStack Stack;
        internal uint Number;
        internal int Actor,Ship;
        internal CrewAsk What;
        internal CrewFrame Body;
        // Neck to eye, in the asker's own axes. A head cannot leave its suit.
        internal Vector3 Eye;
        internal int Slot;
        internal bool Open;
        internal byte Seen;
        internal FreightAction Handling;
        internal int Revision,Bed;
        // Where a case is to stand or hang in the ship.
        internal Pose Stand;
        internal Guid Cargo;
        internal SatelliteRecord Release;
        internal CrewAction Action;
        internal int Target;

        internal readonly string Fixture => What==CrewAsk.Circuit ? Circuits[Slot] : Valves[Slot];

        internal static void Walk(CrewWire w,ref CrewRequest r)
        {
            w.Number(ref r.Number);
            w.Int(ref r.Actor,0,65535);
            w.Int(ref r.Ship,0,65535);
            int what=(int)r.What;
            w.Int(ref what,0,(int)CrewAsk.Hold);
            if(!w.Ok) return;
            r.What=(CrewAsk)what;
            if(r.What==CrewAsk.Party)
            {
                int action=(int)r.Action;
                w.Int(ref action,0,(int)CrewAction.Remove);
                r.Action=(CrewAction)action;
                w.Int(ref r.Target,0,65535);
                return;
            }
            CrewFrame.Body(w,ref r.Body);
            if(r.What==CrewAsk.Hold)
            {
                r.Transfer=(long)w.Bits((ulong)r.Transfer,63);
                w.Int(ref r.Slot,0,ItemStore.Ship);
                w.Int(ref r.Revision,int.MinValue,int.MaxValue);
                w.Flag(ref r.Open); // into the pack
                r.Stack.Item=(Inventory.Tool)w.Bits((byte)r.Stack.Item,8);
                r.Stack.Count=(byte)w.Bits(r.Stack.Count,8);
                r.Stack.Mode=(GripMode)w.Bits((byte)r.Stack.Mode,2);
                w.Flag(ref r.Stack.Level);
                w.Raw(ref r.Stack.Charge);
                if(r.Stack.Item==Inventory.Tool.Kit) w.Int(ref r.Target,0,ItemStore.Pack*CrateShelf.Stack);
                if(r.Transfer<=0 || !r.Stack.Valid || r.Stack.Empty ||
                    r.Slot==ItemStore.Ship && r.Stack.Item!=Inventory.Tool.Kit) w.Refuse();
                return;
            }
            if(r.What==CrewAsk.Satellite)
            {
                w.Id(ref r.Cargo);
                w.Int(ref r.Revision,0,int.MaxValue);
                CrewSatellites.Throw(w,ref r.Release);
                return;
            }
            if(r.What==CrewAsk.Freight)
            {
                int handling=(int)r.Handling;
                w.Int(ref r.Slot,0,CourierManifest.Limit-1);
                w.Int(ref handling,0,(int)FreightAction.UnhookVehicle);
                // 0, 3 and 4 belonged to collect, deliver and return.
                if(handling is 0 or 3 or 4) { w.Refuse(); return; }
                r.Handling=(FreightAction)handling;
                if(r.Handling is FreightAction.HookVehicle or FreightAction.UnhookVehicle)
                {
                    w.Int(ref r.Target,0,65535);
                    return;
                }
                w.Int(ref r.Bed,0,VehicleBed.Receivers*CellLedger.Garage-1);
                w.Int(ref r.Revision,0,int.MaxValue);
                w.Id(ref r.Cargo);
                if(!w.Ok || r.Handling is not (FreightAction.Secure or FreightAction.Hook or FreightAction.Unhook)) return;
                if(!w.Reading && !(Quaternion.Dot(r.Stand.rotation,r.Stand.rotation)>.5f)) r.Stand.rotation=Quaternion.identity;
                w.Vector(ref r.Stand.position,24,1d/1024);
                w.Turn(ref r.Stand.rotation);
                return;
            }
            const double grain=1d/4096;
            w.Require(r.Eye.x*r.Eye.x+r.Eye.z*r.Eye.z<=.32f*.32f);
            w.Step(ref r.Eye.x,-.32,.32,grain);
            w.Step(ref r.Eye.y,.85,1.85,grain);
            w.Step(ref r.Eye.z,-.32,.32,grain);
            w.Flag(ref r.Open);
            if(r.What==CrewAsk.Fitting) w.Int(ref r.Slot,0,255);
            else if(r.What==CrewAsk.Habit) w.Int(ref r.Slot,0,Expedition.Doors-1);
            else if(r.What==CrewAsk.Circuit) w.Int(ref r.Slot,0,Circuits.Length-1);
            else if(r.What==CrewAsk.Valve)
            {
                w.Int(ref r.Slot,0,Valves.Length-1);
                w.Require(CabinSystems.ValidPlumbing(r.Seen));
                r.Seen=(byte)w.Bits(r.Seen,8);
            }
        }

        // The captain's own deck may have settled since the asker looked.
        internal Ray Gaze(in CrewFrame deck,out CrewFrame body)
        {
            body=Body;
            body.Settle(deck);
            var facing=body.Facing.normalized;
            return new Ray(body.Feet+facing*Eye,facing*Quaternion.Euler(body.Pitch,0,0)*Vector3.forward);
        }

        internal static string Describe(CrewAnswer answer) => answer switch
        {
            CrewAnswer.Stale => "That had already changed. Look again.",
            CrewAnswer.Reach => "Move closer and look straight at it.",
            CrewAnswer.Locked => "The captain has locked the doors.",
            CrewAnswer.Blocked => "Something is in the way.",
            CrewAnswer.Moving => "The boarding steps are still unfolding.",
            CrewAnswer.Aboard => "You are no longer aboard that ship.",
            CrewAnswer.Unfit => "Not possible right now.",
            CrewAnswer.Busy => "Too many requests at once.",
            CrewAnswer.Gone => "That pilot has left.",
            CrewAnswer.Party => "You are not in the same party.",
            CrewAnswer.Invited => "Settle the open invitation first.",
            CrewAnswer.Distance => "Land within 250 m first.",
            CrewAnswer.Landing => "Both ships must be landed.",
            CrewAnswer.Trike => "Step off your vehicle before boarding.",
            CrewAnswer.NotReceived => "The captain never received that request.",
            CrewAnswer.Passenger => "One of the ships has a passenger aboard.",
            _ => ""
        };

        // Twenty a second, bursts of forty. Far above any pair of hands.
        internal struct Allowance
        {
            const double Rate=20,Burst=40;
            double spent,at;
            internal bool Take(double now)
            {
                spent=Math.Max(0,spent-Math.Max(0,now-at)*Rate);
                at=now;
                if(spent+1>Burst) return false;
                spent++;
                return true;
            }
        }
    }

    public sealed partial class CrewSession
    {
        readonly Dictionary<uint,double> asked=new();
        readonly Dictionary<(int actor,uint number),int> relays=new();
        readonly List<uint> overdue=new();
        uint questions;
        internal int Unanswered => asked.Count;

        // One outstanding host switch per guest lets the seat retain just its
        // latest decision. Neither side forgets it when the socket goes away.
        readonly Dictionary<int,(uint number,int slot,bool open,CrewAnswer answer)> circuits=new();
        (uint number,int slot,bool open)? pendingCircuit;
        bool checkingCircuit;

        partial void BeforeReleaseAnswer(int peer,ref bool drop);
        partial void BeforeCircuitSend(int peer,ref bool drop);

        internal void AskHold(CrewRequest r)
        {
            Record(Me,game.CaptureShip());
            r.Body=Me.Frame;
            Ask(r);
        }

        void Ask(CrewRequest r)
        {
            bool circuit=!IsHost && r.What==CrewAsk.Circuit && r.Ship==0;
            if(circuit && pendingCircuit.HasValue) { Told(CrewAnswer.Busy); return; }
            r.Number=++questions;
            r.Actor=LocalPeer;
            if(r.What==CrewAsk.Freight && r.Handling is FreightAction.Lash or FreightAction.Unlash) straps.Add(r.Number,r.Handling==FreightAction.Lash);
            if(IsHost)
            {
                var answer=Decide(Me,r);
                if(answer==CrewAnswer.Pending) asked.Add(r.Number,Time.unscaledTimeAsDouble+CrewRequest.Patience);
                else { Tied(r.Number,answer); Told(answer); }
                return;
            }
            // The newest pose goes first. Only the check on the attached body
            // uses it, and it allows for the pose being lost.
            PublishFrames();
            if(!Post(0,r)) { Tied(r.Number,CrewAnswer.Unfit); Told(CrewAnswer.Unfit); return; }
            asked.Add(r.Number,Time.unscaledTimeAsDouble+CrewRequest.Patience);
            if(r.What==CrewAsk.Satellite) pendingRelease=r;
            if(circuit) pendingCircuit=(r.Number,r.Slot,r.Open);
        }

        static void WalkCircuitCheck(CrewWire w,ref (uint number,int slot,bool open) request)
        {
            w.Number(ref request.number);
            w.Int(ref request.slot,0,CrewRequest.Circuits.Length-1);
            w.Flag(ref request.open);
        }

        void CheckCircuit()
        {
            if(pendingCircuit is not { } request || Returning) return;
            checkingCircuit=true;
            asked[request.number]=Time.unscaledTimeAsDouble+CrewRequest.Patience;
            var w=wire.Write();
            w.Bits((byte)Kind.CircuitCheck,8);
            WalkCircuitCheck(w,ref request);
            Transmit(0,w.Written);
        }

        bool ReadCircuitCheck(int peer,byte[] bytes)
        {
            var w=reader.Read(bytes,1);
            (uint,int,bool) request=default;
            WalkCircuitCheck(w,ref request);
            if(!w.Finished) return false;
            var (number,slot,open)=request;
            // A check follows the request on the ordered line or replaces
            // that line. Seal a missing ID so even a late copy cannot act.
            if(!PriorCircuit(peer,number,slot,open))
            {
                circuits[peer]=(number,slot,open,CrewAnswer.NotReceived);
                Reply(peer,number,CrewAnswer.NotReceived);
            }
            return true;
        }

        bool PriorCircuit(int peer,uint number,int slot,bool open)
        {
            if(!circuits.TryGetValue(peer,out var last) || unchecked((int)(number-last.number))>0) return false;
            bool same=number==last.number && slot==last.slot && open==last.open;
            Reply(peer,number,same?last.answer:CrewAnswer.Stale);
            return true;
        }

        // A guest pays with a strap when asking and has it back if the answer is no. One that
        // is undone comes with the answer, which may be later than the patience of the asker.
        readonly Dictionary<uint,bool> straps=new();
        void Tied(uint number,CrewAnswer answer)
        {
            if(straps.Remove(number,out bool tie) && tie!=(answer==CrewAnswer.Done)) game.Straps.Return();
        }

        void Told(CrewAnswer answer)
        {
            if(answer is CrewAnswer.Pending or CrewAnswer.Done) return;
            Status=CrewRequest.Describe(answer);
            game.CrewNotice(Status);
        }

        void Expire(double now)
        {
            if(asked.Count==0) return;
            overdue.Clear();
            foreach(var entry in asked) if(now>entry.Value) overdue.Add(entry.Key);
            foreach(uint number in overdue)
            {
                if(pendingRelease?.Number==number) { RetryRelease(); continue; }
                if(pendingCircuit?.number==number) { CheckCircuit(); continue; }
                asked.Remove(number);
                Status="No answer from the other pilot.";
                game.CrewNotice(Status);
            }
        }

        // Host only. The connection says who is asking, whatever the packet says.
        void Consider(CrewPilot actor,CrewRequest r)
        {
            r.Actor=actor.Peer;
            bool circuit=r.What==CrewAsk.Circuit && r.Ship==LocalPeer;
            if(circuit && PriorCircuit(r.Actor,r.Number,r.Slot,r.Open)) return;
            if(r.What==CrewAsk.Satellite && PriorRelease(r)) return;
            var member=core.members[actor.Peer];
            var answer=!member.Allowance.Take(Time.unscaledTimeAsDouble) ? CrewAnswer.Busy : Decide(actor,r);
            if(r.What==CrewAsk.Satellite)
            {
                releases[r.Actor]=(r,answer);
                bool drop=false;
                BeforeReleaseAnswer(r.Actor,ref drop);
                if(drop) return;
            }
            if(circuit)
            {
                circuits[r.Actor]=(r.Number,r.Slot,r.Open,answer);
                bool drop=false;
                BeforeCircuitSend(r.Actor,ref drop);
                if(drop) return;
            }
            if(answer!=CrewAnswer.Pending) Reply(r.Actor,r.Number,answer);
        }

        CrewAnswer Decide(CrewPilot actor,in CrewRequest r)
        {
            if(r.What==CrewAsk.Party) return Apply(actor.Peer,r.Action,r.Target);
            if(r.What==CrewAsk.Satellite) return DeploySatellite(actor,r);
            var captain=Find(r.Ship);
            if(!Guest(actor,captain) || r.Body.Deck!=captain.Peer) return CrewAnswer.Aboard;
            if(!Credible(actor,captain,r.Body)) return CrewAnswer.Reach;
            if(r.What==CrewAsk.Hold && r.Stack.Item==Inventory.Tool.Kit)
            {
                if(r.Body.Outside || r.Body.Seated || actor.Frame.Outside || Me==null) return CrewAnswer.Reach;
                return Get<CrewMakers>().ServeHold(r);
            }
            if(captain==Me) return Perform(actor,r);
            if(!core.members.ContainsKey(captain.Peer)) return CrewAnswer.Gone;
            if(!Post(captain.Peer,r)) return CrewAnswer.Unfit;
            relays[(actor.Peer,r.Number)]=captain.Peer;
            return CrewAnswer.Pending;
        }

        // The reported body must be somewhere this pilot could have walked to
        // since their last pose. It trusts that pose. See docs/networking.md.
        bool Credible(CrewPilot actor,CrewPilot captain,CrewFrame body)
        {
            ref var last=ref actor.Frame;
            if(last.Deck!=body.Deck) return true;
            body.Settle(captain.Frame);
            double age=Math.Clamp(BinarySystem.Time-last.Epoch,0,1);
            return (body.Feet-last.Feet).magnitude<=2+age*(2+last.Walking.magnitude)+Footing.GroundSprint*.25f;
        }

        // Runs on the machine that owns the ship.
        CrewAnswer Perform(CrewPilot actor,in CrewRequest r)
        {
            if(Visiting || !Guest(actor,Me) || r.Body.Deck!=LocalPeer) return CrewAnswer.Aboard;
            if(r.Body.Seated) return CrewAnswer.Unfit;
            if(r.What==CrewAsk.Hold)
            {
                if(r.Body.Outside || actor.Frame.Outside || r.Stack.Item==Inventory.Tool.Kit) return CrewAnswer.Reach;
                return Get<CrewMakers>().ServeHold(r);
            }
            // The case they pick up now must be in the hand of someone standing
            // where they say, and this is newer than any snapshot here. A control
            // is asked for when the hand arrives, and its body is from the key.
            if(r.What==CrewAsk.Freight)
            {
                var body=r.Body;
                body.Settle(Me.Frame);
                actor.Frame.Wear(body);
            }
            var answer=r.What==CrewAsk.Freight ? Handle(actor,r) : Operate(actor,r);
            core.urgent=true;
            return answer;
        }

        // Host only.
        void Reply(int actor,uint number,CrewAnswer answer)
        {
            if(actor==LocalPeer)
            {
                Tied(number,answer);
                if(asked.Remove(number)) Told(answer);
                return;
            }
            if(!core.members.TryGetValue(actor,out var member)) return;
            if(answer!=CrewAnswer.Done) member.Meter.Refused++;
            Post(actor,new CrewReply { Actor=actor,Number=number,Answer=answer });
        }

        // A value outside its range has no encoding, so nothing is sent.
        bool Post(int peer,CrewRequest r)
        {
            var w=wire.Write();
            w.Bits((byte)Kind.Request,8);
            CrewRequest.Walk(w,ref r);
            bool drop=false;
            if(peer==0 && r.What==CrewAsk.Circuit && r.Ship==0) BeforeCircuitSend(peer,ref drop);
            if(w.Ok && !drop) Transmit(peer,w.Written);
            return w.Ok;
        }

        void Post(int peer,CrewReply v)
        {
            var w=wire.Write();
            w.Bits((byte)Kind.Answer,8);
            CrewReply.Walk(w,ref v);
            Transmit(peer,w.Written);
        }

        struct CrewReply
        {
            internal int Actor;
            internal uint Number;
            internal CrewAnswer Answer;
            internal static void Walk(CrewWire w,ref CrewReply v)
            {
                w.Int(ref v.Actor,0,65535);
                w.Number(ref v.Number);
                int answer=(int)v.Answer;
                w.Int(ref answer,1,(int)CrewAnswer.NotReceived);
                if(w.Reading) v.Answer=(CrewAnswer)answer;
            }
        }

        bool Answered(int sender,in CrewReply v)
        {
            if(!IsHost)
            {
                if(v.Actor!=LocalPeer) return false;
                Tied(v.Number,v.Answer);
                if(!asked.Remove(v.Number)) return true;
                if(pendingRelease is { } release && release.Number==v.Number)
                {
                    pendingRelease=null;
                    if(v.Answer==CrewAnswer.Done) game.AcceptRelease(release.Cargo);
                }
                if(pendingCircuit is { } request && request.number==v.Number)
                {
                    pendingCircuit=null;
                    if(checkingCircuit)
                    {
                        checkingCircuit=false;
                        string action=$"turn {CrewRequest.Circuits[request.slot]} {(request.open?"on":"off")}";
                        Status=v.Answer==CrewAnswer.Done ? $"The captain accepted your request to {action}." :
                            $"Your request to {action} failed. "+CrewRequest.Describe(v.Answer);
                        game.CrewNotice(Status);
                        return true;
                    }
                }
                Told(v.Answer);
                return true;
            }
            // Only the captain that was asked can answer, and only once.
            if(relays.TryGetValue((v.Actor,v.Number),out int captain) && captain==sender)
            {
                relays.Remove((v.Actor,v.Number));
                Reply(v.Actor,v.Number,v.Answer);
            }
            else core.members[sender].Meter.Ignored++;
            return true;
        }

        // A captain who leaves takes no question with them.
        void Orphan(int peer)
        {
            var lost=new List<(int actor,uint number)>();
            foreach(var relay in relays)
                if(relay.Value==peer || relay.Key.actor==peer) lost.Add(relay.Key);
            foreach(var key in lost)
            {
                relays.Remove(key);
                if(key.actor!=peer) Reply(key.actor,key.number,CrewAnswer.Gone);
            }
        }
    }
}
