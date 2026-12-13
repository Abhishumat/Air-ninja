import asyncio
import http
import os
import socket
import ssl
import websockets
from websockets.datastructures import Headers
from websockets.http11 import Response

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
CERT_FILE = os.path.join(SCRIPT_DIR, "cert.pem")
KEY_FILE = os.path.join(SCRIPT_DIR, "key.pem")
HTML_FILE = os.path.join(SCRIPT_DIR, "sword.html")

UDP_IP = "127.0.0.1"
UDP_PORT = 5005
PORT = 8443

udp_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)


def get_lan_ip():
    try:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
            s.connect(("8.8.8.8", 80))
            return s.getsockname()[0]
    except OSError:
        return "127.0.0.1"


def handle_http_request(connection, request):
    # Let WebSocket upgrade requests on /ws proceed normally
    if request.path.startswith("/ws"):
        return None

    clean_path = request.path.split("?", 1)[0].lower()
    if clean_path in ("", "/", "/sword.html"):
        with open(HTML_FILE, "rb") as f:
            body = f.read()
        headers = Headers([
            ("Content-Type", "text/html; charset=utf-8"),
            ("Content-Length", str(len(body))),
            ("Cache-Control", "no-store"),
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


async def main():
    if not os.path.exists(CERT_FILE) or not os.path.exists(KEY_FILE):
        raise FileNotFoundError(
            f"Missing {CERT_FILE} or {KEY_FILE}. Generate with:\n"
            f'openssl req -x509 -newkey rsa:2048 -keyout "{KEY_FILE}" -out "{CERT_FILE}" -days 365 -nodes -subj "/CN=localhost"'
        )

    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.load_cert_chain(CERT_FILE, KEY_FILE)

    lan_ip = get_lan_ip()
    async with websockets.serve(
        ws_handler,
        "0.0.0.0",
        PORT,
        ssl=ctx,
        process_request=handle_http_request,
    ):
        print(f"Open on your phone(s): https://{lan_ip}:{PORT}/sword.html")
        print(f"Single-port HTTPS + WSS bridge running on port {PORT} -> UDP {UDP_IP}:{UDP_PORT}")
        await asyncio.Future()


if __name__ == "__main__":
    asyncio.run(main())
