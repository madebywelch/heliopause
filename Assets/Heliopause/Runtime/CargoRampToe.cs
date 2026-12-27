using UnityEngine;

namespace Heliopause
{
    public sealed partial class CargoRamp
    {
        // Each part weighs on the toe by how far along the ramp it lies. The
        // hinge carries the rest, so a little over a third stands on the ground.
        internal static float ToeKg {get;}=(ShipType.Sounder.RampLeafKg*.92f+
            ShipType.Sounder.RampSlideKg*(4*(PanelStart+PanelEnd)*.5f+10*Stroke))/Run;
        // How far behind the lip its underside can still reach into the ground.
        const float Bite=.30f, Thickness=.038f;
        readonly Footprints.Bearing toe=new();
        // Half the depth and half the width of what stands on the ground.
        internal static Vector2 LipHalf => new(.5f*Bite,HalfSpan(4));

        // Metres that the drawn toe stands below the one that carries boots.
        internal float Sunk { get; private set; }

        // Lowest edge of the last slide, on the deck.
        static Vector3 Lip(Quaternion tilt) => Hinge+tilt*new Vector3(0,Run,-4*Step-Thickness);

        // Once the actuators let go, the ramp lies on its toe with its own
        // weight. Everybody derives this from the angle and the ground.
        internal void Bed(Expedition game,bool landed,float dt)
        {
            float before=Sunk;
            if(Open && landed && SlopeDegrees!=0)
            {
                var facing=Quaternion.LookRotation(Tilt*Vector3.up,Tilt*Vector3.forward);
                var middle=Lip(Tilt)-Tilt*Vector3.up*(Bite*.5f);
                float load=ToeKg+(game.GetComponent<Footprints>() is Footprints land && land
                    ? land.Crossing(Root.TransformPoint(Hinge),Root.TransformPoint(Tip)) : 0);
                var swing=Tip-Hinge;
                Sunk=toe.Press(game,new(Root.TransformPoint(middle),Root.rotation*facing,new(LipHalf.y,LipHalf.x),0,true,
                    Root.rotation*new Vector3(0,-1,swing.y/swing.z)),load,dt);
            }
            else
            {
                // The rams pull it free before it swings.
                Sunk=Mathf.MoveTowards(Sunk,0,.16f*Mathf.Max(0,dt));
                if(Sunk==0 || !landed || !Walkable) toe.Lift(game,Walkable && landed ? .01f : Safe ? 0 : 1);
            }
            if(Sunk!=before) Drape();
        }

        internal void Depart(Expedition game)
        {
            toe.Release(game);
            Sunk=0;
        }

        void Drape()
        {
            float angle=Sunk==0 ? 0 : Mathf.Asin(Mathf.Clamp(Sunk/Mathf.Max(1,Mathf.Abs((Tip-Hinge).z)),-.1f,.1f));
            bottom.localRotation=Tilt*Quaternion.Euler(-angle*Mathf.Rad2Deg,0,0);
            foreach(var link in links) link.Pose();
        }

        // How much lower the drawn tread is than the solid one at this point.
        internal float Drop(Vector3 deck) => Sunk==0 || Mathf.Abs(deck.x)>2 ? 0 :
            Sunk*Mathf.InverseLerp(Hinge.z,Tip.z,deck.z)*(deck.z<Tip.z-.02f?0:1);
    }
}
