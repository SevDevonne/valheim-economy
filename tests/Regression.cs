using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace ValeriusEconomy
{
    internal static class Regression
    {
        private static int _checks;

        private static void Expect(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            _checks++;
        }

        private static int Main()
        {
            try
            {
                CheckTuning();
                CheckProgression();
                CheckGroupedTuning();
                CheckProtocol();
                CheckFailures();
                CheckBounty();
                CheckRecords();
                CheckMerchantCopies();
                CheckPersistence();
                CheckMailOwnership();
                CheckMailPresence();
                CheckReceiptOwnership();
                CheckLegacyMailXml();
                CheckPaymentJournal();
                CheckShopLimits();
                CheckCommitRollback();
                CheckRequestLimits();
                CheckPlayerPrivacy();
                CheckWorldSession();
                CheckWorldNotices();
                CheckSnapshotCache();
                CheckRevisionOrder();
                CheckRecordIndex();
                CheckCollectionXml();
                CheckNavigation();
                Console.WriteLine("Passed " + _checks + " checks.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        private static void CheckMailPresence()
        {
            var presence = new MailPresence();
            presence.Observe(0, 0);
            presence.Dispatch();
            presence.Observe(0, 1);
            Expect(!presence.ShouldShow && presence.Waiting, "Raven returned before first delivery.");
            presence.Observe(1, 1);
            Expect(presence.ShouldShow && presence.ArrivalPending, "Raven did not fly in on delivery.");
            presence.MarkShown();
            presence.Observe(1, 1);
            Expect(presence.ShouldShow && !presence.ArrivalPending, "Unread mail did not retain raven.");
            presence.Dispatch();
            presence.Observe(1, 2);
            Expect(!presence.ShouldShow, "Old unread mail recalled dispatched raven.");
            presence.Observe(2, 2);
            Expect(presence.ShouldShow && presence.ArrivalPending, "New mail did not recall raven.");
            presence.MarkShown();
            presence.Observe(1, 1);
            Expect(presence.ShouldShow, "Partial collection dismissed raven.");
            presence.Observe(0, 0);
            Expect(!presence.ShouldShow, "Empty mailbox retained raven.");

            presence.Reset();
            presence.Observe(1, 2);
            Expect(presence.ShouldShow && !presence.ArrivalPending, "Existing mail replayed arrival on load.");
            presence.Dispatch();
            presence.Observe(1, 1);
            Expect(presence.ShouldShow && presence.ArrivalPending, "Simultaneous collection masked delivery.");
            presence.Dispatch();
            presence.Observe(1, 1);
            Expect(!presence.ShouldShow, "Dispatch without new parcel recalled raven.");
            presence.Observe(2, 2);
            Expect(presence.ShouldShow && presence.ArrivalPending, "Instant delivery did not recall raven.");
        }

        private static void CheckMerchantCopies()
        {
            var merchant = new MerchantState { Id = "Woodland", Level = 4 };
            merchant.Contributions.Add(new Contribution { Prefab = "Wood", Amount = 10 });
            var copy = merchant.Copy();
            copy.Level = 7;
            copy.Contributions[0].Amount = 99;
            Expect(merchant.Level == 4 && merchant.Contributions[0].Amount == 10, "Merchant copy exposed live data.");
            var owned = new OwnedMerchantContribution { Merchant = "Woodland", Tier = 4, Player = 1, Prefab = "Wood", Amount = 10 };
            var index = RecordIndex<(string, int, string), OwnedMerchantContribution>.Import(new[] { owned },
                entry => (entry.Merchant, entry.Tier, entry.Prefab), entry => entry.Copy());
            owned.Amount = 20;
            Expect(index.Find(("Woodland", 4, "Wood")).Amount == 10, "Contribution import exposed live data.");
        }

        private static void CheckFailures()
        {
            InvalidOperationException drop = Errors.Operation(Failure.ItemDropFailed, "Wood");
            Expect(drop.Message == "World item drop failed: Wood", "Item drop diagnostic changed.");
            Expect((Failure)drop.Data[nameof(Failure)] == Failure.ItemDropFailed, "Failure identifier missing.");
            Expect((string)((object[])drop.Data["context"])[0] == "Wood", "Failure context missing.");
            Expect(Errors.Data(Failure.InvalidItemCount).Message == "Invalid item count", "Packet error changed.");
            Expect(Errors.Format(Failure.MissingTuningAttribute, "Market", "rate").Message == "Tuning: missing Market.rate",
                "Tuning attribute context changed.");
            Expect(Errors.Operation(Failure.TuningMissing, "Shop.xml").Message == "Missing embedded tuning file Shop.xml.",
                "Missing resource context changed.");
            Expect(Errors.Format(Failure.InvalidTuningSection, "Shop").Message == "Tuning: expected exactly one Shop section.",
                "Invalid section diagnostic changed.");
            Expect(Diagnostics.Message(Diagnostic.BountyWithdrawalDeliveryFailed, "Wood") == "BOUNTY WITHDRAWAL DELIVERY FAILURE: Wood",
                "Withdrawal diagnostic changed.");
            foreach (Rejection reason in Enum.GetValues(typeof(Rejection)))
            {
                Expect(!string.IsNullOrWhiteSpace(Rejections.Message(reason)), "Missing rejection message.");
                Expect((int)Rejections.WireCode(reason) == (reason == Rejection.WaitingForCharacter ? 1 : 0), "Rejection wire code changed.");
            }
            Expect(ValeriusLocationGenerator.Errors.Data(ValeriusLocationGenerator.Failure.InvalidTerrainCount).Message == "Invalid location terrain count",
                "Terrain save error changed.");
            Expect(ValeriusLocationGenerator.Errors.Argument(ValeriusLocationGenerator.Failure.LocationNameRequired, "name").ParamName == "name",
                "Location argument guard lost its parameter name.");
        }

        private static void CheckTuning()
        {
            Tuning.Check(7);
            Expect(Tuning.Commodities.Items.Count > 0, "Commodity definitions missing.");
            Expect(Tuning.BountyRewards.ByTier.Count == 7, "Bounty tiers missing.");
            Expect(Tuning.Generation.Merchants.Count == 5, "Merchant definitions missing.");
            Expect(Tuning.Generation.MinimumDistance == 500f && Tuning.Generation.MaximumDistance == 5000f,
                "Merchant generation distance bounds changed.");
            Expect(Tuning.Generation.MinimumSpacing == 0f, "Merchant spacing filter enabled.");
            Expect(Tuning.Jewelcrafting.Gems.SequenceEqual(new[] { "Uncut_Blue_Stone", "Uncut_Red_Stone",
                "Uncut_Yellow_Stone", "Uncut_Green_Stone", "Uncut_Purple_Stone", "Uncut_Orange_Stone",
                "Uncut_Cyan_Stone" }), "Gem prefab order changed.");
            Expect(Tuning.GrandAmount(1) == (Tuning.BountyRewards.GrandNumerator + Tuning.BountyRewards.GrandDenominator - 1) / Tuning.BountyRewards.GrandDenominator,
                "Grand reward multiplier changed rounding.");
            foreach (EpicRarity rarity in Enum.GetValues(typeof(EpicRarity)))
                Expect(EpicRarityNames.Parse(EpicRarityNames.Suffix(rarity)) == rarity, "Rarity round trip failed.");
            foreach (string merchant in MerchantIdentity.Names())
            {
                Expect(MerchantIdentity.Name(MerchantIdentity.Parse(merchant)) == merchant, "Merchant ID round trip failed.");
                Expect(Tuning.Dialogue.Lines[MerchantIdentity.Parse(merchant)].Count == 5, "Trader dialogue missing.");
                Expect(Prefabs.Merchant(merchant) == "ValeriusMerchant_" + merchant, "Merchant prefab ID changed.");
                Expect(Prefabs.Merchant(merchant, true) == "ValeriusMerchant_" + merchant + "_UpgradeStation", "Development prefab ID changed.");
                Expect(Prefabs.Stall(merchant) == "ValeriusStall_" + merchant, "Stall prefab ID changed.");
                Expect(Prefabs.RequiresAdmin(Prefabs.Stall(merchant)), "Merchant stall must require admin.");
                Expect(Prefabs.RequiresAdmin(Prefabs.Merchant(merchant)), "Merchant terminal must require admin.");
                Expect(Prefabs.RequiresAdmin(Prefabs.Merchant(merchant, true)), "Development terminal must require admin.");
            }
            Expect(Prefabs.RequiresAdmin(Prefabs.LegacyTestStall), "Legacy test stall must require admin.");
            Expect(!Prefabs.RequiresAdmin(Prefabs.Leaderboard), "Leaderboard must remain available to players.");
            Expect(!Prefabs.RequiresAdmin("ValeriusMailbox"), "Mailbox must retain its own unlock rules.");
            Expect(!Prefabs.RequiresAdmin(Prefabs.Workbench), "Vanilla pieces must remain available to players.");
            Expect(!Prefabs.RequiresAdmin(null), "Missing prefab must not be restricted.");
            Expect(!MerchantIdentity.TryParse("invalid", out _), "Unknown merchant was accepted.");
            Expect(MerchantIdentity.Parse(MerchantIdentity.MountaineerKey) == MerchantId.Mountaineer,
                "Legacy Mountain identity no longer resolves.");
            Expect(MerchantIdentity.DisplayName(MerchantIdentity.MountaineerKey) == "Mountaineer",
                "Mountaineer display name incorrect.");
            Expect(Prefabs.Merchant(MerchantIdentity.Name(MerchantId.Mountaineer)) == "ValeriusMerchant_Mountain",
                "Existing Mountain prefab identity changed.");
        }

        private static void CheckProgression()
        {
            int[] discounts = { 0, 5, 10, 15, 20, 20, 20 };
            for (int tier = 1; tier <= discounts.Length; tier++)
            {
                Expect(Tuning.Progression.PurchaseDiscount(tier) == discounts[tier - 1], "Incorrect purchase discount.");
                Expect(Tuning.Progression.HasGrandBounties(tier) == (tier >= 4), "Incorrect Grand Bounty unlock.");
                Expect(Tuning.Progression.HasThrivingEconomy(tier) == (tier >= 6), "Incorrect Thriving Economy unlock.");
                Expect(Tuning.Progression.HasRemoteTrading(tier) == (tier >= 7), "Incorrect remote trading unlock.");
            }
            Expect(Tuning.Progression.PurchaseDiscount(0) == 0, "Discount below minimum tier.");
            Expect(Tuning.Progression.PurchaseDiscount(8) == 20, "Discount above maximum tier.");
        }

        private static XmlElement ParseTuningSection(string xml)
        {
            var document = new XmlDocument { XmlResolver = null };
            document.LoadXml(xml);
            return document.DocumentElement;
        }

        private static void CheckGroupedTuning()
        {
            var commodities = new Tuning.CommoditiesSettings(ParseTuningSection(@"
                <Commodities>
                    <Merchant id=""Woodland"">
                        <Tier level=""2"">
                            <Item prefab=""Resin"" baseQuantity=""3"" maxTierQuantity=""5"" grandQuantityCap=""9"" coinsPerUnit=""8"" />
                            <Item prefab=""TrophyBoar"" baseQuantity=""1"" maxTierQuantity=""1"" grandQuantityCap=""1"" coinsPerUnit=""100"" grandOnly=""true"" />
                        </Tier>
                    </Merchant>
                    <Merchant id=""Industrial"">
                        <Tier level=""3"">
                            <Item prefab=""Stone"" baseQuantity=""4"" maxTierQuantity=""6"" grandQuantityCap=""12"" coinsPerUnit=""1"" />
                        </Tier>
                    </Merchant>
                </Commodities>"));
            Expect(commodities.Items.Select(item => item.Prefab).SequenceEqual(new[] { "Resin", "TrophyBoar", "Stone" }),
                "Grouped commodity order changed.");
            var resin = commodities.Items[0];
            Expect(resin.Merchant == MerchantId.Woodland && resin.UnlockTier == 2 && !resin.GrandOnly &&
                resin.BaseQuantity == 3 && resin.MaxTierQuantity == 5 && resin.GrandQuantityCap == 9 && resin.CoinsPerUnit == 8,
                "Grouped commodity values changed.");
            Expect(commodities.Items[1].GrandOnly && commodities.Items[2].Merchant == MerchantId.Industrial &&
                commodities.Items[2].UnlockTier == 3, "Grouped commodity context changed.");

            var shop = new Tuning.ShopSettings(ParseTuningSection(@"
                <Shop minimumPremiumOffers=""1"" maximumPremiumOffers=""2"">
                    <Merchant id=""Woodland"">
                        <Tier level=""1""><Item prefab=""Resin"" price=""7"" stock=""20"" /></Tier>
                    </Merchant>
                    <Merchant id=""Industrial"" premium=""true"">
                        <Tier level=""2""><Item prefab=""Iron"" price=""40"" stock=""5"" /></Tier>
                    </Merchant>
                    <OrdinaryExclusion prefab=""IronScrap"" />
                </Shop>"));
            Expect(!shop.Items[0].Premium && shop.Items[1].Premium && shop.Items[1].UnlockTier == 2 &&
                shop.Items[1].BaseUnitPrice == 40 && shop.Items[1].BaseStock == 5, "Grouped shop values changed.");
            Expect(shop.OrdinaryExclusions.SequenceEqual(new[] { "Iron", "IronScrap" }), "Premium exclusions changed.");

            var monstrum = new Tuning.MonstrumSettings(ParseTuningSection(@"
                <Monstrum><Tier level=""1"">
                    <Item prefab=""FoxMeat_TW"" baseQuantity=""2"" maxTierQuantity=""4"" grandQuantityCap=""8"" coinsPerUnit=""5"" price=""10"" stock=""3"" />
                </Tier></Monstrum>"));
            var fox = monstrum.Items.Single();
            Expect(fox.Merchant == MerchantId.Beastmaster && fox.UnlockTier == 1 && !fox.GrandOnly && fox.BaseStock == 3 &&
                fox.BaseUnitPrice == 10 && fox.GrandQuantityCap == 8, "Grouped Monstrum values changed.");

            var appearance = new Tuning.AppearanceSettings(ParseTuningSection(@"
                <Appearance revision=""1"" randomize=""true"" hair=""Hair1"" beard=""Beard1"" facing=""0"" heightOffset=""0.25"">
                    <Merchant id=""Woodland"" chest="""" legs="""" helmet="""" cape="""" rightHand="""" leftHand="""" idle=""false"" femaleOnly=""false"" model=""0"" />
                    <Merchant id=""Industrial"" chest="""" legs="""" helmet="""" cape="""" rightHand="""" leftHand="""" idle=""false"" femaleOnly=""false"" model=""0"" hair=""Hair2"" heightOffset=""-0.5"" randomize=""false"" />
                </Appearance>"));
            Expect(appearance.Merchants[0].Hair == "Hair1" && appearance.Merchants[0].Randomize &&
                appearance.Merchants[0].HeightOffset == 0.25f, "Shared appearance defaults changed.");
            Expect(appearance.Merchants[1].Hair == "Hair2" && !appearance.Merchants[1].Randomize &&
                appearance.Merchants[1].HeightOffset == -0.5f, "Merchant appearance overrides changed.");

            try
            {
                new Tuning.CommoditiesSettings(ParseTuningSection("<Commodities><Item /></Commodities>"));
                Expect(false, "Ungrouped item was silently ignored.");
            }
            catch (FormatException error)
            {
                Expect((Failure)error.Data[nameof(Failure)] == Failure.UnexpectedTuningElement, "Invalid group diagnostic changed.");
            }
        }

        private static void CheckProtocol()
        {
            foreach (Request request in Enum.GetValues(typeof(Request)))
                if (request != Request.Unknown)
                    Expect(Protocol.ReadRequest(Protocol.Name(request)) == request, "Request round trip failed.");
            foreach (Reply reply in Enum.GetValues(typeof(Reply)))
                if (reply != Reply.Unknown)
                    Expect(Protocol.ReadReply(Protocol.Name(reply)) == reply, "Reply round trip failed.");
            Expect(Protocol.Name(Request.DepositCommission) == "DEPOSIT_COMMISSION", "Legacy request identifier changed.");
            Expect(Protocol.Name(Request.MailDepositCommission) == "MAIL_DEPOSIT_COMMISSION", "Remote contribution identifier changed.");
            foreach (Request request in Enum.GetValues(typeof(Request)))
                Expect(Protocol.IsPostal(request) == (request == Request.MailCart || request == Request.MailTrade),
                    "Only postal purchases and settlements may dispatch mail.");
            Expect(Protocol.Name(Request.TxRecover) == "TX_RECOVER", "Recovery request identifier changed.");
            Expect(Protocol.Name(Reply.TxNotCommitted) == "TX_NOT_COMMITTED", "Recovery reply identifier changed.");
            Expect(Protocol.ReadRequest("unknown") == Request.Unknown, "Unknown request was accepted.");
        }

        private static void CheckBounty()
        {
            var offer = new BountySpec
            {
                Id = "test", Tier = 2, RewardCoins = 100,
                Items = new[] { new BountyItem { Prefab = "Wood", Amount = 10 }, new BountyItem { Prefab = "Stone", Amount = 5 } },
                RewardItems = new[] { new RewardItemSpec { Prefab = "Resin", Amount = 1 } }
            };
            var snapshot = BountyOffer.Copy(offer);
            string fingerprint = BountyOffer.Fingerprint(offer);
            Expect(BountyOffer.Matches(snapshot, fingerprint), "Copied offer fingerprint differs.");
            snapshot.Items[0].Amount++;
            Expect(!BountyOffer.Matches(snapshot, fingerprint) && offer.Items[0].Amount == 10, "Offer copy is not independent.");
            var assignment = new AssignedContract();
            Expect(BountyValidation.CanAdjustDeposit(assignment, offer, new[] { 10, 5 }, false), "Valid deposit rejected.");
            Expect(!BountyValidation.CanAdjustDeposit(assignment, offer, new[] { 11, 5 }, false), "Excess deposit accepted.");
            Expect(!BountyValidation.CanAdjustDeposit(assignment, offer, new[] { -1, 0 }, false), "Invalid refund accepted.");
            assignment.RecordDeposit("Wood", 10, refundable: true);
            assignment.RecordDeposit("Stone", 5, refundable: true);
            Expect(BountyValidation.HasExactPayment(assignment, offer, new[] { 0, 0 }), "Full payment rejected.");
            Expect(!BountyValidation.HasExactPayment(assignment, offer, new[] { 1, 0 }), "Overpayment accepted.");
            Expect(BountyOffer.AllRewards(offer).Sum(reward => reward.Amount) == 101, "Reward items or coins lost.");
        }

        private static void CheckRecords()
        {
            var assignment = new AssignedContract();
            assignment.RecordDeposit("Wood", 3, refundable: true);
            assignment.RecordDeposit("Wood", 2, test: true);
            assignment.RecordDeposit("Wood", 4);
            Expect(assignment.Deposited("Wood") == 9, "Deposit total incorrect.");
            Expect(assignment.WithdrawableDeposit("Wood", false) == 3, "Non-refundable items exposed.");
            Expect(assignment.WithdrawDeposit("Wood", 2, true) == 0, "Admin test items turned into inventory.");
            Expect(assignment.WithdrawDeposit("Wood", 3, false) == 3, "Paid deposit refund failed.");
            Expect(assignment.Deposited("Wood") == 4 && assignment.WithdrawableDeposit("Wood", true) == 0, "Legacy deposit altered.");
            var leader = new MerchantLeaderboardEntry();
            leader.RecordTradedCommodity("Wood", 5);
            leader.RemoveTradedCommodity("Wood", 3);
            Expect(leader.TradedItems == 2 && leader.TradedCommodityAmount("Wood") == 2, "Leaderboard refund mismatch.");
        }

        private static void CheckCommitRollback()
        {
            var state = new AssignedContract { Merchant = MerchantIdentity.Woodland, ContractId = "rollback" };
            state.RecordDeposit("Wood", 3, refundable: true);
            var checkpoint = state.Copy();
            Expect(!XmlFiles.Commit(() => state.RecordDeposit("Wood", 7, refundable: true),
                () => false, () => state = checkpoint), "Failed save reported success.");
            Expect(state.Deposited("Wood") == 3, "Failed save did not restore deposits.");
            checkpoint = state.Copy();
            try
            {
                XmlFiles.Commit(() =>
                {
                    state.RecordDeposit("Wood", 4, refundable: true);
                    throw new InvalidOperationException("Simulated mutation failure");
                }, () => true, () => state = checkpoint);
                Expect(false, "Mutation failure was swallowed.");
            }
            catch (InvalidOperationException error)
            {
                Expect(error.Message == "Simulated mutation failure", "Unexpected mutation error.");
            }
            Expect(state.Deposited("Wood") == 3, "Failed mutation did not restore deposits.");
            checkpoint = state.Copy();
            Expect(XmlFiles.Commit(() => state.RecordDeposit("Wood", 2, refundable: true),
                () => true, () => state = checkpoint), "Valid change failed.");
            Expect(state.Deposited("Wood") == 5, "Successful mutation was rolled back.");
        }

        private static void CheckRequestLimits()
        {
            var limiter = new RequestLimiter();
            long now = TimeSpan.TicksPerSecond;
            for (int i = 0; i < RequestLimiter.MaximumRequests; i++)
                Expect(limiter.Allow(1, now), "Valid request blocked.");
            Expect(!limiter.Allow(1, now), "Request flood was accepted.");
            Expect(limiter.Allow(2, now), "Other peer was incorrectly blocked.");
            Expect(limiter.Allow(1, now + RequestLimiter.WindowTicks), "Request window failed to reset.");
            limiter.Clear();
            Expect(limiter.Allow(1, now), "World change failed to reset limits.");
        }

        private static void CheckPlayerPrivacy()
        {
            var records = new[]
            {
                new OwnedMerchantContribution { Merchant = MerchantIdentity.Woodland, Player = 1, Tier = 1, Prefab = "Wood", Amount = 5 },
                new OwnedMerchantContribution { Merchant = MerchantIdentity.Woodland, Player = 2, Tier = 1, Prefab = "Wood", Amount = 7 },
                new OwnedMerchantContribution { Merchant = MerchantIdentity.Woodland, Player = 3, Tier = 1, Prefab = "Wood", Amount = 11 }
            };
            var visible = PlayerRecords.Contributions(records, 1);
            Expect(visible.Count == 2, "Other contributions were not aggregated.");
            Expect(visible.All(record => record.Player == 0 || record.Player == 1), "Other player IDs exposed.");
            Expect(visible.Sum(record => record.Amount) == 23, "Ownership totals changed.");
            Expect(visible.Single(record => record.Player == 0).Amount == 18, "Anonymous pool is incorrect.");
            Expect(records[1].Player == 2 && records[1].Amount == 7, "Source record was modified.");
        }

        private static void CheckWorldSession()
        {
            var session = new WorldSession<AssignedContract>();
            var original = new AssignedContract { ContractId = "original" };
            session.Open(10, original);
            Expect(session.IsHost(10) && !session.IsHost(11), "World identity was not isolated.");
            int warnings = 0;
            Action<long, AssignedContract> fail = (uid, state) => throw new IOException("Simulated save failure");
            Expect(!session.TrySave(fail, error => warnings++), "Failed save succeeded.");
            Expect(session.SavePending && session.Revision == 1, "Failed save changed the revision.");
            Expect(!session.TrySave(fail, error => warnings++) && warnings == 1, "Repeated save failure was not deduplicated.");
            var restored = new AssignedContract { ContractId = "restored" };
            session.Restore(restored);
            Expect(session.State == restored && session.SavePending, "Rollback discarded the save retry.");
            Expect(session.TrySave((uid, state) => Expect(uid == 10 && state == restored, "Incorrect state persisted."),
                error => warnings++), "Save retry failed.");
            Expect(!session.SavePending && session.Revision == 2, "Successful save did not advance revision.");
            Expect(session.TrySave((uid, state) => { }, error => warnings++, publish: false), "Journal save failed.");
            Expect(session.Revision == 2, "Journal-only save changed the visible revision.");
            Expect(!session.TrySave(fail, error => warnings++, publish: false), "Failed journal save succeeded.");
            Expect(session.SavePending && session.Revision == 2, "Failed journal save changed the revision.");
            Expect(session.TrySave((uid, state) => { }, error => warnings++, publish: false), "Pending save retry failed.");
            Expect(!session.SavePending && session.Revision == 3, "Pending save retry was not published.");
            session.Accept(original);
            Expect(!session.IsHost(10) && !session.TrySave(fail, error => warnings++), "Client snapshot could be persisted.");
            session.Open(11, restored);
            Expect(session.IsHost(11) && session.Revision == 1 && !session.SavePending, "New world inherited session state.");
            session.Clear();
            Expect(session.State == null && !session.IsHost(11), "World state was not cleared.");
        }

        private static void CheckWorldNotices()
        {
            var notices = new WorldNotices();
            string merchant = MerchantIdentity.Woodland;
            Expect(!notices.BountyReady(merchant, 1, true), "Initial ready state emitted a notice.");
            Expect(!notices.BountyReady(merchant, 1, false), "Active cooldown emitted a notice.");
            Expect(!notices.BountyReady(merchant, 2, true), "Cooldown leaked between players.");
            Expect(notices.BountyReady(merchant, 1, true), "Finished cooldown was not announced.");
            Expect(!notices.BountyReady(merchant, 1, true), "Cooldown notice repeated.");
            notices.BountyReady(merchant, 1, false);
            Expect(notices.BountyReady(merchant, 1, true), "Next cooldown was not announced.");
            Expect(!notices.TierIncreased(merchant, 1), "Initial tier emitted an upgrade notice.");
            Expect(notices.TierIncreased(merchant, 2), "Upgrade was not announced.");
            Expect(!notices.TierIncreased(merchant, 2), "Upgrade notice repeated.");
            notices.ClearTiers();
            Expect(!notices.TierIncreased(merchant, 3), "Reset replayed a previous upgrade.");
            notices.BountyReady(merchant, 1, false);
            notices.Clear();
            Expect(!notices.BountyReady(merchant, 1, true), "Previous world cooldown leaked into new world.");
        }

        private static void CheckSnapshotCache()
        {
            var cache = new SnapshotCache();
            int builds = 0;
            Func<long, byte[]> build = player => { builds++; return new[] { (byte)player }; };
            byte[] first = cache.Get(1, 1, build);
            Expect(ReferenceEquals(first, cache.Get(1, 1, build)) && builds == 1, "Repeated snapshot was rebuilt.");
            Expect(cache.Get(1, 2, build)[0] == 2 && builds == 2, "Another player's snapshot was reused.");
            Expect(!ReferenceEquals(first, cache.Get(2, 1, build)) && builds == 3, "New revision reused old snapshot.");
            cache.Clear();
            cache.Get(2, 1, build);
            Expect(builds == 4, "World reset reused a cached revision.");
            for (int player = 2; player <= 33; player++) cache.Get(2, player, build);
            int before = builds;
            cache.Get(2, 1, build);
            Expect(builds == before + 1, "Snapshot cache exceeded its capacity.");
        }

        private static void CheckRevisionOrder()
        {
            Expect(RevisionOrder.IsNewer(3, 2), "New revision was rejected.");
            Expect(!RevisionOrder.IsNewer(2, 3), "Older revision was accepted.");
            Expect(!RevisionOrder.IsNewer(3, 3), "Equal revision was treated as newer.");
            Expect(RevisionOrder.IsNewer(int.MinValue, int.MaxValue), "Revision rollover was rejected.");
            Expect(!RevisionOrder.IsNewer(int.MaxValue, int.MinValue), "Pre-rollover revision was accepted.");
        }

        private static void CheckNavigation()
        {
            var navigation = new MenuNavigation();
            Expect(!navigation.IsOpen, "Menu should start closed.");
            navigation.Open(MenuPage.PostalTrade);
            Expect(navigation.IsTrading && navigation.IsOpen, "Postal trade is not trading.");
            navigation.Set(MenuDialog.Contributions, true);
            navigation.Set(MenuDialog.DepositReview, true);
            Expect(navigation.ActiveDialog == MenuDialog.Contributions, "Review lost its parent dialog.");
            navigation.Set(MenuDialog.StaleOffer, true);
            Expect(navigation.ActiveDialog == MenuDialog.StaleOffer, "Server warning did not take priority.");
            navigation.Set(MenuDialog.StaleOffer, false);
            Expect(navigation.Has(MenuDialog.DepositReview), "Warning dismissed the underlying review.");
            navigation.Set(MenuDialog.Contributions, false);
            Expect(!navigation.Has(MenuDialog.DepositReview) && navigation.ActiveDialog == MenuDialog.None,
                "Closing contributions left an orphan review.");
            navigation.Set(MenuDialog.Cart, true);
            navigation.Open(MenuPage.Leaderboard);
            Expect(navigation.ActiveDialog == MenuDialog.None && !navigation.IsTrading, "New page inherited stale prompts.");
            navigation.Open(MenuPage.Closed);
            Expect(!navigation.IsOpen, "Menu failed to close.");
        }

        private static void CheckRecordIndex()
        {
            var first = new MerchantStockEntry { Merchant = "Woodland", Prefab = "Wood", Remaining = 3 };
            var duplicate = new MerchantStockEntry { Merchant = "Woodland", Prefab = "Wood", Remaining = 7 };
            var index = RecordIndex<(string, string), MerchantStockEntry>.Import(new[] { null, first, duplicate },
                entry => (entry.Merchant, entry.Prefab), entry => entry.Copy());
            var key = ("Woodland", "Wood");
            Expect(index.Find(key).Remaining == 3, "Legacy first-match stock semantics changed.");
            Expect(index.Matches(key).Count == 2, "Duplicate records lost.");
            first.Remaining = 12;
            Expect(index.Find(key).Remaining == 3, "Imported record remained mutable from outside.");
            var exported = index.Export(entry => entry.Copy());
            exported[1].Remaining = 15;
            Expect(index.Find(key).Remaining == 3, "Export mutated runtime stock.");
            var checkpoint = index.Copy(entry => entry.Copy());
            checkpoint.Find(key).Remaining = 100;
            Expect(index.Find(key).Remaining == 3, "Checkpoint exposed live data.");
            index.RemoveAll(entry => entry != null && entry.Remaining == 3);
            Expect(index.Find(key).Remaining == 7, "Index retained removed record.");
            index.Add(new MerchantStockEntry { Merchant = "Industrial", Prefab = "Wood", Remaining = 4 });
            Expect(index.Find(("Industrial", "Wood")).Remaining == 4, "Added record not indexed.");
            Expect(index.Export(entry => entry.Copy()).Length == 3, "Save order/count changed.");
            index.RemoveAll(entry => entry == null || entry.Merchant == "Woodland");
            Expect(index.Find(key) == null && index.Find(("Industrial", "Wood")).Remaining == 4,
                "Removing a bucket disturbed another bucket.");
            index.Add(new MerchantStockEntry { Merchant = "Woodland", Prefab = "Wood", Remaining = 8 });
            Expect(index.Find(key).Remaining == 8, "Removed bucket could not be recreated.");
            index.Clear();
            Expect(index.Find(key) == null && !index.Records.Any(), "Index was not cleared.");
        }

        private static void CheckCollectionXml()
        {
            var legacyXml = new XmlSerializer(typeof(LegacyStockSave));
            var indexedXml = new XmlSerializer(typeof(IndexedStockSave));
            var legacy = new LegacyStockSave();
            legacy.MerchantStocks.Add(new MerchantStockEntry { Merchant = "Woodland", Prefab = "Wood", Remaining = 3 });
            using (var stream = new MemoryStream())
            {
                legacyXml.Serialize(stream, legacy);
                stream.Position = 0;
                var indexed = (IndexedStockSave)indexedXml.Deserialize(stream);
                Expect(indexed.MerchantStocks.Length == 1 && indexed.MerchantStocks[0].Remaining == 3,
                    "Legacy stock list could not be read into indexed storage.");
                var exported = indexed.MerchantStocks;
                exported[0].Remaining = 9;
                Expect(indexed.MerchantStocks[0].Remaining == 3, "Serialized view exposed live records.");
                stream.SetLength(0);
                stream.Position = 0;
                indexedXml.Serialize(stream, indexed);
                stream.Position = 0;
                var restored = (LegacyStockSave)legacyXml.Deserialize(stream);
                Expect(restored.MerchantStocks.Count == 1 && restored.MerchantStocks[0].Remaining == 3,
                    "Indexed stock XML could not be read by the legacy list serializer.");
            }
        }

        private static void CheckMailOwnership()
        {
            var state = new EconomyState();
            var parcel = new MailParcel { Player = 1, Arrives = 0,
                Items = new List<MailItem> { new MailItem { Prefab = "Wood", Amount = 10 } } };
            state.AddParcel(parcel);
            parcel.Items[0].Amount = 100;
            state.Mail[0].Items[0].Amount = 200;
            Expect(state.Parcels(1).Single().Items[0].Amount == 10, "Mail exposes mutable records.");
            var claim = new MailClaim { Player = 1, Id = "claim", Items = new List<MailItem>
                { new MailItem { Prefab = "Wood", Amount = 4 } } };
            state.AddClaim(claim);
            var requested = new Dictionary<string, int> { ["Wood"] = 4 };
            Expect(!state.RemoveParcelItems(1, 0, requested, () => false, claim.Id), "Failed mail save reported success.");
            Expect(state.HasClaim(1) && !state.HasAcknowledgement(1, claim.Id) &&
                state.Parcels(1).Single().Items[0].Amount == 10, "Mail rollback lost records.");
            Expect(state.RemoveParcelItems(1, 0, requested, () => true, claim.Id), "Mail claim failed.");
            Expect(!state.HasClaim(1) && state.HasAcknowledgement(1, claim.Id) &&
                state.Parcels(1).Single().Items[0].Amount == 6, "Mail claim did not commit atomically.");
            var serializer = new XmlSerializer(typeof(EconomyState));
            using (var stream = new MemoryStream())
            {
                serializer.Serialize(stream, state);
                stream.Position = 0;
                var restored = (EconomyState)serializer.Deserialize(stream);
                Expect(restored.HasAcknowledgement(1, claim.Id) && restored.CountParcels(1) == 1 &&
                    restored.Parcels(1).Single().Items[0].Amount == 6, "Mail state failed XML round trip.");
            }
        }

        private static void CheckReceiptOwnership()
        {
            var state = new EconomyState();
            var receipt = new TransactionReceipt { Player = 1, Token = 2, Prefab = "Wood", Amounts = new[] { 3 } };
            state.AddReceipt(receipt);
            receipt.Amounts[0] = 9;
            state.Receipt(1, 2).Amounts[0] = 10;
            Expect(state.Receipt(1, 2).Amounts[0] == 3, "Receipt exposes mutable records.");
            state.RemoveReceipt(1, 2);
            Expect(state.Receipt(1, 2) == null, "Receipt was not removed.");
            var reservation = new StockReservation { Player = 1, Token = 3,
                Items = new List<MailItem> { new MailItem { Prefab = "Wood", Amount = 4 } } };
            state.AddReservation(reservation);
            state.StockReservations[0].Items[0].Amount = 12;
            Expect(state.Reservation(1, 3).Items[0].Amount == 4, "Reservation exposes mutable records.");
            state.AddReceipt(new TransactionReceipt { Player = 1, Token = 1 });
            Action rollback = state.ReceiptCheckpoint();
            Expect(!XmlFiles.Commit(() =>
            {
                state.RemoveReservation(1, 3);
                state.AddReceipt(new TransactionReceipt { Player = 1, Token = 3 });
            }, () => false, rollback), "Failed receipt save reported success.");
            Expect(state.Receipt(1, 3) == null && state.Receipt(1, 1) != null &&
                state.Reservation(1, 3).Items[0].Amount == 4, "Receipt rollback lost the original reservation.");
            state.ClearReservations();
            Expect(state.StockReservations.Length == 0, "Reservations were not cleared.");
        }

        private static void CheckLegacyMailXml()
        {
            var legacySerializer = new XmlSerializer(typeof(LegacyMailSave));
            var serializer = new XmlSerializer(typeof(EconomyState));
            var legacy = new LegacyMailSave();
            legacy.Mail.Add(new MailParcel { Player = 1, Items = new List<MailItem>
                { new MailItem { Prefab = "Wood", Amount = 4 } } });
            legacy.TransactionReceipts.Add(new TransactionReceipt { Player = 1, Token = 2, Prefab = "Wood" });
            using (var stream = new MemoryStream())
            {
                legacySerializer.Serialize(stream, legacy);
                stream.Position = 0;
                var state = (EconomyState)serializer.Deserialize(stream);
                Expect(state.CountParcels(1) == 1 && state.Receipt(1, 2) != null, "Legacy mail or receipt XML lost records.");
                stream.SetLength(0);
                stream.Position = 0;
                serializer.Serialize(stream, state);
                stream.Position = 0;
                var restored = (LegacyMailSave)legacySerializer.Deserialize(stream);
                Expect(restored.Mail.Single().Items.Single().Amount == 4 && restored.TransactionReceipts.Single().Token == 2,
                    "Legacy serializer could not read new mail and receipt XML.");
            }
        }

        private static void CheckPaymentJournal()
        {
            var serializer = new XmlSerializer(typeof(PaymentJournal));
            foreach (PaymentStage stage in Enum.GetValues(typeof(PaymentStage)))
            {
                if (stage == PaymentStage.Unknown) continue;
                var journal = new PaymentJournal { Token = 2, Status = stage,
                    Prefabs = new[] { Prefabs.Coins }, Amounts = new[] { 5 } };
                using (var stream = new MemoryStream())
                {
                    serializer.Serialize(stream, journal);
                    stream.Position = 0;
                    var restored = (PaymentJournal)serializer.Deserialize(stream);
                    Expect(restored.Status == stage && restored.Stage == stage.ToString() && restored.Amounts[0] == 5,
                        "Payment journal format changed.");
                }
            }
        }

        private static void CheckShopLimits()
        {
            Expect(ShopLimits.Valid(1, 0) && ShopLimits.Valid(ShopLimits.MaximumUnitPrice, ShopLimits.MaximumBaseStock),
                "Valid shop limits rejected.");
            Expect(!ShopLimits.Valid(0, 1) && !ShopLimits.Valid(1, -1) &&
                !ShopLimits.Valid(ShopLimits.MaximumUnitPrice + 1, 1) &&
                !ShopLimits.Valid(1, ShopLimits.MaximumBaseStock + 1), "Invalid shop limits accepted.");
        }

        private static void CheckPersistence()
        {
            string folder = Path.Combine(Path.GetTempPath(), "ValeriusRegression_" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "record.xml");
            var serializer = new XmlSerializer(typeof(AssignedContract));
            try
            {
                var assignment = new AssignedContract { Merchant = MerchantIdentity.Woodland, ContractId = "test", Tier = 2 };
                assignment.RecordDeposit("Wood", 3, refundable: true);
                XmlFiles.Write(path, serializer, assignment, keepBackup: true);
                assignment.RecordDeposit("Wood", 2, refundable: true);
                XmlFiles.Write(path, serializer, assignment, keepBackup: true);
                using (var stream = File.OpenRead(path))
                {
                    var current = (AssignedContract)serializer.Deserialize(stream);
                    Expect(current.Deposited("Wood") == 5 && current.ContractId == "test", "Current save failed to round trip.");
                }
                using (var stream = File.OpenRead(path + ".bak"))
                    Expect(((AssignedContract)serializer.Deserialize(stream)).Deposited("Wood") == 3, "Previous save backup lost.");
                Expect(!File.Exists(path + ".tmp"), "Temporary file left behind.");
                Expect(XmlFiles.TryReadBackup<AssignedContract>(path, serializer, out var backup, out var error) &&
                    backup.Deposited("Wood") == 3 && error == null, "Valid backup not detected.");
                File.WriteAllText(path + XmlFiles.BackupSuffix, "invalid XML");
                Expect(!XmlFiles.TryReadBackup<AssignedContract>(path, serializer, out _, out error) && error != null,
                    "Corrupt backup was accepted.");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }
    }
    [XmlRoot("EconomyState")]
    public sealed class LegacyMailSave
    {
        public List<MailParcel> Mail { get; set; } = new List<MailParcel>();
        public List<TransactionReceipt> TransactionReceipts { get; set; } = new List<TransactionReceipt>();
    }

    [XmlRoot("EconomyState")]
    public sealed class LegacyStockSave
    {
        public List<MerchantStockEntry> MerchantStocks { get; set; } = new List<MerchantStockEntry>();
    }

    [XmlRoot("EconomyState")]
    public sealed class IndexedStockSave
    {
        private RecordIndex<(string Merchant, string Prefab), MerchantStockEntry> _stocks =
            new RecordIndex<(string Merchant, string Prefab), MerchantStockEntry>(entry => (entry.Merchant, entry.Prefab));

        public MerchantStockEntry[] MerchantStocks
        {
            get => _stocks.Export(entry => entry.Copy());
            set => _stocks = RecordIndex<(string Merchant, string Prefab), MerchantStockEntry>.Import(value,
                entry => (entry.Merchant, entry.Prefab), entry => entry.Copy());
        }
    }
}
