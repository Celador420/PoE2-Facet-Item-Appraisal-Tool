# Facet for Path of Exile 2

**Facet 0.8.0** · Sidekick 2026.12.8 · Windows x64 · English game client

Hover over an item and press **Ctrl+D** to see which modifiers work together and how well they rolled. Pick the stats you care about and click **Search** when you want listings.

**[Download Facet Setup for Windows](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.8.0/Facet-Setup-0.8.0.exe)** · [Portable ZIP](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.8.0/Sidekick-Facet-0.8.0-SK2026.12.8-Windows-x64.zip) · [Release notes and checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/tag/v0.8.0) · [21-second demo](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.0/Facet-0.5.0-demo.mp4)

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

### Compare Ritual rewards

Open **Ctrl+D → Ritual · Compare rewards** on a reward. Enter the Tribute cost shown in the game. Check the estimated Ex total for the whole stack or type your own. The panel uses eligible exchange data or a suggested Ex asking price. A listing range or a price in Divines needs a manual estimate in Ex.

For example, an estimated 4.89 Ex for a reward costing 166 Tribute is **2.95 Ex per 100 Tribute**. Click **Compare** and check the next reward. You can update or remove a row. **Clear** starts a fresh comparison. Up to 12 entries stay in memory while the app runs and expire after 20 minutes.

Use this to compare value for a limited budget. Gold, deferrals and time to sell are excluded. The panel reads no screen images and spends no Tribute.

### When a trade filter fails

If the trade service rejects one identifiable stat, the Trade tab names it. **Retry without rejected filter** clears just that selection and submits one new search. You can edit the filters first. There is no automatic retry. A rate limit or unavailable server does not clear a filter.

For **Rite of Passage**, use **Match Spirit** to compare the same effect. A low duration describes the roll. General price panels can mix variants. The quick search requires a verified Spirit and excludes other Spirits even from the displayed range.

### Exchange confidence

Hourly exchange volumes are historical. A converted reference can reach **Medium** when a second liquid currency market supports the price, the same hour provides the settlement rate and the high-volume markets agree within 20%. Thin, older or conflicting data reduce confidence. Facet withholds the estimate when two large markets disagree sharply. These are separate currency pairs from one feed. A buyer at that price is never guaranteed.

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

Exit both paired apps from the tray before replacing them. Run the new **Facet Setup** once and choose **Update both**. To update a portable installation, select the folder containing **Sidekick + Facet.exe**. A recognised local development edition offers **Install + import**, which copies existing preferences and saved items to a new install while keeping the original. Changed program files need review. The previous program files go to a nearby **Cleanup** folder.

The installer contains the tested pair. It does not check for new versions on startup. Download each update from the [Facet releases](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases). Keep any separate stock Sidekick installation and use one at a time. Both can use the same Windows Sidekick profile. Only Facet releases update the modified Items module. Manual version checks remain available.

## Source and credits

The [build guide](docs/BUILD.md) covers the source, the pinned input kit, tests and setup packaging. See [catalogue verification](docs/Catalogue.md) for the confirmed game data versions.

This independent, unsigned project includes a modified edition of [Sidekick](https://github.com/Sidekick-Poe/Sidekick) under its [MIT licence](licenses/Sidekick.txt). See the [third-party notices](licenses/Data-notices.txt) for data and reference sources. Grinding Gear Games and the Sidekick maintainers have not endorsed this edition.
