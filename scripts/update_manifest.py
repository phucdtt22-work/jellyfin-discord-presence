#!/usr/bin/env python3
"""Adds a release to manifest.json, the plugin repository that Jellyfin reads.

Usage: update_manifest.py <version> <zip> <changelog file> [--url URL] [--manifest PATH]
"""
import argparse
import datetime
import hashlib
import json
import pathlib

REPO = "https://github.com/phucdtt22-work/jellyfin-discord-presence"
TARGET_ABI = "12.0.0.0"

parser = argparse.ArgumentParser()
parser.add_argument("version")
parser.add_argument("zip", type=pathlib.Path)
parser.add_argument("changelog", type=pathlib.Path)
parser.add_argument("--url")
parser.add_argument("--manifest", type=pathlib.Path, default=pathlib.Path("manifest.json"))
args = parser.parse_args()

version = args.version + ".0"
manifest = json.loads(args.manifest.read_text(encoding="utf-8"))
entry = {
    "version": version,
    "changelog": args.changelog.read_text(encoding="utf-8").strip(),
    "targetAbi": TARGET_ABI,
    "sourceUrl": args.url or f"{REPO}/releases/download/v{args.version}/{args.zip.name}",
    # Jellyfin verifies downloads with MD5.
    "checksum": hashlib.md5(args.zip.read_bytes()).hexdigest(),
    "timestamp": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
}
versions = [entry] + [v for v in manifest[0]["versions"] if v["version"] != version]
versions.sort(key=lambda v: [int(n) for n in v["version"].split(".")], reverse=True)
manifest[0]["versions"] = versions
args.manifest.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print(f"added {version} to {args.manifest}")
