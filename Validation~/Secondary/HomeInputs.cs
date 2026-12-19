using System;
using System.IO;
using UnityEditor;
using UnityEngine;
namespace PandaMotionRelay.HomeValidation
{
    public sealed class HomeInputs : ScriptableObject
    {
        public GameObject independentRig;
        public AnimationClip bodyFaceClip;
        public AnimationClip secondaryClip;
        public string faceRendererPath;
        public string[] hairPaths = new string[5];
        public const string AssetPath = "Assets/LocalOnly/HomeValidation/Inputs.asset";
        public static HomeInputs Load()
        {
            var value = AssetDatabase.LoadAssetAtPath<HomeInputs>(AssetPath);
            if (!value || !value.independentRig || !value.bodyFaceClip || value.hairPaths == null || value.hairPaths.Length != 5)
                throw new InvalidOperationException("Configure Home Validation Inputs first in the isolated project.");
            return value;
        }
        [MenuItem("Tools/Panda Motion Relay Experiments/Home Validation Inputs")]
        public static void Configure()
        {
            Directory.CreateDirectory("Assets/LocalOnly/HomeValidation"); AssetDatabase.Refresh();
            var value = AssetDatabase.LoadAssetAtPath<HomeInputs>(AssetPath);
            if (!value) { value = CreateInstance<HomeInputs>(); AssetDatabase.CreateAsset(value, AssetPath); }
            Selection.activeObject = value; EditorGUIUtility.PingObject(value);
        }
    }
}
