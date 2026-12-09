using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Aura.Progression.Editor
{
    /// <summary>
    /// 開発・デバッグ用のセーブデータ操作メニュー（Tools/Aura/Save/...）
    /// </summary>
    public static class StageProgressDebugMenu
    {
        private const string MenuRoot = "Tools/Aura/Save/";
        private const string UnlockAllMenuPath = MenuRoot + "Unlock All Stages (Debug)";

        [MenuItem(MenuRoot + "Open Save Folder", priority = 10)]
        private static void OpenSaveFolder()
        {
            string savePath = SaveFileStorage.DefaultSavePath;
            if (File.Exists(savePath))
            {
                EditorUtility.RevealInFinder(savePath);
                return;
            }

            string dir = Application.persistentDataPath;
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            EditorUtility.RevealInFinder(dir);
        }

        [MenuItem(MenuRoot + "Log Current Progress", priority = 20)]
        private static void LogCurrentProgress()
        {
            IReadOnlyList<StageProgressRecord> records;
            string sourceLabel;

            if (Application.isPlaying && StageProgressManager.Instance != null)
            {
                records = StageProgressManager.Instance.GetAllRecords();
                sourceLabel = "Runtime (StageProgressManager)";
            }
            else
            {
                GameSaveData loaded = SaveFileStorage.Load();
                records = loaded.Stages;
                sourceLabel = $"Disk ({SaveFileStorage.DefaultSavePath})";
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[StageProgress] Source: {sourceLabel} / Count: {records.Count}");

            if (records.Count == 0)
            {
                sb.AppendLine("  (セーブデータなし)");
            }
            else
            {
                for (int i = 0; i < records.Count; i++)
                {
                    StageProgressRecord r = records[i];
                    string slots = r.CollectedSlots != null && r.CollectedSlots.Count > 0
                        ? string.Join(", ", r.CollectedSlots)
                        : "なし";
                    sb.AppendLine($"  - {r.StageId} | Cleared: {r.IsCleared} | CollectedSlots: [{slots}]");
                }
            }

            Debug.Log(sb.ToString());
        }

        [MenuItem(MenuRoot + "Delete Save Data", priority = 30)]
        private static void DeleteSaveData()
        {
            bool confirmed = EditorUtility.DisplayDialog(
                "セーブデータの削除",
                $"ステージ進捗セーブデータを削除しますか？\n\n対象: {SaveFileStorage.DefaultSavePath}",
                "削除する",
                "キャンセル"
            );

            if (!confirmed) return;

            if (Application.isPlaying && StageProgressManager.Instance != null)
            {
                StageProgressManager.Instance.DeleteSaveData();
            }
            else
            {
                SaveFileStorage.Delete();
            }

            Debug.Log("[StageProgress] セーブデータを削除しました。");
        }

        [MenuItem(UnlockAllMenuPath, priority = 50)]
        private static void ToggleUnlockAll()
        {
            bool next = !StageProgressManager.IsDebugUnlockAllEnabled;
            StageProgressManager.SetDebugUnlockAll(next);
            Debug.Log($"[StageProgress] デバッグ全ステージ解放モード: {(next ? "ON" : "OFF")}");
        }

        [MenuItem(UnlockAllMenuPath, true)]
        private static bool ValidateToggleUnlockAll()
        {
            Menu.SetChecked(UnlockAllMenuPath, StageProgressManager.IsDebugUnlockAllEnabled);
            return true;
        }
    }
}
