// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using SolidSprite.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace SolidSprite.Editor
{
    [CustomPropertyDrawer(typeof(ExtrusionSettings))]
    [CustomPropertyDrawer(typeof(ContourAndReliefSettings))]
    [CustomPropertyDrawer(typeof(MaterialAndBakeSettings))]
    public sealed class GroupedSettingsDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var container = new VisualElement();
            SerializedProperty iter = property.Copy();
            SerializedProperty end = iter.GetEndProperty();

            if (!iter.NextVisible(true))
            {
                return container;
            }

            do
            {
                if (SerializedProperty.EqualContents(iter, end))
                {
                    break;
                }

                SerializedProperty child = property.FindPropertyRelative(iter.name);
                if (child != null)
                {
                    container.Add(new PropertyField(child));
                }
            }
            while (iter.NextVisible(false));

            return container;
        }
    }
}
#endif
