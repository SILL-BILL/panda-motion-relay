using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
#if UNITY_6000_0_OR_NEWER
using UnityEditor.Recorder;
using UnityEditor.Recorder.Input;
using UnityEditor.Recorder.Encoder;
using System.Reflection;
#endif

namespace PandaMotionRelay.HomeValidation.Generic {
// Local-only same-skeleton experiment. No Humanoid Avatar, no package Generic implementation.
[InitializeOnLoad]
public static class NGenericPoC
{
    const string Folder = "Assets/LocalOnly/HomeGeneric";
    static string Evidence => Path.GetFullPath("Evidence/HomeGeneric");
    static readonly string[] Paths = { "", "Rig", "Rig/Left", "Rig/Left/Joint", "Rig/Right", "Rig/Right/Joint", "Rig/Center", "Rig/Center/Joint" };
    static bool setup, done, capturing, allowFrame;
    static GameObject source, target, replay, native;
    static Transform[] st, tt, rt, nt;
    static PlayableDirector sourceDirector, nativeDirector;
    static AnimationClip sourceClip, baked;
    static AnimatorController controller;
    static KProbe probe;
    static IEnumerator work;
    static StreamWriter console, samples, comparisons;
    static double current, maxP, maxQ, maxS, maxWorldP;
    static int sampleCount, actualFrames;
    static readonly List<Vector3[]> positions = new List<Vector3[]>(), scales = new List<Vector3[]>();
    static readonly List<Quaternion[]> rotations = new List<Quaternion[]>();
    static Vector3[] initialP, initialS; static Quaternion[] initialQ;
#if UNITY_6000_0_OR_NEWER
    static RecorderController recorder; static object session; static PropertyInfo frameIndex;
#endif
    static NGenericPoC() { EditorApplication.playModeStateChanged += Changed; }
    [MenuItem("Tools/Panda Motion Relay Experiments/E2-N Generic PoC (isolated)")]
    public static void Run()
    {
        Directory.CreateDirectory(Folder); Directory.CreateDirectory(Evidence); AssetDatabase.Refresh();
        if (File.Exists(Folder + "/Generic_Bake.anim")) throw new InvalidOperationException("New isolated output required.");
        Build(); SessionState.SetBool("HomeNGenericPoC", true); EditorApplication.EnterPlaymode();
    }
    public static void MovieOnly(){Directory.CreateDirectory(Evidence);EditorSceneManager.OpenScene(Folder+"/Generic_Reference.unity");SessionState.SetBool("HomeNGenericPoC",true);SessionState.SetBool("HomeNGenericMovieOnly",true);EditorApplication.EnterPlaymode();}
    static GameObject Rig(string name)
    {
        var root = new GameObject(name); var a = root.AddComponent<Animator>(); a.avatar = null; a.applyRootMotion = false;
        a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        foreach (string path in Paths.Skip(1))
        {
            int slash = path.LastIndexOf('/'); string parent = slash < 0 ? "" : path.Substring(0, slash);
            var t = new GameObject(path.Substring(slash + 1)).transform;
            t.SetParent(parent == "" ? root.transform : root.transform.Find(parent), false);
            t.localPosition = path == "Rig" ? new Vector3(0, .3f, 0) : path == "Rig/Left" ? new Vector3(-.45f,.6f,0) : path == "Rig/Right" ? new Vector3(.45f,.6f,0) : path == "Rig/Center" ? new Vector3(0,.65f,0) : new Vector3(0,.55f,0);
            if (path == "Rig/Center/Joint") { t.localRotation = Quaternion.Euler(12, 7, 9); t.localScale = new Vector3(.8f, 1.2f, 1); }
        }
        for (int i=0; i<Paths.Length; i++)
        {
            var t = Paths[i] == "" ? root.transform : root.transform.Find(Paths[i]);
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube); visual.name = "Visual"; visual.transform.SetParent(t,false);
            visual.transform.localPosition = i == 0 ? new Vector3(0,0,0) : new Vector3(0,.18f,0);
            visual.transform.localScale = i == 0 ? new Vector3(.25f,.16f,.2f) : new Vector3(.13f,.42f,.13f);
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            string key=Paths[i].Contains("Left")?"Left":Paths[i].Contains("Right")?"Right":"Center"; var material=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Material_"+key+".mat"); if(!material){material = new Material(Shader.Find("Standard")); material.color = key=="Left" ? new Color(.12f,.7f,.9f) : key=="Right" ? new Color(1,.45f,.12f) : new Color(.6f,.3f,.9f);AssetDatabase.CreateAsset(material,Folder+"/Material_"+key+".mat");}
            visual.GetComponent<Renderer>().sharedMaterial = material;
        }
        return root;
    }
    static void Build()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        source=Rig("GenericSource"); target=Rig("MappedTarget"); replay=Rig("IndependentBake"); native=Rig("NativeReplay");
        st=Nodes(source); tt=Nodes(target); rt=Nodes(replay); nt=Nodes(native);
        foreach (var a in new[]{source,target,replay,native}.Select(g=>g.GetComponent<Animator>())) a.enabled=false;
        initialP=st.Select(t=>t.localPosition).ToArray(); initialQ=st.Select(t=>t.localRotation).ToArray(); initialS=st.Select(t=>t.localScale).ToArray();
        sourceClip=new AnimationClip{name="Generic_Source",frameRate=24};
        var bindings=new List<EditorCurveBinding>(); var curves=new List<AnimationCurve>();
        for(int i=0;i<Paths.Length;i++)
        {
            var data = Enumerable.Range(0,10).Select(_=>new List<Keyframe>()).ToArray();
            for(int f=0;f<=72;f++)
            {
                float t=f/24f, phase=t*Mathf.PI*2/3; Vector3 p=initialP[i], s=initialS[i]; Quaternion q=initialQ[i];
                if(i==0) { p+=new Vector3(.22f*Mathf.Sin(phase), .07f*Mathf.Sin(phase*2), .12f*Mathf.Cos(phase)); q=Quaternion.Euler(0,35*Mathf.Sin(phase),0); s=Vector3.one*(1+.05f*Mathf.Sin(phase)); }
                if(Paths[i]=="Rig/Left") { q=Quaternion.Euler(0,0,45*Mathf.Sin(phase));s=new Vector3(1+.16f*Mathf.Sin(phase),1,1); }
                if(Paths[i]=="Rig/Left/Joint") {p.y+=.1f*Mathf.Sin(phase*2);q=Quaternion.Euler(35*Mathf.Sin(phase),0,15);}
                if(Paths[i]=="Rig/Right") q=Quaternion.Euler(0,0,-50*Mathf.Sin(phase+.6f));
                if(Paths[i]=="Rig/Right/Joint") {p.z+=.12f*Mathf.Cos(phase);q=Quaternion.Euler(0,160+80*Mathf.Sin(phase),0);s=new Vector3(1,1+.13f*Mathf.Cos(phase),1);}
                var v=new[]{p.x,p.y,p.z,q.x,q.y,q.z,q.w,s.x,s.y,s.z};for(int k=0;k<10;k++)data[k].Add(new Keyframe(t,v[k]));
            }
            var props=new[]{"m_LocalPosition.x","m_LocalPosition.y","m_LocalPosition.z","m_LocalRotation.x","m_LocalRotation.y","m_LocalRotation.z","m_LocalRotation.w","m_LocalScale.x","m_LocalScale.y","m_LocalScale.z"};
            for(int k=0;k<10;k++){bindings.Add(EditorCurveBinding.FloatCurve(Paths[i],typeof(Transform),props[k]));curves.Add(Linear(data[k]));}
        }
        AnimationUtility.SetEditorCurves(sourceClip,bindings.ToArray(),curves.ToArray()); sourceClip.EnsureQuaternionContinuity(); AssetDatabase.CreateAsset(sourceClip,Folder+"/Generic_Source.anim");
        var tl=ScriptableObject.CreateInstance<TimelineAsset>();tl.name="Generic_Source_Timeline";tl.editorSettings.frameRate=24;tl.durationMode=TimelineAsset.DurationMode.FixedLength;tl.fixedDuration=3;AssetDatabase.CreateAsset(tl,Folder+"/Generic_Source.playable");
        var track=tl.CreateTrack<AnimationTrack>();track.trackOffset=TrackOffset.ApplyTransformOffsets;var item=track.CreateClip(sourceClip);item.duration=3;var ap=(AnimationPlayableAsset)item.asset;ap.removeStartOffset=false;ap.applyFootIK=false;ap.loop=AnimationPlayableAsset.LoopMode.Off;
        sourceDirector=new GameObject("GenericSourceDirector").AddComponent<PlayableDirector>();sourceDirector.playableAsset=tl;sourceDirector.timeUpdateMode=DirectorUpdateMode.Manual;sourceDirector.extrapolationMode=DirectorWrapMode.Hold;sourceDirector.playOnAwake=false;sourceDirector.SetGenericBinding(track,source.GetComponent<Animator>());
        Hold(track); EditorUtility.SetDirty(tl); AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(scene,Folder+"/Generic_Reference.unity");
    }
    static void Hold(AnimationTrack track)
    {
        var so=new SerializedObject(track);var c=so.FindProperty("m_Clips").GetArrayElementAtIndex(0);c.FindPropertyRelative("m_PreExtrapolationMode").intValue=1;c.FindPropertyRelative("m_PostExtrapolationMode").intValue=1;so.ApplyModifiedPropertiesWithoutUndo();
    }
    static Transform[] Nodes(GameObject g)=>Paths.Select(p=>p==""?g.transform:g.transform.Find(p)).ToArray();
    static AnimationCurve Linear(IEnumerable<Keyframe> keys)
    {
        var c=new AnimationCurve(keys.ToArray());for(int k=0;k<c.length;k++){AnimationUtility.SetKeyLeftTangentMode(c,k,AnimationUtility.TangentMode.Linear);AnimationUtility.SetKeyRightTangentMode(c,k,AnimationUtility.TangentMode.Linear);}return c;
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool("HomeNGenericPoC",false))return;
        if(state==PlayModeStateChange.EnteredPlayMode){Time.timeScale=0;Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;EditorApplication.update+=Setup;}
        if(state==PlayModeStateChange.EnteredEditMode){SessionState.SetBool("HomeNGenericPoC",false);File.WriteAllText(Evidence+"/done.txt","SceneDirty="+SceneManager.GetActiveScene().isDirty);EditorApplication.Exit(0);}
    }
    static void Setup()
    {
        if(setup)return; setup=true;
        try
        {
            source=GameObject.Find("GenericSource");target=GameObject.Find("MappedTarget");replay=GameObject.Find("IndependentBake");native=GameObject.Find("NativeReplay");st=Nodes(source);tt=Nodes(target);rt=Nodes(replay);nt=Nodes(native);
            sourceClip=AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder+"/Generic_Source.anim");sourceDirector=Object.FindObjectsByType<PlayableDirector>(FindObjectsSortMode.None).Single(d=>d.name=="GenericSourceDirector");
            foreach(var g in new[]{source,target,replay,native}) { if(g.GetComponent<Animator>().avatar)throw new Exception("Generic PoC requires no Humanoid Avatar"); }
            for(int i=0;i<Paths.Length;i++) if(st[i]==null||tt[i]==null||rt[i]==null||nt[i]==null)throw new Exception("Exact relative path missing");
            if(st.Count(t=>t.name=="Joint")!=3 || st[3]==st[5])throw new Exception("Duplicate leaf path test invalid");
            initialP=st.Select(t=>t.localPosition).ToArray();initialQ=st.Select(t=>t.localRotation).ToArray();initialS=st.Select(t=>t.localScale).ToArray();
            console=new StreamWriter(Evidence+(SessionState.GetBool("HomeNGenericMovieOnly",false)?"/movie-wide-console.txt":"/console.txt")){AutoFlush=true};Application.logMessageReceived+=Log;
            source.GetComponent<Animator>().enabled=true;sourceDirector.RebuildGraph();
            probe=new GameObject("HomeNGenericCollector").AddComponent<KProbe>();probe.Step=Step;probe.GUI=Draw;work=SessionState.GetBool("HomeNGenericMovieOnly",false)?MovieOnlyJob():Work();
        } catch(Exception ex){Fail(ex);}
    }
    static IEnumerator MovieOnlyJob(){
#if UNITY_6000_0_OR_NEWER
        baked=AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder+"/Generic_Bake.anim");SetupMovie();StartMovie();for(int f=0;f<72;f++){allowFrame=false;current=f/24d;sourceDirector.time=current;sourceDirector.Evaluate();yield return null;Transfer();baked.SampleAnimation(replay,(float)current);allowFrame=true;while(recorder.IsRecording()&&(int)frameIndex.GetValue(session)==f)yield return null;allowFrame=false;}recorder.StopRecording();capturing=false;File.WriteAllText(Evidence+"/movie-wide-frames.txt",actualFrames.ToString());
#endif
        SessionState.SetBool("HomeNGenericMovieOnly",false);}
    static void Log(string m,string s,LogType t)=>console?.WriteLine(t+": "+m+"\n"+s);
    static string R(double x)=>x.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
    static string Bits(float x)=>"0x"+BitConverter.SingleToInt32Bits(x).ToString("X8");
    static double Angle(Quaternion a,Quaternion b)
    {
        double d=(double)a.x*b.x+(double)a.y*b.y+(double)a.z*b.z+(double)a.w*b.w,aa=(double)a.x*a.x+(double)a.y*a.y+(double)a.z*a.z+(double)a.w*a.w,bb=(double)b.x*b.x+(double)b.y*b.y+(double)b.z*b.z+(double)b.w*b.w;
        return Math.Acos(Math.Min(1,Math.Abs(d)/Math.Sqrt(aa*bb)))*360/Math.PI;
    }
    static void Transfer(){for(int i=0;i<Paths.Length;i++){tt[i].localPosition=st[i].localPosition;tt[i].localRotation=st[i].localRotation;tt[i].localScale=st[i].localScale;}}
    static IEnumerator Work()
    {
        samples=new StreamWriter(Evidence+"/samples.csv");samples.WriteLine("frame,time,path,px,py,pz,qx,qy,qz,qw,sx,sy,sz");
        for(int f=0;f<=72;f++)
        {
            current=f/24d;sourceDirector.time=current;sourceDirector.Evaluate();yield return null;Transfer();
            positions.Add(tt.Select(t=>t.localPosition).ToArray());rotations.Add(tt.Select(t=>t.localRotation).ToArray());scales.Add(tt.Select(t=>t.localScale).ToArray());
            for(int i=0;i<Paths.Length;i++){var t=tt[i];samples.WriteLine(string.Join(",",new object[]{f,R(current),Paths[i],R(t.localPosition.x),R(t.localPosition.y),R(t.localPosition.z),R(t.localRotation.x),R(t.localRotation.y),R(t.localRotation.z),R(t.localRotation.w),R(t.localScale.x),R(t.localScale.y),R(t.localScale.z)}));}
        }
        samples.Dispose();samples=null;WriteClip();
        comparisons=new StreamWriter(Evidence+"/comparison.csv");comparisons.WriteLine("route,requested,floatTime,bits,evaluatedClock,path,localPositionError,angleError,localScaleError,worldPositionError");
        var times=new SortedSet<double>(Enumerable.Range(0,289).Select(f=>f/96d));for(int i=0;i<50;i++)times.Add(Math.Min(3,i*.05917+.00314));
        controller=AnimatorController.CreateAnimatorControllerAtPath(Folder+"/Generic_Replay.controller");controller.layers[0].stateMachine.AddState("Combined");var state=controller.layers[0].stateMachine.states[0].state;state.motion=baked;controller.layers[0].stateMachine.defaultState=state;EditorUtility.SetDirty(state);EditorUtility.SetDirty(controller);AssetDatabase.SaveAssets();
        var timeline=ScriptableObject.CreateInstance<TimelineAsset>();timeline.name="Generic_Replay_Timeline";timeline.editorSettings.frameRate=24;timeline.durationMode=TimelineAsset.DurationMode.FixedLength;timeline.fixedDuration=3;AssetDatabase.CreateAsset(timeline,Folder+"/Generic_Replay.playable");var track=timeline.CreateTrack<AnimationTrack>();track.trackOffset=TrackOffset.ApplyTransformOffsets;var clip=track.CreateClip(baked);clip.duration=3;var asset=(AnimationPlayableAsset)clip.asset;asset.removeStartOffset=false;asset.applyFootIK=false;asset.loop=AnimationPlayableAsset.LoopMode.Off;Hold(track);EditorUtility.SetDirty(timeline);AssetDatabase.SaveAssets();
        nativeDirector=new GameObject("GenericNativeDirector").AddComponent<PlayableDirector>();nativeDirector.playableAsset=timeline;nativeDirector.timeUpdateMode=DirectorUpdateMode.Manual;nativeDirector.extrapolationMode=DirectorWrapMode.Hold;nativeDirector.SetGenericBinding(track,native.GetComponent<Animator>());native.GetComponent<Animator>().enabled=true;nativeDirector.RebuildGraph();
        foreach(double t in times)
        {
            current=t;sourceDirector.time=t;sourceDirector.Evaluate();yield return null;Transfer();baked.SampleAnimation(replay,(float)t);Compare("path-copy",tt);Compare("SampleAnimation",rt);nativeDirector.time=t;nativeDirector.Evaluate();Compare("Timeline-specified",nt);sampleCount++;
        }
        nativeDirector.Stop();var na=native.GetComponent<Animator>();na.runtimeAnimatorController=controller;na.Rebind();na.Update(0);
        foreach(double t in times){current=t;sourceDirector.time=t;sourceDirector.Evaluate();yield return null;na.Play("Base Layer.Combined",0,(float)(t/baked.length));na.Update(0);Compare("Animator-specified",nt);}
        comparisons.Dispose();comparisons=null;na.runtimeAnimatorController=null;na.enabled=false;
#if UNITY_6000_0_OR_NEWER
        SetupMovie();StartMovie();
        for(int f=0;f<72;f++)
        {
            allowFrame=false;current=f/24d;sourceDirector.time=current;sourceDirector.Evaluate();yield return null;Transfer();baked.SampleAnimation(replay,(float)current);allowFrame=true;
            while(recorder.IsRecording()&&(int)frameIndex.GetValue(session)==f)yield return null;allowFrame=false;
        }
        recorder.StopRecording();capturing=false;
#endif
        sourceDirector.Stop();for(int i=0;i<Paths.Length;i++)foreach(var t in new[]{st[i],tt[i],rt[i],nt[i]}){t.localPosition=initialP[i];t.localRotation=initialQ[i];t.localScale=initialS[i];}
        File.WriteAllText(Evidence+"/results.json","{\"unity\":\""+Application.unityVersion+"\",\"mappedPaths\":8,\"duplicateLeafJointCount\":3,\"humanoidAvatars\":0,\"clipLength\":"+R(baked.length)+",\"curves\":"+AnimationUtility.GetCurveBindings(baked).Length+",\"samples\":"+sampleCount+",\"maxLocalPosition\":"+R(maxP)+",\"maxAngle\":"+R(maxQ)+",\"maxScale\":"+R(maxS)+",\"maxWorldPosition\":"+R(maxWorldP)+",\"movieFrames\":"+actualFrames+"}");
    }
    static void WriteClip()
    {
        baked=new AnimationClip{name="Generic_Bake",frameRate=24};var bs=new List<EditorCurveBinding>();var cs=new List<AnimationCurve>();
        using(var m=new StreamWriter(Evidence+"/bindings.csv"))
        {
            m.WriteLine("path,property,keyCount");
            for(int i=0;i<Paths.Length;i++)
            {
                bool animatedP=i==0||positions.Any(v=>(v[i]-positions[0][i]).sqrMagnitude>1e-12f),animatedS=scales.Any(v=>(v[i]-scales[0][i]).sqrMagnitude>1e-12f);
                for(int k=0;k<10;k++)
                {
                    if(k<3&&!animatedP||k>=7&&!animatedS)continue;string prop=k<3?"m_LocalPosition."+"xyz"[k]:k<7?"m_LocalRotation."+"xyzw"[k-3]:"m_LocalScale."+"xyz"[k-7];
                    var keys=new List<Keyframe>();for(int f=0;f<positions.Count;f++){float v=k<3?positions[f][i][k]:k<7?rotations[f][i][k-3]:scales[f][i][k-7];keys.Add(new Keyframe(f/24f,v));}
                    bs.Add(EditorCurveBinding.FloatCurve(Paths[i],typeof(Transform),prop));cs.Add(Linear(keys));m.WriteLine(Paths[i]+","+prop+","+keys.Count);
                }
            }
        }
        AnimationUtility.SetEditorCurves(baked,bs.ToArray(),cs.ToArray());baked.EnsureQuaternionContinuity();AssetDatabase.CreateAsset(baked,Folder+"/Generic_Bake.anim");AssetDatabase.SaveAssets();
        if(AnimationUtility.GetCurveBindings(baked).Any(b=>b.type!=typeof(Transform)||b.propertyName.Contains("Euler")))throw new Exception("Transform Quaternion curves only");
    }
    static void Compare(string route,Transform[] output)
    {
        for(int i=0;i<Paths.Length;i++)
        {
            double p=Vector3.Distance(st[i].localPosition,output[i].localPosition),q=Angle(st[i].localRotation,output[i].localRotation),s=Vector3.Distance(st[i].localScale,output[i].localScale),wp=Vector3.Distance(st[i].position,output[i].position);
            double clock=route=="Animator-specified"?(double)native.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).normalizedTime*baked.length:route=="SampleAnimation"?(double)(float)current:route=="Timeline-specified"?nativeDirector.time:sourceDirector.time;
            comparisons.WriteLine(route+","+R(current)+","+R((double)(float)current)+","+Bits((float)current)+","+R(clock)+","+Paths[i]+","+R(p)+","+R(q)+","+R(s)+","+R(wp));maxP=Math.Max(maxP,p);maxQ=Math.Max(maxQ,q);maxS=Math.Max(maxS,s);maxWorldP=Math.Max(maxWorldP,wp);
        }
    }
#if UNITY_6000_0_OR_NEWER
    static void SetupMovie()
    {
        for(int i=0;i<3;i++)
        {
            var actor=new[]{source,target,replay}[i];foreach(var t in actor.GetComponentsInChildren<Transform>(true))t.gameObject.layer=8+i;
            var cam=new GameObject("GenericView"+i).AddComponent<Camera>();cam.rect=new Rect(i/3f,0,1/3f,1);cam.cullingMask=1<<(8+i);cam.orthographic=true;cam.orthographicSize=2.7f;cam.transform.position=new Vector3(0,1.05f,-5);cam.transform.rotation=Quaternion.identity;cam.nearClipPlane=.05f;cam.farClipPlane=30;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.13f,.16f,.2f);
        }
        foreach(var t in native.GetComponentsInChildren<Transform>(true))t.gameObject.layer=11;
        var light=new GameObject("GenericLight").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.2f;light.transform.rotation=Quaternion.Euler(30,-25,0);RenderSettings.ambientLight=Color.gray;
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
    }
    static void StartMovie()
    {
        Time.timeScale=1;
        var settings=ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie=ScriptableObject.CreateInstance<MovieRecorderSettings>();movie.name="E2N_Generic_same_skeleton";movie.Enabled=true;movie.OutputFile=Evidence+"/E2N_Generic_same_skeleton_review";movie.CaptureAudio=false;movie.CaptureAlpha=false;
        movie.EncoderSettings=new CoreEncoderSettings{Codec=CoreEncoderSettings.OutputCodec.MP4,EncodingQuality=CoreEncoderSettings.VideoEncodingQuality.Custom,TargetBitRate=2.3f,EncodingProfile=CoreEncoderSettings.H264EncodingProfile.High,GopSize=24,NumConsecutiveBFrames=2};movie.ImageInputSettings=new GameViewInputSettings{OutputWidth=1280,OutputHeight=720};
        settings.AddRecorderSettings(movie);settings.SetRecordModeToFrameInterval(0,71);settings.FrameRate=24;settings.FrameRatePlayback=FrameRatePlayback.Constant;settings.CapFrameRate=false;recorder=new RecorderController(settings);recorder.PrepareRecording();
        var list=(IList)typeof(RecorderController).GetField("m_RecordingSessions",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(recorder);session=list[0];frameIndex=session.GetType().GetProperty("frameIndex",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        var component=session.GetType().GetField("recorderComponent",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(session);component.GetType().GetField("ShouldRequestFrameCb",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(component,new Func<bool>(()=>{if(!allowFrame)return false;allowFrame=false;return true;}));
        component.GetType().GetField("FrameReadyCb",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(component,new Action(()=>actualFrames++));if(!recorder.StartRecording())throw new Exception("Recorder start failed");
        var type=typeof(RecorderController).Assembly.GetType("UnityEditor.Recorder.RecordingSession");var frameSignal=probe.gameObject.AddComponent<KProbe>();frameSignal.End=()=>{};capturing=true;
    }
#endif
    static void Draw()
    {
        if(!capturing)return;GUI.color=new Color(0,0,0,.8f);GUI.DrawTexture(new Rect(0,0,Screen.width,75),Texture2D.whiteTexture);GUI.color=Color.white;var style=new GUIStyle(GUI.skin.label){fontSize=20,alignment=TextAnchor.MiddleCenter};
        GUI.Label(new Rect(0,0,Screen.width/3,32),"Generic Source",style);GUI.Label(new Rect(Screen.width/3,0,Screen.width/3,32),"Exact Path Mapping",style);GUI.Label(new Rect(Screen.width*2/3,0,Screen.width/3,32),"Independent .anim",style);GUI.Label(new Rect(0,32,Screen.width,36),"SAME SKELETON / NO HUMANOID AVATAR / t="+R(current)+" / Left/Joint != Right/Joint",style);
    }
    static void Step()
    {
        if(done)return;try{if(!work.MoveNext()){done=true;probe.Step=null;probe.GUI=null;EditorApplication.update-=Setup;Application.logMessageReceived-=Log;console.Dispose();EditorApplication.ExitPlaymode();}}catch(Exception ex){Fail(ex);}
    }
    static void Fail(Exception ex){done=true;File.WriteAllText(Evidence+"/error.txt",ex.ToString());Application.logMessageReceived-=Log;console?.Dispose();samples?.Dispose();comparisons?.Dispose();EditorApplication.Exit(1);}
}

public class KProbe : MonoBehaviour { public Action Step,Late,End,GUI; void Update()=>Step?.Invoke(); void LateUpdate()=>Late?.Invoke(); void OnGUI()=>GUI?.Invoke(); void OnRenderObject()=>End?.Invoke(); }
}
