using System;
using System.Collections.Generic;
using UnityEngine;

namespace BehaviourFSM
{
    public readonly struct BlackboardSnapshot
    {
        public readonly string Name;
        public readonly BlackboardParameterType Type;
        public readonly object Value;

        public BlackboardSnapshot(string name, BlackboardParameterType type, object value)
        {
            Name = name;
            Type = type;
            Value = value;
        }
    }

    /// <summary>
    /// Per-NPC runtime Blackboard instantiated from <see cref="BehaviourGraph.parameters"/>
    /// plus any per-runner overrides.
    /// </summary>
    public class Blackboard
    {
        private readonly Dictionary<string, BlackboardParameterType> _types = new();
        private readonly Dictionary<string, bool> _bools = new();
        private readonly Dictionary<string, int> _ints = new();
        private readonly Dictionary<string, float> _floats = new();
        private readonly Dictionary<string, string> _strings = new();
        private readonly Dictionary<string, Vector3> _vector3s = new();
        private readonly Dictionary<string, UnityEngine.Object> _objects = new();
        private readonly List<string> _orderedNames = new();
        private readonly List<string> _endOfTickTriggers = new();

        public event Action<string> OnParameterChanged;

        public Blackboard() { }

        public Blackboard(IEnumerable<BlackboardParameterDefinition> definitions, IEnumerable<BlackboardOverride> overrides = null)
        {
            Initialize(definitions, overrides);
        }

        public void Initialize(IEnumerable<BlackboardParameterDefinition> definitions, IEnumerable<BlackboardOverride> overrides = null)
        {
            _types.Clear();
            _bools.Clear();
            _ints.Clear();
            _floats.Clear();
            _strings.Clear();
            _vector3s.Clear();
            _objects.Clear();
            _orderedNames.Clear();
            _endOfTickTriggers.Clear();

            if (definitions != null)
            {
                foreach (var def in definitions)
                {
                    if (def == null || string.IsNullOrEmpty(def.name) || _types.ContainsKey(def.name))
                        continue;

                    _types[def.name] = def.type;
                    _orderedNames.Add(def.name);

                    switch (def.type)
                    {
                        case BlackboardParameterType.Bool:
                            _bools[def.name] = def.defaultBool;
                            break;
                        case BlackboardParameterType.Int:
                            _ints[def.name] = def.defaultInt;
                            break;
                        case BlackboardParameterType.Float:
                            _floats[def.name] = def.defaultFloat;
                            break;
                        case BlackboardParameterType.Trigger:
                            _bools[def.name] = false;
                            if (def.triggerResetMode == TriggerResetMode.EndOfTick)
                                _endOfTickTriggers.Add(def.name);
                            break;
                        case BlackboardParameterType.String:
                            _strings[def.name] = def.defaultString ?? string.Empty;
                            break;
                        case BlackboardParameterType.Vector3:
                            _vector3s[def.name] = def.defaultVector3;
                            break;
                        case BlackboardParameterType.Object:
                            _objects[def.name] = def.defaultObject;
                            break;
                    }
                }
            }

            if (overrides != null)
            {
                foreach (var ov in overrides)
                {
                    if (ov == null || string.IsNullOrEmpty(ov.parameterName))
                        continue;

                    if (!_types.TryGetValue(ov.parameterName, out var expectedType) || expectedType != ov.type)
                        continue;

                    switch (ov.type)
                    {
                        case BlackboardParameterType.Bool:
                            _bools[ov.parameterName] = ov.boolValue;
                            break;
                        case BlackboardParameterType.Int:
                            _ints[ov.parameterName] = ov.intValue;
                            break;
                        case BlackboardParameterType.Float:
                            _floats[ov.parameterName] = ov.floatValue;
                            break;
                        case BlackboardParameterType.String:
                            _strings[ov.parameterName] = ov.stringValue ?? string.Empty;
                            break;
                        case BlackboardParameterType.Vector3:
                            _vector3s[ov.parameterName] = ov.vector3Value;
                            break;
                        case BlackboardParameterType.Object:
                            _objects[ov.parameterName] = ov.objectValue;
                            break;
                    }
                }
            }
        }

        public bool HasParameter(string name) => !string.IsNullOrEmpty(name) && _types.ContainsKey(name);

        public bool TryGetType(string name, out BlackboardParameterType type)
        {
            if (string.IsNullOrEmpty(name))
            {
                type = default;
                return false;
            }
            return _types.TryGetValue(name, out type);
        }

        public bool GetBool(string name) => _bools.TryGetValue(name, out var val) && val;

        public void SetBool(string name, bool value)
        {
            if (!_types.TryGetValue(name, out var type) || type != BlackboardParameterType.Bool)
                return;
            if (_bools.TryGetValue(name, out var prev) && prev == value)
                return;
            _bools[name] = value;
            OnParameterChanged?.Invoke(name);
        }

        public int GetInt(string name) => _ints.TryGetValue(name, out var val) ? val : 0;

        public void SetInt(string name, int value)
        {
            if (!_types.TryGetValue(name, out var type) || type != BlackboardParameterType.Int)
                return;
            if (_ints.TryGetValue(name, out var prev) && prev == value)
                return;
            _ints[name] = value;
            OnParameterChanged?.Invoke(name);
        }

        public float GetFloat(string name) => _floats.TryGetValue(name, out var val) ? val : 0f;

        public void SetFloat(string name, float value)
        {
            if (!_types.TryGetValue(name, out var type) || type != BlackboardParameterType.Float)
                return;
            if (_floats.TryGetValue(name, out var prev) && Mathf.Approximately(prev, value))
                return;
            _floats[name] = value;
            OnParameterChanged?.Invoke(name);
        }

        public bool GetTrigger(string name)
        {
            return _types.TryGetValue(name, out var type)
                && type == BlackboardParameterType.Trigger
                && _bools.TryGetValue(name, out var val)
                && val;
        }

        public void SetTrigger(string name)
        {
            if (!_types.TryGetValue(name, out var type) || type != BlackboardParameterType.Trigger)
                return;
            if (_bools.TryGetValue(name, out var prev) && prev)
                return;
            _bools[name] = true;
            OnParameterChanged?.Invoke(name);
        }

        public void ResetTrigger(string name)
        {
            if (!_types.TryGetValue(name, out var type) || type != BlackboardParameterType.Trigger)
                return;
            if (_bools.TryGetValue(name, out var prev) && !prev)
                return;
            _bools[name] = false;
            OnParameterChanged?.Invoke(name);
        }

        public bool ConsumeTrigger(string name)
        {
            if (!GetTrigger(name))
                return false;
            _bools[name] = false;
            OnParameterChanged?.Invoke(name);
            return true;
        }

        /// <summary>
        /// Reset mode of a Trigger parameter. Returns <see cref="TriggerResetMode.WhenConsumed"/>
        /// for unknown names and non-trigger parameters.
        /// </summary>
        public TriggerResetMode GetTriggerResetMode(string name)
        {
            return !string.IsNullOrEmpty(name) && _endOfTickTriggers.Contains(name)
                ? TriggerResetMode.EndOfTick
                : TriggerResetMode.WhenConsumed;
        }

        /// <summary>
        /// Clears every set trigger whose mode is <see cref="TriggerResetMode.EndOfTick"/>.
        /// Called by <see cref="BehaviourRuntimeInstance.Tick"/> after transitions are evaluated.
        /// </summary>
        public void ClearEndOfTickTriggers()
        {
            for (int i = 0; i < _endOfTickTriggers.Count; i++)
                ResetTrigger(_endOfTickTriggers[i]);
        }

        public string GetString(string name) => _strings.TryGetValue(name, out var val) ? val : string.Empty;

        public void SetString(string name, string value)
        {
            if (!_types.TryGetValue(name, out var type) || type != BlackboardParameterType.String)
                return;
            string normalized = value ?? string.Empty;
            if (_strings.TryGetValue(name, out var prev) && string.Equals(prev, normalized, StringComparison.Ordinal))
                return;
            _strings[name] = normalized;
            OnParameterChanged?.Invoke(name);
        }

        public Vector3 GetVector3(string name) => _vector3s.TryGetValue(name, out var val) ? val : Vector3.zero;

        public void SetVector3(string name, Vector3 value)
        {
            if (!_types.TryGetValue(name, out var type) || type != BlackboardParameterType.Vector3)
                return;
            if (_vector3s.TryGetValue(name, out var prev) && prev == value)
                return;
            _vector3s[name] = value;
            OnParameterChanged?.Invoke(name);
        }

        public UnityEngine.Object GetObject(string name) => _objects.TryGetValue(name, out var val) ? val : null;

        public T GetObject<T>(string name) where T : UnityEngine.Object => GetObject(name) as T;

        public void SetObject(string name, UnityEngine.Object value)
        {
            if (!_types.TryGetValue(name, out var type) || type != BlackboardParameterType.Object)
                return;
            if (_objects.TryGetValue(name, out var prev) && prev == value)
                return;
            _objects[name] = value;
            OnParameterChanged?.Invoke(name);
        }

        public List<BlackboardSnapshot> GetAllSnapshots()
        {
            var result = new List<BlackboardSnapshot>(_orderedNames.Count);
            foreach (var name in _orderedNames)
            {
                if (!_types.TryGetValue(name, out var type))
                    continue;

                object value = type switch
                {
                    BlackboardParameterType.Bool => GetBool(name),
                    BlackboardParameterType.Int => GetInt(name),
                    BlackboardParameterType.Float => GetFloat(name),
                    BlackboardParameterType.Trigger => GetTrigger(name),
                    BlackboardParameterType.String => GetString(name),
                    BlackboardParameterType.Vector3 => GetVector3(name),
                    BlackboardParameterType.Object => GetObject(name),
                    _ => null
                };
                result.Add(new BlackboardSnapshot(name, type, value));
            }
            return result;
        }
    }
}
