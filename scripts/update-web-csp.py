#!/usr/bin/env python3
"""Refresh the inline importmap sha256 in deploy/omnia-web.conf after rebuilding the web client.

Usage: py -3 scripts/update-web-csp.py [wwwroot] [config]
Defaults: artifacts/browser-cf/wwwroot and deploy/omnia-web.conf.
"""
import base64
import hashlib
import re
import sys
from pathlib import Path

root = Path(__file__).resolve().parent.parent
wwwroot = Path(sys.argv[1]) if len(sys.argv) > 1 else root / "artifacts" / "browser-cf" / "wwwroot"
config = Path(sys.argv[2]) if len(sys.argv) > 2 else root / "deploy" / "omnia-web.conf"

html = (wwwroot / "index.html").read_text(encoding="utf-8")
match = re.search(r'<script[^>]*type=["\']importmap["\'][^>]*>(.*?)</script>', html, re.S)
if not match:
    raise SystemExit(f"No inline importmap found in {wwwroot / 'index.html'}")

content = match.group(1).replace("\r\n", "\n")
digest = base64.b64encode(hashlib.sha256(content.encode("utf-8")).digest()).decode()

text = config.read_text(encoding="utf-8")
updated, count = re.subn(r"('sha256-)[^']+(')", rf"\g<1>{digest}\g<2>", text, count=1)
if count != 1:
    raise SystemExit(f"Expected one sha256 token in {config}, found {count}")

with open(config, "w", encoding="utf-8", newline="\n") as handle:
    handle.write(updated)

print(digest)
