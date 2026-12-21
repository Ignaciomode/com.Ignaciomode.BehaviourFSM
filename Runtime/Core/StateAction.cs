using System;

namespace BehaviourFSM
{
    /// <summary>
    /// Base class for modular behaviours executed inside a <see cref="BehaviourStateData"/>.
    /// Embedded directly via <c>[SerializeReference]</c>. Each NPC receives an isolated runtime
    /// copy via <see cref="CreateRuntimeCopy"/>.
    /// </summary>
    [Serializable]
    public abstract class StateAction
    {
        public bool IsComplete { get; protected set; }

        protected void MarkComplete()
        {
            IsComplete = true;
        }

        internal void ResetCompletion()
        {
            IsComplete = false;
        }

        public virtual void OnEnter(BehaviourContext ctx) { }
        public virtual void OnUpdate(BehaviourContext ctx, float deltaTime) { }
        public virtual void OnFixedUpdate(BehaviourContext ctx, float fixedDeltaTime) { }
        public virtual void OnExit(BehaviourContext ctx) { }

        public virtual StateAction CreateRuntimeCopy()
        {
            return (StateAction)MemberwiseClone();
        }

        public virtual string GetSummary()
        {
            return GetType().Name;
        }
    }
}
