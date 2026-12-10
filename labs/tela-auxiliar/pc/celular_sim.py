#!/usr/bin/env python3
"""Simulador do celular para a bancada da tela auxiliar: fala o protocolo da porta 47810 como o app
(lê H/V/K, devolve A, E e T), decodifica o H.264 e mede.

- Atraso desenho → quadro decodificado: lê o código de barras de alvos.py em cada quadro (posição
  achada pelo mapeamento, então a leitura também confere rotação e escala da imagem) e devolve `E`.
- Imagem: confere o cinza de cada alvo visível no ponto em que o mapeamento diz que ele está.
- Toque: toca o centro de cada alvo visível (mirando o pixel da imagem que o contém, como um dedo) e
  confere no registro da janela (JSONL) o alvo atingido, o erro em px e o tempo até o clique chegar.
- Dois dedos ao mesmo tempo, para mostrar o que o servidor faz com eles.

Uso: celular_sim.py --alvos alvos.json --log toques.jsonl --origem origem.json [--segundos 8] [--png q.png] [--saida caso.json]
"""
import argparse, json, math, os, socket, struct, sys, threading, time
import av, numpy as np
from mapeamento import Origem


def pct(v, p):
    if not v: return None
    s = sorted(v); return round(s[min(len(s) - 1, int(len(s) * p / 100))], 2)
def resumo(v): return {'n': len(v), 'mediana': pct(v, 50), 'p90': pct(v, 90), 'p99': pct(v, 99), 'pior': round(max(v), 2) if v else None}


class Celular:
    def __init__(self, host, porta):
        self.sk = socket.create_connection((host, porta), timeout=5); self.sk.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        self.sk.settimeout(None)
        self.trava = threading.Lock(); self.tamanho = None; self.pronto = threading.Event()
        self.origem = None; self.barras = None
        self.dec = av.CodecContext.create('h264', 'r'); self.dec.thread_count = 1   # sem fila de threads: sai um quadro por unidade
        self.ultimo = None; self.atrasos = []; self.decod = []; self.invalidos = 0
        self.quadros = 0; self.bytes = 0; self.k = 0; self.t0 = None; self.vivo = True

    def enviar(self, b):
        with self.trava: self.sk.sendall(b)

    def toque(self, dedos):
        """dedos: [(id, x16, y16)]"""
        self.enviar(struct.pack('>BB', ord('T'), len(dedos)) + b''.join(struct.pack('>BHH', *d) for d in dedos))

    def ler_codigo(self, rgb):
        """Bits do código de barras, lidos no centro de cada célula levado à imagem pelo mapeamento."""
        bits = 0
        for (ix, iy) in self.barras:
            bits = (bits << 1) | (1 if rgb[int(iy), int(ix), 1] > 127 else 0)
        return bits

    def laco(self):
        f = self.sk.makefile('rb')
        try:
            while self.vivo:
                cab = f.read(9)
                if len(cab) < 9: break
                tam, tipo, campo = struct.unpack('>IBI', cab); dados = f.read(tam - 5)
                if tipo == ord('H'):
                    self.tamanho = (campo >> 16, campo & 0xFFFF); self.pronto.set()
                elif tipo == ord('K'): self.k += 1
                elif tipo == ord('V'):
                    self.enviar(struct.pack('>BI', ord('A'), campo))
                    self.bytes += len(dados); self.t0 = self.t0 or time.monotonic()
                    t = time.monotonic()
                    for q in self.dec.decode(av.Packet(dados)):
                        agora = time.monotonic(); rgb = q.to_ndarray(format='rgb24')
                        self.quadros += 1; self.ultimo = rgb
                        if self.barras is None: continue
                        bits = self.ler_codigo(rgb)
                        self.enviar(struct.pack('>BII', ord('E'), bits, int((agora - t) * 1e6)))
                        ms = (bits >> 5) & 0xFFFF; soma = (bits >> 1) & 0xF
                        ok = (bits >> 21) & 1 == 1 and bits & 1 == 0 and soma == sum((ms >> s) & 0xF for s in (0, 4, 8, 12)) & 0xF
                        atraso = ((int(agora * 1000) & 0xFFFF) - ms) & 0xFFFF
                        if ok and atraso < 3000: self.atrasos.append(atraso); self.decod.append((agora - t) * 1000)
                        else: self.invalidos += 1
        except OSError: pass
        self.vivo = False


def eventos_desde(log, pos):
    with open(log) as f:
        f.seek(pos); return [json.loads(l) for l in f if l.strip()]


def esperar_eventos(log, pos, tipo, n, limite=1.5):
    fim = time.monotonic() + limite
    while time.monotonic() < fim:
        ev = [e for e in eventos_desde(log, pos) if e['ev'] == tipo]
        if len(ev) >= n: return ev
        time.sleep(0.002)
    return [e for e in eventos_desde(log, pos) if e['ev'] == tipo]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--host', default='127.0.0.1'); ap.add_argument('--porta', type=int, default=47810)
    ap.add_argument('--alvos', required=True); ap.add_argument('--log', required=True); ap.add_argument('--origem', required=True)
    ap.add_argument('--segundos', type=float, default=8); ap.add_argument('--png', default=''); ap.add_argument('--saida', default='')
    ap.add_argument('--caso', default='')
    a = ap.parse_args()
    info = json.load(open(a.alvos))
    c = Celular(a.host, a.porta); threading.Thread(target=c.laco, daemon=True).start()
    if not c.pronto.wait(5): raise SystemExit('o servidor não mandou H')
    o = Origem.de_dict(json.load(open(a.origem)))
    if (o.img_w, o.img_h) != c.tamanho: raise SystemExit(f'H anunciou {c.tamanho}, origem diz {(o.img_w, o.img_h)}')
    j, cb = info['janela'], info['codigo_barras']
    centros = [(j['x'] + cb['x'] + (k + 0.5) * cb['celula_w'], j['y'] + cb['y'] + cb['celula_h'] / 2) for k in range(cb['bits'])]
    if all(o.contem(x, y) for x, y in centros):
        c.barras = [tuple(min(v, lim - 1) for v, lim in zip(o.para_imagem(x, y), (o.img_w, o.img_h))) for x, y in centros]
    else: print('código de barras fora da origem: sem medida de atraso', file=sys.stderr)
    inicio = time.monotonic()
    time.sleep(1.2)
    r = {'caso': a.caso, 'origem': o.para_dict(), 'escala': [round(v, 4) for v in o.escala]}
    # ---------- imagem: o alvo está onde o mapeamento diz? ----------
    visiveis = [al for al in info['alvos'] if o.contem(al['gx'] + 0.5, al['gy'] + 0.5)]
    rgb = c.ultimo; conf = []
    for al in visiveis:   # fora do centro: alvos.py marca cada clique com uma cruz vermelha no ponto tocado
        ix, iy = o.para_imagem(al['gx'] + 0.5 + 0.4 * al['r'], al['gy'] + 0.5 + 0.4 * al['r'])
        x0, y0 = min(int(ix), o.img_w - 2), min(int(iy), o.img_h - 2)
        v = float(rgb[max(0, y0 - 1):y0 + 2, max(0, x0 - 1):x0 + 2].mean())
        conf.append({'id': al['id'], 'esperado': al['cinza'], 'lido': round(v, 1), 'ok': abs(v - al['cinza']) <= 5})
    r['imagem'] = {'alvos_visiveis': len(visiveis), 'cinza_confere': sum(x['ok'] for x in conf), 'pior_diferenca': max((abs(x['lido'] - x['esperado']) for x in conf), default=None),
                   'fora_da_tolerancia': [x for x in conf if not x['ok']]}
    # ---------- toques, um dedo ----------
    toques = []
    for al in visiveis:
        pos = os.path.getsize(a.log)
        x16, y16 = o.pixel_para_u16(al['gx'], al['gy'])
        t = time.monotonic(); c.toque([(0, x16, y16)])
        ev = esperar_eventos(a.log, pos, 'press', 1)
        time.sleep(0.05); c.toque([]); esperar_eventos(a.log, pos, 'release', 1)
        if not ev: toques.append({'id': al['id'], 'chegou': False}); continue
        e = ev[0]
        toques.append({'id': al['id'], 'chegou': True, 'alvo_atingido': e['alvo'], 'certo': e['alvo'] == al['id'],
                       'erro_px': round(math.hypot(e['gx'] - al['gx'], e['gy'] - al['gy']), 2), 'toque_ms': round((e['t'] - t) * 1000, 2)})
    ok = [x for x in toques if x.get('chegou')]
    r['toques'] = {'enviados': len(toques), 'chegaram': len(ok), 'alvo_certo': sum(x['certo'] for x in ok),
                   'erro_px_max': max((x['erro_px'] for x in ok), default=None), 'erro_px_medio': round(sum(x['erro_px'] for x in ok) / len(ok), 3) if ok else None,
                   'toque_ate_clique_ms': resumo([x['toque_ms'] for x in ok]), 'lista': toques}
    # ---------- dois dedos ao mesmo tempo ----------
    if len(visiveis) >= 2:
        a1, a2 = visiveis[0], visiveis[-1]
        pos = os.path.getsize(a.log); t = time.monotonic()
        c.toque([(0, *o.pixel_para_u16(a1['gx'], a1['gy'])), (1, *o.pixel_para_u16(a2['gx'], a2['gy']))])
        time.sleep(0.1); c.toque([(1, *o.pixel_para_u16(a2['gx'], a2['gy']))]); time.sleep(0.1); c.toque([]); time.sleep(0.3)
        ev = [e for e in eventos_desde(a.log, pos) if e['ev'] == 'press']
        r['dois_dedos'] = {'alvos_tocados': [a1['id'], a2['id']], 'cliques_registrados': len(ev), 'alvos_registrados': [e['alvo'] for e in ev]}
    # ---------- resto do tempo: só vídeo ----------
    while time.monotonic() - inicio < a.segundos and c.vivo: time.sleep(0.1)
    dt = time.monotonic() - c.t0 if c.t0 else 0
    r.update({'segundos': round(dt, 1), 'quadros_decodificados': c.quadros, 'quadros_por_s': round(c.quadros / dt, 1) if dt else 0,
              'mbit_s': round(c.bytes * 8 / dt / 1e6, 2) if dt else 0, 'desenho_ate_decodificado_ms': resumo(c.atrasos),
              'decodificacao_ms': resumo(c.decod), 'leituras_invalidas': c.invalidos, 'batimentos_K': c.k})
    if a.png and c.ultimo is not None:
        from PIL import Image
        im = Image.fromarray(c.ultimo); im.thumbnail((480, 480)); im.save(a.png, optimize=True)
    c.vivo = False
    try: c.sk.shutdown(socket.SHUT_RDWR)
    except OSError: pass
    c.sk.close()
    print(json.dumps({k: v for k, v in r.items() if k != 'toques'} | {'toques': {k: v for k, v in r['toques'].items() if k != 'lista'}}, ensure_ascii=False))
    if a.saida: json.dump(r, open(a.saida, 'w'), ensure_ascii=False, indent=1)


if __name__ == '__main__': sys.exit(main())
