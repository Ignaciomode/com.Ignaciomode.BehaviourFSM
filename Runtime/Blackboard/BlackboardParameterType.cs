namespace BehaviourFSM
{
    /// <summary>
    /// Supported Blackboard parameter types (modeled after Animator parameters plus AI types).
    /// </summary>
    public enum BlackboardParameterType
    {
        Bool = 0,
        Int = 1,
        Float = 2,
        Trigger = 3,
        String = 4,
        Vector3 = 5,
        Object = 6
    }

    /// <summary>
    /// When a Trigger parameter goes back to false on its own.
    /// </summary>
    public enum TriggerResetMode
    {
        /// <summary>
        /// Animator behaviour: the trigger stays set until a transition that checks it fires.
        /// </summary>
        WhenConsumed = 0,

        /// <summary>
        /// The trigger is cleared at the end of the first Tick that evaluates it, whether or not a
        /// transition used it. A trigger set while the active state has no transition for it can
        /// no longer fire later from another state.
        /// </summary>
        EndOfTick = 1
    }
}
