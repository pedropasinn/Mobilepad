#!/usr/bin/env python3
"""Quatro celulares falsos contra um companion de verdade: vagas, atraso, queda, volta e despedida.

O companion roda numa rede e numa pasta pessoal só dele (unshare), então não vê nem altera o que já
está em uso no computador. Os controles virtuais são reais: não rode com um jogo aberto.

    tools/teste-celulares.py CAMINHO/mobilepad-companion [--toques 500]

Mede do envio do estado (neste computador) até o evento chegar em /dev/input: companion e controle
virtual, sem o cabo nem o rádio. Sai com 0 quando tudo confere.
"""
import argparse, glob, importlib.util, os, random, select, statistics, struct, subprocess, sys, tempfile, threading, time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("celular_falso", os.path.join(HERE, "celular-falso.py"))
cf = importlib.util.module_from_spec(spec); spec.loader.exec_module(cf)

EVENT = struct.Struct("llHHi")
BTN_SOUTH, EV_KEY = 0x130, 1
IDS = [0xA1, 0xA2, 0xA3, 0xA4]
bad = 0


def check(ok, text):
    global bad
    bad += not ok
    print(("ok    " if ok else "FALHA ") + text, flush=True)


def pads(before):
    """Nome -> /dev/input/eventN dos controles criados depois de `before`."""
    found = {}
    for path in glob.glob("/sys/class/input/event*"):
        node = os.path.basename(path)
        try:
            name = open(path + "/device/name").read().strip()
        except OSError:
            continue
        if node not in before and name.startswith("Microsoft X-Box 360 pad"):
            found[name] = "/dev/input/" + node
    return found


def wait(what, seconds=5):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        if (r := what()):
            return r
        time.sleep(0.02)
    return what()


class Reader:
    def __init__(self, node):
        self.fd = os.open(node, os.O_RDONLY | os.O_NONBLOCK)
        self.events = []

    def drain(self, seconds=0.0):
        end = time.monotonic() + seconds
        while True:
            left = max(0, end - time.monotonic())
            if not select.select([self.fd], [], [], left)[0]:
                return
            data = os.read(self.fd, EVENT.size * 64)
            for s, us, kind, code, value in EVENT.iter_unpack(data):
                if kind == EV_KEY:
                    self.events.append((s * 1_000_000 + us, code, value))


def presses(phone, count, sent, seed):
    rnd = random.Random(seed)
    for i in range(count * 2):
        down = i % 2 == 0
        sent.append((time.time_ns() // 1000, int(down)))
        phone.state(cf.BTN_A if down else 0)
        time.sleep(rnd.uniform(0.012, 0.030))


def run(a):
    before = {os.path.basename(p) for p in glob.glob("/sys/class/input/event*")}
    log = open(os.path.join(os.environ["HOME"], "saida.txt"), "w")
    pc = subprocess.Popen([a.companion, "--terminal", "--reconnect-hold", "5"], stdout=log, stderr=log, stdin=subprocess.DEVNULL)
    try:
        def connect(i):
            try:
                return cf.Phone("127.0.0.1", 47800, i)
            except OSError:
                return None
        phones = [wait(lambda: connect(IDS[0]), 15)]
        for i in IDS[1:]:
            phones.append(connect(i))
        check(all(phones), "quatro celulares conectados")
        want = ["Microsoft X-Box 360 pad"] + [f"Microsoft X-Box 360 pad {n}" for n in (2, 3, 4)]
        nodes = wait(lambda: (p := pads(before)) and sorted(p) == want and p) or {}
        check(sorted(nodes) == want, f"quatro controles, um por celular: {len(nodes)}")
        time.sleep(0.5)
        readers = [Reader(nodes[n]) for n in want]
        for r in readers:
            r.drain()
            r.events.clear()

        sent = [[] for _ in phones]
        jobs = [threading.Thread(target=presses, args=(p, a.toques, sent[i], i)) for i, p in enumerate(phones)]
        for j in jobs: j.start()
        while any(j.is_alive() for j in jobs):
            for r in readers: r.drain(0.002)
        for r in readers: r.drain(0.2)
        delays = []
        for i, r in enumerate(readers):
            got = [(t, v) for t, code, v in r.events if code == BTN_SOUTH]
            alien = sum(code != BTN_SOUTH for _, code, _ in r.events)
            check([v for _, v in got] == [v for _, v in sent[i]] and not alien,
                  f"jogador {i + 1}: {len(got) // 2} de {a.toques} toques, em ordem, só no controle dele")
            delays += [(g[0] - s[0]) / 1000 for g, s in zip(got, sent[i])]
        delays.sort()
        q = lambda p: delays[min(len(delays) - 1, int(p * len(delays)))]
        print(f"      atraso, quatro ao mesmo tempo, {len(delays)} estados: P50 {statistics.median(delays):.2f}  P95 {q(.95):.2f}  P99 {q(.99):.2f}  pior {delays[-1]:.2f} ms")

        phones[1].state(cf.BTN_A); readers[1].drain(0.2); readers[1].events.clear()
        phones[1].alive = False; t0 = time.time_ns() // 1000
        phones[1].sock.shutdown(2); phones[1].sock.close()
        readers[1].drain(1.0)
        up = [t for t, c, v in readers[1].events if c == BTN_SOUTH and v == 0]
        check(bool(up), "celular 2 caiu com A apertado: botão solto" + (f" em {(up[0] - t0) / 1000:.1f} ms" if up else ""))
        check(want[1] in pads(before), "o controle dele continua no computador")
        phones[1] = connect(IDS[1]); time.sleep(0.3)
        readers[1].events.clear(); phones[1].state(cf.BTN_A); readers[1].drain(0.3)
        check(any(c == BTN_SOUTH and v for _, c, v in readers[1].events) and pads(before) == nodes, "voltou como jogador 2, no mesmo controle")

        phones[3].send(37, b""); phones[3].alive = False; phones[3].sock.close()  # como o app faz
        check(wait(lambda: want[3] not in pads(before), 3), "celular 4 se despediu: o controle sumiu")
        phones[2].alive = False; phones[2].sock.close(); time.sleep(3)
        check(want[2] in pads(before), "celular 3 caiu: controle guardado durante a espera")
        check(wait(lambda: want[2] not in pads(before), 6), "passada a espera (5 s no teste), o controle saiu")
    finally:
        pc.terminate()
        try:
            pc.wait(5)
        except subprocess.TimeoutExpired:
            pc.kill()
    check(wait(lambda: not pads(before), 3), "fechar o companion remove todos os controles")
    return 1 if bad else 0


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("companion")
    p.add_argument("--toques", type=int, default=500)
    p.add_argument("--dentro", action="store_true", help=argparse.SUPPRESS)
    a = p.parse_args()
    if a.dentro:
        subprocess.run(["ip", "link", "set", "lo", "up"], check=True)
        return run(a)
    with tempfile.TemporaryDirectory(prefix="mobilepad-teste-") as home:
        env = {"HOME": home, "PATH": "/usr/bin:/bin", "LANG": "C.UTF-8"}
        return subprocess.run(["unshare", "-rn", sys.executable, os.path.abspath(__file__), os.path.abspath(a.companion), "--toques", str(a.toques), "--dentro"], env=env).returncode


if __name__ == "__main__":
    sys.exit(main())
