"""Validate catalogs against source-controlled release archives."""
import hashlib
import json
import re
import sys
import zipfile
from pathlib import Path
from xml.etree import ElementTree

root = Path(__file__).resolve().parent
prefix = "https://raw.githubusercontent.com/jeremiaspt/jellyfin-plugin-kpax/"
def require(ok, message):
    if not ok:
        raise ValueError(message)

def validate(channel, seen):
    filename = "manifest.json" if channel == "stable" else f"manifest-{channel}.json"
    catalog = json.loads((root / filename).read_text(encoding="utf-8"))
    if channel == "stable" and catalog == []:
        print("Stable catalog ready, no releases yet")
        return
    plugin, = catalog
    require(plugin["guid"] == "aa270bb1-207a-402b-8340-b93738d72d69", "Unexpected plugin ID")
    versions = plugin["versions"]
    require(versions, "Empty catalog")
    previous = None
    for release in versions:
        version = release["version"]
        require(re.fullmatch(r"[0-9]+(?:[.][0-9]+){3}", version), "Invalid version")
        number = tuple(map(int, version.split(".")))
        require(version not in seen, "Version shared across channels")
        seen.add(version)
        require(channel != "stable" or number[0] >= 1, "Pre-1.0 stable package")
        require(release["targetAbi"] == (".".join(("10","10","7","0")) if channel == "legacy" else "12.4.0.0"), "Unexpected ABI")
        require(previous is None or previous > number, "Duplicate or unordered version " + version)
        previous = number
        name = "KPAX_" + version + ".zip"
        url = release["sourceUrl"]
        require(re.fullmatch(re.escape(prefix) + "[0-9a-f]{40}/packages/" + re.escape(name), url),
                "Expected pinned repository URL for " + version)
        file = root / "packages" / name
        require(not file.is_symlink() and file.stat().st_size <= 16 * 1024 * 1024, "Invalid archive " + name)
        data = file.read_bytes()
        # Jellyfin requires MD5 for compatibility. Publication also checks the exact remote bytes.
        require(hashlib.md5(data, usedforsecurity=False).hexdigest() == release["checksum"], "Checksum mismatch " + name)
        with zipfile.ZipFile(file) as package:
            require(package.namelist() == ["KPAX.dll"], "Unexpected contents " + name)
            require(0 < package.getinfo("KPAX.dll").file_size <= 32 * 1024 * 1024, "Invalid DLL size")
            require(package.read("KPAX.dll").startswith(b"MZ"), "Invalid DLL " + name)
        if "--remote" in sys.argv:
            import urllib.request
            with urllib.request.urlopen(url, timeout=30) as response:
                require(response.geturl() == url and response.read(len(data)+1) == data, "Remote mismatch " + name)
    current = ElementTree.parse(root / "KPAX.csproj").findtext("./PropertyGroup/Version")
    require(re.fullmatch(r"[0-9]+(?:[.][0-9]+){3}", current), "Invalid project version")
    print(f"Checked {len(versions)} {channel} packages. Project {current}")

if __name__ == "__main__":
    seen = set()
    for channel in ("stable", "beta", "legacy"):
        validate(channel, seen)
    require({p.name for p in (root / "packages").glob("*.zip")} ==
            {"KPAX_" + v + ".zip" for v in seen}, "Unlisted package")
