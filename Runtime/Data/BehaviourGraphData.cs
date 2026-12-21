using System;
using System.Collections.Generic;
using UnityEngine;

namespace BehaviourFSM
{
    public enum TransitionTargetKind
    {
        State = 0,
        SubStateMachine = 1,
        Exit = 2,
        ParentState = 3
    }

    [Serializable]
    public class TransitionData
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = string.Empty;
        public TransitionTargetKind targetKind = TransitionTargetKind.State;
        public string targetId = string.Empty;
        public bool waitForStateCompletion;
        public float minStateTime;
        public bool canTransitionToSelf;
        [SerializeReference]
        public List<TransitionCondition> conditions = new();
    }

    [Serializable]
    public class BehaviourStateData
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "New State";
        public Vector2 position;
        [SerializeReference]
        public List<StateAction> actions = new();
        public List<TransitionData> transitions = new();
    }

    [Serializable]
    public class SubStateMachineRef
    {
        public string id = Guid.NewGuid().ToString("N");
        public string targetMachineId = string.Empty;
        public Vector2 position;
        public List<TransitionData> exitTransitions = new();
    }

    /// <summary>
    /// Flat-serialized state machine container. Nested Sub-State Machines are stored
    /// in <see cref="BehaviourGraph.stateMachines"/> and referenced by GUID to avoid
    /// Unity's 10-level serialization depth limit.
    /// </summary>
    [Serializable]
    public class StateMachineData
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "Base Layer";
        public string parentMachineId = string.Empty;
        public string defaultStateId = string.Empty;

        public Vector2 entryPosition = new(-280f, 0f);
        public Vector2 anyStatePosition = new(-280f, -150f);
        public Vector2 exitPosition = new(380f, 0f);
        public Vector2 upNodePosition = new(380f, -150f);

        public List<BehaviourStateData> states = new();
        public List<SubStateMachineRef> subStateMachines = new();
        public List<TransitionData> entryTransitions = new();
        public List<TransitionData> anyStateTransitions = new();

        public BehaviourStateData FindStateById(string stateId)
        {
            if (string.IsNullOrEmpty(stateId)) return null;
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i] != null && states[i].id == stateId)
                    return states[i];
            }
            return null;
        }

        public BehaviourStateData FindStateByName(string stateName)
        {
            if (string.IsNullOrEmpty(stateName)) return null;
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i] != null && string.Equals(states[i].name, stateName, StringComparison.Ordinal))
                    return states[i];
            }
            return null;
        }

        public SubStateMachineRef FindSubMachineRefByTargetId(string targetMachineId)
        {
            if (string.IsNullOrEmpty(targetMachineId)) return null;
            for (int i = 0; i < subStateMachines.Count; i++)
            {
                if (subStateMachines[i] != null && subStateMachines[i].targetMachineId == targetMachineId)
                    return subStateMachines[i];
            }
            return null;
        }
    }
}
