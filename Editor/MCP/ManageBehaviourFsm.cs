using System;
using System.Collections.Generic;
using System.Globalization;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Tools;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace BehaviourFSM.Editor.MCP
{
    /// <summary>
    /// Unity MCP tool exposing full read, authoring, validation, layout, and Play Mode
    /// inspection/control over Behaviour FSM graphs and NPC runners.
    /// </summary>
    [McpForUnityTool(
        "manage_behaviour_fsm",
        Description = "Read, author, validate, auto-layout, and live-control Behaviour FSM state machine graphs and NPC BehaviourMachineRunner components.",
        AutoRegister = true,
        Group = "core")]
    public static class ManageBehaviourFsm
    {
        public class Parameters
        {
            [ToolParameter("Action to perform: list_graphs, list_types, get_graph, validate_graph, graph_create, graph_add_parameter, graph_remove_parameter, graph_set_parameter_default, graph_add_state, graph_remove_state, graph_set_default_state, graph_add_sub_state_machine, graph_remove_sub_state_machine, graph_add_action, graph_update_action, graph_remove_action, graph_add_transition, graph_update_transition, graph_remove_transition, graph_reorder_transition, graph_add_condition, graph_update_condition, graph_remove_condition, graph_auto_layout, graph_open_window, runner_assign, runner_get_state, runner_set_parameter, runner_force_state")]
            public string action { get; set; }

            [ToolParameter("Asset path to the BehaviourGraph (e.g. Assets/AI/Guard.asset)", Required = false)]
            public string graph_path { get; set; }

            [ToolParameter("Target StateMachine ID or name (defaults to Root)", Required = false)]
            public string machine_id { get; set; }

            [ToolParameter("State name", Required = false)]
            public string state_name { get; set; }

            [ToolParameter("State ID or name", Required = false)]
            public string state_id { get; set; }

            [ToolParameter("Source kind for transition: State, Entry, AnyState, SubStateMachineExit", Required = false)]
            public string from_kind { get; set; }

            [ToolParameter("Source state or sub-machine ID/name", Required = false)]
            public string from_state { get; set; }

            [ToolParameter("Destination state or sub-machine ID/name", Required = false)]
            public string to_state { get; set; }

            [ToolParameter("Destination kind: State, SubStateMachine, Exit, ParentState", Required = false)]
            public string to_kind { get; set; }

            [ToolParameter("Blackboard parameter name", Required = false)]
            public string parameter_name { get; set; }

            [ToolParameter("Blackboard parameter type: Bool, Int, Float, Trigger, String, Vector3, Object", Required = false)]
            public string parameter_type { get; set; }

            [ToolParameter("Value for parameter default, live parameter, or override. For a Trigger parameter's default, the reset mode: WhenConsumed or EndOfTick", Required = false)]
            public object value { get; set; }

            [ToolParameter("Action or Condition class name (short or full)", Required = false)]
            public string type_name { get; set; }

            [ToolParameter("JSON object of field name -> value to patch onto an action or condition", Required = false)]
            public object fields { get; set; }

            [ToolParameter("Transition GUID", Required = false)]
            public string transition_id { get; set; }

            [ToolParameter("Zero-based index of an action or condition", Required = false)]
            public int? index { get; set; }

            [ToolParameter("New zero-based index when reordering transitions", Required = false)]
            public int? new_index { get; set; }

            [ToolParameter("Wait for all actions in the state to mark complete before transitioning", Required = false)]
            public bool? wait_for_completion { get; set; }

            [ToolParameter("Minimum seconds spent in state before transition can fire", Required = false)]
            public float? min_state_time { get; set; }

            [ToolParameter("Allow AnyState transition to re-enter the active state", Required = false)]
            public bool? can_transition_to_self { get; set; }

            [ToolParameter("Whether the created state/sub-machine becomes the default entry target", Required = false)]
            public bool? is_default { get; set; }

            [ToolParameter("Optional canvas X position", Required = false)]
            public float? position_x { get; set; }

            [ToolParameter("Optional canvas Y position", Required = false)]
            public float? position_y { get; set; }

            [ToolParameter("Target scene GameObject name, path, or instance ID for runner_* actions", Required = false)]
            public string target { get; set; }

            [ToolParameter("GameObject search method: by_name, by_path, by_id, by_tag", Required = false)]
            public string search_method { get; set; }

            [ToolParameter("Overwrite existing BehaviourGraph asset when creating", Required = false)]
            public bool? overwrite { get; set; }
        }

        public static object HandleCommand(JObject @params)
        {
            var p = NormalizeParams(@params);
            string action = p["action"]?.ToString();
            if (string.IsNullOrEmpty(action))
                return new ErrorResponse("'action' is required.");

            try
            {
                return action.ToLowerInvariant() switch
                {
                    "list_graphs" => ListGraphs(),
                    "list_types" => ListTypes(),
                    "get_graph" => GetGraph(p),
                    "validate_graph" => ValidateGraph(p),

                    "graph_create" => CreateGraph(p),
                    "graph_add_parameter" => AddParameter(p),
                    "graph_remove_parameter" => RemoveParameter(p),
                    "graph_set_parameter_default" => SetParameterDefault(p),

                    "graph_add_state" => AddState(p),
                    "graph_remove_state" => RemoveState(p),
                    "graph_set_default_state" => SetDefaultState(p),

                    "graph_add_sub_state_machine" => AddSubStateMachine(p),
                    "graph_remove_sub_state_machine" => RemoveSubStateMachine(p),

                    "graph_add_action" => AddAction(p),
                    "graph_update_action" => UpdateAction(p),
                    "graph_remove_action" => RemoveAction(p),

                    "graph_add_transition" => AddTransition(p),
                    "graph_update_transition" => UpdateTransition(p),
                    "graph_remove_transition" => RemoveTransition(p),
                    "graph_reorder_transition" => ReorderTransition(p),

                    "graph_add_condition" => AddCondition(p),
                    "graph_update_condition" => UpdateCondition(p),
                    "graph_remove_condition" => RemoveCondition(p),

                    "graph_auto_layout" => AutoLayout(p),
                    "graph_open_window" => OpenWindow(p),

                    "runner_assign" => RunnerAssign(p),
                    "runner_get_state" => RunnerGetState(p),
                    "runner_set_parameter" => RunnerSetParameter(p),
                    "runner_force_state" => RunnerForceState(p),

                    _ => new ErrorResponse($"Unknown action '{action}'.")
                };
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ManageBehaviourFsm] Action '{action}' failed: {ex}");
                return new ErrorResponse($"Action '{action}' failed: {ex.Message}");
            }
        }

        // ==================== Discovery & Read ====================

        private static object ListGraphs()
        {
            string[] guids = AssetDatabase.FindAssets("t:BehaviourGraph");
            var graphs = new List<object>(guids.Length);

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var graph = AssetDatabase.LoadAssetAtPath<BehaviourGraph>(path);
                if (graph == null) continue;

                graphs.Add(new
                {
                    guid,
                    path,
                    name = graph.name,
                    machineCount = graph.stateMachines.Count,
                    parameterCount = graph.parameters.Count
                });
            }

            return new SuccessResponse($"Found {graphs.Count} BehaviourGraph asset(s).", new { graphs });
        }

        private static object ListTypes()
        {
            var actions = SerializeTypeMetadata(BehaviourTypeRegistry.GetActionTypes());
            var conditions = SerializeTypeMetadata(BehaviourTypeRegistry.GetConditionTypes());
            return new SuccessResponse(
                $"Found {actions.Count} StateAction type(s) and {conditions.Count} TransitionCondition type(s).",
                new { actions, conditions });
        }

        private static object GetGraph(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out var path, out var err))
                return err;

            var machines = new List<object>();
            foreach (var m in graph.stateMachines)
            {
                if (m == null) continue;
                machines.Add(SerializeMachine(graph, m));
            }

            var parameters = new List<object>();
            foreach (var param in graph.parameters)
            {
                if (param == null) continue;
                parameters.Add(new
                {
                    name = param.name,
                    type = param.type.ToString(),
                    defaultValue = GetDefaultParameterValue(param)
                });
            }

            return new SuccessResponse($"Loaded BehaviourGraph '{graph.name}'.", new
            {
                path,
                name = graph.name,
                rootMachineId = graph.rootMachineId,
                parameters,
                machines
            });
        }

        private static object ValidateGraph(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out var path, out var err))
                return err;

            var issues = BehaviourGraphOperations.ValidateGraph(graph);
            var serialized = new List<object>(issues.Count);
            int errorCount = 0;
            int warningCount = 0;

            foreach (var issue in issues)
            {
                if (issue.Severity == GraphValidationSeverity.Error) errorCount++;
                else warningCount++;

                serialized.Add(new
                {
                    severity = issue.Severity.ToString(),
                    machineId = issue.MachineId,
                    machineName = issue.MachineName,
                    stateId = issue.StateId,
                    transitionId = issue.TransitionId,
                    message = issue.Message
                });
            }

            return new SuccessResponse(
                issues.Count == 0
                    ? $"Validation passed for '{path}' with 0 issues."
                    : $"Validation found {errorCount} error(s) and {warningCount} warning(s).",
                new { path, valid = errorCount == 0, errorCount, warningCount, issues = serialized });
        }

        // ==================== Graph Authoring ====================

        private static object CreateGraph(JObject p)
        {
            string path = SanitizeGraphPath(p["graphPath"]?.ToString());
            if (string.IsNullOrEmpty(path))
                return new ErrorResponse("'graph_path' is required (e.g. 'Assets/AI/Guard.asset').");

            bool overwrite = p["overwrite"]?.ToObject<bool>() ?? false;
            var graph = BehaviourGraphOperations.CreateGraph(path, overwrite);
            var root = graph.GetRootMachine();

            return new SuccessResponse($"Created BehaviourGraph at '{path}'.", new
            {
                path,
                name = graph.name,
                rootMachineId = root.id
            });
        }

        private static object AddParameter(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string paramName = p["parameterName"]?.ToString();
            if (string.IsNullOrEmpty(paramName))
                return new ErrorResponse("'parameter_name' is required.");

            string typeStr = p["parameterType"]?.ToString() ?? "Bool";
            if (!Enum.TryParse<BlackboardParameterType>(typeStr, ignoreCase: true, out var paramType))
                return new ErrorResponse($"Invalid parameter_type '{typeStr}'.");

            object defaultVal = ConvertToken(p["value"]);
            var created = BehaviourGraphOperations.AddParameter(graph, paramName, paramType, defaultVal);
            SaveGraph(graph);

            return new SuccessResponse($"Added parameter '{created.name}' ({created.type}).", new
            {
                name = created.name,
                type = created.type.ToString(),
                defaultValue = GetDefaultParameterValue(created)
            });
        }

        private static object RemoveParameter(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string paramName = p["parameterName"]?.ToString();
            if (!BehaviourGraphOperations.RemoveParameter(graph, paramName))
                return new ErrorResponse($"Parameter '{paramName}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Removed parameter '{paramName}'.");
        }

        private static object SetParameterDefault(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string paramName = p["parameterName"]?.ToString();
            object val = ConvertToken(p["value"]);
            if (!BehaviourGraphOperations.SetParameterDefault(graph, paramName, val))
                return new ErrorResponse($"Parameter '{paramName}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Updated default value for parameter '{paramName}'.");
        }

        private static object AddState(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string machineId = p["machineId"]?.ToString();
            string stateName = p["stateName"]?.ToString() ?? "New State";
            bool isDefault = p["isDefault"]?.ToObject<bool>() ?? false;
            Vector2? pos = ReadOptionalPosition(p);

            var machine = BehaviourGraphOperations.ResolveMachine(graph, machineId);
            if (machine == null)
                return new ErrorResponse($"Machine '{machineId}' not found.");

            var created = BehaviourGraphOperations.AddState(graph, machine.id, stateName, pos, isDefault);
            SaveGraph(graph);

            return new SuccessResponse($"Added state '{created.name}' to '{machine.name}'.", new
            {
                machineId = machine.id,
                stateId = created.id,
                stateName = created.name,
                isDefault = machine.defaultStateId == created.id
            });
        }

        private static object RemoveState(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string machineId = p["machineId"]?.ToString();
            string stateIdOrName = p["stateId"]?.ToString() ?? p["stateName"]?.ToString();
            if (!BehaviourGraphOperations.RemoveState(graph, machineId, stateIdOrName))
                return new ErrorResponse($"State '{stateIdOrName}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Removed state '{stateIdOrName}'.");
        }

        private static object SetDefaultState(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string machineId = p["machineId"]?.ToString();
            string stateIdOrName = p["stateId"]?.ToString() ?? p["stateName"]?.ToString();
            if (!BehaviourGraphOperations.SetDefaultState(graph, machineId, stateIdOrName))
                return new ErrorResponse($"State/Sub-Machine '{stateIdOrName}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Set '{stateIdOrName}' as default target.");
        }

        private static object AddSubStateMachine(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string parentId = p["machineId"]?.ToString();
            string subName = p["stateName"]?.ToString() ?? "Sub-StateMachine";
            bool isDefault = p["isDefault"]?.ToObject<bool>() ?? false;
            Vector2? pos = ReadOptionalPosition(p);

            var parent = BehaviourGraphOperations.ResolveMachine(graph, parentId);
            if (parent == null)
                return new ErrorResponse($"Parent machine '{parentId}' not found.");

            var created = BehaviourGraphOperations.AddSubStateMachine(graph, parent.id, subName, pos, isDefault);
            SaveGraph(graph);

            return new SuccessResponse($"Added Sub-State Machine '{created.name}' under '{parent.name}'.", new
            {
                parentMachineId = parent.id,
                machineId = created.id,
                name = created.name
            });
        }

        private static object RemoveSubStateMachine(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string parentId = p["machineId"]?.ToString();
            string childIdOrName = p["stateId"]?.ToString() ?? p["stateName"]?.ToString();
            if (!BehaviourGraphOperations.RemoveSubStateMachine(graph, parentId, childIdOrName))
                return new ErrorResponse($"Sub-State Machine '{childIdOrName}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Removed Sub-State Machine '{childIdOrName}'.");
        }

        private static object AddAction(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string machineId = p["machineId"]?.ToString();
            string stateIdOrName = p["stateId"]?.ToString() ?? p["stateName"]?.ToString();
            string typeName = p["typeName"]?.ToString();
            var actionType = BehaviourTypeRegistry.ResolveActionType(typeName);
            if (actionType == null)
                return new ErrorResponse($"StateAction type '{typeName}' not found. Call 'list_types' to inspect available types.");

            var fields = ExtractFieldsDictionary(p["fields"]);
            var created = BehaviourGraphOperations.AddAction(graph, machineId, stateIdOrName, actionType, fields);
            SaveGraph(graph);

            return new SuccessResponse($"Added action '{actionType.Name}' to state '{stateIdOrName}'.", new
            {
                type = actionType.FullName,
                summary = created.GetSummary(),
                fields = BehaviourGraphOperations.ExtractFieldsFromObject(created)
            });
        }

        private static object UpdateAction(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string machineId = p["machineId"]?.ToString();
            string stateIdOrName = p["stateId"]?.ToString() ?? p["stateName"]?.ToString();
            int index = p["index"]?.ToObject<int>() ?? -1;
            var fields = ExtractFieldsDictionary(p["fields"]);

            if (!BehaviourGraphOperations.UpdateActionFields(graph, machineId, stateIdOrName, index, fields))
                return new ErrorResponse($"Action at index {index} on state '{stateIdOrName}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Updated action {index} on state '{stateIdOrName}'.");
        }

        private static object RemoveAction(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string machineId = p["machineId"]?.ToString();
            string stateIdOrName = p["stateId"]?.ToString() ?? p["stateName"]?.ToString();
            int index = p["index"]?.ToObject<int>() ?? -1;

            if (!BehaviourGraphOperations.RemoveAction(graph, machineId, stateIdOrName, index))
                return new ErrorResponse($"Action at index {index} on state '{stateIdOrName}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Removed action {index} from state '{stateIdOrName}'.");
        }

        private static object AddTransition(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string machineId = p["machineId"]?.ToString();
            string fromKindStr = p["fromKind"]?.ToString() ?? "State";
            string fromState = p["fromState"]?.ToString();
            string toKindStr = p["toKind"]?.ToString() ?? "State";
            string toState = p["toState"]?.ToString();

            if (string.Equals(fromState, "Entry", StringComparison.OrdinalIgnoreCase))
                fromKindStr = "Entry";
            else if (string.Equals(fromState, "AnyState", StringComparison.OrdinalIgnoreCase) || string.Equals(fromState, "Any State", StringComparison.OrdinalIgnoreCase))
                fromKindStr = "AnyState";

            if (string.Equals(toState, "Exit", StringComparison.OrdinalIgnoreCase))
                toKindStr = "Exit";

            if (!Enum.TryParse<TransitionSourceKind>(fromKindStr, ignoreCase: true, out var srcKind))
                return new ErrorResponse($"Invalid from_kind '{fromKindStr}'.");
            if (!Enum.TryParse<TransitionTargetKind>(toKindStr, ignoreCase: true, out var dstKind))
                return new ErrorResponse($"Invalid to_kind '{toKindStr}'.");

            bool waitForCompletion = p["waitForCompletion"]?.ToObject<bool>() ?? false;
            float minTime = p["minStateTime"]?.ToObject<float>() ?? 0f;
            bool canToSelf = p["canTransitionToSelf"]?.ToObject<bool>() ?? false;

            var created = BehaviourGraphOperations.AddTransition(
                graph, machineId, srcKind, fromState, dstKind, toState,
                waitForCompletion, minTime, canToSelf);
            SaveGraph(graph);

            return new SuccessResponse($"Added transition '{created.id}'.", new
            {
                transitionId = created.id,
                targetKind = created.targetKind.ToString(),
                targetId = created.targetId,
                waitForStateCompletion = created.waitForStateCompletion,
                minStateTime = created.minStateTime
            });
        }

        private static object UpdateTransition(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string transitionId = p["transitionId"]?.ToString();
            bool? waitForCompletion = p["waitForCompletion"] != null ? p["waitForCompletion"].ToObject<bool>() : null;
            float? minTime = p["minStateTime"] != null ? p["minStateTime"].ToObject<float>() : null;
            bool? canToSelf = p["canTransitionToSelf"] != null ? p["canTransitionToSelf"].ToObject<bool>() : null;

            if (!BehaviourGraphOperations.UpdateTransitionSettings(graph, transitionId, waitForCompletion, minTime, canToSelf))
                return new ErrorResponse($"Transition '{transitionId}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Updated transition '{transitionId}'.");
        }

        private static object RemoveTransition(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string transitionId = p["transitionId"]?.ToString();
            if (!BehaviourGraphOperations.RemoveTransition(graph, transitionId))
                return new ErrorResponse($"Transition '{transitionId}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Removed transition '{transitionId}'.");
        }

        private static object ReorderTransition(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string transitionId = p["transitionId"]?.ToString();
            int newIndex = p["newIndex"]?.ToObject<int>() ?? 0;

            if (!BehaviourGraphOperations.ReorderTransition(graph, transitionId, newIndex))
                return new ErrorResponse($"Transition '{transitionId}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Reordered transition '{transitionId}' to index {newIndex}.");
        }

        private static object AddCondition(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string transitionId = p["transitionId"]?.ToString();
            string typeName = p["typeName"]?.ToString() ?? nameof(ParameterCondition);
            var condType = BehaviourTypeRegistry.ResolveConditionType(typeName);
            if (condType == null)
                return new ErrorResponse($"TransitionCondition type '{typeName}' not found. Call 'list_types' to inspect available types.");

            var fields = ExtractFieldsDictionary(p["fields"]);
            var created = BehaviourGraphOperations.AddCondition(graph, transitionId, condType, fields);
            SaveGraph(graph);

            return new SuccessResponse($"Added condition '{condType.Name}' to transition '{transitionId}'.", new
            {
                type = condType.FullName,
                summary = created.GetSummary(),
                fields = BehaviourGraphOperations.ExtractFieldsFromObject(created)
            });
        }

        private static object UpdateCondition(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string transitionId = p["transitionId"]?.ToString();
            int index = p["index"]?.ToObject<int>() ?? -1;
            var fields = ExtractFieldsDictionary(p["fields"]);

            if (!BehaviourGraphOperations.UpdateConditionFields(graph, transitionId, index, fields))
                return new ErrorResponse($"Condition at index {index} on transition '{transitionId}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Updated condition {index} on transition '{transitionId}'.");
        }

        private static object RemoveCondition(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out _, out var err))
                return err;

            string transitionId = p["transitionId"]?.ToString();
            int index = p["index"]?.ToObject<int>() ?? -1;

            if (!BehaviourGraphOperations.RemoveCondition(graph, transitionId, index))
                return new ErrorResponse($"Condition at index {index} on transition '{transitionId}' not found.");

            SaveGraph(graph);
            return new SuccessResponse($"Removed condition {index} from transition '{transitionId}'.");
        }

        private static object AutoLayout(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out var path, out var err))
                return err;

            string machineId = p["machineId"]?.ToString();
            if (string.IsNullOrEmpty(machineId))
                BehaviourGraphOperations.AutoLayoutAll(graph);
            else
                BehaviourGraphOperations.AutoLayoutMachine(graph, machineId);

            SaveGraph(graph);
            return new SuccessResponse($"Auto-laid out BehaviourGraph '{path}'.");
        }

        private static object OpenWindow(JObject p)
        {
            if (!TryLoadGraph(p, out var graph, out var path, out var err))
                return err;

            BehaviourGraphWindow.OpenGraph(graph);
            return new SuccessResponse($"Opened Behaviour FSM Editor for '{path}'.");
        }

        // ==================== Runner & Runtime Control ====================

        private static object RunnerAssign(JObject p)
        {
            var go = FindTargetGameObject(p, out var err);
            if (go == null) return err;

            if (!TryLoadGraph(p, out var graph, out var path, out var graphErr))
                return graphErr;

            var runner = go.GetComponent<BehaviourMachineRunner>();
            if (runner == null)
                runner = Undo.AddComponent<BehaviourMachineRunner>(go);

            Undo.RecordObject(runner, "Assign BehaviourGraph");
            runner.SetGraph(graph, startImmediately: EditorApplication.isPlaying);
            EditorUtility.SetDirty(runner);

            return new SuccessResponse($"Assigned '{path}' to '{go.name}'.", new
            {
                gameObject = go.name,
                instanceId = go.GetInstanceID(),
                graphPath = path,
                isRunning = runner.IsRunning
            });
        }

        private static object RunnerGetState(JObject p)
        {
            var go = FindTargetGameObject(p, out var err);
            if (go == null) return err;

            var runner = go.GetComponent<BehaviourMachineRunner>();
            if (runner == null)
                return new ErrorResponse($"GameObject '{go.name}' does not have a BehaviourMachineRunner component.");

            var rt = runner.Runtime;
            if (rt == null)
            {
                return new SuccessResponse($"Runner on '{go.name}' is not initialized.", new
                {
                    gameObject = go.name,
                    graphName = runner.Graph != null ? runner.Graph.name : null,
                    isRunning = false
                });
            }

            var bbValues = new Dictionary<string, object>();
            foreach (var snap in rt.Blackboard.GetAllSnapshots())
            {
                bbValues[snap.Name] = snap.Value switch
                {
                    UnityEngine.Object uo => uo != null ? uo.name : null,
                    Vector3 v3 => new { x = v3.x, y = v3.y, z = v3.z },
                    Vector2 v2 => new { x = v2.x, y = v2.y },
                    Color c => new { r = c.r, g = c.g, b = c.b, a = c.a },
                    _ => snap.Value
                };
            }

            var actionStates = new List<object>();
            foreach (var act in rt.GetActiveRuntimeActions())
            {
                actionStates.Add(new
                {
                    type = act.GetType().Name,
                    summary = act.GetSummary(),
                    isComplete = act.IsComplete
                });
            }

            var recent = new List<object>();
            foreach (var tr in rt.RecentTransitions)
            {
                recent.Add(new
                {
                    time = tr.Time,
                    from = tr.FromStateName,
                    to = tr.ToStateName,
                    transitionId = tr.TransitionId
                });
            }

            return new SuccessResponse($"Runner state for '{go.name}'.", new
            {
                gameObject = go.name,
                graphName = runner.Graph != null ? runner.Graph.name : null,
                isRunning = rt.IsRunning,
                activeStateId = rt.ActiveStateId,
                activeStateName = rt.ActiveStateName,
                activeBreadcrumb = rt.GetActiveBreadcrumb(),
                stateElapsedTime = rt.StateElapsedTime,
                allActionsComplete = rt.AreActiveActionsComplete(),
                actions = actionStates,
                blackboard = bbValues,
                recentTransitions = recent
            });
        }

        private static object RunnerSetParameter(JObject p)
        {
            var go = FindTargetGameObject(p, out var err);
            if (go == null) return err;

            var runner = go.GetComponent<BehaviourMachineRunner>();
            if (runner?.Blackboard == null)
                return new ErrorResponse($"Runner on '{go.name}' has no active runtime Blackboard (enter Play Mode first).");

            string paramName = p["parameterName"]?.ToString();
            if (!runner.Blackboard.TryGetType(paramName, out var pType))
                return new ErrorResponse($"Parameter '{paramName}' does not exist on '{go.name}'.");

            object rawVal = ConvertToken(p["value"]);
            switch (pType)
            {
                case BlackboardParameterType.Bool:
                    runner.SetBool(paramName, Convert.ToBoolean(rawVal, CultureInfo.InvariantCulture));
                    break;
                case BlackboardParameterType.Int:
                    runner.SetInt(paramName, Convert.ToInt32(rawVal, CultureInfo.InvariantCulture));
                    break;
                case BlackboardParameterType.Float:
                    runner.SetFloat(paramName, Convert.ToSingle(rawVal, CultureInfo.InvariantCulture));
                    break;
                case BlackboardParameterType.Trigger:
                    runner.SetTrigger(paramName);
                    break;
                case BlackboardParameterType.String:
                    runner.SetString(paramName, rawVal?.ToString() ?? string.Empty);
                    break;
                default:
                    return new ErrorResponse($"Live setting for type '{pType}' is not supported via MCP.");
            }

            return new SuccessResponse($"Set '{paramName}' on '{go.name}'.");
        }

        private static object RunnerForceState(JObject p)
        {
            var go = FindTargetGameObject(p, out var err);
            if (go == null) return err;

            var runner = go.GetComponent<BehaviourMachineRunner>();
            if (runner?.Runtime == null)
                return new ErrorResponse($"Runner on '{go.name}' has no active runtime.");

            string stateIdOrName = p["stateId"]?.ToString() ?? p["stateName"]?.ToString();
            if (!runner.ForceState(stateIdOrName))
                return new ErrorResponse($"Could not force state '{stateIdOrName}' on '{go.name}'.");

            return new SuccessResponse($"Forced '{go.name}' into state '{runner.Runtime.ActiveStateName}'.", new
            {
                activeStateId = runner.Runtime.ActiveStateId,
                activeStateName = runner.Runtime.ActiveStateName
            });
        }

        // ==================== Serialization & Helpers ====================

        private static bool TryLoadGraph(JObject p, out BehaviourGraph graph, out string path, out object error)
        {
            graph = null;
            path = SanitizeGraphPath(p["graphPath"]?.ToString());
            if (string.IsNullOrEmpty(path))
            {
                error = new ErrorResponse("'graph_path' is required.");
                return false;
            }

            graph = AssetDatabase.LoadAssetAtPath<BehaviourGraph>(path);
            if (graph == null)
            {
                error = new ErrorResponse($"BehaviourGraph not found at '{path}'.");
                return false;
            }

            error = null;
            return true;
        }

        private static string SanitizeGraphPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return null;
            string sanitized = AssetPathUtility.SanitizeAssetPath(rawPath);
            if (sanitized != null && !sanitized.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                sanitized += ".asset";
            return sanitized;
        }

        private static void SaveGraph(BehaviourGraph graph)
        {
            EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssets();
        }

        private static GameObject FindTargetGameObject(JObject p, out object error)
        {
            var targetToken = p["target"];
            if (targetToken == null || string.IsNullOrEmpty(targetToken.ToString()))
            {
                error = new ErrorResponse("'target' GameObject is required.");
                return null;
            }

            string method = p["searchMethod"]?.ToString() ?? "by_name";
            var go = GameObjectLookup.FindByTarget(targetToken, method, includeInactive: true);
            if (go == null)
            {
                error = new ErrorResponse($"GameObject '{targetToken}' not found using '{method}'.");
                return null;
            }

            error = null;
            return go;
        }

        private static List<object> SerializeTypeMetadata(IReadOnlyList<BehaviourTypeMetadata> list)
        {
            var result = new List<object>(list.Count);
            foreach (var m in list)
            {
                var fields = new List<object>(m.Fields.Count);
                foreach (var f in m.Fields)
                {
                    fields.Add(new
                    {
                        name = f.Name,
                        type = f.FieldType,
                        enumOptions = f.EnumOptions
                    });
                }

                result.Add(new
                {
                    fullName = m.FullName,
                    shortName = m.ShortName,
                    displayName = m.DisplayName,
                    category = m.Category,
                    description = m.Description,
                    fields
                });
            }
            return result;
        }

        private static object SerializeMachine(BehaviourGraph graph, StateMachineData m)
        {
            var states = new List<object>();
            foreach (var s in m.states)
            {
                if (s == null) continue;
                var actions = new List<object>();
                foreach (var a in s.actions)
                {
                    actions.Add(a == null
                        ? null
                        : new
                        {
                            type = a.GetType().FullName,
                            shortName = a.GetType().Name,
                            summary = a.GetSummary(),
                            fields = BehaviourGraphOperations.ExtractFieldsFromObject(a)
                        });
                }

                states.Add(new
                {
                    id = s.id,
                    name = s.name,
                    isDefault = m.defaultStateId == s.id,
                    position = new { x = s.position.x, y = s.position.y },
                    actions,
                    transitions = SerializeTransitions(s.transitions)
                });
            }

            var subMachines = new List<object>();
            foreach (var sub in m.subStateMachines)
            {
                if (sub == null) continue;
                var child = graph.FindMachine(sub.targetMachineId);
                subMachines.Add(new
                {
                    refId = sub.id,
                    targetMachineId = sub.targetMachineId,
                    name = child?.name ?? "(Missing)",
                    isDefault = m.defaultStateId == sub.targetMachineId,
                    position = new { x = sub.position.x, y = sub.position.y },
                    exitTransitions = SerializeTransitions(sub.exitTransitions)
                });
            }

            return new
            {
                id = m.id,
                name = m.name,
                parentMachineId = m.parentMachineId,
                breadcrumb = graph.GetMachineBreadcrumb(m.id),
                defaultStateId = m.defaultStateId,
                states,
                subStateMachines = subMachines,
                entryTransitions = SerializeTransitions(m.entryTransitions),
                anyStateTransitions = SerializeTransitions(m.anyStateTransitions)
            };
        }

        private static List<object> SerializeTransitions(List<TransitionData> transitions)
        {
            var list = new List<object>();
            if (transitions == null) return list;

            foreach (var t in transitions)
            {
                if (t == null) continue;
                var conds = new List<object>();
                if (t.conditions != null)
                {
                    foreach (var c in t.conditions)
                    {
                        conds.Add(c == null
                            ? null
                            : new
                            {
                                type = c.GetType().FullName,
                                shortName = c.GetType().Name,
                                summary = c.GetSummary(),
                                fields = BehaviourGraphOperations.ExtractFieldsFromObject(c)
                            });
                    }
                }

                list.Add(new
                {
                    id = t.id,
                    targetKind = t.targetKind.ToString(),
                    targetId = t.targetId,
                    waitForStateCompletion = t.waitForStateCompletion,
                    minStateTime = t.minStateTime,
                    canTransitionToSelf = t.canTransitionToSelf,
                    conditions = conds
                });
            }
            return list;
        }

        private static object GetDefaultParameterValue(BlackboardParameterDefinition param) => param.type switch
        {
            BlackboardParameterType.Bool => param.defaultBool,
            BlackboardParameterType.Int => param.defaultInt,
            BlackboardParameterType.Float => param.defaultFloat,
            BlackboardParameterType.String => param.defaultString,
            BlackboardParameterType.Vector3 => new { x = param.defaultVector3.x, y = param.defaultVector3.y, z = param.defaultVector3.z },
            BlackboardParameterType.Object => param.defaultObject != null ? AssetDatabase.GetAssetPath(param.defaultObject) : null,
            BlackboardParameterType.Trigger => param.triggerResetMode.ToString(),
            _ => null
        };

        private static Vector2? ReadOptionalPosition(JObject p)
        {
            if (p["positionX"] == null && p["positionY"] == null)
                return null;
            float x = p["positionX"]?.ToObject<float>() ?? 0f;
            float y = p["positionY"]?.ToObject<float>() ?? 0f;
            return new Vector2(x, y);
        }

        private static Dictionary<string, object> ExtractFieldsDictionary(JToken token)
        {
            var dict = new Dictionary<string, object>();
            if (token == null || token.Type == JTokenType.Null)
                return dict;

            JObject obj = token as JObject;
            if (obj == null && token.Type == JTokenType.String)
                obj = JToken.Parse(token.ToString()) as JObject;

            if (obj == null)
                return dict;

            foreach (var prop in obj.Properties())
                dict[prop.Name] = ConvertToken(prop.Value);

            return dict;
        }

        private static object ConvertToken(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return null;

            return token.Type switch
            {
                JTokenType.Boolean => token.Value<bool>(),
                JTokenType.Integer => token.Value<int>(),
                JTokenType.Float => token.Value<float>(),
                JTokenType.String => token.Value<string>(),
                JTokenType.Object => ExtractFieldsDictionary(token),
                _ => token.ToString()
            };
        }

        private static JObject NormalizeParams(JObject source)
        {
            var normalized = new JObject();
            if (source == null) return normalized;

            foreach (var prop in source.Properties())
            {
                string key = prop.Name.IndexOf('_') >= 0
                    ? StringCaseUtility.ToCamelCase(prop.Name)
                    : prop.Name;
                normalized[key] = prop.Value;
            }
            return normalized;
        }
    }
}
