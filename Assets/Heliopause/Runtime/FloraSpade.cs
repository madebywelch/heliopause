using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        Mesh socket;
        Material sodEarth,roots;
        internal Material Earth => sodEarth ? sodEarth : sodEarth=HullFinish.Create("Damp earth",HullFinish.Kind.Grit,
            HullFinish.Place.Skin,HullFinish.Rgb(0x241915),HullFinish.Rgb(0x60412c),0,1,0);
        internal Material Roots => roots ? roots : roots=HullFinish.Create("Sedge roots",HullFinish.Kind.Grit,
            HullFinish.Place.Skin,HullFinish.Rgb(0x87633e),HullFinish.Rgb(0xc69c61),0,.9f,0);

        // A shallow lip of broken earth around the empty socket. Keep it
        // cosmetic, so lifting turf never edits the terrain under a building.
        void DrawPasture(Vector3 camera,Quaternion inv)
        {
            foreach(var plug in sedges.Values)
            {
                if(plug.seed!=seed) continue;
                if(!sedgeBeds.TryGetValue(plug.Donor,out var other) || sedges[other].carrier>=0)
                    SoilMark(plug.Donor,0);
                if(plug.carrier<0) SoilMark(plug.Bed,plug.carrier==-1?1:.46f);
            }

            void SoilMark((int,int,int) site,float filled)
            {
                SedgePoint(site,out double e,out double n);
                float x=(float)(e-east),z=(float)(n-north);
                float distance=(x-camera.x)*(x-camera.x)+(z-camera.z)*(z-camera.z);
                if(distance>12*12 || Abs(camera.y)>80 || !CachedFloor(e,n,out float y,out var normal)) return;
                var position=new Vector3(x,y-height,z);
                float fade=1-InverseLerp(8,12,(position-camera).magnitude);
                if(fade<=0) return;
                if(!socket)
                {
                    var soil=new MakerCasting();
                    soil.Turn(0,Vector3.zero,new Vector2[]{new(157,-35),new(141,7),new(99,24),new(84,17),new(77,3),new(0,2)},19);
                    Crumbs(soil,111,13);
                    socket=soil.Cast("Turned turf",new[]{Earth},out _);
                }
                var pose=Matrix4x4.TRS(inv*position,inv*Quaternion.FromToRotation(Vector3.up,normal),
                    new Vector3(1,1+filled,1)*fade);
                Graphics.RenderMesh(new RenderParams(Earth){layer=Sightlines.Landscape},socket,0,pose);
            }
        }

        internal static void Crumbs(MakerCasting soil,float radius,float height)
        {
            for(int i=0;i<27;i++)
            {
                float angle=i*2.4f,r=radius+12*Sin(i*17),size=24+10*Cos(i*8);
                soil.Box(0,new Vector3(r*Cos(angle),height,r*Sin(angle)),size,18,size*1.4f,8,5,Quaternion.Euler(i*39,i*76,i*23));
            }
        }

        internal Mesh SedgeMesh(int line) => Build(line,0);
    }

    public sealed partial class HeldTools
    {
        SedgeModel sedge;
        float raiseSedge;

        internal sealed class SedgeModel
        {
            static readonly Quaternion Glove=CellHands.Hand.GloveFor(1);
            internal static readonly Quaternion Hold=Quaternion.Euler(10,-25,8)*Glove;
            readonly Transform sod;
            readonly Mesh clod;
            readonly MeshFilter tuft;
            Mesh blades;
            int sedgeLine=-1;

            internal SedgeModel(Transform mount,FloraField field)
            {
                sod=Child(mount,"Ribbon Sedge with roots");
                var soil=new MakerCasting();
                soil.Turn(0,Vector3.zero,new Vector2[]{new(0,-63),new(36,-59),new(59,-32),new(78,31),new(74,46),new(0,51)},17);
                FloraField.Crumbs(soil,61,42);
                for(int i=0;i<24;i++)
                {
                    float a=i*2.4f;
                    Vector3 Point(float angle,float radius,float y) => new(Cos(angle)*radius,y,Sin(angle)*radius);
                    var start=Point(a,76,40);
                    var bend=Point(a+.24f,69,-5);
                    var tip=Point(a+.13f,46,-55);
                    soil.Rod(1,start,bend,2.6f,.6f);
                    soil.Rod(1,bend,tip,2,.4f);
                    soil.Rod(1,tip,Point(a+.4f,29,-74-16*Sin(i*31)),1.4f,.3f);
                }
                var palette=new[]{field.Earth,field.Roots};
                clod=soil.Cast("Root ball",palette,out _);
                sod.gameObject.AddComponent<MeshFilter>().sharedMesh=clod;
                sod.gameObject.AddComponent<MeshRenderer>().sharedMaterials=palette;
                var plant=Child(sod,"Blades");
                plant.localPosition=Vector3.up*.046f;
                tuft=plant.gameObject.AddComponent<MeshFilter>();
                var surface=plant.gameObject.AddComponent<MeshRenderer>();
                surface.sharedMaterial=field.leaves;
                var block=new MaterialPropertyBlock();
                block.SetVector("_PlantCoverage",new Vector4(1,0,0,0));
                surface.SetPropertyBlock(block);
                sod.localRotation=Quaternion.Inverse(Glove);
                sod.localPosition=sod.localRotation*new Vector3(-.05f,.006f,.024f);
            }

            internal void Show(FloraField field,CrewPlants.Change plug)
            {
                if(sedgeLine!=plug.line)
                {
                    if(blades) Object.Destroy(blades);
                    tuft.sharedMesh=blades=field.SedgeMesh(sedgeLine=plug.line);
                }
                sod.gameObject.SetActive(true);
                tuft.transform.localScale=Vector3.one*Clamp(plug.size,.6f,1.05f)*(.23f+.77f*plug.clipped);
            }

            internal void Hide()
            {
                if(sod && sod.gameObject.activeSelf) sod.gameObject.SetActive(false);
            }

            internal void Dispose()
            {
                if(blades) Object.Destroy(blades);
                if(clod) Object.Destroy(clod);
            }
        }

        bool CarrySedge(bool free,float dt)
        {
            if(!free || !game.Outside || OceanWorld.World!=0 || game.Pack.Held!=Inventory.Tool.None ||
                !game.weather.TryGetComponent<FloraField>(out var field) || !field.InHand(out var plug))
            {
                sedge?.Hide();
                raiseSedge=0;
                return false;
            }
            sedge??=new SedgeModel(mount,field);
            sedge.Show(field,plug);
            raiseSedge=MoveTowards(raiseSedge,1,dt/.36f);
            float up=SmoothStep(0,1,raiseSedge);
            mount.localPosition=new Vector3(.185f,-.19f-.28f*(1-up),.47f)+.024f*game.Feet.Heave;
            mount.localRotation=SedgeModel.Hold;
            mount.localScale=Vector3.one*.9f;
            hand.Pose(1,up,.9f,.35f);
            return true;
        }
    }
}
