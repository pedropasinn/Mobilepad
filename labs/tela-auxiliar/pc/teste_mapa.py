#!/usr/bin/env python3
"""Testes de mapa.py (e, se houver gcc, de quadro.h contra mapa.py).

Rodar: python3 -m unittest teste_mapa   (dentro de labs/tela-auxiliar/pc)
"""
import os, shutil, struct, subprocess, tempfile, unittest
import mapa

AQUI = os.path.dirname(os.path.abspath(__file__))


class Ajuste(unittest.TestCase):
    def test_sem_recorte_e_o_monitor_inteiro(self):
        self.assertEqual(mapa.ajustar(1280, 720), (0, 0, 1280, 720))
        self.assertEqual(mapa.ajustar(1280, 720, (0, 0, 0, 0)), (0, 0, 1280, 720))

    def test_impar_vira_par_e_fica_dentro(self):
        self.assertEqual(mapa.ajustar(1280, 720, (101, 51, 639, 361)), (101, 51, 638, 360))
        self.assertEqual(mapa.ajustar(1280, 720, (1000, 600, 500, 500)), (1000, 600, 280, 120))
        self.assertEqual(mapa.ajustar(1280, 739, (0, 19, 1280, 720)), (0, 19, 1280, 720))
        self.assertEqual(mapa.ajustar(1281, 721), (0, 0, 1280, 720))

    def test_recorte_vazio_falha(self):
        with self.assertRaises(ValueError): mapa.ajustar(100, 100, (99, 0, 10, 10))

    def test_rotacao(self):
        self.assertEqual(mapa.rotacao(-90), 270)
        with self.assertRaises(ValueError): mapa.rotacao(45)

    def test_ler_recorte(self):
        self.assertEqual(mapa.ler_recorte('0,360,640x360'), (0, 360, 640, 360))
        with self.assertRaises(ValueError): mapa.ler_recorte('640x360')


class Tamanho(unittest.TestCase):
    def test_girado(self):
        self.assertEqual(mapa.tamanho_enviado(1280, 720, None, 0), (1280, 720))
        self.assertEqual(mapa.tamanho_enviado(1280, 720, None, 90), (720, 1280))
        self.assertEqual(mapa.tamanho_enviado(1280, 720, (0, 360, 640, 360), 270), (360, 640))
        self.assertEqual(mapa.tamanho_enviado(1280, 720, (0, 360, 640, 360), 180), (640, 360))


class Toque(unittest.TestCase):
    W, H = 1280, 720

    def px(self, fx, fy, rec=None, rot=0):
        mx, my = mapa.toque_para_monitor(fx, fy, self.W, self.H, rec, rot)
        return mx * self.W, my * self.H

    def assertPerto(self, a, b, tol=1e-9):
        self.assertAlmostEqual(a[0], b[0], delta=tol); self.assertAlmostEqual(a[1], b[1], delta=tol)

    def test_cantos_com_rotacao(self):
        # canto de cima à esquerda da imagem mostrada, para cada rotação (recorte 100,200,400x300)
        rec = (100, 200, 400, 300)
        self.assertPerto(self.px(0, 0, rec, 0), (100, 200))      # canto de cima à esquerda
        self.assertPerto(self.px(0, 0, rec, 90), (100, 500))     # 90 horário: veio do canto de baixo à esquerda
        self.assertPerto(self.px(0, 0, rec, 180), (500, 500))    # de baixo à direita
        self.assertPerto(self.px(0, 0, rec, 270), (500, 200))    # de cima à direita
        self.assertPerto(self.px(1, 0, rec, 90), (100, 200))
        self.assertPerto(self.px(0.5, 0.5, rec, 90), (300, 350))

    def test_ida_e_volta(self):
        for rec in (None, (640, 0, 640, 720), (101, 51, 639, 361), (0, 19, 1280, 700)):
            for rot in mapa.ROTACOES:
                for p in ((700.25, 30.5), (1279.0, 719.0), (800.0, 400.0), (641.0, 70.0)):
                    f = mapa.monitor_para_imagem(*p, self.W, self.H, rec, rot)
                    if f is None: continue
                    self.assertPerto(self.px(*f, rec, rot), p, 1e-6)

    def test_fora_do_recorte(self):
        self.assertIsNone(mapa.monitor_para_imagem(10, 10, self.W, self.H, (640, 0, 640, 720), 0))

    def test_toque_fora_da_imagem_preso_a_borda(self):
        self.assertPerto(self.px(-0.2, 1.4, (100, 200, 400, 300), 0), (100, 500))

    def test_compativel_com_recorte_topo_antigo(self):
        # o servidor antigo fazia (x, (TOPO + y·H) / HM) com o monitor W×(H+TOPO)
        TOPO, H = 19, 720; HM = H + TOPO
        for fx, fy in ((0, 0), (0.3, 0.7), (1, 1)):
            novo = mapa.toque_para_monitor(fx, fy, 1280, HM, (0, TOPO, 1280, H), 0)
            self.assertPerto(novo, (fx, (TOPO + fy * H) / HM))

    def test_quantizacao_u16_abaixo_de_um_pixel(self):
        # a fração vai no fio com 16 bits: o erro máximo é 1/65535 da imagem
        self.assertLess(1280 / 65535, 0.02)
        self.assertEqual(mapa.u16(1.0), 65535); self.assertEqual(mapa.u16(-1), 0)


@unittest.skipUnless(shutil.which('gcc'), 'sem gcc')
class QuadroContraMapa(unittest.TestCase):
    """Cada pixel de saída de quadro.h tem de vir do pixel que mapa.py aponta para o seu centro."""
    FONTE = r'''
#include <stdio.h>
#include <stdlib.h>
#include "quadro.h"
int main(int c, char **v) {
    unsigned W = atoi(v[1]), H = atoi(v[2]); quadro_recorte r = { atoi(v[3]), atoi(v[4]), atoi(v[5]), atoi(v[6]) };
    int rot = quadro_rotacao(atoi(v[7]));
    uint32_t *src = malloc(W * H * 4);
    for (unsigned y = 0; y < H; y++) for (unsigned x = 0; x < W; x++) src[y * W + x] = (y << 16) | x;
    if (!quadro_ajustar(W, H, &r)) return 1;
    unsigned LS, AS; quadro_saida(&r, rot, &LS, &AS);
    uint32_t *dst = malloc(LS * AS * 4);
    quadro_recortar_girar((uint8_t *)src, W * 4, &r, rot, (uint8_t *)dst, LS * 4);
    fwrite(&LS, 4, 1, stdout); fwrite(&AS, 4, 1, stdout); fwrite(dst, 4, LS * AS, stdout);
    return 0;
}
'''

    @classmethod
    def setUpClass(cls):
        cls.dir = tempfile.mkdtemp()
        c = os.path.join(cls.dir, 't.c')
        with open(c, 'w') as f: f.write(cls.FONTE)
        cls.exe = os.path.join(cls.dir, 't')
        subprocess.run(['gcc', '-O2', '-I', AQUI, '-o', cls.exe, c], check=True)

    @classmethod
    def tearDownClass(cls): shutil.rmtree(cls.dir, ignore_errors=True)

    def test_todos_os_pixels(self):
        W, H = 97, 61
        for rec in ((0, 0, 0, 0), (10, 5, 41, 33), (60, 40, 100, 100)):
            for rot in mapa.ROTACOES:
                out = subprocess.run([self.exe, str(W), str(H), *map(str, rec), str(rot)], capture_output=True, check=True).stdout
                LS, AS = struct.unpack('<II', out[:8])
                self.assertEqual((LS, AS), mapa.tamanho_enviado(W, H, rec, rot))
                px = struct.unpack(f'<{LS * AS}I', out[8:])
                for v in range(AS):
                    for u in range(LS):
                        mx, my = mapa.toque_para_monitor((u + 0.5) / LS, (v + 0.5) / AS, W, H, rec, rot)
                        esperado = (int(my * H) << 16) | int(mx * W)
                        self.assertEqual(px[v * LS + u], esperado, (rec, rot, u, v))


if __name__ == '__main__':
    unittest.main()
