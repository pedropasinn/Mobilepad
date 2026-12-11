#!/usr/bin/env python3
"""Janela de teste para X11: alvos numerados em posições fixas, código de barras com o relógio do PC
(mesmo formato de padrao.py, para a medição `E`) e registro de cada clique em JSONL.

Uso: alvos.py [--pos 100,60] [--tamanho 1280x720] [--json alvos.json] [--log toques.jsonl]
Grava em --json a geometria da janela, do código de barras e dos alvos (coordenadas da janela e globais).
Precisa de python-xlib (pip install python-xlib) e de um servidor X (DISPLAY).
"""
import argparse, json, math, os, select, sys, time
from Xlib import X, display, Xatom

TITULO = 'mobilepad-alvos'
BX, BY, CW, CH, NBITS = 160, 48, 40, 32, 16   # código de barras: 22 células de CW × CH a partir de (BX, BY)
FUNDO = 0x12141c


def bits_de(ms):   # igual a padrao.py
    data = [(ms >> (NBITS - 1 - i)) & 1 for i in range(NBITS)]
    soma = sum((ms >> s) & 0xF for s in (0, 4, 8, 12)) & 0xF
    return [1] + data + [(soma >> (3 - i)) & 1 for i in range(4)] + [0]


def alvos_de(w, h):
    """Grade 5 × 3 (raio 36) e quatro alvos pequenos nos cantos (raio 14). Cinza próprio de cada um."""
    lista = []
    for j, y in enumerate((200, 400, 600)):
        for i, x in enumerate((100, 370, 640, 910, 1180)):
            lista.append((round(x * w / 1280), round(y * h / 720), 36))
    lista += [(16, 16, 14), (w - 17, 16, 14), (16, h - 17, 14), (w - 17, h - 17, 14)]
    return [{'id': k, 'x': x, 'y': y, 'r': r, 'cinza': 60 + 10 * k} for k, (x, y, r) in enumerate(lista)]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--pos', default='100,60'); ap.add_argument('--tamanho', default='1280x720')
    ap.add_argument('--json', default='alvos.json'); ap.add_argument('--log', default='toques.jsonl')
    ap.add_argument('--hz', type=float, default=60)
    a = ap.parse_args()
    px, py = (int(v) for v in a.pos.split(',')); w, h = (int(v) for v in a.tamanho.lower().split('x'))
    d = display.Display(); tela = d.screen(); raiz = tela.root
    jan = raiz.create_window(px, py, w, h, 0, tela.root_depth, X.InputOutput, X.CopyFromParent,
                             background_pixel=FUNDO, event_mask=X.ExposureMask | X.ButtonPressMask | X.ButtonReleaseMask)
    jan.set_wm_name(TITULO); jan.change_property(d.intern_atom('_NET_WM_NAME'), d.intern_atom('UTF8_STRING'), 8, TITULO.encode())
    jan.map(); d.sync()
    gc = lambda cor, **k: jan.create_gc(foreground=cor, background=FUNDO, **k)
    fonte = d.open_font('-*-fixed-medium-r-normal--13-*-*-*-*-*-iso8859-1') or d.open_font('fixed')   # o Xvfb sempre tem 'fixed'
    texto, branco, preto, marca = gc(0xffffff, font=fonte), gc(0xffffff), gc(0x000000), gc(0xff3030, line_width=2)
    alvos = alvos_de(w, h)
    cinzas = {al['id']: gc(al['cinza'] * 0x010101) for al in alvos}
    pix = jan.create_pixmap(22 * CW + 220, CH, tela.root_depth)
    fundo_pix = pix.create_gc(foreground=FUNDO); txt_pix = pix.create_gc(foreground=0xffffff, background=FUNDO, font=fonte)
    branco_pix, preto_pix = pix.create_gc(foreground=0xffffff), pix.create_gc(foreground=0)
    marcas = []

    g = jan.translate_coords(raiz, 0, 0)   # posição da janela na tela (sem gerenciador, é a pedida)
    gx0, gy0 = -g.x, -g.y
    info = {'titulo': TITULO, 'janela': {'x': gx0, 'y': gy0, 'w': w, 'h': h}, 'tela': {'w': tela.width_in_pixels, 'h': tela.height_in_pixels},
            'codigo_barras': {'x': BX, 'y': BY, 'celula_w': CW, 'celula_h': CH, 'bits': 22},
            'alvos': [dict(al, gx=al['x'] + gx0, gy=al['y'] + gy0) for al in alvos]}
    json.dump(info, open(a.json, 'w'), ensure_ascii=False, indent=1)
    log = open(a.log, 'a', buffering=1)
    print('alvos.py: janela em', gx0, gy0, w, h, '→', a.json, flush=True)

    def estatico():
        jan.clear_area(0, 0, w, h)
        jan.image_text(texto, BX, BY - 10, f'{TITULO}  janela {w}x{h} em ({gx0},{gy0})  codigo de barras em ({BX},{BY}), celulas {CW}x{CH}'.encode())
        for al in alvos:
            r = al['r']
            jan.fill_arc(cinzas[al['id']], al['x'] - r, al['y'] - r, 2 * r, 2 * r, 0, 360 * 64)
            rot = f"{al['id']} ({al['x']},{al['y']})".encode()
            tx = min(max(2, al['x'] - 3 * len(rot)), w - 6 * len(rot) - 2)
            ty = al['y'] + r + 14 if al['y'] + r + 16 < h else al['y'] - r - 4
            jan.image_text(texto, tx, ty, rot)
        for (mx, my) in marcas:
            jan.line(marca, mx - 8, my, mx + 8, my); jan.line(marca, mx, my - 8, mx, my + 8)

    def codigo():
        agora = time.monotonic(); ms = int(agora * 1000) & 0xFFFF
        pix.fill_rectangle(fundo_pix, 0, 0, 22 * CW + 220, CH)
        for i, b in enumerate(bits_de(ms)): pix.fill_rectangle(branco_pix if b else preto_pix, i * CW, 0, CW, CH)
        pix.image_text(txt_pix, 22 * CW + 12, CH // 2 + 5, f't = {agora % 1000:07.3f} s'.encode())
        jan.copy_area(branco, pix, 0, 0, 22 * CW + 220, CH, BX, BY)   # uma requisição só: o quadro nunca pega meio código
        d.flush()

    def acertado(x, y):
        melhor = min(alvos, key=lambda al: math.hypot(x - al['x'], y - al['y']))
        dist = math.hypot(x - melhor['x'], y - melhor['y'])
        return (melhor['id'] if dist <= melhor['r'] else None), dist

    proximo = time.monotonic()
    while True:
        while d.pending_events():
            e = d.next_event()
            if e.type == X.Expose and e.count == 0: estatico()
            elif e.type in (X.ButtonPress, X.ButtonRelease):
                t = time.monotonic(); alvo, dist = acertado(e.event_x, e.event_y)
                log.write(json.dumps({'t': t, 'ev': 'press' if e.type == X.ButtonPress else 'release', 'botao': e.detail,
                                      'x': e.event_x, 'y': e.event_y, 'gx': e.root_x, 'gy': e.root_y, 'alvo': alvo, 'dist': round(dist, 2)}) + '\n')
                if e.type == X.ButtonPress:
                    marcas.append((e.event_x, e.event_y)); del marcas[:-40]
                    jan.line(marca, e.event_x - 8, e.event_y, e.event_x + 8, e.event_y); jan.line(marca, e.event_x, e.event_y - 8, e.event_x, e.event_y + 8)
        agora = time.monotonic()
        if agora >= proximo:
            codigo(); proximo = max(proximo + 1 / a.hz, agora)
        select.select([d.fileno()], [], [], max(0.0, proximo - time.monotonic()))


if __name__ == '__main__':
    sys.exit(main())
