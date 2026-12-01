"""Exercise shared workflow version selection and unsigned preview boundaries."""
import unittest
from pathlib import Path

import select_version
import signing

ROOT = Path(__file__).resolve().parents[2]


class VersionSelection(unittest.TestCase):
    def test_next_patch_uses_highest_stable_root_tag(self):
        self.assertEqual(select_version.select('', ['2.9.8', 'v2.10.4', 'v2.11.0-rc.1',
                                                    'module/v99.0.0', '2.10.3']), '2.10.5')

    def test_explicit_version_translates_for_nuget(self):
        self.assertEqual(select_version.select('v3.0.0-rc.1', ['2.0.5']), '3.0.0-rc.1')

    def test_rejects_collisions_invalid_versions_and_no_stable_tags(self):
        for value, tags in [('v2.0.5', ['2.0.5']), ('v2.0.5', ['v2.0.5']),
                            ('', []), ('2.0.6', []), ('v01.0.0', []),
                            ('v1.0.0-01', []), ('v1.0.0\nINJECT=yes', [])]:
            with self.subTest(value=value), self.assertRaises(signing.SigningError):
                select_version.select(value, tags)

    def test_workflow_contract_and_unsigned_preview(self):
        for file, description in [('release.yml', 'release'), ('release-dry-run.yml', 'preview')]:
            workflow = (ROOT / '.github/workflows' / file).read_text()
            inputs = workflow.split('    inputs:\n')[1].split('\npermissions:')[0]
            self.assertEqual(inputs, "      release-version:\n"
                             f"        description: 'Version to {description}, e.g. v1.1.0; leave empty for the next patch'\n"
                             "        required: false\n        type: string\n        default: ''\n")
            self.assertIn('concurrency:\n  group: repository-release\n  cancel-in-progress: false', workflow)
        preview = (ROOT / '.github/workflows/release-dry-run.yml').read_text()
        for forbidden in ('secrets.', 'environment:', 'contents: write', 'id-token:', 'NuGet/login',
                          ' release-sign\n', ' release-history\n', ' release-push\n', 'check-environment'):
            self.assertNotIn(forbidden, preview)
        self.assertIn("if: github.ref == 'refs/heads/main'", preview)
        self.assertIn('release-build', preview)
