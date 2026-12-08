#!/usr/bin/env python3
"""Measure join fanout/order with the unchanged M8 timing/checksum loop and independently native-created fixtures."""
import argparse
import ctypes
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('paired', ROOT / 'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec)
spec.loader.exec_module(paired)
digest = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--suite', choices=('small', 'order', 'null', 'group', 'constant', 'skip', 'prefix', 'tpch', 'partial', 'extrema', 'projected', 'derived', 'selectivity', 'inearly', 'aggdistinct', 'distinct', 'joindistinct', 'uniquetail', 'orwide', 'orset', 'reversejoin', 'limitorder', 'interstage', 'orcover', 'orjoins', 'sortlookup'), default='small')
    args = parser.parse_args()
    archives = {role: ROOT / getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role: paired.validate(folder) for role, folder in archives.items()}
    work = ROOT / 'artifacts/performance' / args.prefix
    work.mkdir(exist_ok=False)
    project = work / 'source'
    project.mkdir()
    original = ROOT / 'benchmarks/PumaDB.SqlBench/QueryBench.cs'
    source = original.read_text()
    start = source.index('    private static readonly Case[] Cases =')
    end = source.index('    internal static void Run(', start)
    definitions = '''    private static readonly Case[] Cases =
    [
        new("filtered_singleton_empty", "SELECT * FROM t302,t301 WHERE t302.x=5 AND t301.a=t302.y",256),
        new("filtered_singleton_reverse", "SELECT * FROM t301,t302 WHERE t302.x=5 AND t301.a=t302.y",256),
        new("filtered_singleton_match", "SELECT * FROM hit302,t301 WHERE hit302.x=4 AND t301.a=hit302.y",256),
        new("rowid_residual_join", "SELECT x.a,y.b FROM t301 x,t301 y WHERE x.a=y.a AND x.c=3 AND y.b=2",256),
        new("left_view_control", "SELECT * FROM big LEFT JOIN projected ON a=b LIMIT 10 OFFSET 98",128),
        new("point_control", "SELECT b,c FROM t301 WHERE a=1",256)
    ];

'''
    if args.suite == 'order':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("unique_outer_prefix", "SELECT e FROM t3,t4 WHERE b=c ORDER BY b,d",128),
        new("singleton_outer_prefix", "SELECT e FROM t3,t4 WHERE b=c AND t3.id=1 ORDER BY b,d",256),
        new("rowid_outer_prefix", "SELECT e FROM t3,t4 WHERE b=c ORDER BY t3.id,d",128),
        new("duplicate_outer_sort", "SELECT e FROM duplicates,t4 WHERE b=c ORDER BY b,d",128),
        new("nullable_outer_sort", "SELECT e FROM nullable,t4 WHERE b IS c ORDER BY b,d",128),
        new("point_control", "SELECT b FROM t3 WHERE id=1",256)
    ];

'''
    if args.suite == 'reversejoin':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("reverse_inner", "SELECT e FROM t3,t4 WHERE b=c ORDER BY b,d DESC",32),
        new("reverse_outer_limit", "SELECT e FROM t3,t4 WHERE b=c ORDER BY b DESC,d LIMIT 3 OFFSET 2",256),
        new("reverse_both", "SELECT e FROM t3,t4 WHERE b=c ORDER BY b DESC,d DESC",32),
        new("constant_order", "SELECT id,b FROM t3 ORDER BY abs(5)",64),
        new("forward_control", "SELECT e FROM t3,t4 WHERE b=c ORDER BY b,d",32),
        new("nullable_sort_control", "SELECT e FROM nullable,t4 WHERE b IS c ORDER BY b,d DESC",32),
        new("point_control", "SELECT b FROM t3 WHERE id=1",256)
    ];

'''
    if args.suite == 'limitorder':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("ordered_limit", "SELECT * FROM t3 ORDER BY b LIMIT 3",256),
        new("ordered_reverse_limit", "SELECT * FROM t3 ORDER BY b DESC,c DESC LIMIT 3 OFFSET 2",256),
        new("constant_row", "SELECT 5 ORDER BY 1",512),
        new("constant_compound", "SELECT 5 UNION ALL SELECT 3 ORDER BY 1",512),
        new("false_or", "SELECT count(*) FROM t3 WHERE b=1 OR false",256),
        new("covering_scan_control", "SELECT a,b,c FROM t3 ORDER BY a,c,b",16),
        new("point_control", "SELECT b,c FROM t3 WHERE rowid=1",256)
    ];

'''
    if args.suite == 'null':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("null_scalar", "SELECT b,c FROM t INDEXED BY abc WHERE a=1 ORDER BY b NULLS LAST,c",128),
        new("null_limit1", "SELECT b,c FROM t INDEXED BY bc ORDER BY b NULLS LAST,c LIMIT 1",256),
        new("null_in_prefix", "SELECT a,b,c FROM t INDEXED BY abc WHERE a IN(7,0,3,3,NULL) ORDER BY a,b NULLS LAST,c",64),
        new("null_skip_prefix", "SELECT a,c FROM t INDEXED BY abc WHERE b=10 ORDER BY a,c NULLS LAST",128),
        new("null_reverse", "SELECT b,c FROM t INDEXED BY abc WHERE a=1 ORDER BY b DESC NULLS FIRST,c DESC",128),
        new("point_control", "SELECT b,c FROM t WHERE id=1",256)
    ];

'''
    if args.suite == 'group':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("group_covering_reverse", "SELECT a,sum(v) FROM t INDEXED BY iav GROUP BY a ORDER BY a DESC",32),
        new("group_noncovering_reverse", "SELECT a,sum(v) FROM t INDEXED BY ia GROUP BY a ORDER BY a DESC",32),
        new("group_percentile_reverse", "SELECT a,median(v) FROM t INDEXED BY iav GROUP BY a ORDER BY a DESC",32),
        new("group_rowid_reverse_limit", "SELECT id,count(*) FROM t NOT INDEXED GROUP BY id ORDER BY id DESC LIMIT 10",128),
        new("group_mixed_reverse", "SELECT a,b,sum(v) FROM t INDEXED BY iabv GROUP BY a,b ORDER BY a DESC,b",32),
        new("group_forward_control", "SELECT a,sum(v) FROM t INDEXED BY iav GROUP BY a ORDER BY a",32)
    ];

'''
    if args.suite == 'constant':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("constant_literal_chain", "SELECT * FROM t1,t2,t3 WHERE t1.a=t2.a AND t2.a=t3.j AND t3.j=5 ORDER BY t1.a",64),
        new("constant_builtin_chain", "SELECT * FROM t1,t2,t3 WHERE t1.a=t2.a AND t2.a=t3.j AND t3.j=abs(5) ORDER BY t1.a",64),
        new("constant_missing_chain", "SELECT * FROM t1,t2,t3 WHERE t1.a=t2.a AND t2.a=t3.j AND t3.j=0 ORDER BY t1.a",128),
        new("constant_union_unary", "SELECT * FROM t1,v4 WHERE t1.a=+5 AND v4.a=t1.a",128),
        new("constant_volatile_control", "SELECT * FROM t1,t2,t3 WHERE t1.a=t2.a AND t2.a=t3.j AND t3.j=coalesce(5,random()) ORDER BY t1.a",64),
        new("point_control", "SELECT b,c FROM t1 WHERE a=5",256)
    ];

'''
    if args.suite == 'skip':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("skip_intermediate_rowid", "SELECT d FROM t WHERE a=1 AND c=32",256),
        new("skip_intermediate_without_rowid", "SELECT d FROM w WHERE a=1 AND c=32",256),
        new("skip_missing_first_rowid", "SELECT d FROM t WHERE a=99 AND c=32",256),
        new("skip_missing_first_without_rowid", "SELECT d FROM w WHERE a=99 AND c=32",256),
        new("skip_leading_unary_control", "SELECT d FROM t WHERE +a=1 AND c=32",256),
        new("point_control", "SELECT d FROM t WHERE a=1 AND b=1 AND c=32",256)
    ];

'''
    if args.suite == 'prefix':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("ordered_skip_forward", "SELECT a,c FROM t WHERE b=10 ORDER BY a,c",64),
        new("ordered_skip_reverse", "SELECT a,c FROM t WHERE b=10 ORDER BY a DESC,c DESC",64),
        new("ordered_skip_range", "SELECT a,b,c FROM t WHERE c BETWEEN 1000 AND 1010 ORDER BY a,b,c",64),
        new("ordered_in_prefix", "SELECT a,b,c FROM t WHERE a IN(7,0,3,3,NULL) ORDER BY a,b,c",16),
        new("ordered_in_limit1", "SELECT a,b,c FROM t WHERE a IN(7,0,3,3,NULL) ORDER BY a,b,c LIMIT 1",128),
        new("point_control", "SELECT b,c FROM t WHERE id=1",256)
    ];

'''
    if args.suite == 'partial':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("partial_constant_scan", "SELECT a,b,c FROM t INDEXED BY partial_i WHERE a='two' ORDER BY b,c",16),
        new("partial_constant_aggregate", "SELECT a,sum(b),count(*) FROM t INDEXED BY partial_i WHERE a='two'",32),
        new("partial_constant_reverse", "SELECT a,b,c FROM t INDEXED BY partial_i WHERE a='two' ORDER BY b DESC,c DESC LIMIT 10",128),
        new("partial_noncovering_control", "SELECT a,b,extra FROM t INDEXED BY partial_i WHERE a='two' AND b>=4000",32),
        new("ordinary_covering_control", "SELECT b,c FROM t INDEXED BY ordinary_i WHERE b>=4000 ORDER BY b,c",32),
        new("point_control", "SELECT b,c FROM t WHERE id=1",256)
    ];

'''
    if args.suite == 'extrema':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("expression_min", "SELECT min(b+c) FROM t",256),
        new("expression_max", "SELECT max(b+c) FROM t",256),
        new("scalar_rowid_extremum", "SELECT a FROM t WHERE rowid=(SELECT max(rowid) FROM t)",256),
        new("scalar_index_seek", "SELECT a FROM t WHERE b=(SELECT b FROM bounds WHERE id=1)",256),
        new("reversed_expression_control", "SELECT min(c+b) FROM t",32),
        new("point_control", "SELECT b,c FROM t WHERE a=1",256)
    ];

'''
    if args.suite == 'projected':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("bare_min", "SELECT a,min(b) FROM t",256),
        new("wrapped_max", "SELECT a,max(b)+4 FROM t",256),
        new("coalesced_min", "SELECT coalesce(min(b),-1),a FROM t",256),
        new("duplicate_min", "SELECT a,min(b),min(b) FROM t",256),
        new("reversed_expression_control", "SELECT a,min(c+b) FROM t",32),
        new("point_control", "SELECT b,c FROM t WHERE a=1",256)
    ];

'''
    if args.suite == 'derived':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("derived_order_stream", "WITH q(x,y) AS(SELECT a,b FROM t INDEXED BY ab ORDER BY a,b LIMIT -1) SELECT x,y,v FROM q LEFT JOIN u ON k=y ORDER BY x,y",16),
        new("derived_order_materialized", "WITH q(x,y) AS MATERIALIZED(SELECT a,b FROM t INDEXED BY ab ORDER BY a,b) SELECT x,y,v FROM q LEFT JOIN u ON k=y ORDER BY x,y",16),
        new("derived_partial_blocks", "WITH q(x,y) AS(SELECT a,b FROM t INDEXED BY ab ORDER BY a,b LIMIT -1) SELECT x,y,v FROM q LEFT JOIN u ON k=y ORDER BY x,y DESC",16),
        new("derived_partial_limit", "WITH q(x,y) AS(SELECT a,b FROM t INDEXED BY ab ORDER BY a,b LIMIT -1) SELECT x,y,v FROM q LEFT JOIN u ON k=y ORDER BY x,y DESC LIMIT 5 OFFSET 2",128),
        new("reversed_first_control", "WITH q(x,y) AS(SELECT a,b FROM t INDEXED BY ab ORDER BY a,b LIMIT -1) SELECT x,y,v FROM q LEFT JOIN u ON k=y ORDER BY x DESC,y",16),
        new("point_control", "SELECT a,b FROM t WHERE id=1",256)
    ];

'''
    if args.suite == 'selectivity':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("half_unforced", "SELECT * FROM t WHERE a='abc'",128),
        new("half_index_control", "SELECT * FROM t INDEXED BY i1 WHERE a='abc'",128),
        new("half_scan_control", "SELECT * FROM t NOT INDEXED WHERE a='abc'",128),
        new("missing_unforced", "SELECT * FROM t WHERE a='absent'",256),
        new("missing_index_control", "SELECT * FROM t INDEXED BY i1 WHERE a='absent'",256),
        new("point_control", "SELECT a,b,c FROM t WHERE rowid=1",256)
    ];

'''
    if args.suite == 'inearly':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("missing_fixed_prefix", "SELECT d FROM t1 WHERE a=99 AND b IN(200,205,201,204) AND c IN(304,302,309,308)",256),
        new("missing_middle_prefix", "SELECT d FROM t1 WHERE a=100 AND b IN(999,998,997,996) AND c IN(304,302,309,308)",256),
        new("matching_suffixes", "SELECT d FROM t1 WHERE a=100 AND b IN(200,201,202,204) AND c IN(300,302,301,305) ORDER BY +d",256),
        new("leading_in_control", "SELECT d FROM t1 WHERE a IN(98,99,100,101) AND b=200 AND c=300",256),
        new("single_in_control", "SELECT d FROM t1 WHERE a=100 AND b IN(200,201,202,204)",256),
        new("point_control", "SELECT a,b,c,d FROM t1 WHERE rowid=1",256)
    ];

'''
    if args.suite == 'aggdistinct':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("distinct_ordered", "SELECT count(DISTINCT b) FROM big INDEXED BY ib",16),
        new("distinct_unordered_control", "SELECT count(DISTINCT b) FROM big NOT INDEXED",16),
        new("distinct_grouped", "SELECT a,count(DISTINCT b) FROM big INDEXED BY iab GROUP BY a",16),
        new("distinct_original_join", "SELECT count(DISTINCT a) FROM t2,t1",128),
        new("distinct_narrow_table", "SELECT count(DISTINCT a) FROM t4",256),
        new("point_control", "SELECT a,b FROM big WHERE rowid=1",256)
    ];

'''
    if args.suite == 'distinct':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("distinct_sorted", "SELECT DISTINCT a,b FROM big NOT INDEXED ORDER BY a,b",16),
        new("distinct_top10", "SELECT DISTINCT a,b FROM big NOT INDEXED ORDER BY a,b LIMIT 10 OFFSET 7",16),
        new("separate_order_control", "SELECT DISTINCT a,b FROM big NOT INDEXED ORDER BY +b,a",16),
        new("fixed_unique", "SELECT DISTINCT b FROM u WHERE a=3",32),
        new("nullable_unique_control", "SELECT DISTINCT b FROM nullable WHERE a=3",32),
        new("point_control", "SELECT a,b FROM big WHERE rowid=1",256)
    ];

'''
    if args.suite == 'joindistinct':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("ordered_distinct_join", "SELECT DISTINCT t2.x FROM t1,t2 ORDER BY t2.x",16),
        new("cross_order_control", "SELECT DISTINCT t2.x FROM t1 CROSS JOIN t2 ORDER BY t2.x",16),
        new("projected_suffix_control", "SELECT DISTINCT t2.x,t1.y FROM t1,t2 ORDER BY t2.x,t1.y",8),
        new("distinct_limit", "SELECT DISTINCT t2.x FROM t1,t2 ORDER BY t2.x LIMIT 10 OFFSET 7",32),
        new("non_distinct_control", "SELECT t2.x FROM t1,t2 ORDER BY t2.x LIMIT 10",128),
        new("point_control", "SELECT x FROM t2 WHERE rowid=1",256)
    ];

'''
    if args.suite == 'tpch':
        tpch = (ROOT / 'vendor/sqlite/source/test/tpch01.test').read_text()
        star = (ROOT / 'vendor/sqlite/source/test/starschema1.test').read_text()
        owner = ROOT / 'tests/PumaDB.SqliteParityTests/Cases/M19TpchPlanningTests.cs'
        population = owner.read_text().split('private const string Population = """', 1)[1].split('""";', 1)[0]
        setup = tpch.split('do_execsql_test tpch01-1.0 {', 1)[1].split('\n} {}', 1)[0]
        market = tpch.split('set ::eqpres [db eval {EXPLAIN QUERY PLAN', 1)[1].split('}]', 1)[0]
        revenue = tpch.split('do_eqp_test tpch01-1.2 {', 1)[1].split('\n} {', 1)[0]
        star_setup = star.split('do_execsql_test 1.1 {', 1)[1].split('\n}\ndo_execsql_test 1.2', 1)[0]
        def star_query(case):
            return star.split('do_execsql_test 1.' + str(case) + ' {', 1)[1].split('\n} {', 1)[0].replace('EXPLAIN QUERY PLAN', '', 1)
        queries = [('tpch_market_share', market, 8), ('tpch_revenue', revenue, 8),
                   ('star_four_tables', star_query(2), 64), ('star_nine_tables', star_query(7), 64),
                   ('star_sixtyfour_tables', star_query(9), 8), ('point_control', 'SELECT c_name FROM customer WHERE rowid=1', 256)]
        definitions = '    private static readonly Case[] Cases =\n    [\n' + ',\n'.join(
            '        new(' + json.dumps(name) + ',' + json.dumps(sql) + ',' + str(iterations) + ')'
            for name, sql, iterations in queries) + '\n    ];\n\n'
    if args.suite == 'uniquetail':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("rowid_expression_limit", "SELECT id,a,b FROM t NOT INDEXED ORDER BY id,a+b,id||b LIMIT 3 OFFSET 2",128),
        new("rowid_reverse_limit", "SELECT id,a,b FROM t NOT INDEXED ORDER BY id DESC,b ASC LIMIT 3",128),
        new("unique_index_tail", "SELECT id,a,b FROM t INDEXED BY ta ORDER BY a,b DESC LIMIT 3",128),
        new("singleton_tail", "SELECT id,a,b FROM t WHERE a=8 ORDER BY b,id DESC",256),
        new("nonunique_sort_control", "SELECT id,a,b FROM t INDEXED BY tb ORDER BY b,a DESC LIMIT 3",32),
        new("point_control", "SELECT a,b FROM t WHERE id=1",256)
    ];

'''
    if args.suite == 'orwide':
        or_original = (ROOT / 'vendor/sqlite/source/test/where7.test').read_text()
        def or_query(number):
            return or_original.split('do_test where7-2.' + str(number) + '.2 {', 1)[1].split('count_steps_sort {', 1)[1].split('\n  }', 1)[0]
        queries = [('wide_or_empty_range', or_query(351), 128), ('wide_or_mixed', or_query(766), 128),
                   ('wide_or_rowid_ranges', or_query(58), 128),
                   ('high_selectivity_control', 'SELECT a FROM t3 WHERE b>0 OR c>0', 16),
                   ('covering_scan_control', 'SELECT a,b,c FROM t3', 16),
                   ('point_control', 'SELECT b,c FROM t3 WHERE a=25', 256)]
        definitions = '    private static readonly Case[] Cases =\n    [\n' + ',\n'.join(
            '        new(' + json.dumps(name) + ',' + json.dumps(sql) + ',' + str(iterations) + ')'
            for name, sql, iterations in queries) + '\n    ];\n\n'
    if args.suite == 'orset':
        definitions = '''    private static readonly Case[] Cases =
    [
        new("composite_or", "SELECT * FROM t10 WHERE a=1 AND (b=2 OR b=3)",128),
        new("composite_or_reversed", "SELECT * FROM t10 WHERE a=1 AND (2=b OR 3=b)",128),
        new("composite_or_null_duplicate", "SELECT * FROM t10 WHERE a=1 AND (b=2 OR b=3 OR b=NULL OR b=2)",128),
        new("nullable_is_control", "SELECT * FROM t10 WHERE a=1 AND (b IS NULL OR b=3)",16),
        new("expression_scan_control", "SELECT * FROM t10 WHERE a=1 AND (b=2 OR b+0=3)",16),
        new("point_control", "SELECT b,c FROM t10 WHERE rowid=25",256)
    ];

'''
    if args.suite == 'sortlookup':
        membership = 'a IN (' + ','.join(map(str,range(1,21))) + ')'
        scalar = 'a=CASE WHEN d IS NOT NULL THEN e ELSE f END'
        cases = [('in_before_scalar', 'SELECT a FROM t1 JOIN t2 WHERE ' + membership + ' AND ' + scalar + ' ORDER BY a', 16),
                 ('scalar_before_in_control', 'SELECT a FROM t1 JOIN t2 WHERE ' + scalar + ' AND ' + membership + ' ORDER BY a', 16),
                 ('missing_scalar', 'SELECT a FROM t1 JOIN missing WHERE ' + membership + ' AND ' + scalar + ' ORDER BY a', 16),
                 ('in_subquery_scalar', 'SELECT a FROM t1 JOIN t2 WHERE a IN (SELECT k FROM keys) AND ' + scalar + ' ORDER BY a', 16),
                 ('in_only_control', 'SELECT a FROM t1 WHERE ' + membership + ' ORDER BY a', 128),
                 ('point_control', 'SELECT b,c FROM t1 WHERE a=17', 256)]
        definitions = '    private static readonly Case[] Cases =\n    [\n' + ',\n'.join(
            '        new(' + json.dumps(name) + ',' + json.dumps(sql) + ',' + str(batches) + ')' for name, sql, batches in cases) + '\n    ];\n\n'
    if args.suite in ('orcover', 'orjoins'):
        ledger = json.loads((ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json').read_text())
        owner_name = 'M19OrCoveringWorkTests.cs' if args.suite == 'orcover' else 'M19OrJoinWorkTests.cs'
        or_source = next(f for f in ledger['files'] if f['owner'].endswith('/' + owner_name))
        by_id = {c['id']: c for c in or_source['cases']}
        if args.suite == 'orcover':
            cases = [('two_covering_arms', by_id['whereD-6.2.2']['sql'], 256),
                     ('mixed_covering_arms', by_id['whereD-6.3.2']['sql'], 256),
                     ('scalar_bound_covering', by_id['whereD-3.4.2']['sql'], 256),
                     ('noncovering_control', 'SELECT e FROM x1 WHERE b=2 OR c=7', 256),
                     ('broad_covering_control', 'SELECT rowid FROM x1 WHERE b>0 OR c>0', 16),
                     ('point_control', 'SELECT e FROM x1 WHERE rowid=1', 256)]
        else:
            cases = [('two_or_groups', by_id['where8-3.5']['sql'], 128),
                     ('two_independent_groups', by_id['where8-3.8']['sql'], 128),
                     ('scan_outer_indexed_inner', by_id['where8-3.9']['sql'], 8),
                     ('correlated_scalar_key', by_id['where8-3.15']['sql'], 8),
                     ('indexed_join_control', 'SELECT a,d FROM t1,t2 WHERE a=d AND a=2', 256),
                     ('point_control', 'SELECT b,c FROM t1 WHERE rowid=1', 256)]
        definitions = '    private static readonly Case[] Cases =\n    [\n' + ',\n'.join(
            '        new(' + json.dumps(name) + ',' + json.dumps(sql) + ',' + str(batches) + ')' for name, sql, batches in cases) + '\n    ];\n\n'
    if args.suite == 'interstage':
        ledger = json.loads((ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json').read_text())
        interstage = next(f for f in ledger['files'] if f['path'] == 'test/whereN.test')['cases'][0]
        original_query = interstage['sql']
        cases = [(name, original_query.replace('$DSNAME', "'" + value + "'"), batches) for name, value, batches in
                 [('sparse_ordered', 'ds-two', 128), ('dense_ordered', 'ds-one', 16), ('missing_ordered', 'missing', 256)]]
        cases += [('sparse_unordered_control', original_query.replace('$DSNAME', "'ds-two'").replace('ORDER BY V.vid desc', ''), 128),
                  ('covering_scan_control', 'SELECT vid FROM violation ORDER BY vid', 16),
                  ('point_control', 'SELECT rid FROM violation WHERE rowid=1', 256)]
        definitions = '    private static readonly Case[] Cases =\n    [\n' + ',\n'.join(
            '        new(' + json.dumps(name) + ',' + json.dumps(sql) + ',' + str(batches) + ')' for name, sql, batches in cases) + '\n    ];\n\n'
    source = source[:start] + definitions + source[end:]
    if args.suite == 'tpch':
        # Keep all 64 tables and the same warmups, samples and measured work;
        # four full preparations make the wide case a bounded timing batch.
        source = source.replace('checked(250*prepareScale)',
            'checked((test.Name=="star_sixtyfour_tables"?4:250)*prepareScale)')
    source = source.replace('kind = "paired-m8-queries"', f'kind = "m19-{args.suite}-join-supplement"')
    source = source.replace('Run(string root, string output)', 'Run(string root, string output, string preparedSeed)')
    source = source.replace('Check(NativeQuery.Fixture(seed));', 'File.Copy(preparedSeed, seed);')
    source = source.replace('version = "m8-queries-v1", rows = 2048, secondaryRows = 64',
        'version = "m19-small-join-v1", rows = 2, secondaryRows = 1, leftViewRows = 100' if args.suite == 'small' else
        'version = "m19-order-join-v1", rows = 128, secondaryRows = 514' if args.suite == 'order' else
        'version = "m19-reverse-join-v1", rows = 128, secondaryRows = 514' if args.suite == 'reversejoin' else
        'version = "m19-limit-order-v1", rows = 4096, secondaryRows = 0' if args.suite == 'limitorder' else
        'version = "m19-interstage-v1", rows = 2054, secondaryRows = 27' if args.suite == 'interstage' else
        'version = "m19-sort-lookup-v1", rows = 50, secondaryRows = 500' if args.suite == 'sortlookup' else
        'version = "m19-or-cover-v1", rows = 4100, secondaryRows = 4102' if args.suite == 'orcover' else
        'version = "m19-or-joins-v1", rows = 4106, secondaryRows = 10' if args.suite == 'orjoins' else
        'version = "m19-null-order-v1", rows = 4096, secondaryRows = 0' if args.suite == 'null' else
        'version = "m19-group-order-v1", rows = 4096, secondaryRows = 0' if args.suite == 'group' else
        'version = "m19-constant-join-v1", rows = 2048, secondaryRows = 4096' if args.suite == 'constant' else
        'version = "m19-intermediate-skip-v1", rows = 4000, secondaryRows = 4000' if args.suite == 'skip' else
        'version = "m19-ordered-prefix-v1", rows = 8192, secondaryRows = 0' if args.suite == 'prefix' else
        'version = "m19-partial-constant-v1", rows = 8192, secondaryRows = 0' if args.suite == 'partial' else
        'version = "m19-expression-extrema-v1", rows = 2048, secondaryRows = 3' if args.suite in ('extrema', 'projected') else
        'version = "m19-derived-order-v1", rows = 4096, secondaryRows = 4096' if args.suite == 'derived' else
        'version = "m19-whereg-selectivity-v1", rows = 200, secondaryRows = 0' if args.suite == 'selectivity' else
        'version = "m19-in-earlyout-v1", rows = 100, secondaryRows = 0' if args.suite == 'inearly' else
        'version = "m19-aggregate-distinct-v1", rows = 4096, secondaryRows = 18' if args.suite == 'aggdistinct' else
        'version = "m19-distinct-sort-unique-v1", rows = 4096, secondaryRows = 8192' if args.suite == 'distinct' else
        'version = "m19-distinct-join-order-v1", rows = 64, secondaryRows = 512' if args.suite == 'joindistinct' else
        'version = "m19-unique-order-tail-v1", rows = 4096, secondaryRows = 0' if args.suite == 'uniquetail' else
        'version = "m19-wide-or-v1", rows = 4096, secondaryRows = 100' if args.suite == 'orwide' else
        'version = "m19-or-set-seek-v1", rows = 4098, secondaryRows = 0' if args.suite == 'orset' else
        'version = "m19-tpch-star-v1", rows = 4096, secondaryRows = 2078, starTables = 64, starRows = 0')
    (project / 'QueryBench.cs').write_text(source)
    (project / 'Program.cs').write_text('''using System.Runtime.InteropServices;
NativeLibrary.SetDllImportResolver(typeof(QueryBench).Assembly, (name, assembly, path) =>
    name == "pumadb_query_bench" ? NativeLibrary.Load(Path.Combine(args[0], "artifacts/native/query/libpumadb_query_bench.dylib")) : 0);
QueryBench.Run(args[0], args[1], args[2]);
''')
    reference = archives['baseline'] / 'PumaDB.SqlBench/PumaDB.dll'
    (project / 'SmallJoinBench.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
  <ItemGroup><Reference Include="PumaDB"><HintPath>{escape(str(reference))}</HintPath></Reference></ItemGroup>
</Project>
''')
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind=f'm19-{args.suite}-join-supplement', configuration=dict(vars(args), repeats=2),
        startedUtc=paired.baseline.now(), provenance=proofs, scriptSha256=digest(Path(__file__)),
        originalHarnessSha256=digest(original), sourceFiles={p.name: digest(p) for p in project.iterdir()}, runs=[],
        caveat='Supplemental SQL identities and paired preparation/execution measurements; suite-specific counts are recorded below and never added to the 448. Native creates the recorded full fixture. Small suite: original where3 two-row/one-row analyzed fixture, matching singleton and 100-row LEFT-view controls. Order suite: 128 outer keys, four inner rows per key, two NULL inner rows and separate duplicate/nullable outer controls. Original M8 timing/checksum/reset loop, held WAL/NORMAL, 128 cache pages, no mmap, one worker, three warmups and seven alternating samples. Two reversed AB/BA process pairs use untiered .NET. Native execution batching and library are unchanged; only case definitions, fixture copy and report metadata change.')
    fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t301(a INTEGER PRIMARY KEY,b,c);CREATE INDEX t301c ON t301(c);
INSERT INTO t301 VALUES(1,2,3),(2,2,3);
CREATE TABLE t302(x,y);INSERT INTO t302 VALUES(4,5);
CREATE TABLE hit302(x,y);INSERT INTO hit302 VALUES(4,1);
CREATE TABLE big(a INTEGER PRIMARY KEY);
WITH RECURSIVE c(n) AS(VALUES(1) UNION ALL SELECT n+1 FROM c WHERE n<100) INSERT INTO big SELECT n FROM c;
CREATE VIEW projected(b) AS SELECT a FROM big;
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
    if args.suite in ('order', 'reversejoin'):
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t3(id INTEGER PRIMARY KEY,b NOT NULL);CREATE UNIQUE INDEX i3 ON t3(b);
CREATE TABLE t4(c,d,e);CREATE UNIQUE INDEX i4 ON t4(c,d);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<128) INSERT INTO t3 SELECT x,129-x FROM n;
INSERT INTO t4 SELECT b,v.column1,b||':'||v.column1 FROM t3 CROSS JOIN (VALUES(4),(2),(1),(3)) AS v;
INSERT INTO t4 VALUES(NULL,2,'null-2'),(NULL,1,'null-1');
CREATE TABLE duplicates(id INTEGER PRIMARY KEY,b);CREATE INDEX duplicates_b ON duplicates(b);
INSERT INTO duplicates SELECT * FROM t3;INSERT INTO duplicates(b) VALUES(1),(2);
CREATE TABLE nullable(id INTEGER PRIMARY KEY,b UNIQUE);INSERT INTO nullable SELECT * FROM t3;
INSERT INTO nullable(b) VALUES(NULL),(NULL);
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
    if args.suite == 'reversejoin':
        report['fixtureSources'] = {path: digest(ROOT / path) for path in
            ['vendor/sqlite/source/test/orderby1.test', 'vendor/sqlite/source/test/where.test', 'vendor/sqlite/source/test/where2.test']}
        report['caveat'] += ' Reverse-join suite: complete 128-row unique outer and 512-row inner fixture from the existing order suite, with NULL/duplicate controls. Reverse inner/outer/both traversals, LIMIT/OFFSET, constant ordering, forward and point controls retain identical M8 timing/reset/checksum loops. Fourteen supplemental measurements; not part of the historical448.'
    if args.suite == 'limitorder':
        fixture_sql = '''
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t3(a,b,c);CREATE INDEX i3a ON t3(a);CREATE INDEX i3bc ON t3(b,c);CREATE INDEX i3acb ON t3(a,c,b);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096)
INSERT INTO t3 SELECT x,4097-x,(x+1)*(x+1) FROM n;
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
'''
        report['fixtureSources'] = {path: digest(ROOT / path) for path in
            ['vendor/sqlite/source/test/orderby1.test', 'vendor/sqlite/source/test/where.test']}
        report['caveat'] += ' Ordered-LIMIT suite: original where-6.14 schema with a supplemental complete4096-row population and ANALYZE. Forward/reverse bounded scans, original constant-row and UNION ALL sorting, literal-false OR, covering-scan and point controls. The100-row original still executes independently. Identical M8 timing/checksum/reset loop; fourteen measures outside the historical448.'
    if args.suite == 'null':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(id INTEGER PRIMARY KEY,a,b,c);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096)
INSERT INTO t SELECT x,x%8,CASE WHEN x%11=0 THEN NULL ELSE (x/8)%32 END,CASE WHEN x%17=0 THEN NULL ELSE x END FROM n;
CREATE INDEX abc ON t(a,b,c);CREATE INDEX bc ON t(b,c);
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Null suite: all 4,096 original fixture rows, two covering indexes, explicit NULL placement with scalar/IN/skip-scan prefixes, reverse ordering and LIMIT 1. SQL forces the same declared index on both engines; point control remains unhinted. The M8 timing/checksum loop is unchanged.'
    if args.suite == 'group':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(id INTEGER PRIMARY KEY,a,b,v REAL);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096)
INSERT INTO t SELECT x,CASE WHEN x%31=0 THEN NULL ELSE x%512 END,'b'||(x%3),x*0.25 FROM n;
CREATE INDEX ia ON t(a);CREATE INDEX iav ON t(a,v);CREATE INDEX iabv ON t(a,b DESC,v);
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Group suite: all 4,096 rows, NULL groups, covering/noncovering reverse SUM, median, mixed-direction grouping, rowid reverse LIMIT and an unchanged forward SUM control. Forced indexes match on both engines. The M8 timing/checksum loop is unchanged.'
    if args.suite == 'constant':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t1(a INT PRIMARY KEY,b,c,d,e);CREATE TABLE t2(a INT PRIMARY KEY,f,g,h,i);
CREATE TABLE t3(a INT PRIMARY KEY,j,k,l,m);
CREATE VIEW v4 AS SELECT * FROM t2 UNION ALL SELECT * FROM t3;
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048)
INSERT INTO t1 SELECT x,x,x,x,x FROM n;
INSERT INTO t2 SELECT * FROM t1;INSERT INTO t3 SELECT * FROM t1;
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Constant suite: three complete 2,048-row tables from the whereL schema, no ANALYZE (matching the original), literal/builtin/missing constant chains, a unary-constant UNION join and unchanged volatile/point controls. The UNION constant is an explicit unary SQL expression; parameter rebinding is tested separately, not claimed as benchmarked here. The native fixture and M8 timing/checksum loop are unchanged.'
    if args.suite == 'skip':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(a,b,c,d,PRIMARY KEY(a,b,c));
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000)
INSERT INTO t SELECT 1,1,x,printf('x%04d',x) FROM n;
INSERT INTO t SELECT 2,1,c,d FROM t;INSERT INTO t SELECT a,2,c,d FROM t;
CREATE TABLE w(a,b,c,d,PRIMARY KEY(a,b,c)) WITHOUT ROWID;INSERT INTO w SELECT * FROM t;
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Skip suite: complete original 1,000-row skipscan3 population extended to four distinct leading/middle prefixes (4,000 rows per rowid/WITHOUT ROWID table). Matching and missing first-key probes, unchanged unary-leading skip and full-key point controls. Native builds and analyzes both complete populations; the original M8 timing/checksum loop is unchanged.'
    if args.suite == 'prefix':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(id INTEGER PRIMARY KEY,a,b,c);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<8192)
INSERT INTO t SELECT x,x%8,(x/8)%32,x FROM n;
CREATE INDEX abc ON t(a,b,c);ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Prefix suite: all 8,192 rows and real STAT1 estimates, ordered forward/reverse skip scans, suffix range, unordered duplicate/NULL IN inputs, LIMIT 1 and an unchanged rowid point control. Native creates the complete fixture. Both engines receive identical unhinted SQL; the original M8 timing/checksum/reset loop is unchanged.'
    if args.suite == 'partial':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT,b REAL,c TEXT,extra TEXT);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<8192)
INSERT INTO t SELECT x,CASE WHEN x%2=0 THEN 'two' ELSE 'other' END,x,printf('c%05d',x),printf('%0500d',x) FROM n;
CREATE INDEX partial_i ON t(b,c) WHERE a='two';CREATE INDEX ordinary_i ON t(b,c);
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Partial suite: all 8,192 rows with 500-byte unrelated payloads, a 4,096-row partial index and complete ordinary index. Constant covering scan, aggregate and reverse LIMIT, plus noncovering, ordinary covering and rowid point controls. Native creates and analyzes the complete fixture; identical M8 timing/checksum/reset loop on both engines.'
    if args.suite in ('extrema', 'projected'):
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(a INTEGER PRIMARY KEY,b INT,c INT);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048)
INSERT INTO t SELECT x,x,CASE WHEN x%17=0 THEN NULL ELSE 4096-x*2 END FROM n;
CREATE INDEX tbc ON t(b+c);CREATE INDEX tb ON t(b);
CREATE TABLE bounds(id INTEGER PRIMARY KEY,b);INSERT INTO bounds VALUES(1,1024),(2,NULL),(3,4096);
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Extrema/projected suites: 2,048 rows with NULL expression keys, an exact b+c expression index, a separate b index, and three scalar-bound rows. Extrema tests expression min/max and scalar bounds; projected tests bare columns, scalar wrappers and shared aggregate aliases. Reversed c+b full-scan and point controls retain identical SQL and the original M8 timing/checksum/reset loop. These supplement the original minmax/minmax2 fixtures; they do not replace or inflate their assertions.'
    if args.suite == 'derived':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b TEXT);CREATE INDEX ab ON t(a,b);
CREATE TABLE u(k TEXT PRIMARY KEY,v TEXT) WITHOUT ROWID;
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096)
INSERT INTO t SELECT x,(x-1)/64,printf('%05d',4096-x) FROM n;
INSERT INTO u SELECT b,printf('%0128d',id) FROM t;
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Derived suite: all 4,096 rows and 64 equal-prefix groups, a covering (a,b) index and 4,096 primary-key lookup rows with 128-byte payloads. Streaming/materialized full ordering, per-prefix sorting and LIMIT/OFFSET, reversed-first-key full-sort and rowid point controls. Source-column ORDER BY spellings keep both old/new engines semantically correct; separate parity tests cover the newly fixed CTE ordinal/alias binding. Identical M8 timing/checksum/reset loop; no change to the original 448 identities.'
    if args.suite == 'selectivity':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(a,b,c);CREATE INDEX i1 ON t(a,b);
WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<99)
INSERT INTO t SELECT 'abc',x,x FROM n;
INSERT INTO t SELECT 'def',b,c FROM t;
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['caveat'] += ' Selectivity suite: exact 200-row/two-key population and (a,b) index shape from whereG-5.2, with native ANALYZE and no STAT4. Unforced half-population and absent-key queries plus forced index/full-scan and rowid controls quantify actual access costs. Bound/null/likelihood semantics remain separate tests. Identical M8 timing/checksum/reset loop; not part of the 448.'
    if args.suite == 'inearly':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t1(a,b,c,d);
WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<100)
INSERT INTO t1 SELECT 100,200+x/2,300+x/5,x FROM c;
CREATE INDEX t1abc ON t1(a,b,c);ANALYZE;
UPDATE sqlite_stat1 SET stat='1000000 500000 500 50';ANALYZE sqlite_master;
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/in6.test': digest(ROOT / 'vendor/sqlite/source/test/in6.test')}
        report['caveat'] += ' IN early-out suite: all 100 original in6 rows, exact integer divisions, composite index and original 1000000/500000/500/50 STAT1 override. Fixed-leading and middle-prefix misses, original matching suffix combinations, leading-IN, single-IN and rowid controls. Original M8 timing/checksum/reset loop; these supplemental identities never enter the 448.'
    if args.suite == 'aggdistinct':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE big(a,b);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096)
INSERT INTO big SELECT x%8,x%2048 FROM n;
CREATE INDEX ib ON big(b);CREATE INDEX iab ON big(a,b);
CREATE TABLE t1(a,b,c);CREATE TABLE t2(d,e,f);
INSERT INTO t1 VALUES(1,1,1),(2,2,2),(3,3,3),(4,1,4),(5,2,1),
 (5,3,2),(4,1,3),(3,2,4),(2,3,1),(1,1,2);
INSERT INTO t2 VALUES('a','a','a'),('b','b','b'),('c','c','c');
CREATE INDEX t1a ON t1(a);CREATE INDEX t1bc ON t1(b,c);
CREATE TABLE t4(a);CREATE INDEX t4a ON t4(a);INSERT INTO t4 VALUES(1),(2),(2),(3),(1);
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/distinctagg.test': digest(ROOT / 'vendor/sqlite/source/test/distinctagg.test')}
        report['caveat'] += ' Aggregate DISTINCT suite: complete original 10-row t1, 3-row t2 and 5-row t4 populations plus the 4,096-row/2,048-key bounded-memory companion. Ordered, unordered and grouped inputs, original join and narrow-table access choices, and rowid control. No ANALYZE changes the originals. Identical M8 timing/checksum/reset loop; not part of the 448.'
    if args.suite == 'distinct':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE big(a,b);
WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<4095)
INSERT INTO big SELECT x%8,x%2048 FROM n;
CREATE TABLE u(a,b NOT NULL,UNIQUE(a,b));
WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<4095)
INSERT INTO u SELECT x/256,x%256 FROM n;
CREATE TABLE nullable(a,b,UNIQUE(a,b));
WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<4095)
INSERT INTO nullable SELECT x/256,CASE WHEN x%16=0 THEN NULL ELSE x%256 END FROM n;
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/distinct.test': digest(ROOT / 'vendor/sqlite/source/test/distinct.test')}
        report['caveat'] += ' DISTINCT suite: supplemental 4,096-row duplicate sort fixture and two complete 4,096-row unique-index fixtures. Full sorted DISTINCT and LIMIT/OFFSET expose shared-sort tradeoffs; different ORDER BY, nullable unique key and rowid controls remain unchanged. Original empty/native-program fixtures are retained independently by parity owners. Identical M8 timing/checksum/reset loop, no ANALYZE; never part of the historical 448.'
    if args.suite == 'joindistinct':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t1(x INT,y INT);CREATE TABLE t2(x INT,y INT);CREATE INDEX t2i1 ON t2(x);
WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<64)
INSERT INTO t1 SELECT i,65-i FROM n;
WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<512)
INSERT INTO t2 SELECT i%128,513-i FROM n;
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/eqp.test': digest(ROOT / 'vendor/sqlite/source/test/eqp.test')}
        report['caveat'] += ' DISTINCT-join suite: original EQP 2.2.6 query with a supplemental full 64-by-512-row population, duplicate inner keys and original index. CROSS barrier, projected ordering suffix, LIMIT/OFFSET, ordinary ordered join and rowid controls distinguish complete-order proofs from unsafe partial-order reuse. Native creates the identical un-analyzed fixture. The M8 timing/checksum/reset loop is unchanged; these twelve measurements are separate from the historical448.'
    if args.suite == 'uniquetail':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t(id INTEGER PRIMARY KEY,a INTEGER NOT NULL,b);
CREATE UNIQUE INDEX ta ON t(a);CREATE INDEX tb ON t(b);
WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4096)
INSERT INTO t SELECT i,4097-i,CASE WHEN i%7=0 THEN NULL ELSE i%5 END FROM n;
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/where.test': digest(ROOT / 'vendor/sqlite/source/test/where.test')}
        report['caveat'] += ' Unique-tail suite: 4,096 complete rows with NULL/duplicate secondary values and a NOT NULL unique key. Rowid expressions, reverse LIMIT, unique-index suffix and singleton sorting have independent native work assertions; nonunique sorting and ordinary point reads are controls. Identical M8 timing/checksum/reset policy and no ANALYZE. These twelve measurements are supplemental.'
    if args.suite == 'tpch':
        fixture_sql = 'PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;\n' + setup + population + star_setup + '\nPRAGMA wal_checkpoint(TRUNCATE);'
        report['fixtureSources'] = {str(path.relative_to(ROOT)): digest(path) for path in
            [ROOT / 'vendor/sqlite/source/test/tpch01.test', ROOT / 'vendor/sqlite/source/test/starschema1.test', owner]}
        report['caveat'] += ' TPC-H/star suite: exact original TPC-H schema, 21 STAT1 entries and queries, with the supplemental 4,096-lineitem population shared with the executing parity owner; no re-ANALYZE replaces its original estimates. Star schema retains all 64 empty tables, 126 indexes, complete original STAT1 fixture and exact 4/9/64-table SQL. Empty-table execution and preparation remain separate measurements; empty execution is not populated star-join throughput. The 64-table case uses four preparations per sample on both engines; other preparations retain 250. All three warmups, seven alternating samples, checksum/reset loop and point control remain unchanged.'
    if args.suite == 'orwide':
        original_setup = or_original.split('do_test where7-2.1 {', 1)[1].split('db eval {', 1)[1].split('\n  }\n} {}', 1)[0]
        fixture_sql = 'PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;\n' + original_setup + """
WITH RECURSIVE n(i) AS(VALUES(101) UNION ALL SELECT i+1 FROM n WHERE i<4096)
INSERT INTO t3 SELECT i,100000+i,20000,1000.0,10000.0,'zdecoy'||i,'z' FROM n;
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/where7.test': digest(ROOT / 'vendor/sqlite/source/test/where7.test')}
        report['caveat'] += ' Wide-OR suite: complete original 100-row where7-2.1 data and wide indexes, with 3,996 explicitly specified nonmatching rows in t3. Three exact original OR queries preserve their original matching population. High-selectivity OR, complete covering scan and point lookup protect scan and seek alternatives. No ANALYZE; identical M8 warmups, samples, checksum and reset loops. These twelve measurements are supplemental, not historical448 identities.'
    if args.suite == 'orset':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t10(a,b,c);
WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4096)
INSERT INTO t10 SELECT 1,i,i FROM n;
INSERT INTO t10 VALUES(1,NULL,'null'),(1,'0002','text');
CREATE INDEX i10 ON t10(a,b);
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/where2.test': digest(ROOT / 'vendor/sqlite/source/test/where2.test')}
        report['caveat'] += ' OR-set suite: complete 1,000-row where2-9 population extended to 4,096 integers and separate NULL/text rows. Exact original query, reversed equality and duplicate/NULL disjunctions measure bounded composite seeks. IS NULL, unindexed expression and rowid controls preserve alternative paths. No ANALYZE; unchanged M8 timing/checksum/reset loops. These twelve measurements are supplemental.'
    if args.suite == 'interstage':
        fixture_sql = 'PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;\n' + interstage['setupSql'] + """
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048)
INSERT INTO violation SELECT 1000000+x,1,CAST('012345678901234' AS BLOB) FROM n;
INSERT INTO violation VALUES(12000001,12,X'303132333435363738393031323334'),
(14000001,14,X'303132333435363738393031323334'),(16000001,16,X'303132333435363738393031323334'),
(17000001,17,X'303132333435363738393031323334'),(18000001,18,X'303132333435363738393031323334'),
(19000001,19,X'303132333435363738393031323334');
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/whereN.test': digest(ROOT / 'vendor/sqlite/source/test/whereN.test')}
        report['caveat'] += ' Interstage suite: exact whereN schema, STAT1 and aggregate query with the same supplemental 2,054 violation rows as its existing parity owner. Sparse, dense and missing datasource constants test search-versus-sort planning. Unordered sparse, covering scan and point controls use the same fixture. Twelve supplemental measurements, no replacement for the original empty-table golden or historical448.'
    if args.suite in ('orcover', 'orjoins'):
        end = by_id['whereD-6.2.2' if args.suite == 'orcover' else 'where8-3.2']['endCall']
        fixture_sql = 'PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;\n' + ';\n'.join(or_source['sqlCalls'][:end])
        if args.suite == 'orcover':
            fixture_sql += """
;WITH RECURSIVE n(x) AS(VALUES(1001) UNION ALL SELECT x+1 FROM n WHERE x<5096)
INSERT INTO x1 SELECT x,x,x,x,NULL FROM n;
WITH RECURSIVE n(x) AS(VALUES(1001) UNION ALL SELECT x+1 FROM n WHERE x<5096)
INSERT INTO t3 SELECT x,'decoy'||x,NULL FROM n;
"""
        else:
            fixture_sql += """
;WITH RECURSIVE n(x) AS(VALUES(1001) UNION ALL SELECT x+1 FROM n WHERE x<5096)
INSERT INTO t1 SELECT x,'zz'||x,NULL FROM n;
"""
        fixture_sql += 'PRAGMA wal_checkpoint(TRUNCATE);'
        report['fixtureSources'] = {'vendor/sqlite/source/' + or_source['path']: digest(ROOT / 'vendor/sqlite/source' / or_source['path'])}
        report['caveat'] += ' OR suite: exact original setup prefixes and retained OR SQL, with 4,096 explicitly nonmatching rows per selected input table. Covering/noncovering arms, OR groups on separate join inputs and correlated scalar seeks keep their full original matching population. Broad scans, ordinary indexed joins and point lookups protect alternative paths. No ANALYZE; identical M8 warmups, samples, checksum and reset loops. Twelve supplemental measurements, separate from historical448.'
    if args.suite == 'sortlookup':
        fixture_sql = """
PRAGMA page_size=4096;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;
CREATE TABLE t1(a INTEGER PRIMARY KEY,b,c);CREATE TABLE t2(d,e,f);
CREATE TABLE missing(d,e,f);CREATE TABLE keys(k INTEGER PRIMARY KEY);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<50)
INSERT INTO t1 SELECT x,x%7,x%13 FROM n;
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<500)
INSERT INTO t2 SELECT NULLIF(0,x%2),x%50,(x*7)%50 FROM n;
INSERT INTO missing SELECT d,e+9000,f+9000 FROM t2;
INSERT INTO keys SELECT a FROM t1 WHERE a<=20;
ANALYZE;UPDATE sqlite_stat1 SET stat='50000' WHERE tbl IN('t2','missing');
UPDATE sqlite_stat1 SET stat='5000' WHERE tbl='t1';ANALYZE sqlite_schema;
PRAGMA wal_checkpoint(TRUNCATE);
"""
        report['fixtureSources'] = {'vendor/sqlite/source/test/sort.test': digest(ROOT / 'vendor/sqlite/source/test/sort.test')}
        report['caveat'] += ' sort-18 supplement: complete original 50/500-row populations, schema and STAT1 estimates, with deterministic comparable payloads. Tests list-first and scalar-first constraint order, missing keys, IN subquery, standalone IN and point-read controls. Original M8 timing/checksum/reset loops; twelve measures separate from historical448.'
    library = ROOT / 'artifacts/native/query/libpumadb_query_bench.dylib'
    native = ctypes.CDLL(str(library))
    native.sqlite3_open.argtypes = [ctypes.c_char_p, ctypes.POINTER(ctypes.c_void_p)]
    native.sqlite3_open.restype = ctypes.c_int
    native.sqlite3_exec.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p]
    native.sqlite3_exec.restype = ctypes.c_int
    native.sqlite3_errmsg.argtypes = [ctypes.c_void_p]
    native.sqlite3_errmsg.restype = ctypes.c_char_p
    native.sqlite3_close.argtypes = [ctypes.c_void_p]
    native.sqlite3_close.restype = ctypes.c_int
    seed=work/'seed.db';connection=ctypes.c_void_p()
    assert native.sqlite3_open(str(seed).encode(),ctypes.byref(connection))==0
    try:
        assert native.sqlite3_exec(connection,fixture_sql.encode(),None,None,None)==0,native.sqlite3_errmsg(connection)
    finally:
        assert native.sqlite3_close(connection)==0
    assert not Path(str(seed)+'-wal').exists()
    report['fixture']=dict(sql=fixture_sql,sqlSha256=hashlib.sha256(fixture_sql.encode()).hexdigest(),
        database=str(seed.relative_to(ROOT)),databaseSha256=digest(seed),nativeLibrarySha256=digest(library),
        nativeProfile=json.loads((ROOT/'artifacts/native/query/metadata.json').read_text()))


    def write():
        manifest.write_text(json.dumps(report, indent=2) + '\n')

    write()
    with (work / 'build.log').open('x') as log:
        subprocess.run(['dotnet', 'build', str(project / 'SmallJoinBench.csproj'), '-c', 'Release'],
            cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    output = project / 'bin/Release/net10.0'
    harness = digest(output / 'SmallJoinBench.dll')
    for role, archive in archives.items():
        shutil.copytree(output, work / role)
        shutil.copy2(archive / 'PumaDB.SqlBench/PumaDB.dll', work / role / 'PumaDB.dll')
        for library in (archive / 'PumaDB.SqlBench').glob('*.dylib'):
            shutil.copy2(library, work / role / library.name)
        assert digest(work / role / 'PumaDB.dll') == proofs[role]['engineSha256']
    report['nativeDependencies'] = {role: {p.name: digest(p) for p in (work / role).glob('*.dylib')}
        for role in archives}
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    env['DOTNET_TieredCompilation'] = '0'
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            stem = f'{args.prefix}-{role}-{repeat}'
            destination = ROOT / 'benchmarks/results' / (stem + '.json')
            assert not destination.exists()
            command = ['dotnet', str(work / role / 'SmallJoinBench.dll'), str(ROOT), str(destination), str(seed)]
            with (work / (stem + '.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(destination.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256']
            assert len(data['measurements']) == (14 if args.suite in ('reversejoin', 'limitorder') else 12)
            for row in data['measurements']:
                assert row.get('status') == 'measured' and row.get('error') is None
            report['runs'].append(dict(family=args.suite+'-join', role=role, repeat=repeat, command=command,
                engineSha256=proofs[role]['engineSha256'], harnessSha256=harness,
                reports=[dict(family=args.suite+'-join', path=str(destination.relative_to(ROOT)), sha256=digest(destination))]))
            write()
            print(stem, 'complete', flush=True)
    for role, archive in archives.items():
        assert paired.validate(archive) == proofs[role]
    report['completedUtc'] = paired.baseline.now()
    write()


if __name__ == '__main__':
    main()
