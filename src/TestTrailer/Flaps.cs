using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;
using Object = UnityEngine.Object;

namespace TestTrailer
{
    // The car's own mud flaps on its trailer (spec 47): the variant the mechanic has fitted behind each rear wheel
    // (Parts/<Car>_CosmeticParts/Visual/Fender/Mudflap_RL and _RR: Mudflap_01 to 06, FlipFlopFlap, the fitted one active)
    // copied behind the trailer's, at the game's own size, whatever the car's corner is scaled to; none fitted, none here.
    // Looked at every 2 s. The copies have no joints, bodies or colliders: their bones are turned by FlapSwing.
    internal sealed class Flaps
    {
        private const double Every = 2.0;
        private const string Corners = "Visual/Fender/";
        private static readonly HashSet<string> Kept = new() { "Transform", "LODGroup", "MeshFilter", "MeshRenderer", "SkinnedMeshRenderer" };
        // the bones' places in the game's prefabs, the same on all 21 cars (its own 0.01-units)
        private static readonly Vector3 UpperRest = new(0f, -0.00034f, 0f), LowerRest = new(0f, 0.00137f, 0f);

        private sealed class Side
        {
            public string Corner, Other;        // the car's corner, and the other if it has not this one
            public N3 Hinge;                    // in the trailer's space
            public Transform Holder;
            public Transform Source;            // the variant worn
            public GameObject Copy;
            public Transform Upper, Lower;
            public SkinnedMeshRenderer[] Sources = Array.Empty<SkinnedMeshRenderer>(), Copies = Array.Empty<SkinnedMeshRenderer>();
            public readonly FlapSwing Swing = new();
        }

        private readonly Side[] _sides;
        private readonly MaterialPropertyBlock _block = new();
        private double _next;
        private string _said;
        private bool _broken;

        private Flaps(Transform look, N3 hinge)
        {
            _sides = new[]
            {
                new Side { Corner = "Mudflap_RL", Other = "Mudflap_RR", Hinge = new N3(-hinge.X, hinge.Y, hinge.Z) },
                new Side { Corner = "Mudflap_RR", Other = "Mudflap_RL", Hinge = hinge },
            };
            foreach (var side in _sides)
            {
                var holder = new GameObject("Mud flap " + (side.Hinge.X < 0f ? "left" : "right"));
                holder.layer = look.gameObject.layer;
                holder.transform.SetParent(look, false);
                holder.transform.localPosition = Rig.U(side.Hinge);
                side.Holder = holder.transform;
            }
        }

        public static Flaps Make(Transform look, Layout layout)
        {
            var place = layout.Preset.Model != null ? FlapPlace.Of(layout.Preset.Name) : null;
            return place.HasValue ? new Flaps(look, place.Value + new N3(0f, layout.FloorY, layout.Front)) : null;
        }

        // What the car wears now, every 2 s; a car that is gone leaves the trailer's as they are
        public void Follow(Transform carRoot, double now)
        {
            if (_broken || now < _next || carRoot == null)
                return;
            _next = now + Every;
            try
            {
                var cosmetic = Measure.CosmeticParts(carRoot);
                foreach (var side in _sides)
                {
                    var corner = cosmetic != null ? cosmetic.Find(Corners + side.Corner) ?? cosmetic.Find(Corners + side.Other) : null;
                    Wear(side, Fitted(corner));
                    Blocks(side);
                }
                Say(cosmetic);
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: mud flaps: no longer taken from the car ({e.GetType().Name}: {e.Message})");
            }
        }

        // The variant the corner shows, or null
        private static Transform Fitted(Transform corner)
        {
            for (int i = 0; corner != null && i < corner.childCount; i++)
            {
                var child = corner.GetChild(i);
                if (child.gameObject.activeSelf && child.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)
                    return child;
            }
            return null;
        }

        private static void Wear(Side side, Transform source)
        {
            if (source == null ? side.Copy == null : side.Copy != null && side.Source != null && side.Source.Pointer == source.Pointer)
                return;
            if (side.Copy != null)
                Object.Destroy(side.Copy);
            side.Copy = null;
            side.Source = null;
            side.Upper = side.Lower = null;
            side.Sources = side.Copies = Array.Empty<SkinnedMeshRenderer>();
            if (source == null)
                return;
            // made under a switched-off shell, so nothing of the car's wakes on it before it is taken off
            var shell = new GameObject("Copy");
            shell.layer = side.Holder.gameObject.layer;
            shell.SetActive(false);
            shell.transform.SetParent(side.Holder, false);
            side.Copy = shell;
            var made = Object.Instantiate(source.gameObject, shell.transform, false);
            var copy = made != null ? made.TryCast<GameObject>() : null;
            if (copy == null)
                throw new InvalidOperationException($"'{source.name}' not copied");
            copy.name = source.name;
            // the joints before the bodies they hold on to
            var all = copy.GetComponentsInChildren<Component>(true);
            foreach (bool joints in new[] { true, false })
                foreach (var component in all)
                {
                    if (component == null)
                        continue;
                    string type = component.GetIl2CppType().Name;
                    if (!Kept.Contains(type) && type.EndsWith("Joint", StringComparison.Ordinal) == joints)
                        Object.DestroyImmediate(component);
                }
            copy.SetActive(true);
            var t = copy.transform;
            t.localPosition = new Vector3(0f, 0f, 0f);
            t.localRotation = Rig.U(NQ.Identity);
            t.localScale = new Vector3(1f, 1f, 1f);
            side.Upper = Below(t, "MudflapBone");
            side.Lower = Below(t, "MudflapBone.001");
            if (side.Upper != null)
                side.Upper.localPosition = UpperRest;
            if (side.Lower != null)
                side.Lower.localPosition = LowerRest;
            side.Swing.Reset();
            Turn(side);
            side.Sources = source.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            side.Copies = copy.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            // shown whatever the car's are at this moment (a view from its cabin may hide them)
            foreach (var renderer in side.Copies)
            {
                renderer.enabled = true;
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }
            side.Source = source;
            shell.SetActive(true);
        }

        private static Transform Below(Transform t, string name)
        {
            if (t.name == name)
                return t;
            for (int i = 0; i < t.childCount; i++)
                if (Below(t.GetChild(i), name) is { } found)
                    return found;
            return null;
        }

        // The car's dirt and paint on them
        private void Blocks(Side side)
        {
            for (int i = 0; i < side.Sources.Length && i < side.Copies.Length; i++)
            {
                SkinnedMeshRenderer source = side.Sources[i], copy = side.Copies[i];
                if (source == null || copy == null)
                    continue;
                _block.Clear();
                source.GetPropertyBlock(_block);
                copy.SetPropertyBlock(_block);
                Material a = source.sharedMaterial, b = copy.sharedMaterial;
                if ((a == null ? IntPtr.Zero : a.Pointer) != (b == null ? IntPtr.Zero : b.Pointer))
                    copy.sharedMaterials = source.sharedMaterials;
            }
        }

        private void Say(Transform cosmetic)
        {
            string now = cosmetic == null ? "none (the car's cosmetic parts not found)"
                : string.Join(", ", _sides.Select(s => $"{(s.Hinge.X < 0f ? "left" : "right")} {(s.Source != null ? s.Source.name : "none fitted on the car")}" +
                                                       (s.Copy != null && (s.Upper == null || s.Lower == null) ? " (its bones not found: it does not swing)" : "")));
            if (now == _said)
                return;
            _said = now;
            MelonLogger.Msg($"Test Trailer: mud flaps: {now}");
        }

        // Every frame: where the trailer is drawn
        public void Move(N3 position, NQ rotation, float dt)
        {
            foreach (var side in _sides)
            {
                if (side.Copy == null || side.Upper == null || side.Lower == null)
                    continue;
                side.Swing.Move(position + N3.Transform(side.Hinge, rotation), rotation, dt);
                Turn(side);
            }
        }

        private static void Turn(Side side)
        {
            if (side.Upper != null)
                side.Upper.localRotation = Rig.U(FlapSwing.UpperBone(side.Swing.Upper));
            if (side.Lower != null)
                side.Lower.localRotation = Rig.U(FlapSwing.LowerBone(side.Swing.Lower));
        }
    }
}
