# Facet for Path of Exile 2

**Facet 0.9.6** · Sidekick 2026.12.9 · Windows x64 · English game client

Hover over an item and press **Ctrl+D** to see which modifiers work together and how well they rolled. Pick the stats you care about and click **Search** when you want listings.

**[Download Facet 0.9.6 for Windows](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.9.6/Facet-Setup-0.9.6.exe)** · [Portable ZIP](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.9.6/Sidekick-Facet-0.9.6-SK2026.12.9-Windows-x64.zip) · [Release notes and checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/tag/v0.9.6) · [21-second demo](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.0/Facet-0.5.0-demo.mp4)

Setup includes both Facet and its paired Sidekick. You can bind either action to a mouse side button in the tray shortcut editor.

| Default shortcut | What you get |
| --- | --- |
| **Ctrl+D** | Sidekick opens with Facet’s local assessment. Modifiers start unchecked. Select your filters and click **Search**. |
| **Ctrl+Alt+D** | A movable card appears over the game. For eligible items, a background search adds a suggested ask, a price range or a reason the price is missing. |

![A quick check of Woe Barrage and Miracle Rod. The player moves and pins the card, then opens both items in Sidekick to inspect the selected filters and offers.](docs/facet.gif)

*Recorded in game with Facet 0.5.0, when full search still ran automatically. Prices are a snapshot of listings at the time of recording.*

## Try it on one item

1. Exit other copies of Sidekick and Facet from their tray menus. Pause any other overlay that also uses **Ctrl+D**.
2. Run **Facet Setup**, choose **Install both**, then open **Facet (PoE 2)** from Start. [Upgrading an existing copy?](#updating-the-paired-edition) For a portable ZIP, extract the entire folder and keep **Files** beside **Sidekick + Facet.exe**. Open that launcher once to start both apps. The Items login is optional.
3. Hover over an identified item in your inventory. Press **Ctrl+Alt+D** and wait for **Checking…** to finish. Drag the title bar to move the card. **Pin** keeps it open while you check another item.
4. To compare listings, press **Ctrl+D**. Choose the modifiers yourself or try **Use … Facet stats** when available. Edit or undo the suggestions before pressing **Search**. Opening, resetting or changing an item sends no trade search.

### Sort endgame maps and tablets

Hover a rolled item and press **Ctrl+Alt+D** to sort it immediately. **Ctrl+D** shows the same four readings plus expandable roll details and manual search. Neither shortcut requests a price automatically for these items.

- **T15 and T16 Waystones** show Expedition farming quality, the reward mix, dangerous combinations and remaining revives. A high reward grade can still be dangerous. Expand **Roll details** to check every effect. The number of T1 labels does not measure the reward.
- **Expedition Tablets** flag an additional Verisium Remnant with an additional random map modifier or an additional Runic modifier. Increased Verisium drops and extra Runic Monster Markers have different effects. Strong numerical rolls can be ordinary for resale.
- **Tablets** show the mean position of variable rolls within their ranges and the number at maximum. Fixed effects and remaining uses are separate. **Unverified** means a line, combination or reward total needs checking.

**To compare prices**, use **Search** in Ctrl+D once. The result shows asking prices from the listings you loaded. Both shortcuts can then reuse those asks for comparable drops. At least five different sellers must agree in one currency for an estimate. A farming grade can be strong even when similar Waystones sell cheaply.

History stays in Sidekick’s memory for up to two hours. Closing Sidekick or changing leagues clears it. [How grades and recent asks work](docs/Map-rolls.md)

### Use fewer filters

**Miscellaneous** starts with Desecrated and Fractured set to **Any**. Sidekick removed Split from Path of Exile 2. Corrupted and Mirrored keep their usual defaults. You can still set any of these to Yes or No. A saved custom rule takes priority. The number next to the collapsed section counts active restrictions.

**Reduced modifiers** may have a negative number in the editor. For example, Trade records 5% reduced monster speed on a trial relic as −5% increased speed in the Sanctum group. **Max −5** finds reductions of 5% or stronger. Some other reductions use positive numbers. Facet checks each stat and keeps uncertain comparisons close to your roll. You can edit or clear either limit before searching.

One checked stat can cost several filters. Facet checks all 27 ambiguous labels in this catalogue and narrows a row when the evidence identifies one trade ID. For example, a Ruby’s block chance can use the jewel filter alone. Uncertain rows keep Sidekick’s choices.

The optional Facet button can apply both verified rolls on a magic charm, or use minimum Armour, Energy Shield, Evasion or weapon DPS alongside your stats. It keeps defence and DPS ranges you already enabled. **Undo** restores your previous choices.

For example, on a shield with 490 Armour, 146 Energy Shield and 68% combined elemental resistance, try **392 Armour**, **131 Energy Shield** and **54% total elemental resistance**. Other shields can reach those totals with different prefixes. In the editor, **490 → 555 (20%)** means 490 on the item now and 555 projected at 20% quality.

If a query is too complex, try leaving **Item Level** open when you only care about the rolled stats. You can also compare defence totals. Signing in is optional and a signed-in search can still exceed the limit. Updating the pair keeps Sidekick’s profile for your Windows user. The footer shows the time left. Hover over the countdown for the local expiry time. An expired or revoked session requires another sign-in.

### Compare Ritual rewards

Open **Ctrl+D → Ritual · Compare rewards** on a reward. Enter the Tribute cost shown in the game. Check the estimated Ex total for the whole stack or type your own. The panel uses eligible exchange data or a suggested Ex asking price. A listing range or a price in Divines needs a manual estimate in Ex.

For example, an estimated 4.89 Ex for a reward costing 166 Tribute is **2.95 Ex per 100 Tribute**. Click **Compare** and check the next reward. You can update or remove a row. **Clear** starts a fresh comparison. Up to 12 entries stay in memory while the app runs and expire after 20 minutes.

Use this to compare value for a limited budget. Gold, deferrals and time to sell are excluded. The panel reads no screen images and spends no Tribute.

If a price source is unavailable, you can still use the other sources and enter an estimate. A fresh item check can try that source again.

### When a trade filter fails

If the trade service rejects one identifiable stat, the Trade tab names it. **Retry without rejected filter** clears just that selection and submits one new search. You can edit the filters first. There is no automatic retry. A rate limit or unavailable server does not clear a filter.

For **Rite of Passage**, use **Match Spirit** to compare the same effect. A low duration describes the roll. General price panels can mix variants. The quick search requires a verified Spirit and excludes other Spirits even from the displayed range.

### Exchange confidence

Hourly exchange volumes are historical. A converted reference can reach **Medium** when a second liquid currency market supports the price, the same hour provides the settlement rate and the high-volume markets agree within 20%. Thin, older or conflicting data reduce confidence. If qualifying markets differ by more than 45% in one hour, Facet shows them separately and leaves the Ritual amount blank. Compare the live orders for the currency and quantity you actually want.

Ctrl+D reuses Sidekick’s poe.ninja and PoE2Scout responses for exchange items. The Ex references show their age and the source’s volume or listing count. The Scout price and count use the most recent observation. Two thin, close references can be a rough guide for a Lineage support. They cannot establish liquidity or fill the Ritual amount on their own.

With public price refresh enabled, Facet also checks the league’s [poe.ninja Forgemarks overview](https://poe.ninja/poe2/api/economy/exchange/current/overview?league=Conquerors%20of%20Wraeclast&type=Forgemarks). If the hourly pair is absent, the card can show a low-confidence estimate for one unit and the stack. It expires three hours after retrieval and never fills in a Ritual price. Check live orders and the gold cost before selling.

### Exact unique searches

For English PoE 2 items, the paired module can supply a verified unique name and base when Sidekick lacks that combination. For example, Gatecrasher on a Sturdy Crossbow and its Runeforged version stay separate. When the name or base cannot be verified, **Open trade search** opens a blank search for your league. Enter the item name and check the base yourself. Even a matching price chart can combine different rolls.

### Rare combinations

When three strong rolls help the same buyer, Facet points out the combination separately from its confidence in the price. With few matches, test a higher ask and lower it gradually if you can wait. The optional **Compare all gloves** action widens the base, removes item level and defence minimums and compares melee skills, attack speed and one resistance. Add damage, evasion or accuracy separately, then press **Search**. Undo restores the original choices. **Ctrl+D** never submits this comparison by itself.

Trial relics now use a single exact Sanctum stat when the same text exists on equipment. If the row is ambiguous, check it manually. For jewellery, an older printed modifier range can change the roll rating even when the number is unchanged.

### Reading the assessment

Higher drop tiers give unidentified items better initial odds. Identify the item to see what rolled. Within an ordinary modifier family T1 is strongest. Expand the roll details to compare each roll within its range and against the best ordinary value on that base, even if a low item level rules out T1.

**Check first** flags effects that could work together for one buyer. A core effect counts as strong at 60% of the ordinary maximum. Hybrid modifiers stay together and repeated local boosts to one defence count once. Uniques use their own ranges and effect directions. A plausible build can justify a closer look even if no price is available. Only comparable listings support an asking price.

### Why does the quiver show 1 Ex and “Unrated”?

In the demo, **Miracle Rod** has two top-tier modifiers. Facet picks added physical damage and added cold damage for the search. It finds three sellers in Exalted Orbs with the same base. Their rolls differ enough that **1 Ex** is only a reference. A buyer may value the extra attack speed and bow damage differently.

The full view also shows listings in other currencies. Facet counts one currency at a time. Open **How it works** to see which prices counted.

| On the card | How to use it |
| --- | --- |
| **Suggested ask** | A starting price based on recent, closely matched sellers. For a faster sale, check the cheapest comparable items first. |
| **Similar asks** | Comparable items, but the sample may be small, old or inconsistent. Check the offers. |
| **Equipment asks** | Similar equipped benefits with a different fracture, special modifier or rune. Judge the crafting value separately. |
| **Filtered asks** | The filters or item properties make the comparison less reliable. Check rolls, sockets and item totals. |
| **No usable price** | Read the reason and inspect the search. An unpriced item can still be valuable. |

Facet takes the lowest matching ask per seller, up to ten sellers. A suggestion needs at least five recent sellers and consistent prices. It uses the middle price, choosing the lower middle when the count is even. Confidence describes agreement between listings. Facet cannot see completed sales or predict when your item will sell.

## Shortcuts and tray controls

- **Change keys** by right-clicking the turquoise diamond near the clock. Select **Settings and shortcuts**, click a binding, press the new keys and choose **Apply**. Try **F7** for a one-key quick card. **Defaults → Apply** restores both defaults.
- **Mouse 4 or Mouse 5** can be assigned directly. Keep the pointer over the chosen binding while pressing the button. Windows still sends the button to the game, so use an unassigned one. If your mouse software maps it to F7, select F7 instead and keep a single mapping.
- **Reopen** by clicking the diamond. The main window’s **X** hides it. The card’s **×** dismisses just the card. Windows may put the diamond under the arrow by the clock.
- **Quit** by right-clicking the diamond and choosing **Exit Facet and Sidekick**.
- **Remove** by exiting first, running **Uninstall Facet.exe** beside the launcher and confirming. Verified program files move to **Cleanup**. Personal data, modified files and separate installations stay in place.

## Coverage and privacy

- In Sidekick settings, choose the language used by your game client. An offline Russian Prospero coin example resolves to the correct base and both stat filters. Facet’s full roll and comparison coverage targets English.

- The built-in catalogue checks rolls, tiers, combinations, jewels, crafting bases, uniques and other supported items. Runes and currencies use market references when available. Coverage varies with patch, league and item type.
- Both shortcuts use Sidekick’s item copy. The quick card can request listings for eligible items. Full search sends your chosen filters only when you submit. Facet can refresh public market summaries. There is no continuous screen reader or automatic trade execution.
- Saved items and Facet preferences stay in **Files → Local** in the portable package. Sidekick uses its normal Windows profile. A used folder can contain personal data. Use a fresh release ZIP when sharing.
- The paired edition uses a modified item module pinned to the Sidekick version above. Keep official Sidekick updates separate and run one copy at a time.

### Updating the paired edition

Facet checks quietly for an approved pair on launch. The tray and Settings show when an update is ready. To disable this, set **Check GitHub on launch** to **Off** in Settings. Any saved choice is kept. **Check for updates** works manually either way. You choose when to download and restart. Check again to reuse a verified download.

Facet checks the public GitHub release, verifies both the Windows installer and its embedded ZIP against the published SHA-256 digests and updates the existing paired folder. Only a newer stable release from this project qualifies. It leaves the separate stock Sidekick installation in place. Both copies can share a Sidekick profile, so run one at a time.

For the first upgrade from an older version, exit the paired apps from the tray. Run the new Setup and choose **Update both**. Use **Choose folder** to select an existing portable folder containing **Sidekick + Facet.exe**. Wait for the success message and click **Finish**. If Windows interrupts an upgrade, run the same Setup again. Setup stops if it encounters an unknown modification to a program file.

## Source and credits

The [build guide](docs/BUILD.md) covers the source, the pinned input kit, tests and setup packaging. See [catalogue verification](docs/Catalogue.md) for the confirmed game data versions.

This independent, unsigned project includes a modified edition of [Sidekick](https://github.com/Sidekick-Poe/Sidekick) under its [MIT licence](licenses/Sidekick.txt). See the [third-party notices](licenses/Data-notices.txt) for data and reference sources. Grinding Gear Games and the Sidekick maintainers have not endorsed this edition.
