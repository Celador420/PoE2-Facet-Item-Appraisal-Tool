# Why game data 1.0.0.5.3 can use this catalogue

Facet's bundled data were generated from the 1.0.0.5.2 export. The [ExileData index](https://data.exiledata.dev/index.json) identifies the two exports below. The [public build stamp](https://data.exiledata.dev/current.json) can advance independently of changes to any item stat.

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
