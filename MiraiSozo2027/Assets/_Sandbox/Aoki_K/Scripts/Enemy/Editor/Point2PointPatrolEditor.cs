using UnityEditor;
using UnityEngine;

namespace Aura.EnemyAI.Editor
{
    /// <summary>
    /// Point2PointPatrol 用のカスタム Inspector。
    /// PatrolPoints コンテナおよび初期ポイント・追加ポイントの自動生成とリスト登録を行う。
    /// </summary>
    [CustomEditor(typeof(Point2PointPatrol))]
    public class Point2PointPatrolEditor : UnityEditor.Editor
    {
        private const float NewPointOffsetDistance = 2f;
        private const float InspectorSectionSpace = 6f;
        private const float CleanupButtonWidth = 115f;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            Point2PointPatrol patrol = (Point2PointPatrol)target;
            if (patrol == null)
            {
                return;
            }

            EditorGUILayout.Space(InspectorSectionSpace);

            if (PrefabUtility.IsPartOfPrefabAsset(patrol.gameObject))
            {
                EditorGUILayout.HelpBox(
                    "Prefab アセット直接選択時は子オブジェクトを自動生成できません。シーン配置済みオブジェクトまたは Prefab 編集モード上で操作してください。",
                    MessageType.Info);
                return;
            }

            if (Application.isPlaying)
            {
                EditorGUILayout.HelpBox(
                    "実行中は Awake 時にキャッシュされたワールド座標を巡回します（ポイントの追加・編集は非実行時に行ってください）。",
                    MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("+ 巡回ポイントを追加"))
                {
                    AddPatrolPoint(patrol);
                }

                if (HasNullEntries(patrol) && GUILayout.Button("Null 要素を整理", GUILayout.Width(CleanupButtonWidth)))
                {
                    CleanupNullEntries(patrol);
                }
            }
        }

        /// <summary>
        /// PatrolPoints コンテナを確保し、リストに有効なポイントが無い場合は初期ポイント（Enemy 位置）を生成して登録する。
        /// </summary>
        public static void EnsureInitialPatrolPoint(Point2PointPatrol patrol)
        {
            if (patrol == null || PrefabUtility.IsPartOfPrefabAsset(patrol.gameObject))
            {
                return;
            }

            SerializedObject so = new SerializedObject(patrol);
            so.Update();
            SerializedProperty pointsProp = so.FindProperty("_points");

            // すでに有効なポイントが1つ以上ある場合は何もしない
            if (HasAnyValidPoint(pointsProp))
            {
                return;
            }

            Transform container = FindOrCreateContainer(patrol.transform);

            // 既存の PatrolPoints 子オブジェクトがあればそれを再登録して再利用する
            if (container.childCount > 0)
            {
                pointsProp.ClearArray();
                for (int i = 0; i < container.childCount; i++)
                {
                    int index = pointsProp.arraySize;
                    pointsProp.InsertArrayElementAtIndex(index);
                    pointsProp.GetArrayElementAtIndex(index).objectReferenceValue = container.GetChild(i);
                }
                so.ApplyModifiedProperties();
                return;
            }

            // 初回生成：Enemy と同一位置に Point_0 を生成して自動登録
            Transform initialPoint = CreatePointObject(container, "Point_0", patrol.transform.position);
            pointsProp.ClearArray();
            pointsProp.InsertArrayElementAtIndex(0);
            pointsProp.GetArrayElementAtIndex(0).objectReferenceValue = initialPoint;
            so.ApplyModifiedProperties();
        }

        /// <summary>
        /// 新しい巡回ポイントを PatrolPoints 配下に生成し、リスト末尾へ追加する。
        /// </summary>
        public static void AddPatrolPoint(Point2PointPatrol patrol)
        {
            if (patrol == null || PrefabUtility.IsPartOfPrefabAsset(patrol.gameObject))
            {
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Add Patrol Point");

            SerializedObject so = new SerializedObject(patrol);
            so.Update();
            SerializedProperty pointsProp = so.FindProperty("_points");

            Transform container = FindOrCreateContainer(patrol.transform);
            Transform lastValidPoint = GetLastValidPoint(pointsProp);

            Vector3 spawnPosition = lastValidPoint != null
                ? lastValidPoint.position + patrol.transform.forward * NewPointOffsetDistance
                : patrol.transform.position;

            string pointName = GetNextPointName(container);
            Transform newPoint = CreatePointObject(container, pointName, spawnPosition);

            int index = pointsProp.arraySize;
            pointsProp.InsertArrayElementAtIndex(index);
            pointsProp.GetArrayElementAtIndex(index).objectReferenceValue = newPoint;
            so.ApplyModifiedProperties();

            Undo.CollapseUndoOperations(undoGroup);
            EditorGUIUtility.PingObject(newPoint.gameObject);
        }

        private static Transform FindOrCreateContainer(Transform enemyTransform)
        {
            Transform existing = enemyTransform.Find(Point2PointPatrol.PatrolPointsContainerName);
            if (existing != null)
            {
                return existing;
            }

            GameObject containerObj = new GameObject(Point2PointPatrol.PatrolPointsContainerName);
            Undo.RegisterCreatedObjectUndo(containerObj, "Create PatrolPoints Container");
            Undo.SetTransformParent(containerObj.transform, enemyTransform, "Parent PatrolPoints Container");
            containerObj.transform.localPosition = Vector3.zero;
            containerObj.transform.localRotation = Quaternion.identity;
            containerObj.transform.localScale = Vector3.one;
            return containerObj.transform;
        }

        private static Transform CreatePointObject(Transform container, string name, Vector3 worldPosition)
        {
            GameObject pointObj = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(pointObj, "Create Patrol Point");
            Undo.SetTransformParent(pointObj.transform, container, "Parent Patrol Point");
            pointObj.transform.position = worldPosition;
            pointObj.transform.localRotation = Quaternion.identity;
            pointObj.transform.localScale = Vector3.one;
            return pointObj.transform;
        }

        private static string GetNextPointName(Transform container)
        {
            int index = container.childCount;
            while (container.Find($"Point_{index}") != null)
            {
                index++;
            }
            return $"Point_{index}";
        }

        private static bool HasAnyValidPoint(SerializedProperty pointsProp)
        {
            if (pointsProp == null)
            {
                return false;
            }

            for (int i = 0; i < pointsProp.arraySize; i++)
            {
                if (pointsProp.GetArrayElementAtIndex(i).objectReferenceValue != null)
                {
                    return true;
                }
            }
            return false;
        }

        private static Transform GetLastValidPoint(SerializedProperty pointsProp)
        {
            if (pointsProp == null)
            {
                return null;
            }

            for (int i = pointsProp.arraySize - 1; i >= 0; i--)
            {
                Transform t = pointsProp.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                if (t != null)
                {
                    return t;
                }
            }
            return null;
        }

        private static bool HasNullEntries(Point2PointPatrol patrol)
        {
            SerializedObject so = new SerializedObject(patrol);
            SerializedProperty pointsProp = so.FindProperty("_points");
            if (pointsProp == null)
            {
                return false;
            }

            for (int i = 0; i < pointsProp.arraySize; i++)
            {
                if (pointsProp.GetArrayElementAtIndex(i).objectReferenceValue == null)
                {
                    return true;
                }
            }
            return false;
        }

        private static void CleanupNullEntries(Point2PointPatrol patrol)
        {
            SerializedObject so = new SerializedObject(patrol);
            so.Update();
            SerializedProperty pointsProp = so.FindProperty("_points");

            for (int i = pointsProp.arraySize - 1; i >= 0; i--)
            {
                if (pointsProp.GetArrayElementAtIndex(i).objectReferenceValue == null)
                {
                    pointsProp.DeleteArrayElementAtIndex(i);
                }
            }

            so.ApplyModifiedProperties();
        }
    }
}
