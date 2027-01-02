using UnityEngine;

namespace Heliopause
{
    // Where a ship has a screen its switches are light on the same glass: an outline
    // with its symbol, filled and underlined for on. The glass is part of the hull.
    sealed partial class TouchPlate
    {
        static Material print;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Mesh[] sheets=new Mesh[4];

        static MeshRenderer MountLight(Transform node,int fields)
        {
            if(!print)
            {
                print=new Material(Resources.Load<Shader>("TouchGlass")){ name="Touch glass" };
                if(signs) print.SetTexture("_Signs",signs);
            }
            return Draw(node,sheets[fields-1] ? sheets[fields-1] : sheets[fields-1]=Sheet(fields),print);
        }

        static void DisposeLights()
        {
            foreach(var mesh in sheets) if(mesh) Object.Destroy(mesh);
            System.Array.Clear(sheets,0,sheets.Length);
            if(print) Object.Destroy(print);
            print=null;
        }

        // Texture coordinates as on a plate: millimetres from the middle, and the number of fields.
        static Mesh Sheet(int fields)
        {
            float w=Pitch*fields*500, h=Height*500;
            var at=new[]{ new Vector2(-w,-h),new(-w,h),new(w,h),new(w,-h) };
            var mesh=new Mesh{ name=$"Touch glass {fields}" };
            mesh.SetVertices(System.Array.ConvertAll(at,p=>(Vector3)p*.001f));
            mesh.SetUVs(0,System.Array.ConvertAll(at,p=>new Vector4(p.x,p.y,1,fields)));
            mesh.SetTriangles(new[]{ 0,1,2,0,2,3 },0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
