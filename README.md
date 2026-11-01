# ValeriusEconomy 0.0.1 — ModStub integration / safety-first prototype

Maintains the supplied ModStub structure: `Plugin.cs`, `ValeriusModStub.csproj`, `publish.ps1`, `manifest.json`, `ModConfig.props`.

## Implemented
- All five admin-placeable merchant placeholders and their separately placeable upgrade stations (10 prefab IDs).
- No world-generation or automatic placement.
- Server-owned, per-world XML state containing merchant levels, upgrade contribution fields, construction timestamps and rotation serial.
- Hourly round-robin merchant availability; construction prevents selection; state persists across server restarts.
- Host-only F7 diagnostic skip (not a public admin command).
- Basic read-only OnGUI info screen when interacting with placeholders in single-player/host.
- World-scoped backup file and non-destructive load failure handling.

## Explicitly NOT implemented
- **No item consumption, payouts, merchant contracts, contribution transactions, construction start UI, Jötunn build-piece recipes, network-synchronized custom GUI, authenticated remote admin tools or Epic Loot rewards.** Do not test this as an actual economy yet.
- Clients can interact with placed placeholders but cannot view authoritative server state until network RPCs are implemented.
- The placeholder uses a cloned vanilla `sign`; actual spawnability by your specific admin tool requires testing.

## Build

Ensure `ModConfig.props` points to the actual local game and BepInEx paths. In project root:

```powershell
dotnet build .\ValeriusModStub.csproj -c Debug
```

Existing `publish.ps1` will generate the identity/manifest and automatically deploy the DLL in Debug. Requires Windows PowerShell, game assemblies and the correct BepInEx profile.

## First test
1. Build and launch. Inspect `LogOutput.log` for `Registered admin-placeable prefab ValeriusMerchant_Woodland`.
2. Spawn `ValeriusMerchant_Woodland` and `ValeriusMerchant_Woodland_UpgradeStation` using your existing administrator placement tool.
3. Interact and observe read-only UI. Use F7 in local host to advance rotation.
4. Restart and verify `BepInEx/config/ValeriusEconomy/world_<UID>.xml` preserved the rotation state.

## Caution
Prototype uncompiled in this environment: your current Valheim/BepInEx binary references are not included, so the first local build may expose version-specific compiler diagnostics. Send the exact build output if that occurs.
