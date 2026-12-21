using System;
using System.Collections.Generic;
using UnityEngine;

namespace BehaviourFSM
{
    public readonly struct TransitionRecord
    {
        public readonly float Time;
        public readonly string TransitionId;
        public readonly string FromMachineId;
        public readonly string FromStateId;
        public readonly string FromStateName;
        public readonly string ToStateId;
        public readonly string ToStateName;

        public TransitionRecord(
            float time,
            string transitionId,
            string fromMachineId,
            string fromStateId,
            string fromStateName,
            string toStateId,
            string toStateName)
        {
            Time = time;
            TransitionId = transitionId;
            FromMachineId = fromMachineId;
            FromStateId = fromStateId;
            FromStateName = fromStateName;
            ToStateId = toStateId;
            ToStateName = toStateName;
        }
    }

    /// <summary>
    /// Isolated runtime execution engine for a <see cref="BehaviourGraph"/>.
    /// Safe for multiple NPCs to share one graph asset and directly testable in EditMode.
    /// </summary>
    public class BehaviourRuntimeInstance
    {
        private const int MaxTransitionsPerStep = 16;
        private const int MaxEntryDepth = 32;
        private const int MaxHistoryCount = 20;

        private sealed class RuntimeTransition
        {
            public TransitionData Source;
            public List<TransitionCondition> Conditions;
            public bool TargetMissing;
        }

        private sealed class RuntimeState
        {
            public BehaviourStateData Source;
            public StateMachineData OwnerMachine;
            public List<StateAction> Actions;
            public List<RuntimeTransition> Transitions;
        }

        private sealed class RuntimeSubMachineRef
        {
            public SubStateMachineRef Source;
            public List<RuntimeTransition> ExitTransitions;
        }

        private sealed class RuntimeMachine
        {
            public StateMachineData Source;
            public List<RuntimeTransition> EntryTransitions;
            public List<RuntimeTransition> AnyStateTransitions;
            public Dictionary<string, RuntimeSubMachineRef> SubMachineRefsByTargetId = new();
        }

        private readonly BehaviourGraph _graph;
        private readonly BehaviourContext _context;
        private readonly Dictionary<string, RuntimeMachine> _machines = new();
        private readonly Dictionary<string, RuntimeState> _states = new();
        private readonly List<string> _activeMachineStack = new();
        private readonly List<TransitionRecord> _recentTransitions = new();
        private readonly HashSet<string> _firedTransitionsThisStep = new();
        private readonly List<string> _transitionsWithMissingTarget = new();

        private RuntimeState _activeState;
        private float _totalRuntime;

        public BehaviourGraph Graph => _graph;
        public BehaviourContext Context => _context;
        public Blackboard Blackboard => _context.Blackboard;
        public bool IsRunning { get; private set; }
        public string ActiveStateId => _activeState?.Source.id ?? string.Empty;
        public string ActiveStateName => _activeState?.Source.name ?? string.Empty;
        public string ActiveMachineId => _activeState?.OwnerMachine.id ?? string.Empty;
        public float StateElapsedTime => _context.StateElapsedTime;
        public IReadOnlyList<string> ActiveMachineStack => _activeMachineStack;
        public IReadOnlyList<TransitionRecord> RecentTransitions => _recentTransitions;

        /// <summary>
        /// IDs of transitions whose target state or machine doesn't exist in the graph.
        /// The runtime never takes them; the graph window's validation reports them as errors.
        /// </summary>
        public IReadOnlyList<string> TransitionsWithMissingTarget => _transitionsWithMissingTarget;

        public event Action<string, string> OnStateEntered;
        public event Action<string, string> OnStateExited;
        public event Action<TransitionRecord> OnTransitionTaken;

        public BehaviourRuntimeInstance(
            BehaviourGraph graph,
            BehaviourMachineRunner runner = null,
            GameObject gameObject = null,
            IEnumerable<BlackboardOverride> overrides = null)
        {
            _graph = graph ?? throw new ArgumentNullException(nameof(graph));
            var blackboard = new Blackboard(graph.parameters, overrides);
            _context = new BehaviourContext(runner, gameObject, blackboard);
            BuildRuntimeCache();
        }

        private void BuildRuntimeCache()
        {
            _machines.Clear();
            _states.Clear();

            if (_graph.stateMachines == null)
                return;

            foreach (var machineData in _graph.stateMachines)
            {
                if (machineData == null || string.IsNullOrEmpty(machineData.id))
                    continue;

                var rtMachine = new RuntimeMachine
                {
                    Source = machineData,
                    EntryTransitions = CloneTransitions(machineData.entryTransitions),
                    AnyStateTransitions = CloneTransitions(machineData.anyStateTransitions)
                };

                if (machineData.subStateMachines != null)
                {
                    foreach (var subRef in machineData.subStateMachines)
                    {
                        if (subRef == null || string.IsNullOrEmpty(subRef.targetMachineId))
                            continue;
                        rtMachine.SubMachineRefsByTargetId[subRef.targetMachineId] = new RuntimeSubMachineRef
                        {
                            Source = subRef,
                            ExitTransitions = CloneTransitions(subRef.exitTransitions)
                        };
                    }
                }

                _machines[machineData.id] = rtMachine;

                if (machineData.states != null)
                {
                    foreach (var stateData in machineData.states)
                    {
                        if (stateData == null || string.IsNullOrEmpty(stateData.id))
                            continue;

                        var actions = new List<StateAction>();
                        if (stateData.actions != null)
                        {
                            foreach (var action in stateData.actions)
                            {
                                if (action != null)
                                    actions.Add(action.CreateRuntimeCopy());
                            }
                        }

                        var rtState = new RuntimeState
                        {
                            Source = stateData,
                            OwnerMachine = machineData,
                            Actions = actions,
                            Transitions = CloneTransitions(stateData.transitions)
                        };
                        _states[stateData.id] = rtState;
                    }
                }
            }

            MarkTransitionsWithMissingTargets();
        }

        private void MarkTransitionsWithMissingTargets()
        {
            _transitionsWithMissingTarget.Clear();

            foreach (var machine in _machines.Values)
            {
                MarkMissingTargets(machine.EntryTransitions, machine.Source.name, "Entry");
                MarkMissingTargets(machine.AnyStateTransitions, machine.Source.name, "Any State");
                foreach (var subRef in machine.SubMachineRefsByTargetId.Values)
                    MarkMissingTargets(subRef.ExitTransitions, machine.Source.name, "Sub-State Machine exit");
            }

            foreach (var state in _states.Values)
                MarkMissingTargets(state.Transitions, state.OwnerMachine.name, state.Source.name);
        }

        private void MarkMissingTargets(List<RuntimeTransition> transitions, string machineName, string sourceName)
        {
            for (int i = 0; i < transitions.Count; i++)
            {
                var transition = transitions[i];
                if (IsTargetResolvable(transition.Source))
                    continue;

                transition.TargetMissing = true;
                _transitionsWithMissingTarget.Add(transition.Source.id);
                Debug.LogWarning(
                    $"[BehaviourFSM] Transition '{transition.Source.id}' from '{sourceName}' in '{machineName}' on '{_graph.name}' " +
                    $"points to a missing {transition.Source.targetKind} '{transition.Source.targetId}'. It will never be taken.");
            }
        }

        private bool IsTargetResolvable(TransitionData data)
        {
            switch (data.targetKind)
            {
                case TransitionTargetKind.Exit:
                    return true;
                case TransitionTargetKind.State:
                case TransitionTargetKind.ParentState:
                    return !string.IsNullOrEmpty(data.targetId) && _states.ContainsKey(data.targetId);
                case TransitionTargetKind.SubStateMachine:
                    return !string.IsNullOrEmpty(data.targetId) && _machines.ContainsKey(data.targetId);
                default:
                    return false;
            }
        }

        private static List<RuntimeTransition> CloneTransitions(List<TransitionData> sourceList)
        {
            var result = new List<RuntimeTransition>();
            if (sourceList == null)
                return result;

            foreach (var t in sourceList)
            {
                if (t == null) continue;
                var conditions = new List<TransitionCondition>();
                if (t.conditions != null)
                {
                    foreach (var cond in t.conditions)
                    {
                        if (cond != null)
                            conditions.Add(cond.CreateRuntimeCopy());
                    }
                }

                result.Add(new RuntimeTransition
                {
                    Source = t,
                    Conditions = conditions
                });
            }
            return result;
        }

        public void Start()
        {
            if (IsRunning)
                Stop();

            _totalRuntime = 0f;
            var root = _graph.GetRootMachine();
            if (root == null)
                return;

            IsRunning = true;
            EnterMachine(root.id, 0);
        }

        public void Stop()
        {
            if (!IsRunning)
                return;

            ExitActiveState();
            _activeMachineStack.Clear();
            IsRunning = false;
        }

        public void Tick(float deltaTime)
        {
            if (!IsRunning)
                return;

            _totalRuntime += deltaTime;

            if (_activeState != null)
            {
                _context.StateElapsedTime += deltaTime;
                var actions = _activeState.Actions;
                for (int i = 0; i < actions.Count; i++)
                {
                    actions[i].OnUpdate(_context, deltaTime);
                }
            }

            EvaluateTransitions();

            // Triggers marked EndOfTick were seen by this Tick's evaluation, so they don't
            // carry over into a later state that happens to check them.
            _context.Blackboard.ClearEndOfTickTriggers();
        }

        public void FixedTick(float fixedDeltaTime)
        {
            if (!IsRunning || _activeState == null)
                return;

            var actions = _activeState.Actions;
            for (int i = 0; i < actions.Count; i++)
            {
                actions[i].OnFixedUpdate(_context, fixedDeltaTime);
            }
        }

        public bool ForceState(string stateIdOrName)
        {
            if (string.IsNullOrEmpty(stateIdOrName))
                return false;

            RuntimeState target = null;
            if (!_states.TryGetValue(stateIdOrName, out target))
            {
                foreach (var kvp in _states)
                {
                    if (string.Equals(kvp.Value.Source.name, stateIdOrName, StringComparison.Ordinal))
                    {
                        target = kvp.Value;
                        break;
                    }
                }
            }

            if (target == null)
                return false;

            if (!IsRunning)
                IsRunning = true;

            string fromMachine = ActiveMachineId;
            string fromId = ActiveStateId;
            string fromName = ActiveStateName;

            ExitActiveState();
            RecordTransition(string.Empty, fromMachine, fromId, fromName, target.Source.id, target.Source.name);
            EnterLeafState(target);
            return true;
        }

        public IReadOnlyList<StateAction> GetActiveRuntimeActions()
        {
            return _activeState != null ? _activeState.Actions : Array.Empty<StateAction>();
        }

        public bool AreActiveActionsComplete()
        {
            if (_activeState == null)
                return true;

            var actions = _activeState.Actions;
            for (int i = 0; i < actions.Count; i++)
            {
                if (!actions[i].IsComplete)
                    return false;
            }
            return true;
        }

        public string GetActiveBreadcrumb()
        {
            if (_activeState == null)
                return string.Empty;

            string machinePath = _graph.GetMachineBreadcrumb(_activeState.OwnerMachine.id);
            return string.IsNullOrEmpty(machinePath)
                ? _activeState.Source.name
                : $"{machinePath} > {_activeState.Source.name}";
        }

        private void EvaluateTransitions()
        {
            _firedTransitionsThisStep.Clear();
            int steps = 0;
            while (steps < MaxTransitionsPerStep)
            {
                if (!TryFindNextTransition(out var chosenTransition, out var sourceMachineId))
                    break;

                steps++;
                if (!string.IsNullOrEmpty(chosenTransition.Source.id))
                    _firedTransitionsThisStep.Add(chosenTransition.Source.id);
                ExecuteTransition(chosenTransition, sourceMachineId);
            }

            if (steps >= MaxTransitionsPerStep)
            {
                Debug.LogWarning($"[BehaviourFSM] Exceeded max {MaxTransitionsPerStep} chained transitions in a single Tick on '{_graph.name}'. Check for zero-condition transition loops.");
            }
        }

        private bool TryFindNextTransition(out RuntimeTransition chosen, out string sourceMachineId)
        {
            chosen = null;
            sourceMachineId = string.Empty;

            // 1. Evaluate Any State transitions from root down to active leaf machine
            for (int i = 0; i < _activeMachineStack.Count; i++)
            {
                string machineId = _activeMachineStack[i];
                if (!_machines.TryGetValue(machineId, out var rtMachine))
                    continue;

                for (int t = 0; t < rtMachine.AnyStateTransitions.Count; t++)
                {
                    var transition = rtMachine.AnyStateTransitions[t];
                    if (transition.TargetMissing || _firedTransitionsThisStep.Contains(transition.Source.id))
                        continue;

                    if (!transition.Source.canTransitionToSelf &&
                        transition.Source.targetKind == TransitionTargetKind.State &&
                        transition.Source.targetId == ActiveStateId)
                    {
                        continue;
                    }

                    if (EvaluateTransition(transition, isFromActiveState: false))
                    {
                        chosen = transition;
                        sourceMachineId = machineId;
                        return true;
                    }
                }
            }

            // 2. Evaluate active state's outgoing transitions in priority order
            if (_activeState != null)
            {
                var transitions = _activeState.Transitions;
                for (int t = 0; t < transitions.Count; t++)
                {
                    var transition = transitions[t];
                    if (transition.TargetMissing || _firedTransitionsThisStep.Contains(transition.Source.id))
                        continue;

                    if (EvaluateTransition(transition, isFromActiveState: true))
                    {
                        chosen = transition;
                        sourceMachineId = _activeState.OwnerMachine.id;
                        return true;
                    }
                }
            }

            return false;
        }

        private bool EvaluateTransition(RuntimeTransition transition, bool isFromActiveState)
        {
            var data = transition.Source;

            if (isFromActiveState && _activeState != null)
            {
                if (data.minStateTime > 0f && _context.StateElapsedTime < data.minStateTime)
                    return false;

                if (data.waitForStateCompletion && !AreActiveActionsComplete())
                    return false;
            }

            var conditions = transition.Conditions;
            for (int i = 0; i < conditions.Count; i++)
            {
                if (!conditions[i].Evaluate(_context))
                    return false;
            }

            return true;
        }

        private static bool EvaluateConditionsOnly(RuntimeTransition transition, BehaviourContext ctx)
        {
            var conditions = transition.Conditions;
            for (int i = 0; i < conditions.Count; i++)
            {
                if (!conditions[i].Evaluate(ctx))
                    return false;
            }
            return true;
        }

        private void ConsumeTriggers(RuntimeTransition transition)
        {
            var conditions = transition.Conditions;
            for (int i = 0; i < conditions.Count; i++)
            {
                string triggerName = conditions[i].GetConsumedTriggerName();
                if (!string.IsNullOrEmpty(triggerName))
                    _context.Blackboard.ConsumeTrigger(triggerName);
            }
        }

        private void ExecuteTransition(RuntimeTransition transition, string sourceMachineId)
        {
            ConsumeTriggers(transition);

            string fromStateId = ActiveStateId;
            string fromStateName = ActiveStateName;
            string fromMachineId = ActiveMachineId;

            ExitActiveState();

            var data = transition.Source;
            switch (data.targetKind)
            {
                case TransitionTargetKind.State:
                case TransitionTargetKind.ParentState:
                    if (_states.TryGetValue(data.targetId, out var targetState))
                    {
                        RecordTransition(data.id, fromMachineId, fromStateId, fromStateName, targetState.Source.id, targetState.Source.name);
                        EnterLeafState(targetState);
                    }
                    break;

                case TransitionTargetKind.SubStateMachine:
                    RecordTransition(data.id, fromMachineId, fromStateId, fromStateName, data.targetId, ResolveTargetName(data));
                    EnterMachine(data.targetId, 0);
                    break;

                case TransitionTargetKind.Exit:
                    RecordTransition(data.id, fromMachineId, fromStateId, fromStateName, "Exit", "Exit");
                    ExitMachineToParent(sourceMachineId, 0);
                    break;
            }

            // Safety net: a transition must never leave the NPC without an active state
            // (for example, a sub-state machine with no states). Fall back to the root's entry.
            if (_activeState == null && IsRunning)
            {
                Debug.LogWarning($"[BehaviourFSM] Transition '{data.id}' on '{_graph.name}' left no active state. Re-entering the root machine.");
                var root = _graph.GetRootMachine();
                if (root != null)
                    EnterMachine(root.id, 0);
            }
        }

        private string ResolveTargetName(TransitionData data)
        {
            if (_machines.TryGetValue(data.targetId, out var m))
                return m.Source.name;
            if (_states.TryGetValue(data.targetId, out var s))
                return s.Source.name;
            return data.targetId;
        }

        private void EnterMachine(string machineId, int depth)
        {
            if (depth >= MaxEntryDepth)
            {
                Debug.LogWarning($"[BehaviourFSM] Max Sub-State Machine entry depth ({MaxEntryDepth}) exceeded on '{_graph.name}'.");
                return;
            }

            if (!_machines.TryGetValue(machineId, out var rtMachine))
                return;

            // Check Entry transitions first
            for (int i = 0; i < rtMachine.EntryTransitions.Count; i++)
            {
                var entryTransition = rtMachine.EntryTransitions[i];
                if (entryTransition.TargetMissing)
                    continue;
                if (EvaluateConditionsOnly(entryTransition, _context))
                {
                    ConsumeTriggers(entryTransition);
                    var data = entryTransition.Source;
                    if (data.targetKind == TransitionTargetKind.State && _states.TryGetValue(data.targetId, out var entryState))
                    {
                        RecordTransition(data.id, machineId, "Entry", "Entry", entryState.Source.id, entryState.Source.name);
                        EnterLeafState(entryState);
                        return;
                    }
                    if (data.targetKind == TransitionTargetKind.SubStateMachine)
                    {
                        RecordTransition(data.id, machineId, "Entry", "Entry", data.targetId, ResolveTargetName(data));
                        EnterMachine(data.targetId, depth + 1);
                        return;
                    }
                    if (data.targetKind == TransitionTargetKind.Exit)
                    {
                        ExitMachineToParent(machineId, depth + 1);
                        return;
                    }
                }
            }

            // Fallback to Default State (or Default Sub-State Machine)
            string defaultId = rtMachine.Source.defaultStateId;
            if (!string.IsNullOrEmpty(defaultId))
            {
                if (_states.TryGetValue(defaultId, out var defaultState))
                {
                    EnterLeafState(defaultState);
                    return;
                }
                if (_machines.ContainsKey(defaultId))
                {
                    EnterMachine(defaultId, depth + 1);
                    return;
                }
            }

            // Final fallback: first state in machine if default wasn't set
            if (rtMachine.Source.states.Count > 0 && _states.TryGetValue(rtMachine.Source.states[0].id, out var firstState))
            {
                EnterLeafState(firstState);
            }
        }

        private void ExitMachineToParent(string childMachineId, int depth)
        {
            if (depth >= MaxEntryDepth)
            {
                Debug.LogWarning($"[BehaviourFSM] Max Sub-State Machine exit depth ({MaxEntryDepth}) exceeded on '{_graph.name}'.");
                return;
            }

            if (!_machines.TryGetValue(childMachineId, out var childMachine))
                return;

            string parentId = childMachine.Source.parentMachineId;
            if (string.IsNullOrEmpty(parentId) || !_machines.TryGetValue(parentId, out var parentMachine))
            {
                // Root machine exited -> re-enter root
                EnterMachine(childMachineId, depth + 1);
                return;
            }

            if (parentMachine.SubMachineRefsByTargetId.TryGetValue(childMachineId, out var subRef))
            {
                for (int i = 0; i < subRef.ExitTransitions.Count; i++)
                {
                    var exitTransition = subRef.ExitTransitions[i];
                    if (exitTransition.TargetMissing)
                        continue;
                    if (EvaluateConditionsOnly(exitTransition, _context))
                    {
                        ConsumeTriggers(exitTransition);
                        var data = exitTransition.Source;
                        if ((data.targetKind == TransitionTargetKind.State || data.targetKind == TransitionTargetKind.ParentState)
                            && _states.TryGetValue(data.targetId, out var targetState))
                        {
                            RecordTransition(data.id, parentId, childMachine.Source.name, childMachine.Source.name, targetState.Source.id, targetState.Source.name);
                            EnterLeafState(targetState);
                            return;
                        }
                        if (data.targetKind == TransitionTargetKind.SubStateMachine)
                        {
                            RecordTransition(data.id, parentId, childMachine.Source.name, childMachine.Source.name, data.targetId, ResolveTargetName(data));
                            EnterMachine(data.targetId, depth + 1);
                            return;
                        }
                        if (data.targetKind == TransitionTargetKind.Exit)
                        {
                            ExitMachineToParent(parentId, depth + 1);
                            return;
                        }
                    }
                }
            }

            // Like Animator: if no exit transition matched, re-enter parent machine via Entry
            EnterMachine(parentId, depth + 1);
        }

        private void EnterLeafState(RuntimeState state)
        {
            _activeState = state;
            UpdateMachineStack(state.OwnerMachine.id);

            _context.StateElapsedTime = 0f;
            _context.ActiveStateId = state.Source.id;
            _context.ActiveStateName = state.Source.name;

            var actions = state.Actions;
            for (int i = 0; i < actions.Count; i++)
            {
                actions[i].ResetCompletion();
                actions[i].OnEnter(_context);
            }

            OnStateEntered?.Invoke(state.Source.id, state.Source.name);
        }

        private void ExitActiveState()
        {
            if (_activeState == null)
                return;

            var exiting = _activeState;
            var actions = exiting.Actions;
            for (int i = 0; i < actions.Count; i++)
            {
                actions[i].OnExit(_context);
            }

            _activeState = null;
            _context.ActiveStateId = string.Empty;
            _context.ActiveStateName = string.Empty;
            _context.StateElapsedTime = 0f;

            OnStateExited?.Invoke(exiting.Source.id, exiting.Source.name);
        }

        private void UpdateMachineStack(string leafMachineId)
        {
            _activeMachineStack.Clear();
            var path = _graph.GetMachinePath(leafMachineId);
            for (int i = 0; i < path.Count; i++)
                _activeMachineStack.Add(path[i].id);
        }

        private void RecordTransition(
            string transitionId,
            string fromMachineId,
            string fromStateId,
            string fromStateName,
            string toStateId,
            string toStateName)
        {
            var record = new TransitionRecord(
                _totalRuntime,
                transitionId,
                fromMachineId,
                fromStateId,
                fromStateName,
                toStateId,
                toStateName);

            _recentTransitions.Add(record);
            if (_recentTransitions.Count > MaxHistoryCount)
                _recentTransitions.RemoveAt(0);

            OnTransitionTaken?.Invoke(record);
        }
    }
}
