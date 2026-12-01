using UnityEditor;
using UnityEngine;

namespace OrganicWave.Editor
{
    [CustomEditor(typeof(OrganicWaveController))]
    public sealed class OrganicWaveControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("playOnAwake"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("stateName"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("layerIndex"));
            }
            var wave = (OrganicWaveController)target;
            if (!Application.isPlaying)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("playbackSpeed"));
            serializedObject.ApplyModifiedProperties();

            if (Application.isPlaying)
            {
                EditorGUI.BeginChangeCheck();
                float speed = EditorGUILayout.FloatField("Playback Speed", wave.PlaybackSpeed);
                if (EditorGUI.EndChangeCheck()) wave.SetSpeed(speed);
                EditorGUILayout.LabelField("Control", wave.IsPaused ? "Paused / Stopped" : "Playback enabled");
            }
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !wave.isActiveAndEnabled))
            {
                if (GUILayout.Button("Play From Start / 從頭播放")) wave.PlayFromStart();
                if (GUILayout.Button("Pause / 暫停")) wave.Pause();
                if (GUILayout.Button("Resume / 繼續")) wave.Resume();
                if (GUILayout.Button("Stop / 停止並回到開頭")) wave.Stop();
            }
            EditorGUILayout.HelpBox("進入 Play Mode 後可使用以上按鈕。速度：0.5 半速、1 正常、2 兩倍速。暫停時改速度不會恢復播放。", MessageType.Info);
        }
    }
}
