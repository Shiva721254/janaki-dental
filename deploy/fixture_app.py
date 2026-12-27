"""Fictional loopback-only service; no clinical or release material."""
import json
import os
import sys
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.error import HTTPError
from urllib.request import ProxyHandler, Request, build_opener

VERSION = os.environ.get("FIXTURE_VERSION")
NOTICE = b"Request submission is disabled"


class Handler(BaseHTTPRequestHandler):
    def respond(self, status, data):
        self.send_response(status)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        if self.path == "/health":
            healthy = os.environ.get("FIXTURE_FAILURE") != "yes"
            data = json.dumps({"version": VERSION, "healthy": healthy}).encode()
            self.respond(200 if healthy else 503, data)
        elif self.path == "/Request":
            self.respond(200, NOTICE)
        else:
            self.respond(404, b"not found")

    def do_POST(self):
        self.respond(405, NOTICE)


def serve():
    if VERSION not in ("baseline", "candidate"):
        raise SystemExit("fixture version required")
    HTTPServer(("127.0.0.1", 8080), Handler).serve_forever()


def health_response(opener):
    try:
        return opener.open("http://127.0.0.1:8080/health", timeout=2)
    except HTTPError as error:
        return error


def probe(expected, failed):
    opener = build_opener(ProxyHandler({}))
    status = 503 if failed else 200
    with health_response(opener) as response:
        if response.code != status or json.load(response) != {"version": expected, "healthy": not failed}:
            raise SystemExit("fixture identity or health mismatch")
    check_request_gate(opener)


def check_request_gate(opener):
    url = "http://127.0.0.1:8080/Request"
    with opener.open(url, timeout=2) as response:
        if response.status != 200 or response.read() != NOTICE:
            raise SystemExit("fixture request gate mismatch")
    check_post(opener, url)


def check_post(opener, url):
    try:
        with opener.open(Request(url, method="POST"), timeout=2):
            raise SystemExit("fixture POST unexpectedly accepted")
    except HTTPError as error:
        with error:
            if error.code != 405 or error.read() != NOTICE:
                raise SystemExit("fixture POST rejection mismatch")


if __name__ == "__main__":
    if sys.argv[1:] == ["serve"]:
        serve()
    elif len(sys.argv) == 4 and sys.argv[1] == "probe" and sys.argv[3] in ("healthy", "unhealthy"):
        probe(sys.argv[2], sys.argv[3] == "unhealthy")
    else:
        raise SystemExit("invalid fixture invocation")
