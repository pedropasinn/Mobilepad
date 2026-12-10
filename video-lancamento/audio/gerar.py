"""Trilha e efeitos sonoros do vídeo de lançamento, sintetizados do zero (nada baixado).

    audio/.venv/bin/python audio/gerar.py     → grava os .wav em public/audio/

A trilha tem 90 s a 120 bpm: um compasso dura 2 s (60 quadros do vídeo), então as cenas caem
em tempos fortes. Progressão Am7 – Fmaj7 – C – G.
"""
import os
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt

SR = 44100
BPM = 120
BEAT = 60 / BPM
BAR = BEAT * 4
TOTAL = 90.0
rng = np.random.default_rng(7)
SAIDA = os.path.join(os.path.dirname(__file__), '..', 'public', 'audio')
os.makedirs(SAIDA, exist_ok=True)


def t(d):
    return np.arange(int(d * SR)) / SR


def hz(midi):
    return 440.0 * 2 ** ((midi - 69) / 12)


def filtro(x, corte, tipo='low', ordem=2):
    return sosfilt(butter(ordem, corte, tipo, fs=SR, output='sos'), x, axis=0)


def env(n, ataque, queda):
    """Ataque linear curto e queda exponencial."""
    x = np.arange(n) / SR
    return np.minimum(1, x / max(ataque, 1e-4)) * np.exp(-x / queda)


def poe(mix, som, quando, ganho=1.0, pan=0.0):
    """Soma `som` (mono) em `mix` (estéreo) a partir de `quando` segundos."""
    i = int(quando * SR)
    if i >= len(mix):
        return
    som = som[: len(mix) - i]
    e, d = np.cos((pan + 1) * np.pi / 4), np.sin((pan + 1) * np.pi / 4)
    mix[i:i + len(som), 0] += som * ganho * e
    mix[i:i + len(som), 1] += som * ganho * d


def eco(x, tempo, volta=0.35, molhado=0.3):
    """Eco estéreo simples (pingue-pongue), para dar espaço."""
    n = int(tempo * SR)
    y = x.copy()
    atual = x.copy()
    for k in range(5):
        atual = np.roll(atual, n, axis=0) * volta
        atual[:n] = 0
        atual = atual[:, ::-1]
        y += atual * (molhado / volta if k == 0 else 1) * volta
    return y


def grava(nome, x, pico=0.9):
    x = x / max(1e-9, np.max(np.abs(x))) * pico
    wavfile.write(os.path.join(SAIDA, nome), SR, (x * 32767).astype(np.int16))
    print(f'{nome}: {len(x) / SR:.2f} s')


# ───────────────────────── instrumentos
def pad(notas, d):
    x = t(d)
    s = np.zeros_like(x)
    for m in notas:
        for desafina in (-0.07, 0.0, 0.07):
            f = hz(m + desafina)
            s += np.sin(2 * np.pi * f * x) + 0.35 * np.sin(2 * np.pi * 2 * f * x) + 0.15 * np.sin(2 * np.pi * 3 * f * x)
    borda = np.minimum(1, np.minimum(x / 0.25, (d - x) / 0.35))
    return filtro(s, 1800) * np.clip(borda, 0, 1) / (len(notas) * 3)


def pluck(m, d=0.5):
    x = t(d)
    f = hz(m)
    s = np.sin(2 * np.pi * f * x) + 0.5 * np.sin(2 * np.pi * 2 * f * x) * np.exp(-x / 0.08) + 0.25 * np.sin(2 * np.pi * 3 * f * x) * np.exp(-x / 0.04)
    return s * env(len(x), 0.004, 0.16)


def baixo(m, d):
    x = t(d)
    f = hz(m)
    s = np.sin(2 * np.pi * f * x) + 0.3 * np.sin(2 * np.pi * 2 * f * x)
    return np.tanh(s * 1.4) * np.minimum(1, x / 0.008) * np.exp(-x / 0.28) * np.minimum(1, (d - x) / 0.02)


def bumbo():
    x = t(0.32)
    fase = 2 * np.pi * np.cumsum(45 + 110 * np.exp(-x / 0.035)) / SR
    return np.sin(fase) * np.exp(-x / 0.13)


def chimbal(d=0.06):
    return filtro(rng.standard_normal(int(d * SR)), 7000, 'high') * env(int(d * SR), 0.001, d / 3)


def palma():
    n = int(0.22 * SR)
    r = filtro(filtro(rng.standard_normal(n), 900, 'high'), 5000)
    e = sum(np.exp(-np.maximum(0, np.arange(n) / SR - a) / 0.05) * (np.arange(n) / SR >= a) for a in (0, 0.011, 0.023))
    return r * e / 3


# ───────────────────────── trilha
def trilha():
    n = int(TOTAL * SR)
    harm, ritmo, graves, mel = (np.zeros((n, 2)) for _ in range(4))
    # Am7, Fmaj7, C, G (grave, acorde, arpejo)
    acordes = [
        (45, [57, 60, 64, 67], [69, 72, 76, 79]),
        (41, [57, 60, 65, 64], [69, 72, 77, 76]),
        (48, [55, 60, 64, 67], [67, 72, 76, 79]),
        (43, [55, 59, 62, 67], [67, 71, 74, 79]),
    ]
    compassos = int(TOTAL / BAR)  # 36
    # Em qual compasso cada parte toca. Cenas: tela do PC começa no 25, encerramento no 42,5.
    def cheio(c):
        return (2 <= c < 24) or (26 <= c < 42)

    for c in range(compassos):
        b0 = c * BAR
        grave, acorde, arp = acordes[c % 4]
        poe(harm, pad(acorde, BAR + 0.3), b0, 0.5)
        if c >= 1 and c < 43:
            padrao = [0, 1, 2, 3, 2, 1, 2, 3] if c % 2 == 0 else [0, 2, 1, 3, 2, 3, 1, 2]
            for k, i in enumerate(padrao):
                forte = 1.0 if k % 2 == 0 else 0.7
                poe(mel, pluck(arp[i] + (12 if cheio(c) and k in (3, 7) else 0)), b0 + k * BEAT / 2, 0.32 * forte, pan=(-0.5 if k % 2 else 0.5))
        if cheio(c):
            for k in range(4):
                poe(ritmo, bumbo(), b0 + k * BEAT, 0.95)
                poe(ritmo, chimbal(), b0 + k * BEAT + BEAT / 2, 0.16, pan=0.2)
                if c >= 6:
                    poe(ritmo, chimbal(0.03), b0 + k * BEAT + BEAT / 4, 0.07, pan=-0.3)
                    poe(ritmo, chimbal(0.03), b0 + k * BEAT + 3 * BEAT / 4, 0.07, pan=-0.3)
            if c >= 4:
                poe(ritmo, palma(), b0 + BEAT, 0.42)
                poe(ritmo, palma(), b0 + 3 * BEAT, 0.42)
            for k in range(8):
                if k % 2 == 1 or k == 0:
                    poe(graves, baixo(grave - 12 + (12 if k == 7 else 0), BEAT / 2), b0 + k * BEAT / 2, 0.5)
        elif 24 <= c < 26:  # respiro antes da cena da segunda tela
            poe(graves, baixo(grave - 12, BAR), b0, 0.4)
    # Subidas de ruído antes das entradas cheias, e o acorde final
    for fim in (2 * BAR, 26 * BAR):
        d = 2.0
        x = t(d)
        r = filtro(rng.standard_normal(len(x)), 3000, 'high') * (x / d) ** 2.5
        poe(ritmo, r, fim - d, 0.12)
    poe(harm, pad([48, 55, 60, 64, 67, 72], 5.0) * np.exp(-t(5.0) / 2.2), 42.5 * BAR, 0.9)
    poe(mel, pluck(84, 1.2), 42.5 * BAR, 0.3)

    # O pad "respira" com o bumbo
    duck = np.ones(n)
    for c in range(compassos):
        if cheio(c):
            for k in range(4):
                i = int((c * BAR + k * BEAT) * SR)
                m = min(n - i, int(0.3 * SR))
                duck[i:i + m] = np.minimum(duck[i:i + m], 0.35 + 0.65 * (np.arange(m) / (0.3 * SR)) ** 0.7)
    harm *= duck[:, None]
    mix = eco(harm, BEAT * 0.75, 0.3, 0.2) + eco(mel, BEAT * 0.75, 0.42, 0.45) + ritmo + graves * duck[:, None] ** 0.5
    x = np.arange(n) / SR
    mix *= (np.minimum(1, x / 1.5) * np.minimum(1, (TOTAL - x) / 3.0))[:, None]
    grava('trilha.wav', np.tanh(mix * 1.1), 0.85)


# ───────────────────────── efeitos
def efeitos():
    # Passagem de cena: ruído que varre e some
    d = 0.7
    x = t(d)
    r = rng.standard_normal(len(x))
    partes = []
    for i, (a, b) in enumerate([(300, 900), (900, 2500), (2500, 6000)]):
        peso = np.exp(-((x / d - (0.3 + i * 0.2)) ** 2) / 0.03)
        partes.append(filtro(r, [a, b], 'band') * peso)
    grava('passagem.wav', sum(partes) * np.sin(np.pi * x / d) ** 2, 0.7)

    # Item que aparece: bolha curta que sobe
    x = t(0.16)
    f = 520 + 520 * (1 - np.exp(-x / 0.03))
    grava('pop.wav', np.sin(2 * np.pi * np.cumsum(f) / SR) * env(len(x), 0.003, 0.035), 0.8)

    # Cartão que entra: mais grave e macio
    x = t(0.3)
    f = 180 + 160 * np.exp(-x / 0.05)
    s = np.sin(2 * np.pi * np.cumsum(f) / SR) * env(len(x), 0.004, 0.07) + filtro(rng.standard_normal(len(x)), 2500) * env(len(x), 0.002, 0.02) * 0.2
    grava('cartao.wav', s, 0.8)

    # Toque na tela
    x = t(0.12)
    s = np.sin(2 * np.pi * 1250 * x) * env(len(x), 0.001, 0.012) + np.sin(2 * np.pi * 320 * x) * env(len(x), 0.002, 0.03) * 0.7
    grava('toque.wav', s, 0.8)

    # Troca de layout: dois cliques
    x = t(0.2)
    s = np.sin(2 * np.pi * 700 * x) * env(len(x), 0.001, 0.015)
    k = int(0.07 * SR)
    s[k:] += (np.sin(2 * np.pi * 1050 * x) * env(len(x), 0.001, 0.02))[:-k]
    grava('troca.wav', s, 0.7)

    # Barra que cresce (cena da latência): tom subindo com tique
    d = 1.5
    x = t(d)
    f = 220 * 2 ** (x / d * 1.5)
    s = np.sin(2 * np.pi * np.cumsum(f) / SR) * 0.5 * np.sin(np.pi * x / d) ** 0.6
    tique = (np.sin(2 * np.pi * 26 * x * (1 + x)) > 0.9).astype(float)
    s = filtro(s * (0.6 + 0.4 * tique), 3000)
    grava('sobe.wav', s, 0.6)

    # Confirmação: duas notas (quinta) com brilho
    d = 0.9
    x = t(d)
    s = np.zeros_like(x)
    for i, m in enumerate((76, 83)):
        k = int(i * 0.09 * SR)
        y = t(d - i * 0.09)
        f = hz(m)
        s[k:] += (np.sin(2 * np.pi * f * y) + 0.3 * np.sin(2 * np.pi * 2 * f * y) + 0.12 * np.sin(2 * np.pi * 3.01 * f * y)) * env(len(y), 0.003, 0.22)
    grava('confirma.wav', s, 0.75)

    # Brilho da marca (abertura e encerramento): acorde que abre
    d = 2.6
    x = t(d)
    s = np.zeros_like(x)
    for i, m in enumerate((60, 67, 72, 76, 79, 84)):
        k = int(i * 0.07 * SR)
        y = t(d - i * 0.07)
        f = hz(m)
        s[k:] += (np.sin(2 * np.pi * f * y) + 0.25 * np.sin(2 * np.pi * 2 * f * y)) * env(len(y), 0.01, 0.8) * (0.9 ** i)
    ar = filtro(rng.standard_normal(len(x)), 6000, 'high') * np.exp(-((x - 0.25) ** 2) / 0.03) * 0.25
    st = np.stack([s + ar, np.roll(s, int(0.012 * SR)) + ar[::-1]], axis=1)
    grava('marca.wav', eco(st, 0.19, 0.4, 0.35), 0.8)


if __name__ == '__main__':
    trilha()
    efeitos()
