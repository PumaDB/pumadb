# M21.6–M21.8 instrumented FTS attribution

These are process totals including setup, warmups and cleanup. Inclusive phase clocks overlap and perturb execution; they are not CPU percentages or acceptance times. All 49 original lookup identities run separately, and all 13 original FTS4/5 extension reads run in two module groups. The manifest (`benchmarks/results/m21-fts-work-final-manifest.json`) retains every driver, engine, source and raw-report hash.

| Process | Leaf advances | Key comparisons | Doclist-index probes | Validated position B | Packed graph expansions | Content reads |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| rare-small | 0 | 0 | 0 | 10 | 0 | 0 |
| rare-cold | 0 | 0 | 0 | 10 | 0 | 0 |
| absent-cold | 0 | 0 | 0 | 0 | 0 | 0 |
| rare-warm | 0 | 0 | 0 | 10 | 0 | 0 |
| rotating-terms | 0 | 0 | 0 | 10,000 | 0 | 0 |
| common-cold | 199,830 | 199,990 | 0 | 200,000 | 0 | 0 |
| common-warm | 199,830 | 9,999,500 | 0 | 200,000 | 0 | 0 |
| phrase-cold | 2,820 | 0 | 10 | 0 | 0 | 0 |
| phrase-warm | 2,820 | 0 | 10 | 0 | 0 | 0 |
| common-large-cold | 599,520 | 599,990 | 0 | 600,000 | 0 | 0 |
| common-large-warm | 599,520 | 29,999,500 | 0 | 600,000 | 0 | 0 |
| common-limit | 0 | 0 | 0 | 0 | 0 | 0 |
| boolean-cold | 0 | 10 | 0 | 0 | 0 | 0 |
| prefix-cold | 0 | 1,100 | 0 | 0 | 0 | 0 |
| prefix-indexed | 199,830 | 199,990 | 0 | 200,000 | 0 | 0 |
| rank-cold | 0 | 0 | 0 | 0 | 0 | 0 |
| detail-none | 0 | 0 | 0 | 0 | 0 | 0 |
| detail-column | 0 | 0 | 0 | 10 | 0 | 0 |
| contentless-deleted | 0 | 0 | 0 | 10 | 0 | 0 |
| common-limit-warm | 0 | 0 | 0 | 0 | 0 | 0 |
| common-limit-none | 0 | 0 | 0 | 0 | 0 | 0 |
| common-limit-column | 0 | 0 | 0 | 0 | 0 | 0 |
| common-limit-deleted | 0 | 0 | 0 | 0 | 0 | 0 |
| common-limit-segments | 0 | 0 | 0 | 0 | 0 | 0 |
| common-limit-offset | 599,430 | 0 | 0 | 599,900 | 0 | 0 |
| common-limit-rowid | 13,710 | 0 | 30 | 0 | 0 | 0 |
| common-limit-desc | 0 | 0 | 30 | 0 | 0 | 0 |
| common-desc-warm | 0 | 0 | 30,000 | 0 | 0 | 0 |
| common-desc-none | 0 | 0 | 10 | 0 | 0 | 0 |
| common-desc-column | 0 | 0 | 30 | 0 | 0 | 0 |
| common-desc-deleted | 0 | 0 | 30 | 0 | 0 | 0 |
| common-desc-segments | 0 | 0 | 80 | 0 | 0 | 0 |
| common-desc-scan | 0 | 0 | 30 | 600,000 | 0 | 0 |
| common-desc-rowid | 0 | 0 | 60 | 0 | 0 | 0 |
| common-rowid-segments | 13,900 | 0 | 80 | 0 | 0 | 0 |
| common-rowid-multilevel | 320 | 0 | 30 | 0 | 0 | 0 |
| common-desc-multilevel | 0 | 0 | 30 | 0 | 0 | 0 |
| common-rowid-no-index | 599,420 | 0 | 0 | 0 | 0 | 0 |
| common-desc-no-index | 0 | 0 | 0 | 0 | 0 | 0 |
| cached-desc | 0 | 0 | 30 | 600,000 | 0 | 0 |
| cached-asc | 599,520 | 0 | 0 | 600,000 | 0 | 0 |
| cached-rowid | 599,520 | 0 | 0 | 600,000 | 0 | 0 |
| cached-desc-rowid | 0 | 0 | 30 | 600,000 | 0 | 0 |
| cached-column | 0 | 0 | 30 | 0 | 0 | 0 |
| cached-prefix | 0 | 0 | 30 | 600,000 | 0 | 0 |
| cached-none | 0 | 0 | 10 | 0 | 0 | 0 |
| cached-column-detail | 0 | 0 | 30 | 0 | 0 | 0 |
| cached-deleted | 0 | 0 | 30 | 514,290 | 0 | 0 |
| cached-desc-scan | 0 | 0 | 30 | 600,000 | 0 | 0 |
| fts4-reads | 0 | 8,063,890 | 0 | 0 | 0 | 160,000 |
| fts5-reads | 0 | 8,077,860 | 0 | 0 | 0 | 170,000 |
| writes | 573,130 | 706,220 | 0 | 223,480 | 0 | 13,480 |
| fts4-merge | 0 | 108,837 | 0 | 0 | 0 | 0 |
| fts5-merge | 1,989,333 | 511,497 | 0 | 306,990 | 0 | 0 |

## Original read ratios

Both observations remain separate. This table is the 62-case subset of the unchanged 448 population, not the additional cached-phrase/repeated-prefix lifecycle companions.

| Original identity | Before slowdown | Current slowdown | Managed-time change |
| --- | ---: | ---: | ---: |
| extensions / fts4 / term / memory / one batch transaction | 1.8461× / 1.8190× | 1.8046× / 1.8138× | +0.1% / -0.2% |
| extensions / fts4 / phrase / memory / one batch transaction | 1.4718× / 1.4854× | 1.5251× / 1.5044× | +0.6% / +1.1% |
| extensions / fts4 / prefix / memory / one batch transaction | 3.2797× / 3.2712× | 3.2629× / 3.3250× | -0.0% / -0.0% |
| extensions / fts4 / prefix-indexed / memory / one batch transaction | 1.8081× / 1.8545× | 1.8791× / 1.8573× | +1.4% / +0.5% |
| extensions / fts4 / rowid-point / memory / one batch transaction | 3.9888× / 3.9394× | 3.9676× / 3.9336× | +0.8% / -0.9% |
| extensions / fts4 / snippet / memory / one batch transaction | 2.4754× / 2.4980× | 2.4957× / 2.4840× | +0.7% / +0.3% |
| extensions / fts5 / term / memory / one batch transaction | 2.5367× / 2.5195× | 2.5126× / 2.4267× | +1.0% / -0.0% |
| extensions / fts5 / phrase / memory / one batch transaction | 2.3188× / 2.3452× | 2.2520× / 2.3086× | +0.1% / -0.4% |
| extensions / fts5 / prefix / memory / one batch transaction | 2.6923× / 2.7694× | 2.7181× / 2.7071× | +0.4% / -1.4% |
| extensions / fts5 / prefix-indexed / memory / one batch transaction | 2.6999× / 2.5961× | 2.6828× / 2.6254× | -1.9% / -0.7% |
| extensions / fts5 / rowid-point / memory / one batch transaction | 3.2122× / 3.1692× | 3.2258× / 3.2230× | -0.9% / -0.1% |
| extensions / fts5 / rank-top10 / memory / one batch transaction | 1.4927× / 1.4710× | 1.4870× / 1.4967× | -0.9% / -0.8% |
| extensions / fts5 / snippet / memory / one batch transaction | 1.7072× / 1.7123× | 1.6753× / 1.7330× | +0.5% / +0.3% |
| fts-lookup / rare-small | 2.6765× / 2.5929× | 2.0942× / 2.5875× | -21.8% / +14.0% |
| fts-lookup / rare-cold | 2.0945× / 2.4647× | 2.5222× / 2.5278× | +20.4% / +8.6% |
| fts-lookup / absent-cold | 2.2118× / 2.0470× | 2.6764× / 2.3824× | +21.0% / +16.4% |
| fts-lookup / rare-warm | 0.2675× / 0.2633× | 0.2732× / 0.2599× | +2.5% / -2.1% |
| fts-lookup / rotating-terms | 1.7909× / 1.8625× | 1.8233× / 1.8453× | +2.1% / +1.6% |
| fts-lookup / common-cold | 3.2448× / 3.3203× | 3.2170× / 3.1212× | +1.5% / -2.5% |
| fts-lookup / common-warm | 2.3029× / 2.2757× | 2.3017× / 2.2525× | +0.0% / -0.3% |
| fts-lookup / phrase-cold | 2.2407× / 1.8148× | 1.8000× / 1.8286× | -10.7% / +4.5% |
| fts-lookup / phrase-warm | 0.1571× / 0.1596× | 0.1622× / 0.1551× | +3.9% / -0.7% |
| fts-lookup / common-large-cold | 3.3300× / 3.2521× | 3.3686× / 3.0699× | +1.8% / -0.3% |
| fts-lookup / common-large-warm | 2.3375× / 2.2751× | 2.2937× / 2.3049× | -0.9% / -1.1% |
| fts-lookup / common-limit | 1.9875× / 2.1333× | 2.2218× / 2.2231× | +7.1% / +12.9% |
| fts-lookup / boolean-cold | 2.2407× / 2.2826× | 2.1333× / 2.1542× | -15.4% / -1.5% |
| fts-lookup / prefix-cold | 2.8870× / 2.7909× | 2.7000× / 3.3956× | -6.5% / +27.2% |
| fts-lookup / prefix-indexed | 3.1580× / 3.2708× | 3.0604× / 3.2303× | -3.9% / +2.8% |
| fts-lookup / rank-cold | 1.7767× / 1.5878× | 1.6435× / 1.8630× | -1.0% / +31.6% |
| fts-lookup / detail-none | 2.0125× / 2.4562× | 2.0937× / 2.0438× | +4.0% / -16.8% |
| fts-lookup / detail-column | 2.1942× / 2.2530× | 2.3438× / 2.4625× | +0.5% / +2.9% |
| fts-lookup / contentless-deleted | 2.7470× / 2.5000× | 2.4823× / 2.3667× | -9.6% / -10.3% |
| fts-lookup / common-limit-warm | 0.1533× / 0.1573× | 0.1570× / 0.1530× | +2.4% / -1.6% |
| fts-lookup / common-limit-none | 1.6533× / 1.6171× | 1.7467× / 1.6567× | +5.6% / -12.2% |
| fts-lookup / common-limit-column | 1.9458× / 1.9218× | 2.0875× / 2.0346× | +7.3% / +19.7% |
| fts-lookup / common-limit-deleted | 2.2462× / 2.5760× | 2.4583× / 2.4541× | +1.0% / -8.5% |
| fts-lookup / common-limit-segments | 1.6047× / 1.7045× | 1.5511× / 1.8286× | +1.2% / +2.4% |
| fts-lookup / common-limit-offset | 2.5745× / 2.5500× | 2.6911× / 2.4470× | +0.7% / +0.8% |
| fts-lookup / common-limit-rowid | 2.0678× / 2.1233× | 2.0312× / 2.0162× | +1.4% / -1.9% |
| fts-lookup / common-limit-desc | 2.0353× / 2.2562× | 2.3469× / 2.5000× | +8.5% / +7.3% |
| fts-lookup / common-desc-warm | 0.3143× / 0.3023× | 0.3099× / 0.3150× | +0.5% / +1.1% |
| fts-lookup / common-desc-none | 1.8409× / 1.8711× | 1.8386× / 1.7250× | -0.1% / -9.9% |
| fts-lookup / common-desc-column | 2.0125× / 2.1788× | 1.8545× / 2.0469× | -5.0% / -8.9% |
| fts-lookup / common-desc-deleted | 2.1879× / 2.1177× | 2.3906× / 2.1343× | +6.0% / +3.8% |
| fts-lookup / common-desc-segments | 1.5345× / 1.8018× | 1.8304× / 1.5721× | +15.2% / -5.0% |
| fts-lookup / common-desc-scan | 2.3180× / 2.3330× | 2.2447× / 2.3544× | +0.1% / +1.8% |
| fts-lookup / common-desc-rowid | 1.4125× / 1.4178× | 1.4069× / 1.5556× | +1.0% / +8.2% |
| fts-lookup / common-rowid-segments | 1.6315× / 1.6709× | 1.5868× / 1.6161× | -4.5% / -1.5% |
| fts-lookup / common-rowid-multilevel | 1.7171× / 1.8024× | 1.7073× / 1.6867× | -0.6% / +0.3% |
| fts-lookup / common-desc-multilevel | 2.2724× / 2.3067× | 2.2633× / 2.3069× | +3.0% / -3.3% |
| fts-lookup / common-rowid-no-index | 0.7738× / 0.7094× | 0.7155× / 0.7301× | -4.1% / +2.6% |
| fts-lookup / common-desc-no-index | 2.0212× / 2.0327× | 2.1722× / 2.2000× | +11.6% / +8.2% |
| fts-lookup / cached-desc | 0.3483× / 0.3398× | 0.3502× / 0.3555× | +0.1% / +1.5% |
| fts-lookup / cached-asc | 0.5221× / 0.5088× | 0.5065× / 0.5139× | +0.2% / +0.5% |
| fts-lookup / cached-rowid | 0.4177× / 0.4144× | 0.4097× / 0.4191× | +2.0% / -0.6% |
| fts-lookup / cached-desc-rowid | 0.1508× / 0.1508× | 0.1535× / 0.1483× | -0.2% / -1.1% |
| fts-lookup / cached-column | 0.5351× / 0.5383× | 0.5500× / 0.5350× | +1.0% / -2.9% |
| fts-lookup / cached-prefix | 0.2862× / 0.2742× | 0.2917× / 0.2866× | -0.7% / +1.0% |
| fts-lookup / cached-none | 0.2895× / 0.2843× | 0.2904× / 0.2951× | +0.0% / +1.0% |
| fts-lookup / cached-column-detail | 0.5432× / 0.5371× | 0.5445× / 0.5400× | -0.2% / -1.8% |
| fts-lookup / cached-deleted | 0.5232× / 0.5207× | 0.5286× / 0.5323× | -0.5% / +0.9% |
| fts-lookup / cached-desc-scan | 1.4837× / 1.4774× | 1.4882× / 1.5073× | -0.7% / +0.9% |
