#!/usr/bin/env python3
"""Minimal Mobilepad host for tests: speaks the phone protocol (docs/PROTOCOL.md) on TCP 47800,
answers discovery on UDP 47801 and writes every distinct controller state it receives as one JSON
line. It creates no virtual controller.

    python3 mock_companion.py --log /tmp/mock.jsonl            # serve until killed
    python3 mock_companion.py --check /tmp/mock.jsonl          # did the expected input arrive?
"""
import argparse
import json
import socket
import struct
import sys
import threading

A, DPAD_UP, RB = 0x1000, 0x0001, 0x0200


def read_exact(conn, n):
    data = b''
    while len(data) < n:
        chunk = conn.recv(n - len(data))
        if not chunk:
            return None
        data += chunk
    return data


def host_frame(kind, payload):
    return struct.pack('<HBBB', 5 + len(payload), 1, 9, kind) + payload


def serve_phone(conn, log):
    last = None
    try:
        while True:
            head = read_exact(conn, 2)
            if head is None:
                break
            length = struct.unpack('<H', head)[0]
            body = read_exact(conn, length - 2)
            if body is None or len(body) < 5:
                break
            kind, payload = body[4], body[5:]
            if kind == 0:  # hello → reply: states stay on TCP (UDP port 0), host code 2 = Linux
                log({'event': 'hello', 'mobilepad': payload[8:11] == b'MBP'})
                conn.sendall(host_frame(0, struct.pack('<HB', 0, 2)))
            elif kind == 1 and len(payload) >= 12:
                buttons, lx, ly, rx, ry, lt, rt = struct.unpack('<HhhhhBB', payload[:12])
                state = {'buttons': buttons, 'lx': lx, 'ly': ly, 'rx': rx, 'ry': ry, 'lt': lt, 'rt': rt}
                if state != last:
                    last = state
                    log({'event': 'state', **state})
                    if buttons & A:  # rumble back, as a game would
                        conn.sendall(host_frame(2, bytes([200, 0, 1])))
    except OSError:
        pass
    finally:
        log({'event': 'closed'})
        conn.close()


def discovery():
    udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    udp.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    try:
        udp.bind(('0.0.0.0', 47801))
    except OSError:
        return  # a real companion is already answering here
    while True:
        data, who = udp.recvfrom(256)
        if data.startswith(b'MBP-DISCOVER'):
            udp.sendto(b'MBP-HERE 47800 Mock companion', who)


def serve(path, port):
    lock = threading.Lock()
    out = open(path, 'a', buffering=1)

    def log(entry):
        with lock:
            out.write(json.dumps(entry) + '\n')

    threading.Thread(target=discovery, daemon=True).start()
    tcp = socket.socket()
    tcp.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    tcp.bind(('0.0.0.0', port))
    tcp.listen()
    print(f'mock companion on {port}', flush=True)
    while True:
        conn, _ = tcp.accept()
        conn.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        threading.Thread(target=serve_phone, args=(conn, log), daemon=True).start()


def check(path):
    entries = [json.loads(line) for line in open(path)]
    states = [e for e in entries if e['event'] == 'state']
    checks = {
        'hello with the Mobilepad extension': any(e['event'] == 'hello' and e['mobilepad'] for e in entries),
        'button A pressed': any(s['buttons'] & A for s in states),
        'button A released again': any(not s['buttons'] & A for s in states[1:]),
        'd-pad up': any(s['buttons'] & DPAD_UP for s in states),
        'right shoulder': any(s['buttons'] & RB for s in states),
        'right trigger fully pressed': any(s['rt'] == 255 for s in states),
        'left stick pushed right': any(s['lx'] > 20000 and abs(s['ly']) < 12000 for s in states),
        'stick back to the centre at the end': bool(states) and states[-1]['lx'] == 0 and states[-1]['buttons'] == 0,
        'connection closed after Disconnect': any(e['event'] == 'closed' for e in entries),
    }
    for name, ok in checks.items():
        print(('ok   ' if ok else 'FAIL ') + name)
    print(f'{len(states)} distinct states received')
    return all(checks.values())


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--log')
    parser.add_argument('--check')
    parser.add_argument('--port', type=int, default=47800)
    args = parser.parse_args()
    if args.check:
        sys.exit(0 if check(args.check) else 1)
    serve(args.log or '/tmp/mock.jsonl', args.port)
