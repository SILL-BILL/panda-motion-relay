using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SillBill.PandaMotionRelay.Editor
{
    internal struct BlendShapeSourceBinding
    {
        public SkinnedMeshRenderer Renderer;
        public int Index;
    }

    /// <summary>Editor Play Mode entry values, never an assumed all-zero expression pose.</summary>
    [InitializeOnLoad]
    internal sealed class BakeExpressionBaseline
    {
        [Serializable] private sealed class Entry
        {
            public string key, mesh;
            public string[] names;
            public float[] weights;
        }
        [Serializable] private sealed class Data
        {
            public string error;
            public List<Entry> entries = new List<Entry>();
        }
        private sealed class Channel
        {
            public SkinnedMeshRenderer renderer;
            public int index;
            public float value;
        }
        private static string SessionKey => "SillBill.PMR.ExpressionBaseline.1:" + Application.dataPath;
        private readonly List<Channel> channels = new List<Channel>();

        static BakeExpressionBaseline()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode)
                {
                    var renderers = new List<SkinnedMeshRenderer>();
                    for (int i = 0; i < SceneManager.sceneCount; i++)
                    {
                        var scene = SceneManager.GetSceneAt(i);
                        if (!scene.isLoaded) continue;
                        foreach (var root in scene.GetRootGameObjects())
                            if ((root.hideFlags & HideFlags.DontSave) == 0)
                                renderers.AddRange(root.GetComponentsInChildren<SkinnedMeshRenderer>(true));
                    }
                    Capture(renderers);
                }
                else if (state == PlayModeStateChange.EnteredEditMode)
                    SessionState.EraseString(SessionKey);
            };
        }

        // Also used by generated, local test rigs before their first animation evaluation.
        internal static void Capture(IEnumerable<SkinnedMeshRenderer> renderers)
        {
            var data = new Data();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var renderer in renderers.Distinct())
            {
                var mesh = renderer != null ? renderer.sharedMesh : null;
                if (mesh == null || mesh.blendShapeCount == 0) continue;
                string key = Key(renderer);
                if (!keys.Add(key))
                {
                    data.error = "Expression baseline has ambiguous scene instances. Use unique scene instances before entering Play Mode.";
                    break;
                }
                data.entries.Add(new Entry
                {
                    key = key, mesh = MeshKey(mesh),
                    names = Enumerable.Range(0, mesh.blendShapeCount).Select(mesh.GetBlendShapeName).ToArray(),
                    weights = Enumerable.Range(0, mesh.blendShapeCount).Select(renderer.GetBlendShapeWeight).ToArray()
                });
            }
            SessionState.SetString(SessionKey, JsonUtility.ToJson(data));
        }

        internal BakeExpressionBaseline(IEnumerable<BlendShapeSourceBinding> bindings)
        {
            var requested = bindings.ToArray();
            if (requested.Length == 0) return;
            string json = SessionState.GetString(SessionKey, "");
            var data = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<Data>(json);
            if (data == null || !string.IsNullOrEmpty(data.error))
                throw new InvalidOperationException(data?.error ?? MissingMessage);
            var entries = data.entries.ToDictionary(e => e.key, StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            foreach (var binding in requested)
            {
                var renderer = binding.Renderer;
                var mesh = renderer != null ? renderer.sharedMesh : null;
                if (mesh == null || !entries.TryGetValue(Key(renderer), out var entry) ||
                    entry.mesh != MeshKey(mesh) || entry.weights.Length != mesh.blendShapeCount ||
                    entry.names.Length != mesh.blendShapeCount || binding.Index < 0 || binding.Index >= mesh.blendShapeCount ||
                    entry.names[binding.Index] != mesh.GetBlendShapeName(binding.Index))
                    throw new InvalidOperationException(MissingMessage);
                string id = renderer.GetInstanceID() + ":" + binding.Index;
                if (visited.Add(id)) channels.Add(new Channel { renderer = renderer, index = binding.Index, value = entry.weights[binding.Index] });
            }
        }

        internal bool HasChannels => channels.Count != 0;
        internal void RestoreValues()
        {
            foreach (var channel in channels)
            {
                if (channel.renderer == null) throw new InvalidOperationException("A Source Renderer was destroyed during bake.");
                channel.renderer.SetBlendShapeWeight(channel.index, channel.value);
            }
        }

        private const string MissingMessage = "The Play Mode BlendShape baseline is missing or its Source mesh/hierarchy changed. Exit Play Mode, set the intended initial weights, then enter Play Mode again. No output was saved.";
        private static string Key(SkinnedMeshRenderer renderer)
        {
            var hierarchy = new List<int>();
            for (var t = renderer.transform; t != null; t = t.parent) hierarchy.Add(t.GetSiblingIndex());
            hierarchy.Reverse();
            int component = Array.IndexOf(renderer.GetComponents<SkinnedMeshRenderer>(), renderer);
            return renderer.gameObject.scene.path + "|" + string.Join("/", hierarchy) + "|" + component;
        }
        private static string MeshKey(Mesh mesh)
        {
            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh, out string guid, out long id) && !string.IsNullOrEmpty(guid))
                return guid + ":" + id;
            return "runtime:" + mesh.GetInstanceID();
        }
    }
}
