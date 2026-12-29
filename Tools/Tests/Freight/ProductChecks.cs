using System;
using UnityEngine;

namespace Heliopause
{
    // Pure catalogue and ledger checks run before loading the freight scene.
    // Include the serialized form shared by solo journeys and crew snapshots.
    public static class ProductChecks
    {
        static void Check(bool ok,string context)
        {
            if(!ok) throw new InvalidOperationException("Freight catalogue: "+context);
        }

        public static void Validate()
        {
            CheckPickupTracking();
            CheckCapacity();
            var manifest=new CourierManifest();
            const string id="9b1957fa0d8f41399dacacc8448a5d18";
            int routes=0;
            for(int here=0;here<OceanWorld.WorldCount;here++)
            for(int there=0;there<OceanWorld.WorldCount;there++)
            {
                Shipment Sample(FreightKind kind) => CourierManifest.CargoFixture.Sample(here,there,kind);
                Check(Sample((FreightKind)(-1))==null && Sample((FreightKind)CourierManifest.ProductCount)==null,
                    "invalid product");
                if(here==there)
                {
                    for(int i=0;i<CourierManifest.ProductCount;i++) Check(Sample((FreightKind)i)==null,"same world");
                    continue;
                }
                routes++;
                var dispatch=Sample(FreightKind.Dispatch);
                var market=Sample(FreightKind.Trade);
                var drug=Sample(FreightKind.Medicinal);
                var live=Sample(FreightKind.Wildlife);
                var premium=Sample(FreightKind.Premium);
                Check(dispatch.Cost==0 && dispatch.Units==1 && dispatch.Value==CourierManifest.Quote(here,there) &&
                    (there!=1 || dispatch.Name=="Storm recorder"),"dispatch rate");
                Check(market.Cost==560+here*130 && market.Profit==dispatch.Value*((there-here+4)%4==1?3:2)/2,
                    "legacy trade contract");
                Check((drug!=null)==(here==0),"medicinal supply is native to Vesper");
                Check((live!=null)==(LifeNiche.Native(here,here) && LifeNiche.Native(here,there)),
                    "the nursery supplies only species native to both worlds");
                if(drug!=null) Check(drug.Units==40 && drug.Unit=="doses" && drug.Cost>0 &&
                    drug.Name==FloraLineage.For(here,drug.Species,0).SpeciesName && !drug.Premium,
                    "native medicinal doses");
                if(live!=null) Check(live.Units==4 && live.Unit=="embryos" && live.Cost==0 && live.Species==here &&
                    live.Name.ToUpperInvariant()==new FaunaContact{Species=here}.Name && !live.Premium,
                    "native nursery species");
                Check((int)FreightKind.Premium==2 && premium.Name=="Veil resin" &&
                    premium.Units==100 && premium.Unit=="capsules" && premium.Premium &&
                    premium.Cost==100*(9+here) && premium.Profit==100*(38+dispatch.Fee/40),
                    "premium lot retains quantity, purchase and full sales margin");
                foreach(var job in new[]{dispatch,market,drug,live,premium})
                {
                    if(job==null) continue;
                    Check(job.Profit>0 && job.UnitCost*job.Units==job.Cost && job.UnitPrice*job.Units==job.Value &&
                        job.Refund==job.Cost && job.Profit==job.Fee-job.Cost,"full payout and refund");
                    job.Id=id;
                    job.Stage=FreightStage.Secured;
                    job.LoadedOnce=true;
                    job.Condition=.6f;
                    var copy=JsonUtility.FromJson<Shipment>(JsonUtility.ToJson(job));
                    Check(manifest.Restore(new[]{copy},1300) && manifest.Focus.Units==job.Units &&
                        manifest.Focus.Value==Mathf.RoundToInt(.6f*job.Fee) &&
                        manifest.Focus.Refund==Mathf.RoundToInt(.6f*job.Cost),"damaged case round trip");
                    copy.Fee++;
                    Check(!manifest.Restore(new[]{copy},1) && manifest.Credits==1300 &&
                        manifest.Focus.Fee==job.Fee,"inflated sale price or partial restore");
                    copy.Fee--;
                    copy.Name="mislabeled";
                    Check(!manifest.Restore(new[]{copy},0),"wrong species or commodity");
                }
                var old=new Shipment{Id=id,Kind=FreightKind.Premium,Name="Unlicensed isotopes",
                    Origin=here,Destination=there,Fee=dispatch.Fee*3};
                Check(manifest.Restore(new[]{old},500) && manifest.Focus.Units==1 &&
                    manifest.Focus.Name=="Isotope samples" && manifest.Focus.Contents=="Isotope samples" &&
                    manifest.Focus.Value==old.Fee && manifest.Focus.Profit==old.Fee,
                    "0016 isotope shipment retains its terms under a neutral title");
                Check(manifest.Restore(manifest.Snapshot(),500) && manifest.Focus.Units==1 &&
                    manifest.Focus.Value==old.Fee,"neutral isotope receipt survives another load");
                old.Cost=1;
                Check(!manifest.Restore(new[]{old},500),"legacy isotope rate cannot be changed");
            }
            Debug.Log($"PASS {routes} freight routes, native products, batch margins and 0016 receipts");
        }

        static void CheckCapacity()
        {
            var ledger=new CourierManifest();
            var jobs=new Shipment[ledger.Capacity];
            for(int i=0;i<jobs.Length;i++)
            {
                var job=jobs[i]=CourierManifest.CargoFixture.Sample(0,1,FreightKind.Dispatch);
                job.Slot=i;
                job.Id=(i+1).ToString("x32");
            }
            int last=jobs.Length-1;
            Check(ledger.Restore(jobs,640,last) && ledger.Focus.Id==jobs[last].Id && ledger.Count==jobs.Length,
                "last slot survives a full manifest restore");
            Check(!ledger.Box(0) && ledger.Count==jobs.Length && ledger.Credits==640,
                "a full manifest refuses another case without a charge");
            jobs[last].Slot=jobs.Length;
            Check(!ledger.Restore(jobs,0) && ledger.Credits==640 && ledger.ActiveSlot==last,
                "a slot beyond the manifest leaves the original cargo and balance intact");
        }

        static void CheckPickupTracking()
        {
            var dispatch=CourierManifest.CargoFixture.Sample(0,1,FreightKind.Dispatch);
            var trade=CourierManifest.CargoFixture.Sample(0,1,FreightKind.Trade);
            dispatch.Id=1.ToString("x32");
            trade.Id=2.ToString("x32");
            trade.Slot=1;
            var ledger=new CourierManifest();
            Check(ledger.Restore(new[]{dispatch,trade},640,1) && ledger.Count==2 && ledger.SecuredCount==0 &&
                ledger.Focus.Name=="Desalination cells" && ledger.Focus.NextWorld==0,
                "bookings leave the hold empty and the paid case at Vesper");
            Check(ledger.Select(0) && ledger.Focus.Name=="Storm recorder" && ledger.Focus.NextWorld==0 &&
                ledger[1].Name=="Desalination cells" && ledger.Credits==640,"switching orders preserves cargo and funds");
            var selected=ledger.Focus;
            selected.Stage=FreightStage.Carried;
            Check(selected.PickupLeg && ledger.SecuredCount==0,"a case in hand still needs its clamp");
            selected.Stage=FreightStage.Secured;
            selected.LoadedOnce=true;
            Check(ledger.SecuredCount==1 && selected.NextWorld==1 && ledger[1].NextWorld==0,
                "only the clamped case has a delivery leg");
            selected.Stage=FreightStage.Carried;
            Check(ledger.SecuredCount==0 && selected.NextWorld==1,"unloading keeps the destination");
            Debug.Log("PASS Vesper order selection, secured count and pickup to delivery tracking");
        }
    }
}
