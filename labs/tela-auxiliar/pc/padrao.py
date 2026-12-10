#!/usr/bin/env python3
"""Janela de teste em tela cheia no monitor virtual: código de barras com o relógio
do PC (para medir o atraso), uma barra em movimento e os toques recebidos."""
import sys, time, math, gi
gi.require_version('Gtk', '4.0'); gi.require_version('Gdk', '4.0')
from gi.repository import Gtk, Gdk, GLib

MONITOR = sys.argv[1] if len(sys.argv) > 1 else 'mp-aux'
CELL_W, CELL_H, NBITS = 58, 48, 16
toques = []      # (x, y, instante)
ativos = {}      # sequência -> (x, y)
estado = {'quadros': 0, 't0': time.monotonic(), 'fps': 0.0, 'n': 0}

def bits_de(ms):
    data = [(ms >> (NBITS - 1 - i)) & 1 for i in range(NBITS)]
    soma = sum((ms >> s) & 0xF for s in (0, 4, 8, 12)) & 0xF
    return [1] + data + [(soma >> (3 - i)) & 1 for i in range(4)] + [0]

def desenhar(area, cr, w, h):
    agora = time.monotonic()
    ms = int(agora * 1000) & 0xFFFF
    cr.set_source_rgb(0.07, 0.08, 0.11); cr.paint()
    for i, b in enumerate(bits_de(ms)):
        cr.set_source_rgb(b, b, b); cr.rectangle(i * CELL_W, 0, CELL_W, CELL_H); cr.fill()
    # barra em movimento (2 s por volta) e relógio
    x = (agora % 2.0) / 2.0 * w
    cr.set_source_rgb(0.25, 0.55, 1.0); cr.rectangle(x - 6, 70, 12, h - 70); cr.fill()
    cr.set_source_rgb(1, 1, 1); cr.select_font_face('Figtree'); cr.set_font_size(64)
    cr.move_to(40, 170); cr.show_text(f'{agora % 100:06.3f} s')
    cr.set_font_size(28); cr.move_to(40, 220)
    cr.show_text(f'Mobilepad · tela auxiliar · {w}x{h} · {estado["fps"]:.0f} qps · toque na tela')
    # grade de alvos para conferir a posição do toque
    cr.set_source_rgba(1, 1, 1, 0.25); cr.set_line_width(2)
    for fx in (0.25, 0.5, 0.75):
        for fy in (0.5, 0.75):
            cr.arc(fx * w, fy * h, 30, 0, 2 * math.pi); cr.stroke()
    for (tx, ty, tt) in toques:
        idade = agora - tt
        if idade < 0.6:
            cr.set_source_rgba(1.0, 0.75, 0.2, 1 - idade / 0.6); cr.arc(tx, ty, 26, 0, 2 * math.pi); cr.fill()
    for (tx, ty) in ativos.values():
        cr.set_source_rgb(1.0, 0.3, 0.3); cr.arc(tx, ty, 38, 0, 2 * math.pi); cr.fill()
    estado['n'] += 1
    if agora - estado['t0'] >= 1:
        estado['fps'] = estado['n'] / (agora - estado['t0']); estado['n'] = 0; estado['t0'] = agora
    del toques[:max(0, len(toques) - 200)]

def on_event(ctl, event):
    try:
        event = event or ctl.get_current_event()
        if event is None: return False
        t = event.get_event_type()
        if t in (Gdk.EventType.TOUCH_BEGIN, Gdk.EventType.TOUCH_UPDATE, Gdk.EventType.TOUCH_END, Gdk.EventType.TOUCH_CANCEL):
            _, x, y = event.get_position()
            chave = str(event.get_event_sequence())
            if t in (Gdk.EventType.TOUCH_END, Gdk.EventType.TOUCH_CANCEL):
                ativos.pop(chave, None)
            else:
                ativos[chave] = (x, y)
            toques.append((x, y, time.monotonic()))
    except Exception as e:
        print('erro no toque:', e, file=sys.stderr, flush=True)
    return False

def activate(app):
    win = Gtk.ApplicationWindow(application=app, title='mobilepad-tela-auxiliar-teste')
    area = Gtk.DrawingArea(); area.set_draw_func(desenhar)
    area.add_tick_callback(lambda w, c: (w.queue_draw(), True)[1])
    win.set_child(area)
    c = Gtk.EventControllerLegacy(); c.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
    c.connect('event', on_event); win.add_controller(c)
    alvo = None
    mons = Gdk.Display.get_default().get_monitors()
    for i in range(mons.get_n_items()):
        if mons.get_item(i).get_connector() == MONITOR: alvo = mons.get_item(i)
    if alvo is None:   # em X11 (XWayland) o nome do monitor pode ser outro: quem chamou move a janela
        print('monitor', MONITOR, 'não encontrado; abrindo janela comum', file=sys.stderr); win.set_default_size(800, 500); win.present()
    else:
        win.fullscreen_on_monitor(alvo); win.present()

app = Gtk.Application(application_id='io.github.pedropasinn.mobilepad.telaauxteste')
app.connect('activate', activate); app.run([])
