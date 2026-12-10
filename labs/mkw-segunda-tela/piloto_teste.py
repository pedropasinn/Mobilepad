#!/usr/bin/env python3
"""Piloto de teste: dirige o kart do jogador sozinho, seguindo a rota dos CPUs lida do KMP.

Serve para conferir o leitor (volta, colocação e item do jogador) sem ninguém no controle.
Cria um segundo controle virtual com o mesmo nome do Mobilepad (o Dolphin lê evdev/0 e evdev/1).

Uso: piloto_teste.py [--segundos 120] [--sinal 1|-1]
"""
import argparse, fcntl, json, math, os, struct, sys, time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import leitor

BTN_A, ABS_X, ABS_Y = 0x130, 0, 1


class Controle:
    def __init__(self):
        self.fd = fd = os.open('/dev/uinput', os.O_WRONLY | os.O_NONBLOCK)
        for ev in (1, 3): fcntl.ioctl(fd, 0x40045564, ev)                       # UI_SET_EVBIT
        fcntl.ioctl(fd, 0x40045565, BTN_A)                                      # UI_SET_KEYBIT
        for c in (ABS_X, ABS_Y):
            fcntl.ioctl(fd, 0x40045567, c)                                      # UI_SET_ABSBIT
            fcntl.ioctl(fd, 0x401c5504, struct.pack('HHiiiiii', c, 0, 0, -32768, 32767, 0, 0, 0))
        fcntl.ioctl(fd, 0x405c5503, struct.pack('HHHH80sI', 0x03, 0x045e, 0x028e, 0x114, b'Microsoft X-Box 360 pad', 0))
        fcntl.ioctl(fd, 0x5501)                                                 # UI_DEV_CREATE

    def ev(self, t, c, v): os.write(self.fd, struct.pack('qqHHi', 0, 0, t, c, v))

    def estado(self, acelera, direcao):
        self.ev(1, BTN_A, 1 if acelera else 0)
        self.ev(3, ABS_X, int(max(-1, min(1, direcao)) * 32767))
        self.ev(0, 0, 0)

    def fechar(self):
        try:
            self.estado(False, 0); fcntl.ioctl(self.fd, 0x5502); os.close(self.fd)
        except OSError: pass


def rota_linear(kmp):
    """Uma volta da rota dos CPUs, seguindo sempre a primeira saída de cada bifurcação."""
    grupos, pts, g, vistos = kmp['rota'], [], 0, set()
    while g not in vistos and g < len(grupos):
        vistos.add(g); pts += [(p[0], p[1]) for p in grupos[g]['pontos']]
        if not grupos[g]['prox']: break
        g = grupos[g]['prox'][0]
    return pts


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--segundos', type=float, default=120)
    ap.add_argument('--sinal', type=int, default=1, help='inverta (-1) se o kart virar para o lado errado')
    a = ap.parse_args()
    mem = leitor.Memoria()
    kmp = leitor.ler_kmp(mem)
    if not kmp: print('sem pista carregada'); return 1
    rota = rota_linear(kmp)
    ctl = Controle(); time.sleep(1.5)   # o Dolphin precisa enxergar o controle novo
    fim, alvo, ultimo = time.monotonic() + a.segundos, 0, 0
    try:
        while time.monotonic() < fim:
            e = leitor.ler_estado(mem)
            eu = next((j for j in e.get('jogadores', []) if j['id'] == e.get('eu')), None)
            if not eu or e['estado'] not in ('correndo', 'contagem'):
                ctl.estado(False, 0); time.sleep(0.2)
                if e['estado'] in ('terminou', 'fora'): break
                continue
            x, z = eu['pos'][0], eu['pos'][2]
            # alvo: o ponto da rota mais próximo, alguns pontos à frente
            perto = min(range(len(rota)), key=lambda i: (rota[i][0] - x) ** 2 + (rota[i][1] - z) ** 2)
            alvo = (perto + 2) % len(rota)
            dx, dz = rota[alvo][0] - x, rota[alvo][1] - z
            fx, fz = eu['frente']
            cruz = fx * dz - fz * dx
            esc = fx * dx + fz * dz
            ang = math.atan2(cruz, esc)
            ctl.estado(e['estado'] == 'correndo', a.sinal * max(-1, min(1, ang * 1.6)))
            if time.monotonic() - ultimo > 2:
                ultimo = time.monotonic()
                print(json.dumps({'t': round(fim - time.monotonic()), 'volta': eu['volta'], 'col': eu['colocacao'], 'prog': round(eu['progresso'], 3),
                                  'item': eu['item'], 'item_nome': eu['item_nome'], 'qtd': eu['item_qtd'], 'ang': round(ang, 2)}, ensure_ascii=False), flush=True)
            time.sleep(1 / 60)
    finally:
        ctl.fechar()
    return 0


if __name__ == '__main__': sys.exit(main())
