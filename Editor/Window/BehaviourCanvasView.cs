using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BehaviourFSM.Editor
{
    /// <summary>
    /// Pure UI Toolkit Animator-style graph canvas with pan/zoom, grid,
    /// portless state boxes, bidirectional offset chevron arrows, and Play Mode live highlights.
    /// </summary>
    public sealed class BehaviourCanvasView : VisualElement
    {
        private const float NodeWidth = 176f;
        private const float NodeHeight = 52f;
        private const float SpecialNodeWidth = 152f;
        private const float SpecialNodeHeight = 40f;
        private const float MinZoom = 0.25f;
        private const float MaxZoom = 2.0f;
        private const float EdgeHitDistance = 10f;
        private const double FlashDurationSeconds = 0.45;

        private sealed class RenderedEdge
        {
            public TransitionSourceKind SourceKind;
            public string SourceId;
            public TransitionTargetKind TargetKind;
            public string TargetId;
            public Vector2 StartCanvas;
            public Vector2 EndCanvas;
            public List<TransitionData> Transitions = new();
        }

        private sealed class NodeVisual
        {
            public string Id;
            public string KindTag; // State, Sub, Entry, Any, Exit, Up
            public VisualElement Element;
            public Label SubtitleLabel;
            public VisualElement ProgressFill;
            public Vector2 Size;
            public Func<Vector2> GetPosition;
            public Action<Vector2> SetPosition;
        }

        private readonly VisualElement _viewport;
        private readonly Dictionary<string, NodeVisual> _nodes = new();
        private readonly List<RenderedEdge> _edges = new();
        private readonly Dictionary<string, double> _flashingTransitions = new();

        private BehaviourGraph _graph;
        private StateMachineData _machine;
        private BehaviourRuntimeInstance _runtime;
        private GraphSelection _selection = new();

        private Vector2 _panOffset = new(420f, 260f);
        private float _zoom = 1f;
        private bool _isPanning;
        private Vector2 _lastPointerLocal;
        private string _draggingNodeId;
        private Vector2 _dragNodeStartPos;
        private Vector2 _dragPointerStartCanvas;
        private bool _nodeMoved;

        private bool _isMakingTransition;
        private TransitionSourceKind _pendingSourceKind;
        private string _pendingSourceId;
        private Vector2 _pendingMouseCanvas;
        private bool _edgesDirty = true;
        private bool _hadLiveHighlights;

        public event Action<GraphSelection> OnSelectionChanged;
        public event Action<string> OnOpenSubMachine;

        public BehaviourCanvasView()
        {
            focusable = true;
            style.flexGrow = 1;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = new Color(0.145f, 0.145f, 0.155f);

            _viewport = new VisualElement();
            _viewport.style.position = Position.Absolute;
            _viewport.style.left = 0;
            _viewport.style.top = 0;
            _viewport.style.transformOrigin = new TransformOrigin(0, 0);
            _viewport.style.translate = new Translate(_panOffset.x, _panOffset.y);
            _viewport.style.scale = new Scale(new Vector2(_zoom, _zoom));
            Add(_viewport);

            generateVisualContent += OnGenerateCanvasContent;

            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<KeyDownEvent>(OnKeyDown);
            RegisterCallback<ContextClickEvent>(OnCanvasContextClick);
        }

        public void Bind(
            BehaviourGraph graph,
            StateMachineData machine,
            BehaviourRuntimeInstance runtime,
            GraphSelection selection)
        {
            _graph = graph;
            _machine = machine;
            _runtime = runtime;
            _selection = selection ?? new GraphSelection();
            RebuildNodes();
            MarkDirtyRepaint();
        }

        public void NotifyTransitionFired(string transitionId)
        {
            if (string.IsNullOrEmpty(transitionId)) return;
            _flashingTransitions[transitionId] = EditorApplication.timeSinceStartup;
            MarkDirtyRepaint();
        }

        public bool UpdateLivePlayModeVisuals()
        {
            bool needsRepaint = false;
            double now = EditorApplication.timeSinceStartup;

            if (_flashingTransitions.Count > 0)
            {
                var expired = new List<string>();
                foreach (var kvp in _flashingTransitions)
                {
                    if (now - kvp.Value > FlashDurationSeconds)
                        expired.Add(kvp.Key);
                }
                foreach (var key in expired)
                    _flashingTransitions.Remove(key);
                needsRepaint = true;
            }

            if (_runtime != null && _runtime.IsRunning && _machine != null)
            {
                _hadLiveHighlights = true;
                string activeStateId = _runtime.ActiveStateId;
                var stack = _runtime.ActiveMachineStack;

                foreach (var kvp in _nodes)
                {
                    var node = kvp.Value;
                    bool isActive = false;
                    float progress = 0f;

                    if (node.KindTag == "State" && node.Id == activeStateId)
                    {
                        isActive = true;
                        progress = ComputeActiveStateProgress();
                    }
                    else if (node.KindTag == "Sub")
                    {
                        for (int i = 0; i < stack.Count; i++)
                        {
                            if (stack[i] == node.Id)
                            {
                                isActive = true;
                                progress = 1f;
                                break;
                            }
                        }
                    }

                    ApplyNodeRuntimeHighlight(node, isActive, progress);
                }

                needsRepaint = true;
            }
            else if (_hadLiveHighlights)
            {
                foreach (var kvp in _nodes)
                    ApplyNodeRuntimeHighlight(kvp.Value, false, 0f);
                UpdateSelectionVisuals();
                _hadLiveHighlights = false;
                needsRepaint = true;
            }

            if (needsRepaint)
                MarkDirtyRepaint();

            return _flashingTransitions.Count > 0 || (_runtime != null && _runtime.IsRunning);
        }

        public void RefreshNodeSubtitles()
        {
            if (_machine == null) return;

            foreach (var state in _machine.states)
            {
                if (state == null || !_nodes.TryGetValue(state.id, out var node) || node.SubtitleLabel == null)
                    continue;

                node.SubtitleLabel.text = state.actions.Count == 1
                    ? (state.actions[0]?.GetSummary() ?? "1 action")
                    : $"{state.actions.Count} actions";
            }
        }

        public void FrameAll()
        {
            if (_nodes.Count == 0)
            {
                _panOffset = new Vector2(resolvedStyle.width * 0.5f, resolvedStyle.height * 0.5f);
                _zoom = 1f;
                ApplyViewportTransform();
                return;
            }

            Vector2 min = new(float.MaxValue, float.MaxValue);
            Vector2 max = new(float.MinValue, float.MinValue);

            foreach (var node in _nodes.Values)
            {
                Vector2 pos = node.GetPosition();
                min = Vector2.Min(min, pos);
                max = Vector2.Max(max, pos + node.Size);
            }

            float viewW = Mathf.Max(200f, resolvedStyle.width);
            float viewH = Mathf.Max(200f, resolvedStyle.height);
            Vector2 contentSize = max - min + new Vector2(140f, 140f);
            float fitZoom = Mathf.Clamp(Mathf.Min(viewW / contentSize.x, viewH / contentSize.y), MinZoom, 1.1f);
            _zoom = fitZoom;

            Vector2 center = (min + max) * 0.5f;
            _panOffset = new Vector2(viewW * 0.5f, viewH * 0.5f) - center * _zoom;
            ApplyViewportTransform();
        }

        public void RebuildNodes()
        {
            _viewport.Clear();
            _nodes.Clear();

            if (_graph == null || _machine == null)
                return;

            bool isSubMachine = !string.IsNullOrEmpty(_machine.parentMachineId);

            AddSpecialNode("Entry", "Entry", "Entry", new Color(0.18f, 0.52f, 0.25f),
                () => _machine.entryPosition,
                p => _machine.entryPosition = p);

            AddSpecialNode("AnyState", "Any", "Any State", new Color(0.14f, 0.48f, 0.54f),
                () => _machine.anyStatePosition,
                p => _machine.anyStatePosition = p);

            if (isSubMachine)
            {
                AddSpecialNode("Exit", "Exit", "Exit", new Color(0.6f, 0.22f, 0.22f),
                    () => _machine.exitPosition,
                    p => _machine.exitPosition = p);

                var parent = _graph.FindMachine(_machine.parentMachineId);
                string upLabel = parent != null ? $"(Up) {parent.name}" : "(Up) Parent";
                AddSpecialNode("Up", "Up", upLabel, new Color(0.38f, 0.3f, 0.52f),
                    () => _machine.upNodePosition,
                    p => _machine.upNodePosition = p);
            }

            foreach (var subRef in _machine.subStateMachines)
            {
                if (subRef == null) continue;
                var child = _graph.FindMachine(subRef.targetMachineId);
                if (child == null) continue;
                bool isDefault = _machine.defaultStateId == child.id;
                AddSubMachineNode(subRef, child, isDefault);
            }

            foreach (var state in _machine.states)
            {
                if (state == null) continue;
                bool isDefault = _machine.defaultStateId == state.id;
                AddStateNode(state, isDefault);
            }

            _edgesDirty = true;
            RebuildEdgeList();
            UpdateSelectionVisuals();
            UpdateLivePlayModeVisuals();
            MarkDirtyRepaint();
        }

        private void AddSpecialNode(
            string id,
            string kindTag,
            string label,
            Color baseColor,
            Func<Vector2> getPos,
            Action<Vector2> setPos)
        {
            var size = new Vector2(SpecialNodeWidth, SpecialNodeHeight);
            var el = CreateNodeCardElement(id, label, string.Empty, baseColor, size, isSubMachine: false, out _);
            el.style.borderTopLeftRadius = 18;
            el.style.borderTopRightRadius = 18;
            el.style.borderBottomLeftRadius = 18;
            el.style.borderBottomRightRadius = 18;

            var pos = getPos();
            el.style.left = pos.x;
            el.style.top = pos.y;

            _viewport.Add(el);
            _nodes[id] = new NodeVisual
            {
                Id = id,
                KindTag = kindTag,
                Element = el,
                Size = size,
                GetPosition = getPos,
                SetPosition = setPos
            };
        }

        private void AddStateNode(BehaviourStateData state, bool isDefault)
        {
            var size = new Vector2(NodeWidth, NodeHeight);
            Color baseColor = isDefault ? new Color(0.75f, 0.42f, 0.14f) : new Color(0.24f, 0.25f, 0.28f);
            string subText = state.actions.Count == 1
                ? (state.actions[0]?.GetSummary() ?? "1 action")
                : $"{state.actions.Count} actions";

            var el = CreateNodeCardElement(state.id, state.name, subText, baseColor, size, isSubMachine: false, out var subtitleLbl);
            el.style.left = state.position.x;
            el.style.top = state.position.y;

            var progressTrack = new VisualElement();
            progressTrack.style.position = Position.Absolute;
            progressTrack.style.left = 4;
            progressTrack.style.right = 4;
            progressTrack.style.bottom = 3;
            progressTrack.style.height = 4;
            progressTrack.style.backgroundColor = new Color(0.08f, 0.08f, 0.1f, 0.7f);
            progressTrack.style.borderTopLeftRadius = 2;
            progressTrack.style.borderTopRightRadius = 2;
            progressTrack.style.borderBottomLeftRadius = 2;
            progressTrack.style.borderBottomRightRadius = 2;
            progressTrack.style.display = DisplayStyle.None;

            var progressFill = new VisualElement();
            progressFill.style.height = Length.Percent(100);
            progressFill.style.width = Length.Percent(0);
            progressFill.style.backgroundColor = new Color(0.25f, 0.85f, 0.96f);
            progressTrack.Add(progressFill);
            el.Add(progressTrack);

            _viewport.Add(el);
            _nodes[state.id] = new NodeVisual
            {
                Id = state.id,
                KindTag = "State",
                Element = el,
                SubtitleLabel = subtitleLbl,
                ProgressFill = progressFill,
                Size = size,
                GetPosition = () => state.position,
                SetPosition = p => state.position = p
            };
        }

        private void AddSubMachineNode(SubStateMachineRef subRef, StateMachineData child, bool isDefault)
        {
            var size = new Vector2(NodeWidth, NodeHeight);
            Color baseColor = isDefault ? new Color(0.68f, 0.44f, 0.16f) : new Color(0.17f, 0.35f, 0.44f);
            string subText = $"Sub-Machine ({child.states.Count} states)";

            var el = CreateNodeCardElement(child.id, child.name, subText, baseColor, size, isSubMachine: true, out var subtitleLbl);
            el.style.left = subRef.position.x;
            el.style.top = subRef.position.y;

            _viewport.Add(el);
            _nodes[child.id] = new NodeVisual
            {
                Id = child.id,
                KindTag = "Sub",
                Element = el,
                SubtitleLabel = subtitleLbl,
                Size = size,
                GetPosition = () => subRef.position,
                SetPosition = p => subRef.position = p
            };
        }

        private VisualElement CreateNodeCardElement(
            string nodeId,
            string title,
            string subtitle,
            Color bgColor,
            Vector2 size,
            bool isSubMachine,
            out Label subtitleLabel)
        {
            subtitleLabel = null;
            var card = new VisualElement();
            card.userData = nodeId;
            card.style.position = Position.Absolute;
            card.style.width = size.x;
            card.style.height = size.y;
            card.style.backgroundColor = bgColor;
            card.style.justifyContent = Justify.Center;
            card.style.alignItems = Align.Center;
            card.style.paddingLeft = 8;
            card.style.paddingRight = 8;
            card.style.borderTopWidth = isSubMachine ? 2 : 1.5f;
            card.style.borderBottomWidth = isSubMachine ? 2 : 1.5f;
            card.style.borderLeftWidth = isSubMachine ? 4 : 1.5f;
            card.style.borderRightWidth = isSubMachine ? 4 : 1.5f;

            Color borderCol = new Color(0.08f, 0.08f, 0.09f);
            card.style.borderTopColor = borderCol;
            card.style.borderBottomColor = borderCol;
            card.style.borderLeftColor = isSubMachine ? new Color(0.45f, 0.82f, 0.95f) : borderCol;
            card.style.borderRightColor = isSubMachine ? new Color(0.45f, 0.82f, 0.95f) : borderCol;

            card.style.borderTopLeftRadius = isSubMachine ? 12 : 6;
            card.style.borderTopRightRadius = isSubMachine ? 12 : 6;
            card.style.borderBottomLeftRadius = isSubMachine ? 12 : 6;
            card.style.borderBottomRightRadius = isSubMachine ? 12 : 6;

            var titleLbl = new Label(title);
            titleLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            titleLbl.style.fontSize = 12;
            titleLbl.style.color = Color.white;
            titleLbl.style.unityTextAlign = TextAnchor.MiddleCenter;
            titleLbl.style.overflow = Overflow.Hidden;
            titleLbl.style.textOverflow = TextOverflow.Ellipsis;
            titleLbl.style.whiteSpace = WhiteSpace.NoWrap;
            titleLbl.style.maxWidth = size.x - 16;
            titleLbl.pickingMode = PickingMode.Ignore;
            card.Add(titleLbl);

            if (!string.IsNullOrEmpty(subtitle))
            {
                var subLbl = new Label(subtitle);
                subLbl.style.fontSize = 9.5f;
                subLbl.style.color = new Color(0.85f, 0.88f, 0.92f, 0.85f);
                subLbl.style.unityTextAlign = TextAnchor.MiddleCenter;
                subLbl.style.overflow = Overflow.Hidden;
                subLbl.style.textOverflow = TextOverflow.Ellipsis;
                subLbl.style.whiteSpace = WhiteSpace.NoWrap;
                subLbl.style.maxWidth = size.x - 16;
                subLbl.pickingMode = PickingMode.Ignore;
                card.Add(subLbl);
                subtitleLabel = subLbl;
            }

            return card;
        }

        private void RebuildEdgeList()
        {
            _edges.Clear();
            if (_machine == null) return;

            var grouped = new Dictionary<string, RenderedEdge>();

            void AddGroup(TransitionSourceKind srcKind, string srcId, string srcNodeKey, List<TransitionData> transitions)
            {
                if (transitions == null) return;
                foreach (var t in transitions)
                {
                    if (t == null) continue;
                    string dstNodeKey = t.targetKind switch
                    {
                        TransitionTargetKind.Exit => "Exit",
                        TransitionTargetKind.ParentState => "Up",
                        _ => t.targetId
                    };

                    if (!_nodes.ContainsKey(srcNodeKey) || !_nodes.ContainsKey(dstNodeKey))
                        continue;

                    string groupKey = $"{srcKind}:{srcId}->{t.targetKind}:{(t.targetKind == TransitionTargetKind.ParentState ? "Up" : dstNodeKey)}";
                    if (!grouped.TryGetValue(groupKey, out var edge))
                    {
                        edge = new RenderedEdge
                        {
                            SourceKind = srcKind,
                            SourceId = srcId,
                            TargetKind = t.targetKind,
                            TargetId = t.targetKind == TransitionTargetKind.ParentState ? t.targetId : dstNodeKey
                        };
                        grouped[groupKey] = edge;
                        _edges.Add(edge);
                    }
                    edge.Transitions.Add(t);
                }
            }

            AddGroup(TransitionSourceKind.Entry, string.Empty, "Entry", _machine.entryTransitions);
            AddGroup(TransitionSourceKind.AnyState, string.Empty, "AnyState", _machine.anyStateTransitions);
            foreach (var s in _machine.states)
            {
                if (s != null)
                    AddGroup(TransitionSourceKind.State, s.id, s.id, s.transitions);
            }
            foreach (var sub in _machine.subStateMachines)
            {
                if (sub != null)
                    AddGroup(TransitionSourceKind.SubStateMachineExit, sub.targetMachineId, sub.targetMachineId, sub.exitTransitions);
            }

            // Compute bidirectional offset endpoints
            var edgePairs = new HashSet<string>();
            foreach (var e in _edges)
                edgePairs.Add($"{GetEdgeSourceNodeKey(e)}->{GetEdgeTargetNodeKey(e)}");

            foreach (var e in _edges)
            {
                string srcKey = GetEdgeSourceNodeKey(e);
                string dstKey = GetEdgeTargetNodeKey(e);
                var srcNode = _nodes[srcKey];
                var dstNode = _nodes[dstKey];

                Vector2 srcCenter = srcNode.GetPosition() + srcNode.Size * 0.5f;
                Vector2 dstCenter = dstNode.GetPosition() + dstNode.Size * 0.5f;
                Vector2 dir = (dstCenter - srcCenter).normalized;
                if (dir.sqrMagnitude < 0.001f) dir = Vector2.right;
                Vector2 perp = new(-dir.y, dir.x);

                bool hasReverse = edgePairs.Contains($"{dstKey}->{srcKey}");
                Vector2 offset = hasReverse ? perp * 7f : Vector2.zero;

                e.StartCanvas = ClipLineToRect(srcCenter + offset, dstCenter + offset, srcNode.GetPosition(), srcNode.Size);
                e.EndCanvas = ClipLineToRect(dstCenter + offset, srcCenter + offset, dstNode.GetPosition(), dstNode.Size);
            }
        }

        private static string GetEdgeSourceNodeKey(RenderedEdge e) => e.SourceKind switch
        {
            TransitionSourceKind.Entry => "Entry",
            TransitionSourceKind.AnyState => "AnyState",
            _ => e.SourceId
        };

        private static string GetEdgeTargetNodeKey(RenderedEdge e) => e.TargetKind switch
        {
            TransitionTargetKind.Exit => "Exit",
            TransitionTargetKind.ParentState => "Up",
            _ => e.TargetId
        };

        private void OnGenerateCanvasContent(MeshGenerationContext mgc)
        {
            var painter = mgc.painter2D;
            float w = resolvedStyle.width;
            float h = resolvedStyle.height;

            DrawGrid(painter, w, h);

            if (_edgesDirty && _machine != null)
            {
                RebuildEdgeList();
                _edgesDirty = false;
            }

            double now = EditorApplication.timeSinceStartup;

            foreach (var edge in _edges)
            {
                Vector2 p0 = CanvasToViewport(edge.StartCanvas);
                Vector2 p1 = CanvasToViewport(edge.EndCanvas);

                bool isSelected = _selection.Kind == GraphSelectionKind.TransitionGroup
                    && _selection.SourceKind == edge.SourceKind
                    && _selection.SourceId == edge.SourceId
                    && _selection.TargetKind == edge.TargetKind
                    && (_selection.TargetKind == TransitionTargetKind.Exit
                        || (_selection.TargetKind == TransitionTargetKind.ParentState && edge.TargetKind == TransitionTargetKind.ParentState)
                        || _selection.TargetId == edge.TargetId);

                bool isFlashing = false;
                foreach (var t in edge.Transitions)
                {
                    if (_flashingTransitions.TryGetValue(t.id, out double firedTime) && now - firedTime <= FlashDurationSeconds)
                    {
                        isFlashing = true;
                        break;
                    }
                }

                Color edgeColor = isFlashing
                    ? new Color(1f, 0.85f, 0.25f)
                    : isSelected
                        ? new Color(0.32f, 0.7f, 1f)
                        : edge.SourceKind switch
                        {
                            TransitionSourceKind.Entry => new Color(0.35f, 0.78f, 0.42f),
                            TransitionSourceKind.AnyState => new Color(0.28f, 0.78f, 0.84f),
                            _ when edge.TargetKind == TransitionTargetKind.Exit => new Color(0.84f, 0.42f, 0.38f),
                            _ => new Color(0.74f, 0.76f, 0.8f)
                        };

                float width = (isSelected || isFlashing) ? 3f : 2f;
                DrawArrow(painter, p0, p1, edgeColor, width, edge.Transitions.Count);
            }

            if (_isMakingTransition && _nodes.TryGetValue(GetSourceKey(_pendingSourceKind, _pendingSourceId), out var srcNode))
            {
                Vector2 start = CanvasToViewport(srcNode.GetPosition() + srcNode.Size * 0.5f);
                Vector2 end = CanvasToViewport(_pendingMouseCanvas);
                DrawArrow(painter, start, end, new Color(0.45f, 0.82f, 1f, 0.9f), 2.5f, 1);
            }
        }

        private void DrawGrid(Painter2D painter, float width, float height)
        {
            float smallStep = 24f * _zoom;
            float largeStep = smallStep * 5f;

            if (smallStep >= 6f)
            {
                DrawGridLines(painter, width, height, smallStep, new Color(1f, 1f, 1f, 0.035f), 1f);
            }
            DrawGridLines(painter, width, height, largeStep, new Color(1f, 1f, 1f, 0.075f), 1f);
        }

        private void DrawGridLines(Painter2D painter, float width, float height, float step, Color color, float lineWidth)
        {
            if (step <= 1f) return;
            painter.strokeColor = color;
            painter.lineWidth = lineWidth;

            float offsetX = ((_panOffset.x % step) + step) % step;
            float offsetY = ((_panOffset.y % step) + step) % step;

            painter.BeginPath();
            for (float x = offsetX; x < width; x += step)
            {
                painter.MoveTo(new Vector2(x, 0));
                painter.LineTo(new Vector2(x, height));
            }
            for (float y = offsetY; y < height; y += step)
            {
                painter.MoveTo(new Vector2(0, y));
                painter.LineTo(new Vector2(width, y));
            }
            painter.Stroke();
        }

        private static void DrawArrow(Painter2D painter, Vector2 start, Vector2 end, Color color, float width, int count)
        {
            Vector2 delta = end - start;
            float len = delta.magnitude;
            if (len < 2f) return;
            Vector2 dir = delta / len;
            Vector2 perp = new(-dir.y, dir.x);

            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.MoveTo(start);
            painter.LineTo(end);
            painter.Stroke();

            // Draw 1 or 3 chevrons near midpoint (Animator style)
            Vector2 mid = (start + end) * 0.5f;
            int chevrons = count > 1 ? 3 : 1;
            float spacing = 7f;
            float startOffset = -(chevrons - 1) * spacing * 0.5f;

            painter.fillColor = color;
            for (int i = 0; i < chevrons; i++)
            {
                Vector2 tip = mid + dir * (startOffset + i * spacing + 4f);
                Vector2 back = tip - dir * 9f;
                painter.BeginPath();
                painter.MoveTo(tip);
                painter.LineTo(back + perp * 5.5f);
                painter.LineTo(back - perp * 5.5f);
                painter.ClosePath();
                painter.Fill();
            }
        }

        // ==================== Pointer & Keyboard Input ====================

        private void OnPointerDown(PointerDownEvent evt)
        {
            Focus();

            // Pan with middle mouse or Alt + Left mouse
            if (evt.button == 2 || (evt.button == 0 && evt.altKey))
            {
                _isPanning = true;
                _lastPointerLocal = evt.localPosition;
                this.CapturePointer(evt.pointerId);
                evt.StopPropagation();
                return;
            }

            Vector2 canvasPos = ViewportToCanvas(evt.localPosition);

            if (_isMakingTransition)
            {
                if (evt.button == 0)
                    CompleteMakeTransitionAt(canvasPos);
                else
                    CancelMakeTransition();
                evt.StopPropagation();
                return;
            }

            if (evt.button == 0)
            {
                var hitNode = HitTestNode(canvasPos);
                if (hitNode != null)
                {
                    if (evt.clickCount == 2 && hitNode.KindTag == "Sub")
                    {
                        OnOpenSubMachine?.Invoke(hitNode.Id);
                        evt.StopPropagation();
                        return;
                    }

                    SelectNode(hitNode);
                    _draggingNodeId = hitNode.Id;
                    _dragNodeStartPos = hitNode.GetPosition();
                    _dragPointerStartCanvas = canvasPos;
                    _nodeMoved = false;
                    this.CapturePointer(evt.pointerId);
                    evt.StopPropagation();
                    return;
                }

                var hitEdge = HitTestEdge(evt.localPosition);
                if (hitEdge != null)
                {
                    SelectEdge(hitEdge);
                    evt.StopPropagation();
                    return;
                }

                ClearSelection();
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (_isPanning)
            {
                Vector2 delta = (Vector2)evt.localPosition - _lastPointerLocal;
                _lastPointerLocal = evt.localPosition;
                _panOffset += delta;
                ApplyViewportTransform();
                return;
            }

            Vector2 canvasPos = ViewportToCanvas(evt.localPosition);

            if (_isMakingTransition)
            {
                _pendingMouseCanvas = canvasPos;
                MarkDirtyRepaint();
                return;
            }

            if (!string.IsNullOrEmpty(_draggingNodeId) && _nodes.TryGetValue(_draggingNodeId, out var node))
            {
                Vector2 delta = canvasPos - _dragPointerStartCanvas;
                if (!_nodeMoved && delta.sqrMagnitude > 2f)
                {
                    Undo.RecordObject(_graph, "Move Behaviour Node");
                    _nodeMoved = true;
                }

                if (_nodeMoved)
                {
                    Vector2 newPos = _dragNodeStartPos + delta;
                    node.SetPosition(newPos);
                    node.Element.style.left = newPos.x;
                    node.Element.style.top = newPos.y;
                    _edgesDirty = true;
                    MarkDirtyRepaint();
                }
            }
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_isPanning)
            {
                _isPanning = false;
                if (this.HasPointerCapture(evt.pointerId))
                    this.ReleasePointer(evt.pointerId);
                return;
            }

            if (!string.IsNullOrEmpty(_draggingNodeId))
            {
                if (_nodeMoved)
                    BehaviourGraphOperations.NotifyModified(_graph);
                _draggingNodeId = null;
                _nodeMoved = false;
                if (this.HasPointerCapture(evt.pointerId))
                    this.ReleasePointer(evt.pointerId);
            }
        }

        private void OnWheel(WheelEvent evt)
        {
            float zoomFactor = evt.delta.y > 0 ? 0.9f : 1.1f;
            float nextZoom = Mathf.Clamp(_zoom * zoomFactor, MinZoom, MaxZoom);
            if (Mathf.Approximately(nextZoom, _zoom)) return;

            Vector2 mouseLocal = evt.localMousePosition;
            Vector2 canvasBefore = (mouseLocal - _panOffset) / _zoom;
            _zoom = nextZoom;
            _panOffset = mouseLocal - canvasBefore * _zoom;
            ApplyViewportTransform();
            evt.StopPropagation();
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Escape && _isMakingTransition)
            {
                CancelMakeTransition();
                evt.StopPropagation();
                return;
            }

            if (evt.keyCode == KeyCode.F)
            {
                FrameAll();
                evt.StopPropagation();
                return;
            }

            if (evt.keyCode == KeyCode.Delete || evt.keyCode == KeyCode.Backspace)
            {
                DeleteCurrentSelection();
                evt.StopPropagation();
            }
        }

        private void OnCanvasContextClick(ContextClickEvent evt)
        {
            if (_graph == null || _machine == null) return;
            if (_isMakingTransition)
            {
                CancelMakeTransition();
                evt.StopPropagation();
                return;
            }

            Vector2 canvasPos = ViewportToCanvas(evt.localMousePosition);
            var hitNode = HitTestNode(canvasPos);
            if (hitNode != null)
            {
                ShowNodeContextMenu(hitNode);
                evt.StopPropagation();
                return;
            }

            var hitEdge = HitTestEdge(evt.localMousePosition);
            if (hitEdge != null)
            {
                SelectEdge(hitEdge);
                var edgeMenu = new GenericMenu();
                foreach (var t in hitEdge.Transitions)
                {
                    var captured = t;
                    edgeMenu.AddItem(new GUIContent($"Delete Transition ({captured.id[..6]})"), false, () =>
                    {
                        _selection.Kind = GraphSelectionKind.None;
                        _selection.NodeId = string.Empty;
                        _selection.SelectedTransitionId = string.Empty;
                        BehaviourGraphOperations.RemoveTransition(_graph, captured.id);
                    });
                }
                edgeMenu.ShowAsContext();
                evt.StopPropagation();
                return;
            }

            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Create State"), false, () =>
            {
                _selection.Kind = GraphSelectionKind.State;
                _selection.MachineId = _machine.id;
                var created = BehaviourGraphOperations.AddState(_graph, _machine.id, "New State", canvasPos);
                _selection.NodeId = created.id;
                UpdateSelectionVisuals();
                OnSelectionChanged?.Invoke(_selection);
            });
            menu.AddItem(new GUIContent("Create Sub-State Machine"), false, () =>
            {
                _selection.Kind = GraphSelectionKind.SubStateMachine;
                _selection.MachineId = _machine.id;
                var created = BehaviourGraphOperations.AddSubStateMachine(_graph, _machine.id, "New Sub-StateMachine", canvasPos);
                _selection.NodeId = created.id;
                UpdateSelectionVisuals();
                OnSelectionChanged?.Invoke(_selection);
            });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Auto Layout"), false, () =>
            {
                BehaviourGraphOperations.AutoLayoutMachine(_graph, _machine.id);
            });
            menu.ShowAsContext();
            evt.StopPropagation();
        }

        private void ShowNodeContextMenu(NodeVisual node)
        {
            var menu = new GenericMenu();

            switch (node.KindTag)
            {
                case "State":
                    menu.AddItem(new GUIContent("Make Transition"), false, () => BeginMakeTransition(TransitionSourceKind.State, node.Id));
                    menu.AddItem(new GUIContent("Set as Default State"), false, () =>
                    {
                        BehaviourGraphOperations.SetDefaultState(_graph, _machine.id, node.Id);
                    });
                    menu.AddSeparator("");
                    menu.AddItem(new GUIContent("Delete State"), false, () =>
                    {
                        _selection.Kind = GraphSelectionKind.None;
                        _selection.NodeId = string.Empty;
                        _selection.SelectedTransitionId = string.Empty;
                        BehaviourGraphOperations.RemoveState(_graph, _machine.id, node.Id);
                    });
                    break;

                case "Sub":
                    menu.AddItem(new GUIContent("Open Sub-State Machine"), false, () => OnOpenSubMachine?.Invoke(node.Id));
                    menu.AddItem(new GUIContent("Make Transition"), false, () => BeginMakeTransition(TransitionSourceKind.SubStateMachineExit, node.Id));
                    menu.AddItem(new GUIContent("Set as Default Target"), false, () =>
                    {
                        BehaviourGraphOperations.SetDefaultState(_graph, _machine.id, node.Id);
                    });
                    menu.AddSeparator("");
                    menu.AddItem(new GUIContent("Delete Sub-State Machine"), false, () =>
                    {
                        _selection.Kind = GraphSelectionKind.None;
                        _selection.NodeId = string.Empty;
                        _selection.SelectedTransitionId = string.Empty;
                        BehaviourGraphOperations.RemoveSubStateMachine(_graph, _machine.id, node.Id);
                    });
                    break;

                case "Entry":
                    menu.AddItem(new GUIContent("Make Transition"), false, () => BeginMakeTransition(TransitionSourceKind.Entry, string.Empty));
                    break;

                case "Any":
                    menu.AddItem(new GUIContent("Make Transition"), false, () => BeginMakeTransition(TransitionSourceKind.AnyState, string.Empty));
                    break;
            }

            menu.ShowAsContext();
        }

        private void BeginMakeTransition(TransitionSourceKind srcKind, string srcId)
        {
            _isMakingTransition = true;
            _pendingSourceKind = srcKind;
            _pendingSourceId = srcId;
            if (_nodes.TryGetValue(GetSourceKey(srcKind, srcId), out var srcNode))
                _pendingMouseCanvas = srcNode.GetPosition() + srcNode.Size * 0.5f;
            MarkDirtyRepaint();
        }

        private void CancelMakeTransition()
        {
            _isMakingTransition = false;
            MarkDirtyRepaint();
        }

        private void CompleteMakeTransitionAt(Vector2 canvasPos)
        {
            var target = HitTestNode(canvasPos);
            _isMakingTransition = false;
            MarkDirtyRepaint();

            if (target == null) return;
            if (target.KindTag == "Entry" || target.KindTag == "Any") return;

            if (target.KindTag == "Up")
            {
                ShowParentStatePicker(_pendingSourceKind, _pendingSourceId);
                return;
            }

            TransitionTargetKind targetKind = target.KindTag switch
            {
                "State" => TransitionTargetKind.State,
                "Sub" => TransitionTargetKind.SubStateMachine,
                "Exit" => TransitionTargetKind.Exit,
                _ => TransitionTargetKind.State
            };

            if (_pendingSourceKind == TransitionSourceKind.State && targetKind == TransitionTargetKind.State && target.Id == _pendingSourceId)
                return;
            if (_pendingSourceKind == TransitionSourceKind.AnyState && targetKind == TransitionTargetKind.Exit)
                return;

            var created = BehaviourGraphOperations.AddTransition(
                _graph,
                _machine.id,
                _pendingSourceKind,
                _pendingSourceId,
                targetKind,
                targetKind == TransitionTargetKind.Exit ? string.Empty : target.Id);

            _selection.Kind = GraphSelectionKind.TransitionGroup;
            _selection.MachineId = _machine.id;
            _selection.SourceKind = _pendingSourceKind;
            _selection.SourceId = _pendingSourceId;
            _selection.TargetKind = targetKind;
            _selection.TargetId = created.targetId;
            _selection.SelectedTransitionId = created.id;

            OnSelectionChanged?.Invoke(_selection);
        }

        private void ShowParentStatePicker(TransitionSourceKind srcKind, string srcId)
        {
            var parent = _graph.FindMachine(_machine.parentMachineId);
            if (parent == null) return;

            var menu = new GenericMenu();
            if (parent.states.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent("Parent has no states"));
            }
            else
            {
                foreach (var s in parent.states)
                {
                    if (s == null) continue;
                    var captured = s;
                    menu.AddItem(new GUIContent($"States/{captured.name}"), false, () =>
                    {
                        var created = BehaviourGraphOperations.AddTransition(
                            _graph,
                            _machine.id,
                            srcKind,
                            srcId,
                            TransitionTargetKind.ParentState,
                            captured.id);

                        _selection.Kind = GraphSelectionKind.TransitionGroup;
                        _selection.MachineId = _machine.id;
                        _selection.SourceKind = srcKind;
                        _selection.SourceId = srcId;
                        _selection.TargetKind = TransitionTargetKind.ParentState;
                        _selection.TargetId = captured.id;
                        _selection.SelectedTransitionId = created.id;

                        OnSelectionChanged?.Invoke(_selection);
                    });
                }
            }
            menu.ShowAsContext();
        }

        private void SelectNode(NodeVisual node)
        {
            var nextKind = node.KindTag switch
            {
                "State" => GraphSelectionKind.State,
                "Sub" => GraphSelectionKind.SubStateMachine,
                "Entry" => GraphSelectionKind.Entry,
                "Any" => GraphSelectionKind.AnyState,
                _ => GraphSelectionKind.None
            };

            if (_selection.Kind == nextKind && _selection.MachineId == _machine.id && _selection.NodeId == node.Id)
                return;

            _selection.MachineId = _machine.id;
            _selection.NodeId = node.Id;
            _selection.Kind = nextKind;
            UpdateSelectionVisuals();
            OnSelectionChanged?.Invoke(_selection);
        }

        private void SelectEdge(RenderedEdge edge)
        {
            _selection.Kind = GraphSelectionKind.TransitionGroup;
            _selection.MachineId = _machine.id;
            _selection.SourceKind = edge.SourceKind;
            _selection.SourceId = edge.SourceId;
            _selection.TargetKind = edge.TargetKind;
            _selection.TargetId = edge.TargetId;
            _selection.SelectedTransitionId = edge.Transitions.Count > 0 ? edge.Transitions[0].id : string.Empty;
            UpdateSelectionVisuals();
            MarkDirtyRepaint();
            OnSelectionChanged?.Invoke(_selection);
        }

        private void ClearSelection()
        {
            _selection.Kind = GraphSelectionKind.None;
            _selection.NodeId = string.Empty;
            _selection.SelectedTransitionId = string.Empty;
            UpdateSelectionVisuals();
            MarkDirtyRepaint();
            OnSelectionChanged?.Invoke(_selection);
        }

        private void DeleteCurrentSelection()
        {
            if (_graph == null || _machine == null) return;

            if (_selection.Kind == GraphSelectionKind.State && !string.IsNullOrEmpty(_selection.NodeId))
            {
                string id = _selection.NodeId;
                _selection.Kind = GraphSelectionKind.None;
                _selection.NodeId = string.Empty;
                _selection.SelectedTransitionId = string.Empty;
                BehaviourGraphOperations.RemoveState(_graph, _machine.id, id);
            }
            else if (_selection.Kind == GraphSelectionKind.SubStateMachine && !string.IsNullOrEmpty(_selection.NodeId))
            {
                string id = _selection.NodeId;
                _selection.Kind = GraphSelectionKind.None;
                _selection.NodeId = string.Empty;
                _selection.SelectedTransitionId = string.Empty;
                BehaviourGraphOperations.RemoveSubStateMachine(_graph, _machine.id, id);
            }
            else if (_selection.Kind == GraphSelectionKind.TransitionGroup && !string.IsNullOrEmpty(_selection.SelectedTransitionId))
            {
                string id = _selection.SelectedTransitionId;
                _selection.Kind = GraphSelectionKind.None;
                _selection.NodeId = string.Empty;
                _selection.SelectedTransitionId = string.Empty;
                BehaviourGraphOperations.RemoveTransition(_graph, id);
            }
        }

        private void UpdateSelectionVisuals()
        {
            foreach (var kvp in _nodes)
            {
                var node = kvp.Value;
                bool selected =
                    (_selection.Kind == GraphSelectionKind.State && node.KindTag == "State" && node.Id == _selection.NodeId) ||
                    (_selection.Kind == GraphSelectionKind.SubStateMachine && node.KindTag == "Sub" && node.Id == _selection.NodeId) ||
                    (_selection.Kind == GraphSelectionKind.Entry && node.KindTag == "Entry") ||
                    (_selection.Kind == GraphSelectionKind.AnyState && node.KindTag == "Any");

                Color c = selected
                    ? new Color(0.32f, 0.7f, 1f)
                    : (node.KindTag == "Sub" ? new Color(0.45f, 0.82f, 0.95f) : new Color(0.08f, 0.08f, 0.09f));

                node.Element.style.borderTopColor = selected ? c : new Color(0.08f, 0.08f, 0.09f);
                node.Element.style.borderBottomColor = selected ? c : new Color(0.08f, 0.08f, 0.09f);
                node.Element.style.borderLeftColor = c;
                node.Element.style.borderRightColor = c;
            }
        }

        private void ApplyNodeRuntimeHighlight(NodeVisual node, bool isActive, float progress)
        {
            if (node.ProgressFill?.parent != null)
            {
                node.ProgressFill.parent.style.display = isActive ? DisplayStyle.Flex : DisplayStyle.None;
                node.ProgressFill.style.width = Length.Percent(Mathf.Clamp01(progress) * 100f);
            }

            if (isActive)
            {
                Color glow = new Color(0.24f, 0.85f, 0.96f);
                node.Element.style.borderTopColor = glow;
                node.Element.style.borderBottomColor = glow;
                node.Element.style.borderLeftColor = glow;
                node.Element.style.borderRightColor = glow;
            }
        }

        private float ComputeActiveStateProgress()
        {
            if (_runtime == null) return 0f;
            var actions = _runtime.GetActiveRuntimeActions();
            for (int i = 0; i < actions.Count; i++)
            {
                if (actions[i] is WaitAction wait)
                    return wait.Progress;
            }
            return _runtime.AreActiveActionsComplete() ? 1f : Mathf.Repeat(_runtime.StateElapsedTime * 0.5f, 1f);
        }

        private NodeVisual HitTestNode(Vector2 canvasPos)
        {
            NodeVisual result = null;
            foreach (var node in _nodes.Values)
            {
                Vector2 p = node.GetPosition();
                var rect = new Rect(p, node.Size);
                if (rect.Contains(canvasPos))
                    result = node;
            }
            return result;
        }

        private RenderedEdge HitTestEdge(Vector2 localViewportPos)
        {
            RenderedEdge best = null;
            float bestDist = EdgeHitDistance;

            foreach (var edge in _edges)
            {
                Vector2 a = CanvasToViewport(edge.StartCanvas);
                Vector2 b = CanvasToViewport(edge.EndCanvas);
                float d = DistancePointToSegment(localViewportPos, a, b);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = edge;
                }
            }
            return best;
        }

        private void ApplyViewportTransform()
        {
            _viewport.style.translate = new Translate(_panOffset.x, _panOffset.y);
            _viewport.style.scale = new Scale(new Vector2(_zoom, _zoom));
            MarkDirtyRepaint();
        }

        private Vector2 ViewportToCanvas(Vector2 localPos) => (localPos - _panOffset) / _zoom;
        private Vector2 CanvasToViewport(Vector2 canvasPos) => canvasPos * _zoom + _panOffset;

        private static string GetSourceKey(TransitionSourceKind kind, string id) => kind switch
        {
            TransitionSourceKind.Entry => "Entry",
            TransitionSourceKind.AnyState => "AnyState",
            _ => id
        };

        private static Vector2 ClipLineToRect(Vector2 inside, Vector2 outside, Vector2 rectPos, Vector2 rectSize)
        {
            Vector2 dir = outside - inside;
            if (dir.sqrMagnitude < 0.0001f) return inside;

            float halfW = rectSize.x * 0.5f;
            float halfH = rectSize.y * 0.5f;
            Vector2 center = rectPos + new Vector2(halfW, halfH);

            float dx = Mathf.Abs(dir.x);
            float dy = Mathf.Abs(dir.y);
            float tx = dx > 0.0001f ? halfW / dx : float.MaxValue;
            float ty = dy > 0.0001f ? halfH / dy : float.MaxValue;
            float t = Mathf.Min(tx, ty);

            Vector2 offset = inside - center;
            return center + offset * 0.5f + dir * t;
        }

        private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.0001f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
