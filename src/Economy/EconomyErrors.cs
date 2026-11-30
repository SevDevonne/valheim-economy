using System;
using System.IO;

namespace ValeriusEconomy
{
    internal enum Failure
    {
        InventoryDeliveryInterrupted,
        InventoryPaymentInterrupted,
        ItemDropFailed,
        CoinRefundUnavailable,
        WithdrawalFailed,
        InvalidBountyWithdrawal,
        ZoneManagerUnavailable,
        GalleryNotVisible,
        GalleryOutsideScreen,
        TuningMissing,
        InvalidCatalogSize,
        InvalidItemCount,
        InvalidItemAmount,
        HandshakeTooLarge,
        UnexpectedHandshakeData,
        InvalidSubmissionSize,
        InvalidMailCount,
        InvalidBlueprintFlags,
        InvalidPaintSnapshot,
        InvalidBlueprintArrayLength,
        UnexpectedBlueprintData,
        IncompleteBlueprintRecord,
        UnknownMerchant,
        UnknownRarity,
        InvalidTuningRoot,
        MissingTuningAttribute,
        InvalidBountyLimits,
        InvalidGrandMultipliers,
        InvalidUpgradeStages,
        InvalidRewardTiers,
        InvalidPremiumRange,
        InvalidMerchantDefinitions,
        InvalidMailSettings,
        InvalidCatalogValues,
        InvalidMonstrumValues,
        InvalidMarketValues,
        InvalidOptionalRewards,
        UnexpectedTuningElement,
        InvalidTuningSection,
        InvalidTuningValues,
        WorldSaveMissing,
        EmptySave,
    }

    internal static class Errors
    {
        internal static InvalidOperationException Operation(Failure failure, params object[] context) =>
            Identify(new InvalidOperationException(Message(failure, context)), failure, context);

        internal static FormatException Format(Failure failure, params object[] context) =>
            Identify(new FormatException(Message(failure, context)), failure, context);

        internal static InvalidDataException Data(Failure failure, params object[] context) =>
            Identify(new InvalidDataException(Message(failure, context)), failure, context);

        private static T Identify<T>(T exception, Failure failure, object[] context) where T : Exception
        {
            exception.Data[nameof(Failure)] = failure;
            if (context.Length > 0)
                exception.Data[nameof(context)] = context;
            return exception;
        }

        internal static string Message(Failure failure, params object[] context) =>
            string.Format(Template(failure), context);

        private static string Template(Failure failure)
        {
            switch (failure)
            {
                case Failure.WorldSaveMissing:
                    return "Primary economy save is missing: {0}. A backup exists; refusing to create a new economy.";
                case Failure.EmptySave:
                    return "Save contains no record: {0}";
                case Failure.InventoryDeliveryInterrupted:
                    return "Inventory changed during item delivery.";
                case Failure.InventoryPaymentInterrupted:
                    return "Inventory payment was interrupted: {0}.";
                case Failure.ItemDropFailed:
                    return "World item drop failed: {0}";
                case Failure.CoinRefundUnavailable:
                    return "Coin refund unavailable.";
                case Failure.WithdrawalFailed:
                    return "Validated withdrawal failed: {0}";
                case Failure.InvalidBountyWithdrawal:
                    return "Invalid bounty withdrawal.";
                case Failure.ZoneManagerUnavailable:
                    return "Jotunn ZoneManager unavailable";
                case Failure.GalleryNotVisible:
                    return "Gallery panel is not visible.";
                case Failure.GalleryOutsideScreen:
                    return "Gallery panel is outside the visible screen.";
                case Failure.TuningMissing:
                    return "Missing embedded tuning file {0}.";
                case Failure.InvalidCatalogSize:
                    return "Invalid buy catalog size";
                case Failure.InvalidItemCount:
                    return "Invalid item count";
                case Failure.InvalidItemAmount:
                    return "Invalid item amount";
                case Failure.HandshakeTooLarge:
                    return "Oversized version handshake";
                case Failure.UnexpectedHandshakeData:
                    return "Unexpected version handshake data";
                case Failure.InvalidSubmissionSize:
                    return "Invalid submission size";
                case Failure.InvalidMailCount:
                    return "Invalid mail count";
                case Failure.InvalidBlueprintFlags:
                    return "Unsupported blueprint ZDO flags: {0}";
                case Failure.InvalidPaintSnapshot:
                    return "Invalid blueprint terrain paint snapshot.";
                case Failure.InvalidBlueprintArrayLength:
                    return "Invalid blueprint byte array length";
                case Failure.UnexpectedBlueprintData:
                    return "Unexpected trailing blueprint ZDO data";
                case Failure.IncompleteBlueprintRecord:
                    return "piece record at line {0} has fewer than 10 fields";
                case Failure.UnknownMerchant:
                    return "Unknown merchant: {0}";
                case Failure.UnknownRarity:
                    return "Unknown Epic Loot rarity: {0}";
                case Failure.InvalidTuningRoot:
                    return "{0} must have an EconomyTuning root.";
                case Failure.MissingTuningAttribute:
                    return "Tuning: missing {0}.{1}";
                case Failure.InvalidBountyLimits:
                    return "Tuning: invalid bounty limits for tier {0}";
                case Failure.InvalidGrandMultipliers:
                    return "Tuning: Grand reward multipliers must be positive.";
                case Failure.InvalidUpgradeStages:
                    return "Tuning: invalid upgrade stages.";
                case Failure.InvalidRewardTiers:
                    return "Tuning: missing or invalid reward tiers.";
                case Failure.InvalidPremiumRange:
                    return "Tuning: invalid premium offer range.";
                case Failure.InvalidMerchantDefinitions:
                    return "Tuning: invalid merchant definitions.";
                case Failure.InvalidMailSettings:
                    return "Tuning: invalid mail costs or delivery time.";
                case Failure.InvalidCatalogValues:
                    return "Tuning: invalid commodity or shop values.";
                case Failure.InvalidMonstrumValues:
                    return "Tuning: invalid Monstrum values.";
                case Failure.InvalidMarketValues:
                    return "Tuning: invalid market values.";
                case Failure.InvalidOptionalRewards:
                    return "Tuning: invalid optional reward settings.";
                case Failure.InvalidTuningSection:
                    return "Tuning: expected exactly one {0} section.";
                case Failure.InvalidTuningValues:
                    return "Tuning: duplicate, missing or out-of-range values in {0}.";
                case Failure.UnexpectedTuningElement:
                    return "Tuning: unexpected element {1} in {0}.";
                default:
                    throw new ArgumentOutOfRangeException(nameof(failure));
            }
        }
    }
}
