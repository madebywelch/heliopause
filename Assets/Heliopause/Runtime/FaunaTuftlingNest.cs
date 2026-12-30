using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal static class TuftlingNest
    {
        // Just inside the cleared bed, away from the family's exposed cooling stand.
        internal static (double east,double north) Site(HerdHome home)
        {
            var bed=home.summer.At(HerdHome.Bed);
            var stand=home.summer.At(HerdHome.Lookout);
            double angle=Math.Atan2(bed.East-stand.East,bed.North-stand.North)+LifeHash.Unit(home.key,930)-.5;
            return (bed.East+6*Math.Sin(angle),bed.North+6*Math.Cos(angle));
        }

        // One clutch per family year. Allow a whole local day for gathering wool
        // and feeding before the first eligible sunrise, even on a late arrival.
        internal static double Dawn(HerdHome home,int year)
        {
            var bed=home.summer.At(HerdHome.Bed);
            double start=LifeClock.At(home.key,year+LifeClock.Opening(LifeSeason.Birth));
            return Ephemeris.NextMorning(2,Orbit.Radial(bed.East/OceanWorld.Radius,bed.North/OceanWorld.Radius),
                start+SolarSystem.DayOf(2));
        }

        internal enum Stage { Absent, Lining, Eggs, Young, Empty }

        internal static Stage At(double since)
        {
            if(since<-.75*SolarSystem.DayOf(2)) return Stage.Absent;
            if(since<0) return Stage.Lining;
            if(since<18*86400) return Stage.Eggs;
            if(since<39*86400) return Stage.Young;
            return since<39*86400+SolarSystem.DayOf(2)?Stage.Empty:Stage.Absent;
        }

        // A surviving grazer must span the evening and the brood so far.
        internal static bool Fed(HerdHome home,double evening,double now)
        {
            double year=LifeClock.Year(home.key,now);
            for(int i=0;i<home.seats;i++)
            {
                var life=FaunaPopulation.Occupant(home.key,home.species,i,year);
                if(life.Lives && LifeClock.At(home.key,life.Birth)<=evening) return true;
            }
            return false;
        }
    }

    public sealed partial class FaunaField
    {
        FeltCup felt;
        HerdHome nestingHome;
        int nestingYear;
        double nestingDawn;

        // A feeding family can be farther from its bed than the acting range.
        // Read the surveyed square even when no moving host is on stage.
        void TuftlingBeds(double now)
        {
            var eye=game.Rotation*game.eyes.transform.position;
            double x=east+eye.x,z=north+eye.z;
            double width=LifeAtlas.Breadth;
            for(double i=Math.Floor((x-32)/width);i<=Math.Floor((x+32)/width);i++)
            for(double j=Math.Floor((z-32)/width);j<=Math.Floor((z+32)/width);j++)
            {
                var homes=LifeAtlas.Herds(LifeAtlas.DemeAt((i+.5)*width,(j+.5)*width));
                for(int k=0;k<homes.Count;k++)
                {
                    var home=homes[k];
                    if(home.species!=FaunaKinds.Lowmane) continue;
                    var bed=home.summer.At(HerdHome.Bed);
                    if(DistanceSq(bed.East-x,LifeLand.Nearest(bed.North,z)-z)>32*32) continue;
                    DrawTuftlingNest(home,now);
                }
            }
        }

        void DrawTuftlingNest(HerdHome home,double now)
        {
            int year=(int)Math.Floor(LifeClock.Year(home.key,now));
            if(nestingHome!=home || nestingYear!=year)
            {
                nestingDawn=TuftlingNest.Dawn(home,year);
                nestingHome=home;
                nestingYear=year;
            }
            double dawn=nestingDawn;
            var stage=TuftlingNest.At(now-dawn);
            if(stage==TuftlingNest.Stage.Absent || !TuftlingNest.Fed(home,dawn-.75*SolarSystem.DayOf(2),now)) return;
            var (x,z)=TuftlingNest.Site(home);
            z=LifeLand.Nearest(z,north);
            if(!OceanWorld.TryFloor(x,z,out float y) || Depth(x,z,y)>=0 || OceanWorld.OverlapsRock(x,z,.13f)) return;
            var normal=Vector3.up;
            if(OceanWorld.TryFloor(x+.1,z,out float right) && OceanWorld.TryFloor(x,z+.1,out float front))
                normal=new Vector3(y-right,.1f,y-front).normalized;
            var pose=Matrix4x4.TRS(inverse*Relative(x,z,y),inverse*Quaternion.FromToRotation(Vector3.up,normal),Vector3.one);
            int eggs=stage==TuftlingNest.Stage.Eggs?3+(int)(LifeHash.Of(home.key,931,(uint)year)&1):0;
            (felt??=new FeltCup()).Draw(pose,eggs);
        }

        sealed class FeltCup : IDisposable
        {
            readonly Material skin=new(Resources.Load<Shader>("Hearth")) {hideFlags=HideFlags.HideAndDontSave};
            readonly Mesh cup,egg;

            internal FeltCup()
            {
                var wool=new WickwingModels.Shape();
                var root=new Color(.19f,.13f,.09f,1);
                var tip=new Color(.77f,.65f,.49f,1);
                for(int row=-3;row<=3;row++)
                    wool.Egg(new Vector3(0,0,.019f*row),new Vector3(.086f-.004f*row*row,0,0),.023f,root,12,16);
                for(int i=0;i<36;i++)
                {
                    float a=i*2*PI/36;
                    var radial=new Vector3(Cos(a),0,Sin(a));
                    var at=radial*(.083f+.004f*Sin(5*a))+Vector3.up*(.021f+.005f*Cos(7*a));
                    var axis=new Vector3(-Sin(a),.12f*Sin(3*a),Cos(a))*.052f;
                    var shade=Color.Lerp(root,tip,.32f+.18f*Sin(11*a));
                    wool.Egg(at,axis,.027f,shade,7,10);
                    wool.Wool(at,axis,.027f,.012f,160,shade,tip,(uint)i+1);
                }
                cup=wool.Finish("Shed Lowmane wool");
                var shell=new WickwingModels.Shape();
                shell.Egg(Vector3.zero,new Vector3(.008f,.020f,0),.016f,new Color(.55f,.78f,.73f,1),16,20);
                egg=shell.Finish("Tuftling egg");
            }

            internal void Draw(Matrix4x4 pose,int eggs)
            {
                var draw=new RenderParams(skin){layer=Sightlines.Landscape,receiveShadows=true};
                Graphics.RenderMesh(draw,cup,0,pose);
                for(int i=0;i<eggs;i++)
                {
                    var turn=Quaternion.Euler(0,i*360f/eggs,0);
                    Graphics.RenderMesh(draw,egg,0,pose*Matrix4x4.TRS(turn*new Vector3(.026f,.039f,0),turn,Vector3.one));
                }
            }

            public void Dispose()
            {
                UnityEngine.Object.Destroy(cup);
                UnityEngine.Object.Destroy(egg);
                UnityEngine.Object.Destroy(skin);
            }
        }
    }
}
