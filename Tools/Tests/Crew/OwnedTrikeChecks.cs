using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        CargoTrike originalTrike;
        float originalReserve;

        void CheckOwnedTrike()
        {
            var port=new Vector3(-1.6f,0,-1.5f);
            var angle=Quaternion.Euler(0,168,0);
            var across=Quaternion.Euler(0,90,0);
            static bool InBay(Vector3 p,Quaternion r) => VehicleHold.Hauler.Holds(VehicleSpec.Trike,p,r);
            Verify(InBay(port,angle),"angled trike parks beside the port liner");
            // Sideways, the 1.10 m half-length leaves 1.37 m to centre (2.12 m wall plus .35 m give).
            Verify(InBay(new Vector3(-1.36f,port.y,port.z),across),
                "sideways trike parks just inside the liner allowance");
            Verify(!InBay(new Vector3(-1.38f,port.y,port.z),across),
                "sideways trike cannot park beyond the liner allowance");
            Verify(!InBay(new Vector3(0,0,-7.8f),angle),
                "angled trike cannot park over the ramp");
            var incoming=new Vector3(3,0,-7);
            var glance=CargoTrike.Deflect(incoming,Vector3.forward,true,out float impact);
            var empty=CargoTrike.Deflect(incoming,Vector3.forward,false,out _);
            Verify(impact==7 && glance.x is >1 and <3 && glance.z>0 && glance.z<empty.z &&
                glance.sqrMagnitude<incoming.sqrMagnitude,
                "glancing blows preserve slide, absorb energy and recoil less with cargo");
            Verify(CargoTrike.SuitGap(Vector3.zero)<0 &&
                CargoTrike.SuitGap(new Vector3(.7f,.2f,1.2f))<0 &&
                CargoTrike.SuitGap(new Vector3(1.3f,.2f,0))>0 &&
                CargoTrike.SuitGap(new Vector3(0,2.6f,0))>0,
                "trike guards the swept suit width without blocking the next deck");
            originalTrike=game.Trike;
            if(!crew.Me.Trike)
            {
                Verify(originalTrike==null,"Kestrel does not receive another pilot's trike");
                return;
            }
            Verify(originalTrike is { Available:true, Docked:true, Riding:false, Loaded:false } &&
                originalTrike.Root.gameObject.activeInHierarchy &&
                originalTrike.Root.GetComponent<BoxCollider>().enabled,
                "captain owns one collidable trike in the hold");
            originalReserve=originalTrike.Tether.Seconds;
            Verify(originalReserve>0 && !originalTrike.Tether.Connected &&
                !originalTrike.Mount() && originalTrike.Docked,
                "distant pilot cannot mount or draw from the parked trike");
        }

        void CheckVisitingTrike()
        {
            if(!crew.Visiting) return;
            if(Owns(host)) VerifyGuestTrikeProxy();
            Verify(originalTrike==game.Trike && (game.Trike==null ||
                !game.Trike.Available && !game.Trike.Root.gameObject.activeInHierarchy &&
                !game.Trike.Mount() && !game.Trike.Tether.Connected && !game.Trike.Servicing),
                "visitor cannot launch the parked vehicle or breathe through the other hull");
        }

        void CheckReturnedTrike()
        {
            if(crew.Visiting) return;
            Verify(originalTrike==game.Trike && (game.Trike==null || game.Trike.Available &&
                game.Trike.Docked && !game.Trike.Riding && !game.Trike.Servicing && game.Trike.Tether.Seconds==originalReserve),
                "return preserves the pilot's own trike and air bottle");
        }
    }
}
