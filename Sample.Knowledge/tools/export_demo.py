"""Freeze public examples only. Run from the repository root against a local demo server."""
import hashlib
import base64
import json
from pathlib import Path
from urllib.parse import urlencode
from urllib.request import urlopen

web = Path("Sample.Knowledge/src/Sample.Knowledge/wwwroot")
data = {}

def snapshot(path):
    with urlopen("http://127.0.0.1:6254/api/" + path, timeout=10) as resp:
        data[path] = json.load(resp)
    return data[path]

overview = snapshot("overview")
if overview["mode"] != "Local":
    raise SystemExit("Export requires a local baseline server.")
for order in overview["orders"]:
    snapshot("trace/" + order["id"])
for component in overview["components"]:
    snapshot("impact/" + component["id"])
examples = ["印製過程要怎麼印？", "那我想印a0海報要設定多少出血", "我想知道有哪些大小可以印?", "WAVE-A 試算", "拼版開印門檻", "校樣確認版次", "PlanSheet", "合寄要等誰", "浮標試營運"]
for q in examples:
    for history in ("true", "false"):
        snapshot("search?" + urlencode({"q":q, "history":history}))

# Only the exact, reviewed synthetic API bundle may enter the static walkthrough.
canonical = json.dumps(data, ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode()
signature = hashlib.sha256(canonical).hexdigest()
if signature != "7260985c478be5f3b75b5b87de82887b665250f46f279d5e609448c7080445e7":
    raise SystemExit("Unexpected snapshot. Manually review all responses before changing the approved digest: " + signature)

# Bundle only bytes whose digest was approved as part of a reviewed response.
wanted = {ref["sha256"] for key, result in data.items() if key.startswith("search?")
          for hit in result["hits"] for ref in hit["source"]["images"]}
images = {}
for asset in sorted(Path("sample文件/assets").glob("*.png")):
    if asset.is_symlink() or asset.stat().st_size > 2 * 1024 * 1024:
        raise SystemExit("Check image source")
    binary = asset.read_bytes()
    digest = hashlib.sha256(binary).hexdigest().upper()
    if digest in wanted:
        images[digest] = base64.b64encode(binary).decode("ascii")
if images.keys() != wanted:
    raise SystemExit("Missing or changed illustration")

def read(name):
    return (web/name).read_text(encoding="utf-8")

html = read("index.html").replace('<link rel="stylesheet" href="style.css">',
                                   "<style>" + read("style.css") + "</style>")
html = html.replace('<script defer src="app.js"></script>', '')
html = html.replace('<input id="q" aria-label="搜尋文件" value="印製過程要怎麼印？" maxlength="400" required>',
                    '<select id="q" aria-label="範例查詢">' + ''.join('<option>'+q+'</option>' for q in examples) + '</select>')
html = html.replace("本機版透過 API 查詢虛構資料，支援自由搜尋文件。結果由你自行核對。","離線版使用 7 筆虛構訂單與 9 組預錄查詢，附圖已內嵌。可自行查資料、核對規格、追蹤影響，無須連線。")
js = read("app.js").replace("const savedImages = {}",
    "const savedImages = " + json.dumps(images, sort_keys=True, separators=(",",":")))
start, end = js.index("async function get("), js.index("async function loadOrder(")
bundle = json.dumps(data,ensure_ascii=False,separators=(",",":")).replace("<",r"\u003c")
js = js[:start] + "const samples = " + bundle + ";\nasync function get(path){return samples[path];}\n" + js[end:]
js = js.replace("overview.mode +", '"OFFLINE" +')
html = html.replace("</body>", "<script>" + js + "</script></body>")
Path("docs").mkdir(exist_ok=True)
Path("docs/index.html").write_text(html,encoding="utf-8",newline="\n")
