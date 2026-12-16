using Aura.ObjectInfo;
using Aura.PlayerControl;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Aura.UI.Hud.Editor
{
    /// <summary>
    /// 新しい HUD（HP・収集アイテム・ビーム用カーソル・アビリティ）のひな形を、選んでいる Canvas の下に作るメニュー。
    /// 画像は仮の物（Unity 標準の丸や四角）を入れておくので、デザイナーの素材が来たら画像を差し替えるだけでよい
    /// </summary>
    public static class HudSetupMenu
    {
        private const string MenuPath = "GameObject/Aura/HUD のひな形を作る";

        private static readonly Color PinkColor = new Color(0.85f, 0.45f, 0.8f, 1f);
        private static readonly Color CyanColor = new Color(0.3f, 0.8f, 0.85f, 1f);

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

            CreateLife(root);
            CreateCollectiblePopup(root);
            CreateBeamReticle(root);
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
            Place(life, new Vector2(0f, 1f), new Vector2(20f, -20f), new Vector2(160f, 130f));
            VerticalLayoutGroup layout = life.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            Image template = CreateImage("LifeIcon", life, LoadBuiltinSprite("UI/Skin/UISprite.psd"), Color.white);
            template.rectTransform.sizeDelta = new Vector2(130f, 56f);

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
            Place(popup, new Vector2(1f, 1f), new Vector2(-20f, -20f), new Vector2(300f, 60f));
            CanvasGroup group = popup.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            Image background = CreateImage("Background", popup, LoadBuiltinSprite("UI/Skin/UISprite.psd"), new Color(0.2f, 0.3f, 0.6f, 0.85f));
            Stretch(background.rectTransform);

            RectTransform slots = CreateRect("Slots", popup);
            slots.anchorMin = new Vector2(0f, 0f);
            slots.anchorMax = new Vector2(0f, 1f);
            slots.pivot = new Vector2(0f, 0.5f);
            slots.anchoredPosition = new Vector2(12f, 0f);
            slots.sizeDelta = new Vector2(140f, 0f);
            HorizontalLayoutGroup layout = slots.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var icons = new Image[3];
            for (int i = 0; i < icons.Length; i++)
            {
                icons[i] = CreateImage($"Slot_{i}", slots, LoadBuiltinSprite("UI/Skin/Knob.psd"), Color.white);
                icons[i].rectTransform.sizeDelta = new Vector2(40f, 40f);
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
            Image reticle = CreateImage("BeamReticle", root, LoadBuiltinSprite("UI/Skin/Knob.psd"), CyanColor);
            Place(reticle.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
            reticle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            reticle.gameObject.AddComponent<CanvasGroup>();
            reticle.gameObject.AddComponent<BeamReticleUI>();
        }

        //============================================================
        // 下中央と右下: アビリティ
        //============================================================

        private static void CreateAbilities(RectTransform root)
        {
            RectTransform abilities = CreateRect("Abilities", root);
            Stretch(abilities);

            RectTransform activeSlot = CreateRect("ActiveSlot", abilities);
            Place(activeSlot, new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(110f, 60f));
            activeSlot.pivot = new Vector2(0.5f, 0.5f);

            var idleSlots = new RectTransform[3];
            for (int i = 0; i < idleSlots.Length; i++)
            {
                idleSlots[i] = CreateRect($"IdleSlot_{i}", abilities);
                // 0 番を左にして、使用中のアビリティが抜けたら左から詰める
                Place(idleSlots[i], new Vector2(1f, 0f), new Vector2(-45f - (idleSlots.Length - 1 - i) * 70f, 45f), new Vector2(60f, 60f));
                idleSlots[i].pivot = new Vector2(0.5f, 0.5f);
            }

            RectTransform icons = CreateRect("Icons", abilities);
            Stretch(icons);

            // ビーム: 展開すると両側にビームの種類の丸が出る
            RectTransform beam = CreateAbilityIcon("Icon_Beam", icons, new Vector2(110f, 60f), new Color(0.05f, 0.12f, 0.12f, 1f));
            GameObject beamKinds = CreateBeamKinds(beam);
            GameObject beamMark = CreateCrossMark(beam);

            RectTransform kinesis = CreateAbilityIcon("Icon_Kinesis", icons, new Vector2(60f, 60f), new Color(0.3f, 0.3f, 0.3f, 1f));
            GameObject kinesisMark = CreateCrossMark(kinesis);

            RectTransform echo = CreateAbilityIcon("Icon_Echolocation", icons, new Vector2(60f, 60f), new Color(0.6f, 0.25f, 0.3f, 1f));
            GameObject echoMark = CreateCrossMark(echo);

            AbilityHudUI ui = abilities.gameObject.AddComponent<AbilityHudUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("_activeSlot").objectReferenceValue = activeSlot;
            SerializedProperty slotsProp = so.FindProperty("_idleSlots");
            slotsProp.arraySize = idleSlots.Length;
            for (int i = 0; i < idleSlots.Length; i++)
            {
                slotsProp.GetArrayElementAtIndex(i).objectReferenceValue = idleSlots[i];
            }
            SerializedProperty list = so.FindProperty("_abilities");
            list.arraySize = 3;
            SetAbility(list.GetArrayElementAtIndex(0), PlayerAbility.Wave, beam, beamKinds, beamMark);
            SetAbility(list.GetArrayElementAtIndex(1), PlayerAbility.Phononkinesis, kinesis, null, kinesisMark);
            SetAbility(list.GetArrayElementAtIndex(2), PlayerAbility.Echolocation, echo, null, echoMark);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static RectTransform CreateAbilityIcon(string name, RectTransform parent, Vector2 size, Color color)
        {
            Image image = CreateImage(name, parent, LoadBuiltinSprite("UI/Skin/UISprite.psd"), color);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            return rect;
        }

        private static GameObject CreateBeamKinds(RectTransform beam)
        {
            RectTransform kinds = CreateRect("BeamKinds", beam);
            Stretch(kinds);

            Image ultrasound = CreateKindSlot("Kind_Ultrasound", kinds, new Vector2(-90f, 0f), PinkColor, out GameObject ultrasoundMark);
            Image electromagnetic = CreateKindSlot("Kind_Electromagnetic", kinds, new Vector2(90f, 0f), CyanColor, out GameObject electromagneticMark);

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
            slot.sizeDelta = new Vector2(52f, 52f);

            // 選んでいる印（白い枠）は丸の後ろに置き、丸より少し大きくして縁に見せる
            Image mark = CreateImage("SelectedMark", slot, LoadBuiltinSprite("UI/Skin/Knob.psd"), Color.white);
            mark.rectTransform.sizeDelta = new Vector2(58f, 58f);
            selectedMark = mark.gameObject;

            Image icon = CreateImage("Icon", slot, LoadBuiltinSprite("UI/Skin/Knob.psd"), color);
            icon.rectTransform.sizeDelta = new Vector2(48f, 48f);
            return icon;
        }

        // 使えないときの×印。仮に細い棒を 2 本交差させて作る（素材が来たら画像 1 枚に差し替えてよい）
        private static GameObject CreateCrossMark(RectTransform icon)
        {
            RectTransform mark = CreateRect("UnavailableMark", icon);
            Stretch(mark);
            for (int i = 0; i < 2; i++)
            {
                Image bar = CreateImage($"Bar_{i}", mark, LoadBuiltinSprite("UI/Skin/UISprite.psd"), new Color(0.95f, 0.3f, 0.4f, 1f));
                bar.rectTransform.sizeDelta = new Vector2(48f, 6f);
                bar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 45f : -45f);
            }
            mark.gameObject.SetActive(false);
            return mark.gameObject;
        }

        private static void SetAbility(SerializedProperty element, PlayerAbility ability, RectTransform icon, GameObject expanded, GameObject mark)
        {
            element.FindPropertyRelative("Ability").intValue = (int)ability;
            element.FindPropertyRelative("Icon").objectReferenceValue = icon;
            element.FindPropertyRelative("ExpandedObject").objectReferenceValue = expanded;
            element.FindPropertyRelative("UnavailableMark").objectReferenceValue = mark;
        }

        private static void SetKindSlot(SerializedProperty element, WaveKind kind, Image icon, GameObject mark)
        {
            element.FindPropertyRelative("Kind").intValue = (int)kind;
            element.FindPropertyRelative("Icon").objectReferenceValue = icon;
            element.FindPropertyRelative("SelectedMark").objectReferenceValue = mark;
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
