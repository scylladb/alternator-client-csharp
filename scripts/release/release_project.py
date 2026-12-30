"""Version metadata of this package, matching the signed release commit."""

import re
import xml.etree.ElementTree as ET

from history import PROJECT, versioned_project
from signing import SigningError

REPOSITORY = "scylladb/alternator-client-csharp"
BRANCH = "main"
NUMBER = r"(?:0|[1-9][0-9]*)"
IDENTIFIER = r"(?:0|[1-9][0-9]*|[0-9]*[A-Za-z][0-9A-Za-z]*)"
CORE = rf"{NUMBER}\.{NUMBER}\.{NUMBER}"
VERSION = rf"{CORE}(?:-{IDENTIFIER}(?:\.{IDENTIFIER})*)?"
DEVELOPMENT = "-dev"


class VersionError(ValueError):
    pass


def tags(version):
    return [version]


def core(version):
    return tuple(int(part) for part in version.split("-", 1)[0].split("."))


def edited(source, version, development=False):
    try:
        return {PROJECT: versioned_project(source.read(PROJECT), version, development)}
    except SigningError as error:
        raise VersionError(str(error)) from None


def current_version(source):
    """Return the project version, such as 2.0.5, 2.1.0-rc.1, or 2.0.6-dev."""
    project = ET.fromstring(source.read(PROJECT))
    version = project.findtext("./PropertyGroup/VersionPrefix", "")
    suffix = project.findtext("./PropertyGroup/VersionSuffix", "")
    version += "-" + suffix if suffix else ""
    if not re.fullmatch(VERSION, version):
        raise VersionError(f"Expected one semantic version in {PROJECT}.")
    return version


def release_version(source):
    """Return the version this source releases, or None for a development version."""
    version = current_version(source)
    return None if version.endswith(DEVELOPMENT) else version


def release_edits(source, version):
    current = current_version(source)
    if version.endswith(DEVELOPMENT):
        raise VersionError("A release version must not be a development version.")
    if not current.endswith(DEVELOPMENT):
        raise VersionError(f"Reopen development after {current} before the next release.")
    if core(version) < core(current):
        raise VersionError(f"Release version must not be below {current}.")
    return edited(source, version)


def development_edits(source, version):
    current = current_version(source)
    if not re.fullmatch(CORE + DEVELOPMENT, version):
        raise VersionError("Use a development version such as 2.0.6-dev.")
    # The final release may still follow a prerelease of the same version.
    prerelease = "-" in current and not current.endswith(DEVELOPMENT)
    if core(version) < core(current) or (core(version) == core(current) and not prerelease):
        raise VersionError(f"Development version must follow {current}.")
    return edited(source, version.removesuffix(DEVELOPMENT), True)
