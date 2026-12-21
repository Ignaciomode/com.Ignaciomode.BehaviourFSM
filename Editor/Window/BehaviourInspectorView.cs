using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BehaviourFSM.Editor
{
    public enum GraphSelectionKind
    {
        None = 0,
        State = 1,
        SubStateMachine = 2,
        TransitionGroup = 3,
        Entry = 4,
        AnyState = 5
    }

    public sealed class GraphSelection
    {
        public GraphSelectionKind Kind = GraphSelectionKind.None;
        public string MachineId;
        public string NodeId;
        public TransitionSourceKind SourceKind;
        public string SourceId;
        public TransitionTargetKind TargetKind;
        public string TargetId;
        public string SelectedTransitionId;
    }

    /// <summary>
    /// Right-hand embedded Inspector pane so editing States, Actions, Sub-Machines,
    /// and Transitions stays anchored even when clicking an NPC in Play Mode.
    /// </summary>
    public sealed class BehaviourInspectorView : VisualElement
    {
        private BehaviourGraph _graph;
        private SerializedObject _serializedGraph;
        private GraphSelection _selection = new();
        private readonly ScrollView _scroll;
        private readonly Label _headerLabel;
        private bool _suppressPropertyCallbacks;

        public event Action OnPropertyValueEdited;
        public event Action<string> OnOpenSubMachineRequested;
        public event Action<string> OnSelectTransitionRequested;

        public BehaviourInspectorView()
        {
            style.flexDirection = FlexDirection.Column;
            style.flexGrow = 1;
            style.backgroundColor = new Color(0.19f, 0.19f, 0.2f);
            style.borderLeftWidth = 1;
            style.borderLeftColor = new Color(0.11f, 0.11f, 0.12f);

            var header = new VisualElement();
            header.style.height = 28;
            header.style.justifyContent = Justify.Center;
            header.style.paddingLeft = 10;
            header.style.backgroundColor = new Color(0.22f, 0.22f, 0.24f);
            header.style.borderBottomWidth = 1;
            header.style.borderBottomColor = new Color(0.11f, 0.11f, 0.12f);

            _headerLabel = new Label("Inspector");
            _headerLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _headerLabel.style.fontSize = 12;
            header.Add(_headerLabel);
            Add(header);

            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.style.flexGrow = 1;
            _scroll.style.paddingLeft = 8;
            _scroll.style.paddingRight = 8;
            _scroll.style.paddingTop = 8;
            _scroll.style.paddingBottom = 8;
            Add(_scroll);
        }

        public void Bind(BehaviourGraph graph, GraphSelection selection)
        {
            if (_graph != graph)
            {
                _serializedGraph?.Dispose();
                _serializedGraph = graph != null ? new SerializedObject(graph) : null;
            }
            _graph = graph;
            _selection = selection ?? new GraphSelection();
            Rebuild();
        }

        public void Cleanup()
        {
            _scroll.Unbind();
            _serializedGraph?.Dispose();
            _serializedGraph = null;
        }

        public void Rebuild()
        {
            _suppressPropertyCallbacks = true;
            _scroll.Unbind();
            _scroll.Clear();

            if (_graph == null)
            {
                _headerLabel.text = "Inspector";
                _scroll.Add(MutedLabel("Open or create a BehaviourGraph asset."));
                _suppressPropertyCallbacks = false;
                return;
            }

            _serializedGraph ??= new SerializedObject(_graph);
            _serializedGraph.Update();

            switch (_selection.Kind)
            {
                case GraphSelectionKind.State:
                    BuildStateInspector();
                    break;
                case GraphSelectionKind.SubStateMachine:
                    BuildSubMachineInspector();
                    break;
                case GraphSelectionKind.TransitionGroup:
                    BuildTransitionInspector();
                    break;
                case GraphSelectionKind.Entry:
                    BuildSpecialNodeTransitionsInspector("Entry Transitions", TransitionSourceKind.Entry);
                    break;
                case GraphSelectionKind.AnyState:
                    BuildSpecialNodeTransitionsInspector("Any State Transitions", TransitionSourceKind.AnyState);
                    break;
                default:
                    _headerLabel.text = "Inspector";
                    _scroll.Add(MutedLabel("Select a State, Sub-State Machine, or Transition arrow."));
                    break;
            }

            schedule.Execute(() => _suppressPropertyCallbacks = false);
        }

        private void BuildStateInspector()
        {
            var machine = _graph.FindMachine(_selection.MachineId);
            var state = machine?.FindStateById(_selection.NodeId);
            if (machine == null || state == null)
            {
                _headerLabel.text = "Inspector";
                return;
            }

            _headerLabel.text = $"State: {state.name}";

            var nameField = new TextField("Name") { value = state.name, isDelayed = true };
            nameField.RegisterValueChangedCallback(evt =>
            {
                if (!BehaviourGraphOperations.RenameState(_graph, machine.id, state.id, evt.newValue))
                    nameField.SetValueWithoutNotify(state.name);
            });
            _scroll.Add(nameField);

            bool isDefault = machine.defaultStateId == state.id;
            var defaultRow = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginTop = 4, marginBottom = 8 } };
            var defaultBtn = new Button(() =>
            {
                BehaviourGraphOperations.SetDefaultState(_graph, machine.id, state.id);
            })
            {
                text = isDefault ? "✓ Default State" : "Set as Default State"
            };
            defaultBtn.SetEnabled(!isDefault);
            defaultRow.Add(defaultBtn);
            _scroll.Add(defaultRow);

            // Actions section
            _scroll.Add(SectionTitle("State Actions"));

            var stateProp = FindStateSerializedProperty(machine.id, state.id);
            var actionsProp = stateProp?.FindPropertyRelative("actions");

            for (int i = 0; i < state.actions.Count; i++)
            {
                int index = i;
                var action = state.actions[i];
                var card = CreateCard();

                var cardHeader = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, justifyContent = Justify.SpaceBetween } };
                string titleText = action != null
                    ? (BehaviourTypeRegistry.GetMetadata(action.GetType())?.DisplayName ?? action.GetType().Name)
                    : "(Missing Action Type)";
                var titleLabel = new Label($"{index + 1}. {titleText}") { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 11 } };
                cardHeader.Add(titleLabel);

                var btnGroup = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                var upBtn = SmallIconBtn("▲", () =>
                {
                    BehaviourGraphOperations.MoveAction(_graph, machine.id, state.id, index, index - 1);
                });
                upBtn.SetEnabled(index > 0);
                var downBtn = SmallIconBtn("▼", () =>
                {
                    BehaviourGraphOperations.MoveAction(_graph, machine.id, state.id, index, index + 1);
                });
                downBtn.SetEnabled(index < state.actions.Count - 1);
                var delBtn = SmallIconBtn("×", () =>
                {
                    BehaviourGraphOperations.RemoveAction(_graph, machine.id, state.id, index);
                });
                btnGroup.Add(upBtn);
                btnGroup.Add(downBtn);
                btnGroup.Add(delBtn);
                cardHeader.Add(btnGroup);
                card.Add(cardHeader);

                if (actionsProp != null && index < actionsProp.arraySize)
                {
                    var elemProp = actionsProp.GetArrayElementAtIndex(index);
                    var fieldsContainer = new VisualElement { style = { marginTop = 4 } };
                    RenderSerializedReferenceFields(elemProp, fieldsContainer);
                    card.Add(fieldsContainer);
                }

                _scroll.Add(card);
            }

            var addActionBtn = new Button();
            addActionBtn.text = "+ Add Action";
            addActionBtn.style.marginTop = 4;
            addActionBtn.style.marginBottom = 10;
            addActionBtn.clicked += () =>
            {
                var popup = new BehaviourTypeSearchPopup(
                    "Add State Action",
                    BehaviourTypeRegistry.GetActionTypes(),
                    selectedType =>
                    {
                        BehaviourGraphOperations.AddAction(_graph, machine.id, state.id, selectedType);
                    });
                UnityEditor.PopupWindow.Show(addActionBtn.worldBound, popup);
            };
            _scroll.Add(addActionBtn);

            // Outgoing Transitions priority list
            _scroll.Add(SectionTitle("Outgoing Transitions (Priority Order)"));
            BuildTransitionListSection(machine, state.transitions, allowReorder: true);
        }

        private void BuildSubMachineInspector()
        {
            var parent = _graph.FindMachine(_selection.MachineId);
            var subRef = parent?.FindSubMachineRefByTargetId(_selection.NodeId);
            var child = _graph.FindMachine(_selection.NodeId);
            if (parent == null || subRef == null || child == null)
            {
                _headerLabel.text = "Inspector";
                return;
            }

            _headerLabel.text = $"Sub-State Machine: {child.name}";

            var nameField = new TextField("Name") { value = child.name, isDelayed = true };
            nameField.RegisterValueChangedCallback(evt =>
            {
                if (!BehaviourGraphOperations.RenameSubStateMachine(_graph, child.id, evt.newValue))
                    nameField.SetValueWithoutNotify(child.name);
            });
            _scroll.Add(nameField);

            var openBtn = new Button(() => OnOpenSubMachineRequested?.Invoke(child.id))
            {
                text = "Open Sub-State Machine"
            };
            openBtn.style.marginTop = 6;
            _scroll.Add(openBtn);

            bool isDefault = parent.defaultStateId == child.id;
            var defaultBtn = new Button(() =>
            {
                BehaviourGraphOperations.SetDefaultState(_graph, parent.id, child.id);
            })
            {
                text = isDefault ? "✓ Default Entry Target" : "Set as Default Target"
            };
            defaultBtn.SetEnabled(!isDefault);
            defaultBtn.style.marginTop = 4;
            defaultBtn.style.marginBottom = 10;
            _scroll.Add(defaultBtn);

            _scroll.Add(SectionTitle("Exit Transitions (When Child Hits Exit)"));
            BuildTransitionListSection(parent, subRef.exitTransitions, allowReorder: true);
        }

        private void BuildSpecialNodeTransitionsInspector(string title, TransitionSourceKind kind)
        {
            var machine = _graph.FindMachine(_selection.MachineId);
            if (machine == null) return;

            _headerLabel.text = title;
            var list = kind == TransitionSourceKind.Entry ? machine.entryTransitions : machine.anyStateTransitions;
            _scroll.Add(SectionTitle($"{title} (Priority Order)"));
            BuildTransitionListSection(machine, list, allowReorder: true);
        }

        private void BuildTransitionInspector()
        {
            var machine = _graph.FindMachine(_selection.MachineId);
            if (machine == null) return;

            var transitions = FindTransitionsForGroup(machine, _selection);
            if (transitions.Count == 0)
            {
                _headerLabel.text = "Transition";
                _scroll.Add(MutedLabel("Transition no longer exists."));
                return;
            }

            var selected = transitions.Find(t => t.id == _selection.SelectedTransitionId) ?? transitions[0];
            _selection.SelectedTransitionId = selected.id;

            string srcLabel = GetSourceDisplayName(machine, _selection.SourceKind, _selection.SourceId);
            string dstLabel = GetTargetDisplayName(machine, _selection.TargetKind, _selection.TargetId);
            _headerLabel.text = $"{srcLabel} → {dstLabel}";

            if (transitions.Count > 1)
            {
                _scroll.Add(SectionTitle($"Transitions ({transitions.Count})"));
                for (int i = 0; i < transitions.Count; i++)
                {
                    var t = transitions[i];
                    bool active = t.id == selected.id;
                    var rowBtn = new Button(() =>
                    {
                        _selection.SelectedTransitionId = t.id;
                        Rebuild();
                    })
                    {
                        text = $"{i + 1}. {GetTransitionSummary(t)}"
                    };
                    rowBtn.style.unityTextAlign = TextAnchor.MiddleLeft;
                    rowBtn.style.marginBottom = 2;
                    if (active)
                        rowBtn.style.backgroundColor = new Color(0.22f, 0.42f, 0.65f);
                    _scroll.Add(rowBtn);
                }
            }

            _scroll.Add(SectionTitle("Settings"));

            if (_selection.SourceKind == TransitionSourceKind.State)
            {
                var waitToggle = new Toggle("Wait For State Completion") { value = selected.waitForStateCompletion };
                waitToggle.RegisterValueChangedCallback(evt =>
                {
                    BehaviourGraphOperations.UpdateTransitionSettings(_graph, selected.id, waitForStateCompletion: evt.newValue);
                });
                _scroll.Add(waitToggle);

                var minTimeField = new FloatField("Min State Time (s)") { value = selected.minStateTime };
                minTimeField.RegisterValueChangedCallback(evt =>
                {
                    BehaviourGraphOperations.UpdateTransitionSettings(_graph, selected.id, minStateTime: evt.newValue);
                });
                _scroll.Add(minTimeField);
            }

            if (_selection.SourceKind == TransitionSourceKind.AnyState)
            {
                var selfToggle = new Toggle("Can Transition To Self") { value = selected.canTransitionToSelf };
                selfToggle.RegisterValueChangedCallback(evt =>
                {
                    BehaviourGraphOperations.UpdateTransitionSettings(_graph, selected.id, canTransitionToSelf: evt.newValue);
                });
                _scroll.Add(selfToggle);
            }

            var deleteTransBtn = new Button(() =>
            {
                _selection.Kind = GraphSelectionKind.None;
                BehaviourGraphOperations.RemoveTransition(_graph, selected.id);
            })
            {
                text = "Delete Transition"
            };
            deleteTransBtn.style.marginTop = 6;
            deleteTransBtn.style.marginBottom = 10;
            deleteTransBtn.style.backgroundColor = new Color(0.5f, 0.22f, 0.22f);
            _scroll.Add(deleteTransBtn);

            // Conditions
            _scroll.Add(SectionTitle("Conditions (All Must Pass)"));
            var transitionProp = FindTransitionSerializedProperty(machine, _selection, selected.id);
            var condsProp = transitionProp?.FindPropertyRelative("conditions");

            if (selected.conditions.Count == 0)
                _scroll.Add(MutedLabel("No conditions (fires immediately when timing/completion allows)."));

            for (int i = 0; i < selected.conditions.Count; i++)
            {
                int condIndex = i;
                var cond = selected.conditions[i];
                var card = CreateCard();

                var condHeader = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, justifyContent = Justify.SpaceBetween } };
                string condName = cond != null
                    ? (BehaviourTypeRegistry.GetMetadata(cond.GetType())?.DisplayName ?? cond.GetType().Name)
                    : "(Missing Condition)";
                condHeader.Add(new Label($"{condIndex + 1}. {condName}") { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 11 } });
                condHeader.Add(SmallIconBtn("×", () =>
                {
                    BehaviourGraphOperations.RemoveCondition(_graph, selected.id, condIndex);
                }));
                card.Add(condHeader);

                if (cond is ParameterCondition pc)
                {
                    card.Add(CreateParameterConditionEditor(pc, selected.id, condIndex));
                }
                else if (condsProp != null && condIndex < condsProp.arraySize)
                {
                    var elemProp = condsProp.GetArrayElementAtIndex(condIndex);
                    var container = new VisualElement { style = { marginTop = 4 } };
                    RenderSerializedReferenceFields(elemProp, container);
                    card.Add(container);
                }

                _scroll.Add(card);
            }

            var addParamCondBtn = new Button(() =>
            {
                var fields = new Dictionary<string, object>();
                if (_graph.parameters.Count > 0)
                {
                    var first = _graph.parameters[0];
                    fields["parameterName"] = first.name;
                    fields["parameterType"] = first.type;
                    fields["comparison"] = DefaultComparisonFor(first.type);
                }
                BehaviourGraphOperations.AddCondition(_graph, selected.id, typeof(ParameterCondition), fields);
            })
            {
                text = "+ Add Parameter Condition"
            };
            addParamCondBtn.style.marginTop = 4;
            _scroll.Add(addParamCondBtn);

            var addCustomCondBtn = new Button();
            addCustomCondBtn.text = "+ Add Custom Condition...";
            addCustomCondBtn.style.marginTop = 3;
            addCustomCondBtn.clicked += () =>
            {
                var popup = new BehaviourTypeSearchPopup(
                    "Add Transition Condition",
                    BehaviourTypeRegistry.GetConditionTypes(),
                    selectedType =>
                    {
                        BehaviourGraphOperations.AddCondition(_graph, selected.id, selectedType);
                    });
                UnityEditor.PopupWindow.Show(addCustomCondBtn.worldBound, popup);
            };
            _scroll.Add(addCustomCondBtn);
        }

        private VisualElement CreateParameterConditionEditor(ParameterCondition pc, string transitionId, int condIndex)
        {
            var root = new VisualElement { style = { marginTop = 4 } };

            if (_graph.parameters.Count == 0)
            {
                root.Add(MutedLabel("Add parameters in the left panel first."));
                return root;
            }

            var paramNames = new List<string>();
            foreach (var p in _graph.parameters)
                if (p != null) paramNames.Add(p.name);

            int currentIdx = paramNames.IndexOf(pc.parameterName);
            if (currentIdx < 0) currentIdx = 0;

            var paramDropdown = new PopupField<string>("Parameter", paramNames, currentIdx);
            paramDropdown.RegisterValueChangedCallback(evt =>
            {
                var def = _graph.FindParameter(evt.newValue);
                if (def == null) return;
                BehaviourGraphOperations.UpdateConditionFields(_graph, transitionId, condIndex, new Dictionary<string, object>
                {
                    { "parameterName", def.name },
                    { "parameterType", def.type },
                    { "comparison", DefaultComparisonFor(def.type) }
                });
            });
            root.Add(paramDropdown);

            var activeDef = _graph.FindParameter(pc.parameterName);
            var pType = activeDef != null ? activeDef.type : pc.parameterType;

            if (pType == BlackboardParameterType.Trigger)
            {
                root.Add(MutedLabel("Fires when trigger is active (auto-consumed)."));
                return root;
            }

            var validOps = GetValidComparisons(pType);
            int opIdx = validOps.IndexOf(pc.comparison);
            if (opIdx < 0) opIdx = 0;

            var opDropdown = new PopupField<ParameterComparison>("Comparison", validOps, opIdx);
            opDropdown.RegisterValueChangedCallback(evt =>
            {
                BehaviourGraphOperations.UpdateConditionFields(_graph, transitionId, condIndex, new Dictionary<string, object>
                {
                    { "comparison", evt.newValue }
                });
            });
            root.Add(opDropdown);

            switch (pType)
            {
                case BlackboardParameterType.Bool:
                {
                    if (pc.comparison == ParameterComparison.Equals || pc.comparison == ParameterComparison.NotEquals)
                    {
                        var field = new Toggle("Value") { value = pc.boolValue };
                        field.RegisterValueChangedCallback(evt =>
                        {
                            BehaviourGraphOperations.UpdateConditionFields(_graph, transitionId, condIndex, new Dictionary<string, object> { { "boolValue", evt.newValue } });
                        });
                        root.Add(field);
                    }
                    break;
                }
                case BlackboardParameterType.Int:
                {
                    var field = new IntegerField("Value") { value = pc.intValue };
                    field.RegisterValueChangedCallback(evt =>
                    {
                        BehaviourGraphOperations.UpdateConditionFields(_graph, transitionId, condIndex, new Dictionary<string, object> { { "intValue", evt.newValue } });
                    });
                    root.Add(field);
                    break;
                }
                case BlackboardParameterType.Float:
                {
                    var field = new FloatField("Value") { value = pc.floatValue };
                    field.RegisterValueChangedCallback(evt =>
                    {
                        BehaviourGraphOperations.UpdateConditionFields(_graph, transitionId, condIndex, new Dictionary<string, object> { { "floatValue", evt.newValue } });
                    });
                    root.Add(field);
                    break;
                }
                case BlackboardParameterType.String:
                {
                    if (pc.comparison != ParameterComparison.IsNullOrEmpty && pc.comparison != ParameterComparison.IsNotNullOrEmpty)
                    {
                        var field = new TextField("Value") { value = pc.stringValue };
                        field.RegisterValueChangedCallback(evt =>
                        {
                            BehaviourGraphOperations.UpdateConditionFields(_graph, transitionId, condIndex, new Dictionary<string, object> { { "stringValue", evt.newValue } });
                        });
                        root.Add(field);
                    }
                    break;
                }
                case BlackboardParameterType.Vector3:
                {
                    var field = new Vector3Field("Value") { value = pc.vector3Value };
                    field.RegisterValueChangedCallback(evt =>
                    {
                        BehaviourGraphOperations.UpdateConditionFields(_graph, transitionId, condIndex, new Dictionary<string, object> { { "vector3Value", evt.newValue } });
                    });
                    root.Add(field);
                    break;
                }
            }

            return root;
        }

        private void BuildTransitionListSection(StateMachineData machine, List<TransitionData> list, bool allowReorder)
        {
            if (list.Count == 0)
            {
                _scroll.Add(MutedLabel("No transitions."));
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                int index = i;
                var t = list[i];
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 3 } };

                string targetName = GetTargetDisplayName(machine, t.targetKind, t.targetId);
                var selectBtn = new Button(() => OnSelectTransitionRequested?.Invoke(t.id))
                {
                    text = $"{index + 1}. → {targetName} ({GetTransitionSummary(t)})"
                };
                selectBtn.style.flexGrow = 1;
                selectBtn.style.unityTextAlign = TextAnchor.MiddleLeft;
                row.Add(selectBtn);

                if (allowReorder)
                {
                    var upBtn = SmallIconBtn("▲", () =>
                    {
                        BehaviourGraphOperations.ReorderTransition(_graph, t.id, index - 1);
                    });
                    upBtn.SetEnabled(index > 0);
                    var downBtn = SmallIconBtn("▼", () =>
                    {
                        BehaviourGraphOperations.ReorderTransition(_graph, t.id, index + 1);
                    });
                    downBtn.SetEnabled(index < list.Count - 1);
                    row.Add(upBtn);
                    row.Add(downBtn);
                }

                var delBtn = SmallIconBtn("×", () =>
                {
                    BehaviourGraphOperations.RemoveTransition(_graph, t.id);
                });
                row.Add(delBtn);

                _scroll.Add(row);
            }
        }

        private void RenderSerializedReferenceFields(SerializedProperty referenceProp, VisualElement container)
        {
            if (referenceProp == null) return;
            var iterator = referenceProp.Copy();
            var end = iterator.GetEndProperty();
            bool enterChildren = true;
            int rootDepth = referenceProp.depth;

            while (iterator.NextVisible(enterChildren) && !SerializedProperty.EqualContents(iterator, end))
            {
                enterChildren = false;
                if (iterator.depth != rootDepth + 1) continue;

                var field = new PropertyField(iterator.Copy());
                field.Bind(_serializedGraph);
                field.RegisterValueChangeCallback(_ =>
                {
                    if (_suppressPropertyCallbacks || _graph == null) return;
                    EditorUtility.SetDirty(_graph);
                    OnPropertyValueEdited?.Invoke();
                });
                container.Add(field);
            }
        }

        private SerializedProperty FindMachineSerializedProperty(string machineId)
        {
            var machinesProp = _serializedGraph.FindProperty("stateMachines");
            if (machinesProp == null) return null;
            for (int i = 0; i < machinesProp.arraySize; i++)
            {
                var mProp = machinesProp.GetArrayElementAtIndex(i);
                if (mProp.FindPropertyRelative("id")?.stringValue == machineId)
                    return mProp;
            }
            return null;
        }

        private SerializedProperty FindStateSerializedProperty(string machineId, string stateId)
        {
            var mProp = FindMachineSerializedProperty(machineId);
            var statesProp = mProp?.FindPropertyRelative("states");
            if (statesProp == null) return null;
            for (int i = 0; i < statesProp.arraySize; i++)
            {
                var sProp = statesProp.GetArrayElementAtIndex(i);
                if (sProp.FindPropertyRelative("id")?.stringValue == stateId)
                    return sProp;
            }
            return null;
        }

        private SerializedProperty FindTransitionSerializedProperty(StateMachineData machine, GraphSelection sel, string transitionId)
        {
            var mProp = FindMachineSerializedProperty(machine.id);
            if (mProp == null) return null;

            SerializedProperty listProp = sel.SourceKind switch
            {
                TransitionSourceKind.Entry => mProp.FindPropertyRelative("entryTransitions"),
                TransitionSourceKind.AnyState => mProp.FindPropertyRelative("anyStateTransitions"),
                TransitionSourceKind.State => FindStateSerializedProperty(machine.id, sel.SourceId)?.FindPropertyRelative("transitions"),
                TransitionSourceKind.SubStateMachineExit => FindSubMachineRefSerializedProperty(mProp, sel.SourceId)?.FindPropertyRelative("exitTransitions"),
                _ => null
            };

            if (listProp == null) return null;
            for (int i = 0; i < listProp.arraySize; i++)
            {
                var tProp = listProp.GetArrayElementAtIndex(i);
                if (tProp.FindPropertyRelative("id")?.stringValue == transitionId)
                    return tProp;
            }
            return null;
        }

        private static SerializedProperty FindSubMachineRefSerializedProperty(SerializedProperty machineProp, string targetMachineId)
        {
            var subsProp = machineProp?.FindPropertyRelative("subStateMachines");
            if (subsProp == null) return null;
            for (int i = 0; i < subsProp.arraySize; i++)
            {
                var sub = subsProp.GetArrayElementAtIndex(i);
                if (sub.FindPropertyRelative("targetMachineId")?.stringValue == targetMachineId)
                    return sub;
            }
            return null;
        }

        private List<TransitionData> FindTransitionsForGroup(StateMachineData machine, GraphSelection sel)
        {
            List<TransitionData> sourceList = sel.SourceKind switch
            {
                TransitionSourceKind.Entry => machine.entryTransitions,
                TransitionSourceKind.AnyState => machine.anyStateTransitions,
                TransitionSourceKind.State => machine.FindStateById(sel.SourceId)?.transitions,
                TransitionSourceKind.SubStateMachineExit => machine.FindSubMachineRefByTargetId(sel.SourceId)?.exitTransitions,
                _ => null
            };

            var matches = new List<TransitionData>();
            if (sourceList == null) return matches;

            foreach (var t in sourceList)
            {
                if (t == null) continue;
                if (t.targetKind == sel.TargetKind &&
                    (sel.TargetKind == TransitionTargetKind.Exit || t.targetId == sel.TargetId))
                {
                    matches.Add(t);
                }
            }
            return matches;
        }

        private string GetSourceDisplayName(StateMachineData machine, TransitionSourceKind kind, string sourceId) => kind switch
        {
            TransitionSourceKind.Entry => "Entry",
            TransitionSourceKind.AnyState => "Any State",
            TransitionSourceKind.State => machine.FindStateById(sourceId)?.name ?? "State",
            TransitionSourceKind.SubStateMachineExit => _graph.FindMachine(sourceId)?.name ?? "Sub-Machine",
            _ => "Source"
        };

        private string GetTargetDisplayName(StateMachineData machine, TransitionTargetKind kind, string targetId) => kind switch
        {
            TransitionTargetKind.Exit => "Exit",
            TransitionTargetKind.State => machine.FindStateById(targetId)?.name ?? "State",
            TransitionTargetKind.SubStateMachine => _graph.FindMachine(targetId)?.name ?? "Sub-Machine",
            TransitionTargetKind.ParentState => _graph.FindState(targetId, out _)?.name ?? "Parent State",
            _ => "Target"
        };

        private static string GetTransitionSummary(TransitionData t)
        {
            int count = t.conditions?.Count ?? 0;
            string condPart = count == 0 ? "Immediate" : (count == 1 && t.conditions[0] != null ? t.conditions[0].GetSummary() : $"{count} conditions");
            return t.waitForStateCompletion ? $"Wait + {condPart}" : condPart;
        }

        private static ParameterComparison DefaultComparisonFor(BlackboardParameterType type) => type switch
        {
            BlackboardParameterType.Bool => ParameterComparison.IsTrue,
            BlackboardParameterType.Trigger => ParameterComparison.TriggerFired,
            BlackboardParameterType.Object => ParameterComparison.IsNotNull,
            _ => ParameterComparison.Equals
        };

        private static List<ParameterComparison> GetValidComparisons(BlackboardParameterType type) => type switch
        {
            BlackboardParameterType.Bool => new List<ParameterComparison>
            {
                ParameterComparison.IsTrue, ParameterComparison.IsFalse,
                ParameterComparison.Equals, ParameterComparison.NotEquals
            },
            BlackboardParameterType.Int or BlackboardParameterType.Float => new List<ParameterComparison>
            {
                ParameterComparison.Equals, ParameterComparison.NotEquals,
                ParameterComparison.Greater, ParameterComparison.GreaterOrEqual,
                ParameterComparison.Less, ParameterComparison.LessOrEqual
            },
            BlackboardParameterType.String => new List<ParameterComparison>
            {
                ParameterComparison.Equals, ParameterComparison.NotEquals,
                ParameterComparison.IsNullOrEmpty, ParameterComparison.IsNotNullOrEmpty
            },
            BlackboardParameterType.Vector3 => new List<ParameterComparison> { ParameterComparison.Equals, ParameterComparison.NotEquals },
            BlackboardParameterType.Object => new List<ParameterComparison> { ParameterComparison.IsNotNull, ParameterComparison.IsNull },
            _ => new List<ParameterComparison> { ParameterComparison.TriggerFired }
        };

        private static Label SectionTitle(string text)
        {
            var lbl = new Label(text);
            lbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            lbl.style.fontSize = 11;
            lbl.style.marginTop = 6;
            lbl.style.marginBottom = 4;
            lbl.style.color = new Color(0.82f, 0.85f, 0.9f);
            return lbl;
        }

        private static Label MutedLabel(string text)
        {
            var lbl = new Label(text);
            lbl.style.color = new Color(0.6f, 0.6f, 0.64f);
            lbl.style.fontSize = 11;
            lbl.style.whiteSpace = WhiteSpace.Normal;
            return lbl;
        }

        private static VisualElement CreateCard()
        {
            var card = new VisualElement();
            card.style.backgroundColor = new Color(0.24f, 0.24f, 0.26f);
            card.style.paddingLeft = 6;
            card.style.paddingRight = 6;
            card.style.paddingTop = 5;
            card.style.paddingBottom = 5;
            card.style.marginBottom = 5;
            card.style.borderTopLeftRadius = 4;
            card.style.borderTopRightRadius = 4;
            card.style.borderBottomLeftRadius = 4;
            card.style.borderBottomRightRadius = 4;
            card.style.borderLeftWidth = 2;
            card.style.borderLeftColor = new Color(0.32f, 0.56f, 0.82f);
            return card;
        }

        private static Button SmallIconBtn(string text, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.style.width = 20;
            btn.style.height = 18;
            btn.style.paddingLeft = 0;
            btn.style.paddingRight = 0;
            btn.style.marginLeft = 2;
            return btn;
        }
    }
}
