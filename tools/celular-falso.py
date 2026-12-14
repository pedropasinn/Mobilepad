#!/usr/bin/env python3
"""Celular falso: um segundo controle Mobilepad para testar vários jogadores sem outro celular.

Conecta ao companion como o app faz pelo cabo (127.0.0.1:47800): apresentação com o id do aparelho,
resposta ao sinal de vida do PC e o estado do controle a cada 100 ms. O companion cria para ele um
controle virtual na vaga desse id (o id padrão é o do A55, que tem a vaga 2).

Uso:
  tools/celular-falso.py                 controle pelo teclado (veja as teclas abaixo)
  tools/celular-falso.py --demo          sozinho: gira o analógico e aperta A a cada 2 s
  tools/celular-falso.py --id C320C6B1D36F53EA   outro aparelho (este é o do S25)

Teclas (cada toque segura o botão por um instante; segure a tecla para manter):
  W A S D   analógico esquerdo        setas     direcional
  J  A      K  B      U  X      I  Y          Q  LB     E  RB     Z  LT     C  RT
  Enter  Start        Backspace  Back       H  Home
  X  sair se despedindo (o controle some na hora)
  Ctrl+C  sair sem despedida (simula uma queda: o PC segura o controle por 60 s)
"""
import argparse
import os
import select
import socket
import struct
import sys
import termios
import threading
import time
import tty

UP, DOWN, LEFT, RIGHT = 0x1, 0x2, 0x4, 0x8
START, BACK, LB, RB, HOME = 0x10, 0x20, 0x100, 0x200, 0x400
BTN_A, BTN_B, BTN_X, BTN_Y = 0x1000, 0x2000, 0x4000, 0x8000
KEYS = {"j": BTN_A, "k": BTN_B, "u": BTN_X, "i": BTN_Y, "q": LB, "e": RB, "h": HOME,
        "\r": START, "\n": START, "\x7f": BACK, "\x08": BACK}
ARROWS = {"A": UP, "B": DOWN, "C": RIGHT, "D": LEFT}
STICK = {"w": (0, 32767), "s": (0, -32767), "a": (-32767, 0), "d": (32767, 0)}
HOLD = 0.18  # quanto um toque segura o botão; o terminal não diz quando a tecla foi solta


class Phone:
    def __init__(self, host, port, device_id):
        self.sock = socket.create_connection((host, port))
        self.sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        self.seq = 1
        self.lock = threading.Lock()
        self.alive = True
        self.send(0, struct.pack(">Q", device_id) + b"MBP" + bytes([1]))
        self.reply = self.read_message()  # apresentação do PC
        threading.Thread(target=self.read_loop, daemon=True).start()

    def send(self, kind, payload):
        with self.lock:
            self.sock.sendall(struct.pack("<HBBHB", 7 + len(payload), 1, 22, self.seq, kind) + payload)
            self.seq = self.seq % 65535 + 1

    def read_exact(self, n):
        data = b""
        while len(data) < n:
            chunk = self.sock.recv(n - len(data))
            if not chunk:
                raise ConnectionError("o PC fechou a conexão")
            data += chunk
        return data

    def read_message(self):
        length = struct.unpack("<H", self.read_exact(2))[0]
        rest = self.read_exact(length - 2)
        return rest[2], rest[3:]

    def read_loop(self):
        try:
            while self.alive:
                kind, payload = self.read_message()
                if kind == 35 and len(payload) >= 4:  # sinal de vida: devolve o tempo dele
                    self.send(36, payload[:4])
        except (OSError, ConnectionError):
            self.alive = False

    def state(self, buttons, lx=0, ly=0, lt=0, rt=0):
        self.send(1, struct.pack("<Hhhhhbb", buttons, lx, ly, 0, 0, 0, 0)[:10] + bytes([lt, rt]))


def keyboard(phone):
    held = {}  # botão/eixo -> até quando segurar
    fd = sys.stdin.fileno()
    old = termios.tcgetattr(fd)
    tty.setcbreak(fd)
    print("Controlando pelo teclado. X sai se despedindo; Ctrl+C simula uma queda.")
    try:
        while phone.alive:
            ready, _, _ = select.select([sys.stdin], [], [], 0.05)
            now = time.monotonic()
            if ready:
                ch = os.read(fd, 8).decode(errors="ignore")
                if ch.lower() == "x":
                    phone.send(37, b"")
                    print("Despedida enviada.")
                    return
                if ch.startswith("\x1b[") and len(ch) >= 3 and ch[2] in ARROWS:
                    held[ARROWS[ch[2]]] = now + HOLD
                elif ch.lower() in KEYS or ch in KEYS:
                    held[KEYS.get(ch.lower(), KEYS.get(ch))] = now + HOLD
                elif ch.lower() in STICK:
                    held["stick"] = (now + HOLD, STICK[ch.lower()])
                elif ch.lower() == "z":
                    held["lt"] = now + HOLD
                elif ch.lower() == "c":
                    held["rt"] = now + HOLD
            buttons = 0
            lx = ly = lt = rt = 0
            for key, until in list(held.items()):
                end = until[0] if isinstance(until, tuple) else until
                if end < now:
                    del held[key]
                    continue
                if key == "stick":
                    lx, ly = until[1]
                elif key == "lt":
                    lt = 255
                elif key == "rt":
                    rt = 255
                else:
                    buttons |= key
            phone.state(buttons, lx, ly, lt, rt)
            time.sleep(0.01 if held else 0.1)
    finally:
        termios.tcsetattr(fd, termios.TCSADRAIN, old)


def demo(phone):
    import math
    print("Demonstração: analógico girando e A a cada 2 s. Ctrl+C para (sem despedida).")
    start = time.monotonic()
    while phone.alive:
        t = time.monotonic() - start
        a = BTN_A if (t % 2.0) < 0.15 else 0
        phone.state(a, int(20000 * math.cos(t)), int(20000 * math.sin(t)))
        time.sleep(0.016)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--id", default="68A5A880367709D4", help="id do aparelho em hexadecimal (padrão: o do A55)")
    p.add_argument("--host", default="127.0.0.1")
    p.add_argument("--port", type=int, default=47800)
    p.add_argument("--demo", action="store_true", help="sem teclado: gira o analógico e aperta A")
    a = p.parse_args()
    phone = Phone(a.host, a.port, int(a.id, 16))
    print(f"Conectado ao companion como o aparelho {a.id.upper()}.")
    try:
        (demo if a.demo else keyboard)(phone)
    except KeyboardInterrupt:
        print("\nSaindo sem despedida (como uma queda).")
    if not phone.alive:
        print("A conexão caiu.")
    phone.alive = False
    phone.sock.close()


if __name__ == "__main__":
    main()
