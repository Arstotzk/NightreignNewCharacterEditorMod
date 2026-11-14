# Hero resistances (vanilla 1.03.3)

Damage negation and status resistances come from the hero's hidden armor:
`CharaInitParam` (`50000 + 100*(heroId-1)`) → `equip_Helm/Armer/Gaunt/Leg` →
`EquipParamProtector`. **The armor choice in `hero.json` (`appearance.armor`)
decides a custom hero's resistances.** Armor/model copies made by the builder
keep the source rows' values.

- Negation % = `1 - product(xxxDamageCutRate)` over the 4 pieces.
- Status = sum of `resistXxx` over the 4 pieces.
- Not included: the part from level/stats, armor resident SpEffects.

| Hero | Armor | Std | Slash | Strike | Pierce | Magic | Fire | Lightn. | Holy | Poison | Rot | Bleed | Frost | Sleep | Madness | Death |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **Cuervo** | Wylder (5000000) | 19.0 | 20.0 | 19.0 | 20.0 | 19.0 | 19.0 | 20.0 | 17.0 | 102 | 102 | 95 | 95 | 59 | 59 | 59 |
| Wylder | 5000000 | 19.0 | 20.0 | 19.0 | 20.0 | 19.0 | 19.0 | 20.0 | 17.0 | 102 | 102 | 95 | 95 | 59 | 59 | 59 |
| Guardian | 5001000 | 27.8 | 28.7 | 27.8 | 24.0 | 27.1 | 22.6 | 23.5 | 25.3 | 112 | 112 | 85 | 85 | 69 | 69 | 59 |
| Ironeye | 5002000 | 19.0 | 15.0 | 14.0 | 15.0 | 19.0 | 14.0 | 20.0 | 17.0 | 112 | 112 | 85 | 85 | 59 | 59 | 59 |
| Duchess | 5003000 | 19.0 | 15.0 | 14.0 | 15.0 | 28.0 | 22.0 | 22.0 | 23.0 | 102 | 102 | 85 | 85 | 69 | 69 | 59 |
| Raider | 5004000 | 24.0 | 25.0 | 24.0 | 15.0 | 14.0 | 24.0 | 15.0 | 17.0 | 102 | 102 | 95 | 95 | 49 | 49 | 59 |
| Revenant | 5005000 | 14.0 | 10.0 | 14.0 | 10.0 | 28.0 | 29.0 | 29.0 | 20.0 | 112 | 112 | 85 | 85 | 69 | 69 | 69 |
| Recluse | 5006000 | 14.0 | 10.0 | 14.0 | 10.0 | 29.0 | 24.0 | 25.0 | 25.0 | 112 | 112 | 85 | 85 | 69 | 69 | 59 |
| Executor | 5007000 | 24.0 | 25.0 | 24.0 | 20.0 | 14.0 | 19.0 | 15.0 | 22.0 | 92 | 92 | 105 | 105 | 49 | 49 | 69 |
| Scholar | 5008000 | 19.0 | 17.0 | 15.0 | 20.0 | 27.0 | 25.0 | 24.0 | 9.0 | 102 | 102 | 85 | 85 | 69 | 69 | 59 |
| Undertaker | 5009000 | 18.0 | 12.0 | 18.0 | 12.0 | 20.0 | 17.0 | 20.0 | 26.0 | 102 | 102 | 85 | 95 | 49 | 59 | 79 |

Armor IDs: head `X`, body `X+100`, arms `X+200`, legs `X+300`.

Regenerate: `NrParamTool dump research\vanilla\params\EquipParamProtector.param
tools\WitchyBND\Assets\Paramdex\NR\Defs\EquipParamProtector.xml --json <out>`,
then combine the 4 pieces as above.
