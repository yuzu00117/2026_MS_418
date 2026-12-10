using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aura.EnemyAI
{
    /// <summary>
    /// 敵AI用の軽量ステートマシン。
    /// 遷移時に必ず旧ステートの Exit と新ステートの Enter を順に呼び出し、状態変更を通知する。
    /// </summary>
    public class EnemyStateMachine
    {
        private readonly Dictionary<EnemyStateId, IEnemyState> _states = new Dictionary<EnemyStateId, IEnemyState>();
        private IEnemyState _currentState;

        public EnemyStateId CurrentStateId => _currentState != null ? _currentState.Id : EnemyStateId.Patrol;
        public bool IsRunning => _currentState != null;

        /// <summary>
        /// ステート遷移時に発火するイベント（遷移前, 遷移後）
        /// </summary>
        public event Action<EnemyStateId, EnemyStateId> OnStateChanged;

        public void RegisterState(IEnemyState state)
        {
            if (state == null)
            {
                return;
            }

            _states[state.Id] = state;
        }

        public void Initialize(EnemyStateId initialStateId)
        {
            if (!_states.TryGetValue(initialStateId, out IEnemyState initialState))
            {
                Debug.LogWarning($"[EnemyStateMachine] 初期ステート {initialStateId} が登録されていません。");
                return;
            }

            _currentState = initialState;
            _currentState.Enter();
        }

        public void ChangeState(EnemyStateId nextStateId, bool isForceReenter = false)
        {
            if (!_states.TryGetValue(nextStateId, out IEnemyState nextState))
            {
                Debug.LogWarning($"[EnemyStateMachine] ステート {nextStateId} は未登録のため遷移できません。");
                return;
            }

            if (!isForceReenter && _currentState != null && _currentState.Id == nextStateId)
            {
                return;
            }

            EnemyStateId previousStateId = CurrentStateId;
            bool hasPreviousState = _currentState != null;

            _currentState?.Exit();
            _currentState = nextState;

            if (hasPreviousState)
            {
                OnStateChanged?.Invoke(previousStateId, nextStateId);
            }

            _currentState.Enter();
        }

        public void Tick(float deltaTime)
        {
            _currentState?.Tick(deltaTime);
        }

        public void Stop()
        {
            _currentState?.Exit();
            _currentState = null;
        }
    }
}
