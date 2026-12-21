using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BehaviourFSM.Editor
{
    /// <summary>
    /// Searchable category-grouped popup for picking a <see cref="StateAction"/>
    /// or <see cref="TransitionCondition"/> implementation.
    /// </summary>
    public sealed class BehaviourTypeSearchPopup : PopupWindowContent
    {
        private readonly string _title;
        private readonly IReadOnlyList<BehaviourTypeMetadata> _types;
        private readonly Action<Type> _onSelected;

        private string _search = string.Empty;
        private ScrollView _listContainer;

        public BehaviourTypeSearchPopup(
            string title,
            IReadOnlyList<BehaviourTypeMetadata> types,
            Action<Type> onSelected)
        {
            _title = title;
            _types = types;
            _onSelected = onSelected;
        }

        public override Vector2 GetWindowSize() => new(300f, 360f);

        public override void OnOpen()
        {
            var root = editorWindow.rootVisualElement;
            root.style.paddingLeft = 6;
            root.style.paddingRight = 6;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;
            root.style.backgroundColor = new Color(0.18f, 0.18f, 0.19f);

            var header = new Label(_title);
            header.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.style.marginBottom = 4;
            header.style.fontSize = 12;
            root.Add(header);

            var searchField = new ToolbarSearchField();
            searchField.style.width = Length.Percent(100);
            searchField.style.marginBottom = 6;
            searchField.RegisterValueChangedCallback(evt =>
            {
                _search = evt.newValue ?? string.Empty;
                RebuildList();
            });
            root.Add(searchField);

            _listContainer = new ScrollView(ScrollViewMode.Vertical);
            _listContainer.style.flexGrow = 1;
            root.Add(_listContainer);

            RebuildList();
            searchField.schedule.Execute(() => searchField.Focus());
        }

        private void RebuildList()
        {
            _listContainer.Clear();
            string query = _search.Trim();

            var byCategory = new SortedDictionary<string, List<BehaviourTypeMetadata>>(StringComparer.OrdinalIgnoreCase);
            foreach (var meta in _types)
            {
                if (!string.IsNullOrEmpty(query))
                {
                    bool matches = meta.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                        || meta.ShortName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                        || meta.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!matches) continue;
                }

                if (!byCategory.TryGetValue(meta.Category, out var bucket))
                    byCategory[meta.Category] = bucket = new List<BehaviourTypeMetadata>();
                bucket.Add(meta);
            }

            if (byCategory.Count == 0)
            {
                var empty = new Label("No matching types found.");
                empty.style.color = new Color(0.65f, 0.65f, 0.65f);
                empty.style.marginTop = 8;
                _listContainer.Add(empty);
                return;
            }

            foreach (var kvp in byCategory)
            {
                var catLabel = new Label(kvp.Key);
                catLabel.style.fontSize = 10;
                catLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                catLabel.style.color = new Color(0.6f, 0.78f, 0.95f);
                catLabel.style.marginTop = 6;
                catLabel.style.marginBottom = 2;
                _listContainer.Add(catLabel);

                foreach (var meta in kvp.Value)
                {
                    var captured = meta;
                    var btn = new Button(() =>
                    {
                        _onSelected?.Invoke(captured.Type);
                        editorWindow.Close();
                    })
                    {
                        text = captured.DisplayName,
                        tooltip = captured.Description
                    };
                    btn.style.unityTextAlign = TextAnchor.MiddleLeft;
                    btn.style.marginBottom = 2;
                    btn.style.height = 22;
                    _listContainer.Add(btn);
                }
            }
        }
    }
}
