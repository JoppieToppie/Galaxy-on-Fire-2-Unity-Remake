using UnityEngine.UIElements;

namespace Unity.Netcode.Editor
{
    /// <summary>A field with a foldout arrow in front of it that shows extra controls for that field underneath.</summary>
    class ExpandableField : Foldout
    {
        const string k_UssClassName = "ghost-object-expandable-field";
        const string k_HeaderUssClassName = k_UssClassName + "__header";

        /// <summary>The field shown next to the foldout arrow.</summary>
        internal VisualElement headerField { get; }

        internal ExpandableField(VisualElement headerField, string viewDataKey)
        {
            this.headerField = headerField;
            this.viewDataKey = viewDataKey;
            value = false;
            AddToClassList(k_UssClassName);

            // Kept out of the toggle: the theme styles every text element inside a foldout toggle, which would offset the field.
            var header = new VisualElement();
            header.AddToClassList(k_HeaderUssClassName);
            header.Add(headerField);
            hierarchy.Insert(hierarchy.IndexOf(this.Q<Toggle>(className: toggleUssClassName)) + 1, header);

            var label = headerField.Q<Label>(className: BaseField<int>.labelUssClassName);
            label?.RegisterCallback<ClickEvent>(evt =>
            {
                value = !value;
                evt.StopPropagation();
            });
        }
    }
}
