"""Reject input sampling, fabricated grammar goldens and optional-profile loss."""
import copy
import json
import unittest
from fts_expression_ports import CONTRACT, contracts, optional, source
from admission import ROOT


class ExpressionPorts(unittest.TestCase):
    def test_complete_original_stream_and_profile_decisions(self):
        rows = contracts()
        self.assertEqual(len(rows), 1996)
        retained = [r for r in rows if not optional(r['query'])]
        self.assertEqual(len(retained), 1214)
        self.assertEqual(sum(r['actual']==r['expected'] and not r['rc'] for r in retained), 908)
        self.assertEqual(sum(bool(r['rc']) for r in retained), 2)
        # In particular, successful parsing alone must never be the filter.
        self.assertEqual(sum(optional(r['query']) and not r['rc'] for r in rows), 630)
        text = (ROOT/'vendor/sqlite/source/test/fts3expr2.test').read_text()
        modern, _, excluded = source('fts3expr2', text)
        self.assertEqual(len(excluded), 782)
        generator = text[text.index('for {set iTest 1}'):]
        self.assertIn(generator, modern)

    def test_missing_repeated_occurrence_or_changed_input_golden_is_rejected(self):
        original = json.loads(CONTRACT.read_text())
        for field,value in [('sourceSha256','0'*64),('originalEventsSha256','0'*64),
                            ('nativeBasicEventsSha256','0'*64)]:
            invalid=copy.deepcopy(original);invalid[field]=value
            with self.assertRaises(ValueError):contracts(invalid)
        for field,value in [('query','other'),('expected','P other'),('actual','P other'),('rc',1),('id','missing')]:
            invalid=copy.deepcopy(original);invalid['cases'][0][field]=value
            with self.assertRaises(ValueError):contracts(invalid)
        for rows in (original['cases'][:-1],original['cases']+[original['cases'][0]]):
            invalid=copy.deepcopy(original);invalid['cases']=rows
            with self.assertRaises(ValueError):contracts(invalid)


if __name__=='__main__':unittest.main()
