using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aura.Toon.Editor
{
    /// <summary>
    /// MS/Toon のマテリアルインスペクタ。各プロパティに日本語のツールチップを付ける。
    /// 項目が多く名前だけでは効果が分かりにくいため、カーソルを合わせると意図が読めるようにする。
    /// 表示名・見出し・Toggle/Range などの見た目はシェーダー側の定義に任せ、GUIContent の説明文だけを足す。
    /// </summary>
    public class MSToonShaderGUI : ShaderGUI
    {
        // プロパティ名 -> 説明。キーは MS_Toon.shader の Properties 名と一致させること
        private static readonly Dictionary<string, string> Tooltips = new Dictionary<string, string>
        {
            // Base
            { "_BaseMap", "ベースとなる色テクスチャ。物体の地の色や模様を決める。" },
            { BaseColorName, "ベースマップに掛ける色。白で元のテクスチャそのまま、暗くすると全体が暗くなる。A(アルファ)を 255 より下げると半透明になり、輪郭線は自動でオフになる(Use Outline で戻せる)。255 に戻すと不透明・輪郭線ありに戻る。" },

            // Normal
            { "_UseNormalMap", "法線マップを使う。細かい凹凸の陰影を出せるが、Lite がオンの間は無効になる。" },
            { "_BumpMap", "表面の凹凸を表す法線マップ。陰影の境目に細かい凹凸が反映される。" },
            { "_BumpScale", "法線マップの強さ。上げるほど凹凸がはっきりし、0 で凹凸なしになる。" },

            // Emission
            { "_UseEmission", "自己発光を使う。ライトに関係なく光って見せたい部分に使う。" },
            { "_EmissionMap", "発光する場所を決めるテクスチャ。白い部分が発光色で光る。" },
            { "_EmissionColor", "発光の色と強さ(HDR)。明るくするほど強く光り、黒だと発光しない。" },

            // Toon Ramp
            { "_RampMap", "光の当たり具合を色に変換する 1D ランプ。左が暗部、右が明部で、トゥーン調の階調を決める。「Use Global Style」オン時はグローバルのランプが優先される。" },
            { "_Smoothness", "明暗の境目のぼかし具合。0 でくっきりしたトゥーン、上げるほど境目が柔らかくなる。" },
            { "_ShadowColor", "影の部分に乗せる色。影が真っ黒にならず、色味のある影にするために使う。" },
            { "_ShadowStrength", "影の色を乗せる強さ。0 で影色なし、1 で影色を最大限反映する。" },
            { "_AmbientTint", "周りの環境光に掛ける色味。白でそのまま。" },
            { "_AmbientStrength", "周りの環境光の強さ。0 で環境光なし(暗部が暗くなる)、1 でそのまま。" },

            // Rim
            { "_UseRim", "輪郭に沿った縁取りの光(リムライト)を使う。Lite がオンの間は無効になる。" },
            { "_RimColor", "リムライトの色。" },
            { "_RimPower", "リムの幅の絞り込み。上げるほど縁の細い範囲にだけ光が出る。" },
            { "_RimIntensity", "リムの明るさ。上げるほど縁の光が強く出る。" },

            // Specular
            { "_UseSpecular", "ハイライト(光の反射)を使う。Lite がオンの間は無効になる。" },
            { "_SpecularSize", "ハイライトの大きさ。上げるほどハイライトの範囲が広がる。" },
            { "_SpecularIntensity", "ハイライトの明るさ。上げるほど反射が強く出る。" },

            // Outline
            { UseOutlineName, "輪郭線を描く。半透明のときは外側のふちだけに線が出る。" },
            { "_UseGlobalOutline", "プロジェクト共通の輪郭線設定(ToonStyleProfile)を使う。オフにするとこのマテリアルの個別値で描く。" },
            { "_OutlineColor", "輪郭線の色。" },
            { "_OutlineWidth", "輪郭線の太さ(ワールド上の長さ)。カメラから遠い物ほど細く見える。オブジェクトの拡大率には影響されない。0 で輪郭線を描かない。" },
            { "_OutlineZOffset", "輪郭線をカメラから見て奥へずらす量(ワールド上の長さ)。重なった所の線が点線にちらつくのを防ぐ。大きくすると、近くの物に接する所の線も隠れる。" },

            // Gradient
            { "_GradientStrength", "オブジェクトの下側を暗くする強さ。0 でグラデーションなし、上げるほど足元が暗くなる。" },
            { "_GradientHeight", "グラデーションをかける高さ(ワールド長)。ピボットを基準に、この高さまで下から徐々に明るくなる。" },
            { "_GradientOffset", "グラデーションの開始位置のずらし量。上げるほど暗くなる範囲が狭くなる。" },

            // Style and Quality
            { "_UseGlobalStyle", "プロジェクト共通のスタイル設定(ToonStyleProfile)を使う。オフにするとこのマテリアルの個別値だけで描画する。" },
            { "_Lite", "モバイル向けの軽量モード。法線マップ・リム・スペキュラ・追加ライトを無効にして負荷を下げる。" },
            { "_Cull", "ポリゴンのどちら側の面を描かないか。Back で裏面を省略(通常)、Off で両面描画、Front で表面を省略。" },
        };

        private const float ToggleOnThreshold = 0.5f;
        private const string BaseColorName = "_BaseColor";
        private const string UseOutlineName = "_UseOutline";
        private const string SurfaceName = "_Surface";
        private const string SurfaceUndoName = "透明設定の変更";
        private const string UseGlobalOutlineName = "_UseGlobalOutline";
        private const string UseGlobalStyleName = "_UseGlobalStyle";
        private const string RampMapName = "_RampMap";
        private const string UndoName = "共通設定から個別設定へ切り替え";
        private const string NoticeUsingGlobal = "共通設定を使用中です(値を変えると個別設定に切り替わります)";
        private const string WarnNoGlobal = "共通設定が見つからないため反映されません(このマテリアルの値で描画されます)。SO_ToonProjectSettings を Preloaded Assets に登録し、Default Profile を設定してください。";
        private const string ProfileFieldLabel = "個別の設定ファイル";
        private const string ProfileFieldTooltip = "このマテリアルだけ別の値で描きたいときに ToonStyleProfile を登録する。登録すると値がマテリアルへ書き込まれ、共通設定を切り替えても変わらない。外すと共通設定に戻る。";
        private const string NoticeProfileHelp = "全体の見た目に従います。このマテリアルだけ変えたいときは、個別の設定ファイルを登録してください(同じマテリアルを使う物すべてに効きます)。";
        private const string NoticeOverriddenFormat = "個別の設定ファイル「{0}」の値です。変えるときは、そのファイルを編集してください。";
        private const string WarnMissingProfile = "登録された個別の設定ファイルが見つかりません(削除された可能性があります)。登録し直すか、外してください。";

        // 共通値で置換表示するグループ。トグルと、そのトグルがオンの間に置換されるプロパティ名を束ねる
        private sealed class GlobalGroup
        {
            public readonly string ToggleName;
            public readonly string[] MemberNames;

            public GlobalGroup(string toggleName, string[] memberNames)
            {
                ToggleName = toggleName;
                MemberNames = memberNames;
            }

            public bool Contains(string propertyName)
            {
                return System.Array.IndexOf(MemberNames, propertyName) >= 0;
            }

            // 通知はトグル自身かメンバーのうち最初に現れた行の手前に出す
            public bool Owns(string propertyName)
            {
                return propertyName == ToggleName || Contains(propertyName);
            }
        }

        private static readonly GlobalGroup[] Groups =
        {
            new GlobalGroup(UseGlobalOutlineName, new[]
            {
                "_OutlineColor", "_OutlineWidth",
            }),
            new GlobalGroup(UseGlobalStyleName, new[]
            {
                "_ShadowColor", "_ShadowStrength", "_AmbientTint", "_AmbientStrength", "_RimColor", "_RimPower", "_RimIntensity", "_Smoothness", RampMapName,
            }),
        };

        // プロパティ名 -> Profile の値。置換表示とコピーで同じ対応を使うためテーブルにまとめる
        private static readonly Dictionary<string, System.Func<ToonStyleProfile, Color>> ProfileColors =
            new Dictionary<string, System.Func<ToonStyleProfile, Color>>
            {
                { "_ShadowColor", p => p.ShadowColor },
                { "_AmbientTint", p => p.AmbientTint },
                { "_RimColor", p => p.RimColor },
                { "_OutlineColor", p => p.OutlineColor },
            };

        private static readonly Dictionary<string, System.Func<ToonStyleProfile, float>> ProfileFloats =
            new Dictionary<string, System.Func<ToonStyleProfile, float>>
            {
                { "_ShadowStrength", p => p.ShadowStrength },
                { "_AmbientStrength", p => p.AmbientStrength },
                { "_RimPower", p => p.RimPower },
                { "_RimIntensity", p => p.RimIntensity },
                { "_Smoothness", p => p.Smoothness },
                { "_OutlineWidth", p => p.OutlineWidth },
            };

        // Profile.Changed の購読は static で1つだけ持つ。インスタンスごとに登録するとインスペクタを閉じた後に残るため
        private static ToonStyleProfile s_subscribedProfile;

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            ToonStyleProfile profile = GetActiveProfile();
            SubscribeProfile(profile);

            ToonStyleProfile ownProfile = DrawOwnProfileField(materialEditor);

            // グループ見出しの通知は、各グループで最初に現れたプロパティの手前に1回だけ出す
            bool[] toggleOn = new bool[Groups.Length];
            bool[] overridden = new bool[Groups.Length];
            bool[] noticeShown = new bool[Groups.Length];
            for (int i = 0; i < Groups.Length; i++)
            {
                toggleOn[i] = IsToggleOn(FindProperty(Groups[i].ToggleName, properties, false));
                overridden[i] = IsOverriddenBy(ownProfile, Groups[i]);
            }

            foreach (MaterialProperty property in properties)
            {
                if (IsHidden(property))
                {
                    continue;
                }

                string name = property.name;
                if (name == BaseColorName || name == UseOutlineName)
                {
                    DrawSurfaceProperty(materialEditor, property);
                    continue;
                }

                int groupIndex = FindGroupIndex(name);
                GlobalGroup group = groupIndex >= 0 ? Groups[groupIndex] : null;

                // 個別の設定ファイルが受け持つ項目は、マテリアル側で直すと次の書き戻しで消えるため読み取り専用にする
                if (group != null && overridden[groupIndex] && Supplies(ownProfile, name))
                {
                    if (!noticeShown[groupIndex])
                    {
                        noticeShown[groupIndex] = true;
                        EditorGUILayout.HelpBox(string.Format(NoticeOverriddenFormat, ownProfile.name), MessageType.Info);
                    }
                    using (new EditorGUI.DisabledScope(true))
                    {
                        DrawProperty(materialEditor, property);
                    }
                    continue;
                }

                if (group != null && !noticeShown[groupIndex])
                {
                    noticeShown[groupIndex] = true;
                    DrawNotice(toggleOn[groupIndex], profile);
                }

                bool replace = profile != null && group != null && toggleOn[groupIndex] && group.Contains(name) && Supplies(profile, name);
                if (replace)
                {
                    DrawReplaced(materialEditor, properties, property, profile, group);
                }
                else
                {
                    DrawProperty(materialEditor, property);
                }
            }

            DrawStandardFooter(materialEditor);
        }

        // 複数選択時は先頭のマテリアルの登録を表示し、変更は選択中の全マテリアルへ行う
        private static ToonStyleProfile DrawOwnProfileField(MaterialEditor materialEditor)
        {
            var first = materialEditor.target as Material;
            ToonStyleProfile current = ToonMaterialProfileLink.GetProfile(first);
            bool mixed = false;
            foreach (Object target in materialEditor.targets)
            {
                if (ToonMaterialProfileLink.GetProfileGuid(target as Material) != ToonMaterialProfileLink.GetProfileGuid(first))
                {
                    mixed = true;
                    break;
                }
            }

            EditorGUI.showMixedValue = mixed;
            EditorGUI.BeginChangeCheck();
            var picked = (ToonStyleProfile)EditorGUILayout.ObjectField(
                new GUIContent(ProfileFieldLabel, ProfileFieldTooltip), current, typeof(ToonStyleProfile), false);
            EditorGUI.showMixedValue = false;
            if (EditorGUI.EndChangeCheck())
            {
                foreach (Object target in materialEditor.targets)
                {
                    ToonMaterialProfileLink.Register(target as Material, picked);
                }
                current = picked;
            }

            if (mixed)
            {
                return null;
            }
            if (current == null && !string.IsNullOrEmpty(ToonMaterialProfileLink.GetProfileGuid(first)))
            {
                EditorGUILayout.HelpBox(WarnMissingProfile, MessageType.Warning);
            }
            else if (current == null)
            {
                EditorGUILayout.HelpBox(NoticeProfileHelp, MessageType.None);
            }
            EditorGUILayout.Space();
            return current;
        }

        // 設定ファイルがこの項目の値を決めるか。ランプだけは未設定ならマテリアル自身のランプで描くため、受け持たない扱いにする
        // (描画側の扱いは ToonStyleProfile.WriteTo とシェーダーの共通ランプ判定に合わせる)
        private static bool Supplies(ToonStyleProfile profile, string propertyName)
        {
            return propertyName != RampMapName || profile.Ramp != null;
        }

        private static bool IsOverriddenBy(ToonStyleProfile ownProfile, GlobalGroup group)
        {
            if (ownProfile == null)
            {
                return false;
            }
            return group.ToggleName == UseGlobalOutlineName ? ownProfile.OverrideOutline : ownProfile.OverrideStyle;
        }

        private static int FindGroupIndex(string propertyName)
        {
            for (int i = 0; i < Groups.Length; i++)
            {
                if (Groups[i].Owns(propertyName))
                {
                    return i;
                }
            }
            return -1;
        }

        // シーンの Applier を優先し、無ければプロジェクトの共通設定。シェーダーへ反映する値と同じ判定を使う
        private static ToonStyleProfile GetActiveProfile()
        {
            return ToonProjectSettings.ResolveEffectiveProfile();
        }

        // 複数選択で値が割れているトグルは「共通使用中」と断定できないので、置換しない
        private static bool IsToggleOn(MaterialProperty toggle)
        {
            return toggle != null && !toggle.hasMixedValue && toggle.floatValue > ToggleOnThreshold;
        }

        private static void SubscribeProfile(ToonStyleProfile profile)
        {
            if (s_subscribedProfile == profile)
            {
                return;
            }
            if (s_subscribedProfile != null)
            {
                s_subscribedProfile.Changed -= OnProfileChanged;
            }
            s_subscribedProfile = profile;
            if (profile != null)
            {
                profile.Changed += OnProfileChanged;
            }
        }

        // Profile の値が変わったら、表示中の共通値を最新にするため全ビューを再描画する
        private static void OnProfileChanged()
        {
            InternalEditorUtility.RepaintAllViews();
        }

        private static void DrawNotice(bool toggleOn, ToonStyleProfile profile)
        {
            if (!toggleOn)
            {
                return;
            }
            if (profile == null)
            {
                EditorGUILayout.HelpBox(WarnNoGlobal, MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox(NoticeUsingGlobal, MessageType.Info);
            }
        }

        // MaterialProperty へ一時書き込みすると全ターゲットのアセットが変わるため、表示は自前のフィールドで描く。
        // 編集された時だけマテリアルへ確定する
        private static void DrawReplaced(MaterialEditor materialEditor, MaterialProperty[] properties, MaterialProperty property, ToonStyleProfile profile, GlobalGroup group)
        {
            GUIContent label = CreateLabel(property);
            Color newColor = Color.white;
            Texture newTexture = null;
            float newFloat = 0f;

            EditorGUI.BeginChangeCheck();
            switch (property.propertyType)
            {
                case UnityEngine.Rendering.ShaderPropertyType.Color:
                    newColor = EditorGUILayout.ColorField(label, GetProfileColor(property.name, profile));
                    break;
                case UnityEngine.Rendering.ShaderPropertyType.Texture:
                    newTexture = (Texture)EditorGUILayout.ObjectField(label, profile.Ramp, typeof(Texture), false);
                    break;
                case UnityEngine.Rendering.ShaderPropertyType.Range:
                    Vector2 limits = property.rangeLimits;
                    newFloat = EditorGUILayout.Slider(label, GetProfileFloat(property.name, profile), limits.x, limits.y);
                    break;
                default:
                    newFloat = EditorGUILayout.FloatField(label, GetProfileFloat(property.name, profile));
                    break;
            }
            if (!EditorGUI.EndChangeCheck())
            {
                return;
            }

            materialEditor.RegisterPropertyChangeUndo(UndoName);

            // (1) グループ全体に現在の共通値をコピーして見た目を保ち、(2) 編集値を上書きし、(3) 個別設定へ切り替える
            foreach (string groupName in group.MemberNames)
            {
                MaterialProperty target = FindProperty(groupName, properties, false);
                if (target != null)
                {
                    CopyProfileValue(target, profile);
                }
            }

            switch (property.propertyType)
            {
                case UnityEngine.Rendering.ShaderPropertyType.Color:
                    // アルファは使わない項目があるため、元のアルファを保つ
                    property.colorValue = new Color(newColor.r, newColor.g, newColor.b, property.colorValue.a);
                    break;
                case UnityEngine.Rendering.ShaderPropertyType.Texture:
                    property.textureValue = newTexture;
                    break;
                default:
                    property.floatValue = newFloat;
                    break;
            }

            MaterialProperty toggle = FindProperty(group.ToggleName, properties, false);
            if (toggle != null)
            {
                toggle.floatValue = 0f;
            }
        }

        private static void CopyProfileValue(MaterialProperty target, ToonStyleProfile profile)
        {
            switch (target.propertyType)
            {
                case UnityEngine.Rendering.ShaderPropertyType.Color:
                    Color c = GetProfileColor(target.name, profile);
                    target.colorValue = new Color(c.r, c.g, c.b, target.colorValue.a);
                    break;
                case UnityEngine.Rendering.ShaderPropertyType.Texture:
                    if (profile.Ramp != null)
                    {
                        target.textureValue = profile.Ramp;
                    }
                    break;
                default:
                    target.floatValue = GetProfileFloat(target.name, profile);
                    break;
            }
        }

        private static Color GetProfileColor(string name, ToonStyleProfile profile)
        {
            return ProfileColors[name](profile);
        }

        private static float GetProfileFloat(string name, ToonStyleProfile profile)
        {
            return ProfileFloats[name](profile);
        }

        // HideInInspector を尊重しないと内部用プロパティまで表示されてしまうため、ここで弾く
        private static bool IsHidden(MaterialProperty property)
        {
            return (property.propertyFlags & UnityEngine.Rendering.ShaderPropertyFlags.HideInInspector) != 0;
        }

        private static GUIContent CreateLabel(MaterialProperty property)
        {
            // 辞書に無い項目は説明なし(従来どおりの表示)
            Tooltips.TryGetValue(property.name, out string tooltip);
            return new GUIContent(property.displayName, tooltip);
        }

        private static void DrawProperty(MaterialEditor materialEditor, MaterialProperty property)
        {
            if (IsHidden(property))
            {
                return;
            }

            materialEditor.ShaderProperty(property, CreateLabel(property));
        }

        // 透明・輪郭線の切り替えにつながる項目。変更されたら描画設定も合わせる
        private static void DrawSurfaceProperty(MaterialEditor materialEditor, MaterialProperty property)
        {
            EditorGUI.BeginChangeCheck();
            DrawProperty(materialEditor, property);
            if (!EditorGUI.EndChangeCheck())
            {
                return;
            }

            materialEditor.RegisterPropertyChangeUndo(SurfaceUndoName);
            foreach (Object target in materialEditor.targets)
            {
                SyncSurface((Material)target);
            }
        }

        public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
        {
            base.AssignNewShaderToMaterial(material, oldShader, newShader);

            // シェーダーを替えると描画順が不透明用に戻るので、半透明だったマテリアルは半透明として設定し直す
            if (material.GetFloat(SurfaceName) > ToggleOnThreshold)
            {
                material.SetFloat(SurfaceName, 0f);
                SyncSurface(material);
            }
        }

        // 値は CameraBehavior の SetMaterialTransparent / SetMaterialOpaque とそろえる。
        // 例外は _ZWrite で、半透明 + 輪郭線ありのときは 1 にする(シェーダーの IsTransparentWithOutline が見る)
        private static void SyncSurface(Material material)
        {
            bool isTransparent = material.GetColor(BaseColorName).a < 1f;
            bool wasTransparent = material.GetFloat(SurfaceName) > ToggleOnThreshold;
            if (isTransparent != wasTransparent)
            {
                // 切り替わった瞬間だけ既定に戻す。毎回書くと、手動で選んだ輪郭線と描画順が消えるため
                material.SetFloat(UseOutlineName, isTransparent ? 0f : 1f);
                material.renderQueue = isTransparent ? (int)RenderQueue.Transparent : -1;
            }

            bool hasOutline = material.GetFloat(UseOutlineName) > ToggleOnThreshold;
            material.SetFloat(SurfaceName, isTransparent ? 1f : 0f);
            material.SetFloat("_SrcBlend", (float)(isTransparent ? BlendMode.SrcAlpha : BlendMode.One));
            material.SetFloat("_DstBlend", (float)(isTransparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)(isTransparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            material.SetFloat("_ZWrite", !isTransparent || hasOutline ? 1f : 0f);
            material.SetOverrideTag("RenderType", isTransparent ? "Transparent" : "Opaque");
            material.SetShaderPassEnabled("DepthOnly", !isTransparent);
        }

        // カスタム GUI にすると標準の下部欄が消えるので、同じものを明示的に描く
        private static void DrawStandardFooter(MaterialEditor materialEditor)
        {
            materialEditor.RenderQueueField();
            materialEditor.EnableInstancingField();
            materialEditor.DoubleSidedGIField();
        }
    }
}
