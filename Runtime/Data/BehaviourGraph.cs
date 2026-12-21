using System;
using System.Collections.Generic;
using UnityEngine;

namespace BehaviourFSM
{
    /// <summary>
    /// Immutable-at-runtime ScriptableObject asset representing an Animator-style
    /// NPC Behaviour State Machine. Multiple <see cref="BehaviourMachineRunner"/> instances
    /// share a single asset safely.
    /// </summary>
    [CreateAssetMenu(fileName = "NewBehaviourGraph", menuName = "Behaviour FSM/Behaviour Graph")]
    public class BehaviourGraph : ScriptableObject
    {
        public string rootMachineId = string.Empty;
        public List<StateMachineData> stateMachines = new();
        public List<BlackboardParameterDefinition> parameters = new();

        private void OnEnable()
        {
            EnsureRootMachine();
        }

        public StateMachineData EnsureRootMachine()
        {
            if (stateMachines == null)
                stateMachines = new List<StateMachineData>();

            if (!string.IsNullOrEmpty(rootMachineId))
            {
                var existing = FindMachine(rootMachineId);
                if (existing != null)
                    return existing;
            }

            if (stateMachines.Count > 0 && stateMachines[0] != null && string.IsNullOrEmpty(stateMachines[0].parentMachineId))
            {
                rootMachineId = stateMachines[0].id;
                return stateMachines[0];
            }

            var root = new StateMachineData
            {
                id = Guid.NewGuid().ToString("N"),
                name = "Root",
                parentMachineId = string.Empty
            };
            rootMachineId = root.id;
            stateMachines.Insert(0, root);
            return root;
        }

        public StateMachineData GetRootMachine()
        {
            return FindMachine(rootMachineId) ?? EnsureRootMachine();
        }

        public StateMachineData FindMachine(string machineId)
        {
            if (string.IsNullOrEmpty(machineId) || stateMachines == null)
                return null;

            for (int i = 0; i < stateMachines.Count; i++)
            {
                if (stateMachines[i] != null && stateMachines[i].id == machineId)
                    return stateMachines[i];
            }
            return null;
        }

        public StateMachineData FindMachineByName(string machineName, string parentMachineId = null)
        {
            if (string.IsNullOrEmpty(machineName) || stateMachines == null)
                return null;

            for (int i = 0; i < stateMachines.Count; i++)
            {
                var m = stateMachines[i];
                if (m == null) continue;
                if (parentMachineId != null && m.parentMachineId != parentMachineId) continue;
                if (string.Equals(m.name, machineName, StringComparison.Ordinal))
                    return m;
            }
            return null;
        }

        public BehaviourStateData FindState(string stateId, out StateMachineData ownerMachine)
        {
            ownerMachine = null;
            if (string.IsNullOrEmpty(stateId) || stateMachines == null)
                return null;

            for (int i = 0; i < stateMachines.Count; i++)
            {
                var m = stateMachines[i];
                if (m == null) continue;
                var state = m.FindStateById(stateId);
                if (state != null)
                {
                    ownerMachine = m;
                    return state;
                }
            }
            return null;
        }

        public BehaviourStateData FindStateByName(string stateName, out StateMachineData ownerMachine)
        {
            ownerMachine = null;
            if (string.IsNullOrEmpty(stateName) || stateMachines == null)
                return null;

            for (int i = 0; i < stateMachines.Count; i++)
            {
                var m = stateMachines[i];
                if (m == null) continue;
                var state = m.FindStateByName(stateName);
                if (state != null)
                {
                    ownerMachine = m;
                    return state;
                }
            }
            return null;
        }

        public SubStateMachineRef FindSubMachineRef(string parentMachineId, string childMachineId)
        {
            var parent = FindMachine(parentMachineId);
            return parent?.FindSubMachineRefByTargetId(childMachineId);
        }

        public List<StateMachineData> GetMachinePath(string machineId)
        {
            var path = new List<StateMachineData>();
            var visited = new HashSet<string>();
            var current = FindMachine(machineId);

            while (current != null && visited.Add(current.id))
            {
                path.Add(current);
                if (string.IsNullOrEmpty(current.parentMachineId))
                    break;
                current = FindMachine(current.parentMachineId);
            }

            path.Reverse();
            return path;
        }

        public string GetMachineBreadcrumb(string machineId)
        {
            var path = GetMachinePath(machineId);
            if (path.Count == 0) return string.Empty;
            var names = new string[path.Count];
            for (int i = 0; i < path.Count; i++)
                names[i] = path[i].name;
            return string.Join(" > ", names);
        }

        public BlackboardParameterDefinition FindParameter(string parameterName)
        {
            if (string.IsNullOrEmpty(parameterName) || parameters == null)
                return null;
            for (int i = 0; i < parameters.Count; i++)
            {
                if (parameters[i] != null && parameters[i].name == parameterName)
                    return parameters[i];
            }
            return null;
        }
    }
}
