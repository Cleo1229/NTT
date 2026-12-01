using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace OrganicWave.Editor
{
    /// <summary>Batch validation and portable asset generation for this project's wave model.</summary>
    public static class OrganicWaveDelivery
    {
        public static void ValidateAndBuild()
        {
            GameObject instance = null;
            try
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/OrganicWave_Unity.fbx");
                var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/OrganicWave_Unity.controller");
                Check(model != null && controller != null, "Source model/controller must exist.");
                instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = "OrganicWave_Controlled";
                var animator = instance.GetComponent<Animator>();
                if (animator == null) animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
                animator.Rebind();
                animator.Update(0f);
                var wave = instance.AddComponent<OrganicWaveController>();
                var skin = instance.GetComponentInChildren<SkinnedMeshRenderer>();
                Check(skin != null && skin.sharedMesh.blendShapeCount > 0, "Animated blend shapes must exist.");

                wave.Pause();
                Check(wave.IsPaused && animator.speed == 0f, "Initial paused state.");
                float[] start = Weights(skin);
                wave.PlayFromStart();
                animator.Update(0.5f);
                float normalAdvance = Time(animator);
                Check(normalAdvance > 0f && Different(start, Weights(skin)), "Play advances actual blend shapes.");

                wave.Pause();
                float[] pausedPose = Weights(skin);
                animator.Update(0.5f);
                Near(Time(animator), normalAdvance, "Pause holds time.");
                Check(!Different(pausedPose, Weights(skin)), "Pause holds geometry weights.");
                wave.SetSpeed(2f);
                Check(wave.IsPaused && animator.speed == 0f && wave.PlaybackSpeed == 2f,
                    "Changing paused speed must not resume.");
                wave.Resume();
                animator.Update(0.25f);
                Near(Time(animator), normalAdvance * 2f, "Resume preserves progress and applies double speed.");

                wave.SetSpeed(0.5f);
                wave.PlayFromStart();
                animator.Update(0.5f);
                Near(Time(animator), normalAdvance * 0.5f, "Half speed.");
                wave.SetSpeed(0f);
                float heldTime = Time(animator);
                animator.Update(0.5f);
                Near(Time(animator), heldTime, "Zero speed holds.");
                wave.SetSpeed(1f);
                animator.Update(0.5f);
                Near(Time(animator), heldTime + normalAdvance, "Positive speed resumes a speed-zero hold.");

                wave.SetSpeed(-1f);
                wave.SetSpeed(float.NaN);
                wave.SetSpeed(float.PositiveInfinity);
                Check(wave.PlaybackSpeed == 1f && animator.speed == 1f, "Invalid speeds rejected.");
                wave.Stop();
                Near(Time(animator), 0f, "Stop resets time.");
                Check(wave.IsPaused && !Different(start, Weights(skin)), "Stop restores first pose.");
                wave.PlayFromStart();
                Check(!wave.IsPaused && animator.speed == 1f, "Restart after Stop.");
                wave.Stop();

                string prefabPath = "Assets/OrganicWaveControl/OrganicWave_Controlled.prefab";
                Check(!File.Exists(prefabPath), "Delivery prefab already exists; avoid overwriting user edits.");
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                AssetDatabase.SaveAssets();
                string root = Directory.GetParent(Application.dataPath).FullName;
                string package = Path.Combine(root, "OrganicWave_Controlled.unitypackage");
                Check(!File.Exists(package), "Delivery package already exists; avoid overwriting.");
                AssetDatabase.ExportPackage(new[] {"Assets/OrganicWaveControl"}, package,
                    ExportPackageOptions.Recurse | ExportPackageOptions.IncludeDependencies);
                File.WriteAllText(Path.Combine(root, "OrganicWaveControl_validation.txt"),
                    "PASS: Unity " + Application.unityVersion + "\n" +
                    "Actual FBX blend-shape animation: start, pause pose/time, resume, 0.5x/2x, " +
                    "speed change while paused, zero speed, invalid speed rejection, stop, restart.\n" +
                    "Validated with Animator.Update in Unity batch editor, not interactive Play Mode.\n" +
                    "Prefab and unitypackage created. Existing scene not modified.\n");
                Debug.Log("ORGANIC_WAVE_VALIDATION_PASS: " + package);
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static float Time(Animator animator) => animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
        private static void Near(float actual, float expected, string message) =>
            Check(Mathf.Abs(actual - expected) < 0.0001f, message + " Actual=" + actual + ", expected=" + expected);
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("OrganicWave validation: " + message);
        }
        private static float[] Weights(SkinnedMeshRenderer skin)
        {
            var result = new float[skin.sharedMesh.blendShapeCount];
            for (int i = 0; i < result.Length; i++) result[i] = skin.GetBlendShapeWeight(i);
            return result;
        }
        private static bool Different(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++) if (Mathf.Abs(a[i] - b[i]) > 0.0001f) return true;
            return false;
        }
    }
}
