using System.Collections;
using System.Collections.Generic;
using Aura.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace Aura.UI.Hud
{
    /// <summary>
    /// HP を「1 つ分 = アイコン 1 つ」で並べて表示する（左上のイルカの旗）。
    /// 見た目は「残っている HP の画像」「減った HP の画像」を差し替えるだけで変えられる。
    /// アイコンは「並べるアイコン」に置いた分を使い、最大 HP の方が多ければ「アイコンのひな形」を複製して足す
    /// </summary>
    public class PlayerLifeIconUI : PlayerHudElement
    {
        [Header("画像（デザイナー差し替え用）")]
        [Tooltip("残っている HP 1 つ分の画像。空ならアイコンに置いた画像のまま")]
        [SerializeField] private Sprite _fullSprite;

        [Tooltip("減った HP 1 つ分の画像。空なら、減った分のアイコンは消す")]
        [SerializeField] private Sprite _emptySprite;

        [Tooltip("残っている HP のアイコンの色（画像に掛ける色）")]
        [SerializeField] private Color _fullColor = Color.white;

        [Tooltip("減った HP のアイコンの色（「減った HP の画像」があるときだけ使う）")]
        [SerializeField] private Color _emptyColor = new Color(1f, 1f, 1f, 0.35f);

        [Header("並べ方")]
        [Tooltip("並べるアイコン。上から順に HP 1 つ目、2 つ目…になる。自由な位置に置きたいときは、ここに手で置いたアイコンを入れる")]
        [SerializeField] private List<Image> _icons = new List<Image>();

        [Tooltip("最大 HP が「並べるアイコン」より多いときに複製するアイコンのひな形。空なら複製しない")]
        [SerializeField] private Image _iconTemplate;

        [Tooltip("複製したアイコンを入れる親。Layout Group を付けておくと自動で並ぶ。空ならひな形と同じ親")]
        [SerializeField] private RectTransform _iconContainer;

        [Header("減ったときの演出")]
        [Tooltip("減ったアイコンが膨らんで消える（減った画像に変わる）までの時間（秒）。0 なら演出なし")]
        [SerializeField, Min(0f)] private float _loseDuration = 0.3f;

        [Tooltip("減ったアイコンが膨らむ最大の倍率")]
        [SerializeField, Min(1f)] private float _loseScale = 1.4f;

        [Tooltip("増えたアイコンがぽんと出るときの最大の倍率")]
        [SerializeField, Min(1f)] private float _gainScale = 1.25f;

        private readonly List<Coroutine> _animations = new List<Coroutine>();
        private readonly List<Sprite> _defaultSprites = new List<Sprite>();
        private int _previousHp = -1;

        private void Awake()
        {
            if (_iconTemplate != null)
            {
                // ひな形はシーン上に置いておくと邪魔なので隠しておく（複製の元にだけ使う）
                _iconTemplate.gameObject.SetActive(false);
            }
        }

        protected override void BindPlayer(Player player)
        {
            player.OnHpChanged += HandleHpChanged;
            _previousHp = -1;
            Refresh(player.CurrentHp, player.MaxHp);
        }

        protected override void UnbindPlayer(Player player)
        {
            player.OnHpChanged -= HandleHpChanged;
        }

        private void HandleHpChanged(int currentHp, int maxHp)
        {
            Refresh(currentHp, maxHp);
        }

        private void Refresh(int currentHp, int maxHp)
        {
            EnsureIconCount(maxHp);
            bool isInitial = _previousHp < 0;

            for (int i = 0; i < _icons.Count; i++)
            {
                Image icon = _icons[i];
                if (icon == null)
                {
                    continue;
                }
                StopAnimation(i);
                icon.rectTransform.localScale = Vector3.one;

                bool isInRange = i < maxHp;
                icon.gameObject.SetActive(isInRange);
                if (!isInRange)
                {
                    continue;
                }

                bool isFull = i < currentHp;
                bool isPreviouslyFull = !isInitial && i < _previousHp;
                if (isFull)
                {
                    ApplyFull(i);
                    if (!isInitial && !isPreviouslyFull && isActiveAndEnabled)
                    {
                        _animations[i] = StartCoroutine(AnimateGain(icon));
                    }
                }
                else if (isPreviouslyFull && _loseDuration > 0f && isActiveAndEnabled)
                {
                    _animations[i] = StartCoroutine(AnimateLose(i));
                }
                else
                {
                    ApplyEmpty(i);
                }
            }
            _previousHp = currentHp;
        }

        // 最大 HP に足りない分だけ、ひな形を複製して足す
        private void EnsureIconCount(int maxHp)
        {
            while (_icons.Count < maxHp && _iconTemplate != null)
            {
                Transform parent = _iconContainer != null ? _iconContainer : _iconTemplate.transform.parent;
                Image clone = Instantiate(_iconTemplate, parent, false);
                clone.name = $"{_iconTemplate.name}_{_icons.Count + 1}";
                clone.gameObject.SetActive(true);
                _icons.Add(clone);
            }
            while (_animations.Count < _icons.Count)
            {
                _animations.Add(null);
            }
            // 「残っている HP の画像」が空のときに、置いたときの画像へ戻せるよう覚えておく
            while (_defaultSprites.Count < _icons.Count)
            {
                Image icon = _icons[_defaultSprites.Count];
                _defaultSprites.Add(icon != null ? icon.sprite : null);
            }
        }

        private void ApplyFull(int index)
        {
            Image icon = _icons[index];
            icon.enabled = true;
            icon.sprite = _fullSprite != null ? _fullSprite : _defaultSprites[index];
            icon.color = _fullColor;
        }

        private void ApplyEmpty(int index)
        {
            Image icon = _icons[index];
            if (_emptySprite == null)
            {
                icon.enabled = false;
                return;
            }
            icon.enabled = true;
            icon.sprite = _emptySprite;
            icon.color = _emptyColor;
        }

        private void StopAnimation(int index)
        {
            if (index < _animations.Count && _animations[index] != null)
            {
                StopCoroutine(_animations[index]);
                _animations[index] = null;
            }
        }

        // 減った HP のアイコンが膨らみながら薄くなり、減った画像に変わる
        private IEnumerator AnimateLose(int index)
        {
            Image icon = _icons[index];
            ApplyFull(index);
            float elapsed = 0f;
            while (elapsed < _loseDuration)
            {
                // ポーズ中も HUD の演出は止めないよう、時間の流れに左右されない時間で進める
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / _loseDuration);
                float scale = Mathf.Lerp(1f, _loseScale, 1f - (1f - t) * (1f - t));
                icon.rectTransform.localScale = new Vector3(scale, scale, 1f);
                Color color = _fullColor;
                color.a *= 1f - t;
                icon.color = color;
                yield return null;
            }
            icon.rectTransform.localScale = Vector3.one;
            ApplyEmpty(index);
            _animations[index] = null;
        }

        // 回復した HP のアイコンが、ぽんと膨らんで戻る
        private IEnumerator AnimateGain(Image icon)
        {
            const float duration = 0.2f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float scale = Mathf.Lerp(1f, _gainScale, Mathf.Sin(t * Mathf.PI));
                icon.rectTransform.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }
            icon.rectTransform.localScale = Vector3.one;
        }
    }
}
