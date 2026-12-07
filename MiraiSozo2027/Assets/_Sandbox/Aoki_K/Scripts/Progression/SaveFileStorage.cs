using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aura.Progression
{
    /// <summary>
    /// GameSaveData を Application.persistentDataPath へ安全に JSON 読み書きするストレージ層。
    /// 書き込み途中でのクラッシュ破損を防ぐため一時ファイル経由で差し替え、読み込み破損時はバックアップ退避する。
    /// </summary>
    public static class SaveFileStorage
    {
        public const string DefaultFileName = "stage_progress.json";
        private const string TempSuffix = ".tmp";
        private const string CorruptBackupSuffix = ".corrupt.bak";

        public static string DefaultSavePath => Path.Combine(Application.persistentDataPath, DefaultFileName);

        public static bool Exists(string filePath = null)
        {
            string path = ResolvePath(filePath);
            return File.Exists(path);
        }

        public static GameSaveData Load(string filePath = null)
        {
            string path = ResolvePath(filePath);
            if (!File.Exists(path))
            {
                return new GameSaveData();
            }

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return new GameSaveData();
                }

                GameSaveData data = JsonUtility.FromJson<GameSaveData>(json);
                return data ?? new GameSaveData();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{nameof(SaveFileStorage)}: セーブデータの読み込みに失敗したため初期データで復旧します。({e.Message})");
                BackupCorruptFile(path);
                return new GameSaveData();
            }
        }

        public static bool Save(GameSaveData data, string filePath = null)
        {
            if (data == null) return false;

            string path = ResolvePath(filePath);
            string tempPath = path + TempSuffix;

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                data.TouchSaveTimestamp();
                string json = JsonUtility.ToJson(data, prettyPrint: true);
                File.WriteAllText(tempPath, json, Encoding.UTF8);

                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(tempPath, path);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"{nameof(SaveFileStorage)}: セーブデータの保存に失敗しました。({e.Message})");
                TryDeleteFile(tempPath);
                return false;
            }
        }

        public static void Delete(string filePath = null)
        {
            string path = ResolvePath(filePath);
            TryDeleteFile(path);
            TryDeleteFile(path + TempSuffix);
        }

        private static string ResolvePath(string filePath)
        {
            return string.IsNullOrEmpty(filePath) ? DefaultSavePath : filePath;
        }

        private static void BackupCorruptFile(string path)
        {
            try
            {
                string backupPath = path + CorruptBackupSuffix;
                if (File.Exists(backupPath))
                {
                    File.Delete(backupPath);
                }
                if (File.Exists(path))
                {
                    File.Move(path, backupPath);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{nameof(SaveFileStorage)}: 破損セーブファイルの退避に失敗しました。({e.Message})");
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{nameof(SaveFileStorage)}: ファイル削除に失敗しました: {path} ({e.Message})");
            }
        }
    }
}
