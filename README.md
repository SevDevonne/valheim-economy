# Yet Another Merchant Mod

<img width="100%" alt="Building Showcase" src="https://github.com/user-attachments/assets/18152a5f-da3b-45ae-8d89-5752b10617cb" />

Adds 5 upgradable merchants with 25 unique buildings, bounties, shops, player-owned shopkeepers, and a dynamic economy where player trading shapes prices, stock, and bounty requirements.

Discover the Woodland, Agricultural, Beastmaster, Mountaineer, and Industrial merchants across Valheim. Invest in their development across seven tiers as you defeat world bosses, transforming humble stalls into established settlements and unlocking new goods, better bounty rewards, purchase discounts, and trading features.

| | |
| :--- | :--- |
| <img width="700" alt="Bounties and Shops" src="https://github.com/user-attachments/assets/09350a55-f853-4b83-81d2-453678de055a" /> | **Bounties & Shops**<br>Fulfil personal bounties to earn coins and additional rewards, and spend your earnings on merchant goods. Bounties are unique to each player, while shop stock is shared and replenishes periodically. |
| <img width="700" alt="Leaderboard" src="https://github.com/user-attachments/assets/fc355b97-d250-4e69-9eb5-f9ea595a07a0" /> | **Leaderboard**<br>See who leads in earnings, resource contributions, completed bounties, and investment in merchant development. |
| <img width="700" alt="Grand Bounties" src="https://github.com/user-attachments/assets/4f48bc73-ccc9-4475-8327-1dccb107ffae" /> | **Grand Bounties *(Tier IV)***<br>25% chance by default of a more demanding bounty with larger rewards. |
| <!-- Add Shopkeeper screenshot here --> | **Player Shopkeepers *(Tier V)***<br>Unlock your own shopkeeper to sell goods to other players, even while offline. Manage stock and prices, collect earnings, review sales history, and customise their name, appearance, and equipment. |
| <img width="700" alt="Thriving Economy" src="https://github.com/user-attachments/assets/984dd15a-f935-4d4e-b8a2-c34248d522d1" /> | **Thriving Economy *(Tier VI)***<br>Player trading activity dynamically influences shop prices, stock availability, and bounty requirements. |
| <img width="700" alt="Munin Mailbox" src="https://github.com/user-attachments/assets/8b8c1a70-0885-4d7c-b455-f53b537adf08" /> | **Munin Mailbox *(Tier VII)***<br>Build a Munin Mailbox to complete bounties and order goods without leaving your base, subject to postage fees and delivery times. You can also remotely manage your own shopkeeper without paying postage. |

<details>
<summary>How do I find or place merchants?</summary>

> Merchants generate automatically in new worlds and have map icons like vanilla merchants.
>
> If `devcommands` is enabled, use `yamm_find_merchants` in the `F5` command console to list their coordinates.
>
> Administrators can place complete merchants at their current tier under **Hammer > Misc** with `RemoveRestrictions` enabled or Debug Mode active. Each includes the merchant, development station, and leaderboard.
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
| `yamm_reset_merchants` | Reset all merchant upgrades and upgrade deposits without refunds. Requires authorized administrator mode. |

</details>

<details>
<summary>How do I manage my shopkeeper?</summary>

> Once unlocked, each character can place one shopkeeper per world under **Hammer > Misc**.
>
> - **E:** Manage stock, prices, earnings, and sales history.
> - **Shift + E:** Customise their name, appearance, and equipment.
>
> Other players can interact with your shopkeeper to purchase goods.
>
> To relocate your shopkeeper, withdraw all stock and collect their earnings before removing them. Their name, appearance, equipment, prices, and sales history are retained.

</details>

## Mod Integration

- [Epic Loot](https://thunderstore.io/c/valheim/p/RandyKnapp/EpicLoot/): Enchanting and augmenting materials as bounty rewards.
- [Jewelcrafting](https://thunderstore.io/c/valheim/p/Smoothbrain/Jewelcrafting/): Uncut and cut gems as bounty rewards, with higher-quality gems configurable.
- [Monstrum](https://thunderstore.io/c/valheim/p/Therzie/Monstrum/): Creature drops in bounty requests and shops.

Bounty categories and supported mod integrations have configurable tier requirements, item counts, quantities, and selection weights.

## Upcoming Changes

- Further economy balancing and expanded mod integration.

## Setup

**Requirements**

[BepInEx](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) and [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/). Also requires **Valerius Location Generator** (with legacy structure migration) and **Valerius UI Components**. Supported reward mods are optional.

Install using a mod manager or follow the [manual installation guide](https://valheim-modding.github.io/Jotunn/guides/installation.html).

For multiplayer, install the same mod version on the server and all clients.

**Config file location:** `BepInEx/config/valerius.yamm.cfg`

## Source Code & Issues

[GitHub repository](https://github.com/SevDevonne/valheim-economy) · [Bug reports and suggestions](https://github.com/SevDevonne/valheim-economy/issues)

## Changelog

### 1.1.1

- Added player-owned Shopkeepers.
- Added configuration options for vanilla and modded bounties and rewards.
- Improved map icons, saving, and logging.

### 1.1.0

- Moved reusable code into separate mods (surprise tool for later) that are now dependencies.

### 1.0.0 - 1.0.2

- Initial release.
- Merchants are no longer naked when discovered by clients on a multiplayer server.
- Made README pretty.
- Moved folders around so the mod isn't ruined.

## AI Declaration

Artificial intelligence was used to assist in developing this mod. Suggestions and generated code were reviewed and tested by a questionably competent human.

## Acknowledgements

Co-created with **PhillyGhee**, who came up with the idea, drove most creative decisions, and built the initial MVP (despite not being a coder). He designed all merchant appearances, built most of their upgrades, and determined their commodities and pricing system.