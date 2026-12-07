using UnityEngine;

namespace Aura.Wave
{
    /// @brief 扇（近距離）の 1 発の情報。WaveEmitter が撃った瞬間に作り、扇の見た目の部品（IFanWaveView）に渡す
    /// 1 発の波面は、撃った位置から「速さ × 撃ってからの時間」だけ進んだ所にあり、波面が届いた物に波が渡る（GetFrontDistance）
    /// 見た目も波面に合わせて進めると、当たりと見た目がそろう
    /// 撃ち手についていく 1 発（IsFollowing）は、位置・向き・上の向きを、撃ち手の今の値（FanShotAnchor）から読む。
    /// 見た目の部品は、毎フレーム Origin・Direction・GetRotation を読み直せば、撃ち手についていく形で描ける
    public readonly struct FanShotInfo
    {
        private const float MinDirectionSqrMagnitude = 0.5f;  ///< 向きの長さの 2 乗がこれ未満なら、向きが入っていないとみなす（向きは長さ 1 のはず）
        private const float MinUpCrossSqrMagnitude = 0.0001f; ///< 向きと上の外積の長さの 2 乗がこれ未満なら、上が向きと平行とみなす

        private readonly Vector3 _origin;       ///< 撃った位置（ついていかない 1 発で使う）
        private readonly Vector3 _direction;    ///< 撃った向き（ついていかない 1 発で使う）
        private readonly Vector3 _up;           ///< 撃ったときの上の向き（ついていかない 1 発で使う）
        private readonly FanShotAnchor _anchor; ///< 撃ち手の今の位置と向き。null なら、撃った位置と向きのまま

        /// @param origin 撃った位置
        /// @param direction 撃った向き（正規化したもの）
        /// @param up 撃ったときの、出る位置の上の向き
        /// @param range 届く距離（m）
        /// @param halfAngle 扇の半角（度）
        /// @param speed 波面が進む速さ（m/s）
        /// @param startTime 撃った時刻（Time.time）
        /// @param type 波の種類
        /// @param anchor 撃ち手の今の位置と向き。渡すと、1 発は撃ち手についていく（位置・向き・上の向きを、ここから読む）。null なら撃った位置と向きのまま
        public FanShotInfo(Vector3 origin, Vector3 direction, Vector3 up, float range, float halfAngle, float speed,
            float startTime, WaveType type, FanShotAnchor anchor = null)
        {
            _origin = origin;
            _direction = direction;
            _up = up;
            _anchor = anchor;
            Range = range;
            HalfAngle = halfAngle;
            Speed = speed;
            StartTime = startTime;
            Type = type;
        }

        /// @brief 撃ち手についていく 1 発か。ついていく 1 発は、Origin・Direction・Up が撃ち手の今の値になる
        public bool IsFollowing => _anchor != null;

        /// @brief 波が広がる元の位置。ふつうは撃った位置で、撃った後に撃ち手が動いても、1 発はここから広がる
        /// 撃ち手についていく 1 発（IsFollowing）では、撃ち手の今の出る位置
        public Vector3 Origin => _anchor != null ? _anchor.Origin : _origin;

        /// @brief 波が進む向き（正規化したもの）。ふつうは撃った向き。撃ち手についていく 1 発では、撃ち手の今の向き
        public Vector3 Direction => _anchor != null ? _anchor.Direction : _direction;

        /// @brief 出る位置の上の向き（輪の見た目では、輪の面の向きを決めるのに使っている）。ふつうは撃ったときの値。撃ち手についていく 1 発では、今の値
        public Vector3 Up => _anchor != null ? _anchor.Up : _up;

        /// @brief 届く距離（m）。波面がここまで進むと、1 発の当たりは終わる
        public float Range { get; }

        /// @brief 扇の半角（度）。撃った向きからこの角度以内の物に当たる
        public float HalfAngle { get; }

        /// @brief 波面が進む速さ（m/s）
        public float Speed { get; }

        /// @brief 撃った時刻（Time.time）
        public float StartTime { get; }

        /// @brief 波の種類（色など）
        public WaveType Type { get; }

        /// @brief その時刻での波面の、撃った位置からの距離（m）
        /// @param time 時刻（Time.time）
        public float GetFrontDistance(float time)
        {
            return Mathf.Max(0.0f, time - StartTime) * Speed;
        }

        /// @brief 1 発の向き。+Z = 撃った向き、+Y = 上（Up を撃った向きと直交するよう立て直したもの）、+X = 右
        /// Up が撃った向きとほぼ平行なときは、右（Vector3.right）を上の代わりにする。泡の輪の見た目（ConeRingView）が、輪の向きに使う
        /// @return 1 発の向き
        public Quaternion GetRotation()
        {
            Vector3 forward = Direction.sqrMagnitude >= MinDirectionSqrMagnitude ? Direction : Vector3.forward;
            Vector3 up = Up;
            if (Vector3.Cross(forward, up).sqrMagnitude <= MinUpCrossSqrMagnitude)
            {
                up = Vector3.Cross(forward, Vector3.right).sqrMagnitude > MinUpCrossSqrMagnitude ? Vector3.right : Vector3.up;
            }
            return Quaternion.LookRotation(forward, up);
        }
    }

    /// @brief 撃ち手の今の出る位置と向き。WaveEmitter が毎フレーム書き直し、撃ち手についていく扇の 1 発（FanShotInfo）が読む
    /// 1 つの WaveEmitter が 1 つだけ持ち、ついていく 1 発はすべて同じ物を読む（どの 1 発も、今の撃ち手の位置からまっすぐ並ぶ）
    public sealed class FanShotAnchor
    {
        /// @brief 今の出る位置
        public Vector3 Origin { get; private set; }

        /// @brief 今の向き（正規化したもの）
        public Vector3 Direction { get; private set; } = Vector3.forward;

        /// @brief 今の、出る位置の上の向き
        public Vector3 Up { get; private set; } = Vector3.up;

        /// @brief 今の位置と向きを書き直す（WaveEmitter が呼ぶ）
        /// @param origin 出る位置
        /// @param direction 向き（正規化したもの）
        /// @param up 出る位置の上の向き
        internal void Set(Vector3 origin, Vector3 direction, Vector3 up)
        {
            Origin = origin;
            Direction = direction;
            Up = up;
        }
    }
}
