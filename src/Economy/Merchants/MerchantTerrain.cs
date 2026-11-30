using UnityEngine;
using ValeriusLocationGenerator;

namespace ValeriusEconomy
{
    public sealed class MerchantTerrain : MonoBehaviour
    {
        internal const string GeneratedKey = "ValeriusEconomy_GeneratedStall";

        internal static bool TryGround(Vector3 point, out float height) => Generator.TryGround(point, out height);

        private static readonly RaycastHit[] Hits = new RaycastHit[32];
        private static readonly int GroundMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");

        internal static bool TryStandingHeight(Vector3 marker, out float height)
        {
            if (!TryGround(marker, out height))
                return false;
            // Start near the exported feet, not above the roof. Accept raised floors beneath them.
            Vector3 origin = marker;
            origin.y = Mathf.Max(marker.y, height) + 0.35f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits,
                origin.y - height + 0.5f, GroundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                Collider collider = hit.collider;
                if (collider == null || collider.attachedRigidbody != null || hit.normal.y < 0.5f ||
                    collider.GetComponentInParent<MerchantTerminal>() != null)
                    continue;
                height = Mathf.Max(height, hit.point.y);
            }
            return true;
        }
    }
}
