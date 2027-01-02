using System;

namespace Heliopause
{
    internal enum PilotAttribute : byte { Strength, Running, Fortitude, Breathing, Reach }

    // Keep the receipts, not a second mutable balance. A replayed quest can
    // never replenish a spent point, even if both firsts arrive in one frame.
    [Serializable]
    internal partial struct PilotProgress
    {
        internal const int Iron=1<<(int)Quest.Iron, Steel=1<<(int)Quest.Steel;
        public int Paid, Strength, Running, Fortitude, Breathing, Reach;
        internal readonly int Spent => Strength+Running+Fortitude+Breathing+Reach;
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
            if(Spent!=expectedSpent || Free<=0 || Rank(a)>=PilotProgress.Max) return false;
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
            int rank=Math.Min(Max,Rank(a)+(next?1:0));
            return a switch
            {
                PilotAttribute.Strength=>Burden.Free+15*rank,
                PilotAttribute.Running=>Footing.GroundSprint+.3f*rank,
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
            if(FreePoints<=0 || a>PilotAttribute.Reach || Rank(a)>=PilotProgress.Max || Lost) return false;
            if(Crew is { Active:true, IsHost:false })
                return Crew.Get<CrewAttributes>().Request(a,progress.Spent);
            if(!progress.Spend(a,progress.Spent)) return false;
            ExperienceLeft=0;
            if(Crew is { Active:true }) Crew.FreightChanged();
            else Journey.Save(this,true);
            AttributesChanged?.Invoke();
            return true;
        }

        internal void ConfirmAttributes(PilotProgress confirmed,Experience source,bool live)
        {
            var before=progress;
            progress=confirmed;
            if(confirmed.Spent>before.Spent) ExperienceLeft=0;
            personalQuests|=confirmed.Paid&QuestBits.Personal;
            if(live && progress.XP>before.XP) { ShowExperience(before,source); return; }
            AttributesChanged?.Invoke();
        }
    }
}
