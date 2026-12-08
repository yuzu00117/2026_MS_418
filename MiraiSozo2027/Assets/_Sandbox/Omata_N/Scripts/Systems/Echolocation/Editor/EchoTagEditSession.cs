// EchoTargetのInspectorで専用タグの設定を編集するための作業用の写し。
// 同じタグを使うほかの物体へ勝手に広がらないよう、「保存」するまで元のアセットは変えない。
using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Aura.Echolocation.Editor
{
    /// <summary>専用タグの写しを編集し、保存・新しいタグとして保存・破棄を行う。</summary>
    public sealed class EchoTagEditSession : IDisposable
    {
        private EchoTagDefinition _source;
        private EchoTagDefinition _working;
        private UnityEditor.Editor _editor;
        private bool _hasChanges;

        /// <summary>編集している元の専用タグアセット。</summary>
        public EchoTagDefinition Source => _source;
        /// <summary>まだ保存していない変更があるか。</summary>
        public bool HasChanges => _hasChanges;

        /// <summary>編集する専用タグを決める。違うタグに変わったときは、今の写しを捨てて作り直す。</summary>
        public void Bind(EchoTagDefinition source)
        {
            if (source == _source && (_working || !source)) return;
            Release();
            _source = source;
            if (!source) return;
            _working = ScriptableObject.CreateInstance<EchoTagDefinition>();
            // 写しはシーンにもアセットにも保存しない一時的なもの。
            _working.hideFlags = HideFlags.DontSave;
            _working.name = source.name;
            EchoTagAssetUtility.CopySettings(source, _working);
            _editor = UnityEditor.Editor.CreateEditor(_working, typeof(EchoTagDefinitionEditor));
            _hasChanges = false;
        }

        /// <summary>専用タグの設定画面を、写しに対して描く。</summary>
        public void Draw()
        {
            if (!_editor) return;
            _editor.OnInspectorGUI();
            // コピーボタンのように値を直接書き換える操作もあるため、GUIの変更通知ではなく中身で比べる。
            _hasChanges = _source && !EchoTagAssetUtility.HasSameSettings(_working, _source);
        }

        /// <summary>写しの変更を元のアセットへ書き込む。同じタグを使う物体すべてに反映される。</summary>
        public void Save()
        {
            if (!_source || !_working) return;
            Undo.RecordObject(_source, "専用タグの設定を保存");
            EchoTagAssetUtility.CopySettings(_working, _source);
            EditorUtility.SetDirty(_source);
            AssetDatabase.SaveAssetIfDirty(_source);
            _hasChanges = false;
        }

        /// <summary>写しの設定で新しい専用タグを作る。元のアセットは変えない。キャンセルならnull。</summary>
        public EchoTagDefinition SaveAsNewTag()
        {
            if (!_source || !_working) return null;
            return EchoTagAssetUtility.CreateTagWithDialog(_source.name + "_Copy", _working);
        }

        /// <summary>写しを元のアセットの設定に戻す。</summary>
        public void Revert()
        {
            if (!_source || !_working) return;
            EchoTagAssetUtility.CopySettings(_source, _working);
            if (_editor) _editor.serializedObject.Update();
            _hasChanges = false;
        }

        public void Dispose() => Release();

        void Release()
        {
            if (_editor) Object.DestroyImmediate(_editor);
            if (_working) Object.DestroyImmediate(_working);
            _editor = null;
            _working = null;
            _source = null;
            _hasChanges = false;
        }
    }
}
