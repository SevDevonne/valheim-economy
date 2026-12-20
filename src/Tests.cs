#if DEBUG
using System;
using System.Linq;
using System.Collections;
using UnityEngine;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private long _testWorld, _testPlayer;
        private bool _testRunning;

        private void RegisterPurchaseTests()
        {
            new Terminal.ConsoleCommand("yamm_test", "Debug tests: [shop|inventory|bounty|development|appearance|shopkeeper|mail|persistence|multiplayer] [visual]. First run yamm_test confirm in a disposable world.",
                (Terminal.ConsoleEvent)RunPurchaseTests, optionsFetcher: () => new List<string> { "confirm", "shop", "inventory", "bounty", "development", "appearance", "shopkeeper", "mail", "persistence", "multiplayer", "visual" });
        }

        private void RunPurchaseTests(Terminal.ConsoleEventArgs args)
        {
            void Report(string message)
            {
                Log.LogInfo("[YAMM Tests] " + message);
                args.Context.AddString("[YAMM Tests] " + message);
            }

            if (_testRunning) { Report("A test run is already active."); return; }
            if (args.Length == 2 && args[1] == "confirm")
            {
                if (!HasHostContext) { Report("Enter the disposable world and character first."); return; }
                _testWorld = WorldUid;
                _testPlayer = Player.m_localPlayer.GetPlayerID();
                Report("Disposable world and character confirmed for this session. Run yamm_test.");
                return;
            }
            string group = args.Length > 1 && args[1] != "visual" ? args[1] : "all";
            bool visual = args.Length > 1 && args[args.Length - 1] == "visual";
            if (args.Length != 1 + (group == "all" ? 0 : 1) + (visual ? 1 : 0) ||
                (group != "all" && group != "shop" && group != "inventory" && group != "bounty" && group != "development" && group != "appearance" && group != "shopkeeper" && group != "mail" && group != "persistence" && group != "multiplayer"))
            { Report("Usage: yamm_test [shop|inventory|bounty|development|appearance|shopkeeper|mail|persistence|multiplayer] [visual]"); return; }
            if (_testWorld == 0 || _testWorld != WorldUid || _testPlayer != Player.m_localPlayer?.GetPlayerID()) { Report("Use a disposable world AND character. Run yamm_test confirm first."); return; }
            if (group == "multiplayer")
            {
                Report("SKIP Multiplayer: requires an independently participating client; no remote assertion protocol is installed.");
                return;
            }
            if (State == null || !HasHostContext || IsMenuOpen || CheckoutBusy ||
                World.SavePending || !LoadHostPurchase() || _hostPurchase != null)
            { Report("Requires a ready host, closed menus and no pending purchases."); return; }
            if (RemoveRestrictions.Value) { Report("Disable RemoveRestrictions before testing."); return; }
            if (visual)
            {
                _testRunning = true;
                StartCoroutine(RunVisualTests(group, Report));
                return;
            }
            bool oldDebug = Player.m_debugMode;
            try
            {
                Player.m_debugMode = false;
                RunTestGroup(group, Report);
            }
            finally { Player.m_debugMode = oldDebug; }
        }

        private void RunTestGroup(string group, Action<string> Report)
        {
            int passed = 0, failed = 0, skipped = 0;
            void Check(string name, bool success, string detail)
            {
                if (success) passed++; else failed++;
                Report((success ? "PASS " : "FAIL ") + name + (success ? "" : ": " + detail));
            }
            void Skip(string name, string reason) { skipped++; Report("SKIP " + name + ": " + reason); }
            bool Matches(int expectedCoins, int actualCoins, int expectedItems, int actualItems, int expectedStock, int actualStock) =>
                expectedCoins == actualCoins && expectedItems == actualItems && expectedStock == actualStock;
            try
            {
                Check("Fault detection", Matches(10, 10, 2, 2, 5, 5) &&
                    !Matches(10, 11, 2, 2, 5, 5) && !Matches(10, 10, 2, 1, 5, 5) &&
                    !Matches(10, 10, 2, 2, 5, 6), "State comparison accepted a deliberately incorrect value.");
                if (group == "all" || group == "inventory" || group == "shop" || group == "shopkeeper")
                {
                    var player = Player.m_localPlayer;
                    var inv = player.GetInventory();
                    var template = CreateInventoryTemplate(Prefabs.Coins);
                    if (template == null) Skip("Inventory delivery", "Coin prefab unavailable.");
                    else
                    {
                        int before = InventoryAmount(Prefabs.Coins);
                        long capacity = GetInventoryCapacity(inv, template, Math.Max(1, template.m_shared.m_maxStackSize));
                        var impossible = new[] { new KeyValuePair<string, long>(Prefabs.Coins, capacity + 1) };
                        Check("Inventory capacity rejection", !CanFitInventoryChanges(impossible) && InventoryAmount(Prefabs.Coins) == before,
                            "Capacity simulation accepted excess items or changed inventory.");
                        if (before == int.MaxValue) throw new InvalidOperationException("Coin balance exceeds test range.");
                        var payment = new[] { new KeyValuePair<string, long>(Prefabs.Coins, -(long)before - 1) };
                        Check("Inventory insufficient payment", !CanFitInventoryChanges(payment) &&
                            !ConsumeLocal(inv, template.m_shared.m_name, before + 1) && InventoryAmount(Prefabs.Coins) == before,
                            "Insufficient payment was accepted or changed inventory.");
                        if (capacity < 1 || before == int.MaxValue) Skip("Inventory delivery and removal", "No capacity for test coins.");
                        else
                        {
                            // Keep original stacks intact: remove only quantities added by this test.
                            var original = inv.GetAllItems().ToDictionary(item => item, item => item.m_stack);
                            int quantity = (int)Math.Min(capacity, Math.Min(3L, int.MaxValue - (long)before));
                            try
                            {
                                int delivered = DeliverItems(player, Prefabs.Coins, quantity, false);
                                Check("Inventory physical delivery", delivered == quantity && InventoryAmount(Prefabs.Coins) == before + quantity,
                                    "Expected " + quantity + " delivered; actual " + delivered + ", balance " + InventoryAmount(Prefabs.Coins));
                            }
                            finally
                            {
                                foreach (var item in inv.GetAllItems().ToArray())
                                {
                                    if (InventoryPrefabName(item) != Prefabs.Coins) continue;
                                    int added = item.m_stack - (original.TryGetValue(item, out int count) ? count : 0);
                                    if (added > 0 && !inv.RemoveItem(item, added))
                                        throw new InvalidOperationException("Could not remove test coins.");
                                }
                                Check("Inventory test resource cleanup", InventoryAmount(Prefabs.Coins) == before &&
                                    original.All(pair => inv.GetAllItems().Contains(pair.Key) && pair.Key.m_stack == pair.Value),
                                    "Original inventory stacks were not restored.");
                            }
                        }
                    }
                }
                if (group == "all" || group == "bounty")
                {
                    var assignment = new AssignedContract();
                    var contract = new BountySpec { Items = new[] { new BountyItem { Prefab = Prefabs.Coins, Amount = 10 } } };
                    assignment.RecordDeposit(Prefabs.Coins, 3, refundable: true);
                    Check("Bounty contribution limits", BountyValidation.Outstanding(contract.Items[0], assignment) == 7 &&
                        BountyValidation.CanAdjustDeposit(assignment, contract, new[] { 7 }, false) &&
                        !BountyValidation.CanAdjustDeposit(assignment, contract, new[] { 8 }, false) &&
                        BountyValidation.CanAdjustDeposit(assignment, contract, new[] { -3 }, false) &&
                        !BountyValidation.CanAdjustDeposit(assignment, contract, new[] { -4 }, false),
                        "Expected remaining 7 and maximum withdrawal 3.");
                }
                if (group == "all" || group == "bounty")
                {
                    var deposit = new AssignedContract();
                    deposit.RecordDeposit(Prefabs.Coins, 5, refundable: true);
                    deposit.RecordDeposit(Prefabs.Coins, 2, test: true);
                    int refund = deposit.WithdrawDeposit(Prefabs.Coins, 3, false);
                    Check("Bounty paid withdrawal", refund == 3 && deposit.Deposited(Prefabs.Coins) == 4 &&
                        deposit.WithdrawableDeposit(Prefabs.Coins, false) == 2, "Expected refund 3, deposit 4, refundable 2.");
                    refund = deposit.WithdrawDeposit(Prefabs.Coins, 2, true);
                    Check("Bounty debug withdrawal", refund == 0 && deposit.Deposited(Prefabs.Coins) == 2 &&
                        deposit.WithdrawableDeposit(Prefabs.Coins, false) == 2, "Free deposits must not produce physical refunds.");
                }
                if ((group == "all" || group == "bounty") && !TestBountyWorkflow(Check, Skip)) return;
                if ((group == "all" || group == "development") && !TestDevelopmentWorkflow(Check, Skip)) return;
                if (group == "all" || group == "development")
                {
                    var state = new EconomyState();
                    string role = EconomyState.Types[0];
                    state.Merchants = new[] { new MerchantState { Id = role, Level = 1 } };
                    var merchant = state.FindMerchant(role);
                    state.AddContribution(merchant, Prefabs.Coins, 10);
                    state.RecordOwnedContribution(role, 1L, 1, Prefabs.Coins, 4);
                    state.RecordOwnedContribution(role, 2L, 1, Prefabs.Coins, 6);
                    var rejected = state.Withdraw(merchant, 1L, Prefabs.Coins, 5, false);
                    Check("Development ownership rejection", !rejected.Success && state.Contributed(merchant, Prefabs.Coins) == 10 &&
                        state.AvailableContribution(merchant, 1L, Prefabs.Coins, false) == 4 &&
                        state.AvailableContribution(merchant, 2L, Prefabs.Coins, false) == 6, "Withdrawal must not consume another player's contribution.");
                    var paid = state.Withdraw(merchant, 1L, Prefabs.Coins, 4, false);
                    Check("Development owned withdrawal", paid.Success && paid.RefundQuantity == 4 &&
                        state.Contributed(merchant, Prefabs.Coins) == 6 && state.AvailableContribution(merchant, 1L, Prefabs.Coins, false) == 0 &&
                        state.AvailableContribution(merchant, 2L, Prefabs.Coins, false) == 6, "Expected refund 4 and remaining other-player contribution 6.");
                }
                if (group == "all" || group == "appearance")
                {
                    Check("Reserved merchant names", EconomyState.Types.All(role => ShopkeeperNames.IsReserved(MerchantIdentity.DisplayName(role))) &&
                        ShopkeeperNames.IsReserved("  haldor  "), "A protected name was accepted.");
                    var suffixes = new Dictionary<int, string> { [1] = "", [2] = "Second", [3] = "Third",
                        [4] = "Fourth", [5] = "Fifth", [9] = "Ninth", [12] = "Twelfth", [19] = "Nineteenth",
                        [20] = "Twentieth", [21] = "Twenty-First", [32] = "Thirty-Second", [99] = "Ninety-Ninth",
                        [100] = "100th", [101] = "101st", [102] = "102nd", [103] = "103rd", [111] = "111th",
                        [112] = "112th", [113] = "113th", [121] = "121st" };
                    var mismatch = suffixes.FirstOrDefault(pair => ShopkeeperNames.DefaultName("Test", pair.Key) !=
                        "Test's Shopkeeper" + (pair.Key == 1 ? "" : " the " + pair.Value));
                    Check("Default name ordinal pattern", mismatch.Key == 0, "Unexpected suffix at ordinal " + mismatch.Key);
                    var state = new EconomyState();
                    state.ReserveDefaultShopkeeperName(1L, "Test's Shopkeeper");
                    Check("Default name ownership", state.DefaultShopkeeperNameTaken("test's shopkeeper", 2L) &&
                        !state.DefaultShopkeeperNameTaken("Test's Shopkeeper", 1L), "Reservation must block other players only.");
                }
                if (group == "all" || group == "shopkeeper")
                {
                    var ledger = new ShopkeeperState { Coins = 25 };
                    ledger.Listings.Add(new ShopkeeperListing { Prefab = Prefabs.Coins, Stock = 7, SellPrice = 3 });
                    bool decoded = ShopkeeperState.TryDecode(ledger.Encode(), out var restored);
                    var row = decoded ? restored.Find(Prefabs.Coins) : null;
                    Check("Shopkeeper ledger round trip", decoded && restored.Coins == 25 && row != null && row.Stock == 7 && row.SellPrice == 3,
                        "Expected earnings 25, stock 7 and price 3 after decoding.");
                }
                if (group == "all" || group == "appearance" || group == "shopkeeper")
                {
                    // Use a detached inventory and read-only drafts of loaded NPCs.
                    // Never commit a draft to a live merchant in this scenario.
                    var firstArmor = CreateInventoryTemplate("ArmorRagsChest");
                    var secondArmor = CreateInventoryTemplate("ArmorLeatherChest");
                    var material = CreateInventoryTemplate("Wood");
                    if (firstArmor == null || secondArmor == null || material == null ||
                        !ShopkeeperEquipment.TryEquipmentSlot(firstArmor, out _, out var firstSlot) ||
                        !ShopkeeperEquipment.TryEquipmentSlot(secondArmor, out _, out var secondSlot) || firstSlot != secondSlot)
                        Skip("Equipment draft", "Two compatible armor prefabs and wood are required.");
                    else
                    {
                        var inventory = new Inventory("YAMM test", null, 4, 2);
                        var items = inventory.GetAllItems();
                        firstArmor.m_stack = secondArmor.m_stack = material.m_stack = 1;
                        firstArmor.m_equipped = secondArmor.m_equipped = material.m_equipped = false;
                        firstArmor.m_gridPos = new Vector2i(0, 0);
                        secondArmor.m_gridPos = new Vector2i(1, 0);
                        material.m_gridPos = new Vector2i(2, 0);
                        items.AddRange(new[] { firstArmor, secondArmor, material });
                        void Exercise(string label, ZDO data, MerchantTuning.AppearanceDefinition outfit)
                        {
                            var draft = new ShopkeeperEquipment.Draft(data, outfit);
                            if (!draft.Valid) { Skip(label + " draft", "Equipment data unavailable."); return; }
                            var original = draft.Item(firstSlot);
                            secondArmor.m_equipped = true;
                            var eligible = draft.Items(inventory).ToArray();
                            Check(label + " equipment filtering", eligible.Contains(firstArmor) &&
                                !eligible.Contains(secondArmor) && !eligible.Contains(material),
                                "Eligible armor missing or equipped armor/material included.");
                            secondArmor.m_equipped = false;
                            bool selected = draft.TryToggle(firstArmor, inventory, out _);
                            Check(label + " equipment selection", selected && draft.Selected(firstArmor) && draft.HasChanges,
                                "First armor was not selected.");
                            bool replaced = draft.TryToggle(secondArmor, inventory, out _);
                            Check(label + " equipment replacement", replaced && draft.Selected(secondArmor) && !draft.Selected(firstArmor),
                                "Replacement did not supersede the first selection.");
                            bool removed = draft.TryToggle(secondArmor, inventory, out _);
                            Check(label + " equipment removal draft", removed && draft.Item(firstSlot) == null,
                                "Removing selected armor did not clear its slot.");
                            var reopened = new ShopkeeperEquipment.Draft(data, outfit);
                            Check(label + " discard equipment draft", reopened.Valid && !reopened.HasChanges &&
                                (original == null ? reopened.Item(firstSlot) == null :
                                    InventoryPrefabName(reopened.Item(firstSlot)) == InventoryPrefabName(original)) &&
                                items.Count == 3 && items.All(item => item.m_stack == 1),
                                "Unsaved edits changed stored equipment or inventory.");
                        }
                        if (group != "shopkeeper")
                        {
                            var terminal = UnityEngine.Object.FindObjectsOfType<EconomyTerminal>().FirstOrDefault(t =>
                                MerchantVisualController.DefaultOutfit(t.MerchantId) != null &&
                                t.GetComponentInParent<ZNetView>()?.IsValid() == true);
                            if (terminal == null) Skip("Merchant equipment draft", "No loaded merchant terminal.");
                            else Exercise("Merchant", terminal.GetComponentInParent<ZNetView>().GetZDO(),
                                MerchantVisualController.DefaultOutfit(terminal.MerchantId));
                        }
                        var shopkeeper = UnityEngine.Object.FindObjectsOfType<ShopkeeperInteraction>().FirstOrDefault(t => t.Data != null);
                        if (shopkeeper == null) Skip("Shopkeeper equipment draft", "No loaded shopkeeper.");
                        else Exercise("Shopkeeper", shopkeeper.Data, null);
                    }
                }
                if (group == "all" || group == "appearance" || group == "shopkeeper")
                {
                    var player = Player.m_localPlayer;
                    var inventory = player.GetInventory();
                    const string first = "ArmorRagsChest", second = "ArmorLeatherChest";
                    var target = UnityEngine.Object.FindObjectsOfType<ShopkeeperInteraction>().FirstOrDefault(m =>
                        m.CanEdit && m.Data != null && m.Data.GetInt("YAMM_Appearance") == 1 &&
                        (m.Data.GetByteArray(ShopkeeperEquipment.Key(VisSlot.Chest)) ?? Array.Empty<byte>()).Length == 0);
                    var a = CreateInventoryTemplate(first);
                    var b = CreateInventoryTemplate(second);
                    if (target == null) Skip("Physical equipment exchange", "Stand near an owned shopkeeper with no custom chest equipment.");
                    else if (a == null || b == null || !ShopkeeperEquipment.TryEquipmentSlot(a, out _, out var slotA) ||
                        !ShopkeeperEquipment.TryEquipmentSlot(b, out _, out var slotB) || slotA != VisSlot.Chest || slotB != slotA)
                        Skip("Physical equipment exchange", "Compatible chest armor unavailable.");
                    else if (InventoryAmount(first) != 0 || InventoryAmount(second) != 0 ||
                        !CanFitInventoryChanges(new[] { new KeyValuePair<string, long>(first, 1), new KeyValuePair<string, long>(second, 1) }))
                        Skip("Physical equipment exchange", "Need two free armor spaces and no test armor already in inventory.");
                    else
                    {
                        var original = inventory.GetAllItems().ToDictionary(item => item, item => item.m_stack);
                        var initial = new ShopkeeperEquipment.Draft(target.Data);
                        if (!initial.Valid) Skip("Physical equipment exchange", "Stored equipment could not be read.");
                        else
                        {
                            int defaultHash = initial.DefaultHash(VisSlot.Chest);
                            bool Commit(ItemDrop.ItemData item, out string error)
                            {
                                var draft = new ShopkeeperEquipment.Draft(target.Data);
                                if (!draft.TryToggle(item, inventory, out error)) return false;
                                return draft.Commit(target, player, out error);
                            }
                            ItemDrop.ItemData Find(string prefab) => inventory.GetAllItems().FirstOrDefault(item => InventoryPrefabName(item) == prefab);
                            string Stored() => InventoryPrefabName(new ShopkeeperEquipment.Draft(target.Data).Item(VisSlot.Chest));
                            try
                            {
                                if (DeliverItems(player, first, 1, false) != 1 || DeliverItems(player, second, 1, false) != 1)
                                    throw new InvalidOperationException("Could not supply test armor.");
                                bool equipped = Commit(Find(first), out string error);
                                bool correct = equipped && InventoryAmount(first) == 0 && InventoryAmount(second) == 1 && Stored() == first;
                                Check("Physical equipment deduction", correct, "Expected first armor stored and removed from inventory. " + error);
                                if (correct)
                                {
                                    bool replaced = Commit(Find(second), out error);
                                    correct = replaced && InventoryAmount(first) == 1 && InventoryAmount(second) == 0 && Stored() == second;
                                    Check("Physical equipment replacement", correct, "Expected first armor returned and second armor stored. " + error);
                                    if (correct)
                                    {
                                        var draft = new ShopkeeperEquipment.Draft(target.Data);
                                        bool removed = draft.TryToggle(draft.Item(VisSlot.Chest), inventory, out error) && draft.Commit(target, player, out error);
                                        Check("Physical equipment removal", removed && InventoryAmount(first) == 1 && InventoryAmount(second) == 1 &&
                                            new ShopkeeperEquipment.Draft(target.Data).Item(VisSlot.Chest) == null && target.Data.GetInt(ZDOVars.s_chestItem) == defaultHash,
                                            "Expected both armor items returned and default chest visual restored. " + error);
                                    }
                                }
                            }
                            finally
                            {
                                var draft = new ShopkeeperEquipment.Draft(target.Data);
                                var remaining = draft.Item(VisSlot.Chest);
                                bool cleared = draft.Valid && (remaining == null ||
                                    ((InventoryPrefabName(remaining) == first || InventoryPrefabName(remaining) == second) &&
                                    draft.TryToggle(remaining, inventory, out _) && draft.Commit(target, player, out _)));
                                if (cleared)
                                    foreach (var item in inventory.GetAllItems().ToArray())
                                        if (!original.ContainsKey(item) && (InventoryPrefabName(item) == first || InventoryPrefabName(item) == second))
                                            inventory.RemoveItem(item, item.m_stack);
                                Check("Physical equipment cleanup", cleared && InventoryAmount(first) == 0 && InventoryAmount(second) == 0 &&
                                    original.All(pair => inventory.GetAllItems().Contains(pair.Key) && pair.Key.m_stack == pair.Value),
                                    "Could not restore equipment or inventory; inspect the disposable test world.");
                            }
                        }
                    }
                }
                if (group == "all" || group == "shop" || group == "shopkeeper")
                {
                    bool QuoteBatch(string[] names, int[] quantities, int[] prices, out long total) =>
                        TryCartQuote(names, quantities, prices, 2, ShopkeeperState.MaxAmount, ShopkeeperState.MaxAmount, out total);
                    var names = new[] { "Wood", "Stone" };
                    Check("Shared cart quote", QuoteBatch(names, new[] { 3, 2 }, new[] { 5, 7 }, out long total) && total == 29,
                        "Expected total 29 for two lines.");
                }
                if (group == "all" || group == "shopkeeper")
                {
                    var player = Player.m_localPlayer;
                    var target = UnityEngine.Object.FindObjectsOfType<ShopkeeperInteraction>().FirstOrDefault(m =>
                        m.InRange(player) && !m.IsOwner(player) && m.Creator > 0 && m.Data != null &&
                        State.MerchantRecord(ShopkeeperKey(m.Data)) != null);
                    if (target == null) Skip("Physical shopkeeper checkout", "Need a nearby non-owned shopkeeper with a saved ledger.");
                    else if (!LoadShopkeeperLedger(target.Data, out string key, out var ledger))
                        Skip("Physical shopkeeper checkout", "Shopkeeper ledger unavailable.");
                    else
                    {
                        var rows = ledger.Listings.Where(row => row.Stock > 0 && row.SellPrice > 0 &&
                            row.Prefab != Prefabs.Coins && SupportsQuantityLedger(row.Prefab) &&
                            CreateInventoryTemplate(row.Prefab) != null).Take(2).ToArray();
                        long total = rows.Sum(row => (long)row.SellPrice);
                        if (rows.Length != 2 || total > ShopkeeperState.MaxAmount - ledger.Coins)
                            Skip("Physical shopkeeper checkout", "Need two distinct priced listings and earnings capacity.");
                        else
                        {
                            string id = target.Data.m_uid.ToString();
                            long buyer = player.GetPlayerID();
                            int price = (int)total;
                            int[] beforeItems = rows.Select(row => InventoryAmount(row.Prefab)).ToArray();
                            int[] beforeStock = rows.Select(row => row.Stock).ToArray();
                            var original = State.MerchantRecord(key);
                            int originalSales = original.Sales?.Length ?? 0;
                            bool Unchanged(int expectedCoins) => InventoryAmount(Prefabs.Coins) == expectedCoins &&
                                rows.Select((row, i) => InventoryAmount(row.Prefab) == beforeItems[i]).All(ok => ok) &&
                                State.MerchantRecord(key).Ledger == original.Ledger &&
                                (State.MerchantRecord(key).Sales?.Length ?? 0) == originalSales;
                            long Send(bool stale)
                            {
                                var packet = new ZPackage();
                                packet.Write(rows.Length);
                                for (int i = 0; i < rows.Length; i++)
                                {
                                    packet.Write(rows[i].Prefab);
                                    packet.Write(1);
                                    packet.Write(stale && i == 1 ? rows[i].SellPrice + 1 : rows[i].SellPrice);
                                }
                                _requestSequence = Math.Max(_requestSequence, DateTime.UtcNow.Ticks);
                                long token = ++_requestSequence;
                                while (State.Receipt(buyer, token) != null) token = ++_requestSequence;
                                HandleShopkeeperRequest(0, buyer, token, null, id, packet.GetBase64(),
                                    (int)ShopkeeperOperation.BuyCart, Array.Empty<int>());
                                return token;
                            }
                            int supplied = price;
                            var changes = rows.Select(row => new KeyValuePair<string, long>(row.Prefab, 1)).ToList();
                            if (supplied > 0) changes.Add(new KeyValuePair<string, long>(Prefabs.Coins, supplied));
                            if ((long)InventoryAmount(Prefabs.Coins) + supplied > int.MaxValue || !CanFitInventoryChanges(changes)) Skip("Physical shopkeeper checkout", "Insufficient space for test payment and delivery.");
                            else
                            {
                                if (supplied > 0 && DeliverItems(player, Prefabs.Coins, supplied, false) != supplied)
                                    throw new InvalidOperationException("Could not supply shopkeeper test payment.");
                                int funded = InventoryAmount(Prefabs.Coins);
                                Send(true);
                                bool rejected = Unchanged(funded) && _hostPurchase == null && !World.SavePending;
                                Check("Shopkeeper atomic cart rejection", rejected, "Stale second price changed payment, stock, sales or inventory.");
                                if (!rejected) return;
                                Send(false);
                                var after = State.MerchantRecord(key);
                                bool decoded = ShopkeeperState.TryDecode(after.Ledger, out var saved);
                                bool settled = decoded && _hostPurchase == null && !World.SavePending &&
                                    InventoryAmount(Prefabs.Coins) == funded - price && saved.Coins == ledger.Coins + price &&
                                    rows.Select((row, i) => saved.Find(row.Prefab)?.Stock == beforeStock[i] - 1 &&
                                        InventoryAmount(row.Prefab) == beforeItems[i] + 1).All(ok => ok);
                                Check("Shopkeeper physical cart settlement", settled, "Payment, delivery, stock, earnings or recovery mismatch.");
                                var sale = after.Sales?.LastOrDefault();
                                Check("Shopkeeper physical sale history", (after.Sales?.Length ?? 0) == originalSales + 1 &&
                                    sale != null && sale.Lines.Length == rows.Length && rows.All(row => sale.Lines.Any(line =>
                                        line.Prefab == row.Prefab && line.Quantity == 1 && line.UnitPrice == row.SellPrice)),
                                    "Sale history does not match the purchased cart.");
                                if (!settled) return;
                            }
                        }
                    }
                }
                if (group == "all" || group == "shopkeeper")
                {
                    var player = Player.m_localPlayer;
                    var target = UnityEngine.Object.FindObjectsOfType<ShopkeeperInteraction>().FirstOrDefault(m =>
                        m.Data != null && m.InRange(player) && m.IsOwner(player) &&
                        State.MerchantRecord(ShopkeeperKey(m.Data)) != null);
                    if (target == null) Skip("Physical earnings collection", "Need a nearby owned shopkeeper.");
                    else if (!LoadShopkeeperLedger(target.Data, out string key, out var ledger) || ledger.Coins <= 0)
                        Skip("Physical earnings collection", "Need saved positive earnings.");
                    else
                    {
                        long owner = player.GetPlayerID();
                        string id = target.Data.m_uid.ToString();
                        int coinsBefore = InventoryAmount(Prefabs.Coins);
                        var original = State.MerchantRecord(key);
                        int amount = ledger.Coins;
                        void Collect(int quantity)
                        {
                            _requestSequence = Math.Max(_requestSequence, DateTime.UtcNow.Ticks);
                            long token = ++_requestSequence;
                            while (State.Receipt(owner, token) != null) token = ++_requestSequence;
                            HandleShopkeeperRequest(0, owner, token, null, id, Prefabs.Coins,
                                (int)ShopkeeperOperation.WithdrawCoins, new[] { quantity, 0 });
                        }
                        bool Unchanged() => InventoryAmount(Prefabs.Coins) == coinsBefore &&
                            State.MerchantRecord(key).Ledger == original.Ledger && _hostPurchase == null && !World.SavePending;
                        if (amount < ShopkeeperState.MaxAmount)
                        {
                            Collect(amount + 1);
                            bool rejected = Unchanged();
                            Check("Excess earnings rejection", rejected, "Excess withdrawal changed balance or ledger.");
                            if (!rejected) return;
                        }
                        if (!CanReceiveShopkeeper(new[] { Prefabs.Coins }, new[] { amount }) ||
                            (long)coinsBefore + amount > int.MaxValue)
                            Skip("Physical earnings collection", "Insufficient inventory capacity for full earnings.");
                        else
                        {
                            Collect(amount);
                            var after = State.MerchantRecord(key);
                            bool settled = ShopkeeperState.TryDecode(after.Ledger, out var saved) && saved.Coins == 0 &&
                                InventoryAmount(Prefabs.Coins) == coinsBefore + amount && _hostPurchase == null && !World.SavePending &&
                                saved.Listings.Count == ledger.Listings.Count && ledger.Listings.All(row =>
                                    saved.Find(row.Prefab)?.Stock == row.Stock && saved.Find(row.Prefab)?.SellPrice == row.SellPrice) &&
                                after.SaleReceiptStart == (after.Sales?.Length ?? 0) && after.SalesPreviouslyCollected == 0 &&
                                (after.Sales?.Length ?? 0) == (original.Sales?.Length ?? 0);
                            Check("Physical earnings collection", settled, "Expected coin balance " + ((long)coinsBefore + amount) +
                                ", actual " + InventoryAmount(Prefabs.Coins) + "; ledger or receipt accounting mismatch.");
                            if (!settled) return;
                            Collect(amount);
                            Check("Empty earnings rejection", InventoryAmount(Prefabs.Coins) == coinsBefore + amount &&
                                State.MerchantRecord(key).Ledger == after.Ledger && _hostPurchase == null && !World.SavePending,
                                "Second collection changed balance or ledger.");
                        }
                    }
                }
                if (group == "all" || group == "mail")
                {
                    var state = new EconomyState();
                    state.Merchants = new[] { new MerchantState { Id = EconomyState.Types[0], Level = 6 } };
                    bool early = state.UnlockMailbox();
                    state.Merchants = new[] { new MerchantState { Id = EconomyState.Types[0], Level = 7 } };
                    bool unlocked = state.UnlockMailbox();
                    Check("Mailbox tier unlock", !early && unlocked && state.MailboxUnlocked && !state.UnlockMailbox(),
                        "Mailbox must unlock once at tier VII.");
                }
                if (group == "all" || group == "mail")
                {
                    var position = Player.m_localPlayer.transform.position;
                    string merchant = EconomyState.Types[0];
                    var quoteState = new EconomyState();
                    quoteState.Merchants = new[] { new MerchantState { Id = merchant, Level = 6 } };
                    string locked = MailboxLocations.QuotePostage(quoteState, merchant, position,
                        MailboxTuning.MinimumPostage, MailboxTuning.PostagePerKilometre, out float lockedKm, out int lockedFee);
                    Check("Locked postage rejection", locked != null && lockedKm == 0 && lockedFee == 0,
                        "Tier VI merchant returned a postage quote.");
                    quoteState.Merchants = new[] { new MerchantState { Id = merchant, Level = 7 } };
                    string failure = MailboxLocations.CheckAccess(quoteState, merchant, position, out var mailbox, out var target);
                    if (failure != null) Skip("Postage calculation", failure);
                    else
                    {
                        double dx = (double)mailbox.x - target.x, dz = (double)mailbox.z - target.z;
                        double distance = Math.Sqrt(dx * dx + dz * dz) / 1000.0;
                        string error = MailboxLocations.QuotePostage(quoteState, merchant, position,
                            MailboxTuning.MinimumPostage, MailboxTuning.PostagePerKilometre, out float km, out int fee);
                        int expected = Math.Max(MailboxTuning.MinimumPostage,
                            UnityEngine.Mathf.CeilToInt((float)distance * MailboxTuning.PostagePerKilometre));
                        Check("Postage calculation", error == null && Math.Abs(km - distance) < 0.0001 && fee == expected,
                            "Expected fee " + expected + ", actual " + fee + "; " + error);
                    }
                }
                if (group == "all" || group == "mail")
                {
                    foreach (bool partial in new[] { false, true })
                    {
                        string testName = partial ? "Partial mail collection" : "Physical mail collection";
                        var player = Player.m_localPlayer;
                        long id = player.GetPlayerID();
                        var inventory = player.GetInventory();
                        var template = CreateInventoryTemplate(Prefabs.Coins);
                        if (_mailPlayer != id || _mailWorld == 0 || !_mailRecoveryLoaded || !MailActionsAvailable ||
                            State.HasClaim(id) || State.CountParcels(id) != 0 || template == null)
                            Skip(testName, "Requires initialized mailbox recovery and an empty inbox with no pending claim.");
                        else if (!MailboxLocations.NearMailbox(player.transform.position, out _))
                            Skip(testName, "Stand near a mailbox.");
                        else
                        {
                            int before = InventoryAmount(Prefabs.Coins);
                            long capacity = GetInventoryCapacity(inventory, template, Math.Max(1, template.m_shared.m_maxStackSize));
                            if (capacity < 2 || before > int.MaxValue - 2 ||
                                (partial && (capacity >= 100000 || capacity > int.MaxValue - (long)before)))
                                Skip(testName, "Requires suitable coin capacity (partial test capped at 100000 coins).");
                            else
                            {
                                int expected = partial ? (int)capacity : 2;
                                int quantity = partial ? expected + 1 : expected;
                                int Remaining() => State.Parcels(id).SelectMany(p => p.Items).Sum(i => i.Amount);
                                var original = inventory.GetAllItems().ToDictionary(item => item, item => item.m_stack);
                                QueueMail(id, new[] { new RewardItemSpec { Prefab = Prefabs.Coins, Amount = quantity } }, true);
                                if (!TryBeginMailClaim(id, Prefabs.Coins, out var claim))
                                {
                                    Check(testName, false, "Could not persist test claim; inspect inbox before retrying.");
                                    return;
                                }
                                else
                                {
                                    AcceptMailOffer(claim.Id, claim.Items.ToArray());
                                    bool settled = InventoryAmount(Prefabs.Coins) == before + expected &&
                                        Remaining() == quantity - expected && !State.HasClaim(id) &&
                                        State.HasAcknowledgement(id, claim.Id) && _mailRecovery == null && !_mailRecoveryBlocked;
                                    Check(testName, settled, "Expected coins " + (before + expected) +
                                        ", actual " + InventoryAmount(Prefabs.Coins) + "; check claim and recovery state.");
                                    if (!settled) return;
                                    if (settled)
                                    {
                                        if (partial)
                                        {
                                            bool cleared = State.RemoveParcelItems(id, DateTime.UtcNow.Ticks,
                                                new Dictionary<string, int> { [Prefabs.Coins] = quantity - expected }, Save);
                                            Check("Partial mail remainder cleanup", cleared && State.CountParcels(id) == 0,
                                                "Could not remove undelivered test coins from mailbox.");
                                        }
                                        foreach (var item in inventory.GetAllItems().ToArray())
                                        {
                                            if (InventoryPrefabName(item) != Prefabs.Coins) continue;
                                            int added = item.m_stack - (original.TryGetValue(item, out int count) ? count : 0);
                                            if (added > 0 && !inventory.RemoveItem(item, added))
                                                throw new InvalidOperationException("Could not remove test mail coins.");
                                        }
                                        Check("Mail resource cleanup", InventoryAmount(Prefabs.Coins) == before &&
                                            original.All(entry => inventory.GetAllItems().Contains(entry.Key) && entry.Key.m_stack == entry.Value),
                                            "Original inventory was not restored.");
                                    }
                                }
                            }
                        }
                    }
                }
                if ((group == "all" || group == "mail") && !TestPostalPurchase(Check, Skip)) return;
                if (group == "all" || group == "persistence")
                {
                    string role = EconomyState.Types[0];
                    var state = new EconomyState();
                    state.Merchants = new[] { new MerchantState { Id = role, Level = 3 } };
                    var assignment = new AssignedContract { Merchant = role, Player = 1, ContractId = "test", AssignedUtcTicks = 1 };
                    assignment.RecordDeposit(Prefabs.Coins, 4, refundable: true);
                    state.AddAssignment(assignment);
                    state.AddContribution(state.FindMerchant(role), Prefabs.Coins, 6);
                    state.RecordOwnedContribution(role, 1L, 3, Prefabs.Coins, 6);
                    state.ReserveDefaultShopkeeperName(1L, "Test's Shopkeeper");
                    state.AddParcel(new MailParcel { Player = 1, Arrives = 100, Items = new List<MailItem> {
                        new MailItem { Prefab = Prefabs.Coins, Amount = 8 } } });
                    var serializer = new System.Xml.Serialization.XmlSerializer(typeof(EconomyState));
                    EconomyState restored;
                    using (var writer = new System.IO.StringWriter())
                    {
                        serializer.Serialize(writer, state);
                        restored = WorldStorage.DeserializeSnapshot(writer.ToString());
                    }
                    Check("Economy XML round trip", restored.Tier(role) == 3 &&
                        restored.Assigned(role, 1)?.WithdrawableDeposit(Prefabs.Coins, false) == 4 &&
                        restored.Contributed(restored.FindMerchant(role), Prefabs.Coins) == 6 &&
                        restored.AvailableContribution(restored.FindMerchant(role), 1L, Prefabs.Coins, false) == 6 &&
                        restored.DefaultShopkeeperName(1L) == "Test's Shopkeeper" &&
                        restored.Parcels(1).Single().Items.Single().Amount == 8,
                        "Tier, refundable bounty, owned contribution, name or mail changed after XML round trip.");
                }
                if (group == "all" || group == "shop") TestMerchantCart(Check, Skip);
            }
            catch (Exception error) { failed++; Report("FAIL Exception: " + error); }
            finally { if (group == "all") Skip("Multiplayer", "Independent client verification is not implemented."); Report($"Results: {passed} passed, {failed} failed, {skipped} skipped. Stop if purchase recovery is pending."); }
        }
        // Supply test resources separately from the player's existing balance, through normal delivery.
        private bool SupplyTest(IEnumerable<KeyValuePair<string, int>> requirements)
        {
            var missing = requirements.GroupBy(x => x.Key)
                .Select(g => new KeyValuePair<string, long>(g.Key,
                    g.Sum(x => (long)x.Value)))
                .Where(x => x.Value > 0).ToArray();
            if (missing.Any(x => x.Value > int.MaxValue - (long)InventoryAmount(x.Key)) || !CanFitInventoryChanges(missing)) return false;
            foreach (var item in missing)
                if (DeliverItems(Player.m_localPlayer, item.Key, (int)item.Value, false) != item.Value)
                    throw new InvalidOperationException("Could not supply " + item.Key + ".");
            return true;
        }

        private CartOrder[] TestListings(string merchant = null) => MerchantBuyCatalog.All
            .Where(x => (merchant == null || x.Merchant == merchant) && x.Prefab != Prefabs.Coins &&
                CreateInventoryTemplate(x.Prefab) != null && ValidateOrder(x, 1, _mailPlayer, false, out _) == PurchaseStatus.Ready)
            .Select(x => new CartOrder { Listing = x, Quantity = 1,
                UnitPrice = MerchantBuyCatalog.DiscountedUnitPrice(x, State.Tier(x.Merchant), State) })
            .Where(x => x.UnitPrice > 0).ToArray();

        private int TestStock(CartOrder order) =>
            State.AvailableStock(order.Listing.Merchant, order.Listing.Prefab, order.Listing.BaseStock);

        private void TestMerchantCart(Action<string, bool, string> check, Action<string, string> skip)
        {
            EnsurePlayerCommissionAssignments();
            var rows = TestListings().GroupBy(x => x.Listing.Merchant)
                .Select(g => g.GroupBy(x => x.Listing.Prefab).Select(x => x.First()).Take(2).ToArray())
                .FirstOrDefault(x => x.Length == 2 && x.Sum(y => (long)y.UnitPrice) <= int.MaxValue &&
                    CreateInventoryTemplate(x[0].Listing.Prefab).m_shared.m_name != CreateInventoryTemplate(x[1].Listing.Prefab).m_shared.m_name);
            if (rows == null) { skip("Merchant cart", "Need two available items from the same merchant."); return; }
            var names = rows.Select(x => x.Listing.Prefab).ToArray();
            var input = rows.SelectMany(x => new[] { 1, x.UnitPrice }).ToArray();
            int cost = rows.Sum(x => x.UnitPrice);
            int[] stock = rows.Select(TestStock).ToArray(), items = names.Select(InventoryAmount).ToArray();
            int originalCoins = InventoryAmount(Prefabs.Coins);
            bool unchanged(int coins) => InventoryAmount(Prefabs.Coins) == coins &&
                rows.Select(TestStock).SequenceEqual(stock) && names.Select(InventoryAmount).SequenceEqual(items) &&
                _hostPurchase == null && !World.SavePending;
            var stale = (int[])input.Clone();
            stale[3] = stale[3] == int.MaxValue ? stale[3] - 1 : stale[3] + 1;
            bool rejected = !TryPurchaseCart(rows[0].Listing.Merchant, _mailPlayer, names, stale, 0, false, false, out var invalid, out int invalidTotal) &&
                invalid == null && invalidTotal == 0 && unchanged(originalCoins);
            check("Merchant atomic stale-line rejection", rejected, "Invalid second line changed the cart or state.");
            if (!rejected) return;
            if (!TryPurchaseCart(rows[0].Listing.Merchant, _mailPlayer, names, input, 0, false, false, out var cart, out int total) || total != cost)
            { check("Merchant cart quote", false, "Valid two-line quote rejected."); return; }

            // Only lower the balance during the rejection test. Restore it before funding the successful transaction.
            int removed = Math.Max(0, originalCoins - (cost - 1));
            var template = CreateInventoryTemplate(Prefabs.Coins);
            if (template == null) { skip("Merchant cart payment", "Coin prefab unavailable."); return; }
            if (removed > 0 && !ConsumeLocal(Player.m_localPlayer.GetInventory(), template.m_shared.m_name, removed))
                throw new InvalidOperationException("Could not prepare insufficient payment.");
            bool paymentRejected;
            try
            {
                var result = PurchaseHostCart(cart, cost);
                paymentRejected = result == HostPurchaseStatus.PaymentChanged && unchanged(originalCoins - removed);
                check("Merchant atomic insufficient-payment rejection", paymentRejected, "Payment, stock or inventory changed: " + result);
            }
            finally
            {
                if (removed > 0 && _hostPurchase == null && !World.SavePending &&
                    DeliverItems(Player.m_localPlayer, Prefabs.Coins, removed, false) != removed)
                    throw new InvalidOperationException("Could not restore temporarily removed coins.");
            }
            if (!paymentRejected) return;
            if (!CanFitInventoryChanges(new[] {
                new KeyValuePair<string, long>(Prefabs.Coins, cost),
                new KeyValuePair<string, long>(Prefabs.Coins, -cost)
            }.Concat(names.Select(x => new KeyValuePair<string, long>(x, 1)))) ||
                !SupplyTest(new[] { new KeyValuePair<string, int>(Prefabs.Coins, cost) }) || !CanFitDirectCart(cart, false))
            { skip("Merchant atomic checkout", "Need inventory space for the two-line purchase."); return; }

            int funded = InventoryAmount(Prefabs.Coins);
            var status = PurchaseHostCart(cart, cost);
            if (status == HostPurchaseStatus.Delivered) FinishCartPurchase();
            else if (status != HostPurchaseStatus.Pending) StopCartCheckout();
            bool success = status == HostPurchaseStatus.Delivered && InventoryAmount(Prefabs.Coins) == funded - cost && funded - cost == originalCoins &&
                rows.Select(TestStock).SequenceEqual(stock.Select(x => x - 1)) &&
                names.Select(InventoryAmount).SequenceEqual(items.Select(x => x + 1)) && _hostPurchase == null && !World.SavePending;
            check("Merchant atomic two-line checkout", success, "Expected one debit, both stock reductions and both deliveries; status " + status);
        }

        private bool TestBountyWorkflow(Action<string, bool, string> check, Action<string, string> skip)
        {
            var player = Player.m_localPlayer;
            long id = player.GetPlayerID();
            try
            {
                foreach (string role in EconomyState.Types)
                {
                    ShowInfo(role, false, null);
                    OpenCommissionContributionPicker();
                    var contract = _commissionDepositContract;
                    var assignment = CurrentAssignment();
                    if (contract == null || assignment == null || !BountyOffer.SameContract(contract, CurrentContract()) ||
                        State.CooldownRemainingTicks(role, id, DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value) > 0) continue;
                    var names = contract.Items.Select(x => x.Prefab).ToArray();
                    var outstanding = contract.Items.Select(x => BountyValidation.Outstanding(x, assignment)).ToArray();
                    if (outstanding.All(x => x == 0) || names.Distinct().Count() != names.Length ||
                        !SupplyTest(names.Select((x, i) => new KeyValuePair<string, int>(x, outstanding[i])))) continue;

                    int index = Array.FindIndex(outstanding, x => x > 0);
                    string item = names[index];
                    int originalDeposit = assignment.Deposited(item), amountBefore = InventoryAmount(item);
                    bool limit = CommissionDepositLimit(contract.Items[index], assignment) == Math.Min(outstanding[index], amountBefore);
                    check("Bounty contribution slider limit", limit, "Limit does not match inventory and outstanding quantity.");
                    if (!limit) return false;
                    _commissionDepositAmounts[index] = 1;
                    SubmitCommissionDeposit();
                    var partial = State.Assigned(role, id);
                    bool deposited = partial != null && partial.Deposited(item) == originalDeposit + 1 &&
                        InventoryAmount(item) == amountBefore - 1 && !World.SavePending;
                    check("Bounty physical contribution", deposited, "Inventory or deposited quantity did not change by one.");
                    if (!deposited) return false;
                    var saved = WorldStorage.Load(World.HostUid).Assigned(role, id);
                    bool persisted = saved != null && saved.Deposited(item) == originalDeposit + 1 &&
                        saved.WithdrawableDeposit(item, false) == partial.WithdrawableDeposit(item, false);
                    check("Bounty partial contribution saved to disk", persisted, "Saved contribution differs from live state.");
                    if (!persisted) return false;

                    OpenCommissionContributionPicker();
                    _commissionDepositAmounts[index] = -1;
                    SubmitCommissionDeposit();
                    bool refunded = State.Assigned(role, id)?.Deposited(item) == originalDeposit &&
                        InventoryAmount(item) == amountBefore && !World.SavePending;
                    check("Bounty physical withdrawal", refunded, "Refund or contribution amount differs.");
                    if (!refunded) return false;

                    OpenCommissionContributionPicker();
                    _commissionDepositAmounts = outstanding;
                    int[] before = names.Select(InventoryAmount).ToArray();
                    SubmitCommissionDeposit();
                    var complete = State.Assigned(role, id);
                    bool full = complete != null && contract.Items.All(x => complete.Deposited(x.Prefab) == x.Amount) &&
                        names.Select(InventoryAmount).SequenceEqual(before.Select((x, i) => x - outstanding[i])) && !World.SavePending;
                    check("Bounty full contribution", full, "Bounty or inventory did not reflect full deposit.");
                    if (!full) return false;
                    _contract = CurrentContract();
                    if (!CanFitRewards(BountyOffer.AllRewards(contract)))
                    { skip("Bounty completion", "Need inventory space for reward; full contribution remains saved."); return true; }
                    var rewards = BountyOffer.AllRewards(contract).Where(x => x.Amount > 0).GroupBy(x => x.Prefab)
                        .ToDictionary(x => x.Key, x => x.Sum(y => (long)y.Amount));
                    var balances = rewards.Keys.ToDictionary(x => x, InventoryAmount);
                    var leader = State.Leaderboard.FirstOrDefault(x => x.Player == id && x.Merchant == role);
                    int trades = leader?.Trades ?? 0;
                    long earned = leader?.CoinsEarned ?? 0;
                    OpenTradeConfirmation();
                    ExecuteTrade();
                    var after = State.Leaderboard.FirstOrDefault(x => x.Player == id && x.Merchant == role);
                    bool settled = _settlementCompleted && after != null && after.Trades == trades + 1 &&
                        after.CoinsEarned == earned + contract.RewardCoins && State.LastTradeUtcTicks(role, id) > 0 &&
                        rewards.All(x => InventoryAmount(x.Key) == balances[x.Key] + x.Value) && !World.SavePending;
                    check("Bounty completion and physical rewards", settled, "Reward, leaderboard or saved settlement mismatch.");
                    return settled;
                }
                skip("Physical bounty", "No active incomplete bounty with suitable inventory capacity.");
                return true;
            }
            finally { CloseMerchantWindow(); ResetSettlement(); }
        }

        private bool TestDevelopmentWorkflow(Action<string, bool, string> check, Action<string, string> skip)
        {
            long player = Player.m_localPlayer.GetPlayerID();
            try
            {
                foreach (string role in EconomyState.Types)
                {
                    var state = State.FindMerchant(role);
                    if (state == null || state.Level >= Progression.MaximumTier || state.ConstructionEndsUtcTicks != 0) continue;
                    ShowInfo(role, true, null);
                    OpenContributionPicker();
                    int index = Array.FindIndex(_pickerItems, x => MerchantUpgradeCatalog.RemainingAmount(State, state, x.Prefab) > 0 &&
                        CreateInventoryTemplate(x.Prefab) != null);
                    if (index < 0) continue;
                    string prefab = _pickerItems[index].Prefab;
                    if (!SupplyTest(new[] { new KeyValuePair<string, int>(prefab, 1) })) continue;
                    int before = InventoryAmount(prefab), contributed = State.Contributed(state, prefab);
                    int owned = State.AvailableContribution(state, player, prefab, false);
                    _selectedUpgradeAmounts[index] = 1;
                    SubmitMaterialAdjustments();
                    state = State.FindMerchant(role);
                    bool deposited = InventoryAmount(prefab) == before - 1 &&
                        State.Contributed(state, prefab) == contributed + 1 &&
                        State.AvailableContribution(state, player, prefab, false) == owned + 1 && !World.SavePending;
                    check("Development physical contribution", deposited, "Inventory, contribution total or ownership mismatch.");
                    if (!deposited) return false;
                    OpenContributionPicker();
                    index = Array.FindIndex(_pickerItems, x => x.Prefab == prefab);
                    if (index < 0) { check("Development withdrawal", false, "Contributed item is missing from picker."); return false; }
                    _selectedUpgradeAmounts[index] = -1;
                    SubmitMaterialAdjustments();
                    state = State.FindMerchant(role);
                    bool refunded = InventoryAmount(prefab) == before && State.Contributed(state, prefab) == contributed &&
                        State.AvailableContribution(state, player, prefab, false) == owned && !World.SavePending;
                    check("Development physical withdrawal", refunded, "Inventory, contribution total or ownership mismatch.");
                    if (refunded)
                    {
                        var template = CreateInventoryTemplate(prefab);
                        if (template == null || !ConsumeLocal(Player.m_localPlayer.GetInventory(), template.m_shared.m_name, 1))
                            throw new InvalidOperationException("Could not remove returned development test material.");
                    }
                    return refunded;
                }
                skip("Physical development", "No idle merchant needing an available material.");
                return true;
            }
            finally { CloseMerchantWindow(); }
        }

        private bool TestPostalPurchase(Action<string, bool, string> check, Action<string, string> skip)
        {
            var player = Player.m_localPlayer;
            long id = player.GetPlayerID();
            if (!MailboxLocations.NearMailbox(player.transform.position, out _) || !CanQueueMail(id) ||
                State.CountParcels(id) != 0 || State.HasClaim(id))
            { skip("Postal purchase", "Stand near a mailbox with an empty inbox."); return true; }
            try
            {
                foreach (string role in EconomyState.Types)
                {
                    if (QuotePostage(role, player.transform.position, out float km, out int fee) != null || fee <= 0) continue;
                    OpenMailbox(null);
                    SelectMailMerchant(role);
                    if (!MailMode || Postage != fee) { check("Postal menu quote", false, "Postal menu did not accept valid quote."); return false; }
                    var row = TestListings(role).FirstOrDefault(x => (long)x.UnitPrice + fee <= TransferLimits.MaximumItemAmount);
                    if (row == null) continue;
                    int cost = row.UnitPrice + fee;
                    if (!SupplyTest(new[] { new KeyValuePair<string, int>(Prefabs.Coins, cost) })) continue;
                    int coins = InventoryAmount(Prefabs.Coins), goods = InventoryAmount(row.Listing.Prefab), stock = TestStock(row);
                    _cartOrders.Clear();
                    _cartOrders.Add(row);
                    _cartTotal = row.UnitPrice;
                    StartMailCheckout();
                    var parcels = State.Parcels(id).ToArray();
                    bool sent = InventoryAmount(Prefabs.Coins) == coins - cost && InventoryAmount(row.Listing.Prefab) == goods &&
                        TestStock(row) == stock - 1 && parcels.Length == 1 &&
                        parcels[0].Items.Count == 1 && parcels[0].Items[0].Prefab == row.Listing.Prefab &&
                        parcels[0].Items[0].Amount == 1 && !World.SavePending;
                    check("Postal purchase and postage payment", sent, "Expected purchase plus postage debit, reserved stock and one queued item.");
                    return sent;
                }
                skip("Postal purchase", "No eligible tier VII merchant or purchasable listing.");
                return true;
            }
            finally { CloseMerchantWindow(); }
        }
        private IEnumerator RunVisualTests(string group, Action<string> report)
        {
            bool oldDebug = Player.m_debugMode;
            var player = Player.m_localPlayer;
            long world = WorldUid;
            int passed = 0, failed = 0, skipped = 0;
            void CheckVisual(string name, bool success)
            {
                if (success) passed++; else failed++;
                report((success ? "PASS " : "FAIL ") + name);
            }
            bool StillHere() => player != null && Player.m_localPlayer == player && WorldUid == world && !player.IsDead();
            bool Rendered(MenuPage page) => _navigation.Page == page && _window.Root != null &&
                _window.Page != null && _window.Page.transform.gameObject.activeInHierarchy;
            bool Near(Transform target) => target != null &&
                (player.transform.position - target.position).sqrMagnitude <= MerchantAccess.InteractionRangeSquared;
            var pages = new List<(string Label, MenuPage Page, Action Open, Action Verify, bool Debug)>();
            void Add(string name, MenuPage page, Action open, Action verify = null, bool debug = false) =>
                pages.Add((name, page, open, verify, debug));
            try
            {
                if (!NativeMenuAvailable) { report("SKIP Visual: game UI not ready."); yield break; }
                var terminals = UnityEngine.Object.FindObjectsOfType<EconomyTerminal>().Where(x => Near(x.transform)).ToArray();
                var merchant = terminals.FirstOrDefault(x => !x.Upgrade && !x.IsLeaderboard);
                var development = terminals.FirstOrDefault(x => x.Upgrade && !x.IsLeaderboard);
                var board = terminals.FirstOrDefault(x => x.IsLeaderboard);
                var mailbox = UnityEngine.Object.FindObjectsOfType<MailboxTerminal>().FirstOrDefault(x => Near(x.transform));
                var shops = UnityEngine.Object.FindObjectsOfType<ShopkeeperInteraction>().Where(x => x.InRange(player)).ToArray();
                var owner = shops.FirstOrDefault(x => x.IsOwner(player));
                var other = shops.FirstOrDefault(x => !x.IsOwner(player));
                if (group == "all" || group == "shop" || group == "bounty")
                    Add("Merchant shop and bounty menu", MenuPage.Commerce,
                        merchant == null ? (Action)null : () => ShowInfo(merchant.MerchantId, false, merchant.transform),
                        () =>
                        {
                            CheckVisual("Shop and bounty controls", _nativeCartButton != null && _nativeCartReset != null && _bountyAdjust != null);
                            var row = _nativeStockRows.Values.FirstOrDefault(x => x.Listing != null && x.Limit > 0);
                            if (row == null) { skipped++; report("SKIP Cart controls: no available row."); return; }
                            SelectMerchantQuantity(row, 1);
                            RefreshShopStock(forceText: true);
                            ReadCart(null, out int amount, out long cost);
                            CheckVisual("Cart price and selection", amount == 1 && cost > 0 && _nativeCartReset.interactable);
                            int balance = InventoryAmount(Prefabs.Coins);
                            if (cost > balance)
                                CheckVisual("Unaffordable cart disables checkout", !_nativeCartButton.interactable && _nativeWallet != null &&
                                    _nativeWallet.Label.text.TrimStart().StartsWith("-"));
                            else { skipped++; report("SKIP Negative balance: selected row is affordable."); }
                        });
                if (group == "all" || group == "development")
                    Add("Development menu", MenuPage.Development,
                        development == null ? (Action)null : () => ShowInfo(development.MerchantId, true, development.transform));
                if (group == "all")
                    Add("Leaderboard", MenuPage.Leaderboard, board == null ? (Action)null : () => OpenLeaderboard(board.transform));
                if (group == "all" || group == "appearance")
                    Add("Merchant editor", MenuPage.MerchantAppearance,
                        merchant == null ? (Action)null : () => OpenMerchantAppearance(merchant),
                        () => CheckVisual("Merchant 3D preview exists", _merchantPreviewRig != null && _merchantPreviewGear != null &&
                            _merchantPreviewTexture != null && _merchantPreviewTexture.IsCreated()), true);
                if (group == "all" || group == "shopkeeper" || group == "appearance")
                    Add("Owned shopkeeper editor", MenuPage.PlayerAppearance,
                        owner == null ? (Action)null : () => OpenShopkeeper(owner, MenuPage.PlayerAppearance),
                        () => CheckVisual("Shopkeeper 3D preview exists", _merchantPreviewRig != null && _merchantPreviewTexture != null &&
                            _merchantPreviewTexture.IsCreated()));
                if (group == "all" || group == "shopkeeper")
                {
                    Add("Owned shopkeeper stock", MenuPage.PlayerStock, owner == null ? (Action)null : () => OpenShopkeeper(owner, MenuPage.PlayerStock));
                    Add("Other shopkeeper trade", MenuPage.PlayerTrade, other == null ? (Action)null : () => OpenShopkeeper(other, MenuPage.PlayerTrade));
                }
                if (group == "all" || group == "mail")
                    Add("Mailbox menu", MenuPage.Mailbox, mailbox == null ? (Action)null : () => OpenMailbox(mailbox.transform));
                report("Visual tests: close the console and watch the menus. Keep your character still.");
                yield return new WaitForSecondsRealtime(2f);
                foreach (var page in pages)
                {
                    if (!StillHere()) { report("Visual test stopped: player or world changed."); yield break; }
                    if (page.Open == null) { skipped++; report("SKIP " + page.Label + ": no nearby target."); continue; }
                    Player.m_debugMode = page.Debug;
                    bool opened = false;
                    try
                    {
                        page.Open();
                        RefreshNativeMenu();
                        opened = Rendered(page.Page);
                        CheckVisual(page.Label, opened);
                        if (opened) page.Verify?.Invoke();
                    }
                    catch (Exception error) { failed++; report("FAIL " + page.Label + ": " + error.Message); }
                    if (!opened) { CloseMerchantWindow(); continue; }
                    yield return new WaitForSecondsRealtime(2f);
                    if (!StillHere()) yield break;
                    if (_navigation.Page == MenuPage.Commerce && _nativeCartReset != null && _nativeCartReset.interactable)
                    {
                        _nativeCartReset.onClick.Invoke();
                        ReadCart(null, out int amount, out long cost);
                        CheckVisual("Cart refresh clears selection", amount == 0 && cost == 0 && !_nativeCartButton.interactable);
                        yield return new WaitForSecondsRealtime(1f);
                    }
                    if (!StillHere()) yield break;
                    if (_navigation.Page == page.Page && _windowClose != null && _windowClose.interactable)
                    {
                        _windowClose.onClick.Invoke();
                        CheckVisual(page.Label + " X closes menu", !IsMenuOpen);
                    }
                    else CloseMerchantWindow();
                    RefreshNativeMenu();
                    yield return new WaitForSecondsRealtime(.5f);
                }
                report($"Visual results: {passed} passed, {failed} failed, {skipped} skipped.");
                if (StillHere() && HasHostContext && !RemoveRestrictions.Value && !IsMenuOpen && !CheckoutBusy && !World.SavePending && _hostPurchase == null)
                {
                    Player.m_debugMode = false;
                    RunTestGroup(group, report);
                }
            }
            finally
            {
                if (StillHere())
                {
                    if (IsMenuOpen) CloseMerchantWindow();
                    Player.m_debugMode = oldDebug;
                }
                _testRunning = false;
            }
        }
    }
}
#endif
