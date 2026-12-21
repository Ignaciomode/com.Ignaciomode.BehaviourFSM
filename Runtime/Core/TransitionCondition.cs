using System;

namespace BehaviourFSM
{
    /// <summary>
    /// Base class for conditions evaluated on a <see cref="TransitionData"/>.
    /// Embedded directly via <c>[SerializeReference]</c>.
    /// </summary>
    [Serializable]
    public abstract class TransitionCondition
    {
        public abstract bool Evaluate(BehaviourContext ctx);

        /// <summary>
        /// If this condition checks a Blackboard Trigger parameter, return its name
        /// so the runtime consumes the trigger only when the whole transition fires.
        /// </summary>
        public virtual string GetConsumedTriggerName() => null;

        public virtual TransitionCondition CreateRuntimeCopy()
        {
            return (TransitionCondition)MemberwiseClone();
        }

        public virtual string GetSummary()
        {
            return GetType().Name;
        }
    }
}
