using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using SillBill.PandaMotionRelay.Editor;
using Object=UnityEngine.Object;
namespace SillBill.PandaMotionRelay.Tests  {
    public sealed partial class HumanoidRelayTests  {
        private SkinnedMeshRenderer Morph(Animator animator,string path,params string[] names) {
            var go=Own(new GameObject(path));
            go.transform.SetParent(animator.transform,false);
            var mesh=Own(new Mesh());
            mesh.vertices=new[] {
                Vector3.zero,Vector3.right,Vector3.up
            }
            ;
            mesh.triangles=new[] {
                0,1,2
            }
            ;
            foreach(string name in names)mesh.AddBlendShapeFrame(name,100,new[] {
                Vector3.up*.01f,Vector3.zero,Vector3.zero
            }
            ,new Vector3[3],new Vector3[3]);
            var r=go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh=mesh;
            return r;
        }
        private static void Weight(SkinnedMeshRenderer r,string n,float v)=>r.SetBlendShapeWeight(r.sharedMesh.GetBlendShapeIndex(n),v);
        private static float Weight(SkinnedMeshRenderer r,string n)=>r.GetBlendShapeWeight(r.sharedMesh.GetBlendShapeIndex(n));
        [TestCase(24d)][TestCase(30d)][TestCase(60d)][TestCase(29.97d)]   public void LocalCutSamplesFollowAuthoredFpsAndNonzeroOrigin(double fps) {
            var setup=FingerBakeTimeline(false);
            setup.Clips[0].start=2.3;
            setup.Clips[0].duration=1.217;
            setup.Clips[1].start=3.517;
            setup.Clips[1].duration=.411;
            setup.Clips[2].start=4.05;
            setup.Clips[2].duration=.3;
            var method=typeof(HumanoidGenericBaker).GetMethod("BuildSamplePlan",BindingFlags.NonPublic|BindingFlags.Static);
            var list=(IEnumerable)method.Invoke(null,new object[] {
                setup.Clips,fps,false,true
            }
            );
            var times=new List<double>();
            var keys=new List<float>();
            foreach(var item in list) {
                times.Add((double)item.GetType().GetField("TimelineTime").GetValue(item));
                keys.Add((float)item.GetType().GetField("KeyTime").GetValue(item));
            }
            Assert.That(keys.Distinct().Count(),Is.EqualTo(keys.Count));
            Assert.That(times.First(),Is.EqualTo(2.3));
            Assert.That(times.Last(),Is.EqualTo(4.35).Within(1e-12));
            foreach(double cut in new[] {
                3.517,3.928,4.05
            }
            ) {
                int k=times.FindIndex(t=>Math.Abs(t-cut)<1e-12);
                Assert.That(k,Is.GreaterThan(0));
                Assert.That(times[k-1],Is.LessThan(cut));
                Assert.That(cut-times[k-1],Is.LessThan(1e-5));
            }
            Assert.That(times.Any(t=>Math.Abs(t-(3.517-.25/fps))<1e-10),Is.True);
            Assert.That(times.All(t=>t>=2.3&&t<=4.35+1e-12),Is.True);
        }
        [UnityTest] public IEnumerator CombinedBakeMapsNamesAcrossMeshesAndHoldsGapWithoutClamp() {
            yield return new EnterPlayMode();
            yield return CheckCombinedMeshes();
            yield return new ExitPlayMode();
        }
        private IEnumerator CheckCombinedMeshes() {
            var s=FingerBakeTimeline(true);
            s.Clips[1].start=1.5;
            s.Clips[1].duration=.5;
            var a=Morph(s.A,"Face","Zero","Smile");
            var b=Morph(s.B,"Face","Smile","Zero");
            var t=Morph(s.Target,"Face","Smile","Zero");
            var aa=Morph(s.A,"Other","Extra");
            var bb=Morph(s.B,"Other","Extra");
            var tt=Morph(s.Target,"Other","Extra");
            Weight(a,"Smile",10);
            Weight(b,"Smile",90);
            Weight(aa,"Extra",-12);
            Weight(bb,"Extra",142);
            Weight(t,"Smile",37);
            Weight(t,"Zero",43);
            Weight(tt,"Extra",55);
            s.A.cullingMode=AnimatorCullingMode.CullCompletely;
            s.Target.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
            var req=BakeRequest(s);
            req.bakeBlendShapes=true;
            req.sampleCutNeighborhood=true;
            req.optimalReduction=1;
            bakedResult=null;
            yield return HumanoidGenericBaker.Bake(req,SetBakedResult);
            var output=bakedResult;
            Assert.That(output,Is.Not.Null);
            var bindings=AnimationUtility.GetCurveBindings(output);
            Assert.That(bindings.Count(x=>x.type==typeof(SkinnedMeshRenderer)),Is.EqualTo(3));
            Assert.That(bindings.Any(x=>x.propertyName.Contains("Scale")),Is.False);
            var smile=AnimationUtility.GetEditorCurve(output,EditorCurveBinding.FloatCurve("Face",typeof(SkinnedMeshRenderer),"blendShape.Smile"));
            var extra=AnimationUtility.GetEditorCurve(output,EditorCurveBinding.FloatCurve("Other",typeof(SkinnedMeshRenderer),"blendShape.Extra"));
            var zero=AnimationUtility.GetEditorCurve(output,EditorCurveBinding.FloatCurve("Face",typeof(SkinnedMeshRenderer),"blendShape.Zero"));
            foreach(float time in new[] {
                .5f,1f,1.25f,1.4999999f,1.5f,1.75f,2f,2.5f,3f
            }
            ) {
                Assert.That(smile.Evaluate(time),Is.EqualTo(time>=1.5f&&time<2?90:10));
                Assert.That(extra.Evaluate(time),Is.EqualTo(time>=1.5f&&time<2?142:-12));
                Assert.That(zero.Evaluate(time),Is.Zero);
            }
            Assert.That(Weight(t,"Smile"),Is.EqualTo(37));
            Assert.That(Weight(t,"Zero"),Is.EqualTo(43));
            Assert.That(Weight(tt,"Extra"),Is.EqualTo(55));
            Assert.That(s.A.cullingMode,Is.EqualTo(AnimatorCullingMode.CullCompletely));
            Assert.That(s.Target.cullingMode,Is.EqualTo(AnimatorCullingMode.CullUpdateTransforms));
            Assert.That(output.length,Is.EqualTo(3));
            TearDown();
            CleanBakeAssets();
        }
        [UnityTest] public IEnumerator CombinedWorldBakePreservesSparseExpressionDefaults() {
            yield return new EnterPlayMode();
            yield return CheckSparseExpressionDefaults();
            yield return new ExitPlayMode();
        }
        private IEnumerator CheckSparseExpressionDefaults() {
            var s = FingerBakeTimeline(true);
            var a = Morph(s.A, "Face", "Smile", "Zero");
            Morph(s.B, "Face", "Smile", "Zero");
            var target = Morph(s.Target, "Face", "Smile", "Zero");
            Weight(a, "Smile", 37);
            Weight(target, "Smile", 11);
            var timeline = (TimelineAsset)s.Director.playableAsset;
            var track = Own(timeline.CreateTrack<AnimationTrack>(null, "Sparse expression"));
            var first = Own(new AnimationClip());
            AnimationUtility.SetEditorCurve(first, EditorCurveBinding.FloatCurve("Face", typeof(SkinnedMeshRenderer), "blendShape.Zero"), AnimationCurve.Constant(0, 1, 0));
            var last = Own(new AnimationClip());
            AnimationUtility.SetEditorCurve(last, EditorCurveBinding.FloatCurve("Face", typeof(SkinnedMeshRenderer), "blendShape.Smile"), AnimationCurve.Constant(0, 1, 100));
            var c1 = track.CreateClip(first); Own(c1.asset); c1.start = 0; c1.duration = 1.5;
            var c2 = track.CreateClip(last); Own(c2.asset); c2.start = 1.5; c2.duration = 1.5;
            s.Director.SetGenericBinding(track, s.A);
            var req = BakeRequest(s);
            req.bakeSpace = BakeSpace.World;
            req.bakeBlendShapes = true;
            req.sampleCutNeighborhood = true;
            bakedResult = null;
            yield return HumanoidGenericBaker.Bake(req, SetBakedResult);
            var curve = AnimationUtility.GetEditorCurve(bakedResult, EditorCurveBinding.FloatCurve("Face", typeof(SkinnedMeshRenderer), "blendShape.Smile"));
            Assert.That(curve.Evaluate(0), Is.EqualTo(37).Within(.001), "A later sparse clip must not contaminate the initial source default.");
            Assert.That(curve.Evaluate(2.5f), Is.EqualTo(100).Within(.001));
            Assert.That(Weight(a, "Smile"), Is.EqualTo(37));
            Assert.That(Weight(target, "Smile"), Is.EqualTo(11));
            TearDown(); CleanBakeAssets();
        }
        [Test] public void BlendShapeValidationRejectsMissingExactRelativePath() {
            var s=FingerBakeTimeline(false);
            Morph(s.Target,"Face","Smile");
            Morph(s.A,"Face","Smile");
            Morph(s.B,"WrongPath","Smile");
            var req=BakeRequest(s);
            req.bakeBlendShapes=true;
            Assert.Throws<ArgumentException>(()=>HumanoidGenericBaker.Validate(req));
            Assert.That(File.Exists(req.outputPath),Is.False);
        }
        [UnityTest] public IEnumerator ExpressionBakeCancelAndExceptionRestoreWeightsAndLeaveNoFiles() {
            yield return new EnterPlayMode();
            foreach(string phase in new[] {
                "sample","write","presave","exception"
            }
            ) {
                var s=FingerBakeTimeline(false);
                var a=Morph(s.A,"Face","Smile");
                var b=Morph(s.B,"Face","Smile");
                var t=Morph(s.Target,"Face","Smile");
                Weight(a,"Smile",10);
                Weight(b,"Smile",100);
                Weight(t,"Smile",31);
                var req=BakeRequest(s);
                req.bakeBlendShapes=true;
                req.sampleCutNeighborhood=true;
                bool canceled=false,done=false;
                int count=0;
                req.progress=_=> {
                    if(++count==7&&phase=="sample")canceled=true;
                }
                ;
                req.writeProgress=value=> {
                    if(phase=="exception")throw new InvalidOperationException("Injected curve failure");
                    if(phase=="write"&&value>0||phase=="presave"&&value==1)canceled=true;
                }
                ;
                req.cancel=()=>canceled;
                var op=HumanoidGenericBaker.Bake(req,c=>done=true);
                Exception failure=null;
                try {
                    while(true) {
                        bool next;
                        try {
                            next=op.MoveNext();
                        }
                        catch(Exception ex) {
                            failure=ex;
                            break;
                        }
                        if(!next)break;
                        yield return op.Current;
                    }
                }
                finally {
                    (op as IDisposable)?.Dispose();
                }
                Assert.That(failure,phase=="exception"?Is.TypeOf<InvalidOperationException>():Is.TypeOf<OperationCanceledException>());
                Assert.That(done,Is.False);
                Assert.That(Weight(t,"Smile"),Is.EqualTo(31));
                Assert.That(Weight(a,"Smile"),Is.EqualTo(10));
                Assert.That(Weight(b,"Smile"),Is.EqualTo(100));
                Assert.That(File.Exists(req.outputPath)||File.Exists(req.outputPath+".meta"),Is.False);
                Assert.That(HumanoidGenericBaker.IsBaking,Is.False);
                TearDown();
                CleanBakeAssets();
            }
            yield return new ExitPlayMode();
        }
        [UnityTest] public IEnumerator CombinedRootModesReductionAndIntegerRegression() {
            yield return new EnterPlayMode();
            yield return CheckCombinedMatrix();
            yield return new ExitPlayMode();
        }
        private IEnumerator CheckCombinedMatrix() {
            foreach(BakeSpace mode in new[] {
                BakeSpace.Local,BakeSpace.World,BakeSpace.Global
            }
            )foreach(bool root in new[] {
                false,true
            }
            )foreach(float reduction in new[] {
                0f,1f
            }
            ) {
                var s=FingerBakeTimeline(root);
                var a=Morph(s.A,"Face","Blink","Zero");
                var b=Morph(s.B,"Face","Zero","Blink");
                Morph(s.Target,"Face","Blink","Zero");
                Weight(a,"Blink",10);
                Weight(b,"Blink",90);
                var old=BakeRequest(s);
                old.outputPath=old.outputPath.Replace("Result.anim","Legacy.anim");
                old.bakeSpace=mode;
                bakedResult=null;
                yield return HumanoidGenericBaker.Bake(old,SetBakedResult);
                var legacy=bakedResult;
                Assert.That(legacy,Is.Not.Null);
                var req=BakeRequest(s);
                req.bakeSpace=mode;
                req.optimalReduction=reduction;
                req.sampleCutNeighborhood=true;
                req.bakeBlendShapes=true;
                bakedResult=null;
                yield return HumanoidGenericBaker.Bake(req,SetBakedResult);
                var output=bakedResult;
                Assert.That(output,Is.Not.Null);
                var bb=AnimationUtility.GetCurveBindings(output);
                Assert.That(bb.Count(x=>x.path==""&&x.type==typeof(Transform)),Is.EqualTo(mode==BakeSpace.World||mode==BakeSpace.Local&&root?7:0));
                Assert.That(bb.Count(x=>x.type==typeof(SkinnedMeshRenderer)),Is.EqualTo(2));
                Assert.That(output.length,Is.EqualTo(legacy.length));
                foreach(var bind in AnimationUtility.GetCurveBindings(legacy)) {
                    var l=AnimationUtility.GetEditorCurve(legacy,bind);
                    var c=AnimationUtility.GetEditorCurve(output,bind);
                    for(int f=0;f<=(int)Math.Round(3*output.frameRate);f++) {
                        float time=f/output.frameRate;
                        if(reduction==0)Assert.That(Math.Abs(l.Evaluate(time)-c.Evaluate(time)),Is.LessThan(.00002),mode+" "+root+" "+bind.propertyName+" f"+f);
                    }
                }
                var zero=AnimationUtility.GetEditorCurve(output,EditorCurveBinding.FloatCurve("Face",typeof(SkinnedMeshRenderer),"blendShape.Zero"));
                Assert.That(zero.keys.All(k=>k.value==0),Is.True);
                var blink=AnimationUtility.GetEditorCurve(output,EditorCurveBinding.FloatCurve("Face",typeof(SkinnedMeshRenderer),"blendShape.Blink"));
                Assert.That(blink.Evaluate(BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(1f)-1)),Is.EqualTo(10));
                Assert.That(blink.Evaluate(1f),Is.EqualTo(90));
                Assert.That(blink.Evaluate(2f),Is.EqualTo(10));
                TearDown();
                CleanBakeAssets();
            }
        }
    }
}
