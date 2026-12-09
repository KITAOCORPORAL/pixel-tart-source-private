"""Loopback customer bridge and trusted-origin preflight for two existing test invitations."""

import argparse
from datetime import datetime, timedelta, timezone
import hashlib
import hmac
import http.client
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import ipaddress
import json
from pathlib import Path
import re
import socket
import ssl
import subprocess
import sys
from threading import Thread
from urllib.parse import parse_qs, urlencode, urlsplit

LOOPBACK = "127.0.0.1"
ALBUM = r"[0-9a-f]{36}"
GUID = r"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}"
TOKEN = r"[0-9a-fA-F]{64}"
PROTECTED = ("/v1/client/selection/", "/v1/schedule/")
BODY_LIMIT = 16 * 1024 * 1024
RESPONSE_HEADERS = (
    "Content-Type", "Content-Security-Policy", "Referrer-Policy",
    "X-Content-Type-Options",
)


class HandoffError(Exception):
    pass


class TailnetHTTPSConnection(http.client.HTTPSConnection):
    def __init__(self, origin, ip):
        super().__init__(origin.hostname, origin.port, timeout=8, context=ssl.create_default_context())
        # Windows can leave Tailscale's DNS management off. Use the verified node IP
        # from local Tailscale status for TCP and retain the hostname for SNI and TLS validation.
        self._create_connection = lambda address, timeout, source: socket.create_connection(
            (ip, address[1]), timeout, source
        )


def require(condition, message):
    if not condition:
        raise HandoffError(message)


def read_link(file, kind):
    # The complete launch URL is required: JS scrubs the fragment from the address bar.
    raw = Path(file).read_text(encoding="utf-8-sig").strip()
    require(raw and all(32 < ord(c) < 127 for c in raw), f"Invalid {kind} invite")
    try:
        uri = urlsplit(raw)
        origin = f"https://{uri.netloc}"
        require(uri.scheme == "https" and raw.startswith(origin + "/") and uri.hostname
                and uri.username is None and uri.password is None and not uri.query,
                f"Invalid {kind} invite origin")
        fragment = parse_qs(uri.fragment, strict_parsing=True, keep_blank_values=True, max_num_fields=2)
    except ValueError:
        raise HandoffError(f"Invalid {kind} invite") from None
    if kind == "selection":
        match = re.fullmatch("/s/(" + ALBUM + ")", uri.path)
        require(match and set(fragment) == {"token"}, "Expected a complete selection invite")
        identity = match[1]
        require(re.fullmatch(r"token=" + TOKEN, uri.fragment), "Invalid selection invite token")
    else:
        require(uri.path == "/calendar" and set(fragment) == {"token", "booking"}
                and len(fragment["booking"]) == 1 and re.fullmatch(GUID, fragment["booking"][0], re.I),
                "Expected a complete invite targeting one booking")
        require(re.fullmatch(r"(?:token=" + TOKEN + "&booking=" + GUID + "|booking=" + GUID + "&token=" + TOKEN + ")",
                             uri.fragment, re.I), "Invalid calendar invite fragment")
        identity = fragment["booking"][0].lower()
    values = fragment.get("token", [])
    require(len(values) == 1 and re.fullmatch(TOKEN, values[0]), f"Invalid {kind} invite token")
    return {"id": identity, "token": values[0], "suffix": raw[len(origin):], "page": uri.path}


def current_schedule_invite(config_path, original):
    pointer = config_path.parent / 'current-schedule-invite.json'
    if not pointer.exists():
        return original
    value = json.loads(pointer.read_bytes())
    require(value.get('booking') == original['id'], 'Current invitation belongs to another booking')
    operation = value.get('operation', '')
    require(isinstance(operation, str) and re.fullmatch(GUID, operation), 'Invalid schedule invitation reference')
    fresh = read_link(config_path.parent / ('schedule-invite-' + operation + '.txt'), 'schedule')
    require(fresh['id'] == original['id'], 'Current invitation belongs to another booking')
    return fresh


def http_get(connection, path, token=None, limit=2 * 1024 * 1024):
    try:
        connection.request("GET", path, headers={"Authorization": "Bearer " + token} if token else {})
        response = connection.getresponse()
        body = response.read(limit + 1)
        require(len(body) <= limit, "Probe response too large")
        return response.status, body
    finally:
        connection.close()


def require_customer_boundary(config, connection):
    # Even authenticated clients must not reach different appointments or owner/desktop APIs.
    booking = config["schedule"]
    other_id = "00000000-0000-0000-0000-000000000000"
    if other_id == booking["id"]:
        other_id = "11111111-1111-1111-1111-111111111111"
    for path in ("/v1/schedule/devices", "/v1/schedule/bookings/" + other_id,
                 "/v1/selection-projects", "/v1/selection-projects/" + other_id):
        require(http_get(connection(path), path)[0] == 404, "Non-customer route unexpectedly forwarded")
    other_booking = "/v1/schedule/bookings/" + other_id
    require(http_get(connection(other_booking), other_booking, booking["token"])[0] == 404, "Invite reached another booking")


def server_state(config, connection, bridged=False):
    selection = config["selection"]
    schedule = config["schedule"]
    sbase = "/v1/client/selection/" + selection["id"]
    bpath = "/v1/schedule/bookings/" + schedule["id"]
    web = {}
    for path in (selection["page"], "/selection-client.js", "/selection-client.css", schedule["page"],
                 "/calendar-client.js", "/calendar-client.css"):
        status, data = http_get(connection(path), path)
        require(status == 200 and data, "Expected a real product customer page or static file")
        web[path] = hashlib.sha256(data).digest()
    for path in (sbase, "/v1/schedule/session", bpath):
        require(http_get(connection(path), path)[0] == 401, "Anonymous read was not rejected by the product")
    def authenticated(path, source):
        status, data = http_get(connection(path), path, source["token"])
        require(status == 200, "Invitation denied by product backend")
        return json.loads(data)
    album = authenticated(sbase, selection)
    assets = authenticated(sbase + "/assets", selection)
    session = authenticated("/v1/schedule/session", schedule)
    booking = authenticated(bpath, schedule)
    require(album["project"]["publicId"] == selection["id"] and booking["id"].lower() == schedule["id"],
            "Product readback did not match the invitations")
    images = {}
    for item in assets["items"]:
        image_id = item["selectionAssetId"]
        require(re.fullmatch(GUID, image_id, re.I), "Unexpected selection asset identity")
        path = f"{sbase}/assets/{image_id}/preview"
        require(item["previewUrl"] == path, "Product preview does not use this HTTPS origin")
        status, data = http_get(connection(path), path, selection["token"], limit=BODY_LIMIT)
        require(status == 200 and data.startswith(b"\xff\xd8"), "Product JPEG preview could not be read")
        images[image_id] = hashlib.sha256(data).digest()
    require(images and len(images) == len(assets["items"]), "No distinct selection previews")
    day = datetime.fromisoformat(booking["startAtUtc"]).astimezone(timezone.utc).replace(hour=0, minute=0, second=0, microsecond=0)
    bquery = "/v1/schedule/bookings?" + urlencode({"start": (day - timedelta(days=1)).isoformat(),
                                                     "end": (day + timedelta(days=14)).isoformat()})
    items = authenticated(bquery, schedule)["items"]
    target_items = [item for item in items if item["id"].lower() == schedule["id"]]
    require(target_items == [booking] and (not bridged or items == target_items), "Schedule list did not isolate the invited booking")
    return {"album": album, "assets": assets, "session": session, "booking": booking, "images": images,
            "web": web, "calendar": target_items}


def customer_route(config, path, method):
    """Only the two invitation subjects, their static files, and supported HTTP methods."""
    if not path.startswith("/") or len(path) > 1024 or any(c in path for c in "\\#\r\n"):
        return None
    if any(ord(c) < 33 or ord(c) > 126 for c in path):
        return None
    name, separator, query = path.partition("?")
    album = config["selection"]["id"]
    booking = config["schedule"]["id"]
    sbase = "/v1/client/selection/" + album
    bbase = "/v1/schedule/bookings"
    if not separator:
        if method == "GET" and (name in ("/s/" + album, "/selection-client.js", "/selection-client.css", sbase, sbase + "/assets")
                                or re.fullmatch(sbase + r"/assets/" + GUID + r"/(?:thumb|preview)", name, re.I)):
            return "selection"
        if config["interactive"] and ((method == "PUT" and re.fullmatch(sbase + r"/choices/" + GUID, name, re.I))
                                       or (method == "POST" and name == sbase + "/confirm")):
            return "selection"
        if method == "GET" and name in ("/calendar", "/calendar-client.js", "/calendar-client.css",
                                        "/v1/schedule/session", bbase + "/" + booking):
            return "schedule"
        if config["interactive"] and method == "PUT" and name == bbase + "/" + booking:
            return "schedule"
    elif name == bbase and method == "GET":
        try:
            params = parse_qs(query, strict_parsing=True, max_num_fields=2)
        except ValueError:
            return None
        if set(params) == {"start", "end"} and all(len(v) == 1 and len(v[0]) <= 64 for v in params.values()):
            return "schedule"
    return None


class CustomerBridge(BaseHTTPRequestHandler):
    # URLs, tokens, local stories and headers never go to stdout or access logs.
    def log_message(self, *_):
        pass

    def setup(self):
        self.request.settimeout(15)
        super().setup()

    def reply(self, status, data=b"", headers=None):
        self.send_response_only(status)
        self.send_header("Cache-Control", "no-store")
        headers = headers or {"Content-Type": "application/json"}
        for name, value in headers.items():
            self.send_header(name, value)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        if data:
            try:
                self.wfile.write(data)
            except OSError:
                pass  # The client closed; do not log its headers or URL.

    def proxy(self):
        cfg = self.server.config
        kind = customer_route(cfg, self.path, self.command)
        if kind is None:
            return self.reply(404)
        writes = self.command in ("PUT", "POST")
        auth = self.headers.get_all("Authorization") or []
        lengths = self.headers.get_all("Content-Length") or []
        if (len(auth) > 1 or len(lengths) > 1 or self.headers.get("Transfer-Encoding")
            or (lengths and not re.fullmatch(r"[0-9]{1,6}", lengths[0]))):
            return self.reply(400)
        size = int(lengths[0]) if lengths else 0
        if (not writes and size) or size > 16 * 1024:
            return self.reply(413)
        if writes and (self.headers.get_all("Origin") != [cfg["origin"]]
                       or self.headers.get("Content-Type", "").split(";", 1)[0].strip().lower() != "application/json"
                       or not size):
            return self.reply(403)
        headers = {}
        if self.path.startswith(PROTECTED):
            invite = cfg[kind]
            if kind == 'schedule' and 'scheduleConfigPath' in cfg:
                try:
                    invite = current_schedule_invite(cfg['scheduleConfigPath'], invite)
                except (OSError, ValueError, AttributeError, TypeError, HandoffError):
                    return self.reply(503)
            expected = "Bearer " + invite["token"]
            if not auth or not hmac.compare_digest(auth[0].encode("iso-8859-1"), expected.encode("ascii")):
                return self.reply(401, b'{"message":"Invitation required"}')
            headers["Authorization"] = auth[0]
        if writes:
            headers["Content-Type"] = "application/json"
        request_body = self.rfile.read(size) if size else None
        if size and len(request_body) != size:
            return self.reply(400)
        port = cfg[kind + "Port"]
        response_connection = http.client.HTTPConnection(LOOPBACK, port, timeout=10)
        try:
            response_connection.request(self.command, self.path, body=request_body, headers=headers)
            upstream = response_connection.getresponse()
            if 300 <= upstream.status < 400:
                return self.reply(502)
            response_headers = {h: upstream.getheader(h) for h in RESPONSE_HEADERS if upstream.getheader(h) is not None}
            data = upstream.read(BODY_LIMIT + 1)
            if len(data) > BODY_LIMIT:
                return self.reply(502)
            if kind == "schedule" and self.path.startswith("/v1/schedule/bookings?") and upstream.status == 200:
                # Device grants are calendar-wide. The invitation bridge only returns its own booking.
                value = json.loads(data)
                value["items"] = [x for x in value["items"] if x["id"].lower() == cfg["schedule"]["id"]]
                data = json.dumps(value, separators=(",", ":")).encode()
            if kind == "schedule" and upstream.status == 409 and writes:
                value = json.loads(data)
                if "conflicts" in value:
                    value["conflicts"] = [dict(title="另一条预约")] if value["conflicts"] else []
                    data = json.dumps(value, ensure_ascii=False, separators=(",", ":")).encode()
            return self.reply(upstream.status, data, response_headers)
        except (OSError, http.client.HTTPException, ValueError, KeyError, TypeError):
            return self.reply(502)
        finally:
            response_connection.close()

    do_GET = do_PUT = do_POST = proxy

    def do_HEAD(self):
        self.reply(404)

    do_DELETE = do_OPTIONS = do_PATCH = do_HEAD


def tailscale_json(exe, *command):
    try:
        result = subprocess.run([exe, *command], capture_output=True, check=True, encoding="utf-8", timeout=10)
        return json.loads(result.stdout)
    except (OSError, subprocess.SubprocessError, ValueError):
        raise HandoffError("Tailscale state unavailable; no route or link was changed") from None


def check_dedicated_port(config, dns, serve, require_route):
    port = str(config["httpsPort"])
    key = dns + ":" + port

    def on_port(routes):
        return {k: v for k, v in (routes or {}).items() if k.rsplit(":", 1)[-1] == port}

    for foreground in (serve.get("Foreground") or {}).values():
        require(port not in (foreground.get("TCP") or {}) and not on_port(foreground.get("Web"))
                and not on_port(foreground.get("AllowFunnel")), "Dedicated port is in use by a foreground Serve command")
    web = on_port(serve.get("Web"))
    tcp = serve.get("TCP") or {}
    require(not any(on_port(serve.get("AllowFunnel")).values()), "Selected HTTPS port has public Funnel enabled")
    target = f"http://{LOOPBACK}:{config['listenPort']}"
    if web or port in tcp or require_route:
        handlers = (web.get(key) or {}).get("Handlers") or {}
        require(set(web) == {key} and tcp.get(port) == {"HTTPS": True}
                and set(handlers) == {"/"} and set(handlers["/"]) == {"Proxy"}
                and handlers["/"]["Proxy"].rstrip("/") == target,
                "Dedicated port absent or already mapped to a different route; leave it unchanged")
    return "https://" + key


def trusted_origin(config, require_route):
    state = tailscale_json(config["tailscale"], "status", "--json")
    require(state.get("BackendState") != "NeedsLogin", "Company Tailscale NeedsLogin; no route or link was changed")
    require(state.get("BackendState") == "Running", "Company Tailscale is not running; no route or link was changed")
    node = state.get("Self") or {}
    current_tailnet = state.get("CurrentTailnet") or {}
    dns = (node.get("DNSName") or "").rstrip(".").lower()
    suffix = config["tailnetSuffix"]
    require(node.get("Online") and node.get("HostName", "").lower() == config["node"].lower()
            and current_tailnet.get("MagicDNSSuffix", "").rstrip(".").lower() == suffix
            and dns == config["node"].lower() + "." + suffix,
            "Unexpected Tailscale node or tailnet; no route or link was changed")
    require(current_tailnet.get("MagicDNSEnabled") is True, "Phone hostname requires MagicDNS on the authorized tailnet")
    require(dns in [(x or "").rstrip(".").lower() for x in (state.get("CertDomains") or [])],
            "Company node has no authorized HTTPS certificate domain")
    serve = tailscale_json(config["tailscale"], "serve", "status", "--json")
    origin = check_dedicated_port(config, dns, serve, require_route)
    if require_route:
        ips = [ipaddress.ip_address(x) for x in (node.get("TailscaleIPs") or state.get("TailscaleIPs") or [])]
        ip = next((x for x in ips if x in ipaddress.ip_network("100.64.0.0/10")), None)
        require(ip is not None, "No verified company Tailscale IPv4 address")
        config["nodeIp"] = str(ip)
    return origin


def config_from(path):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    for name in ("listenPort", "httpsPort", "selectionPort", "schedulePort"):
        require(type(data.get(name)) is int and 1024 <= data[name] <= 65535, "Invalid dedicated port")
    require(len({data[key] for key in ("listenPort", "httpsPort", "selectionPort", "schedulePort")}) == 4,
            "Dedicated ports must be different")
    require(re.fullmatch(r"[a-z0-9-]+\.ts\.net", data["tailnetSuffix"]), "Expected the original authorized tailnet DNS suffix")
    require(re.fullmatch(r"[a-z0-9-]{1,63}", data["node"], re.I), "Expected the company node hostname")
    data["interactive"] = data.get("interactive") is True
    return data


def local_state(config):
    def connection(path):
        selection = path.startswith(("/selection-client.", "/s/", "/v1/client/selection/"))
        return http.client.HTTPConnection(LOOPBACK, config["selectionPort" if selection else "schedulePort"], timeout=6)
    return server_state(config, connection)


def probe_bridge(cfg, before):
    with ThreadingHTTPServer((LOOPBACK, 0), CustomerBridge) as server:
        server.config = {**cfg, "interactive": False}
        worker = Thread(target=server.serve_forever, daemon=True)
        worker.start()
        try:
            def connection(_):
                return http.client.HTTPConnection(LOOPBACK, server.server_port, timeout=8)
            require_customer_boundary(cfg, connection)
            require(server_state(cfg, connection, bridged=True) == before,
                    "Local bridge did not preserve the product state")
        finally:
            server.shutdown()
            worker.join()


def save_links(parent, cfg, origin):
    # The caller prepares a restricted local config directory outside the checkout.
    # Write both private links together so readers do not get a partial handoff.
    require(not parent.is_relative_to(Path(__file__).resolve().parents[2]), "Keep invitation credentials out of Git")
    target = parent / "verified-links"
    require(not target.exists(), "Verified links already exist; preserve the previous handoff")
    staging = parent / ".verified-links-in-progress"
    staging.mkdir(mode=0o700, exist_ok=False)
    created = []
    try:
        for kind in ("selection", "schedule"):
            file = staging / (kind + ".txt")
            with file.open("x", encoding="utf-8") as handle:
                created.append(file)
                handle.write(origin + cfg[kind]["suffix"] + "\n")
        staging.rename(target)
    except OSError:
        for file in created:
            file.unlink()
        staging.rmdir()
        raise


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("phase", choices=("check-local", "probe-bridge", "preflight", "bridge", "verify"))
    parser.add_argument("--config", required=True, type=Path, help="Private per-machine config outside Git, including invitation file locations")
    parser.add_argument("--write-links", action="store_true", help="Write both links beside the private config after verify")
    args = parser.parse_args()
    try:
        require(not args.write_links or args.phase == "verify", "Links may only be produced after default-trust HTTPS verification")
        cfg_path = args.config.resolve(strict=True)
        cfg = config_from(cfg_path)
        if args.phase in ("preflight", "bridge", "verify"):
            cfg["origin"] = trusted_origin(cfg, args.phase == "verify")
        if args.phase == "preflight":
            print(json.dumps({"status": "TAILNET_READY", "origin": cfg["origin"]}))
            return
        cfg["selection"] = read_link(cfg["selectionInviteFile"], "selection")
        cfg["schedule"] = read_link(cfg["scheduleInviteFile"], "schedule")
        if args.phase == "bridge":
            cfg['scheduleConfigPath'] = cfg_path
            with ThreadingHTTPServer((LOOPBACK, cfg["listenPort"]), CustomerBridge) as server:
                server.config = cfg
                print(json.dumps({"status": "LOOPBACK_BRIDGE_STARTED", "interactive": cfg["interactive"]}), flush=True)
                server.serve_forever()
            return
        before = local_state(cfg)
        print(json.dumps({"status": "LOCAL_BACKENDS_MATCH", "albumRevision": before["album"]["project"]["revision"],
                          "albumLocked": before["album"]["isLocked"], "imageCount": len(before["images"]),
                          "bookingRevision": before["booking"]["revision"]}), flush=True)
        if args.phase == "check-local":
            return
        if args.phase == "probe-bridge":
            probe_bridge(cfg, before)
            print(json.dumps({"status": "LOOPBACK_ONLY_MATCHES_BOTH_INVITATIONS"}))
            return
        origin = cfg["origin"]
        uri = urlsplit(origin)
        def connection(_):
            return TailnetHTTPSConnection(uri, cfg["nodeIp"])
        # Prove trusted TLS on a request containing no customer data before sending credentials.
        require(http_get(connection("/calendar"), "/calendar")[0] == 200, "Standard trust or service routing failed")
        require_customer_boundary(cfg, connection)
        after = server_state(cfg, connection, bridged=True)
        require(before == after, "HTTPS route changed or reached different product data; links not generated")
        if args.write_links:
            save_links(cfg_path.parent, cfg, origin)
        print(json.dumps({"status": "TRUSTED_HTTPS_MATCHES_BOTH_INVITATIONS", "linksWritten": args.write_links}))
    except (OSError, http.client.HTTPException, KeyError, TypeError, ValueError, HandoffError) as error:
        print(str(error) if isinstance(error, HandoffError) else "Trusted HTTPS handoff failed; no data was written to a product backend", file=sys.stderr)
        sys.exit(3)


if __name__ == "__main__":
    main()
