using System;
using UnityEngine;

namespace Heliopause
{
    // A pilot always owns a vessel. A passenger's pose is relative to the
    // vessel they boarded, while their own parked ship remains in the scene.
    [Serializable]
    public struct CrewFrame
    {
        public int World;
        public double Latitude, Longitude, Altitude, Epoch;
        public Quaternion Rotation, Facing;
        public Vector3 Velocity, Feet, Walking;
        public float Pitch, Drive, Door, Ramp, WeatherTime, Throttle, Integrity, Pressure, Power;
        public bool Orbit, InTransfer, Landed, Gear, Lights, Engine, Seated, Crouched, Outside, HatchOpen, Lost;
        public bool Afloat, Holding, Returning, Pumping, RampFallback, RampStowed, RampBlocked;
        public int Warp, TargetWorld;
        public float Spool, Output, Oxygen, Draw, RampPitch, RampExtension;
        public bool ReactorOn, ReactorBoost, ReactorCooling;
        public float ReactorKW, ReactorHeat;
        public Vector3 Translation;
        public bool PatrolVisible, PatrolLock;
        public Vector3 PatrolOffset;
        public float PatrolProgress;
        public float TransferTime, TransferDuration;
        public double ArrivalLatitude, ArrivalLongitude;

        // Reject the entire sample before it can reach a transform, the
        // planetary clock, or a terrain lookup. Comparisons reject NaN too.
        internal static bool Valid(in CrewFrame f)
        {
            static bool Unit(Quaternion q) => Quaternion.Dot(q,q) is >=.995f and <=1.005f;
            static bool Fraction(float a) => a is >=0 and <=1;
            static bool Angles(double lat,double lon) =>
                Math.Abs(lat)<=Math.PI*.5+1e-10 && Math.Abs(lon)<=Math.PI+1e-10;
            return (uint)f.World<OceanWorld.WorldCount && (uint)f.TargetWorld<OceanWorld.WorldCount &&
                Angles(f.Latitude,f.Longitude) && Angles(f.ArrivalLatitude,f.ArrivalLongitude) &&
                f.Altitude is >=-1000 and <=1e12 && f.Epoch is >=0 and <=1e10 &&
                f.WeatherTime is >=0 and <=1e10f && f.Warp is 1 or 30 &&
                Unit(f.Rotation) && Unit(f.Facing) && Math.Abs(f.Pitch)<=90 &&
                f.Velocity.sqrMagnitude<=350000f*350000f && f.Translation.sqrMagnitude<=16 &&
                f.Feet.sqrMagnitude<=100000f*100000f && f.Walking.sqrMagnitude<=60*60 &&
                f.PatrolOffset.sqrMagnitude<=16000000 && Fraction(f.PatrolProgress) &&
                Fraction(f.Drive) && Fraction(f.Spool) && Fraction(f.Output) && Fraction(f.Throttle) &&
                Fraction(f.Door) && Fraction(f.Ramp) && f.RampPitch is >=-68 and <=14 &&
                f.RampExtension is >=0 and <=.989f && f.Draw is >=0 and <=50000 &&
                Fraction(f.ReactorHeat) && (!f.ReactorBoost || f.ReactorOn && !f.ReactorCooling) &&
                f.ReactorKW>=0 && f.ReactorKW<=(!f.ReactorOn?0:f.ReactorBoost?Reactor.BoostKW:Reactor.RatedKW) &&
                f.Pressure is >=0 and <=250 && f.Oxygen is >=0 and <=100 &&
                f.Power is >=0 and <=100 && f.Integrity is >=0 and <=100 &&
                f.TransferDuration is >=0 and <=120 && f.TransferTime>=0 && f.TransferTime<=f.TransferDuration &&
                (!f.InTransfer || f.Orbit && f.World!=f.TargetWorld && f.TransferDuration>.001f) &&
                (!f.Landed || !f.Orbit && !f.Afloat) && (!f.Afloat || !f.Orbit);
        }
    }

    [Serializable]
    public sealed class CrewPilot
    {
        public int Peer, Dock, Leader, Aboard, InvitedBy=-1;
        public string Name, Identity;
        public bool Sounder, FreightLanded;
        public Shipment[] Freight=Array.Empty<Shipment>();
        public int Focus;
        [NonSerialized] internal CourierManifest Mirror;
        [NonSerialized] internal string[] Worked;
        [NonSerialized] internal int Assisting;
        public CrewFrame Frame;
    }

    public enum CrewAction { Invite, Accept, Decline, Leave, Board, Return, Hatch, Remove }
}
