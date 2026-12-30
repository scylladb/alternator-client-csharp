"""Exercise shared workflow version selection and unsigned preview boundaries."""
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

import select_version
import signing

ROOT = Path(__file__).resolve().parents[2]


class VersionSelection(unittest.TestCase):
    def test_next_patch_uses_highest_stable_root_tag(self):
        self.assertEqual(select_version.select('', ['2.9.8', 'v2.10.4', 'v2.11.0-rc.1',
                                                    'module/v99.0.0', '2.10.3']), '2.10.5')

    def test_initial_release_uses_project_version_without_stable_tags(self):
        for tags in ([], ['v2.11.0-rc.1', 'module/v99.0.0']):
            with self.subTest(tags=tags):
                self.assertEqual(select_version.select('', tags, '2.0.5'), '2.0.5')

    def test_stable_tags_and_explicit_input_take_precedence_over_project_version(self):
        self.assertEqual(select_version.select('', ['2.0.5'], '9.0.0'), '2.0.6')
        self.assertEqual(select_version.select('v3.0.0', [], '2.0.5'), '3.0.0')

    def test_initial_release_rejects_invalid_or_existing_project_version(self):
        for initial_version, tags in [('', []), ('01.0.0', []), ('2.0.5\nINJECT=yes', []),
                                      ('2.0.5-rc.1', ['2.0.5-rc.1'])]:
            with self.subTest(initial_version=initial_version), self.assertRaises(signing.SigningError):
                select_version.select('', tags, initial_version)

    def test_workflow_selects_initial_project_version_without_tags(self):
        with tempfile.TemporaryDirectory() as directory:
            work = Path(directory)
            subprocess.run(['git', 'init', '--quiet', directory], check=True)
            (work / 'ScyllaDB.Alternator.csproj').write_text(
                '<Project><PropertyGroup><VersionPrefix>2.0.5</VersionPrefix>'
                '</PropertyGroup></Project>')
            env_file = work / 'env'
            summary = work / 'summary'
            env = {**os.environ, 'RELEASE_VERSION': '', 'GITHUB_ENV': str(env_file),
                   'GITHUB_STEP_SUMMARY': str(summary)}
            subprocess.run([sys.executable, str(ROOT / 'scripts/release/select_version.py')],
                           cwd=work, env=env, check=True, capture_output=True, text=True)
            self.assertEqual(env_file.read_text(), 'RELEASE_VERSION=2.0.5\n')
            self.assertIn('Selected release version: `v2.0.5`', summary.read_text())

    def test_explicit_version_translates_for_nuget(self):
        self.assertEqual(select_version.select('v3.0.0-rc.1', ['2.0.5']), '3.0.0-rc.1')

    def test_rejects_collisions_invalid_versions_and_missing_initial_version(self):
        for value, tags in [('v2.0.5', ['2.0.5']), ('v2.0.5', ['v2.0.5']),
                            ('', []), ('2.0.6', []), ('v01.0.0', []),
                            ('v1.0.0-01', []), ('v1.0.0\nINJECT=yes', [])]:
            with self.subTest(value=value), self.assertRaises(signing.SigningError):
                select_version.select(value, tags)

    def test_workflow_contract_and_unsigned_preview(self):
        workflow = (ROOT / '.github/workflows/release-dry-run.yml').read_text()
        inputs = workflow.split('    inputs:\n')[1].split('\npermissions:')[0]
        self.assertEqual(inputs, "      release-version:\n"
                         "        description: 'Version to preview, e.g. v1.1.0; leave empty for the next patch or project version if no stable tags exist'\n"
                         "        required: false\n        type: string\n        default: ''\n")
        self.assertIn('concurrency:\n  group: repository-release\n  cancel-in-progress: false', workflow)
        release = (ROOT / '.github/workflows/release.yml').read_text()
        self.assertIn('    concurrency:\n      group: repository-release\n      cancel-in-progress: false', release)
        preview = (ROOT / '.github/workflows/release-dry-run.yml').read_text()
        for forbidden in ('secrets.', 'environment:', 'contents: write', 'id-token:', 'NuGet/login',
                          ' release-sign\n', ' release-history\n', ' release-push\n', 'check-environment'):
            self.assertNotIn(forbidden, preview)
        self.assertIn("if: github.ref == 'refs/heads/main'", preview)
        self.assertIn('release-build', preview)
