"""Check an uploaded .mrpack and point the update feed of its game version at it.

Run by .github/workflows/publish-modpack.yml. Standard library only.
The rules mirror Pack.Load in source/PackInstaller.cs and GetRelease in
source/Updates.cs. If those change, change this file too.
"""
import hashlib
import io
import json
import os
import re
import subprocess
import sys
import urllib.parse
import urllib.request
import zipfile
from concurrent.futures import ThreadPoolExecutor

REPO = os.environ.get("GITHUB_REPOSITORY", "Alt41rr/exemplar-origins")
# Each game version has its own feed. Installers before 1.7.0 read exemplar-update.json and cannot set up NeoForge,
# so a 1.21.1 pack must never go in there. The new feed is also named in source/Updates.cs.
FEEDS = {("1.20.1", "fabric-loader"): "exemplar-update.json", ("1.21.1", "neoforge"): "exemplar-update-1.21.1.json"}
NAME = "Exemplar: Origins"
INDEX = "modrinth.index.json"
PATCHES = "exemplar-patches.json"  # mods that the installer downloads and then changes, see source/ModPatches.cs
MAX_PATCH = 64 * 1024 * 1024
FOLDERS = set("mods config defaultconfigs resourcepacks shaderpacks datapacks kubejs scripts "
              "global_packs openloader paxi patchouli_books schematics journeymap xaero "
              "globalpacks assets icon resource_pack".split())
ROOT_FILES = {"options.txt", "optionsof.txt", "servers.dat", "icon.png"}
DEVICE = re.compile(r"(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(COM|LPT)[1-9\u00b9\u00b2\u00b3])", re.I)


class Stop(Exception):
    """A problem that must be fixed before players can get the pack."""


def git(*args):
    return subprocess.run(["git", *args], check=True, stdout=subprocess.PIPE).stdout


def report(text):
    print(text)
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as out:
            out.write(text + "\n")


def version(text):
    # Same order as System.Version in the installer, where 1.3 is lower than 1.3.0.
    if not re.fullmatch(r"[0-9]{1,9}(\.[0-9]{1,9}){1,3}", str(text)):
        raise Stop(f'Version "{text}" is not valid. Use numbers like 1.2.3.')
    parts = [int(p) for p in text.split(".")]
    return parts + [-1] * (4 - len(parts))


def check_path(path):
    parts = path.split("/") if isinstance(path, str) else [""]
    for part in parts:
        if (not part or part in (".", "..") or part[-1] in ". " or
                re.search(r'[\x00-\x1f<>:"|?*\\]', part) or DEVICE.fullmatch(part.split(".")[0].rstrip())):
            raise Stop(f"The installer cannot use this file path: {path}")
    if (len(parts) == 1 and parts[0].lower() not in ROOT_FILES) or \
            (len(parts) > 1 and parts[0].lower() not in FOLDERS):
        raise Stop(f"The installer does not allow this file: {path}")


def allowed(url):
    u = urllib.parse.urlsplit(url)
    host = (u.hostname or "").lower()
    return (u.scheme == "https" and u.port in (None, 443) and not u.username and not u.password and
            (host in ("cdn.modrinth.com", "forgecdn.net") or host.endswith(".forgecdn.net")))


def feed_for(needs):
    for (game, loader), feed in FEEDS.items():
        # LegacyNeoForgeSetup.cs only accepts NeoForge versions like 21.1.269.
        if (set(needs) == {"minecraft", loader} and needs["minecraft"] == game and
                re.fullmatch(r"\d+\.\d+\.\d+", str(needs[loader]))):
            return feed
    raise Stop(f"No installer can use this game or loader version: {needs}. "
               "Allowed: " + " or ".join(f"Minecraft {game} with {loader}" for game, loader in FEEDS) + ".")


def side(entry, name):
    return (entry.get("env") or {}).get(name)


class Pack:
    def __init__(self, data):
        try:
            archive = zipfile.ZipFile(io.BytesIO(data))
            index = json.loads(archive.read(INDEX))
        except (zipfile.BadZipFile, KeyError, ValueError):
            raise Stop("This file is not a valid Modrinth .mrpack.")
        if index.get("formatVersion") != 1 or index.get("game") != "minecraft":
            raise Stop("This is not a Minecraft .mrpack, format version 1.")
        self.name = index.get("name")
        self.version = index.get("versionId")
        self.needs = index.get("dependencies") or {}
        if "minecraft" not in self.needs:
            raise Stop("The pack does not say which Minecraft version it needs.")
        self.files, seen = {}, set()
        for entry in index.get("files") or []:
            path = entry.get("path")
            check_path(path)
            hashes = entry.get("hashes") or {}
            if (not re.fullmatch(r"[0-9a-fA-F]{40}", hashes.get("sha1") or "") or
                    not re.fullmatch(r"[0-9a-fA-F]{128}", hashes.get("sha512") or "") or
                    not isinstance(entry.get("fileSize"), int) or entry["fileSize"] < 0 or
                    not entry.get("downloads")):
                raise Stop(f"Download details are missing for {path}")
            for url in entry["downloads"]:
                if not allowed(url):
                    raise Stop(f"The installer does not allow this download link: {url}")
            if path.lower() in seen:
                raise Stop(f"The pack lists this file twice: {path}")
            seen.add(path.lower())
            self.files[path] = entry
        self.bundled = set()
        for prefix in ("overrides/", "client-overrides/"):
            seen = set()
            for item in archive.namelist():
                if item.startswith(prefix) and not item.endswith("/"):
                    path = item[len(prefix):]
                    check_path(path)
                    if path.lower() in seen:
                        raise Stop(f"The pack bundles this file twice: {path}")
                    seen.add(path.lower())
                    self.bundled.add(path)
        self.patched, self.sources = set(), {}
        if PATCHES in archive.namelist():
            self.read_patches(archive)
        self.client = {p for p, e in self.files.items() if side(e, "client") != "unsupported"} | self.bundled | self.patched
        if not self.client:
            raise Stop("There are no player files in this pack.")

    def read_patches(self, archive):
        try:
            listing = json.loads(archive.read(PATCHES))
        except ValueError:
            raise Stop("The list of changed mods cannot be read.")
        if listing.get("format") != 1:
            raise Stop("The installer does not know this list of changed mods.")
        used = {p.lower() for p in self.client_paths()}
        for item in listing.get("patches") or []:
            path = item.get("path")
            check_path(path)
            if path.lower() in used:
                raise Stop(f"The pack lists this file twice: {path}")
            used.add(path.lower())
            patch = item.get("patch") or ""
            if not patch.startswith("patches/") or patch not in archive.namelist() or \
                    archive.getinfo(patch).file_size > MAX_PATCH or not item.get("sources"):
                raise Stop(f"The changes are missing for {path}")
            for part in [item, *item["sources"]]:
                hashes = part.get("hashes") or {}
                if (not re.fullmatch(r"[0-9a-fA-F]{40}", hashes.get("sha1") or "") or
                        not re.fullmatch(r"[0-9a-fA-F]{128}", hashes.get("sha512") or "") or
                        not isinstance(part.get("fileSize"), int) or not 0 < part["fileSize"] <= MAX_PATCH):
                    raise Stop(f"Download details are missing for {path}")
            for source in item["sources"]:
                if not source.get("downloads"):
                    raise Stop(f"Download details are missing for {path}")
                for url in source["downloads"]:
                    if not allowed(url):
                        raise Stop(f"The installer does not allow this download link: {url}")
                self.sources[source["hashes"]["sha512"].lower()] = dict(source, path=f"{path} (official file)")
            self.patched.add(path)

    def client_paths(self):
        return {p for p, e in self.files.items() if side(e, "client") != "unsupported"} | self.bundled

    def client_mods(self):
        return {p for p in self.client if p.startswith("mods/")}


def mod_key(path, entry=None):
    """A name that stays the same when a mod gets a new version."""
    for url in (entry or {}).get("downloads", []):
        found = re.match(r"https://cdn\.modrinth\.com/data/([^/]+)/", url)
        if found:
            return found[1]
    return re.split(r"[-_+ ]v?\d", path.lower().rsplit("/", 1)[-1])[0]


def keys(files):
    # Both names, so a mod still matches if it moved between Modrinth and CurseForge.
    return {k for p, e in files.items() for k in (mod_key(p, e), mod_key(p))}


def review(live, new):
    """Things that are allowed, but that a person should agree to first."""
    found = []
    if live.needs != new.needs:
        found.append("Minecraft or loader version changed. Background updates will NOT install this. "
                     f"Players must run the installer by hand. Old: {live.needs}. New: {new.needs}.")
    listed, bundled = keys(new.files), {mod_key(p) for p in new.bundled | new.patched}
    lost, moved = [], []
    for path, entry in live.files.items():
        if side(entry, "server") == "unsupported" or {mod_key(path, entry), mod_key(path)} & listed:
            continue
        if mod_key(path) in bundled:
            moved.append(path)
        elif side(entry, "client") == "unsupported":
            lost.append(path)
    if lost:
        found.append("Server-only mods are missing: " + ", ".join(sorted(lost)))
    if moved:
        found.append("Server mods are now bundled as files, so server/Build-ServerUpload.ps1 will skip them: "
                     + ", ".join(sorted(moved)))
    extra = sorted(p for p in new.bundled - live.bundled if not p.startswith("mods/"))
    if extra:
        more = f", and {len(extra) - 15} more" if len(extra) > 15 else ""
        found.append(f"{len(extra)} new config or other files were added: " + ", ".join(extra[:15]) + more)
    return found


def verify_download(entry):
    url = entry["downloads"][0]
    try:
        request = urllib.request.Request(url, headers={"User-Agent": "modpack-publish-check/1.0"})
        digest, size = hashlib.sha512(), 0
        with urllib.request.urlopen(request, timeout=60) as response:
            while block := response.read(1 << 20):
                digest.update(block)
                size += len(block)
    except OSError as error:
        return f"{entry['path']}: download failed ({error})"
    if size != entry["fileSize"] or digest.hexdigest() != entry["hashes"]["sha512"].lower():
        return f"{entry['path']}: the download does not match the pack"
    return None


def find_pack():
    chosen = os.environ.get("PACK", "").strip()
    if chosen:
        if not re.fullmatch(r"packs/[^/\\]+\.mrpack", chosen) or not os.path.isfile(chosen):
            raise Stop(f"Cannot find {chosen}. Write it like packs/Exemplar.Origins.1.2.3.mrpack")
        return chosen
    before, after = os.environ.get("BEFORE", ""), os.environ.get("AFTER") or "HEAD"
    if not before.strip("0") or subprocess.run(["git", "cat-file", "-e", before + "^{commit}"]).returncode:
        before = after + "~1"
    changed = git("diff", "--name-only", "-z", "--no-renames", "--diff-filter=AM", before, after, "--", "packs/")
    packs = [p for p in changed.decode().split("\0") if p.endswith(".mrpack") and os.path.isfile(p)]
    if len(packs) > 1:
        raise Stop("Upload one .mrpack at a time. Found: " + ", ".join(packs))
    return packs[0] if packs else None


def live_pack(feed):
    found = re.fullmatch(r"https://raw\.githubusercontent\.com/[^/]+/[^/]+/([0-9a-f]{40})/(.+)", feed["packUrl"])
    if not found:
        raise Stop("Cannot read the pack link in the update feed.")
    data = git("show", f"{found[1]}:{urllib.parse.unquote(found[2])}")
    if hashlib.sha512(data).hexdigest() != feed["sha512"].lower():
        raise Stop("The live pack does not match the update feed.")
    return Pack(data)


def bullets(title, items):
    if items:
        report(f"\n**{title}**\n" + "\n".join(f"- {i}" for i in items))


def main():
    path = find_pack()
    if not path:
        report("No pack was added, so there is nothing to publish.")
        return
    report(f"## {path}")
    with open(path, "rb") as source:
        data = source.read()
    digest = hashlib.sha512(data).hexdigest()
    new = Pack(data)
    feed_file = feed_for(new.needs)
    report(f"Update feed: {feed_file}")
    with open(feed_file, encoding="utf-8-sig") as source:
        feed = json.load(source)
    if new.name != NAME:
        raise Stop(f'The pack name is "{new.name}". It must be exactly "{NAME}".')
    new_version = version(new.version)
    if feed.get("sha512", "").lower() == digest and feed.get("versionId") == new.version:
        report(f"Version {new.version} is already live.")
        return
    if new_version <= version(feed.get("versionId")):
        raise Stop(f"The pack says it is version {new.version}, but {feed['versionId']} is already live. "
                   "Export it again with a higher version. The number inside the pack counts, not the file name.")
    live = live_pack(feed)

    bullets("Player mods added", sorted(new.client_mods() - live.client_mods()))
    bullets("Player mods removed", sorted(live.client_mods() - new.client_mods()))
    fresh = [e for p, e in new.files.items()
             if p not in live.files or live.files[p]["hashes"]["sha512"].lower() != e["hashes"]["sha512"].lower()]
    fresh += [e for sha, e in new.sources.items() if sha not in live.sources]
    with ThreadPoolExecutor(4) as pool:
        broken = [problem for problem in pool.map(verify_download, fresh) if problem]
    if broken:
        raise Stop("Some mods cannot be downloaded:\n" + "\n".join(f"- {b}" for b in broken))

    concerns = review(live, new)
    if feed.get("paused"):
        concerns.append("Updates are paused right now. Publishing will turn them on again.")
    bullets("Needs your OK", concerns)
    if concerns and os.environ.get("APPROVE") != "true":
        raise Stop("Fix the pack and upload it with a higher version. Or, if the list above is what you want: "
                   f"Actions > Publish modpack > Run workflow, enter `{path}`, and tick the box.")

    commit = git("log", "-1", "--format=%H", "--", path).decode().strip()
    url = f"https://raw.githubusercontent.com/{REPO}/{commit}/{urllib.parse.quote(path)}"
    with open(feed_file, "w", encoding="utf-8", newline="\n") as out:
        json.dump({"versionId": new.version, "packUrl": url, "sha512": digest, "fileSize": len(data)}, out, indent=2)
        out.write("\n")
    report(f"\nAll checks passed. Version {new.version} is ready to go live.")
    report("If the mod changes also affect the server, update the server too.")


if __name__ == "__main__":
    try:
        main()
    except Stop as problem:
        report(f"\n**Stopped. Players did not get this pack.**\n\n{problem}")
        print("::error::" + str(problem).replace("%", "%25").replace("\n", "%0A"))
        sys.exit(1)
