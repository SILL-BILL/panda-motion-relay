using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SillBill.PandaMotionRelay.Editor
{
    /// <summary>Editor bake-only, exact relative-path/name transfer. Never infers a mapping from indices.</summary>
    internal sealed class BlendShapeBakeChannels
    {
        private sealed class Channel
        {
            public SkinnedMeshRenderer Target;
            public string Path, Name;
            public int Index;
            public float Held;
            public readonly List<Keyframe> Keys = new List<Keyframe>();
        }
        private sealed class SourceChannel { public SkinnedMeshRenderer Renderer; public int Index; }
        private readonly List<Channel> channels = new List<Channel>();
        private readonly Dictionary<Animator, SourceChannel[]> sources = new Dictionary<Animator, SourceChannel[]>();
        public int CurveCount => channels.Count;
        internal IEnumerable<BlendShapeSourceBinding> SourceBindings => sources.Values.SelectMany(map => map).Select(c => new BlendShapeSourceBinding { Renderer = c.Renderer, Index = c.Index });

        public BlendShapeBakeChannels(Animator target, IEnumerable<Animator> drivers)
        {
            var targetMeshes = Meshes(target);
            foreach (var pair in targetMeshes.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var mesh = pair.Value.sharedMesh;
                var names = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    string name = mesh.GetBlendShapeName(i);
                    if (string.IsNullOrEmpty(name) || !names.Add(name))
                        throw new ArgumentException("BlendShape names must be non-empty and unique: " + pair.Key);
                    channels.Add(new Channel { Target = pair.Value, Path = pair.Key, Name = name, Index = i, Held = pair.Value.GetBlendShapeWeight(i) });
                }
            }
            foreach (var source in drivers.Distinct())
            {
                var meshes = Meshes(source);
                var map = new SourceChannel[channels.Count];
                for (int i = 0; i < channels.Count; i++)
                {
                    var channel = channels[i];
                    if (!meshes.TryGetValue(channel.Path, out var renderer))
                        throw new ArgumentException("Missing Source BlendShape Renderer: " + source.name + "/" + channel.Path);
                    int index = renderer.sharedMesh.GetBlendShapeIndex(channel.Name);
                    if (index < 0 || Enumerable.Range(0, renderer.sharedMesh.blendShapeCount).Count(j => renderer.sharedMesh.GetBlendShapeName(j) == channel.Name) != 1)
                        throw new ArgumentException("Source must contain one exact BlendShape name: " + source.name + "/" + channel.Path + ": " + channel.Name);
                    map[i] = new SourceChannel { Renderer = renderer, Index = index };
                }
                sources.Add(source, map);
            }
        }

        private static Dictionary<string, SkinnedMeshRenderer> Meshes(Animator animator)
        {
            var result = new Dictionary<string, SkinnedMeshRenderer>(StringComparer.Ordinal);
            foreach (var renderer in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // A nested Animator is a separate animation root, not a relative binding of this character.
                if (renderer.GetComponentInParent<Animator>(true) != animator || renderer.sharedMesh == null || renderer.sharedMesh.blendShapeCount == 0) continue;
                string path = AnimationUtility.CalculateTransformPath(renderer.transform, animator.transform);
                if (result.ContainsKey(path)) throw new ArgumentException("Multiple BlendShape Renderers share a binding path: " + animator.name + "/" + path);
                result.Add(path, renderer);
            }
            return result;
        }

        public void TransferAndSample(Animator source, float time)
        {
            SourceChannel[] map = null;
            if (source != null && !sources.TryGetValue(source, out map)) throw new InvalidOperationException("Unplanned BlendShape Source.");
            for (int i = 0; i < channels.Count; i++)
            {
                var channel = channels[i];
                if (map != null) channel.Held = map[i].Renderer.GetBlendShapeWeight(map[i].Index);
                // The Target Animator may have reset Face defaults in this Evaluate, including during a Gap.
                channel.Target.SetBlendShapeWeight(channel.Index, channel.Held);
                channel.Keys.Add(new Keyframe(time, channel.Target.GetBlendShapeWeight(channel.Index)));
            }
        }

        public IEnumerable Write(AnimationClip clip, int bodyChannels, Action<float> progress)
        {
            for (int i = 0; i < channels.Count; i++)
            {
                progress?.Invoke((float)(bodyChannels + i) / (bodyChannels + channels.Count));
                var channel = channels[i];
                var curve = new AnimationCurve(channel.Keys.ToArray());
                for (int k = 0; k < curve.length; k++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.Linear);
                }
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(channel.Path, typeof(SkinnedMeshRenderer), "blendShape." + channel.Name), curve);
                yield return null;
            }
        }
    }
}
