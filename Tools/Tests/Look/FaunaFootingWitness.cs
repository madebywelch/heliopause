using UnityEngine;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // Hold a wild adult still for the camera, including on ground its
        // route planner would normally avoid.
        internal FaunaContact OnBank(int species,double x,double z,Vector3 way,Vector3 position)
        {
            Holds(species,x,z,out float y,out var slope);
            var up=Lean(slope,species);
            var forward=Vector3.ProjectOnPlane(way,up).normalized;
            var inverse=Quaternion.Inverse(game.Rotation);
            var animal=new Animal{ground=y,feet=new Feet()};
            animal.pose=new FaunaContact{Id=7,Species=species,Age=FaunaAge.Adult,Maturity=1,
                Scale=FaunaModels.Build(species).Size,East=x,North=z,Position=position,
                Normal=inverse*up,Up=inverse*Vector3.up,Forward=inverse*forward,
                Travel=Vector2.up,Direction=new Vector2(way.x,way.z),Scuffs=animal.feet.offsets};
            PlantFeet(ref animal,up,forward,1f/30);
            return animal.pose;
        }
    }
}
