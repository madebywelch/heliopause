using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Heliopause
{
    public sealed class Shipyard
    {
        const string Root = "Assets/Heliopause/";
        const string ScenePath = "Assets/Scenes/Heliopause.unity";
        readonly Dictionary<string,Material> Paint = new();
        Transform ship;

        T Asset<T>(string file) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(Root+file);

        Color Hex(string value) => ColorUtility.TryParseHtmlString("#"+value, out var c) ? c :
            throw new ArgumentException(value);

        Material Surface(string name, string shader)
        {
            string file = Root+"Materials/"+name+".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(file);
            if (mat == null)
            {
                mat = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(mat,file);
            }
            EditorUtility.SetDirty(mat);
            Paint[name] = mat;
            return mat;
        }

        void Paintwork()
        {
            if (!AssetDatabase.IsValidFolder(Root+"Materials"))
                AssetDatabase.CreateFolder("Assets/Heliopause","Materials");
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D",new[]{Root+"Art"}))
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                var type = ti.assetPath.Contains("nor_gl") ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType == type && ti.npotScale==TextureImporterNPOTScale.None) continue;
                ti.textureType=type;
                ti.npotScale=TextureImporterNPOTScale.None;
                ti.SaveAndReimport();
            }
            Paint.Clear();
            void Coat(string name,string color,float metal=0,float polish=.36f,float glow=0,string texture=null)
            {
                var m = Surface(name,"Universal Render Pipeline/Lit");
                var tint = Hex(color);
                m.SetFloat("_Metallic",metal);
                m.SetFloat("_Smoothness",polish);
                m.SetColor("_BaseColor",tint);
                if (glow>0)
                {
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor",tint.linear*glow);
                }
                if (texture == null)
                {
                    // Drop stale grain when a textured panel is repainted as enamel.
                    if(m.GetTexture("_BaseMap") || m.GetTexture("_BumpMap") || m.IsKeywordEnabled("_NORMALMAP"))
                    {
                        m.SetTexture("_BaseMap",null);
                        m.SetTexture("_BumpMap",null);
                        m.DisableKeyword("_NORMALMAP");
                        m.mainTextureScale=Vector2.one;
                    }
                    return;
                }
                m.SetTexture("_BaseMap",Asset<Texture2D>("Art/"+texture+"_diff.jpg"));
                m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_BumpMap",Asset<Texture2D>("Art/"+texture+"_nor_gl.jpg"));
                bool suitFabric=name is "SuitShell" or "SuitFlex";
                m.SetFloat("_BumpScale",suitFabric?.32f:texture=="rough_linen"?.74f:.26f);
                m.mainTextureScale=Vector2.one*(suitFabric?4.5f:texture=="rough_linen"?2:.72f);
            }
            const string metal = "galvanized_sheet_metal";
            // Only exposed metal conducts at the surface. Enamel, fabric
            // and powder coat have dielectric highlights even over steel.
            Coat("HullIvory","F6F5EF",0,.57f);
            Coat("HullBone","E7E6E0",0,.53f);
            Coat("HullOrange","E9773B",0,.48f);
            Coat("HullDark","393F47",0,.47f);
            Coat("HullAlloy","969AA0",1,.53f,0,metal);
            Coat("HullIron","616973",1,.41f,0,metal);
            Coat("HullBlack","16191D",0);
            Coat("HullSteel","A6A9AA",1,.64f);
            Coat("HullTrim","DFD9C8");
            Coat("HullLight","FFBE72",0,.4f,4);
            Coat("Bone","D7CCB8"); Coat("Trim","8E8575",0);
            Coat("DarkSteel","4A4742",1); Coat("Steel","A5A6A7",1,.66f);
            Coat("Black","191C20"); Coat("Rubber","28292B",0,.19f);
            Coat("Navy","667B94",0,.12f,0,"rough_linen");
            Coat("SuitShell","D6D1BC",0,.25f,0,"rough_linen");
            Coat("SuitFlex","414E5A",0,.17f,0,"rough_linen");
            Coat("Wool","FF9645",0,.12f,0,"rough_linen");
            Coat("Wood","FFF2D4",0,.47f,0,"plywood");
            Coat("Leather","795035"); Coat("Coffee","33190C",0,.82f);
            Coat("Orange","D6541F"); Coat("Ivory","E7DAC1",0,.54f);
            Coat("Lamp","FFC47A",0,.4f,4); Coat("Phosphor","A5F5AE",0,.4f,1.2f);
            Coat("Status","FFB550",0,.4f,1.6f);
            Surface("HullGlass","Heliopause/Pressure glass");
            Surface("Rain","Heliopause/Rain");
            Surface("Horizon","Heliopause/Horizon");
        }

        Transform At(string name,Transform parent,Vector3 p=default)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition = p;
            return t;
        }

        Transform Model(string name, Transform parent)
        {
            var model = Asset<GameObject>("Models/"+name+".fbx");
            var t = ((GameObject)PrefabUtility.InstantiatePrefab(model,parent)).transform;
            t.localRotation=Quaternion.Euler(0,180,0);
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterials = r.sharedMaterials.Select(m=>Paint[m.name]).ToArray();
                if (r.name.StartsWith("Window") && r.name!="WindowDesk")
                    r.shadowCastingMode=ShadowCastingMode.Off;
            }
            return t;
        }

        BoxCollider Block(string name,Vector3 position,Vector3 size)
        {
            var c=At(name,ship,position).gameObject.AddComponent<BoxCollider>();
            c.size=size;
            return c;
        }

        void Collision(Expedition game)
        {
            // Match the rubber walking surfaces on the deck and its raised centre strip.
            Block("Pressure deck",new(0,-.194f,-.3f),new(3.53f,.412f,8.6f));
            Block("Aisle tread",new(0,.018f,-.30f),new(1.006f,.012f,8.394f));
            // Central access through the old locker wall. The drive bay is
            // inside the pressure vessel and shares the tread height.
            Block("Engineering deck",new(0,-.1845f,-5.29f),new(1.90f,.424f,1.38f));
            Block("Engineering overhead",new(0,2.18f,-5.29f),new(1.90f,.36f,1.38f));
            Block("Engineering lintel",new(0,2.19f,-4.40f),new(.93f,.32f,.40f));
            foreach(float side in new[]{-1f,1f})
            {
                Block("Aft partition",new(side*1.2075f,.68f,-4.40f),new(1.485f,3.15f,.40f));
                Block("Service grate",new(side*.744f,.0305f,-5.29f),new(.382f,.006f,1.37f));
                Block("Machinery",new(side*1.45f,.68f,-5.29f),new(1,3.15f,1.38f));
            }
            Block("Stern",new(0,.68f,-6.74f),new(3.9f,3.15f,1.52f));
            Block("Drive cabinet",new(0,1,-5.90f),new(1.22f,2,.16f));
            Block("Drive isolator",Engineering.Pivot,new(.176f,.066f,.12f)).center=new(0,0,.11f);
            Block("Bow",new(0,.68f,4.775f),new(3.75f,3.15f,2.65f));
            Block("Console",new(0,.55f,3.225f),new(3.75f,1.1f,.45f));
            Block("Radome",new(0,.68f,6.52f),new(2.74f,2.57f,.85f));
            Block("Port",new(-1.8f,1,-.35f),new(.38f,3,8.4f));
            Block("Starboard",new(1.81f,1,.57f),new(.37f,3,6.66f));
            Block("Aft jamb",new(1.81f,1,-4.18f),new(.37f,3,.60f));
            game.seal = Block("Hatch interlock",new(1.83f,1,-3.32f),new(.24f,2.1f,1.12f));
            Block("Threshold",new(1.9f,-.08f,-3.32f),new(.72f,.16f,1.14f));
            foreach(float side in new[]{-1f,1f})
                Block("Ramp housing",new(2.146f,.686f,-3.32f+side*.658f),new(.306f,1.59f,.09f));
            Block("Cabin overhead",new(0,2.38f,-.35f),new(3.53f,.24f,8.4f));
            Block("Hatch lintel",new(1.84f,2.18f,-3.32f),new(.72f,.30f,1.14f));
            foreach (float side in new[]{-1f,1f})
            {
                Block("Instruments",new(1.465f*side,.55f,2.23f),new(.29f,1.1f,1.06f));
                Block("Console return",new(1.21f*side,.55f,2.90f),new(.82f,1.1f,.20f));
            }
            foreach(var b in HullSweep.Fairings) Block("Hull fairing",b.center,b.size);
            foreach(var foot in LandingGear.Feet) Block("Landing leg",foot+Vector3.up*.34f,new(.51f,.69f,.51f));
            Block("Washroom deck",new(-1.116f,.047f,-3.368f),new(.919f,.094f,2.12f));
            Block("Wet room partition",new(-.61f,1.1f,-2.61f),new(.12f,2.2f,.58f));
            Block("Shower jamb",new(-.61f,1.1f,-4.19f),new(.12f,2.2f,.32f));
            Block("Shower wall",new(-1.13f,1.10f,-2.284f),new(1.04f,2.2f,.082f));
            Block("Toilet",new(-1.28f,.27f,-3.907f),new(.50f,.54f,.47f));
            Block("Riser",new(-1.555f,1.04f,-2.71f),new(.14f,2,.33f));
            Block("Galley",new(-1.25f,.46f,-.586f),new(.86f,.93f,3.228f));
            Block("Berth",new(1.17f,.32f,-.082f),new(.96f,.64f,2.17f));
            Block("Berth pillow",new(1.159f,.690f,.708f),new(.66f,.140f,.435f));
            Block("Berth overhead",new(1.405f,2.06f,.426f),new(.425f,.385f,1.20f));
            Block("Reading shade",new(1.311f,1.668f,.218f),new(.24f,.17f,.24f));
            Block("Chart desk",new(1.20f,.39f,-1.71f),new(.84f,.78f,.87f));
            Block("Folding seat",new(.67f,.24f,-1.70f),new(.4f,.48f,.48f));
            Block("Helm",new(0,.73f,2.22f),new(.78f,1.46f,.83f));
        }

        Light Lamp(Transform root,string name,Vector3 p,float range,float intensity,string hex)
        {
            var l=At(name,root,p).gameObject.AddComponent<Light>();
            l.type=LightType.Point;
            l.range=range;
            l.color=Hex(hex);
            l.intensity=intensity;
            return l;
        }

        void Lighting(Weather w)
        {
            RenderSettings.skybox = Paint["Horizon"];
            RenderSettings.fog=true;
            RenderSettings.fogMode=FogMode.ExponentialSquared;
            RenderSettings.fogDensity=.018f;
            RenderSettings.fogColor=Hex("52657B");
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=Hex("63718B");
            RenderSettings.ambientEquatorColor=Hex("3E4353");
            RenderSettings.ambientGroundColor=Hex("1B1B23");
            RenderSettings.reflectionIntensity=.58f;
            var key = Lamp(null,"Cold front",Vector3.up*8,1,1.1f,"BCD4EF");
            key.type = LightType.Directional;
            key.transform.rotation=Quaternion.Euler(33,-113,0);
            key.shadows=LightShadows.Soft;
            key.shadowBias=.12f;
            key.shadowNormalBias=.3f;
            RenderSettings.sun=w.daylight=key;
            var lights = At("Cabin lighting",ship);
            foreach (float z in new[]{-3.3f,-1.2f,.86f,2.94f})
                Lamp(lights,"Overhead",new(0,2.13f,z),3.3f,z< -3 ? 2.45f : 1.12f,"FFCD9F");
            foreach (float z in new[]{-1.54f,.25f,.74f})
                Lamp(lights,"Work light",new(-1.28f,1.56f,z),1.27f,.56f,"FFB052");
            Lamp(lights,"Wet room",new(-1.08f,2.13f,-3.34f),2.34f,.62f,"FFD299");
            Lamp(lights,"Overhead",new(0,1.91f,-5.29f),1.84f,1.18f,"FFE2B2");
            w.cabin=lights.GetComponentsInChildren<Light>();
            foreach (var light in w.cabin)
            {
                if (light.name=="Overhead") continue;
                light.type=LightType.Spot;
                light.transform.rotation=Quaternion.Euler(90,0,0);
                light.spotAngle=139;
                light.innerSpotAngle=88;
                light.shadows=LightShadows.Soft;
                light.shadowBias=.12f;
                light.shadowNormalBias=.16f;
                light.intensity*=1.85f;
            }
            w.readingLight=Lamp(ship,"Reading lamp",new(1.311f,1.508f,.218f),1.56f,.86f,"FF9739");
            var porch=Lamp(ship,"Porch",new(2.39f,2.09f,-3.32f),6.6f,12f,"FFB158");
            porch.type=LightType.Spot;
            porch.transform.rotation=Quaternion.Euler(76,90,0);
            porch.spotAngle=125;
            porch.innerSpotAngle=73;
            porch.shadows=LightShadows.Soft;
            Lamp(ship,"Chart light",new(1.30f,2.00f,-1.70f),1.83f,.54f,"FFD095");
            // The forward lamps overlap beyond the bow. The two ventral
            // floods cover the gear footprint and approach from the sides.
            void Spot(string name,Vector3 lens,Vector3 aim,float reach,float power,float cone)
            {
                var beam=Lamp(ship,name,lens,reach,power,"FFF2D9");
                beam.type=LightType.Spot;
                beam.spotAngle=cone;
                beam.innerSpotAngle=cone*.48f;
                beam.transform.rotation=Quaternion.LookRotation(aim);
            }
            foreach (int side in new[]{-1,1})
            {
                Spot("Landing light",new(1.238f*side,.714f,6.567f),new(.23f*side,-.21f,1),76,285,72);
                Spot("Ground flood",new(2.80f*side,-.259f,-5.19f),new(.407f*side,-.914f,0),39,32,118);
            }
            Lamp(ship,"Instrument glow",new(0,1.38f,3.09f),1.5f,.36f,"8BCDDD");
            foreach (float z in new[]{-1.75f,.5f,2.18f})
                Lamp(ship,"Floor wash",new(-.54f,.25f,z),1.36f,.09f,"FFCA8A");
            Lamp(ship,"Step lights",new(2.38f,.08f,-3.32f),3.3f,1.16f,"FFAE50");
        }

        void Grade()
        {
            const string path = Root+"Materials/Film.asset";
            var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile=ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile,path);
            }
            T Effect<T>() where T:VolumeComponent
            {
                if (!profile.TryGet<T>(out var fx))
                {
                    fx=profile.Add<T>();
                    AssetDatabase.AddObjectToAsset(fx,profile);
                }
                EditorUtility.SetDirty(fx);
                return fx;
            }
            Effect<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var grade=Effect<ColorAdjustments>();
            grade.postExposure.Override(.13f);
            grade.contrast.Override(4);
            grade.saturation.Override(-4);
            var bloom=Effect<Bloom>();
            bloom.threshold.Override(1.3f);
            bloom.intensity.Override(.23f);
            bloom.scatter.Override(.68f);
            // The sun disc is far brighter than any lit panel. Cap the glare
            // it can spread so a single pixel of it cannot flood the frame.
            bloom.clamp.Override(1000);
            bloom.highQualityFiltering.Override(true);
            var mirror=Effect<ScreenSpaceReflectionVolumeSettings>();
            mirror.clampReflectedColor.Override(true);
            mirror.maxColorValue.Override(8);
            mirror.resolution.Override(ScreenSpaceReflectionVolumeSettings.Resolution.Half);
            mirror.upscalingMethod.Override(ScreenSpaceReflectionVolumeSettings.UpscalingMethod.Bilateral);
            mirror.marchingMethod.Override(ScreenSpaceReflectionVolumeSettings.MarchingMethod.Hierarchical);
            mirror.minimumSmoothness.Override(.35f);
            mirror.smoothnessFadeStart.Override(.55f);
            mirror.maxRayLength.Override(20);
            mirror.temporalFiltering.Override(false);
            Effect<Vignette>().intensity.Override(.19f);
            var blur=Effect<MotionBlur>();
            blur.mode.Override(MotionBlurMode.CameraOnly);
            blur.quality.Override(MotionBlurQuality.Low);
            blur.clamp.Override(.012f);
            blur.intensity.Override(.14f);
            var volume=At("Exposure",null).gameObject.AddComponent<Volume>();
            volume.isGlobal=true;
            volume.sharedProfile=profile;
            EditorUtility.SetDirty(profile);
        }

        void Sound(Weather w)
        {
            AudioSource Track(string name, bool loop=true)
            {
                var a = w.gameObject.AddComponent<AudioSource>();
                a.clip=Asset<AudioClip>("Audio/"+name+".wav");
                a.loop=a.playOnAwake=loop;
                a.volume=loop?0:.73f;
                return a;
            }
            w.rain=Track("Cabin");
            w.outside=Track("Storm");
            w.fans=Track("Coast");
            w.latch=Track("Hatch",false);
        }

        void Rain(Weather w)
        {
            var rain=At("Squall",null,new(0,10,1)).gameObject.AddComponent<ParticleSystem>();
            rain.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=rain.main;
            main.loop=true;
            main.prewarm=true;
            main.startSize=new ParticleSystem.MinMaxCurve(.012f,.025f);
            main.startLifetime=.94f;
            main.startSpeed=0;
            main.maxParticles=38000;
            var shape=rain.shape;
            shape.shapeType=ParticleSystemShapeType.Box;
            shape.scale=new(56,1,56);
            var velocity=rain.velocityOverLifetime;
            velocity.enabled=true;
            velocity.x=-4; velocity.y=-15; velocity.z=3.36f;
            var emission=rain.emission;
            emission.rateOverTime=35000;
            var r=rain.GetComponent<ParticleSystemRenderer>();
            r.renderMode=ParticleSystemRenderMode.Stretch;
            r.velocityScale=.032f;
            r.lengthScale=1;
            r.sharedMaterial=Paint["Rain"];
            w.shower=rain;
        }

        void WindVane(Expedition e)
        {
            var pole=At("Weather station",e.weather.landscape);
            var station=pole.gameObject.AddComponent<WeatherStation>();
            station.weather=e.weather;
            station.Place();
            var model=Model("Station",pole);
            station.vane=model.Find("Wind vane");
            var cartridge=model.Find("Cartridge");
            cartridge.position=pole.TransformPoint(0,1.31f,-.129f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cartridge);
            cartridge.gameObject.AddComponent<MeshCollider>();
            model.Find("Weather recorder").gameObject.AddComponent<MeshCollider>();
            Lamp(pole,"Mast light",new(0,1.361f,-.234f),3,.5f,"89FFC6");
        }

        [MenuItem("Heliopause/Rebuild landing scene")]
        public static void Assemble() => new Shipyard().Generate();

        void Generate()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var hullImporter=(ModelImporter)AssetImporter.GetAtPath(Root+"Models/Hull.fbx");
            if (!hullImporter.isReadable)
            {
                hullImporter.isReadable=true;
                hullImporter.SaveAndReimport();
            }
            Paintwork();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            ship=At("Survey vessel",null);
            var hull=Model("Hull",ship);
            var cabin=Model("Cabin",ship);
            var player=At("Surveyor",null,new(.13f,.035f,-3.49f));
            // Near the shoulder the controller can be the first hit along a use ray.
            player.gameObject.layer=LayerMask.NameToLayer("Ignore Raycast");
            var cc=player.gameObject.AddComponent<CharacterController>();
            cc.center=Vector3.up*.89f;
            cc.radius=.285f;
            cc.height=1.76f;
            cc.skinWidth=.022f;
            cc.stepOffset=.25f;
            cc.minMoveDistance=0;
            var e=player.gameObject.AddComponent<Expedition>();
            var w=e.weather=ship.gameObject.AddComponent<Weather>();
            if (Asset<GameObject>("Models/Suit.fbx")) {
                e.suit=Model("Suit",player);
                e.suit.localPosition=Vector3.back*.117f;
            }
            e.pilot=Model("Pilot",ship);
            e.pilot.gameObject.SetActive(false);
            e.eyes=At("First person",player,new(0,1.62f,.11f)).gameObject.AddComponent<Camera>();
            e.eyes.transform.localRotation=Quaternion.Euler(5,0,0);
            e.eyes.tag="MainCamera";
            e.eyes.nearClipPlane=.035f;
            e.eyes.farClipPlane=7300;
            e.eyes.fieldOfView=64;
            var data=e.eyes.GetUniversalAdditionalCameraData();
            data.renderPostProcessing=true;
            data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.requiresColorTexture=true;
            e.eyes.gameObject.AddComponent<AudioListener>();
            player.gameObject.AddComponent<Instruments>();
            e.hatch=hull.Find("Hatch");
            w.readingBulb=cabin.Find("ReadingBulb").GetComponent<Renderer>();
            w.landscape=At("Landing site",null);
            ShoreBuilder.Build(w.landscape);
            hull.gameObject.AddComponent<LandingGear>().Initialize(w.landscape);
            Lighting(w);
            Grade();
            Sound(w);
            Rain(w);
            WindVane(e);
            var flora=ship.gameObject.AddComponent<FloraField>();
            flora.game=e;
            flora.leaves=Surface("Flora","Heliopause/Flora");
            flora.leaves.enableInstancing=true;
            e.damage=ship.gameObject.AddComponent<HullDamage>();
            e.damage.skin=hull.gameObject.AddComponent<DentableHull>();
            var passage=ship.gameObject.AddComponent<WarpField>();
            passage.game=e;
            passage.shader=Asset<Shader>("Shaders/WarpField.shader");
            var heat=ship.gameObject.AddComponent<EntryHeat>();
            heat.game=e;
            heat.plasma=Asset<Shader>("Shaders/EntrySheath.shader");
            heat.finish=Asset<Shader>("Shaders/ThermalFinish.shader");
            e.foley=player.gameObject.AddComponent<AudioSource>();
            e.damage.impact=ship.gameObject.AddComponent<AudioSource>();
            var leak=e.damage.vent=At("Pressure leak",ship).gameObject.AddComponent<AudioSource>();
            leak.clip=Asset<AudioClip>("Audio/Leak.wav");
            leak.loop=true;
            leak.playOnAwake=false;
            leak.spatialBlend=.85f;
            leak.minDistance=3;
            leak.maxDistance=15;
            leak.dopplerLevel=0;
            e.damage.impact.clip=Asset<AudioClip>("Audio/Impact.wav");
            e.damage.impact.playOnAwake=false;
            var drive=At("Propulsion audio",ship).gameObject;
            e.engines=drive.AddComponent<AudioSource>();
            drive.AddComponent<AudioLowPassFilter>().cutoffFrequency=12500;
            e.engines.clip=Asset<AudioClip>("Audio/Turbine.wav");
            e.engines.playOnAwake=false;
            e.engines.loop=true;
            e.engines.volume=0;
            e.switches=player.gameObject.AddComponent<AudioSource>();
            e.switches.playOnAwake=false;
            AudioClip Clip(string name) => Asset<AudioClip>("Audio/"+name+".wav");
            var sounds=e.sounds=player.gameObject.AddComponent<VesselAudio>();
            sounds.chair=Clip("Chair");
            sounds.bunk=Clip("Bunk");
            sounds.panelOn=Clip("Panel") ?? Clip("Relay");
            sounds.panelOff=Clip("Release");
            sounds.relayOn=Clip("Relay");
            sounds.ignition=Clip("Ignition");
            sounds.lift=Clip("Lift");
            sounds.shower=Clip("Shower");
            sounds.hatchOpen=Clip("HatchOpen") ?? w.latch.clip;
            sounds.hatchClose=Clip("HatchClose") ?? w.latch.clip;
            sounds.warpStart=Clip("WarpStart");
            sounds.warpLoop=Clip("WarpLoop");
            sounds.warpEnd=Clip("WarpEnd");
            sounds.score=new[] {Clip("Solitude"),Clip("Periapsis")};
            e.envelope=Asset<AudioClip>("Audio/Envelope.wav");
            e.splash=Asset<AudioClip>("Audio/Splash.wav");
            e.damage.buckle=Asset<AudioClip>("Audio/Buckle.wav");
            e.boot=Asset<AudioClip>("Audio/Deck.wav");
            e.gravel=Asset<AudioClip>("Audio/Shingle.wav");
            e.starter=drive.AddComponent<AudioSource>();
            e.starter.playOnAwake=false;
            e.starter.volume=0;
            e.starter.clip=Asset<AudioClip>("Audio/Drive.wav");
            w.sea=ShoreBuilder.BuildOcean(null);
            w.sea.gameObject.SetActive(false);
            w.exhaust=ship.gameObject.AddComponent<EngineWash>();
            w.exhaust.Initialize(hull,w.shower);
            e.systems=ship.gameObject.AddComponent<CabinSystems>();
            e.systems.Initialize(e,Paint["Steel"]);
            e.avionics=cabin.gameObject.AddComponent<Avionics>();
            e.avionics.Initialize(e,Surface("Instrument","Heliopause/Instrument"));
            e.joinery=cabin.gameObject.AddComponent<Joinery>();
            e.joinery.Initialize(e);
            Collision(e);
            e.steps=hull.gameObject.AddComponent<BoardingSteps>();
            e.steps.Initialize(e);
            CabinProbes.Restore(e);
            EditorSceneManager.SaveScene(scene,ScenePath);
            AssetDatabase.SaveAssets();
            if (SceneView.lastActiveSceneView)
                SceneView.lastActiveSceneView.LookAtDirect(new(0,1,0),Quaternion.Euler(13,-85,0),12);
        }
    }
}
