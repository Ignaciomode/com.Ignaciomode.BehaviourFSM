using System;
using UnityEngine;

namespace BehaviourFSM
{
    /// <summary>
    /// Waits for <see cref="duration"/> seconds, then calls <see cref="StateAction.MarkComplete"/>.
    /// Pairs with transitions that have <c>waitForStateCompletion</c> enabled.
    /// </summary>
    [Serializable]
    [BehaviourCategory("Common", DisplayName = "Wait", Description = "Waits for a duration in seconds and marks the action complete.")]
    public class WaitAction : StateAction
    {
        [Min(0f)]
        public float duration = 1f;

        [NonSerialized]
        private float _elapsed;

        public float Elapsed => _elapsed;
        public float Progress => duration <= 0f ? (IsComplete ? 1f : 0f) : Mathf.Clamp01(_elapsed / duration);

        public override void OnEnter(BehaviourContext ctx)
        {
            _elapsed = 0f;
            if (duration <= 0f)
                MarkComplete();
        }

        public override void OnUpdate(BehaviourContext ctx, float deltaTime)
        {
            if (IsComplete)
                return;

            _elapsed += deltaTime;
            if (_elapsed >= duration)
                MarkComplete();
        }

        public override string GetSummary() => $"Wait {duration:0.##}s";
    }
}
