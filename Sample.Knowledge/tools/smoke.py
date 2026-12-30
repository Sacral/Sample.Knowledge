"""Exercise the running HTTP app and every declared MCP tool. Python 3.10+, standard library."""
import json
from urllib.request import Request, urlopen

ROOT = "http://127.0.0.1:6254"
def rpc(method, params, seq):
    payload = {"jsonrpc": "2.0", "method": method, "params": params}
    if seq is not None:
        payload["id"] = seq
    req = Request(ROOT + "/mcp", data=json.dumps(payload).encode(),
                  headers={"Accept":"application/json, text/event-stream", "Content-Type":"application/json",
                           "MCP-Protocol-Version":"2025-06-18"})
    with urlopen(req, timeout=30) as response:
        if seq is None:
            return
        raw = response.read().decode()
    if raw.startswith(("event:", "data:", ":")):
        data = [json.loads(line[5:]) for line in raw.splitlines() if line.startswith("data:") and line[5:].strip()]
        msg = next(item for item in data if item.get("id") == seq)
    else:
        msg = json.loads(raw)
    assert "result" in msg and not msg["result"].get("isError"), msg
    return msg["result"]

def main():
    with urlopen(ROOT + "/api/trace/INK-42", timeout=10) as response:
        trace = json.load(response)
    assert trace["now"]["batch"]["readyTiles"] == 8 and trace["preview"]["readyTiles"] == 11
    rpc("initialize", {"protocolVersion":"2025-06-18","capabilities":{},
                       "clientInfo":{"name":"tideprint-check","version":"2.0"}}, 1)
    rpc("notifications/initialized", {}, None)
    tools = rpc("tools/list", {}, 2)["tools"]
    sample = {"component":"press", "entity":"SheetRun","id":"INK-42","query":"PlanSheet","name":"order-triage",
              "run":"WAVE-A","documentId":"proof","parcel":"BAG-1"}
    assert len(tools) == 17
    assert {"guidebook","find_sources","component_map","data_usage","proof_diagram","document_image"} <= {t["name"] for t in tools}
    flow = rpc("tools/call", {"name":"find_sources","arguments":{"query":"印製過程要怎麼印？"}}, 3)
    head = json.loads(flow["content"][0]["text"])["hits"][0]["source"]
    assert head["meta"]["id"] == "pool" and head["images"]
    sample["imageId"] = head["images"][0]["imageId"]
    for seq, tool in enumerate(tools, 4):
        assert tool["annotations"]["readOnlyHint"]
        args = {k:sample[k] for k in tool["inputSchema"].get("required", [])}
        result = rpc("tools/call", {"name":tool["name"],"arguments":args}, seq)
        text = result["content"][0]["text"]
        assert text and text != "Unknown skill", tool["name"]
        if tool["name"] == "document_image":
            assert any(b["type"] == "image" and b["mimeType"] == "image/png" for b in result["content"])
        if tool["name"] == "component_map":
            assert {c["id"] for c in json.loads(text)} == {"studio","press","checkout","stock","finish","packing","help"}
        if tool["name"] == "guidebook":
            assert "evidence" in json.loads(text)
        if tool["name"] == "find_sources":
            assert any(h["source"]["meta"]["id"] == "pool" for h in json.loads(text)["hits"])
        print("OK", tool["name"])
    print("HTTP snapshot and all 17 read-only MCP calls passed.")

if __name__ == "__main__":
    main()
