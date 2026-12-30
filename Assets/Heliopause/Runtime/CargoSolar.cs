using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A paid fitting stays one load from the yard to the next yard. The zero
    // value is also what a flight saved before the first array carries.
    [System.Serializable]
    internal struct SolarPallet
    {
        internal enum Place : byte { None, Ramp, Hook, Deck }
        public Place Where;
        public Vector3 Foot;
        public float Pitch;
        internal readonly Pose Pose => new(Foot,Quaternion.Euler(Pitch,0,0));
        internal readonly bool Valid => Where switch
        {
            Place.None or Place.Hook => true,
            Place.Deck => Pitch==0 && ShipCargo.OnDeck(Foot),
            Place.Ramp => Pitch is >=-21 and <=0 && Foot.y is >-1.5f and <.1f &&
                (Foot+Pose.rotation*ShipCargo.ArrayLift.Ring).z is >=-11.42f and <=-11.38f && Foot.x==0,
            _ => false
        };
    }

    public sealed partial class ShipCargo
    {
        // Reserved hook address outside the ship's fleet (at most 16 vehicles).
        internal const int ArraySerial=ushort.MaxValue;
        static readonly Vector3 half=HomeArray.CargoSize*.5f;
        internal static readonly VehicleSpec ArrayLift=new()
        {
            Name="folded solar array", Dry=900, Body=new(0,half.y,0,0),
            Shape=new() { Half=half,Lift=half.y,BayEnd=half.z,Bay=half.x,
                SuitX=half.x+.32f,SuitZ=half.z+.32f,Under=-1.8f,Over=2*half.y },
            Ring=Vector3.up*(2*half.y+.06f),
            Lugs=new Vector3[]{ new(half.x,2*half.y,1),new(half.x,2*half.y,-1) }
        };
        internal SolarPallet Solar;
        SolarPallet shown;
        BoxCollider pallet;
        LiftingStraps eye;
        List<(HomeParts.Part part,Matrix4x4 pose)> folded;
        bool LiftingArray => shown.Where==SolarPallet.Place.Hook;
        internal bool OnRamp => shown.Where==SolarPallet.Place.Ramp ||
            LiftingArray && Crane.Case().position.z-half.z<VehicleHold.Hauler.Ends.x;
        internal Vector3? ArrayPosition
        {
            get
            {
                if(shown.Where==SolarPallet.Place.None) return null;
                var at=LiftingArray ? Crane.Case() : shown.Pose;
                return at.position+at.rotation*Vector3.up*half.y;
            }
        }

        internal static bool OnDeck(Vector3 foot)
        {
            var hold=VehicleHold.Hauler;
            return foot.y==hold.Deck && Mathf.Abs(foot.x)+half.x<hold.Wall &&
                foot.z-half.z>=hold.Ends.x && foot.z+half.z<hold.Ends.y;
        }

        // Called synchronously by the yard on the host. No reservation or
        // inventory changes on failure. Taking requires a released load.
        internal bool TryPutSolar() => Transfer(true);
        internal bool TryTakeSolar() => Transfer(false);
        bool Transfer(bool put)
        {
            if(game==null || game.Crew.Active && !game.Crew.IsHost || !SolarClear(put,out var load)) return false;
            Solar=put ? load : default;
            ShowArray(Solar);
            return true;
        }

        // The listener has no scene. Its captain samples the same clearance
        // as a player host, without permission to add or remove a pallet.
        internal bool SolarClear(bool put,out SolarPallet load)
        {
            load=default;
            if(!Decides || !frame || !frame.gameObject.activeInHierarchy || game.Lost || game.AtTitle ||
                game.Crew.Connecting ||
                !game.FreightLanded || !game.RampRequested || game.CargoRamp is not DrayRamp { Open:true } ramp ||
                Crane is not DrayCrane crane || crane.Carried!=null || game.Freight?.Hoisted!=null ||
                Solar.Where!=(put ? SolarPallet.Place.None : SolarPallet.Place.Ramp)) return false;
            load=RampLoad(ramp);
            var hook=Quaternion.Inverse(load.Pose.rotation)*(crane.Hook-load.Foot);
            if(put && Mathf.Abs(hook.x)<half.x+.06f && Mathf.Abs(hook.z)<half.z+.06f && hook.y<2*half.y+.04f) return false;
            bool prior=Crowded;
            bool clear=load.Valid && Clear(load.Pose);
            Crowded=prior;
            return clear;
        }

        // The trolley stops over the eye. The foot is farther forward on
        // steeper ramps. Use the actual inner leaf, including its hinge offset.
        static SolarPallet RampLoad(DrayRamp ramp)
        {
            float pitch=-ramp.SlopeDegrees;
            var turn=Quaternion.Euler(pitch,0,0);
            float z=DrayCrane.Least.y-(turn*ArrayLift.Ring).z;
            return new SolarPallet { Where=SolarPallet.Place.Ramp,Pitch=pitch,Foot=new(0,ramp.TreadHeight(z),z) };
        }

        bool People(Vector3 foot,Quaternion turn,bool moving)
        {
            bool Near(Vector3 feet)
            {
                float gap=Vehicle.SuitGap(ArrayLift,Quaternion.Inverse(turn)*(feet-foot));
                return gap<0 && (!moving || gap<Vehicle.SuitGap(ArrayLift,pallet.transform.InverseTransformPoint(feet))-.002f);
            }
            if(Near(game.transform.position)) return true;
            var crew=game.Crew;
            if(crew.Active) foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || pilot.Frame.Lost) continue;
                var feet=pilot.Frame.Feet;
                if(pilot.Aboard!=game.CraneShip)
                {
                    if(!pilot.Frame.Outside || crew.Pilot(pilot.Aboard) is not { } vessel ||
                        crew.Pilot(game.CraneShip) is not { } shipPilot ||
                        !CrewCoordinates.Relative(shipPilot.Frame,vessel.Frame,out var offset,out var rotation)) continue;
                    feet=offset+rotation*feet;
                }
                if(Near(feet)) return true;
            }
            return false;
        }

        bool Clear(Pose at)
        {
            Physics.SyncTransforms();
            Crowded=People(at.position,at.rotation,false);
            if(Crowded) return false;
            int count=Physics.OverlapBoxNonAlloc(frame.TransformPoint(at.position+at.rotation*Vector3.up*half.y),
                half-Vector3.one*.008f,touched,frame.rotation*at.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) if(touched[i]!=pallet && Solid(touched[i],null)) return false;
            return count<touched.Length;
        }

        bool ArrayHoist(DrayCrane crane,bool lift)
        {
            if(lift)
            {
                if(Lift(crane.Hook,true,out _)?.Serial!=ArraySerial || game.Freight?.Hoisted!=null ||
                    !Clear(Solar.Pose)) return false;
                crane.Take(0);
                Solar.Where=SolarPallet.Place.Hook;
                // Take up the last centimetres without pulling the foot through the floor.
                var pose=crane.Pose;
                var ring=Solar.Foot+Solar.Pose.rotation*ArrayLift.Ring;
                pose.At=new Vector2(ring.x,ring.z);
                pose.Drop=DrayCrane.Seat-ring.y;
                pose.Swing=default;
                crane.Settle(pose);
            }
            else
            {
                if(Solar.Where!=SolarPallet.Place.Hook) return false;
                AimArray(crane);
                if(!Rests || Mathf.Abs(crane.Case().position.y-Rest.position.y)>.06f) return false;
                Solar=OnDeck(Rest.position) ? new SolarPallet { Where=SolarPallet.Place.Deck,Foot=Rest.position } :
                    RampLoad((DrayRamp)game.CargoRamp);
            }
            ShowArray(Solar);
            return true;
        }

        void AimArray(DrayCrane crane)
        {
            var at=crane.Pose.At;
            var deck=new Vector3(at.x,0,at.y);
            Rest=new Pose(deck,Quaternion.identity);
            bool fits=OnDeck(deck);
            float floor=DrayCrane.Seat-ArrayLift.Ring.y;
            crane.Tilt=Quaternion.identity;
            if(at.y<-9 && game.ObservedRamp is DrayRamp { Open:true } ramp)
            {
                var load=RampLoad(ramp);
                Rest=load.Pose;
                fits=crane.Out && Mathf.Abs(at.x)<.09f && at.y<DrayCrane.Least.y+.09f;
                float down=DrayCrane.Seat-(load.Foot+Rest.rotation*ArrayLift.Ring).y;
                float blend=Mathf.InverseLerp(-9,DrayCrane.Least.y,at.y);
                crane.Tilt=Quaternion.Slerp(Quaternion.identity,Rest.rotation,blend*Mathf.InverseLerp(floor,down,crane.Pose.Drop));
                floor=Mathf.Lerp(floor,down,blend);
            }
            crane.Floor=floor;
            Crowded=false;
            Rests=fits && Clear(Rest);
            if(Crowded) crane.Floor=Mathf.Min(floor,crane.Pose.Drop);
        }

        void ShowArray(SolarPallet load)
        {
            var crane=(DrayCrane)Crane;
            shown=load;
            if(LiftingArray)
            {
                crane.Carried=ArrayLift;
                crane.Ring=ArrayLift.Ring;
                crane.Load=ArrayLift.Dry;
                AimArray(crane);
            }
            else if(crane.Carried==ArrayLift)
            {
                crane.Carried=null;
                crane.Load=0;
                crane.Tilt=Quaternion.identity;
                crane.Floor=null;
            }
            if(load.Where==SolarPallet.Place.None)
            {
                if(pallet) pallet.gameObject.SetActive(false);
                return;
            }
            if(!pallet)
            {
                pallet=new GameObject("Folded solar array").AddComponent<BoxCollider>();
                pallet.transform.SetParent(frame,false);
                pallet.center=Vector3.up*half.y;
                pallet.size=HomeArray.CargoSize;
                pallet.enabled=owner;
                eye=new LiftingStraps(ArrayLift,ArrayLift.Ring,pallet.transform);
                folded=new();
                HomeArray.Pose(0,0,0,default,folded);
            }
            pallet.gameObject.SetActive(true);
            var at=LiftingArray ? crane.Case() : load.Pose;
            pallet.transform.SetLocalPositionAndRotation(at.position,at.rotation);
        }

        void DrawArray()
        {
            if(shown.Where==SolarPallet.Place.None) return;
            if(LiftingArray)
            {
                var at=Crane.Case();
                pallet.transform.SetLocalPositionAndRotation(at.position,at.rotation);
            }
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                HomeArray.Draw(pallet.transform.localToWorldMatrix*HomeArray.CargoPose,game.eyes.transform.position,folded,default,new Vector4(0,0,0,1));
        }
    }
}
