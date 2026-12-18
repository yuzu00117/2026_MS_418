// 透明な対象が「そこに何かある」と分かるように出す、ヒントの見え方の種類。
namespace Aura.Echolocation
{
    /// <summary>透明な間（指定があれば照射中も）に出す、ヒントの見え方。</summary>
    public enum EchoHiddenHintMode
    {
        // 先頭を今までと同じ見え方にしておくと、この設定が無い古いタグも見え方が変わらない。
        [UnityEngine.InspectorName("完全な透明")] None,
        [UnityEngine.InspectorName("陽炎（ゆがみ）")] HeatHaze,
        [UnityEngine.InspectorName("輪郭のほのかな光")] RimGlow,
        [UnityEngine.InspectorName("ノイズのちらつき")] Shimmer
    }
}
