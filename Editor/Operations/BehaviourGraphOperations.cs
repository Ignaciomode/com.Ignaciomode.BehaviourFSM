using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace BehaviourFSM.Editor
{
    public enum GraphValidationSeverity
    {
        Warning = 0,
        Error = 1
    }

    public sealed class GraphValidationIssue
    {
        public GraphValidationSeverity Severity;
        public string MachineId;
        public string MachineName;
        public string StateId;
        public string TransitionId;
        public string Message;
    }

    public enum TransitionSourceKind
    {
        State = 0,
        Entry = 1,
        AnyState = 2,
        SubStateMachineExit = 3
    }

    /// <summary>
    /// Authoritative Editor API for reading, mutating, validating, and laying out
    /// <see cref="BehaviourGraph"/> assets. Shared by the visual editor and Unity MCP tools.
    /// </summary>
    public static class BehaviourGraphOperations
    {
        public static event Action<BehaviourGraph> OnGraphModified;

        public static void NotifyModified(BehaviourGraph graph)
        {
            if (graph == null) return;
            EditorUtility.SetDirty(graph);
            OnGraphModified?.Invoke(graph);
        }

        private static void Record(BehaviourGraph graph, string undoLabel)
        {
            if (graph == null) return;
            Undo.RecordObject(graph, undoLabel);
        }

        public static BehaviourGraph CreateGraph(string assetPath, bool overwrite = false)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
                throw new ArgumentException("Asset path is required.", nameof(assetPath));

            assetPath = assetPath.Replace('\\', '/');
            if (!assetPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                assetPath += ".asset";

            string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(dir) && !AssetDatabase.IsValidFolder(dir))
                EnsureFolderExists(dir);

            var existing = AssetDatabase.LoadAssetAtPath<BehaviourGraph>(assetPath);
            if (existing != null)
            {
                if (!overwrite)
                    throw new InvalidOperationException($"BehaviourGraph already exists at '{assetPath}'.");
                AssetDatabase.DeleteAsset(assetPath);
            }

            var graph = ScriptableObject.CreateInstance<BehaviourGraph>();
            graph.EnsureRootMachine();
            AssetDatabase.CreateAsset(graph, assetPath);
            EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssets();
            return graph;
        }

        private static void EnsureFolderExists(string folderPath)
        {
            var parts = folderPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return;

            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        // ==================== Parameters ====================

        public static BlackboardParameterDefinition AddParameter(
            BehaviourGraph graph,
            string name,
            BlackboardParameterType type,
            object defaultValue = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            string uniqueName = MakeUniqueParameterName(graph, string.IsNullOrWhiteSpace(name) ? "NewParameter" : name.Trim());

            Record(graph, "Add Blackboard Parameter");
            var def = new BlackboardParameterDefinition
            {
                name = uniqueName,
                type = type
            };
            ApplyParameterDefaultValue(def, defaultValue);
            graph.parameters.Add(def);
            NotifyModified(graph);
            return def;
        }

        public static bool RemoveParameter(BehaviourGraph graph, string name)
        {
            if (graph == null || string.IsNullOrEmpty(name)) return false;
            int idx = graph.parameters.FindIndex(p => p != null && p.name == name);
            if (idx < 0) return false;

            Record(graph, "Remove Blackboard Parameter");
            graph.parameters.RemoveAt(idx);
            NotifyModified(graph);
            return true;
        }

        public static bool RenameParameter(BehaviourGraph graph, string oldName, string newName)
        {
            if (graph == null || string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName))
                return false;

            var param = graph.FindParameter(oldName);
            if (param == null) return false;

            string trimmed = newName.Trim();
            if (string.Equals(oldName, trimmed, StringComparison.Ordinal))
                return true;

            if (graph.FindParameter(trimmed) != null)
                return false;

            Record(graph, "Rename Blackboard Parameter");
            param.name = trimmed;
            UpdateParameterReferences(graph, oldName, trimmed);
            NotifyModified(graph);
            return true;
        }

        public static bool SetParameterDefault(BehaviourGraph graph, string name, object value)
        {
            var param = graph?.FindParameter(name);
            if (param == null) return false;

            Record(graph, "Set Parameter Default");
            ApplyParameterDefaultValue(param, value);
            NotifyModified(graph);
            return true;
        }

        private static void UpdateParameterReferences(BehaviourGraph graph, string oldName, string newName)
        {
            foreach (var machine in graph.stateMachines)
            {
                if (machine == null) continue;
                foreach (var state in machine.states)
                {
                    if (state == null) continue;
                    foreach (var action in state.actions)
                    {
                        if (action is SetParameterAction spa && spa.parameterName == oldName)
                            spa.parameterName = newName;
                    }
                    UpdateConditionParameterReferences(state.transitions, oldName, newName);
                }
                UpdateConditionParameterReferences(machine.entryTransitions, oldName, newName);
                UpdateConditionParameterReferences(machine.anyStateTransitions, oldName, newName);
                foreach (var sub in machine.subStateMachines)
                {
                    if (sub != null)
                        UpdateConditionParameterReferences(sub.exitTransitions, oldName, newName);
                }
            }
        }

        private static void UpdateConditionParameterReferences(List<TransitionData> transitions, string oldName, string newName)
        {
            if (transitions == null) return;
            foreach (var t in transitions)
            {
                if (t?.conditions == null) continue;
                foreach (var cond in t.conditions)
                {
                    if (cond is ParameterCondition pc && pc.parameterName == oldName)
                        pc.parameterName = newName;
                }
            }
        }

        private static void ApplyParameterDefaultValue(BlackboardParameterDefinition def, object value)
        {
            if (value == null) return;
            switch (def.type)
            {
                case BlackboardParameterType.Bool:
                    def.defaultBool = ConvertToBool(value);
                    break;
                case BlackboardParameterType.Int:
                    def.defaultInt = ConvertToInt(value);
                    break;
                case BlackboardParameterType.Float:
                    def.defaultFloat = ConvertToFloat(value);
                    break;
                case BlackboardParameterType.String:
                    def.defaultString = value.ToString();
                    break;
                case BlackboardParameterType.Vector3:
                    def.defaultVector3 = ConvertToVector3(value);
                    break;
                case BlackboardParameterType.Object:
                    def.defaultObject = ConvertToUnityObject(value, typeof(UnityEngine.Object));
                    break;
                case BlackboardParameterType.Trigger:
                    // A trigger has no default value, so its "default" is its reset mode.
                    def.triggerResetMode = ConvertToTriggerResetMode(value, def.triggerResetMode);
                    break;
            }
        }

        private static TriggerResetMode ConvertToTriggerResetMode(object raw, TriggerResetMode fallback)
        {
            switch (raw)
            {
                case TriggerResetMode mode:
                    return mode;
                case bool b:
                    return b ? TriggerResetMode.EndOfTick : TriggerResetMode.WhenConsumed;
                case int i when Enum.IsDefined(typeof(TriggerResetMode), i):
                    return (TriggerResetMode)i;
                case long l when Enum.IsDefined(typeof(TriggerResetMode), (int)l):
                    return (TriggerResetMode)(int)l;
                case string s when Enum.TryParse<TriggerResetMode>(s, ignoreCase: true, out var parsed):
                    return parsed;
                default:
                    return fallback;
            }
        }

        private static string MakeUniqueParameterName(BehaviourGraph graph, string baseName)
        {
            if (graph.FindParameter(baseName) == null) return baseName;
            int suffix = 1;
            while (graph.FindParameter($"{baseName} {suffix}") != null)
                suffix++;
            return $"{baseName} {suffix}";
        }

        // ==================== States & Sub-State Machines ====================

        public static BehaviourStateData AddState(
            BehaviourGraph graph,
            string machineId,
            string stateName,
            Vector2? position = null,
            bool setAsDefault = false)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            var machine = ResolveMachine(graph, machineId) ?? graph.EnsureRootMachine();

            string uniqueName = MakeUniqueStateName(machine, string.IsNullOrWhiteSpace(stateName) ? "New State" : stateName.Trim());
            Vector2 pos = position ?? ComputeNextNodePosition(machine);

            Record(graph, "Add Behaviour State");
            var state = new BehaviourStateData
            {
                id = Guid.NewGuid().ToString("N"),
                name = uniqueName,
                position = pos
            };
            machine.states.Add(state);

            if (setAsDefault || string.IsNullOrEmpty(machine.defaultStateId))
                machine.defaultStateId = state.id;

            NotifyModified(graph);
            return state;
        }

        public static bool RemoveState(BehaviourGraph graph, string machineId, string stateIdOrName)
        {
            if (graph == null) return false;
            var machine = ResolveMachine(graph, machineId);
            var state = ResolveStateInMachine(machine, stateIdOrName);
            if (machine == null || state == null) return false;

            Record(graph, "Remove Behaviour State");
            machine.states.Remove(state);
            RemoveTransitionsTargeting(graph, state.id);

            if (machine.defaultStateId == state.id)
            {
                machine.defaultStateId = machine.states.Count > 0
                    ? machine.states[0].id
                    : (machine.subStateMachines.Count > 0 ? machine.subStateMachines[0].targetMachineId : string.Empty);
            }

            NotifyModified(graph);
            return true;
        }

        public static bool RenameState(BehaviourGraph graph, string machineId, string stateIdOrName, string newName)
        {
            if (graph == null || string.IsNullOrWhiteSpace(newName)) return false;
            var machine = ResolveMachine(graph, machineId);
            var state = ResolveStateInMachine(machine, stateIdOrName);
            if (machine == null || state == null) return false;

            Record(graph, "Rename Behaviour State");
            state.name = MakeUniqueStateName(machine, newName.Trim(), state.id);
            NotifyModified(graph);
            return true;
        }

        public static bool MoveState(BehaviourGraph graph, string machineId, string stateId, Vector2 newPosition)
        {
            var machine = ResolveMachine(graph, machineId);
            var state = machine?.FindStateById(stateId);
            if (state == null) return false;

            Record(graph, "Move Behaviour State");
            state.position = newPosition;
            NotifyModified(graph);
            return true;
        }

        public static bool SetDefaultState(BehaviourGraph graph, string machineId, string targetIdOrName)
        {
            if (graph == null) return false;
            var machine = ResolveMachine(graph, machineId);
            if (machine == null) return false;

            string resolvedId = null;
            var state = ResolveStateInMachine(machine, targetIdOrName);
            if (state != null)
            {
                resolvedId = state.id;
            }
            else
            {
                var subRef = ResolveSubMachineRefInMachine(graph, machine, targetIdOrName);
                if (subRef != null)
                    resolvedId = subRef.targetMachineId;
            }

            if (string.IsNullOrEmpty(resolvedId))
                return false;

            Record(graph, "Set Default State");
            machine.defaultStateId = resolvedId;
            NotifyModified(graph);
            return true;
        }

        public static StateMachineData AddSubStateMachine(
            BehaviourGraph graph,
            string parentMachineId,
            string subMachineName,
            Vector2? position = null,
            bool setAsDefault = false)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            var parent = ResolveMachine(graph, parentMachineId) ?? graph.EnsureRootMachine();

            string uniqueName = MakeUniqueSubMachineName(graph, parent, string.IsNullOrWhiteSpace(subMachineName) ? "New Sub-StateMachine" : subMachineName.Trim());
            Vector2 pos = position ?? ComputeNextNodePosition(parent);

            Record(graph, "Add Sub-State Machine");
            var child = new StateMachineData
            {
                id = Guid.NewGuid().ToString("N"),
                name = uniqueName,
                parentMachineId = parent.id
            };
            graph.stateMachines.Add(child);

            var subRef = new SubStateMachineRef
            {
                id = Guid.NewGuid().ToString("N"),
                targetMachineId = child.id,
                position = pos
            };
            parent.subStateMachines.Add(subRef);

            if (setAsDefault || string.IsNullOrEmpty(parent.defaultStateId))
                parent.defaultStateId = child.id;

            NotifyModified(graph);
            return child;
        }

        public static bool RemoveSubStateMachine(BehaviourGraph graph, string parentMachineId, string childMachineIdOrName)
        {
            if (graph == null) return false;
            var parent = ResolveMachine(graph, parentMachineId);
            var subRef = ResolveSubMachineRefInMachine(graph, parent, childMachineIdOrName);
            if (parent == null || subRef == null) return false;

            Record(graph, "Remove Sub-State Machine");

            var idsToDelete = new HashSet<string>();
            CollectDescendantMachineIds(graph, subRef.targetMachineId, idsToDelete);

            parent.subStateMachines.Remove(subRef);

            foreach (var machineId in idsToDelete)
            {
                var m = graph.FindMachine(machineId);
                if (m != null)
                {
                    foreach (var s in m.states)
                        RemoveTransitionsTargeting(graph, s.id);
                    graph.stateMachines.Remove(m);
                }
                RemoveTransitionsTargeting(graph, machineId);
            }

            if (parent.defaultStateId == subRef.targetMachineId)
            {
                parent.defaultStateId = parent.states.Count > 0
                    ? parent.states[0].id
                    : (parent.subStateMachines.Count > 0 ? parent.subStateMachines[0].targetMachineId : string.Empty);
            }

            NotifyModified(graph);
            return true;
        }

        public static bool RenameSubStateMachine(BehaviourGraph graph, string childMachineId, string newName)
        {
            if (graph == null || string.IsNullOrWhiteSpace(newName)) return false;
            var child = graph.FindMachine(childMachineId);
            if (child == null) return false;

            Record(graph, "Rename Sub-State Machine");
            var parent = graph.FindMachine(child.parentMachineId);
            child.name = parent != null
                ? MakeUniqueSubMachineName(graph, parent, newName.Trim(), child.id)
                : newName.Trim();
            NotifyModified(graph);
            return true;
        }

        public static bool MoveSubStateMachine(BehaviourGraph graph, string parentMachineId, string targetMachineId, Vector2 newPosition)
        {
            var parent = ResolveMachine(graph, parentMachineId);
            var subRef = parent?.FindSubMachineRefByTargetId(targetMachineId);
            if (subRef == null) return false;

            Record(graph, "Move Sub-State Machine");
            subRef.position = newPosition;
            NotifyModified(graph);
            return true;
        }

        private static void CollectDescendantMachineIds(BehaviourGraph graph, string machineId, HashSet<string> result)
        {
            if (string.IsNullOrEmpty(machineId) || !result.Add(machineId))
                return;

            var machine = graph.FindMachine(machineId);
            if (machine == null) return;
            foreach (var sub in machine.subStateMachines)
            {
                if (sub != null)
                    CollectDescendantMachineIds(graph, sub.targetMachineId, result);
            }
        }

        private static void RemoveTransitionsTargeting(BehaviourGraph graph, string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return;
            foreach (var m in graph.stateMachines)
            {
                if (m == null) continue;
                m.entryTransitions.RemoveAll(t => t != null && t.targetId == targetId);
                m.anyStateTransitions.RemoveAll(t => t != null && t.targetId == targetId);
                foreach (var s in m.states)
                    s?.transitions.RemoveAll(t => t != null && t.targetId == targetId);
                foreach (var sub in m.subStateMachines)
                    sub?.exitTransitions.RemoveAll(t => t != null && t.targetId == targetId);
            }
        }

        private static string MakeUniqueStateName(StateMachineData machine, string baseName, string ignoreStateId = null)
        {
            bool Exists(string candidate) => machine.states.Any(s => s != null && s.id != ignoreStateId && string.Equals(s.name, candidate, StringComparison.Ordinal));
            if (!Exists(baseName)) return baseName;
            int idx = 1;
            while (Exists($"{baseName} {idx}")) idx++;
            return $"{baseName} {idx}";
        }

        private static string MakeUniqueSubMachineName(BehaviourGraph graph, StateMachineData parent, string baseName, string ignoreChildId = null)
        {
            bool Exists(string candidate) => parent.subStateMachines.Any(sub =>
            {
                if (sub == null || sub.targetMachineId == ignoreChildId) return false;
                var m = graph.FindMachine(sub.targetMachineId);
                return m != null && string.Equals(m.name, candidate, StringComparison.Ordinal);
            });

            if (!Exists(baseName)) return baseName;
            int idx = 1;
            while (Exists($"{baseName} {idx}")) idx++;
            return $"{baseName} {idx}";
        }

        private static Vector2 ComputeNextNodePosition(StateMachineData machine)
        {
            int count = machine.states.Count + machine.subStateMachines.Count;
            int col = count % 3;
            int row = count / 3;
            return new Vector2(col * 220f, -60f + row * 100f);
        }

        // ==================== Actions ====================

        public static StateAction AddAction(
            BehaviourGraph graph,
            string machineId,
            string stateIdOrName,
            Type actionType,
            IDictionary<string, object> fields = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (actionType == null || !typeof(StateAction).IsAssignableFrom(actionType) || actionType.IsAbstract)
                throw new ArgumentException("Valid concrete StateAction type is required.", nameof(actionType));

            var machine = ResolveMachine(graph, machineId);
            var state = ResolveStateInMachine(machine, stateIdOrName)
                ?? throw new InvalidOperationException($"State '{stateIdOrName}' not found.");

            var instance = (StateAction)Activator.CreateInstance(actionType);
            if (fields != null)
                ApplyFieldsToObject(instance, fields);

            Record(graph, "Add State Action");
            state.actions.Add(instance);
            NotifyModified(graph);
            return instance;
        }

        public static bool RemoveAction(BehaviourGraph graph, string machineId, string stateIdOrName, int actionIndex)
        {
            var machine = ResolveMachine(graph, machineId);
            var state = ResolveStateInMachine(machine, stateIdOrName);
            if (state == null || actionIndex < 0 || actionIndex >= state.actions.Count)
                return false;

            Record(graph, "Remove State Action");
            state.actions.RemoveAt(actionIndex);
            NotifyModified(graph);
            return true;
        }

        public static bool MoveAction(BehaviourGraph graph, string machineId, string stateIdOrName, int oldIndex, int newIndex)
        {
            var machine = ResolveMachine(graph, machineId);
            var state = ResolveStateInMachine(machine, stateIdOrName);
            if (state == null || oldIndex < 0 || oldIndex >= state.actions.Count || newIndex < 0 || newIndex >= state.actions.Count)
                return false;

            if (oldIndex == newIndex) return true;
            Record(graph, "Reorder State Action");
            var item = state.actions[oldIndex];
            state.actions.RemoveAt(oldIndex);
            state.actions.Insert(newIndex, item);
            NotifyModified(graph);
            return true;
        }

        public static bool UpdateActionFields(
            BehaviourGraph graph,
            string machineId,
            string stateIdOrName,
            int actionIndex,
            IDictionary<string, object> fields)
        {
            var machine = ResolveMachine(graph, machineId);
            var state = ResolveStateInMachine(machine, stateIdOrName);
            if (state == null || actionIndex < 0 || actionIndex >= state.actions.Count || state.actions[actionIndex] == null)
                return false;

            Record(graph, "Update State Action");
            ApplyFieldsToObject(state.actions[actionIndex], fields);
            NotifyModified(graph);
            return true;
        }

        // ==================== Transitions & Conditions ====================

        public static TransitionData AddTransition(
            BehaviourGraph graph,
            string machineId,
            TransitionSourceKind sourceKind,
            string sourceIdOrName,
            TransitionTargetKind targetKind,
            string targetIdOrName,
            bool waitForStateCompletion = false,
            float minStateTime = 0f,
            bool canTransitionToSelf = false)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            var machine = ResolveMachine(graph, machineId) ?? graph.EnsureRootMachine();

            var sourceList = GetTransitionList(graph, machine, sourceKind, sourceIdOrName)
                ?? throw new InvalidOperationException($"Transition source '{sourceKind}:{sourceIdOrName}' not found in machine '{machine.name}'.");

            string resolvedTargetId = string.Empty;
            if (targetKind != TransitionTargetKind.Exit)
            {
                resolvedTargetId = ResolveTargetId(graph, machine, targetKind, targetIdOrName);
                if (string.IsNullOrEmpty(resolvedTargetId))
                    throw new InvalidOperationException($"Transition target '{targetKind}:{targetIdOrName}' not found.");
            }

            Record(graph, "Add Transition");
            var transition = new TransitionData
            {
                id = Guid.NewGuid().ToString("N"),
                targetKind = targetKind,
                targetId = resolvedTargetId,
                waitForStateCompletion = waitForStateCompletion,
                minStateTime = Mathf.Max(0f, minStateTime),
                canTransitionToSelf = canTransitionToSelf
            };
            sourceList.Add(transition);
            NotifyModified(graph);
            return transition;
        }

        public static bool RemoveTransition(BehaviourGraph graph, string transitionId)
        {
            if (graph == null || string.IsNullOrEmpty(transitionId)) return false;

            if (!FindTransitionOwner(graph, transitionId, out var list, out int index))
                return false;

            Record(graph, "Remove Transition");
            list.RemoveAt(index);
            NotifyModified(graph);
            return true;
        }

        public static bool ReorderTransition(BehaviourGraph graph, string transitionId, int newIndex)
        {
            if (graph == null || string.IsNullOrEmpty(transitionId)) return false;
            if (!FindTransitionOwner(graph, transitionId, out var list, out int oldIndex))
                return false;

            newIndex = Mathf.Clamp(newIndex, 0, list.Count - 1);
            if (oldIndex == newIndex) return true;

            Record(graph, "Reorder Transition");
            var item = list[oldIndex];
            list.RemoveAt(oldIndex);
            list.Insert(newIndex, item);
            NotifyModified(graph);
            return true;
        }

        public static bool UpdateTransitionSettings(
            BehaviourGraph graph,
            string transitionId,
            bool? waitForStateCompletion = null,
            float? minStateTime = null,
            bool? canTransitionToSelf = null,
            string name = null)
        {
            var transition = FindTransition(graph, transitionId);
            if (transition == null) return false;

            Record(graph, "Update Transition Settings");
            if (waitForStateCompletion.HasValue)
                transition.waitForStateCompletion = waitForStateCompletion.Value;
            if (minStateTime.HasValue)
                transition.minStateTime = Mathf.Max(0f, minStateTime.Value);
            if (canTransitionToSelf.HasValue)
                transition.canTransitionToSelf = canTransitionToSelf.Value;
            if (name != null)
                transition.name = name;

            NotifyModified(graph);
            return true;
        }

        public static TransitionCondition AddCondition(
            BehaviourGraph graph,
            string transitionId,
            Type conditionType,
            IDictionary<string, object> fields = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (conditionType == null || !typeof(TransitionCondition).IsAssignableFrom(conditionType) || conditionType.IsAbstract)
                throw new ArgumentException("Valid concrete TransitionCondition type is required.", nameof(conditionType));

            var transition = FindTransition(graph, transitionId)
                ?? throw new InvalidOperationException($"Transition '{transitionId}' not found.");

            var instance = (TransitionCondition)Activator.CreateInstance(conditionType);
            if (fields != null)
                ApplyFieldsToObject(instance, fields);

            Record(graph, "Add Transition Condition");
            transition.conditions.Add(instance);
            NotifyModified(graph);
            return instance;
        }

        public static bool RemoveCondition(BehaviourGraph graph, string transitionId, int conditionIndex)
        {
            var transition = FindTransition(graph, transitionId);
            if (transition == null || conditionIndex < 0 || conditionIndex >= transition.conditions.Count)
                return false;

            Record(graph, "Remove Transition Condition");
            transition.conditions.RemoveAt(conditionIndex);
            NotifyModified(graph);
            return true;
        }

        public static bool UpdateConditionFields(
            BehaviourGraph graph,
            string transitionId,
            int conditionIndex,
            IDictionary<string, object> fields)
        {
            var transition = FindTransition(graph, transitionId);
            if (transition == null || conditionIndex < 0 || conditionIndex >= transition.conditions.Count || transition.conditions[conditionIndex] == null)
                return false;

            Record(graph, "Update Transition Condition");
            ApplyFieldsToObject(transition.conditions[conditionIndex], fields);
            NotifyModified(graph);
            return true;
        }

        public static TransitionData FindTransition(BehaviourGraph graph, string transitionId)
        {
            if (graph == null || string.IsNullOrEmpty(transitionId)) return null;
            return FindTransitionOwner(graph, transitionId, out var list, out int index) ? list[index] : null;
        }

        public static bool FindTransitionOwner(
            BehaviourGraph graph,
            string transitionId,
            out List<TransitionData> ownerList,
            out int index)
        {
            ownerList = null;
            index = -1;
            if (graph == null || string.IsNullOrEmpty(transitionId)) return false;

            foreach (var m in graph.stateMachines)
            {
                if (m == null) continue;

                if (TryFindInList(m.entryTransitions, transitionId, out index))
                {
                    ownerList = m.entryTransitions;
                    return true;
                }
                if (TryFindInList(m.anyStateTransitions, transitionId, out index))
                {
                    ownerList = m.anyStateTransitions;
                    return true;
                }
                foreach (var s in m.states)
                {
                    if (s != null && TryFindInList(s.transitions, transitionId, out index))
                    {
                        ownerList = s.transitions;
                        return true;
                    }
                }
                foreach (var sub in m.subStateMachines)
                {
                    if (sub != null && TryFindInList(sub.exitTransitions, transitionId, out index))
                    {
                        ownerList = sub.exitTransitions;
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryFindInList(List<TransitionData> list, string id, out int index)
        {
            index = -1;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].id == id)
                {
                    index = i;
                    return true;
                }
            }
            return false;
        }

        // ==================== Resolution Helpers ====================

        public static StateMachineData ResolveMachine(BehaviourGraph graph, string machineIdOrName)
        {
            if (graph == null) return null;
            if (string.IsNullOrEmpty(machineIdOrName))
                return graph.GetRootMachine();

            return graph.FindMachine(machineIdOrName) ?? graph.FindMachineByName(machineIdOrName);
        }

        public static BehaviourStateData ResolveStateInMachine(StateMachineData machine, string stateIdOrName)
        {
            if (machine == null || string.IsNullOrEmpty(stateIdOrName)) return null;
            return machine.FindStateById(stateIdOrName) ?? machine.FindStateByName(stateIdOrName);
        }

        public static SubStateMachineRef ResolveSubMachineRefInMachine(BehaviourGraph graph, StateMachineData parent, string childIdOrName)
        {
            if (graph == null || parent == null || string.IsNullOrEmpty(childIdOrName)) return null;

            var byTarget = parent.FindSubMachineRefByTargetId(childIdOrName);
            if (byTarget != null) return byTarget;

            foreach (var sub in parent.subStateMachines)
            {
                if (sub == null) continue;
                if (sub.id == childIdOrName) return sub;
                var child = graph.FindMachine(sub.targetMachineId);
                if (child != null && string.Equals(child.name, childIdOrName, StringComparison.Ordinal))
                    return sub;
            }
            return null;
        }

        private static List<TransitionData> GetTransitionList(
            BehaviourGraph graph,
            StateMachineData machine,
            TransitionSourceKind sourceKind,
            string sourceIdOrName)
        {
            return sourceKind switch
            {
                TransitionSourceKind.Entry => machine.entryTransitions,
                TransitionSourceKind.AnyState => machine.anyStateTransitions,
                TransitionSourceKind.State => ResolveStateInMachine(machine, sourceIdOrName)?.transitions,
                TransitionSourceKind.SubStateMachineExit => ResolveSubMachineRefInMachine(graph, machine, sourceIdOrName)?.exitTransitions,
                _ => null
            };
        }

        private static string ResolveTargetId(
            BehaviourGraph graph,
            StateMachineData machine,
            TransitionTargetKind targetKind,
            string targetIdOrName)
        {
            if (string.IsNullOrEmpty(targetIdOrName))
                return string.Empty;

            switch (targetKind)
            {
                case TransitionTargetKind.State:
                {
                    var state = ResolveStateInMachine(machine, targetIdOrName);
                    return state?.id ?? string.Empty;
                }
                case TransitionTargetKind.SubStateMachine:
                {
                    var subRef = ResolveSubMachineRefInMachine(graph, machine, targetIdOrName);
                    return subRef?.targetMachineId ?? string.Empty;
                }
                case TransitionTargetKind.ParentState:
                {
                    var parent = graph.FindMachine(machine.parentMachineId);
                    var state = ResolveStateInMachine(parent, targetIdOrName);
                    return state?.id ?? string.Empty;
                }
                default:
                    return string.Empty;
            }
        }

        // ==================== Validation ====================

        public static List<GraphValidationIssue> ValidateGraph(BehaviourGraph graph)
        {
            var issues = new List<GraphValidationIssue>();
            if (graph == null)
            {
                issues.Add(new GraphValidationIssue
                {
                    Severity = GraphValidationSeverity.Error,
                    Message = "BehaviourGraph is null."
                });
                return issues;
            }

            if (graph.stateMachines == null || graph.stateMachines.Count == 0 || graph.FindMachine(graph.rootMachineId) == null)
            {
                issues.Add(new GraphValidationIssue
                {
                    Severity = GraphValidationSeverity.Error,
                    Message = "Root StateMachine is missing."
                });
                return issues;
            }

            var paramMap = new Dictionary<string, BlackboardParameterType>();
            foreach (var p in graph.parameters)
            {
                if (p == null || string.IsNullOrEmpty(p.name))
                {
                    issues.Add(new GraphValidationIssue
                    {
                        Severity = GraphValidationSeverity.Warning,
                        Message = "Blackboard contains a parameter with an empty name."
                    });
                    continue;
                }
                if (!paramMap.TryAdd(p.name, p.type))
                {
                    issues.Add(new GraphValidationIssue
                    {
                        Severity = GraphValidationSeverity.Error,
                        Message = $"Duplicate Blackboard parameter name '{p.name}'."
                    });
                }
            }

            foreach (var machine in graph.stateMachines)
            {
                if (machine == null) continue;

                bool hasNodes = machine.states.Count > 0 || machine.subStateMachines.Count > 0;
                if (hasNodes && string.IsNullOrEmpty(machine.defaultStateId))
                {
                    issues.Add(new GraphValidationIssue
                    {
                        Severity = GraphValidationSeverity.Warning,
                        MachineId = machine.id,
                        MachineName = machine.name,
                        Message = $"Machine '{machine.name}' has no default state assigned."
                    });
                }
                else if (!string.IsNullOrEmpty(machine.defaultStateId))
                {
                    bool validDefault = machine.FindStateById(machine.defaultStateId) != null
                        || machine.FindSubMachineRefByTargetId(machine.defaultStateId) != null;
                    if (!validDefault)
                    {
                        issues.Add(new GraphValidationIssue
                        {
                            Severity = GraphValidationSeverity.Error,
                            MachineId = machine.id,
                            MachineName = machine.name,
                            Message = $"Machine '{machine.name}' defaultStateId '{machine.defaultStateId}' does not exist in this machine."
                        });
                    }
                }

                // Reachability via BFS from Entry + Default + AnyState
                var reachable = ComputeReachableNodeIds(graph, machine);
                foreach (var state in machine.states)
                {
                    if (state == null) continue;
                    if (!reachable.Contains(state.id))
                    {
                        issues.Add(new GraphValidationIssue
                        {
                            Severity = GraphValidationSeverity.Warning,
                            MachineId = machine.id,
                            MachineName = machine.name,
                            StateId = state.id,
                            Message = $"State '{state.name}' in '{machine.name}' is unreachable from Entry/Default/AnyState."
                        });
                    }

                    for (int a = 0; a < state.actions.Count; a++)
                    {
                        if (state.actions[a] == null)
                        {
                            issues.Add(new GraphValidationIssue
                            {
                                Severity = GraphValidationSeverity.Error,
                                MachineId = machine.id,
                                MachineName = machine.name,
                                StateId = state.id,
                                Message = $"State '{state.name}' has a null/missing StateAction at index {a}."
                            });
                        }
                        else if (state.actions[a] is SetParameterAction spa && !string.IsNullOrEmpty(spa.parameterName))
                        {
                            if (!paramMap.ContainsKey(spa.parameterName))
                            {
                                issues.Add(new GraphValidationIssue
                                {
                                    Severity = GraphValidationSeverity.Warning,
                                    MachineId = machine.id,
                                    MachineName = machine.name,
                                    StateId = state.id,
                                    Message = $"State '{state.name}' SetParameterAction references missing parameter '{spa.parameterName}'."
                                });
                            }
                        }
                    }

                    ValidateTransitions(graph, machine, state.transitions, state.id, state.name, paramMap, issues);
                }

                foreach (var sub in machine.subStateMachines)
                {
                    if (sub == null) continue;
                    if (graph.FindMachine(sub.targetMachineId) == null)
                    {
                        issues.Add(new GraphValidationIssue
                        {
                            Severity = GraphValidationSeverity.Error,
                            MachineId = machine.id,
                            MachineName = machine.name,
                            Message = $"SubStateMachineRef points to missing machine '{sub.targetMachineId}'."
                        });
                    }
                    ValidateTransitions(graph, machine, sub.exitTransitions, sub.targetMachineId, "SubMachineExit", paramMap, issues);
                }

                ValidateTransitions(graph, machine, machine.entryTransitions, "Entry", "Entry", paramMap, issues);
                ValidateTransitions(graph, machine, machine.anyStateTransitions, "AnyState", "AnyState", paramMap, issues);
            }

            return issues;
        }

        private static HashSet<string> ComputeReachableNodeIds(BehaviourGraph graph, StateMachineData machine)
        {
            var reachable = new HashSet<string>();
            var queue = new Queue<string>();

            void EnqueueTarget(TransitionData t)
            {
                if (t == null) return;
                if ((t.targetKind == TransitionTargetKind.State || t.targetKind == TransitionTargetKind.SubStateMachine)
                    && !string.IsNullOrEmpty(t.targetId) && reachable.Add(t.targetId))
                {
                    queue.Enqueue(t.targetId);
                }
            }

            if (!string.IsNullOrEmpty(machine.defaultStateId) && reachable.Add(machine.defaultStateId))
                queue.Enqueue(machine.defaultStateId);

            foreach (var t in machine.entryTransitions) EnqueueTarget(t);
            foreach (var t in machine.anyStateTransitions) EnqueueTarget(t);

            while (queue.Count > 0)
            {
                string id = queue.Dequeue();
                var state = machine.FindStateById(id);
                if (state != null)
                {
                    foreach (var t in state.transitions) EnqueueTarget(t);
                    continue;
                }

                var subRef = machine.FindSubMachineRefByTargetId(id);
                if (subRef != null)
                {
                    foreach (var t in subRef.exitTransitions) EnqueueTarget(t);
                }
            }

            return reachable;
        }

        private static void ValidateTransitions(
            BehaviourGraph graph,
            StateMachineData machine,
            List<TransitionData> transitions,
            string ownerId,
            string ownerName,
            Dictionary<string, BlackboardParameterType> paramMap,
            List<GraphValidationIssue> issues)
        {
            if (transitions == null) return;

            for (int i = 0; i < transitions.Count; i++)
            {
                var t = transitions[i];
                if (t == null) continue;

                bool targetOk = t.targetKind switch
                {
                    TransitionTargetKind.Exit => true,
                    TransitionTargetKind.State => machine.FindStateById(t.targetId) != null,
                    TransitionTargetKind.SubStateMachine => machine.FindSubMachineRefByTargetId(t.targetId) != null && graph.FindMachine(t.targetId) != null,
                    TransitionTargetKind.ParentState => !string.IsNullOrEmpty(machine.parentMachineId)
                        && (graph.FindMachine(machine.parentMachineId)?.FindStateById(t.targetId) != null),
                    _ => false
                };

                if (!targetOk)
                {
                    issues.Add(new GraphValidationIssue
                    {
                        Severity = GraphValidationSeverity.Error,
                        MachineId = machine.id,
                        MachineName = machine.name,
                        StateId = ownerId,
                        TransitionId = t.id,
                        Message = $"Transition from '{ownerName}' in '{machine.name}' has broken target ({t.targetKind}:{t.targetId})."
                    });
                }

                if (t.conditions != null)
                {
                    for (int c = 0; c < t.conditions.Count; c++)
                    {
                        var cond = t.conditions[c];
                        if (cond == null)
                        {
                            issues.Add(new GraphValidationIssue
                            {
                                Severity = GraphValidationSeverity.Error,
                                MachineId = machine.id,
                                MachineName = machine.name,
                                StateId = ownerId,
                                TransitionId = t.id,
                                Message = $"Transition from '{ownerName}' has a null/missing condition at index {c}."
                            });
                        }
                        else if (cond is ParameterCondition pc)
                        {
                            if (string.IsNullOrEmpty(pc.parameterName) || !paramMap.ContainsKey(pc.parameterName))
                            {
                                issues.Add(new GraphValidationIssue
                                {
                                    Severity = GraphValidationSeverity.Warning,
                                    MachineId = machine.id,
                                    MachineName = machine.name,
                                    StateId = ownerId,
                                    TransitionId = t.id,
                                    Message = $"Condition on transition from '{ownerName}' references missing parameter '{pc.parameterName}'."
                                });
                            }
                        }
                    }
                }
            }
        }

        // ==================== Auto Layout ====================

        public static void AutoLayoutAll(BehaviourGraph graph)
        {
            if (graph == null) return;
            Record(graph, "Auto Layout Behaviour Graph");
            foreach (var machine in graph.stateMachines)
            {
                if (machine != null)
                    LayoutSingleMachine(machine);
            }
            NotifyModified(graph);
        }

        public static void AutoLayoutMachine(BehaviourGraph graph, string machineId)
        {
            var machine = ResolveMachine(graph, machineId);
            if (machine == null) return;

            Record(graph, "Auto Layout State Machine");
            LayoutSingleMachine(machine);
            NotifyModified(graph);
        }

        private static void LayoutSingleMachine(StateMachineData machine)
        {
            const float colWidth = 260f;
            const float rowHeight = 110f;

            var layers = new Dictionary<string, int>();
            var queue = new Queue<string>();

            void Seed(string id)
            {
                if (string.IsNullOrEmpty(id) || layers.ContainsKey(id)) return;
                layers[id] = 1;
                queue.Enqueue(id);
            }

            foreach (var t in machine.entryTransitions)
            {
                if (t != null && (t.targetKind == TransitionTargetKind.State || t.targetKind == TransitionTargetKind.SubStateMachine))
                    Seed(t.targetId);
            }
            Seed(machine.defaultStateId);

            while (queue.Count > 0)
            {
                string cur = queue.Dequeue();
                int nextLayer = layers[cur] + 1;

                var state = machine.FindStateById(cur);
                if (state != null)
                {
                    foreach (var t in state.transitions)
                    {
                        if (t != null && (t.targetKind == TransitionTargetKind.State || t.targetKind == TransitionTargetKind.SubStateMachine))
                        {
                            if (!string.IsNullOrEmpty(t.targetId) && !layers.ContainsKey(t.targetId))
                            {
                                layers[t.targetId] = nextLayer;
                                queue.Enqueue(t.targetId);
                            }
                        }
                    }
                    continue;
                }

                var subRef = machine.FindSubMachineRefByTargetId(cur);
                if (subRef != null)
                {
                    foreach (var t in subRef.exitTransitions)
                    {
                        if (t != null && (t.targetKind == TransitionTargetKind.State || t.targetKind == TransitionTargetKind.SubStateMachine))
                        {
                            if (!string.IsNullOrEmpty(t.targetId) && !layers.ContainsKey(t.targetId))
                            {
                                layers[t.targetId] = nextLayer;
                                queue.Enqueue(t.targetId);
                            }
                        }
                    }
                }
            }

            int maxLayer = 1;
            foreach (var s in machine.states)
            {
                if (s != null && !layers.ContainsKey(s.id))
                    layers[s.id] = 2;
            }
            foreach (var sub in machine.subStateMachines)
            {
                if (sub != null && !layers.ContainsKey(sub.targetMachineId))
                    layers[sub.targetMachineId] = 2;
            }
            foreach (var kv in layers)
                if (kv.Value > maxLayer) maxLayer = kv.Value;

            // Group nodes by layer
            var byLayer = new SortedDictionary<int, List<Action<Vector2>>>();
            foreach (var s in machine.states)
            {
                if (s == null) continue;
                int layer = layers[s.id];
                if (!byLayer.TryGetValue(layer, out var list))
                    byLayer[layer] = list = new List<Action<Vector2>>();
                var captured = s;
                list.Add(pos => captured.position = pos);
            }
            foreach (var sub in machine.subStateMachines)
            {
                if (sub == null) continue;
                int layer = layers[sub.targetMachineId];
                if (!byLayer.TryGetValue(layer, out var list))
                    byLayer[layer] = list = new List<Action<Vector2>>();
                var captured = sub;
                list.Add(pos => captured.position = pos);
            }

            foreach (var kvp in byLayer)
            {
                int layer = kvp.Key;
                var items = kvp.Value;
                float x = (layer - 1) * colWidth;
                float totalHeight = (items.Count - 1) * rowHeight;
                float startY = -totalHeight * 0.5f;
                for (int i = 0; i < items.Count; i++)
                    items[i](new Vector2(x, startY + i * rowHeight));
            }

            machine.entryPosition = new Vector2(-colWidth, 0f);
            machine.anyStatePosition = new Vector2(-colWidth, -rowHeight * 1.4f);
            machine.exitPosition = new Vector2(maxLayer * colWidth, 0f);
            machine.upNodePosition = new Vector2(maxLayer * colWidth, -rowHeight * 1.4f);
        }

        // ==================== Field Reflection Patching ====================

        public static void ApplyFieldsToObject(object target, IDictionary<string, object> fields)
        {
            if (target == null || fields == null) return;

            var serializableFields = BehaviourTypeRegistry.GetSerializableFields(target.GetType());
            foreach (var kvp in fields)
            {
                var field = serializableFields.FirstOrDefault(f => string.Equals(f.Name, kvp.Key, StringComparison.OrdinalIgnoreCase));
                if (field == null) continue;

                object converted = ConvertValue(kvp.Value, field.FieldType);
                if (converted != null || !field.FieldType.IsValueType)
                    field.SetValue(target, converted);
            }
        }

        public static Dictionary<string, object> ExtractFieldsFromObject(object target)
        {
            var dict = new Dictionary<string, object>();
            if (target == null) return dict;

            foreach (var field in BehaviourTypeRegistry.GetSerializableFields(target.GetType()))
            {
                object val = field.GetValue(target);
                if (field.FieldType.IsEnum && val != null)
                    dict[field.Name] = val.ToString();
                else if (val is Vector3 v3)
                    dict[field.Name] = new Dictionary<string, float> { { "x", v3.x }, { "y", v3.y }, { "z", v3.z } };
                else if (val is Vector2 v2)
                    dict[field.Name] = new Dictionary<string, float> { { "x", v2.x }, { "y", v2.y } };
                else if (val is Color c)
                    dict[field.Name] = new Dictionary<string, float> { { "r", c.r }, { "g", c.g }, { "b", c.b }, { "a", c.a } };
                else if (val is UnityEngine.Object uo)
                    dict[field.Name] = uo != null ? AssetDatabase.GetAssetPath(uo) : null;
                else
                    dict[field.Name] = val;
            }
            return dict;
        }

        private static object ConvertValue(object raw, Type targetType)
        {
            if (raw == null)
                return targetType.IsValueType ? Activator.CreateInstance(targetType) : null;

            if (targetType.IsInstanceOfType(raw))
                return raw;

            if (targetType == typeof(bool)) return ConvertToBool(raw);
            if (targetType == typeof(int)) return ConvertToInt(raw);
            if (targetType == typeof(float)) return ConvertToFloat(raw);
            if (targetType == typeof(double)) return Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            if (targetType == typeof(string)) return raw.ToString();
            if (targetType == typeof(Vector3)) return ConvertToVector3(raw);
            if (targetType == typeof(Vector2)) return ConvertToVector2(raw);
            if (targetType == typeof(Color)) return ConvertToColor(raw);

            if (targetType.IsEnum)
            {
                if (raw is string s)
                {
                    if (Enum.TryParse(targetType, s, ignoreCase: true, out var parsed))
                        return parsed;
                    if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var enumInt))
                        return Enum.ToObject(targetType, enumInt);
                }
                return Enum.ToObject(targetType, ConvertToInt(raw));
            }

            if (typeof(UnityEngine.Object).IsAssignableFrom(targetType))
                return ConvertToUnityObject(raw, targetType);

            return raw;
        }

        private static bool ConvertToBool(object raw)
        {
            if (raw is bool b) return b;
            if (raw is string s && bool.TryParse(s, out var parsed)) return parsed;
            return Convert.ToInt32(raw, CultureInfo.InvariantCulture) != 0;
        }

        private static int ConvertToInt(object raw)
        {
            if (raw is int i) return i;
            if (raw is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
            return Convert.ToInt32(raw, CultureInfo.InvariantCulture);
        }

        private static float ConvertToFloat(object raw)
        {
            if (raw is float f) return f;
            if (raw is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) return parsed;
            return Convert.ToSingle(raw, CultureInfo.InvariantCulture);
        }

        private static Vector3 ConvertToVector3(object raw)
        {
            if (raw is Vector3 v) return v;
            if (raw is IDictionary<string, object> dict)
            {
                float x = dict.TryGetValue("x", out var xv) ? ConvertToFloat(xv) : 0f;
                float y = dict.TryGetValue("y", out var yv) ? ConvertToFloat(yv) : 0f;
                float z = dict.TryGetValue("z", out var zv) ? ConvertToFloat(zv) : 0f;
                return new Vector3(x, y, z);
            }
            return Vector3.zero;
        }

        private static Vector2 ConvertToVector2(object raw)
        {
            if (raw is Vector2 v) return v;
            if (raw is IDictionary<string, object> dict)
            {
                float x = dict.TryGetValue("x", out var xv) ? ConvertToFloat(xv) : 0f;
                float y = dict.TryGetValue("y", out var yv) ? ConvertToFloat(yv) : 0f;
                return new Vector2(x, y);
            }
            return Vector2.zero;
        }

        private static Color ConvertToColor(object raw)
        {
            if (raw is Color c) return c;
            if (raw is IDictionary<string, object> dict)
            {
                float r = dict.TryGetValue("r", out var rv) ? ConvertToFloat(rv) : 0f;
                float g = dict.TryGetValue("g", out var gv) ? ConvertToFloat(gv) : 0f;
                float b = dict.TryGetValue("b", out var bv) ? ConvertToFloat(bv) : 0f;
                float a = dict.TryGetValue("a", out var av) ? ConvertToFloat(av) : 1f;
                return new Color(r, g, b, a);
            }
            return Color.white;
        }

        private static UnityEngine.Object ConvertToUnityObject(object raw, Type targetType)
        {
            if (raw is UnityEngine.Object uo)
                return targetType.IsInstanceOfType(uo) ? uo : null;

            string pathOrGuid = raw?.ToString();
            if (string.IsNullOrEmpty(pathOrGuid)) return null;

            var byPath = AssetDatabase.LoadAssetAtPath(pathOrGuid, targetType);
            if (byPath != null) return byPath;

            string guidPath = AssetDatabase.GUIDToAssetPath(pathOrGuid);
            if (!string.IsNullOrEmpty(guidPath))
                return AssetDatabase.LoadAssetAtPath(guidPath, targetType);

            return null;
        }
    }
}
