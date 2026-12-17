using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Aura.UI.Hud.Editor
{
    /// <summary>
    /// HP を液体の水位で見せるテスト（フラスコ）を、選んでいる Canvas の下に作るメニュー。
    /// テスト用のフラスコ画像をスプライトとして読み込む設定にし、液体のマテリアルが無ければ作ってから置く
    /// </summary>
    public static class LiquidLifeSetupMenu
    {
        private const string MenuPath = "GameObject/Aura/HP（フラスコ）のテストを作る";
        private const string ShapesMenuPath = "GameObject/Aura/HP（液体）の形のテストを並べる";
        private const string TestSpriteFolder = "Assets/_Sandbox/Omata_N/Art/Sprites/UI";
        private const string TestSpritePrefix = "T_UI_Test";
        private const string FlaskSpritePath = "Assets/_Sandbox/Omata_N/Art/Sprites/UI/T_UI_TestFlask.png";
        private const string MaterialFolder = "Assets/_Project/Materials/UI";
        private const string MaterialPath = MaterialFolder + "/M_UI_LiquidFill.mat";
        private const string ShaderName = "MS/UI/LiquidFill";

        [MenuItem(MenuPath, false, 11)]
        private static void Create(MenuCommand command)
        {
            Transform parent = Selection.activeTransform;
            if (parent == null || parent.GetComponentInParent<Canvas>(true) == null)
            {
                EditorUtility.DisplayDialog("HP（フラスコ）のテストを作る", "ヒエラルキーで Canvas（またはその子）を選んでから実行してください。", "OK");
                return;
            }

            Sprite sprite = LoadFlaskSprite();
            Material material = LoadOrCreateMaterial();
            if (sprite == null || material == null)
            {
                return;
            }

            var go = new GameObject("LifeFlask", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(20f, -160f);
            rect.sizeDelta = new Vector2(110f, 110f);

            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.material = material;
            image.raycastTarget = false;
            image.preserveAspect = true;

            PlayerLifeLiquidUI ui = go.AddComponent<PlayerLifeLiquidUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("_image").objectReferenceValue = image;
            so.FindProperty("_liquidMaterial").objectReferenceValue = material;
            so.ApplyModifiedPropertiesWithoutUndo();

            Undo.RegisterCreatedObjectUndo(go, "HP（フラスコ）のテストを作る");
            Selection.activeGameObject = go;
        }

        /// <summary>
        /// テスト用の画像（_Sandbox/Omata_N/Art/Sprites/UI の T_UI_Test で始まる画像）を全部、液体の HP として横に並べる。
        /// 形ごとに「水位の範囲」を画像から自動で合わせるので、どれも HP 0 で空、満タンでいっぱいになる
        /// </summary>
        [MenuItem(ShapesMenuPath, false, 12)]
        private static void CreateShapeTests(MenuCommand command)
        {
            Transform parent = Selection.activeTransform;
            if (parent == null || parent.GetComponentInParent<Canvas>(true) == null)
            {
                EditorUtility.DisplayDialog("HP（液体）の形のテストを並べる", "ヒエラルキーで Canvas（またはその子）を選んでから実行してください。", "OK");
                return;
            }
            Material material = LoadOrCreateMaterial();
            if (material == null)
            {
                return;
            }

            string[] guids = AssetDatabase.FindAssets($"{TestSpritePrefix} t:Texture2D", new[] { TestSpriteFolder });
            if (guids.Length == 0)
            {
                EditorUtility.DisplayDialog("HP（液体）の形のテストを並べる", $"テスト用の画像が見つかりません。\n{TestSpriteFolder}/{TestSpritePrefix}*.png", "OK");
                return;
            }

            const float itemSize = 80f;
            const float spacing = 8f;
            var row = new GameObject("LiquidShapeTests", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.layer = parent.gameObject.layer;
            var rowRect = (RectTransform)row.transform;
            rowRect.SetParent(parent, false);
            rowRect.anchorMin = rowRect.anchorMax = rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = new Vector2(20f, -280f);
            rowRect.sizeDelta = new Vector2(guids.Length * (itemSize + spacing), itemSize);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Sprite sprite = LoadSprite(path, "HP（液体）の形のテストを並べる");
                if (sprite == null)
                {
                    continue;
                }
                PlayerLifeLiquidUI ui = CreateLiquidImage(sprite.name, rowRect, sprite, material, new Vector2(itemSize, itemSize));
                ui.FitFillRangeToSprite();
            }

            Undo.RegisterCreatedObjectUndo(row, "HP（液体）の形のテストを並べる");
            Selection.activeGameObject = row;
        }

        private static PlayerLifeLiquidUI CreateLiquidImage(string name, Transform parent, Sprite sprite, Material material, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;

            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.material = material;
            image.raycastTarget = false;
            image.preserveAspect = true;

            PlayerLifeLiquidUI ui = go.AddComponent<PlayerLifeLiquidUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("_image").objectReferenceValue = image;
            so.FindProperty("_liquidMaterial").objectReferenceValue = material;
            so.ApplyModifiedPropertiesWithoutUndo();
            return ui;
        }

        // テスト用のフラスコ画像を、UI で使えるスプライトとして読み込む設定にする
        private static Sprite LoadFlaskSprite()
        {
            return LoadSprite(FlaskSpritePath, "HP（フラスコ）のテストを作る");
        }

        // 画像を、UI で使えるスプライトとして読み込む設定にしてから読む
        private static Sprite LoadSprite(string path, string dialogTitle)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                EditorUtility.DisplayDialog(dialogTitle, $"テスト用の画像が見つかりません。\n{path}", "OK");
                return null;
            }
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static Material LoadOrCreateMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material != null)
            {
                return material;
            }
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                EditorUtility.DisplayDialog("HP（フラスコ）のテストを作る", $"シェーダー「{ShaderName}」が見つかりません。Console にシェーダーのエラーが出ていないか確認してください。", "OK");
                return null;
            }
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
            {
                AssetDatabase.CreateFolder(Path.GetDirectoryName(MaterialFolder).Replace('\\', '/'), Path.GetFileName(MaterialFolder));
            }
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
            AssetDatabase.SaveAssets();
            return material;
        }
    }
}
