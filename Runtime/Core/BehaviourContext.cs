using System;
using System.Collections.Generic;
using UnityEngine;

namespace BehaviourFSM
{
    /// <summary>
    /// Per-NPC execution context passed to <see cref="StateAction"/> and
    /// <see cref="TransitionCondition"/> instances.
    /// </summary>
    public class BehaviourContext
    {
        private readonly Dictionary<Type, Component> _componentCache = new();

        public BehaviourMachineRunner Runner { get; }
        public GameObject GameObject { get; }
        public Transform Transform { get; }
        public Blackboard Blackboard { get; }

        public float StateElapsedTime { get; internal set; }
        public string ActiveStateId { get; internal set; }
        public string ActiveStateName { get; internal set; }

        public BehaviourContext(BehaviourMachineRunner runner, GameObject gameObject, Blackboard blackboard)
        {
            Runner = runner;
            GameObject = gameObject;
            Transform = gameObject != null ? gameObject.transform : null;
            Blackboard = blackboard ?? new Blackboard();
        }

        /// <summary>
        /// Looks up and caches a component on the NPC <see cref="GameObject"/>.
        /// </summary>
        public T GetCachedComponent<T>() where T : Component
        {
            if (GameObject == null)
                return null;

            var type = typeof(T);
            if (_componentCache.TryGetValue(type, out var cached))
                return cached as T;

            var comp = GameObject.GetComponent<T>();
            _componentCache[type] = comp;
            return comp;
        }
    }
}
