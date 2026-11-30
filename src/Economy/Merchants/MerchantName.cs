using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    internal sealed class MerchantName : MonoBehaviour
    {
        private const float DisplayRange = 15f;
        private const float SpeechSeconds = 4.5f;
        private const float RefreshSeconds = .25f;
        private const float HeadPadding = .25f;
        private static readonly HashSet<MerchantName> Names = new HashSet<MerchantName>();
        private static float _nextRefresh;
        private static Chat _chat;
        private Chat.NpcText _label;
        private string _title;
        private string _speech;
        private float _speechEnds;
        private Vector3 _offset;

        internal void Initialize(string title, float height)
        {
            _title = title;
            _offset = Vector3.up * (height + HeadPadding);
        }

        internal void Speak(string line)
        {
            _speech = line;
            _speechEnds = Time.time + SpeechSeconds;
            RefreshText();
        }

        internal void ClearSpeech()
        {
            _speech = null;
            _speechEnds = 0f;
            RefreshText();
        }

        private void OnEnable() => Names.Add(this);

        private void OnDisable()
        {
            Names.Remove(this);
            if (_label != null && Chat.instance != null)
                Chat.instance.ClearNpcText(gameObject);
            _label = null;
            _speech = null;
        }

        private void RefreshText()
        {
            if (_label == null || _label.m_gui == null)
                return;
            _label.m_topic = _speech == null ? string.Empty : _title;
            _label.m_text = _speech ?? NameText();
            _label.UpdateText();
        }

        private string NameText() => "<color=orange>" + _title + "</color>";

        private void Refresh(Chat chat, List<Chat.NpcText> labels, Vector3 camera)
        {
            if (string.IsNullOrEmpty(_title))
                return;
            if (_label != null && !labels.Contains(_label))
                _label = null;
            if (_speech != null && Time.time >= _speechEnds)
                ClearSpeech();
            if (_label != null || (camera - transform.position - _offset).sqrMagnitude > DisplayRange * DisplayRange)
                return;

            // Native NPC text manages screen positioning, visibility and distance culling.
            string topic = _speech == null ? string.Empty : _title;
            chat.SetNpcText(gameObject, _offset, DisplayRange, 0f, topic, _speech ?? NameText(), false);
            foreach (Chat.NpcText label in labels)
            {
                if (label.m_go != gameObject)
                    continue;
                _label = label;
                break;
            }
        }

        [HarmonyPatch(typeof(Chat), "UpdateNpcTexts")]
        private static class UpdateNames
        {
            private static void Prefix(Chat __instance, List<Chat.NpcText> ___m_npcTexts)
            {
                if (Names.Count == 0 || Player.m_localPlayer == null || Hud.instance == null || Hud.instance.m_userHidden)
                    return;
                if (_chat != __instance)
                {
                    _chat = __instance;
                    _nextRefresh = 0f;
                }
                if (Time.unscaledTime < _nextRefresh)
                    return;
                _nextRefresh = Time.unscaledTime + RefreshSeconds;
                Camera camera = Utils.GetMainCamera();
                if (camera == null)
                    return;
                foreach (MerchantName name in Names)
                    if (name != null)
                        name.Refresh(__instance, ___m_npcTexts, camera.transform.position);
            }
        }
    }
}
