using System;
using UnityEngine;

namespace Heliopause
{
    // A pilot always owns a vessel. A passenger's pose is relative to the
    // vessel they boarded, while their own parked ship remains in the scene.
    public struct CrewFrame
    {
        public int World;
        public double Latitude, Longitude, Altitude, Epoch;
        public Quaternion Rotation, Facing;
        public Vector3 Velocity, Feet, Walking;
        public float Pitch, Drive, Door, Ramp, Limiter, Integrity, Power;
        public bool Orbit, InTransfer, Landed, Gear, Lights, Engine, Seated, Crouched, Outside, HatchOpen, Lost;
        public bool Afloat, Holding, RampFallback, RampStowed, RampBlocked;
        public float RampProgress, RampSlope, BayProgress, CargoDoorProgress, WetProgress;
        public bool RampRequested, BayOpen, CargoDoorOpen, WetOpen, DeckLight, DoorsLocked;
        public ShipAir.State Air;
        public WaterState Water;
        public byte Plumbing;
        // The doors that close behind whoever goes through, one bit for each control.
        public byte Closers;
        public int Warp, TargetWorld;
        internal int Kilograms;
        public float Spool, Output, Draw, RampPitch, RampExtension;
        public bool ReactorOn, ReactorBoost, ReactorCooling;
        public float ReactorKW, ReactorHeat;
        public Vector3 Translation;
        public float TransferTime, TransferDuration;
        public double ArrivalLatitude, ArrivalLongitude, ArrivalBearing;

        // The deck these feet are on, by pilot number. Outside on solid
        // ground the walker has an address of their own instead, and Feet,
        // Facing and Walking are worked out against whichever deck asks.
        public int Deck;
        public bool Grounded;
        // The motor stays beside the chair. Only the visible suit sits.
        internal ushort ChairSite;
        internal ushort ChairId;
        public Place Spot;
        public Quaternion Heading;
        public Vector3 Stride;

        // Weightless on a line in orbit. The rail it is clipped to and how much
        // is out are enough for anyone watching to hang the same line.
        public bool Floating, Hauling, Gripping;
        public int Rail;
        public float Line;

        // Fields travel in parts that change together. A part is always sent
        // whole, so no receiver needs to know what an earlier one contained.
        internal enum Part { Hull, Drive, Passage, Body, Doors, Cabin }
        internal const int Parts=6;
        // Bump when a walk below changes. The golden packet in the crew
        // checks fails until this does.
        internal const int Layout=12;

        // Only snapshots carry these gestures. Requests still use Body alone.
        internal HandPose Hands;
        internal struct HandPose
        {
            internal byte Tuck,Clasp;
            internal bool Wave;
            internal Vector3 Centre;
            internal Quaternion Palm;

            internal void Walk(CrewWire w)
            {
                bool active=Wave || Tuck!=0 || Clasp!=0;
                w.Flag(ref active);
                if(!active) { this=default; return; }
                bool rim=Clasp!=0;
                w.Flag(ref rim);
                byte amount=(byte)w.Bits(rim?Clasp:Tuck,4);
                // The formerly unused zero tuck means a greeting.
                Wave=!rim && amount==0;
                if(rim && amount==0) w.Refuse();
                Tuck=rim?(byte)0:amount;
                Clasp=rim?amount:(byte)0;
                if(!rim) return;
                w.Vector(ref Centre,4,1d/256);
                w.Turn(ref Palm);
            }
        }

        internal static void Walk(Part part,CrewWire w,ref CrewFrame f)
        {
            switch(part)
            {
                case Part.Hull: Hull(w,ref f); break;
                case Part.Drive: Thrust(w,ref f); break;
                case Part.Passage: Passage(w,ref f); break;
                case Part.Body:
                    Body(w,ref f);
                    if(f.Seated || f.Floating) f.Hands=default;
                    else f.Hands.Walk(w);
                    break;
                case Part.Doors: Doors(w,ref f); break;
                default: Cabin(w,ref f); break;
            }
        }

        static void Hull(CrewWire w,ref CrewFrame f)
        {
            w.Int(ref f.World,0,OceanWorld.WorldCount-1);
            w.Flag(ref f.Orbit); w.Flag(ref f.InTransfer); w.Flag(ref f.Landed); w.Flag(ref f.Afloat);
            if(f.Orbit) w.Int(ref f.Kilograms,0,0xffffff);
            else f.Kilograms=0;
            w.Flag(ref f.Holding); w.Flag(ref f.Lost);
            w.Require(f.Warp is 1 or 30);
            bool fast=f.Warp==30;
            w.Flag(ref fast);
            f.Warp=fast?30:1;
            // Half a millimetre near the ground. Far out the same angle would
            // span metres, so spend ten more bits there.
            bool high=f.Altitude>=131072;
            w.Flag(ref high);
            double grain=high?1d/(1L<<42):1d/(1L<<32);
            w.Step(ref f.Latitude,-Math.PI*.5,Math.PI*.5,grain);
            w.Step(ref f.Longitude,-Math.PI,Math.PI,grain);
            w.Step(ref f.Altitude,high?131072:Place.Floor,high?Place.Ceiling:131072,1d/2048);
            w.Turn(ref f.Rotation);
            const float slow=1000;
            bool swift=!(f.Velocity.sqrMagnitude<=slow*slow);
            w.Flag(ref swift);
            w.Vector(ref f.Velocity,swift?350000:slow,swift?1d/64:1d/256);
        }

        static void Thrust(CrewWire w,ref CrewFrame f)
        {
            w.Flag(ref f.Engine);
            w.Fraction(ref f.Drive); w.Fraction(ref f.Limiter); w.Fraction(ref f.Spool); w.Fraction(ref f.Output);
            w.Step(ref f.Draw,0,50000,1);
            w.Vector(ref f.Translation,4,1d/256);
        }

        static void Passage(CrewWire w,ref CrewFrame f)
        {
            w.Int(ref f.TargetWorld,-1,OceanWorld.WorldCount-1); // -1 is no destination
            const double grain=1d/(1<<20),angle=1d/(1L<<42);
            w.Step(ref f.TransferDuration,0,120,grain);
            w.Step(ref f.TransferTime,0,120,grain);
            w.Step(ref f.ArrivalLatitude,-Math.PI*.5,Math.PI*.5,angle);
            w.Step(ref f.ArrivalLongitude,-Math.PI,Math.PI,angle);
            if(f.TransferDuration>0) w.Step(ref f.ArrivalBearing,-Math.PI,Math.PI,angle);
            else f.ArrivalBearing=0;
        }

        internal static void Body(CrewWire w,ref CrewFrame f)
        {
            w.Int(ref f.Deck,0,65535);
            // Grounded bodies cannot occupy a ship seat. Reuse its bit so a
            // walker costs exactly the same as before.
            bool sitting=f.Grounded?f.ChairSite!=0:f.Seated;
            w.Flag(ref sitting); w.Flag(ref f.Crouched); w.Flag(ref f.Outside); w.Flag(ref f.Grounded);
            if(w.Reading) f.Seated=sitting && !f.Grounded;
            w.Step(ref f.Pitch,-90,90,1d/64);
            if(f.Grounded)
            {
                f.ChairSite=sitting?(ushort)w.Bits(f.ChairSite,12):(ushort)0;
                f.ChairId=sitting?(ushort)w.Bits(f.ChairId,16):(ushort)0;
                Place.Walk(w,ref f.Spot);
                w.Turn(ref f.Heading);
                w.Vector(ref f.Stride,60,1d/128);
                if(!w.Reading) return;
                f.Feet=f.Walking=Vector3.zero;
                f.Facing=Quaternion.identity;
                f.Floating=f.Hauling=f.Gripping=false;
                f.Rail=0;
                f.Line=0;
                return;
            }
            f.ChairSite=0;
            f.ChairId=0;
            // A suit can drift far from an open hatch in orbit.
            bool near=f.Feet.sqrMagnitude<=64*64;
            w.Flag(ref near);
            w.Vector(ref f.Feet,near?64:100000,1d/1024);
            w.Turn(ref f.Facing);
            w.Vector(ref f.Walking,60,1d/128);
            bool clipped=f.Rail!=0;
            w.Flag(ref f.Floating);
            if(f.Floating) w.Flag(ref f.Gripping);
            else f.Gripping=false;
            w.Flag(ref clipped);
            if(!clipped) { f.Rail=0; f.Line=0; f.Hauling=false; return; }
            w.Int(ref f.Rail,1,2);
            w.Flag(ref f.Hauling);
            w.Step(ref f.Line,0,64,1d/32);
        }

        static void Doors(CrewWire w,ref CrewFrame f)
        {
            w.Flag(ref f.Gear); w.Flag(ref f.Lights); w.Flag(ref f.DeckLight); w.Flag(ref f.DoorsLocked);
            w.Flag(ref f.HatchOpen); w.Flag(ref f.BayOpen); w.Flag(ref f.CargoDoorOpen); w.Flag(ref f.WetOpen);
            w.Flag(ref f.RampRequested); w.Flag(ref f.RampFallback); w.Flag(ref f.RampStowed); w.Flag(ref f.RampBlocked);
            f.Closers=(byte)w.Bits(f.Closers,Expedition.Doors);
            const int bits=14;
            w.Fraction(ref f.Door,bits); w.Fraction(ref f.Ramp,bits); w.Fraction(ref f.RampProgress,bits);
            w.Fraction(ref f.BayProgress,bits); w.Fraction(ref f.CargoDoorProgress,bits); w.Fraction(ref f.WetProgress,bits);
            // Preserve the signed slope range on the wire.
            w.Step(ref f.RampSlope,-28,35,1d/256);
            w.Step(ref f.RampPitch,-68,14,1d/256);
            w.Step(ref f.RampExtension,0,.989,1d/4096);
        }

        static void Cabin(CrewWire w,ref CrewFrame f)
        {
            w.Require(f.Air.Valid && f.Water.Valid && CabinSystems.ValidPlumbing(f.Plumbing));
            w.Flag(ref f.Air.Present);
            w.Int(ref f.Air.Pumps,0,15); w.Int(ref f.Air.Exposed,0,15); w.Int(ref f.Air.Leaks,0,15);
            static void Gas(CrewWire w,ref float pressure,ref float oxygen)
            {
                // Oxygen can never exceed what the pressure allows, so send
                // the share of it. Full and empty rooms both stay exact.
                const double standard=ShipAir.Standard;
                w.Step(ref pressure,0,250,.025);
                float share=pressure>0?(float)Math.Min(1,oxygen*standard/(100*pressure)):0;
                if(pressure>standard) share=oxygen/100;
                w.Fraction(ref share,13);
                if(w.Reading) oxygen=(float)Math.Min(100,pressure>standard?100*share:100*share*pressure/standard);
            }
            Gas(w,ref f.Air.CabinPressure,ref f.Air.CabinOxygen);
            Gas(w,ref f.Air.EngineeringPressure,ref f.Air.EngineeringOxygen);
            Gas(w,ref f.Air.CargoPressure,ref f.Air.CargoOxygen);
            Gas(w,ref f.Air.WetPressure,ref f.Air.WetOxygen);
            const double litre=1d/16384;
            w.Step(ref f.Water.Fresh,0,WaterState.FreshCapacity,litre);
            w.Step(ref f.Water.Black,0,WaterState.BlackCapacity,litre);
            if(w.Reading) f.Water.Grey=Math.Clamp(WaterState.FreshCapacity-f.Water.Fresh-f.Water.Black,0,WaterState.GreyCapacity);
            f.Plumbing=(byte)w.Bits(f.Plumbing,8);
            w.Step(ref f.Power,0,100,1d/64);
            w.Step(ref f.Integrity,0,100,1d/64);
            w.Flag(ref f.ReactorOn); w.Flag(ref f.ReactorBoost); w.Flag(ref f.ReactorCooling);
            w.Fraction(ref f.ReactorHeat);
            w.Step(ref f.ReactorKW,0,Reactor.BoostKW,.25);
        }

        static readonly CrewWire check=new();

        // Every range lives in the walks above. These rules span fields, and
        // sometimes parts, so they are judged on the assembled frame.
        internal static bool Valid(in CrewFrame frame)
        {
            var f=frame;
            for(int i=0;i<Parts;i++)
            {
                Walk((Part)i,check.Check(),ref f);
                if(!check.Ok) return false;
            }
            return f.Epoch is >=0 and <=1e10 &&
                (!f.ReactorBoost || f.ReactorOn && !f.ReactorCooling) &&
                f.ReactorKW<=(!f.ReactorOn?0:f.ReactorBoost?Reactor.BoostKW:Reactor.RatedKW) &&
                f.TransferTime<=f.TransferDuration &&
                (!f.InTransfer || f.Orbit && f.TargetWorld>=0 && f.TransferDuration>.001f &&
                    (f.World!=f.TargetWorld || f.Altitude>OceanWorld.Shape(f.World).Deep || Transfer.ValidHop(f))) &&
                (!f.Landed || !f.Orbit && !f.Afloat) && (!f.Afloat || !f.Orbit) &&
                (!f.Grounded || f.Outside && !f.Seated) &&
                (!f.Floating || !f.Seated && !f.Grounded);
        }

        // One part on its own is within its ranges.
        internal static bool Fits(Part part,in CrewFrame frame)
        {
            var f=frame;
            Walk(part,check.Check(),ref f);
            return check.Ok;
        }

        // A hull at rest is as true now as when it was last heard from. Its
        // owner has stopped sending because nothing about it has changed.
        internal readonly double At(double now) =>
            !InTransfer && (Landed || Velocity==Vector3.zero) ? now : Epoch;

        // Take over someone's body and leave the ship as it is.
        internal void Wear(in CrewFrame from)
        {
            Deck=from.Deck; Hands=from.Hands;
            Feet=from.Feet; Facing=from.Facing; Walking=from.Walking; Pitch=from.Pitch;
            Seated=from.Seated; Outside=from.Outside; Crouched=from.Crouched;
            ChairSite=from.ChairSite; ChairId=from.ChairId;
            Grounded=from.Grounded; Spot=from.Spot; Heading=from.Heading; Stride=from.Stride;
            Floating=from.Floating; Hauling=from.Hauling; Gripping=from.Gripping; Rail=from.Rail; Line=from.Line;
        }

        // Feet on the ground belong to the ground. The ship beside them can
        // rock on its struts or leave without dragging anyone along.
        internal void Stand(in CrewFrame deck,bool riding,bool afoot=false)
        {
            Grounded=Outside && !Seated && !riding && !Floating && (deck.Landed || afoot) && !deck.InTransfer && !deck.Lost;
            if(!Grounded) { ChairSite=0; ChairId=0; return; }
            Floating=Hauling=Gripping=false;
            Rail=0;
            Line=0;
            var q=deck.Rotation.normalized;
            Spot=Place.Of(deck).Tread(q*Feet);
            Heading=(q*Facing).normalized;
            Stride=q*Walking;
        }

        // Where these feet are on the planet. False on a deck that has no
        // address of its own, which is one in passage between planets.
        internal readonly bool Stands(in CrewFrame deck,out Place at)
        {
            at=Spot;
            if(!CrewCoordinates.Valid(deck)) return false;
            if(Grounded) return true;
            at=Place.Of(deck);
            if(Outside) at=at.Tread(deck.Rotation.normalized*Feet);
            return true;
        }

        // The same feet as seen from a deck, wherever that deck is by now
        // and however far they have walked from it.
        internal void Settle(in CrewFrame deck)
        {
            if(!Grounded || !CrewCoordinates.Relative(deck,Spot,out var feet,out var turn)) return;
            Feet=feet;
            Facing=(turn*Heading).normalized;
            Walking=turn*Stride;
        }
    }

    // The serialized fields are facts. They travel in the roster, in order and
    // only when one changes. Everything that moves is in Frame and does not.
    // Peer is the pilot's number for the whole session, not a connection.
    [Serializable]
    public sealed class CrewPilot
    {
        public int Peer, Dock, Leader, Aboard, InvitedBy=-1;
        public string Name;
        [NonSerialized] internal string Help;
        [NonSerialized] internal float HelpUntil;
        // Only the host keeps the original greeting for existing guest saves.
        // A reserved display name can arrive later and never becomes this key.
        [NonSerialized] internal string GuestKey;
        // A ShipType number. Pilots cannot change ships during a session.
        public int Ship;
        public ShipType Hull => ShipType.Find(Ship);
        // Brings a trike, its cells and their dock into the session.
        internal bool Trike => Hull?.Trike==true;
        public bool FreightLanded;
        public Shipment[] Freight=Array.Empty<Shipment>();
        [NonSerialized] internal CourierManifest Mirror;
        [NonSerialized] public CrewFrame Frame;
        // False until this pilot's first snapshot. There is no pose to draw,
        // board or measure from before that.
        [NonSerialized] internal bool Heard;
        // The line has been broken for longer than a hiccup. The seat is kept,
        // but nobody may wait for this pilot to run anything they share.
        [NonSerialized] internal bool Away;
    }

    public enum CrewAction { Invite, Accept, Decline, Leave, Board, Return, Hatch, Remove }
}
