using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aura.Progression
{
    /// <summary>
    /// GameSaveData を Application.persistentDataPath へ安全に JSON 読み書きするストレージ層。
    /// ・一時ファイルへディスクフラッシュ後に File.Replace で既存ファイルを残したまま置換する
    /// ・置換時に直前世代を .bak へ退避し、本番ファイル欠損・破損時は .bak から自動復旧する
    /// </summary>
    public static class SaveFileStorage
    {
        public const string DefaultFileName = "stage_progress.json";
        private const string TempSuffix = ".tmp";
        private const string BackupSuffix = ".bak";
        private const string CorruptBackupSuffix = ".corrupt.bak";

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static string DefaultSavePath => Path.Combine(Application.persistentDataPath, DefaultFileName);

        public static bool Exists(string filePath = null)
        {
            string path = ResolvePath(filePath);
            return File.Exists(path) || File.Exists(path + BackupSuffix);
        }

        public static GameSaveData Load(string filePath = null)
        {
            string path = ResolvePath(filePath);
            string backupPath = path + BackupSuffix;

            // 1. 本番ファイルの読み込みを試みる
            if (TryLoadFile(path, out GameSaveData primaryData, out bool isPrimaryCorrupt))
            {
                return primaryData;
            }

            if (isPrimaryCorrupt)
            {
                BackupCorruptFile(path);
            }

            // 2. 本番ファイルが欠損・破損していた場合は直前世代バックアップ（.bak）から復旧を試みる
            if (TryLoadFile(backupPath, out GameSaveData backupData, out bool isBackupCorrupt))
            {
                Debug.LogWarning($"{nameof(SaveFileStorage)}: 本番セーブが読み込めなかったためバックアップから復旧しました: {backupPath}");
                return backupData;
            }

            if (isBackupCorrupt)
            {
                BackupCorruptFile(backupPath);
            }

            return new GameSaveData();
        }

        public static bool Save(GameSaveData data, string filePath = null)
        {
            if (data == null) return false;

            string path = ResolvePath(filePath);
            string tempPath = path + TempSuffix;
            string backupPath = path + BackupSuffix;

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                data.TouchSaveTimestamp();
                string json = JsonUtility.ToJson(data, prettyPrint: true);

                // 一時ファイルへ確実にディスクフラッシュしてから本番ファイルと置換する
                using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (StreamWriter writer = new StreamWriter(stream, Utf8NoBom))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush(flushToDisk: true);
                }

                if (File.Exists(path))
                {
                    // 既存ファイルを削除せず置換し、直前世代を backupPath へ退避する
                    File.Replace(tempPath, path, backupPath, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tempPath, path);
                }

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
            TryDeleteFile(path + BackupSuffix);
            TryDeleteFile(path + TempSuffix);
        }

        private static bool TryLoadFile(string targetPath, out GameSaveData data, out bool isCorrupt)
        {
            data = null;
            isCorrupt = false;

            if (!File.Exists(targetPath))
            {
                return false;
            }

            try
            {
                string json = File.ReadAllText(targetPath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                {
                    isCorrupt = true;
                    return false;
                }

                GameSaveData loaded = JsonUtility.FromJson<GameSaveData>(json);
                if (loaded == null)
                {
                    isCorrupt = true;
                    return false;
                }

                data = loaded;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{nameof(SaveFileStorage)}: セーブファイルの読み込みに失敗しました: {targetPath} ({e.Message})");
                isCorrupt = true;
                return false;
            }
        }

        private static string ResolvePath(string filePath)
        {
            return string.IsNullOrEmpty(filePath) ? DefaultSavePath : filePath;
        }

        private static void BackupCorruptFile(string path)
        {
            try
            {
                string corruptPath = path + CorruptBackupSuffix;
                if (File.Exists(corruptPath))
                {
                    File.Delete(corruptPath);
                }
                if (File.Exists(path))
                {
                    File.Move(path, corruptPath);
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
