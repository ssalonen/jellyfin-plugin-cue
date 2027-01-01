"""Synchronize a four-part release tag with the project and build metadata."""
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

tag = sys.argv[1]
if not re.fullmatch(r"v(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){3}", tag):
    raise ValueError("Expected vMAJOR.MINOR.PATCH.BUILD")
version = tag[1:]
props = Path("Directory.Build.props")
old = ET.parse(props).findtext("PropertyGroup/Version")
build = Path("build.yaml")
text = build.read_text()
if f'version: "{old}"' not in text:
    raise ValueError("build.yaml version does not match Directory.Build.props")
if old != version:
    props.write_text(props.read_text().replace(f">{old}<", f">{version}<"))
    build.write_text(text.replace(f'version: "{old}"', f'version: "{version}"')
                     .split("changelog: >")[0] + f"changelog: >\n  CUE Sheets {version}. See the GitHub release for changes.\n")
