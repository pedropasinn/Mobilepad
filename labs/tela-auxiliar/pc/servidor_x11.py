#!/usr/bin/env python3
"""Servidor de bancada da tela auxiliar para X11 (sem Hyprland). Mesmo protocolo de servidor.py na
porta 47810, para o app atual funcionar sem mudança.

Captura uma saída inteira, uma janela (pelo título) ou uma região (de uma janela ou da saída) com o
x11grab, gira e escala, codifica em H.264 de baixa latência (libx264 ultrafast/zerolatency, perfil
baseline, sem quadros B, como captura.c) e injeta os toques recebidos por XTest, passando pelo
mapeamento.py (recorte, escala e rotação).

Limitação: XTest só tem um ponteiro. O primeiro dedo que desce vira o mouse (botão 1) até subir; os
outros dedos são ignorados e contados. O servidor do Hyprland usa uma tela de toque virtual (uinput,
multitoque), onde cada dedo chega separado.

Uso: servidor_x11.py --modo janela --janela mobilepad-alvos [--rotacao 90] [--escala 0.5 | --tamanho 640x360]
     servidor_x11.py --modo regiao --janela mobilepad-alvos --regiao 120,40,960,600
     servidor_x11.py --modo saida [--monitor NOME]
Precisa de: python3, python-xlib e PyAV (pip install python-xlib av), DISPLAY de um servidor X11.
"""
import argparse, collections, json, os, re, signal, socket, struct, sys, threading, time
from fractions import Fraction
import av
from av.video.frame import PictureType
from Xlib import X, display
from Xlib.ext import xtest
from mapeamento import Origem, regiao_em, ret_de_texto

PORTA = 47810


def pct(v, p):
    if not v: return None
    s = sorted(v); return round(s[min(len(s) - 1, int(len(s) * p / 100))], 2)
def resumo(v): return {'n': len(v), 'mediana': pct(v, 50), 'p90': pct(v, 90), 'p99': pct(v, 99), 'pior': round(max(v), 2) if v else None}


# ---------- origem ----------
def janelas(d, raiz):
    """(título, janela) de toda a árvore."""
    pilha = [raiz]
    while pilha:
        j = pilha.pop()
        try:
            nome = j.get_wm_name()
            filhos = j.query_tree().children
        except Exception: continue
        if isinstance(nome, bytes): nome = nome.decode(errors='replace')
        if nome: yield nome, j
        pilha.extend(filhos)


def resolver_origem(d, a):
    raiz = d.screen().root
    if a.modo == 'saida' or not a.janela:   # a saída (monitor RandR) inteira, ou a base da região
        mons = [(d.get_atom_name(m.name), (m.x, m.y, m.width_in_pixels, m.height_in_pixels)) for m in raiz.xrandr_get_monitors().monitors]
        nome, base = next(((n, r) for n, r in mons if not a.monitor or n == a.monitor), (None, None))
        if base is None: raise SystemExit(f'monitor {a.monitor!r} não encontrado; há: {[n for n, _ in mons]}')
    else:
        for nome, j in janelas(d, raiz):
            if re.search(a.janela, nome):
                g = j.get_geometry(); t = j.translate_coords(raiz, 0, 0)
                if g.width > 1 and g.height > 1: base = (-t.x, -t.y, g.width, g.height); break
        else: raise SystemExit(f'nenhuma janela com título que case com {a.janela!r}')
    if a.modo == 'regiao':
        if not a.regiao: raise SystemExit('--modo regiao precisa de --regiao x,y,w,h')
        x, y, w, h = regiao_em(base, ret_de_texto(a.regiao))
    else:
        x, y, w, h = base
    giro = (h, w) if a.rotacao in (90, 270) else (w, h)
    if a.tamanho: iw, ih = (int(v) for v in a.tamanho.lower().split('x'))
    else: iw, ih = round(giro[0] * a.escala), round(giro[1] * a.escala)
    iw, ih = max(16, iw & ~1), max(16, ih & ~1)   # H.264 em 4:2:0 quer lados pares
    return Origem(a.modo, x, y, w, h, a.rotacao, iw, ih, nome)


# ---------- captura e codificação ----------
class Video:
    def __init__(self, disp, o, fps):
        self.cap = av.open(f'{disp}+{o.x},{o.y}', format='x11grab',
                           options={'video_size': f'{o.w}x{o.h}', 'framerate': str(fps), 'draw_mouse': '0'})
        s = self.cap.streams.video[0]; g = av.filter.Graph()
        elos = [g.add_buffer(width=s.codec_context.width, height=s.codec_context.height, format=s.codec_context.pix_fmt, time_base=s.time_base)]
        giro = {0: [], 90: [('transpose', 'clock')], 180: [('hflip', None), ('vflip', None)], 270: [('transpose', 'cclock')]}[o.rotacao]
        elos += [g.add(f, arg) for f, arg in giro]   # giro horário
        elos += [g.add('scale', f'{o.img_w}:{o.img_h}:flags=bilinear'), g.add('format', 'yuv420p'), g.add('buffersink')]
        for a, b in zip(elos, elos[1:]): a.link_to(b)
        g.configure(); self.g = g
        e = self.enc = av.CodecContext.create('libx264', 'w')
        e.width, e.height, e.pix_fmt, e.time_base, e.framerate, e.gop_size = o.img_w, o.img_h, 'yuv420p', Fraction(1, fps), fps, 120
        e.options = {'preset': 'ultrafast', 'tune': 'zerolatency', 'crf': '23', 'profile': 'baseline', 'x264-params': 'keyint=120:repeat-headers=1:bframes=0'}
        e.open(); self.pts = 0

    def quadros(self):
        """(instante da captura, unidade de acesso H.264) para cada quadro."""
        for q in self.cap.decode(video=0):
            t = time.monotonic()
            self.g.push(q)
            for f in self._puxar():
                f.pts = self.pts; self.pts += 1
                f.pict_type = PictureType.NONE   # o x11grab marca todo quadro como I, e o x264 obedeceria (só quadros-chave)
                for p in self.enc.encode(f): yield t, bytes(p)

    def _puxar(self):
        while True:
            try: yield self.g.pull()
            except (av.error.BlockingIOError, av.error.EOFError): return

    def fechar(self):
        try: self.cap.close()
        except Exception: pass


# ---------- toque (XTest: um ponteiro) ----------
class Ponteiro:
    def __init__(self, o):
        self.d = display.Display(); self.o = o
        self.dedo = None; self.desceu = 0; self.ignorados = 0; self.eventos = 0
        self.outros = set(); self.esperar = False

    def aplicar(self, pts):
        """pts: {id: (x16, y16)} — estado completo dos dedos, como na mensagem T."""
        self.eventos += 1
        if self.dedo is not None and self.dedo not in pts:
            time.sleep(max(0.0, 0.04 - (time.monotonic() - self.desceu)))   # como servidor.py: toque mínimo de 40 ms
            xtest.fake_input(self.d, X.ButtonRelease, 1); self.dedo = None
            self.esperar = bool(pts)   # um dedo que sobrou não vira clique novo: espera todos subirem
        if not pts: self.esperar = False
        if self.dedo is None and pts and not self.esperar:
            self.dedo = min(pts); self.desceu = time.monotonic()
            x, y = self.o.u16_para_pixel(*pts[self.dedo])
            xtest.fake_input(self.d, X.MotionNotify, x=x, y=y); xtest.fake_input(self.d, X.ButtonPress, 1)
        elif self.dedo is not None:
            x, y = self.o.u16_para_pixel(*pts[self.dedo]); xtest.fake_input(self.d, X.MotionNotify, x=x, y=y)
        outros = {i for i in pts if i != self.dedo}
        self.ignorados += len(outros - self.outros); self.outros = outros
        self.d.sync()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--modo', choices=('saida', 'janela', 'regiao'), default='janela')
    ap.add_argument('--janela', default='', help='expressão regular do título da janela (modos janela e regiao)')
    ap.add_argument('--monitor', default='', help='nome do monitor (RandR) no modo saida; padrão: o primeiro')
    ap.add_argument('--regiao', default='', help='x,y,w,h relativo à janela (com --janela) ou ao monitor')
    ap.add_argument('--rotacao', type=int, choices=(0, 90, 180, 270), default=0, help='giro horário da imagem enviada')
    ap.add_argument('--escala', type=float, default=1.0); ap.add_argument('--tamanho', default='', help='tamanho da imagem enviada, WxH (vence --escala)')
    ap.add_argument('--fps', type=int, default=60); ap.add_argument('--display', default=os.environ.get('DISPLAY', ':0'))
    ap.add_argument('--ouvir', default='127.0.0.1', help='endereço onde escutar (0.0.0.0 para Wi-Fi)'); ap.add_argument('--porta', type=int, default=PORTA)
    ap.add_argument('--segundos', type=float, default=0); ap.add_argument('--saida', default=''); ap.add_argument('--origem-json', default='')
    a = ap.parse_args()
    if a.modo == 'janela' and not a.janela: ap.error('--modo janela precisa de --janela')
    parar = threading.Event()
    for s in (signal.SIGTERM, signal.SIGINT): signal.signal(s, lambda *_: parar.set())
    d = display.Display(a.display)
    jan = lambda: collections.deque(maxlen=3600)
    med = {'total': jan(), 'ida_volta': jan(), 'decod': jan(), 'codif': jan(), 'bytes': 0, 'quadros': 0, 'invalidos': 0, 't0': None}
    o = resolver_origem(d, a)
    srv = socket.socket(); srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    srv.bind((a.ouvir, a.porta)); srv.listen(1); srv.settimeout(0.5)
    print('origem:', o, flush=True); print('aguardando o celular na porta', a.porta, flush=True)
    fim = time.monotonic() + a.segundos if a.segundos else None
    ponteiro = None
    try:
        while not parar.is_set() and not (fim and time.monotonic() > fim):
            try: cli, quem = srv.accept()
            except socket.timeout: continue
            cli.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1); cli.settimeout(None)
            o = resolver_origem(d, a)   # a janela pode ter mudado de lugar desde a última conexão
            if a.origem_json: json.dump(o.para_dict(), open(a.origem_json, 'w'), ensure_ascii=False)
            print('celular conectado de', quem[0], '| origem:', o, flush=True)
            video = Video(a.display, o, a.fps); ponteiro = Ponteiro(o)
            enviados, vivo, trava = {}, threading.Event(), threading.Lock(); vivo.set()
            ultimo_envio = [time.monotonic()]
            def batimento():
                while vivo.is_set() and not parar.is_set():
                    time.sleep(0.5)
                    if time.monotonic() - ultimo_envio[0] >= 2:
                        try:
                            with trava: cli.sendall(struct.pack('>IBI', 5, ord('K'), 0)); ultimo_envio[0] = time.monotonic()
                        except OSError: vivo.clear()
            def leitor():
                try:
                    f = cli.makefile('rb')
                    while True:
                        tipo = f.read(1)
                        if not tipo: break
                        agora = time.monotonic()
                        if tipo == b'A':
                            seq, = struct.unpack('>I', f.read(4)); t = enviados.pop(seq, None)
                            if t: med['ida_volta'].append((agora - t) * 1000)
                        elif tipo == b'E':
                            bits, dec = struct.unpack('>II', f.read(8))
                            ms = (bits >> 5) & 0xFFFF; soma = (bits >> 1) & 0xF
                            ok = (bits >> 21) & 1 == 1 and bits & 1 == 0 and soma == sum((ms >> s) & 0xF for s in (0, 4, 8, 12)) & 0xF
                            atraso = ((int(agora * 1000) & 0xFFFF) - ms) & 0xFFFF
                            if ok and atraso < 3000: med['total'].append(atraso); med['decod'].append(dec / 1000)
                            else: med['invalidos'] += 1
                        elif tipo == b'T':
                            n = f.read(1)[0]; pts = {}
                            for _ in range(n):
                                i, x, y = struct.unpack('>BHH', f.read(5)); pts[i] = (x, y)
                            ponteiro.aplicar(pts)
                        else: break   # tipo desconhecido: o fluxo se perdeu
                except (OSError, struct.error, IndexError): pass
                vivo.clear()
                try: ponteiro.aplicar({})   # nenhum botão fica preso
                except Exception: pass
            threading.Thread(target=leitor, daemon=True).start()
            threading.Thread(target=batimento, daemon=True).start()
            seq = 0; med['t0'] = med['t0'] or time.monotonic(); ultimo = time.monotonic()
            try:
                cli.sendall(struct.pack('>IBI', 5, ord('H'), (o.img_w << 16) | o.img_h))
                for t_cap, au in video.quadros():
                    if not vivo.is_set() or parar.is_set() or (fim and time.monotonic() > fim): break
                    seq += 1; agora = time.monotonic(); enviados[seq] = agora
                    med['codif'].append((agora - t_cap) * 1000)
                    with trava: cli.sendall(struct.pack('>IBI', len(au) + 5, ord('V'), seq) + au); ultimo_envio[0] = agora
                    med['bytes'] += len(au); med['quadros'] += 1
                    if len(enviados) > 600: enviados.clear()
                    if agora - ultimo > 2:
                        ultimo = agora; dt = agora - med['t0']
                        print(f"{dt:5.0f}s quadros={med['quadros']} ({med['quadros']/dt:.0f}/s) {med['bytes']*8/dt/1e6:.2f} Mbit/s  total med={pct(med['total'],50)} p99={pct(med['total'],99)} ms  codif={pct(med['codif'],50)} ida_volta={pct(med['ida_volta'],50)}  toques={ponteiro.eventos} ignorados={ponteiro.ignorados}", flush=True)
            except OSError as e: print('conexão caiu:', e, flush=True)
            vivo.clear(); video.fechar()
            try: cli.shutdown(socket.SHUT_RDWR)
            except OSError: pass
            cli.close(); print('celular desconectado; aguardando de novo', flush=True)
    finally:
        dt = (time.monotonic() - med['t0']) if med['t0'] else 0
        r = {'origem': o.para_dict(), 'fps_pedido': a.fps, 'segundos': round(dt, 1), 'quadros': med['quadros'],
             'quadros_por_s': round(med['quadros'] / dt, 1) if dt else 0, 'mbit_s': round(med['bytes'] * 8 / dt / 1e6, 2) if dt else 0,
             'total_ms': resumo(med['total']), 'capturado_ate_codificado_ms': resumo(med['codif']), 'ida_volta_ms': resumo(med['ida_volta']),
             'decodificacao_ms': resumo(med['decod']), 'leituras_invalidas': med['invalidos'],
             'eventos_de_toque': ponteiro.eventos if ponteiro else 0, 'dedos_ignorados': ponteiro.ignorados if ponteiro else 0}
        print(json.dumps(r, ensure_ascii=False), flush=True)
        if a.saida: json.dump(r, open(a.saida, 'w'), ensure_ascii=False, indent=1)
    return 0


if __name__ == '__main__': sys.exit(main())
