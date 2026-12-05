# Yet Another Merchant Mod

Adds 5 upgradable merchants with 25 unique buildings, bounties, shops, and a dynamic economy where player trading shapes prices, stock, and bounty requirements.

Discover the Woodland, Agricultural, Beastmaster, Mountaineer, and Industrial merchants across Valheim. Invest in their development across seven tiers as you defeat world bosses, transforming humble stalls into established settlements and unlocking new goods, better bounty rewards, purchase discounts, and trading features.

![Merchant building variety](https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/banner-merchant-variety.png)

![Building progression](https://raw.githubusercontent.com/SevDevonne/REPOSITORY/main/docs/images/banner-building-progression.png)


| | |
| :--- | :--- |
< />


| | |
| :--- | :--- |
| <img height="150" alt="Bounties and shops" src="https://github.com/user-attachments/assets/41e11bb1-ab54-4aea-93e3-58b23a430c50"> | **Bounties & Shops**<br>Fulfil personal bounties to earn coins and additional rewards, and spend your earnings on merchant goods. Bounties are unique to each player, while shop stock is shared and replenishes periodically. |
| <img height="150" alt="Leaderboard" src="https://github.com/user-attachments/assets/17a6312c-14bb-4ec9-b8c3-94d2716108a9"> | **Leaderboard**<br>See who leads in earnings, resource contributions, completed bounties, and investment in merchant development. |
| <img height="150" alt="Grand Bounties" src="https://github.com/user-attachments/assets/c27e45ea-85dd-4269-9af8-0e9744a90a21"> | **Grand Bounties *(Tier IV)***<br>25% chance of a more demanding bounty with larger rewards. |
| <img height="150" alt="Thriving Economy" src="https://github.com/user-attachments/assets/24976ddb-ae68-48b2-9b11-dec0f6afaa02"> | **Thriving Economy *(Tier VI)***<br>Player trading activity dynamically influences shop prices, stock availability, and bounty requirements. |
| <img height="150" alt="Munin Mailbox" src="https://github.com/user-attachments/assets/7a250571-1576-486f-bbe3-fbd15605f332"> | **Munin Mailbox *(Tier VII)***<br>Build a Munin Mailbox to complete bounties and order goods without leaving your base, subject to a postage fee and delivery time. |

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
