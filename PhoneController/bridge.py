import argparse
import asyncio
import errno
import http
import os
import socket
import ssl
import struct
import sys
from urllib.parse import parse_qs
import websockets
from websockets.datastructures import Headers
from websockets.http11 import Response

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
CERT_FILE = os.path.join(SCRIPT_DIR, "cert.pem")
KEY_FILE = os.path.join(SCRIPT_DIR, "key.pem")
HTML_FILE = os.path.join(SCRIPT_DIR, "sword.html")

def get_default_alias():
    env_alias = os.environ.get("AIR_SWORD_ALIAS", "").strip()
    if env_alias:
        return env_alias
    try:
        host = socket.gethostname().strip().lower()
        if host:
            return host if "." in host else f"{host}.local"
    except OSError:
        pass
    return "airsword.local"


UDP_IP = "127.0.0.1"
UDP_PORT = 5005
DEFAULT_PORT = int(os.environ.get("AIR_SWORD_PORT", "8443"))
DEFAULT_ALIAS = get_default_alias()
MDNS_ADDR = "224.0.0.251"
MDNS_PORT = 5353

udp_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)


def normalize_alias(alias):
    cleaned = (alias or "airsword.local").strip().rstrip(".").lower()
    if not cleaned:
        cleaned = "airsword.local"
    if "." not in cleaned:
        cleaned = f"{cleaned}.local"
    return cleaned


def get_local_ipv4s():
    ips = []
    lan_ip = get_lan_ip()
    if lan_ip and lan_ip != "127.0.0.1":
        ips.append(lan_ip)
    try:
        for info in socket.getaddrinfo(socket.gethostname(), None, socket.AF_INET):
            ip = info[4][0]
            if ip and not ip.startswith("127.") and ip not in ips:
                ips.append(ip)
    except OSError:
        pass
    return ips or ["127.0.0.1"]


def pick_ip_for_peer(peer_ip):
    ips = get_local_ipv4s()
    if peer_ip:
        peer_prefix = peer_ip.rsplit(".", 1)[0]
        for ip in ips:
            if ip.rsplit(".", 1)[0] == peer_prefix:
                return ip
    return ips[0]


def encode_dns_name(name):
    out = bytearray()
    for label in name.strip(".").split("."):
        encoded = label.encode("ascii")
        out.append(len(encoded))
        out.extend(encoded)
    out.append(0)
    return bytes(out)


def decode_dns_name(data, offset):
    labels = []
    jumped = False
    orig_offset = offset
    seen = set()
    while offset < len(data):
        if offset in seen:
            return None, len(data)
        seen.add(offset)
        length = data[offset]
        if length == 0:
            offset += 1
            break
        if (length & 0xC0) == 0xC0:
            if offset + 1 >= len(data):
                return None, len(data)
            ptr = ((length & 0x3F) << 8) | data[offset + 1]
            if not jumped:
                orig_offset = offset + 2
                jumped = True
            offset = ptr
            continue
        offset += 1
        if offset + length > len(data):
            return None, len(data)
        labels.append(data[offset:offset + length].decode("ascii", errors="ignore").lower())
        offset += length
    return ".".join(labels), (orig_offset if jumped else offset)


def build_mdns_a_response(alias, ip_str, ttl=120):
    header = struct.pack(">HHHHHH", 0, 0x8400, 0, 1, 0, 0)
    rr_name = encode_dns_name(alias)
    rr_meta = struct.pack(">HHIH", 1, 0x8001, ttl, 4)
    rdata = socket.inet_aton(ip_str)
    return header + rr_name + rr_meta + rdata


class MdnsResponderProtocol(asyncio.DatagramProtocol):
    def __init__(self, alias):
        self.alias = normalize_alias(alias)
        self.transport = None
        self.joined_ips = set()
        self.last_multicast_ip = None

    def connection_made(self, transport):
        self.transport = transport
        self.announce()

    def _sync_multicast_interfaces(self):
        if not self.transport:
            return
        sock = self.transport.get_extra_info("socket")
        if sock is None:
            return
        for ip in get_local_ipv4s():
            if ip == "127.0.0.1" or ip in self.joined_ips:
                continue
            try:
                mreq = struct.pack("=4s4s", socket.inet_aton(MDNS_ADDR), socket.inet_aton(ip))
                sock.setsockopt(socket.IPPROTO_IP, socket.IP_ADD_MEMBERSHIP, mreq)
                self.joined_ips.add(ip)
            except OSError:
                pass
        lan_ip = get_lan_ip()
        if lan_ip != "127.0.0.1" and lan_ip != self.last_multicast_ip:
            try:
                sock.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_IF, socket.inet_aton(lan_ip))
                self.last_multicast_ip = lan_ip
            except OSError:
                pass

    def announce(self):
        if not self.transport:
            return
        self._sync_multicast_interfaces()
        ip_str = get_lan_ip()
        if ip_str == "127.0.0.1":
            ips = get_local_ipv4s()
            ip_str = ips[0]
        pkt = build_mdns_a_response(self.alias, ip_str)
        try:
            self.transport.sendto(pkt, (MDNS_ADDR, MDNS_PORT))
        except OSError:
            pass

    def datagram_received(self, data, addr):
        if len(data) < 12:
            return
        _tx_id, flags, qdcount, _ancount, _nscount, _arcount = struct.unpack(">HHHHHH", data[:12])
        if (flags & 0x8000) != 0 or qdcount == 0:
            return

        offset = 12
        for _ in range(qdcount):
            qname, offset = decode_dns_name(data, offset)
            if qname is None or offset + 4 > len(data):
                return
            qtype, qclass = struct.unpack(">HH", data[offset:offset + 4])
            offset += 4
            unicast_reply = bool(qclass & 0x8000)
            qclass &= 0x7FFF

            if qname == self.alias and qclass in (1, 255) and qtype in (1, 255):
                ip_str = pick_ip_for_peer(addr[0] if addr else None)
                pkt = build_mdns_a_response(self.alias, ip_str)
                try:
                    if unicast_reply and addr:
                        self.transport.sendto(pkt, addr)
                    else:
                        self.transport.sendto(pkt, (MDNS_ADDR, MDNS_PORT))
                except OSError:
                    pass
                return


async def start_mdns_responder(loop, alias):
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM, socket.IPPROTO_UDP)
    sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    try:
        sock.bind(("", MDNS_PORT))
        joined = False
        for ip in get_local_ipv4s():
            try:
                mreq = struct.pack("=4s4s", socket.inet_aton(MDNS_ADDR), socket.inet_aton(ip))
                sock.setsockopt(socket.IPPROTO_IP, socket.IP_ADD_MEMBERSHIP, mreq)
                joined = True
            except OSError:
                pass
        if not joined:
            mreq = struct.pack("=4s4s", socket.inet_aton(MDNS_ADDR), socket.inet_aton("0.0.0.0"))
            sock.setsockopt(socket.IPPROTO_IP, socket.IP_ADD_MEMBERSHIP, mreq)

        lan_ip = get_lan_ip()
        if lan_ip != "127.0.0.1":
            try:
                sock.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_IF, socket.inet_aton(lan_ip))
            except OSError:
                pass
        sock.setsockopt(socket.IPPROTO_IP, socket.IP_MULTICAST_TTL, 255)
        sock.setblocking(False)
        transport, protocol = await loop.create_datagram_endpoint(
            lambda: MdnsResponderProtocol(alias),
            sock=sock,
        )
        return transport, protocol
    except OSError as err:
        sock.close()
        print(f"mDNS alias warning ({err}); use fallback IP if .local does not resolve.", file=sys.stderr)
        return None, None


def get_lan_ip():
    try:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
            s.connect(("8.8.8.8", 80))
            return s.getsockname()[0]
    except OSError:
        try:
            return socket.gethostbyname(socket.gethostname())
        except OSError:
            return "127.0.0.1"


def handle_http_request(connection, request):
    # Let WebSocket upgrade requests on /ws proceed normally
    if request.path.startswith("/ws"):
        return None

    path_parts = request.path.split("?", 1)
    clean_path = path_parts[0].lower()
    query = path_parts[1] if len(path_parts) > 1 else ""

    if clean_path == "/pkt":
        params = parse_qs(query, keep_blank_values=False)
        for msg in params.get("m", ()):
            if msg:
                udp_sock.sendto(msg.encode("utf-8"), (UDP_IP, UDP_PORT))
        headers = Headers([
            ("Content-Length", "0"),
            ("Cache-Control", "no-store"),
            ("Connection", "close"),
        ])
        return Response(http.HTTPStatus.NO_CONTENT, "No Content", headers, b"")

    if clean_path in ("", "/", "/sword.html"):
        with open(HTML_FILE, "rb") as f:
            body = f.read()
        headers = Headers([
            ("Content-Type", "text/html; charset=utf-8"),
            ("Content-Length", str(len(body))),
            ("Cache-Control", "no-store"),
            ("Connection", "close"),
        ])
        return Response(http.HTTPStatus.OK, "OK", headers, body)

    return Response(http.HTTPStatus.NOT_FOUND, "Not Found", Headers([("Content-Length", "9")]), b"Not Found")


async def ws_handler(websocket):
    peer = websocket.remote_address
    print(f"Phone WebSocket connected: {peer}")
    packet_count = 0
    try:
        async for message in websocket:
            udp_sock.sendto(message.encode("utf-8"), (UDP_IP, UDP_PORT))
            packet_count += 1
            if packet_count == 1:
                print(f"Receiving packets from {peer}: {message}")
    except websockets.exceptions.ConnectionClosed:
        pass
    finally:
        print(f"Phone WebSocket disconnected: {peer} (packets forwarded: {packet_count})")


async def main(port, alias):
    if not os.path.exists(CERT_FILE) or not os.path.exists(KEY_FILE):
        raise FileNotFoundError(
            f"Missing {CERT_FILE} or {KEY_FILE}. Generate with:\n"
            f'openssl req -x509 -newkey rsa:2048 -keyout "{KEY_FILE}" -out "{CERT_FILE}" -days 365 -nodes -subj "/CN=localhost"'
        )

    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.load_cert_chain(CERT_FILE, KEY_FILE)

    loop = asyncio.get_running_loop()
    resolved_alias = normalize_alias(alias)
    lan_ip = get_lan_ip()
    mdns_transport = None
    try:
        async with websockets.serve(
            ws_handler,
            "0.0.0.0",
            port,
            ssl=ctx,
            process_request=handle_http_request,
        ):
            mdns_transport, mdns_proto = await start_mdns_responder(loop, resolved_alias)
            if mdns_proto is not None:
                print(f"Open on your phone(s): https://{resolved_alias}:{port}")
                print(f"Fallback IP (if .local is blocked on this Wi-Fi): {lan_ip}:{port}")
            else:
                print(f"Open on your phone(s): https://{lan_ip}:{port}")
            print(f"Single-port HTTPS + WSS bridge running on port {port} -> UDP {UDP_IP}:{UDP_PORT}")
            while True:
                await asyncio.sleep(5)
                if mdns_proto is not None:
                    mdns_proto.announce()
    except OSError as err:
        if err.errno == errno.EADDRINUSE or getattr(err, "winerror", None) == 10048:
            print(
                f"Port {port} is already in use (WinError 10048 / address already in use).\n"
                f"If Unity is running, AirSwordBridge already started bridge.py automatically.\n"
                f"Otherwise check running processes with: netstat -ano | findstr :{port}",
                file=sys.stderr,
            )
            return 1
        raise
    finally:
        if mdns_transport is not None:
            mdns_transport.close()
    return 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Air Sword HTTPS + WebSocket to UDP bridge")
    parser.add_argument("--port", type=int, default=DEFAULT_PORT, help=f"Port to listen on (default: {DEFAULT_PORT})")
    parser.add_argument("--alias", type=str, default=DEFAULT_ALIAS, help=f"mDNS alias hostname (default: {DEFAULT_ALIAS})")
    args = parser.parse_args()

    exit_code = 0
    try:
        exit_code = asyncio.run(main(args.port, args.alias))
    except KeyboardInterrupt:
        print("\nBridge stopped.")
    finally:
        udp_sock.close()
    sys.exit(exit_code)
