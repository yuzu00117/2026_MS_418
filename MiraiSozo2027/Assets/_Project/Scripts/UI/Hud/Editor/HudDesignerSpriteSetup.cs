using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Aura.ObjectInfo;

namespace Aura.UI.Hud.Editor
{
    /// <summary>
    /// デザイナーの UI 画像（Assets/_Project/Sprites/UI）を、PF_UICanvas の HUD に入れる。
    /// HUD のひな形（仮の丸や四角）の画像を差し替え、大きさを画像に合わせる。位置や大きさはあとからプレハブで自由に直してよい。
    /// メニュー「Tools/Aura/HUD にデザイナーの画像を入れる」か、バッチモードの -executeMethod から実行する
    /// </summary>
    public static class HudDesignerSpriteSetup
    {
        private const string UICanvasPrefabPath = "Assets/_Project/Prefabs/PF_UICanvas.prefab";
        private const string SpriteFolder = "Assets/_Project/Sprites/UI";

        [MenuItem("Tools/Aura/HUD にデザイナーの画像を入れる")]
        public static void Apply()
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(UICanvasPrefabPath);
            try
            {
                var log = new List<string>();
                ApplyCollectible(prefabRoot.transform, log);
                ApplyAbilities(prefabRoot.transform, log);
                ApplyBeamKinds(prefabRoot.transform, log);
                ApplyBeamLook(prefabRoot.transform, log);
                ApplyKinesisReticle(prefabRoot.transform, log);
                ApplyResultHider(prefabRoot.transform, log);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, UICanvasPrefabPath);
                Debug.Log("[HudDesignerSpriteSetup] PF_UICanvas に画像を入れました\n" + string.Join("\n", log));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        //============================================================
        // 右上: 収集アイテム
        // 画面の右端につながる白い枠の中に、左からなみだを並べ、その右に「重力のなみだをあつめる」の文字を置く。
        // 取っていないなみだは、取った画像を薄くして見せる
        //============================================================

        [MenuItem("Tools/Aura/HUD の収集アイテムだけ作り直す")]
        public static void ApplyCollectibleOnly()
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(UICanvasPrefabPath);
            try
            {
                var log = new List<string>();
                ApplyCollectible(prefabRoot.transform, log);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, UICanvasPrefabPath);
                Debug.Log("[HudDesignerSpriteSetup] PF_UICanvas の収集アイテムを作り直しました\n" + string.Join("\n", log));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private const float PopupWidth = 300f;
        private const float PopupHeight = 46f;
        private const float FrameThickness = 7f;
        private const float FrameLeftThickness = 10f;
        private static readonly Vector2 TearSize = new Vector2(17f, 28f);
        private const float TearSpacing = 4f;
        private const float PopupTop = 30f;                // パネルの、画面の上端からの距離
        private const float FrameInnerPadding = 6f;        // 枠の左の線となみだ、なみだと文字のすき間
        private const float TitleVerticalPadding = 2f;     // 文字の、枠の上下の線からのすき間
        private const float TitleRightPadding = 4f;        // 文字の、画面の右端からのすき間
        private static readonly Color UncollectedTearColor = new Color(1f, 1f, 1f, 0.4f);

        private static readonly Vector2 BeamIconSize = new Vector2(110f, 60f);
        private static readonly Vector2 SubAbilityIconSize = new Vector2(60f, 60f);
        // 丸と輪は同じ大きさ（128×128）で描かれていて、同じ大きさで重ねるとデザインの見本どおりになる
        private static readonly Vector2 BeamKindCircleSize = new Vector2(52f, 52f);

        private static void ApplyCollectible(Transform root, List<string> log)
        {
            Transform popup = FindDeep(root, "CollectiblePopup");
            if (popup == null)
            {
                log.Add("× CollectiblePopup が見つかりません");
                return;
            }
            Sprite full = LoadSprite("UI_TEAR_Full");
            Sprite text = LoadSprite("UI_TEAR_Text");

            // 画面の右上の角から少し下。右端は画面の端につける（枠の右側は画面の外へ続いて見える）
            var popupRect = (RectTransform)popup;
            popupRect.anchorMin = popupRect.anchorMax = popupRect.pivot = new Vector2(1f, 1f);
            popupRect.anchoredPosition = new Vector2(0f, -PopupTop);
            popupRect.sizeDelta = new Vector2(PopupWidth, PopupHeight);

            Transform background = popup.Find("Background");
            if (background != null)
            {
                background.gameObject.SetActive(false);
            }

            // 白い枠（上・下・左の 3 本。右は画面の端なので無し）
            RectTransform frame = GetOrCreateRect("Frame", popup);
            frame.SetAsFirstSibling();
            StretchRect(frame);
            SetBar(GetOrCreateImage("Top", frame), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, FrameThickness));
            SetBar(GetOrCreateImage("Bottom", frame), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, FrameThickness));
            SetBar(GetOrCreateImage("Left", frame), new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(FrameLeftThickness, 0f));

            // なみだ（左に並べる）
            Transform slots = popup.Find("Slots");
            float slotsWidth = 0f;
            if (slots != null)
            {
                int count = 0;
                foreach (Transform slot in slots)
                {
                    Image image = slot.GetComponent<Image>();
                    if (image == null)
                    {
                        continue;
                    }
                    image.sprite = full;
                    image.preserveAspect = true;
                    image.rectTransform.sizeDelta = TearSize;
                    count++;
                }
                slotsWidth = count * TearSize.x + Mathf.Max(0, count - 1) * TearSpacing;

                var slotsRect = (RectTransform)slots;
                slotsRect.anchorMin = new Vector2(0f, 0f);
                slotsRect.anchorMax = new Vector2(0f, 1f);
                slotsRect.pivot = new Vector2(0f, 0.5f);
                slotsRect.anchoredPosition = new Vector2(FrameLeftThickness + FrameInnerPadding, 0f);
                slotsRect.sizeDelta = new Vector2(slotsWidth, 0f);
                HorizontalLayoutGroup layout = slots.GetComponent<HorizontalLayoutGroup>();
                if (layout != null)
                {
                    layout.childAlignment = TextAnchor.MiddleLeft;
                    layout.spacing = TearSpacing;
                }
            }

            // 文字（なみだの右から、右端の少し手前まで）
            Transform titleTransform = popup.Find("Title");
            Image title = titleTransform != null ? titleTransform.GetComponent<Image>() : GetOrCreateImage("Title", popup);
            RectTransform titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 0f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 0.5f);
            titleRect.offsetMin = new Vector2(FrameLeftThickness + FrameInnerPadding + slotsWidth + FrameInnerPadding, FrameThickness + TitleVerticalPadding);
            titleRect.offsetMax = new Vector2(-TitleRightPadding, -(FrameThickness + TitleVerticalPadding));
            title.sprite = text;
            title.color = Color.white;
            title.preserveAspect = true;

            CollectiblePopupUI ui = popup.GetComponent<CollectiblePopupUI>();
            if (ui != null)
            {
                var so = new SerializedObject(ui);
                // 取っていないなみだは、取った画像を薄くして見せる（イメージ案どおり）。黒い画像にしたいときは UI_TEAR_Empty を入れて色を白にする
                so.FindProperty("_uncollectedSprite").objectReferenceValue = full;
                so.FindProperty("_collectedThisRunSprite").objectReferenceValue = full;
                so.FindProperty("_alreadySavedSprite").objectReferenceValue = full;
                so.FindProperty("_uncollectedColor").colorValue = UncollectedTearColor;
                so.FindProperty("_collectedThisRunColor").colorValue = Color.white;
                so.FindProperty("_alreadySavedColor").colorValue = Color.white;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            log.Add("○ 収集アイテム: 白い枠・なみだ・文字を並べ直しました");
        }

        private static void SetBar(Image bar, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size)
        {
            bar.sprite = null;
            bar.color = Color.white;
            RectTransform rect = bar.rectTransform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }

        private static RectTransform GetOrCreateRect(string name, Transform parent)
        {
            Transform found = parent.Find(name);
            if (found != null)
            {
                return (RectTransform)found;
            }
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static Image GetOrCreateImage(string name, Transform parent)
        {
            Transform found = parent.Find(name);
            if (found != null && found.GetComponent<Image>() != null)
            {
                return found.GetComponent<Image>();
            }
            return CreateImage(name, parent);
        }

        private static void StretchRect(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        //============================================================
        // アビリティのアイコン
        //============================================================

        private static void ApplyAbilities(Transform root, List<string> log)
        {
            Transform abilities = FindDeep(root, "Abilities");
            AbilityHudUI ui = abilities != null ? abilities.GetComponent<AbilityHudUI>() : null;
            if (ui == null)
            {
                log.Add("× Abilities（AbilityHudUI）が見つかりません");
                return;
            }

            SetIcon(FindDeep(abilities, "Icon_Beam"), LoadSprite("UI_Weapon"), BeamIconSize);
            SetIcon(FindDeep(abilities, "Icon_Kinesis"), LoadSprite("UI_NENR_Enabled"), SubAbilityIconSize);
            SetIcon(FindDeep(abilities, "Icon_Echolocation"), LoadSprite("UI_ECHO_Enabled"), SubAbilityIconSize);

            var so = new SerializedObject(ui);
            SerializedProperty list = so.FindProperty("_abilities");
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                var ability = (Aura.PlayerControl.PlayerAbility)element.FindPropertyRelative("_ability").intValue;
                // 念力とエコロケには「使えない」画像がある。ビームには無いので、今までどおり暗くする・×印で見せる
                Sprite unavailable = ability switch
                {
                    Aura.PlayerControl.PlayerAbility.Phononkinesis => LoadSprite("UI_NENR_Disabled"),
                    Aura.PlayerControl.PlayerAbility.Echolocation => LoadSprite("UI_ECHO_Disabled"),
                    _ => null,
                };
                element.FindPropertyRelative("_unavailableSprite").objectReferenceValue = unavailable;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Add("○ アビリティ: ビーム・念力・エコロケのアイコンと、使えないときの画像を入れました");
        }

        private static void SetIcon(Transform icon, Sprite sprite, Vector2 size)
        {
            Image image = icon != null ? icon.GetComponent<Image>() : null;
            if (image == null)
            {
                return;
            }
            image.sprite = sprite;
            image.color = Color.white;
            image.preserveAspect = true;
            image.rectTransform.sizeDelta = size;
        }

        //============================================================
        // ビームの種類の丸（白い丸に種類の色を掛ける。選んでいる物に輪を重ねる）
        //============================================================

        private static void ApplyBeamKinds(Transform root, List<string> log)
        {
            Transform kinds = FindDeep(root, "BeamKinds");
            BeamKindSelectorUI ui = kinds != null ? kinds.GetComponent<BeamKindSelectorUI>() : null;
            if (ui == null)
            {
                log.Add("× BeamKinds（BeamKindSelectorUI）が見つかりません");
                return;
            }
            Sprite circle = LoadSprite("UI_BeamType");
            Sprite ring = LoadSprite("UI_TypeSelected");

            var so = new SerializedObject(ui);
            SerializedProperty slots = so.FindProperty("_slots");
            for (int i = 0; i < slots.arraySize; i++)
            {
                SerializedProperty element = slots.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("_sprite").objectReferenceValue = circle;
                var icon = element.FindPropertyRelative("_icon").objectReferenceValue as Image;
                if (icon != null)
                {
                    icon.sprite = circle;
                    icon.preserveAspect = true;
                    icon.rectTransform.sizeDelta = BeamKindCircleSize;
                }
                var mark = element.FindPropertyRelative("_selectedMark").objectReferenceValue as GameObject;
                Image markImage = mark != null ? mark.GetComponent<Image>() : null;
                if (markImage != null)
                {
                    markImage.sprite = ring;
                    markImage.color = Color.white;
                    markImage.preserveAspect = true;
                    markImage.rectTransform.sizeDelta = BeamKindCircleSize;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Add("○ ビームの種類: 丸と、選んでいる印の輪を入れました");
        }

        //============================================================
        // ビームの見た目（中央のカーソルをドーナツ形に、種類の色を 音波＝緑・電磁波＝黄色 に）
        //============================================================

        /// <summary>音波（超音波）の色</summary>
        public static readonly Color UltrasoundColor = new Color(0.35f, 0.95f, 0.5f, 1f);

        /// <summary>電磁波の色</summary>
        public static readonly Color ElectromagneticColor = new Color(1f, 0.85f, 0.2f, 1f);

        [MenuItem("Tools/Aura/HUD のビームの見た目を更新する")]
        public static void ApplyBeamLookOnly()
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(UICanvasPrefabPath);
            try
            {
                var log = new List<string>();
                ApplyBeamLook(prefabRoot.transform, log);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, UICanvasPrefabPath);
                Debug.Log("[HudDesignerSpriteSetup] PF_UICanvas のビームの見た目を更新しました\n" + string.Join("\n", log));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static Color GetKindColor(WaveKind kind, Color fallback)
        {
            return kind switch
            {
                WaveKind.Ultrasound => UltrasoundColor,
                WaveKind.Electromagnetic => ElectromagneticColor,
                _ => fallback,
            };
        }

        private static void ApplyBeamLook(Transform root, List<string> log)
        {
            // 中央のカーソル: ドーナツ形の画像にして、種類ごとの色を変える
            Transform reticle = FindDeep(root, "BeamReticle");
            BeamReticleUI reticleUI = reticle != null ? reticle.GetComponent<BeamReticleUI>() : null;
            if (reticleUI != null)
            {
                Sprite ring = LoadSprite("T_UI_BeamReticleRing");
                Image image = reticle.GetComponent<Image>();
                if (image != null && ring != null)
                {
                    image.sprite = ring;
                    image.preserveAspect = true;
                }
                var so = new SerializedObject(reticleUI);
                SerializedProperty looks = so.FindProperty("_kindLooks");
                for (int i = 0; i < looks.arraySize; i++)
                {
                    SerializedProperty look = looks.GetArrayElementAtIndex(i);
                    var kind = (WaveKind)look.FindPropertyRelative("_kind").intValue;
                    SerializedProperty color = look.FindPropertyRelative("_color");
                    color.colorValue = GetKindColor(kind, color.colorValue);
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                log.Add("○ ビームのカーソル: ドーナツ形にして、色を変えました");
            }
            else
            {
                log.Add("× BeamReticle（BeamReticleUI）が見つかりません");
            }

            // 下のビームの種類の丸: 丸の色を変える（選んでいる印の輪は白のまま）
            Transform kinds = FindDeep(root, "BeamKinds");
            BeamKindSelectorUI kindsUI = kinds != null ? kinds.GetComponent<BeamKindSelectorUI>() : null;
            if (kindsUI != null)
            {
                var so = new SerializedObject(kindsUI);
                SerializedProperty slots = so.FindProperty("_slots");
                for (int i = 0; i < slots.arraySize; i++)
                {
                    SerializedProperty element = slots.GetArrayElementAtIndex(i);
                    var kind = (WaveKind)element.FindPropertyRelative("_kind").intValue;
                    var icon = element.FindPropertyRelative("_icon").objectReferenceValue as Image;
                    if (icon != null)
                    {
                        icon.color = GetKindColor(kind, icon.color);
                    }
                }
                log.Add("○ ビームの種類の丸: 色を変えました");
            }
            else
            {
                log.Add("× BeamKinds（BeamKindSelectorUI）が見つかりません");
            }
        }

        //============================================================
        // 中央: 念力用カーソル
        // ビームのカーソルと同じドーナツ形の画像・大きさで、紫にする
        //============================================================

        /// <summary>念力のカーソルの色（紫）</summary>
        public static readonly Color KinesisColor = KinesisReticleUI.DefaultColor;

        private const string KinesisReticleName = "KinesisReticle";
        private static readonly Vector2 DefaultReticleSize = new Vector2(40f, 40f);

        [MenuItem("Tools/Aura/HUD に念力のカーソルを入れる")]
        public static void ApplyKinesisReticleOnly()
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(UICanvasPrefabPath);
            try
            {
                var log = new List<string>();
                ApplyKinesisReticle(prefabRoot.transform, log);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, UICanvasPrefabPath);
                Debug.Log("[HudDesignerSpriteSetup] PF_UICanvas に念力のカーソルを入れました\n" + string.Join("\n", log));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static void ApplyKinesisReticle(Transform root, List<string> log)
        {
            Transform beamReticle = FindDeep(root, "BeamReticle");
            Transform hud = beamReticle != null ? beamReticle.parent : FindDeep(root, "HUD");
            if (hud == null)
            {
                log.Add("× HUD が見つからないので、念力のカーソルを作れません");
                return;
            }

            Transform existing = FindDeep(root, KinesisReticleName);
            Image image = existing != null ? existing.GetComponent<Image>() : null;
            bool isNew = image == null;
            if (isNew)
            {
                image = CreateImage(KinesisReticleName, hud);
                // ビームのカーソルのすぐ後ろ（同じ重なり順のあたり）に置く
                if (beamReticle != null)
                {
                    image.transform.SetSiblingIndex(beamReticle.GetSiblingIndex() + 1);
                }
            }

            // 位置・大きさはビームのカーソルにそろえる（無ければ画面の中央に決まった大きさで）
            RectTransform rect = image.rectTransform;
            var beamRect = beamReticle as RectTransform;
            rect.anchorMin = beamRect != null ? beamRect.anchorMin : new Vector2(0.5f, 0.5f);
            rect.anchorMax = beamRect != null ? beamRect.anchorMax : new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = beamRect != null ? beamRect.sizeDelta : DefaultReticleSize;

            Sprite ring = LoadSprite("T_UI_BeamReticleRing");
            if (ring != null)
            {
                image.sprite = ring;
            }
            image.preserveAspect = true;
            image.color = KinesisColor;

            if (image.GetComponent<CanvasGroup>() == null)
            {
                image.gameObject.AddComponent<CanvasGroup>();
            }
            KinesisReticleUI reticleUI = image.GetComponent<KinesisReticleUI>();
            if (reticleUI == null)
            {
                reticleUI = image.gameObject.AddComponent<KinesisReticleUI>();
            }
            var so = new SerializedObject(reticleUI);
            so.FindProperty("_image").objectReferenceValue = image;
            so.FindProperty("_searchingColor").colorValue = KinesisColor;
            so.FindProperty("_targetingColor").colorValue = KinesisColor;
            so.ApplyModifiedPropertiesWithoutUndo();

            log.Add(isNew ? "○ 念力のカーソル: 作りました（紫のドーナツ形）" : "○ 念力のカーソル: 画像と色を入れ直しました");
        }

        //============================================================
        // リザルトが出たら HUD を消す
        //============================================================

        [MenuItem("Tools/Aura/HUD をリザルトで消えるようにする")]
        public static void ApplyResultHiderOnly()
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(UICanvasPrefabPath);
            try
            {
                var log = new List<string>();
                ApplyResultHider(prefabRoot.transform, log);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, UICanvasPrefabPath);
                Debug.Log("[HudDesignerSpriteSetup] PF_UICanvas の HUD をリザルトで消えるようにしました\n" + string.Join("\n", log));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static void ApplyResultHider(Transform root, List<string> log)
        {
            Transform hud = FindDeep(root, "HUD");
            if (hud == null)
            {
                log.Add("× HUD が見つからないので、リザルトで消す設定を入れられません");
                return;
            }
            if (hud.GetComponent<CanvasGroup>() == null)
            {
                hud.gameObject.AddComponent<CanvasGroup>();
            }
            if (hud.GetComponent<HudResultHider>() == null)
            {
                hud.gameObject.AddComponent<HudResultHider>();
                log.Add("○ HUD: リザルトが出たら消えるようにしました");
            }
            else
            {
                log.Add("○ HUD: リザルトで消す設定はもう入っています");
            }
        }

        //============================================================
        // 共通
        //============================================================

        private static Sprite LoadSprite(string fileName)
        {
            string path = $"{SpriteFolder}/{fileName}.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError($"[HudDesignerSpriteSetup] 画像が見つかりません: {path}");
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

        private static Transform FindDeep(Transform parent, string name)
        {
            foreach (Transform child in parent)
            {
                if (child.name == name)
                {
                    return child;
                }
                Transform found = FindDeep(child, name);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        private static Image CreateImage(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }
    }
}
