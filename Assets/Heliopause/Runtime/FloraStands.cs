using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        const int StandWidth=41, CardRange=1120, MaskSide=128;
        sealed class StandCards
        {
            public int x=int.MinValue,z;
            public float born,low,high;
            public readonly List<(Vector3 root,float scale,int kind)> roots=new();
        }

        readonly Dictionary<int,StandCards> stands=new();
        readonly Patch surveyPatch=new();
        readonly Vector4[] profiles=new Vector4[32];
        Texture2D kindMap;
        byte[] kinds;
        int treeSpan;
        Batch cards;
        Material cardMaterial;
        Texture2DArray masks;
        RenderParams cardParams;

        int TreeSlot(int cell) => (cell%treeSpan+treeSpan)%treeSpan;
        static int StandSlot(int x,int z) =>
            (x%StandWidth+StandWidth)%StandWidth+StandWidth*((z%StandWidth+StandWidth)%StandWidth);

        void CacheStand(Patch patch)
        {
            int slot=StandSlot(patch.x,patch.z);
            if(!stands.TryGetValue(slot,out var stand)) stands[slot]=stand=new StandCards();
            bool fresh=stand.x!=patch.x || stand.z!=patch.z;
            stand.x=patch.x;
            stand.z=patch.z;
            if(fresh) stand.born=patch.born;
            stand.low=patch.low;
            stand.high=patch.high;
            stand.roots.Clear();
            foreach(ref readonly var tree in patch.plants[..patch.count])
                if(tree.CrownScale>=.025f && !Fallen(patch,layers[0],tree.site))
                    stand.roots.Add((tree.root,tree.CrownScale,lines[tree.line].TreeKind));
        }

        void ForgetStand(int x,int z)
        {
            if(!stands.TryGetValue(StandSlot(x,z),out var stand) || stand.x!=x || stand.z!=z) return;
            stand.x=int.MinValue;
            int n=layers[0].rows;
            int start=TreeSlot(z*n)*treeSpan+TreeSlot(x*n);
            for(int row=0;row<n;row++)
            {
                Array.Clear(crowns,start+row*treeSpan,n);
                Array.Clear(kinds,start+row*treeSpan,n);
            }
            changed=true;
        }

        void DisturbStands(double x,double z,float radius)
        {
            if(world!=0) return;
            double margin=radius+TreeSide*.5+MaxCrownReach;
            foreach(var s in stands.Values)
            {
                if(s.x==int.MinValue || Math.Abs((s.x+.5)*TreeSide-x)>margin ||
                    Math.Abs((s.z+.5)*TreeSide-z)>margin) continue;
                var live=layers[0].At(s.x,s.z);
                if(live.x!=s.x || live.z!=s.z || float.IsPositiveInfinity(radius)) ForgetStand(s.x,s.z);
            }
        }

        // Grow into one spare bed. Retain only standing crowns, never contacts,
        // nursery requests or wind maps for the outer kilometre.
        void SurveyStand(int x,int z)
        {
            var layer=layers[0];
            surveyPatch.layer=layer;
            surveyPatch.first=layer.patches.Length*layer.rows*layer.rows;
            Grow(surveyPatch,x,z,0,layer);
            surveyPatch.born=Time.unscaledTime;
            Record(surveyPatch,true);
        }

        void DrawStands(double targetX,double targetZ,Vector3 camera,Quaternion inverse)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            if(!cardMaterial) MakeCards();
            int cx=(int)Math.Floor(targetX/TreeSide),cz=(int)Math.Floor(targetZ/TreeSide);
            float now=Time.unscaledTime;
            float best=float.PositiveInfinity,second=best;
            (int x,int z) next=default,other=default;
            var ahead=new Vector3(view.cone.x,0,view.cone.z).normalized;
            const int radius=StandWidth/2;
            for(int j=cz-radius;j<=cz+radius;j++)
            for(int i=cx-radius;i<=cx+radius;i++)
            {
                stands.TryGetValue(StandSlot(i,j),out var s);
                if(s!=null && s.x!=int.MinValue && (s.x!=i || s.z!=j)) ForgetStand(s.x,s.z);
                var offset=new Vector3((float)(i*(double)TreeSide-east),-height,(float)(j*(double)TreeSide-north));
                var centre=offset+new Vector3(32,0,32)-camera;
                float square=centre.x*centre.x+centre.z*centre.z;
                if(square>1240*1240) continue;
                if(s==null || s.x!=i || s.z!=j)
                {
                    // Prioritise the flight direction without starving the rear.
                    float score=square-800*Vector3.Dot(centre,ahead);
                    if(score<best) { second=best; other=next; best=score; next=(i,j); }
                    else if(score<second) { second=score; other=(i,j); }
                    continue;
                }
                if(s.roots.Count==0) continue;
                centre.y+=(s.low+s.high)*.5f;
                float pad=70+(s.high-s.low)*.5f;
                if(view.cone!=Vector3.zero && !view.Visible(centre,centre.sqrMagnitude,pad*(1+view.cone.magnitude),0)) continue;
                float arrival=Blend(0,.6f,now-s.born);
                foreach(var (root,scale,kind) in s.roots)
                {
                    var p=offset+root;
                    var delta=p-camera;
                    float distance=delta.sqrMagnitude;
                    if(view.cone!=Vector3.zero && !view.Visible(delta,distance,35,0)) continue;
                    delta.y*=VerticalTreeScale;
                    float range=delta.magnitude;
                    float fade=Blend(240,320,range)*(1-Blend(1060,CardRange+62,range))*arrival;
                    if(fade<=.001f) continue;
                    cards.Add(Matrix4x4.TRS(inverse*p,inverse,Vector3.one*scale),fade,
                        new Vector2(kind,0),default,cardParams);
                }
            }
            cards.Flush(cardParams);
            if(float.IsFinite(best)) SurveyStand(next.x,next.z);
            if(float.IsFinite(second)) SurveyStand(other.x,other.z);
        }

        void ClearCards()
        {
            cards?.ClearMesh();
            if(cardMaterial) Destroy(cardMaterial);
            if(masks) Destroy(masks);
            cardMaterial=null;
        }

        void MakeCards()
        {
            int count=FloraGeometry.Trees.Length;
            var sizes=new Vector4[32];
            masks=new Texture2DArray(MaskSide,MaskSide,count,TextureFormat.R8,true,true)
                {wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            for(int k=0;k<count;k++)
            {
                var row=FloraGeometry.Trees[k];
                var mesh=FloraGeometry.Build(lines[k==0?0:BaseLines+(k-1)*FloraLineage.Populations],0);
                var size=ProjectCrown(mesh,k);
                sizes[k]=new Vector4(size.x,size.y,0,0);
                profiles[k]=new Vector4(row.Crown,k==0?5.6f:size.y*.74f,row.Shade,row.Trunk);
                Destroy(mesh);
            }
            masks.Apply(true,true);
            cardMaterial=new Material(Resources.Load<Shader>("FloraStands")) {enableInstancing=true};
            cardMaterial.SetTexture("_Crowns",masks);
            cardMaterial.SetVectorArray("_CrownSizes",sizes);
            cardParams=farParams;
            cardParams.material=cardMaterial;
            cards=new Batch(0,grazers);
            cards.mesh=new Mesh {
                name="Distant trees",
                vertices=new[]{Vector3.zero,Vector3.right,Vector3.one,Vector3.up},
                triangles=new[]{0,1,2,0,2,3},
                bounds=new Bounds(Vector3.up*8,Vector3.one*48)
            };
        }
        // Project actual triangles into one mask per kind. Keep empty texels
        // around every edge so clamped mip sampling doesn't grow a border.
        Vector2 ProjectCrown(Mesh mesh,int kind)
        {
            const int n=MaskSide;
            var pixels=new byte[n*n];
            var p=mesh.vertices;
            var faces=mesh.triangles;
            float width=0,height=0;
            foreach(var vertex in p)
            {
                width=Mathf.Max(width,2*Mathf.Abs(vertex.x));
                height=Mathf.Max(height,vertex.y);
            }
            var span=new Vector2(width,height)*1.05f;
            for(int i=0;i<p.Length;i++)
                p[i]=new Vector3(n*(.5f+p[i].x/span.x),n*(.015f+p[i].y/span.y));
            static float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;
            for(int i=0;i<faces.Length;i+=3)
            {
                Vector2 a=p[faces[i]],b=p[faces[i+1]],c=p[faces[i+2]];
                float area=Cross(b-a,c-a);
                if(Mathf.Abs(area)<1e-6f) continue;
                var lo=Vector2.Min(a,Vector2.Min(b,c));
                var hi=Vector2.Max(a,Vector2.Max(b,c));
                for(int y=Mathf.Max(0,(int)lo.y);y<=hi.y && y<n;y++)
                for(int x=Mathf.Max(0,(int)lo.x);x<=hi.x && x<n;x++)
                {
                    var r=new Vector2(x+.5f,y+.5f)-a;
                    float u=Cross(r,c-a)/area,v=Cross(b-a,r)/area;
                    if(u>=0 && v>=0 && u+v<=1) pixels[y*n+x]=255;
                }
            }
            masks.SetPixelData(pixels,0,kind);
            return span;
        }
    }
}
