using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        private static bool ShiftHeld => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    }
}