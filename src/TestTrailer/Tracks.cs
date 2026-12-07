using System;
using System.Collections.Generic;
using System.Text;
using Il2Cpp;
using Il2CppVehiclePhysics;
using MelonLoader;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace TestTrailer
{
    // Wheel tracks in mud and snow (spec 21). The game draws them with MicroSplat Trax: each car wheel's
    // WheelTransformUpdater carries a `traxColliderGameObject` (switched on after `traxActivateDelay`, placed by its native
    // UpdateTraxCollider), and the scene's TraxManager (SceneReferences.Instance.TraxManager) gathers such objects – most
    // likely by rendering them with a camera of its own on the DeformTerrain layer. Our wheel copies strip everything but
    // their meshes, so they carried none. At hitching the car's rear-left one is probed and logged, and each trailer wheel
    // gets a copy of it: its scripts taken off, its meshes, renderers and colliders kept (every collider made a trigger,
    // so it never pushes anything), its layer kept, scaled by 0.40 / the car's wheel's radius, placed every frame at the
    // wheel's contact with the car's own turn of it relative to the car, on while that wheel is on the ground and the
    // trailer rolls (after the car's own activation delay once hitched), off in the air, standing or parked.
    internal sealed class Tracks
    {
        private static readonly HashSet<string> Keep = new()
        {
            "Transform", "MeshFilter", "MeshRenderer", "SkinnedMeshRenderer", "LODGroup",
            "BoxCollider", "SphereCollider", "CapsuleCollider", "MeshCollider",
        };
        private const float Rolling = 0.1f;

        private readonly List<(Wheel wheel, GameObject copy)> _copies = new();
        private Quaternion _turn = Quaternion.identity;
        // the car's trax object's place relative to its drawn wheel's middle, in the car's frame, scaled to our wheel
        private N3 _offset;
        private static readonly HashSet<IntPtr> Probed = new();
        private float _delay;
        public string How = "none";
        public int Pressing { get; private set; }

        // The probe and the copies; null with why when the car has no trax object
        public static Tracks Make(Transform carRoot, Measure.CarWheels carWheels, Wheel[] wheels, Transform look, float scale, out string how)
        {
            how = "none";
            try
            {
                var updater = carWheels.LeftUpdater ?? carWheels.RightUpdater;
                var source = updater != null ? updater.traxColliderGameObject : null;
                // probed once per car
                bool probe = Probed.Add(carRoot.Pointer);
                if (source == null)
                {
                    how = updater == null ? "none: the car's wheel has no WheelTransformUpdater" : "none: the car's wheel has no traxColliderGameObject";
                    if (probe)
                        Probe(null, updater, carWheels, carRoot);
                    return null;
                }
                if (probe)
                    Probe(source, updater, carWheels, carRoot);
                var tracks = new Tracks();
                try
                {
                    tracks._delay = updater.traxActivateDelay;
                }
                catch (Exception)
                {
                    tracks._delay = 0f;
                }
                // its turn relative to the car, kept on the trailer; its place relative to the car's drawn wheel (the left
                // one's middle), in the car's frame, scaled to ours
                tracks._turn = Quaternion.Inverse(carRoot.rotation) * source.transform.rotation;
                var hub = carWheels.LeftLook != null ? carWheels.LeftLook.position : (carWheels.Left != null ? carWheels.Left.transform.position : source.transform.position);
                tracks._offset = Rig.N(carRoot.InverseTransformDirection(source.transform.position - hub)) * scale;
                // renderable (Trax most likely draws it with its camera): the copies' colliders off, so no game script's
                // trigger ever sees them; colliders only: kept as triggers on its own layer
                bool renderable = source.GetComponentInChildren<Renderer>(true) != null || source.GetComponentInChildren<MeshFilter>(true) != null;
                int triggers = 0, disabled = 0, stripped = 0, dropped = 0;
                foreach (var wheel in wheels)
                {
                    var shell = new GameObject("TestTrailer trax " + wheel.Name);
                    shell.layer = look.gameObject.layer;
                    shell.SetActive(false);
                    shell.transform.SetParent(look, false);
                    var made = Object.Instantiate(source, shell.transform, false);
                    var copy = made != null ? made.TryCast<GameObject>() : null;
                    if (copy == null)
                    {
                        Object.Destroy(shell);
                        continue;
                    }
                    copy.name = source.name;
                    copy.layer = source.layer;
                    // stripped in order: scripts, then joints, then bodies (a joint wants its body), each on its own
                    stripped += Strip<MonoBehaviour>(copy);
                    stripped += Strip<Joint>(copy);
                    stripped += Strip<Rigidbody>(copy);
                    string left = null;
                    foreach (var component in copy.GetComponentsInChildren<Component>(true))
                    {
                        if (component == null)
                            continue;
                        string type = component.GetIl2CppType().Name;
                        if (!Keep.Contains(type))
                        {
                            left = type;
                            break;
                        }
                        var collider = component.TryCast<Collider>();
                        if (collider != null)
                        {
                            if (renderable)
                            {
                                collider.enabled = false;
                                disabled++;
                            }
                            else
                            {
                                collider.isTrigger = true;
                                triggers++;
                            }
                        }
                    }
                    if (left != null)
                    {
                        // something not stripped: this copy goes
                        dropped++;
                        MelonLogger.Msg($"Test Trailer: tracks: the copy for the {wheel.Name} wheel dropped – a '{left}' could not be taken off it");
                        Object.Destroy(shell);
                        continue;
                    }
                    copy.SetActive(true);
                    var s = source.transform.lossyScale;
                    copy.transform.localPosition = Vector3.zero;
                    copy.transform.localRotation = Quaternion.identity;
                    copy.transform.localScale = new Vector3(Math.Abs(s.x) * scale, Math.Abs(s.y) * scale, Math.Abs(s.z) * scale);
                    tracks._copies.Add((wheel, shell));
                }
                var parts = new List<string>();
                foreach (var component in source.GetComponentsInChildren<Component>(true))
                    if (component != null)
                        parts.Add(component.GetIl2CppType().Name);
                how = $"the car's wheel trax object '{source.name}' ({string.Join(", ", parts)}) copied under {tracks._copies.Count} wheels{(dropped > 0 ? $" ({dropped} dropped)" : "")}, " +
                      $"scaled by {scale:0.000}, its layer {source.layer} '{LayerMask.LayerToName(source.layer)}', {stripped} scripts, joints and bodies taken off, " +
                      (renderable ? $"{disabled} colliders off (it is renderable: drawn, not touched)" : $"{triggers} colliders kept as triggers (nothing renderable)") +
                      $", placed at the car's offset from its wheel ×{scale:0.000} {Measure.F(tracks._offset)}, " +
                      $"active on the ground while rolling over {Rolling} m/s, after {tracks._delay:0.##} s once hitched";
                tracks.How = how;
                return tracks;
            }
            catch (Exception e)
            {
                how = $"none: the trax object not copied ({e.GetType().Name}: {e.Message})";
                return null;
            }
        }

        private static int Strip<T>(GameObject copy) where T : Component
        {
            int count = 0;
            foreach (var component in copy.GetComponentsInChildren<T>(true))
            {
                if (component == null)
                    continue;
                try
                {
                    Object.DestroyImmediate(component);
                    count++;
                }
                catch (Exception)
                {
                    // left: the check after says so
                }
            }
            return count;
        }

        // What the car's trax object is, and the TraxManager, logged once per car
        private static void Probe(GameObject source, WheelTransformUpdater updater, Measure.CarWheels carWheels, Transform carRoot)
        {
            var text = new StringBuilder();
            try
            {
                if (updater != null)
                {
                    float delay = 0f;
                    bool active = false;
                    try
                    {
                        delay = updater.traxActivateDelay;
                        active = updater.traxColliderActive;
                    }
                    catch (Exception)
                    {
                        // unread
                    }
                    text.Append($"the updater's traxActivateDelay {delay:0.##} s, traxColliderActive {active}");
                }
                if (source != null)
                {
                    var t = source.transform;
                    text.Append($"; '{source.name}' layer {source.layer} '{LayerMask.LayerToName(source.layer)}', active {source.activeSelf}/{source.activeInHierarchy}");
                    var wheel = carWheels.Left != null ? carWheels.Left.transform : null;
                    if (wheel != null)
                    {
                        var local = wheel.InverseTransformPoint(t.position);
                        var turn = (Quaternion.Inverse(wheel.rotation) * t.rotation).eulerAngles;
                        text.Append($"; relative to the wheel's collider '{wheel.name}': at {Measure.F(local)}, turned {Measure.F(turn)}");
                    }
                    var ground = carRoot.InverseTransformPoint(t.position);
                    text.Append($", in car space at {Measure.F(ground)}, scale {Measure.F(t.localScale)} (world {Measure.F(t.lossyScale)})");
                    foreach (var component in source.GetComponentsInChildren<Component>(true))
                    {
                        if (component == null)
                            continue;
                        string type = component.GetIl2CppType().Name;
                        text.Append($"; {type} on '{component.gameObject.name}'");
                        var box = component.TryCast<BoxCollider>();
                        if (box != null)
                            text.Append($" (box {Measure.F(box.size)} at {Measure.F(box.center)}, trigger {box.isTrigger})");
                        var sphere = component.TryCast<SphereCollider>();
                        if (sphere != null)
                            text.Append($" (sphere r {sphere.radius:0.###}, trigger {sphere.isTrigger})");
                        var capsule = component.TryCast<CapsuleCollider>();
                        if (capsule != null)
                            text.Append($" (capsule r {capsule.radius:0.###} h {capsule.height:0.###}, trigger {capsule.isTrigger})");
                        var meshCollider = component.TryCast<MeshCollider>();
                        if (meshCollider != null)
                            text.Append($" (mesh '{(meshCollider.sharedMesh != null ? meshCollider.sharedMesh.name : "none")}', trigger {meshCollider.isTrigger})");
                        var filter = component.TryCast<MeshFilter>();
                        if (filter != null && filter.sharedMesh != null)
                            text.Append($" (mesh '{filter.sharedMesh.name}', size {Measure.F(filter.sharedMesh.bounds.size)})");
                        var renderer = component.TryCast<Renderer>();
                        if (renderer != null)
                        {
                            var material = renderer.sharedMaterial;
                            text.Append($" (material '{(material != null ? material.name : "none")}', shader '{(material != null && material.shader != null ? material.shader.name : "none")}', " +
                                        $"world size {Measure.F(renderer.bounds.size)}, enabled {renderer.enabled})");
                        }
                    }
                }
                // the TraxManager: present, and the layers its camera draws, if it has one
                try
                {
                    var scene = SceneReferences.Instance;
                    var manager = scene != null ? scene.TraxManager : null;
                    if (manager == null)
                        text.Append("; no TraxManager in the scene");
                    else
                    {
                        text.Append($"; TraxManager '{manager.name}' ({manager.GetIl2CppType().Name}), enabled {manager.enabled}");
                        var camera = manager.GetComponentInChildren<Camera>(true);
                        if (camera != null)
                        {
                            var layers = new List<string>();
                            for (int i = 0; i < 32; i++)
                                if ((camera.cullingMask & (1 << i)) != 0)
                                    layers.Add($"{i} {LayerMask.LayerToName(i)}");
                            text.Append($", its camera '{camera.name}' draws layers {string.Join(", ", layers)} (orthographic {camera.orthographic}, size {camera.orthographicSize:0.#})");
                        }
                        else
                            text.Append(", no camera under it");
                    }
                }
                catch (Exception e)
                {
                    text.Append($"; the TraxManager unread ({e.Message})");
                }
                int deform = LayerMask.NameToLayer("DeformTerrain");
                if (deform >= 0)
                {
                    var meets = new List<string>();
                    for (int i = 0; i < 32; i++)
                        if (!string.IsNullOrEmpty(LayerMask.LayerToName(i)) && !Physics.GetIgnoreLayerCollision(deform, i))
                            meets.Add(LayerMask.LayerToName(i));
                    text.Append($"; the DeformTerrain layer ({deform}) collides with {(meets.Count > 0 ? string.Join(", ", meets) : "nothing")}");
                }
            }
            catch (Exception e)
            {
                text.Append($"; the probe stopped ({e.GetType().Name}: {e.Message})");
            }
            MelonLogger.Msg($"Test Trailer: tracks probe: {(text.Length > 0 ? text.ToString().TrimStart(';', ' ') : "nothing read")}");
        }

        // Every drawn frame: each copy at the car's offset from its wheel, from our wheel's middle (mirrored for a right
        // wheel), on while it presses (on the ground, rolling, the delay passed); grounded false: off
        public void Place(Transform look, Func<Wheel, bool> grounded, float speed, bool allowed)
        {
            int pressing = 0;
            foreach (var (wheel, shell) in _copies)
            {
                if (shell == null)
                    continue;
                bool on = allowed && speed >= Rolling && grounded(wheel);
                if (shell.activeSelf != on)
                    shell.SetActive(on);
                if (!on)
                    continue;
                pressing++;
                var offset = wheel.Mount.X < 0f ? _offset : new N3(-_offset.X, _offset.Y, _offset.Z);
                shell.transform.localPosition = Rig.U(wheel.Hub + offset);
                shell.transform.rotation = look.rotation * _turn;
            }
            Pressing = pressing;
        }

        public bool Delayed(double since) => since >= _delay;

        public void Off()
        {
            foreach (var (_, shell) in _copies)
                if (shell != null && shell.activeSelf)
                    shell.SetActive(false);
            Pressing = 0;
        }
    }
}
