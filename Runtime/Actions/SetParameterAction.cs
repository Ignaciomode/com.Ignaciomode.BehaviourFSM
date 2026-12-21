using System;
using UnityEngine;

namespace BehaviourFSM
{
    [Serializable]
    [BehaviourCategory("Blackboard", DisplayName = "Set Parameter", Description = "Sets a Blackboard parameter on enter or exit.")]
    public class SetParameterAction : StateAction
    {
        public enum ExecutionPhase
        {
            OnEnter = 0,
            OnExit = 1
        }

        public ExecutionPhase phase = ExecutionPhase.OnEnter;
        public string parameterName = string.Empty;
        public BlackboardParameterType parameterType = BlackboardParameterType.Bool;
        public bool boolValue;
        public int intValue;
        public float floatValue;
        public string stringValue = string.Empty;
        public Vector3 vector3Value;

        [Tooltip("Object parameters only. Graph assets can't hold scene objects, so this is an asset or null; set scene objects from code with BehaviourMachineRunner.SetObject.")]
        public UnityEngine.Object objectValue;
        public bool completeImmediately = true;

        public override void OnEnter(BehaviourContext ctx)
        {
            if (phase == ExecutionPhase.OnEnter)
                Apply(ctx?.Blackboard);

            if (completeImmediately)
                MarkComplete();
        }

        public override void OnExit(BehaviourContext ctx)
        {
            if (phase == ExecutionPhase.OnExit)
                Apply(ctx?.Blackboard);
        }

        private void Apply(Blackboard bb)
        {
            if (bb == null || string.IsNullOrEmpty(parameterName))
                return;

            switch (parameterType)
            {
                case BlackboardParameterType.Bool:
                    bb.SetBool(parameterName, boolValue);
                    break;
                case BlackboardParameterType.Int:
                    bb.SetInt(parameterName, intValue);
                    break;
                case BlackboardParameterType.Float:
                    bb.SetFloat(parameterName, floatValue);
                    break;
                case BlackboardParameterType.Trigger:
                    bb.SetTrigger(parameterName);
                    break;
                case BlackboardParameterType.String:
                    bb.SetString(parameterName, stringValue);
                    break;
                case BlackboardParameterType.Vector3:
                    bb.SetVector3(parameterName, vector3Value);
                    break;
                case BlackboardParameterType.Object:
                    bb.SetObject(parameterName, objectValue);
                    break;
            }
        }

        public override string GetSummary()
        {
            if (string.IsNullOrEmpty(parameterName))
                return "Set Parameter (Unassigned)";
            return parameterType switch
            {
                BlackboardParameterType.Bool => $"{parameterName} = {boolValue}",
                BlackboardParameterType.Int => $"{parameterName} = {intValue}",
                BlackboardParameterType.Float => $"{parameterName} = {floatValue:0.##}",
                BlackboardParameterType.Trigger => $"Trigger {parameterName}",
                BlackboardParameterType.String => $"{parameterName} = \"{stringValue}\"",
                BlackboardParameterType.Vector3 => $"{parameterName} = {vector3Value}",
                BlackboardParameterType.Object => $"{parameterName} = {(objectValue != null ? objectValue.name : "null")}",
                _ => $"Set {parameterName}"
            };
        }
    }
}
