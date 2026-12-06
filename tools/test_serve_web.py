#!/usr/bin/env python3
"""Tests of tools/serve_web.py."""
import json, socket, tempfile, threading, unittest, urllib.error, urllib.request
from pathlib import Path

import serve_web


class ServeWebTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        root = Path(self.folder.name)
        self.site, self.results = root / "site", root / "results"
        (self.site / "Build").mkdir(parents=True)
        (self.site / "index.html").write_text("hello")
        for name in ("a.wasm.br", "a.framework.js.br", "a.data.br"):
            (self.site / "Build" / name).write_bytes(b"x")
        self.server = serve_web.server(self.site, self.results, port=0)
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.base = f"http://127.0.0.1:{self.server.server_address[1]}"

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.folder.cleanup()

    def get(self, path):
        with urllib.request.urlopen(self.base + path) as reply:
            return reply.headers, reply.read()

    def put(self, path, body):
        request = urllib.request.Request(self.base + path, data=body, method="PUT")
        with urllib.request.urlopen(request) as reply:
            return reply.status

    def test_brotli_files_say_what_they_hold(self):
        for name, kind in (("a.wasm.br", "application/wasm"), ("a.framework.js.br", "application/javascript"),
                           ("a.data.br", "application/octet-stream")):
            headers, body = self.get("/Build/" + name)
            self.assertEqual("br", headers["Content-Encoding"])
            self.assertEqual(kind, headers["Content-Type"])
            self.assertEqual(b"x", body)
        headers, body = self.get("/index.html?flintBenchRun=1")
        # Without these a browser rounds its clock to 100 microseconds.
        self.assertEqual("same-origin", headers["Cross-Origin-Opener-Policy"])
        self.assertEqual("require-corp", headers["Cross-Origin-Embedder-Policy"])
        self.assertIsNone(headers["Content-Encoding"])
        self.assertEqual(b"hello", body)

    def test_a_report_is_kept_once_under_its_run_and_path(self):
        report = json.dumps({"results": [{"path": "c2"}]}).encode()
        self.assertEqual(200, self.put("/result?run=2", report))
        self.assertEqual(report, (self.results / "run2-c2.json").read_bytes())
        with self.assertRaises(urllib.error.HTTPError) as again:
            self.put("/result?run=2", report)
        self.assertEqual(409, again.exception.code)

    def test_what_is_not_a_report_is_refused(self):
        for path, body in (("/result?run=x", b"{}"), ("/result?run=1", b"nonsense"),
                           ("/result?run=1", b'{"results": [{"path": "../x"}]}'), ("/other", b"{}")):
            with self.assertRaises(urllib.error.HTTPError) as refused:
                self.put(path, body)
            self.assertIn(refused.exception.code, (400, 404))
        self.assertEqual([], list(self.results.glob("*")))

    def test_a_negative_length_or_run_is_refused_instead_of_waiting_for_a_body(self):
        port = self.server.server_address[1]
        for target, length in (("/result?run=1", "-1"), ("/result?run=-1", "2")):
            with socket.create_connection(("127.0.0.1", port), timeout=3) as client:
                client.sendall(f"PUT {target} HTTP/1.1\r\nHost: x\r\nContent-Length: {length}\r\n\r\n{{}}".encode())
                self.assertIn(b" 400 ", client.recv(64))
        self.assertEqual([], list(self.results.glob("*")))


if __name__ == "__main__":
    unittest.main()
