#!/usr/bin/env python3
"""Bancada da tela auxiliar sem compositor e sem celular: mede o recorte/rotação/codificação e
confere, pelo que se lê na imagem, que um toque num alvo chega ao ponto certo do monitor.

Para cada combinação (monitor, recorte, rotação, área no celular):
  1. alvos.py desenha os quadros do "monitor virtual" (cairo, XRGB8888, a barra do rodapé anda);
  2. bancada_quadro (C: quadro.h + libswscale + libx264, como captura.c) recorta, gira e codifica,
     medindo o tempo de cada etapa por quadro;
  3. o ffmpeg decodifica o último quadro e o escala ao tamanho em que o celular o mostraria (a
     imagem cabe inteira na área da peça, na sua própria proporção, como AuxScreenView);
  4. o tesseract procura os rótulos dos alvos ("B3 640,270") na imagem do celular, nas quatro
     orientações (a bancada não usa a rotação que conhece para achar o texto);
  5. o centro de cada rótulo achado vira um toque: fração da imagem → 16 bits, como a mensagem T
     → mapa.toque_para_monitor → pixel do monitor, comparado com a posição conhecida do alvo.

Uso: python3.12 bancada.py [--quadros 60] [--densidade 2.8125] [--saida resultado-bancada.json]
Precisa de: pycairo e PIL (no Ubuntu daqui, o python3.12 do sistema), ffmpeg, tesseract, gcc,
libx264-dev, libswscale-dev, libavutil-dev. Imagens do celular ficam em bancada/ (fora do Git).
"""
import argparse, json, os, re, statistics, subprocess, sys, tempfile, time
import cairo
from PIL import Image, ImageOps
import alvos, mapa

AQUI = os.path.dirname(os.path.abspath(__file__))
EXE = os.path.join(AQUI, 'bancada_quadro')

# (nome, monitor WxH, recorte ou None, rotação, área da peça no celular em dp)
COMBINACOES = [
    ('inteiro', (1280, 720), None, 0, (500, 384)),
    ('inteiro-area-pequena', (1280, 720), None, 0, (300, 230)),
    ('monitor-4x3', (960, 720), None, 0, (500, 384)),
    ('recorte-quadrante', (1280, 720), (640, 360, 640, 360), 0, (500, 384)),
    ('recorte-impar', (1280, 720), (101, 51, 639, 361), 0, (500, 384)),
    ('recorte-topo-19', (1280, 739), (0, 19, 1280, 720), 0, (500, 384)),
    ('rot90', (1280, 720), None, 90, (500, 384)),
    ('rot180', (1280, 720), None, 180, (500, 384)),
    ('rot270', (1280, 720), None, 270, (500, 384)),
    ('recorte-metade-rot90', (1280, 720), (640, 0, 640, 720), 90, (500, 384)),
    ('recorte-rot270-area-pequena', (1280, 720), (0, 360, 640, 360), 270, (300, 230)),
]


def compilar():
    fonte = os.path.join(AQUI, 'bancada_quadro.c')
    if os.path.exists(EXE) and os.path.getmtime(EXE) >= max(os.path.getmtime(fonte), os.path.getmtime(os.path.join(AQUI, 'quadro.h'))): return
    flags = subprocess.run(['pkg-config', '--cflags', '--libs', 'x264', 'libswscale', 'libavutil'], capture_output=True, text=True, check=True).stdout.split()
    subprocess.run(['gcc', '-O2', '-o', EXE, fonte, *flags], check=True)


def quadro_cru(W, H, n):
    s = cairo.ImageSurface(cairo.FORMAT_RGB24, W, H)
    assert s.get_stride() == W * 4
    alvos.desenhar(cairo.Context(s), W, H, quadro=n); s.flush()
    return bytes(s.get_data())


def tamanho_no_celular(LS, AS, area_dp, dens):
    """A imagem inteira dentro da área, na sua proporção (como o aspectRatio de AuxScreenView)."""
    aw, ah = area_dp[0] * dens, area_dp[1] * dens
    k = min(aw / LS, ah / AS)
    return round(LS * k), round(AS * k)


def _desfazer(x, y, W0, H0, k):
    """Ponto na imagem girada k×90° anti-horário (Image.ROTATE_90) → ponto na imagem original W0×H0."""
    # aplica o inverso de k rotações anti-horárias de 90°, uma de cada vez, do fim para o começo
    tamanhos = [(W0, H0)]
    for _ in range(k): w, h = tamanhos[-1]; tamanhos.append((h, w))
    for i in range(k, 0, -1):
        w, h = tamanhos[i - 1]       # imagem antes do passo i
        x, y = w - y, x
    return x, y


RE_NOME, RE_XY = re.compile(r'^([A-H])(\d{1,2})$'), re.compile(r'^(\d{1,4})[,.](\d{1,4})$')


def ocr(img):
    """[(texto, (x0, y0, x1, y1))] dos rótulos achados (nome seguido das coordenadas)."""
    cinza = ImageOps.invert(img.convert('L'))   # texto escuro em fundo claro, como o tesseract prefere
    with tempfile.NamedTemporaryFile(suffix='.png') as f:
        cinza.save(f.name)
        tsv = subprocess.run(['tesseract', f.name, '-', '--psm', '11', '-c', 'tessedit_char_whitelist=ABCDEFGH0123456789, ', 'tsv'],
                             capture_output=True, text=True).stdout
    palavras = []
    for linha in tsv.splitlines()[1:]:
        c = linha.split('\t')
        if len(c) < 12 or not c[11].strip(): continue
        x, y, w, h = map(int, c[6:10]); palavras.append((c[11].strip(), (x, y, x + w, y + h), tuple(map(int, c[1:5]))))
    achados = []
    for i, (t, b, ln) in enumerate(palavras):
        if not RE_NOME.match(t): continue
        for j in (i + 1,):
            if j < len(palavras) and palavras[j][2] == ln:
                t2, b2 = palavras[j][0], palavras[j][1]
                if j + 1 < len(palavras) and palavras[j + 1][2] == ln and t2.endswith(','):   # "640," "270"
                    t2 += palavras[j + 1][0]; b2 = tuple(f(p, q) for f, p, q in zip((min, min, max, max), b2, palavras[j + 1][1]))
                if RE_XY.match(t2):
                    achados.append((f'{t} {t2}', tuple(f(p, q) for f, p, q in zip((min, min, max, max), b, b2))))
    return achados


def visiveis(W, H, rec, raio_rotulo=(75, 14)):
    """Alvos cujo rótulo inteiro cabe no recorte (os outros saem cortados na imagem)."""
    x, y, l, a = mapa.ajustar(W, H, rec)
    rx, ry = raio_rotulo
    return [n for n, ax, ay in alvos.alvos(W, H) if x + rx <= ax <= x + l - rx and y + ry <= ay <= y + a - ry]


def rodar(nome, mon, rec, rot, area, dens, nq, pasta):
    W, H = mon
    recorte = mapa.ajustar(W, H, rec)
    LS, AS = mapa.tamanho_enviado(W, H, rec, rot)
    video = os.path.join(pasta, f'{nome}.h264')
    with open(video, 'wb') as saida:
        p = subprocess.Popen([EXE, str(W), str(H), '%d,%d,%dx%d' % recorte, str(rot)], stdin=subprocess.PIPE, stdout=saida, stderr=subprocess.PIPE)
        for n in range(nq): p.stdin.write(quadro_cru(W, H, n))
        p.stdin.close(); err = p.stderr.read().decode(); p.wait()
    info = json.loads(err.strip().splitlines()[-1])
    assert tuple(info['saida']) == (LS, AS), (info['saida'], LS, AS)
    tempos = info['us'][5:]   # os primeiros quadros aquecem caches e o x264
    dw, dh = tamanho_no_celular(LS, AS, area, dens)
    tela = os.path.join(pasta, f'{nome}-celular.png')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', video, '-vf', f'scale={dw}:{dh}:flags=bilinear', '-update', '1', tela], check=True)
    img = Image.open(tela).convert('RGB')
    assert img.size == (dw, dh)
    # OCR nas quatro orientações; fica a que lê mais rótulos válidos
    verdade = {n: (x, y) for n, x, y in alvos.alvos(W, H)}
    melhor = None
    for k in range(4):
        girada = img
        for _ in range(k): girada = girada.transpose(Image.Transpose.ROTATE_90)
        lidos = ocr(girada)
        validos = [(t, b) for t, b in lidos if t.split()[0] in verdade and t.split()[1].replace('.', ',') == '%d,%d' % verdade[t.split()[0]]]
        if melhor is None or len(validos) > len(melhor[1]): melhor = (k, validos, lidos)
    k, validos, lidos = melhor
    toques, sem_mapa = [], []
    for texto, (x0, y0, x1, y1) in validos:
        cx, cy = _desfazer((x0 + x1) / 2, (y0 + y1) / 2, dw, dh, k)
        fx, fy = mapa.u16(cx / dw) / 65535, mapa.u16(cy / dh) / 65535   # como vai no fio (T)
        mx, my = mapa.toque_para_monitor(fx, fy, W, H, rec, rot)
        alvo = texto.split()[0]; ax, ay = verdade[alvo]
        ex, ey = mx * W - ax, my * H - ay
        # controle: o mesmo toque mapeado como se não houvesse recorte nem rotação (o servidor antigo)
        nx, ny = mapa.toque_para_monitor(fx, fy, W, H, None, 0)
        sem_mapa.append(((nx * W - ax) ** 2 + (ny * H - ay) ** 2) ** 0.5)
        toques.append({'alvo': alvo, 'toque_celular_px': [round(cx, 1), round(cy, 1)], 'monitor_px': [round(mx * W, 2), round(my * H, 2)],
                       'erro_monitor_px': [round(ex, 2), round(ey, 2)]})
    erros = [((t['erro_monitor_px'][0]) ** 2 + (t['erro_monitor_px'][1]) ** 2) ** 0.5 for t in toques]
    escala = dw / LS   # pixels do celular por pixel da imagem
    med = lambda v, q=0.5: round(sorted(v)[min(len(v) - 1, int(len(v) * q))], 3) if v else None
    vis = visiveis(W, H, rec)
    return {
        'nome': nome, 'monitor': f'{W}x{H}', 'recorte': list(recorte), 'rotacao': rot, 'imagem_enviada': f'{LS}x{AS}',
        'area_dp': f'{area[0]}x{area[1]}', 'mostrada_no_celular_px': f'{dw}x{dh}', 'px_celular_por_px_imagem': round(escala, 3),
        'orientacao_do_texto_achada_graus_antihorario': k * 90,
        'alvos_visiveis': len(vis), 'alvos_lidos': len(validos), 'leituras_descartadas': len(lidos) - len(validos),
        'nao_lidos': sorted(set(vis) - {t['alvo'] for t in toques}),
        'erro_monitor_px': {'mediana': med(erros), 'pior': round(max(erros), 3) if erros else None},
        'controle_erro_monitor_px_sem_recorte_nem_rotacao': {'mediana': med(sem_mapa)},
        'erro_celular_px': {'mediana': med([e * escala for e in erros]), 'pior': round(max(erros) * escala, 3) if erros else None},
        'tempo_us': {etapa: {'mediana': med([t[i] for t in tempos]), 'p90': med([t[i] for t in tempos], 0.9)}
                     for i, etapa in enumerate(('recorte_rotacao', 'sws_i420', 'x264'))},
        'tempo_total_us': {'mediana': med([sum(t) for t in tempos]), 'p90': med([sum(t) for t in tempos], 0.9)},
        'quadros_medidos': len(tempos), 'kbytes_video': round(os.path.getsize(video) / 1024, 1),
        'toques': toques,
    }


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--quadros', type=int, default=60)
    ap.add_argument('--densidade', type=float, default=2.8125, help='px por dp do celular (Galaxy S25: 2,8125)')
    ap.add_argument('--saida', default=os.path.join(AQUI, 'resultado-bancada.json'))
    ap.add_argument('--so', default='', help='rodar só as combinações cujo nome contém isto')
    a = ap.parse_args()
    compilar()
    pasta = os.path.join(AQUI, 'bancada'); os.makedirs(pasta, exist_ok=True)
    res = []
    for c in COMBINACOES:
        if a.so and a.so not in c[0]: continue
        r = rodar(*c, a.densidade, a.quadros, pasta); res.append(r)
        print(f"{r['nome']:28s} {r['imagem_enviada']:>9s} → {r['mostrada_no_celular_px']:>9s}  lidos {r['alvos_lidos']}/{r['alvos_visiveis']}"
              f"  erro mediano {r['erro_monitor_px']['mediana']} px (pior {r['erro_monitor_px']['pior']})"
              f"  quadro {r['tempo_total_us']['mediana'] / 1000:.2f} ms (rec/rot {r['tempo_us']['recorte_rotacao']['mediana'] / 1000:.2f})", flush=True)
    cpu = next((l.split(':', 1)[1].strip() for l in open('/proc/cpuinfo') if l.startswith('model name')), '?')
    saida = {'medido_em': time.strftime('%Y-%m-%d'), 'ambiente': f'nuvem, sem compositor e sem celular; {os.cpu_count()} CPUs ({cpu})',
             'densidade_px_por_dp': a.densidade, 'quadros_por_combinacao': a.quadros,
             'tesseract': subprocess.run(['tesseract', '--version'], capture_output=True, text=True).stdout.splitlines()[0],
             'combinacoes': res}
    with open(a.saida, 'w') as f: json.dump(saida, f, ensure_ascii=False, indent=1)
    print('salvo em', a.saida)


if __name__ == '__main__':
    sys.exit(main())
