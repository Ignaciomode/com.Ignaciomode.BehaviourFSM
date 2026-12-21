using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BehaviourFSM.Editor
{
    /// <summary>
    /// Left-hand Parameters / Blackboard sidebar modeled after Unity's Animator Parameters panel.
    /// Edits graph defaults in Edit Mode and live runtime values when bound to a running NPC.
    /// </summary>
    public sealed class BehaviourBlackboardView : VisualElement
    {
        private BehaviourGraph _graph;
        private BehaviourRuntimeInstance _runtime;
        private readonly ScrollView _list;
        private readonly Label _modeBadge;

        public event Action OnParametersChanged;

        public BehaviourBlackboardView()
        {
            style.flexDirection = FlexDirection.Column;
            style.flexGrow = 1;
            style.backgroundColor = new Color(0.19f, 0.19f, 0.2f);
            style.borderRightWidth = 1;
            style.borderRightColor = new Color(0.11f, 0.11f, 0.12f);

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.paddingLeft = 8;
            header.style.paddingRight = 6;
            header.style.height = 28;
            header.style.backgroundColor = new Color(0.22f, 0.22f, 0.24f);
            header.style.borderBottomWidth = 1;
            header.style.borderBottomColor = new Color(0.11f, 0.11f, 0.12f);

            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.alignItems = Align.Center;

            var title = new Label("Parameters");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.fontSize = 12;
            titleRow.Add(title);

            _modeBadge = new Label("Defaults");
            _modeBadge.style.fontSize = 10;
            _modeBadge.style.marginLeft = 6;
            _modeBadge.style.paddingLeft = 4;
            _modeBadge.style.paddingRight = 4;
            _modeBadge.style.borderTopLeftRadius = 3;
            _modeBadge.style.borderTopRightRadius = 3;
            _modeBadge.style.borderBottomLeftRadius = 3;
            _modeBadge.style.borderBottomRightRadius = 3;
            _modeBadge.style.backgroundColor = new Color(0.28f, 0.28f, 0.31f);
            _modeBadge.style.color = new Color(0.75f, 0.75f, 0.78f);
            titleRow.Add(_modeBadge);

            header.Add(titleRow);

            var addBtn = new Button(ShowAddParameterMenu) { text = "+" };
            addBtn.style.width = 24;
            addBtn.style.height = 20;
            addBtn.tooltip = "Add Blackboard Parameter";
            header.Add(addBtn);

            Add(header);

            _list = new ScrollView(ScrollViewMode.Vertical);
            _list.style.flexGrow = 1;
            _list.style.paddingTop = 4;
            _list.style.paddingBottom = 4;
            Add(_list);
        }

        public void Bind(BehaviourGraph graph, BehaviourRuntimeInstance runtime)
        {
            _graph = graph;
            _runtime = runtime;
            Rebuild();
        }

        public void Rebuild()
        {
            _list.Clear();
            bool isLive = _runtime != null && _runtime.IsRunning;
            _modeBadge.text = isLive ? "LIVE" : "Defaults";
            _modeBadge.style.backgroundColor = isLive
                ? new Color(0.12f, 0.45f, 0.52f)
                : new Color(0.28f, 0.28f, 0.31f);
            _modeBadge.style.color = isLive ? Color.white : new Color(0.75f, 0.75f, 0.78f);

            if (_graph == null)
            {
                var empty = new Label("No graph selected");
                empty.style.color = new Color(0.55f, 0.55f, 0.58f);
                empty.style.marginLeft = 8;
                empty.style.marginTop = 8;
                _list.Add(empty);
                return;
            }

            if (_graph.parameters.Count == 0)
            {
                var empty = new Label("List is Empty. Click + to add.");
                empty.style.color = new Color(0.55f, 0.55f, 0.58f);
                empty.style.marginLeft = 8;
                empty.style.marginTop = 8;
                empty.style.fontSize = 11;
                _list.Add(empty);
                return;
            }

            foreach (var param in _graph.parameters)
            {
                if (param == null) continue;
                _list.Add(CreateParameterRow(param, isLive));
            }
        }

        private VisualElement CreateParameterRow(BlackboardParameterDefinition param, bool isLive)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Column;
            row.style.paddingLeft = 6;
            row.style.paddingRight = 6;
            row.style.paddingTop = 4;
            row.style.paddingBottom = 4;
            row.style.marginLeft = 4;
            row.style.marginRight = 4;
            row.style.marginBottom = 3;
            row.style.backgroundColor = new Color(0.23f, 0.23f, 0.25f);
            row.style.borderTopLeftRadius = 4;
            row.style.borderTopRightRadius = 4;
            row.style.borderBottomLeftRadius = 4;
            row.style.borderBottomRightRadius = 4;

            var topLine = new VisualElement();
            topLine.style.flexDirection = FlexDirection.Row;
            topLine.style.alignItems = Align.Center;

            var typeTag = new Label(GetShortTypeLabel(param.type));
            typeTag.style.fontSize = 9;
            typeTag.style.unityFontStyleAndWeight = FontStyle.Bold;
            typeTag.style.width = 28;
            typeTag.style.unityTextAlign = TextAnchor.MiddleCenter;
            typeTag.style.color = GetTypeColor(param.type);
            typeTag.style.backgroundColor = new Color(0.15f, 0.15f, 0.16f);
            typeTag.style.borderTopLeftRadius = 3;
            typeTag.style.borderTopRightRadius = 3;
            typeTag.style.borderBottomLeftRadius = 3;
            typeTag.style.borderBottomRightRadius = 3;
            typeTag.style.marginRight = 4;
            topLine.Add(typeTag);

            var nameField = new TextField { value = param.name, isDelayed = true };
            nameField.style.flexGrow = 1;
            nameField.SetEnabled(!isLive);
            nameField.RegisterValueChangedCallback(evt =>
            {
                if (_graph == null) return;
                if (BehaviourGraphOperations.RenameParameter(_graph, param.name, evt.newValue))
                    OnParametersChanged?.Invoke();
                else
                    nameField.SetValueWithoutNotify(param.name);
            });
            topLine.Add(nameField);

            if (!isLive)
            {
                var deleteBtn = new Button(() =>
                {
                    if (BehaviourGraphOperations.RemoveParameter(_graph, param.name))
                        OnParametersChanged?.Invoke();
                }) { text = "×" };
                deleteBtn.style.width = 18;
                deleteBtn.style.height = 18;
                deleteBtn.style.marginLeft = 3;
                topLine.Add(deleteBtn);
            }

            row.Add(topLine);

            var valueLine = new VisualElement();
            valueLine.style.marginTop = 3;
            valueLine.style.paddingLeft = 32;
            valueLine.Add(CreateValueControl(param, isLive));
            row.Add(valueLine);

            return row;
        }

        private VisualElement CreateValueControl(BlackboardParameterDefinition param, bool isLive)
        {
            var bb = isLive ? _runtime.Blackboard : null;

            switch (param.type)
            {
                case BlackboardParameterType.Bool:
                {
                    var toggle = new Toggle { value = isLive ? bb.GetBool(param.name) : param.defaultBool };
                    toggle.RegisterValueChangedCallback(evt =>
                    {
                        if (isLive) bb.SetBool(param.name, evt.newValue);
                        else BehaviourGraphOperations.SetParameterDefault(_graph, param.name, evt.newValue);
                    });
                    return toggle;
                }
                case BlackboardParameterType.Trigger:
                {
                    if (!isLive)
                    {
                        var resetField = new EnumField("Reset", param.triggerResetMode)
                        {
                            tooltip = "WhenConsumed: stays set until a transition that checks it fires (Animator behaviour).\n"
                                + "EndOfTick: cleared at the end of the Tick that first evaluates it, used or not."
                        };
                        resetField.labelElement.style.minWidth = 40;
                        resetField.RegisterValueChangedCallback(evt =>
                        {
                            if (evt.newValue is TriggerResetMode mode)
                                BehaviourGraphOperations.SetParameterDefault(_graph, param.name, mode);
                        });
                        return resetField;
                    }
                    var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                    bool active = bb.GetTrigger(param.name);
                    var fireBtn = new Button(() =>
                    {
                        bb.SetTrigger(param.name);
                        Rebuild();
                    }) { text = active ? "● Fired" : "○ Fire Trigger" };
                    fireBtn.style.height = 18;
                    fireBtn.style.fontSize = 10;
                    if (active)
                        fireBtn.style.backgroundColor = new Color(0.18f, 0.52f, 0.32f);
                    row.Add(fireBtn);
                    return row;
                }
                case BlackboardParameterType.Int:
                {
                    var field = new IntegerField { value = isLive ? bb.GetInt(param.name) : param.defaultInt };
                    field.RegisterValueChangedCallback(evt =>
                    {
                        if (isLive) bb.SetInt(param.name, evt.newValue);
                        else BehaviourGraphOperations.SetParameterDefault(_graph, param.name, evt.newValue);
                    });
                    return field;
                }
                case BlackboardParameterType.Float:
                {
                    var field = new FloatField { value = isLive ? bb.GetFloat(param.name) : param.defaultFloat };
                    field.RegisterValueChangedCallback(evt =>
                    {
                        if (isLive) bb.SetFloat(param.name, evt.newValue);
                        else BehaviourGraphOperations.SetParameterDefault(_graph, param.name, evt.newValue);
                    });
                    return field;
                }
                case BlackboardParameterType.String:
                {
                    var field = new TextField { value = isLive ? bb.GetString(param.name) : param.defaultString };
                    field.RegisterValueChangedCallback(evt =>
                    {
                        if (isLive) bb.SetString(param.name, evt.newValue);
                        else BehaviourGraphOperations.SetParameterDefault(_graph, param.name, evt.newValue);
                    });
                    return field;
                }
                case BlackboardParameterType.Vector3:
                {
                    var field = new Vector3Field { value = isLive ? bb.GetVector3(param.name) : param.defaultVector3 };
                    field.RegisterValueChangedCallback(evt =>
                    {
                        if (isLive) bb.SetVector3(param.name, evt.newValue);
                        else BehaviourGraphOperations.SetParameterDefault(_graph, param.name, evt.newValue);
                    });
                    return field;
                }
                case BlackboardParameterType.Object:
                {
                    var field = new ObjectField
                    {
                        objectType = typeof(UnityEngine.Object),
                        allowSceneObjects = isLive,
                        value = isLive ? bb.GetObject(param.name) : param.defaultObject
                    };
                    field.RegisterValueChangedCallback(evt =>
                    {
                        if (isLive) bb.SetObject(param.name, evt.newValue);
                        else BehaviourGraphOperations.SetParameterDefault(_graph, param.name, evt.newValue);
                    });
                    return field;
                }
                default:
                    return new VisualElement();
            }
        }

        private void ShowAddParameterMenu()
        {
            if (_graph == null) return;
            var menu = new GenericMenu();
            foreach (BlackboardParameterType paramType in Enum.GetValues(typeof(BlackboardParameterType)))
            {
                var captured = paramType;
                menu.AddItem(new GUIContent(captured.ToString()), false, () =>
                {
                    BehaviourGraphOperations.AddParameter(_graph, $"New{captured}", captured);
                    OnParametersChanged?.Invoke();
                });
            }
            menu.ShowAsContext();
        }

        private static string GetShortTypeLabel(BlackboardParameterType type) => type switch
        {
            BlackboardParameterType.Bool => "BOOL",
            BlackboardParameterType.Int => "INT",
            BlackboardParameterType.Float => "FLT",
            BlackboardParameterType.Trigger => "TRG",
            BlackboardParameterType.String => "STR",
            BlackboardParameterType.Vector3 => "VEC3",
            BlackboardParameterType.Object => "OBJ",
            _ => "PAR"
        };

        private static Color GetTypeColor(BlackboardParameterType type) => type switch
        {
            BlackboardParameterType.Bool => new Color(0.45f, 0.85f, 0.55f),
            BlackboardParameterType.Int => new Color(0.45f, 0.72f, 0.98f),
            BlackboardParameterType.Float => new Color(0.95f, 0.78f, 0.35f),
            BlackboardParameterType.Trigger => new Color(0.96f, 0.48f, 0.45f),
            BlackboardParameterType.String => new Color(0.84f, 0.62f, 0.95f),
            BlackboardParameterType.Vector3 => new Color(0.45f, 0.9f, 0.88f),
            BlackboardParameterType.Object => new Color(0.95f, 0.65f, 0.38f),
            _ => Color.white
        };
    }
}
