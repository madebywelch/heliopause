using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("quest-first-iron")]
        static IEnumerator FirstIronCard(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Resize(1920,1080);
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Settings.hud=game.Settings.markers=true;
            game.Pack.Reset();
            float yaw=0,pitch=0;
            yield return AimClawAtIron(spot,hud,(y,p)=>{ yaw=y; pitch=p; });

            // Keep the same footing for all three views, with a fresh journey belt.
            game.Pack.Reset();
            game.Equip(true);
            game.BeginQuests(null);
            Face(yaw+35,5);
            yield return Frames(60);
            Save("iron-1-select");
            yield return Grip(Inventory.Tool.Grip);
            yield return Frames(30);
            Save("iron-2-aim");
            Face(yaw,pitch);
            yield return Frames(45);
            Save("iron-3-dig");
            Resize(1280,720);
            yield return Frames(10);
            Save("iron-3-dig-720");
        }

        // Two quartz reefs, pulsed from nearer to the one and then from nearer
        // to the other. The lamp quest keeps the first it was given.
        [LookView("quest-two-finds")]
        static IEnumerator QuestTwoFinds(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            Call(game,"MoveSite",LandingSite.First);
            game.Equip(true);
            game.BeginQuests(null);
            game.QuestPin=Quest.Lamp;
            game.Pack.Store.Add(ItemStack.Of(Inventory.Tool.Steel,4),Inventory.BeltSize);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(150);
            if(!game.EngineOn) game.HelmAction("Engine");
            for(int i=0;i<1200 && (!game.DriveReady || game.Starting);i++) yield return Frames(1);

            double r=OceanWorld.Radius;
            var home=(x:game.Latitude*r,z:game.SurfaceAngle*r);
            var veins=new List<Lode>();
            var reefs=new List<(double x,double z)>();
            PulseVeins.Search(0,home.x,home.z,4500,veins);
            foreach(var body in veins)
                if(body.ore==Matter.Quartz && PulseVeins.Outcrop(0,body,out double x,out double z)) reefs.Add((x,z));
            static double Far((double x,double z) a,(double x,double z) b) => Math.Sqrt((a.x-b.x)*(a.x-b.x)+(a.z-b.z)*(a.z-b.z));
            (double x,double z) Nearest((double x,double z) from)
            {
                var best=reefs[0];
                foreach(var reef in reefs) if(Far(reef,from)<Far(best,from)) best=reef;
                return best;
            }
            // Both reefs ahead of the nose, one at each side.
            (double x,double z) one=default,two=default,nearOne=default,nearTwo=default;
            float heading=0;
            bool found=false;
            foreach(var a in reefs) foreach(var b in reefs) foreach(int side in new[]{1,-1})
            {
                double d=Far(a,b);
                if(found || d<350 || d>900) continue;
                double ux=(b.x-a.x)/d,uz=(b.z-a.z)/d,px=-uz*side,pz=ux*side;
                (double x,double z) At(double along) => (a.x+ux*d*along-px*d*.6,a.z+uz*d*along-pz*d*.6);
                (double x,double z) first=At(.25),second=At(.75);
                if(Nearest(first)!=a || Nearest(second)!=b || OceanWorld.Height(first.x,first.z)<2 || OceanWorld.Height(second.x,second.z)<2) continue;
                (one,two,nearOne,nearTwo,heading,found)=(a,b,first,second,Mathf.Atan2((float)px,(float)pz)*Mathf.Rad2Deg,true);
            }
            if(!found) throw new InvalidOperationException($"No pair among {reefs.Count} quartz reefs");

            (double x,double z) at=default;
            void Hover()
            {
                double level=Math.Max(OceanWorld.Ground(at.x,at.z),0)+90;
                game.Local.ManualEntry(at.x/r,at.z/r,level,Vector3.zero);
                game.StopTurn(Quaternion.Euler(4,heading,0));
            }
            IEnumerator Go((double x,double z) to)
            {
                at=to;
                for(int i=0;i<90 || i<1800 && !game.weather.TerrainReady;i++) { Hover(); yield return Frames(1); }
            }
            var sweep=game.avionics.Minerals;
            string Card() => (string)typeof(Instruments).GetMethod("OreLead",Instance).Invoke(hud,new object[]{game.QuestText((int)Quest.Lamp).Gather});
            // A survey pin may stand some metres along the reef from its outcrop.
            // Collect what is wrong, so that one run brings every picture.
            var wrong=new List<string>();
            (double x,double z) last=default;
            IEnumerator Pulse(string label,(double x,double z) want,bool keeps=false)
            {
                if(!game.avionics.OreMode) game.avionics.SwitchScan();
                if(!sweep.Start(game)) throw new InvalidOperationException("No pulse for "+label);
                for(int i=0;i<3000 && sweep.Running;i++) { Hover(); yield return Frames(1); }
                for(int i=0;i<16;i++) { Hover(); yield return Frames(1); }
                int quartz=0;
                for(int i=0;i<sweep.Count;i++) if(sweep[i].Solid.ore==Matter.Quartz) quartz++;
                if(game.Map.Guidance(0) is not Landmark mark) throw new InvalidOperationException("Nothing followed at "+label);
                double off=Far((mark.Latitude*r,mark.Longitude*r),want);
                string step=game.QuestText((int)Quest.Lamp).Current;
                Debug.Log($"LOOK finds {label}: {quartz} quartz, follows {mark.Name} {Far(want,at):0} m, off by {off:0.0} m, other {Far(want==one?two:one,at):0} m, card '{Card()}', step '{step}'");
                Save(label);
                if(quartz<2 || mark.Name!="Quartz" || off>40 || !Card().StartsWith("Quartz    ") ||
                    keeps && Far((mark.Latitude*r,mark.Longitude*r),last)>1) wrong.Add(label);
                last=(mark.Latitude*r,mark.Longitude*r);
            }

            yield return Go(nearOne);
            yield return Pulse("finds-1-first-pulse",one);
            // Past the glow every find has its tag. The quartz stands out, the rest are small.
            for(float end=Time.time+OreSweep.GlowSeconds+2;Time.time<end;) { Hover(); yield return Frames(1); }
            Save("finds-1-others-quiet");
            yield return Go(nearTwo);
            yield return Pulse("finds-2-kept-though-farther",one,true);
            game.Map.Follow(game,0,-1);
            yield return Pulse("finds-3-other-order",two);
            yield return Go(nearOne);
            yield return Pulse("finds-4-other-order-kept",two,true);

            // A lump from the reef ends its turn: the quest goes on to copper.
            var lump=Stuff.Lump(Matter.Quartz,.5f);
            yield return Go(two);
            game.Pack.Store.Add(lump,Inventory.BeltSize);
            game.Map.Mined(game,Matter.Quartz);
            for(int i=0;i<40;i++) { Hover(); yield return Frames(1); }
            var next=game.QuestText((int)Quest.Lamp);
            Debug.Log($"LOOK finds mined: follows '{game.Map.FollowedName(0)}', step '{next.Current}', card '{Card()}'");
            Save("finds-5-mined");
            if(next.Gather!=Matter.Copper || game.Map.FollowedName(0)=="Quartz") wrong.Add("finds-5-mined");

            // Without the lump and its mark the next pulse takes the nearest again.
            var slots=game.Pack.Store.Slots;
            for(int i=0;i<slots.Length;i++) if(slots[i].Item==Stuff.Item(Matter.Quartz)) slots[i]=default;
            game.Map.Follow(game,0,-1);
            yield return Go(nearOne);
            yield return Pulse("finds-6-next-find",one);
            if(wrong.Count>0) throw new InvalidOperationException("Wrong find at "+string.Join(", ",wrong));
        }
    }
}
