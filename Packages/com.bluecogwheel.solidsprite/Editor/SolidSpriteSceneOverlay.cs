// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace SolidSprite.Editor
{
    [Overlay(typeof(SceneView), "SolidSprite", defaultDisplay = false)]
    public class SolidSpriteSceneOverlay : Overlay
    {
        public override VisualElement CreatePanelContent()
        {
            var root = new VisualElement();
            root.style.flexDirection = FlexDirection.Row;
            root.style.paddingTop = 2f;
            root.style.paddingBottom = 2f;

            root.Add(new Button(() => SolidSpriteCreationMenus.CreateFromMenu(new MenuCommand(Selection.activeGameObject)))
            {
                text = "+ SolidSprite",
                tooltip = "Create a new SolidSprite object in the Scene"
            });

            root.Add(new Button(SolidSpriteStudioWindow.ShowWindow)
            {
                text = "Studio",
                tooltip = "Open SolidSprite Studio window"
            });

            root.Add(new Button(AssetBaker.BakeSelectionBatch)
            {
                text = "Bake",
                tooltip = "Bake selected SolidSprite objects"
            });

            return root;
        }
    }
}
