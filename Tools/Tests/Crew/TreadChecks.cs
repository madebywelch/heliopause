using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // Each pilot marks the growth beside their own ship. The other must derive
    // the same marks, a replayed guest gets both, and the host turns away a
    // passage that the known vehicle cannot have made.
    public sealed partial class TwoPilots
    {
        IEnumerator CheckTread()
        {
            var flora=game.weather.GetComponent<FloraField>();
            yield return Sync("tread-ready");
            uint mine=0;
            yield return Wait("growth stands beside the own ship",()=>flora.MarkForCrewTest(IsHost?.8f:1.2f,out mine));
            Verify(mine!=0,"own passage marks the ground at once");
            yield return Wait("both passages mark the ground",()=>flora.tread.Marked(IsHost?1.2f:.8f)>0,6);
            var channel=crew.Get<CrewTread>();
            if(!IsHost)
            {
                // A trike that nobody rides, forty metres from its ship.
                var spot=flora.ForgePassage(channel);
                yield return Sync("tread-forged");
                Verify(!flora.tread.Look(spot.world,spot.seed,spot.east,spot.north,0).Live,"a forged passage comes back to nobody");
            }
            else
            {
                yield return Sync("tread-forged");
                yield return Wait("host refuses a passage without a rider",()=>channel.Refused>0,6);
            }
            yield return Sync("tread-applied");
        }

        IEnumerator ReplayedTread()
        {
            var flora=game.weather.GetComponent<FloraField>();
            yield return Wait("trodden ground survived reconnection",()=>flora.tread.Marked(.8f)>0 && flora.tread.Marked(1.2f)>0);
            int age=FloraTread.Tick(game.EcologyTime)-flora.tread.Newest();
            Verify(age>=-8 && age<FloraTread.Ticks*600,"replayed ground is as old as on the host");
        }
    }

    public sealed partial class FloraField
    {
        // The nearest plant within reach of the captain's own ship.
        internal bool MarkForCrewTest(float press,out uint site)
        {
            site=0;
            if(game.InOrbit) return false;
            foreach(var patch in layers[3].patches)
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                double x=patch.x*(double)layers[3].side+plant.root.x,z=patch.z*(double)layers[3].side+plant.root.z;
                if((x-east)*(x-east)+(z-north)*(z-north)>40*40 || plant.harm.Any) continue;
                Press(x,z,.5f,press,0);
                site=plant.lineageSite|1;
                return plant.harm.Any;
            }
            return false;
        }

        internal (int world,uint seed,double east,double north) ForgePassage(CrewTread channel)
        {
            var path=new FloraPassage();
            path.Begin(FloraPassage.Kind.Wheels,world,seed,Snap(east+40),Snap(north),FloraTread.Tick(game.EcologyTime));
            path.steps[path.count++]=new FloraPassage.Step();
            path.steps[path.count++]=new FloraPassage.Step{north=16,press=0xfff,sweep=255};
            channel.Add(path,1);
            return (world,seed,path.east/(double)FloraPassage.Grid,path.north/(double)FloraPassage.Grid+TrikeModel.HalfBase+.25);
        }
    }

    internal sealed partial class FloraTread
    {
        internal int Newest()
        {
            int newest=int.MinValue;
            foreach(var tile in tiles.Values) foreach(var m in tile.marks) if(m.Live) newest=Math.Max(newest,m.last);
            return newest;
        }

        // Cells that carry exactly this load at the middle of a disc.
        internal int Marked(float press)
        {
            int count=0;
            foreach(var tile in tiles.Values) foreach(var m in tile.marks) if(m.press==Load(press)) count++;
            return count;
        }
    }
}
