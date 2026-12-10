using ValeriusUI;
using static ValeriusUI.UI;
using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        // Creates a dialog and blocks input on the merchant page behind it.
        private Transform AddModal(Transform root, string title, Rect rect, bool leftAlignedTitle = false)
        {
            float rootWidth = _nativeRoot != null ? _nativeRoot.GetComponent<RectTransform>().sizeDelta.x : 880f;
            float rootHeight = _nativeRoot != null ? _nativeRoot.GetComponent<RectTransform>().sizeDelta.y : 670f;
            Transform parent = root;
            rect.y = (rootHeight - rect.height) / 2f - 10f;
            if (!IsMailbox)
            {
                GameObject shade = AddContainer(root, new Rect((860f - rootWidth) / 2f, -10, rootWidth, rootHeight), false);
                Image overlay = shade.AddComponent<Image>();
                overlay.color = NativeModalShade;
                overlay.raycastTarget = true; // Prevent interaction with the underlying merchant controls.
                parent = shade.transform;
                rect.x -= (860f - rootWidth) / 2f;
                rect.y += 10f;
            }
            GameObject panel = GUIManager.Instance.CreateWoodpanel(parent,
                new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero,
                rect.width, rect.height, false);
            panel.name = "Economy_Modal";
            SetRect(panel, rect);
            AddText(panel.transform, new Rect(20, 9, rect.width - (leftAlignedTitle ? 280f : 40f), 49), title, 25, true,
                NativeHeadingColor, leftAlignedTitle ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            if (!leftAlignedTitle)
            {
                AddDivider(panel.transform, 22, 53, rect.width - 44);
            }

            return panel.transform;
        }

        private const float NativeDialogBottomPadding = 27f;
        private const float NativeDialogButtonHeight = 40f;
        private const float NativeDialogContentGap = 14f;
        private const float NativeDialogFooterHeight = NativeDialogBottomPadding + NativeDialogButtonHeight + NativeDialogContentGap;

        private Button NativeDialogSingleAction(Transform modal, float width, float height, Action action, string label = "Confirm")
        {
            const float buttonWidth = 240f;
            return AddPrimaryButton(modal, new Rect((width - buttonWidth) / 2f,
                height - NativeDialogBottomPadding - NativeDialogButtonHeight, buttonWidth, NativeDialogButtonHeight), label, action);
        }

        private Button NativeDialogActions(Transform modal, float width, float height, Action cancel, Action execute,
            bool enabled = true, string confirm = "Confirm")
        {
            float buttonWidth = (width - 60f) / 2f;
            float buttonY = height - NativeDialogBottomPadding - NativeDialogButtonHeight;
            AddButton(modal, new Rect(20, buttonY, buttonWidth, NativeDialogButtonHeight), "Cancel", cancel);
            return AddPrimaryButton(modal, new Rect(40 + buttonWidth, buttonY, buttonWidth, NativeDialogButtonHeight), confirm, execute, enabled);
        }
    }
}
