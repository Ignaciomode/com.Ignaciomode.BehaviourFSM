using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BehaviourFSM.Editor
{
    /// <summary>
    /// Animator-style visual editor window for <see cref="BehaviourGraph"/> assets.
    /// Supports Blackboard editing, Sub-State Machine breadcrumbs, embedded Inspector,
    /// and Play Mode live tracking of selected <see cref="BehaviourMachineRunner"/> NPCs.
    /// </summary>
    public sealed class BehaviourGraphWindow : EditorWindow
    {
        [SerializeField] private BehaviourGraph currentGraph;
        [SerializeField] private string currentMachineId;

        private ObjectField _graphField;
        private VisualElement _breadcrumbBar;
        private Label _liveStatusPill;
        private BehaviourBlackboardView _blackboardView;
        private BehaviourCanvasView _canvasView;
        private BehaviourInspectorView _inspectorView;

        private readonly GraphSelection _selection = new();
        private BehaviourMachineRunner _boundRunner;
        private BehaviourRuntimeInstance _boundRuntime;
        private bool _wasPlaying;
        private double _nextLiveUpdateTime;
        private bool _blackboardDirty;
        private double _nextBlackboardUpdateTime;

        [MenuItem("Window/AI/Behaviour FSM Editor")]
        public static BehaviourGraphWindow OpenWindow()
        {
            var win = GetWindow<BehaviourGraphWindow>();
            win.titleContent = new GUIContent("Behaviour FSM");
            win.minSize = new Vector2(820f, 460f);
            return win;
        }

        public static void OpenGraph(BehaviourGraph graph)
        {
            var win = OpenWindow();
            win.LoadGraph(graph);
            win.Focus();
        }

        [OnOpenAsset(1)]
        private static bool OnOpenAsset(int instanceID, int line)
        {
#if UNITY_6000_3_OR_NEWER
            if (EditorUtility.EntityIdToObject(instanceID) is BehaviourGraph graph)
#else
            if (EditorUtility.InstanceIDToObject(instanceID) is BehaviourGraph graph)
#endif
            {
                OpenGraph(graph);
                return true;
            }
            return false;
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += HandleUndoRedo;
            BehaviourGraphOperations.OnGraphModified += HandleGraphModified;
            Selection.selectionChanged += HandleUnitySelectionChanged;
            EditorApplication.update += HandleEditorUpdate;

            BuildUI();
            if (currentGraph != null)
                LoadGraph(currentGraph, preserveMachine: true);
            TryAutoBindFromSelection();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= HandleUndoRedo;
            BehaviourGraphOperations.OnGraphModified -= HandleGraphModified;
            Selection.selectionChanged -= HandleUnitySelectionChanged;
            EditorApplication.update -= HandleEditorUpdate;
            UnbindRuntimeEvents();
            _inspectorView?.Cleanup();
        }

        private void BuildUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.style.flexDirection = FlexDirection.Column;

            // Top Toolbar
            var toolbar = new Toolbar();
            toolbar.style.height = 26;

            _graphField = new ObjectField { objectType = typeof(BehaviourGraph), allowSceneObjects = false };
            _graphField.style.width = 210;
            _graphField.RegisterValueChangedCallback(evt => LoadGraph(evt.newValue as BehaviourGraph));
            toolbar.Add(_graphField);

            _breadcrumbBar = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginLeft = 6, flexGrow = 1 } };
            toolbar.Add(_breadcrumbBar);

            var layoutBtn = new ToolbarButton(() =>
            {
                if (currentGraph == null) return;
                BehaviourGraphOperations.AutoLayoutMachine(currentGraph, currentMachineId);
                RefreshAll();
                _canvasView.FrameAll();
            }) { text = "Auto Layout" };
            toolbar.Add(layoutBtn);

            var frameBtn = new ToolbarButton(() => _canvasView?.FrameAll()) { text = "Frame (F)" };
            toolbar.Add(frameBtn);

            var validateBtn = new ToolbarButton(RunValidationPopup) { text = "Validate" };
            toolbar.Add(validateBtn);

            _liveStatusPill = new Label("Edit Mode");
            _liveStatusPill.style.unityTextAlign = TextAnchor.MiddleCenter;
            _liveStatusPill.style.fontSize = 10;
            _liveStatusPill.style.unityFontStyleAndWeight = FontStyle.Bold;
            _liveStatusPill.style.paddingLeft = 8;
            _liveStatusPill.style.paddingRight = 8;
            _liveStatusPill.style.marginLeft = 6;
            _liveStatusPill.style.marginTop = 3;
            _liveStatusPill.style.marginBottom = 3;
            _liveStatusPill.style.borderTopLeftRadius = 8;
            _liveStatusPill.style.borderTopRightRadius = 8;
            _liveStatusPill.style.borderBottomLeftRadius = 8;
            _liveStatusPill.style.borderBottomRightRadius = 8;
            _liveStatusPill.style.backgroundColor = new Color(0.25f, 0.25f, 0.27f);
            toolbar.Add(_liveStatusPill);

            root.Add(toolbar);

            // 3-pane split layout
            var outerSplit = new TwoPaneSplitView(0, 235f, TwoPaneSplitViewOrientation.Horizontal);
            outerSplit.style.flexGrow = 1;

            _blackboardView = new BehaviourBlackboardView();
            _blackboardView.OnParametersChanged += RefreshInspectorAndCanvas;
            outerSplit.Add(_blackboardView);

            var innerSplit = new TwoPaneSplitView(1, 310f, TwoPaneSplitViewOrientation.Horizontal);
            innerSplit.style.flexGrow = 1;

            _canvasView = new BehaviourCanvasView();
            _canvasView.OnSelectionChanged += sel => _inspectorView.Bind(currentGraph, sel);
            _canvasView.OnOpenSubMachine += EnterSubStateMachine;
            innerSplit.Add(_canvasView);

            _inspectorView = new BehaviourInspectorView();
            _inspectorView.OnPropertyValueEdited += () => _canvasView?.RefreshNodeSubtitles();
            _inspectorView.OnOpenSubMachineRequested += EnterSubStateMachine;
            _inspectorView.OnSelectTransitionRequested += SelectTransitionById;
            innerSplit.Add(_inspectorView);

            outerSplit.Add(innerSplit);
            root.Add(outerSplit);
        }

        public void LoadGraph(BehaviourGraph graph, bool preserveMachine = false)
        {
            currentGraph = graph;
            _graphField?.SetValueWithoutNotify(graph);

            if (graph == null)
            {
                currentMachineId = string.Empty;
                _selection.Kind = GraphSelectionKind.None;
                RefreshAll();
                return;
            }

            var rootMachine = graph.EnsureRootMachine();
            if (!preserveMachine || graph.FindMachine(currentMachineId) == null)
                currentMachineId = rootMachine.id;

            _selection.Kind = GraphSelectionKind.None;
            RefreshAll();
            _canvasView?.schedule.Execute(() => _canvasView.FrameAll());
        }

        private void EnterSubStateMachine(string subMachineId)
        {
            if (currentGraph == null || currentGraph.FindMachine(subMachineId) == null)
                return;
            currentMachineId = subMachineId;
            _selection.Kind = GraphSelectionKind.None;
            RefreshAll();
            _canvasView?.schedule.Execute(() => _canvasView.FrameAll());
        }

        private void SelectTransitionById(string transitionId)
        {
            if (currentGraph == null || string.IsNullOrEmpty(transitionId)) return;
            var machine = currentGraph.FindMachine(currentMachineId);
            if (machine == null) return;

            foreach (var s in machine.states)
            {
                var found = s?.transitions.Find(t => t.id == transitionId);
                if (found != null)
                {
                    SetTransitionSelection(TransitionSourceKind.State, s.id, found);
                    return;
                }
            }
            var entryFound = machine.entryTransitions.Find(t => t.id == transitionId);
            if (entryFound != null)
            {
                SetTransitionSelection(TransitionSourceKind.Entry, string.Empty, entryFound);
                return;
            }
            var anyFound = machine.anyStateTransitions.Find(t => t.id == transitionId);
            if (anyFound != null)
            {
                SetTransitionSelection(TransitionSourceKind.AnyState, string.Empty, anyFound);
                return;
            }
            foreach (var sub in machine.subStateMachines)
            {
                var exitFound = sub?.exitTransitions.Find(t => t.id == transitionId);
                if (exitFound != null)
                {
                    SetTransitionSelection(TransitionSourceKind.SubStateMachineExit, sub.targetMachineId, exitFound);
                    return;
                }
            }
        }

        private void SetTransitionSelection(TransitionSourceKind srcKind, string srcId, TransitionData t)
        {
            _selection.Kind = GraphSelectionKind.TransitionGroup;
            _selection.MachineId = currentMachineId;
            _selection.SourceKind = srcKind;
            _selection.SourceId = srcId;
            _selection.TargetKind = t.targetKind;
            _selection.TargetId = t.targetId;
            _selection.SelectedTransitionId = t.id;
            RefreshAll();
        }

        private void RefreshAll()
        {
            var machine = currentGraph != null
                ? (currentGraph.FindMachine(currentMachineId) ?? currentGraph.EnsureRootMachine())
                : null;
            if (machine != null)
                currentMachineId = machine.id;

            RebuildBreadcrumbs();
            UpdateLiveStatusPill();
            _blackboardView?.Bind(currentGraph, _boundRuntime);
            _canvasView?.Bind(currentGraph, machine, _boundRuntime, _selection);
            _inspectorView?.Bind(currentGraph, _selection);
        }

        private void RefreshInspectorAndCanvas()
        {
            var machine = currentGraph?.FindMachine(currentMachineId);
            _canvasView?.Bind(currentGraph, machine, _boundRuntime, _selection);
            _inspectorView?.Bind(currentGraph, _selection);
        }

        private void RebuildBreadcrumbs()
        {
            if (_breadcrumbBar == null) return;
            _breadcrumbBar.Clear();

            if (currentGraph == null || string.IsNullOrEmpty(currentMachineId))
                return;

            var path = currentGraph.GetMachinePath(currentMachineId);
            for (int i = 0; i < path.Count; i++)
            {
                if (i > 0)
                {
                    var sep = new Label(">");
                    sep.style.marginLeft = 4;
                    sep.style.marginRight = 4;
                    sep.style.color = new Color(0.6f, 0.6f, 0.65f);
                    _breadcrumbBar.Add(sep);
                }

                var m = path[i];
                bool isCurrent = i == path.Count - 1;
                var btn = new ToolbarButton(() => EnterSubStateMachine(m.id)) { text = m.name };
                if (isCurrent)
                    btn.style.unityFontStyleAndWeight = FontStyle.Bold;
                _breadcrumbBar.Add(btn);
            }
        }

        private void RunValidationPopup()
        {
            if (currentGraph == null)
            {
                EditorUtility.DisplayDialog("Behaviour FSM Validation", "No BehaviourGraph loaded.", "OK");
                return;
            }

            var issues = BehaviourGraphOperations.ValidateGraph(currentGraph);
            if (issues.Count == 0)
            {
                EditorUtility.DisplayDialog("Behaviour FSM Validation", "Validation passed with 0 issues!", "OK");
                return;
            }

            var lines = new List<string>(issues.Count);
            foreach (var issue in issues)
                lines.Add($"[{issue.Severity}] {issue.Message}");

            EditorUtility.DisplayDialog(
                $"Behaviour FSM Validation ({issues.Count} issues)",
                string.Join("\n\n", lines),
                "OK");
        }

        // ==================== Play Mode Live Tracking ====================

        private void HandleUnitySelectionChanged()
        {
            if (Selection.activeObject is BehaviourGraph selectedGraph && !EditorApplication.isPlaying)
            {
                LoadGraph(selectedGraph);
                return;
            }

            TryAutoBindFromSelection();
        }

        private void TryAutoBindFromSelection()
        {
            var go = Selection.activeGameObject;
            if (go == null) return;

            var runner = go.GetComponent<BehaviourMachineRunner>();
            if (runner == null) return;

            if (runner.Graph != null && runner.Graph != currentGraph)
                LoadGraph(runner.Graph);

            BindRuntime(runner);
        }

        private void BindRuntime(BehaviourMachineRunner runner)
        {
            if (_boundRunner == runner && _boundRuntime == runner?.Runtime)
                return;

            UnbindRuntimeEvents();
            _boundRunner = runner;
            _boundRuntime = runner?.Runtime;

            if (_boundRuntime != null)
            {
                _boundRuntime.OnTransitionTaken += HandleRuntimeTransitionTaken;
                _boundRuntime.OnStateEntered += HandleRuntimeStateChanged;
                _boundRuntime.Blackboard.OnParameterChanged += HandleRuntimeParamChanged;
            }

            RefreshAll();
        }

        private void UnbindRuntimeEvents()
        {
            if (_boundRuntime != null)
            {
                _boundRuntime.OnTransitionTaken -= HandleRuntimeTransitionTaken;
                _boundRuntime.OnStateEntered -= HandleRuntimeStateChanged;
                _boundRuntime.Blackboard.OnParameterChanged -= HandleRuntimeParamChanged;
            }
            _boundRuntime = null;
        }

        private void HandleRuntimeTransitionTaken(TransitionRecord record)
        {
            _canvasView?.NotifyTransitionFired(record.TransitionId);
        }

        private void HandleRuntimeStateChanged(string stateId, string stateName)
        {
            UpdateLiveStatusPill();
            _canvasView?.UpdateLivePlayModeVisuals();
        }

        private void HandleRuntimeParamChanged(string paramName)
        {
            _blackboardDirty = true;
        }

        private void HandleEditorUpdate()
        {
            bool isPlaying = EditorApplication.isPlaying;
            if (isPlaying != _wasPlaying)
            {
                _wasPlaying = isPlaying;
                _blackboardDirty = false;
                if (!isPlaying)
                    UnbindRuntimeEvents();
                else
                    TryAutoBindFromSelection();
                RefreshAll();
                return;
            }

            if (!isPlaying)
                return;

            if (_boundRunner != null && _boundRunner.Runtime != _boundRuntime)
            {
                BindRuntime(_boundRunner);
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now >= _nextLiveUpdateTime)
            {
                _nextLiveUpdateTime = now + 0.033;
                _canvasView?.UpdateLivePlayModeVisuals();
            }

            if (_blackboardDirty && now >= _nextBlackboardUpdateTime)
            {
                _blackboardDirty = false;
                _nextBlackboardUpdateTime = now + 0.1;
                _blackboardView?.Rebuild();
                UpdateLiveStatusPill();
            }
        }

        private void UpdateLiveStatusPill()
        {
            if (_liveStatusPill == null) return;

            if (EditorApplication.isPlaying && _boundRunner != null && _boundRuntime != null && _boundRuntime.IsRunning)
            {
                _liveStatusPill.text = $"LIVE: {_boundRunner.name} [{_boundRuntime.ActiveStateName}]";
                _liveStatusPill.style.backgroundColor = new Color(0.12f, 0.48f, 0.56f);
                _liveStatusPill.style.color = Color.white;
            }
            else if (EditorApplication.isPlaying)
            {
                _liveStatusPill.text = "Play Mode (Select NPC)";
                _liveStatusPill.style.backgroundColor = new Color(0.35f, 0.35f, 0.22f);
                _liveStatusPill.style.color = Color.white;
            }
            else
            {
                _liveStatusPill.text = "Edit Mode";
                _liveStatusPill.style.backgroundColor = new Color(0.25f, 0.25f, 0.27f);
                _liveStatusPill.style.color = new Color(0.8f, 0.8f, 0.82f);
            }
        }

        private void HandleUndoRedo()
        {
            if (currentGraph != null)
                RefreshAll();
        }

        private void HandleGraphModified(BehaviourGraph modified)
        {
            if (modified == currentGraph)
                RefreshAll();
        }
    }
}
