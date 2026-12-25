using UnityEditor;
using UnityEngine;

namespace Unity.Netcode.Editor
{
    /// <summary>
    /// Marks the deprecated <see cref="PredictionLoopUpdateMode"/> fields as such in the inspector, which <see cref="InspectorNameAttribute"/> can't do for fields.
    /// </summary>
#pragma warning disable CS0618 // Draws the deprecated type on purpose.
    [CustomPropertyDrawer(typeof(PredictionLoopUpdateMode))]
    internal class PredictionLoopUpdateModeDrawer : PropertyDrawer
    {
        /// <inheritdoc/>
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            label = EditorGUI.BeginProperty(position, label, property);
            label.text += " (Deprecated)";
            EditorGUI.BeginChangeCheck();
            var value = (PredictionLoopUpdateMode)EditorGUI.EnumPopup(position, label, (PredictionLoopUpdateMode)property.intValue);
            if (EditorGUI.EndChangeCheck())
                property.intValue = (int)value;
            EditorGUI.EndProperty();
        }
    }
#pragma warning restore CS0618
}
