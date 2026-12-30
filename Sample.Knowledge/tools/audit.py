"""Public-tree checks for this synthetic corpus. Run from repository root with Python 3.10+."""
from pathlib import Path
import json
import re

root = Path("sample文件")
app = Path("Sample.Knowledge/src/Sample.Knowledge")
text = lambda p: p.read_text(encoding="utf8")
components = json.loads(text(root/"_catalog.json"))
docs = {}
for p in root.rglob("*.md"):
    if p.name == "README.md":
        continue
    fields = text(p).splitlines()
    assert fields[0] == fields[2] == "---", p
    m = json.loads(fields[1])
    assert m["id"] not in docs and p.stem == m["id"], p
    assert fields[3] == "# " + m["title"], p
    assert m["component"] in {c["id"] for c in components}, p
    docs[m["id"]] = m

golden = json.loads(text(Path("Sample.Knowledge/Sample.Knowledge.RetrievalEval/golden-set.json")))
covered = {q["expected"] for q in golden if q["expected"]}
assert covered <= docs.keys()
assert all(k in covered for k,v in docs.items() if v["state"]=="Current")
domain = text(app.parent/"Sample.Knowledge.Core/Commerce.cs")
for c in components:
    assert set(c["sources"]) <= docs.keys(), c["id"]
    for method in c["methods"]:
        assert re.search(r"public static [^\n]+ " + re.escape(method) + r"\(",domain), method

tools = re.findall(r'McpServerTool\(Name\s*=\s*"(\w+)"',text(app/"Tools/AiSkillTools.cs"))
assert len(tools) == len(set(tools)) == 17
skills = list((app/"ai/skills").glob("*.md"))
for p in skills:
    assert text(p).startswith("# ") and any(t in text(p) for t in tools), p
    assert set(re.findall(r"\b[a-z]+(?:_[a-z]+)+\b",text(p))) <= set(tools), p
print(f"{len(docs)} documents, {len(components)} components, {len(skills)} skills, {len(tools)} tools. All current docs covered.")

# Supplementary checks only. Review the diff and the rendered demo before each release.
blocked = {".pem",".pfx",".key",".crt",".cer",".p12",".pdf",".zip",".log",".jsonl",".pyc",".dll",".exe"}
patterns = [
    r"(?im)^\s*(?:QDRANT_API_KEY|API_KEY|ACCESS_TOKEN|PASSWORD|CLIENT_SECRET)\s*[:=]\s*[A-Za-z0-9_/-]{6,}",
    r"-----BEGIN [A-Z ]*PRIVATE KEY-----",
    r"(?:ghp_|github_pat_|sk-proj-|AKIA)[A-Za-z0-9_-]{16,}",
    r"(?i)[a-z]:[\\/]users[\\/]",
    r"[\w.+-]+@[\w.-]+\.[a-zA-Z]{2,}",
    r"(?<!\d)09\d{2}[- ]?\d{3}[- ]?\d{3}(?!\d)"
]
for f in Path(".").rglob("*"):
    if not f.is_file() or set(f.parts) & {".git","bin","obj",".state","__pycache__"}:
        continue
    private_name = (re.search(r"(?i)(?:^|\.)env(?:\.|$)", f.name)
                    or f.name.lower().endswith((".tar",".tar.gz",".tgz",".7z",".bak",".onnx"))
                    or f.parts[0] == "index")
    assert not private_name, f"Inspect {f} before release"
    assert not f.is_symlink() and f.suffix.lower() not in blocked and not f.name.startswith(".env"), f
    if f.suffix == ".png":
        continue
    for pattern in patterns:
        assert not re.search(pattern,text(f)), f"Inspect {f} before release"
print("Public-tree pattern scan passed.")
