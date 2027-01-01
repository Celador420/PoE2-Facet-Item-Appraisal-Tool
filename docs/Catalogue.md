# Game data for Facet 0.9.6

The catalogue uses [ExileData 1.0.1.2.2](https://data.exiledata.dev/poe2/1.0.1.2.2/poe2-1.0.1.2.2.zip), SHA-256 `2dc206549f9a11f98aa30991bbe261e3d0f60734cb5ff918a2510238d1e86620`. The [1.0.1 patch notes](https://pathofexile2.com/community/post/24252) and the current export informed the review.

- The advanced copy distinguishes 16 ring ranges and six amulet spell damage ranges from their legacy versions. A 24% spell roll is 60% of the way through 21–26 and right at the bottom of 24–28. A plain copy cannot verify the original band.
- The new pool includes Enriched Bloodstone and Crimson Amulets, the Puppet Master sceptre suffixes and Bat Idol. The catalogue identifies 102 Lineage supports and keeps 628 ordinary supports separate. Catalogue membership says nothing about availability or current prices.
- Roll strength uses a modifier’s bounds. Spawn frequencies remain separate. The export cannot establish exact chance-to-craft estimates. Items with new or uncertain unique effects require manual comparisons.
- Prospero’s Pact moved from passive 27417 to 9609. The stored trade option still has the former ID. Skip the ambiguous option until the two sources agree.

## Trade filters and compatibility with 1.0.1.2.3

The reviewed [1.0.1.2.3 export](https://data.exiledata.dev/poe2/1.0.1.2.3/poe2-1.0.1.2.3.zip) has SHA-256 `23ba08df9ab4477b0eef7b296a1421e9a659b3d1fdedfa15e88072810cb32487`. Across 989 files, the two changed files cover base metadata and one Sandstrider map description. The stat identifiers, modifier definitions and ranges used by these checks are unchanged. Only this version pair is added to the existing compatibility list.

The catalogue has 27 ambiguous explicit labels with 26 distinct sets of candidates. Both rarity labels share a pair, which the native parser already separates. Spell damage has three candidates. A fixed unique can use a different stat from the ordinary base. For instance, [Dusk Vigil](https://poe2db.tw/us/Dusk_Vigil) uses the wand spell damage stat. [Sandstorm Visage](https://poe2db.tw/us/Sandstorm_Visage) and [Vestige of Darkness](https://poe2db.tw/us/Vestige_of_Darkness) show identical blind text with different stat IDs.

The tests check exact native candidates, positive and negative examples, the emitted filters, thresholds, saved choices and Undo. An ambiguous roll that lacks independent evidence keeps its original alternatives. Offline checks cannot establish current trade limits, market prices or availability.

## Historical compatibility check for 1.0.0.5.3

The previous catalogue was generated from the 1.0.0.5.2 export. The [ExileData index](https://data.exiledata.dev/index.json) identifies the two exports below. The [public build stamp](https://data.exiledata.dev/current.json) can advance independently of changes to any item stat.

| ExileData export | SHA-256 |
| --- | --- |
| [1.0.0.5.2](https://data.exiledata.dev/poe2/1.0.0.5.2/poe2-1.0.0.5.2.zip) | `3b6991ba87f0fe2a7bbbf75bf1253a0531c9a92a899c81ea2dc9a5416b9290c7` |
| [1.0.0.5.3](https://data.exiledata.dev/poe2/1.0.0.5.3/poe2-1.0.0.5.3.zip) | `295fc60f3d5c0705ab431707a8e2840c2b6ebb38d38d909cfebe8e5c17ca5a02` |

On 20 December 2026 both archives contained 988 files. Ignoring the versioned folder name, 987 files had identical SHA-256 hashes. The 5,500 records in `normalized/base_items.min.json` were equal in order and content after removing the game version, extraction version and retrieval time. The comparison retains source locators, properties, tags, names, implicit stats, schema and all other fields.

To repeat this check with Python 3.11 or later, download the two original archives to a scratch folder and run the [offline verifier](../Build/compare_catalogue.py).

```powershell
python -B Build/compare_catalogue.py D:\Checks\poe2-1.0.0.5.2.zip D:\Checks\poe2-1.0.0.5.3.zip
```

[Market.Compatible](../Source/Patch.cs) recognises only the exact additional pair shown here. A later unknown stamp still shows a warning. A fully parsed advanced rare or magic item can still use a verified native query if its stats, direction, displayed values and item state agree. Catalyst items and unverified variants need manual review in that situation. Price confidence stays Low at best until the new data are checked. A broken or partial copy has its own safeguards.

Before adding a future pair, review the actual changed data. Repeat the catalogue, parser, paired search and listing checks. Never extend the exception to a whole prefix or infer market prices from matching files.
