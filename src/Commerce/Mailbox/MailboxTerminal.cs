using UnityEngine;

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;

    public sealed class MailboxTerminal : MonoBehaviour, Hoverable, Interactable
    {
        private const float FlightTimeout = 10f;
        private const float PickupPause = .6f;
        private GameObject _bird;
        private float _nextCheck;
        private float _departure;
        private bool _departureTriggered;
        private bool _pickupArrival;
        private float _pickupLanded;
        private Animator _animator;
        private ZNetView _view;
        private static float _nextBirdLookup;
        private static GameObject _birdSource;
        private static readonly HashSet<MailboxTerminal> Terminals = new HashSet<MailboxTerminal>();
        private static MailboxTerminal _active;

        public string GetHoverName() => "Munin Mailbox";
        public float GetHoverOffset() => 0f;
        public string GetHoverText() => GetHoverName() + "\n[<color=yellow><b>E</b></color>] to interact";
        public bool Interact(Humanoid character, bool hold, bool alt)
        {
            if (hold || !(character is Player) || character != Player.m_localPlayer)
            {

                return false;
            }

            Plugin.OpenMailbox(transform);
            return true;
        }
        public bool UseItem(Humanoid character, ItemDrop.ItemData item) => false;
        private void Awake() => _view = GetComponent<ZNetView>();

        private void OnEnable() => Terminals.Add(this);

        private bool Nearby(Player player) => player != null && isActiveAndEnabled && _view != null && _view.IsValid() &&
            (player.transform.position - transform.position).sqrMagnitude <= 25f * 25f;

        private static MailboxTerminal Nearest(Player player)
        {
            if (player == null)
            {

                return null;
            }

            MailboxTerminal nearest = null;
            float nearestDistance = float.PositiveInfinity;
            Vector3 position = player.transform.position;
            foreach (MailboxTerminal terminal in Terminals)
            {
                if (terminal == null || !terminal.Nearby(player))
                {
                    continue;
                }

                float distance = (terminal.transform.position - position).sqrMagnitude;
                if (distance >= nearestDistance)
                {
                    continue;
                }

                nearest = terminal;
                nearestDistance = distance;
            }
            return nearest;
        }

        internal static void Dispatch()
        {
            Plugin plugin = Plugin.Instance;
            if (plugin == null)
            {
                return;
            }

            plugin.MailPresence.Dispatch();
            Player player = Player.m_localPlayer;
            if (_active != null && !_active.Nearby(player))
            {
                _active.RemoveBird();
            }

            MailboxTerminal terminal = _active != null ? _active : Nearest(player);
            if (terminal == null)
            {
                return;
            }

            if (terminal._bird == null)
            {
                if (!terminal.CreateBird(true))
                {
                    return;
                }

                terminal._pickupArrival = true;
            }
            if (terminal._departure == 0f)
            {
                terminal._departure = Time.time + FlightTimeout;
            }
        }

        private void Update()
        {
            Player player = Player.m_localPlayer;
            Plugin plugin = Plugin.Instance;
            if (plugin == null || !Nearby(player))
            {
                RemoveBird();
                return;
            }
            if (_departure > 0f)
            {
                UpdateDeparture();
                return;
            }
            if (Time.time < _nextCheck)
            {
                return;
            }

            _nextCheck = Time.time + .5f;
            MailPresence presence = plugin.MailPresence;
            if (!presence.ShouldShow)
            {
                if (_bird != null && _departure == 0f)
                {
                    _departure = Time.time + FlightTimeout;
                }

                return;
            }
            if (_active != null && _active != this)
            {
                if (_active.Nearby(player))
                {
                    return;
                }

                _active.RemoveBird();
            }
            if (_bird != null)
            {
                if (presence.ArrivalPending)
                {
                    presence.MarkShown();
                }

                return;
            }
            if (Nearest(player) != this)
            {
                return;
            }

            bool fly = presence.ArrivalPending;
            if (CreateBird(fly) && fly)
            {
                presence.MarkShown();
            }
        }

        private void UpdateDeparture()
        {
            if (_bird == null || _animator == null || Time.time >= _departure)
            {
                RemoveBird();
                return;
            }
            if (!_animator.isInitialized)
            {
                return;
            }

            var state = _animator.GetCurrentAnimatorStateInfo(0);
            if (!_departureTriggered)
            {
                // Let the raven land before it can leave.
                if (!state.IsTag("visible") || _animator.IsInTransition(0))
                {
                    return;
                }

                if (_pickupArrival)
                {
                    if (_pickupLanded == 0f)
                    {
                        _pickupLanded = Time.time + PickupPause;
                    }

                    if (Time.time < _pickupLanded)
                    {
                        return;
                    }
                }
                _animator.SetTrigger("flyaway");
                _departureTriggered = true;
                _departure = Time.time + FlightTimeout;
            }
            else if (state.IsTag("away") && !_animator.IsInTransition(0))
            {
                RemoveBird();
            }
        }

        private bool CreateBird(bool fly)
        {
            if (ZNetScene.instance == null)
            {
                return false;
            }

            if (_birdSource == null && Time.unscaledTime >= _nextBirdLookup)
            {
                _nextBirdLookup = Time.unscaledTime + 10f;
                _birdSource = Resources.FindObjectsOfTypeAll<Raven>()
                    .Where(raven => raven != null && raven.m_isMunin && raven.m_visual != null)
                    .Select(raven => raven.m_visual)
                    .FirstOrDefault(visual => visual.GetComponentInChildren<Animator>(true) != null &&
                        visual.GetComponentInChildren<Renderer>(true) != null);
            }
            GameObject prefab = _birdSource;
            if (prefab == null)
            {

                return false;
            }

            var holder = new GameObject("LocalMailBird");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            holder.transform.localPosition = transform.Find("MuninPerch").localPosition;
            GameObject visual = Instantiate(prefab, holder.transform, false);
            visual.transform.localPosition = Vector3.zero;
            foreach (MonoBehaviour behaviour in visual.GetComponentsInChildren<MonoBehaviour>(true))
            {

                if (behaviour != null)
                {
                    DestroyImmediate(behaviour);
                }
            }

            foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
            {
                DestroyImmediate(collider);
            }

            foreach (Rigidbody body in visual.GetComponentsInChildren<Rigidbody>(true))
            {
                DestroyImmediate(body);
            }

            visual.SetActive(true);
            holder.transform.localRotation = Quaternion.identity;
            holder.SetActive(true);
            _animator = visual.GetComponentInChildren<Animator>();
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null)
            {
                Destroy(holder);
                _animator = null;
                return false;
            }
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _animator.SetTrigger(fly ? "flyin" : "teleportin");
            _bird = holder;
            _active = this;
            _departure = 0f;
            _departureTriggered = false;
            return true;
        }
        private void RemoveBird()
        {
            if (_bird != null)
            {
                Destroy(_bird);
            }

            _bird = null;
            _animator = null;
            _departure = 0f;
            _departureTriggered = false;
            _pickupArrival = false;
            _pickupLanded = 0f;
            if (_active == this)
            {
                _active = null;
            }
        }

        private void OnDisable()
        {
            Terminals.Remove(this);
            RemoveBird();
        }

        private void OnDestroy() => OnDisable();
    }
}

namespace ValeriusYAMM
{
    internal static class MailboxUnlock
    {
        internal const string PrefabName = "YAMM_Mailbox";
        internal static bool Available => Plugin.Instance != null && Plugin.Instance.MailboxAvailable;
        private static readonly DevelopmentPieceUnlock Unlock = new DevelopmentPieceUnlock(PrefabName, () => Available);
        internal static void Update() => Unlock.Update();
    }
}
