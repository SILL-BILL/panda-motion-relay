using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace PandaMotionRelay.HomeValidation
{
    // Offline conversion of measured forward post-simulation samples. Not a product Baker.
    public static class HomeClipBake
    {
        public static void Run()
        {
            string evidence = "Evidence/HomeSecondary/Acquisition/Buffered60";
            var tape = JsonUtility.FromJson<OCapture.Tape>(File.ReadAllText(evidence + "/tape.json"));
            var input = HomeInputs.Load();
            string path = OC.Folder + "/SecondaryCaptured.anim";
            if (File.Exists(path)) throw new InvalidOperationException("Use a fresh copy; never overwrite.");
            var samples = tape.samples.GroupBy(s => (float)s.t).Select(g => g.Last()).OrderBy(s => s.t).ToArray();
            if (samples.Length < 2 || tape.hairPaths.Length != 5) throw new InvalidOperationException("Invalid capture.");
            var clip = new AnimationClip { name = "SecondaryCaptured", frameRate = input.bodyFaceClip.frameRate };
            var bindings = new List<EditorCurveBinding>(); var curves = new List<AnimationCurve>();
            for (int h = 0; h < 5; h++)
            {
                int index = Array.IndexOf(tape.paths, tape.hairPaths[h]);
                if (index < 0) throw new InvalidOperationException("Missing path.");
                var keys = Enumerable.Range(0, 10).Select(_ => new List<Keyframe>()).ToArray();
                Quaternion previous = Quaternion.identity;
                for (int s = 0; s < samples.Length; s++)
                {
                    var p = samples[s].pose[index]; var q = p.q;
                    if (s > 0 && Quaternion.Dot(previous, q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    previous = q;
                    var values = new[] { p.p.x, p.p.y, p.p.z, q.x, q.y, q.z, q.w, p.s.x, p.s.y, p.s.z };
                    for (int k = 0; k < 10; k++) keys[k].Add(new Keyframe((float)samples[s].t, values[k]));
                }
                for (int k = 0; k < 10; k++)
                {
                    string property = k < 3 ? "m_LocalPosition." + "xyz"[k] : k < 7 ? "m_LocalRotation." + "xyzw"[k - 3] : "m_LocalScale." + "xyz"[k - 7];
                    var curve = new AnimationCurve(keys[k].ToArray());
                    for (int i = 0; i < curve.length; i++) { AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear); AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear); }
                    bindings.Add(EditorCurveBinding.FloatCurve(tape.hairPaths[h], typeof(Transform), property)); curves.Add(curve);
                }
            }
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray()); clip.EnsureQuaternionContinuity();
            AssetDatabase.CreateAsset(clip, path); input.secondaryClip = clip; EditorUtility.SetDirty(input); AssetDatabase.SaveAssets();
            var reference = new OC.Rig("IndependentMeasuredReplay", input.bodyFaceClip, clip); reference.a.enabled = false;
            double mp = 0, mq = 0, ms = 0;
            try
            {
                foreach (var sample in samples)
                {
                    for (int i = 0; i < tape.paths.Length; i++)
                    {
                        var t = tape.paths[i] == "" ? reference.go.transform : reference.go.transform.Find(tape.paths[i]);
                        if (!t) throw new InvalidOperationException("Replay context path missing.");
                        t.localPosition = sample.pose[i].p; t.localRotation = sample.pose[i].q; t.localScale = sample.pose[i].s;
                    }
                    clip.SampleAnimation(reference.go, (float)sample.t);
                    for (int h = 0; h < 5; h++)
                    {
                        var p = sample.pose[Array.IndexOf(tape.paths, tape.hairPaths[h])]; var t = reference.hair[h];
                        mp = Math.Max(mp, Vector3.Distance(p.p, t.localPosition)); mq = Math.Max(mq, OC.Angle(p.q, t.localRotation)); ms = Math.Max(ms, Vector3.Distance(p.s, t.localScale));
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(reference.go); }
            File.WriteAllText(evidence + "/clip-replay.json", "{\"samples\":" + samples.Length + ",\"curves\":50,\"maxLocalPosition\":" + OC.R(mp) + ",\"maxAngle\":" + OC.R(mq) + ",\"maxScale\":" + OC.R(ms) + "}");
            EditorApplication.Exit(0);
        }
    }
}
