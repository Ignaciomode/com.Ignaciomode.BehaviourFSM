using System;
using UnityEngine;

namespace BehaviourFSM
{
    [Serializable]
    [BehaviourCategory("Timing", DisplayName = "State Elapsed Time", Description = "Compares how long the machine has been in the current state.")]
    public class StateElapsedTimeCondition : TransitionCondition
    {
        public enum TimeComparison
        {
            GreaterOrEqual = 0,
            LessThan = 1
        }

        [Min(0f)]
        public float seconds = 1f;
        public TimeComparison comparison = TimeComparison.GreaterOrEqual;

        public override bool Evaluate(BehaviourContext ctx)
        {
            if (ctx == null)
                return false;

            return comparison == TimeComparison.GreaterOrEqual
                ? ctx.StateElapsedTime >= seconds
                : ctx.StateElapsedTime < seconds;
        }

        public override string GetSummary()
        {
            string op = comparison == TimeComparison.GreaterOrEqual ? ">=" : "<";
            return $"StateTime {op} {seconds:0.##}s";
        }
    }
}
