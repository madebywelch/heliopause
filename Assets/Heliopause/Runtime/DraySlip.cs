using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A Dray while she is being built, in five states: keel and legs, ribs, floors
    // and tanks, half skinned, skinned without engines and helm. Drawn by
    // Tools/Blender/dray/slip.py. Each file holds every part once, and the path of a
    // part ends in the first and the last state in which it stands.
    [DefaultExecutionOrder(900)]
    sealed class DraySlip : MonoBehaviour
    {
        internal const int States=5;
        static readonly string[] files={"DraySlip","DraySlipNear","DraySlipFar","DraySlipVeryFar"};
        static readonly float[] edges={25,110,400};

        readonly KestrelModel[] levels=new KestrelModel[files.Length];
        Transform eye;
        int state=1,level=-1,installed=States;
        float stroke=1;

        // The last three batches are cumulative over the skinned hull. A restored
        // order stands still. Only a fresh installation moves into its seat.
        internal void Fit(HomeShipOrder.Step step,bool animate)
        {
            int next=step switch
            {
                HomeShipOrder.Step.Starboard=>6,
                HomeShipOrder.Step.Helm=>7,
                HomeShipOrder.Step.Complete=>8,
                _=>States
            };
            if(installed==next) return;
            installed=next;
            stroke=animate?0:1;
            if(level>=0) Show(true);
        }

        static int First(KestrelModel.Part part) => part.Path[^3]-'0';
        void Seat(KestrelModel.Part part)
        {
            if(First(part)<=States) return;
            float travel=First(part)==installed?1-Mathf.SmoothStep(0,1,stroke):0;
            part.Transform.localPosition=(installed==8?Vector3.up*.42f:Vector3.back*1.25f)*travel;
        }

        internal static DraySlip Raise(Transform parent,Transform eye)
        {
            var root=new GameObject("Dray on the slip");
            root.transform.SetParent(parent,false);
            var slip=root.AddComponent<DraySlip>();
            slip.eye=eye;
            return slip;
        }

        internal int State
        {
            get => state;
            set
            {
                state=Mathf.Clamp(value,1,States);
                if(level>=0) Show(true);
            }
        }

        // What is drawn now.
        internal IEnumerable<KestrelModel.Part> Standing
        {
            get
            {
                if(level<0) yield break;
                foreach(var part in levels[level].Parts) if(Stands(part)) yield return part;
            }
        }

        bool Stands(KestrelModel.Part part) => First(part)>States ? state==States && installed>=First(part) :
            state>=First(part) && state<=part.Path[^1]-'0';

        void Show(bool on)
        {
            foreach(var part in levels[level].Parts)
            {
                part.Veiled=!on || !Stands(part);
                if(on) Seat(part);
            }
        }

        void LateUpdate()
        {
            int next=HullLevels.Choose(edges,HullLevels.Distance(ShipType.Dray,transform.InverseTransformPoint(eye.position)),level);
            if(stroke<1)
            {
                stroke=Mathf.Min(1,stroke+Time.deltaTime/.55f);
                if(next==level) foreach(var part in levels[level].Parts) Seat(part);
            }
            if(next==level) return;
            // Read on the way up to her, so one that is only seen from afar stays small.
            if(!levels[next]) levels[next]=KestrelModel.Bare(transform,ShipType.Dray,files[next]);
            if(level>=0) Show(false);
            level=next;
            Show(true);
        }
    }
}
