# -*- coding: utf-8 -*-
"""release.ps1 的配套：建 GitHub Release 并上传资产（英文名）。
用法：python release_upload.py 2.4.1 "更新说明"
认证：git 凭据管理器里的 GitHub token（与 push 同源）。"""
import hashlib
import json
import os
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request

VERSION = sys.argv[1] if len(sys.argv) > 1 else ""
NOTES = sys.argv[2] if len(sys.argv) > 2 else ""
ROOT = r"D:\teleagent\其他\灵岳工具箱"
DIST = os.path.join(ROOT, "dist")
OWNER, REPO = "lingyue66", "lingyue-toolbox"
TAG = "v" + VERSION

if not VERSION:
    print("usage: release_upload.py <version> [notes]"); sys.exit(2)

TOKEN = ""
p = subprocess.run(["git", "credential", "fill"],
                   input="protocol=https\nhost=github.com\n\n",
                   capture_output=True, text=True, encoding="utf-8", errors="replace")
for line in p.stdout.splitlines():
    if line.startswith("password="):
        TOKEN = line[len("password="):]
        break
if not TOKEN:
    print("NO_TOKEN：git 凭据里没有 GitHub token"); sys.exit(3)

def api(url, method="GET", data=None):
    r = urllib.request.Request(url, method=method)
    r.add_header("Authorization", "token " + TOKEN)
    r.add_header("User-Agent", "teleagent")
    r.add_header("Accept", "application/vnd.github+json")
    body = None
    if data is not None:
        body = json.dumps(data).encode("utf-8")
        r.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(r, body, timeout=60) as resp:
            raw = resp.read()
            return resp.status, (json.loads(raw) if raw.strip() else {})
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8", "replace")

# Release 正文
body = NOTES if NOTES else "灵岳工具箱 %s" % VERSION
body += "\n\n- 安装包：`LingYue-Toolbox-Setup-%s.exe`（向导安装）\n- 绿色版：`LingYue-Toolbox-%s-portable.exe`（单文件）\n- 校验值：`SHA256SUMS.txt`" % (VERSION, VERSION)

s, data = api("https://api.github.com/repos/%s/%s/releases" % (OWNER, REPO), "POST", {
    "tag_name": TAG, "target_commitish": "main", "name": "灵岳工具箱 " + VERSION,
    "body": body, "draft": False, "prerelease": False,
})
if s in (200, 201):
    rel = data
    print("release created:", rel["html_url"])
elif s == 422:
    # tag 已存在：复用
    s2, rel = api("https://api.github.com/repos/%s/%s/releases/tags/%s" % (OWNER, REPO, TAG))
    if s2 != 200:
        print("tag exists but no release:", data); sys.exit(4)
    print("release exists, reuse:", rel["html_url"])
else:
    print("create fail", s, str(data)[:300]); sys.exit(4)

rid = rel["id"]
upload_base = "https://uploads.github.com/repos/%s/%s/releases/%d/assets" % (OWNER, REPO, rid)

# 资产映射：本地中文名 → 上传英文名
assets = [
    ("灵岳工具箱-Setup-%s.exe" % VERSION, "LingYue-Toolbox-Setup-%s.exe" % VERSION),
    ("灵岳工具箱.exe", "LingYue-Toolbox-%s-portable.exe" % VERSION),
    ("SHA256SUMS.txt", "SHA256SUMS.txt"),
]
for local, upload in assets:
    path = os.path.join(DIST, local)
    if not os.path.exists(path):
        print("missing asset:", local); sys.exit(5)
    # 若同名资产已存在先删
    s3, lst = api("https://api.github.com/repos/%s/%s/releases/%d/assets" % (OWNER, REPO, rid))
    if s3 == 200 and isinstance(lst, list):
        for a in lst:
            if a["name"] == upload:
                api("https://api.github.com/repos/%s/%s/releases/assets/%d" % (OWNER, REPO, a["id"]), "DELETE")
    data_bytes = open(path, "rb").read()
    q = urllib.request.Request(upload_base + "?name=" + urllib.parse.quote(upload), method="POST")
    q.add_header("Authorization", "token " + TOKEN)
    q.add_header("User-Agent", "teleagent")
    q.add_header("Content-Type", "application/octet-stream")
    try:
        with urllib.request.urlopen(q, data_bytes, timeout=180) as resp:
            d = json.loads(resp.read().decode("utf-8"))
            print("uploaded", d["name"], d["size"], d["browser_download_url"])
    except urllib.error.HTTPError as e:
        print("upload FAIL", upload, e.code, e.read().decode("utf-8", "replace")[:300]); sys.exit(6)
print("OK")