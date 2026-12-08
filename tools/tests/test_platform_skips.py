import importlib.util
from pathlib import Path
import unittest

SPEC = importlib.util.spec_from_file_location('platform_skips',
    Path(__file__).parents[1] / 'm19/run_platform_skips.py')
runner = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(runner)


class PlatformSkipSelectionTests(unittest.TestCase):
    def test_partition_preserves_names_and_selection_matches_exactly(self):
        names = [f'M19Source[a/{i:03}:Normal]' for i in range(110)]
        names += [f'M19Storage[a/{i}:Full]' for i in range(13)]
        groups = list(runner.cohorts(names, 12))
        self.assertCountEqual([name for _, group in groups for name in group], names)
        for selector, expected in groups:
            self.assertLessEqual(len(expected), 12)
            prefix = selector.removeprefix('Name~')
            self.assertCountEqual([name for name in names if prefix in name], expected)
            self.assertNotIn(prefix, 'UnrelatedFixture')

    def test_unexpected_identity_is_rejected_instead_of_omitted(self):
        with self.assertRaisesRegex(ValueError, 'Unexpected source-case'):
            list(runner.cohorts(['M19Source[a]', 'UnrelatedFixture'], 10))

    def test_filter_metacharacters_are_rejected_when_partition_needs_them(self):
        with self.assertRaisesRegex(ValueError, 'escaping'):
            list(runner.cohorts(['M19Source[a&b]', 'M19Source[a|c]'], 1))


if __name__ == '__main__':
    unittest.main()
