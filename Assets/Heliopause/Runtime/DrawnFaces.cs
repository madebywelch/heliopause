using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // What is drawn in the rooms of a ship, for things that stick to it or lie on it.
    // The boxes that stop a pilot stand off the drawn faces, know no inside of a drawer
    // and let a ray through every front. These meshes lie in a physics scene of their
    // own that nothing simulates. Only explicit casts can meet them.
    internal sealed class DrawnFaces : IDisposable
    {
        internal sealed class Node
        {
            internal Transform Source, Twin;
            // What foam on it goes with. Nothing for the hull itself.
            internal FoamHold Hold;
            internal Vector3 At, Was;
            internal Quaternion Turn, WasTurn;
            // The cloth of a blind is as long as it is drawn.
            internal BoxCollider Reach, Cloth;
            // Not a part of the ship.
            internal bool Thing;
            internal readonly List<Collider> Shapes=new();
        }

        const MeshColliderCookingOptions Cooking=MeshColliderCookingOptions.EnableMeshCleaning|MeshColliderCookingOptions.WeldColocatedVertices|
            MeshColliderCookingOptions.UseFastMidphase|MeshColliderCookingOptions.CookForFasterSimulation;

        readonly Expedition game;
        readonly List<Node> nodes=new();
        readonly Dictionary<Transform,Node> twins=new(), sources=new();
        // Found so far, and those that become shapes.
        readonly List<(MeshFilter filter,MeshCollider shape,Mesh original)> breakable=new();
        int openings;
        List<(Node node,Mesh mesh,MeshFilter filter)> gathered=new(), coming=new();
        IEnumerator<bool> gathering;
        RaycastHit[] hits=new RaycastHit[24];
        Scene scene;
        PhysicsScene room;
        KestrelModel model;
        Transform walls;
        float since;
        int next, frame=-9;

        // One mesh after the other on another thread. A model that goes waits for the one in work.
        static Task baking;
        static volatile bool halt;
        internal static void Halt()
        {
            if(baking==null) return;
            halt=true;
            try { baking.Wait(); } catch(AggregateException) { }
            baking=null;
        }

        internal bool Ready { get; private set; }
        // Nothing more is going to come.
        internal bool Settled => Ready || !model;
        // What has moved since the last frame.
        internal readonly List<Node> Moved=new();
        internal int Faces { get; private set; }
        internal int Shapes { get; private set; }

        internal DrawnFaces(Expedition game) => this.game=game;

        void Clear()
        {
            Halt();
            Ready=false;
            foreach(var node in nodes) if(node.Twin) Object.Destroy(node.Twin.gameObject);
            breakable.Clear(); nodes.Clear(); twins.Clear(); sources.Clear(); coming.Clear(); gathered.Clear(); things.Clear(); bare.Clear(); thing=null; Moved.Clear();
            next=Faces=Shapes=0;
            gathering=null;
            model=null;
            walls=null;
        }

        // Builds what the pilot stands in, a little in every frame.
        internal void Tick(bool wanted)
        {
            var now=game.Model ? game.Crew?.Visiting==true ? game.Crew.Deck : game.Model : null;
            if(now!=model)
            {
                Clear();
                model=now;
                since=Time.time;
            }
            if(!model) return;
            if(coming.Count==0)
            {
                // Every script has hung its parts where they belong by then.
                if(Time.time<since+1) return;
                if(!Ready)
                {
                    gathering??=Gather();
                    double stop=Time.realtimeSinceStartupAsDouble+.0006;
                    while(gathering.MoveNext()) if(Time.realtimeSinceStartupAsDouble>stop) return;
                    gathering=null;
                }
                else if(!Things(wanted)) return;
                (coming,gathered)=(gathered,coming);
                if(coming.Count==0) { Ready=true; return; }
                Bake();
                return;
            }
            if(baking is { IsCompleted:false }) return;
            // Another ship was taken away in the middle of it.
            if(halt) { Bake(); return; }
            baking=null;
            double until=Time.realtimeSinceStartupAsDouble+.0006;
            for(;next<coming.Count;next++)
            {
                if(Time.realtimeSinceStartupAsDouble>until) return;
                var (node,mesh,filter)=coming[next];
                if(!mesh || !node.Source) continue;
                var shape=node.Twin.gameObject.AddComponent<MeshCollider>();
                shape.cookingOptions=Cooking;
                shape.sharedMesh=mesh;
                if(filter) breakable.Add((filter,shape,mesh));
                node.Shapes.Add(shape);
                Faces+=(int)mesh.GetIndexCount(0)/3;
                Shapes++;
            }
            coming.Clear();
            next=0;
            Ready=true;
            frame=-9;
            if(thing) things.Add(thing);
            thing=null;
        }

        // The closet of the cutters empties the lockers it stands in, and some trims are lines.
        // Such a mesh cannot be baked. The first real face settles it, so large ones cost nothing.
        static bool Faced(Mesh mesh)
        {
            for(int i=0;i<mesh.subMeshCount;i++)
            {
                if(mesh.GetIndexCount(i)<3 || mesh.GetTopology(i)!=MeshTopology.Triangles) continue;
                if(mesh.vertexCount>600) return true;
                var points=mesh.vertices;
                var faces=mesh.GetTriangles(i);
                for(int f=0;f<faces.Length;f+=3)
                    if(Vector3.Cross(points[faces[f+1]]-points[faces[f]],points[faces[f+2]]-points[faces[f]]).sqrMagnitude>1e-10f) return true;
            }
            return false;
        }

        void Bake()
        {
            var meshes=new HashSet<EntityId>();
            foreach(var (_,mesh,_) in coming) if(mesh) meshes.Add(mesh.GetEntityId());
            halt=false;
            baking=Task.Run(() => { foreach(var id in meshes) { if(halt) return; Physics.BakeMesh(id,false,Cooking); } });
        }

        // Cases can arrive after the vehicle was baked. A hand reuses its model, so
        // take just the dedicated bodies on beds and on the ground.
        void Loads()
        {
            // Another pilot may be standing beside a distant case. Saved foam can be there too.
            bool nearby=game.Crew?.Active!=true && (Ready || game.Foam.All.Count==0);
            var eye=game.eyes.transform.position;
            void Case(Transform body)
            {
                if(!body || !body.gameObject.activeInHierarchy || sources.ContainsKey(body) || nearby && (body.position-eye).sqrMagnitude>=36) return;
                var node=Twin(body,new FoamHold(body,cargo:true));
                node.Thing=true;
                gathered.Add((node,body.GetComponent<MeshFilter>().sharedMesh,null));
            }
            foreach(var bed in game.Beds) foreach(var body in bed.Cases) Case(body);
            foreach(var body in game.Cases.Bodies) Case(body);
        }

        // Cases also catch drops and clods and can stand between a pilot
        // and a fuel cell. The other shapes are needed only with the can.
        readonly HashSet<Transform> things=new(), bare=new();
        Transform thing;
        float asked,deckAsked;
        bool Things(bool wanted)
        {
            // A deck-only poll must not delay the first incoming crew contact.
            bool loads=wanted || game.Crew?.Active==true;
            ref float nextCheck=ref (loads ? ref asked : ref deckAsked);
            if(Time.time<nextCheck || !loads && game.Freight is not { Count:>0 }) return false;
            nextCheck=Time.time+.5f;
            things.RemoveWhere(t => !t);
            if(loads) Loads();
            if(gathered.Count>0) return true;
            var eye=game.eyes.transform.position;
            bool New(Transform root) => root && root.gameObject.activeInHierarchy && (root.position-eye).sqrMagnitude<36 && !things.Contains(root) && !bare.Contains(root);
            Transform found=null;
            if(wanted) foreach(var vehicle in game.Vehicles) if(New(vehicle.Root)) found=vehicle.Root;
            if(wanted && !found && game.Cells is { } cells)
            {
                // A socket can receive its first cell after its cabinet or vehicle was baked.
                foreach(var socket in cells.Sockets)
                {
                    if(socket.Place==CellPlace.Dock && New(socket.Shield)) { found=socket.Shield; break; }
                    if(socket.Place!=CellPlace.Home && !things.Contains(socket.Shield)) continue;
                    var body=socket.Body;
                    if(New(body) && !sources.ContainsKey(body)) { found=body; break; }
                }
                if(!found) foreach(var cell in cells.Ledger.All)
                {
                    if(cell.Place is not (CellPlace.Deck or CellPlace.Ground)) continue;
                    var body=cells.Body(cell.Id);
                    if(New(body)) { found=body; break; }
                }
            }
            if(!found && game.Freight is { } ledger)
                for(int i=0;i<ledger.Capacity;i++)
                {
                    var body=game.Cargo.Body(ledger[i]);
                    if(New(body)) { found=body; break; }
                }
            if(!wanted && !found) return false;
            if(!found && New(game.Goods.Machine)) found=game.Goods.Machine;
            if(!found && game.Home?.Near is { Count:>0 } near) foreach(var stove in near[0].Stoves.Values) if(New(stove.root)) found=stove.root;
            if(!found) return false;
            if(game.Drover?.Root==found && game.Drover.Frame is DroverModel drover)
                foreach(var (arm,mesh) in drover.Arms()) Add(arm,mesh,true);
            foreach(var skin in found.GetComponentsInChildren<Renderer>())
            {
                if(!skin.enabled || skin.forceRenderingOff || !skin.sharedMaterial || skin.sharedMaterial.renderQueue>=2900) continue;
                // The bones of the running gear carry pieces that only fit together when they are drawn.
                if(skin is SkinnedMeshRenderer { name:not "Running gear" } tyre) Add(tyre.transform,tyre.sharedMesh,true);
                else if(skin is MeshRenderer && skin.TryGetComponent<MeshFilter>(out var filter)) Add(filter.transform,filter.sharedMesh,true);
            }
            if(gathered.Count==0) { bare.Add(found); return false; }
            thing=found;
            return true;
        }

        static bool FoamSurface(KestrelModel model,KestrelModel.Part part) => model.Rig!=null
            ? model.Type==ShipType.Turnstone && TurnstonePlan.MastBody(part.Parent) || model.Type.Skin.Within(part) || model.Type.Skin.Indoors(part) || part.Path.Contains("door",StringComparison.Ordinal) || part.Path.Contains("Shutter",StringComparison.Ordinal) || part.Path.EndsWith("/Ramp",StringComparison.Ordinal)
            : !WeatherShell.Pressure(part) && (part.Path.StartsWith("Kestrel/Interior",StringComparison.Ordinal) || part.Path.StartsWith("Kestrel/Engineering",StringComparison.Ordinal) ||
                part.Path.StartsWith("Kestrel/Boarding",StringComparison.Ordinal) || part.Path=="Kestrel/Pressure deck") || part.Path=="Kestrel/Observation glazing";

        void Room()
        {
            if(scene.IsValid() && scene.isLoaded) return;
            scene=SceneManager.CreateScene("Drawn faces "+Time.frameCount,new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            room=scene.GetPhysicsScene();
        }

        IEnumerator<bool> Gather()
        {
            Room();
            var ship=model.transform;
            foreach(var root in new[]{ ship,ship.parent }) if(root && !walls) walls=root.Find(KestrelWalk.StructureName);
            var drawn=new HashSet<Transform>();
            foreach(var level in ship.GetComponentsInChildren<KestrelModel>(true))
                foreach(var part in level.Parts)
                {
                    drawn.Add(part.Transform);
                    var skin=model.Type.Skin;
                    bool hull=skin.Glass(part) || skin.Shell(part) || skin.Leaf(part);
                    if(level!=model || !hull && !FoamSurface(model,part)) { if(model.Rig!=null && level==model) foreach(var piece in model.Rig.Pieces(part)) drawn.Add(piece.Transform); continue; }
                    bool split=false;
                    // A gathered mesh stays behind when one of its bodies moves.
                    if(model.Rig!=null) foreach(var piece in model.Rig.Pieces(part)) { split=true; drawn.Add(piece.Transform); Add(piece.Transform,piece.Mesh); }
                    if(!split) Add(part.Transform,part.Mesh,filter:hull || skin.Indoors(part) || skin.Lining(part) ? part.Transform.GetComponent<MeshFilter>() : null);
                    yield return true;
                }
            // Basins, screens and seats that scripts of their own have built.
            foreach(var filter in ship.GetComponentsInChildren<MeshFilter>())
            {
                if(drawn.Contains(filter.transform) || !filter.TryGetComponent<MeshRenderer>(out var skin) || !skin.enabled || !skin.sharedMaterial) continue;
                if(filter.gameObject.layer is not (0 or WetMirror.Structure) || skin.sharedMaterial.renderQueue>=2900) continue;
                Add(filter.transform,filter.sharedMesh);
                yield return true;
            }
            foreach(var blind in ship.GetComponentsInChildren<RollerBlind>(true))
            {
                if(!blind.Reach) continue;
                var node=Twin(blind.Reach.transform,new FoamHold(blind.transform));
                node.Reach=blind.Reach;
                node.Cloth=node.Twin.gameObject.AddComponent<BoxCollider>();
                node.Shapes.Add(node.Cloth);
            }
            // Include the loads before saved foam looks for a surface.
            Loads();
        }

        void Add(Transform part,Mesh mesh,bool thing=false,MeshFilter filter=null)
        {
            if(!mesh || !mesh.isReadable || mesh.vertexCount<3 || !Faced(mesh) || part.GetComponentInParent<RollerBlind>(true)) return;
            // Cases outside the hold are gathered separately from their vehicles.
            bool cargo=FreightCase.IsCase(mesh);
            if(cargo && part.parent!=game.Cargo.Interior) return;
            // Most flush parts can share a body. A seated cell slides out of its socket.
            var body=part;
            if(!cargo && part.parent && part.localPosition==Vector3.zero && part.localRotation==Quaternion.identity && part.localScale==Vector3.one && !FuelCellKit.IsCell(mesh)) body=part.parent;
            if(!sources.TryGetValue(body,out var node))
            {
                bool hull=!thing && body==model.transform || body==model.transform.parent;
                node=Twin(body,hull ? default : game.hatch && body.IsChildOf(game.hatch) ? new FoamHold(game.hatch) : new FoamHold(body));
                node.Thing=thing;
            }
            gathered.Add((node,mesh,filter));
        }

        Node Twin(Transform source,in FoamHold hold)
        {
            var twin=new GameObject(source.name) { hideFlags=HideFlags.DontSave };
            SceneManager.MoveGameObjectToScene(twin,scene);
            var node=new Node { Source=source, Twin=twin.transform, Hold=hold };
            source.GetPositionAndRotation(out node.At,out node.Turn);
            twin.transform.SetPositionAndRotation(node.At,node.Turn);
            twin.transform.localScale=source.lossyScale;
            nodes.Add(node);
            sources[source]=node;
            twins[twin.transform]=node;
            return node;
        }

        // Follow doors, drawers and cargo once per frame when queried.
        internal void Sync()
        {
            if(!Ready || frame==Time.frameCount) return;
            bool late=frame<Time.frameCount-1, any=false;
            frame=Time.frameCount;
            Moved.Clear();
            // Bake the original during loading. A blow or repair replaces the
            // rendered mesh, sometimes while that first bake is still running.
            // PressurePane also cuts subsequent holes into the same mesh.
            int leaks=game.damage ? game.damage.LeakCount : 0;
            foreach(var (filter,shape,original) in breakable)
            {
                if(!filter || !shape) continue;
                var mesh=filter.sharedMesh==original ? original : ShipDetail.PhysicalMesh(filter);
                if(shape.sharedMesh==mesh && (leaks==openings || mesh==original)) continue;
                shape.sharedMesh=mesh;
                any=true;
            }
            openings=leaks;
            for(int i=nodes.Count-1;i>=0;i--)
            {
                var node=nodes[i];
                if(!node.Source)
                {
                    twins.Remove(node.Twin);
                    sources.Remove(node.Source);
                    Object.Destroy(node.Twin.gameObject);
                    nodes.RemoveAt(i);
                    continue;
                }
                bool there=node.Source.gameObject.activeInHierarchy;
                if(node.Twin.gameObject.activeSelf!=there) { node.Twin.gameObject.SetActive(there); any=true; }
                if(node.Reach && node.Cloth.size.y!=node.Reach.size.y)
                {
                    node.Cloth.center=node.Reach.center;
                    node.Cloth.size=new Vector3(.012f,node.Reach.size.y,node.Reach.size.z);
                }
                node.Source.GetPositionAndRotation(out var at,out var turn);
                // Mounts tremble with the engines and stay where they are.
                if((at-node.At).sqrMagnitude<4e-7f && Quaternion.Angle(turn,node.Turn)<.03f) continue;
                (node.Was,node.WasTurn,node.At,node.Turn)=(node.At,node.Turn,at,turn);
                node.Twin.SetPositionAndRotation(at,turn);
                any=true;
                if(!late) Moved.Add(node);
            }
            if(any) Physics.SyncTransforms();
        }

        // The parts of the home round the pilot. They are drawn without objects of their own,
        // and few kinds make up many pieces, so each kind is baked once.
        sealed class Piece { internal Transform Twin; internal MeshCollider Shape; internal FoamHold Hold; internal int Number; }
        readonly List<Piece> pieces=new();
        readonly Dictionary<Transform,FoamHold> homes=new();
        const float Round=4.5f;
        HomeField.View home;
        Task cast;
        Vector3 spot;
        float looked=-9;
        int used;

        internal void Homes(bool wanted)
        {
            var near=game.Home?.Near;
            var view=wanted && game.Outside && near?.Count>0 && near[0].Root && near[0].Awake ? near[0] : null;
            if(view==null) { if(home!=null) Leave(0); home=null; return; }
            if(cast==null)
            {
                Room();
                var meshes=new List<EntityId>();
                foreach(HomeParts.Part part in Enum.GetValues(typeof(HomeParts.Part)))
                    if(Shape(part) is Mesh mesh) meshes.Add(mesh.GetEntityId());
                cast=Task.Run(() => { foreach(var id in meshes) Physics.BakeMesh(id,false,Cooking); });
            }
            if(!cast.IsCompleted) return;
            var eye=game.eyes.transform.position;
            if(view!=home || Time.time>looked+.5f || (eye-spot).sqrMagnitude>1)
            {
                (home,looked,spot)=(view,Time.time,eye);
                int n=0;
                for(int i=0;i<view.Pieces.Count;i++)
                {
                    var piece=view.Pieces[i];
                    if((view.Root.TransformPoint(piece.Centre)-eye).magnitude>Round+piece.Radius || view.Rising.ContainsKey(piece.Key) || Shape(piece.Part) is not Mesh mesh) continue;
                    if(n==pieces.Count)
                    {
                        var go=new GameObject("Home piece") { hideFlags=HideFlags.DontSave };
                        SceneManager.MoveGameObjectToScene(go,scene);
                        var shape=go.AddComponent<MeshCollider>();
                        shape.cookingOptions=Cooking;
                        pieces.Add(new Piece { Twin=go.transform, Shape=shape });
                    }
                    var p=pieces[n++];
                    if(!p.Twin.gameObject.activeSelf) p.Twin.gameObject.SetActive(true);
                    if(p.Shape.sharedMesh!=mesh) p.Shape.sharedMesh=mesh;
                    p.Number=i;
                    p.Hold=new FoamHold(view.Shell.transform);
                    foreach(var door in view.Doors)
                        for(int k=0;k<4;k++) if(door.Pieces[k]==i && door.Leaves[k&1]) p.Hold=new FoamHold(door.Leaves[k&1].transform,door.Leaves[k&1]);
                    homes[p.Twin]=p.Hold;
                }
                Leave(n);
            }
            // The ground under a home slides with the world, and its doors slide in it.
            bool any=false;
            for(int i=0;i<used;i++)
            {
                var p=pieces[i];
                if(p.Number>=view.Pieces.Count) continue;
                var pose=view.Root.localToWorldMatrix*view.Pieces[p.Number].Pose;
                Vector3 x=pose.GetColumn(0), y=pose.GetColumn(1), z=pose.GetColumn(2), at=pose.GetColumn(3);
                var turn=Quaternion.LookRotation(z,y);
                var size=new Vector3(x.magnitude*Sign(pose.determinant),y.magnitude,z.magnitude);
                if(p.Twin.position==at && p.Twin.rotation==turn && p.Twin.localScale==size) continue;
                p.Twin.SetPositionAndRotation(at,turn);
                p.Twin.localScale=size;
                any=true;
            }
            if(any) Physics.SyncTransforms();
        }

        static Mesh Shape(HomeParts.Part part) => part!=HomeParts.Part.FieldGlow && HomeParts.Drawing(part).mesh is Mesh mesh && mesh && mesh.isReadable ? mesh : null;

        void Leave(int first)
        {
            for(int i=first;i<pieces.Count;i++) if(pieces[i].Twin && pieces[i].Twin.gameObject.activeSelf) pieces[i].Twin.gameObject.SetActive(false);
            used=first;
        }

        internal bool Aboard(Collider what) => what && twins.TryGetValue(what.transform,out var node) && !node.Thing;
        internal bool Home(Collider what) => what && homes.ContainsKey(what.transform);

        // A saved contact can arrive before a pilot takes out the can and the cell's faces are baked.
        // Test just the surface at the recorded point. A longer ray can hit the cabinet behind a grip.
        internal bool HomeCell(Vector3 at,Vector3 up,out FoamHold hold)
        {
            hold=default;
            if(game.Home?.Near is not { Count:>0 } views) return false;
            for(int i=0;i<views.Count;i++)
            foreach(var (socket,_,_) in views[i].Sockets)
            {
                var root=socket.Body;
                if(!root || !root.gameObject.activeInHierarchy || (root.position-at).sqrMagnitude>.25f*.25f) continue;
                // Allow for the quantized stand-off and the private faces' transform tolerance.
                const float margin=.002f;
                var ray=new Ray(at+up*margin,-up);
                if(things.Contains(root))
                {
                    if(Cast(ray.origin,ray.direction,2*margin,out var hit) && Of(hit.collider,out var face) &&
                        face.Body && face.Body.IsChildOf(root)) { hold=face; return true; }
                    continue;
                }
                if(CellPart(root,ray,2*margin) is Transform part) { hold=new(part); return true; }
            }
            return false;
        }

        // Before the can is equipped, test the shared meshes in their own local metres.
        // One collider in the private scene serves all contacts, without adding a solid to the socket.
        MeshCollider cellProbe;
        Transform CellPart(Transform root,Ray ray,float reach)
        {
            if(!cellProbe)
            {
                Room();
                var probe=new GameObject("Cell contact") { hideFlags=HideFlags.DontSave };
                SceneManager.MoveGameObjectToScene(probe,scene);
                cellProbe=probe.AddComponent<MeshCollider>();
                cellProbe.cookingOptions=Cooking;
            }
            try
            {
                cellProbe.enabled=true;
                foreach(var part in root.GetComponentsInChildren<MeshFilter>())
                {
                    if(!part.sharedMesh || !part.sharedMesh.isReadable) continue;
                    var local=new Ray(part.transform.InverseTransformPoint(ray.origin),part.transform.InverseTransformDirection(ray.direction));
                    if(part.sharedMesh.bounds.SqrDistance(local.origin)>reach*reach) continue;
                    cellProbe.sharedMesh=part.sharedMesh;
                    if(cellProbe.Raycast(local,out _,reach)) return part.transform;
                }
                return null;
            }
            finally { cellProbe.enabled=false; cellProbe.sharedMesh=null; }
        }

        internal bool Of(Collider what,out FoamHold hold)
        {
            hold=default;
            if(!what) return false;
            if(homes.TryGetValue(what.transform,out hold)) return true;
            if(!twins.TryGetValue(what.transform,out var node)) return false;
            hold=node.Hold;
            return true;
        }

        // The furnace box shares a shell with the floor. Ignore only its
        // triangles, and only once the furnace faces are ready.
        internal bool Encloses(in RaycastHit hit)
        {
            if(home!=null && hit.collider==home.Shell && hit.triangleIndex>=0 &&
                game.Home.Struck(hit,out var view,out _,out var fitting) && view.Stoves.TryGetValue(fitting,out var stove))
                return things.Contains(stove.root);
            return Encloses(hit.collider);
        }

        // The box round a vehicle or a machine. All of that is drawn here.
        internal bool Encloses(Collider what)
        {
            if(things.Count>0 && what) for(var t=what.transform;t;t=t.parent) if(things.Contains(t)) return true;
            return false;
        }

        // A guard stops feet even where there is no wall. Once the ship is
        // baked, a miss on its actual faces means the spray went through.
        internal bool WalkingOnly(Collider what) => model &&
            (model.Rig?.Guard(what.transform)==true || Ready && walls && what.transform.IsChildOf(walls));

        // A box of the hull or of a part that is drawn here as well.
        internal bool Covers(Collider what)
        {
            if(!what) return false;
            if(home!=null && used>0 && what.transform.parent==home.Root)
            {
                if(what==home.Shell) return true;
                foreach(var door in home.Doors) if(what==door.Leaves[0] || what==door.Leaves[1]) return true;
                return false;
            }
            if(!Ready) return false;
            if(Encloses(what)) return true;
            if(game.Outside) return false;
            if(what==game.seal) return true;
            for(var t=what.transform;t;t=t.parent)
                if(t==walls || t!=model.transform && sources.ContainsKey(t)) return true;
            return false;
        }

        // The walking box encloses the grip and the air beneath it.
        // Keep that box for movement and use its drawn twin for small things.
        MeshCollider CaseFace(Collider box)
        {
            if(!Ready || box is not BoxCollider || !sources.TryGetValue(box.transform,out var node) || !node.Thing) return null;
            foreach(var shape in node.Shapes)
                if(shape is MeshCollider mesh && FreightCase.IsCase(mesh.sharedMesh)) return mesh;
            return null;
        }

        internal bool Refine(Ray ray,float far,ref RaycastHit hit)
        {
            var face=CaseFace(hit.collider);
            if(!face) return true;
            Sync();
            return face.Raycast(ray,out hit,far);
        }

        // A full buffer may omit even the nearest obstacle.
        internal static int Obstacles(Ray ray,float far,int mask,ref RaycastHit[] buffer)
        {
            int count;
            while((count=Physics.RaycastNonAlloc(ray,buffer,far,mask,QueryTriggerInteraction.Ignore))==buffer.Length)
                Array.Resize(ref buffer,buffer.Length*2);
            return count;
        }

        internal static bool Contact(Expedition game,Ray ray,float far,out RaycastHit hit)
        {
            const int mask=Physics.DefaultRaycastLayers;
            if(!Physics.Raycast(ray,out hit,far,mask,QueryTriggerInteraction.Ignore)) return false;
            var drawn=game.Foam?.Drawn;
            if(drawn==null || !drawn.CaseFace(hit.collider)) return true;
            // Something else may be nearer than the grip, or seen through it.
            int count=Obstacles(ray,far,mask,ref drawn.hits);
            hit=default;
            for(int i=0;i<count;i++)
            {
                var other=drawn.hits[i];
                if(other.distance>far || !drawn.Refine(ray,far,ref other)) continue;
                hit=other;
                far=hit.distance;
            }
            return hit.collider;
        }

        // Both sides of every face stop it. Many panels have only one.
        int Rays(Vector3 from,Vector3 way,float far,float radius)
        {
            bool was=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            int n=radius>0 ? room.SphereCast(from,radius,way,hits,far,Physics.AllLayers,QueryTriggerInteraction.Ignore) : room.Raycast(from,way,hits,far,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            Physics.queriesHitBackfaces=was;
            return n;
        }

        internal bool Cast(Vector3 from,Vector3 way,float far,out RaycastHit hit)
        {
            hit=default;
            if(!Ready && used==0) return false;
            Sync();
            bool was=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            bool met=room.Raycast(from,way,out hit,far,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            Physics.queriesHitBackfaces=was;
            if(met && Vector3.Dot(hit.normal,way)>0) hit.normal=-hit.normal;
            return met;
        }

        readonly Collider[] near=new Collider[4];
        internal bool Touches(Vector3 at,float radius,out FoamHold hold)
        {
            hold=default;
            Sync();
            return room.OverlapSphere(at,radius,near,Physics.AllLayers,QueryTriggerInteraction.Ignore)>0 && Of(near[0],out hold);
        }

        // Whether something as large as this runs into a face on its way. What it touches
        // from the start does not count. Only looks at one body, or at all but the one it rides.
        internal bool Meets(Vector3 from,Vector3 to,float radius,Transform rides,Node only=null)
        {
            var way=to-from;
            float far=way.magnitude;
            if(!Ready || far<1e-5f) return false;
            int n=Rays(from,way/far,far,radius);
            for(int i=0;i<n;i++)
                if(hits[i].distance>0 && twins.TryGetValue(hits[i].collider.transform,out var node) && (only!=null ? node==only : !rides || node.Hold.Body!=rides)) return true;
            return false;
        }

        internal static bool Near(Node node,in Bounds reach)
        {
            foreach(var shape in node.Shapes) if(shape.bounds.Intersects(reach)) return true;
            return false;
        }

        public void Dispose()
        {
            Clear();
            try { cast?.Wait(); } catch(AggregateException) { }
            if(scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
        }
    }
}
