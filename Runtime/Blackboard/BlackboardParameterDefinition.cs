using System;
using UnityEngine;

namespace BehaviourFSM
{
    /// <summary>
    /// Serialized Blackboard parameter declaration stored on a <see cref="BehaviourGraph"/> asset.
    /// </summary>
    [Serializable]
    public class BlackboardParameterDefinition
    {
        public string name = "NewParameter";
        public BlackboardParameterType type = BlackboardParameterType.Bool;
        public bool defaultBool;
        public int defaultInt;
        public float defaultFloat;
        public string defaultString = string.Empty;
        public Vector3 defaultVector3;
        public UnityEngine.Object defaultObject;

        [Tooltip("Trigger parameters only: when the trigger goes back to false on its own.")]
        public TriggerResetMode triggerResetMode = TriggerResetMode.WhenConsumed;

        public BlackboardParameterDefinition Clone()
        {
            return new BlackboardParameterDefinition
            {
                name = name,
                type = type,
                defaultBool = defaultBool,
                defaultInt = defaultInt,
                defaultFloat = defaultFloat,
                defaultString = defaultString,
                defaultVector3 = defaultVector3,
                defaultObject = defaultObject,
                triggerResetMode = triggerResetMode
            };
        }
    }

    /// <summary>
    /// Per-NPC Blackboard value override stored on a <see cref="BehaviourMachineRunner"/>.
    /// </summary>
    [Serializable]
    public class BlackboardOverride
    {
        public string parameterName = string.Empty;
        public BlackboardParameterType type = BlackboardParameterType.Bool;
        public bool boolValue;
        public int intValue;
        public float floatValue;
        public string stringValue = string.Empty;
        public Vector3 vector3Value;
        public UnityEngine.Object objectValue;
    }
}
