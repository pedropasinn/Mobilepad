"""Testes do mapeamento imagem ↔ origem. Rodar em labs/tela-auxiliar/pc: python3 -m unittest"""
import itertools, unittest
from mapeamento import Origem, ROTACOES, U16, regiao_em, ret_de_texto


class TestMapeamento(unittest.TestCase):
    def casos(self):
        for rot, (iw, ih) in itertools.product(ROTACOES, ((0, 0), (640, 360), (1440, 900), (500, 700))):
            yield Origem('regiao', 120, 40, 960, 600, rot, iw, ih)

    def test_tamanho_padrao_e_girado(self):
        self.assertEqual((Origem('saida', 0, 0, 1920, 1080).img_w, Origem('saida', 0, 0, 1920, 1080).img_h), (1920, 1080))
        o = Origem('janela', 10, 20, 1280, 720, 90)
        self.assertEqual((o.img_w, o.img_h), (720, 1280))

    def test_ida_e_volta(self):
        for o in self.casos():
            for gx, gy in ((120, 40), (120.5, 40.5), (1079.9, 639.9), (600, 333.25), (1080, 640)):
                ix, iy = o.para_imagem(gx, gy)
                bx, by = o.para_origem(ix, iy)
                self.assertAlmostEqual(bx, gx, places=9, msg=o); self.assertAlmostEqual(by, gy, places=9, msg=o)

    def test_cantos(self):
        # canto superior esquerdo da origem vai para o canto que a rotação horária manda
        o = lambda r: Origem('regiao', 100, 50, 400, 300, r, 0, 0)
        self.assertEqual(o(0).para_imagem(100, 50), (0, 0))
        self.assertEqual(o(90).para_imagem(100, 50), (300, 0))     # vai para cima, à direita
        self.assertEqual(o(180).para_imagem(100, 50), (400, 300))  # vai para baixo, à direita
        self.assertEqual(o(270).para_imagem(100, 50), (0, 400))    # vai para baixo, à esquerda
        # e os toques nos cantos da imagem caem nos pixels de canto da origem, sem sair do recorte
        for r in ROTACOES:
            px = {o(r).u16_para_pixel(a, b) for a in (0, U16) for b in (0, U16)}
            self.assertEqual(px, {(100, 50), (499, 50), (100, 349), (499, 349)}, r)

    def test_pixel_ida_e_volta_pelo_u16(self):
        # o centro de qualquer pixel volta ao mesmo pixel quando a imagem não reduz a origem
        for o in self.casos():
            if min(o.escala) < 1: continue
            for px, py in ((120, 40), (1079, 639), (121, 41), (700, 300), (1078, 638)):
                self.assertEqual(o.u16_para_pixel(*o.pixel_para_u16(px, py, ajustar_a_imagem=False)), (px, py), o)

    def test_erro_com_reducao(self):
        # mirando no pixel da imagem que se vê, o erro fica dentro de meio pixel da imagem na origem
        o = Origem('saida', 0, 0, 1920, 1080, 90, 720, 1280)
        sx, sy = o.escala
        lim = 0.5 / min(sx, sy) + 1
        for px, py in ((0, 0), (1919, 1079), (960, 540), (17, 1003)):
            qx, qy = o.u16_para_pixel(*o.pixel_para_u16(px, py))
            self.assertLessEqual(abs(qx - px), lim); self.assertLessEqual(abs(qy - py), lim)

    def test_equivale_ao_recorte_topo_do_servidor(self):
        # servidor.py: monitor W × (H+TOPO), imagem W × H sem as TOPO linhas de cima;
        # o toque vai à tela de toque como (x/65535, (TOPO + y/65535*H)/HM)
        W, H, TOPO = 1280, 720, 19; HM = H + TOPO
        o = Origem('regiao', 0, TOPO, W, H, 0, W, H)
        for x, y in ((0, 0), (U16, U16), (12345, 54321), (32767, 1)):
            fx, fy = o.fracao_em(x / U16, y / U16, (0, 0, W, HM))
            self.assertAlmostEqual(fx, x / U16); self.assertAlmostEqual(fy, (TOPO + y / U16 * H) / HM)

    def test_regiao_e_texto(self):
        self.assertEqual(ret_de_texto('120,40,960,600'), (120, 40, 960, 600))
        self.assertEqual(regiao_em((100, 60, 1280, 720), (120, 40, 960, 600)), (220, 100, 960, 600))
        with self.assertRaises(ValueError): regiao_em((0, 0, 100, 100), (50, 50, 60, 10))
        with self.assertRaises(ValueError): Origem('tela', 0, 0, 1, 1)
        with self.assertRaises(ValueError): Origem('saida', 0, 0, 10, 10, 45)

    def test_dict(self):
        o = Origem('janela', 1, 2, 30, 40, 270, 80, 60, 'x')
        self.assertEqual(Origem.de_dict(o.para_dict()), o)


if __name__ == '__main__':
    unittest.main()
