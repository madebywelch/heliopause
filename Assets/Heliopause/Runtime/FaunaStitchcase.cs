using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // One cohort per connected Pipereed bed per local orbit. Keep the
    // clump census fixed for that orbit so a late guest reconstructs every bite.
    internal readonly struct StitchcaseBed
    {
        internal readonly int Count;
        readonly double latitude,longitude;

        // Both stations must pass Pipereed.Site over the whole orbit. Require
        // the upstream station on this same wet path, never a nearby pool.
        // Salt fractions are design limits, below the .75 larval analogue
        // (Limnephilus affinis, hp-1m22n). No such tolerance assumed for eggs.
        internal static bool Supports(bool eggSite,bool larvalSite,bool upstream,
            double eggSalt,double larvalSalt) =>
            PipereedPair.Arrived && eggSite && larvalSite && upstream &&
            eggSalt>=0 && eggSalt<=.01 && larvalSalt>=eggSalt && larvalSalt<=.25;

        internal StitchcaseBed(int eligibleClumps,double east,double north)
        {
            double radius=OceanWorld.RadiusOf(0);
            latitude=east/radius;
            longitude=north/radius;
            Count=(int)Math.Min(3000,Pipereed.LitterMg(eligibleClumps,0)/Ration);
        }

        // Vesper does not spin. One local solar day is one orbit. Set phase
        // zero at midnight so dusk always falls at .75 even as the orbit
        // drifts relative to the mean ReliefOutlet year. Read once per bed.
        internal double Phase(double epoch)
        {
            var day=WorldClimate.DayAt(0,latitude,longitude,0,epoch);
            double phase=.75-day.Sunset/day.Length;
            return phase<0 ? phase+1 : phase;
        }

        // A 100 mg ration includes the cost of salt balance, pupation and
        // the adult's brief climb. Feeding ends before the breeding window.
        const int Ration=100;
        // Stagger starts so even the last adult clears its case in the first minute.
        const double Spread=60-StitchcaseEmergence.ClearTime;
        internal static double SinceDusk(double phase) =>
            (phase<.125 ? phase+.25 : phase-.75)*ReliefOutlet.Year;
        internal static float Age(double seconds,int rank,int count) =>
            (float)(seconds-Spread*(rank+1)/count);
        internal static bool Eggs(double phase) => phase>=.875 || phase<.125;

        internal (int larvae,int empty,long eatenMg) At(double epoch) => At(epoch,out _);
        internal (int larvae,int empty,long eatenMg) At(double epoch,out double phase)
        {
            phase=0;
            if(Count==0 || !PipereedPair.Arrived || !double.IsFinite(epoch)) return default;
            phase=Phase(epoch);
            // Last year's split cases weather away at hatch.
            if(phase<.125) return (0,Count,0);
            long eaten=(long)(Count*Ration*Math.Min(1,(phase-.125)/.625));
            int split=(int)(Count*Math.Clamp((SinceDusk(phase)-StitchcaseEmergence.ClearTime)/Spread,0,1));
            return (Count-split,split,eaten);
        }
    }

    public sealed partial class FaunaField
    {
        // Show one case per green stem. The litter budget still counts the whole
        // cohort. Interleave downstream clumps so all four thin together at dusk.
        internal const int CasesPerRoot=7;
        internal static int CaseRank(int slot,int stem,int count) =>
            ((stem*4+slot-2)*2+1)*count/(8*CasesPerRoot);

        internal static uint CaseId(int slot,int stem) =>
            unchecked((uint)ReliefOutlet.Edge*32u+(uint)(slot*CasesPerRoot+stem));

        // Walk a ring just outside the stems in bursts of six whole pulls.
        // Reduce the double clock before converting to float, even after years.
        internal static Vector2 Crawl(int slot,int stem,float scale,float turn,double now,out FaunaContact a)
        {
            const float beat=StitchcaseMotion.Period,pace=StitchcaseMotion.Pace;
            const float walk=6*beat,cycle=walk+StitchcaseMotion.Sewing+12;
            uint id=CaseId(slot,stem);
            double time=now+id%97;
            double rounds=Math.Floor(time/cycle);
            float t=(float)(time-rounds*cycle);
            float radius=.43f*scale;
            double distance=(rounds*walk+Math.Min(t,walk))*pace;
            float angle=turn*Mathf.Deg2Rad+2*Mathf.PI*stem/CasesPerRoot+
                (float)(distance/radius%(2*Math.PI));
            var radial=Bearing(angle);
            float size=FaunaModels.Build(FaunaKinds.Stitchcase).Size;
            a=new FaunaContact {Id=id,Species=FaunaKinds.Stitchcase,Scale=size,FullScale=size,
                Maturity=1,Vitality=1,Travel=new Vector2(radial.y,-radial.x)};
            if(t<walk)
            {
                a.Speed=pace;
                a.Phase=2*Mathf.PI*t/beat;
            }
            else if(t<walk+StitchcaseMotion.Sewing)
            {
                a.Act=FaunaAct.Sew;
                a.ActAge=t-walk;
            }
            else a.Graze=1;
            return radial*radius;
        }

        bool BootNear(Vector3 point)
        {
            if(walking && StitchcaseMotion.Hides((pilot-point).magnitude,known[0].reach)) return true;
            for(int i=0;i<visitors;i++)
                if(observers[i].walking && StitchcaseMotion.Hides((observers[i].feet-point).magnitude,known[i+2].reach))
                    return true;
            return false;
        }

        // Pin the case while the larva hides. Resume from the same foothold,
        // catching up during the next rest. Discard the interruption on re-entry.
        readonly (double seen,double pose,bool held,bool resting)[] caseTimes=new (double,double,bool,bool)[4*CasesPerRoot];

        Mesh clutch;
        Material eggSkin;

        // The clutch sits on the submerged gravel against the upstream roots.
        void DrawEggs(in PipereedBed.Clump root)
        {
            if(!clutch)
            {
                var shape=new WickwingModels.Shape();
                for(int i=0;i<32;i++)
                {
                    float angle=i*2.39996f,r=.0019f*Mathf.Sqrt(i);
                    var at=new Vector3(r*Mathf.Cos(angle),.001f,r*Mathf.Sin(angle));
                    shape.Egg(at,new Vector3(.0003f,.0016f,0),.0014f,new Color(.81f,.52f,.21f,1),5,8);
                }
                clutch=shape.Finish("Stitchcase eggs");
                eggSkin=new Material(Resources.Load<Shader>("Hearth")) {hideFlags=HideFlags.HideAndDontSave};
            }
            var turn=Quaternion.Euler(0,root.Turn,0);
            foreach(var stalk in Pipereed.Stalks(root.Form))
            {
                var offset=turn*(stalk.Foot.normalized*.028f+stalk.Foot*root.Scale);
                double x=FloraField.ReedEast+(double)root.At.x+offset.x,z=FloraField.ReedNorth+(double)root.At.z+offset.z;
                if(!TryFloor(x,z,out float y) || Waterline(x,z)-OpenOcean.Draft-y<.01f) continue;
                Graphics.RenderMesh(new RenderParams(eggSkin){layer=Sightlines.Landscape},clutch,0,
                    Matrix4x4.TRS(inverse*Relative(x,z,y),inverse*turn,Vector3.one));
            }
        }

        internal static bool OnReed(in PipereedBed.Clump root,int stem,Vector3 centre,Quaternion upright,
            uint id,out StitchcaseEmergence life)
        {
            life=default;
            var yaw=Quaternion.Euler(0,root.Turn,0);
            var foot=yaw*(Pipereed.Stalks(root.Form)[stem].Foot*root.Scale);
            double x=FloraField.ReedEast+(double)root.At.x+foot.x,z=FloraField.ReedNorth+(double)root.At.z+foot.z;
            if(!TryFloor(x,z,out float floor)) return false;
            var reed=new StitchcaseStem(root.Form,stem,centre,upright*yaw,root.Scale,floor-root.At.y);
            life=new StitchcaseEmergence(reed,Waterline(x,z)-OpenOcean.Draft-floor,0,id);
            return true;
        }

        void DrawStitchcases(Vector3 camera)
        {
            if(!PipereedPair.Arrived || world!=0 || !flora) return;
            var anchor=Relative(FloraField.ReedEast,FloraField.ReedNorth,0);
            var eye=game.Rotation*camera;
            if((anchor-eye).sqrMagnitude>32*32) return;
            var roots=flora.ReedRoots(out var cases,out _);
            if(roots==null) return;
            double phase=flora.ReedPhase,seconds=StitchcaseBed.SinceDusk(phase);
            int count=cases.larvae+cases.empty;
            if(StitchcaseBed.Eggs(phase) && (anchor+roots[0].At-eye).sqrMagnitude<9)
                DrawEggs(roots[0]);
            for(int slot=2;slot<roots.Count;slot++)
            {
                var root=roots[slot];
                if((anchor+root.At-eye).sqrMagnitude>9*9) continue;
                for(int stem=0;stem<CasesPerRoot;stem++)
                {
                    if(seconds>=0)
                    {
                        if(!OnReed(root,stem,inverse*(anchor+root.At),inverse,CaseId(slot,stem),out var life)) continue;
                        float age=StitchcaseBed.Age(seconds,CaseRank(slot,stem,count),count);
                        bool alive=life.Pose(age,out var shell,out var adult);
                        models.Draw(in shell,true);
                        if(alive) models.Draw(in adult,true);
                        continue;
                    }
                    ref var clock=ref caseTimes[(slot-2)*CasesPerRoot+stem];
                    double now=BinarySystem.Time,dt=now-clock.seen;
                    if(dt<0 || dt>.5) clock.pose=now;
                    else if(!clock.held) clock.pose=Math.Min(now,clock.pose+dt*(clock.resting?2:1));
                    clock.seen=now;
                    var offset=Crawl(slot,stem,root.Scale,root.Turn,clock.pose,out var a);
                    double x=FloraField.ReedEast+(double)root.At.x+offset.x;
                    double z=FloraField.ReedNorth+(double)root.At.z+offset.y;
                    if(!TryFloor(x,z,out float bed) || Waterline(x,z)-OpenOcean.Draft-bed<.03f ||
                        !TryFloor(x+.04,z,out float right) || !TryFloor(x,z+.04,out float front)) continue;
                    var point=Relative(x,z,bed);
                    a.Position=inverse*point;
                    a.Normal=inverse*new Vector3(bed-right,.04f,bed-front).normalized;
                    a.Up=inverse*Vector3.up;
                    a.Forward=inverse*new Vector3(a.Travel.x,0,a.Travel.y);
                    clock.held=BootNear(point);
                    clock.resting=a.Graze>0;
                    if(clock.held)
                    {
                        a.Act=FaunaAct.Freeze;
                        a.Speed=a.Graze=0;
                    }
                    models.Draw(in a,true);
                }
            }
        }
    }
}
