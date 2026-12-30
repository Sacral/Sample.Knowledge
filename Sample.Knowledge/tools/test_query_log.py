"""Exercise the local MCP image with disposable data, separate from the live log."""
from contextlib import contextmanager
import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
import time
from urllib.request import urlopen

import smoke

def docker(*args):
    return subprocess.check_output(["docker", *args], text=True).strip()

@contextmanager
def server(directory, mode=None, readonly=False):
    opts = ["--read-only", "--tmpfs", "/tmp", "--mount",
            f"type=bind,source={directory},target=/events" + (",readonly" if readonly else ""),
            "-e", "SHOP_QUERY_LOG_DIR=/events"]
    if hasattr(os, "getuid"):
        opts += ["--user", f"{os.getuid()}:{os.getgid()}"]
    if mode:
        opts += ["-e", "SHOP_QUERY_LOG=" + mode]
    cid = docker("run", "--rm", "-d", "-p", "127.0.0.1::6254", *opts,
                 sys.argv[1] if len(sys.argv) > 1 else "tideprint-mcp:local")
    previous = smoke.ROOT
    try:
        smoke.ROOT = "http://" + docker("port", cid, "6254/tcp")
        for _ in range(100):
            try:
                with urlopen(smoke.ROOT + "/api/overview", timeout=2):
                    break
            except OSError:
                time.sleep(.2)
        else:
            raise RuntimeError("Test service unavailable")
        smoke.rpc("initialize", {"protocolVersion":"2025-06-18","capabilities":{},
                                  "clientInfo":{"name":"test-client","version":"1"}}, 1)
        smoke.rpc("notifications/initialized", {}, None)
        yield
    finally:
        smoke.ROOT = previous
        docker("stop", "-t", "2", cid)

def call(name, **args):
    reply = smoke.rpc("tools/call", {"name":name,"arguments":args}, 3)
    return json.loads(reply["content"][0]["text"])

def main():
    with TemporaryDirectory() as tmp:
        base = Path(tmp)
        log = base/"queries.jsonl"
        def rows():
            assert log.exists(), "expected a persistent JSONL search record"
            return [json.loads(s) for s in log.read_text(encoding="utf8").splitlines()]

        question = "紙材與油墨配對"
        with server(base):
            call("paper_catalog")
            assert not log.exists()
            call("find_sources", query=question, topK=4, component="stock")
            entry, = rows()
            assert entry["query"] is None and entry["outcome"] == "ok"
            assert entry["component"] == "stock" and entry["topK"] == 4
            assert entry["documents"][0]["id"] == "paper"
            assert entry["count"] >= entry["uniqueDocuments"] > 0
            assert entry["scoreBand"] == "Unavailable" and entry["evidenceScore"] is None
            assert entry["documents"][0]["key"].startswith("paper:") and not entry["lowConfidence"]
        print("OK default omits query text and unrelated calls")

        with server(base, "titles"):
            call("find_sources", query=question, topK=1, component="stock",
                 project="Lagoon", platform="workshop", includeHistory=True)
            entry = rows()[1]
            assert entry["query"] == question and entry["count"] == 1
            assert entry["includeHistory"] and entry["platform"] == "workshop" and entry["project"] == "Lagoon"
            assert entry["documents"][0]["title"] == question and entry["elapsedMs"] >= 0
            call("find_sources", query="private-fixture", project="private-fixture")
            assert rows()[-1]["outcome"] == "empty" and rows()[-1]["count"] == 0
            try:
                call("find_sources", query="private-fixture", component="private-fixture")
            except AssertionError as error:
                assert "isError" in str(error) or "error" in str(error)
            else:
                raise AssertionError("invalid scope unexpectedly succeeded")
            assert len(rows()) == 4 and rows()[-1]["outcome"] == "error" and rows()[-1]["errorCode"]
            contents = log.read_text(encoding="utf8")
            assert all(word not in contents for word in ("private-fixture","test-client","127.0.0.1"))
        print("OK scope, title opt-in, persistence, empty result and sanitized error")
        for mode, ro in [("off", False), ("summary", True)]:
            with server(base, mode, ro):
                assert call("find_sources", query=question)["hits"][0]["source"]["meta"]["id"] == "paper"
                assert len(rows()) == 4
        print("OK disabled and unwritable logs do not interrupt retrieval")

if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O")
    main()
