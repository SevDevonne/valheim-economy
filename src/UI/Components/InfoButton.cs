using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {



        internal static Button NativeInfoButton(Transform parent, Rect rect)
        {
            Button button = CreateButton(parent, rect, "", null);
            if (button == null)
            {

                return null;
            }

            Graphic original = button.targetGraphic;
            if (original != null)
            {
                original.enabled = false;
            }

            button.transition = Selectable.Transition.None;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            var disc = (NativeTierDiscGraphic)NativeTierDisc(button.transform, new Rect(0, 0, rect.width, rect.height), NativeInactiveTierColor, true);
            disc.Track = Color.Lerp(NativeProgressTrack, NativeInactiveTierColor, .22f);
            disc.FaceInner = Color.Lerp(NativeInactiveTierColor, Color.white, .14f);
            disc.FaceOuter = Color.Lerp(NativeInactiveTierColor, NativeProgressTrack, .15f);
            disc.raycastTarget = true;
            button.targetGraphic = disc;

            Text caption = AddText(button.transform, new Rect(0, 0, rect.width, rect.height), "i", 15,
                false, NativeButtonText, TextAnchor.MiddleCenter);
            caption.fontStyle = FontStyle.Italic;
            caption.raycastTarget = false;

            var visual = button.gameObject.AddComponent<NativeInfoButtonVisual>();
            visual.Face = disc;
            visual.Caption = caption;
            return button;
        }
    }

    internal sealed class NativeInfoButtonVisual : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal NativeTierDiscGraphic Face;
        internal Text Caption;

        private static readonly Color FaceIdle = new Color(.31f, .25f, .17f, 1f);
        private static readonly Color FaceHover = new Color(.96f, .71f, .30f, 1f);
        private static readonly Color TrackColor = new Color(.16f, .14f, .12f, 1f);
        private static readonly Color RimIdle = new Color(.76f, .61f, .29f, 1f);
        private static readonly Color RimHover = new Color(.94f, .72f, .32f, 1f);
        private static readonly Color TextIdle = new Color(.88f, .85f, .78f, 1f);
        private static readonly Color TextHover = Color.white;

        private void Apply(bool hover)
        {
            if (Face != null)
            {
                Color face = hover ? FaceHover : FaceIdle;
                Face.color = face;
                Face.Track = Color.Lerp(TrackColor, face, .16f);
                Face.Rim = hover ? RimHover : RimIdle;
                Face.FaceInner = Color.Lerp(face, Color.white, hover ? .20f : .14f);
                Face.FaceOuter = Color.Lerp(face, TrackColor, hover ? .22f : .15f);
                Face.SetVerticesDirty();
            }
            if (Caption != null)
            {

                Caption.color = hover ? TextHover : TextIdle;
            }
        }

        public void OnPointerEnter(PointerEventData eventData) => Apply(true);
        public void OnPointerExit(PointerEventData eventData) => Apply(false);
        private void OnDisable() => Apply(false);
        private void Start() => Apply(false);
    }
}