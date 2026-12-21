using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace BehaviourFSM.Editor
{
    public sealed class BehaviourFieldSchema
    {
        public string Name;
        public string FieldType;
        public object DefaultValue;
        public string[] EnumOptions;
    }

    public sealed class BehaviourTypeMetadata
    {
        public Type Type;
        public string FullName;
        public string ShortName;
        public string DisplayName;
        public string Category;
        public string Description;
        public bool IsAction;
        public List<BehaviourFieldSchema> Fields = new();
    }

    /// <summary>
    /// Discovers all <see cref="StateAction"/> and <see cref="TransitionCondition"/>
    /// implementations via <see cref="TypeCache"/> and extracts their serialized field schemas.
    /// </summary>
    public static class BehaviourTypeRegistry
    {
        private static List<BehaviourTypeMetadata> _cachedActions;
        private static List<BehaviourTypeMetadata> _cachedConditions;

        public static IReadOnlyList<BehaviourTypeMetadata> GetActionTypes(bool forceRefresh = false)
        {
            if (forceRefresh || _cachedActions == null)
                _cachedActions = BuildMetadataList<StateAction>(isAction: true);
            return _cachedActions;
        }

        public static IReadOnlyList<BehaviourTypeMetadata> GetConditionTypes(bool forceRefresh = false)
        {
            if (forceRefresh || _cachedConditions == null)
                _cachedConditions = BuildMetadataList<TransitionCondition>(isAction: false);
            return _cachedConditions;
        }

        public static Type ResolveActionType(string typeName)
        {
            return ResolveType(typeName, GetActionTypes());
        }

        public static Type ResolveConditionType(string typeName)
        {
            return ResolveType(typeName, GetConditionTypes());
        }

        public static BehaviourTypeMetadata GetMetadata(Type type)
        {
            if (type == null) return null;
            if (typeof(StateAction).IsAssignableFrom(type))
                return GetActionTypes().FirstOrDefault(m => m.Type == type);
            if (typeof(TransitionCondition).IsAssignableFrom(type))
                return GetConditionTypes().FirstOrDefault(m => m.Type == type);
            return null;
        }

        public static List<FieldInfo> GetSerializableFields(Type type)
        {
            var result = new List<FieldInfo>();
            if (type == null) return result;

            var hierarchy = new Stack<Type>();
            var cur = type;
            while (cur != null && cur != typeof(object) && cur != typeof(StateAction) && cur != typeof(TransitionCondition))
            {
                hierarchy.Push(cur);
                cur = cur.BaseType;
            }

            while (hierarchy.Count > 0)
            {
                var layer = hierarchy.Pop();
                var fields = layer.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                foreach (var field in fields)
                {
                    if (field.IsInitOnly || field.IsLiteral)
                        continue;
                    if (field.GetCustomAttribute<NonSerializedAttribute>() != null)
                        continue;
                    if (!field.IsPublic && field.GetCustomAttribute<SerializeField>() == null)
                        continue;
                    result.Add(field);
                }
            }

            return result;
        }

        private static Type ResolveType(string typeName, IReadOnlyList<BehaviourTypeMetadata> list)
        {
            if (string.IsNullOrWhiteSpace(typeName))
                return null;

            string trimmed = typeName.Trim();

            var direct = Type.GetType(trimmed, throwOnError: false);
            if (direct != null && list.Any(m => m.Type == direct))
                return direct;

            foreach (var m in list)
            {
                if (string.Equals(m.FullName, trimmed, StringComparison.OrdinalIgnoreCase))
                    return m.Type;
            }

            foreach (var m in list)
            {
                if (string.Equals(m.ShortName, trimmed, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.DisplayName, trimmed, StringComparison.OrdinalIgnoreCase))
                    return m.Type;
            }

            return null;
        }

        private static List<BehaviourTypeMetadata> BuildMetadataList<TBase>(bool isAction)
        {
            var list = new List<BehaviourTypeMetadata>();
            var types = TypeCache.GetTypesDerivedFrom<TBase>();

            foreach (var type in types)
            {
                if (type.IsAbstract || type.IsGenericTypeDefinition || type.IsInterface)
                    continue;
                if (type.GetConstructor(Type.EmptyTypes) == null)
                    continue;

                var catAttr = type.GetCustomAttribute<BehaviourCategoryAttribute>();
                string category = catAttr?.Category ?? "General";
                string displayName = !string.IsNullOrEmpty(catAttr?.DisplayName)
                    ? catAttr.DisplayName
                    : ObjectNames.NicifyVariableName(type.Name);

                object sampleInstance = null;
                try { sampleInstance = Activator.CreateInstance(type); }
                catch { /* ignored */ }

                var meta = new BehaviourTypeMetadata
                {
                    Type = type,
                    FullName = type.FullName,
                    ShortName = type.Name,
                    DisplayName = displayName,
                    Category = category,
                    Description = catAttr?.Description ?? string.Empty,
                    IsAction = isAction
                };

                foreach (var field in GetSerializableFields(type))
                {
                    object defaultVal = null;
                    if (sampleInstance != null)
                    {
                        try { defaultVal = field.GetValue(sampleInstance); }
                        catch { /* ignored */ }
                    }

                    var schema = new BehaviourFieldSchema
                    {
                        Name = field.Name,
                        FieldType = field.FieldType.Name,
                        DefaultValue = defaultVal,
                        EnumOptions = field.FieldType.IsEnum ? Enum.GetNames(field.FieldType) : null
                    };
                    meta.Fields.Add(schema);
                }

                list.Add(meta);
            }

            list.Sort((a, b) =>
            {
                int cmp = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });

            return list;
        }
    }
}
