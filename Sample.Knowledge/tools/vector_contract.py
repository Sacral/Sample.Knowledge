"""Optional integration: dedicated disposable Qdrant + deterministic TEI protocol double.
Run from the repo root. Never point this test at a shared database.
"""
from http.server import HTTPServer, BaseHTTPRequestHandler
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import threading
import uuid


class Embeddings(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_POST(self):
        assert self.path == "/embed"
        if self.headers.get("Transfer-Encoding") == "chunked":
            data = bytearray()
            while size := int(self.rfile.readline().strip(),16):
                data.extend(self.rfile.read(size))
                self.rfile.read(2)
            self.rfile.readline()
        else:
            data = self.rfile.read(int(self.headers["Content-Length"]))
        body = json.loads(data)
        assert body["truncate"] is False
        vectors = [list(hashlib.sha256(t.encode()).digest()) for t in body["inputs"]]
        self.send_response(200)
        self.send_header("Content-Type","application/json")
        self.end_headers()
        self.wfile.write(json.dumps(vectors).encode())

with tempfile.TemporaryDirectory() as tmp, HTTPServer(("127.0.0.1",0),Embeddings) as server:
    threading.Thread(target=server.serve_forever,daemon=True).start()
    env = dict(os.environ, SHOP_MODE="vector", SHOP_DIM="32", SHOP_STATE=tmp,
               SHOP_DOCS=str(Path("sample文件").resolve()), SHOP_MODEL="test-"+uuid.uuid4().hex,
               TEI_URL=f"http://127.0.0.1:{server.server_port}/",QDRANT_URL="http://127.0.0.1:16333/")
    env.pop("QDRANT_API_KEY",None)
    def run(project,*args):
        cmd = ["dotnet","run","--no-build","--project","Sample.Knowledge/"+project,"--",*args]
        return subprocess.check_output(cmd, env=env, text=True,encoding="utf-8")
    for step in ["cold","warm"]:
        result = json.loads(run("Sample.Knowledge.Ingestion").splitlines()[-1])
        print(step,result)
        assert (result["embedded"] > 0) == (step=="cold")
    print(run("Sample.Knowledge.RetrievalEval","--vector-contract"))
    server.shutdown()
