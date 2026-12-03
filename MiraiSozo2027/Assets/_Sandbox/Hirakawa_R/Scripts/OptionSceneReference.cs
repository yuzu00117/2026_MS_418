using System;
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

        public void Load() => SceneManager.LoadScene(_scenePath);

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
