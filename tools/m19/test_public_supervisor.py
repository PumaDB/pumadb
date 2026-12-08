#!/usr/bin/env python3
"""Adversarial contract tests: partial/fatal/killed workers never pass."""
import os
from pathlib import Path
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import run_public_corpus as supervisor
from test_host import alive


class PublicSupervisorContracts(unittest.TestCase):
    def execute(self, behavior, timeout=10, memory=2048):
        with tempfile.TemporaryDirectory(prefix='puma-corpus-supervisor-') as folder:
            args=SimpleNamespace(output=Path(folder),worker=Path(os.environ['PUMADB_CORPUS_WORKER']),
                                 timeout=timeout,memory_mib=memory)
            return supervisor.execute((behavior,'NORMAL',['corpus-supervisor-probe',behavior],1),args)

    def test_success_is_an_independent_process(self):
        result=self.execute('pass')
        self.assertTrue(result['complete']);self.assertNotEqual(result['pid'],os.getpid())

    def test_missing_crashed_wrong_count_and_leaked_are_not_passes(self):
        for behavior in ['missing','crash','count','leak']:
            with self.subTest(behavior=behavior):self.assertFalse(self.execute(behavior)['complete'])

    def test_deadline_kills_even_after_a_forged_success_receipt(self):
        result=self.execute('hang',timeout=.5)
        self.assertFalse(result['complete']);self.assertEqual(result['stopped'],'worker deadline')
        self.assertFalse(alive(result['pid']), 'The timed-out process remains alive')

    def test_rss_kills_and_never_passes(self):
        result=self.execute('hang',memory=1)
        self.assertFalse(result['complete']);self.assertEqual(result['stopped'],'worker RSS budget')

    def test_twenty_percent_disk_floor_stops_work(self):
        with patch.object(supervisor.shutil,'disk_usage',return_value=SimpleNamespace(total=100<<30,free=19<<30)):
            result=self.execute('hang')
        self.assertFalse(result['complete']);self.assertIn('disk reserve',result['stopped'])
        self.assertLess(result['minimumFreeFraction'],.20)


if __name__=='__main__':unittest.main()
