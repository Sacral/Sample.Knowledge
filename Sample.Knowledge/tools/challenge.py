"""Replay a fixed set of paraphrases, multi-source and unsupported requests via local MCP."""
import json
from pathlib import Path
import smoke


def main():
    smoke.rpc("initialize", {"protocolVersion": "2025-06-18", "capabilities": {},
              "clientInfo": {"name": "challenge", "version": "1.0"}}, 1)
    smoke.rpc("notifications/initialized", {}, None)
    rows = []
    questions = json.loads(Path(__file__).with_suffix(".json").read_text(encoding="utf8"))
    for index, test in enumerate(questions, 2):
        request = {"name": "find_sources", "arguments": {"query": test["query"], "topK": 5}}
        result = json.loads(smoke.rpc("tools/call", request, index)["content"][0]["text"])
        keys = [h["source"]["key"] for h in result["hits"]]
        expected = set(test["keys"])
        category = ("unsupported" if not expected else "single" if len(expected) == 1 else
                    "within" if len({k.split(":")[0] for k in expected}) == 1 else "cross")
        rows.append(dict(category=category, expected=test["keys"], query=test["query"], returned=keys,
                         complete=bool(expected) and expected.issubset(keys), first=bool(expected.intersection(keys[:1])),
                         warn=result["lowConfidence"], mode=result["mode"]))
    for category in ("single", "within", "cross", "unsupported"):
        group = [r for r in rows if r["category"] == category]
        print(category, len(group), "warning", sum(r["warn"] for r in group),
              "first", sum(r["first"] for r in group) if category == "single" else "-",
              "complete@5", sum(r["complete"] for r in group) if category != "unsupported" else "-")
        for r in group:
            if (not r["complete"] if category != "unsupported" else not r["warn"]):
                print("Review", r["query"], r["expected"], r["returned"])
    return rows


if __name__ == "__main__":
    main()
