using Aura.ObjectInfo;
using Aura.PlayerControl;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Aura.UI.Hud.Editor
{
    /// <summary>
    /// 新しい HUD（HP・収集アイテム・ビーム用と念力用のカーソル・アビリティ）のひな形を、選んでいる Canvas の下に作るメニュー。
    /// 画像は仮の物（Unity 標準の丸や四角）を入れておくので、デザイナーの素材が来たら画像を差し替えるだけでよい
    /// </summary>
    public static class HudSetupMenu
    {
        private const string MenuPath = "GameObject/Aura/HUD のひな形を作る";

        // 仮に入れる Unity 標準の画像
        private const string SquareSpritePath = "UI/Skin/UISprite.psd";
        private const string CircleSpritePath = "UI/Skin/Knob.psd";

        // ひな形の位置と大きさ（Canvas の単位）。あとからプレハブで自由に直してよい
        private const float ScreenMargin = 20f;                    // 画面の隅からの余白

        private static readonly Vector2 LifeSize = new Vector2(160f, 130f);
        private const float LifeIconSpacing = 4f;
        private static readonly Vector2 LifeIconSize = new Vector2(130f, 56f);

        private static readonly Vector2 PopupSize = new Vector2(300f, 60f);
        private static readonly Color PopupBackgroundColor = new Color(0.2f, 0.3f, 0.6f, 0.85f);
        private const float PopupSlotsLeft = 12f;                  // なみだの列の、パネルの左端からの距離
        private const float PopupSlotsWidth = 140f;
        private const float PopupSlotSpacing = 6f;
        private const int CollectibleSlotCount = 3;
        private static readonly Vector2 PopupSlotSize = new Vector2(40f, 40f);

        private static readonly Vector2 ReticleSize = new Vector2(40f, 40f);

        private static readonly Vector2 BeamIconSize = new Vector2(110f, 60f);
        private static readonly Vector2 SubAbilityIconSize = new Vector2(60f, 60f);
        private static readonly Color BeamIconColor = new Color(0.05f, 0.12f, 0.12f, 1f);
        private static readonly Color KinesisIconColor = new Color(0.3f, 0.3f, 0.3f, 1f);
        private static readonly Color EchoIconColor = new Color(0.6f, 0.25f, 0.3f, 1f);

        private const float BeamKindOffsetX = 90f;                 // ビームの種類の丸の、ビームのアイコンの中心からの距離
        private static readonly Vector2 KindSlotSize = new Vector2(52f, 52f);
        private static readonly Vector2 KindSelectedMarkSize = new Vector2(58f, 58f);
        private static readonly Vector2 KindIconSize = new Vector2(48f, 48f);

        private static readonly Color CrossMarkColor = new Color(0.95f, 0.3f, 0.4f, 1f);
        private static readonly Vector2 CrossBarSize = new Vector2(48f, 6f);
        private const float CrossBarAngle = 45f;

        [MenuItem(MenuPath, false, 10)]
        private static void CreateHud(MenuCommand command)
        {
            Transform parent = Selection.activeTransform;
            if (parent == null || parent.GetComponentInParent<Canvas>(true) == null)
            {
                EditorUtility.DisplayDialog("HUD のひな形を作る", "ヒエラルキーで Canvas（またはその子）を選んでから実行してください。", "OK");
                return;
            }

            RectTransform root = CreateRect("HUD", parent);
            Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            root.gameObject.AddComponent<HudResultHider>();

            CreateLife(root);
            CreateCollectiblePopup(root);
            CreateBeamReticle(root);
            CreateKinesisReticle(root);
            CreateAbilities(root);

            Undo.RegisterCreatedObjectUndo(root.gameObject, "HUD のひな形を作る");
            Selection.activeGameObject = root.gameObject;
        }

        //============================================================
        // 左上: HP
        //============================================================

        private static void CreateLife(RectTransform root)
        {
            RectTransform life = CreateRect("Life", root);
            Place(life, new Vector2(0f, 1f), new Vector2(ScreenMargin, -ScreenMargin), LifeSize);
            VerticalLayoutGroup layout = life.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = LifeIconSpacing;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            Image template = CreateImage("LifeIcon", life, LoadBuiltinSprite(SquareSpritePath), Color.white);
            template.rectTransform.sizeDelta = LifeIconSize;

            PlayerLifeIconUI ui = life.gameObject.AddComponent<PlayerLifeIconUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("_iconTemplate").objectReferenceValue = template;
            so.FindProperty("_iconContainer").objectReferenceValue = life;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        //============================================================
        // 右上: 収集アイテム
        //============================================================

        private static void CreateCollectiblePopup(RectTransform root)
        {
            RectTransform popup = CreateRect("CollectiblePopup", root);
            Place(popup, new Vector2(1f, 1f), new Vector2(-ScreenMargin, -ScreenMargin), PopupSize);
            CanvasGroup group = popup.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            Image background = CreateImage("Background", popup, LoadBuiltinSprite(SquareSpritePath), PopupBackgroundColor);
            Stretch(background.rectTransform);

            RectTransform slots = CreateRect("Slots", popup);
            slots.anchorMin = new Vector2(0f, 0f);
            slots.anchorMax = new Vector2(0f, 1f);
            slots.pivot = new Vector2(0f, 0.5f);
            slots.anchoredPosition = new Vector2(PopupSlotsLeft, 0f);
            slots.sizeDelta = new Vector2(PopupSlotsWidth, 0f);
            HorizontalLayoutGroup layout = slots.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = PopupSlotSpacing;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var icons = new Image[CollectibleSlotCount];
            for (int i = 0; i < icons.Length; i++)
            {
                icons[i] = CreateImage($"Slot_{i}", slots, LoadBuiltinSprite(CircleSpritePath), Color.white);
                icons[i].rectTransform.sizeDelta = PopupSlotSize;
            }

            CollectiblePopupUI ui = popup.gameObject.AddComponent<CollectiblePopupUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("_panel").objectReferenceValue = group;
            SerializedProperty iconsProp = so.FindProperty("_slotIcons");
            iconsProp.arraySize = icons.Length;
            for (int i = 0; i < icons.Length; i++)
            {
                iconsProp.GetArrayElementAtIndex(i).objectReferenceValue = icons[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        //============================================================
        // 中央: ビーム用カーソル
        //============================================================

        private static void CreateBeamReticle(RectTransform root)
        {
            Image reticle = CreateImage("BeamReticle", root, LoadBuiltinSprite(CircleSpritePath), HudDesignerSpriteSetup.ElectromagneticColor);
            Place(reticle.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, ReticleSize);
            reticle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            reticle.gameObject.AddComponent<CanvasGroup>();
            reticle.gameObject.AddComponent<BeamReticleUI>();
        }

        //============================================================
        // 中央: 念力用カーソル
        //============================================================

        private static void CreateKinesisReticle(RectTransform root)
        {
            Image reticle = CreateImage("KinesisReticle", root, LoadBuiltinSprite(CircleSpritePath), HudDesignerSpriteSetup.KinesisColor);
            Place(reticle.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, ReticleSize);
            reticle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            reticle.gameObject.AddComponent<CanvasGroup>();
            reticle.gameObject.AddComponent<KinesisReticleUI>();
        }

        //============================================================
        // 下中央と右下: アビリティ
        //============================================================

        private static void CreateAbilities(RectTransform root)
        {
            RectTransform abilities = CreateRect("Abilities", root);
            Stretch(abilities);

            RectTransform icons = CreateRect("Icons", abilities);
            Stretch(icons);

            // ビーム: 展開すると両側にビームの種類の丸が出る
            RectTransform beam = CreateAbilityIcon("Icon_Beam", icons, BeamIconSize, BeamIconColor);
            GameObject beamKinds = CreateBeamKinds(beam);
            GameObject beamMark = CreateCrossMark(beam);

            RectTransform kinesis = CreateAbilityIcon("Icon_Kinesis", icons, SubAbilityIconSize, KinesisIconColor);
            GameObject kinesisMark = CreateCrossMark(kinesis);

            RectTransform echo = CreateAbilityIcon("Icon_Echolocation", icons, SubAbilityIconSize, EchoIconColor);
            GameObject echoMark = CreateCrossMark(echo);

            AbilityHudUI ui = abilities.gameObject.AddComponent<AbilityHudUI>();
            var so = new SerializedObject(ui);
            SerializedProperty list = so.FindProperty("_abilities");
            list.arraySize = 3;
            SetAbility(list.GetArrayElementAtIndex(0), PlayerAbility.Wave, beam, beamKinds, beamMark);
            SetAbility(list.GetArrayElementAtIndex(1), PlayerAbility.Phononkinesis, kinesis, null, kinesisMark);
            SetAbility(list.GetArrayElementAtIndex(2), PlayerAbility.Echolocation, echo, null, echoMark);
            so.ApplyModifiedPropertiesWithoutUndo();

            // 3 つの配置のパターンで使う枠（使用中・右下・常駐・中央に寄せる・よける）を、仮の位置にまとめて作る
            ui.CreateMissingSlots();
        }

        private static RectTransform CreateAbilityIcon(string name, RectTransform parent, Vector2 size, Color color)
        {
            Image image = CreateImage(name, parent, LoadBuiltinSprite(SquareSpritePath), color);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            return rect;
        }

        private static GameObject CreateBeamKinds(RectTransform beam)
        {
            RectTransform kinds = CreateRect("BeamKinds", beam);
            Stretch(kinds);

            Image ultrasound = CreateKindSlot("Kind_Ultrasound", kinds, new Vector2(-BeamKindOffsetX, 0f), HudDesignerSpriteSetup.UltrasoundColor, out GameObject ultrasoundMark);
            Image electromagnetic = CreateKindSlot("Kind_Electromagnetic", kinds, new Vector2(BeamKindOffsetX, 0f), HudDesignerSpriteSetup.ElectromagneticColor, out GameObject electromagneticMark);

            BeamKindSelectorUI selector = kinds.gameObject.AddComponent<BeamKindSelectorUI>();
            var so = new SerializedObject(selector);
            SerializedProperty slots = so.FindProperty("_slots");
            slots.arraySize = 2;
            SetKindSlot(slots.GetArrayElementAtIndex(0), WaveKind.Ultrasound, ultrasound, ultrasoundMark);
            SetKindSlot(slots.GetArrayElementAtIndex(1), WaveKind.Electromagnetic, electromagnetic, electromagneticMark);
            so.ApplyModifiedPropertiesWithoutUndo();
            return kinds.gameObject;
        }

        private static Image CreateKindSlot(string name, RectTransform parent, Vector2 position, Color color, out GameObject selectedMark)
        {
            RectTransform slot = CreateRect(name, parent);
            slot.anchorMin = slot.anchorMax = slot.pivot = new Vector2(0.5f, 0.5f);
            slot.anchoredPosition = position;
            slot.sizeDelta = KindSlotSize;

            // 選んでいる印（白い枠）は丸の後ろに置き、丸より少し大きくして縁に見せる
            Image mark = CreateImage("SelectedMark", slot, LoadBuiltinSprite(CircleSpritePath), Color.white);
            mark.rectTransform.sizeDelta = KindSelectedMarkSize;
            selectedMark = mark.gameObject;

            Image icon = CreateImage("Icon", slot, LoadBuiltinSprite(CircleSpritePath), color);
            icon.rectTransform.sizeDelta = KindIconSize;
            return icon;
        }

        // 使えないときの×印。仮に細い棒を 2 本交差させて作る（素材が来たら画像 1 枚に差し替えてよい）
        private static GameObject CreateCrossMark(RectTransform icon)
        {
            RectTransform mark = CreateRect("UnavailableMark", icon);
            Stretch(mark);
            for (int i = 0; i < 2; i++)
            {
                Image bar = CreateImage($"Bar_{i}", mark, LoadBuiltinSprite(SquareSpritePath), CrossMarkColor);
                bar.rectTransform.sizeDelta = CrossBarSize;
                bar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? CrossBarAngle : -CrossBarAngle);
            }
            mark.gameObject.SetActive(false);
            return mark.gameObject;
        }

        private static void SetAbility(SerializedProperty element, PlayerAbility ability, RectTransform icon, GameObject expanded, GameObject mark)
        {
            element.FindPropertyRelative("_ability").intValue = (int)ability;
            element.FindPropertyRelative("_icon").objectReferenceValue = icon;
            element.FindPropertyRelative("_expandedObject").objectReferenceValue = expanded;
            element.FindPropertyRelative("_unavailableMark").objectReferenceValue = mark;
        }

        private static void SetKindSlot(SerializedProperty element, WaveKind kind, Image icon, GameObject mark)
        {
            element.FindPropertyRelative("_kind").intValue = (int)kind;
            element.FindPropertyRelative("_icon").objectReferenceValue = icon;
            element.FindPropertyRelative("_selectedMark").objectReferenceValue = mark;
        }

        //============================================================
        // 共通
        //============================================================

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
        {
            RectTransform rect = CreateRect(name, parent);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        // 画面の隅（anchor）を基準に置く。pivot も同じ隅にして、位置がその隅からのずれになるようにする
        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static Sprite LoadBuiltinSprite(string path)
        {
            return AssetDatabase.GetBuiltinExtraResource<Sprite>(path);
        }
    }
}
