"""Origem da tela auxiliar e transformação imagem ↔ origem (puro, sem dependências).

A origem é o que o PC mostra no celular, sempre um retângulo em coordenadas globais do PC:
  - `saida`:  um monitor (saída) inteiro;
  - `janela`: uma janela específica, pela geometria dela na tela;
  - `regiao`: um retângulo recortado de uma janela ou de uma saída.

A imagem enviada sai do recorte girada no sentido horário (0, 90, 180 ou 270 graus) e depois
escalada para img_w × img_h. O celular devolve o toque como fração da imagem (0..65535); aqui ele
volta para o pixel da origem.

Coordenadas contínuas: o pixel (i, j) ocupa [i, i+1) × [j, j+1); o centro dele é (i+0,5, j+0,5).
"""
from dataclasses import dataclass, asdict

TIPOS = ('saida', 'janela', 'regiao')
ROTACOES = (0, 90, 180, 270)
U16 = 65535


def ret_de_texto(t):
    """'x,y,w,h' → (x, y, w, h)."""
    v = tuple(int(p) for p in t.replace('x', ',').split(','))
    if len(v) != 4 or v[2] <= 0 or v[3] <= 0: raise ValueError(f'retângulo inválido: {t!r}')
    return v


def regiao_em(base, rel):
    """Retângulo `rel` (relativo a `base`, ambos x,y,w,h) em coordenadas globais; precisa caber em `base`."""
    bx, by, bw, bh = base; rx, ry, rw, rh = rel
    if rx < 0 or ry < 0 or rx + rw > bw or ry + rh > bh:
        raise ValueError(f'região {rel} sai de {base}')
    return (bx + rx, by + ry, rw, rh)


@dataclass(frozen=True)
class Origem:
    tipo: str
    x: int
    y: int
    w: int
    h: int
    rotacao: int = 0
    img_w: int = 0      # 0: o tamanho do recorte já girado (escala 1)
    img_h: int = 0
    nome: str = ''      # saída ou título da janela; só informativo

    def __post_init__(self):
        if self.tipo not in TIPOS: raise ValueError(f'tipo {self.tipo!r} não é um de {TIPOS}')
        if self.rotacao not in ROTACOES: raise ValueError(f'rotação {self.rotacao} não é uma de {ROTACOES}')
        if self.w <= 0 or self.h <= 0: raise ValueError('recorte vazio')
        gw, gh = self.girado
        if not self.img_w: object.__setattr__(self, 'img_w', gw)
        if not self.img_h: object.__setattr__(self, 'img_h', gh)

    @property
    def girado(self):
        """Tamanho do recorte depois da rotação, antes da escala."""
        return (self.h, self.w) if self.rotacao in (90, 270) else (self.w, self.h)

    @property
    def escala(self):
        gw, gh = self.girado
        return (self.img_w / gw, self.img_h / gh)

    # ---------- origem → imagem ----------
    def para_imagem(self, gx, gy):
        """Ponto global (contínuo) → ponto na imagem enviada (contínuo, em pixels da imagem)."""
        u, v = gx - self.x, gy - self.y
        w, h = self.w, self.h
        a, b = {0: (u, v), 90: (h - v, u), 180: (w - u, h - v), 270: (v, w - u)}[self.rotacao]
        sx, sy = self.escala
        return (a * sx, b * sy)

    # ---------- imagem → origem ----------
    def para_origem(self, ix, iy):
        """Ponto na imagem (contínuo) → ponto global (contínuo). Inversa exata de para_imagem."""
        sx, sy = self.escala
        a, b = ix / sx, iy / sy
        w, h = self.w, self.h
        u, v = {0: (a, b), 90: (b, h - a), 180: (w - a, h - b), 270: (w - b, a)}[self.rotacao]
        return (self.x + u, self.y + v)

    def fracao_para_pixel(self, fx, fy):
        """Toque em fração da imagem (0..1) → pixel global inteiro, sempre dentro do recorte."""
        gx, gy = self.para_origem(fx * self.img_w, fy * self.img_h)
        px = min(max(int(gx // 1), self.x), self.x + self.w - 1)
        py = min(max(int(gy // 1), self.y), self.y + self.h - 1)
        return (px, py)

    def u16_para_pixel(self, x16, y16):
        """Toque como chega na mensagem `T` (u16) → pixel global."""
        return self.fracao_para_pixel(x16 / U16, y16 / U16)

    def pixel_para_u16(self, px, py, ajustar_a_imagem=True):
        """Centro do pixel global → u16 da mensagem `T`. Com `ajustar_a_imagem`, mira o centro do pixel
        da imagem que contém esse ponto, como faria um dedo mirando no que vê no celular."""
        ix, iy = self.para_imagem(px + 0.5, py + 0.5)
        if ajustar_a_imagem:
            ix = min(int(ix), self.img_w - 1) + 0.5; iy = min(int(iy), self.img_h - 1) + 0.5
        return (round(ix / self.img_w * U16), round(iy / self.img_h * U16))

    def fracao_em(self, fx, fy, ret):
        """Toque em fração da imagem → fração do retângulo `ret` (x,y,w,h), p.ex. a saída inteira
        para uma tela de toque absoluta (uinput) amarrada a ela."""
        gx, gy = self.para_origem(fx * self.img_w, fy * self.img_h)
        return ((gx - ret[0]) / ret[2], (gy - ret[1]) / ret[3])

    def contem(self, gx, gy):
        return self.x <= gx < self.x + self.w and self.y <= gy < self.y + self.h

    def para_dict(self):
        return asdict(self)

    @classmethod
    def de_dict(cls, d):
        return cls(**{k: d[k] for k in cls.__dataclass_fields__ if k in d})
