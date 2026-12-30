"""Verify MCP image delivery against the published, synthetic corpus. Run from the repo root."""
import base64
import hashlib
import json
from pathlib import Path
from itertools import count
from smoke import rpc

seq = count(10)


def call(name, **args):
    return rpc("tools/call", {"name": name, "arguments": args}, next(seq))["content"]


def find(query, doc, **scope):
    content = call("find_sources", query=query, topK=4, **scope)
    result = json.loads(content[0]["text"])
    hit = next((h["source"] for h in result["hits"] if h["source"]["meta"]["id"] == doc), None)
    assert hit and hit.get("images"), f"No section image for {query}"
    assert "base64" not in content[0]["text"].lower()
    return hit


def check_image(hit, filename, **scope):
    ref, = hit["images"]
    blocks = call("document_image", imageId=ref["imageId"], **scope)
    image, = [b for b in blocks if b["type"] == "image"]
    data = base64.b64decode(image["data"], validate=True)
    assert image["mimeType"] == "image/png" and data.startswith(b"\x89PNG\r\n\x1a\n")
    assert data == (Path("sample文件/assets") / filename).read_bytes()
    assert hashlib.sha256(data).hexdigest().lower() == ref["sha256"].lower()
    note = json.loads(blocks[0]["text"])
    assert ref["alt"] and ref["alt"] == note["alt"] and note["key"] == hit["key"]
    assert note["imageId"] == ref["imageId"] and note["sha256"] == ref["sha256"]
    print("OK", hit["key"], filename, len(data), "bytes")
    return ref["imageId"]


def main():
    rpc("initialize", {"protocolVersion": "2025-06-18", "capabilities": {},
                       "clientInfo": {"name": "image-test", "version": "1"}}, 1)
    rpc("notifications/initialized", {}, None)
    tools = rpc("tools/list", {}, 2)["tools"]
    assert any(t["name"] == "document_image" for t in tools), "missing native image tool"
    poster = find("那我想印a0海報要設定多少出血", "poster")
    assert "847 × 1195 mm" in poster["text"] and "3 mm" in poster["text"]
    alternate = find("A0 滿版海報裁切線外要預留幾毫米？", "poster")
    assert alternate["key"] == poster["key"]
    fourth = check_image(poster, "poster-bleed.png", component="studio", platform="shop")
    flow = find("印製過程要怎麼印？", "pool")
    sheet = find("WAVE-A 試算", "pool", component="併印")
    proof = find("校樣確認與版次", "proof")
    first = check_image(flow, "print-flow.png", component="press", platform="shop")
    second = check_image(sheet, "sheet-plan.png")
    third = check_image(proof, "proof-check.png")
    assert len({first, second, third, fourth}) == 4 and sheet["key"] != flow["key"]
    for invalid in [dict(imageId=first, project="Festival"), dict(imageId=first, platform="workshop"),
                    dict(imageId=first, component="stock"), dict(imageId="../assets/print-flow.png"),
                    dict(imageId="img-" + "0" * 32)]:
        try:
            call("document_image", **invalid)
        except AssertionError as e:
            assert "isError" in str(e) and '"type": "image"' not in str(e) and "'type': 'image'" not in str(e)
        else:
            raise AssertionError("unavailable image should not be returned")
    legacy = json.loads(call("proof_diagram", documentId="proof")[0]["text"])
    assert legacy["path"] == "assets/proof.svg" and "<svg" in legacy["svg"]
    print("OK scoped access, invalid IDs, legacy SVG")


if __name__ == "__main__":
    main()
