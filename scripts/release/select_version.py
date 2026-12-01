#!/usr/bin/env python3
"""Translate the shared release workflow input into a native NuGet version."""

import json
import os
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

import signing

NUMBER = r"(?:0|[1-9][0-9]*)"
IDENTIFIER = r"(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)"
STABLE = rf"({NUMBER})\.({NUMBER})\.({NUMBER})"
VERSION = rf"v{STABLE}(?:-{IDENTIFIER}(?:\.{IDENTIFIER})*)?"


def select(value, tags, initial_version=""):
    if not value:
        versions = [tuple(map(int, match.groups())) for tag in tags
                    if (match := re.fullmatch(r"v?" + STABLE, tag))]
        if versions:
            major, minor, patch = max(versions)
            value = f"v{major}.{minor}.{patch + 1}"
        else:
            value = "v" + initial_version
    if not re.fullmatch(VERSION, value):
        raise signing.SigningError("Expected a release version such as v1.1.0 or v1.1.0-rc.1.")
    native = value[1:]
    if native in tags or value in tags:
        raise signing.SigningError("Release version already has a tag; do not replace a published release.")
    return native


def main():
    try:
        if sys.argv[1:] == ["release-summary"]:
            values = json.loads((Path(os.environ["PACKAGE_OUTPUT_DIR"]) / "release-history.json").read_text())
            version = values["version"]
            if not re.fullmatch(STABLE + rf"(?:-{IDENTIFIER}(?:\.{IDENTIFIER})*)?", version):
                raise signing.SigningError("Invalid release version.")
            with Path(os.environ["GITHUB_STEP_SUMMARY"]).open("a") as output:
                output.write(f"## Release: v{version}\n\n"
                             f"NuGet package and tag: `{version}`. Signed history and package artifacts retained.\n\n")
                for key in ("baseline", "release-commit", "development-commit"):
                    commit = values[key]
                    if not re.fullmatch(r"[0-9a-f]{40}", commit):
                        raise signing.SigningError("Invalid release commit.")
                    output.write(f"- {key}: `{commit}`\n")
                outcome = os.environ.get("RELEASE_PUBLICATION_OUTCOME", "unknown")
                if outcome not in ("success", "failure", "cancelled", "skipped", "unknown"):
                    raise signing.SigningError("Invalid publication outcome.")
                output.write(f"\nPublication outcome: `{outcome}`.\n")
            return 0
        if sys.argv[1:] == ["summary"]:
            version = os.environ["RELEASE_VERSION"]
            if not re.fullmatch(STABLE + rf"(?:-{IDENTIFIER}(?:\.{IDENTIFIER})*)?", version):
                raise signing.SigningError("Invalid preview version.")
            with Path(os.environ["GITHUB_STEP_SUMMARY"]).open("a") as output:
                output.write(f"## Release preview: v{version}\n\n"
                             f"NuGet package version: `{version}`. Build, formatting, tests, and package installation checks passed.\n\n"
                             "Preview packages are unsigned; no release credentials, remote Git updates, or package uploads were used.\n")
            return 0
        if sys.argv[1:]:
            raise signing.SigningError("Expected no arguments, summary, or release-summary.")
        tags = signing.run(["git", "tag", "--list"]).splitlines()
        value = os.environ.get("RELEASE_VERSION", "")
        initial_version = ""
        if not value:
            project = ET.parse("ScyllaDB.Alternator.csproj").getroot()
            initial_version = project.findtext("./PropertyGroup/VersionPrefix", "")
        version = select(value, tags, initial_version)
        with Path(os.environ["GITHUB_ENV"]).open("a") as output:
            output.write(f"RELEASE_VERSION={version}\n")
        with Path(os.environ["GITHUB_STEP_SUMMARY"]).open("a") as output:
            output.write(f"Selected release version: `v{version}` (NuGet: `{version}`).\n\n")
        print(f"Selected release version: v{version}")
        return 0
    except Exception:
        print("Release version selection failed; values withheld.", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
