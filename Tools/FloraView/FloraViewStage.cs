using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal enum FaunaPose
    {
        Graze, Watch, Stand, Flee, Walk, Reverse, StepLeft, StepRight,
        TurnLeft, TurnRight, LieDown, Rise
    }

    // The viewer supplies a goal in body space instead of steering toward a
    // herd or forage patch. Keep translation centred on the plinth, but let
    // the field controller accelerate, turn and plant each foot normally.
    internal struct FaunaPreview
    {
        public FaunaContact Subject;
        public FaunaPose Motion { get; private set; }
        Herd.Member state;
        float heading;
        bool prepareRise;

        public void Show(int world,int stage=2)
        {
            heading=0;
            Subject=new FaunaContact {
                Id=(uint)(world+1), Species=world, Scale=1,
                Normal=Vector3.up, Forward=Vector3.forward, Direction=Vector2.up
            };
            Subject.Herd=Subject.Id;
            // Some seats of a herd stand empty at any date. Take the first that does not.
            while(!FaunaPopulation.Profile(ref Subject,0) && Subject.Seat<FaunaPopulation.Seats(world)) Subject.Seat++;
            float fraction=stage switch { 0=>.026f, 1=>.106f, 2=>.43f, _=>.925f };
            FaunaPopulation.Grow(ref Subject,Subject.Born+fraction*Subject.LifespanYears*LifeClock.Duration);
            state=Herd.Family(Subject.Herd,Subject.BodyPlan,0);
            Play(Motion);
        }

        public void Play(FaunaPose motion)
        {
            Motion=motion;
            // Playing Rise from a standing start includes the descent. From
            // a partial crouch, resume directly at the current joint angles.
            prepareRise=motion==FaunaPose.Rise && Subject.Rest==0;
        }

        public void Step(float dt,float elapsed)
        {
            ref var p=ref Subject;
            state.Running=p.Running=Motion==FaunaPose.Flee;
            bool settle=(Motion==FaunaPose.LieDown || prepareRise) &&
                p.Speed<.01f && p.Graze<.05f && Abs(p.TurnRate)<.1f;
            p.Rest=Herd.Settle(ref state,settle,p.Running,dt);
            if(p.Rest>=1) prepareRise=false;

            var forward=p.Direction;
            var right=new Vector2(forward.y,-forward.x);
            var route=Motion switch {
                FaunaPose.Walk or FaunaPose.Flee=>forward*10,
                FaunaPose.Reverse=>-forward,
                FaunaPose.StepLeft=>-right,
                FaunaPose.StepRight=>right,
                _=>Vector2.zero
            };
            state.Facing=Motion switch {
                FaunaPose.TurnLeft=>forward-right*.25f,
                FaunaPose.TurnRight=>forward+right*.25f,
                _=>forward
            };
            state.Pace=Motion switch {
                FaunaPose.Flee=>4.2f, FaunaPose.Walk=>1.15f, FaunaPose.Reverse=>.6f,
                FaunaPose.StepLeft or FaunaPose.StepRight=>.5f, _=>0
            };
            var velocity=Herd.Drive(ref state,route,ref heading,ref p.TurnRate,ref p.Speed,p.Scale,false,dt);
            p.Direction=new Vector2(Sin(heading),Cos(heading));
            p.Forward=new Vector3(p.Direction.x,0,p.Direction.y);
            p.Side=state.Side;
            p.Reverse=state.Reverse;
            p.Turn=state.Turn;
            if(p.Speed>.001f)
            {
                var travel=velocity.normalized;
                right=new Vector2(p.Direction.y,-p.Direction.x);
                p.Travel=new Vector2(Vector2.Dot(right,travel),Vector2.Dot(p.Direction,travel));
            }
            p.AdvanceStride(dt);
            p.Watching=Motion==FaunaPose.Watch && p.Rest==0;
            p.Feeding=Motion==FaunaPose.Graze && p.Rest==0 && p.Speed<.1f && Abs(p.TurnRate)<.1f;
            p.Graze=MoveTowards(p.Graze,p.Feeding?1:0,dt*(p.Running?5:1.4f));
            if(p.Predator) p.Hunt=Motion switch {
                FaunaPose.Walk=>HuntPhase.Stalking, FaunaPose.Flee=>HuntPhase.Pursuing,
                FaunaPose.Graze=>HuntPhase.Feeding, FaunaPose.LieDown=>HuntPhase.Resting,
                _=>HuntPhase.Patrolling
            };
            p.Alarm=MoveTowards(p.Alarm,p.Running?1:0,dt*(p.Running?4:.7f));
            p.Vigilance=MoveTowards(p.Vigilance,p.Watching || p.Running?1:0,dt*(p.Watching || p.Running?4.2f:1.42f));
            p.Attention=MoveTowards(p.Attention,p.Watching?Sin(elapsed*1.1f)*.8f:0,dt*4);
        }
    }

    // Keep wind, rain and the objects on the turntable in deck metres.
    internal sealed class FloraViewStage
    {
        readonly GameObject root = new("Specimen stage");
        readonly FloraViewShip[] ships=new FloraViewShip[2];
        FloraViewShip vessel;
        public void PoseShip(float stairs,float ramp) => vessel.Pose(stairs,ramp);
        readonly MeshFilter plant, plinth, backdrop;
        readonly Mesh platform, horizon;
        Mesh growth;
        readonly Material slate, sky;
        readonly Texture2D gradient;
        readonly Cubemap reflections;
        readonly VolumeProfile grade;
        readonly Light key, rim;
        readonly FloraWind response = new();
        Vector3 pivot, drift;
        float radius, baseRadius, elapsed;
        bool tree, animal;
        readonly MaterialPropertyBlock browse = new();
        readonly Vector4[] muzzle = new Vector4[FloraField.GrazerLimit*FloraField.PoseStride];
        readonly Renderer leavesRenderer;
        readonly Material foliage;
        Material ribbons;
        FloraViewSurf surf;
        bool wet;
        FaunaModels animals;
        FaunaPreview preview;
        float Facing => Ship ? -126 : animal ? -104 : 0;

        public Camera Camera { get; }
        public bool Ship { get; private set; }
        public float Height { get; private set; }
        public int Triangles { get; private set; }
        public float Span { get; private set; }
        public float Ground { get; private set; }
        public Vector3 Center { get; private set; }
        public FaunaPose Motion => preview.Motion;
        public void Play(FaunaPose motion) => preview.Play(motion);

        public FloraViewStage(Material leaves)
        {
            Camera = Child("Study camera").AddComponent<Camera>();
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color(.09f,.14f,.17f);
            Camera.allowHDR = Camera.allowMSAA = true;
            var data = Camera.GetUniversalAdditionalCameraData();
            data.requiresDepthTexture = data.requiresColorTexture = true;
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var volume = Child("Daylight").AddComponent<Volume>();
            volume.isGlobal = true;
            grade = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = grade;
            grade.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
            grade.Add<ColorAdjustments>(true).saturation.Override(-5);
            var bloom = grade.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(.085f);

            RenderSettings.fog = false;
            VesselLighting.Ambient(Vector3.up, new Color(.55f,.63f,.72f),
                new Color(.39f,.49f,.56f), new Color(.28f,.27f,.25f), 0);
            reflections = StudioLight();
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = reflections;
            RenderSettings.sun = key = Child("Sun").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1,.94f,.85f);
            key.shadows = LightShadows.Soft;
            rim = Child("Skylight").AddComponent<Light>();
            rim.type = LightType.Point;
            rim.color = new Color(.69f,.86f,1);

            foliage = leaves;
            plant = Surface("Growth", leaves, null);
            slate = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            slate.SetColor("_BaseColor",new Color(.25f,.30f,.32f));
            slate.SetFloat("_Smoothness",.31f);
            platform = Platform();
            plinth = Surface("Slate", slate, platform);
            gradient = Backlight();
            sky = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            sky.SetTexture("_BaseMap",gradient);
            horizon = new Mesh {
                vertices = new[] { new Vector3(-1,-1), new Vector3(-1,1), new Vector3(1,1), new Vector3(1,-1) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0,1,2, 0,2,3 }
            };
            backdrop = Surface("Horizon", sky, horizon);
            backdrop.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            backdrop.transform.SetParent(Camera.transform,false);

            leavesRenderer = plant.GetComponent<Renderer>();
            CloudVolume.Bind();
            Shader.SetGlobalVector("_FloraUp",Vector3.up);
            Shader.SetGlobalVector("_FloraEast",Vector3.right);
            Shader.SetGlobalVector("_FloraNorth",Vector3.forward);
            Shader.SetGlobalVector("_FloraContact",Vector4.zero);
            Shader.SetGlobalVector("_GroundLight",Vector4.one);
            var idle = new Vector4[EngineWash.OutletCount];
            Shader.SetGlobalVectorArray(EngineWash.JetMouth,idle);
            Shader.SetGlobalVectorArray(EngineWash.JetDirection,idle);
        }

        GameObject Child(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform,false);
            return child;
        }

        MeshFilter Surface(string name, Material material, Mesh geometry)
        {
            var go = Child(name);
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = geometry;
            return filter;
        }

        // Search the real lineage, then advance the specimen to the requested age.
        static FloraEcology Specimen(int world,int species,int variant,int population,int age,FloraMutation mutation)
        {
            var line=species==4?default:FloraLineage.For(world,species,variant,population);
            FloraEcology Sample(uint id,double seconds) => species==4
                ? FloraEcology.Fungus(world,id,.82f,.78f,.74f,seconds)
                : FloraEcology.At(line,id,.82f,.78f,.74f,seconds);
            float fraction=age switch { 0=>.022f, 1=>.095f, 2=>.52f, _=>.97f };
            for(uint id=1;id<=4096;id++)
            {
                var plant=Sample(id,0);
                if(plant.Mutation==mutation)
                    return Sample(id,(1.0+fraction-plant.Age)*plant.LifetimeSeconds);
            }
            throw new System.InvalidOperationException($"No {mutation} specimen for {world}/{species}/{variant}.");
        }

        HoarbroomMesh broom;
        internal static readonly float[] HeathAges={8,32,70,110};

        public void Weather(FloraHoarbroom state,float left,float right,float fall,float drip)
        {
            broom.Update(growth,state,left,right,fall,drip);
            Triangles=(int)growth.GetIndexCount(0)/3;
        }

        public void Show(int world,int species,int variant,int population,bool sounder,
            bool hunter,int age,FloraMutation mutation)
        {
            OceanWorld.World = world;
            Shader.SetGlobalFloat("_WorldVariant",world);
            if (growth) Object.Destroy(growth);
            plant.sharedMesh = growth = null;
            plant.transform.localPosition = Vector3.zero;
            plant.transform.localScale=Vector3.one;
            browse.Clear();
            leavesRenderer.SetPropertyBlock(null);
            Ship = species == FloraView.ShipSlot;
            animal = species == FloraView.FaunaSlot;
            tree = species == 0;
            wet = species == FloraView.SurfSlot;
            if(wet)
            {
                ribbons ??= Backsilver.Skin();
                surf ??= new FloraViewSurf();
            }
            leavesRenderer.sharedMaterial = wet ? ribbons : foliage;
            vessel?.Show(false);
            if(Ship)
            {
                vessel=ships[sounder?1:0]??=new FloraViewShip(root.transform,sounder?ShipType.Sounder:ShipType.Kestrel);
                vessel.Show(true);
            }
            else WeatherShell.Gate(null);
            plant.gameObject.SetActive(!Ship && !animal);
            Triangles = 0;
            if (Ship)
            {
                var bounds=vessel.Bounds;
                Triangles=vessel.Triangles;
                Ground = bounds.min.y;
                Height = bounds.size.y;
                pivot = bounds.center;
                radius = new Vector2(bounds.extents.x,bounds.extents.z).magnitude;
            }
            else
            {
                Bounds bounds;
                if (animal)
                {
                    animals ??= new FaunaModels();
                    int kind=hunter?FaunaPopulation.Riftstalker:world;
                    preview.Show(kind,age);
                    Triangles = (int)animals.MeshFor(kind,true).GetIndexCount(0)/3;
                    if(!hunter)
                    {
                        growth = FloraGeometry.Build(FloraLineage.For(world,Forage.Favorite(world),0),0);
                        plant.sharedMesh = growth;
                    }
                    bounds = animals.RestBounds(kind);
                    bounds=new Bounds(bounds.center*preview.Subject.Scale,bounds.size*preview.Subject.Scale);
                    // The tail and head sweep unequal arcs around the hips.
                    var reach = Vector3.Max(bounds.max,-bounds.min);
                    radius = new Vector2(reach.x,reach.z).magnitude;
                }
                else if(species==FloraView.BroomSlot)
                {
                    broom=new HoarbroomMesh(variant);
                    plant.sharedMesh=growth=new Mesh { name="Hoarbroom" };
                    growth.MarkDynamic();
                    Weather(default,0,0,0,-1);
                    browse.SetVector("_PlantCoverage",new Vector4(1,0,0,0));
                    leavesRenderer.SetPropertyBlock(browse);
                    bounds=growth.bounds;
                    radius=new Vector2(bounds.extents.x,bounds.extents.z).magnitude;
                }
                else if (wet)
                {
                    growth = Backsilver.Build(age switch { 0=>0, 1=>.36f, 2=>.72f, _=>1 },(uint)(variant+1));
                    plant.sharedMesh = growth;
                    Triangles = (int)growth.GetIndexCount(0)/3;
                    // The ribbons swing to both sides of the pose they are built in.
                    bounds = new Bounds(Vector3.zero,Vector3.zero);
                    radius = 0;
                    foreach (var p in growth.vertices)
                    {
                        bounds.Encapsulate(p);
                        radius = Max(radius,new Vector2(p.x,p.z).magnitude);
                    }
                    bounds.Encapsulate(new Vector3(-bounds.max.x,0,-bounds.max.z));
                }
                else
                {
                    bool folding=species==FloraView.ThawfoldSlot, heath=species==FloraView.HeathSlot;
                    growth = folding ? Thawfold.Build(Thawfold.Opening(.25f,.5f,variant*3))
                        : heath ? Hollowheath.Build(Hollowheath.Seeds[2*variant+1],HeathAges[age])
                        : species == 4 ? FloraFungi.Build(world,variant,0)
                        : FloraGeometry.Build(FloraLineage.For(world,species,variant,population),0);
                    plant.sharedMesh = growth;
                    Triangles = (int)growth.GetIndexCount(0)/3;
                    // Plant bounds include the full storm envelope and buried roots.
                    if(!folding && !heath)
                    {
                        var life=Specimen(world,species,variant,population,age,mutation);
                        plant.transform.localScale=Vector3.one*life.Scale;
                        browse.SetVector("_PlantLife",new Vector4(life.Age,(int)life.Mutation,1-life.LeafLoss,life.Growth));
                        leavesRenderer.SetPropertyBlock(browse);
                    }
                    var points = growth.vertices;
                    for(int i=0;i<points.Length;i++) points[i]*=plant.transform.localScale.x;
                    bounds = new Bounds(Vector3.zero,Vector3.zero);
                    foreach (var p in points) bounds.Encapsulate(p);
                    radius = 0;
                    foreach (var p in points)
                        radius = Max(radius,new Vector2(p.x-bounds.center.x,p.z-bounds.center.z).sqrMagnitude);
                    radius = Sqrt(radius);
                }
                Ground = 0;
                Height = bounds.max.y;
                pivot = animal ? Vector3.up*(Height*.5f) : new Vector3(bounds.center.x,Height*.5f,bounds.center.z);
            }

            baseRadius = Ship ? radius*.85f : Max(Height*.29f,radius*1.06f);
            plinth.transform.position = new Vector3(pivot.x,Ground,pivot.z);
            // Leave the camera orbit unchanged when the stern ramp reaches the floor.
            plinth.transform.localScale = Vector3.one*(Ship && sounder ? vessel.FloorRadius : baseRadius);
            var facing = Quaternion.Euler(0,Facing,0);
            key.transform.rotation = facing*Quaternion.LookRotation(Ship
                ? new Vector3(-.53f,-.99f,.95f) : new Vector3(.77f,-.93f,.59f));
            float size = Max(Height,2*radius);
            rim.transform.position = pivot + facing*new Vector3(.87f,.56f,.76f)*size;
            rim.range = size*2.8f;
            rim.intensity = .98f*size*size;
        }

        public void Frame(float yaw, float pitch, float zoom, float rise, float pan, Rect viewport)
        {
            Camera.rect = viewport;
            float aspect = Camera.pixelWidth/(float)Max(1,Camera.pixelHeight);
            Camera.aspect = aspect;
            var look = Quaternion.Euler(pitch,yaw+Facing,0);
            // Bound the orbit by a cylinder. Its projected span is independent
            // of yaw, so a slow turn never pulses the camera's focal length.
            float r = Max(radius,baseRadius);
            // At 27 metres long the ship needs a closer orbit than the
            // botanical specimens to stay inside the studio shadow distance.
            float distance = Ship ? 2.05f*r : Max(Height,1.85f*r)*2;
            float s = Sin(pitch*Deg2Rad), c = Cos(pitch*Deg2Rad);
            float h = Height*.5f;
            float Project(float y, float z) => distance*(y*c+z*s)/(distance-y*s+z*c);
            float lower = Min(Project(-h-baseRadius*.061f,-r),Project(h,-r));
            float upper = Max(Project(h,r),Project(h,-r));
            float width = 2*r*distance/Sqrt(Pow(distance-h*s,2)-Pow(r*c,2));
            // Allow for the caption above broad caps and the key strip below.
            bool caption = viewport.width<1 && !Ship;
            float fill = caption ? (tree ? .78f : .72f) : .83f;
            Span = Max((upper-lower)/fill,width/(aspect*(Ship ? .93f : .87f)))/zoom;
            float inset = caption ? (tree ? .032f : .058f)*Span : 0;
            // Keep the eye above the mounting surface during low-angle pans.
            float offset = Max(.5f*(upper+lower)+inset+rise*Height,(-h-distance*s+Height*.01f)/c);
            Center = pivot + look*new Vector3(pan,offset,0);
            Camera.transform.SetPositionAndRotation(Center-look*Vector3.forward*distance,look);
            Camera.nearClipPlane = distance*.018f;
            Camera.farClipPlane = distance*1.9f;
            Camera.fieldOfView = 2*Atan(Span/(2*distance))*Rad2Deg;
            backdrop.transform.localPosition = Vector3.forward*(distance*1.8f);
            backdrop.transform.localScale = new Vector3(aspect,1,1)*(Span*.91f);
        }

        public void Tick(float dt, Vector3 wind, float rain, bool animate)
        {
            if (animate)
            {
                elapsed += dt;
                drift += wind*dt;
            }
            if (wet) surf.Tick(elapsed);
            if (animal)
            {
                if (animate) preview.Step(dt,elapsed);
                ref var subject=ref preview.Subject;
                bool grazing = !subject.Predator && (subject.Feeding || subject.Graze>0);
                if (plant.gameObject.activeSelf!=grazing) plant.gameObject.SetActive(grazing);
                if (grazing)
                {
                    plant.transform.localPosition = subject.Forward*(subject.Scale*Forage.Reach(subject.Species));
                    FloraField.GrazerPose(muzzle,0,in subject);
                    browse.SetVector("_PlantCoverage",new Vector4(1,1,0,0));
                    browse.SetVectorArray("_PlantGrazers",muzzle);
                    leavesRenderer.SetPropertyBlock(browse);
                }
                animals.Draw(subject,true,elapsed);
                animals.Flush();
            }
            response.Apply(elapsed,wind,drift,rain,Quaternion.identity);
            Shader.SetGlobalVector("_Aerosols",new Vector4(Squall.Aerosol(0),Squall.Aerosol(1),Squall.Aerosol(2),Squall.Aerosol(3)));
            Shader.SetGlobalVector("_AirMass",new Vector4(Squall.Aerosol(0),Squall.Aerosol(1),elapsed,1));
            Shader.SetGlobalFloat("_RainAmount",rain);
            Shader.SetGlobalVector("_CloudLayer",new Vector4(980,3200,rain,0));
            var sun = -key.transform.forward;
            Shader.SetGlobalVector("_SunObserver",new Vector4(sun.x,sun.y,sun.z,1));
            Shader.SetGlobalVector("_LocalSun",new Vector4(sun.y,1,1,rain));
            key.intensity = Lerp(1.58f,1.12f,rain);
            key.shadowStrength = Lerp(.87f,.62f,rain);
        }

        // The backdrop is camera-relative. Give the metallic hull a fixed,
        // soft overhead reflection instead of the empty scene's black sky.
        static Cubemap StudioLight()
        {
            const int n = 64;
            var cube = new Cubemap(n,TextureFormat.RGBAHalf,true) { filterMode = FilterMode.Trilinear };
            var pixels = new Color[n*n];
            for (int side=0; side<6; ++side)
            {
                for (int y=0; y<n; ++y)
                for (int x=0; x<n; ++x)
                {
                    float u = (2*x+1f)/n-1, v = (2*y+1f)/n-1;
                    float elevation = (side==2 ? 1 : side==3 ? -1 : -v)/Sqrt(1+u*u+v*v);
                    var ambient = Color.Lerp(new Color(.055f,.066f,.075f),new Color(.42f,.55f,.69f),
                        SmoothStep(0,1,.5f+.56f*elevation));
                    pixels[y*n+x] = ambient + new Color(.68f,.74f,.77f)*Exp(-40*Pow(elevation-.28f,2));
                }
                cube.SetPixels(pixels,(CubemapFace)side);
            }
            cube.Apply(true,true);
            return cube;
        }

        static Texture2D Backlight()
        {
            const int n = 192;
            var image = new Texture2D(n,n,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[n*n];
            for (int y=0; y<n; ++y)
            for (int x=0; x<n; ++x)
            {
                float u = x/(float)n-.47f, v = y/(float)n-.57f;
                pixels[y*n+x] = Color.Lerp(new Color(.077f,.113f,.135f),new Color(.235f,.315f,.35f),
                    Exp(-4.4f*u*u-5.2f*v*v));
            }
            image.SetPixels32(pixels);
            image.Apply(false,true);
            return image;
        }

        static Mesh Platform()
        {
            // The narrow bevel catches the key light at grazing angles.
            var profile = new[] { new Vector2(.92f,0), new Vector2(.985f,0),
                new Vector2(.996f,-.004f), new Vector2(1,-.012f), new Vector2(1,-.044f),
                new Vector2(.995f,-.052f), new Vector2(.973f,-.061f) };
            const int sides = 160;
            var points = new Vector3[1+profile.Length*sides];
            var faces = new int[3*sides*(2*profile.Length-1)];
            int t=0;
            for (int row=0; row<profile.Length; ++row)
            for (int i=0; i<sides; ++i)
            {
                float a = 2*PI*i/sides;
                int start = row*sides+1;
                int p = start+i, q = start+(i+1)%sides;
                var ring = profile[row];
                points[p] = new Vector3(ring.x*Cos(a),ring.y,ring.x*Sin(a));
                if (row>0)
                {
                    faces[t++] = p-sides;
                    faces[t++] = q-sides;
                    faces[t++] = p;
                }
                faces[t++] = p;
                faces[t++] = row==0 ? 0 : q-sides;
                faces[t++] = q;
            }
            var mesh = new Mesh { vertices = points, triangles = faces };
            mesh.RecalculateNormals();
            return mesh;
        }

        public void Dispose()
        {
            foreach(var hull in ships) hull?.Dispose();
            CargoInterior.Release();
            FreightCase.Dispose();
            // Scene unload can remove the mesh filters before the viewer.
            animals?.Dispose();
            surf?.Dispose();
            Object.Destroy(ribbons);
            Object.Destroy(growth);
            Object.Destroy(platform);
            Object.Destroy(horizon);
            Object.Destroy(sky);
            Object.Destroy(gradient);
            RenderSettings.customReflectionTexture = null;
            Object.Destroy(reflections);
            Object.Destroy(slate);
            if (grade)
                foreach (var component in grade.components) Object.Destroy(component);
            Object.Destroy(grade);
            Object.Destroy(root);
            CloudVolume.Release();
        }
    }
}
