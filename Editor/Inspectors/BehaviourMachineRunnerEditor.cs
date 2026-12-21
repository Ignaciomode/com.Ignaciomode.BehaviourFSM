using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BehaviourFSM.Editor
{
    [CustomEditor(typeof(BehaviourMachineRunner))]
    public sealed class BehaviourMachineRunnerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var runner = (BehaviourMachineRunner)target;
            serializedObject.Update();

            var graphProp = serializedObject.FindProperty("graph");
            var initProp = serializedObject.FindProperty("initializeOnStart");
            var overridesProp = serializedObject.FindProperty("parameterOverrides");

            EditorGUILayout.PropertyField(graphProp);
            EditorGUILayout.PropertyField(initProp);

            if (runner.Graph != null)
            {
                if (GUILayout.Button("Open Behaviour FSM Editor", GUILayout.Height(26)))
                    BehaviourGraphWindow.OpenGraph(runner.Graph);

                DrawOverridesSection(runner, overridesProp);
            }

            if (EditorApplication.isPlaying && runner.Runtime != null)
            {
                DrawLiveRuntimeSection(runner);
                Repaint();
            }

            serializedObject.ApplyModifiedProperties();
        }

        private static void DrawOverridesSection(BehaviourMachineRunner runner, SerializedProperty overridesProp)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Per-NPC Parameter Overrides", EditorStyles.boldLabel);

            var graphParams = runner.Graph.parameters;
            if (graphParams == null || graphParams.Count == 0)
            {
                EditorGUILayout.HelpBox("Assign Blackboard parameters in the Behaviour Graph to add per-NPC overrides.", MessageType.Info);
                return;
            }

            var paramNames = new List<string>(graphParams.Count);
            foreach (var p in graphParams)
            {
                if (p != null && p.type != BlackboardParameterType.Trigger)
                    paramNames.Add(p.name);
            }

            for (int i = 0; i < overridesProp.arraySize; i++)
            {
                var elem = overridesProp.GetArrayElementAtIndex(i);
                var nameProp = elem.FindPropertyRelative("parameterName");
                var typeProp = elem.FindPropertyRelative("type");

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();

                int currentIdx = Mathf.Max(0, paramNames.IndexOf(nameProp.stringValue));
                if (paramNames.Count > 0)
                {
                    int newIdx = EditorGUILayout.Popup("Parameter", currentIdx, paramNames.ToArray());
                    string chosen = paramNames[newIdx];
                    nameProp.stringValue = chosen;
                    var def = runner.Graph.FindParameter(chosen);
                    if (def != null)
                        typeProp.enumValueIndex = (int)def.type;
                }
                else
                {
                    EditorGUILayout.LabelField("No non-trigger parameters");
                }

                if (GUILayout.Button("×", GUILayout.Width(22)))
                {
                    overridesProp.DeleteArrayElementAtIndex(i);
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    break;
                }
                EditorGUILayout.EndHorizontal();

                var pType = (BlackboardParameterType)typeProp.enumValueIndex;
                switch (pType)
                {
                    case BlackboardParameterType.Bool:
                        EditorGUILayout.PropertyField(elem.FindPropertyRelative("boolValue"), new GUIContent("Override Value"));
                        break;
                    case BlackboardParameterType.Int:
                        EditorGUILayout.PropertyField(elem.FindPropertyRelative("intValue"), new GUIContent("Override Value"));
                        break;
                    case BlackboardParameterType.Float:
                        EditorGUILayout.PropertyField(elem.FindPropertyRelative("floatValue"), new GUIContent("Override Value"));
                        break;
                    case BlackboardParameterType.String:
                        EditorGUILayout.PropertyField(elem.FindPropertyRelative("stringValue"), new GUIContent("Override Value"));
                        break;
                    case BlackboardParameterType.Vector3:
                        EditorGUILayout.PropertyField(elem.FindPropertyRelative("vector3Value"), new GUIContent("Override Value"));
                        break;
                    case BlackboardParameterType.Object:
                        EditorGUILayout.PropertyField(elem.FindPropertyRelative("objectValue"), new GUIContent("Override Value"));
                        break;
                }

                EditorGUILayout.EndVertical();
            }

            if (paramNames.Count > 0 && GUILayout.Button("+ Add Parameter Override"))
            {
                int idx = overridesProp.arraySize;
                overridesProp.InsertArrayElementAtIndex(idx);
                var elem = overridesProp.GetArrayElementAtIndex(idx);
                var firstDef = runner.Graph.FindParameter(paramNames[0]);
                elem.FindPropertyRelative("parameterName").stringValue = paramNames[0];
                if (firstDef != null)
                    elem.FindPropertyRelative("type").enumValueIndex = (int)firstDef.type;
            }
        }

        private static void DrawLiveRuntimeSection(BehaviourMachineRunner runner)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Live Runtime State", EditorStyles.boldLabel);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Running", runner.IsRunning ? "Yes" : "No");
            EditorGUILayout.LabelField("Active Path", runner.Runtime.GetActiveBreadcrumb());
            EditorGUILayout.LabelField("State Time", $"{runner.Runtime.StateElapsedTime:0.00}s");
            EditorGUILayout.LabelField("Actions Complete", runner.Runtime.AreActiveActionsComplete() ? "Yes" : "No");

            var bb = runner.Blackboard;
            if (bb != null)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Live Blackboard", EditorStyles.miniBoldLabel);
                foreach (var snap in bb.GetAllSnapshots())
                {
                    if (snap.Type == BlackboardParameterType.Trigger)
                    {
                        EditorGUILayout.BeginHorizontal();
                        EditorGUILayout.LabelField(snap.Name, GUILayout.Width(130));
                        if (GUILayout.Button("Fire Trigger"))
                            bb.SetTrigger(snap.Name);
                        EditorGUILayout.EndHorizontal();
                    }
                    else
                    {
                        EditorGUILayout.LabelField(snap.Name, snap.Value != null ? snap.Value.ToString() : "null");
                    }
                }
            }
            EditorGUILayout.EndVertical();
        }
    }

    [CustomEditor(typeof(BehaviourGraph))]
    public sealed class BehaviourGraphEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var graph = (BehaviourGraph)target;

            EditorGUILayout.LabelField("Behaviour FSM Graph", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("State Machines", graph.stateMachines.Count.ToString());
            EditorGUILayout.LabelField("Blackboard Parameters", graph.parameters.Count.ToString());

            EditorGUILayout.Space(6);
            if (GUILayout.Button("Open in Behaviour FSM Editor", GUILayout.Height(28)))
                BehaviourGraphWindow.OpenGraph(graph);

            if (GUILayout.Button("Validate Graph"))
            {
                var issues = BehaviourGraphOperations.ValidateGraph(graph);
                string msg = issues.Count == 0
                    ? "Validation passed with 0 issues!"
                    : string.Join("\n", issues.ConvertAll(i => $"[{i.Severity}] {i.Message}"));
                EditorUtility.DisplayDialog("Behaviour Graph Validation", msg, "OK");
            }
        }
    }
}
