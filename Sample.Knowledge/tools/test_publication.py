"""Public release guard tests. Use only synthetic files in temporary worktrees."""
import io
import base64
import hashlib
import json
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import urllib.parse

class ReleaseTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        for d in ["sample文件","Sample.Knowledge"]:
            shutil.copytree(d,self.root/d,ignore=shutil.ignore_patterns("bin","obj","__pycache__",".state"))
        shutil.copyfile(".gitignore",self.root/".gitignore")

    def test_environment_index_and_archive_excluded(self):
        subprocess.run(["git","init","--quiet","--template="],cwd=self.root,check=True)
        for name in ["vector.env","secrets.env.test","index/cache/a.json","archive.tar","data.tar.gz"]:
            with self.subTest(file=name):
                path = self.root/name
                path.parent.mkdir(parents=True,exist_ok=True)
                path.write_text("fixture")
                ignored = subprocess.run(["git","check-ignore","--no-index",name],cwd=self.root,capture_output=True)
                self.assertEqual(ignored.returncode,0)
                self.assertBlocked()
                path.unlink()

    def assertBlocked(self):
        r = subprocess.run([sys.executable,"Sample.Knowledge/tools/audit.py"],cwd=self.root,capture_output=True)
        self.assertNotEqual(r.returncode,0)
        self.assertIn(b"Inspect",r.stderr)

    def test_embedded_local_setting_rejected(self):
        (self.root/"config.txt").write_text("QDRANT_API_KEY=" + "example_non_secret_123")
        self.assertBlocked()

    def test_standalone_examples_match_the_retrieved_image_bytes(self):
        html = Path("docs/index.html").read_text(encoding="utf8")
        samples = json.JSONDecoder().raw_decode(html.split("const samples = ", 1)[1])[0]
        self.assertTrue("const savedImages = " in html, "no embedded images")
        images = json.JSONDecoder().raw_decode(html.split("const savedImages = ", 1)[1])[0]
        for query, filename in [("那我想印a0海報要設定多少出血","poster-bleed.png"),
                                ("印製過程要怎麼印？","print-flow.png"),
                                ("WAVE-A 試算","sheet-plan.png"), ("校樣確認版次","proof-check.png")]:
            key = "search?" + urllib.parse.urlencode({"q":query, "history":"false"})
            ref, = samples[key]["hits"][0]["source"]["images"]
            binary = base64.b64decode(images[ref["sha256"]], validate=True)
            self.assertEqual(hashlib.sha256(binary).hexdigest().upper(), ref["sha256"])
            self.assertTrue(binary == Path("sample文件/assets",filename).read_bytes())
        self.assertEqual(len(images),4)

    def test_sizes_and_bleed_match_the_public_catalog(self):
        html = Path("docs/index.html").read_text(encoding="utf8")
        bundle = json.JSONDecoder().raw_decode(html.split("const samples = ",1)[1])[0]
        def first(q):
            key = "search?" + urllib.parse.urlencode({"q":q, "history":"false"})
            self.assertTrue(key in bundle, "Size or poster walkthrough missing")
            return bundle[key]["hits"][0]["source"]
        sizes = first("我想知道有哪些大小可以印?")
        self.assertEqual(sizes["meta"]["id"], "formats")
        for label, width, height in [("名片",90,54),("A6",105,148),("A5",148,210),
                                     ("A4",210,297),("A3",297,420),("A2",420,594),
                                     ("A1",594,841),("A0",841,1189)]:
            row, = [line for line in sizes["text"].splitlines() if "| " + label + " |" in line]
            self.assertIn(f"| {width} × {height} | {width+6} × {height+6} |", row)
        poster = first("那我想印a0海報要設定多少出血")
        self.assertEqual(poster["meta"]["id"], "poster")
        for value in ("841 × 1189 mm", "847 × 1195 mm", "3 mm", "10 mm"):
            self.assertIn(value, poster["text"])

    def test_local_walkthrough_explains_rank_and_backfill(self):
        html = Path("docs/index.html").read_text(encoding="utf8")
        bundle = json.JSONDecoder().raw_decode(html.split("const samples = ", 1)[1])[0]
        results = [v for k, v in bundle.items() if k.startswith("search?")]
        self.assertEqual(len(results), 18)
        repeated = False
        for result in results:
            hits = result["hits"]
            keys = [h["source"]["key"] for h in hits]
            ids = [h["source"]["meta"]["id"] for h in hits]
            self.assertEqual(len(keys), len(set(keys)))
            self.assertEqual(result["uniqueDocuments"], len(set(ids)))
            self.assertEqual(len(set(ids[:3])), min(3, len(set(ids))))
            repeated |= len(ids) > len(set(ids))
            self.assertEqual(result["scoreBand"], "Unavailable")
            self.assertIsNone(result["evidenceScore"])
            for hit in hits:
                self.assertAlmostEqual(hit["rankScore"], hit["baseScore"] + hit["authorityAdjustment"])
                if result["scope"]["includeHistory"]:
                    self.assertEqual(hit["authorityAdjustment"], 0)
        self.assertTrue(repeated)

    def test_unreviewed_response_cannot_replace_walkthrough(self):
        page = Path("docs/index.html")
        bundle = json.JSONDecoder().raw_decode(page.read_text(encoding="utf8").split("const samples = ",1)[1])[0]
        bundle["trace/INK-41"]["now"]["extra"] = "unexpected field"
        def response(url,**kw):
            key = urllib.parse.urlsplit(url).path.split("/api/")[1]
            if "?" in url:
                key += "?" + url.split("?",1)[1]
            return io.BytesIO(json.dumps(bundle[key]).encode())
        old = page.read_bytes()
        with patch("urllib.request.urlopen",response), patch.object(Path,"write_text") as out:
            with self.assertRaisesRegex(SystemExit,"review"):
                runpy.run_path("Sample.Knowledge/tools/export_demo.py")
            out.assert_not_called()
        self.assertEqual(old,page.read_bytes())

if __name__ == "__main__":
    unittest.main()
