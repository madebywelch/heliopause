using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CourierManifest
    {
        bool Report(string text,bool success=true)
        {
            message=text;
            until=Time.unscaledTime+6;
            return success;
        }

        void SaveWallet()
        {
            if(Application.isBatchMode) return;
            PlayerPrefs.SetInt(Wallet,Credits);
            PlayerPrefs.Save();
        }

        internal string CrewReceipts => receipts??=Application.isBatchMode?"":PlayerPrefs.GetString(Receipts,"");

        // Only Continue retires orders. The store has already upgraded and validated
        // their terms. A resave carries the settled balance and the surviving slots together.
        internal bool RestoreSaved(JourneyRecord state)
        {
            bool wallet=state.Stay.Present && !state.Stay.Account;
            long balance=wallet?Credits:state.Credits;
            var cargo=state.Cargo;
            if(Array.Exists(cargo,job=>!job.Own))
            {
                foreach(var job in cargo)
                {
                    if(job.Own) continue;
                    // A filling tank has not been lifted yet. A full one can
                    // still be standing at the pump waiting for its first lift.
                    bool loaded=job.LoadedOnce || job.Kind==FreightKind.Pillow && job.Stage!=FreightStage.Pickup;
                    balance+=loaded?job.Value:job.Cost;
                }
                cargo=Array.FindAll(cargo,job=>job.Own);
            }
            if(!Restore(cargo,(int)Math.Min(balance,int.MaxValue))) return false;

            // Old courses store a world, without a source. Keep diversions,
            // followed landmarks and the physical trajectory of a crossing.
            bool Objective(int world) => Array.Exists(state.Cargo,job=>!job.Own && job.Slot==state.Focus && job.NextWorld==world)
                && state.SurfacePins?.Exists(pin=>pin.World==world && (pin.Followed || string.IsNullOrEmpty(pin.Name)))!=true;
            if(Objective(state.Target)) (state.Target,state.Plotted)=(state.Port.World,false);
            if(Objective(state.Now.Bound)) state.Now.Bound=-1;
            state.Cargo=cargo;
            state.Credits=Credits;
            state.Focus=0;
            if(wallet)
            {
                state.Stay.Receipts=CrewReceipts;
                state.Stay.Account=true;
            }
            return true;
        }

        internal void RestoreCrew(JourneyRecord state,int peer)
        {
            if(!RestoreSaved(state))
                throw new InvalidOperationException("Cannot restore this captain's freight.");
            if(CarriedBy(0) is Shipment job) job.Carrier=peer;
            receipts=state.Stay.Receipts??"";
        }

        internal void Persist(Expedition game)
        {
            if(game.Crew?.Active==true)
            {
                SaveWallet();
                game.Crew.FreightChanged();
            }
            else Journey.Save(game);
        }

        public int RepairCost(Expedition game)
        {
            var hull=game.damage;
            return Mathf.CeilToInt((100-hull.Integrity)*8)+110*(4-hull.LegsIntact)+
                70*hull.LeakCount+(game.VesselLights?.NeedsService==true?40:0);
        }

        public string CanRepair(Expedition game)
        {
            var reason=Docked(game);
            if(reason!=null) return reason;
            if(game.Lost || game.damage.Debris) return "Service unavailable";
            int cost=RepairCost(game);
            if(cost==0) return "No repairs needed";
            return cost>Credits?"Insufficient credits":null;
        }

        public bool Repair(Expedition game)
        {
            var reason=CanRepair(game);
            if(reason!=null) return Report(reason,false);
            int cost=RepairCost(game);
            game.damage.Service();
            Credits-=cost;
            Persist(game);
            return Report($"Ship repaired   -{cost:N0} cr");
        }

        // Ten crates of building stock for the racks of the ship, from any terminal.
        internal const int StockKg=10*Items.KitKg, StockPrice=360;
        internal string CanRestock(Expedition game)
        {
            var reason=Docked(game);
            if(reason!=null) return reason;
            if(game.Crew?.Active==true && !game.Crew.IsHost) return "Host only";
            if(!game.Depot.Attending(game)) return "Land by a depot";
            if(game.Home.Ledger.Stock(game.FreightPeer)>HomeLedger.Issued-StockKg) return "Racks are full";
            return StockPrice>Credits?"Insufficient credits":null;
        }

        internal bool Restock(Expedition game)
        {
            var reason=CanRestock(game);
            if(reason!=null) return Report(reason,false);
            Credits-=StockPrice;
            int kg=game.Home.Ledger.Restock(game.FreightPeer,StockKg);
            Persist(game);
            return Report($"Building crates   +{kg/Items.KitKg}   -{StockPrice} cr");
        }

        internal bool HasReceipt(string id,out string[] recent)
        {
            recent=CrewReceipts.Split(',',StringSplitOptions.RemoveEmptyEntries);
            foreach(var receipt in recent)
                if(string.Equals(receipt,id,StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool PayCrew(string uniqueId,int amount)
        {
            if(amount<=0 || Credits>int.MaxValue-amount || uniqueId?.Length!=32 ||
                !Guid.TryParseExact(uniqueId,"N",out var id) || id==Guid.Empty) return false;

            // A reconnect can replay a payment. Keep the last 128 shipment IDs
            // alongside the LAN balance, independent of the solo journey.
            if(HasReceipt(uniqueId,out var recent)) return false;
            receipts=id.ToString("N");
            if(recent.Length>0) receipts+=","+string.Join(",",recent,0,Math.Min(127,recent.Length));
            Credits+=amount;
            if(!Application.isBatchMode) PlayerPrefs.SetString(Receipts,receipts);
            SaveWallet();
            return true;
        }
    }
}
