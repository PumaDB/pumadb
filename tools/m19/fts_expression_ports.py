"""Default FTS4 equivalents without filtering inputs by whether they pass."""
import json
import re
from admission import ROOT, STATE, require, sha, sha_text

CONTRACT = STATE / 'fts-expression-contracts.json'


def contracts(data=None):
    if data is None: data = json.loads(CONTRACT.read_text())
    require(data['sourceSha256'] == sha(ROOT/'vendor/sqlite/source'/data['source']), 'Expression source drift')
    receipt = ROOT/data['nativeBasicEvents']
    require(sha(receipt) == data['nativeBasicEventsSha256'], 'Basic grammar capture drift')
    rows = [json.loads(line) for line in receipt.read_text().splitlines()]
    require(rows == data['cases'], 'Basic grammar input/golden drift')
    require([r['id'] for r in rows] == [f'fts3expr2-{i}.{v}' for i in range(1,500) for v in range(1,5)],
            'Missing generated expression occurrence')
    from qualify_fts_schedules import assertions
    from admission import events
    original = ROOT/data['originalEvents']
    require(sha(original)==data['originalEventsSha256'] and sha(original.parent/'fts3expr2.test')==data['sourceSha256'],
            'Original generator capture drift')
    population = assertions(events(original))
    require(len(population)==len(rows)==1996, 'Original generator population drift')
    for row in rows:
        prior=population[row['id'],1]
        require(prior['command']=='test_fts3expr2 {'+row['query']+'}' and prior['expected']==row['expected'],
                'Generated expression input or original golden changed')
    return rows


def optional(query):
    # This corpus uses only the six original lower-case word/phrase choices.
    # Explicit AND/NOT always denotes optional enhanced grammar here.
    return re.search(r'\b(?:AND|NOT)\b', query) is not None


def balancing_exclusion(identity, occurrence):
    name=identity.removeprefix('fts3expr3-')
    if name.startswith('fault-1-oom-'):
        return 'Native allocation-failure position while balancing the original 12-by-12 grouped AND/OR expression; optional enhanced grammar and native allocator. The complete original faults execute independently.'
    if name.startswith(('1.','2.')):
        number=int(name.split('.')[1])
        require(2<=number<100, 'Shared singleton incorrectly excluded')
        return f'Original {number}-term explicit AND balancing query'+(' with random grouping' if name.startswith('2.') else '')+'; optional enhanced grammar.'
    if name.startswith('3.'):
        number=int(name.split('.')[1])
        require(number>=2, 'Shared two-term OR incorrectly excluded')
        branch=('two explicit AND subtrees joined by OR' if occurrence==1 else
                'grouped AND-of-OR generator beyond the depth limit' if number>=65 else 'grouped AND-of-OR generator')
        return f'Original {number}-entry {branch}; explicit optional enhanced grammar.'
    reasons={'4.1.1':'4999-term explicit AND rejection boundary',
             '4.1.2':'3999-term explicit AND acceptance boundary',
             '4.2':'depth-17 alternating grouped AND/OR generator'}
    if name in reasons: return reasons[name]+'; optional enhanced grammar, independently executed with its original golden.'
    require(name in [f'5.1.{i}' for i in range(2,9)], 'Unreviewed balancing exclusion')
    return 'Original final mixed tree contains explicit AND or NOT and grouped operands; optional enhanced grammar. The basic four-term OR control 5.1.1 remains retained.'


def source(name, original):
    modern = original.replace('set sqlite_fts3_enable_parentheses 1', 'set sqlite_fts3_enable_parentheses 0')
    if name == 'fts3expr2':
        rows = contracts()
        excluded = {r['id']: 'Explicit enhanced AND/NOT operator. Complete original enhanced execution retains this exact generated query and golden; optional grammar is outside the product profile.'
                    for r in rows if optional(r['query'])}
        # Hex encoding avoids Tcl substitutions in query strings and trees.
        decode = lambda s: '[encoding convertfrom utf-8 [binary format H* '+s.encode().hex()+']]'
        overrides = ['set ::m19_expr_contracts [dict create]']
        for r in rows:
            if not optional(r['query']) and (r['rc'] or r['actual'] != r['expected']):
                overrides.append('dict set ::m19_expr_contracts '+r['id']+' [list '+
                    ' '.join(decode(str(r[k])) for k in ('query','expected','rc','actual'))+']')
        before = '''proc do_exprparse_test {name expr tree} {
  uplevel do_test $name [list "test_fts3expr2 {$expr}"] [list $tree]
}'''
        after = '\n'.join(overrides)+r'''
proc m19_expr_error {expr} {
  list [catch {test_fts3expr2 $expr} msg] $msg
}
proc do_exprparse_test {name expr tree} {
  if {[regexp {\m(AND|NOT)\M} $expr]} {return}
  if {[dict exists $::m19_expr_contracts $name]} {
    lassign [dict get $::m19_expr_contracts $name] query original rc basic
    if {$query ne $expr || $original ne $tree} {error "expression input/golden drift: $name"}
    if {$rc} {
      uplevel do_test $name [list "m19_expr_error {$expr}"] [list [list $rc $basic]]
      return
    }
    set tree $basic
  }
  uplevel do_test $name [list "test_fts3expr2 {$expr}"] [list $tree]
}'''
        require(modern.count(before)==1, 'Expression generator helper drift')
        modern = modern.replace(before, after)
        note = ('Retain all 499 original generator iterations and all four variants before syntax classification. '
                'Exclude only the 782 explicit enhanced AND/NOT occurrences. Retain 1214 occurrences, including '
                'all 321 parentheses-only variants and all eight unparenthesized OR/implicit-AND precedence differences. '
                '908 keep their exact original tree golden; 306 have independently captured native basic-profile '
                'contracts, including two parse errors. Pin each changed query and original golden before using its '
                'basic golden. The complete 1996-assertion enhanced original executes independently. No input is '
                'selected by managed success, and optional grouping semantics receive no product-feature credit.')
        return modern, note, excluded
    require(name == 'fts3expr3', 'Unknown expression schedule')
    # Every omitted ordinary body contains explicit AND/NOT (i>1 in loops).
    # All original loops and their random generators still execute in the
    # independent enhanced original. The four shared bodies execute unchanged.
    modern = modern.replace('do_test ', 'm19_expr3_test ')
    marker = 'set ::testprefix fts3expr3'
    modern = modern.replace(marker, marker+'''
proc m19_expr3_test {name body expected} {
  if {$name ni {1.1 2.1 3.1 5.1.1}} {return}
  uplevel do_test $name [list $body] [list $expected]
}''')
    first = modern.index('do_faultsim_test fts3expr3-fault-1 ')
    last = modern.index('\n}\n', first)+3
    modern = modern[:first]+'# Native allocator faults on the enhanced AND/OR expression are profile-excluded.\n'+modern[last:]
    note = ('Retain all four shared basic-expression occurrences, including the actual managed parser and its '
            'production balancing routine for the four-term OR tree. Every remaining ordinary body contains '
            'explicit enhanced AND/NOT or grouped AND/OR; every original loop, large depth boundary and native '
            'allocator-fault position executes independently in the complete enhanced original. The managed '
            'schedule keeps the original shared bodies and goldens; it does not claim optional-grammar or '
            'native-allocation coverage. The exclusion list records every original occurrence, including duplicate IDs.')
    return modern, note, None
