using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Swaps the meshes of one vehicle as a pixel comes to cover more of it.
    // Every part chooses alone, by its own nearest surface, so a driver sees
    // full screws on the dash and the far tail lamps cost next to nothing.
    [DefaultExecutionOrder(-50)] // With ShipDetail, after the view has moved.
    internal sealed class VehicleDetail : MonoBehaviour
    {
        sealed class Entry
        {
            internal Renderer[] Skins; // One for each level, or the same one throughout.
            internal MeshFilter Filter;
            internal Mesh[] Shapes;
            internal Material[][] Coats;
            internal int Level=-1;
            internal Renderer Skin => Skins[Mathf.Max(0,Level)];
        }

        // A coarser mesh may stray by nine tenths of a pixel. Going down to one
        // waits a little longer than coming back, so nothing flickers between.
        const float Pixel=.9f, Linger=1.12f;
        readonly List<Entry> parts=new();
        internal float[] Slack;

        internal void Add(MeshRenderer skin,Mesh[] shapes,Material[][] coats=null)
        {
            var skins=new Renderer[shapes.Length];
            System.Array.Fill(skins,skin);
            Show(Enter(new Entry{Skins=skins,Filter=skin.GetComponent<MeshFilter>(),Shapes=shapes,Coats=coats}),0);
        }

        // A skinned renderer goes blank for a frame when its mesh is swapped, so
        // each level has a renderer of its own on the same bones.
        internal void Add(SkinnedMeshRenderer first,Mesh[] shapes,Material[][] coats)
        {
            var skins=new Renderer[shapes.Length];
            skins[0]=first;
            for(int i=1;i<skins.Length;i++)
            {
                var skin=new GameObject(first.name+" "+i).AddComponent<SkinnedMeshRenderer>();
                skin.transform.SetParent(first.transform,false);
                (skin.bones,skin.rootBone,skin.quality)=(first.bones,first.rootBone,first.quality);
                skins[i]=skin;
            }
            for(int i=0;i<skins.Length;i++)
            {
                var skin=(SkinnedMeshRenderer)skins[i];
                (skin.sharedMesh,skin.sharedMaterials,skin.localBounds,skin.enabled)=(shapes[i],coats[i],first.localBounds,false);
            }
            Show(Enter(new Entry{Skins=skins,Shapes=shapes}),0);
        }

        Entry Enter(Entry entry)
        {
            parts.Add(entry);
            return entry;
        }

        void LateUpdate()
        {
            var eyes=Camera.main;
            if(!eyes) return;
            Refresh(eyes.transform.position,2000*Mathf.Tan(.5f*Mathf.Deg2Rad*eyes.fieldOfView)/Mathf.Max(1,eyes.pixelHeight));
        }

        // Millimetres that a pixel covers at one metre.
        internal void Refresh(Vector3 eye,float grain)
        {
            foreach(var part in parts)
            {
                float seen=Pixel*grain*Mathf.Sqrt(part.Skin.bounds.SqrDistance(eye));
                int level=0;
                while(level<Slack.Length-1 && Slack[level+1]*(level<part.Level?1:Linger)<=seen) level++;
                if(level!=part.Level) Show(part,level);
            }
        }

        static void Show(Entry part,int level)
        {
            part.Skin.enabled=false;
            part.Level=level;
            var shape=part.Shapes[level];
            part.Skin.enabled=shape;
            if(!shape || !part.Filter) return;
            part.Filter.sharedMesh=shape;
            if(part.Coats!=null) part.Skin.sharedMaterials=part.Coats[level];
        }

        // Drawn now, for the checks.
        internal (int triangles,int batches) Cost()
        {
            int batches=0;
            long corners=0;
            foreach(var part in parts)
            {
                var shape=part.Shapes[part.Level];
                if(!shape || !part.Skin.gameObject.activeInHierarchy) continue;
                batches+=shape.subMeshCount;
                for(int i=0;i<shape.subMeshCount;i++) corners+=shape.GetIndexCount(i);
            }
            return ((int)(corners/3),batches);
        }
    }
}
