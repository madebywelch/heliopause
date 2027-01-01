using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // What feet, wheels and hulls do to Hollowheath, and what a scanner reads of it. The marks are
    // those of FloraTread, so a save, a guest and the grass beside it all tell the same story.
    public sealed partial class FloraField
    {
        // Heather is thin brittle wood: a boot bends it and snaps some, a wheel snaps nearly all, and
        // a path that is walked again and again dies. Dwarf shrubs resist little and return slowly, see Cole 1995,
        // Experimental trampling of vegetation, J. Appl. Ecol. 32. The numbers are chosen, not measured.
        static readonly FloraBody HeathWood=new(.42f,.003f,0,1,3.8f);
        // Keep the old boot response (13 * 5) even at Earth gravity (71). Repeated steps
        // still add wear at their actual pressure. A wheel can break the whole stem.
        const int HeathYield=5, HeathBoot=65;
        // As long as the other shrubs of Vesper take, before FloraTread forgets the marks.
        const float HeathLife=2400;

        static float HeathScale(int age) => (.05f+.37f*(1-Mathf.Exp(-age/10f)))/.42f;

        // Read the marks under a group. A body is grown again once it would look different.
        internal void HurtHeath(HeathGroup group,double now)
        {
            for(int p=0;p<group.plants.Length;p++)
            {
                ref var plant=ref group.plants[p];
                var middle=group.pose*new Vector3(plant.At.x,0,plant.At.y);
                double e=group.east+middle.x,n=group.north+middle.z;
                Hollowheath.Hurt[] fresh=null;
                if(tread.Any(world,seed,e-plant.Reach,n-plant.Reach,2*plant.Reach))
                {
                    int lanes=plant.Lanes,tick=FloraTread.Tick(now);
                    for(int k=0;k<lanes*lanes;k++)
                    {
                        var at=group.pose*new Vector3((k%lanes-lanes/2)*FloraTread.Cell,0,(k/lanes-lanes/2)*FloraTread.Cell);
                        double x=e+at.x,z=n+at.z;
                        var mark=tread.Look(world,seed,x,z,0);
                        if(!mark.Live) continue;
                        if(mark.press<FloraTread.Plate)
                        {
                            int peak=mark.press<=FloraTread.Tread ? HeathBoot : FloraTread.Full;
                            mark.press=(byte)Math.Min(peak,HeathYield*mark.press);
                        }
                        uint site=SiteSeed(world,(int)Math.Floor(x/FloraTread.Cell),(int)Math.Floor(z/FloraTread.Cell));
                        var harm=FloraHarm.From(mark,HeathWood,HeathScale(plant.Age),.5f,HeathLife,site,tick);
                        if(!harm.Any) continue;
                        float way=harm.way*(2*Mathf.PI/FloraTread.Headings);
                        fresh??=new Hollowheath.Hurt[lanes*lanes];
                        fresh[k]=new Hollowheath.Hurt { Way=new Vector2(Mathf.Sin(way),Mathf.Cos(way)),
                            Lie=harm.Lie(now),Hinge=harm.hinge,Dead=harm.dead,Lost=harm.lost };
                    }
                }
                if(Alike(plant.hurt,fresh)) continue;
                // A new array, a worker may still read the old one.
                plant.hurt=fresh;
                int count=group.plants.Length;
                group.bodies[0].wanted++;
                group.bodies[1+p].wanted++;
                group.bodies[1+count+p].wanted++;
            }
        }

        static bool Alike(Hollowheath.Hurt[] old,Hollowheath.Hurt[] fresh)
        {
            if(old==null && fresh==null) return true;
            for(int k=0;k<(old??fresh).Length;k++)
                if(!(old==null ? default : old[k]).Near(fresh==null ? default : fresh[k])) return false;
            return true;
        }

        bool HeathGrown(double x,double z,float reach)
        {
            foreach(var group in heath)
            {
                if(group==null || Math.Abs(group.east-x)>32 || Math.Abs(group.north-z)>32) continue;
                foreach(var plant in group.plants)
                {
                    var at=group.pose*new Vector3(plant.At.x,0,plant.At.y);
                    double dx=group.east+at.x-x,dz=group.north+at.z-z,far=reach+plant.Reach;
                    if(dx*dx+dz*dz<far*far) return true;
                }
            }
            return false;
        }

        // Look at the marks in the next frame instead of the next second.
        void TrampleHeath(double left,double low,double right,double high)
        {
            const float pad=HeathWide+4;
            foreach(var group in heath)
                if(group!=null && group.east>left-pad && group.east<right+pad && group.north>low-pad && group.north<high+pad)
                    group.looked=float.NegativeInfinity;
        }

        // The shoot or the tuft that a ray meets first. Origin and direction point east, up and north.
        bool IdentifyDrawn(Vector3 origin,Vector3 direction,double x,double z,ref float nearest,out string name,
            out FloraEcology ecology)
        {
            name=null;
            ecology=default;
            if(world!=0) return false;
            foreach(var group in heath)
            {
                if(group==null || group.plants.Length==0) continue;
                var offset=new Vector3((float)(group.east-x),group.ground-game.Local.Position.y,(float)(group.north-z))-origin;
                if(offset.magnitude>nearest+HeathWide+4) continue;
                var turn=Quaternion.Inverse(group.pose);
                var start=turn*-offset;
                var beam=turn*direction;
                foreach(var plant in group.plants)
                {
                    var middle=new Vector3(plant.At.x,plant.Level(0,0),plant.At.y);
                    float along=Mathf.Clamp(Vector3.Dot(beam,middle-start),0,nearest), wide=plant.Reach+1;
                    if((start+beam*along-middle).sqrMagnitude>wide*wide) continue;
                    List<Hollowheath.Shoot> shoots;
                    lock(grown) if(!grown.TryGetValue((plant.Seed,plant.Age),out shoots)) continue;
                    foreach(var shoot in shoots)
                    {
                        if(!shoot.Alive || !plant.Free(shoot.Root)) continue;
                        var hurt=plant.Hurt(shoot.Root);
                        if(hurt.Lost>.85f) continue;
                        float tall=shoot.Height*(1-.8f*hurt.Lie)*(1-hurt.Lost);
                        var root=plant.At+plant.Turn(shoot.Root.x,shoot.Root.y)+hurt.Way*(.4f*shoot.Height*hurt.Lie);
                        var heart=new Vector3(root.x,plant.Level(shoot.Root.x,shoot.Root.y)+.5f*tall,root.y);
                        float hit=HandheldScanner.Ellipsoid(start-heart,beam,new Vector3(.085f,.55f*tall+.01f,.085f));
                        if(!(hit<nearest)) continue;
                        nearest=hit;
                        name="Hollowheath";
                        ecology=FloraEcology.Heather(plant.Age);
                    }
                }
            }
            foreach(var plant in silver)
            {
                var offset=new Vector3((float)(plant.x-x),plant.bed-game.Local.Position.y,(float)(plant.z-z))-origin;
                if(offset.magnitude>nearest+2) continue;
                // The longest ribbon, see Backsilver.Build. The backwash combs them out to sea.
                float age=Mathf.SmoothStep(0,1,.1f+.18f*plant.age), length=Mathf.Lerp(.19f,.88f,age);
                var turn=Quaternion.Inverse(Quaternion.LookRotation(new Vector3(plant.away.x,0,plant.away.y)));
                float hit=HandheldScanner.Ellipsoid(turn*-offset-new Vector3(0,.25f*length,.25f*length),turn*direction,
                    new Vector3(.3f*length+.04f,.3f*length+.03f,.45f*length+.04f));
                if(!(hit<nearest)) continue;
                nearest=hit;
                name="Backsilver";
                ecology=FloraEcology.Surfgrass(plant.age);
            }
            return name!=null;
        }
    }
}
