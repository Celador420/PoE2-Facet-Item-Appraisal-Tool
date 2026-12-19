# Facet for Path of Exile 2

**Facet 0.5.1** · Sidekick 2026.12.6 · Windows x64 · English game client

Hover over an item to see which modifiers work together, how well they rolled and what other players are asking for similar gear.

**[Download the Windows app](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.1/Sidekick-Facet-0.5.1-SK2026.12.6-Windows-x64.zip)** · [Watch the 21-second demo](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.0/Facet-0.5.0-demo.mp4) · [Release notes and checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/tag/v0.5.1)

| Default shortcut | What you get |
| --- | --- |
| **Ctrl+D** | Sidekick opens with Facet’s assessment. For supported items, Facet selects relevant stats and Sidekick searches for listings. You can edit every filter. |
| **Ctrl+Alt+D** | A movable card appears over the game. For eligible items, a background search adds a suggested ask, a price range or a reason the price is missing. |

![A quick check of Woe Barrage and Miracle Rod. The player moves and pins the card, then opens both items in Sidekick to inspect the selected filters and offers.](docs/facet.gif)

*Recorded in game with Facet 0.5.0. The video is cropped and captioned. Prices are a snapshot of listings at the time of recording.*

## Try it on one item

1. Exit other copies of Sidekick and Facet from their tray menus. Pause any other overlay that also uses **Ctrl+D**.
2. Extract the entire Windows ZIP into a new writable folder. Keep **Files** next to **Sidekick + Facet.exe**. Open that launcher once to start both apps. The Items login is optional.
3. Hover over an identified item in your inventory. Press **Ctrl+Alt+D** and wait for **Checking…** to finish. Drag the title bar to move the card. **Pin** keeps it open while you check another item.
4. To see the offers behind a price, hover over the item and press **Ctrl+D**. Check the selected modifiers and compare actual rolls. When available, **Undo Facet stats → Search** returns to the ordinary Sidekick filters.

### Why does the quiver show 1 Ex and “Unrated”?

In the demo, **Miracle Rod** has two top-tier modifiers. Facet picks added physical damage and added cold damage for the search. It finds three sellers in Exalted Orbs with the same base. Their rolls differ enough that **1 Ex** is only a reference. A buyer may value the extra attack speed and bow damage differently.

The full view also shows listings in other currencies. Facet counts one currency at a time. Open **How it works** to see which prices counted.

| On the card | How to use it |
| --- | --- |
| **Suggested ask** | A starting price based on recent, closely matched sellers. For a faster sale, check the cheapest comparable items first. |
| **Similar asks** | Comparable items, but the sample may be small, old or inconsistent. Check the offers. |
| **Filtered asks** | The filters or item properties make the comparison less reliable. Check rolls, sockets and item totals. |
| **No usable price** | Read the reason and inspect the search. An unpriced item can still be valuable. |

Facet takes the lowest matching ask per seller, up to ten sellers. A suggestion needs at least five recent sellers and consistent prices. It uses the middle price, choosing the lower middle when the count is even. Confidence describes agreement between listings. Facet cannot see completed sales or predict when your item will sell.

## Shortcuts and tray controls

- **Change keys** by right-clicking the turquoise diamond near the clock. Select **Settings and shortcuts**, click a binding, press the new keys and choose **Apply**. Try **F7** for a one-key quick card. **Defaults → Apply** restores both defaults.
- **Reopen** by clicking the diamond. The main window’s **X** hides it. The card’s **×** dismisses just the card. Windows may put the diamond under the arrow by the clock.
- **Quit** by right-clicking the diamond and choosing **Exit Facet and Sidekick**.
- **Remove** by exiting first, running **Uninstall Facet.exe** beside the launcher and confirming. Verified program files move to **Cleanup**. Personal data, modified files and separate installations stay in place.

## Coverage and privacy

- The built-in catalogue checks rolls, tiers, combinations, jewels, crafting bases, uniques and other supported items. Runes and currencies use market references when available. Coverage varies with patch, league and item type.
- Both shortcuts use Sidekick’s item copy and trade services. Listing searches need a connection. Facet can refresh public market summaries. There is no continuous screen reader or automatic trade execution.
- Saved items and Facet preferences stay in **Files → Local** in the portable package. Sidekick uses its normal Windows profile. A used folder can contain personal data. Use a fresh release ZIP when sharing.
- The paired edition uses a modified item module pinned to the Sidekick version above. Keep official Sidekick updates separate and run one copy at a time.

### Updating the paired edition

Use the [latest Facet release](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/latest) for upgrades. Facet hides the stock Sidekick update banner in paired sessions because the stock installer cannot update the paired module. Manual version checks remain available. Exit both apps from the tray and extract the new ZIP into a fresh folder. Keep your previous folder until you have moved any saved items.

## Source and credits

The [build guide](docs/BUILD.md) covers the source, the pinned input kit, tests and portable packaging. Players only need the Windows ZIP.

This independent, unsigned project includes a modified edition of [Sidekick](https://github.com/Sidekick-Poe/Sidekick) under its [MIT licence](licenses/Sidekick.txt). See the [third-party notices](licenses/Data-notices.txt) for data and reference sources. Grinding Gear Games and the Sidekick maintainers have not endorsed this edition.
