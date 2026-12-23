#!/usr/bin/env python3
"""Replace floating NuGet versions (such as 12.*) with the versions that restore resolves to.

    python tools/pin-package-versions.py             pin every floating version
    python tools/pin-package-versions.py --dry-run   show what would change
    python tools/pin-package-versions.py --check     exit 1 if any version floats (no .NET needed)

Run it again after changing a version back to a floating one to move to a newer release.
Set the DOTNET environment variable to use a particular dotnet executable.
"""
import argparse
import json
import os
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
FLOATING = re.compile(r'<PackageReference\s+Include="([^"]+)"\s+Version="([^"]*\*[^"]*)"')


def floating(project):
    """Package name -> floating version, for one project file."""
    return dict(FLOATING.findall(project.read_bytes().decode("utf-8-sig")))


def resolved(project):
    """Package name (lower case) -> the version restore picked."""
    dotnet = os.environ.get("DOTNET", "dotnet")
    subprocess.run([dotnet, "restore", str(project)], check=True)
    result = subprocess.run(
        [dotnet, "list", str(project), "package", "--format", "json"],
        check=True, capture_output=True, encoding="utf-8-sig")

    versions = {}
    for entry in json.loads(result.stdout).get("projects", []):
        for framework in entry.get("frameworks", []):
            for package in framework.get("topLevelPackages", []):
                versions[package["id"].lower()] = package["resolvedVersion"]
    return versions


def pin(project, versions, dry_run):
    def replace(match):
        name, old = match.group(1), match.group(2)
        new = versions.get(name.lower())
        if new is None:
            sys.exit(f"{project.name}: restore did not report a version for {name}")
        print(f"{project.relative_to(ROOT)}: {name} {old} -> {new}")
        return match.group(0).replace(f'Version="{old}"', f'Version="{new}"')

    # Work on bytes so line endings and any byte-order mark stay as they were.
    text = project.read_bytes().decode("utf-8")
    updated = FLOATING.sub(replace, text)
    if not dry_run:
        project.write_bytes(updated.encode("utf-8"))


def main():
    parser = argparse.ArgumentParser(description="Pin floating NuGet package versions.")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--check", action="store_true", help="only report floating versions")
    mode.add_argument("--dry-run", action="store_true", help="restore and report, but change nothing")
    args = parser.parse_args()

    projects = [p for folder in ("src", "tests") for p in sorted((ROOT / folder).glob("*/*.csproj"))]
    pending = {p: found for p in projects if (found := floating(p))}

    if not pending:
        print("Every package version is exact.")
        return 0

    if args.check:
        for project, packages in pending.items():
            for name, version in packages.items():
                print(f"{project.relative_to(ROOT)}: {name} {version} is not pinned")
        print("Run: python tools/pin-package-versions.py")
        return 1

    for project in pending:
        pin(project, resolved(project), args.dry_run)
    return 0


if __name__ == "__main__":
    sys.exit(main())
