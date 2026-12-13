"""One real native RC3 upload failure/retry using an isolated loopback proxy.
Only allowlisted status/identity/hash fields are reported. Never logs headers,
request/response bodies, owner keys, bearer tokens or public links.
"""
import argparse
import ctypes
import hashlib
import http.client
import json
import os
from pathlib import Path
import re
import secrets
import socket
import subprocess
import sys
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.request import build_opener, ProxyHandler


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def persist(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


class ControlledProxy(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, *_):
        pass

    def handle(self):
        try:
            super().handle()
        except (ConnectionResetError, BrokenPipeError):
            pass  # The owned application can close a keep-alive socket on exit.

    def do_GET(self):
        self.forward()

    def do_POST(self):
        self.forward()

    def forward(self):
        size = int(self.headers.get("Content-Length", 0))
        if size > 64 * 1024 * 1024:
            self.send_error(400)
            return
        if self.headers.get("Transfer-Encoding", "").lower() == "chunked":
            chunks, total = [], 0
            while True:
                chunk_size = int(self.rfile.readline(128).split(b";", 1)[0].strip(), 16)
                if chunk_size == 0:
                    while self.rfile.readline(8192) not in (b"\r\n", b"\n", b""):
                        pass
                    break
                total += chunk_size
                if total > 64 * 1024 * 1024:
                    self.send_error(413)
                    return
                chunks.append(self.rfile.read(chunk_size))
                if self.rfile.read(2) != b"\r\n":
                    raise ValueError("Invalid chunk framing")
            data = b"".join(chunks)
        else:
            data = self.rfile.read(size)
        route = re.fullmatch(r"/v1/selection-projects/([0-9a-f-]+)/assets/([0-9a-f-]+)/proxy", self.path)
        if route and self.command == "POST":
            with self.server.state_lock:
                self.server.attempts += 1
                attempt = self.server.attempts
            if attempt == 1:
                body = json.dumps({"code": "ServiceError", "message": "Controlled temporary upload failure; retry same identity.", "traceId": "isolated-retry"}).encode()
                self.send_response(503)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)
                self.server.events.append({"attempt": attempt, "status": 503, "forwarded": False,
                                           "projectId": route[1], "assetId": route[2], "bodySha256": hashlib.sha256(data).hexdigest()})
                return
        connection = http.client.HTTPConnection("127.0.0.1", self.server.backend_port, timeout=30)
        try:
            headers = {k: v for k, v in self.headers.items() if k.lower() not in {"host", "connection", "transfer-encoding"}}
            headers["Connection"] = "close"
            headers["Content-Length"] = str(len(data))
            connection.request(self.command, self.path, data, headers)
            response = connection.getresponse()
            body = response.read()
            self.send_response(response.status)
            for k, v in response.getheaders():
                if k.lower() not in {"connection", "transfer-encoding", "content-length", "server", "date"}:
                    self.send_header(k, v)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            if route:
                self.server.events.append({"attempt": attempt, "status": response.status, "forwarded": True,
                                           "projectId": route[1], "assetId": route[2], "bodySha256": hashlib.sha256(data).hexdigest()})
        finally:
            connection.close()


def snapshot(case, service_root):
    workspace = load(case / "runtime/OnlineSelection/workspace.json")
    projects, assets = workspace["Projects"], workspace["Assets"]
    if len(projects) != 1 or len(assets) != 1:
        raise ValueError("Exactly one local album and asset required")
    album, asset = projects[0], assets[0]
    if asset["ProjectId"] != album["Id"]:
        raise ValueError("Local album/asset mismatch")
    source = (case / "sources/ARCH_0001.jpg").resolve()
    if Path(asset["LocalSourcePath"]).resolve() != source:
        raise ValueError("Unexpected source")
    proxy = Path(asset["ProxyJpegPath"]).resolve()
    if not proxy.is_relative_to(case.resolve()):
        raise ValueError("Proxy outside isolated case")
    server = load(service_root / "Data/selection-v1.json")
    # Server JSON contains credentials; keep only allowlisted identity/count fields.
    if not isinstance(server, dict) or len(server) != 1:
        raise ValueError("Exactly one real server album required")
    remote = next(iter(server.values()))
    if remote["id"] != album["Id"]:
        raise ValueError("Server album mismatch")
    return {"albumId": album["Id"], "assetId": asset["Id"], "status": asset["Status"], "lastErrorCode": asset.get("LastErrorCode"),
            "cloudAssetIdPresent": bool(asset.get("CloudAssetId")), "sourceSha256": sha(source), "sourceBytes": source.stat().st_size,
            "proxySha256": sha(proxy), "serverAssetCount": len(remote["assets"]),
            "serverAssetIds": list(remote["assets"]), "serverRevision": remote["revision"]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ["case", "product", "service", "driver"]:
        parser.add_argument("--" + key, required=True, type=Path)
    args = parser.parse_args()
    case = args.case.resolve()
    if case.exists():
        raise FileExistsError("New isolated case required")
    product, service = args.product.resolve(strict=True), args.service.resolve(strict=True)
    if sha(product) != "2d6ada0de7140bcc3d2fea79c1a3b162c44a5096154df49b22747d3a696b6335":
        raise ValueError("Expected RC3 extracted executable")
    backend = port()
    proxy = ThreadingHTTPServer(("127.0.0.1", 0), ControlledProxy)
    proxy.backend_port, proxy.events, proxy.attempts = backend, [], 0
    proxy.state_lock = threading.Lock()
    frontend = proxy.server_port
    key = secrets.token_hex(32)
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("PIXELTART_", "PIXEL_TART_", "KITAO_", "DOTNET_STARTUP_HOOKS", "ASPNETCORE_", "KESTREL_"))}
    # Service root must exist outside case because the native driver owns creating case.
    service_root = case.with_name(case.name + "-service-state")
    if service_root.exists():
        raise FileExistsError("New service root required")
    env.update(PIXELTART_SELECTION_LOCALDEV_ROOT=str(service_root), PIXELTART_SELECTION_LOCALDEV_PORT=str(backend),
               PIXELTART_SELECTION_OWNER_KEY=key, PIXELTART_SELECTION_PUBLIC_BASE_URL=f"http://127.0.0.1:{frontend}",
               RETRY_ENDPOINT=f"http://127.0.0.1:{frontend}/", RETRY_OWNER_KEY=key)
    log_path = case.with_name(case.name + "-service.log")
    results = {}
    server = None
    runner = None
    thread = threading.Thread(target=proxy.serve_forever, daemon=True)
    thread.start()
    try:
        with log_path.open("xb") as log:
            startup = subprocess.STARTUPINFO()
            startup.dwFlags = subprocess.STARTF_USESHOWWINDOW
            startup.wShowWindow = 0
            server = subprocess.Popen([str(service)], cwd=service.parent, env=env, stdout=log, stderr=subprocess.STDOUT,
                                      startupinfo=startup, creationflags=subprocess.CREATE_NEW_CONSOLE | subprocess.CREATE_NEW_PROCESS_GROUP)
        opener = build_opener(ProxyHandler({}))
        due = time.monotonic() + 30
        while time.monotonic() < due:
            if server.poll() is not None:
                raise RuntimeError("Owned service exited before readiness")
            try:
                with opener.open(f"http://127.0.0.1:{backend}/health/ready", timeout=1) as response:
                    ready = json.load(response)
                if ready.get("ready") and ready.get("instanceId") == (service_root / "service-instance.id").read_text(encoding="utf-8-sig").strip():
                    break
            except OSError:
                pass
            time.sleep(.1)
        else:
            raise TimeoutError("Isolated service readiness")
        # Snapshot reads a fixed sibling service root, never a secret-bearing copy.
        env["RETRY_SERVICE_ROOT"] = str(service_root)
        desktop = Path(__file__).parent.parent / "workbench/desktop.py"
        runner = subprocess.Popen([sys.executable, "-B", str(desktop), "--", str(args.driver.resolve(strict=True)), str(case), str(product)], env=env, creationflags=subprocess.CREATE_NO_WINDOW)
        deadline = time.monotonic() + 180
        while runner.poll() is None and time.monotonic() < deadline:
            for phase in ["import", "failed", "retried", "repeat"]:
                if phase in results or not (case / (phase + "-native.json")).is_file():
                    continue
                try:
                    current = snapshot_with_service(case, service_root)
                    events = list(proxy.events)
                    if phase == "import":
                        good = current["serverAssetCount"] == 0 and not current["cloudAssetIdPresent"] and not events
                    elif phase == "failed":
                        good = current["serverAssetCount"] == 0 and not current["cloudAssetIdPresent"] and bool(current["lastErrorCode"]) and len(events) == 1 and events[0]["status"] == 503
                    else:
                        good = current["serverAssetCount"] == 1 and current["serverAssetIds"] == [current["assetId"]] and current["cloudAssetIdPresent"] and current["lastErrorCode"] is None and len(events) == 2 and events[-1]["status"] == 200
                    if phase != "import":
                        good = good and current["albumId"] == results["import"]["albumId"] and current["assetId"] == results["import"]["assetId"] and current["sourceSha256"] == results["import"]["sourceSha256"]
                    if not good:
                        continue
                    results[phase] = current
                    persist(case / (phase + "-verified.json"), current)
                except (OSError, ValueError, KeyError):
                    pass
            time.sleep(.1)
        if runner.poll() is None:
            raise TimeoutError("Owned native driver retained; not killed")
        if runner.returncode or set(results) != {"import", "failed", "retried", "repeat"}:
            raise RuntimeError("Native retry stages did not complete")
        memory, exit_record = load(case / "memory-result.json"), load(case / "exit.private.json")
        launch = load(case / "launch.private.json")
        final = snapshot_with_service(case, service_root)
        events = proxy.events
        checks = {"sameUploadIdentityAndBytes": len(events) == 2 and all(events[0][k] == events[1][k] for k in ["projectId", "assetId", "bodySha256"]),
                  "onlyFirstUploadRejected": [x["status"] for x in events] == [503, 200] and events[0]["forwarded"] is False and events[1]["forwarded"] is True,
                  "onePersistedServerAsset": final["serverAssetCount"] == 1,
                  "repeatButtonDidNotDuplicateUpload": results["repeat"] == results["retried"],
                  "originalUnchanged": results["import"]["sourceSha256"] == final["sourceSha256"],
                  "normalExitSameProcess": exit_record["Id"] == launch["Id"] and exit_record["exited"] and exit_record["exitCode"] == 0,
                  "memoryWithin2GiB": memory["samples"] > 0 and not memory["warning"] and memory["peakPrivateBytes"] < memory["limitBytes"]}
        report = {"status": "PASS" if all(checks.values()) else "FAIL", "checks": checks, "productVersion": launch["version"],
                  "exeSha256": launch["sha256"].lower(), "phases": results, "proxyUploadEvents": events, "memory": memory,
                  "nativeStages": [{"stage": x["stage"], "status": x["status"]} for x in load(case / "RESULTS.private.json")],
                  "screenshots": [{"file": p.name, "sha256": sha(p)} for p in sorted(case.glob("*.png"))],
                  "limits": ["One synthetic JPEG, one controlled 503 before backend commit, normal retry and repeat buttons; no production cloud or upload cancel claim.",
                             "No publish, client token, browser, real account or public link created. Private owner state remains only in isolated roots."]}
        persist(case / "RESULT.json", report)
        print(json.dumps({"status": report["status"], "checks": checks}))
        return 0 if all(checks.values()) else 1
    finally:
        proxy.shutdown()
        proxy.server_close()
        if server is not None and server.poll() is None:
            # Private hidden console/group belongs only to this Popen service.
            # CTRL_BREAK lets .NET ConsoleLifetime drain Kestrel normally.
            kernel = ctypes.WinDLL("kernel32", use_last_error=True)
            kernel.FreeConsole()
            attached = bool(kernel.AttachConsole(server.pid))
            signalled = attached and bool(kernel.GenerateConsoleCtrlEvent(1, server.pid))
            if attached:
                kernel.FreeConsole()
            try:
                code = server.wait(timeout=15) if signalled else None
            except subprocess.TimeoutExpired:
                code = None
            persist(case.with_name(case.name + "-service-exit.json"), {"owned": True, "gracefulConsoleBreakRequested": signalled,
                                                                      "exitCode": code, "retained": code is None, "forcedKill": False})


def snapshot_with_service(case, service_root):
    # Pass path explicitly; no links or moving credential files into the product root.
    return snapshot(case, service_root)


if __name__ == "__main__":
    raise SystemExit(main())
