"""Geometria da tela auxiliar: recorte e rotação do monitor virtual até a imagem enviada ao
celular, e o caminho de volta do toque. Funções puras, sem Wayland nem rede.

Convenções (as mesmas de quadro.h, que faz o recorte e a rotação dos pixels no capturador):
  - recorte = (x, y, l, a) em pixels do monitor W×H; preso ao monitor, l e a arredondados para
    baixo até par (x264 em 4:2:0); (0, 0, 0, 0) ou None = monitor inteiro;
  - rotação em graus no sentido horário, 0/90/180/270, aplicada depois do recorte;
  - coordenadas contínuas: a fração 0 é a borda esquerda/de cima do primeiro pixel e 1 a borda
    direita/de baixo do último; o centro do pixel i de uma imagem de n pixels é (i + 0,5) / n.
"""

ROTACOES = (0, 90, 180, 270)


def ajustar(W, H, recorte=None):
    """Recorte efetivo (x, y, l, a), idêntico a quadro_ajustar em quadro.h."""
    x, y, l, a = recorte or (0, 0, 0, 0)
    if l <= 0 or a <= 0: x, y, l, a = 0, 0, W, H
    if x < 0 or x >= W: x = 0
    if y < 0 or y >= H: y = 0
    l = min(l, W - x) & ~1
    a = min(a, H - y) & ~1
    if l < 2 or a < 2: raise ValueError(f'recorte vazio em {W}x{H}: {recorte}')
    return x, y, l, a


def rotacao(graus):
    g = int(graus) % 360
    if g not in ROTACOES: raise ValueError(f'rotação deve ser 0, 90, 180 ou 270: {graus}')
    return g


def tamanho_enviado(W, H, recorte=None, rot=0):
    """Largura e altura da imagem que vai ao celular (a mensagem H anuncia este tamanho)."""
    _, _, l, a = ajustar(W, H, recorte)
    return (a, l) if rotacao(rot) in (90, 270) else (l, a)


def _desgirar(fx, fy, rot):
    """Fração da imagem girada → fração do recorte antes de girar."""
    if rot == 0: return fx, fy
    if rot == 90: return fy, 1 - fx
    if rot == 180: return 1 - fx, 1 - fy
    return 1 - fy, fx   # 270


def _girar(cx, cy, rot):
    """Fração do recorte → fração da imagem girada (inverso de _desgirar)."""
    if rot == 0: return cx, cy
    if rot == 90: return 1 - cy, cx
    if rot == 180: return 1 - cx, 1 - cy
    return cy, 1 - cx   # 270


def toque_para_monitor(fx, fy, W, H, recorte=None, rot=0):
    """Toque como fração (0..1) da imagem mostrada no celular → fração (0..1) do monitor W×H,
    que é o que a tela de toque virtual (uinput) recebe. Frações fora de 0..1 são presas à borda."""
    x, y, l, a = ajustar(W, H, recorte)
    fx = min(1.0, max(0.0, fx)); fy = min(1.0, max(0.0, fy))
    cx, cy = _desgirar(fx, fy, rotacao(rot))
    return (x + cx * l) / W, (y + cy * a) / H


def monitor_para_imagem(px, py, W, H, recorte=None, rot=0):
    """Ponto em pixels (contínuos) do monitor → fração da imagem enviada; None se fora do recorte."""
    x, y, l, a = ajustar(W, H, recorte)
    cx, cy = (px - x) / l, (py - y) / a
    if not (0 <= cx <= 1 and 0 <= cy <= 1): return None
    return _girar(cx, cy, rotacao(rot))


def u16(f):
    """Como o app manda a fração no fio (mensagem T): inteiro de 0 a 65535."""
    return min(65535, max(0, int(f * 65535)))


def ler_recorte(texto):
    """'X,Y,LxA' → (x, y, l, a)."""
    try:
        x, y, resto = texto.split(',')
        l, a = resto.lower().split('x')
        return int(x), int(y), int(l), int(a)
    except ValueError:
        raise ValueError(f'recorte deve ser X,Y,LxA (ex.: 0,360,640x360): {texto!r}')
