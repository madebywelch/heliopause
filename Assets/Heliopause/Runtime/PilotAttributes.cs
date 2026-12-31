using System;

namespace Heliopause
{
    internal enum PilotAttribute : byte { Strength, Running, Fortitude, Breathing, Reach }

    // Keep the receipts, not a second mutable balance. A replayed quest can
    // never replenish a spent point, even if both firsts arrive in one frame.
    [Serializable]
    internal struct PilotProgress
    {
        internal const int Iron=1<<(int)Quest.Iron, Steel=1<<(int)Quest.Steel;
        public int Paid, Strength, Running, Fortitude, Breathing, Reach;
        internal readonly int Spent => Strength+Running+Fortitude+Breathing+Reach;
        internal readonly int Free => ((Paid&Iron)!=0?1:0)+((Paid&Steel)!=0?1:0)-Spent;

        internal readonly bool Valid => (Paid&~(Iron|Steel))==0 && (uint)Strength<=2 && (uint)Running<=2 &&
            (uint)Fortitude<=2 && (uint)Breathing<=2 && (uint)Reach<=2 && Free>=0;

        internal bool Earn(int quests)
        {
            int before=Paid;
            Paid|=quests&(Iron|Steel);
            return before!=Paid;
        }

        internal readonly int Rank(PilotAttribute a) => a switch
        {
            PilotAttribute.Strength=>Strength,
            PilotAttribute.Running=>Running,
            PilotAttribute.Fortitude=>Fortitude,
            PilotAttribute.Breathing=>Breathing,
            PilotAttribute.Reach=>Reach,
            _=>0
        };

        internal bool Spend(PilotAttribute a,int expectedSpent)
        {
            if(Spent!=expectedSpent || Free<=0 || Rank(a)>=2) return false;
            switch(a)
            {
                case PilotAttribute.Strength: Strength++; break;
                case PilotAttribute.Running: Running++; break;
                case PilotAttribute.Fortitude: Fortitude++; break;
                case PilotAttribute.Breathing: Breathing++; break;
                case PilotAttribute.Reach: Reach++; break;
                default: return false;
            }
            return true;
        }

        internal readonly float Value(PilotAttribute a,bool next=false)
        {
            int rank=Math.Min(2,Rank(a)+(next?1:0));
            return a switch
            {
                PilotAttribute.Strength=>Burden.Free+30*rank,
                PilotAttribute.Running=>rank switch { 1=>6.6f, 2=>7.2f, _=>Footing.GroundSprint },
                PilotAttribute.Fortitude=>PilotEffects.SlowAt(rank),
                PilotAttribute.Breathing=>PilotEffects.FieldSeconds(rank),
                PilotAttribute.Reach=>PilotEffects.CellReach(rank),
                _=>0
            };
        }
    }

    public sealed partial class Expedition
    {
        PilotProgress progress;
        internal event Action AttributesChanged;
        internal int FreePoints => progress.Free;
        internal int Rank(PilotAttribute a) => progress.Rank(a);
        internal float AttributeValue(PilotAttribute a,bool next=false) => progress.Value(a,next);
        internal float GroundPace(bool next=false) => Load.PaceAt(AttributeValue(PilotAttribute.Strength,next));
        internal float SprintReference => Outside?AttributeValue(PilotAttribute.Running):Footing.GroundSprint;

        partial void ReadPilotRanks(int peer,ref int fortitude,ref int breathing,ref int reach)
        {
            var pilot=peer<0 || Crew==null || peer==Crew.LocalPeer ? progress :
                Crew.Get<CrewAttributes>()?.For(peer)??default;
            (fortitude,breathing,reach)=(pilot.Fortitude,pilot.Breathing,pilot.Reach);
        }

        internal bool SpendPoint(PilotAttribute a)
        {
            if(FreePoints<=0 || a>PilotAttribute.Reach || Rank(a)>=2 || Lost) return false;
            if(Crew is { Active:true, IsHost:false })
                return Crew.Get<CrewAttributes>().Request(a,progress.Spent);
            if(!progress.Spend(a,progress.Spent)) return false;
            if(Crew is { Active:true }) Crew.FreightChanged();
            else Journey.Save(this,true);
            AttributesChanged?.Invoke();
            return true;
        }

        internal void ConfirmAttributes(PilotProgress confirmed)
        {
            progress=confirmed;
            personalQuests|=confirmed.Paid&PilotProgress.Iron;
            AttributesChanged?.Invoke();
        }
    }
}
