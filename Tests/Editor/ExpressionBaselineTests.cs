using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using SillBill.PandaMotionRelay.Editor;

namespace SillBill.PandaMotionRelay.Tests
{
    public sealed partial class HumanoidRelayTests
    {
        private static void CaptureExpressionBaseline(params SkinnedMeshRenderer[] meshes)
        {
            var type = typeof(HumanoidGenericBaker).Assembly.GetType("SillBill.PandaMotionRelay.Editor.BakeExpressionBaseline");
            type.GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { meshes });
        }
        [UnityTest] public IEnumerator ExpressionBaselineRepeatedBakePreservesNonzeroSparseDefaults()
        {
            yield return new EnterPlayMode();
            yield return CheckExpressionRepeatedBake();
            yield return new ExitPlayMode();
        }
        private IEnumerator CheckExpressionRepeatedBake()
        {
            foreach (float initial in new[] { 0f, 37f })
            {
                var s = FingerBakeTimeline(true);
                var a = Morph(s.A, "Face", "Smile", "Zero");
                var b = Morph(s.B, "Face", "Zero", "Smile");
                var target = Morph(s.Target, "Face", "Smile", "Zero");
                Weight(a,"Smile",initial); Weight(b,"Smile",23); Weight(target,"Smile",17);
                var timeline=(TimelineAsset)s.Director.playableAsset;
                var track=Own(timeline.CreateTrack<AnimationTrack>(null,"Sparse expressions"));
                var first=Own(new AnimationClip());
                AnimationUtility.SetEditorCurve(first,EditorCurveBinding.FloatCurve("Face",typeof(SkinnedMeshRenderer),"blendShape.Zero"),AnimationCurve.Constant(0,1.5f,0));
                var last=Own(new AnimationClip());
                AnimationUtility.SetEditorCurve(last,EditorCurveBinding.FloatCurve("Face",typeof(SkinnedMeshRenderer),"blendShape.Smile"),AnimationCurve.Constant(0,1.5f,100));
                var c1=track.CreateClip(first);Own(c1.asset);c1.start=0;c1.duration=1.5;
                var c2=track.CreateClip(last);Own(c2.asset);c2.start=1.5;c2.duration=1.5;
                s.Director.SetGenericBinding(track,s.A);
                CaptureExpressionBaseline(a,b);
                AnimationClip fresh=null;
                for (int trial=0;trial<3;trial++)
                {
                    if(trial>0)
                    {
                        for(int f=0;f<=180;f++){s.Director.time=f/60d;s.Director.Evaluate();yield return null;MotionRelayEvaluation.ApplyPendingPoses();}
                        s.Director.time=0;s.Director.Evaluate();yield return null;
                    }
                    float beforeA=Weight(a,"Smile"),beforeB=Weight(b,"Smile"),beforeT=Weight(target,"Smile");
                    var req=BakeRequest(s);req.outputPath=req.outputPath.Replace("Result.anim","Repeat"+trial+".anim");
                    req.bakeBlendShapes=true;req.restoreBlendShapeBaseline=true;req.sampleCutNeighborhood=true;req.bakeSpace=BakeSpace.World;
                    bakedResult=null;yield return HumanoidGenericBaker.Bake(req,SetBakedResult);
                    var result=bakedResult;Assert.That(result,Is.Not.Null);
                    var curve=AnimationUtility.GetEditorCurve(result,EditorCurveBinding.FloatCurve("Face",typeof(SkinnedMeshRenderer),"blendShape.Smile"));
                    Assert.That(curve.Evaluate(0),Is.EqualTo(initial).Within(.001));
                    Assert.That(curve.Evaluate(1.1f),Is.EqualTo(23).Within(.001));
                    Assert.That(curve.Evaluate(2.5f),Is.EqualTo(100).Within(.001));
                    Assert.That(Weight(a,"Smile"),Is.EqualTo(beforeA));Assert.That(Weight(b,"Smile"),Is.EqualTo(beforeB));Assert.That(Weight(target,"Smile"),Is.EqualTo(beforeT));
                    if(fresh==null)fresh=result;
                    else foreach(var bind in AnimationUtility.GetCurveBindings(fresh))
                    {
                        var x=AnimationUtility.GetEditorCurve(fresh,bind);var y=AnimationUtility.GetEditorCurve(result,bind);
                        for(int f=0;f<=180;f++)Assert.That(Math.Abs(x.Evaluate(f/60f)-y.Evaluate(f/60f)),Is.LessThan(.00002),bind.path+"/"+bind.propertyName+" frame"+f);
                    }
                }
                TearDown();CleanBakeAssets();
            }
        }
        [UnityTest] public IEnumerator ExpressionBaselineMissingOrChangedSourceIsRejectedBeforeEvaluation()
        {
            yield return new EnterPlayMode();
            yield return CheckMissingExpressionBaseline();
            yield return new ExitPlayMode();
        }
        private IEnumerator CheckMissingExpressionBaseline()
        {
            var s=FingerBakeTimeline(true);var a=Morph(s.A,"Face","Smile");var b=Morph(s.B,"Face","Smile");Morph(s.Target,"Face","Smile");Weight(a,"Smile",37);
            var req=BakeRequest(s);req.bakeBlendShapes=true;req.restoreBlendShapeBaseline=true;
            Assert.Throws<InvalidOperationException>(()=>HumanoidGenericBaker.Validate(req));
            CaptureExpressionBaseline(a,b);
            a.sharedMesh=Own(new Mesh());a.sharedMesh.vertices=new[]{Vector3.zero,Vector3.up,Vector3.right};a.sharedMesh.AddBlendShapeFrame("Smile",100,new Vector3[3],new Vector3[3],new Vector3[3]);
            Assert.Throws<InvalidOperationException>(()=>HumanoidGenericBaker.Validate(req));
            Assert.That(File.Exists(req.outputPath)||File.Exists(req.outputPath+".meta"),Is.False);
            TearDown();CleanBakeAssets();yield break;
        }
        [UnityTest] public IEnumerator ExpressionBaselineCancelAndExceptionRestorePreBakeState()
        {
            yield return new EnterPlayMode();
            foreach(string phase in new[]{"sample","write","presave","exception"})
            {
                var s=FingerBakeTimeline(true);var a=Morph(s.A,"Face","Smile");var b=Morph(s.B,"Face","Smile");var t=Morph(s.Target,"Face","Smile");
                Weight(a,"Smile",37);Weight(b,"Smile",23);Weight(t,"Smile",17);CaptureExpressionBaseline(a,b);
                s.Director.time=2.35;s.Director.Evaluate();yield return null;MotionRelayEvaluation.ApplyPendingPoses();
                Weight(a,"Smile",100);Weight(b,"Smile",91);Weight(t,"Smile",73);s.A.cullingMode=AnimatorCullingMode.CullCompletely;
                var p=s.Target.transform.position;var q=s.Target.transform.rotation;double time=s.Director.time;
                var req=BakeRequest(s);req.bakeBlendShapes=true;req.restoreBlendShapeBaseline=true;req.sampleCutNeighborhood=true;req.bakeSpace=BakeSpace.World;
                bool cancel=false;int n=0;req.cancel=()=>cancel;req.progress=_=>{if(++n==7&&phase=="sample")cancel=true;};
                req.writeProgress=v=>{if(phase=="exception")throw new InvalidOperationException("Injected expression write failure");if(phase=="write"&&v>0||phase=="presave"&&v==1)cancel=true;};
                var op=HumanoidGenericBaker.Bake(req,_=>Assert.Fail("Canceled output must not complete"));Exception error=null;
                try{while(true){bool next;try{next=op.MoveNext();}catch(Exception ex){error=ex;break;}if(!next)break;yield return op.Current;}}
                finally{(op as IDisposable)?.Dispose();}
                Assert.That(error,phase=="exception"?Is.TypeOf<InvalidOperationException>():Is.TypeOf<OperationCanceledException>());
                Assert.That(Weight(a,"Smile"),Is.EqualTo(100));Assert.That(Weight(b,"Smile"),Is.EqualTo(91));Assert.That(Weight(t,"Smile"),Is.EqualTo(73));
                Assert.That(s.A.cullingMode,Is.EqualTo(AnimatorCullingMode.CullCompletely));Assert.That(s.Director.time,Is.EqualTo(time));
                Assert.That(Vector3.Distance(s.Target.transform.position,p),Is.LessThan(.000001));Assert.That(Quaternion.Angle(s.Target.transform.rotation,q),Is.LessThan(.001));
                Assert.That(File.Exists(req.outputPath)||File.Exists(req.outputPath+".meta"),Is.False);Assert.That(HumanoidGenericBaker.IsBaking,Is.False);
                TearDown();CleanBakeAssets();
            }
            yield return new ExitPlayMode();
        }
        [UnityTest] public IEnumerator ExpressionBaselineRecoveryKeepsExistingRootModes()
        {
            yield return new EnterPlayMode();
            foreach(BakeSpace mode in new[]{BakeSpace.Local,BakeSpace.World,BakeSpace.Global})foreach(bool root in new[]{false,true})
            {
                var s=FingerBakeTimeline(root);var a=Morph(s.A,"Face","Smile");var b=Morph(s.B,"Face","Smile");Morph(s.Target,"Face","Smile");
                Weight(a,"Smile",37);Weight(b,"Smile",23);CaptureExpressionBaseline(a,b);
                var fresh=BakeRequest(s);fresh.outputPath=fresh.outputPath.Replace("Result.anim","Fresh.anim");fresh.bakeBlendShapes=true;fresh.sampleCutNeighborhood=true;fresh.bakeSpace=mode;
                bakedResult=null;yield return HumanoidGenericBaker.Bake(fresh,SetBakedResult);var reference=bakedResult;
                s.Director.time=2.5;s.Director.Evaluate();yield return null;MotionRelayEvaluation.ApplyPendingPoses();Weight(a,"Smile",100);Weight(b,"Smile",100);
                var req=BakeRequest(s);req.bakeBlendShapes=true;req.restoreBlendShapeBaseline=true;req.sampleCutNeighborhood=true;req.bakeSpace=mode;
                bakedResult=null;yield return HumanoidGenericBaker.Bake(req,SetBakedResult);Assert.That(bakedResult,Is.Not.Null);
                foreach(var bind in AnimationUtility.GetCurveBindings(reference))
                {
                    var x=AnimationUtility.GetEditorCurve(reference,bind);var y=AnimationUtility.GetEditorCurve(bakedResult,bind);
                    for(int f=0;f<=180;f++)Assert.That(Math.Abs(x.Evaluate(f/60f)-y.Evaluate(f/60f)),Is.LessThan(.00002),mode+" root="+root+" "+bind.path+"/"+bind.propertyName+" f"+f);
                }
                TearDown();CleanBakeAssets();
            }
            yield return new ExitPlayMode();
        }
    }
}
