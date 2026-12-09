using UnityEditor;
using UnityEngine;

namespace Aura.EnemyAI.Editor
{
    /// <summary>
    /// EnemyAIController 用のカスタム Inspector。
    /// Patrol Type の選択に応じて対応する EnemyPatrolBase 派生コンポーネントを自動切替し、
    /// Point2Point 選択時には PatrolPoints / Point_0 の自動生成まで行う。
    /// </summary>
    [CustomEditor(typeof(EnemyAIController))]
    public class EnemyAIControllerEditor : UnityEditor.Editor
    {
        private const float InspectorSectionSpace = 4f;

        private SerializedProperty _patrolTypeProp;
        private SerializedProperty _chaseSpeedProp;
        private SerializedProperty _enemyProp;
        private SerializedProperty _moverProp;
        private SerializedProperty _sensorProp;
        private SerializedProperty _patrolProp;
        private SerializedProperty _attackProp;

        private void OnEnable()
        {
            _patrolTypeProp = serializedObject.FindProperty("_patrolType");
            _chaseSpeedProp = serializedObject.FindProperty("_chaseSpeed");
            _enemyProp = serializedObject.FindProperty("_enemy");
            _moverProp = serializedObject.FindProperty("_mover");
            _sensorProp = serializedObject.FindProperty("_sensor");
            _patrolProp = serializedObject.FindProperty("_patrol");
            _attackProp = serializedObject.FindProperty("_attack");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EnemyAIController controller = (EnemyAIController)target;

            // Script 欄（読み取り専用）
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField(
                    "Script",
                    MonoScript.FromMonoBehaviour(controller),
                    typeof(EnemyAIController),
                    false);
            }

            // Play モード中は現在ステートをリアルタイム表示
            if (Application.isPlaying)
            {
                EditorGUILayout.Space(InspectorSectionSpace);
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.EnumPopup("Current State (Runtime)", controller.CurrentStateId);
                }
                Repaint();
            }

            // Patrol Type 選択（変更時にコンポーネント構成を自動同期）
            bool hasPatrolTypeChanged = false;
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.PropertyField(_patrolTypeProp);
                hasPatrolTypeChanged = EditorGUI.EndChangeCheck();
            }

            EditorGUILayout.PropertyField(_chaseSpeedProp);

            EditorGUILayout.PropertyField(_enemyProp);
            EditorGUILayout.PropertyField(_moverProp);
            EditorGUILayout.PropertyField(_sensorProp);
            EditorGUILayout.PropertyField(_patrolProp);
            EditorGUILayout.PropertyField(_attackProp);

            serializedObject.ApplyModifiedProperties();

            EnemyPatrolType selectedType = (EnemyPatrolType)_patrolTypeProp.enumValueIndex;
            bool isPrefabAsset = PrefabUtility.IsPartOfPrefabAsset(controller.gameObject);

            if (isPrefabAsset)
            {
                EditorGUILayout.Space(InspectorSectionSpace);
                EditorGUILayout.HelpBox(
                    "Prefab アセット直接選択時は Patrol コンポーネントや PatrolPoints の自動構成を行いません。シーン配置または Prefab 編集モード上で設定してください。",
                    MessageType.Info);
                return;
            }

            if (hasPatrolTypeChanged && !Application.isPlaying)
            {
                SyncPatrolComponent(controller, selectedType);
            }
            else if (!Application.isPlaying && IsPatrolComponentMismatched(controller, selectedType))
            {
                EditorGUILayout.Space(InspectorSectionSpace);
                EditorGUILayout.HelpBox(
                    $"選択中の Patrol Type ({selectedType}) とアタッチされている Patrol コンポーネントが一致していません。",
                    MessageType.Warning);

                if (GUILayout.Button("Patrol コンポーネント構成を同期する"))
                {
                    SyncPatrolComponent(controller, selectedType);
                }
            }
        }

        private void SyncPatrolComponent(EnemyAIController controller, EnemyPatrolType patrolType)
        {
            if (controller == null)
            {
                return;
            }

            GameObject go = controller.gameObject;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Set Enemy Patrol Type ({patrolType})");

            // 選択種別と一致しない既存の EnemyPatrolBase を削除
            EnemyPatrolBase[] existingPatrols = go.GetComponents<EnemyPatrolBase>();
            EnemyPatrolBase matchedPatrol = null;

            for (int i = 0; i < existingPatrols.Length; i++)
            {
                EnemyPatrolBase patrol = existingPatrols[i];
                if (patrol == null)
                {
                    continue;
                }

                if (patrol.PatrolType == patrolType && matchedPatrol == null)
                {
                    matchedPatrol = patrol;
                }
                else
                {
                    Undo.DestroyObjectImmediate(patrol);
                }
            }

            // 選択種別に対応するコンポーネントがなければ追加
            if (matchedPatrol == null)
            {
                switch (patrolType)
                {
                    case EnemyPatrolType.Point2Point:
                        matchedPatrol = Undo.AddComponent<Point2PointPatrol>(go);
                        break;
                    case EnemyPatrolType.RandomWalk:
                        matchedPatrol = Undo.AddComponent<RandomWalkPatrol>(go);
                        break;
                    case EnemyPatrolType.None:
                    default:
                        matchedPatrol = null;
                        break;
                }
            }

            // EnemyAIController の _patrol 参照を更新
            serializedObject.Update();
            _patrolProp.objectReferenceValue = matchedPatrol;
            serializedObject.ApplyModifiedProperties();

            // Point2Point 選択時は PatrolPoints / Point_0 を自動生成してリスト登録
            if (matchedPatrol is Point2PointPatrol point2Point)
            {
                Point2PointPatrolEditor.EnsureInitialPatrolPoint(point2Point);
            }

            Undo.CollapseUndoOperations(undoGroup);
        }

        private static bool IsPatrolComponentMismatched(EnemyAIController controller, EnemyPatrolType expectedType)
        {
            EnemyPatrolBase[] existing = controller.GetComponents<EnemyPatrolBase>();

            if (expectedType == EnemyPatrolType.None)
            {
                return existing.Length > 0 || controller.Patrol != null;
            }

            if (existing.Length != 1)
            {
                return true;
            }

            return existing[0].PatrolType != expectedType || controller.Patrol != existing[0];
        }
    }
}
