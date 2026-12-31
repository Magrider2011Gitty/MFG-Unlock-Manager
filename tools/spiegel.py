#!/usr/bin/env python3
"""Spiegelt Quellcode und Releases auf einen zweiten Anbieter (Forgejo oder Gitea, z. B. Codeberg oder auf dem eigenen NAS).

Umgebung: SPIEGEL_URL   Projektseite dort, z. B. https://codeberg.org/name/MFG-Unlock-Manager
          SPIEGEL_TOKEN Zugangsschlüssel mit Schreibrecht auf dieses eine Projekt
          SPIEGEL_OHNE  Releases, die nicht mitsollen (Anfänge, durch Leerzeichen getrennt)
          GITHUB_REPOSITORY, GH_TOKEN
Aus jeder Reihe (Tool, ReShade mit MFG, DXVK …) liegt dort nur die neueste Fassung. Das Tool liest „ablage.json“ im Zweig „ablage“.
"""
import base64, hashlib, json, os, re, sys, urllib.error, urllib.parse, urllib.request

SRC = os.environ["GITHUB_REPOSITORY"]
URL = os.environ["SPIEGEL_URL"].rstrip("/").removesuffix(".git")
TOKEN = os.environ["SPIEGEL_TOKEN"]
SKIP = os.environ.get("SPIEGEL_OHNE", "").split()
m = re.fullmatch(r"(https?://[^/]+)/([\w.-]+)/([\w.-]+)", URL) or sys.exit("SPIEGEL_URL muss auf ein Projekt zeigen: https://anbieter/name/projekt")
API = f"{m[1]}/api/v1/repos/{m[2]}/{m[3]}"
HEX = re.compile(r"sha256:[0-9a-f]{64}")


def call(url, data=None, method=None, headers=None, raw=False):
    h = {"User-Agent": "mfg-spiegel", **(headers or {})}
    if isinstance(data, (dict, list)):
        data, h["Content-Type"] = json.dumps(data).encode(), "application/json"
    with urllib.request.urlopen(urllib.request.Request(url, data, h, method=method), timeout=600) as r:
        b = r.read()
    return b if raw else json.loads(b or b"null")


def there(path, data=None, method=None, headers=None):
    return call(API + path, data, method, {"Authorization": "token " + TOKEN, **(headers or {})})


def there_or_none(path):
    try:
        return there(path)
    except urllib.error.HTTPError as e:
        if e.code == 404:
            return None
        raise


def family(tag):
    k = re.match(r"^(.*?)-?v?\d", tag)
    return tag if not k else re.sub(r"-r$", "", k[1]) or "v"


def upload(rel, name, data):
    edge = "mfg" + hashlib.sha256(name.encode()).hexdigest()
    body = (f'--{edge}\r\nContent-Disposition: form-data; name="attachment"; filename="{name}"\r\nContent-Type: application/octet-stream\r\n\r\n').encode() + data + f"\r\n--{edge}--\r\n".encode()
    return there(f"/releases/{rel}/assets?name=" + urllib.parse.quote(name), body, "POST", {"Content-Type": "multipart/form-data; boundary=" + edge})


gh = {"Authorization": "Bearer " + os.environ["GH_TOKEN"]} if os.environ.get("GH_TOKEN") else {}
rels = [r for r in call(f"https://api.github.com/repos/{SRC}/releases?per_page=100", headers=gh) if not r["draft"] and r["assets"]]
keep = {}
for r in sorted(rels, key=lambda r: r["published_at"], reverse=True):
    if not any(r["tag_name"].startswith(s) for s in SKIP):
        keep.setdefault(family(r["tag_name"]), r)

out, bad = [], 0
for r in keep.values():
    tag = r["tag_name"]
    q = urllib.parse.quote(tag, safe="")
    t = there_or_none(f"/releases/tags/{q}")
    if t is None:
        t = there("/releases", {"tag_name": tag, "target_commitish": "main", "name": r["name"] or tag, "body": r["body"] or "", "prerelease": r["prerelease"]}, "POST")
    have = {a["name"]: a for a in t.get("assets") or []}
    files = []
    for a in r["assets"]:
        name, dig = a["name"], a.get("digest") or ""
        if not HEX.fullmatch(dig):
            print(f"übersprungen, ohne Prüfsumme: {tag}/{name}")
            continue
        try:
            h = have.get(name)
            # „quellen“ wird überschrieben, ohne dass sich der Name ändert – die Größe allein genügt dort nicht
            old = h and h["size"] == a["size"] and h["created_at"] >= a["updated_at"][:19]
            if h and not old:
                there(f"/releases/{t['id']}/assets/{h['id']}", method="DELETE")
            if not old:
                data = call(a["browser_download_url"], raw=True)
                if "sha256:" + hashlib.sha256(data).hexdigest() != dig:
                    raise ValueError("Prüfsumme stimmt nicht")
                h = upload(t["id"], name, data)
                print(f"hochgeladen: {tag}/{name} ({len(data) / 1e6:.1f} MB)")
            files.append({"name": name, "size": a["size"], "digest": dig, "browser_download_url": h["browser_download_url"]})
        except (urllib.error.URLError, ValueError, OSError) as e:
            bad += 1
            print(f"::warning::{tag}/{name} nicht gespiegelt: {e}")
    if files:
        out.append({"tag_name": tag, "published_at": r["published_at"], "prerelease": r["prerelease"], "draft": False, "assets": files})

index = {"format": 1, "quelle": SRC, "releases": out, "bausteine": open("bausteine.json", encoding="utf-8-sig").read()}
text = json.dumps(index, ensure_ascii=False, indent=1).encode()

# ablage.json in den Zweig „ablage“
if there_or_none("/branches/ablage") is None:
    there("/branches", {"new_branch_name": "ablage", "old_branch_name": "main"}, "POST")
cur = there_or_none("/contents/ablage.json?ref=ablage")
body = {"branch": "ablage", "content": base64.b64encode(text).decode(), "message": "Ablage aktualisiert"}
if cur is None:
    there("/contents/ablage.json", body, "POST")
elif base64.b64decode(cur["content"]) != text:
    there("/contents/ablage.json", {**body, "sha": cur["sha"]}, "PUT")

# Erst wenn die neue Liste liegt, dürfen abgelöste Fassungen weg – nur solche, die es auch bei GitHub gab
names, now = {r["tag_name"] for r in rels}, {r["tag_name"] for r in keep.values()}
for t in there("/releases?limit=50"):
    if t["tag_name"] in names - now:
        there(f"/releases/{t['id']}", method="DELETE")
        print("abgelöst:", t["tag_name"])
print(f"{len(out)} Releases gespiegelt, {bad} Dateien nicht.")
sys.exit(1 if not out else 0)
