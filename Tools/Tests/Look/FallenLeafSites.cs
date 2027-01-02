using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // Copied beside the field by render.sh, whose private rows hold every scrap.
    public sealed partial class FloraField
    {
        internal const string WillowFronds="Willow fronds";

        // Every tree without leaves of its own on the ground sheds willow fronds.
        string LitterTree(Scrap scrap)
        {
            if(scrap.mesh>=FirstParasol || scrap.mesh%FloraGeometry.LitterForms>=FloraGeometry.LimbForm) return null;
            string name=lines[scrap.mesh/FloraGeometry.LitterForms].Tree.Name;
            return name is "Needlekeep" or "Skirtleaf" ? name : WillowFronds;
        }

        // Where leaves of a low crown hang between the eye and the ground.
        internal bool UnderLowCrown(double e,double n,float margin)
        {
            foreach(var bed in treeLitter.Values)
            {
                if(bed.scraps.Length==0 || bed.scraps[0].mesh>=FirstParasol) continue;
                var tree=lines[bed.scraps[0].mesh/FloraGeometry.LitterForms].Tree;
                if(tree.Name is not ("Skirtleaf" or "Bowfall" or "Rushbrush" or "Knifefan" or "Burrowbush")) continue;
                // Shed derives the reach of a bed from the scale of its tree.
                double room=tree.Crown*(bed.reach-1.75f)/3.75f+margin;
                if((bed.x-e)*(bed.x-e)+(bed.z-n)*(bed.z-n)<room*room) return true;
            }
            return false;
        }

        // Handfuls of one kind in the open, those with most of their own around
        // them and nothing of another kind first.
        internal List<(double e,double n,float y,float score)> FallenLeaves(string kind)
        {
            var all=(from bed in treeLitter.Values from scrap in bed.scraps
                     let name=LitterTree(scrap) where name!=null
                     select (e:bed.x+scrap.at.x,n:bed.z+scrap.at.z,scrap.at.y,scrap.scale,name)).ToArray();
            return all.Where(p=>p.name==kind && !UnderLowCrown(p.e,p.n,-.2f)).Select(p=>(p.e,p.n,p.y,score:all.Sum(q=>
            {
                double square=(q.e-p.e)*(q.e-p.e)+(q.n-p.n)*(q.n-p.n);
                return square>1.2 ? 0 : q.name==kind ? q.scale : -3;
            }))).OrderByDescending(p=>p.score).ToList();
        }

        // Every scrap by its place, so a later call tells what a dig took.
        internal Dictionary<(double e,double n),(float y,float scale,int mesh)> ScrapsNear(double e,double n,float reach)
        {
            var found=new Dictionary<(double,double),(float,float,int)>();
            foreach(var bed in treeLitter.Values)
                foreach(var s in bed.scraps)
                    if(Math.Abs(bed.x+s.at.x-e)<reach && Math.Abs(bed.z+s.at.z-n)<reach)
                        found[(bed.x+s.at.x,bed.z+s.at.z)]=(s.at.y,s.scale,s.mesh);
            return found;
        }

        internal string LitterCost()
        {
            var ready=litterBatches.Where(b=>b?.mesh).Select(b=>b.mesh).ToArray();
            return $"{litterBatches.Length} slots, {ready.Length} meshes, at most {ready.Max(m=>m.vertexCount)} vertices and {ready.Max(m=>m.GetIndexCount(0))} indices";
        }
    }
}
