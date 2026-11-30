using System;

namespace ValeriusEconomy
{
    internal enum Diagnostic
    {
        BountyItemUnavailable,
        BountySubmissionInterrupted,
        BountyRewardUnavailable,
        BountyRewardInterrupted,
        RefundDeliveryFailed,
        MerchantIndexUnavailable,
        MailJournalSaveFailed,
        MailJournalUnreadable,
        MailCollectionInterrupted,
        MailJournalCleanupFailed,
        MuninVisualMissing,
        MailboxDiscoveryUnavailable,
        MailboxRecipeRefreshFailed,
        GalleryExportFailed,
        GalleryScreenshotFailed,
        ProgressArtworkFallback,
        BountyWithdrawalDeliveryFailed,
        WithdrawalDeliveryFailed,
        LeaderboardArtworkFallback,
        AudioModuleUnavailable,
        AudioPlaybackUnavailable,
        NotificationSoundMissing,
        NotificationSoundFailed,
        MerchantIdleItemUnavailable,
        MerchantIdleParametersMissing,
        MerchantAppearanceItemUnavailable,
        MerchantStallUnavailable,
        MerchantLocationRejected,
        MerchantLocationRegistrationFailed,
        VanillaSignUnavailable,
        MerchantRegistrationFailed,
        MerchantComponentsMissing,
        PrefabCloneFailed,
        PrefabComponentsMissing,
        HammerRegistrationFailed,
        SignComponentsMissing,
        SignRegistrationFailed,
        ConstructionBlueprintMissing,
        StallPlacementFailed,
        StallPaintFailed,
        TerrainPaintApiMissing,
        StallBlueprintMissing,
        StallBlueprintInvalid,
        StallStructureMissing,
        StallDevelopmentMarkerMissing,
        StallPrefabsUnavailable,
        StallConstructionFailed,
        StallPrefabsMissing,
        StallContentsReturnFailed,
        MerchantVisualFailed,
        MerchantVisualBoundsInvalid,
        CartographyTableMissing,
        PlayerPrefabMissing,
        PlayerVisualSettingsMissing,
        PlayerModelsMissing,
        PlayerRenderersMissing,
        UnexpectedWearRemoved,
        HandshakeSendFailed,
        VersionMismatch,
        HandshakeFailed,
        ConnectionRefused,
        PaymentJournalSaveFailed,
        PaymentReconciliationRequired,
        PaymentJournalUnreadable,
        InventoryMutationInterrupted,
        TransactionRecoveryFailed,
        PaymentJournalCleanupFailed,
        StateWorldMismatch,
        BountyRefundFailed,
        ServerRejection,
        PurchaseAwardFailed,
        BountyAwardFailed,
        MerchantReplyFailed,
        UnknownRoutedPeer,
        AdminModeUnauthorized,
        MerchantRequestFailed,
        ConfigurationMigrationFailed,
        EconomyLoadFailed,
        EconomySaveFailed,
        StateChangeFailed,
        ChangeRefundFailed,
        StateNotificationFailed,
        ShopItemUnavailable,
        PurchaseDeliveryInterrupted,
        TraderMapIconMissing,
        EconomyBackupAvailable,
        EconomyBackupInvalid,
        HostPurchaseReconciliation,
    }

    internal static class Diagnostics
    {
        internal static string Message(Diagnostic diagnostic, params object[] context) =>
            string.Format(Template(diagnostic), context);

        private static string Template(Diagnostic diagnostic)
        {
            switch (diagnostic)
            {
                case Diagnostic.BountyItemUnavailable:
                    return "Contract item not registered in ObjectDB (no substitution): {0} tier {1} {2}";
                case Diagnostic.BountySubmissionInterrupted:
                    return "Partial submission interrupted during item removal; inspect state and inventory.";
                case Diagnostic.BountyRewardUnavailable:
                    return "Cannot deliver reward {0}. Contract retained for recovery.";
                case Diagnostic.BountyRewardInterrupted:
                    return "Reward delivery interrupted: {0}";
                case Diagnostic.RefundDeliveryFailed:
                    return "REFUND DELIVERY FAILURE: {0} x {1}";
                case Diagnostic.MerchantIndexUnavailable:
                    return "Merchant and mailbox ZDO index unavailable; remote merchant interactions disabled.";
                case Diagnostic.MailJournalSaveFailed:
                    return "Mail recovery journal could not be saved: {0}";
                case Diagnostic.MailJournalUnreadable:
                    return "Mail recovery journal unreadable: {0}";
                case Diagnostic.MailCollectionInterrupted:
                    return "Mail collection interrupted. Reconcile journal {0}: {1}";
                case Diagnostic.MailJournalCleanupFailed:
                    return "Mail journal cleanup failed: {0}";
                case Diagnostic.MuninVisualMissing:
                    return "Munin visual not found in the tutorial raven hierarchy. Mail remains accessible.";
                case Diagnostic.MailboxDiscoveryUnavailable:
                    return "Mailbox discovery methods unavailable in this Valheim assembly.";
                case Diagnostic.MailboxRecipeRefreshFailed:
                    return "Mailbox recipe refresh failed: {0}";
                case Diagnostic.GalleryExportFailed:
                    return "Gallery export failed: {0}";
                case Diagnostic.GalleryScreenshotFailed:
                    return "Gallery screenshot failed: {0}";
                case Diagnostic.ProgressArtworkFallback:
                    return "Could not recolour native progress artwork; using amber overlay: {0}";
                case Diagnostic.BountyWithdrawalDeliveryFailed:
                    return "BOUNTY WITHDRAWAL DELIVERY FAILURE: {0}";
                case Diagnostic.WithdrawalDeliveryFailed:
                    return "WITHDRAWAL DELIVERY FAILURE: {0}";
                case Diagnostic.LeaderboardArtworkFallback:
                    return "Could not enhance leaderboard raven contrast; using native artwork: {0}";
                case Diagnostic.AudioModuleUnavailable:
                    return "UnityEngine.AudioModule not available for merchant sounds";
                case Diagnostic.AudioPlaybackUnavailable:
                    return "AudioSource.PlayClipAtPoint overload unavailable";
                case Diagnostic.NotificationSoundMissing:
                    return "No usable merchant notification SFX: {0}";
                case Diagnostic.NotificationSoundFailed:
                    return "Merchant notification sound unavailable: {0}";
                case Diagnostic.MerchantIdleItemUnavailable:
                    return "Merchant idle animation item unavailable: {0}";
                case Diagnostic.MerchantIdleParametersMissing:
                    return "Merchant {0} visual has no weapon idle parameters";
                case Diagnostic.MerchantAppearanceItemUnavailable:
                    return "Merchant appearance item unavailable: {0}";
                case Diagnostic.TraderMapIconMissing:
                    return "Vanilla trader map icon unavailable; merchant map pins cannot be displayed.";
                case Diagnostic.MerchantStallUnavailable:
                    return "Merchant location cannot register before its stall prefab: {0}";
                case Diagnostic.MerchantLocationRejected:
                    return "Merchant location registration rejected: {0}";
                case Diagnostic.MerchantLocationRegistrationFailed:
                    return "Merchant location registration failed: {0}: {1}";
                case Diagnostic.VanillaSignUnavailable:
                    return "Merchant prefabs: vanilla sign prefab unavailable";
                case Diagnostic.MerchantRegistrationFailed:
                    return "Merchant registration failed: {0}";
                case Diagnostic.MerchantComponentsMissing:
                    return "Merchant prefab missing Piece/ZNetView: {0}";
                case Diagnostic.PrefabCloneFailed:
                    return "Unable to clone {0}";
                case Diagnostic.PrefabComponentsMissing:
                    return "{0} missing Piece or ZNetView";
                case Diagnostic.HammerRegistrationFailed:
                    return "Failed to register {0} in Hammer";
                case Diagnostic.SignComponentsMissing:
                    return "{0} piece missing Piece or ZNetView";
                case Diagnostic.SignRegistrationFailed:
                    return "Could not register {0} in Hammer";
                case Diagnostic.ConstructionBlueprintMissing:
                    return "Skipping construction model: missing {0}";
                case Diagnostic.StallPlacementFailed:
                    return "Stall blueprint placement failed for {0}: {1}";
                case Diagnostic.StallPaintFailed:
                    return "Stall terrain paint failed for {0}: {1}";
                case Diagnostic.TerrainPaintApiMissing:
                    return "Terrain paint restoration is unavailable: required TerrainComp members are missing.";
                case Diagnostic.StallBlueprintMissing:
                    return "Stall blueprint not found: {0} (searched ValeriusEconomy/Stalls, PlanBuild/blueprints and assets/Stalls)";
                case Diagnostic.StallBlueprintInvalid:
                    return "Invalid stall blueprint '{0}': {1}";
                case Diagnostic.StallStructureMissing:
                    return "Stall blueprint has no usable structure: {0}";
                case Diagnostic.StallDevelopmentMarkerMissing:
                    return "No development station marker for automatic elevation in {0}";
                case Diagnostic.StallPrefabsUnavailable:
                    return "No registered prefabs found for blueprint '{0}'; first missing prefab: {1}";
                case Diagnostic.StallConstructionFailed:
                    return "Failed to construct stall '{0}': {1}";
                case Diagnostic.StallPrefabsMissing:
                    return "Stall blueprint '{0}' has {1} missing prefabs; first: {2}";
                case Diagnostic.StallContentsReturnFailed:
                    return "Stall machine contents could not be fully returned: {0}";
                case Diagnostic.MerchantVisualFailed:
                    return "Merchant visual {0} failed: {1}";
                case Diagnostic.MerchantVisualBoundsInvalid:
                    return "Merchant {0}{1} replacement renderers invalid/away from placement origin {2}; keeping original sign visible";
                case Diagnostic.CartographyTableMissing:
                    return "Merchant {0}: piece_cartographytable missing from ZNetScene";
                case Diagnostic.PlayerPrefabMissing:
                    return "Merchant {0}: Player prefab unavailable";
                case Diagnostic.PlayerVisualSettingsMissing:
                    return "Merchant {0}: missing Player.Visual, VisEquipment or appearance settings";
                case Diagnostic.PlayerModelsMissing:
                    return "Merchant {0}: cloned Player.Visual has no body/available models";
                case Diagnostic.PlayerRenderersMissing:
                    return "Merchant {0}: Player.Visual has no active renderers";
                case Diagnostic.UnexpectedWearRemoved:
                    return "Removed unexpected runtime WearNTear from economy object: {0}";
                case Diagnostic.HandshakeSendFailed:
                    return "Could not send Economy version handshake: {0}";
                case Diagnostic.VersionMismatch:
                    return "Economy version mismatch. Local={0}, remote={1}";
                case Diagnostic.HandshakeFailed:
                    return "Economy version handshake failed: {0}";
                case Diagnostic.ConnectionRefused:
                    return "Economy connection refused: missing or incompatible version handshake. Install matching Economy versions on both peers.";
                case Diagnostic.PaymentJournalSaveFailed:
                    return "Payment journal could not be saved: {0}";
                case Diagnostic.PaymentReconciliationRequired:
                    return "Interrupted inventory mutation requires reconciliation: {0}";
                case Diagnostic.PaymentJournalUnreadable:
                    return "Payment journal unreadable: {0}";
                case Diagnostic.InventoryMutationInterrupted:
                    return "Inventory mutation did not complete. Retained journal {0}";
                case Diagnostic.TransactionRecoveryFailed:
                    return "Transaction payout/refund failed; retained journal {0}";
                case Diagnostic.PaymentJournalCleanupFailed:
                    return "Payment journal cleanup failed: {0}";
                case Diagnostic.StateWorldMismatch:
                    return "[ECON-NET] State world mismatch: server={0}, local={1}";
                case Diagnostic.BountyRefundFailed:
                    return "Bounty refund failed; contact the server admin.";
                case Diagnostic.ServerRejection:
                    return "[ECON-NET] {0}";
                case Diagnostic.PurchaseAwardFailed:
                    return "PURCHASE AWARD FAILURE: {0}; admin intervention required.";
                case Diagnostic.BountyAwardFailed:
                    return "BOUNTY AWARD FAILURE: {0}";
                case Diagnostic.MerchantReplyFailed:
                    return "Merchant reply error: {0}";
                case Diagnostic.UnknownRoutedPeer:
                    return "[ECON-NET] Request {0} from unknown routed peer {1}";
                case Diagnostic.AdminModeUnauthorized:
                    return "AdminMode requested by a peer not on the server admin list. Normal mail delivery applies.";
                case Diagnostic.MerchantRequestFailed:
                    return "[ECON-NET] Merchant request failed: {0}";
                case Diagnostic.ConfigurationMigrationFailed:
                    return "Cannot migrate old economy configuration. Copy retained values to General and remove retired sections manually.";
                case Diagnostic.EconomyLoadFailed:
                    return "Failed to load {0}. Economy DISABLED to avoid overwriting saved progress: {1}";
                case Diagnostic.EconomySaveFailed:
                    return "Economy save failed: {0}";
                case Diagnostic.StateChangeFailed:
                    return "Economy change could not be committed: {0}";
                case Diagnostic.ChangeRefundFailed:
                    return "Payment return interrupted after an unsuccessful economy change: {0}";
                case Diagnostic.StateNotificationFailed:
                    return "Economy state saved but notification failed: {0}";
                case Diagnostic.ShopItemUnavailable:
                    return "Buy item unavailable in ObjectDB: {0}; skipping listing.";
                case Diagnostic.PurchaseDeliveryInterrupted:
                    return "Purchase delivery interrupted after payment; inspect inventory and ground drops before recovery: {0}";
                case Diagnostic.HostPurchaseReconciliation:
                    return "Host purchase journal {0} (stage {1}) requires reconciliation. Inspect the world receipt and character inventory before changing the journal; automatic replay across game saves is unsafe.";
                case Diagnostic.EconomyBackupAvailable:
                    return "A readable economy backup exists at {0}. Stop the game/server, preserve the primary and journals, then copy the backup to {1} only after checking for transactions since the backup. Automatic rollback is unsafe.";
                case Diagnostic.EconomyBackupInvalid:
                    return "Economy backup {0} is unreadable: {1}";
                default:
                    throw new ArgumentOutOfRangeException(nameof(diagnostic));
            }
        }
    }
}
