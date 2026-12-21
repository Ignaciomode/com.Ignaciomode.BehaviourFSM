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
}
