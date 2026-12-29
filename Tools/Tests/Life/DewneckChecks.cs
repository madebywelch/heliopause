#if UNITY_EDITOR
using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static class DewneckChecks
    {
        public static void Run()
        {
            int original=World;
            try
            {
                World=Ochre;
                if(Dewneck.Fed(0,24) || Dewneck.Fed(2,24) || Dewneck.Fed(3,28) ||
                   !Dewneck.Fed(3,24) || !Dewneck.Fed(4,28))
                    throw new Exception("Dawnflush ration");
                var near=new Dewneck {id=12};
                var far=new Dewneck {id=32};
                near.Step(100,1);
                far.Step(100,9);
                float Height(Dewneck neck,double t)
                {
                    neck.Pose(t,out float height,out _,out _);
                    return height;
                }
                if(Height(near,103)>0 || Height(far,103)<=0 || Height(far,107)>0 ||
                   Height(near,279)>0 || Height(near,370)<=0 || Height(far,370)<=0)
                    throw new Exception("Withdrawal order or recovery");
                var grid=new Dawnflush.Survey();
                int Survey(int x,int z,int radius)
                {
                    int count=0,hits=0;
                    for(int j=-radius;j<=radius;j++)
                    for(int i=-radius;i<=radius;i++)
                    {
                        int a=x+i*16,b=z+j*16;
                        if(grid.Read(a,b)==0) continue;
                        for(int n=0;n<8;n++)
                        for(int m=0;m<8;m++) hits+=(int)grid.cover[n*9+m];
                        var garden=Dewneck.Grow(a,b,grid);
                        if(garden==null) continue;
                        var guest=Dewneck.Grow(a,b,grid);
                        for(int k=0;k<garden.Length;k++)
                        {
                            var neck=garden[k];
                            if(neck.id!=guest[k].id || neck.forward!=guest[k].forward)
                                throw new Exception("Guest garden mismatch");
                            var day=WorldClimate.DayAt(World,neck.east/Radius,neck.north/Radius,neck.ground,0);
                            if(!Dewneck.Morning(neck.east,neck.north,neck.ground,day.Sunrise+5*3600) ||
                               Dewneck.Morning(neck.east,neck.north,neck.ground,day.Sunrise+day.Length/4))
                                throw new Exception("Morning or noon");
                        }
                        count+=garden.Length;
                    }
                    Debug.Log($"RELIEF {x},{z} hits {hits}, necks {count}");
                    if(count*3>hits) throw new Exception("Double grazing");
                    return count;
                }
                if(Survey(-558448,-658944,1)!=0) throw new Exception("Open sand");
                if(Survey(1317600,-2734512,3) is <35 or >45) throw new Exception("Rim population");
                Debug.Log("PASS completed");
            }
            finally { World=original; GroundLedger.Release(); }
        }
    }
}
#endif
