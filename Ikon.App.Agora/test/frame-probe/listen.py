"""Writes down every connection a browser makes to this computer's port, for frame-probe.html.

A made page must not make a browser contact another computer. The probe points its tries at this listener, so a
line printed here is a way out of the frame: a request shows its first line, and a connection that sends nothing
(a preconnect) shows as "connected, sent nothing".

    python3 test/frame-probe/listen.py 8377
"""
import socket
import sys
import threading
import time


def serve(connection: socket.socket, peer) -> None:
    connection.settimeout(2)

    try:
        first = connection.recv(200).split(b"\r\n")[0].decode("ascii", "replace")
    except OSError:
        first = ""

    print(f"{time.strftime('%H:%M:%S')} {first or 'connected, sent nothing'}")
    sys.stdout.flush()

    try:
        connection.sendall(b"HTTP/1.1 204 No Content\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n")
    except OSError:
        pass  # the browser already hung up, and the line above is what matters

    connection.close()


def main() -> None:
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8377
    listener = socket.socket()
    listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    listener.bind(("127.0.0.1", port))
    listener.listen()
    print(f"listening on 127.0.0.1:{port}")
    sys.stdout.flush()

    while True:
        connection, peer = listener.accept()
        threading.Thread(target=serve, args=(connection, peer), daemon=True).start()


if __name__ == "__main__":
    main()
