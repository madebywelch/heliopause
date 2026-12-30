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
        int state=1,level=-1;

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

        bool Stands(KestrelModel.Part part) => state>=part.Path[^3]-'0' && state<=part.Path[^1]-'0';

        void Show(bool on)
        {
            foreach(var part in levels[level].Parts) part.Veiled=!on || !Stands(part);
        }

        void LateUpdate()
        {
            int next=HullLevels.Choose(edges,HullLevels.Distance(ShipType.Dray,transform.InverseTransformPoint(eye.position)),level);
            if(next==level) return;
            // Read on the way up to her, so one that is only seen from afar stays small.
            if(!levels[next]) levels[next]=KestrelModel.Bare(transform,ShipType.Dray,files[next]);
            if(level>=0) Show(false);
            level=next;
            Show(true);
        }
    }
}
