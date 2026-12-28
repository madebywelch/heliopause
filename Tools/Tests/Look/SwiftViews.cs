using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The Swift that landed on the site, from the cameras of her drawing. Eyes and targets are metres in the
        // drawing's frame, with Y counted from level ground. "swift" takes them all.
        static IEnumerator Van()
        {
            if(Only=="swift-visor")
            {
                var mirror=game.GetComponent<HelmetMirror>();
                if(game.Hull!=ShipType.Swift || !mirror || !mirror.Ready)
                    throw new InvalidOperationException("Swift with helmet reflections required");
                var door=game.Bay.CargoDoor;
                Face(180,5);
                foreach(bool open in new[]{false,true,false})
                {
                    if(door.Open!=open) door.Toggle();
                    yield return Frames(35);
                    int before=mirror.Drawn;
                    yield return Frames(80);
                    int faces=mirror.Drawn-before;
                    Debug.Log($"LOOK Swift cabin door {door.Aperture}, {faces} helmet faces");
                    Expect(door.Aperture==(open?1:0) && (open ? faces>0 : faces==0),
                        "the spare visor draws only while visible at the edge of the cabin doorway");
                }
                yield break;
            }
            bool all=Only=="swift";
            bool Asked(string label) => all || Wanted(label);
            var rig=game.Model.Rig.Works;
            var ship=game.Model.transform;
            string state="parked";
            Vector3 At(float x,float y,float z) => ship.TransformPoint(new(x,y-1,z));
            IEnumerator Look(string label,Vector3 eye,Vector3 target,float fov,Action pose=null)
            {
                if(!Asked(label)) yield break;
                yield return Frames(4);
                game.enabled=false;
                if(state!="") rig.Set(state);
                pose?.Invoke();
                rig.Pose();
                yield return Photograph(label,eye,target,fov,true);
                long corners=0;
                int batches=0;
                foreach(var part in ship.GetComponentsInChildren<MeshRenderer>())
                    if(part.enabled && !part.forceRenderingOff && part.TryGetComponent<MeshFilter>(out var shape) && shape.sharedMesh)
                    {
                        for(int i=0;i<shape.sharedMesh.subMeshCount;i++) corners+=shape.sharedMesh.GetIndexCount(i);
                        batches+=shape.sharedMesh.subMeshCount;
                    }
                Debug.Log($"LOOK cost {label}: {corners/3} triangles in {batches} batches");
                game.enabled=true;
            }
            void Open() => rig["door"]=1;
            Place(new Vector3(-10.5f,0,3),200);
            yield return Frames(90);
            foreach(var skin in ship.GetComponentsInChildren<Renderer>())
                if(skin.enabled && skin.sharedMaterial && skin.sharedMaterial.shader.name.Contains("Error")) { Debug.Log("LOOK swift bad shader on "+skin.name); failed=true; }
            // By day, from all sides.
            yield return Look("swift-day",At(10.1f,1.75f,11.3f),At(.3f,1.7f,-.05f),25,Open);
            yield return Look("swift-day-port",At(-10.1f,1.75f,10.3f),At(-.3f,1.7f,-.05f),25);
            yield return Look("swift-day-stern",At(9.3f,2.35f,-11.6f),At(.15f,1.72f,-.25f),25,Open);
            yield return Look("swift-close",At(4.6f,1.72f,3.9f),At(1.75f,1.5f,1.35f),37,Open);
            yield return Look("swift-leg",At(4.4f,1.0f,5.6f),At(1.4f,.5f,3.5f),36);
            yield return Look("swift-belly",At(4.2f,.35f,3.4f),At(-.2f,.7f,-.4f),60);
            yield return Look("swift-top",At(6.5f,7.5f,7.5f),At(0,1.8f,0),36);
            state="flight";
            yield return Look("swift-flight",At(7.6f,.35f,9.8f),At(.1f,1.55f,.05f),40);
            yield return Look("swift-flight-belly",At(3.4f,.15f,2.2f),At(.1f,.7f,1.6f),70);
            state="parked";
            // Inside.
            yield return Look("swift-porch",At(1.5f,2.56f,-.36f),At(-1.15f,1.88f,.34f),70,Open);
            yield return Look("swift-porch-back",At(-.75f,2.56f,.85f),At(1.5f,1.8f,-.6f),72,Open);
            yield return Look("swift-helm",At(.1f,2.74f,1.24f),At(-.34f,1.55f,3.3f),71.7f);
            yield return Look("swift-pilot",At(-.74f,2.32f,2.16f),At(-.60f,1.77f,3.16f),75);
            yield return Look("swift-suits",At(-.17f,2.29f,-3.22f),At(-1.12f,2.12f,-1.52f),63);
            yield return Look("swift-cabin",At(.1f,2.56f,-1.3f),At(-1.0f,1.7f,-3.3f),72);
            yield return Look("swift-cabin-fore",At(.2f,2.56f,-3.6f),At(-.7f,1.8f,-1.4f),72);
            yield return Look("swift-drill-bay",At(-.62f,2.6f,-3.02f),At(1.05f,1.42f,-3.26f),68);
            yield return Look("swift-washroom",At(.6f,2.56f,-1.24f),At(1.22f,1.72f,-2.1f),73.7f);
            yield return Look("swift-drawers",At(.35f,2.3f,.9f),At(-1.3f,1.5f,-.1f),60,()=>{ rig["drawer 2 3"]=1; rig["drawer 1 2"]=.6f; rig["drawer 3 1"]=.8f; });
            yield return Look("swift-bunk-step",At(.25f,2.5f,-3.6f),At(-1.0f,1.5f,-2.1f),66,()=>{ rig["bunk step"]=1; rig["bunk drawer 1"]=1; });
            yield return Look("swift-roof-window",At(.2f,2.4f,-3.4f),At(-.7f,3.3f,-2.5f),70,()=>rig["roof window"]=1);
            // Where one level hands over to the next, and from far away.
            foreach(float away in new[]{8f,15,30,80,200}) yield return Look($"swift-{away:0}m",At(.67f*away,1.75f+.02f*away,.74f*away),At(0,1.7f,0),Mathf.Clamp(1000/away,4,42),Open);
            foreach(float away in new[]{30f,80,150}) yield return Look($"swift-plain-{away:0}m",At(.67f*away,1.75f+.02f*away,.74f*away),At(0,1.7f,0),60,Open);
            if(Asked("swift-low-sun") || Asked("swift-from-behind") || Asked("swift-low-port"))
            {
                BinarySystem.Reset(DuskEpoch());
                yield return Frames(90);
                yield return Look("swift-low-sun",At(10.1f,1.75f,11.3f),At(.3f,1.7f,-.05f),24.3f,Open);
                yield return Look("swift-from-behind",At(9.3f,2.35f,-11.6f),At(.15f,1.72f,-.25f),24.3f,Open);
                yield return Look("swift-low-port",At(-10.1f,1.75f,10.3f),At(-.3f,1.7f,-.05f),25);
            }
            if(Asked("swift-night") || Asked("swift-night-helm"))
            {
                BinarySystem.Reset(BinarySystem.Time+SolarSystem.Period*.35);
                yield return Frames(90);
                yield return Look("swift-night",At(8.6f,1.7f,9.6f),At(.1f,1.6f,.3f),32,Open);
                yield return Look("swift-night-helm",At(.1f,2.74f,1.24f),At(-.34f,1.55f,3.3f),71.7f);
            }
            if(Asked("swift-rain") || Asked("swift-rain-near"))
            {
                BinarySystem.Reset(0);
                game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
                yield return Frames(300);
                yield return Look("swift-rain",At(8.6f,1.7f,9.6f),At(.1f,1.6f,.3f),32);
                yield return Look("swift-rain-near",At(4.6f,1.72f,3.9f),At(1.75f,1.5f,1.35f),40);
            }
            if(Asked("swift-ice"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                BinarySystem.Reset(0);
                yield return Frames(120);
                var ice=game.damage.GetType().GetField("Ice",Instance);
                object Load(ushort packed) => Activator.CreateInstance(ice.FieldType,Instance,null,new object[]{packed},null);
                ice.SetValue(game.damage,Load(ushort.MaxValue));
                yield return Look("swift-ice",At(7.6f,1.75f,8.6f),At(.3f,1.7f,-.05f),30);
                ice.SetValue(game.damage,Load(0));
            }
            if(Asked("swift-dent"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                BinarySystem.Reset(0);
                yield return Frames(120);
                game.damage.Contact(new Vector3(-1.85f,1.0f,.5f),Vector3.right,9,0);
                game.damage.Contact(new Vector3(-1.8f,.6f,-1.8f),Vector3.right,22,0);
                yield return Frames(60);
                yield return Look("swift-dent",At(-6.5f,1.9f,1.5f),At(-1.6f,1.8f,-.5f),50);
            }
        }
    }
}
