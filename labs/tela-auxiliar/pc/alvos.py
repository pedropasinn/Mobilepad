#!/usr/bin/env python3
"""Janela de teste com alvos em coordenadas conhecidas, para conferir o toque da tela auxiliar.

Cada alvo tem um nome e a sua posição em pixels do monitor ("B3 640,270"), com o rótulo
centrado no ponto exato. Os cantos têm marcas diferentes entre si (quadrado, círculo,
triângulo, nada) e um "F" perto do canto de cima à esquerda: uma imagem girada ou espelhada
no celular aparece logo.

  python3 alvos.py [monitor]                janela GTK4 em tela cheia no monitor (padrão mp-aux);
                                            cada toque mostra o erro até o alvo mais próximo e
                                            vai para alvos.log (uma linha JSON por toque)
  python3 alvos.py --png saida.png 1280x720 só desenha (cairo), sem GTK: a bancada usa isto

O desenho (desenhar) não depende de GTK: serve à janela e a um cairo.ImageSurface.
"""
import json, math, os, sys, time

AQUI = os.path.dirname(os.path.abspath(__file__))
FONTE = 'DejaVu Sans'


def alvos(w, h):
    """[(nome, x, y)] em pixels inteiros: grade de colunas 1.. e linhas A.., ~256×180 px por célula."""
    cols = max(2, round(w / 256)); lins = max(2, round(h / 180))
    return [(f'{chr(65 + j)}{i + 1}', round((i + 0.5) * w / cols), round((j + 0.5) * h / lins))
            for j in range(lins) for i in range(cols)]


def mais_proximo(w, h, x, y):
    """(nome, ax, ay, dx, dy, distância) do alvo mais próximo de (x, y)."""
    nome, ax, ay = min(alvos(w, h), key=lambda a: (a[1] - x) ** 2 + (a[2] - y) ** 2)
    return nome, ax, ay, x - ax, y - ay, math.hypot(x - ax, y - ay)


def _texto_centrado(cr, texto, x, y):
    """Centro da tinta do texto exatamente em (x, y): é o que a bancada acha pelo OCR."""
    xb, yb, lt, at, _, _ = cr.text_extents(texto)
    cr.move_to(x - xb - lt / 2, y - yb - at / 2); cr.show_text(texto)


def desenhar(cr, w, h, toques=(), ativos=(), quadro=0, resumo=''):
    """Desenha o quadro inteiro w×h em cr. toques: [(x, y, idade_s, texto)]; ativos: [(x, y)]."""
    import cairo
    cr.set_source_rgb(0.07, 0.08, 0.11); cr.paint()
    cols = max(2, round(w / 256)); lins = max(2, round(h / 180))
    raio = 0.42 * min(w / cols, h / lins)
    tam = max(11, min(20, raio / 3.8))
    cr.select_font_face(FONTE, cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_BOLD); cr.set_font_size(tam)
    for nome, x, y in alvos(w, h):
        cr.set_source_rgb(0.32, 0.36, 0.45); cr.set_line_width(2)
        cr.new_path(); cr.arc(x, y, raio, 0, 2 * math.pi); cr.stroke()
        for dy in (-1, 1):     # traços em cima e embaixo apontando o centro (dos lados ficariam colados ao rótulo)
            cr.move_to(x, y + dy * raio); cr.line_to(x, y + dy * raio * 0.72); cr.stroke()
        cr.set_source_rgb(1, 1, 1); _texto_centrado(cr, f'{nome} {x},{y}', x, y)
    # cantos assimétricos: quadrado, círculo, triângulo e nada; "F" denuncia espelhamento
    m = 30
    cr.set_source_rgb(0.95, 0.75, 0.25)
    cr.rectangle(4, 4, m, m); cr.fill()
    cr.new_path(); cr.arc(w - 4 - m / 2, 4 + m / 2, m / 2, 0, 2 * math.pi); cr.fill()
    cr.move_to(4, h - 14); cr.line_to(4 + m, h - 14); cr.line_to(4, h - 14 - m); cr.close_path(); cr.fill()
    cr.select_font_face(FONTE, cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_BOLD); cr.set_font_size(m * 1.4)
    cr.move_to(4 + m + 8, 4 + m); cr.show_text('F')
    # barra em movimento no rodapé (faz cada quadro diferente do anterior, como num jogo)
    cr.set_source_rgb(0.25, 0.55, 1.0); cr.rectangle((quadro * 7) % max(1, w - 40), h - 6, 40, 6); cr.fill()
    for (x, y, idade, texto) in toques:
        if idade > 3: continue
        alfa = 1 - idade / 3
        cr.set_source_rgba(1.0, 0.75, 0.2, alfa); cr.new_path(); cr.arc(x, y, 8, 0, 2 * math.pi); cr.fill()
        cr.set_font_size(16); cr.move_to(x + 12, y - 12); cr.show_text(texto)
    for (x, y) in ativos:
        cr.set_source_rgb(1.0, 0.3, 0.3); cr.set_line_width(3); cr.new_path(); cr.arc(x, y, 22, 0, 2 * math.pi); cr.stroke()
    if resumo:
        cr.set_source_rgb(0.8, 0.82, 0.88); cr.set_font_size(15)
        xb, _, lt, _, _, _ = cr.text_extents(resumo); cr.move_to(w / 2 - lt / 2 - xb, h - 14); cr.show_text(resumo)


def png(caminho, w, h, quadro=0):
    import cairo
    s = cairo.ImageSurface(cairo.FORMAT_RGB24, w, h)
    desenhar(cairo.Context(s), w, h, quadro=quadro); s.write_to_png(caminho)


def janela(monitor):
    import gi
    gi.require_version('Gtk', '4.0'); gi.require_version('Gdk', '4.0')
    from gi.repository import Gtk, Gdk
    toques, ativos, erros = [], {}, []
    log = open(os.path.join(AQUI, 'alvos.log'), 'a')
    tam = {'w': 1, 'h': 1}

    def registrar(x, y, origem):
        w, h = tam['w'], tam['h']
        nome, ax, ay, dx, dy, d = mais_proximo(w, h, x, y)
        erros.append(d)
        toques.append((x, y, time.monotonic(), f'{nome} {dx:+.0f},{dy:+.0f} px'))
        log.write(json.dumps({'t': round(time.time(), 3), 'origem': origem, 'janela': [w, h], 'x': round(x, 2), 'y': round(y, 2),
                              'alvo': nome, 'alvo_xy': [ax, ay], 'erro_px': [round(dx, 2), round(dy, 2)], 'dist_px': round(d, 2)}) + '\n')
        log.flush()
        del toques[:max(0, len(toques) - 50)]

    def desenho(area, cr, w, h):
        tam['w'], tam['h'] = w, h
        agora = time.monotonic()
        s = sorted(erros)
        resumo = f'{w}x{h} · {len(s)} toques · erro mediano {s[len(s) // 2]:.1f} px · pior {s[-1]:.1f} px' if s else f'{w}x{h} · toque nos alvos'
        desenho.n = getattr(desenho, 'n', 0) + 1
        desenhar(cr, w, h, [(x, y, agora - t, txt) for x, y, t, txt in toques], list(ativos.values()), desenho.n, resumo)

    def on_event(ctl, event):
        try:
            event = event or ctl.get_current_event()
            if event is None: return False
            t = event.get_event_type()
            if t in (Gdk.EventType.TOUCH_BEGIN, Gdk.EventType.TOUCH_UPDATE, Gdk.EventType.TOUCH_END, Gdk.EventType.TOUCH_CANCEL):
                _, x, y = event.get_position(); chave = str(event.get_event_sequence())
                if t == Gdk.EventType.TOUCH_BEGIN: registrar(x, y, 'toque')
                if t in (Gdk.EventType.TOUCH_END, Gdk.EventType.TOUCH_CANCEL): ativos.pop(chave, None)
                else: ativos[chave] = (x, y)
            elif t == Gdk.EventType.BUTTON_PRESS:
                _, x, y = event.get_position(); registrar(x, y, 'mouse')
        except Exception as e:
            print('erro no toque:', e, file=sys.stderr, flush=True)
        return False

    def activate(app):
        win = Gtk.ApplicationWindow(application=app, title='mobilepad-tela-auxiliar-alvos')
        area = Gtk.DrawingArea(); area.set_draw_func(desenho)
        area.add_tick_callback(lambda w, c: (w.queue_draw(), True)[1])
        win.set_child(area)
        c = Gtk.EventControllerLegacy(); c.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
        c.connect('event', on_event); win.add_controller(c)
        mons = Gdk.Display.get_default().get_monitors(); alvo = None
        for i in range(mons.get_n_items()):
            if mons.get_item(i).get_connector() == monitor: alvo = mons.get_item(i)
        if alvo is None:
            print('monitor', monitor, 'não encontrado; abrindo janela comum', file=sys.stderr); win.set_default_size(1280, 720); win.present()
        else:
            win.fullscreen_on_monitor(alvo); win.present()

    app = Gtk.Application(application_id='io.github.pedropasinn.mobilepad.telaauxalvos')
    app.connect('activate', activate); app.run([])


if __name__ == '__main__':
    if len(sys.argv) >= 4 and sys.argv[1] == '--png':
        w, h = (int(v) for v in sys.argv[3].lower().split('x'))
        png(sys.argv[2], w, h)
    else:
        janela(sys.argv[1] if len(sys.argv) > 1 else 'mp-aux')
