"""Prepare two commits locally. Only the GitHub workflow can push them."""
import datetime
import hashlib
import json
import re
import subprocess
import sys
import zipfile
from pathlib import Path
from xml.etree import ElementTree


def git(*args):
    return subprocess.check_output(["git", *args], text=True).strip()


def check(ok, reason):
    if not ok:
        raise SystemExit(reason)


def save(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


channel, version, archive = sys.argv[1:]
check(channel in ("beta", "stable"), "Unknown channel")
stable = channel == "stable"
check(re.fullmatch(r"(?:0|[1-9]\d*)(?:\.(?:0|[1-9]\d*)){3}", version, re.ASCII), "Invalid version")
number = tuple(map(int, version.split(".")))
check(max(number) < 65535 and (not stable or number[0] >= 1), "Invalid version for channel")
check(version == ElementTree.parse("KPAX.csproj").findtext("./PropertyGroup/Version"), "Version mismatch")
flag = "private const bool Stable = " + str(stable).lower() + ";"
check(flag in [s.strip() for s in Path("Management.cs").read_text("utf-8").splitlines()], "Updater mismatch")
check(not git("status", "--porcelain", "--untracked-files=no"), "Modified source")
subprocess.run([sys.executable, "test-catalog.py"], check=True)
target = Path("manifest.json" if stable else "manifest-beta.json")
catalog = json.loads(target.read_text("utf-8"))
if not catalog:
    catalog = json.loads(Path("manifest-beta.json").read_text("utf-8"))
    catalog[0].update(description="Canais FREE e PRO para servidores autorizados.",
                      overview="KPAX.TV · Catálogo estável", versions=[])
entries = catalog[0]["versions"]
check(all(number > tuple(map(int, e["version"].split("."))) for e in entries), "Older or duplicate version")
name = "KPAX_" + version + ".zip"
package = Path("packages") / name
check(not package.exists() and not package.is_symlink(), "Package already exists")
notes = Path("CHANGELOG.md").read_text("utf-8").split("## " + version + "\n")
check(len(notes) == 2, "Missing or duplicate release notes")
notes = notes[1].split("\n## ")[0].strip()
check(0 < len(notes) <= 1200, "Invalid release notes")
data = Path(archive).read_bytes()
check(len(data) <= 16 * 1024 * 1024, "Archive too large")
with zipfile.ZipFile(archive) as z:
    check(z.namelist() == ["KPAX.dll"] and z.getinfo("KPAX.dll").file_size <= 32 * 1024 * 1024
          and z.read("KPAX.dll").startswith(b"MZ"), "Invalid archive")
package.write_bytes(data)
git("add", str(package))
git("commit", "-m", f"KPAX.TV {version} ({channel})")
ref = git("rev-parse", "HEAD")
base = "https://raw.githubusercontent.com/jeremiaspt/jellyfin-plugin-kpax/"
entries.insert(0, dict(version=version, changelog=notes, targetAbi="12.4.0.0",
    sourceUrl=f"{base}{ref}/packages/{name}", checksum=hashlib.md5(data, usedforsecurity=False).hexdigest(),
    timestamp=datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")))
catalog[0]["imageUrl"] = f"{base}{ref}/logo.jpg"
save(target, catalog)
index = Path("packages/README.md")
with index.open("a", encoding="utf-8") as out:
    out.write(f"\n- [{version} ({channel})]({name}) · [Código](https://github.com/jeremiaspt/jellyfin-plugin-kpax/tree/{ref}) · SHA-256 `{hashlib.sha256(data).hexdigest()}`\n")
subprocess.run([sys.executable, "test-catalog.py"], check=True)
git("add", str(target), str(index))
git("commit", "-m", f"Atualizar catálogo {channel} para {version}")
git("tag", "v" + version)
print("Ready", channel, version, ref)
