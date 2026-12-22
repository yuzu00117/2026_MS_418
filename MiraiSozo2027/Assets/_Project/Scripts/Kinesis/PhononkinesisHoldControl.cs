using System;
using System.Collections.Generic;
using Aura.Echolocation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Aura.Kinesis
{
    /// <summary>
    /// 念力の新版の操作。押した瞬間に画面中央へ最も近い物を 1 つ選び、押している間だけ持たせる。
    /// 選択と入力だけを受け持ち、運ぶ処理は Phononkinesis に任せる。
    /// </summary>
    [Serializable]
    public sealed class PhononkinesisHoldControl
    {
        private const float DefaultSelectionRadius = 0.2f;
        private const float MaxSelectionRadius = 0.5f;
        private const float HalfScreen = 0.5f;
        private const float MinViewDepth = 0.01f;
        private const float OcclusionEndMargin = 0.05f;
        private const int OcclusionBufferSize = 32;
        private const int ClosestPointIterationCount = 3;

        [Tooltip("画面中央からどこまで離れた物を選べるか（画面の高さを 1 とした割合）。\n" +
                 "0 にすると、中央で直接狙った物だけを選ぶ")]
        [SerializeField, Range(0f, MaxSelectionRadius)] private float _selectionRadius = DefaultSelectionRadius;

        private readonly RaycastHit[] _occlusionBuffer = new RaycastHit[OcclusionBufferSize];
        private readonly List<Candidate> _candidates = new List<Candidate>();
        // 毎フレーム GetComponent しないよう、対象ごとに一度だけ集めて覚えておく
        private readonly Dictionary<PhononkinesisTarget, TargetParts> _partsByTarget = new Dictionary<PhononkinesisTarget, TargetParts>();
        private readonly List<PhononkinesisTarget> _staleTargets = new List<PhononkinesisTarget>();

        /// <summary>今ボタンを押せば持てる物（無ければ null）。持っている間は null。</summary>
        public PhononkinesisTarget CurrentCandidate { get; private set; }

        /// <summary>毎フレームの入力と候補の更新。</summary>
        /// <param name="kinesis">運ぶ処理を受け持つ念力</param>
        /// <param name="holdAction">持つボタン</param>
        /// <param name="canStart">今、持ち始めてよいか（ほかの能力の使用中は false）</param>
        public void UpdateControl(Phononkinesis kinesis, InputAction holdAction, bool canStart)
        {
            if (!kinesis.isActiveAndEnabled)
            {
                Cancel(kinesis);
                return;
            }

            bool isPressed = holdAction.IsPressed();
            if (kinesis.IsActive)
            {
                // 1 フレームの間に離して押し直した場合も、離した扱いにする
                bool isKeepingHold = isPressed && !holdAction.WasReleasedThisFrame()
                    && kinesis.CurrentState == Phononkinesis.State.Holding;
                if (isKeepingHold)
                {
                    CurrentCandidate = null;
                    return;
                }
                kinesis.EndHold();
            }

            CurrentCandidate = canStart && holdAction.enabled ? FindCandidate(kinesis) : null;

            // 押した瞬間だけ持ち始める。空振りや強制解除の後は、押し直すまで拾わない
            if (CurrentCandidate != null && isPressed && holdAction.triggered)
            {
                PhononkinesisTarget target = CurrentCandidate;
                CurrentCandidate = null;
                kinesis.BeginHold(target);
            }
        }

        /// <summary>持っている物を離し、候補も消す。</summary>
        public void Cancel(Phononkinesis kinesis)
        {
            CurrentCandidate = null;
            kinesis.EndHold();
        }

        private PhononkinesisTarget FindCandidate(Phononkinesis kinesis)
        {
            if (kinesis.CameraTransform == null || kinesis.ViewCamera == null) return null;

            PruneParts();

            // 中央で直接狙っている物は、画面上の距離が 0 なので最優先にする
            PhononkinesisTarget direct = kinesis.FindDirectTarget();
            if (direct != null && !IsHiddenByEcho(GetParts(direct))) return direct;

            CollectCandidates(kinesis);
            return TakeNearestVisible(kinesis);
        }

        private void CollectCandidates(Phononkinesis kinesis)
        {
            _candidates.Clear();
            if (_selectionRadius <= 0f) return;

            IReadOnlyList<PhononkinesisTarget> targets = PhononkinesisTarget.ActiveTargets;
            for (int i = 0; i < targets.Count; i++)
            {
                PhononkinesisTarget target = targets[i];
                if (target == null || !target.CanBeGrabbed || target.transform.IsChildOf(kinesis.transform)) continue;

                TargetParts parts = GetParts(target);
                // 透明な物を選べると、隠れている場所が分かってしまう
                if (IsHiddenByEcho(parts)) continue;

                if (TryCreateCandidate(kinesis, target, parts.Colliders, out Candidate candidate))
                {
                    _candidates.Add(candidate);
                }
            }
        }

        // 対象のコライダーのうち、画面中央に最も近いものを代表にする
        private bool TryCreateCandidate(Phononkinesis kinesis, PhononkinesisTarget target, Collider[] colliders, out Candidate candidate)
        {
            candidate = default;
            bool hasCandidate = false;
            Vector3 origin = kinesis.OriginPosition;
            float maxDistance = kinesis.MaxRaycastDistance;

            foreach (Collider collider in colliders)
            {
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                if ((kinesis.GrabbableLayer & (1 << collider.gameObject.layer)) == 0) continue;
                // 射程外の物は、重い計算の前に外す
                if (collider.bounds.SqrDistance(origin) > maxDistance * maxDistance) continue;

                Vector3 point = FindPointNearestToAim(kinesis.CameraTransform, collider);
                if ((point - origin).sqrMagnitude > maxDistance * maxDistance) continue;
                if (!TryGetScreenDistance(kinesis, point, out float screenDistance, out float depth)) continue;
                if (screenDistance > _selectionRadius) continue;

                var found = new Candidate(target, collider, point, screenDistance, depth);
                if (!hasCandidate || found.IsNearerThan(candidate))
                {
                    candidate = found;
                    hasCandidate = true;
                }
            }
            return hasCandidate;
        }

        // 遮蔽のレイは負担が大きいので、近い順に調べて最初に見えた物で打ち切る
        private PhononkinesisTarget TakeNearestVisible(Phononkinesis kinesis)
        {
            while (_candidates.Count > 0)
            {
                int nearestIndex = 0;
                for (int i = 1; i < _candidates.Count; i++)
                {
                    if (_candidates[i].IsNearerThan(_candidates[nearestIndex])) nearestIndex = i;
                }

                Candidate nearest = _candidates[nearestIndex];
                if (IsVisible(kinesis, nearest)) return nearest.Target;
                _candidates.RemoveAt(nearestIndex);
            }
            return null;
        }

        private bool IsVisible(Phononkinesis kinesis, Candidate candidate)
        {
            if (HasClearPath(kinesis, candidate.Target, candidate.Point)) return true;

            // 端だけが隠れている物も選べるよう、中心でも確かめる
            Vector3 center = candidate.Collider.bounds.center;
            float maxDistance = kinesis.MaxRaycastDistance;
            return (center - kinesis.OriginPosition).sqrMagnitude <= maxDistance * maxDistance
                && TryGetScreenDistance(kinesis, center, out _, out _)
                && HasClearPath(kinesis, candidate.Target, center);
        }

        // 旧版と同じく、画面から見えていて、かつビームの始点からも届く物だけを通す
        private bool HasClearPath(Phononkinesis kinesis, PhononkinesisTarget target, Vector3 point)
        {
            return !IsBlocked(kinesis, target, kinesis.CameraTransform.position, point)
                && !IsBlocked(kinesis, target, kinesis.OriginPosition, point);
        }

        private bool IsBlocked(Phononkinesis kinesis, PhononkinesisTarget target, Vector3 from, Vector3 to)
        {
            Vector3 path = to - from;
            float pathLength = path.magnitude;
            // 対象が接している床や壁を遮蔽物と数えないよう、少し手前で止める
            float castDistance = pathLength - OcclusionEndMargin;
            if (castDistance <= 0f) return false;

            // 見えない判定用の領域（トリガー）は遮蔽物にしない
            int hitCount = Physics.RaycastNonAlloc(from, path / pathLength, _occlusionBuffer, castDistance,
                kinesis.GrabbableLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Transform hitTransform = _occlusionBuffer[i].collider.transform;
                if (hitTransform.IsChildOf(kinesis.transform) || hitTransform.IsChildOf(target.transform)) continue;
                return true;
            }
            return false;
        }

        // 大きな物でも端が中央に近ければ選べるよう、物の中心ではなく視線に最も近い点を使う
        private static Vector3 FindPointNearestToAim(Transform view, Collider collider)
        {
            Vector3 viewPosition = view.position;
            Vector3 viewForward = view.forward;
            Vector3 point = collider.bounds.center;
            // 「視線上の最も近い点」と「物の上の最も近い点」を交互に求めて近づける
            for (int i = 0; i < ClosestPointIterationCount; i++)
            {
                float depth = Mathf.Max(0f, Vector3.Dot(point - viewPosition, viewForward));
                point = GetClosestPoint(collider, viewPosition + viewForward * depth);
            }
            return point;
        }

        private static Vector3 GetClosestPoint(Collider collider, Vector3 position)
        {
            // Collider.ClosestPoint は凸でない形に使えないため、その場合は外接する箱で代える
            bool isExactSupported = collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                || (collider is MeshCollider mesh && mesh.convex);
            return isExactSupported ? collider.ClosestPoint(position) : collider.bounds.ClosestPoint(position);
        }

        // 画面中央からの距離を、画面の高さを 1 とした割合で求める。画面の外なら false。
        // 演出カメラの間も狙いがずれないよう、描画カメラの姿勢ではなく操作の基準の姿勢を使う
        private static bool TryGetScreenDistance(Phononkinesis kinesis, Vector3 point, out float distance, out float depth)
        {
            Transform view = kinesis.CameraTransform;
            Camera camera = kinesis.ViewCamera;
            Vector3 toPoint = point - view.position;
            distance = 0f;
            depth = Vector3.Dot(toPoint, view.forward);
            if (depth < MinViewDepth) return false;

            float screenHeight = 2f * depth * Mathf.Tan(camera.fieldOfView * HalfScreen * Mathf.Deg2Rad);
            var offset = new Vector2(Vector3.Dot(toPoint, view.right), Vector3.Dot(toPoint, view.up)) / screenHeight;
            distance = offset.magnitude;
            return Mathf.Abs(offset.x) <= HalfScreen * camera.aspect && Mathf.Abs(offset.y) <= HalfScreen;
        }

        private static bool IsHiddenByEcho(TargetParts parts)
        {
            EchoTarget echoTarget = parts.EchoTarget;
            return echoTarget != null && echoTarget.isActiveAndEnabled
                && echoTarget.State != EchoMaterializationState.Materialized;
        }

        private TargetParts GetParts(PhononkinesisTarget target)
        {
            if (!_partsByTarget.TryGetValue(target, out TargetParts parts))
            {
                parts = new TargetParts(target.GetComponentsInChildren<Collider>(true), target.GetComponentInParent<EchoTarget>(true));
                _partsByTarget.Add(target, parts);
            }
            return parts;
        }

        // 消えた対象の分を捨てる。覚えた数が有効な数より多いときだけ調べる
        private void PruneParts()
        {
            if (_partsByTarget.Count <= PhononkinesisTarget.ActiveTargets.Count) return;

            _staleTargets.Clear();
            foreach (PhononkinesisTarget target in _partsByTarget.Keys)
            {
                if (target == null || !target.isActiveAndEnabled) _staleTargets.Add(target);
            }
            foreach (PhononkinesisTarget target in _staleTargets)
            {
                _partsByTarget.Remove(target);
            }
        }

        private readonly struct TargetParts
        {
            public Collider[] Colliders { get; }
            public EchoTarget EchoTarget { get; }

            public TargetParts(Collider[] colliders, EchoTarget echoTarget)
            {
                Colliders = colliders;
                EchoTarget = echoTarget;
            }
        }

        private readonly struct Candidate
        {
            public PhononkinesisTarget Target { get; }
            public Collider Collider { get; }
            public Vector3 Point { get; }
            private readonly float _screenDistance;
            private readonly float _depth;

            public Candidate(PhononkinesisTarget target, Collider collider, Vector3 point, float screenDistance, float depth)
            {
                Target = target;
                Collider = collider;
                Point = point;
                _screenDistance = screenDistance;
                _depth = depth;
            }

            // 画面上で重なっているときは、手前の物を優先する
            public bool IsNearerThan(Candidate other)
            {
                return Mathf.Approximately(_screenDistance, other._screenDistance)
                    ? _depth < other._depth
                    : _screenDistance < other._screenDistance;
            }
        }
    }
}
