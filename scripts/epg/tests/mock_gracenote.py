#!/usr/bin/env python3
"""Serveur HTTP local pour les tests Gracenote hors réseau externe."""

from http.server import BaseHTTPRequestHandler, HTTPServer
from email.utils import formatdate
import sys
import time


class Handler(BaseHTTPRequestHandler):
    def respond(self):
        path = self.path.split("?", 1)[0]

        self.send_response(429)
        self.send_header("Content-Type", "application/json")

        if path.endswith("/retry-seconds"):
            self.send_header("Retry-After", "120")
        elif path.endswith("/retry-date"):
            self.send_header(
                "Retry-After",
                formatdate(time.time() + 180, usegmt=True),
            )
        elif path.endswith("/retry-past"):
            self.send_header(
                "Retry-After",
                formatdate(time.time() - 60, usegmt=True),
            )

        self.end_headers()
        self.wfile.write(b'{"error":"Too Many Requests"}')

    def do_GET(self):
        self.respond()

    def do_POST(self):
        self.respond()

    def log_message(self, format, *args):
        pass


if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 18872
    server = HTTPServer(("127.0.0.1", port), Handler)
    print(f"Mock Gracenote actif sur 127.0.0.1:{port}", flush=True)
    server.serve_forever()
