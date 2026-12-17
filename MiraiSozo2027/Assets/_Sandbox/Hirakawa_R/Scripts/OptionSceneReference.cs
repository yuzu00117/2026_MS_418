using System;
using System.IO;
using SceneFlow;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MiraiSozo.Options
{
    /// <summary>InspectorでSceneファイルを直接指定するための参照。実行時はシーンのパスで読み込む。</summary>
    [Serializable]
    public sealed class OptionSceneReference : ISerializationCallbackReceiver
    {
        // Inspectorで指定したSceneファイル。ビルドではSceneファイルの参照を使えないため、読み込みには下のパスを使う。
        [SerializeField] private UnityEngine.Object _sceneAsset;
        [SerializeField] private string _scenePath = string.Empty;

        public bool IsAssigned => !string.IsNullOrEmpty(_scenePath);

        /// <summary>Build Settingsに含まれていて、読み込めるか。</summary>
        public bool CanLoad => IsAssigned && SceneUtility.GetBuildIndexByScenePath(_scenePath) >= 0;

        /// <summary>ロード画面（SceneTransition）を挟んでシーンを移動する。ロード画面が無い環境では、そのまま読み込む。</summary>
        public void Load()
        {
            if (!SceneTransition.HasLoader)
            {
                // ロード画面が無いと SceneTransition は何もしないため、移動できなくならないよう直接読み込む。
                Debug.LogWarning("ロード画面（SceneLoader）が見つからないため、ロード画面を挟まずにシーンを読み込みます。");
                SceneManager.LoadScene(_scenePath);
                return;
            }
            SceneTransition.Go(CreateTransitionReference());
        }

        // SceneTransition は SceneReference でしか移動先を受け取らず、外からパスを設定する方法もないため、
        // 保存されるときと同じ形（_scenePath と _sceneName）から作る。Inspectorでの指定方法はこれまでどおり使える。
        private SceneReference CreateTransitionReference()
        {
            string sceneName = Path.GetFileNameWithoutExtension(_scenePath);
            string json = "{\"_scenePath\":\"" + EscapeJson(_scenePath) + "\",\"_sceneName\":\"" + EscapeJson(sceneName) + "\"}";
            var reference = new SceneReference();
            JsonUtility.FromJsonOverwrite(json, reference);
            return reference;
        }

        private static string EscapeJson(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

        public void OnBeforeSerialize()
        {
#if UNITY_EDITOR
            // Sceneファイルの移動や名前の変更に追従する。
            _scenePath = _sceneAsset != null ? UnityEditor.AssetDatabase.GetAssetPath(_sceneAsset) : string.Empty;
#endif
        }

        public void OnAfterDeserialize() { }
    }
}
