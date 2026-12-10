
using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    public sealed class NativePulseGraphic : MonoBehaviour
    {
        public Graphic Target;
        public Color BaseColor = Color.white;
        public Color PulseColor = Color.white;
        public float Speed = 1.6f;

        private void Update()
        {
            if (Target == null)
            {
                return;
            }

            float t = (Mathf.Sin(Time.unscaledTime * Speed * Mathf.PI * 2f) + 1f) * 0.5f;
            Target.color = Color.Lerp(BaseColor, PulseColor, t);
        }
    }
}