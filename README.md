# Yet Another Merchant Mod

Adds 5 upgradable merchants with 25 unique buildings, bounties, shops, and a dynamic economy where player trading shapes prices, stock, and bounty requirements.

Discover the Woodland, Agricultural, Beastmaster, Mountaineer, and Industrial merchants across Valheim. Invest in their development across seven tiers as you defeat world bosses, transforming humble stalls into established settlements and unlocking new goods, better bounty rewards, purchase discounts, and trading features.

![Merchant building variety](https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/banner-merchant-variety.png)

![Building progression](https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/banner-building-progression.png)


| | |
| :--- | :--- |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-bounties.png" alt="Bounties and shops menu" width="150"> | <strong>Bounties & Shops</strong><br>Fulfil personal bounties to earn coins and additional rewards, and spend your earnings on merchant goods. Bounties are unique to each player, while shop stock is shared and replenishes periodically. |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-leaderboard.png" alt="Leaderboard menu" width="150"> | <strong>Leaderboard</strong><br>See who leads in earnings, resource contributions, completed bounties, and investment in merchant development.|
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-grand-bounties.png" alt="Grand Bounties" width="150"> | <strong>Grand Bounties <i>(Tier IV)</i></strong><br> 25% chance of a more demanding bounty with larger rewards.<br> |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-thriving-economy.png" alt="Thriving Economy" width="150"> | <strong>Thriving Economy <i>(Tier VI)</i></strong><br>Player trading activity dynamically influences shop prices, stock availability, and bounty requirements. |
| <img src="https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/thumbnail-mailbox.png" alt="Munin Mailbox" width="150"> | <strong>Munin Mailbox <i>(Tier VII)</i></strong><br> Build a Munin Mailbox to complete bounties and order goods without leaving your base, subject to a postage fee and delivery time. |

<details>
<summary>How do I find or place merchants?</summary>

> Merchants generate automatically in new worlds and have map icons like vanilla merchants.
>
> If `devcommands` is enabled, use `yamm_find_merchants` in the `F5` command console to list their coordinates.
>
> Administrators can place complete merchants at their current tier under **Hammer > Misc** with `RemoveRestrictions` enabled or Debug Mode active. Each includes the trader, development station, and leaderboard.
>
> Alternatively, use `spawn` with one of the following prefab identifiers:
>
> - `YAMM_Merchant_Woodland`
> - `YAMM_Merchant_Agricultural`
> - `YAMM_Merchant_Beastmaster`
> - `YAMM_Merchant_Mountaineer`
> - `YAMM_Merchant_Industrial`

**Additional developer commands**

| Command | Description |
| :--- | :--- |
| `yamm_ui_gallery` | Export trading UI screenshots as PNG files. Requires authorized administrator mode. Close the console to start. |
| `yamm_reset_merchants` | Reset all merchant upgrades and upgrade deposits without refunds. Requires authorized administrator mode. |

</details>

## Mod Integration

- [Epic Loot](https://thunderstore.io/c/valheim/p/RandyKnapp/EpicLoot/): Enchanting and augmenting materials as bounty rewards.
- [Jewelcrafting](https://thunderstore.io/c/valheim/p/Smoothbrain/Jewelcrafting/): Uncut gems as bounty rewards.
- [Monstrum](https://thunderstore.io/c/valheim/p/Therzie/Monstrum/): Creature drops in bounty requests and shops.

## Upcoming Changes

- **Player-created merchants:** Set up your own merchants, stock them with goods, and decide what to charge. Sell items to other players even while offline.
- Further economy balancing and expanded mod integration.

## Setup

**Requirements**

[BepInEx](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) and [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/). Supported reward mods are optional.

Install using a mod manager or follow the [manual installation guide](https://valheim-modding.github.io/Jotunn/guides/installation.html).

For multiplayer, install the same mod version on the server and all clients.

**Config file location:** `BepInEx/config/valerius.yamm.cfg`

## Source code & issues

[GitHub repository](https://github.com/SevDevonne/REPOSITORY) · [Bug reports and suggestions](https://github.com/SevDevonne/REPOSITORY/issues)

## Changelog

### 1.0.0

- Initial release.

## AI declaration

Artificial intelligence was used to assist in developing this mod. Suggestions and generated code were reviewed and tested by a questionably competent human.

## Acknowledgements

Co-created with **PhillyGhee**, who came up with the idea, drove most creative decisions, and built the initial MVP (despite not being a coder). He designed all merchant appearances, built most of their upgrades, and determined their commodities and pricing system.
