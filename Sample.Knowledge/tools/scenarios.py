"""Run all six scenarios against the local, read-only Sample.Knowledge MCP endpoint."""
import json
from itertools import count
from smoke import rpc

seq = count(3)

def call(tool, **args):
    result = rpc("tools/call", {"name":tool, "arguments":args}, next(seq))
    text = result["content"][0]["text"]
    print(" ", tool, json.dumps(args, ensure_ascii=False))
    if tool == "guidebook":
        print(text)
        return text
    data = json.loads(text)
    if tool != "find_sources":
        print("   ", json.dumps(data, ensure_ascii=False))
    return data

def evidence(doc, query, **filters):
    result = call("find_sources", query=query, **filters)
    sections = [h["source"] for h in result["hits"] if h["source"]["meta"]["id"] == doc]
    if not sections:
        raise AssertionError(f"Missing source {doc} for {query}")
    first = sections[0]
    meta = first["meta"]
    print("   ", first["path"], meta["state"], meta["date"], result["band"])
    for part in sections:
        print("   ", part["heading"], part["text"].replace("\n", " "))
    return meta

def main():
    rpc("initialize", {"protocolVersion":"2025-06-18","capabilities":{},
                       "clientInfo":{"name":"tideprint-scenarios","version":"2.0"}}, 1)
    rpc("notifications/initialized", {}, None)
    tools = rpc("tools/list", {}, 2)["tools"]
    if not all(t["annotations"].get("readOnlyHint") for t in tools):
        raise RuntimeError("Expected an entirely read-only server")
    print(len(tools), "read-only tools")
    print("01 / 開發前盤點")
    current = evidence("pool", "拼版開印門檻", component="press")
    evidence("stockout", "缺紙與整批等待")
    plan = call("sheet_plan", run="WAVE-C")
    assert next(p["sheets"] for p in call("paper_catalog") if p["sku"] == "DUNE") == 0
    assert call("order_detail", id="INK-47")["paper"] == "DUNE"
    assert plan["decision"] == "NO_PAPER" and plan["sheets"] == 2 and plan["readyTiles"] == 13
    print("02 / 合寄")
    call("guidebook", name="parcel-support")
    evidence("dispatch", "合寄要等誰")
    bag = call("parcel_plan", parcel="BAG-1")
    batches = {r:call("sheet_plan", run=r)["decision"] for r in bag["runs"]}
    assert {r["id"]: r["tiles"] for r in bag["items"]} == {"INK-41": 5, "INK-44": 8}
    assert bag["parcelTiles"] == sum(r["tiles"] for r in bag["items"]) == 13
    assert bag["tilesPerMailer"] == 20 and bag["mailers"] == 1
    assert bag["decision"] == "WAIT_ALL" and batches == {"WAVE-A":"POOLING","WAVE-B":"READY"}
    print("03 / 提案與現況")
    call("guidebook", name="change-review")
    proposal = evidence("trial", "展會限定的拼版提案", project="Festival")
    rule = evidence("pool", "拼版開印門檻", project="Lagoon")
    assert proposal["state"] == "Planned" and rule["state"] == "Current"
    print("04 / 歷史")
    old = evidence("pool-v1", "浮標試營運", includeHistory=True)
    hidden = call("find_sources", query="浮標試營運", project="Buoy")
    assert not hidden["hits"] and current["supersedes"] == old["id"] and old["state"] == "Historical"
    print("    Default scope excluded the historical project.")
    print("05 / 改動影響")
    evidence("proof", "校樣確認版次")
    graph = call("data_usage", entity="ProofStamp")
    affected = call("component_map", component="studio")
    assert {r["id"] for r in graph if r["read"]} == {"press","help"}
    assert {r["id"] for r in graph if r["write"]} == {"studio"}
    assert affected["component"]["owner"] == "稿件工作室"
    assert set(affected["affected"]) == {"studio","press","finish","packing","help"}
    print("06 / 客服交叉查證")
    call("guidebook", name="order-triage")
    detail = call("order_detail", id="INK-41")
    holds = call("order_holds", id=detail["id"])
    rows = call("run_trace", run=detail["run"])
    evidence("pool", "拼版開印門檻")
    sheet = call("sheet_plan", run=detail["run"])
    assert holds == [] and detail["paid"] and detail["signed"]
    assert sum(r["tiles"] for r in rows if not r["holds"]) == sheet["readyTiles"] == 8
    assert sheet["decision"] == "POOLING" and sheet["waiting"] == ["INK-42"]
    signed = call("proof_check", id="INK-42")
    preview = call("preview_approval", id="INK-42")
    assert signed["approved"] == 2 and signed["revision"] == 3
    assert preview["readyTiles"] == 11 and preview["decision"] == "READY"
    assert call("sheet_plan", run="WAVE-A") == sheet
    assert call("run_trace", run="WAVE-A") == rows
    assert call("proof_check", id="INK-42") == signed
    print("6/6 scenarios passed;", next(seq)-3, "MCP tool calls.")

if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O to retain assertions.")
    main()
