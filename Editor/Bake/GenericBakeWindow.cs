using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace SillBill.PandaMotionRelay.Editor
{
    public sealed class GenericBakeWindow : EditorWindow
    {
        private PlayableDirector director;
        private PlayableDirector evaluationDirector;
        private int trackIndex;
        [SerializeField] private BakeSpace bakeSpace = BakeSpace.Local;
        [SerializeField] private float optimalReduction;
        [SerializeField] private bool sampleCutNeighborhood = true;
        [SerializeField] private bool bakeBlendShapes;
        [SerializeField] private bool restoreBlendShapeBaseline = true;

        [MenuItem("Tools/Panda Motion Relay/Bake Humanoid to Generic")]
        public static void Open()
        {
            var window = GetWindow<GenericBakeWindow>("Panda Motion Relay Bake");
            if (Selection.activeGameObject != null) window.director = Selection.activeGameObject.GetComponent<PlayableDirector>();
        }

        public static string LoadedPackageVersion => UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(GenericBakeWindow).Assembly)?.version ?? "unknown";

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                EditorGUILayout.LabelField("Panda Motion Relay " + LoadedPackageVersion, EditorStyles.miniLabel, GUILayout.Width(245));
            }
            director = (PlayableDirector)EditorGUILayout.ObjectField(new GUIContent("Relay Director", "転送設定がある側：Motion Relay Trackを持つTimelineのDirector"), director, typeof(PlayableDirector), true);
            evaluationDirector = (PlayableDirector)EditorGUILayout.ObjectField(new GUIContent("Evaluation Director", "全体をまとめて動かす側：Character / Propを評価するMaster。単一Timelineなら空欄"), evaluationDirector, typeof(PlayableDirector), true);
            if (evaluationDirector == null)
                EditorGUILayout.HelpBox("転送設定がある側をRelay Directorへ指定します。単一TimelineならEvaluation Directorは空欄。Character / Propが別Timelineなら全体を動かすMasterを指定します。", MessageType.Info);
            var modes = new[] { BakeSpace.Local, BakeSpace.World, BakeSpace.Global };
            var labels = new[] { new GUIContent("Local — Use Existing Parent", "元の親階層・Root Motionを再生時にも使用します。"),
                new GUIContent("World — Record Motion to Root", "親階層やConstraint評価後のTarget最終World動作を、独立モデルのAnimator Rootへ記録します。"),
                new GUIContent("World — Consolidate Motion to Hips", "親階層やRoot MotionをHipsへ集約します。従来のGlobalと同じ方式です。") };
            int selected = Mathf.Max(0, Array.IndexOf(modes, bakeSpace));
            selected = EditorGUILayout.Popup(new GUIContent("Bake Mode", "再生先の階層と、全体移動の記録先を選びます。"), selected, labels);
            bakeSpace = modes[selected];
            EditorGUILayout.HelpBox(labels[selected].tooltip + (bakeSpace != BakeSpace.Local ? " 再生先のRoot配置は位置0・回転0。Characterの一定World Scaleと内部Skeletonを開始Frameに合わせ、元の親やConstraintを重ねません。全範囲の検証が完了してからClipを保存します。" : "") + (bakeSpace == BakeSpace.World ? " Timeline再生ではRemove Start OffsetをOFFにします。" : ""), MessageType.Info);
            var timeline = director != null ? director.playableAsset as TimelineAsset : null;
            var tracks = timeline != null ? timeline.GetOutputTracks().OfType<MotionRelayTrack>().ToArray() : Array.Empty<MotionRelayTrack>();
            if (tracks.Length == 0) { EditorGUILayout.HelpBox("Select a Director with a Motion Relay Track.", MessageType.Info); return; }
            trackIndex = Mathf.Clamp(trackIndex, 0, tracks.Length - 1);
            trackIndex = EditorGUILayout.Popup(new GUIContent("Relay Track", "Humanoid TargetへBindingした身体側Trackを選びます。Root-only Animator Trackは対象外です。"), trackIndex, tracks.Select(t => new GUIContent(t.name)).ToArray());
            var selectedTrack = tracks[trackIndex];
            var settings = new SerializedObject(selectedTrack);
            settings.Update();
            EditorGUILayout.PropertyField(settings.FindProperty("closeUnrepresentableMicroGaps"),
                new GUIContent("Close Micro Gaps", "10 µs以下で、Bakeのfloatキー時刻が衝突するGapだけを補正。後続Clip開始まで前Sourceを継続します。Previewにも適用されます。"));
            settings.ApplyModifiedProperties();
            if (selectedTrack.closeUnrepresentableMicroGaps)
            {
                var clips = selectedTrack.GetClips().OrderBy(c => c.start).ToArray();
                for (int i = 1; i < clips.Length; i++)
                    if (MotionRelayEvaluation.IsUnrepresentableMicroGap(clips[i - 1], clips[i], clips[0].start))
                        EditorGUILayout.HelpBox(FormattableString.Invariant(
                            $"'{clips[i - 1].displayName}' → '{clips[i].displayName}': Gap {(clips[i].start - clips[i - 1].end) * 1e6:F6} µs。切替 {clips[i].start:R} s。Preview/Bakeとも前Sourceをこの時刻まで継続します。"), MessageType.Warning);
            }
            EditorGUILayout.HelpBox("全ClipのDriverは、使用区間外も本体・親・Animatorを有効にします。Activation Trackをミュートし、隠す場合はRendererのみOFFにしてください。", MessageType.Info);
            sampleCutNeighborhood = EditorGUILayout.Toggle(new GUIContent("Sample Motion Near Cuts", "Timeline FPSの1/4間隔で切替前後1fを局所採録。直前1f全体の保持を避けます。標準再生の厳密なfloat境界精度を保証する機能ではありません。"), sampleCutNeighborhood);
            bakeBlendShapes = EditorGUILayout.Toggle(new GUIContent("Include BlendShapes", "SourceとTargetのRenderer相対Path・BlendShape名を完全一致で転送し、身体と同じClipへ記録。Gapでは直前Weightを保持。表情曲線は全サンプルを残します。"), bakeBlendShapes);
            if (bakeBlendShapes)
                restoreBlendShapeBaseline = EditorGUILayout.Toggle(new GUIContent("Restore Initial Weights", "Play開始直前の実際のSource初期Weightを使用してGraphを再構築します。全0化はしません。再生後の連続Bake向け。終了・取消時は作業前の公開状態を復元。初期状態を変える場合はPlay Modeを入り直してください。"), restoreBlendShapeBaseline);
            optimalReduction = EditorGUILayout.Slider(new GUIContent("Optimal Reduction",
                "0 keeps every sampled key. At 1, allow up to 0.0001 position units and 0.05 degrees per bone at sampled times. Exact cuts are preserved."),
                optimalReduction, 0f, 1f);
            EditorGUILayout.HelpBox("Generic bake for this Humanoid target. Mapped bones only; no scale or secondary-bone curves. Samples at the Timeline frame rate across the Relay Clip range.", MessageType.Info);
            if (!Application.isPlaying || EditorApplication.isPaused)
                EditorGUILayout.HelpBox("Enter unpaused Play Mode before baking so animation and native constraints can evaluate. The Director and scene transforms are restored after baking.", MessageType.Info);
            using (new EditorGUI.DisabledScope(!Application.isPlaying || EditorApplication.isPaused || HumanoidGenericBaker.IsBaking))
                if (GUILayout.Button("Bake to New Animation Clip"))
                {
                    string path = EditorUtility.SaveFilePanelInProject("Save Generic Bake", "PandaMotionRelay_Baked", "anim", "Choose a new asset path.");
                    if (string.IsNullOrEmpty(path)) return;
                    var request = new GenericBakeRequest
                    {
                        director = director, evaluationDirector = evaluationDirector, track = selectedTrack,
                        outputPath = path, bakeSpace = bakeSpace, optimalReduction = optimalReduction,
                        sampleCutNeighborhood = sampleCutNeighborhood, bakeBlendShapes = bakeBlendShapes,
                        restoreBlendShapeBaseline = bakeBlendShapes && restoreBlendShapeBaseline
                    };
                    try { GenericBakeRunner.StartBake(request); }
                    catch (Exception exception) { EditorUtility.DisplayDialog("Bake could not start", exception.Message, "OK"); }
                }
        }
    }

    [AddComponentMenu("")]
    public sealed class GenericBakeRunner : MonoBehaviour
    {
        private IEnumerator operation;
        private bool canceled;

        public static void StartBake(GenericBakeRequest request)
        {
            HumanoidGenericBaker.Validate(request);
            if (!Application.isPlaying || EditorApplication.isPaused || HumanoidGenericBaker.IsBaking)
                throw new InvalidOperationException("Enter unpaused Play Mode and wait for any current bake to finish.");
            var host = new GameObject("Panda Motion Relay Bake") { hideFlags = HideFlags.HideAndDontSave };
            var runner = host.AddComponent<GenericBakeRunner>();
            request.cancel = () => runner.canceled;
            request.progress = value => runner.canceled |= EditorUtility.DisplayCancelableProgressBar("Panda Motion Relay Bake", "Sampling evaluated target pose", value);
            request.reductionProgress = value => runner.canceled |= EditorUtility.DisplayCancelableProgressBar("Panda Motion Relay Bake", "Reducing animation keys", value);
            request.validationProgress = value => runner.canceled |= EditorUtility.DisplayCancelableProgressBar("Panda Motion Relay Bake", "World → Root: 全範囲のScale / Translationを検証中", value);
            request.writeProgress = value => runner.canceled |= EditorUtility.DisplayCancelableProgressBar("Panda Motion Relay Bake", "Writing body and expression curves", value);
            runner.operation = HumanoidGenericBaker.Bake(request, clip => { Selection.activeObject = clip; EditorGUIUtility.PingObject(clip); });
            runner.StartCoroutine(runner.Run());
        }

        private IEnumerator Run()
        {
            while (operation != null)
            {
                bool more;
                try { more = operation.MoveNext(); }
                catch (Exception exception)
                {
                    if (!(exception is OperationCanceledException)) Debug.LogException(exception);
                    break;
                }
                if (!more) break;
                yield return operation.Current;
            }
            Cleanup();
            Destroy(gameObject);
        }

        private void OnDisable() { Cleanup(); }
        private void Cleanup()
        {
            (operation as IDisposable)?.Dispose();
            operation = null;
            EditorUtility.ClearProgressBar();
        }
    }
}
