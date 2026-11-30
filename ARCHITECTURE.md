# Valerius Economy Architecture

Developer reference for the current implementation. Player instructions belong in the README; coding conventions belong in DEVELOPMENT.md.

## Structure

The mod targets .NET Framework 4.8 and uses BepInEx, Harmony, Jötunn and Valheim's Unity assemblies. `src/Plugin.cs` is the entry point. Feature files extend the same partial `Plugin` class where they need shared Unity, network or menu state. Independent business rules and records remain in their existing classes. A folder is a responsibility boundary, not necessarily a separate runtime service.

All paths below are relative to `src/Economy/` unless otherwise noted.

| Area | Responsibility | Entry points |
| --- | --- | --- |
| State | Authoritative economy, merchant progression, contributions, stock, bounties, mail and receipts | `State/EconomyState.cs`, `State/Lifecycle.cs`, feature-specific state files |
| Tuning | Embedded developer balance tables and validation | `Tuning.cs`, `Tuning/` |
| Trading | Shop eligibility, pricing, payment and purchase delivery | `Trading/ShopCatalog.cs`, `Trading/Purchases.cs`, `Trading/HostPurchase.cs` |
| Bounties | Offer generation, assignment, material validation and settlement | `Bounties/OfferRotation.cs`, `Bounties/Assignment.cs`, `Bounties/Settlement.cs` |
| Development | Boss gates, requirements, construction and contributions | `Development/Progression.cs`, `Development/Upgrades.cs`, `Development/Adjustments.cs` |
| Mail | Postal quotes, orders, delivery, claims and unlocks | `Mail/MailTransactions.cs`, `Mail/Claims.cs`, `Mail/MailRecovery.cs`, `Mail/Unlock.cs` |
| Network | Request validation, preparation, commitment, recovery and snapshots | `Networking/Network.cs`, `Networking/MerchantRequests.cs`, `Networking/Commit.cs`, `Networking/MerchantReplies.cs` |
| Menu | Session navigation, shop, development, mailbox and leaderboard UI | `Menu/Session.cs`, `Menu/Window.cs`, `Menu/MenuNavigation.cs`, `Menu/Components/` |
| Merchants | Identity, prefab registration, generation, placement, map discovery and visuals | `Merchants/Identity.cs`, `Merchants/MerchantRegistration.cs`, `Merchants/Generation.cs`, `Merchants/Stalls/` |
| Location generator | Native location integration, terrain preparation, reservations and vegetation | `src/LocationGenerator/` |
| Compatibility | Optional mod items and reward integration | `Compatibility/` |

## Runtime lifecycle

1. `Plugin.Awake()` loads and validates tuning, binds configuration, initializes location generation, registers catalogs and applies Harmony patches.
2. Jötunn registration callbacks register prefabs and locations when the relevant game data becomes available.
3. `Plugin.Update()` coordinates mail and payment recovery, networking, menu input, world progression and mailbox unlocks.
4. The host opens the economy associated with the world UID. `UpdateWorld()` advances the economy on a one-second tick using UTC deadlines. Clients receive snapshots instead of advancing authoritative state.
5. World shutdown saves authoritative state and releases menu and generation resources.

## Economy state and persistence

`EconomyState` owns the economic records. Use its mutation methods rather than modifying detached records returned for reading. Private collections and indexes support stock, market, bounty, contribution and transaction lookups. Serialized properties preserve the existing XML format.

`WorldSession<EconomyState>` owns the loaded state, host UID, revision and pending-save status. `WorldStorage` reads and writes `BepInEx/config/ValeriusEconomy/world_<uid>.xml`. `XmlFiles` writes through temporary files and retains the previous save as a backup. An unreadable primary save stops the economy; backup recovery is manual to avoid replaying committed transactions.

`TryPersist()` applies a change and restores its checkpoint if saving fails. Purchase-specific checkpoints avoid copying unrelated state. Multi-system operations retain full in-memory checkpoints. A visible revision is published after a successful save; journal-only saves do not normally increment it.

## Transactions and networking

```text
Player interaction -> Menu -> local host operation OR remote RPC
                                      |
                           Host validates and commits
                                      |
                           Save -> receipt / snapshot
                                      |
                           Delivery -> acknowledgement
```

- The host validates permissions, merchant access, offer identity, item amounts, price, stock and relevant world state. Client UI checks are not authorization.
- Remote transactions use typed request/reply kinds and preserve the existing wire identifiers. Prepared transactions reserve the required state before the client pays. The commit path records outcomes for recovery and acknowledgement.
- Host purchases and remote payments retain separate recovery paths where their responsibilities differ. Mail claims have their own delivery recovery. Not every local transaction uses the purchase journal.
- Character inventory and world drops are saved separately by Valheim. A journal cannot guarantee atomic persistence across those files. Ambiguous interrupted mutations require reconciliation rather than automatic replay.
- Snapshots filter player-specific records to the recipient and omit private mail, receipt and reservation records. Revisions and request limits guard synchronization. The connection handshake requires matching mod versions and synchronizes terrain data; it does not compare DLL or blueprint hashes.

## Rules and tuning

The XML files in `Tuning/` are embedded developer resources, not player configuration files. Edit the relevant file and rebuild. `EconomySettings.cs` contains player/server configuration; location generator settings are bound in `src/LocationGenerator/Registration.cs`.

| Change | Source |
| --- | --- |
| Commodity values and eligibility | `Tuning/Commodities.xml`, `Bounties/BountyCatalog.cs` |
| Purchase prices and base stock | `Tuning/Shop.xml`, `Trading/ShopCatalog.cs` |
| Reward budgets and Grand Bounties | `Tuning/Bounties.xml`, `Bounties/BountyRewards.cs` |
| Tier unlocks, discounts and development requirements | `Tuning/Upgrades.xml`, `Development/Progression.cs` |
| Inflation and supply/demand | `Tuning/Market.xml`, `State/MarketState.cs` |
| Merchant generation and appearance | `Tuning/Generation.xml`, `Tuning/Merchants.xml` |
| Trader exit dialogue | `Tuning/Dialogue.xml`, `Menu/Session.cs` |
| Mailbox recipe, delivery and postage | `Tuning/Mail.xml` |
| Optional integrations | `Tuning/Compatibility.xml`, `Compatibility/` |

Progression benefits come from `Tuning.Progression`. Grand Bounties unlock at IV, discounts cap at 20% at V, Thriving Economy unlocks at VI and remote trading at VII. Keep presentation and gameplay checks aligned with this source. Do not rename persisted identifiers when changing display labels.

## UI and world integration

`MenuNavigation` tracks the active page and dialog. `Window.cs` owns the Unity root, refresh cycle and content rebuilds. Server revisions still synchronize the complete authoritative snapshot. `MenuContent.cs` compares the visible page data before requesting a rebuild. Stock, prices, shop totals, feedback, timers and quantity controls update in place when the visible structure is unchanged. Defer row movement and non-navigation rebuilds during held or focused input. `Gallery.cs` supplies preview data and read-only menu exports; it is not a separate production UI implementation.

`MerchantGeneration` registers native locations with discovery icons. New merchant locations generate between 500 and 5000 metres from the world centre, with no additional minimum spacing between merchants. Native zone occupancy and generator footprint protection still apply; saved locations are not relocated. `MapPins.cs` maps them to the trader icon and merchant display names. `StallController` builds the active tier from cached blueprints; `TerminalLayout` shares placement calculations with the interaction validation path. Blueprint changes require restart. `StallPaint` restores captured paint through locally owned terrain compilers once per blueprint transition, including existing stalls without a paint stamp. Empty cells and blueprints without paint do not alter the ground; height remains the generator’s responsibility. Protected decorations share the interaction and hover restriction. Trader names use persistent native NPC text within the normal dialogue range. Local exit dialogue temporarily adds a line without removing the name. Normal hammer placement of official merchant stalls is admin-only, independent of economy test mode. This is client-side placement enforcement, not protection against a modified client.

Mailbox bounty contributions use the same immediate inventory transfers as direct contributions. They require valid remote merchant access but no postage, parcel capacity or raven dispatch. Only remote shop purchases and bounty settlements create postal transactions.

`MailPresence` tracks local delivery arrivals independently of old unread parcels. Dispatch sends Munin away until a new parcel becomes ready. On delivery he returns and stays until the ready mailbox is empty or another dispatch occurs. The visual is local, faces the same direction relative to the mailbox on every spawn, and does not change parcel deadlines or transaction authority.

## Verification and maintenance

- Build using the existing `build.cmd` and local `ModConfig.jsonc` (see `ModConfig.example.jsonc`). Keep the shared build workflow intact.
- `tests/Regression.csproj` contains standalone regression checks for selected production records, tuning, protocol and recovery helpers. It is not a full Unity or multiplayer test suite.
- Test purchases, deposits, withdrawals, settlement, tier changes, mail, disconnects and failed saves on a local host and dedicated server. Verify map discovery, merchant placement permissions and UI behaviour in-game.
- Preserve XML names, prefab IDs and wire identifiers. Add a compatibility migration if a persisted format must change.
- Prefer direct operations and existing feature owners. Introduce new abstractions only when they remove real duplication or enforce a necessary invariant.
