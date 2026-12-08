"""Source-bound plan assertions over actual EXPLAIN results on both engines."""
import re

PLAN_PORTS = ('fts5plan', 'fts5join', 'fts5trigram', 'fts5trigram2', 'fts3join', 'fts3aux1', 'fts3query', 'fts4min')

# Native idxStr is private (M/L/G/r/=); PumaDB encodes column:operator.
# Each clause still requires the actual chosen constraint, sort or join.
PLANS = {
    'fts3query': {
        'fts3query-4.2': [r'SCAN t1 USING COVERING INDEX i1.*SCAN ft VIRTUAL TABLE INDEX (1:|[0-9]+:-1:0)', r'!USE TEMP B-TREE'],
        'fts3query-4.3': [r'SCAN t1 USING COVERING INDEX i1.*SCAN ft VIRTUAL TABLE INDEX (1:|[0-9]+:-1:0)', r'!USE TEMP B-TREE'],
        'fts3query-4.4': [r'SCAN t1 USING COVERING INDEX i1.*SEARCH bt USING INTEGER PRIMARY KEY \(rowid=\?\)', r'!USE TEMP B-TREE'],
        'fts3query-4.5': [r'SCAN t1 USING COVERING INDEX i1.*SEARCH bt USING INTEGER PRIMARY KEY \(rowid=\?\)', r'!USE TEMP B-TREE'],
    },
    'fts4min': {
        '1.1.1': [r'VIRTUAL TABLE INDEX (0:DESC|1:)', r'!USE TEMP B-TREE'],
        '1.1.2': [r'VIRTUAL TABLE INDEX 0:(ASC)?', r'!USE TEMP B-TREE'],
    },
    'fts5plan': {
        '1.1': [r'SCAN t1.*SCAN f1 VIRTUAL TABLE INDEX [0-9]+:(M1|1:12)'],
        '1.2': [r'SCAN f1 VIRTUAL TABLE INDEX [0-9]+:.*SCAN t1'],
        '1.3': [r'SCAN f1 VIRTUAL TABLE INDEX [0-9]+:(M1|1:12)', r'USE TEMP B-TREE FOR ORDER BY'],
        '1.4': [r'SCAN f1 VIRTUAL TABLE INDEX [0-9]+:', r'USE TEMP B-TREE FOR ORDER BY'],
        '1.5': [r'SCAN f1 VIRTUAL TABLE INDEX [0-9]+:(r|2:12)'],
    },
    'fts5join': {
        '1.1': [r'SCAN t1.*SCAN vt VIRTUAL TABLE INDEX [0-9]+:(=|-1:0)', r'!USE TEMP B-TREE'],
        '1.2': [r'SEARCH t1 USING COVERING INDEX i1 \(b>\?\)', r'SCAN vt VIRTUAL TABLE INDEX [0-9]+:(=|-1:0)', r'!USE TEMP B-TREE'],
        '1.3': [r'SEARCH t1 USING COVERING INDEX i1 \(b>\?\)', r'SCAN vt VIRTUAL TABLE INDEX [0-9]+:(=|-1:0)'],
        '1.4': [r'SCAN t1 USING COVERING INDEX i1', r'SCAN vt VIRTUAL TABLE INDEX [0-9]+:(=|-1:0)', r'!USE TEMP B-TREE'],
        '1.5': [r'SCAN vt VIRTUAL TABLE INDEX [0-9]+:[^ ]*(M1|1:12)', r'SEARCH t1 USING (INTEGER PRIMARY KEY|COVERING INDEX i1)'],
    },
    'fts3join': {'4.2': [r'SCAN t4.*SCAN ft4 VIRTUAL TABLE INDEX (3:|[0-9]+:[^ ]*1:12)', r'LEFT-JOIN']},
    'fts5trigram': {
        '6.1': [r'VIRTUAL TABLE INDEX [0-9]+:(L0|0:10)'],
        '6.2': [r'VIRTUAL TABLE INDEX [0-9]+:(G0|0:11)'],
        '6.3': [r'VIRTUAL TABLE INDEX [0-9]+:', r'!VIRTUAL TABLE INDEX [0-9]+:(L0|0:10)'],
        '6.4': [r'VIRTUAL TABLE INDEX [0-9]+:(G0|0:11)'],
        '6.5': [r'VIRTUAL TABLE INDEX [0-9]+:', r'!VIRTUAL TABLE INDEX [0-9]+:(L0|0:10)'],
        '6.6': [r'VIRTUAL TABLE INDEX [0-9]+:', r'!VIRTUAL TABLE INDEX [0-9]+:(G0|0:11)'],
    },
    'fts5trigram2': {'4.1': [r'VIRTUAL TABLE INDEX [0-9]+:(L0|0:10)']},
}

HELPER = r"""
# Original exact native graphs execute independently. Here each bit proves a
# constraint/order property from the actual plan, without inventing idxStr.
proc m19_fts_plan {sql clauses} {
  set plan [execsql "EXPLAIN QUERY PLAN $sql"]
  set result {}
  foreach clause $clauses {
    if {[string index $clause 0] eq "!"} {
      lappend result [expr {![regexp [string range $clause 1 end] $plan]}]
    } else {
      lappend result [regexp $clause $plan]
    }
  }
  return $result
}
"""


def port_plans(name, source):
    if name == 'fts3aux1':
        # Eight original glob assertions inspect the chosen auxiliary index,
        # not private node IDs or estimated row counts in the EQP envelope.
        # Keep each SQL query and require its exact original index number.
        def auxiliary_plan(match):
            identity, sql, index = match.groups()
            return ('do_test '+identity+' {\n  m19_fts_plan {'+sql+
                    '} {{SCAN terms VIRTUAL TABLE INDEX '+index+':}}\n} {1}')
        source, count = re.subn(
            r'do_execsql_test (2\.[12]\.1\.[1-6]) \{\n  EXPLAIN QUERY PLAN (.*?)\n\} '
            r'\{/\*SCAN terms VIRTUAL TABLE INDEX ([0-6]):\*/\}',
            auxiliary_plan, source)
        assert count == 8, (name, count)
        original_sort = '  do_execsql_test 2.3.1.$tn "EXPLAIN QUERY PLAN $sql" $res'
        assert source.count(original_sort) == 1
        source = source.replace(original_sort, '''  set clauses {{SCAN terms VIRTUAL TABLE INDEX 0:}}
  if {$sort} {
    lappend clauses {USE TEMP B-TREE FOR ORDER BY}
  } else {
    lappend clauses {!USE TEMP B-TREE FOR ORDER BY}
  }
  do_test 2.3.1.$tn [list m19_fts_plan $sql $clauses] {1 1}''')
        original = '  do_eqp_test $tn.eqp $sql $r1'
        assert source.count(original) == 1
        # The twelve-row indexed fixture permits either join direction. Both
        # require a real equality lookup; a pair of unrestricted scans fails.
        replacement = r'''  if {$tn in {4.2 4.3}} {
    set clauses {{SCAN x2.*SCAN terms VIRTUAL TABLE INDEX 1:}}
  } else {
    set clauses {{(SCAN terms VIRTUAL TABLE INDEX 0:.*SEARCH x3 USING COVERING INDEX i1 \(y=\?\))|(SCAN x3.*SCAN terms VIRTUAL TABLE INDEX 1:)}}
  }
  do_test $tn.eqp [list m19_fts_plan $sql $clauses] {1}'''
        return source.replace(original,replacement).replace('source $testdir/tester.tcl','source $testdir/tester.tcl\n'+HELPER)
    selected = PLANS[name]
    seen = set()
    def braced_end(start):
        assert source[start] == '{'
        depth, at = 1, start + 1
        while depth:
            assert at < len(source), (name, start)
            if source[at] == '\\':
                at += 2
                continue
            if source[at] == '{': depth += 1
            if source[at] == '}': depth -= 1
            at += 1
        return at
    edits = []
    for match in re.finditer(r'(?m)^do_eqp_test ([\w.-]+) ', source):
        identity = match.group(1)
        assert identity in selected and identity not in seen, (name, identity)
        seen.add(identity)
        sql_end = braced_end(match.end())
        sql = source[match.end():sql_end]
        at = sql_end
        while source[at].isspace(): at += 1
        if source[at] == '{': end = braced_end(at)
        else:
            end = source.index('\n', at)
        clauses = ' '.join('{'+pattern+'}' for pattern in selected[identity])
        expected = ' '.join('1' for _ in selected[identity])
        edits.append((match.start(), end, 'do_test '+identity+' {\n  m19_fts_plan '+sql+' {'+clauses+'}\n} {'+expected+'}'))
    for start, end, replacement in reversed(edits):
        source = source[:start] + replacement + source[end:]
    assert seen == selected.keys(), (name, seen, selected.keys())
    marker = 'set testprefix '+name
    if marker not in source:
        marker = 'set ::testprefix '+name
    if marker not in source:
        marker = 'source $testdir/tester.tcl'
    assert source.count(marker) == 1
    return source.replace(marker, marker+'\n'+HELPER)
