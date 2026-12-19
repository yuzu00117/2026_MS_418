using UnityEngine;

namespace Aura.HudFx
{
    /// <summary>
    /// HUD の演出で使う、HUD の部品を名前で探す処理。
    /// 試しの演出なので、プレハブを書き換えずに今の HUD（PF_UICanvas）の部品の名前から見つける
    /// </summary>
    internal static class HudFxUtility
    {
        /// <summary>シーンの中から、その名前の動いている物を探す。無ければ null</summary>
        public static Transform FindInScene(string name)
        {
            GameObject found = GameObject.Find(name);
            return found != null ? found.transform : null;
        }

        /// <summary>parent の子・孫の中から、その名前の物を探す（止めてある物も含む）。無ければ null</summary>
        public static Transform FindDeep(Transform parent, string name)
        {
            if (parent == null)
            {
                return null;
            }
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

        /// <summary>CanvasGroup が無ければ付けて返す</summary>
        public static CanvasGroup GetOrAddCanvasGroup(Component target)
        {
            if (target == null)
            {
                return null;
            }
            CanvasGroup group = target.GetComponent<CanvasGroup>();
            return group != null ? group : target.gameObject.AddComponent<CanvasGroup>();
        }
    }
}
