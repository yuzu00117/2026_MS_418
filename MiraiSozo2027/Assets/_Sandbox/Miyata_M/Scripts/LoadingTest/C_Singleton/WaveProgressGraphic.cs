using UnityEngine;
using UnityEngine.UI;

namespace LoadingTest.C
{
    /// <summary>
    /// 同じオブジェクトの Slider の進捗を、波線で描く UI 描画。
    /// 進捗までの区間を _fillColor、残りを _trackColor で塗る。
    /// Slider.onValueChanged で描き直すので、Update は使わない(静止した波線)。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class WaveProgressGraphic : MaskableGraphic
    {
        private const float MinWavelength = 1f; // 0除算防止
        private const float MinSampleSpacing = 1f; // 頂点数の増えすぎ防止
        private const int VerticesPerSample = 2; // 線の上端と下端

        [SerializeField] private Slider _slider;
        [SerializeField] private Color _fillColor = new Color(0.35f, 0.88f, 1f, 1f);
        [SerializeField] private Color _trackColor = new Color(0.2f, 0.3f, 0.42f, 1f);
        [SerializeField, Min(0f)] private float _amplitude = 6f; // 波の振れ幅(px)
        [SerializeField, Min(1f)] private float _wavelength = 80f; // 1周期の長さ(px)
        [SerializeField, Min(0.5f)] private float _thickness = 6f; // 線の太さ(px)
        [SerializeField, Min(1f)] private float _sampleSpacing = 4f; // 波を刻む間隔(px)。小さいほど滑らか

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_slider == null) _slider = GetComponent<Slider>();
            if (_slider != null) _slider.onValueChanged.AddListener(OnSliderValueChanged);
            SetVerticesDirty();
        }

        protected override void OnDisable()
        {
            if (_slider != null) _slider.onValueChanged.RemoveListener(OnSliderValueChanged);
            base.OnDisable();
        }

        private void OnSliderValueChanged(float value)
        {
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 0f) return;

            float fillX = rect.xMin + rect.width * (_slider != null ? _slider.normalizedValue : 0f);
            float wavelength = Mathf.Max(_wavelength, MinWavelength);
            float spacing = Mathf.Max(_sampleSpacing, MinSampleSpacing);
            int segmentCount = Mathf.Max(1, Mathf.CeilToInt(rect.width / spacing));
            float halfThickness = _thickness * 0.5f;
            float centerY = rect.center.y;

            // 計算量: O(segmentCount)。幅640px・間隔4pxで約160区間
            for (int i = 0; i <= segmentCount; i++)
            {
                float x = rect.xMin + rect.width * i / segmentCount;
                float waveY = centerY + _amplitude * Mathf.Sin(2f * Mathf.PI * (x - rect.xMin) / wavelength);
                Color32 vertexColor = (x <= fillX ? _fillColor : _trackColor) * color;

                vh.AddVert(new Vector3(x, waveY + halfThickness), vertexColor, Vector2.zero);
                vh.AddVert(new Vector3(x, waveY - halfThickness), vertexColor, Vector2.zero);

                if (i == 0) continue;
                int top = i * VerticesPerSample;
                vh.AddTriangle(top - 2, top, top - 1);
                vh.AddTriangle(top - 1, top, top + 1);
            }
        }
    }
}
