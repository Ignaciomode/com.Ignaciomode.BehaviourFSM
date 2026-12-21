using System;

namespace BehaviourFSM
{
    /// <summary>
    /// Categorizes a <see cref="StateAction"/> or <see cref="TransitionCondition"/>
    /// in the visual type picker and MCP discovery metadata.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
    public sealed class BehaviourCategoryAttribute : Attribute
    {
        public string Category { get; }
        public string DisplayName { get; set; }
        public string Description { get; set; }

        public BehaviourCategoryAttribute(string category)
        {
            Category = string.IsNullOrEmpty(category) ? "General" : category;
        }
    }
}
