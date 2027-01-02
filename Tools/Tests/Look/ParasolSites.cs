using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal IEnumerable<(double e,double n,float y,Vector3 outward,float score)> ParasolSites()
        {
            foreach(var bed in treeLitter.Values)
            {
                var group=bed.scraps.Where(s=>s.mesh>=FirstParasol).ToArray();
                foreach(var s in group)
                {
                    var d=new Vector3(s.at.x,0,s.at.z);
                    float nearby=group.Count(p=>(p.at-s.at).sqrMagnitude<2.25f);
                    yield return (bed.x+d.x,bed.z+d.z,s.at.y,d.normalized,nearby+s.scale);
                }
            }
        }

        internal Action HideParasols()
        {
            var restore=new List<Action>();
            foreach(var bed in treeLitter.Values)
            {
                var all=bed.scraps;
                if(!all.Any(s=>s.mesh>=FirstParasol)) continue;
                bed.scraps=all.Where(s=>s.mesh<FirstParasol).ToArray();
                restore.Add(()=>bed.scraps=all);
            }
            return ()=>restore.ForEach(action=>action());
        }
    }
}
