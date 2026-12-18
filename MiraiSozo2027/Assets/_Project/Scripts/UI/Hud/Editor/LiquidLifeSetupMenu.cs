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

        private const string RingMenuPath = "GameObject/Aura/HP（リング）を作る";
        private const string HpSpriteFolder = "Assets/_Project/Sprites/UI";
        private const string RingMaterialPath = MaterialFolder + "/M_UI_HPLiquid.mat";

        // 置く位置と大きさ（Canvas の単位）。左上から、リング・フラスコ・形のテストの順に縦に並べる
        private const float ScreenMargin = 20f;
        private static readonly Vector2 RingSize = new Vector2(130f, 130f);
        private const float FlaskTop = 160f;
        private static readonly Vector2 FlaskSize = new Vector2(110f, 110f);
        private const float ShapeTestsTop = 280f;
        private const float ShapeTestItemSize = 80f;
        private const float ShapeTestSpacing = 8f;

        /// <summary>
        /// デザイナーの HP の UI（4 枚の画像を重ねて 1 つにする）を、選んでいる Canvas の下に作る。
        /// 下から InnerBack（中身の背景）→ InnerFill（液体）→ RingBack（リング）→ RingCore（HP で色が変わる所）の順に重ねる。
        /// 重ねる順を変えたいときは、ヒエラルキーで並べ替えればよい（下にあるほど手前に描かれる）。
        /// 4 枚は同じ大きさで描かれているので、全部を親いっぱいに広げて重ねればずれない
        /// </summary>
        [MenuItem(RingMenuPath, false, 10)]
        private static void CreateRing(MenuCommand command)
        {
            const string title = "HP（リング）を作る";
            Transform parent = Selection.activeTransform;
            if (parent == null || parent.GetComponentInParent<Canvas>(true) == null)
            {
                EditorUtility.DisplayDialog(title, "ヒエラルキーで Canvas（またはその子）を選んでから実行してください。", "OK");
                return;
            }

            GameObject root = BuildRing(parent, title);
            if (root == null)
            {
                return;
            }
            Undo.RegisterCreatedObjectUndo(root, title);
            Selection.activeGameObject = root;
        }

        private const string UICanvasPrefabPath = "Assets/_Project/Prefabs/PF_UICanvas.prefab";

        /// <summary>
        /// PF_UICanvas プレハブの HUD の下に、HP のリングを作って保存する（バッチモードから呼ぶ）。
        /// すでに LifeRing があれば作り直す。重なって見えないよう、前の HP（HUD/Life）とフラスコのテスト（LifeFlask）は非表示にする（消さない）。
        /// 実行: Unity.exe -batchmode -quit -projectPath ... -executeMethod Aura.UI.Hud.Editor.LiquidLifeSetupMenu.BuildRingIntoUICanvas
        /// </summary>
        public static void BuildRingIntoUICanvas()
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(UICanvasPrefabPath);
            try
            {
                Transform hud = prefabRoot.transform.Find("HUD");
                Transform parent = hud != null ? hud : prefabRoot.transform;

                Transform old = parent.Find("LifeRing");
                if (old != null)
                {
                    Object.DestroyImmediate(old.gameObject);
                }

                GameObject ring = BuildRing(parent, "HP（リング）を作る");
                if (ring == null)
                {
                    Debug.LogError("[LiquidLifeSetupMenu] LifeRing を作れませんでした");
                    return;
                }
                // 下ほど手前に描かれるので、HUD のほかの物（アビリティなど）より奥にする
                ring.transform.SetAsFirstSibling();

                SetActiveIfFound(prefabRoot.transform, "HUD/Life", false);
                SetActiveIfFound(prefabRoot.transform, "LifeFlask", false);
                SetActiveIfFound(prefabRoot.transform, "HUD/LifeFlask", false);

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, UICanvasPrefabPath);
                Debug.Log("[LiquidLifeSetupMenu] PF_UICanvas に LifeRing を作りました");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static void SetActiveIfFound(Transform root, string path, bool isActive)
        {
            Transform target = root.Find(path);
            if (target != null)
            {
                target.gameObject.SetActive(isActive);
            }
        }

        // 4 枚の画像を重ねた HP のリングを parent の下に作る。画像かマテリアルが用意できなければ null
        private static GameObject BuildRing(Transform parent, string title)
        {
            Sprite ringBack = LoadSprite($"{HpSpriteFolder}/UI_HP_RingBack.png", title);
            Sprite ringCore = LoadSprite($"{HpSpriteFolder}/UI_HP_RingCore.png", title);
            Sprite innerBack = LoadSprite($"{HpSpriteFolder}/UI_HP_InnerBack.png", title);
            Sprite innerFill = LoadSprite($"{HpSpriteFolder}/UI_HP_InnerFill.png", title);
            // 縁はデザインの側（InnerBack と InnerFill のすき間）で描いてあるので、シェーダーでは縁を作らず、液体より上も透明にする
            Material material = LoadOrCreateMaterial(RingMaterialPath, m =>
            {
                m.SetFloat("_Inset", 0f);
                m.SetColor("_EmptyColor", new Color(1f, 1f, 1f, 0f));
            });
            if (ringBack == null || ringCore == null || innerBack == null || innerFill == null || material == null)
            {
                return null;
            }

            var root = new GameObject("LifeRing", typeof(RectTransform));
            root.layer = parent.gameObject.layer;
            var rootRect = (RectTransform)root.transform;
            rootRect.SetParent(parent, false);
            rootRect.anchorMin = rootRect.anchorMax = rootRect.pivot = new Vector2(0f, 1f);
            rootRect.anchoredPosition = new Vector2(ScreenMargin, -ScreenMargin);
            rootRect.sizeDelta = RingSize;

            // 中身（イルカ）の上にリングを重ねる。リングの下のふくらみが、中身のひれの先と少し重なるため、枠になるリングを手前にする
            CreateLayer("InnerBack", rootRect, innerBack, null);
            Image fillImage = CreateLayer("InnerFill", rootRect, innerFill, material);
            CreateLayer("RingBack", rootRect, ringBack, null);
            Image coreImage = CreateLayer("RingCore", rootRect, ringCore, null);

            PlayerLifeLiquidUI ui = root.AddComponent<PlayerLifeLiquidUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("_image").objectReferenceValue = fillImage;
            so.FindProperty("_liquidMaterial").objectReferenceValue = material;
            so.FindProperty("_ringCoreImage").objectReferenceValue = coreImage;
            so.ApplyModifiedPropertiesWithoutUndo();
            ui.FitFillRangeToSprite();
            return root;
        }

        private static Image CreateLayer(string name, RectTransform parent, Sprite sprite, Material material)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.material = material;
            image.raycastTarget = false;
            image.preserveAspect = true;
            return image;
        }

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
            rect.anchoredPosition = new Vector2(ScreenMargin, -FlaskTop);
            rect.sizeDelta = FlaskSize;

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

            const float itemSize = ShapeTestItemSize;
            const float spacing = ShapeTestSpacing;
            var row = new GameObject("LiquidShapeTests", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.layer = parent.gameObject.layer;
            var rowRect = (RectTransform)row.transform;
            rowRect.SetParent(parent, false);
            rowRect.anchorMin = rowRect.anchorMax = rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = new Vector2(ScreenMargin, -ShapeTestsTop);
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
            return LoadOrCreateMaterial(MaterialPath, null);
        }

        // マテリアルが無ければ作る。setup は作ったときだけ呼び、初期の値を入れる（あるマテリアルの値は変えない）
        private static Material LoadOrCreateMaterial(string materialPath, System.Action<Material> setup)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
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
            setup?.Invoke(material);
            AssetDatabase.CreateAsset(material, materialPath);
            AssetDatabase.SaveAssets();
            return material;
        }
    }
}
