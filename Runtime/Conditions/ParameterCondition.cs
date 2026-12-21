using System;
using UnityEngine;

namespace BehaviourFSM
{
    public enum ParameterComparison
    {
        IsTrue = 0,
        IsFalse = 1,
        Equals = 2,
        NotEquals = 3,
        Greater = 4,
        GreaterOrEqual = 5,
        Less = 6,
        LessOrEqual = 7,
        TriggerFired = 8,
        IsNull = 9,
        IsNotNull = 10,
        IsNullOrEmpty = 11,
        IsNotNullOrEmpty = 12
    }

    /// <summary>
    /// Built-in Animator-style condition that compares a Blackboard parameter.
    /// Automatically reports Trigger parameter names so they are consumed only when
    /// the entire transition succeeds.
    /// </summary>
    [Serializable]
    [BehaviourCategory("Blackboard", DisplayName = "Parameter Condition", Description = "Checks a Blackboard parameter value or trigger.")]
    public class ParameterCondition : TransitionCondition
    {
        public string parameterName = string.Empty;
        public BlackboardParameterType parameterType = BlackboardParameterType.Bool;
        public ParameterComparison comparison = ParameterComparison.IsTrue;

        [Tooltip("Bool parameters only: the value Equals and NotEquals compare against.")]
        public bool boolValue = true;
        public int intValue;
        public float floatValue;
        public string stringValue = string.Empty;
        public Vector3 vector3Value;

        public override string GetConsumedTriggerName()
        {
            return parameterType == BlackboardParameterType.Trigger ? parameterName : null;
        }

        public override bool Evaluate(BehaviourContext ctx)
        {
            if (ctx?.Blackboard == null || string.IsNullOrEmpty(parameterName))
                return false;

            var bb = ctx.Blackboard;
            if (!bb.TryGetType(parameterName, out var actualType))
                return false;

            switch (actualType)
            {
                case BlackboardParameterType.Bool:
                {
                    bool v = bb.GetBool(parameterName);
                    return comparison switch
                    {
                        ParameterComparison.IsTrue => v,
                        ParameterComparison.IsFalse => !v,
                        ParameterComparison.Equals => v == boolValue,
                        ParameterComparison.NotEquals => v != boolValue,
                        _ => v
                    };
                }
                case BlackboardParameterType.Trigger:
                    return bb.GetTrigger(parameterName);

                case BlackboardParameterType.Int:
                {
                    int v = bb.GetInt(parameterName);
                    return comparison switch
                    {
                        ParameterComparison.Equals => v == intValue,
                        ParameterComparison.NotEquals => v != intValue,
                        ParameterComparison.Greater => v > intValue,
                        ParameterComparison.GreaterOrEqual => v >= intValue,
                        ParameterComparison.Less => v < intValue,
                        ParameterComparison.LessOrEqual => v <= intValue,
                        _ => false
                    };
                }
                case BlackboardParameterType.Float:
                {
                    float v = bb.GetFloat(parameterName);
                    return comparison switch
                    {
                        ParameterComparison.Equals => Mathf.Approximately(v, floatValue),
                        ParameterComparison.NotEquals => !Mathf.Approximately(v, floatValue),
                        ParameterComparison.Greater => v > floatValue,
                        ParameterComparison.GreaterOrEqual => v >= floatValue,
                        ParameterComparison.Less => v < floatValue,
                        ParameterComparison.LessOrEqual => v <= floatValue,
                        _ => false
                    };
                }
                case BlackboardParameterType.String:
                {
                    string v = bb.GetString(parameterName);
                    return comparison switch
                    {
                        ParameterComparison.Equals => string.Equals(v, stringValue, StringComparison.Ordinal),
                        ParameterComparison.NotEquals => !string.Equals(v, stringValue, StringComparison.Ordinal),
                        ParameterComparison.IsNullOrEmpty => string.IsNullOrEmpty(v),
                        ParameterComparison.IsNotNullOrEmpty => !string.IsNullOrEmpty(v),
                        _ => false
                    };
                }
                case BlackboardParameterType.Vector3:
                {
                    Vector3 v = bb.GetVector3(parameterName);
                    return comparison switch
                    {
                        ParameterComparison.Equals => v == vector3Value,
                        ParameterComparison.NotEquals => v != vector3Value,
                        _ => false
                    };
                }
                case BlackboardParameterType.Object:
                {
                    var v = bb.GetObject(parameterName);
                    return comparison switch
                    {
                        ParameterComparison.IsNull => v == null,
                        ParameterComparison.IsNotNull => v != null,
                        _ => v != null
                    };
                }
                default:
                    return false;
            }
        }

        public override string GetSummary()
        {
            if (string.IsNullOrEmpty(parameterName))
                return "Parameter (Unassigned)";

            return parameterType switch
            {
                BlackboardParameterType.Bool => comparison switch
                {
                    ParameterComparison.IsFalse => $"{parameterName} is false",
                    ParameterComparison.Equals => $"{parameterName} == {(boolValue ? "true" : "false")}",
                    ParameterComparison.NotEquals => $"{parameterName} != {(boolValue ? "true" : "false")}",
                    _ => $"{parameterName} is true"
                },
                BlackboardParameterType.Trigger => $"Trigger: {parameterName}",
                BlackboardParameterType.Int => $"{parameterName} {OpSymbol(comparison)} {intValue}",
                BlackboardParameterType.Float => $"{parameterName} {OpSymbol(comparison)} {floatValue:0.##}",
                BlackboardParameterType.String => comparison is ParameterComparison.IsNullOrEmpty or ParameterComparison.IsNotNullOrEmpty
                    ? $"{parameterName} {comparison}"
                    : $"{parameterName} {OpSymbol(comparison)} \"{stringValue}\"",
                BlackboardParameterType.Object => $"{parameterName} {comparison}",
                BlackboardParameterType.Vector3 => $"{parameterName} {OpSymbol(comparison)} {vector3Value}",
                _ => parameterName
            };
        }

        private static string OpSymbol(ParameterComparison op) => op switch
        {
            ParameterComparison.Equals => "==",
            ParameterComparison.NotEquals => "!=",
            ParameterComparison.Greater => ">",
            ParameterComparison.GreaterOrEqual => ">=",
            ParameterComparison.Less => "<",
            ParameterComparison.LessOrEqual => "<=",
            _ => op.ToString()
        };
    }
}
