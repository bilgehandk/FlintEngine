#!/usr/bin/env python3
"""Serves a Brotli Unity Web build on this computer and keeps the benchmark reports it sends back. Standard library only.

    serve_web.py <build folder> --results <folder> [--port 8766]

Then open http://127.0.0.1:8766/index.html?flintBenchPaths=c2&flintBenchRun=1 in a browser. A web page has no command
line and no file to fetch: the options come from the address and the report returns as PUT /result.
"""
import argparse, functools, json, re, sys
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

TYPES = {".wasm": "application/wasm", ".js": "application/javascript", ".data": "application/octet-stream"}
LARGEST_REPORT = 1 << 20


class Handler(SimpleHTTPRequestHandler):
    def __init__(self, *arguments, results, **keywords):
        self.results = results
        super().__init__(*arguments, **keywords)

    def guess_type(self, path):
        if str(path).endswith(".br"):
            return TYPES.get(Path(str(path)[:-3]).suffix, "application/octet-stream")
        return super().guess_type(path)

    def end_headers(self):
        if urlsplit(self.path).path.endswith(".br"):
            self.send_header("Content-Encoding", "br")
        self.send_header("Cache-Control", "no-store")
        # An isolated page gets the browser's fine clock.
        self.send_header("Cross-Origin-Opener-Policy", "same-origin")
        self.send_header("Cross-Origin-Embedder-Policy", "require-corp")
        super().end_headers()

    def do_PUT(self):
        address = urlsplit(self.path)
        if address.path != "/result":
            return self.send_error(404)
        try:
            run = int(parse_qs(address.query)["run"][0])
            length = int(self.headers["Content-Length"])
            if run < 0 or length < 0:
                raise ValueError(length)
            body = self.rfile.read(min(length, LARGEST_REPORT))
            path = json.loads(body)["results"][0]["path"]
            if not re.fullmatch(r"[A-Za-z0-9]+", path):
                raise ValueError(path)
        except (KeyError, ValueError, IndexError, TypeError):
            return self.send_error(400)
        self.results.mkdir(parents=True, exist_ok=True)
        try:
            with open(self.results / f"run{run}-{path}.json", "xb") as file:
                file.write(body)
        except FileExistsError:
            return self.send_error(409)
        self.send_response(200)
        self.send_header("Content-Length", "0")
        self.end_headers()

    def log_message(self, form, *arguments):
        pass


def server(folder, results, port):
    """A server for this computer only; port 0 picks a free one."""
    handler = functools.partial(Handler, directory=str(folder), results=Path(results))
    return ThreadingHTTPServer(("127.0.0.1", port), handler)


def main(arguments=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("folder")
    parser.add_argument("--results", required=True)
    parser.add_argument("--port", type=int, default=8766)
    options = parser.parse_args(arguments)
    with server(options.folder, options.results, options.port) as running:
        print(f"serving on http://127.0.0.1:{running.server_address[1]}/", flush=True)
        running.serve_forever()
    return 0


if __name__ == "__main__":
    sys.exit(main())
