using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The town seed and both channels travel together. Zero fitting means strapped.
    [Serializable]
    internal struct FounderCargo
    {
        // Two adults, one isolated pellet and three Panewort nuts.
        internal const int Grams=12000+2*400+10+3*12;
        public uint town;
        public FounderBed bed;
        public byte site;
        public ushort fitting;
        // Channel order stays fixed when the case changes hands or beds.
        public string first,second;
        internal const int Letters=20;
        internal static string Tag(string raw)
        {
            string name=ChatText.Fit(raw);
            if(name.Length<=Letters) return name;
            return ChatText.Fit(name[..Letters]);
        }

        internal void CleanTags()
        {
            first=Tag(first);
            second=Tag(second);
        }

        internal bool Valid => bed.sealedBed && bed.Valid(1) && (fitting!=0 || site==0);
    }

    public sealed partial class Expedition
    {
        internal readonly Dictionary<string,FounderCargo> FounderCases=new(StringComparer.OrdinalIgnoreCase);

        internal FounderCargo[] SaveCases()
        {
            var result=new FounderCargo[FounderCases.Count];
            FounderCases.Values.CopyTo(result,0);
            return result;
        }

        internal void RestoreCases(FounderCargo[] saved)
        {
            FounderCases.Clear();
            if(saved==null) return;
            foreach(var cargo in saved)
                if(cargo.Valid)
                {
                    var restored=cargo;
                    restored.CleanTags();
                    FounderCases.TryAdd(restored.bed.id,restored);
                }
        }

        internal string FoundersAt(byte site,ushort fitting)
        {
            foreach(var cargo in FounderCases.Values)
                if(cargo.fitting!=0 && cargo.site==site && cargo.fitting==fitting) return cargo.bed.id;
            return null;
        }

        internal bool CanTag => Crew is not {Active:true,IsHost:false} && Crew?.Visiting!=true;

        internal void TagFounders(string id,byte site,ushort fitting,string first,string second)
        {
            if(!CanTag || !FounderCases.TryGetValue(id,out var cargo) || cargo.fitting!=fitting ||
                fitting==0 || cargo.site!=site || FoundersAt(site,fitting)!=id)
            {
                CrewNotice("Check the Cellarer case at the sand bed");
                return;
            }
            cargo.first=FounderCargo.Tag(first);
            cargo.second=FounderCargo.Tag(second);
            FounderCases[id]=cargo;
            Crew?.Get<CrewTrays>()?.PublishCase(cargo);
            Manifest.Persist(this);
            SwitchSound(true);
        }

        internal string FounderLabel()
        {
            if(Board.TagLine is string draft) return draft;
            if(focus!=Use.Home || homeView==null || homeFitting==0 ||
                FoundersAt(homeView.Site.Id,homeFitting) is not string id) return null;
            var pair=FounderCases[id];
            string a=string.IsNullOrEmpty(pair.first)?"Unnamed":pair.first;
            string b=string.IsNullOrEmpty(pair.second)?"Unnamed":pair.second;
            return $"Cellarers    A   {a}     /     B   {b}"+(CanTag && !Build.Active?"      Shift+F   Name":"");
        }

        string DroverIssue(bool loading)
        {
            if(Crew is {Active:true,IsHost:false} || Crew?.Visiting==true) return "Host moves the sealed case";
            if(!FreightLanded || Drover is not {Liftable:true} || (Drover.Root.position-transform.position).sqrMagnitude>60*60)
                return "Stop the driverless Drover within 60 m";
            if(World==Ochre && !Fauna.Colonies.ClearOfMouths(Drover.Root.position))
                return "Park the Drover 25 m clear of every mouth";
            if(loading && (Manifest.StrappedTo(VehicleBed.Receivers)!=null || Manifest.StrappedTo(VehicleBed.Receivers+1)!=null))
                return "Free both Drover straps";
            return null;
        }

        void StowFounders(LifeTown town,int mouth,string id,Vector3 point)
        {
            var net=Crew?.Get<CrewTrays>();
            if(!Outside || Lost || World!=Ochre || net?.Busy(town.Seed)==true ||
                !Trays.TryGetValue(town.Seed,out var tray) || tray.door!=mouth+1 ||
                !tray.founders.sealedBed || tray.founders.id!=id || FounderCases.ContainsKey(id) ||
                (transform.position-point).sqrMagnitude>16 || DroverIssue(true)!=null ||
                !tray.Exchange(KeeperTray.Action.Recover,Pack.Store,false) ||
                !Manifest.AttachBed(this,id,FounderCargo.Grams))
            {
                CrewNotice("Check the tray, pack space and both Drover straps");
                return;
            }
            // Synchronous host commit. No guest reservation can intervene here.
            tray.Exchange(KeeperTray.Action.Recover,Pack.Store,true);
            var cargo=new FounderCargo {town=tray.town,bed=tray.founders};
            tray.door=tray.count=0;
            tray.founders=default;
            Trays[tray.town]=tray;
            FounderCases.Add(id,cargo);
            net?.Publish(tray);
            PersistCase(cargo);
        }

        void PersistCase(FounderCargo cargo)
        {
            Crew?.Get<CrewTrays>()?.PublishCase(cargo);
            Manifest.Persist(this);
            CrewNotice(cargo.fitting==0?"Cellarers secured on the Drover":"Cellarers in cold sleep on the sand bed");
        }

        string FounderAction(HomeSite site,ushort fitting,out FounderCargo cargo)
        {
            cargo=default;
            string id=FoundersAt(site.Id,fitting);
            bool loading=id!=null;
            if(!loading)
            {
                if(Manifest.StrappedTo(VehicleBed.Receivers) is not {Bridge:true} job) return null;
                id=job.Id;
            }
            if(!FounderCases.TryGetValue(id,out cargo) || !loading && cargo.fitting!=0) return null;
            return DroverIssue(loading) ?? (loading?"Shift+E   Load sealed pair":"Shift+E   Unload sealed pair");
        }

        string FounderPrompt(HomeSite site,ushort fitting)
        {
            string move=FounderAction(site,fitting,out var cargo);
            if(move==null) return "";
            return (cargo.fitting!=0?"Sealed pair    ":"")+move+"    ";
        }

        bool MoveFounders(HomeSite site,HomeFitting sand)
        {
            if(!Hands.RunButtonHeld || FounderAction(site,sand.Id,out var cargo)==null) return false;
            bool loading=cargo.fitting!=0;
            if(DroverIssue(loading) is string issue) { CrewNotice(issue); return true; }
            if(Full || Home.Carried!=null || Pack.Held!=Inventory.Tool.None || Pack.Open)
            {
                CrewNotice("Free your hands first");
                return true;
            }
            if(!HomeShape.Host(sand,out _) || !(loading?Manifest.AttachBed(this,cargo.bed.id,FounderCargo.Grams):
                Manifest.DetachBed(this,cargo.bed.id)))
            {
                CrewNotice("Check the sand bed and both Drover straps");
                return true;
            }
            cargo.site=loading?(byte)0:site.Id;
            cargo.fitting=loading?(ushort)0:sand.Id;
            FounderCases[cargo.bed.id]=cargo;
            PersistCase(cargo);
            return true;
        }
    }

    internal sealed partial class ColonyField
    {
        internal bool ClearOfMouths(Vector3 position)
        {
            if(lookedSeed!=Seed(Ochre)) return false;
            var p=game.Rotation*position;
            double east=game.Latitude*Radius+p.x,north=game.SurfaceAngle*Radius+p.z;
            foreach(var town in chimneys)
                foreach(var m in town.Mouths)
                    if(RangeSquared(m.East-east,m.North-north)<CellarerCrowd.Fear*CellarerCrowd.Fear) return false;
            return true;
        }

        internal void DrawHomeCases()
        {
            foreach(var cargo in game.FounderCases.Values)
            {
                if(cargo.fitting==0 || game.Home.Ledger.Find(cargo.site) is not {} site ||
                    game.Home.Of(site) is not {Awake:true,Distance:<80} view || !view.Root ||
                    !site.Fittings.TryGetValue(cargo.fitting,out var f) || f.Kind!=HomeKind.SandBed) continue;
                DrawBed(view.Root.localToWorldMatrix*Matrix4x4.TRS(f.Position+Vector3.up*.92f,f.Rotation,Vector3.one));
            }
        }
    }
}
