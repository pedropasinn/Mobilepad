#!/usr/bin/env python3
"""Painel de segunda tela do Mario Kart Wii: mapa da pista com os karts, classificação,
volta e item, lidos ao vivo da memória do Dolphin (ver leitor.py).

É uma janela comum (GTK 4 + cairo) com o título "Mobilepad MKW Painel": o servidor da tela
auxiliar a leva para o monitor virtual e a manda ao celular.

    python3 painel.py                      abre a janela
    python3 painel.py --png saida.png      desenha um quadro (estado atual do jogo) num arquivo
    python3 painel.py --png s.png --estado estado.json   idem, a partir de um estado gravado
"""
import argparse
import json
import math
import struct
import sys

import cairo

import leitor

TITULO = "Mobilepad MKW Painel"
FONTE = "Figtree"   # se não estiver instalada, o fontconfig escolhe a sans padrão

FUNDO = (1, 1, 1)
TINTA = (0.07, 0.07, 0.08)
APAGADO = (0.42, 0.45, 0.50)
PISTA = (0.93, 0.94, 0.95)         # área dos pontos de controle (pista mais entorno)
PISTA_BORDA = (0.80, 0.82, 0.85)
ROTA = (0.74, 0.76, 0.80)          # traçado
AZUL = (0.145, 0.388, 0.922)
LINHA = (0.90, 0.91, 0.93)

CORES = {   # por personagem
    0x00: (0.86, 0.15, 0.15), 0x01: (0.96, 0.62, 0.76), 0x02: (0.42, 0.25, 0.63), 0x03: (0.85, 0.47, 0.02),
    0x04: (0.98, 0.75, 0.14), 0x05: (0.55, 0.57, 0.62), 0x06: (0.94, 0.27, 0.27), 0x07: (0.09, 0.64, 0.29),
    0x08: (0.23, 0.51, 0.96), 0x09: (0.47, 0.21, 0.06), 0x0A: (0.52, 0.80, 0.09), 0x0B: (0.92, 0.70, 0.03),
    0x0C: (0.29, 0.87, 0.50), 0x0D: (0.93, 0.28, 0.60), 0x0E: (0.08, 0.72, 0.65), 0x0F: (0.98, 0.45, 0.09),
    0x10: (0.96, 0.45, 0.71), 0x11: (0.75, 0.15, 0.83), 0x12: (0.57, 0.25, 0.05), 0x13: (0.58, 0.64, 0.72),
    0x14: (0.40, 0.64, 0.05), 0x15: (0.27, 0.25, 0.23), 0x16: (0.71, 0.33, 0.04), 0x17: (0.02, 0.71, 0.83),
}
COR_PADRAO = (0.4, 0.4, 0.45)

ROTULO_ESTADO = {
    "sem_jogo": "Aguardando o Dolphin",
    "fora": "Fora de corrida",
    "apresentacao": "Apresentação da pista",
    "contagem": "Largada",
    "correndo": "",
    "terminou": "Corrida terminada",
}


class Painel:
    """Guarda o que dura mais que um quadro (pista carregada, rastro) e desenha."""

    def __init__(self):
        self.mem = None
        self.kmp = None
        self.chave_kmp = None
        self.rastro = set()      # células por onde algum kart passou (reserva, se faltar o KMP)
        self.estado = {"estado": "sem_jogo"}

    # ------------------------------------------------------------ leitura
    def atualizar(self):
        try:
            if self.mem is None or not self.mem.viva():
                if self.mem:
                    self.mem.fechar()
                self.mem = None
                self.mem = leitor.Memoria()
            e = leitor.ler_estado(self.mem)
            if e["estado"] == "fora":
                self.kmp, self.chave_kmp = None, None
                self.rastro.clear()
            else:
                chave = (e["pista"], self.mem.ptr(leitor.P_KMP))
                if chave != self.chave_kmp or self.kmp is None:
                    self.kmp = leitor.ler_kmp(self.mem)
                    self.chave_kmp = chave
                    self.rastro.clear()
                if e["estado"] == "correndo":
                    for j in e["jogadores"]:
                        if "pos" in j:
                            self.rastro.add((round(j["pos"][0] / 400), round(j["pos"][2] / 400)))
        except leitor.SemJogo:
            self.mem = None
            e = {"estado": "sem_jogo"}
            self.kmp, self.chave_kmp = None, None
        except (OSError, ValueError, struct.error, IndexError):
            e = {"estado": "fora"}
        self.estado = e
        return e

    # ------------------------------------------------------------ desenho
    @staticmethod
    def _texto(cr, s, x, y, tam, cor=TINTA, negrito=False, alinhar="e"):
        """Escreve com (x, y) na linha de base; alinhar: e(squerda), c(entro), d(ireita)."""
        cr.select_font_face(FONTE, cairo.FONT_SLANT_NORMAL,
                            cairo.FONT_WEIGHT_BOLD if negrito else cairo.FONT_WEIGHT_NORMAL)
        cr.set_font_size(tam)
        ext = cr.text_extents(s)
        if alinhar == "c":
            x -= ext.x_advance / 2
        elif alinhar == "d":
            x -= ext.x_advance
        cr.set_source_rgb(*cor)
        cr.move_to(x, y)
        cr.show_text(s)
        return ext.x_advance

    def _caixa(self):
        """Retângulo do mundo (x0, z0, x1, z1) a mostrar no mapa."""
        xs, zs = [], []
        if self.kmp:
            for g in self.kmp["checkpoints"]:
                for x1, z1, x2, z2, _ in g["pontos"]:
                    xs += [x1, x2]
                    zs += [z1, z2]
        if not xs:
            for cx, cz in self.rastro:
                xs.append(cx * 400)
                zs.append(cz * 400)
            for j in self.estado.get("jogadores", []):
                if "pos" in j:
                    xs.append(j["pos"][0])
                    zs.append(j["pos"][2])
        if not xs:
            return None
        return min(xs), min(zs), max(xs), max(zs)

    def _mapa(self, cr, x, y, w, h, u):
        e = self.estado
        caixa = self._caixa()
        if not caixa:
            return
        x0, z0, x1, z1 = caixa
        folga = 26 * u
        esc = min((w - 2 * folga) / max(x1 - x0, 1), (h - 2 * folga) / max(z1 - z0, 1))
        ox = x + w / 2 - (x0 + x1) / 2 * esc
        oy = y + h / 2 - (z0 + z1) / 2 * esc

        def tela(px, pz):
            return ox + px * esc, oy + pz * esc

        if self.kmp and self.kmp["checkpoints"]:
            grupos = self.kmp["checkpoints"]
            faixas = []
            for g in grupos:
                pts = g["pontos"]
                faixas += list(zip(pts, pts[1:]))
                for n in g["prox"]:
                    if pts and grupos[n]["pontos"]:
                        faixas.append((pts[-1], grupos[n]["pontos"][0]))
            # borda (traço mais largo por baixo) e depois o asfalto
            # (o asfalto também leva um traço fino da própria cor, para não aparecer emenda entre os trechos)
            for cor, extra in ((PISTA_BORDA, 2.5 * u), (PISTA, 0.5)):
                cr.set_source_rgb(*cor)
                cr.set_line_width(2 * extra)
                cr.set_line_join(cairo.LINE_JOIN_ROUND)
                for a, b in faixas:
                    cr.move_to(*tela(a[0], a[1]))
                    cr.line_to(*tela(a[2], a[3]))
                    cr.line_to(*tela(b[2], b[3]))
                    cr.line_to(*tela(b[0], b[1]))
                    cr.close_path()
                    if extra:
                        cr.stroke_preserve()
                    cr.fill()
            # por cima, a rota dos CPUs (ENPT): o traçado da pista em si, com as bifurcações
            cr.set_source_rgb(*ROTA)
            cr.set_line_width(13 * u)
            cr.set_line_join(cairo.LINE_JOIN_ROUND)
            cr.set_line_cap(cairo.LINE_CAP_ROUND)
            rotas = self.kmp.get("rota") or []
            for g in rotas:
                pts = g["pontos"]
                if not pts:
                    continue
                cr.move_to(*tela(pts[0][0], pts[0][1]))
                for p in pts[1:]:
                    cr.line_to(*tela(p[0], p[1]))
                cr.stroke()
                for n in g["prox"]:
                    if rotas[n]["pontos"]:
                        cr.move_to(*tela(pts[-1][0], pts[-1][1]))
                        cr.line_to(*tela(rotas[n]["pontos"][0][0], rotas[n]["pontos"][0][1]))
                        cr.stroke()
            cr.set_line_cap(cairo.LINE_CAP_BUTT)
            # linha de chegada: o ponto de controle de tipo 0
            for g in grupos:
                for p in g["pontos"]:
                    if p[4] == 0:
                        cr.set_source_rgb(*TINTA)
                        cr.set_line_width(4 * u)
                        cr.move_to(*tela(p[0], p[1]))
                        cr.line_to(*tela(p[2], p[3]))
                        cr.stroke()
        else:
            cr.set_source_rgb(*PISTA_BORDA)
            for cx, cz in self.rastro:
                px, py = tela(cx * 400, cz * 400)
                cr.arc(px, py, max(3 * u, 500 * esc), 0, 2 * math.pi)
                cr.fill()

        eu = e.get("eu", 0)
        jogs = [j for j in e.get("jogadores", []) if "pos" in j]
        jogs.sort(key=lambda j: (j["id"] == eu, -j.get("colocacao", 0)))   # líderes por cima; eu por último
        for j in jogs:
            px, py = tela(j["pos"][0], j["pos"][2])
            meu = j["id"] == eu
            r = (20 if meu else 15) * u
            fx, fz = j.get("frente", (0, 0))
            n = math.hypot(fx, fz)
            cor = AZUL if meu else CORES.get(j["personagem"], COR_PADRAO)
            if n > 0.2:   # seta de direção
                fx, fz = fx / n, fz / n
                cr.move_to(px + fx * r * 1.75, py + fz * r * 1.75)
                cr.line_to(px - fz * r * 0.8, py + fx * r * 0.8)
                cr.line_to(px + fz * r * 0.8, py - fx * r * 0.8)
                cr.close_path()
                cr.set_source_rgb(*FUNDO)
                cr.set_line_width(4 * u)
                cr.set_line_join(cairo.LINE_JOIN_ROUND)
                cr.stroke_preserve()
                cr.set_source_rgb(*cor)
                cr.fill()
            cr.arc(px, py, r, 0, 2 * math.pi)
            cr.set_source_rgb(*cor)
            cr.fill_preserve()
            cr.set_source_rgb(*FUNDO)
            cr.set_line_width(2.5 * u)
            cr.stroke()
            if meu:
                cr.arc(px, py, r + 4 * u, 0, 2 * math.pi)
                cr.set_source_rgb(*AZUL)
                cr.set_line_width(2.5 * u)
                cr.stroke()
            if "colocacao" in j:
                t = (22 if meu else 18) * u
                self._texto(cr, str(j["colocacao"]), px, py + t * 0.35, t, FUNDO, True, "c")

    def desenhar(self, cr, W, H):
        e = self.estado
        u = min(W / 1152, H / 864)            # unidade: o desenho foi pensado para 1152x864
        P, M, G = 33 * u, 40 * u, 104 * u     # os três tamanhos de letra
        cr.set_source_rgb(*FUNDO)
        cr.paint()
        est = e["estado"]
        if est in ("sem_jogo", "fora"):
            self._texto(cr, "Mario Kart Wii", W / 2, H / 2 - 10 * u, M, TINTA, True, "c")
            self._texto(cr, ROTULO_ESTADO[est], W / 2, H / 2 + 36 * u, P, APAGADO, False, "c")
            return

        lado = 404 * u                         # coluna da direita
        mx, mw = 0, W - lado
        m = 24 * u
        # cabeçalho do mapa
        self._texto(cr, e["pista_nome"], m, m + M * 0.8, M, TINTA, True)
        rot = ROTULO_ESTADO.get(est, "")
        if est == "correndo":
            t = max(0, e["quadro"] - 240) / 59.94
            rot = f"{int(t // 60)}:{t % 60:06.3f}"
        self._texto(cr, rot, mw - m, m + M * 0.8, P, APAGADO, False, "d")
        topo = m + M + 14 * u
        self._mapa(cr, mx, topo, mw, H - topo, u)

        # coluna da direita
        cr.set_source_rgb(*LINHA)
        cr.set_line_width(max(1, 1.5 * u))
        cr.move_to(mw, m)
        cr.line_to(mw, H - m)
        cr.stroke()
        x0, x1 = mw + m, W - m
        jogs = e["jogadores"]
        eu = next((j for j in jogs if j["id"] == e["eu"]), jogs[0])
        y = m + G * 0.76
        larg = self._texto(cr, str(eu.get("colocacao", "-")), x0, y, G, AZUL, True)
        self._texto(cr, "º", x0 + larg + 2 * u, y - G * 0.36, M, AZUL, True)
        volta = min(max(eu.get("volta", 1), 1), max(e["voltas"], 1))
        self._texto(cr, "Volta", x1, y - G * 0.46, P, APAGADO, False, "d")
        self._texto(cr, f"{volta}/{e['voltas']}", x1, y, M * 1.3, TINTA, True, "d")
        y += 30 * u
        self._texto(cr, "Item", x0, y + P, P, APAGADO)
        item = eu.get("item_nome")
        if item and eu.get("item_qtd", 0) > 1:
            item = f"{item} ×{eu['item_qtd']}"
        self._texto(cr, item or "—", x1, y + P, P, TINTA if item else APAGADO, bool(item), "d")
        y += P + 22 * u

        # classificação
        ordem = sorted(jogs, key=lambda j: j.get("colocacao", 99))
        linha = min((H - m - y) / max(len(ordem), 1), 54 * u)
        for j in ordem:
            meu = j["id"] == eu["id"]
            base = y + linha * 0.5 + P * 0.35
            if meu:   # destaque do jogador: a linha inteira em azul
                r = 9 * u
                ax, ay, aw, ah = x0 - 10 * u, y + 2 * u, x1 - x0 + 20 * u, linha - 4 * u
                cr.new_sub_path()
                cr.arc(ax + aw - r, ay + r, r, -math.pi / 2, 0)
                cr.arc(ax + aw - r, ay + ah - r, r, 0, math.pi / 2)
                cr.arc(ax + r, ay + ah - r, r, math.pi / 2, math.pi)
                cr.arc(ax + r, ay + r, r, math.pi, 3 * math.pi / 2)
                cr.close_path()
                cr.set_source_rgb(*AZUL)
                cr.fill()
            tinta = FUNDO if meu else TINTA
            fraco = FUNDO if meu else APAGADO
            self._texto(cr, str(j.get("colocacao", "-")), x0 + 38 * u, base, P, tinta, True, "d")
            cr.arc(x0 + 60 * u, y + linha / 2, 9 * u, 0, 2 * math.pi)
            cr.set_source_rgb(*(FUNDO if meu else CORES.get(j["personagem"], COR_PADRAO)))
            cr.fill()
            self._texto(cr, j["nome"], x0 + 80 * u, base, P, tinta, meu)
            if j.get("terminou"):
                marca = "fim"
            else:
                marca = f"V{min(max(j.get('volta', 1), 1), max(e['voltas'], 1))}"
            self._texto(cr, marca, x1, base, P, fraco, False, "d")
            y += linha


def janela(hz, tamanho):
    import gi
    gi.require_version("Gtk", "4.0")
    from gi.repository import GLib, Gtk

    painel = Painel()
    app = Gtk.Application(application_id="io.github.pedropasinn.mobilepad.mkwpainel")

    def ativar(app):
        win = Gtk.ApplicationWindow(application=app, title=TITULO)
        win.set_default_size(*tamanho)
        area = Gtk.DrawingArea()
        area.set_draw_func(lambda a, cr, w, h: painel.desenhar(cr, w, h))
        win.set_child(area)

        def passo():
            painel.atualizar()
            area.queue_draw()
            return True

        GLib.timeout_add(int(1000 / hz), passo)
        win.present()

    app.connect("activate", ativar)
    return app.run([])


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--hz", type=float, default=30, help="leituras e quadros por segundo (padrão 30)")
    ap.add_argument("--tamanho", default="1152x864")
    ap.add_argument("--png", default="", help="em vez da janela, desenha um quadro neste arquivo")
    ap.add_argument("--estado", default="", help="com --png: JSON com {'estado': ..., 'kmp': ...} gravado antes")
    a = ap.parse_args()
    W, H = (int(v) for v in a.tamanho.lower().split("x"))
    if a.png:
        p = Painel()
        if a.estado:
            d = json.load(open(a.estado))
            p.estado, p.kmp = d["estado"], d.get("kmp")
        else:
            p.atualizar()
        sup = cairo.ImageSurface(cairo.FORMAT_RGB24, W, H)
        p.desenhar(cairo.Context(sup), W, H)
        sup.write_to_png(a.png)
        print(p.estado["estado"])
        return 0
    return janela(a.hz, (W, H))


if __name__ == "__main__":
    sys.exit(main())
