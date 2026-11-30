using System;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    internal enum Notice
    {
        OrdersRefreshed, BountyReady, MerchantUpgraded
    }

    public partial class Plugin
    {
        private const string CoinSound = "sfx_coins_placed";
        private const string UpgradeSound = "sfx_build_hammer_wood";
        private const string FallbackSound = "sfx_gui_craftitem_end";

        private string _eventTitle;
        private string _eventDetail;
        private float _eventUntil;

        private void PushNotice(Notice notice, string detail, float seconds)
        {
            string sound;
            switch (notice)
            {
                case Notice.OrdersRefreshed:
                    _eventTitle = "ORDERS REFRESHED";
                    sound = CoinSound;
                    break;
                case Notice.BountyReady:
                    _eventTitle = "BOUNTY READY";
                    sound = CoinSound;
                    break;
                case Notice.MerchantUpgraded:
                    _eventTitle = "MERCHANT UPGRADED";
                    sound = UpgradeSound;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(notice));
            }
            _eventDetail = detail;
            _eventUntil = Time.unscaledTime + seconds;
            PlayMerchantSound(sound);
        }

        // Uses the game's ZSFX audio clip without adding a hard UnityEngine.AudioModule build dependency.
        private static void PlayMerchantSound(string prefabName)
        {
            try
            {
                if (ZNetScene.instance == null || Player.m_localPlayer == null)
                    return;
                // Existing-game fallbacks, all checked against the supplied prefab registry.
                string[] candidates = { prefabName, CoinSound, FallbackSound };
                foreach (string candidate in candidates)
                {
                    GameObject prefab = ZNetScene.instance.GetPrefab(candidate);
                    if (prefab == null)
                        continue;
                    Component sfx = prefab.GetComponentInChildren<ZSFX>(true);
                    if (sfx == null)
                        continue;
                    var field = sfx.GetType().GetField("m_audioClips", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    Array clips = field == null ? null : field.GetValue(sfx) as Array;
                    if (clips == null || clips.Length == 0)
                        continue;
                    Type audio = Type.GetType("UnityEngine.AudioSource, UnityEngine.AudioModule");
                    if (audio == null)
                    {
                        Log.LogWarning(Diagnostics.Message(Diagnostic.AudioModuleUnavailable));
                        return;
                    }
                    var play = audio.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                        .FirstOrDefault(m => m.Name == "PlayClipAtPoint" && m.GetParameters().Length == 3);
                    if (play == null)
                    {
                        Log.LogWarning(Diagnostics.Message(Diagnostic.AudioPlaybackUnavailable));
                        return;
                    }
                    play.Invoke(null, new object[] { clips.GetValue(0), Player.m_localPlayer.transform.position, 0.35f });
                    return;
                }
                Log.LogWarning(Diagnostics.Message(Diagnostic.NotificationSoundMissing, prefabName));
            }
            catch (Exception e) { Log.LogWarning(Diagnostics.Message(Diagnostic.NotificationSoundFailed, e)); }
        }



    }
}
