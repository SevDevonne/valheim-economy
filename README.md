# Yet Another Merchant Mod

Adds 5 upgradable merchants with 25 unique buildings, bounties, shops, and a dynamic economy where player trading shapes prices, stock, and bounty requirements.


## 25 Unique Builds

Discover the Woodland, Agricultural, Beastmaster, Mountaineer, and Industrial merchants in various biomes across Valheim. Invest in their development to unlock new designs and turn humble stalls into established settlements.


![Merchant building variety](https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/banner-merchant-variety.png)

## Progression
Defeat world bosses to unlock upgrades up to Tier VII at each merchant's development station. Progression unlocks new goods, better bounty rewards, purchase discounts, and trading features.

![Building progression](https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/banner-building-progression.png)


| | |
| :--- | :--- |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-grand-bounties.png" alt="Grand Bounties" width="150"> | <strong>Grand Bounties <i>(Tier IV)</i></strong><br> 25% chance of a more demanding bounty with larger rewards.<br> |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-thriving-economy.png" alt="Thriving Economy" width="150"> | <strong>Thriving Economy <i>(Tier VI)</i></strong><br>Trading activity drives shop prices and bounty quantity offered. |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-mailbox.png" alt="Munin Mailbox" width="150"> | <strong>Munin Mailbox <i>(Tier VII)</i></strong><br> Build a Munin Mailbox to complete bounties and order goods without leaving your base, subject to a postage fee and delivery time. |

<details>
<summary>How do I find or place merchants?</summary>

> Merchants generate automatically in new worlds and have map icons like vanilla merchants.
>
> If `devcommands` is enabled, use `valerius_find_merchants` in the `F5` command console to list their coordinates.
>
> For manual placement, complete merchant stalls are available under **Hammer > Misc** when admin mode is enabled. Each includes the trader and development station.

</details>

## Mod Integration

- [Epic Loot](https://thunderstore.io/c/valheim/p/RandyKnapp/EpicLoot/): Enchanting and augmenting materials as bounty rewards.
- [Jewelcrafting](https://thunderstore.io/c/valheim/p/Smoothbrain/Jewelcrafting/): Uncut gems as bounty rewards.
- [Monstrum](https://thunderstore.io/c/valheim/p/Therzie/Monstrum/): Creature drops in bounty requests and shops.

## Trading Experience

| | |
| :--- | :--- |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-bounties.png" alt="Bounty menu" width="150"> | <strong>Bounties</strong><br>Trade resources for coins and additional rewards through personal bounties. Contribute at your own pace. New bounties become available after a short wait. |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-shop.png" alt="Shop menu" width="150"> | <strong>Global Shops</strong><br>Spend your earnings on goods from the merchants. Stock is shared between players and replenishes periodically. |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-leaderboard.png" alt="Leaderboard menu" width="150"> | <strong>Leaderboard</strong><br>See who leads in earnings, resource contributions, completed bounties, and investment in merchant development.|

## Supply and Demand

Across merchants, bounty outcomes drive resource values, influencing demand (bounties) and supply (shops). Completed bounties lower values, while viewed bounties replaced without contributions raise them and make resources more likely to be requested again. Changes compound, but values gradually return to normal without further bounty outcomes.


## Upcoming Changes

- **Player-created merchants:** Set up your own merchants, stock them with goods, and decide what to charge. Sell items to other players even while offline.
- Balance Jewelcrafting and Monstrum entries.
- Expand support for modded commodities.
- Further economy balancing.

## Setup

**Requirements**

[BepInEx](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) and [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/). Supported reward mods are optional.

Install using a mod manager or follow the [manual installation guide](https://valheim-modding.github.io/Jotunn/guides/installation.html).

For multiplayer, install the same mod version on the server and all clients.

**Configuration File Location**

`BepInEx/config/ValeriusEconomy.cfg`

Open the configuration file in a text editor, change the desired settings, and save it.
Restart the game to apply your changes.

For a dedicated server, edit the server's configuration file and restart the server.

## Source code & issues

[GitHub repository](https://github.com/SevDevonne/REPOSITORY) · [Bug reports and suggestions](https://github.com/SevDevonne/REPOSITORY/issues)

## Changelog

### 1.0.0

- Initial release.

## AI declaration

Artificial intelligence was used to assist in developing this mod. Suggestions and generated code were reviewed and tested by a questionably competent human.

## Acknowledgements

Co-created with **PhillyGhee**, who came up with the idea, drove most creative decisions, and built the initial MVP (despite not being a coder).

He designed all merchant appearances, built most of their upgrades, and determined their commodities and pricing system.
