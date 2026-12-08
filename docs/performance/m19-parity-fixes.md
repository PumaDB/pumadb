# M19 parity-fix performance tracking

macOS arm64; SQLite 3.54.0. These paired measurements compare frozen M19-start
and candidate engines using identical benchmark binaries. Every slowdown is
**managed elapsed time / native SQLite elapsed time**. Raw native and managed
times, allocations, plans, seven-sample measurements and assembly hashes remain
in the linked summaries and their referenced manifests/raw reports.

**These are affected-family and common-control subsets, not a 448-scenario run.**
The affected subsets use the established untiered policy; the supplemental
28 common controls use their established default-tiering policy. Do not combine
their counts or compare ratios across those policies.

## Paired checkpoint counts

The latest candidate is **C143**. Its 166 affected controls (`docs/performance/performance-m19-c143-affected1870-scenarios.md`)
have cumulative counts **10/45/86/128/164 → 10/43/88/130/164** at
<1/<1.2/<1.6/<2/<5×. The separate 28 default-runtime controls (`docs/performance/performance-m19-c143-common1871-scenarios.md`)
move **2/6/8/8/15 → 2/7/8/8/15**. Initial indexed-write, preparation and FTS
alerts, their repeats, and identical-binary evidence are retained in the
[C143 review](#c143-correlated-filter-order-and-final-regression-controls).
These subsets do not update the historical 448 counts: **82/180/259/343/442**.

C124 adds exact-miss-only stale expression-index recovery and integrity diagnostics.
Its 183 affected controls (`docs/performance/performance-m19-c124-affected1490-scenarios.md`) move
**13/55/101/144/181 → 11/52/102/144/181**. Primary-key reads remain
1.073/1.135× (−1.0/+0.1%); short changed-rowid writes 1.167/1.199×
(−1.0/+1.1%); long writes 1.220/1.181× (+0.9/−0.2%), losing paired <1.2×.
A real reported alert is retained: no-index generated transfer is +17.2/+11.2%
with unchanged 7,256,528 B allocation. The complete maintenance confirmation (`docs/performance/performance-m19-c124-maintenance-confirm1492-scenarios.md`)
does not repeat it (−7.2/+23.0%); the identical-C124 control (`docs/performance/performance-m19-c124-maintenance-identical1496-scenarios.md`)
is −0.1/+4.4%. Native and managed samples have substantial file/GC-history
variation. The transfer loop, B-tree transfer/mutation and pager sources are
byte-identical across C123/C124; this operation never performs an index deletion.
The source-regression hypothesis is not supported, while the raw alert and lost
threshold passes remain visible.

The 28 default-runtime controls (`docs/performance/performance-m19-c124-common1489-scenarios.md`)
move **3/7/8/8/15 → 3/6/8/9/16**. Point reads are 4.811/4.713×,
+2.4/−3.6%; NORMAL bulk 4.979/4.797×, +17.3/−2.5%; FULL bulk
4.332/4.454×, +16.7/+2.5%. Changed-rowid indexed writes lose paired <1.2×
at 1.218/1.060× (+14.6/+0.0%), recurring in confirmation (`docs/performance/performance-m19-c124-indexed-confirm1494-scenarios.md`)
at 1.243/1.078× (+16.8/+0.8%). This is explicitly retained. An
identical-C124 indexed control (`docs/performance/performance-m19-c124-indexed-identical1497-scenarios.md`)
reproduces the same transition: −0.8/+16.1%, 1.096/1.217×. Slow processes
start around 50–52 ms and fall to 43 ms within the seven samples; fast processes
start at 43–45 ms, with zero collections and identical 3,560 B/repeat. This
supports default-runtime tiering timing, rather than a new steady-state write
cost; it is not seven passing <1.2× identities. The untiered family has no
repeated write regression. FTS5 updates remain a +3.3/+5.3% default-runtime
watch at 5.425/5.454×. No full-448 count is changed.

C123 (`57ab868a37b4fe1a2d01dc0de99f7fe554d989b56c17e0952c61d36f69c131f8`)
qualifies the replacement 12 DISTINCT controls (`docs/performance/performance-m19-c123-distinct1467-scenarios.md`):
**0/2/3/8/12 → 0/2/4/8/12**, no repeated alert. Full DISTINCT is
**1.549/1.535×**, −6.4/−1.5%, with **813,920 → 534,328 B**; LIMIT 10
**1.677/1.714×**, −3.0/+0.7%. Fixed-key unique preparation improves
13.7/5.8%, execution 3.4/2.0%; nullable and separate-order controls remain.
Point execution is **1.090/1.065×**, −0.6/−1.7%, zero allocation. This
replaces C122's rejected sort-all implementation; it does not erase that receipt.
Natural ascending unlimited UTF-8 results share the key set; other order/limit
contracts retain the existing general paths.

C121 (`46967d571115dbb37c3f3a170c74176aee4e2bf4ee050434889930c1fdc26a74`)
removes redundant aggregate-DISTINCT preparation and fixes CREATE/VACUUM schema
SQL boundaries. Its 12 aggregate controls (`docs/performance/performance-m19-c121-distinct1453-scenarios.md`)
retain ordered execution **2.848/2.780×**, grouped **3.430/3.474×** and
narrow **5.022/4.997×**. Against C118 those executions improve
65.2/61.9%, 46.4/39.3% and 29.8/21.1%; unordered execution is
1.685/1.633×. Ordered prepare is now +7.6/+7.7%; joined prepare
+0.1/+14.5% with allocation 10,152 B (C119: 11,368 B). There is no
repeated alert, but the joined preparation cost remains a watchpoint. The
preceding C120 receipt (`docs/performance/performance-m19-c120-distinct1441-scenarios.md`)
retains its joined-prepare +14.4/+13.3% alert; it is not erased.

The 183 affected controls (`docs/performance/performance-m19-c121-affected1456-scenarios.md`)
move **12/53/104/144/181 → 12/52/106/147/181**, without repeated alerts.
Primary-key execution is **1.114/1.102×**, −2.5/−0.4%; short changed-rowid
writes **1.170/1.197×**, +1.5/−0.4%; long writes **1.186/1.186×**,
−0.6/−0.3%. Same-page backup is 1.129/1.012× and generated stored-column
transfer 1.221/1.313×. Small-page transfer retains a one-process +17.1%
watch, and narrow transfer loses paired <1.2× at 1.168/1.204×.

The separate default-runtime 28 common controls (`docs/performance/performance-m19-c121-common1458-scenarios.md`)
move **3/7/8/8/16 → 2/7/8/8/16**, without repeated alerts. Point reads are
4.671/4.831×, −1.3/+0.5%; NORMAL bulk 4.825/4.705×, +13.2/+1.4%;
FULL bulk 4.544/4.490×, +10.3/−0.6%. All seven indexed writes remain
below 1.2×; changed-rowid writes are 1.039/1.069×, −3.1/+0.9%.
Interior updates lose <1× at 0.971/1.022×. FTS4 term is 2.527/2.700×;
FTS5 term 3.595/3.387×. FTS5 update is 5.264/5.380×, +27.6/+5.5%,
with unchanged allocation: a default-tiering watch, not a claimed improvement.
Engine 1454 passes 4,289 tests with 12 platform skips; full parity 1436
passed 111,182 with 676 skips before these later changes.

The C122 sort-all DISTINCT pilot (`docs/performance/performance-m19-c122-distinct1462-scenarios.md`)
is **rejected**: full execution regresses 13.5/17.4% and LIMIT 10
52.5/60.1%. SQLite `select.c` shares GROUP BY/ORDER BY storage, but
sorting all duplicate managed rows discards profitable early elimination.
The successor reuses the existing ordered key set for natural unlimited
ascending results and retains bounded top-N admission for LIMIT. Its measurements
must qualify independently. No historical 448-scenario count changes here.

C119 (`390251b1d57cbb244a7181e1ac08113ef57a8c94ea31d376b4011b2e033988f5`)
adds ordered/unique aggregate DISTINCT. Its 12 supplemental controls (`docs/performance/performance-m19-c119-distinct1435-scenarios.md`)
move **0/1/1/3/8 → 0/1/1/3/11** against C118. Ordered execution improves
**7.390/7.404× → 2.833/2.792×**, −60.8/−55.9%, with allocation
**386,856 → 3,096 B** per operation. Grouped execution improves
**6.104/5.967× → 3.651/3.264×**, −40.3/−36.3%, and allocation
**370,688 → 11,328 B**. The narrow original fixture improves
**6.126/6.123× → 4.845/4.761×**, −20.9/−21.7%. Unordered execution
is **1.676/1.662×**, with unchanged allocation and elapsed −8.1/+19.5%;
native elapsed changes −11.7/+18.2% in those same processes. Point execution
is **1.034/1.106×**, +3.1/+5.5%, with zero allocation.

**Preparation alerts remain open:** ordered prepare is +11.0/+22.4% at
3.155/3.173× and +168 B; original joined prepare is +20.3/+19.7% at
4.409/4.606× and +2,056 B. Joined execution is 13.325/12.342×,
+3.1/−11.5%, with allocation 22,560 → 26,632 B. These costs require
follow-up; the execution gains do not waive the alerts. Engine 1434 passes;
full parity 1436 passed; the C121 follow-up above resolves the repeated preparation alerts and reports protected controls.

C118's 183 affected controls (`docs/performance/performance-m19-c118-affected1422-scenarios.md`)
move **13/51/104/144/181 → 13/52/104/144/181**, with no repeated alert.
Primary-key execution is **1.119/1.097×**, +0.2/+13.8% elapsed; native
also slows in the second process. Short changed-rowid writes are
**1.189/1.180×**, +0.1/−0.1%, and long writes **1.182/1.173×**,
+0.8/−0.8%. Interior all-values updates lose paired <1.2× at
1.232/1.183×; OR/IN execution loses <2× at 1.985/2.019×. Same-size
backup is 1.132/1.098×, −20.0/+22.8% elapsed with unchanged allocation;
small-page backup is 2.010/1.760×, losing <2× despite elapsed −5.6/−0.3%.

C118's 28 common controls (`docs/performance/performance-m19-c118-common1425-scenarios.md`)
move **3/7/8/8/14 → 2/7/8/8/15**, with no repeated alert. Point reads
are **4.823/4.835×**, −0.4/−0.8%; NORMAL bulk **5.148/4.740×**,
+15.2/−3.6%; FULL bulk **4.602/4.535×**, +14.5/−0.2%. All seven
indexed writes stay below 1.2×; changed-rowid writes are 1.058/1.055×,
−0.0/+2.1%. Interior updates lose <1× at 1.035/0.987×. FTS4 term
execution is 2.568/2.604× and FTS5 3.039/3.416×; FTS5 updates are
3.078/4.386×, −16.3/−20.1%. The earlier large FTS alert does not
recur, but default-tiering variability remains an explicit watch.

C118 (`dc7f523a6c8c609fc3ad4ffedfbe05def2b3b1b121d8170c7e65604e91b5af4d`)
adds multi-key IN early-out and reuses positive leading-key evidence already
read from an index entry. The 12 IN controls (`docs/performance/performance-m19-c118-inearly1420-scenarios.md`)
move **0/1/1/7/12 → 1/2/3/9/12** against C116. Missing fixed prefixes improve
**2.664/2.591× → 0.642/0.620×**, −76.0/−75.7%; missing middle prefixes
**2.387/2.339× → 1.313/1.360×**, −46.1/−44.1%. Matching suffixes are
**2.059/2.022×**, −2.8/+3.5%, at 13,288 B; single-IN execution
**1.665/1.736×**, −1.4/+0.4%. Point execution is **0.995/1.044×**,
+7.9/+2.8% elapsed, still a small-timing watch. There is no repeated >10% alert.

The preceding C117 receipt (`docs/performance/performance-m19-c117-inearly1415-scenarios.md`)
retains its repeated 12–14% single-IN elapsed alerts. Its
confirmation (`docs/performance/performance-m19-c117-inearly-confirm1417-scenarios.md`)
does not reproduce those alerts, but finds matching suffixes +6.7/+7.9% slower.
That real remaining cost motivated C118's reuse of positive prefix evidence,
removing a separate cursor and 152 B from the matching fixture. All original
alerts and samples remain available. C118 passes 271 focused tests; the
183-case protected/affected sweep is recorded above. These are supplemental controls,
not additions to the historical 448 population.

C116 (`8297655a78290b0ef6d8de76da1b92b84b2e5e5a011c2251b2f89298ebec5567`)
removes both boxed width-calculation enumerators without changing estimates.
The 12 selectivity controls (`docs/performance/performance-m19-c116-selectivity1407-scenarios.md`)
retain **0/1/3/5/10** cumulative passes and have no repeated >10% alert.
Forced-index preparation falls from **5,616 to 5,544 B** per operation,
confirming removal of all 72 added bytes; elapsed changes are −4.8/−2.5%.
Matching execution is **1.491/1.477×**, missing execution **5.408/5.285×**,
and the point control **1.060/1.049×**. Full parity 1405 passes 110,986 tests
with 634 named skips and zero failures; the complete engine suite also passes.

The 28 common controls (`docs/performance/performance-m19-c116-common1408-scenarios.md`)
move **1/7/8/9/14 → 3/7/8/9/15** against C113, with no repeated >10% alert.
Prepared point reads are **4.850/4.729×**, +3.3/−0.1% elapsed; NORMAL bulk
writes **4.513/4.723×**, +3.4/−0.6%; FULL bulk writes **3.904/3.954×**,
+4.1/−2.8%. All seven indexed-write controls stay below 1.2×; changed-rowid
writes are **1.046/1.075×**, −2.5/+0.5%. The default-tiering FTS watch remains:
FTS4 term execution varies **2.667/11.470×**, FTS5 **3.674/14.812×**;
FTS5 update has a one-process +147.5% elapsed jump and +5.8% in the other.
Aggregate execution is +14.8/+2.1%. These raw observations are retained;
the absence of a repeated alert does not prove that the timing variance is
resolved. The isolated and untiered 1378/1379 confirmations remain distinct
from this policy. None of these subsets updates the historical 448 counts.

C115 (`2db41e5759b14a83a792c3ad522dc37cb225b2d064be6b02f45d0adddd8626fa`)
prices noncovering index traversal by relative row width, keeps table-lookup
cost separate, restores skip-scan uncertainty and credits already-proved ordered
prefix traversal before choosing access. The 12 selectivity controls (`docs/performance/performance-m19-c115-selectivity1400-scenarios.md`)
have counts **0/1/3/5/10**, versus C113's **0/1/2/5/10**. Unforced
half-population execution improves **1.941/1.814× → 1.439/1.440×**,
−23.5/−21.2%; absent-key execution improves **119.946/123.916× →
5.270/5.184×**, −95.6/−95.7%, with allocation falling from 9,104 to
2,760 B. The forced index and full-scan controls retain their access and do
not regress; point execution is **1.088/1.010×**, +0.5/+0.5%. Preparation
of the half-population query is a +0.9/+13.7% watch at **3.861/3.867×**;
forced index preparation allocates 72 B more for the new width calculation.
No repeated >10% alert appears. Common controls and full qualification are
pending; C114's failed skip-scan receipt remains in the implementation record.

C115's 183 affected controls (`docs/performance/performance-m19-c115-affected1401-scenarios.md`)
have counts **12/52/105/146/181**, versus C113's **13/52/104/142/181**,
without repeated alerts. Primary-key execution is **1.102/1.096×**,
+0.6/−1.7%; short changed-rowid writes **1.162/1.189×**, +0.0/−13.4%;
long changed-rowid writes **1.1995/1.1900×**, +0.0/−0.3%, strictly below
1.2× in both observations. Backup remains a watch: **1.217/1.223×**,
+8.6/+17.3%, losing a paired <1.2× pass despite unchanged backup code.
Small-page transfer is **1.341/1.523×**, −0.7/+27.0%. Other lost thresholds
are full SQL materialization of a long UTF-8 tail and interior all-values
indexed updates at 1.2×, and OR/IN execution at 2×. Original samples and
allocations remain available; no fresh 448-scenario count is inferred.

C113 (`e80b9eea04a78e65d611e3a82d695cd42e2f6a5c1814a8824f6af7cca87d7e19`)
binds CTE ORDER BY expressions before exposing their result columns, proves
forward derived-source ordering, and sorts only the remaining keys within each
proved prefix. It also accepts SQLite's ignored table-CHECK conflict clause.
The 12 derived-order controls (`docs/performance/performance-m19-c113-derived1374-scenarios.md`)
have counts **0/1/1/2/12**, versus C111's **0/1/1/2/11**. Partial-order
LIMIT/OFFSET execution improves **201.198/195.129× → 3.383/3.408×**,
−98.3% in both processes. Fully ordered streaming improves
**3.209/3.178× → 2.665/2.666×**, −18.4/−16.2%; materialized ordering
**2.970/2.956× → 2.505/2.544×**, −15.9/−10.6%. Full-result partial
sorting improves −8.7/−4.9%, to **2.416/2.447×**. The reversed-first-key
full-sort control stays **2.491/2.552×**, +1.1/−0.2%, and point execution
**1.019/1.086×**, +2.2/−0.8%. No repeated >10% alert appears. The limited
query still allocates 116,128 B per execution; owned join rows and general
iterator/aggregate overhead remain targets.

The 183 affected controls (`docs/performance/performance-m19-c113-affected1375-scenarios.md`)
have counts **10/50/102/145/181**, versus C109's **13/47/103/146/181**,
without repeated >10% alerts. Prepared primary-key execution stays
**1.109/1.104×**, −2.7/−1.4%. Short changed-rowid writes move to
**1.211/1.207×**, +7.8/+0.8%, losing a paired <1.2× pass; long changed-rowid
writes are **1.182/1.189×**, −3.0/+1.0%. Same-size backup is
**1.100/1.021×**, −9.7/−18.3%, so its earlier alert does not recur here.
Generated stored transfer is **1.211/1.270×**, −11.7/+21.5%, and small-page
transfer **1.315/1.406×**, −12.5/+33.7%; these one-process swings remain
visible, with unchanged implementations. Other lost thresholds are late-Unicode
tail preparation at 1.2× and top-100 sorting, JSONB mutation preparation and
JSON array-insert preparation at 2×. The complete paired rows remain in the
inventory; gains and losses are not replaced with selected favorable repeats.

C113's 28 default-runtime common controls (`docs/performance/performance-m19-c113-common1376-scenarios.md`)
have counts **3/7/8/8/14**, versus **3/7/8/8/15**. Point reads remain
**4.757/4.762×**, −0.7/−3.1%; NORMAL bulk **4.844/4.612×**, −5.4/−10.0%;
FULL bulk **3.897/4.325×**, +6.4/−2.8%. All seven indexed writes remain
below 1.2×; changed-rowid writes are **1.114/1.080×**, +3.6/+4.0%.
FTS term queries raised repeated alerts: FTS4 **11.418/12.013×**,
+347/+377%, and FTS5 **4.275/14.973×**, +30/+320%, with unchanged
allocations. The isolated default-runtime confirmation (`docs/performance/performance-m19-c113-fts-confirm1378-scenarios.md`)
does not reproduce these large shifts: FTS4 **2.534/5.042×**, −6.0/+17.8%,
and FTS5 **3.360/3.547×**, −9.5/+0.5%. The independently recorded
untiered diagnostic (`docs/performance/performance-m19-c113-fts-untiered1379-scenarios.md`)
is stable: FTS4 **1.841/1.844×**, +1.3/−1.7%, FTS5 **2.464/2.500×**,
−4.9/+4.9%, with both update controls below 1.2×. Normal-runtime samples
include abrupt within-process transitions; this supports a tiered-compilation
explanation, not extra engine work. It does not erase the original alert or
substitute untiered results for the common watchlist. Keep FTS on the next
common-control confirmation.

The C113 identical-binary selectivity diagnostic (`docs/performance/performance-m19-c113-selectivity1377-scenarios.md`)
retains the full original 200-row/two-key `whereG` population. Unforced
half-population execution is **1.817/1.924×**, whereas forced index execution
is **1.503/1.504×**. The absent key is **123.396/121.542×** with a table
scan versus **5.304/5.186×** with the index. This measures the actual managed
access tradeoff before changing costs; forced controls and point reads remain
in the separate supplemental suite. Both copies have **0/1/2/5/10** counts.

C111 (`938175c6b2e990a5c6781f6190d65fdf82038cb5194fef6ed74ca842325cd096`)
retains C110's single-aggregate endpoint execution for bare columns and wrapped
min/max, while reusing the already-proved stored-expression key during planning.
The 12 projected endpoint controls (`docs/performance/performance-m19-c111-projected1347-scenarios.md`)
keep counts **0/1/1/2/7** in both candidates. Bare min improves
**546.916/566.872× → 5.759/5.673×**, wrapped max
**1266.753/1250.639× → 6.392/6.337×**, coalesced min
**568.050/557.369× → 6.302/6.446×**, and duplicate min
**509.382/508.935× → 5.200/5.586×**. Execution falls 98.9–99.5%;
residual iterator/aggregate allocation is 3,824–4,176 B per execution.
The reversed-expression scan control stays **5.633/5.582×**, +2.5/+2.0%;
its preparation is **2.743/2.715×**, +1.0/+3.7%, with 4,648 B instead
of C110's 4,832 B. Point execution is **1.074/1.104×**, −2.8/+1.2%.
No repeated >10% timing or ratio alert appears. The earlier
C110 checkpoint (`docs/performance/performance-m19-c110-projected1337-scenarios.md`) is retained:
it had the same execution gains, but scan preparation +10.4/+9.1% and a
repeated ratio alert. The C111 simplification addresses that avoidable work.

C109's 183 affected controls (`docs/performance/performance-m19-c109-affected1329-scenarios.md`)
have counts **13/53/103/145/181**, versus **12/52/101/144/181**.
Prepared primary-key execution stays **1.127/1.100×**, +0.2/+1.4%; short
changed-rowid writes **1.173/1.183×**, −1.0/+2.3%. Long changed-rowid
writes are **1.225/1.170×**, +4.3/−0.7%, losing a paired <1.2× pass.
Generated no-index transfer improves **1.017/1.042×**, −17.1/−16.9%.
Small-page transfer's +11.8/+14.0% alert did not reproduce in the
12 isolated maintenance controls (`docs/performance/performance-m19-c109-maintenance1333-scenarios.md`):
**1.350/1.390×**, −14.4/+3.1%. Same-size backup, however, showed
+18.4/+11.7%, **0.954/1.227×**, following +9.0/+7.2% in the broader run.
The timed backup implementation is unchanged; allocation is 88,936 B and
there are no collections. An identical-C109-binary control (`docs/performance/performance-m19-c109-maintenance-identical1348-scenarios.md`)
then measured −10.8/+9.3%, **0.578/1.130×**, with native timing also
varying substantially. This supports a filesystem/process variability
explanation, but does not erase the original repeated alert; backup remains
a watch for the next broad confirmation. All raw samples are retained.

C109's 28 common controls (`docs/performance/performance-m19-c109-common1331-scenarios.md`)
have counts **3/7/8/8/16**, versus **3/7/8/8/15**, without repeated alerts.
Point reads are **4.843/4.818×**, −0.0/+0.4%; NORMAL bulk writes
**4.648/4.786×**, −3.7/+6.0%; FULL bulk **4.508/4.247×**, +17.4/−4.4%
(one-process watch). All seven indexed-write cases remain below 1.2×;
changed-rowid writes are **1.040/1.047×**, −0.8/−6.5%. These default-runtime
ratios remain separate from untiered preparation/execution controls.

C109 (`ec2635c4c0647f91a3cf959fc1ed35f9a0a09c29f85145724849766e94e00441`)
uses stored expression keys for extrema and uncorrelated scalar subqueries as
seek bounds. The 12 paired supplemental measurements (`docs/performance/performance-m19-c109-extrema1325-scenarios.md`)
have counts **0/1/1/2/10**, versus **0/1/1/2/7**. On the complete 2,048-row
fixture, expression min improves **700.136/687.327× → 2.822/2.899×**,
max **1421.424/1480.566× → 3.344/3.169×**, scalar rowid bounds
**2273.177/2291.875× → 4.217/4.153×**, and secondary-index scalar bounds
**2089.000/2131.330× → 5.747/5.527×**. These are removal of unnecessary
full scans (−99.6% to −99.8% elapsed), not universal query-speed ratios.
The reversed-expression full-scan control stays **6.061/5.941×**, +2.2/−0.7%,
and point execution **1.112/1.070×**, −12.7/−0.3%. Reversed-expression
preparation moves +21.1/+5.2%, a retained smaller watch; no repeated >10%
alert appears. General subquery/iterator allocation remains above target.

C108 (`e4ec4a5b5bc50b8f8be2f5c8beaf2b5f8e8125695942d53dd8e8d91a72779c53`)
reuses join access candidates by actual prerequisite tables, preserving opaque
subquery fallbacks and first-loop eligibility. Join row buffers allocate only
after a first input row arrives. The 12 TPC-H/star controls (`docs/performance/performance-m19-c108-tpch1316-scenarios.md`)
have counts **0/1/1/2/4**, versus **0/0/1/2/3**, without repeated alerts.
Market-share preparation falls −81.6/−80.7% to **5.386/5.279×**;
nine-table preparation −78.4/−77.9% to **8.180/8.151×**;
64-table preparation −98.1% in both processes to **4.760/4.851×**.
The latter allocates 1,240,560 B instead of 42,881,176 B per preparation.
Market-share execution stays **3.777/3.903×**, −0.6/+0.2%, and revenue
**8.069/8.047×**, +1.6/−0.4%. Empty 64-table execution improves
−20.8/−25.3% to **12.765/14.800×**, allocating 17,200 B instead of
40,496 B, but remains slower than C104. Iterator startup through empty wide
joins remains a target; these timings do not represent populated star joins.

C107's 183 affected controls (`docs/performance/performance-m19-c107-affected1310-scenarios.md`)
give counts **13/49/104/149/181**, versus **13/53/101/146/181**, with no
repeated alerts. Primary-key execution is **1.109/1.109×**, −2.9/−2.2%;
long changed-rowid writes **1.178/1.182×**, +0.6/−0.3%; generated stored
transfer **1.067/1.074×**, −5.8/−1.8%. Generated no-index transfer has a
one-process +18.3/+1.0% watch. Four lost <1.2× passes remain recorded; native
and managed variation must not be replaced with selected favorable repeats.
The 28 common controls (`docs/performance/performance-m19-c107-common1311-scenarios.md`) have
counts **3/6/8/8/16**, versus **3/7/8/8/15**. Point reads stay
**4.743/4.772×**, −2.2/+0.5%; NORMAL bulk **4.692/4.780×**, +4.6/−0.4%;
FULL bulk **3.923/4.298×**, −2.3/+1.5%. The RTREE update +41.9/+41.3%
alert did not reproduce in the 10 isolated confirmations (`docs/performance/performance-m19-c107-confirm1313-scenarios.md`):
**6.557/4.856×**, +1.5/−28.1%, unchanged allocation. Both results are retained.
Those confirmations keep **3/6/7/7/7** counts and no repeated alerts; indexed
changed-rowid **1.043/1.215×** crosses the threshold in both candidates.

C107 (`178378ffb65cea83e5e2f8c6e0a48841d6436d1337357b9381309e0ee5e2f32f`)
supplies proved partial-index constants with their declared affinity. The
12 paired constant-coverage controls (`docs/performance/performance-m19-c107-partial1307-scenarios.md`)
have cumulative counts **1/2/4/5/12**, versus **1/2/3/4/11**, with no
repeated >10% alerts. Full covering scans improve **4.023/3.861× →
1.446/1.453×**, −67.9/−63.0% elapsed; aggregate execution improves
**19.579/20.559× → 3.464/3.445×**, −83.2/−83.2%. Reverse LIMIT improves
to **2.012/2.015×**, −24.8/−20.9%. The noncovering control stays
**1.162/1.157×**, +0.8/−0.1%, and ordinary covering **1.527/1.535×**,
−1.2/−2.7%. Point execution remains **0.963/0.965×**; its +1.8/+18.7%
elapsed movement includes a corresponding native-time swing in the second
process and remains recorded. Partial noncovering preparation is a smaller
+6.5/+2.1% watch. Broader affected and common controls are recorded above.

C105 removes dominated equivalent join paths before the eight-path bound;
C106 separately applies SQLite's star-query full-scan cost principle. These
are measured separately with C104→C105 (`docs/performance/performance-m19-c105-tpch1293-scenarios.md`)
and C105→C106 (`docs/performance/performance-m19-c106-tpch1296-scenarios.md`). The 12 supplemental
measurements preserve original TPC-H schema/statistics, a populated 4,096-row
lineitem fixture, and the original empty 4/9/64-table star schemas. They do
not contribute to the 448 counts.

C105 market-share execution improves **120.978/128.536× → 3.891/3.812×**,
−97.1% elapsed in both processes. Its preparation regresses +90.3/+89.5%
to **27.102/27.112×**; nine-table preparation rises +147.4/+145.7% to
**57.324/58.601×**. More distinct source sets survive the corrected search.
C106 reduces nine-table preparation −34.2/−33.8% to **38.045/38.221×**,
and 64-table preparation −30.8/−31.7% to **254.822/249.713×**, but leaves
substantial repeated access planning. Market-share execution stays
**3.802/3.844×**, +1.0/+0.9% elapsed, and revenue **8.064/7.970×**,
+0.7/+0.6%. C106's changed star plans increase empty-query startup:
nine-table **7.167/6.985×**, +79.2/+71.4%, and 64-table **18.600/16.235×**,
+272/+268%. Their measured batches are only 0.046–0.047 ms/64 executions
and 0.028 ms/8 executions, respectively; they are real startup regressions,
not populated-join throughput results. Point execution is a smaller watch
at **1.328/1.306×**, +8.6/+7.0%, requiring broader common controls.
Preparation reuse and empty-input allocation remain correction targets.
Supplemental C105 cumulative counts are **0/0/1/2/4**, unchanged; C106
has **0/0/1/2/3**, versus **0/0/1/2/5** for its fresh C105 pair. Both
processes must pass each threshold; the lost <5× passes stay reported.

C104 (`71ba33e364aea653e0fe1f3fe57685c2e9246b4d83d1535cc8ccd9114c211dca`)
streams proved ordered scalar/IN/skip prefixes and preserves lazy nested-loop
IN evaluation. The 12 prefix measurements (`docs/performance/performance-m19-c104-prefix1264-scenarios.md`)
have cumulative counts **0/1/2/7/12**, versus **0/1/1/5/11**. Ordered IN
LIMIT 1 improves from **262.268/263.102× to 1.380/1.380×** (−99.5% elapsed);
complete ordered IN reads are **1.738/1.727×** (−51.0/−44.0%). Forward skip
is **2.099/2.065×** (−29.5/−26.0%), reverse **2.106/2.057×**
(−41.5/−33.2%), and suffix-range **2.318/2.378×** (−10.1/+2.8%). Point
execution stays **1.055/1.071×**, −13.4/−7.5%, with no allocation. Reverse
and range preparation remain smaller +6–7% elapsed watches. The
12 shared NULL-order controls (`docs/performance/performance-m19-c104-null1266-scenarios.md`)
retain **0/1/2/6/12** on both sides without repeated >10% alerts. NULL/IN
execution is **1.389/1.416×**, −3.0/−1.5%; NULL/skip **1.966/1.918×**,
−0.3/−0.4%; NULL LIMIT 1 **4.943/4.851×**, −8.5/+2.6%. These residual
ratios and the full controls remain visible.

The 183 affected controls (`docs/performance/performance-m19-c104-affected1269-scenarios.md`)
have **12/52/105/145/181**, versus **13/53/104/144/181**, with no repeated
>10% alerts. Long changed-rowid UPDATE is **1.183/1.174×**, +0.3/−0.4%;
long all-values UPDATE **1.094/1.089×**, +0.8/−0.1%. Generated transfer
without an index is **1.071/1.345×**, −1.3/−0.5% elapsed, with unchanged
allocation. Stored transfer has a +6.5/+7.6% elapsed watch; same-page backup
remains variable (**1.152/1.290×**, +25.1/−12.1%).

The 28 common controls (`docs/performance/performance-m19-c104-common1274-scenarios.md`)
have **3/6/8/8/13**, versus **3/7/8/8/16**, without repeated >10% alerts.
Point lookup is **4.694/4.653×**, −1.0/−0.9%; NORMAL bulk insert
**5.139/4.563×**, +13.4/−6.5%, and FULL **4.105/4.000×**, +13.6/+0.7%.
Six indexed-write scenarios pass both <1.2× measurements; changed-rowid
UPDATE crosses at **1.062/1.216×**, −1.6/+14.3%. This lost threshold and
single-process swings require confirmation; absence of a repeated alert does
not erase them. The cumulative 448 counts remain unchanged.

The 12 intermediate-skip controls (`docs/performance/performance-m19-c104-skip1278-scenarios.md`)
retain **2/2/2/4/12** with no repeated alerts. Matching rowid execution is
**1.580/1.633×**, −3.4/+0.4%; WITHOUT ROWID **1.717/1.772×**, −21.8/+1.1%.
Missing leading keys remain **0.594/0.598×** and **0.599/0.615×**.
The seven indexed-write confirmations (`docs/performance/performance-m19-c104-write-confirm1279-scenarios.md`)
retain six paired <1.2× passes; changed-rowid UPDATE is **1.243/1.059×**,
+15.1/−10.7% elapsed, with the crossing in the opposite process. An
identical C104-binary control (`docs/performance/performance-m19-c104-identical-writes1283-scenarios.md`)
also loses that threshold at **1.048/1.237×**, +1.0/+14.7%, while the other
six scenarios pass. This demonstrates run-history variability without a code
change; it does not identify its cause or erase the observed crossings.
Keep changed-rowid UPDATE in subsequent candidate confirmations.

C103 (`200383f9d01ff070ebc9226597f3a2538bce3cecb46eb285aa3f66a3a62b2db2`)
fixes join callback/error ordering while keeping correlated subqueries in
their later predicate phase. The 12 constant-join controls (`docs/performance/performance-m19-c103-constant1241-scenarios.md`)
retain **0/0/0/0/6** cumulative passes. Literal execution is **4.405/4.538×**,
+1.0/+0.9% elapsed; builtin **4.698/4.685×**, −2.1/−0.9%; missing-key
**4.185/4.138×**, +3.0/+0.0%. Preparation stays within 2.7% of C101.
The volatile control remains expensive at **93.167/93.863×**, with unchanged
5,313,920 B allocation; preserving callbacks is not a claim that it is fast.

The 183 affected controls (`docs/performance/performance-m19-c103-affected1243-scenarios.md`)
have **12/51/102/142/181**, versus **12/56/103/145/181**. Primary-key execution
is **1.093/1.089×**, +0.1/−3.6%; all-values indexed UPDATE **1.119/1.104×**,
−3.6/−7.7%. Expression-index execution initially flags +19.2/+17.5% elapsed,
but ratios change only +0.5/−0.2% because native time also rises. Generated
transfer without an index flags **1.313/1.358×**, +18.2/+18.9%, with unchanged
7,256,504 B. The 57-scenario confirmation (`docs/performance/performance-m19-c103-confirm1249-scenarios.md`)
has **3/11/24/37/57**, versus **2/12/25/38/57**. Expression-index execution
is **1.790/1.812×**, −13.7/+4.4%; changed-rowid long UPDATE **1.177/1.198×**,
−0.4/−0.3%, restoring its paired <1.2× pass. Generated transfer still runs
+8.6/+6.9% slower at **1.104/1.296×**; retain this smaller watch. Its seven
samples include changing GC histories and a 38.7 ms outlier; no samples are
removed or moved outside timing.

The 12 identical-binary maintenance controls (`docs/performance/performance-m19-c103-identical1251-scenarios.md`)
have **0/1/8/12/12** on both sides. The same C103 transfer binary spans
**1.135–1.566×**, with −5.3/+3.0% paired elapsed movement. Same-page backup
also varies +11.6/+5.5% without a code change. This establishes sensitivity to
measurement history; it does not prove a particular GC/I/O cause or erase the
original alerts. Backup and generated transfer remain confirmation targets.

The 28 default-runtime common controls (`docs/performance/performance-m19-c103-common1245-scenarios.md`)
have **3/7/8/8/16**, versus **2/7/8/8/16**. Point lookup is **4.818/4.884×**,
+0.3/+1.1%; NORMAL batch insert **4.541/4.822×**, +4.3/−1.4%; FULL
**4.241/4.306×**, +6.3/−1.2%. All seven indexed writes pass 1.2× in both
processes. Interior-page UPDATE remains an elapsed watch (+6.4/+9.1%) despite
**0.997/0.991×** ratios. FTS4 term is **2.664/2.540×**, −0.1/−6.9%; RTREE
update **8.600/6.228×**, +24.7/−12.6%, retaining the process variability.
These subsets do not update the historical 448 counts.

C101 (`0593f9db46864f2fba7c92cdaa4c350874ee9bd01dc8afd818ed30790a5c35cc`)
bounds skip-prefix enumeration by the known leading key and opens the suffix
cursor only after a prefix survives. Against C99, the
12 skip controls (`docs/performance/performance-m19-c101-skip1224-scenarios.md`) have cumulative
counts **2/2/2/4/12**, versus **1/1/1/2/9**. Matching rowid probes are
**1.590/1.630×** (−99.3% elapsed); WITHOUT ROWID **1.725/1.749×** (−99.2%).
Absent first keys are **0.610/0.607×** and **0.617/0.608×** respectively;
the latter recovers C100's 421% regression and is −7.4/+3.0% against C99.
The unary skip control is **2.396/2.541×**, +0.0/+2.0%; full-key point reads
**3.454/3.514×**, +1.2/+2.4%. WITHOUT ROWID preparation remains a smaller
watch: matching +3.7/+7.9%, missing +3.0/+6.3%.

The 183 affected controls (`docs/performance/performance-m19-c101-affected1225-scenarios.md`)
have **13/49/101/146/181**, versus **12/50/104/143/181**. Primary-key execution
is **1.184/1.098×**, +3.4/+0.1% elapsed. Short all-values indexed UPDATE is
**1.123/1.117×**, +1.1/+5.9%. Generated transfer without an index flags
−6.7/+24.6% elapsed and +12.5/+18.7% native-normalized; its
12 maintenance confirmations (`docs/performance/performance-m19-c101-maintenance-repeat1229-scenarios.md`)
show **1.481/1.242×**, +7.7/−4.8%, so that alert does not repeat. The confirmation
has **0/1/8/12/12**, versus **0/1/8/11/12**, but raises a separate same-page
backup elapsed watch: **1.040/1.050×**, +11.1/+16.1%, unchanged allocation.
No backup code changed; this remains an observation requiring confirmation.

The 28 default-runtime controls (`docs/performance/performance-m19-c101-common1226-scenarios.md`)
have **3/6/8/8/15**, versus **3/6/8/9/16**. Point reads are **4.578/4.673×**,
+2.1/+1.8%; NORMAL batch inserts **4.602/4.842×**, +9.1/+5.3%; FULL
**4.021/4.375×**, +2.1/+2.7%. Changed-rowid UPDATE remains a tiering watch:
**1.221/1.050×**, +15.7/−13.9%, with the slow process switching sides;
only six of seven indexed writes pass 1.2× in both processes. Initial FTS4
term (+24.8/+94.1%) and RTREE update (+18.0/+22.6%) alerts are retained.
The seven extension confirmations (`docs/performance/performance-m19-c101-extension-repeat1228-scenarios.md`)
do not show a two-process alert, but retain large individual swings: FTS4
**5.091/2.498×**, +94.1/−0.1%, and RTREE update **7.998/7.506×**,
+0.8/+18.3%. Their counts **0/0/0/0/2** lose one <5× pass against the paired
baseline. Variability is not an improvement, and no subset changes the historical
448 counts **82/180/259/343/442**. C102 additionally fixes join-filter callback
and error ordering discovered after this checkpoint.

C100 (`86b759f010a4e83c958ff94cdc76e47d92b18b7a293066307dad1d38d24b3b3a`)
fixes intermediate skip-scan selection but is **not performance-qualified**.
The 12 skip controls (`docs/performance/performance-m19-c100-skip1215-scenarios.md`) show matching
rowid probes at **2.497/2.433×** (−98.9/−99.0% elapsed) and WITHOUT ROWID
at **2.814/2.804×** (−98.6/−98.7%). The ordinary full-key point control is
**3.550/3.512×**, +2.7/+1.9%, and the existing unary-leading skip is
**2.434/2.487×**, −0.7/+1.9%.

An absent first key on WITHOUT ROWID regresses **+421.6/+421.4%** from
**0.575/0.579×** to **2.989/2.996×**, allocating 7,048 B while probing all
prefixes. C101 must retain the earlier one-seek missing-key behavior by bounding
prefix enumeration, rather than accepting this loss for the matching gain.
The full-table rowid missing-key case improves **98.9%** to **2.660/2.732×**.
Supplement counts are **0/0/0/0/12**, versus **1/1/1/3/9**: the faster matching
queries do not hide the missing-key threshold losses. No 448 counts change.

C99 (`fdda0e55e9514841b687acbbc1882c9980dd91b354b56889e442107df930820f`)
corrects C98's matching-join execution regression. Against C97, the
12 supplemental controls (`docs/performance/performance-m19-c99-constant1202-scenarios.md`)
have **0/0/0/0/6**, versus **0/0/0/0/3**. Literal execution is
**4.507/4.569×**, +4.9/+4.1% elapsed; builtin execution is
**4.907/4.927×**, −80.5/−79.8%, allocating **6,760 B** rather than C98's
989,888 B. Missing-key execution is **4.238/4.162×**, −99.4%; UNION is
**2.767/2.826×**, −99.5/−99.6%. Point and volatile execution remain within
2.1% of C97. Preparation is still a measured cost of the new equality proofs:
literal **7.312/7.303×**, +27.0/+26.8%; builtin **7.762/7.609×**,
+39.0/+33.7%; missing **7.317/7.493×**, +25.0/+25.2%. Reducing repeated
access-planning work for the propagated terms remains open.

The 183 affected controls (`docs/performance/performance-m19-c99-affected1203-scenarios.md`)
have **13/55/101/146/181**, versus **11/53/102/145/181**. Primary-key execution
is **1.111/1.083×**, −2.0% in both processes. Short all-values indexed UPDATE
is **1.160/1.116×**, −1.5/+0.7%; the long control **1.071/1.085×**,
+5.9/−0.3%. Initial index-creation (+72.6/+110.3%) and LEFT JOIN
(+18.4/+16.9%) elapsed alerts do not recur in the
43-scenario confirmation (`docs/performance/performance-m19-c99-repeat1205-scenarios.md`):
index creation is **1.000/1.086×**, −5.2/−2.9%; LEFT JOIN
**2.282/2.273×**, −3.6/+0.7%. Confirmation counts are **5/8/13/24/43**,
versus **5/9/14/26/43**; both receipts and their threshold losses remain.

The 28 default-runtime controls (`docs/performance/performance-m19-c99-common1204-scenarios.md`)
have **3/6/8/8/16**, versus **5/7/8/8/15**. Point lookup is
**4.748/4.827×**, −0.3/+3.2%; NORMAL batch inserts **4.512/4.876×**,
−1.4/−1.8%; FULL **3.995/4.077×**, +5.4/+0.4%. The spatial-point alert
(**6.725/6.984×**, +10.4/+67.0%) does not recur in the
10-scenario immediate-predecessor repeat (`docs/performance/performance-m19-c99-common-repeat1206-scenarios.md`):
**5.572/6.492×**, −20.1/−8.5%. That repeat has **3/6/7/7/7**, versus
**3/7/7/7/7**.

**Changed-rowid indexed UPDATE remains a default-runtime watchpoint.** The
common run has **1.045/1.244×**, +0.1/+8.1%; the repeat **1.046/1.219×**,
+0.2/+15.1%. Thus only six of seven indexed writes pass 1.2× in both runs.
The repeat's slower process has managed samples 49.8, 50.2, 51.3, 52.3, 44.1,
42.9, 43.2 ms, versus C97's 43.2 ms median, with identical allocation and no
GC. This late speed transition is consistent with runtime tiering, but does
not erase the measured median or establish a cause. The separately fixed
untiered long control is **1.185/1.179×**, −0.2/−3.6%. No DML code changed.
Historical full-448 counts remain **82/180/259/343/442**.

C98 (`c4f3328c5816c16fc5850eae87092bb5fe4567c6c5c20418264259e442fd8eef`)
extends safe equality propagation for the original `whereL` cases. Its
12 constant/UNION controls (`docs/performance/performance-m19-c98-constant1194-scenarios.md`)
are **not performance-qualified**: matching literal chains regress
**+60.8/+49.8%** elapsed to **7.206/6.564×**, and builtin chains
**+55.6/+55.1%** to **38.382/37.373×**. Literal/missing preparation adds about
23–26% in the stable repeats; builtin preparation adds **35.9/35.0%**.
The new indexed outer loops preserve order and avoid scanning after a missing
key, but combined-row construction and late residual evaluation now run for
every rejected inner row. A constant builtin also prevents borrowed-row reuse:
builtin execution allocates **989,888 B**, versus **810,616 B** before.

Missing-key execution improves **99.4%** to **3.995/4.162×**, and the UNION
unary-constant query improves **99.5%** to **2.840/2.831×**. The benchmark does
not exercise parameter rebinding; separate correctness tests do. Point execution
is **3.205/3.159×**, −0.2/−0.8% elapsed; the volatile control is
**95.624/98.203×**, −1.2/−0.5%, with unchanged allocations. Supplemental counts
are **0/0/0/0/4**, versus **0/0/0/0/3**. These large matching-query regressions
must be corrected while retaining the missing-key and UNION gains. C97 remains
the latest broadly measured checkpoint; no full-448 counts change.

C97 (`8e5f55261ae624fb6c54f61a6b8cd75aad2672d883f7702ffb9038b878d13180`)
corrects flattened-column binding and the rare random-rowid fallback. The
183 affected controls (`docs/performance/performance-m19-c97-affected1182-scenarios.md`) have
**12/51/101/147/181**, versus **14/55/103/149/181**. Primary-key execution is
**1.113/1.143×**, −0.9/+0.3% elapsed; short all-values indexed UPDATE is
**1.082/1.116×**, +0.2/−3.2%, and the longer control **1.106/1.112×**,
+0.4/+0.8%. Index creation flags **+112.4/+24.6%** elapsed, with
**1.015/1.269×** ratios. Its 17-scenario maintenance repeat (`docs/performance/performance-m19-c97-maintenance-repeat1184-scenarios.md`)
has no repeated >10% alert: index creation is **1.053/1.077×**, −0.4/−53.0%.
Both receipts remain; the repeat is not substituted into the affected counts.
The earlier backup watch does not recur: affected **1.755/1.654×**, −1.0/+0.3%,
and repeat **1.677/1.722×**, −13.8/+2.6%.

The 28 default-runtime common controls (`docs/performance/performance-m19-c97-common1187-scenarios.md`)
have **3/7/8/8/16**, versus **3/7/8/8/13**, without repeated >10% alerts.
All seven indexed writes stay below 1.2×. Point reads are **4.809/4.710×**,
+0.6/+1.0% elapsed; NORMAL batch inserts **4.952/5.039×**, +5.5/+2.4%; FULL
**4.023/4.267×**, +2.2/−2.0%. All-values UPDATE is **0.954/0.986×**, +0.0/+6.7%;
the isolated increase remains recorded. None of these subsets refreshes the
last complete 448 counts **82/180/259/343/442**.

C96 (`2972320c6233859e728db59ea530a7db670b0b310ef16259485ff7d7c82262eb`)
streams proved reverse grouped scans. The 12 group controls (`docs/performance/performance-m19-c96-group1159-scenarios.md`)
have cumulative counts **0/1/1/3/12**, versus **0/0/1/2/11**. Reverse covering
SUM is **2.084/2.074×**, −11.3/−11.6% elapsed; reverse median **1.164/1.105×**,
−16.7/−17.1%; mixed directions **1.896/1.944×**, −17.9/−17.5%. Rowid reverse
LIMIT 10 is **4.034/4.119×**, −99.6% in both processes. The forward SUM control
is **2.087/2.109×**, +0.1/+0.6%, with unchanged 360,320 B allocation. Noncovering
reverse scans remain **1.964/1.975×**, +1.1/+1.9%. Preparation is mostly within
4%; isolated LIMIT/median increases stay visible in the linked ledger.

The 183 affected controls (`docs/performance/performance-m19-c96-affected1160-scenarios.md`) have
**13/54/105/145/181**, versus **12/51/104/147/181**. Prepared primary-key execution
is **1.092/1.106×**, +10.1/+0.6%; short indexed all-values UPDATE is
**1.125/1.137×**, +1.5/−5.3%, and its longer control **1.103/1.121×**,
+2.6/−0.6%. A backup alert is retained: **1.825/2.020×**, −2.2/+13.5% elapsed
but +10.2/+16.2% native-normalized. The 12 maintenance repeats (`docs/performance/performance-m19-c96-maintenance-repeat1162-scenarios.md`)
do not reproduce a >10% alert; backup is **1.828/1.811×**, with a smaller
**+6.3/+6.1%** elapsed watch. No backup implementation changed at this checkpoint;
variability is not credited as an engine improvement.

The 28 default-runtime controls (`docs/performance/performance-m19-c96-common1161-scenarios.md`)
against C61 have **2/7/8/8/14**. All seven indexed writes stay below 1.2×, but
all-values UPDATE costs +6.0/+10.4%, prompting an immediate-predecessor repeat (`docs/performance/performance-m19-c96-common-repeat1163-scenarios.md`).
That 13-control C95/C96 repeat has **3/6/8/8/11** and no repeated >10% alert:
all-values UPDATE **0.979/0.928×**, +0.7/−3.1%; point reads **4.800/4.776×**,
−0.9/−1.1%; NORMAL batch inserts **5.273/4.969×**, +2.7/−0.6%. Changed-rowid
indexed UPDATE has an isolated +14.5/−0.8% increase, **1.230/1.052×**, so only
six of seven indexed writes meet 1.2× in this repeat. FULL inserts vary
+11.5/+0.5%. These observations preserve the initial alerts and threshold losses.
The last complete 448 counts remain **82/180/259/343/442**; subsets do not
refresh or enlarge that population.

C95 (`c9084de400f22e050aee2934fe009cf69220f0f07c20764c7f934b706a509280`)
adds split NULL index traversal and repairs trigger literal error timing. The
12 supplemental NULL-order controls (`docs/performance/performance-m19-c95-null1148-scenarios.md`)
show execution gains of **36–41% scalar**, **34% reverse**, **48% IN-prefix**,
**24% skip-prefix**, and **99.6% LIMIT 1**. New execution slowdown ratios are
respectively **1.722/1.745×**, **1.703/1.845×**, **1.394/1.391×**,
**1.963/1.983×**, and **4.702/4.681×**. LIMIT 1's previous whole-input sorter
cost 1,180/1,244×. Preparation adds roughly 4–11% in these newly proved paths;
that proof cost and the small LIMIT call's remaining ownership cost stay open.
Supplemental cumulative counts move **0/1/1/3/11 → 0/1/2/6/12**; they are
never added to the 448.

The 183 affected controls (`docs/performance/performance-m19-c95-affected1149-scenarios.md`) have
**13/51/103/144/181**, versus matched **13/50/105/147/181**. Prepared primary-key
execution is **1.074/1.085×**, +0.4/−1.4% elapsed. Short all-values indexed UPDATE
is **1.069/1.129×**, +5.4/+2.1%; its long control is **1.124/1.111×**,
+5.5/+1.2%. The held-read string preparation control varies +5.3/+15.4%,
while preencoded and autocommit counterparts remain stable or improve; this
smaller repeated preparation watch is retained. No repeated >10% alert occurs.
The native-normalized threshold losses are visible in the full linked ledger.

The 28 default-runtime common controls (`docs/performance/performance-m19-c95-common1150-scenarios.md`)
have **3/7/8/8/16**, versus **2/6/8/8/14**, and no repeated regression alert.
All seven indexed writes remain below 1.2×. Point reads are **4.817/4.880×**,
+0.7/+0.6% elapsed. Batched NORMAL inserts are **4.902/4.755×**, +12.3/−0.6%;
FULL inserts **4.409/4.141×**, +18.1/−4.9%. The one-process increases are retained,
not averaged away or called improvements. Historical full-448 cumulative counts
remain **82/180/259/343/442**; these subset measurements do not refresh them.

C94 (source freeze 1125) corrects singleton-source ordering and adds virtual
row-value constraints, paired query-IN ownership and invalid NULL declaration
validation. The 183 affected controls (`docs/performance/performance-m19-c94-affected1128-scenarios.md`)
against C93 have cumulative counts **13 / 51 / 103 / 147 / 181**, versus
**13 / 52 / 105 / 147 / 181**, with no repeated regression alert. Prepared
primary-key execution is **1.075 / 1.111×** (−4.6 / +13.0% elapsed, unchanged
allocation); the isolated second-process increase remains visible. Short
all-values indexed UPDATE is **1.066 / 1.142×** (+0.8 / +1.9% elapsed), and the
longer control is **1.094 / 1.132×** (−1.2 / +1.4%). Small-page generated transfer
is **1.338 / 1.349×**, −2.3 / +0.7% elapsed.

The 28 default-runtime common controls (`docs/performance/performance-m19-c94-common1129-scenarios.md`)
against C61 have **3 / 7 / 8 / 9 / 16**, versus **3 / 7 / 8 / 8 / 15**, with no
repeated regression alert. All seven indexed writes remain below 1.2×.
Prepared point reads are **4.746 / 4.871×**, −5.8 / +0.6% elapsed; batched NORMAL
inserts **4.877 / 4.469×**, +1.7 / −7.3%; FULL inserts **4.009 / 4.599×**,
−1.3 / +1.3%. These default-runtime ratios are a separate history.

The 12 ordered-join controls (`docs/performance/performance-m19-c94-order1132-scenarios.md`)
retain C93's execution gains after its incorrect singleton proof is repaired:
unique-prefix execution **1.976 / 1.931×** (+1.0 / +0.5%), rowid-prefix
**1.947 / 1.955×** (+0.8 / +0.8%), and singleton-prefix **2.629 / 2.755×**
(−2.3 / +5.6%). Singleton preparation costs +11.2 / +8.2% and duplicate-prefix
preparation +5.5 / +5.6%; both remain proof-cost optimization targets. The
supplement has no repeated >10% alert. None of these subsets refreshes the
historical full-448 counts **82 / 180 / 259 / 343 / 442**.


C93's 183 affected controls (`docs/performance/performance-m19-c93-affected1088-scenarios.md`)
have **13 / 53 / 104 / 148 / 181** cumulative counts, versus
**11 / 51 / 105 / 145 / 181**. Prepared primary-key execution is
**1.093 / 1.105×**, −0.1 / +1.6% elapsed. Short all-values indexed UPDATE
has a smaller **+6.2 / +6.8%** timing watch; its longer control is
0.0 / −1.5%. Generated small-page transfer flags **1.434 / 1.443×**,
+4.2 / +5.6% elapsed but +14.3 / +18.4% native-normalized. The
12-row transfer repeat (`docs/performance/performance-m19-c93-transfer-repeat1095-scenarios.md`)
does not repeat the alert: **1.362 / 1.497×**, −4.9 / +10.1% elapsed.
Both histories remain recorded.

The 28 default-runtime common controls (`docs/performance/performance-m19-c93-common1091-scenarios.md`)
against C61 have **2 / 7 / 8 / 9 / 16** cumulative counts and no repeated
>10% alert. All seven indexed writes stay below 1.2×; prepared point-read
elapsed time is +1.0 / +1.0%. RTREE range is **5.378 / 5.282×**,
−11.3 / −13.5% elapsed. C92's earlier range alert remains recorded, alongside
its immediate-predecessor repeat (`docs/performance/performance-m19-c92-common-repeat1069-scenarios.md`)
and identical-binary default-runtime control (`docs/performance/performance-m19-c92-rtree-aa1071-scenarios.md`).
The identical binaries themselves flag changing RTREE UPDATE (+7.1 / +26.1%
elapsed), while range varies −1.8 / +6.7%; no engine work reduction is inferred
from that variability.

The LEFT-view supplement (`docs/performance/performance-m19-c93-small-join1092-scenarios.md`)
shows **24.843 / 25.927× → 9.499 / 9.561×** execution, **−62.8 / −63.1%**
elapsed, with **16,712 B** instead of **133,136 B**. Preparation costs
**+15.2 / +23.6%**, to **5.960 / 5.684×**, and adds 1,520 B for the
rewritten base-table plan. That cost stays visible: complete prepare plus one
execution still improves by about half, rather than moving execution work
outside measurement.

The ordered-join supplement (`docs/performance/performance-m19-c93-ordered-join1094-scenarios.md`)
shows unique-prefix execution **2.420 / 2.424× → 1.954 / 1.945×**,
**−22.5 / −17.6%** elapsed; rowid-prefix execution is
**1.978 / 1.968×**, **−23.0 / −22.4%**. Singleton-prefix execution is
**2.678 / 2.620×**, **−21.6 / −19.5%**. Unique/rowid planning costs
**12–17%** more; these additional ordering proofs remain an optimization
target, not an unqualified preparation gain. Duplicate/nullable sort fallbacks
and point controls remain measured. Each supplement has twelve measurements
and does not enlarge or refresh the original 448-scenario population.

C92's 183 affected controls (`docs/performance/performance-m19-c92-affected1065-scenarios.md`)
have **13 / 52 / 103 / 145 / 181** cumulative counts, versus
**14 / 54 / 106 / 148 / 181**. The first pair flags NORMAL index creation
(+106.9 / +16.0% elapsed) and JSONB extraction preparation (+14.6 / +16.6%).
The 65-row affected-family repeat (`docs/performance/performance-m19-c92-alert-repeat1067-scenarios.md`)
does not repeat either alert above 10%: index creation is **1.059 / 1.043×**,
−5.4 / −55.6% elapsed, and JSONB preparation **1.735 / 1.901×**,
+6.2 / +1.0%. Both histories remain available; the repeat is not substituted
into the 183-row population.

The 28 common controls (`docs/performance/performance-m19-c92-common1066-scenarios.md`), against
the C61 observer baseline with the default runtime, have **3 / 7 / 8 / 9 / 15**
cumulative counts. All seven indexed writes remain below 1.2×. RTREE point
timing flags **7.067 / 6.853×**, +7.0 / +9.7% elapsed and +11.2 / +11.5%
native-normalized; the immediate-predecessor repeat is tracked separately.

The 12 supplemental small-join measurements (`docs/performance/performance-m19-c92-small-join1068-scenarios.md`)
compare C91/C92 using the unchanged native harness and timing loop. Correct
fractional fanout cuts empty singleton join execution **46–48%**, to
**5.811–6.327×**, and matching singleton execution **25–36%**, to
**3.692 / 3.784×**. Point control execution is **1.258 / 1.311×**, with no
allocation. The unflattened LEFT-view control remains **25.546 / 25.824×**;
it is an open work target, not a claimed improvement. Preparation variability
and every native/managed sample remain in the reports. These twelve measurements
do not enlarge the original 448 identities or update their last full counts.

C91's 183 affected controls (`docs/performance/performance-m19-c91-affected1041-scenarios.md`)
compare the window, collation and window UPDATE fixes with C90. The five
cumulative counts are **12 / 50 / 105 / 146 / 181**, versus
**13 / 56 / 106 / 147 / 181**; no repeated >10% elapsed or ratio alert occurs.
Window rank execution is **1.381 / 1.397×** (−0.0 / +0.7% elapsed), window
frames **1.048 / 1.045×** (+0.6 / −1.0%), and JSON windows **1.272 / 1.272×**
(+1.5 / −2.4%), with unchanged allocations. The earlier generated-transfer
alert does not repeat: **1.237 / 1.238×**, +1.0 / −22.8% elapsed. These
observations retain the earlier alert rather than replacing its receipt.

The 28 common controls (`docs/performance/performance-m19-c91-common1042-scenarios.md`), still
against C61 under the default runtime, have **2 / 7 / 8 / 8 / 16** cumulative
counts and no repeated >10% alert. All seven indexed-write controls remain
below 1.2×; prepared primary-key lookup elapsed time is −0.1 / −0.3%.
FULL single-row commits show +13.4 / +4.6% elapsed in this pair, retained as
a timing watch. Neither subset updates the last complete 448-scenario counts.

C90 corrects C87's reproducible binding and full-sort execution losses.
The 24 hint/order controls (`docs/performance/performance-m19-c90-hints1017-scenarios.md`) have
**2 / 4 / 8 / 10 / 23** cumulative counts, versus **2 / 3 / 5 / 8 / 21**.
Full two-prefix sorting is **0.914 / 0.885×**, one-prefix sorting
**0.872 / 0.922×**, with the baseline 225,152 B per execution. Early LIMIT is
**1.072 / 1.119×**, about **95%** less managed time. Same-integer rebinding is
**3.198 / 3.518×**, **−16.1 / −6.2%**, with 13,976 B instead of C87's 28,600 B.
Indexable likelihood execution is **1.350 / 1.365×** instead of **338 / 342×**.
C90 removes C89's extra 32 B from the partial-sort preparation controls.

Preparation remains open: likelihood **+17.2 / +12.9%**, unlikely
**+12.7 / +30.7%**, and partial LIMIT **+15.3 / +15.8%** elapsed versus C86.
The full top-K execution control has a smaller **+8.6 / +8.0%** watch, which
must not be hidden by the newly fast LIMIT fixture. This is not a blanket
performance qualification. The 183 affected scenarios (`docs/performance/performance-m19-c90-affected1018-scenarios.md`)
have **13 / 52 / 104 / 146 / 181** versus **14 / 53 / 102 / 148 / 181**;
unindexed generated transfer flags **+31.9 / +19.8%** elapsed, with ratio
changes **+23.6 / −4.0%**. The varying earlier transfer flags remain recorded.

The 28 common controls (`docs/performance/performance-m19-c90-common1019-scenarios.md`), against
the unchanged C61 observer baseline and default-runtime policy, have
**3 / 7 / 8 / 9 / 16** cumulative counts and no repeated >10% alert. All seven
indexed-write controls stay below 1.2×. These checkpoints remain separate from
the original 448 identities and do not update their last full-run counts.


C87 (`b9b79082cb28d7212d665d5ec69c9341e93624712ab142f12fa607af6532a519`)
adds bound selectivity, likelihood constraints and partial-order planning.
It is **not performance-qualified**: the new supplemental controls expose
avoidable repeated-binding and full block-sort regressions, now being corrected.
The 183 affected controls (`docs/performance/performance-m19-c87-affected988-scenarios.md`)
have **12 / 51 / 104 / 145 / 181** cumulative counts, versus
**12 / 55 / 103 / 144 / 181**. Top-100 preparation gains 96 B and takes
**+11.1 / +5.3%** longer; its execution remains **1.955 / 1.936×**.
The 28 common controls (`docs/performance/performance-m19-c87-common989-scenarios.md`) retain
all seven indexed writes below 1.2×; point-read elapsed time is **−0.7 / −2.9%**.
Their counts are **1 / 7 / 8 / 9 / 16**, under the separate default-runtime policy.

The 24 supplemental hint/order measurements (`docs/performance/performance-m19-c87-hints992-scenarios.md`)
retain complete result consumption and the original M8 timing loop. Indexed
likelihood execution improves **332.7 / 328.5× → 1.359 / 1.335×**; the
unlikely control improves **275.1 / 277.6× → 1.282 / 1.304×**. Partial-order
LIMIT improves **23.09 / 22.71× → 1.164 / 1.130×** and saves 53,056 B.
However, rebinding the same zero regresses **70.1 / 66.4%**, to
**6.473 / 6.165×**, with 28,600 B per execution. Full two-key-prefix sorting
regresses **20.1 / 38.0%**, to **1.241 / 1.262×**, and one-key-prefix sorting
regresses **26.4 / 23.7%**, to **1.151 / 1.133×**. Preparation also increases
for these cases. Gains elsewhere do not qualify those losses. Supplemental
counts **0 / 3 / 8 / 11 / 23** never enlarge the original 448 scenarios.

The original maintenance and FTS flags remain recorded. The independent
maintenance repeat (`docs/performance/performance-m19-c87-maintenance-repeat990-scenarios.md`)
does not repeat the first backup/index-creation flags, but flags the unindexed
generated transfer's native-normalized ratio. Its
identical-binary control (`docs/performance/performance-m19-c87-maintenance-aa993-scenarios.md`)
has no repeated >10% alert. The FTS/sort repeat (`docs/performance/performance-m19-c87-fts-sort-repeat991-scenarios.md`)
does not repeat the initial FTS5 update flag, but records a large FTS4 term
outlier. The identical-binary default-runtime control (`docs/performance/performance-m19-c87-common-aa995-scenarios.md`)
itself flags FTS5 update **+20.8 / +25.9%** elapsed with the same engine hash
on both sides. These receipts establish runtime variability; they do not erase
the flags or justify the reproducible binding/sorting regressions above.


C86 (`891bb00d43b7a363945eaec5368c1adcf122bda82fbba07f9231a08a6c7bacf1`)
corrects affinity for absent stored fields and VACUUM table/index SQL terminators.
The 183 affected controls (`docs/performance/performance-m19-c86-affected966-scenarios.md`)
(966, C85 baseline) have **12 / 55 / 104 / 147 / 181** cumulative counts,
versus **13 / 52 / 103 / 148 / 181**, with no repeated >10% alerts.
VACUUM INTO at 4,096-byte pages is **1.760 / 1.770×**, **+0.7 / −5.6%**
elapsed, with unchanged **383,528 B/operation**. Short indexed same-rowid
UPDATE is **1.000 / 1.032×**, **+0.3 / −0.5%**; the long version is
**1.119 / 1.083×**, **+7.2 / +0.4%**, with unchanged allocations.

The 44 preparation confirmation controls (`docs/performance/performance-m19-c86-prepare-repeat968-scenarios.md`)
(968, same binaries) retain the initial held/string point-prepare warning
(**+11.8 / +5.2%** in 966). That identity does not reproduce the increase:
**1.563 / 1.690×**, **−7.1 / +4.2%**. Autocommit string/UTF-8 point preparation
has smaller repeated increases in this repeat (**+8.4 / +7.7%** and
**+8.2 / +6.4%**), versus **+1.9 / +1.5%** and **−2.0 / −1.3%** in 966.
Those timing watches remain recorded; no preparation code changed in C86.
Confirmation counts are **4 / 18 / 39 / 44 / 44** and are not substituted
into the 183-control totals.

The 28 protected common controls (`docs/performance/performance-m19-c86-common967-scenarios.md`)
(967, C61 baseline) have **3 / 6 / 8 / 9 / 14**, with no repeated >10%
alert. Prepared point reads are **4.759 / 4.868×**, **−2.4 / −1.7%** elapsed
under this separate default-runtime policy. Same-rowid UPDATE is
**0.927 / 0.926×**, **−0.8 / −8.0%**; unaffected-index UPDATE is
**1.074 / 1.002×**, **+0.2 / −6.0%**. Changed-rowid UPDATE crosses 1.2×
in one pair (**1.207 / 1.055×**). Large one-pair FTS/RTREE timing outliers
remain in the raw receipt; the second pairs do not reproduce them.
These subsets do not update the original 448-scenario population.


C85 (`08f35cf54fb48373f71184b4de44ad165aac57d45ffae89092864c6ded920f7b`)
corrects existing-row validation for ALTER ADD generated NOT NULL and CHECK
constraints. Ordinary ADD COLUMN still avoids scanning existing rows. The
147 affected controls (`docs/performance/performance-m19-c85-affected931-scenarios.md`) (931,
C84 baseline) have **9 / 31 / 73 / 111 / 145** cumulative counts, with no
repeated >10% elapsed or ratio alerts. Adding a nullable/default column to
128 rows is **1.020 / 0.982×**, **−0.5 / +0.2%** elapsed; 1,000 rows is
**0.886 / 0.830×**, **+1.3 / −4.1%**. Both retain **30,264 B/operation**.

The 28 protected controls (`docs/performance/performance-m19-c85-common932-scenarios.md`)
(932, C61 baseline) have **3 / 6 / 8 / 9 / 14**. Same-rowid UPDATE is
**0.944 / 0.938×**, **+1.0 / +0.3%** elapsed; unaffected-index UPDATE is
**1.006 / 1.026×**, **−3.2 / −2.5%**, with unchanged allocation. One FTS5
term control flags **+12.3 / +307.5%** elapsed in this receipt. The separate
four-control FTS repeat (`docs/performance/performance-m19-c85-fts-repeat933-scenarios.md`)
(933, same frozen binaries) does not reproduce the flag: FTS5 term is
**3.523 / 3.599×**, **+2.7 / +2.0%**, with unchanged **8,676 B/operation**;
none of the four controls has a repeated >10% alert. The initial outlier
remains recorded, and the repeat is not substituted into the 28-control
counts. These subsets do not update the 448-scenario population.

C84 (`6f95f0a23e35782178cb487a65356883318298036657a87035b4730a5676485a`)
adds typed bound-parameter partial-index proofs and propagates EXPLAIN's
reprepare dependency. The 142 affected controls (`docs/performance/performance-m19-c84-affected917-scenarios.md`)
(917, C83 baseline) have **8 / 27 / 69 / 107 / 140**, versus
**8 / 27 / 67 / 105 / 140**, without repeated >10% elapsed or ratio alerts.
The existing literal partial-index control retains its allocation and improves
slightly: execution **2.002 / 2.044×**, **−0.5 / −1.2%** elapsed.

The 16 bound partial-index measurements (`docs/performance/performance-m19-c84-bound919-scenarios.md`)
(919, C83 baseline) retain the M8 timing/checksum loop and native build flags,
with an explicitly hashed binding shim. The native-created 4,098-row fixture
has 16 partial members, separate text/NULL rows and a declared-index control.
Held bound execution improves **97.9 / 97.8%**, from **68.923 / 67.932×** to
**1.469 / 1.516×**, and allocation falls from **430,440 to 5,896 B**.
The commuted predicate is **1.418 / 1.528×**. Binding inside each execution
improves **96.8 / 96.7%** to **2.141 / 2.166×**, with **10,120 B** per
execution; repeated preparation remains an optimization target. Unbound
prepare-only allocation is unchanged. Point execution remains
**1.046 / 1.043×**. The nonmatching arithmetic and text-conversion scans stay
explicit controls, with their pre-existing **5.32–6.04× / 18.55–20.15×** costs.
No repeated >10% alert appears, although one-pair timing increases remain in
the receipt. Supplemental counts are **0 / 1 / 5 / 6 / 14**, versus
**0 / 1 / 3 / 4 / 11**; these never enlarge the 448-scenario population.

The 28 protected common controls (`docs/performance/performance-m19-c84-common918-scenarios.md`)
(918, C61 baseline) have **3 / 7 / 8 / 9 / 16**, versus
**3 / 7 / 8 / 9 / 17**, with no repeated >10% alert. All seven indexed writes
remain below 1.2×. Same-rowid UPDATE is **0.939 / 0.956×**,
**−1.3 / +1.5%**, and unaffected-index UPDATE **1.003 / 1.021×**,
**+0.3 / −4.5%**. Prepared point reads are **4.732 / 4.783×** under the
separate default-runtime policy, **+0.5 / +2.8%** elapsed. Older unresolved
regressions below are not cleared by this incremental checkpoint.

C83 (`76439db6fb2b37a59176a2f66282684f8b1480c4700aaaf868b97340517ed021`)
fixes absent-schema DROP resolution and adds execution-owned automatic indexes
for repeated correlated physical-table scans. The
147 affected controls (`docs/performance/performance-m19-c83-affected897-scenarios.md`)
(897, C82 baseline) have **10 / 32 / 69 / 110 / 145**, versus
**10 / 31 / 71 / 112 / 145**. Two preparation controls initially flagged
repeated elapsed increases: aliased scalar text and integer formatting.
The independent 104-case preparation confirmation (`docs/performance/performance-m19-c83-preparation903-scenarios.md`)
(903) has **4 / 21 / 57 / 86 / 102**, versus **5 / 21 / 57 / 88 / 102**,
with no repeated >10% alert. Formatting becomes **−4.3 / −2.5%** and the
aliased expression **+12.4 / −3.6%**, with unchanged allocations; the first
pair's alias timing remains a watch, not a discarded receipt.

The 16 correlated physical measurements (`docs/performance/performance-m19-c83-correlated898-scenarios.md`)
(898, C82 baseline) preserve actual native fixture creation, held WAL/NORMAL,
three warmups, seven samples, typed checksums and reversed process order.
Scalar execution improves **85.5 / 85.9%**, from **10.378 / 10.503×** to
**1.507 / 1.503×** SQLite. Correlated SUM improves **74.2 / 74.1%** to
**3.158 / 3.138×**, IN **78.1 / 77.8%** to **2.995 / 2.942×**, and EXISTS
**31.8 / 34.3%** to **2.301 / 2.208×**. Cumulative counts are
**0 / 0 / 2 / 4 / 16**, versus **0 / 0 / 1 / 3 / 13**. Preparing the new
paths costs more: SUM **+15.3 / +12.2%**, IN **+10.5 / +18.0%**. Their
planning allocations and full-row automatic-store ownership remain explicit
optimization targets. Single-probe, NOT INDEXED, declared-equality and point
controls retain their access paths with no repeated >10% alert. The supplement
does not enlarge the 448-scenario population.

The 28 protected common controls (`docs/performance/performance-m19-c83-common899-scenarios.md`)
(899, C61 baseline) have **2 / 7 / 8 / 8 / 15**, versus
**3 / 7 / 8 / 8 / 15**, with no repeated >10% alert. All seven indexed writes
remain below 1.2×; same-rowid UPDATE is **0.949 / 0.930×**,
**−2.2 / +1.3%**, and unaffected-index UPDATE **1.005 / 1.014×**,
**−4.1 / −3.3%**. Prepared point reads are **4.770 / 4.818×** under this
control's separate default-runtime policy, **−0.3 / −2.8%** elapsed.
Older unresolved preparation and noncovering-scan costs below remain open.

C82 (`c69f9e04c34a96c7335298d3d28ffdae0c11faf83d1b4c8ccea32faac3db63c2`)
retains automatic-index alternatives to declared range/skip-scan paths and
optimizes recursive JOIN arms using their one-row current input. The
142 affected controls (`docs/performance/performance-m19-c82-affected878-scenarios.md`)
(878, C81 baseline) have **7 / 28 / 67 / 106 / 140**, versus
**8 / 28 / 68 / 108 / 140**, with no repeated >10% elapsed or ratio alert and
no repeated managed increase above 5%. Threshold losses remain visible.

The 16 supplemental measurements (`docs/performance/performance-m19-c82-automatic879-scenarios.md`)
(879, C81 baseline) show range-join execution falling from **84–86×** to
**6.42–6.61×** SQLite, **92.2–93.3% faster**. The complete automatic build
adds ownership allocation (roughly 25–29 KB to 341 KB per execution), so its
remaining cost is still open. Early LIMIT execution improves **32.6–33.2%**,
but remains **18.57 / 19.16×**. Recursive lookup falls from **164.26 / 164.66×**
to **4.016 / 4.012×**, **97.5–97.6% faster**; allocation falls from 13.80 MB
to 320 KB. Planning that previously unoptimized recursive arm has a measured
preparation cost: **+15.0 / +16.0%**, **3.764 / 3.774×**, and 4,480 additional
bytes. This is an open preparation target, not a regression-free claim.
Declared equality, single-probe and forced-index execution retain their paths
and allocation. The supplemental cumulative counts are **0 / 1 / 1 / 2 / 13**,
versus **0 / 1 / 1 / 2 / 12**; they never enlarge the 448-scenario population.

The 28 protected common controls (`docs/performance/performance-m19-c82-common880-scenarios.md`)
(880, C61 baseline) have **3 / 7 / 8 / 8 / 16**, versus
**3 / 7 / 8 / 8 / 12**, without repeated >10% alerts. All seven indexed-write
controls remain below 1.2×. Same-rowid UPDATE is **0.935 / 0.937×**,
**+0.0 / −1.5%** elapsed; unaffected-index UPDATE **1.006 / 1.005×**,
**−1.5 / −4.4%**, so the older C80 warning does not recur. FTS/RTREE
default-runtime timings still vary substantially between process pairs;
their one-pair warnings remain in the raw report.

C81 (`925e63d9885120e996606d937d0407f199320dc7230509ea31dca5b7db9a2b57`)
moves rare qualified-USING merging out of the ordinary resolver loop, retries
transient WAL-header publication using SQLite's recovery-lock distinction, and
resolves RAISE messages before rejecting their non-trigger context. The
171 affected controls (`docs/performance/performance-m19-c81-affected849-scenarios.md`)
(849, C80 baseline) have **12 / 42 / 89 / 132 / 168**, versus
**11 / 41 / 89 / 132 / 168**, with no repeated >10% elapsed or ratio alert and
no repeated elapsed increase of even 5%. Ordinary join preparation is
**4.365 / 4.518×**, **+0.8 / +2.2%**; LEFT JOIN **3.527 / 3.643×**,
**−3.3 / +8.6%**; FULL JOIN **2.703 / 2.827×**, **−1.0 / +9.5%**.
The previous repeated increases do not reproduce in this incremental pair;
the noisier second preparation pair remains visible. Scan execution is
**0.749 / 0.731×**, **−6.0 / −8.1%**, with zero allocation.

The 28 common controls (`docs/performance/performance-m19-c81-common851-scenarios.md`)
(851, C61 baseline) have **2 / 7 / 8 / 8 / 16**, versus
**3 / 7 / 8 / 8 / 13**, with no repeated >10% alert. Prepared point reads are
**4.864 / 4.805×**, **+0.3 / +0.5%**; all seven indexed-write controls remain
below 1.2×. Unaffected-index UPDATE is **0.982 / 1.070×**,
**−11.8 / +8.4%**, so C80's repeated regression is not confirmed, although
the second-pair warning remains. Interior-page indexed UPDATE has a one-pair
**+13.6%** increase; RTREE and FTS updates retain sizeable default-runtime
pair-to-pair variation. Single NORMAL commit remains **2.038 / 2.039×**.
These are separate subsets, not a new 448-scenario result.

C80 (`89bea45748bce8cf8a9b235f923f11c9f1a7594ef376b48699744d3ac68dbd4a`)
fixes qualified USING-name resolution. The 142 affected controls (`docs/performance/performance-m19-c80-affected825-scenarios.md`)
(825, C79 baseline) have **7 / 27 / 68 / 108 / 140**, versus
**7 / 27 / 65 / 108 / 140**, with no repeated >10% elapsed or ratio alert.
Smaller repeated preparation increases remain: ordinary join **+5.0 / +5.4%**,
LEFT JOIN **+15.2 / +8.8%**, and FULL JOIN **+9.6 / +5.9%**, all with unchanged
allocation and access plans. These require follow-up; passing the larger alert
threshold does not establish absence of a regression. Scan execution is
**0.769 / 0.784×**, **+2.4 / −2.6%**.

The 28 common controls (`docs/performance/performance-m19-c80-common826-scenarios.md`)
(826, C61 baseline) have **3 / 7 / 8 / 9 / 16**, versus
**3 / 6 / 8 / 9 / 16**, with no repeated >10% alert. Prepared point reads are
**4.902 / 4.716×**, **+1.4 / −1.3%** elapsed, and all seven indexed-write
controls remain below 1.2×. Unaffected-index UPDATE has a protected-path
warning: **1.031 / 1.064×**, **+5.5 / +8.2%** elapsed with zero allocation.
This history is retained for independent confirmation. These subset counts do
not update the original 448-scenario ledger. The next candidate moves rare
USING-ambiguity construction out of the ordinary resolver's loop; its tests
and performance must pass before the warning can be considered resolved.

C79 (`b08601d0863b096bdfe8d001af29556a796285b93db0ea7dde8c34beaf9d6c5c`)
includes result-sort cost in bounded join-order selection. Its
98 query/builtin controls (`docs/performance/performance-m19-c79-queries797-scenarios.md`)
(797, C78 baseline) have **4 / 8 / 28 / 60 / 96**, versus
**3 / 8 / 28 / 61 / 96**, with no repeated >10% elapsed or ratio alert.
Join preparation is **4.527 / 4.605×**, **+1.8 / +7.1%** elapsed, with
80 additional bytes per preparation for retained loop-order state. Join
execution is **2.272 / 2.305×**, **−1.8 / +0.9%** elapsed and unchanged
allocation. Scan execution is **0.739 / 0.764×**, **+4.4 / +4.5%**, without
new allocation or a changed access path; retain that smaller timing watch.

The 28 common controls (`docs/performance/performance-m19-c79-common803-scenarios.md`)
(803, C61 baseline) have **3 / 7 / 8 / 8 / 16**, versus
**3 / 7 / 8 / 8 / 15**, also with no repeated >10% alert. Prepared point
reads are **4.809 / 4.712×**, **−1.8 / −0.9%** elapsed; same-rowid indexed
updates **0.902 / 0.941×**, **−2.6 / −2.0%**; unaffected-index updates
**0.985 / 1.000×**, **−4.7 / −0.3%**. All seven indexed-write controls
remain below 1.2×.

The 16 ordering supplements (`docs/performance/performance-m19-c79-order806-scenarios.md`)
(806, C78 baseline) have **0 / 1 / 2 / 8 / 16**, versus
**0 / 1 / 4 / 7 / 16**, with no repeated >10% alert. Singleton-join
preparation is **4.176 / 4.131×**, **−8.1 / −8.6%** elapsed; execution
**1.936 / 1.951×**, **−0.3 / +2.1%**. Point execution remains
**1.049 / 1.059×**, **+2.0 / +2.6%**, with zero allocation. Fixed-nonkey-first
preparation has a smaller **+7.2 / +5.9%** warning with unchanged allocation;
the older C68 noncovering-scan cost remains open. The lost <1.6× passes are
retained in the report rather than offset by the gained <2× pass. These
overlapping controls do not update the original 448-scenario ledger.

C78 (`f71239cc1dbcb089fa43a60f631ea40c0960a55ca9df6a7593c18023af71d76f`)
adds permission-specific read-only fallback at main-file open. Its
29 VFS/pager controls (`docs/performance/performance-m19-c78-storage785-scenarios.md`)
(785, C77 baseline) have **4 / 17 / 23 / 26 / 28**, versus
**4 / 17 / 22 / 26 / 28**, with no repeated >10% time or ratio alert.
The 28 default-runtime common controls (`docs/performance/performance-m19-c78-common787-scenarios.md`)
(787, C61 baseline) have **3 / 7 / 8 / 8 / 16**, versus
**3 / 7 / 8 / 9 / 15**. No operation has a repeated >10% managed-time
increase. FULL batched inserts flag a native-normalized ratio increase at
**3.551 / 4.522×**, despite **−0.2 / +2.7%** managed time; native timing
falls from 0.331/0.243 ms to 0.278/0.223 ms. NORMAL single commits lose
their <2× pass at **2.085 / 2.034×**, with **+3.2 / −9.6%** managed time.
Both warnings remain recorded. Prepared point reads are **4.715 / 4.851×**,
**−1.0 / +1.6%** elapsed; all seven indexed-write controls remain below
1.2×. These subsets do not update the original 448 identities or counts.

C77 (`03af3dc18ebc7054b7bf59479906ae4d80a9edf53810f02f3bc0fafeae46f68a`)
corrects unanalyzed index-prefix cardinalities to SQLite's fixed defaults.
The compound-query supplement (`docs/performance/performance-m19-c77-union759-scenarios.md`)
(759, C76 baseline) shows membership execution **87.4–88.3% faster**:
table input **5.593 / 5.598×**, VALUES **6.017 / 6.034×**, and CTE
**5.914 / 5.773×**, down from roughly 44–48×. Allocation falls from about
1.92 MB to 166–168 KB per execution. Preparation has no repeated >10% alert.
Residual compound row ownership/aggregation remains measurable and open.
The 16 supplemental measurements have **0 / 0 / 2 / 5 / 11** cumulative
passes versus **0 / 1 / 2 / 5 / 11**: the point control loses its <1.2×
pass at **1.252 / 1.209×**, with **+5.4 / +5.1%** managed elapsed and
unchanged zero allocation. This protected-path warning requires independent
confirmation; the large membership gains do not excuse it. The independent
767 repeat (`docs/performance/performance-m19-c77-union-repeat767-scenarios.md`) does not reproduce
the loss: point execution is **1.155 / 1.086×**, **−1.0 / −1.7%** elapsed,
and the 16-case counts return to **0 / 1 / 2 / 5 / 11**. The original warning
remains recorded rather than being replaced by the favorable repeat.

The 110 affected controls (`docs/performance/performance-m19-c77-planner762-scenarios.md`)
(762) have **3 / 10 / 36 / 73 / 108**, versus **3 / 10 / 35 / 71 / 108**.
Query/builtin families have no repeated >10% flags. VACUUM INTO 4096 flags
**+29.5 / +30.4%** elapsed, **1.808 / 1.784×**, with unchanged allocation.
The complete maintenance repeat (`docs/performance/performance-m19-c77-maintenance769-scenarios.md`)
(769) does not reproduce a repeated alert: that operation is
**1.679 / 1.775×**, **−1.9 / +4.2%** elapsed. Its 1024-byte counterpart has
a one-pair +11.9% increase and −0.0% in the other pair; both histories remain.

The 28 default-runtime common controls (`docs/performance/performance-m19-c77-common764-scenarios.md`)
(764, C61 baseline) have **2 / 7 / 8 / 9 / 16**, versus
**3 / 7 / 8 / 9 / 16**, with no repeated >10% time or ratio alert. Prepared
point reads are **4.714 / 4.756×**, **−2.0 / −0.4%** elapsed; same-rowid
indexed updates **0.949 / 0.945×**, **+2.1 / −0.1%**; unaffected-index updates
**1.003 / 1.037×**, **−1.7 / −5.0%**. These policies remain separate and do
not update or extend the original 448-scenario population.

C76 (`fd230d54da63892f0d88ff943e26635a3e14e6b2d06a15ff3b3dafb9935cbca8`)
pushes eligible compound restrictions and counts simple UNION ALL inputs by
page cells. Its 16-measurement supplement (`docs/performance/performance-m19-c76-union741-scenarios.md`)
(741, C75 baseline) has **0 / 1 / 2 / 5 / 11**, versus
**0 / 1 / 1 / 4 / 8**. Literal-arm key execution improves **99.7%** to
**3.479 / 3.419×**; range execution improves **83.3 / 83.0%** to
**1.696 / 1.697×**; counting improves **99.9%** to **1.402 / 1.484×**, with
allocation falling from 1,317,616 to 904 bytes per execution. Key/range
preparation has real +11–21% alerts from the newly planned seeks. Membership
execution still takes **42–50×** native and allocates more: default estimates
choose table scans despite the newly available IN keys. The next correction
targets `build.c/sqlite3DefaultRowEst`; this gap is not hidden by counting wins.

The 98 query/builtin controls (`docs/performance/performance-m19-c76-queries742-scenarios.md`)
(742) have **4 / 9 / 27 / 62 / 96**, versus **3 / 9 / 27 / 64 / 96**,
with no repeated >10% flag. The 28 common controls (`docs/performance/performance-m19-c76-common744-scenarios.md`)
(744, C61 baseline) have **3 / 7 / 8 / 9 / 16**, versus
**3 / 7 / 8 / 8 / 16**. RTREE changing updates flag +15.9 / +24.1% elapsed,
**7.442 / 7.010×** under default tiering; point/indexed SQL controls have no
repeated alert. The immediate C75→C76 untiered isolation (`docs/performance/performance-m19-c76-rtree-isolation748-scenarios.md`)
(748) shows range +0.2 / +1.0%, point +0.8 / +0.1%, and update −0.9 / +0.6%
elapsed. All three remain below 2×; update is **1.660 / 1.600×**. Keep the
tiering-sensitive history warning separate from this steady-state evidence.

C75 (`b9ebebdced2e0510178fe2a45c51c2374eccbaefd1c27064716533b77ab8b6f5`)
orders residual restrictions using SQLite's covered/ordinary/correlated passes.
Its 142 affected measurements (`docs/performance/performance-performance-m19-c75-predicates722-scenarios.md`)
(722, C74 baseline) have **8 / 26 / 65 / 107 / 140**, versus
**7 / 26 / 66 / 107 / 140**. Query/builtin controls have no repeated >10%
flag. Scan execution is **0.729 / 0.730×** (−5.9 / −9.6% elapsed), aggregate
**1.477 / 1.582×** (+0.8 / +1.1%), and join **2.281 / 2.291×**
(+1.7 / −2.6%). String full-tail SQL preparation flags +10.0 / +10.9% elapsed,
with unchanged allocation and +8.6 / −0.8% ratio change. The independent
44-case preparation repeat (`docs/performance/performance-m19-c75-prepare-repeat725-scenarios.md`)
(725) has no repeated >10% flags: that case is **1.488 / 1.371×**,
+12.3 / +2.4% elapsed. Preserve the first warning; it did not reproduce in
both pairs and is not evidence of an allocation regression.

The 28 common controls (`docs/performance/performance-performance-m19-c75-common723-scenarios.md`)
(723, C61 baseline) have **2 / 7 / 8 / 8 / 16**, versus
**2 / 7 / 8 / 8 / 15**, with no repeated >10% time or ratio flag. Prepared
point reads change +1.8 / −0.2% elapsed; same-rowid indexed updates are
**0.925 / 0.916×**, −4.2 / −2.8%; unaffected-index updates **1.052 / 1.000×**,
+4.5 / −0.1%. The earlier ordering and INSERT supplement regressions remain
open. These subsets do not replace or extend the 448-scenario population.

C74 (`597e14f100f3a138065e1da13d22acce8a3c61c2cfca3ea4e6f7afc0d9714b78`)
reuses proven GROUP BY output order, following `select.c/orderByGrp`. Its
98 query/builtin measurements (`docs/performance/performance-m19-c74-group-order-scenarios.md`)
(706, C73 baseline) have **3 / 8 / 28 / 63 / 96**, versus
**4 / 8 / 25 / 61 / 96**, with no repeated >10% elapsed or ratio flag.
Grouped aggregation executes at **1.556 / 1.568×**, −0.8 / −2.9% elapsed;
preparation changes +3.9 / −0.3%. The 28 common controls (`docs/performance/performance-m19-c74-common-scenarios.md`)
(707, C61 baseline) have **3 / 7 / 8 / 9 / 16**, versus
**3 / 7 / 8 / 8 / 16**, also without repeated >10% flags. Same-rowid indexed
updates remain **0.978 / 0.954×**, +6.1 / +2.7% elapsed. No full-448 run or
numerical milestone completion is claimed.

The untiered RTREE isolation (`docs/performance/performance-m19-c73-rtree-isolation-scenarios.md`)
(710, C72→C73) finds no steady-state update-dependency regression: point reads
are **1.907 / 1.835×**, +0.4 / −0.5% elapsed; changing updates are
**1.670 / 1.652×**, +0.2 / +2.8%; ranges **1.747 / 1.771×**, −0.3 / +2.6%.
All allocations are unchanged. C74's default-tiering common repeat also has no
RTREE alert. Retain the earlier tiering-sensitive warning as historical evidence;
do not combine these untiered ratios with the default-tiering counts.

C73 (`eb560cfeea52a5889115f34b0bb15d4e3e745fb8b538b471c7fb101875207518`)
avoids evaluating untouched expression/partial/unique indexes during UPDATE,
following SQLite's syntactic dependency checks. Its 73 update controls (`docs/performance/performance-m19-c73-updates-scenarios.md`)
(692, C72 baseline) have **5 / 33 / 64 / 73 / 73**, versus
**5 / 29 / 63 / 73 / 73**, with no repeated >10% managed-time increase.
Generated transfer without indexes and overflow transfer retain ratio-only
alerts; their elapsed changes are −13.6 / +2.7% and +9.9 / +3.1% respectively.
The earlier stored-transfer elapsed alert does not repeat in this run.
The 28 common controls (`docs/performance/performance-m19-c73-common-scenarios.md`) (694, C61
baseline) have **2 / 7 / 8 / 8 / 16**, versus **3 / 6 / 8 / 8 / 16**.
RTREE point reads flag +11.3 / +66.3% elapsed. An isolated
three-scenario confirmation (`docs/performance/performance-m19-c73-rtree-repeat-scenarios.md`)
(696/697) measures point reads at **6.817 / 5.958×**, +9.6 / +17.6% elapsed,
and changing updates at **7.999 / 6.936×**, +12.7 / +10.0% elapsed with a
repeated >10% ratio alert. Absolute point times remain 27–31 ms; the baseline
varies substantially under tiering. This remains an open performance warning,
pending isolation against the immediately preceding engine and runtime policy.
No full-448 result is inferred from these subsets.

C72 adds a schema dependency rejection before full expression-cover proof.
Its 199 affected scenarios (`docs/performance/performance-m19-c72-affected-scenarios.md`) (684,
C69 baseline) have **12 / 49 / 103 / 148 / 196**, versus **13 / 51 / 100 / 149 / 196**.
The repeated join and JSON preparation alerts are gone: join elapsed changes
+0.1 / +0.8%, JSON each +2.1 / +6.2%, JSON tree +1.4 / +1.0%, and filtered JSON
+6.5 / +2.9%. Stored generated-column transfer flags +13.6 / +21.0% elapsed
(**1.360 / 1.152×** native), with +4.3 / +9.5% ratio change; retain this alert for
a dedicated maintenance repeat. Its 28 common controls (`docs/performance/performance-m19-c72-common-scenarios.md`)
(687, C61 baseline) have **5 / 7 / 8 / 8 / 16**, versus **3 / 6 / 8 / 9 / 16**,
with no repeated >10% time or ratio flag. The 16 expression measurements (`docs/performance/performance-m19-c72-stored-expression-scenarios.md`)
(686) retain **0 / 1 / 7 / 10 / 16**, versus **0 / 1 / 4 / 5 / 15**; the actual
expression-covering preparations still cost more than C69's non-covering path.
These targeted preparation costs remain open rather than being hidden by the
broad-family improvement. The older non-covering-order and INSERT watches also
remain open.

C70 (`d94525db800c5d94c413f10b3dfe20d53ce491e922fe3d2a7456a45e378a25b6`)
adds stored expression-index execution. Its 16-measurement supplement (`docs/performance/performance-m19-c70-stored-expression-scenarios.md`)
(670, C69→C70) exposes both the benefit and a regression: ordinary stored
projection/arithmetic/bounded execution improves 38–46%, SUM about 81%, but
formatting loses the compiled projection path and becomes 20–25% slower.
Preparation also has repeated 15–32% increases. These receipts are retained.

C71 (`b7e99911ee0bbe3f01c00642f69522d80c066df3ba15fd581e686986608a2dee`)
restores compiled enclosing expressions without changing their public AST or
metadata. The same supplement (`docs/performance/performance-m19-c71-stored-expression-scenarios.md`)
(677, C69→C71) now has **0 / 1 / 7 / 10 / 16**, versus **0 / 1 / 4 / 5 / 15**.
Projection executes at **1.500 / 1.407×** (−45.8 / −44.9% managed time),
arithmetic **1.575 / 1.510×** (−40.3 / −39.0%), formatting **1.749 / 1.817×**
(−30.8 / −31.6%), SUM **1.553 / 1.548×** (−80.9 / −82.4%), and bounded reads
**1.473 / 1.447×** (−41.4 / −44.0%). OR execution changes +0.5 / +1.3%; point
execution remains **1.058 / 1.072×**. **Preparation remains open:** projection,
arithmetic, formatting, SUM and OR have repeated >10% flags. Supplemental
identities are not added to the 448 scenarios.

C70's 199 affected scenarios (`docs/performance/performance-m19-c70-affected-scenarios.md`) (671,
C69 baseline) have **13 / 49 / 101 / 146 / 195**, versus **14 / 49 / 102 / 144 / 197**.
JSON each/tree/filtered-key preparation has repeated 10–20% elapsed increases;
join preparation has a repeated ratio alert. Its 28 common controls (`docs/performance/performance-m19-c70-common-scenarios.md`)
(672, C61 baseline) have **3 / 7 / 8 / 9 / 15**, versus **3 / 7 / 8 / 9 / 14**;
join preparation is the repeated alert (+11.4 / +12.6% elapsed). The next
candidate narrows impossible covering candidates using schema syntax dependencies
before doing a full expression proof. These preparation alerts and the older
C68 ordering/INSERT/maintenance watches are not waived by the execution wins.

The isolated C68 replacement runs (642/643) compare with the same frozen C61
baseline. The 199 affected scenarios (`docs/performance/performance-m19-c68-affected-isolated-scenarios.md`)
have **13 / 49 / 102 / 150 / 197**, versus **13 / 49 / 101 / 147 / 196**;
the 28 common controls (`docs/performance/performance-m19-c68-common-isolated-scenarios.md`) have
**2 / 7 / 8 / 9 / 16**, versus **4 / 7 / 8 / 9 / 15**. Neither flags a repeated
>10% time/ratio regression. Same-rowid indexed writes are **0.9418 / 0.9276×**,
with **+0.71 / +0.98%** managed elapsed change. Unaffected-index writes retain
a smaller watchpoint at **1.0267 / 1.0478×**, **+3.47 / +5.19%** elapsed.
The overlapping 640/641 receipts are invalidated and rejected by the reporter;
their raw data and original manifests remain preserved.

The separate 16-measurement ordering supplement (`docs/performance/performance-m19-c68-order-proof-scenarios.md`)
(644, C67→C68) reveals a real planning tradeoff that the broad controls missed.
Fixed rowid-suffix execution improves **54.4 / 59.6%**, to **2.0184 / 1.9633×**;
singleton-join ordering improves **36.7 / 50.7%**, to **2.0057 / 1.9300×**.
However, three selective residual-filter queries change from table-scan-plus-
sort to non-covering ordered scans. Their managed execution slows **81–116%**,
to **1.53–1.56×** native, because every index entry now requires a table lookup.
Several preparation alerts are also retained. These are **open regressions**,
not waived by matching SQLite's plan or improving other cases. The original
fixture, result counts, checksum and AB/BA timings are unchanged; this supplement
adds no identities to the 448-scenario population.

C69 (`7c400f4df6894cbadfda77f8cba104971b6a3c1e12dc6f0ebd7ff7cf7d571572`)
changes only pure-date error context. Its 132-scenario comparison (`docs/performance/performance-m19-c69-date-context-scenarios.md`)
against C68 (652) has **9 / 31 / 68 / 100 / 130**, versus **8 / 28 / 68 / 99 / 130**,
with no repeated >10% flags. Date parsing execution is **1.5355 / 1.5505×**
(−0.73 / −0.08% elapsed), formatting **1.1143 / 1.0854×** (+0.69 / +0.11%),
and difference **1.2335 / 1.2421×** (−0.10 / −0.28%). This does not resolve
the C68 ordering or older INSERT/maintenance watchpoints. No M19 full-448 run
has been performed; the last complete historical M18 counts remain
**82 / 180 / 259 / 343 / 442**.

The earlier C67 join/name checkpoint compares against the frozen C61 observer
requalification, retaining earlier callback/INSERT watchpoints. The
199 affected scenarios (`docs/performance/performance-m19-c67-affected-incremental-scenarios.md`)
have cumulative counts **12 / 51 / 102 / 146 / 197**, versus the freshly measured
baseline's **11 / 48 / 100 / 150 / 197**. The separate
28 common controls (`docs/performance/performance-m19-c67-common-incremental-scenarios.md`) have
**2 / 7 / 8 / 8 / 15**, versus **3 / 7 / 8 / 9 / 13**. Neither subset replaces
the 448-scenario sweep. Common controls have no repeated >10% time/ratio alert.

| C67 common operation | Slowdown pair | Managed time change pair |
|---|---:|---:|
| Prepared point lookup | 4.6635× / 4.8934× | +1.61% / +1.02% |
| Prepare/finalize | 7.1426× / 7.1153× | +0.51% / +2.77% |
| Batched insert NORMAL | 4.9654× / 4.7923× | +8.59% / −22.53% |
| Batched insert FULL | 4.1584× / 4.1948× | +23.87% / −19.44% |
| Single commit NORMAL | 1.9441× / 2.0042× | +7.50% / −12.15% |
| Single commit FULL | 1.4298× / 1.4031× | −0.05% / −0.30% |
| Same-rowid indexed update | 0.8756× / 0.9278× | +3.79% / +0.39% |
| Changed-rowid indexed update | 1.0801× / 1.0788× | +0.36% / +0.52% |
| All-values indexed update | 0.9461× / 0.9555× | +1.49% / −1.49% |
| Update with unaffected index | 1.0445× / 1.0501× | −0.42% / +0.77% |

C67's affected run flags backup 1024→4096 (+32.01% / +16.62% managed time)
and stored generated transfer (ratio +22.27% / +19.56%). The isolated
12-scenario maintenance repeat (`docs/performance/performance-m19-c67-maintenance-confirmation-scenarios.md`)
does not reproduce those flags: backup is **1.8414× / 1.7076×**, managed
**+7.49% / +3.81%**; stored transfer is **1.1418× / 1.1468×**, managed
**+6.02% / +4.83%**. That repeat instead flags no-index generated transfer:
**1.3588× / 1.4152×**, managed **+5.30% / +7.62%**, while native time falls
**28.34% / 28.31%**. Its allocation changes only 16 B per operation. This is an
open ratio alert, not evidence of a 50% managed regression. VACUUM INTO's earlier
repeated time alert does not recur in both C67 pairs, but its confirmation still
contains a +39.20% second-pair time change. Retain both maintenance watchpoints
and the earlier indexed INSERT supplement; no general regression-free claim
follows from these mixed measurements.

Counts are cumulative and require both unrounded pairs to be strictly below
the threshold. Each row has its own freshly measured native baseline.

| Checkpoint | Scenarios | Engine | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---:|---|---:|---:|---:|---:|---:|
| c2-affected (`benchmarks/results/m19-c2-affected-summary.json`) | 180 | start | 13 | 49 | 93 | 136 | 180 |
| c2-affected (`benchmarks/results/m19-c2-affected-summary.json`) | 180 | candidate | 13 | 42 | 91 | 133 | 179 |
| c2-common (`benchmarks/results/m19-c2-common-summary.json`) | 28 | start | 6 | 7 | 8 | 8 | 16 |
| c2-common (`benchmarks/results/m19-c2-common-summary.json`) | 28 | candidate | 6 | 7 | 8 | 8 | 17 |
| c4-affected (`benchmarks/results/m19-c4-affected-summary.json`) | 199 | start | 13 | 58 | 102 | 150 | 199 |
| c4-affected (`benchmarks/results/m19-c4-affected-summary.json`) | 199 | candidate | 13 | 61 | 106 | 150 | 198 |
| c4-common (`benchmarks/results/m19-c4-common-summary.json`) | 28 | start | 5 | 7 | 8 | 8 | 15 |
| c4-common (`benchmarks/results/m19-c4-common-summary.json`) | 28 | candidate | 5 | 7 | 8 | 9 | 17 |
| c5-affected (`benchmarks/results/m19-c5-affected-summary.json`) | 199 | start | 15 | 57 | 104 | 151 | 199 |
| c5-affected (`benchmarks/results/m19-c5-affected-summary.json`) | 199 | candidate | 15 | 57 | 108 | 153 | 197 |
| c5-common (`benchmarks/results/m19-c5-common-summary.json`) | 28 | start | 6 | 7 | 8 | 8 | 16 |
| c5-common (`benchmarks/results/m19-c5-common-summary.json`) | 28 | candidate | 6 | 7 | 8 | 8 | 16 |

C2 precedes the later schema/compound/window work. C4 includes the compound
merge, aggregate-key reuse and generic index-update changes. C5 includes the
RETURNING/FK fixes, multi-window ordering, schema locking, derived collation
names and CREATE TABLE AS formatting through implementation round 39.

## C5 affected families

No scenario exceeded the 10% regression threshold in both pairs for either
managed elapsed time or slowdown ratio. Individual noisy measurements and
threshold crossings remain in the evidence; this is not a claim that every
operation improved.

| Scenario | Slowdown pair | Managed time change pair | Allocation delta per operation |
|---|---:|---:|---:|
| m7-dml: indexed_update_same_rowid / NORMAL | 0.989× / 0.975× | -14.18% / -0.45% | -0.0 B |
| m7-dml: indexed_update_changed_rowid / NORMAL | 1.133× / 1.181× | -13.76% / +2.21% | -0.0 B |
| m7-dml: indexed_update_all_values_changed / NORMAL | 1.059× / 1.044× | +3.13% / -0.77% | -0.0 B |
| m7-dml: update_with_unaffected_index / NORMAL | 1.210× / 1.192× | +0.30% / -1.52% | -0.0 B |
| m7-dml-long: indexed_update_same_rowid / NORMAL | 1.054× / 1.115× | -4.69% / +6.14% | -0.0 B |
| m7-dml-long: indexed_update_changed_rowid / NORMAL | 1.160× / 1.174× | -1.13% / +4.02% | -0.0 B |
| m7-dml-long: indexed_update_all_values_changed / NORMAL | 1.077× / 1.109× | -2.73% / +5.82% | -0.0 B |
| m7-dml-long: update_with_unaffected_index / NORMAL | 1.194× / 1.287× | +0.91% / +11.35% | -0.0 B |
| queries: expression_index / execute | 1.741× / 1.764× | -15.70% / -2.55% | +0.0 B |
| queries: partial_index / execute | 2.086× / 2.116× | -10.03% / +1.00% | +0.0 B |
| queries: window_rank / execute | 1.476× / 1.480× | -7.06% / -2.61% | +64.0 B |
| queries: window_frame / execute | 1.134× / 1.156× | -0.65% / +0.00% | +72.0 B |
| parity-functions: median_sliding_32 / execute | 0.666× / 0.675× | -3.87% / +4.86% | +40.0 B |
| parity-functions: percentiles_sliding_128 / execute | 0.742× / 0.747× | +0.57% / +2.00% | +40.0 B |
| parity-maintenance: generated_transfer_nonempty | 1.103× / 1.424× | +29.83% / -5.82% | +40.0 B |

## C5 protected common controls

| Scenario | Slowdown pair | Managed time change pair |
|---|---:|---:|
| prepare_finalize / NORMAL | 6.626× / 6.824× | +1.92% / -11.25% |
| prepared_primary_key_lookup / NORMAL | 4.703× / 4.694× | +1.82% / +0.92% |
| batched_insert / NORMAL | 4.675× / 4.450× | +5.29% / -1.71% |
| batched_insert / FULL | 3.716× / 4.134× | +4.81% / +4.39% |
| single_insert_commits / NORMAL | 2.012× / 2.006× | -0.64% / -8.40% |
| single_insert_commits / FULL | 1.272× / 1.345× | -0.34% / +0.61% |
| indexed_update_same_rowid / NORMAL | 0.918× / 0.931× | +3.02% / +2.40% |
| indexed_update_changed_rowid / NORMAL | 1.139× / 1.050× | +9.90% / +0.65% |
| indexed_update_interior_pages / NORMAL | 0.964× / 0.951× | +2.12% / -1.46% |
| indexed_update_moving_rowids / NORMAL | 0.989× / 0.993× | -0.77% / -0.98% |
| indexed_update_all_values_changed / NORMAL | 0.925× / 0.938× | +4.08% / +1.69% |
| indexed_update_interior_all_values_changed / NORMAL | 0.970× / 0.983× | +1.05% / -0.98% |
| update_with_unaffected_index / NORMAL | 0.967× / 0.931× | +1.32% / -0.37% |
| scan / prepare | 9.630× / 9.479× | -1.11% / +0.80% |
| scan / execute | 3.916× / 3.923× | +1.70% / +0.99% |
| aggregate / prepare | 12.203× / 12.132× | +0.83% / -10.52% |
| aggregate / execute | 8.158× / 8.764× | -0.08% / -11.33% |
| sort_top100 / prepare | 9.316× / 9.735× | -0.20% / +0.33% |
| sort_top100 / execute | 5.166× / 5.258× | -0.44% / +1.20% |
| join / prepare | 18.230× / 18.139× | +1.42% / +2.13% |
| join / execute | 12.713× / 12.761× | +1.88% / +0.74% |
| fts4 / term / memory / one batch transaction | 2.506× / 5.789× | -8.29% / +126.35% |
| fts4 / update-changing / memory / one batch transaction | 4.613× / 4.709× | +8.73% / +6.03% |
| fts5 / term / memory / one batch transaction | 3.363× / 3.558× | +0.09% / -0.06% |
| fts5 / update-changing / memory / one batch transaction | 4.094× / 4.732× | -20.24% / +40.42% |
| rtree / range / memory / one batch transaction | 5.362× / 5.403× | -15.16% / -5.88% |
| rtree / point / memory / one batch transaction | 6.742× / 7.234× | +8.88% / +21.01% |
| rtree / update-changing / memory / one batch transaction | 6.146× / 6.458× | -9.81% / +5.40% |

RTREE point lookup flagged a ratio regression in the common run: managed time
increased 8.88% / 21.01%, and the ratio increased 10.57% / 18.58%. The separate
isolated confirmation (`benchmarks/results/m19-c5-rtree-confirm-summary.json`)
gave point ratios **6.477× / 5.865×**, with managed changes **+10.29% / −6.35%**.
The repeat did not reproduce a two-pair regression. RTREE remains a noisy
watch item, not a demonstrated speedup. Earlier C4 RTREE update timing was also
mixed; subsequent confirmation must retain both point and update controls.

C5 adds 8 bytes to common statement preparation and 40–48 bytes to some complex
query preparations through additional immutable schema-name metadata. Ordinary
prepared point reads retain effectively allocation-free row execution.
New multi-window ordering storage is allocated only for distinct multi-window
orders. The single-window and streaming cases remain protected.

## Reproduction

```sh
python3 tools/run-m15-foundations.py \
  --baseline artifacts/performance/m19-start --current artifacts/performance/m19-c5 \
  --prefix NEW-affected --only m5-prepare m7-dml m7-dml-long queries builtins \
  parity-functions parity-maintenance --repeats 2
python3 tools/run-m18-common-control.py \
  --baseline artifacts/performance/m19-start --current artifacts/performance/m19-c5 \
  --prefix NEW-common
python3 tools/report-m15-foundations.py --prefix NEW-affected --no-doc --allow-plan-changes
python3 tools/report-m15-foundations.py --prefix NEW-common --no-doc --allow-plan-changes
```

Use fresh prefixes; never overwrite raw receipts. Production changes after C5
require a new frozen candidate and affected/control verification. The final
M19.14 run still owns the full 448 identities and three-platform confirmation.

## C6 planner regression and C7 correction

C6 includes the additional live-cursor, trigger-chain, UTF-16 CAST and schema
fixes through round 50. Its 199-scenario run (`benchmarks/results/m19-c6-affected-summary.json`)
found a genuine regression: a sorting discount let an unbounded covering-index
scan replace a selective rowid range in a compound arm. `intersect / execute`
rose to 17.491× / 17.559× (the original baseline was about 0.5×). Preparation
against 24 indexes also increased 19.81–41.79% in managed elapsed time.

C7 keeps a bounded search when the alternative scan's cardinality is only a
heuristic, prunes candidates that cannot win even with the ordering discount,
and shares the order metadata across candidates. A new execution-counter test
protects bounded compound scans, while the non-covering ordered-index controls
still require zero sorts and paired typed rows.

The 82-scenario C7 check (`benchmarks/results/m19-c7-planner-summary.json`)
restores `intersect / execute` to **0.574× / 0.522×**. Managed time is still
14.44% / 18.46% above the pre-M19 baseline (0.1181 / 0.1200 ms per eight
executions), with the retained SQLite 3.54 merge semantics and extra allocation
remaining an optimization target. The large 24-index regression no longer
repeats. `distinct_collation / prepare` remains a measured 12.54% / 12.26% raw
time regression and needs further investigation; it is not dismissed as noise.

| Checkpoint | Scenarios | Engine | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---:|---|---:|---:|---:|---:|---:|
| C6 affected | 199 | start | 12 | 58 | 103 | 150 | 198 |
| C6 affected | 199 | candidate | 12 | 52 | 104 | 149 | 198 |
| C6 common | 28 | start | 5 | 7 | 8 | 8 | 16 |
| C6 common | 28 | candidate | 6 | 7 | 8 | 8 | 16 |
| C7 planner | 82 | start | 6 | 28 | 52 | 67 | 82 |
| C7 planner | 82 | candidate | 7 | 28 | 49 | 67 | 82 |

C6 common controls (`benchmarks/results/m19-c6-common-summary.json`) flag
RTREE range: raw managed time +14.28% / +9.14%, ratio +16.22% / +10.73%.
This remains a watch item for the next candidate. C8 freezes the later schema,
STRICT, projection and constructor fixes; measurements follow full correctness
validation. No C8 result or full 448-scenario result is implied here.

Candidate C8 was rejected by full correctness testing: unused compound-column
projection omitted a COUNT FILTER input. C9 fixes that liveness defect, retains
a focused regression, and avoids allocating ORDER BY metadata until an index
term actually matches. Its frozen engine SHA-256 is
`41208bae3a15c01525f3bc8bb3fc5fb36b46b26c4f9573a84bca7748cd13e21a`.
Performance qualification awaits the full correctness rerun; no C8 timing is
claimed as a valid improvement.

Measurement scheduling note: the first C9 common-control runner started before
the affected runner had completely exited. These `m19-c9-affected` and
`m19-c9-common` receipts are diagnostic only and are excluded from qualification.
Both selections will be rerun sequentially with fresh `m19-c9-clean-*` prefixes.

## C9 isolated checkpoint

`m19-c9-clean-affected` and `m19-c9-clean-common` run sequentially and preserve
all original work, checksums, native identity and two reversed pairs. C9 passes
the full parity suite (92,411 passes, 194 explicit skips). The following are
subset counts; they do not update the 448-scenario milestone denominator.

| Selection | Scenarios | Before <1 / <1.2 / <1.6 / <2 / <5 | C9 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---:|---|---|
| Affected | 199 | 14 / 54 / 104 / 152 / 199 | 12 / 60 / 101 / 152 / 198 |
| Common controls | 28 | 3 / 7 / 8 / 9 / 16 | 6 / 7 / 8 / 8 / 15 |

Distinct-collation preparation now allocates 3,864 B/operation (down from C7's
4,024), with ratios 1.699 / 1.767× and managed changes +8.13 / +11.37%.
INTERSECT execution is 0.525 / 0.541×, with changes +7.99 / +11.65%.
The catastrophic full-scan regression remains corrected; these residual costs
remain tracked. No point/indexed read/write control has a repeated >10% flag in
this checkpoint.

Open flags require confirmation: generated stored transfer is +11.96 / +21.53%
in managed time, although ratios improve; transfer without indexes has ratio
changes +13.35 / +50.43% with mixed managed changes. FTS4 term reads measure
2.622 / 11.105× and FTS5 term reads 3.284 / 13.183×, with large differences
between the two managed runs and stable native timings. These are retained as
regression flags, not waived as noise. Fresh focused default-runtime and
untiered diagnostic runs will distinguish stable engine cost from JIT behavior.

## C9 isolated confirmations and C11–C12 checkpoints

The C9 default-runtime FTS confirmation reproduced neither the earlier large
term-lookup outlier nor a repeated regression flag. Its separate untiered run
also has no repeated flag; those policies remain separate. The transfer rerun
cleared the stored/no-index flags, but small-page transfer moved +14.05% /
+13.29% in managed time. C11 did not repeat that small-page flag. These mixed
results remain watch items, with every original receipt retained.

| Run | Scenarios | Engine | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---:|---|---:|---:|---:|---:|---:|
| m19-c9-fts-default-confirm (`benchmarks/results/m19-c9-fts-default-confirm-summary.json`) | 4 | start | 0 | 0 | 0 | 0 | 4 |
| m19-c9-fts-default-confirm (`benchmarks/results/m19-c9-fts-default-confirm-summary.json`) | 4 | candidate | 0 | 0 | 0 | 0 | 3 |
| m19-c9-fts-untiered-confirm (`benchmarks/results/m19-c9-fts-untiered-confirm-summary.json`) | 4 | start | 1 | 2 | 2 | 3 | 4 |
| m19-c9-fts-untiered-confirm (`benchmarks/results/m19-c9-fts-untiered-confirm-summary.json`) | 4 | candidate | 1 | 2 | 2 | 3 | 4 |
| m19-c9-transfer-confirm (`benchmarks/results/m19-c9-transfer-confirm-summary.json`) | 12 | start | 0 | 2 | 7 | 11 | 12 |
| m19-c9-transfer-confirm (`benchmarks/results/m19-c9-transfer-confirm-summary.json`) | 12 | candidate | 0 | 3 | 8 | 12 | 12 |
| m19-c11-affected (`benchmarks/results/m19-c11-affected-summary.json`) | 199 | start | 12 | 59 | 108 | 154 | 198 |
| m19-c11-affected (`benchmarks/results/m19-c11-affected-summary.json`) | 199 | candidate | 15 | 60 | 103 | 153 | 199 |
| m19-c11-common (`benchmarks/results/m19-c11-common-summary.json`) | 28 | start | 4 | 7 | 8 | 8 | 15 |
| m19-c11-common (`benchmarks/results/m19-c11-common-summary.json`) | 28 | candidate | 4 | 7 | 8 | 8 | 16 |
| m19-c12-affected (`benchmarks/results/m19-c12-affected-summary.json`) | 199 | start | 15 | 61 | 107 | 154 | 199 |
| m19-c12-affected (`benchmarks/results/m19-c12-affected-summary.json`) | 199 | candidate | 13 | 58 | 105 | 150 | 198 |
| m19-c12-common (`benchmarks/results/m19-c12-common-summary.json`) | 28 | start | 3 | 7 | 8 | 8 | 15 |
| m19-c12-common (`benchmarks/results/m19-c12-common-summary.json`) | 28 | candidate | 5 | 7 | 8 | 8 | 16 |

C11 freezes implementation round 67 (engine `0943eeecefec4bcb3dec1d2ffb2869e2b2293b4156d80ef6a12ff334b737505f`).
C12 freezes round 73 (`ec815fc9e4e30440d93a1cd9a5d03b634c27c31070f04eb0966e4231d756934a`).
Both affected/common pairs ran sequentially without test or build overlap.
C12 predates generic mutation planning, index rowid-tail bounds, and the parser
observer fast gate; it does not measure those later edits.

| Checkpoint / flagged scenario | Slowdown pair | Managed time change | Status |
|---|---:|---:|---|
| m19-c11-affected / distinct_collation / prepare | 1.713× / 1.669× | +13.05% / +12.03% | Open investigation |
| m19-c12-affected / distinct_collation / prepare | 1.821× / 1.773× | +15.17% / +11.17% | Open investigation |
| m19-c12-common / fts5 / update-changing / memory / one batch transaction | 5.457× / 5.235× | +8.55% / +32.15% | Open investigation |

C11 common controls have no repeated flags. C12 point/indexed reads and writes
also have no repeated flags, but FTS5 updating flags slowdown in both pairs
(+10.84% / +32.94%); its managed changes are +8.55% / +32.15%. This is not
waived as noise. DISTINCT preparation remains a reproducible regression despite
removing an unnecessary ordering metadata allocation; the later parser change
requires fresh measurement. Original M19-start and all candidate evidence remain
separate. These subset counts do not update the 448-scenario gate.


## C13–C14 checkpoints and preparation diagnostics

Both checkpoints retain the seven affected families (199 scenarios) and the
separate default-runtime common controls (28). Each selection was run serially,
with reversed engine/family order in the second pair.

| Checkpoint | Scenarios | Before <1 / <1.2 / <1.6 / <2 / <5 | Candidate <1 / <1.2 / <1.6 / <2 / <5 |
|---|---:|---|---|
| m19-c13-affected (`benchmarks/results/m19-c13-affected-summary.json`) | 199 | 15 / 59 / 109 / 154 / 199 | 14 / 54 / 105 / 152 / 199 |
| m19-c13-common (`benchmarks/results/m19-c13-common-summary.json`) | 28 | 3 / 7 / 8 / 8 / 15 | 3 / 7 / 8 / 9 / 14 |
| m19-c14-affected (`benchmarks/results/m19-c14-affected-summary.json`) | 199 | 14 / 59 / 106 / 153 / 198 | 13 / 54 / 102 / 153 / 198 |
| m19-c14-common (`benchmarks/results/m19-c14-common-summary.json`) | 28 | 3 / 7 / 8 / 8 / 17 | 3 / 7 / 8 / 9 / 15 |
| m19-c14-fts-confirm (`benchmarks/results/m19-c14-fts-confirm-summary.json`) | 4 | 0 / 0 / 0 / 0 / 3 | 0 / 0 / 0 / 0 / 4 |
| m19-c14-fts-untiered (`benchmarks/results/m19-c14-fts-untiered-summary.json`) | 4 | 1 / 2 / 2 / 3 / 4 | 1 / 2 / 2 / 3 / 4 |

C13 (`7b1302535687775195678fe975bc289d5cee04fc159f3c29a7a34d53e611e32d`)
retains two flags. DISTINCT-collation preparation is 1.732 / 1.699×, with
managed time +11.00 / +11.47%. VACUUM INTO at 4 KiB is 1.811 / 1.817×:
managed time improves 13.80 / 10.69%, but native improves more, producing a
ratio regression. Both observations remain recorded. No common control has
a repeated flag at C13.

Preparation diagnostics attribute the added DISTINCT allocations to two
SelectPlan records (+16 bytes) and three ordinary QueryAccess records (+24
bytes). C14 moves the unmatched-virtual-row delegate to the existing optional
virtual-plan state. DISTINCT preparation drops from 3,864 to 3,840 B/operation
(the pre-M19 value is 3,824). Ratios are 1.742 / 1.736×, with managed time
+12.66 / +9.94%; execution remains 0.965 / 0.959× and +1.65 / −1.48%.
The allocation reduction is demonstrated; the remaining preparation cost is
still an optimization target.

C14 (`e2c25bffe1a20e1bdfaa0ccf67b41c704db96c640db384b738465c7cc00ecb43`)
also flags string preparation against 24 indexes: 1.274 / 1.287×, versus
1.080 / 1.105× before. Managed time is 1.1364 / 1.1184 ms per 250 operations
(+14.04 / +9.28%), while native is 0.8918 / 0.8693 ms (−3.31 / −6.11%).
Allocation is +16 B/operation. This mixed raw-time/ratio flag requires the next
checkpoint; it is not waived because one raw pair is below 10%.

C14's common FTS4 term control jumps to 12.558 / 11.146×, with managed time
+349 / +328%. Its isolated default-runtime repeat instead measures
**2.506 / 2.562×** (−7.70 / −3.24% managed), and the separately untiered repeat
measures **1.803 / 1.801×** (+0.35 / +2.40%). Neither confirmation has a repeated
regression flag. The original outlier is preserved; the measurements establish
runtime sensitivity rather than a proven code-level resolution. FTS remains on
the common watchlist for C15.

## C15: full parity checkpoint and preparation regressions

C15 freezes engine `3b862cdb60d4a062c65e93c83979223b6265199aeede262b001c83fe41a9f794`
through implementation round 91. Full parity round 93 passes 94,719 tests with
207 explicit skips. Its corrected historical expectation metadata changes no
production code. The later ALTER, physical primary-key suffix and compact plan
metadata changes are **not** included in this measurement.

| Subset | Engine | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---|---:|---:|---:|---:|---:|
| Affected 199 (`benchmarks/results/m19-c15-affected-summary.json`) | start | 14 | 55 | 103 | 153 | 199 |
| Affected 199 | C15 | 13 | 53 | 102 | 151 | 198 |
| Common 28 (`benchmarks/results/m19-c15-common-summary.json`) | start | 5 | 7 | 8 | 9 | 17 |
| Common 28 | C15 | 5 | 7 | 8 | 9 | 15 |

These remain separate subsets with different established runtime policies, not
a new 448-scenario result. All measurements ran serially after full parity exited.

| Flagged scenario | C15 slowdown pair | Managed time change pair | Allocation change |
|---|---:|---:|---:|
| Unaliased expression, held read, string prepare | 1.1053× / 1.0668× | +9.78% / +0.50% | +8 B |
| DISTINCT/collation prepare | 1.7570× / 1.7676× | +12.32% / +12.10% | +24 B |
| json_tree prepare | 5.2928× / 5.0255× | +11.27% / +10.97% | +168 B |
| jsonb_each prepare | 3.7528× / 3.9686× | +9.04% / +13.71% | +64 B |
| FTS4 term, default runtime | 2.8272× / 10.8785× | +36.50% / +304.52% | +8 B |

The first flag is ratio-only. DISTINCT and JSON preparation require further
profiling and verification; their regressions are not waived. The earlier C14
isolated FTS confirmations do not erase this new default-runtime flag.
Prepared primary-key lookup changes only +0.48% / +0.23% in managed time, at
4.7360× / 4.6091×. None of the common point/commit/indexed-write controls has a
repeatable >10% time or ratio regression at C15. This statement does not imply
those controls already meet the overall slowdown target.


## C16–C18: preparation work and protected controls

These checkpoints use the unchanged M19-start baseline, seven affected families
(199 scenarios), and separate default-runtime common controls (28). All benchmark
runs execute serially, without builds or tests. Both ratios must be strictly
below each threshold; these subset counts do not update the full 448 gate.

| Checkpoint | Scenarios | Before <1 / <1.2 / <1.6 / <2 / <5 | Candidate <1 / <1.2 / <1.6 / <2 / <5 |
|---|---:|---|---|
| m19-c16-affected (`benchmarks/results/m19-c16-affected-summary.json`) | 199 | 15 / 57 / 106 / 155 / 199 | 13 / 56 / 101 / 151 / 198 |
| m19-c16-common (`benchmarks/results/m19-c16-common-summary.json`) | 28 | 5 / 7 / 8 / 9 / 15 | 6 / 7 / 8 / 8 / 15 |
| m19-c17-affected (`benchmarks/results/m19-c17-affected-summary.json`) | 199 | 13 / 57 / 106 / 154 / 199 | 13 / 58 / 102 / 149 / 197 |
| m19-c17-common (`benchmarks/results/m19-c17-common-summary.json`) | 28 | 5 / 7 / 8 / 8 / 14 | 5 / 7 / 8 / 9 / 15 |
| m19-c18-affected (`benchmarks/results/m19-c18-affected-summary.json`) | 199 | 12 / 58 / 104 / 153 / 199 | 13 / 53 / 101 / 149 / 199 |
| m19-c18-common (`benchmarks/results/m19-c18-common-summary.json`) | 28 | 5 / 7 / 8 / 8 / 17 | 4 / 7 / 7 / 9 / 15 |

C16 freezes build 100 (`392f4ee8b4eb12eec21eb232e45d15d4934af467b41e5be8d115fe928b6bf5db`),
C17 build 101 (`b8e87e2bc664c2e90c1080fd169812b546b3bf3ec0023af43b9f0c029d7effd2`),
and C18 build 104 (`d68cc904fb589fad7eeaed847bb7e12a68bc91e4e86857e8cd34ee1e8d631870`).
Later diagnostic/test-bridge and row-value changes need their own measurements.

The optional syntax metadata change removes common-plan pointer overhead. At C16,
unaliased held-string preparation is **1.0033 / 1.0301×**, with managed time
**+1.73 / +0.68%** and allocation restored to **1,488 B**. JSON tree preparation
is **4.9513 / 5.0259×** (+3.58 / +6.84% managed); JSONB each preparation is
**3.5560 / 3.5787×** (+3.75 / +4.19%). Their residual allocation costs are
176 and 48 B per operation respectively.

Isolated preparation diagnostics in
`artifacts/m19-implementation/distinct-profile103/` compare the verified baseline
source with C17. They attribute the DISTINCT regression to captured planner
state and duplicate forward/reverse order-prefix checks. Wrong-leading-column
index candidates doubled those checks from four to eight per preparation. C17
removes the captured LINQ state; C18 rejects the impossible leading-column match
early and determines index direction in one traversal. Direction, collation,
NULL placement and WITHOUT ROWID suffix tests retain the correctness checks.
Instrumented diagnostic times are not qualifying benchmark results.

| DISTINCT/collation preparation | Slowdown pair | Managed change from start | Bytes/operation |
|---|---|---|---:|
| C16 | 1.7779 / 1.7897× | +14.71 / +11.72% | 3,992 |
| C17 | 1.7191 / 1.9155× | +11.07 / +19.28% | 3,864 |
| C18 | 1.6180 / 1.6910× | +3.45 / +6.17% | 3,768 |

Baseline allocation is 3,824 B. C18 removes the repeated >10% flag; its smaller
remaining elapsed-time cost stays explicit. C18's sole repeated affected-family
flag is `vacuum_into_4096`: managed time improves **15.95 / 17.22%**, while native
time improves more, worsening ratios **19.54 / 65.47%**. Further confirmation is
required; the original ratio flag is retained.

C16 flags default-runtime FTS5 updating at **4.5969 / 5.4422×** (+8.38 / +37.81%
managed). C17 and C18 have no repeated common-control flags, but this does not
prove FTS stability: C17 FTS4 term is **2.5302 / 10.9307×** and FTS5 updating is
**4.9400 / 2.1464×**, with large changes of opposite signs between pairs. These
raw histories remain available; no later favorable run erases the earlier flag.

C18 common operations, including both WAL durability settings:

| Scenario | Slowdown pair | Managed time change pair |
|---|---|---|
| prepare_finalize / NORMAL | 6.6484× / 6.6886× | +2.10% / +4.26% |
| prepared_primary_key_lookup / NORMAL | 4.6705× / 4.6491× | +0.44% / -0.92% |
| batched_insert / NORMAL | 4.6957× / 4.3623× | +6.57% / +6.58% |
| batched_insert / FULL | 4.1077× / 4.3265× | +2.71% / +3.83% |
| single_insert_commits / NORMAL | 1.9792× / 1.9820× | +1.80% / -8.30% |
| single_insert_commits / FULL | 1.6109× / 1.3514× | +22.51% / -2.02% |
| indexed_update_same_rowid / NORMAL | 0.8974× / 0.9445× | +3.09% / +5.11% |
| indexed_update_changed_rowid / NORMAL | 1.0217× / 1.0359× | +0.04% / -1.11% |
| indexed_update_interior_pages / NORMAL | 0.9670× / 0.9701× | +0.56% / +1.86% |
| indexed_update_moving_rowids / NORMAL | 1.0021× / 0.9880× | -0.31% / -1.80% |
| indexed_update_all_values_changed / NORMAL | 0.9261× / 0.9499× | +0.56% / +4.16% |
| indexed_update_interior_all_values_changed / NORMAL | 0.9787× / 0.9852× | -0.65% / +3.16% |
| update_with_unaffected_index / NORMAL | 0.9459× / 1.0049× | -9.12% / +0.77% |

No common point/read/commit/indexed-write identity has a repeated >10% flag at
C18. Threshold losses and smaller changes are still visible in the complete
reports; this is not a claim that common operations meet the long-term target.


## C19: row-value and schema follow-up

C19 freezes build 109, SHA-256
`a2131fc41a8631335c90508182e9b2bcc77e86ec2e5f2fa5b999249a76db0761`,
against the unchanged M19-start baseline. It precedes the later small-page,
AUTOINCREMENT, ALTER source-binding and FTS5 savepoint fixes. Runs were serial
and isolated from builds/tests. All counts below are cumulative and require
both unrounded ratios to be strictly below the threshold.

| Receipt | Scenarios | Before <1 / <1.2 / <1.6 / <2 / <5 | Candidate <1 / <1.2 / <1.6 / <2 / <5 |
|---|---:|---|---|
| Affected families (`benchmarks/results/m19-c19-affected-summary.json`) | 192 | 13 / 51 / 99 / 143 / 191 | 14 / 44 / 93 / 140 / 192 |
| Common controls (`benchmarks/results/m19-c19-common-summary.json`) | 28 | 5 / 7 / 8 / 8 / 16 | 5 / 7 / 8 / 8 / 14 |
| Maintenance confirmation and long DML (`benchmarks/results/m19-c19-maintenance-confirm-summary.json`) | 19 | 0 / 8 / 15 / 17 / 19 | 0 / 6 / 15 / 19 / 19 |

The initial affected selection omitted the seven long-DML scenarios. The
confirmation includes those seven and repeats twelve maintenance cases; the two
counts must not be added as distinct scenarios. None updates the full 448 gate.

`generated_transfer_no_index` is the sole repeated >10% flag in the initial
affected run: **1.3974 / 1.4487×**, with managed time **+11.61 / +11.31%**
(10.0177 / 10.6810 ms), and ratio deterioration **+24.47 / +18.88%**. The
confirmation gives **1.3266 / 1.4127×**, with managed time **+2.22 / +14.77%**
(8.8605 / 9.3442 ms). Both allocate 7,256,296 B versus 7,254,776 B at baseline.
The variable confirmation does not dismiss the initial flag; transfer profiling
and an unchanged-binary control remain necessary.

DISTINCT/collation preparation is **1.6416 / 1.6431×**, with managed time
**+4.97 / +6.27%**. Execution is **0.9810 / 0.9440×**, with managed time
**−2.15 / −1.10%**. The smaller preparation cost remains visible after C18's
removal of duplicate order proofs.

No common control has a >10% deterioration in both pairs, although threshold
losses and FTS variability remain visible in the complete receipt. Representative
controls are:

| Scenario | Slowdown pair | Managed time change pair |
|---|---|---|
| prepare/finalize, NORMAL | 6.7826 / 6.6850× | +3.48 / +6.08% |
| prepared primary-key read, NORMAL | 4.6992 / 4.5668× | +1.12 / +0.21% |
| batched INSERT, NORMAL | 4.3488 / 4.3862× | +7.55 / −2.78% |
| batched INSERT, FULL | 3.6443 / 3.9049× | +1.92 / +1.15% |
| individual INSERT commits, NORMAL | 2.0242 / 2.0091× | +15.87 / +0.35% |
| individual INSERT commits, FULL | 1.3971 / 1.3689× | +4.70 / −3.10% |
| indexed update, same rowid | 0.9774 / 0.8908× | +8.37 / +1.46% |
| indexed update, changed rowid | 1.0571 / 1.0504× | −10.55 / −1.09% |
| indexed update, interior pages | 0.9925 / 0.9695× | +2.09 / +0.32% |
| indexed update, moving rowids | 1.0158 / 0.9914× | +0.65 / −0.49% |

These measurements support continued investigation, not a claim that all
performance effects are resolved or that common operations meet the 1.2× goal.


## C20 — Small-page balancing, FTS savepoints and schema binding

Frozen build 115 (engine identical to full-parity build 114), SHA-256
`dcf3d32db5940c1fe6702a833bad0d7c8f86bb8d059c02e9a3eaed6738cd8db9`,
uses the unchanged m19-start benchmark harnesses and baseline. All runs are
serial, separate from builds/tests. These subsets are not a new 448-scenario sweep.

| Subset | Scenarios | Baseline cumulative <1 / <1.2 / <1.6 / <2 / <5 | Candidate cumulative <1 / <1.2 / <1.6 / <2 / <5 |
|---|---:|---|---|
| Affected SQL/preparation/DML/functions/maintenance | 199 | 13 / 57 / 107 / 154 / 199 | 12 / 56 / 102 / 151 / 199 |
| Storage/indexes/extensions/FTS | 119 | 22 / 30 / 44 / 70 / 116 | 20 / 30 / 42 / 68 / 116 |
| Protected common controls | 28 | 5 / 7 / 8 / 8 / 16 | 6 / 7 / 8 / 9 / 17 |

Both unrounded paired ratios must be below each threshold. Raw native and managed
times, allocations, workloads and per-pair changes are retained in the
`m19-c20-affected`, `m19-c20-storage-fts`, and `m19-c20-common` JSON reports.

| Control | Candidate slowdown vs SQLite, pairs | Managed time change, pairs |
|---|---|---|
| Prepared primary-key lookup | 4.748× / 4.743× | +0.27% / +0.65% |
| Batched insert NORMAL | 4.656× / 4.296× | +3.03% / −0.70% |
| Batched insert FULL | 4.177× / 4.016× | +2.53% / +3.50% |
| Single-commit insert NORMAL | 1.986× / 1.936× | −0.13% / −3.81% |
| Single-commit insert FULL | 1.340× / 1.349× | −1.13% / −1.41% |
| Indexed update, same rowid | 0.914× / 0.918× | +5.15% / +4.60% |
| Indexed update, changed rowid | 1.071× / 1.037× | +1.78% / +2.90% |
| Generated transfer, no index | 1.412× / 0.907× | +19.74% / −10.62% |
| Backup 1 KiB → 4 KiB | 1.893× / 2.067× | −1.49% / +9.13% |
| FTS common LIMIT with deletions | 2.600× / 2.488× | +6.67% / +18.50% |
| FTS descending multilevel common term | 2.443× / 2.684× | −0.58% / +28.79% |

No C20 family has a repeated >10% managed-time loss. The cross-page-size backup
and the two named FTS scenarios do have repeated ratio flags; they remain
investigation targets. All 28 common controls have no repeated flag under the
existing rule. Other indexed-write controls range from 0.907× to 0.996×.

An independent maintenance A/A control runs the **same baseline binary in both
roles**, with the same harness and reverse paired order. It reproduces a
+16.29% / +15.74% managed-time flag for same-page backup despite identical code.
No-index transfer differs by −11.79% / −6.50% between identical binaries. This
demonstrates material timing variance; it neither erases the C19 transfer flag
nor proves every maintenance difference is noise. Preserve both histories and
require stable timings/profiling before attributing that variation to a fix.
The A/A report is diagnostic and contributes no candidate coverage counts.


## C22 — Aggregate UPDATE FROM, range propagation and ALTER corrections

Build 128 passes the complete parity and engine suites. The frozen engine is
`db5de0d011db221d92625c32da017204078b8f0c3169d80bffb5e422f143dce6`, under
`artifacts/performance/m19-c22`, with sources under `m19-c22-source`. The original
M19-start engine and byte-identical benchmark harnesses remain the baseline.
C21 is withheld after its correctness failures and contributes no measurements.

| Matched population | Before <1 / <1.2 / <1.6 / <2 / <5 | C22 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected families, 199 | 11 / 54 / 101 / 150 / 198 | 12 / 58 / 101 / 147 / 198 |
| Default common controls, 28 | 5 / 7 / 8 / 9 / 16 | 5 / 7 / 8 / 8 / 14 |

These are separate cumulative populations, not a refreshed 448 result. Raw
histories and both independently unrounded ratios are retained in
`benchmarks/results/m19-c22-affected-*` and `m19-c22-common-*`.

Initial repeated managed-time flags are median sliding-32 preparation
**+16.22/+17.50%** (1.366/1.516×), same-page backup **+17.64/+11.01%**
(1.155/1.133×), and stored generated transfer **+10.02/+22.99%**
(1.077/1.141×). The transfer's native times also rise **+24.99/+33.18%**;
its normalized ratios improve in both pairs. Median preparation allocation
remains 6,672 B against the baseline's 6,760 B. Backup allocation is unchanged.

The common controls have no repeated >10% flag, but single NORMAL commits lose
<2× at **2.014/2.027×**, with managed changes **+20.87/−7.74%**. FTS4 and FTS5
term reads lose <5× in the second observation only: **2.598/11.100×** and
**3.480/12.571×**. FTS5's second raw history drops from roughly 50–56 ms to
7.06 ms by its final sample, consistent with delayed runtime tier promotion;
that observation is retained, not discarded or replaced by its last sample.
These crossings and repeated flags require follow-up before qualification.

A separate unchanged-fixture confirmation covers all 40 function/maintenance
scenarios (`m19-c22-watch-confirm-*`): **5/10/19/26/40**, versus matched
**4/10/19/26/40**, with no repeated >10% flag. This follow-up does not erase the
initial history. Default FTS/commit confirmation remains separate.


The 40-scenario follow-up observes median preparation **1.380/1.375×** with
managed changes **+3.09/+1.04%**; same-page backup **0.966/0.923×**, with
**−10.73/−8.90%**; and stored generated transfer **1.232/1.170×**, with
**+0.33/+10.01%**. The initial repeated flags do not reproduce in this history.

The default SQL/FTS follow-up (`m19-c22-common-confirm-*`) covers ten controls:
**0/0/1/1/7**, versus matched **0/0/1/1/8**. There are no repeated >10% flags.
FTS5 term reads return to **3.422/3.396×**; FTS4 is **5.053/2.513×**, versus
**4.970/3.098×**. The first FTS4 pair loses <5× by a 1.56% managed-time change;
it improves 18.23% in the second. NORMAL single commits are **1.999/2.032×**,
with **+1.25/−1.46%** managed changes. Batched NORMAL inserts remain a smaller
watchpoint at **+6.53/+4.41%**, **4.514/4.722×**; the native-normalized changes
are +5.32/+10.51%. Do not infer a universal performance pass from aggregate
counts or replace the original FTS runtime history with this confirmation.


## C23 — CTE cardinality and compound binding order
Build 138 passes the complete parity suite (**96,146 passes / 242 documented skips / zero failures**) and engine suite (**4,162 passes / 12 platform skips**). The frozen engine SHA-256 is `78ad7bbebc557dd25239aee2f76a5b479d423da93da31c9392b4263fb1046019`, archived with reconstructable sources in `artifacts/performance/m19-c23` and `m19-c23-source`. All measurements use the unchanged M19-start harness and run serially, separate from tests/builds.
Positive constant CTE LIMIT bounds now feed existing join costing, following SQLite `select.c` cardinality estimates. A one-row recursive CTE probes the 1,000-row indexed table instead of scanning it and creating a lookup. Compound queries expand sources and bind expressions right-to-left, retaining native missing-table/column/function and declared-CTE-width error order. Successful ordinary binding keeps its existing traversal.
| Population | Before <1 / <1.2 / <1.6 / <2 / <5 | C23 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected families, 199 | 13 / 57 / 109 / 153 / 199 | 14 / 57 / 102 / 152 / 197 |
| Default common controls, 28 | 5 / 7 / 8 / 9 / 17 | 6 / 7 / 8 / 8 / 16 |
| Separate query/maintenance confirmation, 50 | 2 / 7 / 19 / 34 / 50 | 3 / 7 / 18 / 34 / 50 |
| Separate default SQL/FTS confirmation, 10 | 0 / 0 / 1 / 1 / 6 | 0 / 0 / 1 / 2 / 8 |

These are independent subset histories, not a new 448 result. Both unrounded ratios must pass each cumulative threshold. Preserve all raw native/managed samples, allocation/GC and lost passes in `benchmarks/results/m19-c23-*`.
Initial flags are left-join preparation **3.366/3.320×**, managed **+8.86/+3.60%**, ratio **+11.58/+10.72%**; no-index generated transfer **1.348/1.519×**, managed **+7.86/+19.53%**; and default FTS5 changing updates **4.186/5.081×**, managed **+22.64/+40.08%**. These are retained observations requiring review.
The separate query/maintenance confirmation has no repeated >10% flag, but left-join preparation remains a smaller reproducible watchpoint at **3.370/3.324×**, managed **+5.32/+4.79%**, ratio **+10.88/+9.60%**. Transfer is **1.356/0.895×**, managed **+0.29/−6.42%**. The separate default confirmation also has no repeated >10% flag: FTS5 updates are **4.835/5.008×**, managed **+181.35/−3.52%**. Its large one-pair runtime variation must not be represented as a stable throughput regression or improvement. No identical-binary control was run for C23.
| Protected common operation (initial C23 controls) | Slowdown vs SQLite, pairs | Managed time change, pairs |
|---|---|---|
| prepare_finalize / NORMAL | 6.730/6.744× | +6.96/+19.20% |
| prepared_primary_key_lookup / NORMAL | 4.635/4.641× | -1.51/-2.00% |
| batched_insert / NORMAL | 4.317/4.351× | +5.78/+4.14% |
| batched_insert / FULL | 3.897/4.084× | +7.64/-0.62% |
| single_insert_commits / NORMAL | 1.986/2.013× | +1.65/-10.69% |
| single_insert_commits / FULL | 1.307/1.413× | +1.67/+5.41% |
| indexed_update_same_rowid / NORMAL | 0.929/0.928× | +5.37/+1.81% |
| indexed_update_changed_rowid / NORMAL | 1.056/1.054× | +4.64/+3.97% |
| indexed_update_interior_pages / NORMAL | 0.976/0.942× | +2.32/-1.86% |
| indexed_update_moving_rowids / NORMAL | 0.986/0.990× | -1.16/-1.05% |
| indexed_update_all_values_changed / NORMAL | 0.923/0.917× | +4.03/-0.61% |
| indexed_update_interior_all_values_changed / NORMAL | 0.997/0.935× | +3.12/-2.55% |
| update_with_unaffected_index / NORMAL | 0.966/0.969× | -0.86/-0.13% |

NORMAL single commits lose the initial <2× pass at **1.986/2.013×**, then return below it in the independent confirmation (**1.774/1.982×**). Default sorting execution loses <5× in one pair (**4.899/5.205×**) despite managed changes **−0.57/+0.87%**. Initial indexed writes and primary-key reads have no repeated >10% loss. Smaller preparation/common-write watchpoints remain explicit; these results do not establish a universal performance pass or close M18.


## C24 — Shared aggregate views and CTE expansion limits

Build 145, qualified by complete round-146 suites, is frozen as `96ddcc845574c5d2dcc7203fd0d760fd496c534441e8d6a23adaa81ea71830ca`. The original M19-start engine and identical harnesses remain the baseline. Tests and builds were separate from all timings.

| Population | Before <1 / <1.2 / <1.6 / <2 / <5 | C24 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected families, 199 | 12/53/104/154/198 | 13/59/101/150/197 |
| Default common controls, 28 | 6/7/8/8/17 | 6/7/8/8/16 |

The common controls have no repeated >10% managed-time or ratio flag. These separate subset histories do not refresh the 448-scenario result. Cumulative counts require both unrounded ratios below the threshold.

| CTE/planner preparation | Slowdown vs SQLite | Managed change % | B/operation, baseline → current |
|---|---|---|---|
| left_join / prepare | 3.211/3.282× | 4.133/5.168 | 7232.000/7232.000 → 7288.000/7288.000 |
| cte_materialized / prepare | 2.598/2.630× | 9.588/9.165 | 19208.000/19208.000 → 19656.000/19656.000 |
| recursive_cte / prepare | 2.846/2.889× | 11.829/11.692 | 13304.000/13304.000 → 13904.000/13904.000 |

Recursive-CTE preparation has a repeated ~11.7% managed-time regression. The new cursor-budget walk allocates temporary memo/active sets. A follow-up stores each bound definition’s count on its existing CTE owner, removes temporary sets and uses direct expression traversal; this candidate still requires its own performance receipt. Materialized-CTE and left-join preparation remain smaller watchpoints. Preserve the initial C24 histories in `benchmarks/results/m19-c24-*`; later confirmation does not replace them.

| Protected common operation | Slowdown vs SQLite | Managed change % |
|---|---|---|
| prepare_finalize / NORMAL | 6.681/6.460× | 4.893/2.023 |
| prepared_primary_key_lookup / NORMAL | 4.698/4.715× | 2.371/-0.560 |
| batched_insert / NORMAL | 4.481/4.535× | 7.319/2.977 |
| batched_insert / FULL | 4.034/3.988× | 17.133/2.669 |
| single_insert_commits / NORMAL | 2.050/2.085× | 0.764/1.351 |
| single_insert_commits / FULL | 1.317/1.343× | -4.266/-0.779 |
| indexed_update_same_rowid / NORMAL | 0.896/0.911× | -1.302/-4.349 |
| indexed_update_changed_rowid / NORMAL | 1.053/1.071× | 3.120/2.888 |
| indexed_update_interior_pages / NORMAL | 0.957/0.952× | -1.663/-1.727 |
| indexed_update_moving_rowids / NORMAL | 0.989/0.989× | -1.067/-0.094 |
| indexed_update_all_values_changed / NORMAL | 0.912/0.909× | -1.572/-2.292 |
| indexed_update_interior_all_values_changed / NORMAL | 0.980/0.948× | -1.929/-2.417 |
| update_with_unaffected_index / NORMAL | 0.983/0.962× | 0.067/-0.227 |


## C25 — Lower-allocation CTE validation, STAT1 hints and inner prefixes

Build 154 passes all 96,531 parity and 4,162 engine tests (258 documented parity skips / 12 platform skips). Frozen SHA-256: `07d85a84014ffdfdf99ec590a15514f5c3108ec5ed46c99fb4219ed5240a858b`, with reconstructable sources in `artifacts/performance/m19-c25-source`. All timings use the original M19-start baseline and unchanged harnesses, serially without concurrent builds or tests.

| Population | Before <1 / <1.2 / <1.6 / <2 / <5 | C25 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected families, 199 | 13/57/103/154/199 | 13/58/102/151/198 |
| Default common controls, 28 | 4/7/8/8/17 | 4/7/8/8/17 |
| Separate prepare/query/maintenance confirmation, 94 | 7/31/60/79/94 | 7/31/59/78/94 |

These are separate cumulative subset histories, not a new 448 result. Both unrounded ratios must pass each threshold. Raw native/managed samples, allocations and GC remain in `benchmarks/results/m19-c25-*`.

The CTE check retains counts on bound definitions and removes its temporary memo/active sets. Recursive preparation allocation falls from C24 **13,904 B** to **13,240 B** (baseline 13,304 B); materialized-CTE preparation falls from **19,656 B** to **19,072 B** (baseline 19,208 B). The repeated C24 ~11.7% preparation regression is smaller but not eliminated.

| Preparation | Initial slowdown | Initial managed change % | Confirmation slowdown | Confirmation managed change % |
|---|---|---|---|---|
| table_query_24_indexes / held_read / preencoded_utf8 | 1.291/1.139× | 18.575/10.367 | 1.124/1.134× | 3.156/6.669 |
| left_join / prepare | 3.336/3.235× | 3.583/3.337 | 3.293/3.260× | 17.594/4.089 |
| cte_materialized / prepare | 2.570/2.498× | 5.754/-0.225 | 2.543/2.544× | 3.912/5.869 |
| recursive_cte / prepare | 2.764/2.644× | 6.952/6.460 | 2.692/2.700× | 5.619/9.022 |

Initial repeated flags are 24-index held-read UTF-8 preparation (**+18.57/+10.37%**) and no-index generated transfer (**+13.66/+23.97%**, **1.502/1.586×**). Neither reproduces as a repeated >10% flag in the independent 94-scenario confirmation. Transfer is **1.010/0.932×**, managed **−11.27/+5.15%**. The preparation family retains smaller overhead: all four 24-index controls are 1.088–1.134× in confirmation, with UTF-8 managed changes around +3–7%. These observations remain watchpoints; do not replace the initial history or claim every scenario improves. No identical-binary control was run.

| Protected common operation | Slowdown vs SQLite | Managed change % |
|---|---|---|
| prepare_finalize / NORMAL | 6.500/6.437× | 3.435/5.322 |
| prepared_primary_key_lookup / NORMAL | 4.735/4.706× | 1.472/1.165 |
| batched_insert / NORMAL | 4.049/4.317× | -3.721/1.309 |
| batched_insert / FULL | 4.013/3.842× | 5.317/1.938 |
| single_insert_commits / NORMAL | 2.055/1.956× | -0.322/-10.499 |
| single_insert_commits / FULL | 1.308/1.231× | 1.157/1.273 |
| indexed_update_same_rowid / NORMAL | 0.905/0.895× | -1.177/-3.055 |
| indexed_update_changed_rowid / NORMAL | 1.064/1.037× | 4.237/-1.373 |
| indexed_update_interior_pages / NORMAL | 0.945/0.959× | -2.215/-0.262 |
| indexed_update_moving_rowids / NORMAL | 0.993/0.989× | 0.532/-1.785 |
| indexed_update_all_values_changed / NORMAL | 0.900/0.919× | -7.159/-3.367 |
| indexed_update_interior_all_values_changed / NORMAL | 1.010/0.993× | 0.494/-3.348 |
| update_with_unaffected_index / NORMAL | 1.008/0.991× | 0.302/-2.502 |

Common controls have no repeated >10% managed-time or ratio flag. The affected subset loses three <2× passes and one <5× pass; the separate confirmation loses one <1.6× and one <2× pass versus its matched baseline. These small threshold crossings and the explicit preparation watchpoints remain visible; this checkpoint does not close M18 or the remaining M19.3/.4 work.


## C26 — Shared CTE inputs and derived-input ownership

Build 160 passes **96,597 parity tests / 272 documented skips** and **4,162 engine tests / 12 platform skips**, with no failures. Frozen SHA-256: `377f634f33d83f8c881cad82f833e884003f4215df665ef2c6b04bcf5b68d1b4`; source snapshot `artifacts/performance/m19-c26-source`. All benchmark processes ran serially without builds or tests, using unchanged M19-start binaries and harnesses as the baseline.

| Population | Before <1 / <1.2 / <1.6 / <2 / <5 | C26 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected families, 199 | 13/58/105/153/199 | 13/53/100/152/198 |
| Default common controls, 28 | 5/7/8/8/17 | 6/7/8/9/16 |
| Independent FTS confirmation, 4 | 0/0/0/0/3 | 0/0/0/0/4 |

These are independent cumulative subsets, not an updated 448-scenario result. Both unrounded ratios must pass a threshold. The affected count has net decreases of five <1.2 and <1.6 passes, one <2 pass and one <5 pass. No affected scenario has a repeated >10% managed-time or ratio regression. Raw observations remain in `benchmarks/results/m19-c26-*`.

The new original-source companions show fewer actual input evaluations: inner LIMIT inputs **14 → 6**, a self-joined NOT MATERIALIZED VALUES input **14 → 2**, and an uncorrelated CTE consumed by correlated queries **6 → 2**. These are work counts, not claims of proportional wall-clock speedup. The existing faster LIMIT 1 path remains **3 evaluations versus native 5**, and true correlated contexts remain separate. Preparation of schemas with many indexes also hoists statistics-presence checks out of the candidate-index loop.

| Affected watchpoint | Slowdown vs SQLite | Managed change % | Bytes/op |
|---|---|---|---|
| table_query_24_indexes / held_read / string | 1.161/1.214× | -0.618/18.032 | 12312 |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.163/1.128× | 11.151/9.769 | 12488 |
| table_query_24_indexes / autocommit / string | 1.166/1.127× | 9.258/9.412 | 12312 |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.179/1.165× | 10.795/9.175 | 12488 |
| or_in / execute | 2.002/2.006× | 1.283/4.331 | 29016 |
| cte_materialized / prepare | 2.532/2.494× | 2.233/5.208 | 19072 |
| cte_materialized / execute | 1.611/1.634× | -0.660/0.460 | 68464 |
| recursive_cte / prepare | 2.751/2.711× | -7.102/6.502 | 13240 |
| recursive_cte / execute | 1.212/1.196× | -0.860/0.651 | 67528 |

The 24-index cases retain approximately 9–11% increases in several measurements and remain preparation targets. CTE preparation allocation remains at the reduced C25 levels: **13,240 B** recursive and **19,072 B** materialized. There is no new allocation increase in these controls.

The common run flags FTS5 changing updates at **5.378/5.038×**, managed **+40.40/+19.63%**. The independent default-tiering confirmation gives **4.171/4.921×**, managed **+7.10/+26.88%**: it does not reproduce a >10% regression in both pairs, but the larger second observation remains a watchpoint. Allocation is unchanged from C25 at **9,474.432 B/op** (M19-start 9,425.824 B/op). The timing pattern varies between samples; this is not evidence of a demonstrated FTS improvement or proof of zero regression. No identical-binary control was run.

| Protected common operation | Slowdown vs SQLite | Managed change % |
|---|---|---|
| prepare_finalize / NORMAL | 6.748/6.692× | 2.587/6.363 |
| prepared_primary_key_lookup / NORMAL | 4.841/4.610× | -0.046/1.835 |
| batched_insert / NORMAL | 4.588/4.389× | 5.174/3.628 |
| batched_insert / FULL | 4.100/4.122× | 6.080/3.195 |
| single_insert_commits / NORMAL | 1.944/1.989× | 3.199/1.593 |
| single_insert_commits / FULL | 1.435/1.366× | 7.194/-2.602 |
| indexed_update_same_rowid / NORMAL | 0.930/0.909× | 1.605/-0.474 |
| indexed_update_changed_rowid / NORMAL | 1.070/1.080× | 5.056/2.661 |
| indexed_update_interior_pages / NORMAL | 0.964/0.957× | -0.009/-1.475 |
| indexed_update_moving_rowids / NORMAL | 0.994/0.995× | -0.470/-0.571 |
| indexed_update_all_values_changed / NORMAL | 0.943/0.914× | 2.008/-2.063 |
| indexed_update_interior_all_values_changed / NORMAL | 0.996/0.951× | -2.316/-0.415 |
| update_with_unaffected_index / NORMAL | 0.968/0.976× | -0.219/-0.638 |

Point reads, inserts and indexed updates have no repeated >10% flag. M19.3/.4 remain open; the reviewed scope and retained failures are unchanged by benchmark success.

## C27 — OR virtual bounds and ordered grouping

Build166 passes **100,485 parity tests / 274 documented skips** and **4,162 engine tests / 12 platform skips**, with zero failures. Frozen SHA-256: `63286cbbcc055535c5a1b6b9785fae54d9b8fbfb2d27a1972293ee77877255c0`; reconstructable sources are in `artifacts/performance/m19-c27-source`. The unchanged M19-start baseline and harnesses ran serially, without concurrent builds or tests.

| Population | Before <1 / <1.2 / <1.6 / <2 / <5 | C27 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected families, 199 | 14/58/107/154/199 | 13/55/102/150/198 |
| Default common controls, 28 | 4/7/8/9/15 | 6/7/8/9/17 |

Both subsets have **zero repeated >10% managed-time or slowdown-ratio flags**. Counts are cumulative and require both unrounded ratios to pass. They are separate subset histories, not a new 448 result. The affected subset has net losses of one <1, three <1.2, five <1.6, four <2 and one <5 passes versus its matched baseline. This is not a claim that every timing improved. All individual rows, allocations and raw timing links are in the 199 affected scenarios (`docs/performance/performance-m19-c27-affected-scenarios.md`) and 28 common controls (`docs/performance/performance-m19-c27-common-scenarios.md`).

Compatible OR comparisons now form an inclusive index bound while retaining their entire residual, following `whereCombineDisjuncts`. Contiguous GROUP BY keys can select a noncovering ordered index and avoid a group sorter. Original-source and explicit work controls verify these paths; timings below do not isolate each fix from all earlier M19 work.

| Affected watchpoint | Slowdown vs SQLite | Managed change % | Bytes/op |
|---|---|---|---|
| table_query_24_indexes / held_read / string | 1.109/1.137× | 6.650/2.664 | 12312/12312 |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.156/1.126× | 6.801/4.577 | 12488/12488 |
| table_query_24_indexes / autocommit / string | 1.114/1.082× | 1.197/2.000 | 12312/12312 |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.136/1.100× | 3.433/3.072 | 12488/12488 |
| aggregate / execute | 1.638/1.550× | -0.089/1.668 | 30552/30552 |
| or_in / execute | 1.908/1.934× | -0.194/1.877 | 29016/29016 |
| cte_materialized / prepare | 2.540/2.599× | -0.110/8.513 | 19104/19104 |
| cte_materialized / execute | 1.609/1.607× | -0.237/-0.143 | 68464/68464 |
| recursive_cte / prepare | 2.747/2.732× | 7.337/5.231 | 13240/13240 |
| recursive_cte / execute | 1.213/1.227× | 0.876/1.302 | 67528/67528 |

All four 24-index preparation controls are below 1.2× in both pairs, with managed increases of 1.2–6.8%. Recursive preparation remains 13,240 B/op; materialized preparation is 19,104 B/op, 32 B above C26. Smaller preparation overhead remains a target. FTS5 changing updates measure **4.097/3.680×**, managed **−19.97/−8.81%** versus the matched baseline, at the unchanged 9,474.432 B/op. The C26 flag is not reproduced here; earlier observations remain recorded and no identical-binary A/A control was run.

| Protected common operation | Slowdown vs SQLite | Managed change % |
|---|---|---|
| prepare_finalize / NORMAL | 6.560/6.968× | 2.303/17.391 |
| prepared_primary_key_lookup / NORMAL | 4.683/4.605× | 0.458/2.596 |
| batched_insert / NORMAL | 4.229/4.192× | 6.016/8.862 |
| batched_insert / FULL | 3.992/4.017× | -0.413/7.153 |
| single_insert_commits / NORMAL | 1.980/1.663× | 0.976/8.800 |
| single_insert_commits / FULL | 1.258/1.462× | 1.469/10.837 |
| indexed_update_same_rowid / NORMAL | 0.906/0.890× | -1.439/-4.439 |
| indexed_update_changed_rowid / NORMAL | 1.057/1.053× | -1.669/-1.072 |
| indexed_update_interior_pages / NORMAL | 0.935/0.938× | -2.105/-2.207 |
| indexed_update_moving_rowids / NORMAL | 0.976/0.995× | -6.203/-0.194 |
| indexed_update_all_values_changed / NORMAL | 0.906/0.894× | -3.611/-2.071 |
| indexed_update_interior_all_values_changed / NORMAL | 0.963/0.967× | -2.748/-2.044 |
| update_with_unaffected_index / NORMAL | 0.971/0.934× | -0.984/-1.246 |

Point reads change +0.46/+2.60%; indexed updates improve in both pairs. NORMAL batched inserts retain +6.02/+8.86%, and one prepare/finalize observation is +17.39%. These remain visible watchpoints despite no repeated >10% flag. The validation and benchmark results qualify this batch, not the still-open M19.3/.4 corpus remainder.

## C28 — paired tuple searches and earlier EXISTS filtering

Build177 passes **100,620 parity tests / 274 documented skips** and **4,162 engine tests / 12 platform skips**, with zero failures. Frozen SHA-256: `2533a8ef098c440dd2ec92fbf97ca4e5391f58c6cdf004f1d8a0196d8eb9d504`; sources are in `artifacts/performance/m19-c28-source`.

The first `m19-c28-affected` and `m19-c28-common` attempts briefly overlapped because the next process was started before the first had exited. Their raw receipts are retained **but rejected for performance qualification**. The common process was stopped; both complete populations were rerun serially under `m19-c28-clean-*`, without builds or tests. The four earlier supplemental tuple/EXISTS measurements did not overlap those attempts.

| Population | Before <1 / <1.2 / <1.6 / <2 / <5 | C28 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected families, 199 | 14/58/104/152/199 | 13/56/102/146/198 |
| Default common controls, 28 | 5/7/8/8/16 | 5/7/8/9/16 |

Counts are cumulative and require both unrounded ratios to pass. They remain separate subsets, not a 448-scenario result. The affected population has no repeated >10% managed-time or slowdown flags; its <2 count nevertheless loses six against the matched baseline. The common population flags FTS5 changing updates, investigated below. Full individual measurements are in the 199 affected scenarios (`docs/performance/performance-m19-c28-clean-affected-scenarios.md`) and 28 common controls (`docs/performance/performance-m19-c28-clean-common-scenarios.md`).

| Common operation | C28 slowdown vs SQLite | Managed change % |
|---|---|---|
| prepare_finalize / NORMAL | 6.925/6.487× | 4.324/4.139 |
| prepared_primary_key_lookup / NORMAL | 4.787/4.840× | 2.176/1.557 |
| batched_insert / NORMAL | 4.558/4.630× | 5.399/6.809 |
| batched_insert / FULL | 4.871/4.068× | 33.009/1.380 |
| single_insert_commits / NORMAL | 1.933/1.992× | -2.702/-0.097 |
| single_insert_commits / FULL | 1.288/1.336× | -5.682/-4.944 |
| indexed_update_same_rowid / NORMAL | 0.901/0.923× | 1.957/-0.705 |
| indexed_update_changed_rowid / NORMAL | 1.076/1.065× | 2.340/1.637 |
| indexed_update_interior_pages / NORMAL | 0.928/0.953× | -2.118/-1.258 |
| indexed_update_moving_rowids / NORMAL | 0.984/0.976× | -0.944/-1.771 |
| indexed_update_all_values_changed / NORMAL | 0.906/0.923× | 1.104/-0.235 |
| indexed_update_interior_all_values_changed / NORMAL | 0.959/0.981× | -0.004/1.722 |
| update_with_unaffected_index / NORMAL | 1.004/0.992× | 3.226/5.358 |

Point reads and indexed writes have no repeated >10% flag. The FULL batch has one +33.0% observation; the six-scenario SQL confirmation (`benchmarks/results/m19-c28-sql-confirm-summary.json`) does not reproduce it (FULL batch +7.68/+3.63%, point reads −0.41/−0.15%). Both receipts remain visible. Preparation and ordinary writes still have residual costs; absence of a repeated flag does not mean every time improved.

| FTS5 changing update observation | Slowdown vs SQLite | Managed change % |
|---|---|---|
| Default common population | 4.224/5.478× | 18.639/23.608 |
| Default confirmation | 4.115/4.251× | -13.723/-17.397 |
| Identical C28 binary A/A | 5.100/5.259× | 27.782/49.073 |
| Separate untiered confirmation | 1.109/1.111× | 2.752/4.012 |

The default confirmation reverses the initial flag. Identical-binary A/A itself flags +27.78/+49.07% managed time, so the default-runtime fixture has substantial between-process variability. This does not establish a causal engine regression or prove that every underlying cost is unchanged. The untiered comparison has no repeated flag and keeps the default-runtime observation as an open measurement watch. Allocation remains 9,474.432 B/update. Confirmation (`benchmarks/results/m19-c28-fts-confirm-summary.json`), A/A (`benchmarks/results/m19-c28-fts-aa-summary.json`), and untiered control (`benchmarks/results/m19-c28-fts-untiered-summary.json`) retain the separate policies and raw timings.

The four new supplemental diagnostics (`docs/performance/performance-m19-c28-tuples-exists.md`) compare C28 with validated C27 using identical harnesses and native images. Tuple-list and tuple-subquery execution reduce managed time by >99%, to **2.367/2.400×** and **3.575/3.650×** SQLite. The two EXISTS fixtures improve by about 98%, to **16.700/16.275×** and **13.363/13.625×**. Allocation falls from 15,681,776 to 12,000 B for tuple lists, 9,769,272 to 24,680 B for tuple subqueries, and 36,415,088 to 471,248 B for either EXISTS fixture. Their very small native times make ratios sensitive; raw medians and samples remain linked.

Future targets include RHS ownership/residual tuple evaluation, correlated subquery frame/row allocation, and the first-component-only tuple range bounds. None of these four supplemental identities is substituted into the established 448. M19.3/.4 remain open for the corpus remainder.


## C29 — consecutive tuple range bounds

Frozen engine `8360ac6d0efbb01d934592ddfbfac6fc7af7ec4f5b81e4c1f44b8f5e9e7b94b5`
passes full round 183: **100,985 parity passes / 276 documented skips** and
**4,162 engine passes / 12 platform skips**, with no failures. The 27 Python
admission checks also pass. C29 contains the tuple-range changes; later window
work is not part of this frozen candidate.

All three timing populations run serially after correctness validation. The
supplemental range pair (`docs/performance/performance-m19-c29-ranges.md`), using identical new
harnesses against C28/C29, reduces forward tuple-range slowdown from
**910.766/1025.274× to 6.200/5.700×**, and reverse from
**935.468/917.266× to 5.300/5.400×**. Managed time improves **99.3–99.4%**.
Allocation falls from 1,523,208/1,523,240 bytes to 10,128/10,160 bytes. These
small-result native queries are extremely short; the residual ratio is still
above target and is not replaced by rounded latency values.

The 199 affected controls (`docs/performance/performance-m19-c29-affected-scenarios.md`) have
cumulative counts **13/53/105/150/197** below **1/1.2/1.6/2/5×**, versus the
contemporaneous start-engine counts **15/62/107/151/199**. Two repeated flags
remain under investigation: 24-index held-string prepare is **1.2103/1.1721×**
(managed +8.91/+9.35%, ratio +10.14/+11.36%), and nonempty generated transfer is
**1.2207/1.2018×** (managed +15.94/+15.62%). Neither flag is discarded.

The 28 common controls (`docs/performance/performance-m19-c29-common-scenarios.md`) have counts
**6/7/8/8/16**, versus **5/7/8/9/15** before, with **zero repeated >10% flags**.
Point reads are **4.7205/4.6740×** (managed -0.61/+0.50%); prepare/finalize
**6.5790/6.6255×** (+1.51/+4.33%); batched NORMAL writes **4.3793/4.2458×**
(+2.80/+2.71%). FULL batches are **4.3738/4.2413×** (+18.13/+2.96%): a one-pair
watch, not a repeated regression. Indexed writes span **0.9040–1.0648×** with
managed changes between -1.68% and +5.49%. These subsets are not a fresh
448-scenario run; M19.14 retains the final complete population gate.


C29 confirmation against the immediately preceding C28 engine, using the same
56 preparation/maintenance identities, has **zero repeated >10% flags**. The
24-index held-string prepare control is **1.1575/1.1175×**, with managed
-0.04/-4.43% versus C28. Nonempty generated transfer is **1.4127/1.1533×**,
with managed +24.71/-16.13%: substantial pair variability remains, so the
initial start-engine flag is retained as a watch. Confirmation threshold counts
are **4/23/49/56/56**, versus C28 **4/24/48/55/56**. This separate comparison does
not erase the initial affected run or establish that all timing variability is
caused by the runtime. Raw receipts use `m19-c29-prepare-transfer-confirm`.


## C30–C32 — window ordering, ownership and preparation follow-up

C30 is the fully validated round-190 engine
`fcda38578f2331d80e1e861245338c1bc6062c9a5470bd87a426dcd0a0f2d4af`.
Its four supplemental window measurements (`docs/performance/performance-m19-c30-windows.md`)
exposed a repeated regression in shared window traversal: **1.364/1.360×**,
managed **+13.3/+12.4%** versus C29. The indexed-window fixture improved to
**1.120/1.128×**, and RANGE to **1.100/1.059×** (managed −18.6/−20.3%).
The shared-window regression was retained and investigated.

The 199 affected controls (`docs/performance/performance-m19-c30-affected-scenarios.md`) have
cumulative counts **14/53/103/149/198** below **1/1.2/1.6/2/5×**, versus
**14/59/102/152/199** in the matched start engine. Join preparation,
window-rank preparation and window-frame preparation have repeated flags.
The 28 default-runtime common controls (`docs/performance/performance-m19-c30-common-scenarios.md`)
have **5/7/8/8/16** before and after, with zero repeated flags.

C31 (`30f260483296f4b407158c42bf5e58f0c338dae800d5422a6e1428d03ada721a`)
removes an iterator/record wrapper and redundant key arrays from unsorted window
input. Planning receives a separate window input order instead of cloning and
replacing the SELECT's final ORDER BY. A new two-budget regression first failed
in round 191: replacing that clause had lost an unprojected output-sort column
and incorrectly selected a covering index. Rounds 192 and 193 pass all 67
focused controls after the correction.

| Supplemental query | C29 slowdown | C31 slowdown | Managed change | Allocation before → after |
|---|---|---|---|---|
| Indexed window input | 1.168/1.173× | 1.144/1.115× | −1.7/−2.5% | 1,556,816 → 1,556,728 B |
| Shared window order | 1.185/1.177× | **0.883/0.926×** | **−25.5/−24.0%** | **5,517,096 → 3,501,176 B** |
| RANGE boundaries | 1.340/1.379× | 1.073/1.124× | −19.4/−19.1% | 2,840,912 → 1,611,728 B |
| Virtual ordered input | 1.750/2.400× | 1.700/1.775× | −2.9/−1.4% | 17,064 → 16,944 B |

The paired C31 window record (`docs/performance/performance-m19-c31-windows.md`) has zero repeated
flags. The virtual query's tiny native latency is variable; its ratio improvement
is not treated as the same percentage reduction in managed work.

The separate 94-query preparation/maintenance confirmation (`benchmarks/results/m19-c31-prepare-confirm-summary.json`)
retains a window-rank preparation regression of **+14.65/+13.90%**, and a
VACUUM INTO ratio flag with mixed managed changes **+10.50/−10.73%**. Its counts
are **7/27/57/77/94**, versus **7/27/58/77/94** before. These observations remain
visible, including the maintenance measurement watch.

C32 (`0d085f8caee18e425ae994f300817607884f97fce1c9f391d272e0ab4456be88`)
removes LINQ enumeration from short column-name comparisons and reuses resolved
column ordinals. The 38-query C29/C32 confirmation (`benchmarks/results/m19-c32-query-confirm-summary.json`)
has zero repeated >10% flags. Window-rank preparation is **1.2702/1.2087×**,
managed **+8.63/+3.75%**, at 6,688 versus 6,560 B/op. The residual cost and loss
of the <1.2 threshold remain. Window-frame execution is **0.9978/1.0266×**,
managed **−14.42/−13.31%**, at 53,656 versus 60,216 B/op. Query-subset counts
are **3/4/9/21/38**, versus **2/5/10/22/38** before.

These are serial subset and supplemental measurements, not a new 448-scenario
result. C31/C32 had focused validation at measurement time; the subsequent full
suite also covers later optimizer-control, partition-pushdown and nested-name
changes. None of the earlier failing or flagged receipts is replaced.


## C33 — whole-window-partition filters and nested FROM labels

Frozen engine `b10dab56ddec09b4fa882bb69aed384ae5952cb6334bb17c5f95c17e82e4256c`
passes full round 202: **101,222 parity passes / 280 documented skips**, and
**4,162 engine passes / 12 platform skips**, with zero failures. The original
`skipscan2` source subsequently qualifies all 24 assertions using that same
engine. New NOT NULL work companions are later work and are not part of this
checkpoint's test counts.

The five supplemental window queries (`docs/performance/performance-m19-c33-windows.md`)
compare C32/C33. Filtering complete identical BINARY window partitions reduces
managed time **82.87/83.05%**, to **1.4857/1.5034× SQLite**, at 385,624 B/op.
The original residual stays above the window, and incompatible partitions,
collations, LIMIT and volatile expressions retain the original path. Indexed
window input measures **1.1095/1.1342×**, shared order **1.0343/0.9268×**, RANGE
**1.1230/1.1086×**, and virtual input **1.7251/1.7501×**. No supplemental query
has a repeated >10% flag; shared-order managed change remains +9.08/−0.16%.

| Population | Start <1 / <1.2 / <1.6 / <2 / <5 | C33 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected, 199 | 16/61/110/155/198 | 15/51/103/150/198 |
| Default common controls, 28 | 5/7/8/8/17 | 6/7/8/9/16 |

These remain separate cumulative subset counts, with both unrounded pairs
required to pass. They do not replace the final 448-scenario population.
The 199 affected cases (`docs/performance/performance-m19-c33-affected-scenarios.md`) flag three
24-index preparation variants, window-rank preparation and sliding-median
preparation against M19-start. The immediately preceding C32/C33
110-case preparation isolation (`benchmarks/results/m19-c33-prepare-confirm-summary.json`)
has no repeated flag: all four 24-index variants are below 1.2×, managed
−4.92% to −11.19%. Window-rank preparation remains **1.2730/1.2573×**,
+4.83/+3.27%, and sliding-median preparation **1.4838/1.4247×**, +3.84/+1.03%.
This isolates the latest batch but does not erase cumulative preparation costs
or the initial flags. The 110-case counts are 11/36/61/80/110 versus
12/29/64/81/110 before.

The 28 common controls (`docs/performance/performance-m19-c33-common-scenarios.md`) have no repeated
point-read, ordinary-write or indexed-write flag. Point lookup is
**4.7119/5.3660×**, managed +0.47/+15.76%; NORMAL batched insertion is
**4.2198/4.7622×**, −2.37/+14.77%. These single-pair increases remain visible.
Indexed updates span **0.8809–1.0728×**, with managed changes −8.82% to +1.70%.
Single-commit NORMAL/FULL writes improve in both observations.

Default-runtime FTS5 changing updates do flag **+28.35/+24.87%**, at
**4.2554/4.9945×**. The identical-C33 control (`benchmarks/results/m19-c33-fts-aa-summary.json`)
has no repeated flag but spans **3.8918/4.9292×** for that workload. The
default confirmation (`benchmarks/results/m19-c33-fts-confirm-summary.json`)
measures **4.7125/4.9256×**, managed **+23.86/+1.80%**; it does not reproduce a
repeated flag. The separate untiered control (`benchmarks/results/m19-c33-fts-untiered-summary.json`)
measures **1.1008/1.0827×**, managed **+1.42/+4.66%**, with no repeated flags.
FTS4 term lookup also had one +96.30% observation in the broad default run;
the confirmation is −0.43/−5.30%. Keep this runtime measurement watch open;
these receipts establish variability, not proof of zero underlying cost.


## C34 — NULL schema proofs and outer-only input gates

Frozen engine `abc0d9206522e7554d636ead9097f87f2adf720b0d3af8ea0bf5adb5d000f55f`
passes full round 210: **101,406 parity tests / 300 named skips**, and **4,162
engine tests / 12 platform skips**, with zero failures. Both original NULL
sources qualify; fourteen real-work failures were corrected before their native
instruction-contract equivalents were admitted.

The first `m19-c34-null` diagnostic is **invalid timing evidence**: two native
empty-result medians were zero at the helper clock's resolution, causing JSON
serialization to fail. Its logs and incomplete manifest remain retained. No
duration floor or infinite ratio is used. The replacement
five supplemental diagnostics (`docs/performance/performance-m19-c34-null-probes.md`) execute 32
correlated probes per query over the same 1,000-row fixture, checking every typed
result/hash. C33/C34 use the same revised harness. These queries are outside the
established 448 and outside the earlier five window diagnostics.

| Supplemental scenario | C33 slowdown × | C34 slowdown × | Managed change % |
|---|---:|---:|---:|
| Direct impossible filter, 32 probes | 2.7249 / 2.1200 | 2.0749 / 2.0249 | −23.85 / −23.58 |
| Derived impossible filter, 32 probes | 2.6249 / 2.5499 | 1.9499 / 1.9999 | −25.71 / −21.57 |
| Impossible LEFT JOIN, 32 probes | 424,375.8668 / 429,483.7099 | 1.5200 / 1.5200 | −99.99964 / −99.99965 |
| Nullable LEFT JOIN, NOT INDEXED | 5,964.7555 / 6,105.8793 | 4,955.7197 / 4,984.3150 | −18.31 / −19.76 |
| Correlated nullable filter | 3,491.6338 / 3,482.8637 | 9.7066 / 9.7464 | −99.7280 / −99.7252 |

The large impossible-join gain removes all 32 million unnecessary candidate
visits. The correlated fixture falls from approximately **10.03 GB to 22.33 MB
allocated per complete query**; its remaining per-outer-row iterator cost is
visible in the ratio. The nullable NOT INDEXED fixture exposes a second genuine
work gap: join costing does not account for the local residual filter and still
chooses a quadratic loop order. A new work-bound regression and costing fix are
required; the improvement above does not close that gap.

| Population | Start <1 / <1.2 / <1.6 / <2 / <5 | C34 <1 / <1.2 / <1.6 / <2 / <5 |
|---|---|---|
| Affected, 199 | 14/56/103/150/199 | 14/56/105/145/197 |
| Default common controls, 28 | 4/7/8/9/16 | 6/7/8/9/17 |

Both unrounded pairs must pass each cumulative threshold. These subset counts
are not the 448-scenario total. The affected controls (`docs/performance/performance-m19-c34-affected-scenarios.md`)
retain one repeated flag against M19-start: window-rank preparation
**1.2504/1.2346×**, managed **+11.76/+10.10%**. This cumulative preparation
watch was already present at C33; a later isolated comparison remains required
if further preparation changes are made.

The common controls (`docs/performance/performance-m19-c34-common-scenarios.md`) have **no repeated
>10% flag**. Point lookup is **4.7887/4.7457×**, managed **+1.28/+0.15%**.
Indexed updates span **0.8866–1.0518×**, changes **−4.17% to +4.39%**.
NORMAL batch insertion is **4.6458/4.2864×**, **+7.96/−3.41%**; FULL is
**4.1081/3.9840×**, **+16.48/+0.80%**. The single-pair FULL increase is
retained. Default FTS5 changing updates remain variable at **4.9723/4.9580×**,
**+22.60/−2.44%**; this does not erase the C33 runtime watch.

## C35 — Residual filter cardinality before nested loops

Frozen engine SHA-256: `f9479b52fad6098f644dd382708fe0c78f01e1124483c38d8dfb26d52b16a638`.
The new NOT INDEXED nullable-join control exposed a costing gap after C34:
unindexed filters paid for a complete scan and also advertised every input row
as output. Following `where.c/whereLoopOutputAdjust`, C35 discounts only output
cardinality for available pure residuals. Physical scan cost remains unchanged;
automatic, virtual and OR paths keep their separate estimates. This lets a
selective unindexed filter run before its join partner.

The red round-212 control scanned **1,001,000 rows**. Both WAL modes now scan
**1,000** for the NULL-only filter and **2,000** for the OR alternative matching
one bound row; changing bindings and a no-match alternative preserve native
typed results. Round 213 passes **115 focused tests**. Full round 214 passes
**101,412 parity tests / 300 explicit skips** and **4,162 engine tests / 12
platform skips**, with zero failures.

The five supplemental probes (`docs/performance/performance-m19-c35-null-probes.md`) compare C34
with C35, independently of the original 448 identities. Nullable unindexed join
execution drops from **4,931.88/4,996.70×** to **3.9916/4.0254× SQLite**,
managed time **−99.922/−99.920%**, allocation **35,425,144 → 97,144 B**.
The fresh confirmation (`docs/performance/performance-m19-c35-null-confirm.md`) reproduces
**4.0980/3.9825×**. The initial tiny derived/impossible-join probes flagged ratio
increases while managed changes were **+1.32/+3.90%** and **−3.95/−7.23%**;
their native denominator changed. Both raw runs remain retained. The confirmation
has no repeated flag. The outer-only correlated control remains **9.42–9.63×**
and **22,325,696 B**: per-probe iterator ownership remains a future target.

| Serial control subset | Baseline <1 / <1.2 / <1.6 / <2 / <5 | C35 <1 / <1.2 / <1.6 / <2 / <5 |
| --- | ---: | ---: |
| Affected families, 199 | 14/62/105/153/199 | 13/56/104/149/197 |
| Default common controls, 28 | 6/7/8/8/17 | 5/7/8/9/15 |

Both unrounded pairs must pass each cumulative threshold. These subsets are
not the 448-scenario denominator. Affected controls (`docs/performance/performance-m19-c35-affected-scenarios.md`)
retain two cumulative M19-start alerts: derived-table preparation
**2.7932/2.7532×**, managed **+12.49/+14.45%**, and window-rank preparation
**1.2229/1.2210×**, **+11.94/+13.34%**. The separate C33→C35 confirmation
(`m19-c35-prepare-confirm`, 82 measurements) has no repeated flag: these two
managed changes are **−1.37/−0.60%** and **−2.38/−0.35%**. Their cumulative
cost remains recorded; the latest fixes do not account for it.

Common controls (`docs/performance/performance-m19-c35-common-scenarios.md`) have no repeated
>10% flag. Point lookup is **4.7974/4.8298×**, managed **+3.66/+0.88%**;
indexed updates span **0.8844–1.0557×**, with changes **−4.32% to +3.22%**.
NORMAL/FULL batch insertion is **4.3097/4.2657×** and **4.2251/3.9548×**.
Scan/aggregate/sort/join execution changes span **−2.51% to +3.19%**.
Default-runtime term probes remain unstable: FTS4 **11.51/2.47×**, FTS5
**14.58/3.43×**, with first-pair managed outliers above +300%; FTS5 changing
updates are **1.87/5.00×**, **−52.00/+25.77%**. These single-pair runtime
outliers remain visible and cannot establish a stable FTS gain or regression.

## C37 — RETURNING, aggregate ownership and quoted-name contracts

Frozen engine SHA-256: `a3e6de8dc30757a8504327b4588b60589bd2ec564d3df01bce5752fdd572c80e`.
C36 is a retained failed checkpoint, not a performance-qualified result. Full
parity round 231 passes **101,697 / 305 named skips**. Its engine run exposed
quoted-name diagnostic formatting and an obsolete immediate-FK RETURNING
expectation. C37 fixes formatting; the corrected interleaving test checks the
deferred contract against native SQLite. Engine round 232 passes **4,163 / 12
platform skips**, and 63 focused parity tests pass. The only production change
after the full parity run is `QuotedName.ToString()`.

Binding now preserves catalog aliases and virtual RETURNING visibility,
aggregate aliases keep their owner without double-stepping shared accumulators,
and immediate foreign keys fail before the first RETURNING row. Test-only
affinity and lifecycle adapters retain the original native assertions. None of
these fixes substitutes a managed golden for the original expectation.

| Serial control subset | Baseline <1 / <1.2 / <1.6 / <2 / <5 | C37 <1 / <1.2 / <1.6 / <2 / <5 |
| --- | ---: | ---: |
| M19-start affected families, 199 | 14/61/107/155/199 | 17/55/104/149/197 |
| M19-start common controls, 28 | 6/7/8/8/16 | 6/6/8/8/16 |
| C35 preparation/query confirmation, 82 | 11/27/52/67/82 | 8/25/48/66/82 |

Both unrounded pairs must pass each cumulative threshold. These subsets are
not the 448-scenario denominator. Affected controls (`docs/performance/performance-m19-c37-affected-scenarios.md`)
retain the cumulative window-rank preparation watch: **1.2477/1.2246×**,
managed **+15.17/+11.19%** against M19-start. The C35→C37 preparation
confirmation has no repeated >10% flag; window-rank changes **+1.87/+4.98%**
and derived-table preparation **+4.59/+5.49%**. The cumulative cost remains open.

Common controls (`docs/performance/performance-m19-c37-common-scenarios.md`) measure point lookup
at **4.7607/4.8167×**, managed **+1.23/+0.05%**. NORMAL/FULL batch insertion
is **4.2659/4.5463×** and **4.0000/4.1716×**, changes **−0.50% to +3.22%**.
Scan/aggregate/sort/join execution changes span **−1.80% to +2.96%**.
One changed-rowid update observation rises **+16.40%**, but the
fresh indexed confirmation (`docs/performance/performance-m19-c37-common-confirm-scenarios.md`)
returns **0.9745/1.0393×**, changes **+1.48/+2.43%**; all seven indexed
controls pass the repeated regression gate.

RTREE remains a performance watch, with all alerts retained. The initial point
lookup flags **5.4864/6.0850×** and managed **+9.28/+22.52%**; the fresh
confirmation instead flags changing updates at **7.1399/7.0300×**,
**+18.01/+24.10%**. The C35→C37 comparison (`docs/performance/performance-m19-c37-rtree-incremental-scenarios.md`)
has no repeated flag, but point lookup still rises **+6.85/+10.19%** and the
second changing-update pair rises **+15.29%**. The
C37 same-binary control (`docs/performance/performance-m19-c37-rtree-aa-scenarios.md`) shows
point timing changes **+10.69/−8.91%** and range **−14.85/+8.11%**, with no
repeated flag. Allocation is unchanged from C35. This supports runtime-history
variation as a contributor, not a blanket no-regression claim or a waiver of
the cumulative RTREE watch. Raw AB/BA runs and native denominators remain saved.

## C38 — HAVING input filtering and correct early WAL writer ownership

C38 freezes `f820676df21a3dd4ba434d29273cd9e43ad089f78f7334e3d4df8e43cd21dbde`
after **101,918 parity passes / 319 explicit skips** and **4,163 engine passes /
12 platform skips**, with zero failures. The initial round-250 implementation
had 24 transaction-rollback failures and was corrected before this freeze; its
failure receipts remain intact. All 29 Python admission controls also pass.

SQLite `havingToWhere` filters constant BINARY group keys before aggregation.
The existing managed query plan now applies the same proof, preserving global
aggregates, non-BINARY groups, volatile calls and correlated ownership. The
four supplemental C37→C38 controls (`docs/performance/performance-m19-c38-having.md`)
use identical full queries, fixtures and result hashes:

| Supplemental scenario | C37 slowdown | C38 slowdown | Managed elapsed change |
| --- | ---: | ---: | ---: |
| Indexed group filter | 10.5834 / 10.2164× | 1.4073 / 1.4869× | −86.46 / −83.86% |
| Expression group filter | 4.2541 / 4.2270× | 2.0341 / 2.1085× | −51.75 / −50.42% |
| Derived aggregate filter | 10.4482 / 10.7442× | 1.4623 / 1.4547× | −86.26 / −86.20% |
| NOCASE group control | 0.8954 / 0.8809× | 0.8944 / 0.9032× | −0.18 / −0.02% |

ATTACH/DETACH binding is performed at preparation and stored only on attachment
commands. Ordinary table mutations reserve the WAL writer before callbacks or
empty input evaluation, as SQLite's `OP_Transaction` does. For single-row paths
without undo, reservation remains distinct from the first storage mutation so
SQL ABORT preserves the surrounding transaction. No FULL synchronization or
undo requirement was weakened.

| Serial comparison against M19-start | Before <1 / <1.2 / <1.6 / <2 / <5 | C38 <1 / <1.2 / <1.6 / <2 / <5 |
| --- | ---: | ---: |
| 199 affected scenarios (`docs/performance/performance-m19-c38-affected-scenarios.md`), untiered | 17 / 58 / 107 / 153 / 198 | 12 / 55 / 103 / 150 / 198 |
| 28 common controls (`docs/performance/performance-m19-c38-common-scenarios.md`), default runtime | 4 / 7 / 8 / 8 / 15 | 5 / 7 / 8 / 8 / 15 |

Neither population has a repeated >10% elapsed-time or ratio flag. This is not
a no-regression claim: affected preparation retains several 5–9% cumulative
increases, and window-rank execution is **1.6260/1.6086×**, managed
**+7.85/+6.86%**. The original per-identity threshold losses remain in the JSON
receipts. These subsets overlap and are not a new 448-scenario qualification.

Common point reads are **4.7866/4.6911×**, managed **+1.56/+0.99%**; batched
NORMAL writes are **4.8403/4.7951×**, **+11.50/+4.61%**; batched FULL writes
are **4.1396/3.9905×**, **+3.87/+1.27%**. All seven indexed-update controls
remain below 1.2× in both observations, but some have smaller repeated timing
increases. A direct C37→C38 control separately checks the new reservation cost.
The common FTS and RTREE measurements still show large runtime-history swings;
the previous alerts remain explicit rather than being erased by this run.

The 13-operation C37→C38 confirmation (`docs/performance/performance-m19-c38-write-incremental-scenarios.md`)
also has no repeated >10% flag. Point reads change **−0.15/+1.05%**. Indexed
updates span **−2.32% to +4.36%**, with all seven still below 1.2× in both
observations. Batched writes retain small increases: NORMAL **+6.25/+2.26%**
and FULL **+3.12/+2.23%**. The additional reservation/enlistment work remains
an optimization target; correctness requires early writer ownership. Counts
are **5/7/8/9/12 before → 4/7/8/8/12 after**, out of 13. The NORMAL single-commit
case crosses 2× in one ratio even though managed elapsed improves in both
observations; its native denominator and lost threshold pass remain recorded.

## C39: correlated automatic indexes and writer reservation

C39 freezes `3ab2d0d9c574b441e598cde26e4dfac6d4a1aafd35451cb0b6bbbe773c3ffb16`
after **101,938 parity passes / 319 skips** and **4,163 engine passes / 12 skips**,
with zero failures. The initial full round 259 had 145 failures, chiefly a
runtime DML key-binding fallback; round 260 corrects them. Failed receipts remain.

The two supplemental correlated-query fixtures (`docs/performance/performance-m19-c39-autoindex.md`)
compare C38 with C39 using the same SQL, full input and hashes. Execution-owned
automatic indexes reduce repeated independent derived-input work, following
SQLite's `constructAutomaticIndex` / `OP_Once` lifetime.

| Scenario | C38 slowdown | C39 slowdown | Managed change |
| --- | ---: | ---: | ---: |
| 2,000 input rows, 64 probes, normal budget | 27.719 / 23.837× | 2.738 / 2.711× | −90.4 / −89.2% |
| Same SQL, 1 KiB managed query budget | 27.906 / 25.098× | 30.880 / 28.306× | +12.2 / +19.8% |

The spill regression is **open**, not waived. Its first result moves from about
0.2 ms to 12.4–12.8 ms while the temporary index is built. A 4 KiB dirty page
cannot fit the 512-byte undo allocation, forcing write-through insertion.
Smaller temporary pages within the existing budget are being tested. Native's
allocator high-water is about 409 KiB in this fixture; the 1 KiB setting controls
managed query stores, not a matched native total-memory cap. Both complete
queries remain measured, and this diagnostic stays outside the 448 identities.

| Serial population | Before <1 / <1.2 / <1.6 / <2 / <5 | C39 <1 / <1.2 / <1.6 / <2 / <5 |
| --- | ---: | ---: |
| 199 affected scenarios (`docs/performance/performance-m19-c39-affected-scenarios.md`), M19-start baseline | 13 / 54 / 109 / 151 / 199 | 13 / 53 / 99 / 146 / 196 |
| 28 common controls (`docs/performance/performance-m19-c39-common-scenarios.md`), M19-start baseline | 5 / 7 / 8 / 8 / 17 | 4 / 7 / 8 / 9 / 15 |
| 13 read/write controls (`docs/performance/performance-m19-c39-write-incremental-scenarios.md`), C38 baseline | 4 / 7 / 8 / 9 / 12 | 4 / 7 / 8 / 8 / 12 |
| 138 preparation/maintenance confirmation scenarios (`docs/performance/performance-m19-c39-incremental-confirm-scenarios.md`), C38 baseline | 7 / 16 / 45 / 88 / 136 | 7 / 16 / 44 / 83 / 135 |

Both paired unrounded ratios must meet each cumulative threshold. These
overlapping subsets do not constitute a fresh 448-scenario run.

The common controls have no repeated >10% flags. Point reads are
**4.703/4.742×**, managed **−0.3/+3.2%** against M19-start. All seven indexed
updates remain below 1.2× in both observations. Batched NORMAL/FULL timings
retain individual increases; the direct C38 comparison after removing duplicate
pager entry shows NORMAL **−5.9/−0.1%** and FULL **+4.8/−0.4%**. This is not a
claim that all write overhead has disappeared.

The 199-case cumulative run flags preparation for aggregate/full join/covering
range/expression index/OR-IN/CTE/window queries, several built-ins, and backup.
The immediate C38→C39 confirmation removes the repeated >10% preparation flags,
but retains the original observations and threshold losses. Same-page-size
backup remains flagged (**+53.0/+12.0%**, **1.775/0.538×** in that confirmation),
with substantially varying native disk times. Its attribution remains open;
the unchanged backup implementation alone does not dismiss a measured flag.

## C40: view contracts and bounded automatic-index spill

C40 freezes `02b488295413e288b53b2cb79c4d7132507e8e5524a84362e7bcddc84a8faa1e`
after **102,083 parity passes / 319 skips** and **4,167 engine passes / 12
platform skips**, with zero failures. It preserves missing expression affinity
through views/derived inputs and corrects view limits, settings and schema
diagnostics. Temporary lookup pages scale within the existing memory budget;
budgets of 8 KiB or more keep the prior 4 KiB page size.

The two supplemental automatic-index controls (`docs/performance/performance-m19-c40-autoindex.md`)
compare C39 directly. The 1 KiB spill case improves managed time **73.1/74.3%**,
from **29.793/30.364×** to **7.079/7.866×**. First-row latency falls from
**12.1972/12.2792 ms** to **1.4621/1.3976 ms**. Sampled retained heap falls from
34,736 to 32,464 bytes; allocated bytes increase from 10,383,376 to 10,432,512.
The ordinary-memory case is **2.778/2.716×**, with managed changes
**+19.6/+2.5%**. Its first-pair increase is retained, not averaged away.
Compared with the preserved C38 no-index measurements (about 14–15 ms for the
spill workload), the corrected total managed times are about 4 ms; this closes
the C39 spill regression without relaxing the query budget or durability.

| Serial population | Before <1 / <1.2 / <1.6 / <2 / <5 | Current <1 / <1.2 / <1.6 / <2 / <5 |
| --- | ---: | ---: |
| 199 affected scenarios (`docs/performance/performance-m19-c40-affected-scenarios.md`), M19-start → C40 | 13 / 55 / 102 / 154 / 199 | 13 / 44 / 100 / 147 / 197 |
| 28 common controls (`docs/performance/performance-m19-c40-common-scenarios.md`), M19-start → C40 | 5 / 7 / 8 / 9 / 15 | 5 / 7 / 8 / 8 / 14 |
| 12 unchanged-engine maintenance controls (`docs/performance/performance-m19-c39-backup-aa-scenarios.md`), C39 → C39 | 1 / 3 / 8 / 12 / 12 | 0 / 3 / 8 / 11 / 12 |

These are cumulative counts requiring both unrounded ratios; the overlapping
subsets and unchanged-engine diagnostic do not replace a 448-scenario run.
All seven indexed-write controls stay below **1.2×**. Point reads measure
**4.777/4.856×**, managed **−1.4/+2.1%**. NORMAL batch writes are
**4.654/5.388×**, **+2.1/+14.8%**; FULL batch writes **4.031/4.531×**,
**+5.2/+3.0%**. NORMAL single commits lose the 2× threshold at **2.055/2.002×**;
FULL single commits remain **1.282/1.308×**. No repeated >10% managed-time loss
appears in those protected point/write controls, but individual increases and
threshold losses remain explicit.

The affected run retains repeated managed-time flags for `window_rank/prepare`
(**+10.2/+12.0%**) and `json_window/prepare` (**+12.9/+10.3%**), plus ratio flags
for aliased-expression preparation, OR/IN preparation and grouped percentiles.
The common run adds a repeated `join/prepare` flag (**+10.4/+10.8%**,
**19.905/19.961×**); these cumulative preparation costs still need attribution.
FTS default-runtime histories continue to alternate between fast and slow
observations, so a clean average would be misleading.

The unchanged C39 backup control measures **+1.0/+1.3%**, **1.092/1.158×**.
C40's fresh M19-start comparison is **−16.4/+9.1%**, **1.133/1.037×**. The
earlier backup alert is not reproduced by these controls; disk timing remains
variable and its original receipts are preserved. The same unchanged-engine
run flags `generated_transfer_no_index` (**+15.7/+32.5%**); the C40 comparison
is **−0.8/−14.3%**, **1.311/1.286×**. This is evidence of run/GC variability,
not a license to discard future transfer regressions.

### C41 — schema/default fixes, incremental performance (rounds 270/271)

C41 (`e461f2dbe86cc0992aefe96930a0e0552860efd543526e76af22e98596148650`)
passes 102,283 parity tests / 319 skips and 4,167 engine tests / 12 platform skips.
199 affected scenarios (`docs/performance/performance-m19-c41-affected-incremental-scenarios.md`)
and 28 common controls (`docs/performance/performance-m19-c41-common-incremental-scenarios.md`)
compare frozen C40/C41 engines in two reversed pairs. Both have **zero repeated
>10% time or slowdown alerts**. This incremental result does not erase C40's
retained cumulative join/window preparation alerts against M19-start.

Cumulative thresholds (<1 / <1.2 / <1.6 / <2 / <5), requiring both unrounded
ratios, are **13/53/99/150/197 → 12/54/103/149/197** out of 199 and
**4/7/8/9/15 → 4/7/8/8/15** out of 28. These subsets are not the 448-scenario
final population. In particular NORMAL single commits crossed the 2× boundary
in one run; that loss remains in the count.

| Common operation | C41 slowdown pair | Managed time change vs C40 |
| --- | ---: | ---: |
| Prepared primary-key lookup | 4.7001 / 4.7349× | +0.39 / +2.28% |
| NORMAL batched insert | 4.9182 / 4.7949× | +1.40 / +11.30% |
| FULL batched insert | 4.3639 / 3.9484× | +1.33 / +3.79% |
| NORMAL single commit | 2.0261 / 1.9061× | +21.42 / −5.61% |
| FULL single commit | 1.4688 / 1.3987× | +8.14 / +2.06% |
| Join preparation | 19.1368 / 19.4235× | +0.54 / +0.27% |
| Join execution | 12.9966 / 13.4129× | +0.92 / −0.83% |

All seven indexed-write controls remain below 1.05× in both runs. Individual
one-pair increases above 10% are preserved; they are not repeated regressions
under the established gate. Source receipts, metadata checks and raw time pairs
remain in `m19-c41-affected-incremental-*` and `m19-c41-common-incremental-*`.

### C42 — trigger/FK and active-DROP boundaries (rounds 287/288/290/292)

C42 (`21762e318d10b1b895cd7efcada4be0768bf8f96fa839f93ad7320dab2f56a94`)
passes **102,496 parity tests / 319 skips** and **4,167 engine tests / 12 platform
skips**. It follows native local-trigger order, protects roots owned by suspended
RETURNING statements, exempts only the active virtual-table destruction scope,
and binds/executes FK work for the relevant insert/update/drop boundary.

The 199 affected scenarios (`docs/performance/performance-m19-c42-affected-incremental-scenarios.md`)
and 28 common controls (`docs/performance/performance-m19-c42-common-incremental-scenarios.md`)
compare frozen C41/C42 engines in two reversed pairs. No builds or tests overlap
the measurements. Cumulative counts require **both unrounded ratios**:

| Population | Engine | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 199 affected | C41 | 14 | 50 | 102 | 147 | 197 |
| 199 affected | C42 | 13 | 51 | 102 | 150 | 197 |
| 28 common | C41 | 3 | 7 | 8 | 8 | 13 |
| 28 common | C42 | 3 | 7 | 8 | 8 | 16 |

These overlapping subsets are not a new 448-scenario result. Preparation,
queries, built-ins, scalar functions and both DML families have no repeated
>10% managed-time or ratio alert in this incremental comparison. The common
controls also have no repeated alert; C40's cumulative preparation flags remain
open rather than being erased by this newer incremental comparison.

| Common operation | C42 slowdown pair | Managed time change vs C41 |
| --- | ---: | ---: |
| Prepared primary-key lookup | 4.7156 / 4.6893× | −0.95 / −1.71% |
| NORMAL batched insert | 4.6248 / 4.9640× | −17.58 / −0.76% |
| FULL batched insert | 4.5539 / 4.1978× | −17.35 / +0.15% |
| NORMAL single commit | 2.0788 / 2.0201× | +9.45 / −8.62% |
| FULL single commit | 1.5476 / 1.4703× | +10.40 / +2.45% |
| Join preparation | 19.8206 / 19.6664× | +3.19 / −1.34% |
| Join execution | 12.9466 / 12.7871× | +13.98 / −1.31% |

All seven indexed-write controls remain below **1.077×** in both runs. The
individual one-pair increases above 10% remain visible. Default-runtime FTS
samples again switch between fast and slow timings; their larger apparent
improvements are not attributed to this change.

Maintenance required follow-up. The initial VACUUM INTO 4096 result flags
managed time **+30.86/+25.78%**, at **2.350/1.615×**. The isolated
C41/C42 repeat (`docs/performance/performance-m19-c42-maintenance-confirmation-scenarios.md`)
does not reproduce it: **+2.9/+0.8%**, **1.756/1.629×**. The initial generated
transfer without an index flags ratios **+18.36/+25.34%**, while managed time is
**+9.12/−5.16%**; the repeat is **−12.5/+7.5%**, **0.905/1.231×**. Allocations
remain identical across candidates for both fixtures.

That repeat instead flags same-page backup ratios (**+13.26/+26.06%**, managed
**+7.31/+18.97%**). The subsequent
C42/C42 control (`docs/performance/performance-m19-c42-maintenance-aa-scenarios.md`) has no repeated
alerts: backup managed time **+0.1/−3.4%**, **1.107/1.049×**. Its unchanged-engine
generated-transfer timings vary **−14.7/−6.2%**, and native VACUUM times range
from 1.762 to 2.537 ms. The code review finds no changed backup or VACUUM copy
loop; these receipts do not establish a reproducible C42 regression. Backup,
VACUUM and transfer remain on the watchlist, and every original alert/report is
retained. None is replaced by the better repeat.

### C43 — schema/parser and outer-join boundaries

C43 freezes `cc6d72065fd2a053ab72a3f3bd459fbe5c26a165e687a36fdb4db29e29a873c5`
after the owning-schema correction. Full engine303 passes 4,167/12; full
parity303's 118 failed owners all arise from one attached-index ALTER defect.
The correction passes 125 focused controls and every original in the 17-source
ALTER/schema/FK confirmation (2,176 retained, 27 reviewed exclusions). The
failed full receipt remains available; these figures are not a new full pass.

The C42/C43 affected comparison (`docs/performance/performance-m19-c43-affected-incremental-scenarios.md`)
contains **199 scenarios / 28 raw reports**, using identical frozen harnesses
and native binaries, serial AB/BA ordering. There are **no repeated >10% alerts**
in managed time or slowdown ratio. Cumulative counts requiring both unrounded
pairs below each threshold are:

| Subset | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---:|---:|---:|---:|---:|
| C42 affected | 12 | 51 | 103 | 149 | 197 |
| C43 affected | 13 | 51 | 100 | 151 | 198 |

These subset counts are not the 448-scenario gate, and threshold movement alone
is not evidence of a causal improvement. The common watchlist is measured
separately. Prior cumulative preparation alerts and maintenance variance remain
open for their existing follow-up; this incremental check does not erase them.

The C43 common check (`docs/performance/performance-m19-c43-common-incremental-scenarios.md`)
contains **28 controls / 32 raw reports**, with **zero repeated alerts**.
C42 and C43 both have cumulative **3 / 7 / 8 / 9 / 15** below
**1 / 1.2 / 1.6 / 2 / 5×**, respectively. This supplemental population is not
added to the affected subset or to the 448.

| Protected control | C43 / SQLite, pair 1 / 2 | Managed change vs C42 |
|---|---:|---:|
| Prepared point read | 4.8725 / 4.7202× | +0.44 / +0.04% |
| NORMAL batch insert | 4.7398 / 4.5871× | +1.49 / +0.42% |
| FULL batch insert | 4.1100 / 4.0337× | +14.24 / −1.54% |
| NORMAL single commit | 1.9584 / 1.9962× | +9.54 / +0.53% |
| FULL single commit | 1.5430 / 1.3566× | +8.94 / +1.48% |
| Join preparation | 19.5553 / 19.7381× | −0.37 / +0.70% |
| Join execution | 13.3364 / 13.0584× | −0.68 / +0.28% |

All seven indexed-write controls remain below **1.07×** in both pairs.
The one-pair FULL batch increase is retained; no repeated threshold is crossed.
FTS/RTREE and I/O timings still vary, and no causal speedup is attributed to
unchanged extension code. The high point-read, batch-write and join ratios
remain existing optimization targets.

### C44/C45 — REAL storage, VACUUM validation and allocation control

C44 freezes `db4c007b9c7c1da008ecb3572cb0048150bf0c4f75e7b93fac33cdd7688d4556`.
The complete parity319 run passes **103,821 tests / 330 skips**. Stored
REAL-affinity fields now use SQLite's compact integer serials where applicable;
generic records and BLOB/ANY values retain their original REAL bits. C45
(`8e32c59af74bcfcaf2153efbcd86450256def76b5e4187b7ee4ed3b0dc4e01cb`)
adds VACUUM schema syntax validation and correct output-file error precedence.
Replacing the new index-affinity LINQ pipeline with direct array construction
saves **640 bytes** per indexed generated-transfer sample; its retained metadata
field still costs 16 bytes compared with C43.

The following are serial, frozen, reversed-pair subsets. Counts require both
unrounded ratios below the threshold; overlapping subsets must not be added or
reported as a new 448-scenario sweep.

| Comparison / population | Candidate | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---|---:|---:|---:|---:|---:|
| Initial affected, 268 (`docs/performance/performance-m19-c44-affected-incremental-scenarios.md`) | C43 | 49 | 110 | 171 | 217 | 266 |
| Same | C44 | 45 | 106 | 170 | 219 | 265 |
| Codec/maintenance repeat, 81 (`docs/performance/performance-m19-c44-codec-maintenance-confirmation-scenarios.md`) | C43 | 35 | 60 | 73 | 78 | 81 |
| Same | C44 | 35 | 58 | 74 | 80 | 81 |
| Codec/maintenance follow-up, 81 (`docs/performance/performance-m19-c45-codec-maintenance-confirmation-scenarios.md`) | C43 | 35 | 57 | 74 | 78 | 81 |
| Same | C45 | 35 | 60 | 74 | 78 | 81 |
| Common follow-up, 28 (`docs/performance/performance-m19-c45-common-confirmation-scenarios.md`) | C43 | 4 | 7 | 8 | 8 | 14 |
| Same | C45 | 3 | 6 | 8 | 8 | 17 |

The initial C44 check flags wide numeric encoding, declared integer affinity
and two generated-transfer fixtures. Those alerts do not repeat in both pairs
of the first confirmation. That confirmation instead finds a reproducible
alternating-NULL wide-encoding increase: **1.0384/1.1388× → 1.2253/1.3465×**,
managed time **+18.62/+16.49%**. C45 still has **1.2924/1.3404×**, managed
**+8.22/+10.48%** against its paired C43 samples. This remains an open watchpoint;
the absence of a repeated >10% C45 alert does not close it.

JIT diagnostics preserve the unchanged hot numeric writer and identify small
outer encoding-call register/stack differences. They do not prove a root cause.
The identical-C44 control (`docs/performance/performance-m19-c44-identical-codec-control-scenarios.md`)
also varies substantially: alternating-NULL ratios span **1.0193–1.3791×**, and
unchanged declared numeric-affinity encoding produces a repeated >10% alert.
All original receipts remain retained. No codec speedup is attributed to the
C45 allocation change, which does not change the generic codec source.

| Common operation | C45 / SQLite, pair 1 / 2 | Managed change vs paired C43 |
|---|---:|---:|
| Prepared point read | 4.7934 / 4.8383× | −3.32 / +0.84% |
| NORMAL batch insert | 4.5272 / 4.5088× | −20.29 / +1.95% |
| FULL batch insert | 3.9877 / 4.1736× | −16.55 / −0.69% |
| NORMAL single commit | 2.0509 / 1.9972× | +2.91 / −10.84% |
| FULL single commit | 1.4098 / 1.3700× | +2.43 / −1.40% |
| Join preparation | 19.7902 / 19.5093× | +0.29 / +13.09% |
| Join execution | 12.9179 / 13.1261× | −0.84 / +1.53% |

The C45 common check has no repeated >10% alert, but the NORMAL changed-rowid
indexed update loses the two-pair <1.2× gate: **1.0629/1.2568×**, managed time
**+2.73/+18.39%**. Retain it for confirmation; the other six indexed-write
controls remain below **1.046×** in both pairs. The earlier cumulative C40
preparation alerts also remain open. Incremental stability does not erase them.

C45 VACUUM INTO ratios are **1.7342/1.6793×** (4KiB) and **1.8228/1.8892×**
(1KiB). Schema validation adds 10,304 allocated bytes to each fixture; neither
has a repeated >10% time alert. Indexed generated transfer is
**1.2995/1.1756×**, with **7,369,832 bytes** allocated. These measurements retain
the correctness cost of validating stored schema SQL before mutation.

## C46 confirmation — rounds 348–352

C46 (`5b6454b57bc0638b489f3bf8fdb9e58b35e566503bba5c8dd61c88c37b272d4b`)
passes full Release engine validation (4,167 tests, 12 platform skips) and the
frozen parity suite (104,134 passes, 333 documented skips). No production or
admission input changed during the full parity run.

| Population and paired baseline | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| 199 affected, C45 baseline | 13 | 52 | 100 | 150 | 197 |
| 199 affected, C46 | 11 | 53 | 103 | 148 | 197 |
| 28 common, C43 baseline | 3 | 6 | 8 | 8 | 15 |
| 28 common, C46 | 3 | 7 | 8 | 8 | 14 |
| 69 codecs, C43 baseline | 34 | 55 | 67 | 67 | 69 |
| 69 codecs, C46 | 36 | 58 | 66 | 68 | 69 |

These are separate overlapping populations, not a new 448-scenario result.
Counts require both unrounded pairs to pass. None reports a repeated >10%
managed-time or slowdown regression. All seven indexed-write controls pass
1.2×; the maximum is **1.0627×**. Retain expression-index execute
(+5.96/+13.71%) and RTREE range (+8.44/+11.96%) as >5% watchpoints.
Default FTS histories remain variable, with large one-pair excursions; absence
of a repeated alert is not evidence that those costs disappeared.

The alternating-NULL wide encoding confirmation is **1.2461/1.0361×**, versus
matched C43 **1.0895/1.2450×**; managed changes **+16.83/−18.61%**. The earlier
C44/C45 histories remain in this report. This run does not repeat their alert
and does not establish a codec speedup or a causal explanation for the variation.
Raw receipts and complete identities: `m19-c46-affected-incremental`,
`m19-c46-common-confirmation`, `m19-c46-codec-confirmation` under
`benchmarks/results/`; source archives remain under `artifacts/performance/`.

## C47 CHECK and callback-window checkpoint (372–373)

Frozen C47 (`73e3b7deaab4f54a54b9dbc3540829422eab1f6b3822868fc1431e19542b57d2`)
is compared with C46 using identical frozen harnesses and two reversed pairs.
Both full Release suites pass (4,263 engine / 104,195 parity tests), but the
performance checkpoint has an unresolved ranking regression.

| Population | C46 cumulative <1 / <1.2 / <1.6 / <2 / <5 | C47 cumulative <1 / <1.2 / <1.6 / <2 / <5 |
| --- | --- | --- |
| 199 affected scenarios | 12 / 48 / 100 / 147 / 197 | 12 / 52 / 101 / 151 / 197 |
| 28 common controls | 3 / 7 / 8 / 8 / 15 | 3 / 7 / 8 / 8 / 15 |

These are separate, overlapping subsets, not a new 448-scenario result.
`window_rank / execute` repeats a **+11.56/+27.52%** managed-time regression:
**1.6701/1.8685×** versus matched C46 **1.5008/1.4906×**. The plan and result
checksums are unchanged; allocation increases from 1,246,232 to 1,259,800 bytes
per execution. The resumable partition evaluator added by callback correctness
work is the next isolation target. This alert is not waived by aggregate counts.

The 28 common controls have no repeated >10% flag. Repeated >5% watchpoints are
FTS4 changing updates (**+20.82/+5.77%**, **4.9453/5.0426×**) and FTS5 changing
updates (**+5.13/+12.02%**, **5.3950/4.8743×**). Generated transfer into a nonempty
table is another affected-family watchpoint (**+10.62/+5.21%**, **1.1168/1.2428×**).
Keep these default-runtime observations alongside earlier variable FTS histories.
Full measured times, allocations, ratios and identities are in
affected scenarios (`docs/performance/performance-m19-c47-affected-incremental-scenarios.md`) and
common controls (`docs/performance/performance-m19-c47-common-incremental-scenarios.md`).

## C48 ranking regression resolved (375–377)

The isolated 64× execution-scale control confirmed C47's overhead against C46:
**+12.52/+10.14%** managed time, **1.5520/1.5538×** native slowdown, with the
same plan and rows (`m19-c47-rank-isolation-manifest.json`). The built-in
in-memory `row_number()` path now annotates rows with a direct counter loop,
matching `window.c/row_numberStepFunc`. Streamed row numbers use a small dedicated
iterator; custom callbacks retain the resumable frame evaluator and its error,
LIMIT, inverse, peer and cleanup contracts.

Frozen C48 is `b7b0e39f342599ab3dbddd3232c0ea7aba6339e2f18a6676914cd1821313f732`.
All 4,263 engine tests (12 platform skips) and 128 focused window/adapter tests
pass. In the complete 38-scenario query-family confirmation against C46,
`window_rank / execute` is **1.4977/1.5020×**, with managed time
**+0.06/−0.32%**; allocation returns to **1,246,232 B/execution**, exactly the
C46 level. No query scenario has a repeated >10% flag. Cumulative
**<1 / <1.2 / <1.6 / <2 / <5** counts are **3/4/9/21/38 → 3/5/11/21/38**.
This resolves the measured C47 regression, not the remaining cost above 1.2×.
The full query report (`docs/performance/performance-m19-c48-query-confirmation-scenarios.md`)
preserves preparation and execution separately. The covering-scan work starts
after this frozen checkpoint and requires its own validation.

## C49 covering-scan regressions retained for correction (382–383)

C49 (`dfd879d7aa2704860eb7a1608aae99ec1444bada695d1ab7d623509600b19793`)
passes the covering correctness checkpoint, but its performance is **not
accepted**. Routing a formerly direct scan through the general query executor
adds row/frame ownership and removes reusable registers. Preparation also runs
the general planner for indexed tables whose projection cannot be covered.

| Population | Baseline cumulative <1 / <1.2 / <1.6 / <2 / <5 | C49 cumulative <1 / <1.2 / <1.6 / <2 / <5 |
| --- | --- | --- |
| 199 affected, C48 baseline | 12 / 47 / 100 / 151 / 197 | 11 / 46 / 98 / 134 / 197 |
| 28 common, C46 baseline | 3 / 7 / 8 / 9 / 14 | 2 / 6 / 8 / 9 / 14 |

The affected report has **32 repeated >10% alerts**; common controls have two,
both scan phases. Original scan execution changes from **0.7247/0.7506×** to
**1.3716/1.3251×** (**+81.58/+76.13%** managed time); preparation changes
**+54.85/+60.75%**. Allocation rises from zero to **248,664 B/execution**.
Several date/JSON/math projections also move to the general covering executor;
even unchanged table-scan plans pay unnecessary planning allocation. Every
individual alert remains in the affected report (`docs/performance/performance-m19-c49-affected-incremental-scenarios.md`).

Point reads and indexed writes have no repeated >10% flag in the
common confirmation (`docs/performance/performance-m19-c49-common-confirmation-scenarios.md`).
Prepared primary-key reads are **4.7543/4.7002×**, with managed changes
**−0.72/+1.00%**. The changed-rowid write has a retained one-pair excursion
**+15.31/+1.09%** (**1.2074/1.0636×**). C47's repeated FTS update watchpoints do
not repeat here: FTS4 **−1.02/+5.93%**, FTS5 **−3.31/+5.99%**. This is not a
claim that all observations improved. The next candidate binds covering indexes
to the existing direct scan/register executor and checks coverage before invoking
the planner; it must pass correctness and paired measurements before acceptance.

## C50 direct covering execution checkpoint (384–386)

Frozen C50 (`9c96a12db7d2c7796264897a904c388894321b78c20aece2762457db08cf00d8`)
binds an index cursor to the existing reusable projection registers. Complete
owned keys restore cursors after intervening writes; reverse scans, duplicate
REAL keys, overflow payloads and resets have differential tests. The full engine
suite passes 4,263 tests with 12 platform skips; 101 focused tests pass.

Against C48, scan execution is **0.7822/0.7317×**, with managed time
**+2.04/+2.18%** and allocation restored to **zero bytes per execution**.
Preparation remains open: **2.3303/2.2759×**, **+46.91/+46.23%**, and
2,376 → 3,464 bytes. Ten repeated >10% flags remain, mostly preparation of
covering projections. Those still run the general access planner and allocate
an extra binding and projection mapping; C51 targets this avoidable work.

The 199 affected scenarios have cumulative **<1 / <1.2 / <1.6 / <2 / <5**
counts **12/50/101/148/197 → 11/51/102/142/198**, requiring both unrounded
pairs. These are a subset, not a new 448-scenario result. The
complete checkpoint (`docs/performance/performance-m19-c50-affected-confirmation-scenarios.md`)
retains every timing, allocation and flag. This candidate has not yet passed the
preparation performance gate or a new common-control confirmation.

## C51 preparation isolation (388–391)

The small covering-scan planner and allocation-free index-column mapping reduce
scan preparation allocation to **2,488 B** (C48: 2,376; C50: 3,464), while retaining
zero execution allocation. Frozen C51 is
`f7373721d877f88918578bfc66f3e1cd18a2b9b583b94ad2c2d2d579244d0947`;
4,263 engine tests and 102 focused tests pass. It is not yet accepted as the
covering preparation fix: scan preparation remains **1.8392/1.8960×**, with
managed changes **+32.61/+19.96%** against C48. Scan execution is
**0.7590/0.7371×**, **+16.15/−0.71%** (ratio changes +1.70/+2.22%).

The 199-scenario confirmation records eight repeated alerts: scan prepare,
join prepare, left-join prepare/execute, expression-index prepare, and
date-format/date-difference/JSON5 prepare. Unchanged general paths still need
confirmation; their flags are retained rather than attributed to noise.
Cumulative **<1 / <1.2 / <1.6 / <2 / <5** counts are
**12/50/100/151/197 → 13/53/102/147/197**. The
full report (`docs/performance/performance-m19-c51-affected-confirmation-scenarios.md`) records all
observations. C52 stores only query-independent index widths/estimates/layouts
in the existing resolved-schema lifetime, matching SQLite's schema metadata;
schema and ANALYZE changes must invalidate these facts before reuse.

## C52 covering preparation recovered (392–397)

Frozen C52 (`a897644c826ef6e32e3247719aebb875f910307d7e7538c6a960a7ca55039aad`)
passes 4,263 engine tests and 102 focused tests. The resolved-schema cache holds
only index layouts, widths and row/cost estimates; no query decisions or results
are cached. Refresh and ANALYZE discard it with the resolved table.

In the untiered 199-scenario affected suite, scan preparation is
**1.6122/1.6003×**, **+2.22/+2.11%** managed time against C48. Allocation is
**2,384 B/prepare** versus 2,376; execution stays at **zero B**, with
**0.7921/0.7771×** slowdown and managed changes **−0.33/+8.31%**.
Date-format, date-difference and JSON5 preparation no longer repeat their alerts.
C51's general-query alerts also do not repeat. The complete
affected report (`docs/performance/performance-m19-c52-affected-confirmation-scenarios.md`) has
cumulative **<1 / <1.2 / <1.6 / <2 / <5** counts
**13/48/99/150/197 → 14/50/102/149/196**.

Two generated-transfer flags remain in that report. A fresh unchanged
12-scenario maintenance confirmation (`docs/performance/performance-m19-c52-maintenance-confirmation-scenarios.md`)
has no repeated >10% flags: stored transfer is **1.2667/1.0943×**,
**−5.32/−4.28%** managed time; small-page transfer is **1.2892/1.3515×**,
**+1.09/−3.80%**. Baseline allocation differs by only 16 B/operation for the two
resolved table objects; neither history establishes a transfer speedup or a
causal explanation for the earlier variation. Both receipts remain available.

The default-runtime 28 common controls (`docs/performance/performance-m19-c52-common-confirmation-scenarios.md`)
against C46 have no repeated >10% flags. Their counts are
**3/7/8/8/16 → 3/6/8/8/16**. Prepared primary-key reads are **4.8811/4.6322×**,
**+3.12/−1.06%** managed time. Six indexed-write controls pass 1.2× in both pairs;
changed-rowid update retains a one-pair excursion **1.2278/1.0454×**,
**+16.96/+1.52%**. Default-runtime scan execution is **2.0799/2.6336×**,
**−26.35/−26.67%**. These common-runtime measurements are distinct from the
untiered affected suite; none of these overlapping subsets replaces the 448.

## C53 partial-index planning and TEMP lookup (398–415)

Frozen C53 (`6578ed53d8d15a9309a0c221a7c5e754be3fae5f579087c1c43e26e90f36fbcd`)
passes 4,263 engine tests (12 platform skips) and 45 focused tests. All 117
original `index6`/`index7` assertions pass and are admitted. The planner now
retains partial-index membership proofs, uses SQLite's small-index seek cost
and missing-statistics estimates, and prevents a full scan from undercutting a
proven bounded access path solely because of inconsistent cardinality estimates.
Conditional TEMP object drops initialize the TEMP schema before lookup.

The 199 affected controls (`docs/performance/performance-m19-c53-affected-incremental-scenarios.md`)
against C52 have no repeated >10% alerts. Cumulative **<1 / <1.2 / <1.6 / <2 / <5**
counts are **12/51/103/149/197 → 13/51/102/146/197**. Scan preparation is
**1.5685/1.6240×** (managed changes −2.01/+1.64%); execution is
**0.7607/0.7986×** (+3.56/+6.31%). Partial-index execution is
**2.0705/2.0810×** (−2.80/−0.48%). Window rank retains a preparation watchpoint
+5.55/+15.20% and an execution excursion +2.14/+11.65%.

The default-runtime 28 common controls (`docs/performance/performance-m19-c53-common-incremental-scenarios.md`)
record counts **3/7/8/8/14 → 3/7/8/8/15**. Point reads are
**4.8737/4.7936×**, +0.33/+0.26% managed time. All seven indexed-write controls
are below 1.2× in both pairs. Single-insert NORMAL retains +5.83/+6.05% as a
watchpoint. FTS4 term searches raise a repeated alert, **+86.22/+95.08%**,
at **4.9706/5.5077×**, with unchanged 5,459.072 B/operation. This alert remains
part of the evidence, not an accepted speedup or a discarded sample.

A fresh default-runtime FTS confirmation (`docs/performance/performance-m19-c53-fts-confirmation-scenarios.md`)
shows large within-process transitions on both versions: C52 term medians
21.89/23.87 ms; C53 17.95/48.94 ms, with later C53 samples near 11–14 ms.
No alert repeats in both pairs, but that does not establish steady-state parity.
An unchanged untiered FTS control (`docs/performance/performance-m19-c53-fts-untiered-scenarios.md`)
then records FTS4 term **1.8346/1.8085×**, −0.84/−0.59% managed time; FTS5 term
**2.4328/2.4469×**, −2.89/−1.31%. Changing updates are FTS4
**0.9976/0.9753×**, +1.15/+0.45%, and FTS5 **1.1115/1.1008×**, −0.63/−0.77%.
There are no repeated untiered regressions. The evidence points to tiering and
warm-up sensitivity in the default process, rather than a steady-state FTS
regression from the partial-index change; it does not excuse the default-runtime
latency. Both runtime profiles and all original samples remain separately
reported. These overlapping subsets are not a new 448-scenario measurement.

## C54 generated-expression recovery and guarded OR access (426–446)

Frozen C54 (`d522db337b3ec0e1d62bbed6455d587d730d2cd9d338aaf113a980f5a41aeba4`)
passes all 4,263 engine tests, with 12 platform skips. Original `gencol1`,
`whereF` and `whereI` now have complete admitted populations. A guarded OR join
drops from **8,021 to 25 actual progress callbacks** on the original fixture;
the unguarded 4,000-result control stays at 12,017. This work count is not a
wall-clock slowdown ratio. Recovery changes affect only stored generated-column
binding under `writable_schema`; ordinary CREATE remains strict.

The 199 affected controls (`docs/performance/performance-m19-c54-affected-incremental-scenarios.md`)
against C53 have no repeated >10% alerts. Cumulative **<1 / <1.2 / <1.6 / <2 / <5**
counts are **13/54/103/145/197 → 13/50/102/147/196**. Scan preparation is
**1.5726/1.6211×**, +0.61/−1.19% managed time, with unchanged 2,384 B.
Every lost threshold pass remains in the raw ledger; several are small boundary
crossings or one-pair excursions, not evidence of a common-path speedup.
The 24-index preparation and date-difference execution watchpoints initially
repeat at +5.96/+6.57% and +7.13/+6.83%. A fresh complete
104-scenario preparation/built-in confirmation (`docs/performance/performance-m19-c54-prepare-builtins-confirmation-scenarios.md`)
has no repeated alerts: the same held-read preparation changes −0.22/−5.44%,
and date difference +1.71/−0.10%. Counts there are **4/22/56/85/102 → 4/22/58/86/103**.

The default-runtime 28 common controls (`docs/performance/performance-m19-c54-common-incremental-scenarios.md`)
record **3/6/8/8/16 → 3/7/8/8/16**. Prepared point reads are
**4.7430/4.6351×**, +0.56/−0.17%. All seven indexed-write scenarios remain
below 1.2× in both pairs (largest ratio 1.1304). FTS4 term searches flag
**+93.69/+92.38%** at **4.8637/4.9717×**; RTREE updates flag
**+10.94/+24.21%** at **7.0494/6.8578×**. Those receipts are retained.

An identical C54 binary control (`docs/performance/performance-m19-c54-fts-rtree-aa-scenarios.md`)
reproduces large default-runtime variation: FTS4 term +120.90/−34.96%, and
RTREE range +17.26/−1.00%, with no source change. A separate
steady-state confirmation (`docs/performance/performance-m19-c54-fts-rtree-untiered-scenarios.md`)
against C53 has no repeated alerts: FTS4 term **1.8488/1.8038×** (+0.09/+1.17%),
FTS5 term **2.5402/2.3627×** (−4.40/−0.45%), RTREE range **1.7961/1.7924×**
(+1.12/+0.61%), point **1.8696/1.8239×** (−1.17/−3.62%) and update
**1.6517/1.6023×** (+0.00/−0.24%). This supports a default-runtime timing/JIT
watchpoint rather than a demonstrated steady-state source regression; it does
not erase the slower default samples or establish a default-latency improvement.
These overlapping subsets never replace the original 448-scenario population.

## C55/C56 direct indexed IN sources (438–462)

C55 (`6ab834993cdf41672c5e51aa6bcc10a297c30f64bdce29bc849589f5ed538990`)
reuses existing scalar RHS rowid/index cursors for membership and unique RHS
keys for iteration, following `expr.c/sqlite3FindInIndex`. It removes the extra
RHS row store, membership copy and per-prefix deduplication set only when the
comparison affinity, collation and uniqueness proofs permit it. Correlated,
compound, filtered, limited, incompatible and nonunique-loop inputs retain the
bounded materialized implementation. No common plan fields or global data
cache were added. A cursor restores by key across a same-connection writer.
C56 (`436e638bc696acfc797e2b190b1b1b361658620cf9b5bdae7f63bfa1f893a9ba`)
also ignores RHS ORDER BY without LIMIT, including its unevaluated sorting
callbacks, as SQLite does.

All seven IN5 and all 26 IN3 positive/negative native opcode invariants have
actual managed work owners under both WAL modes. The IN3 nonunique-key case
uses a bounded outer scan with index membership probes; an additional six-row
duplicate fixture proves it emits each outer row once. Full source replays
retain all original loops, setup, SQL results and errors. The original failure
receipts 439/456, supplemental unordered-LIMIT fixture failure 445, and benchmark
launcher failure 452 remain available. C55 passes all 4,263 engine tests (12
platform skips); the expanded focused source/boundary/provenance set passes
119 tests in receipt 458.

The paired IN supplement (`benchmarks/results/m19-c55-in-index-confirmed-manifest.json`)
uses the existing M8 native fixture and unchanged timing/typed-consumption loop.
It contains **16 separate prepare/execute identities**, outside the 448. The
small outer population has 64 rows and a 2,048-row RHS; the large outer
population reverses those sizes. All preparation allocations remain unchanged.

| Execution | C55 slowdown vs SQLite, two pairs | Managed change vs C54 | Allocation per execution, before → after |
| --- | ---: | ---: | ---: |
| Rowid membership, small outer | 2.347 / 2.389× | −94.36 / −93.99% | 485,088 → 29,528 B |
| Rowid membership, large outer | 3.117 / 3.107× | −22.17 / −20.36% | 1,131,680 → 1,001,816 B |
| Nonunique index membership, small outer | 3.076 / 3.282× | −90.69 / −90.73% | 300,088 → 29,544 B |
| Nonunique index membership, large outer | 3.286 / 3.425× | −3.78 / −5.69% | 1,129,312 → 1,001,832 B |
| Unique RHS iteration | 6.587 / 6.527× | −49.17 / −48.59% | 62,456 → 36,056 B |
| Unindexed RHS control | 1.367 / 1.395× | −2.80 / +3.25% | 485,120 → 485,120 B |
| Expression RHS control | 3.973 / 3.998× | +4.29 / +3.10% | 300,064 → 300,064 B |
| DISTINCT/LIMIT control | 2.827 / 2.782× | +3.93 / −0.73% | 62,392 → 62,392 B |

These are substantial work reductions, not a claim that IN is near native
speed. Per-row expression/vector ownership and cursor/projection work remain.
The supplement reports each original hash, operation count, first execution and
raw sample; it does not move work outside timed step/consume/reset.

C55's 199 affected controls (`docs/performance/performance-m19-c55-affected-incremental-scenarios.md`)
against C54 have no repeated >10% alerts. Cumulative **<1 / <1.2 / <1.6 / <2 / <5**
counts are **12/52/104/148/198 → 14/50/104/151/196**. JSON filtered-key preparation
retains a +9.41/+5.35% managed-time watchpoint (normalized ratios +3.42/−2.66%).
The actual original families contain no indexed-RHS IN workload, so those counts
are regression controls, not evidence of the measured supplemental gain.

C56's default-runtime 28 common controls (`docs/performance/performance-m19-c56-common-incremental-scenarios.md`)
against C54 have no repeated >10% alerts and counts **2/7/8/8/15 → 2/7/8/9/15**.
Prepared point reads are **5.0292/4.7741×**, +6.45/+0.32% managed time. All seven
indexed writes remain below 1.2× in both pairs; their largest ratio is 1.0616.
Batched writes change −3.82/−2.92% NORMAL and −1.32/+0.29% FULL. FTS4 term is
**2.6742/3.1394×**, +4.09/+0.86%. RTREE retains one-pair default-runtime
excursions (range +17.48/−3.01%, point −3.84/+31.80%, update −7.96/+17.76%);
they remain reported alongside C54's identical-binary and steady-state histories.
No fresh full 448 sweep is claimed.

## C57 confirmation and C58 IN-loop work

C57 (`74a786bd43a4393a9d361c555a2d8cf6a88db05ec27641733c94bc1a7d115ca5`)
passes 104,751 parity tests / 387 named skips and 4,263 engine tests / 12 platform
skips, with no failures. The 16-identity IN supplement (`benchmarks/results/m19-c57-in-index-manifest.json`)
confirms the C55 work reductions against C54: small outer rowid membership
**2.277/2.320×**, −95.13/−94.29% managed time; small outer indexed membership
**3.016/3.198×**, −91.15/−90.64%; unique RHS iteration **6.691/6.920×**,
−48.53/−46.78%. Large outer rowid membership is **3.071/3.079×**,
−23.36/−21.26%; large outer indexed membership is **3.288/3.326×**,
−5.88/−5.59%. Unindexed, expression and DISTINCT/LIMIT fallback controls remain
separately measured. These gains do not imply native-speed IN execution.

The 199 affected controls (`docs/performance/performance-m19-c57-affected-incremental-scenarios.md`)
have cumulative **<1 / <1.2 / <1.6 / <2 / <5** counts
**13/49/101/149/197 → 13/50/99/148/196**. VACUUM INTO 4096 has a repeated
**+13.89/+15.95%** time alert, retained in the original report. Its
12-row maintenance repeat (`docs/performance/performance-m19-c57-maintenance-confirmation-scenarios.md`)
changes +26.55/−5.09%, ratios **1.499/1.726×**, with no repeated >10% alert.
Generated transfer on small pages changes +7.33/+29.92% in that repeat; storage
timing remains variable and both histories stay visible. Long-tail held SQL
materialization also retains a +10.17/+7.00% preparation watchpoint. Lost threshold
passes and one-pair/native-denominator excursions are retained in the complete
scenario report, not replaced by favorable subsets.

The default-runtime 28 common controls (`docs/performance/performance-m19-c57-common-incremental-scenarios.md`)
keep counts **3/6/8/8/16 → 3/6/8/8/16**, with no repeated >10% alert. Point reads
are **4.819/4.787×**, +3.15/−0.80% time. Six of seven indexed writes stay below
1.2× in both pairs; changed-rowid writes are **1.063/1.201×**, −13.61/+6.97%.
Same-rowid writes remain **0.921/0.932×**. NORMAL batched insert loses the <5×
threshold in one pair (**4.670/5.058×**); FULL retains a +31.45/−1.41% one-pair
excursion. These default measurements remain separate from the untiered 448.

C58 (`8d4f75dddc96e04c6727495f726a247b3848fb57583c5acbeddf2a8e323be637`)
uses the scalar aggregate's at-most-one-row cardinality for tuple IN planning,
following `select.c`. Both existing index iterators stop after a proven unique
non-NULL key, following `where.c/WHERE_ONEROW`, while nullable unique keys still
iterate duplicates. No extra public counter, executor or plan field is added.
All 60 IN7 originals qualify: 43 retained and 17 explicit native-program/graph
equivalents. The 13 original Next variants include both occurrences of 1.1.3.
Large irrelevant-key, binding/reset, duplicate-NULL, and live-collation tests
prove actual execution work. Red receipts 473/475 and the corrected native EQP
pattern wrapper remain preserved; 160 focused cases pass in 476 and the full
4,263-test engine suite passes in 480.

The eight-identity loop supplement (`benchmarks/results/m19-c58-in-loops-manifest.json`)
against C57 measures tuple COUNT execution at **2.783/2.815×**,
**−94.96/−94.73%**, allocation **1,071,936 → 43,776 B**. Tuple MIN executes at
**0.451/0.454×**, **−94.77/−94.62%**, allocation **1,071,824 → 43,664 B**.
COUNT preparation increases **13.93/12.05%**, ratios **1.783/2.001×**, with
32 B less allocation and the newly selected index path; this remains under
confirmation, not hidden behind the execution gain. Complete physical-key
execution changes −10.43/−1.69%, grouped control −10.53/+1.50%; neither shows
a repeated throughput loss. This supplement adds zero identities to the 448.

C58's repeat of the eight supplemental identities (`benchmarks/results/m19-c58-in-loops-confirmation-manifest.json`)
retains the aggregate execution gains: COUNT **2.745/2.742×**, −96.19/−95.82%;
MIN **0.457/0.485×**, −95.53/−94.97%. COUNT preparation changes +9.97/+0.76%
instead of repeating the earlier >10% pair. All original samples remain.

The default-runtime sequence (`benchmarks/results/m19-c58-in-loops-default-manifest.json`)
improves COUNT execution **85.76/85.20%** and MIN **82.79/83.31%**, but later
complete-key and grouped controls become **20.59/17.27%** and **53.21/55.19%**
slower. Their work and allocations are unchanged while earlier aggregate work
falls dramatically. Fresh-process controls separate this prior compilation
history: grouped alone (`benchmarks/results/m19-c58-grouped-isolated-default-manifest.json`)
changes **−1.72/−21.00%**, and complete key alone (`benchmarks/results/m19-c58-complete-key-isolated-default-manifest.json`)
changes **−1.25/−2.20%**. These observations support a tiered-runtime history
effect rather than an isolated-path loss. The slower complete-sequence samples
remain a default-history watchpoint; no warmups or runtime policy were changed
to remove them. COUNT preparation in the default sequence changes +0.99/+0.70%.

C58's 199 original affected controls (`docs/performance/performance-m19-c58-affected-incremental-scenarios.md`)
against C57 have cumulative counts **12/51/104/149/196 → 13/54/102/147/198**.
Generated transfer into a nonempty target raises normalized ratios
**21.48/12.22%**, while managed time changes **+7.97/+0.32%**; native timing
accounts for most of that alert. The no-index transfer has a smaller repeated
time watchpoint, **+5.71/+12.83%**. All lost thresholds are retained in the full
report. The default 28 common controls (`docs/performance/performance-m19-c58-common-incremental-scenarios.md`)
change **3/7/8/9/15 → 2/7/8/8/15**. Point reads are **4.766/4.741×**,
**+1.79/−0.15%**. RTREE point records **+56.05/+10.40%**, ratios
**5.491/6.642×**, and remains explicitly flagged.

The seven-row untiered FTS/RTREE comparison (`docs/performance/performance-m19-c58-fts-rtree-untiered-scenarios.md`)
has unchanged counts **0/2/2/6/7**, no repeated alerts, and RTREE point
**1.887/1.861×**, −0.63/+1.19%. The identical-C58 default control (`docs/performance/performance-m19-c58-rtree-aa-scenarios.md`)
still varies: RTREE point −4.75/+28.51%, update +13.29/−3.11%, with zero repeated
alerts. These support a default-runtime variability watchpoint; they do not
erase the original slower samples. All supplementary populations stay separate
from the historical 448-scenario result.


## C59 — Sparse IN prefixes and scalar-key ownership (505–510)

Candidate `16ef0600a40b61016e33c988ec9ea54236165542d43d3cb8c258ca9a10cd5939`
is paired with C58. SQLite `whereLoopAddBtreeIndex` supplies the sparse-prefix
cost comparison. Managed collation calls fall from **61,028 to 1,721** versus
native 1,076; NULL/deletion/duplicate controls retain 1,692–1,721 calls. Scalar
IN terms now retain their enforcing identity, removing a redundant membership
check. Uncorrelated scalar subqueries inside literal IN lists can drive seeks,
with the entire key input evaluated before the first output row.

The 199 affected identities (`docs/performance/performance-m19-c59-affected-incremental-scenarios.md`)
have cumulative counts **12 / 47 / 105 / 145 / 197 → 12 / 47 / 101 / 150 / 197**
for <1 / <1.2 / <1.6 / <2 / <5. No repeated >10% elapsed or normalized flag.
The four table-point prepare controls lose <1.6; their elapsed changes range
from −4.2% to +9.1%, without a repeated >5% elapsed loss. Other lost passes are
16-column UTF-8 naming (<1.2), 24-index prepare (<1.2), aggregate execution
(<1.6), JSON each preparation (<5), unsorted median (<1.2) and nonempty generated
transfer (<1.2). All raw histories remain in the ledger. Generated stored,
narrow and nonempty transfer elapsed increases of 21.4/5.2%, 14.6/7.3% and
13.8/8.2% remain storage-sensitive watchpoints for the next checkpoint.

The 28 common controls (`docs/performance/performance-m19-c59-common-incremental-scenarios.md`)
have counts **3 / 6 / 8 / 9 / 15 → 3 / 7 / 8 / 9 / 15**. The default-runtime
FTS4 term operation flags **+102.4/+90.6%**; it is not cleared by a favorable
aggregate count. The untiered FTS/RTREE control (`docs/performance/performance-m19-c59-fts-rtree-untiered-scenarios.md`)
has no flags: FTS4 term is **1.8262/1.8653×**, +0.13/0.00% elapsed; FTS5 term
is 2.4383/2.4282×, −6.21/−1.81%. Counts stay 0 / 2 / 2 / 6 / 7 of seven.
The identical C59 binary control (`docs/performance/performance-m19-c59-fts-aa-scenarios.md`)
shows default FTS4 term −77.5/−1.7%, FTS5 term −77.5/+2.3%, and a separate
FTS5 update flag of +134.9/+24.0%. These results demonstrate large variation
with unchanged code/work; they support a runtime-history explanation but do
not erase the original default latency flag or assert stable startup timing.

The unchanged M8 timing loop has **16 supplemental IN prepare/execute identities**,
kept outside the 448. Both pairs are uninstrumented and untiered; first complete
execution remains separate in the raw reports.

| Workload / phase | C59 slowdown vs SQLite | Managed elapsed change vs C58 | Allocated B before → after |
|---|---:|---:|---:|
| rowid_small_outer / prepare | 2.846 / 2.840× | +8.32 / +5.70% | 6,448 → 6,520 |
| rowid_small_outer / execute | 2.471 / 2.562× | +9.65 / +5.65% | 29,528 → 31,680 |
| rowid_large_outer / prepare | 2.483 / 2.510× | +13.02 / +7.17% | 6,376 → 6,520 |
| rowid_large_outer / execute | 3.075 / 3.058× | +6.97 / +1.87% | 1,001,816 → 1,001,920 |
| index_small_outer / prepare | 2.439 / 2.505× | -5.49 / +2.41% | 6,400 → 6,472 |
| index_small_outer / execute | 3.186 / 3.179× | -6.78 / +4.72% | 29,544 → 31,696 |
| index_large_outer / prepare | 2.465 / 2.474× | -7.45 / +4.42% | 6,400 → 6,472 |
| index_large_outer / execute | 3.153 / 3.182× | -4.13 / -3.19% | 1,001,832 → 1,001,968 |
| unique_rhs_loop / prepare | 3.153 / 3.129× | -5.25 / +7.75% | 6,848 → 6,896 |
| unique_rhs_loop / execute | 3.180 / 3.167× | -53.91 / -53.14% | 36,056 → 10,304 |
| unindexed_control / prepare | 2.034 / 2.022× | -13.39 / -0.33% | 6,424 → 6,424 |
| unindexed_control / execute | 1.417 / 1.375× | -3.25 / +0.79% | 485,120 → 485,120 |
| expression_control / prepare | 2.090 / 2.110× | -5.50 / +2.56% | 7,312 → 7,384 |
| expression_control / execute | 3.922 / 4.129× | +3.87 / +5.29% | 300,064 → 302,216 |
| distinct_limit_control / prepare | 1.672 / 1.670× | +1.72 / +2.13% | 7,984 → 8,056 |
| distinct_limit_control / execute | 2.791 / 2.827× | +0.19 / +1.79% | 62,392 → 64,544 |

Hashed supplement and all raw runs (`benchmarks/results/m19-c59-in-index-manifest.json`).
Unique-RHS execution improves **53.9/53.1%** with 36,056 → 10,304 B. The new
covering scan for a small rowid membership outer input increases allocation by
2,152 B and elapsed by 9.65/5.65%; this remains an optimization target, not a
free covering-index gain. Other small indexed/fallback control allocations and
preparation watchpoints remain in the table. No new 448-scenario result is claimed.

## C60–C61 — INSERT input ownership and bounded spill encoding (520–537)

C60 follows `insert.c`'s coroutine/temporary-table boundary: disjoint SELECT
inputs stream into the destination; self-reads and insert triggers buffer the
complete input. Scalar/EXISTS/IN, view, CTE, compound, LIMIT and OFFSET reads of
the destination participate in that decision. The prepared binding owns the
decision, and schema/trigger changes invalidate it. Ordinary VALUES inserts add
no analysis. The complete snapshot now uses the existing `EphemeralRowStore`
and the existing query memory budget instead of an unbounded list. Ten new
callback-order/spill cases fail on C59 and pass on C60; both full Release suites
pass (4,263 engine and 104,984 parity tests, with 12 / 417 documented skips).

The new [five-scenario INSERT supplement](../../tools/m19/insert-input-benchmark.py)
retains the maintenance timing loop, fresh matched native seed copies,
WAL/NORMAL, three warmups, seven alternating native/managed samples and two
reversed process pairs. It times complete preparation/execution inside an
explicit transaction, consumes and verifies final contents/integrity, and keeps
the 2 MiB query budget. Commit timing remains in the original NORMAL/FULL
controls. These five scenarios are not additional members of the 448.

| Input workload | C60 slowdown vs SQLite | C60 elapsed change | C60 allocated bytes |
| --- | --- | --- | --- |
| Disjoint 1,024 rows × 16 B | 3.490 / 3.184× | +1.47 / +8.49% | 1,803,584 |
| Disjoint 10,000 rows × 512 B | 2.503 / 1.953× | −0.14 / −11.38% | 33,868,848 / 33,867,384 |
| Indexed destination, 10,000 rows | 4.020 / 4.292× | +19.72 / −0.55% | 20,293,656 |
| Buffered self-read, 10,000 × 512 B | 1.397 / 1.380× | +18.92 / +9.53% | 54,088,376 |
| Buffered trigger, 10,000 × 512 B | 2.102 / 2.268× | **+23.27 / +25.14%** | 69,137,440 |

All raw C59/C60 supplement runs and source hashes (`benchmarks/results/m19-c60-insert-input-manifest.json`)
retain the buffered-trigger regression. Enforcing bounded spill is required for
correctness; the old unbounded allocation is not an acceptable fallback.

The 199 affected scenarios (`docs/performance/performance-m19-c60-affected-incremental-scenarios.md`)
move from **11 / 47 / 104 / 151 / 197** to **13 / 49 / 102 / 149 / 196** below
1× / 1.2× / 1.6× / 2× / 5×. The 28 default-runtime common controls (`docs/performance/performance-m19-c60-common-incremental-scenarios.md`)
move **5 / 7 / 8 / 8 / 17 → 3 / 6 / 8 / 8 / 16**. Neither population has a
repeated >10% elapsed or normalized flag. Every lost threshold pass remains in
the reports. Generated stored transfer remains a smaller repeated watchpoint
(+5.82 / +8.27% elapsed), with unchanged allocation; nonempty transfer is mixed
(−23.7 / +16.2%). Point reads are +0.2 / −0.1%; batched NORMAL inserts are
−2.1 / +2.8%; FULL inserts are +20.9 / +0.6%. Changed-rowid indexed updates
lose <1.2× on one pair (+11.4 / +0.6%); two indexed-write <1× losses have only
0–1.6% elapsed movement. FTS retains large one-pair default-runtime variability
(FTS4 term +1.3 / +46.6%, FTS5 term 0.0 / +35.2%); prior identical-binary
controls remain relevant but do not erase these histories.

C61 reuses `RecordCodec.EncodeBuffer` within the existing spilled row store,
as SQLite reuses `OP_MakeRecord` storage. The B-tree copies the span before the
next encoding. Scratch retention is bounded to one eighth of the configured
budget, with a 1 KiB minimum and 64 KiB maximum; oversized records release
scratch immediately. No pager, undo, cache, record-size or durability limit is
increased. All 4,265 engine tests pass, including varied overflow lengths,
random reads, replacements, retained values and cleanup; 145 focused
spill/window tests pass.

| Input workload | C61 slowdown vs SQLite | Elapsed change vs C60 | Allocated bytes after |
| --- | --- | --- | --- |
| Disjoint resident | 3.483 / 3.793× | +1.71 / +13.13% | 1,803,584 |
| Disjoint wide | 2.167 / 2.233× | −4.98 / −16.11% | 33,869,104 / 33,868,368 |
| Indexed destination | 4.428 / 3.412× | +1.04 / +6.81% | 20,295,960 / 20,295,768 |
| Buffered self-read | 1.403 / 1.452× | −0.80 / −0.52% | 48,319,920 / 48,323,560 |
| Buffered trigger | 1.897 / 2.068× | **−8.27 / −7.10%** | 63,404,608 |

All C60/C61 raw supplement measurements (`benchmarks/results/m19-c61-insert-input-manifest.json`).
Buffered operations save approximately 5.7 MB each; the trigger path improves
in both pairs. The three streaming controls do not use `EphemeralRowStore`, so
their timing changes are not claimed as gains from the scratch change. The direct
C59→C61 confirmation (`benchmarks/results/m19-c61-insert-cumulative-manifest.json`)
(541) finds indexed input **+20.17 / +20.36%**, buffered self-input
**+14.26 / +9.10%**, and buffered trigger input **+21.87 / +30.54%**. These
regressions remain open; the scratch saving alone does not qualify the change.
Further targets are row-store B-tree serialization/decoding and temporary-pager
ownership; native `OP_OpenEphemeral` uses `BTREE_OMIT_JOURNAL|BTREE_SINGLE`,
whereas the managed temporary tree retains the general pager/undo path. Any
future change must retain fault cleanup, actual memory bounds and existing
window/materialization ownership. There is no new full-448 result; the last
complete result remains the historical M18 **82 / 180 / 259 / 343 / 442**.

### C62 cursor continuation pilot (547–550)

C62 (`1a8186d14155631ec58e7c69b568074a3a6efcb36824af55d9f74bf9660f907a`)
uses the existing unpinned page/content-version proof to advance within an
unchanged table leaf after a write to another tree. It retains the old image
version, so crossing a leaf boundary still rebuilds the ancestor path. It adds
no pin, cache or memory budget. The 53 focused storage/spill tests pass,
including eight new combinations of small/large pages, one/64-page caches and
forward/reverse scans with other-root writes, current-tree inserts/deletes,
savepoint rollback and cache eviction.

| Input | C62 vs SQLite (cumulative run) | Elapsed vs C61 (549) | Elapsed vs C59 (550) |
| --- | --- | --- | --- |
| Resident | 2.748 / 2.837× | −17.03 / −12.59% | −7.22 / +1.78% |
| Wide | 1.967 / 2.279× | −6.58 / +13.42% | −14.82 / −0.86% |
| Indexed destination | 4.131 / 4.109× | −14.61 / −4.62% | **+15.59 / +12.27%** |
| Buffered self-read | 1.345 / 1.381× | −1.89 / −5.84% | +7.28 / +16.35% |
| Buffered trigger | 2.061 / 1.902× | −1.44 / −9.46% | +9.08 / +25.80% |

Incremental measurements (`benchmarks/results/m19-c62-insert-input-manifest.json`)
and cumulative measurements (`benchmarks/results/m19-c62-insert-cumulative-manifest.json`)
retain all pairs. Resident and indexed inputs improve versus C61; the wide-input
history is mixed. The indexed cumulative regression is smaller but unresolved.
Buffering costs remain explicit. Broad affected/common confirmation is still
required after the active recursive-callback correctness fix; no full-448
counts or completed performance gate are claimed for this pilot.

### C63–C64 reentrant cursor restoration (562–573)

C63 restores physical table/index cursors after an application function mutates
the active input, following SQLite's saved cursor and deferred-seek behavior.
C64 (`bd459fb2ecf05307df9da24442d4021ce43514c072e9573fd6dba792258cd547`)
corrects the implicit-rowid read marker, isolates callback restoration from the
built-in function dispatch path, and removes a redundant record copy. The 84
callback regressions and 81 adapter checks pass. C63 also passes the complete
engine suite: 4,273 passed, 12 platform skips. These correctness changes retain
one nullable live-reader field on each ordinary row part; their allocation cost
is included in the measurements.

The 199-scenario C61→C63 affected comparison (`docs/performance/performance-m19-c63-affected-incremental-scenarios.md`)
has cumulative counts **13 / 48 / 103 / 147 / 196 → 12 / 53 / 101 / 150 / 196**
below 1× / 1.2× / 1.6× / 2× / 5×. It has no repeated >10% regression flags.
Lost threshold passes remain recorded in the linked ledger, including point
query preparation, numeric/Unicode/format functions, percentile preparation,
generated transfer and interior indexed updates. Most have small or one-pair
elapsed movement; JSONB extraction at **+11.45 / +5.09%** needs a fresh C64
confirmation. A threshold crossing alone is not evidence of an engine speedup.

The 28 default-runtime C61→C64 common controls (`docs/performance/performance-m19-c64-common-incremental-scenarios.md`)
have cumulative counts **2 / 6 / 8 / 8 / 14 → 3 / 7 / 8 / 9 / 16**, also with
no repeated >10% flags. Selected ratios and elapsed movement are:

| Operation | C64 slowdown vs SQLite | Managed elapsed change vs C61 |
| --- | --- | --- |
| Point lookup | 4.753 / 4.634× | +0.34 / +11.42% |
| Batched NORMAL inserts | 5.025 / 4.614× | +0.20 / −18.43% |
| Batched FULL inserts | 4.322 / 4.259× | +0.34 / −17.99% |
| Single NORMAL commit | 1.903 / 1.973× | −7.36 / −1.84% |
| Single FULL commit | 1.307 / 1.397× | −3.51 / −1.45% |
| Indexed update, same key | 0.937 / 0.946× | −0.76 / +1.26% |
| Indexed update, changed rowid | 1.057 / 1.070× | −15.49 / +2.27% |
| Indexed update, interior pages | 0.987 / 0.989× | −1.82 / +1.58% |
| Update with unaffected index | 1.074 / 1.079× | **+5.50 / +4.92%** |
| Scan execution | 2.600 / 2.587× | +1.89 / −0.21% |
| Join execution | 13.416 / 13.010× | +5.21 / +0.86% |

The unaffected-index write and point lookup remain confirmation targets. Join
allocation rises from 127,032 to 131,168 B, chiefly the live-reader field on
roughly 518 row parts. Scan execution allocation remains zero. This checkpoint
does not resolve the C59→C62 INSERT-input regressions above.

The Tcl typed observer changed for source-level NULL ownership tests. It is not
loaded by any timed performance harness. Receipt 571 correctly refused the old
archive's provenance before timing; 572 copied C61 to a separately requalified
archive, verified every timed binary, and recorded only the untimed observer
hash change. The original archive and failed preflight remain intact. Neither
of these supplemental populations updates the historical full-448 result.

### C65 resolver confirmation (590–591)

C65 (`68de021fb839031c50077ee76fd96c17be905debe51a0d4f1633780c4566c262`)
adds compound column-identity resolution and aggregate diagnostic corrections.
The complete engine suite passes 4,273 tests with 12 platform skips (589).
This freeze precedes the additional alias/folding and nested-aggregate fixes
found by the subsequent source replay; it is not their performance evidence.

The 199 affected scenarios (`docs/performance/performance-m19-c65-affected-incremental-scenarios.md`)
move from **13 / 47 / 101 / 147 / 196** to **12 / 48 / 99 / 150 / 197** below
1× / 1.2× / 1.6× / 2× / 5×, requiring both pairs to pass each threshold.
There are no repeated >10% regression flags. Smaller repeated costs remain:
JSONB extraction execution is **1.5883 / 1.5336×**, **+6.51 / +5.68%** elapsed
versus C61, and numeric math preparation is **2.3200 / 2.2384×**,
**+8.37 / +5.57%**. The 24-index table-query preparation control is
**1.2073 / 1.1828×**, **+8.07 / +11.73%**. These are open watchpoints, not
qualified regressions merely because they fall below the 10% alert threshold.

The 28 common controls (`docs/performance/performance-m19-c65-common-incremental-scenarios.md`)
move from **2 / 6 / 8 / 9 / 15** to **3 / 6 / 8 / 8 / 15**, also with no
repeated >10% flags. The prior unaffected-index write increase does not repeat.

| Operation | C65 slowdown vs SQLite | Managed elapsed change vs C61 |
| --- | --- | --- |
| Point lookup | 4.799 / 4.728× | +0.25 / −5.69% |
| Batched NORMAL inserts | 4.649 / 5.000× | +8.83 / −5.11% |
| Batched FULL inserts | 4.421 / 4.398× | −0.90 / −14.21% |
| Single NORMAL commit | 2.046 / 2.003× | +18.16 / −9.03% |
| Single FULL commit | 1.391 / 1.392× | +1.22 / −10.64% |
| Indexed update, same key | 0.939 / 0.947× | −2.82 / +0.59% |
| Indexed update, interior pages | 0.977 / 0.976× | −2.06 / +1.23% |
| Update with unaffected index | 1.015 / 0.990× | +1.51 / −1.40% |
| Indexed update, all values | 0.977 / 0.984× | +4.19 / +3.92% |
| Scan execution | 2.536 / 2.717× | +0.89 / +2.33% |
| Join execution | 13.292 / 13.101× | +7.19 / +4.93% |

Join execution and the smaller indexed-write change remain confirmation
targets. These runs do not resolve the separately measured C59→C62 INSERT-input
regressions. No new full-448 sweep has been performed; its last complete counts
remain the historical M18 **82 / 180 / 259 / 343 / 442**.

### C66 resolver and regression confirmation (603–606)

C66 (`aa44471e5a84cb05ceea2f3ea23896d8e82734c2a5dca44fc1a2d3e34054973c`)
preserves explicit compound aliases and pre-fold comparison identity, and
rejects syntactically nested aggregates before correlated-owner assignment.
Its 333 focused regressions and complete 4,273-test engine suite pass.

The 199 affected scenarios (`docs/performance/performance-m19-c66-affected-incremental-scenarios.md`)
have cumulative counts **13 / 48 / 100 / 148 / 197 → 13 / 51 / 99 / 144 / 197**.
Four alerts remain in that original receipt: covering-range elapsed time,
sliding-percentile elapsed time/ratio, backup ratio and VACUUM INTO elapsed
time. The 78-scenario confirmation (`docs/performance/performance-m19-c66-flag-confirmation-scenarios.md`)
repeats only those families, with these results:

| Scenario | Confirmed slowdown vs SQLite | Managed elapsed change vs C61 |
| --- | --- | --- |
| Covering range execution | 1.8365 / 1.8250× | +1.39 / 0.00% |
| Sliding percentiles, 128 rows | 0.7404 / 0.7447× | −4.93 / +2.04% |
| Backup, 1024→4096 pages | 1.8982 / 1.8004× | +10.48 / −2.20% |
| VACUUM INTO, 4096-byte pages | 1.4508 / 1.9027× | **+12.82 / +47.21%** |

The first three repeated alerts do not recur. **VACUUM INTO remains open**:
both native and managed timings vary substantially, managed allocation is
unchanged at 383,528 B, and the later managed pair ranges from 3.20 to 5.09 ms.
These observations do not establish that the slowdown is solely environmental.
The raw receipts, original flags and every sample remain available.

The 28 common controls (`docs/performance/performance-m19-c66-common-incremental-scenarios.md`)
have **3 / 7 / 8 / 8 / 16 → 3 / 7 / 8 / 8 / 17**, with no repeated >10% alert.
Prepared point reads are **4.7429 / 4.7611×** (−0.96 / −2.28% elapsed);
batched NORMAL inserts **4.6337 / 4.9646×** (−0.90 / −0.92%); FULL inserts
**3.8690 / 4.5764×** (+7.02 / +2.13%). Prior JSONB execution costs are smaller
but unresolved at +5.5 / +3.1%; math preparation and the 24-index preparation
watchpoints no longer show repeated increases. The separate INSERT-input
regressions remain open. These overlapping supplements do not update the
historical 448-scenario counts.


C125 authorization diagnostics (1509): 51 unchanged untiered preparation/execution
identities have no repeated >10% alert. Cumulative counts <1/<1.2/<1.6/<2/<5
are **6/25/45/51/51 → 6/23/45/51/51**. The two lost <1.2 crossings remain in
the paired report; allocations are unchanged. This is not a new 448-scenario
run. The diagnostic branch is only entered when an authorizer denies access.


C126 affected1521 covers183 unchanged identities: cumulative counts
**14/48/102/147/181 →13/53/103/144/181**. The shuffled-index alert is retained:
managed0.128750/0.112834→0.202542/0.222208 ms (+57.3/+96.9%);
native0.103500/0.103167→0.201041/0.208125 ms, yielding1.007/1.068×.
Confirmation1525 repeats the raw alert (+88.1/+93.9%). Identical C126 binaries
in1528 reproduce the timing-state transition: baseline0.109167/0.233875 ms,
current0.209958/0.126709 ms (+92.3/−45.8%). Both binaries can produce the
roughly0.11ms and0.22ms states; allocation decreases208240→208072 B after
C126. These receipts do not establish a steady code regression, but the original
alerts and all crossings remain visible. The tiny copied-file benchmark remains
a sensitivity target; its established warmups/samples/policy were not changed.

Protected common1522 has no repeated alert, cumulative
**2/7/8/9/13 →3/7/8/9/16**, with all7indexed writes below1.2×. Default-runtime
point4.746/4.715× (+1.7/+0.0%); changed-rowid1.071/1.060× (−1.1/+0.7%).
The untiered183control gives point1.055/1.101× (−1.8/+2.5%), short indexed
changed-rowid1.161/1.192× (+0.2/−0.1%), long1.184/1.188× (+0.5/+0.1%).
One-process variation remains visible for generated transfer (+39.1/+2.1%) and
RTREE point (+41.4/+0.2%). The last full448counts remain82/180/259/343/442;
no subset is pooled into those totals.

### C127–C129: DISTINCT order, ALTER diagnostics and foreign-key fixes

The 12 DISTINCT-join supplements (`docs/performance/performance-m19-c127-joindistinct1537-scenarios.md`)
retain C126 and C127 with the same fixtures. Ordered DISTINCT join execution
improves **9.325/9.289× → 6.520/6.269×** (−31.9/−32.0% managed time).
DISTINCT with LIMIT improves **73.050/69.015× → 8.956/8.709×**
(−87.8/−87.5%). Preparation costs remain visible: the ordered join rises
27.5/31.5%, the projected suffix 25.8/17.8%, and DISTINCT LIMIT 27.5/25.9%.
The ordered-join difference is about0.97ms per250 preparations. Ordinary
DISTINCT1539 has no repeated alert (12-case counts unchanged0/2/4/8/12);
common1540 has no repeated alert, but keeps its lost threshold crossings
(3/7/8/9/15 →3/6/8/8/16). The extra order-proof preparation work remains an
optimization target, not an erased regression.

C128's ALTER-default diagnostic change has no alert across44 preparation
scenarios in1546; cumulative counts remain4/17/38/44/44.

C129's 73 affected preparation/execution/write scenarios (`docs/performance/performance-m19-c129-foreign1555-scenarios.md`)
have no repeated elapsed-time or ratio alert. Counts change
**10/40/68/73/73 →9/42/67/73/73**. The separate default-runtime
28 common controls (`docs/performance/performance-m19-c129-common1560-scenarios.md`) also have
no repeated alert; counts change **3/7/8/9/16 →2/7/8/8/15**.
All seven indexed writes remain below1.2×. Point reads are4.457/4.724×
(+2.2/−0.9% managed time); NORMAL batch writes4.670/4.858×
(−2.5/−2.9%); FULL batch writes4.176/4.264× (−2.4/+0.2%).
NORMAL individual commits cross2× in one pair (1.975/2.024×), and
threshold losses remain in the tables. Common1557 is explicitly unqualified:
a build started before its process completion was confirmed; clean serial1560
replaces it without deleting the original receipt.

These subsets use their stated runtime policies and are not a new448 sweep.
The last complete448 cumulative counts remain **82/180/259/343/442**.

C129's five additional cascade/BLOB controls (1564) have no repeated alert.
FK+trigger cascade remains a substantial pre-existing gap: NORMAL
**8.573/8.577×** (+0.39/−0.55% managed time), FULL **8.612/8.638×**
(−0.28/+0.19%). BLOB reads are1.431/1.418×, NORMAL writes1.274/1.273×,
FULL writes1.260/1.418×. The original FK parent-lookup insert in1555 is
1.043/1.018× (+4.3/−0.6%). The authorizer/cascade correctness work has not
solved the older cascade throughput gap.

C130's unique-order pilot is **rejected**, despite faster single-table timing
in1569. The original where2-7.1 replay catches an unqualified inner-table
column incorrectly attributed to a unique outer loop, producing unsorted rows.
`c130-rejection.json` preserves the exact failure and all measurements. C131
uses resolved table-definition and alias identity for the suffix proof; its
54 focused tests include that original query, nullable UNIQUE controls and
singleton ORDER BY random(). C131 needs its own complete checks and timings;
C130's numbers are not retained-candidate qualification.

C131's 12 unique-tail supplements (`docs/performance/performance-m19-c131-uniquetail1577-scenarios.md`)
have no repeated alert. Rowid-expression LIMIT execution improves
2959.726/3251.707× to **2.927/2.925×**, removing the full4,096-row sort for
five input rows. Reverse-rowid execution improves3.775/3.878× to2.459/2.282×;
unique-index suffixes3.545/3.435× to2.286/2.185×; singleton suffixes
4.737/4.722× to3.116/3.023×. Managed elapsed improvements are40.5/40.1%,
35.4/35.9% and34.6/35.2%, respectively. Nonunique control preparation retains
a small increase (+2.2/+5.4%,1.994/2.037×) and loses one <2× crossing.
Supplemental cumulative counts change0/1/2/5/11 to0/1/2/4/12.

The 149 affected controls (`docs/performance/performance-m19-c131-affected1581-scenarios.md`)
have no repeated alert: cumulative counts10/32/70/112/147 become
**10/33/73/111/147**. The 28 common controls (`docs/performance/performance-m19-c131-common1582-scenarios.md`)
also have no repeated alert:3/7/8/8/16 become**4/7/8/8/14**. All seven indexed
writes remain below1.2×. Significant single-process variability remains:
NORMAL batch writes +50.4/+1.1%, FTS4 term +389.4/−23.8%, FTS5 term
+364.2/−0.3%. These are retained observations, not evidence that their larger
first-pair changes are harmless. Common controls will be repeated with the next
candidate. The historical448 counts remain82/180/259/343/442.


## C132 rejected broad-OR regression and C133 correction, rounds1596–1614

The C132 pilot (`docs/performance/performance-m19-c132-orwide1596-scenarios.md`) is rejected:
although selective wide-index OR executions improved over99%, the broad
`b>0 OR c>0` control slowed88.1/90.3%. Its raw receipts and explicit rejection
remain in artifacts. C133 includes row-identity ownership/overlap work when an
OR union competes with an unbounded covering scan; no timing result was rebased.

The C133 wide-OR confirmation (`docs/performance/performance-m19-c133-orwide1612-scenarios.md`)
retains the selective gains and resolves that regression:

| Supplemental execution | Before slowdown | C133 slowdown | Managed change |
| --- | --- | --- | --- |
| Empty selective range | 538.000 /547.175× | 4.098 /4.201× | −99.3 /−99.2% |
| Mixed selective terms | 4476.045 /4442.516× | 15.871 /14.854× | −99.7 /−99.7% |
| Rowid ranges | 528.487 /506.805× | 4.391 /4.420× | −99.2 /−99.2% |
| Broad overlapping control | 1.277 /1.275× | 1.257 /1.223× | −1.1 /−2.2% |
| Covering scan control | 0.796 /0.783× | 0.779 /0.780× | −1.3 /−8.2% |
| Point control | 1.160 /1.102× | 1.050 /1.126× | −5.6 /−0.5% |

The rowid-range preparation remains7.8–9.0% slower and is an explicit residual
cost; no claim is made that every prepare operation improved. Wide-OR remains
well above the numerical goal despite removing its accidental full scans.

A separate real defect, original where2-9.2, scanned a1,000-row composite prefix
for two rows. SQLite's guarded same-column equality OR-to-IN rewrite supplies
both index keys. The 4,096-row supplemental confirmation (`docs/performance/performance-m19-c133-orset1613-scenarios.md`)
changes ordinary composite-OR execution from110.196/112.377× to1.298/1.285×,
reversed equalities from108.606/106.703× to1.336/1.367×, and duplicate/NULL terms
from160.107/161.081× to1.366/1.369×. Managed time improves98.8–99.2%; preparation
also improves. IS NULL and expression-scan fallbacks preserve typed results
and measured work. Their execution changes are within−7.1 to+1.5%; the separate
point control changes+4.6/+3.8% and retains<1.2×.

The 166 existing affected controls (`docs/performance/performance-m19-c133-affected1614-scenarios.md`)
retain two reversed pairs, unchanged policies, sizes and native comparisons.
Cumulative<1/<1.2/<1.6/<2/<5 counts are10/43/89/129/164 before and
11/42/89/126/164 after. No repeated>10% alert occurs. Every lost threshold is
retained in the report: UTF-8 long-tail materialization, prepared-expression
execution, changed-rowid indexed UPDATE, top-100 sorting, OR/IN preparation,
integer-format preparation, real-format execution and date parsing. Prepared
expression changes+8.2/+4.2%; it needs confirmation before attributing the
threshold loss to noise. The seven indexed-write identities remain protected;
the small changed-rowid ratio crossing is not omitted. Common/default controls
are running separately. These12/12/166 populations do not update or combine
with the historical448 cumulative82/180/259/343/442 result.


The 28 default-runtime common controls (`docs/performance/performance-m19-c133-common1615-scenarios.md`)
finish with cumulative3/7/8/8/14 versus2/7/8/9/14 and no repeated>10% alert.
All seven indexed writes remain<1.2×; changed-rowid UPDATE is1.065/1.083×,
with managed time−4.7/−10.8%. NORMAL batch insertion is−2.5/+0.2%, resolving
its prior isolated+50.4% observation in this run. Affected/common runtime
policies remain separate. The prior FTS default-runtime instability recurs:
FTS4 term is−2.2/+322.8% and FTS5 term−0.3/+287.1%, with a fast baseline
in only the second process. Those observations are retained and require an
identical-binary control; they are not dismissed by the absence of a repeated
alert. No fresh448 sweep is claimed.


The identical-C133 default FTS control (`docs/performance/performance-m19-c133-identical1620-scenarios.md`)
keeps byte-identical engine/harness binaries on both sides. It reproduces
large update timing differences: FTS4+13.2/+71.8%, FTS5+18.5/+15.5%; term
queries remain in the slower runtime history. This proves that changes of
that size can occur without a source change, but does not establish that the
cross-candidate term histories are equivalent. Keep the default-runtime
watchpoint open and require a further matched comparison before closing
performance qualification. Untiered/original448 results are not substituted
for this control.


## C134 ordering pilot and preparation follow-up, rounds1640–1642

Fourteen supplemental measurements (`docs/performance/performance-m19-c134-reverse1640-scenarios.md`)
show reverse-inner execution−22.9/−13.4%, reverse-both−14.5/−12.9%, and
reverse LIMIT−98.7/−98.6% (279.479/270.498× to3.742/3.822×). Constant-order
execution improves44.0/42.6% to1.071/1.065×. The forward, nullable-sort and
point execution controls do not show a repeated regression. However, reverse
LIMIT preparation slows22.3/20.0% and reverse-both25.1/21.3%; this pilot is not
performance-qualified. The cause is repeated forward/backward order-prefix
proof during loop selection. C135 will retain direction from one proof and
must be measured before closing that gap. Failed1639 is a benchmark population
validation error (the new suite has14 measures, the old guard required12), not
a discarded measured regression; corrected1640 retains all14 measures.

The 166 affected original controls (`docs/performance/performance-m19-c134-affected1641-scenarios.md`)
have cumulative9/46/91/128/164 before and10/46/89/127/164 after, with no
repeated>10% alert. The 28 default common controls (`docs/performance/performance-m19-c134-common1642-scenarios.md`)
have2/7/8/8/16 before and3/7/8/8/15 after; all seven indexed writes stay<1.2×.
Several single-process batch/RTREE changes remain visible, and FTS5 update
changes+9.2/+35.6%, a follow-up watchpoint even though it misses the repeated
10% alarm. FTS4/FTS5 term queries now both use the faster history for the exact
same C133 binary as the previous slow history. Matched changes are−4.6/−2.8%
and−1.1/+0.1%; the historical large term difference is demonstrably a runtime
history effect rather than a persistent C133 source slowdown. Keep default
histories separate, and retain all failed, identical-binary and crossing
receipts. None of these populations update the historical448 counts.

## C135 ordering confirmation, rounds1661–1671

The reverse-join supplement (`docs/performance/performance-m19-c135-reverse1661-scenarios.md`)
retains all14 measures. Reverse-inner execution improves16.8/16.0% to
2.351/2.276×; reverse-both improves17.7/15.3% to2.328/2.285×. Reverse LIMIT
falls from276.280/277.175× to3.884/3.783×, and constant ORDER from
1.966/1.878× to1.001/1.027×. One direction proof replaces C134's repeated
forward/backward proof. Preparation still has residual costs: reverse-both
+7.3/+17.5% and reverse-LIMIT−3.8/+18.0%. Forward, nullable-sort and point
execution controls have no repeated loss.

The ordered-LIMIT supplement (`docs/performance/performance-m19-c135-limit1662-scenarios.md`)
has14 separate measures. Ordered LIMIT falls784.198/784.956× to2.218/2.167×;
reverse LIMIT/OFFSET523.005/509.546× to2.973/2.947×. Constant singleton and
compound execution improve about20% and18%. Literal-false OR count falls
59,643.536/64,492.479× to7.516/7.462×. Point execution changes+4.7/+4.9%;
covering scans−0.5/+11.5%, with no repeated10% alert.

The 166 affected controls (`docs/performance/performance-m19-c135-affected1664-scenarios.md`)
change cumulative thresholds from10/47/89/127/164 to10/44/89/130/164,
without repeated>10% alerts. The 28 default-runtime common controls (`docs/performance/performance-m19-c135-common1665-scenarios.md`)
change3/7/8/9/17 to3/7/8/8/16; all seven indexed writes remain<1.2×.
FTS5 update and RTREE update initially alert at+25.0/+22.8% and+44.4/+11.2%.
These receipts are retained. A matched default-runtime repeat (`docs/performance/performance-m19-c135-extensions1670-scenarios.md`)
findsFTS5 update+0.2/−0.1% andRTREE update+10.4/−5.5%, with no repeated
alert. A separate untiered diagnostic (`docs/performance/performance-m19-c135-extensions1671-scenarios.md`)
puts all seven extension changes within about2%, apart from one−0.6% value;
FTS5 update1.133/1.108× andRTREE update1.679/1.656×. Runtime histories
remain visible and are not pooled. No persistent extension source-cost
regression is demonstrated by these checks.

Full correctness1672 subsequently exposes the whereN scan regression. C135
therefore is not a final accepted candidate despite its gains. The original448
has not been rerun: historical cumulative counts remain82/180/259/343/442 for
<1/<1.2/<1.6/<2/<5×. Supplemental and subset counts do not update that result.

## C136 selective ordered joins and preparation follow-up, rounds1685–1686

The interstage supplement (`docs/performance/performance-m19-interstage1685-scenarios.md`)
preserves SQLite's whereN schema/statistics and uses the complete supplemental
2,054-row fixture from its parity owner. Sparse ordered execution improves
555.108/552.221× to3.940/3.945×; missing keys2,329.607/2,317.025× to
6.080/6.091×; dense execution5.096/5.272× to1.895/1.906×. Unordered,
covering-scan and point controls show no repeated10% loss. The price is
preparation+61–79% for the three protected queries, from about5.7–6.1× to
9.7–10.3×. The implementation currently solves ordering, unordered protection,
then constrained ordering separately. Access-path reuse is being measured
before accepting that preparation cost.

The 14 ordinary reverse/forward join controls (`docs/performance/performance-m19-reverse1686-scenarios.md`)
show no repeated10% time or ratio alerts; cumulative counts0/1/2/5/14 are
unchanged. This does not replace affected-family/common-write confirmation or
the required corrected full parity run.

## C137 reuses interstage candidates, rounds1690–1696

Candidate paths now survive the unordered proof and constrained ordered solve;
only the final winning plan receives execution filters. Final singleton-loop
repricing retains the protected-search constraint. Focused1690 passes282
checks, and engine1691 passes4,289 with12 platform skips. The
matched interstage repeat (`docs/performance/performance-m19-interstage1693-scenarios.md`)
reduces preparation from the C136 pilot's approximately10× to approximately7×
SQLite, and73,352 to52,256 allocated bytes per preparation. Against the same
C135 baseline, the three protected queries retain20–23% preparation overhead.
This is an explicit residual cost of correcting the formerly expensive scan,
not a general preparation improvement. Sparse execution remains4.008/4.083×,
dense1.854/1.864× and missing5.603–6.149×, with99.3%, about64% and99.8%
managed-time improvements respectively. The original empty native fixture and
both populated WAL work owners still pass independently.

The 166 affected controls (`docs/performance/performance-m19-c137-affected1694-scenarios.md`)
have no repeated>10% alert, with cumulative10/45/89/130/164 before and
10/46/90/128/164 after. The 28 default common controls (`docs/performance/performance-m19-c137-common1696-scenarios.md`)
also have no repeated>10% alert:3/7/8/8/14 before and2/7/8/9/13 after.
All seven indexed writes remain<1.2×. Individual threshold crossings and raw
pairs remain visible. These are matched subsets/supplements; the historical448
counts remain unchanged, and a corrected full parity run is still pending.

## C138/C139 OR planning and covering access, rounds1740–1757

Original WHERE/whereD/where8 tests exposed missing covering OR work and missed
index constraints behind a second OR group or a correlated scalar key. C138
fixes those paths, but its first covering comparison (`docs/performance/performance-m19-c138-orcover1740-scenarios.md`)
regresses overlapping broad scans by 53.3/52.0%, from 1.244/1.232× to
1.852/1.861×. That candidate is rejected. A new five-column overlapping-range
regression test reproduces the problem in both WAL policies. C139 includes
branch filtering and deduplication in the competing covering-scan cost, and
checks whether an OR references the current join input before planning it.

The C139 covering repeat (`docs/performance/performance-m19-c139-orcover1747-scenarios.md`)
restores broad scans to 1.210/1.180× and 232,648 allocated bytes per execution.
Two-arm execution is 3.393/3.490×; mixed equality/range is 3.177/3.230×;
point reads are 1.108/1.069×. None of the twelve measures has a repeated
>10% regression. The join supplement (`docs/performance/performance-m19-c139-orjoins1749-scenarios.md`)
reduces two-OR-group execution to 1.870/1.948× (75.0/67.6% less managed time),
and the correlated scalar-key case to 6.121/5.921× (about 99.9% less time).
Independent OR-group preparation still costs 32.0/24.7% more, and
scan-outer/index-inner preparation 31.7/27.0% more. These are explicit residual
costs of considering the previously missed index paths. Reusing candidates
for these two-input joins is a future target; ordinary joins should not pay
for a new cache without measured benefit. The twelve
wide-OR controls (`docs/performance/performance-m19-c139-orwide1750-scenarios.md`) also have no
repeated >10% alert.

The 166 affected original scenarios (`docs/performance/performance-m19-c139-affected1751-scenarios.md`)
have cumulative counts 10/48/89/128/164 before and 10/45/90/127/164 after
for <1/<1.2/<1.6/<2/<5×. There is no repeated >10% time regression; the
threshold losses remain reported. Primary-key reads are 1.097/1.086×.
The short changed-value indexed update crosses 1.2× in one process
(1.201/1.166×), with unchanged allocation and +1.1/+1.1% managed time.
The separate 28 default-runtime common controls (`docs/performance/performance-m19-c139-common1757-scenarios.md`)
have 2/7/8/8/15 before and 2/7/8/9/15 after, with no repeated >10% alert.
All seven indexed writes remain below 1.2×; that changed-value update is
1.012/1.008× with −0.1/−0.3% managed time. These runtime policies are kept
separate, and none of these subsets replaces the historical 448-scenario
counts, which remain 82/180/259/343/442.

### C140–C142: scalar rowid access, deferred FK state and recursive-trigger safety

C140 follows SQLite's rowid-equality preference when an earlier multi-value IN
term competes with an available scalar `=` or `IS` constraint. The IN predicate
remains a residual; NULL, correlation and missing-key behavior are retained.
The 12-case supplement (`docs/performance/performance-m19-sortlookup1790-scenarios.md`) reduces
IN-before-scalar execution from **146.02/146.44× to 7.32/7.48×**, missing scalar
from **364.57/385.30× to 12.27/12.57×**, and the IN-subquery case from
**115.07/116.80× to 7.27/7.36×**. Managed time falls 94–97%; the remaining
7–13× costs are still optimization targets. IN-only execution is 1.52/1.56×.
The tiny point control has a single +10.4% observation, retained in the report;
the broader primary-key controls below do not reproduce it.

C141 corrects deferred foreign-key counter state after `defer_foreign_keys=OFF`,
COMMIT/ROLLBACK and later parent repairs, including authorizer-masked reads.
SQLite's `OP_FkIfZero` guards the entire child-repair scan; it does not clamp
each decrement. The rare logical-counter state now preserves that distinction.
Ordinary connections avoid allocating this state. Physical debt scans in the
exceptional reset/masked path remain a future optimization target; this work
does not claim a new constant-time implementation of those uncommon schedules.
The new FK regressions, complete temporary-table schedules and engine suite
pass in receipts 1802, 1815 and 1819.

The 166 C139→C141 controls (`docs/performance/performance-m19-c141-affected1812-scenarios.md`)
have cumulative counts **10/43/87/129/164 → 10/43/89/127/164** at
<1/<1.2/<1.6/<2/<5×. There is no repeated >10% managed-time alert. Point reads
are 1.096/1.092×; same-rowid indexed writes 1.041/1.047×; changed-rowid writes
1.196/1.166×; FK parent lookups 1.066/1.116×, with unchanged allocation.
The 28 default-runtime controls (`docs/performance/performance-m19-c141-common1816-scenarios.md`)
have **3/7/8/8/14 → 2/6/8/8/15**, also without a repeated >10% alert.
The 51-case repeat (`docs/performance/performance-m19-c141-prepare-confirm1822-scenarios.md`)
resolves the held-read preparation watch: string preparation is −3.1/−3.1%
and UTF-8 −0.7/−1.3%. Sparse-name lookup still has a +4.2/+16.5% observation
at approximately 0.057–0.063 ms per 20,000 operations; its code path is unchanged,
but that fact alone is not proof of noise.

C142 fixes a process-level failure exposed by original `shell2-1.3`: recursively
updating a trigger's own table exhausted the managed stack before the configured
SQL depth limit. SQLite `OP_Program` owns heap frames; PumaDB currently recurses
through managed DML. Deep invocations now check available stack before descending
and return `triggers nested too deep`, allowing statement rollback and reuse.
Depths below 16 avoid the runtime stack probe. Preparation and FK-action recursion
share the guard. Fifteen trigger tests pass, including a 512 KiB thread stack,
limits 4/1,000, rollback/reuse and valid 32/64-level recursion. A finite very deep
chain can still hit a host-stack resource boundary before the numeric SQL limit;
explicit resumable execution frames are a future design target, not implemented
or represented as full native-depth equivalence here.

The 166 C141→C142 controls (`docs/performance/performance-performance-m19-c142-affected1831-scenarios.md`)
retain all row/checksum/allocation checks. Cumulative counts are
**10/45/92/129/164 → 10/41/90/126/164**. Initial preparation alerts are preserved:
aliased held-read string +24.0/+13.8%, and 24-index autocommit preparation
approximately +10.7–18.5%. A separate
51-case repeat (`docs/performance/performance-m19-c142-prepare-repeat1843-scenarios.md`) has no
repeated >10% alert: the corresponding changes are +11.9/−0.3%, +1.2/−9.6%
and −1.6/−1.5%; its counts are **6/22/45/51/51 → 6/24/45/51/51**.
Sparse-name lookup is +0.0/+0.1% in that repeat. These are non-reproducing
alerts, not deleted measurements or a proven causal explanation for every
sub-millisecond timing fluctuation.

| Current protected scenario | C142 slowdown vs native | Managed change vs C141 |
| --- | ---: | ---: |
| Prepared point read, untiered | 1.101 / 1.079× | −3.6 / +1.5% |
| AFTER INSERT audit trigger, untiered | 1.201 / 1.249× | −6.4 / −3.5% |
| FK parent lookup insert, untiered | 1.008 / 1.022× | −4.1 / −16.1% |
| Indexed update, same rowid, untiered | 1.038 / 1.064× | +0.7 / −13.5% |
| Indexed update, changed rowid, untiered | 1.152 / 1.174× | −0.5 / +2.4% |
| Prepared point read, default runtime | 4.605 / 4.783× | −2.3 / +6.5% |
| Indexed update, same rowid, default runtime | 0.926 / 0.917× | +0.0 / −0.7% |
| Indexed update, changed rowid, default runtime | 1.224 / 1.060× | +1.1 / −0.8% |
| Single insert commit, NORMAL, default runtime | 2.038 / 2.072× | −0.8 / +4.1% |
| Single insert commit, FULL, default runtime | 1.415 / 1.443× | −4.5 / +4.0% |

The 28 C142 common controls (`docs/performance/performance-m19-c142-common1849-scenarios.md`)
have unchanged cumulative counts **3/6/8/8/15**, with no repeated >10% alert.
Six indexed-write scenarios stay below 1.2× in both observations; the seventh
crosses that threshold both before and after. A material single-process FTS5
term alert is retained: 3.344/14.934× and +1.1/+329.7% managed time, alongside
a much faster update process (4.065/1.998×). This required separate FTS repeat
and identical-binary controls, now recorded in the C143 review below, before
drawing a regression conclusion; absence
of a repeated alert does not make the 329.7% observation disappear. Runtime
policies and small supplements are separate histories. **No fresh 448-case run is claimed:** its
last full cumulative counts remain **82/180/259/343/442** at
<1/<1.2/<1.6/<2/<5×, with six scenarios at or above 5×.

The original large-sort sources also retain complete workloads: sort2 includes
both million-row assertions; sort3 retains 2.2 million 1,000-byte payloads;
sort4 consumes 2,442,200 typed rows across all seven configurations and ten
helper repetitions. Their Tcl bridge wall times are not benchmark slowdown
ratios. The 10 KiB sorter budget and worker-owned spool/PMA organization remain
promising future performance targets; no reduced input or unmeasured sorter
rewrite was accepted to make these tests appear faster.

### C143: correlated-filter order and final regression controls

C143 corrects two native-observed evaluation-order defects. Ordinary residuals
precede correlated subqueries at the same join loop, following `wherecode.c`'s
`TERM_VARSELECT` pass. Simple correlated queries containing volatile scalar
callbacks remain at their earliest eligible filter loop; deterministic-only
access-key and selectivity proofs remain intact. No execution cache, result
rewriting, new memory budget or JIT policy is introduced. Scalar-only queries
avoid the added residual classification. Engine SHA-256 is
`d08e91398d049192662f60ec3726d9d37585df313e44f2d3b51da1f7540c819a`.

| Separate measured population | Before <1 / <1.2 / <1.6 / <2 / <5× | C143 counts |
| --- | --- | --- |
| 166 affected controls, 1870 (`docs/performance/performance-m19-c143-affected1870-scenarios.md`) | 10 / 45 / 86 / 128 / 164 | 10 / 43 / 88 / 130 / 164 |
| 68 preparation/write repeat controls, 1872 (`docs/performance/performance-m19-c143-repeat1872-scenarios.md`) | 7 / 38 / 64 / 68 / 68 | 7 / 37 / 62 / 68 / 68 |
| 51 preparation confirmation controls, 1876 (`docs/performance/performance-m19-c143-prepare-confirm1876-scenarios.md`) | 6 / 25 / 47 / 51 / 51 | 6 / 25 / 49 / 51 / 51 |
| 28 default-runtime common controls, 1871 (`docs/performance/performance-m19-c143-common1871-scenarios.md`) | 2 / 6 / 8 / 8 / 15 | 2 / 7 / 8 / 8 / 15 |
| 4 untiered FTS controls, 1877 (`docs/performance/performance-m19-c143-fts-untiered1877-scenarios.md`) | 0 / 2 / 2 / 3 / 4 | 0 / 2 / 2 / 3 / 4 |

These are cumulative counts within each original population, requiring both
unrounded ratios below the threshold. The overlapping subsets and their runtime
histories are never summed or substituted into the 448. The initial 166-case
loss of two <1.2× passes remains recorded; later narrower repeats do not rewrite it.

The 1870 long indexed-interior update initially alerts at **+13.6/+12.6%**,
with **1.163/1.208×** ratios and unchanged allocation. The complete write-family
repeat in 1872 measures **+0.7/+0.8%**, **1.074/1.075×**. Default-runtime
indexed-interior writes are **0.994/0.983×**, +3.9/+0.1%. The alert does not
reproduce across those fresh histories. Other initial single-process write
increases, including the approximately 19–22% trigger/FK/short-update samples,
remain in 1870; the complete repeat has no repeated >10% elapsed or ratio alert.

Preparation also retains its full history. Initial unaliased UTF-8 preparation
is +8.8/+5.3%; repeat 1872 is −12.3/−5.7%. That repeat introduces new wide
autocommit-projection watches: string +7.7/+12.5%, UTF-8 +7.0/+19.3%, and
24-index held-read UTF-8 +6.0/+9.9%. The independent 1876 confirmation is
−0.4/−1.1%, −3.9/+0.8%, and +1.8/+0.9%, respectively. Wide preparation remains
0.574–0.586×. No repeated >10% alert remains in the final 51-case confirmation,
and none of these histories is discarded or pooled into a more favorable count.

| Protected operation and measurement | C143 slowdown vs SQLite | Managed change vs C142 |
| --- | ---: | ---: |
| Prepared point read, untiered 1870 | 1.113 / 1.104× | −1.9 / +1.2% |
| Same-rowid indexed update, long untiered 1872 | 1.107 / 1.045× | −0.8 / +3.6% |
| Changed-rowid indexed update, long untiered 1872 | 1.181 / 1.193× | −0.2 / −1.1% |
| Interior-page indexed update, long untiered 1872 | 1.074 / 1.075× | +0.7 / +0.8% |
| STRICT/generated/unique insert, untiered 1872 | 1.172 / 1.194× | −0.2 / +0.2% |
| AFTER INSERT audit trigger, untiered 1872 | 1.241 / 1.203× | +2.5 / +0.8% |
| FK parent lookup insert, untiered 1872 | 0.992 / 1.001× | −1.5 / +1.1% |
| Prepared point read, default runtime 1871 | 4.827 / 4.849× | −10.1 / +0.9% |
| Same-rowid indexed update, default runtime 1871 | 0.941 / 0.945× | −1.6 / −0.5% |
| Changed-rowid indexed update, default runtime 1871 | 1.072 / 1.104× | +5.2 / −5.2% |
| Single insert commit, NORMAL, default runtime 1871 | 1.981 / 2.040× | +0.4 / −1.4% |
| Single insert commit, FULL, default runtime 1871 | 1.408 / 1.540× | −2.6 / −0.7% |

All seven default-runtime indexed writes are below 1.2× in both observations.
This does not make default point reads or transaction commits satisfy the
long-term target. The controls support retaining the correctness changes without
a reproduced protected-path slowdown; they do not establish exact performance
equality or remove the remaining absolute costs.

Default FTS variation remains material. In 1871 FTS5 updates are
**5.284/5.652×**, +27.8/+7.9% elapsed and +27.8/+10.2% ratio. The
C142→C143 FTS repeat, 1873 (`docs/performance/performance-m19-c143-fts1873-scenarios.md`), is
**4.954/5.209×**, +174.6/−5.6%; its first baseline process has much slower term
queries but faster updates. The
identical-C143 control, 1874 (`docs/performance/performance-m19-c143-fts-identical1874-scenarios.md`),
also changes FTS5 update time by **−4.6/+44.9%** with exactly the same engine
hash on both sides. This demonstrates substantial source-independent variation;
it does not establish the precise runtime mechanism or make the outlier pass.

The earlier C142 term alarm of **+329.7% / 14.934×** is also preserved. A fresh
C141→C142 repeat, 1875 (`docs/performance/performance-m19-c142-fts-repeat1875-scenarios.md`), measures
FTS5 terms at **3.637/3.496×**, −74.0/−0.1%; its baseline again exhibits the
slow-term/fast-update process history. There is no persistent term regression in
these retests. Untiered C142→C143 controls remain separate: FTS4 term
**1.930/1.951×**, +0.6/+0.9%; FTS4 update **1.018/1.003×**, +0.2/−0.6%;
FTS5 term **2.567/2.442×**, −3.6/−0.6%; FTS5 update **1.131/1.116×**,
−3.0/−1.0%. Their allocations and result contracts remain checked. Default
process history and absolute FTS term overhead remain optimization targets.

No fresh full 448 run or remote-platform run is claimed for this task. Its last
full cumulative counts remain **82 / 180 / 259 / 343 / 442**, with **six ≥5×**.
The remaining 7–13× scalar/IN composition costs, tiny-budget external-sort file
churn, exceptional FK debt scans and deep-trigger heap-frame design described
above remain explicit future work. This correctness milestone does not close
the M18 numerical gate.
