#!/usr/bin/env python3
"""Leitor ao vivo da memória do Mario Kart Wii (PAL, RMCP01) rodando no Dolphin.

O Dolphin no Linux guarda a RAM emulada num arquivo de memória compartilhada
(/dev/shm/dolphin-emu.<pid>, apagado logo depois de criado, mas ainda aberto pelo
processo). Abrimos esse arquivo por /proc/<pid>/fd/N, só para leitura: não é preciso
ptrace nem ser pai do Dolphin.

    MEM1 0x80000000-0x817FFFFF -> deslocamento 0x0000000 do arquivo
    MEM2 0x90000000-0x93FFFFFF -> deslocamento 0x2040000 do arquivo

Uso como programa:  python3 leitor.py [--hz 30] [--uma-vez]   (imprime JSON por linha)
"""
import json
import math
import os
import struct
import sys
import time

ID_JOGO = b"RMCP01"
MEM1_BASE, MEM1_TAM = 0x80000000, 0x01800000
MEM2_BASE, MEM2_TAM, MEM2_ARQ = 0x90000000, 0x04000000, 0x02040000

# Ponteiros estáticos (PAL)
P_RACEDATA = 0x809BD728      # RaceConfig / Racedata
P_RACEINFO = 0x809BD730      # RaceManager / Raceinfo
P_KARTS = 0x809C18F8         # KartObjectManager / PlayerHolder
P_ITENS = 0x809C3618         # ItemDirector / ItemHolder
P_KMP = 0x809BD6E8           # CourseMap / KMPHolder

ESTAGIOS = {0: "apresentacao", 1: "contagem", 2: "correndo", 3: "terminou", 4: "terminou"}

# Os itens triplos (0x05, 0x10-0x12) têm o mesmo nome do simples: a quantidade lida diz quantos restam.
ITENS = {
    0x00: "Casco verde", 0x01: "Casco vermelho", 0x02: "Banana", 0x03: "Caixa falsa",
    0x04: "Cogumelo", 0x05: "Cogumelo", 0x06: "Bob-omb", 0x07: "Casco azul",
    0x08: "Raio", 0x09: "Estrela", 0x0A: "Cogumelo dourado", 0x0B: "Mega cogumelo",
    0x0C: "Blooper", 0x0D: "POW", 0x0E: "Nuvem", 0x0F: "Bill Bala",
    0x10: "Casco verde", 0x11: "Casco vermelho", 0x12: "Banana",   # triplos: a quantidade diz quantos restam
    0x14: None,
}

PISTAS = {
    0x08: "Luigi Circuit", 0x01: "Moo Moo Meadows", 0x02: "Mushroom Gorge", 0x04: "Toad's Factory",
    0x00: "Mario Circuit", 0x05: "Coconut Mall", 0x06: "DK Summit", 0x07: "Wario's Gold Mine",
    0x09: "Daisy Circuit", 0x0F: "Koopa Cape", 0x0B: "Maple Treeway", 0x03: "Grumble Volcano",
    0x0E: "Dry Dry Ruins", 0x0A: "Moonview Highway", 0x0C: "Bowser's Castle", 0x0D: "Rainbow Road",
    0x10: "GCN Peach Beach", 0x14: "DS Yoshi Falls", 0x19: "SNES Ghost Valley 2", 0x1A: "N64 Mario Raceway",
    0x1B: "N64 Sherbet Land", 0x1F: "GBA Shy Guy Beach", 0x17: "DS Delfino Square", 0x12: "GCN Waluigi Stadium",
    0x15: "DS Desert Hills", 0x1E: "GBA Bowser Castle 3", 0x1D: "N64 DK's Jungle Parkway", 0x11: "GCN Mario Circuit",
    0x18: "SNES Mario Circuit 3", 0x16: "DS Peach Gardens", 0x13: "GCN DK Mountain", 0x1C: "N64 Bowser's Castle",
}

PERSONAGENS = {
    0x00: "Mario", 0x01: "Baby Peach", 0x02: "Waluigi", 0x03: "Bowser", 0x04: "Baby Daisy",
    0x05: "Dry Bones", 0x06: "Baby Mario", 0x07: "Luigi", 0x08: "Toad", 0x09: "Donkey Kong",
    0x0A: "Yoshi", 0x0B: "Wario", 0x0C: "Baby Luigi", 0x0D: "Toadette", 0x0E: "Koopa Troopa",
    0x0F: "Daisy", 0x10: "Peach", 0x11: "Birdo", 0x12: "Diddy Kong", 0x13: "King Boo",
    0x14: "Bowser Jr.", 0x15: "Dry Bowser", 0x16: "Funky Kong", 0x17: "Rosalina",
}


class SemJogo(Exception):
    """Dolphin fechado, ou aberto com outro jogo."""


def achar_dolphin():
    """Devolve (pid, caminho do arquivo de memória) do primeiro Dolphin encontrado."""
    for nome in os.listdir("/proc"):
        if not nome.isdigit():
            continue
        try:
            with open(f"/proc/{nome}/comm") as f:
                if f.read().strip() != "dolphin-emu":
                    continue
            for fd in os.listdir(f"/proc/{nome}/fd"):
                caminho = f"/proc/{nome}/fd/{fd}"
                try:
                    if os.readlink(caminho).startswith("/dev/shm/dolphin-emu."):
                        return int(nome), caminho
                except OSError:
                    pass
        except OSError:
            pass
    return None


class Memoria:
    def __init__(self):
        achado = achar_dolphin()
        if not achado:
            raise SemJogo("Dolphin não está aberto")
        self.pid, caminho = achado
        self.fd = os.open(caminho, os.O_RDONLY)
        if os.pread(self.fd, 6, 0) != ID_JOGO:
            ident = os.pread(self.fd, 6, 0)
            os.close(self.fd)
            raise SemJogo(f"jogo no Dolphin não é {ID_JOGO.decode()} ({ident!r})")

    def fechar(self):
        try:
            os.close(self.fd)
        except OSError:
            pass

    def viva(self):
        try:
            return os.pread(self.fd, 6, 0) == ID_JOGO and os.path.exists(f"/proc/{self.pid}")
        except OSError:
            return False

    @staticmethod
    def _desl(end):
        if MEM1_BASE <= end < MEM1_BASE + MEM1_TAM:
            return end - MEM1_BASE
        if MEM2_BASE <= end < MEM2_BASE + MEM2_TAM:
            return end - MEM2_BASE + MEM2_ARQ
        return None

    def bytes(self, end, n):
        d = self._desl(end)
        if d is None:
            raise ValueError(f"endereço inválido {end:#x}")
        return os.pread(self.fd, n, d)

    def u8(self, end):
        return self.bytes(end, 1)[0]

    def u16(self, end):
        return struct.unpack(">H", self.bytes(end, 2))[0]

    def u32(self, end):
        return struct.unpack(">I", self.bytes(end, 4))[0]

    def f32(self, end):
        return struct.unpack(">f", self.bytes(end, 4))[0]

    def vec3(self, end):
        return struct.unpack(">3f", self.bytes(end, 12))

    def ptr(self, end):
        """Lê um ponteiro; devolve 0 se não apontar para a RAM do jogo."""
        try:
            v = self.u32(end)
        except ValueError:
            return 0
        return v if self._desl(v) is not None else 0

    def cadeia(self, end, *desls):
        """[[end]+d0]+d1 ... devolve o endereço final (sem ler o último), ou 0."""
        p = self.ptr(end)
        for d in desls[:-1]:
            if not p:
                return 0
            p = self.ptr(p + d)
        return p + desls[-1] if p and desls else p


def ler_kmp(mem):
    """Lê o KMP da pista carregada: pontos de controle (largura da pista) e rota dos CPUs.

    Devolve None se não houver pista carregada. Coordenadas no plano (x, z) do jogo.
    """
    # CourseMap -> +0x0 (MapdataFileAccessor? cabeçalho) -> +0x0 arquivo cru "RKMD"
    base = 0
    cm = mem.ptr(P_KMP)
    if not cm:
        return None
    for d1 in (0x0, 0x4):
        p = mem.ptr(cm + d1)
        if not p:
            continue
        if mem.bytes(p, 4) == b"RKMD":
            base = p
            break
        for d2 in (0x0, 0x4, 0x8):
            q = mem.ptr(p + d2)
            if q and mem.bytes(q, 4) == b"RKMD":
                base = q
                break
        if base:
            break
    if not base:
        return None
    tam, nsec, tcab = struct.unpack(">IHH", mem.bytes(base + 4, 8))
    if not (0x10 < tam < 0x200000 and 0 < nsec < 32):
        return None
    dados = mem.bytes(base, tam)
    desls = struct.unpack(f">{nsec}I", dados[0x10:0x10 + 4 * nsec])
    secoes = {}
    for d in desls:
        o = tcab + d
        if o + 8 > len(dados):
            continue
        secoes[dados[o:o + 4].decode("ascii", "replace")] = (o + 8, struct.unpack(">H", dados[o + 4:o + 6])[0])

    def entradas(nome, tam_ent, fmt):
        if nome not in secoes:
            return []
        o, n = secoes[nome]
        return [struct.unpack_from(fmt, dados, o + i * tam_ent) for i in range(n)]

    ckpt = entradas("CKPT", 0x14, ">4f4B")       # x1 z1 x2 z2 respawn tipo ant prox
    ckph = entradas("CKPH", 0x10, ">2B6B6B2x")   # início, tamanho, ant[6], prox[6]
    enpt = entradas("ENPT", 0x14, ">4fHBB")      # x y z largura ...
    enph = entradas("ENPH", 0x10, ">2B6B6B2x")
    ktpt = entradas("KTPT", 0x1C, ">3f3fhH")     # posição, rotação, jogador

    def grupos(pontos, caminhos, conv):
        res = []
        for c in caminhos:
            ini, n = c[0], c[1]
            seg = [conv(pontos[i]) for i in range(ini, min(ini + n, len(pontos)))]
            prox = [x for x in c[8:14] if x != 0xFF and x < len(caminhos)]
            res.append({"pontos": seg, "prox": prox})
        return res

    return {
        "endereco": base,
        "checkpoints": grupos(ckpt, ckph, lambda c: (c[0], c[1], c[2], c[3], c[5])),
        "rota": grupos(enpt, enph, lambda e: (e[0], e[2], e[3])),
        "largada": [(k[0], k[2], k[4]) for k in ktpt],
    }


def ler_estado(mem):
    """Um retrato do estado da corrida. Sempre devolve um dicionário com 'estado'."""
    racedata = mem.ptr(P_RACEDATA)
    raceinfo = mem.ptr(P_RACEINFO)
    karts = mem.ptr(P_KARTS)
    if not (racedata and raceinfo and karts):
        return {"estado": "fora"}

    cen = racedata + 0x20                      # cenário da corrida em curso
    n = mem.u8(cen + 0x4)
    n_karts = mem.u8(karts + 0x24)
    if not (0 < n <= 12) or n_karts != n:
        return {"estado": "fora"}
    estagio = mem.u32(raceinfo + 0x28)
    pista = mem.u32(cen + 0xB48)
    voltas = mem.u8(cen + 0xB6D)
    eu = mem.u8(cen + 0xB64)                   # id do jogador da tela 0
    if eu >= n:
        eu = 0

    v_info = mem.ptr(raceinfo + 0xC)
    v_kart = mem.ptr(karts + 0x20)
    v_item = mem.ptr(P_ITENS) and mem.ptr(mem.ptr(P_ITENS) + 0x14)
    jogadores = []
    for i in range(n):
        j = {"id": i}
        cfg = cen + 0x8 + i * 0xF0
        j["veiculo"] = mem.u32(cfg + 0x8)
        j["personagem"] = mem.u32(cfg + 0xC)
        j["nome"] = PERSONAGENS.get(j["personagem"], f"#{j['personagem']}")
        j["tipo"] = mem.u32(cfg + 0x10)       # 0 humano, 1 CPU, 3 fantasma...
        info = mem.ptr(v_info + 4 * i) if v_info else 0
        if info:
            b = mem.bytes(info, 0x40)
            j["checkpoint"] = struct.unpack_from(">H", b, 0xA)[0]
            j["progresso"] = struct.unpack_from(">f", b, 0xC)[0]
            j["colocacao"] = b[0x20]
            j["volta"] = struct.unpack_from(">H", b, 0x24)[0]
            j["volta_max"] = b[0x26]
            j["flags"] = struct.unpack_from(">I", b, 0x38)[0]
            j["terminou"] = bool(j["flags"] & 0x2)
        k = mem.ptr(v_kart + 4 * i) if v_kart else 0
        dyn = 0
        if k:
            # KartObject(+0x0 acessor) -> +0x8 KartBody -> +0x90 KartPhysics -> +0x4 KartDynamics
            p = mem.ptr(k)
            p = p and mem.ptr(p + 0x8)
            p = p and mem.ptr(p + 0x90)
            dyn = p and mem.ptr(p + 0x4)
        if dyn:
            x, y, z = mem.vec3(dyn + 0x68)
            qx, qy, qz, qw = struct.unpack(">4f", mem.bytes(dyn + 0xF0, 16))
            # frente do kart = quaternion aplicado a (0, 0, 1), projetado no plano x-z
            fx = 2 * (qx * qz + qw * qy)
            fz = 1 - 2 * (qx * qx + qy * qy)
            if all(map(math.isfinite, (x, y, z, fx, fz))):
                j["pos"] = (x, y, z)
                j["frente"] = (fx, fz)
        if v_item:
            it = v_item + i * 0x248
            j["item"] = mem.u32(it + 0x8C)
            j["item_qtd"] = mem.u32(it + 0x90)
            j["item_nome"] = ITENS.get(j["item"]) if j["item_qtd"] else None
        jogadores.append(j)

    return {
        "estado": ESTAGIOS.get(estagio, "fora"),
        "estagio": estagio,
        "quadro": mem.u32(raceinfo + 0x20),
        "pista": pista,
        "pista_nome": PISTAS.get(pista, f"Pista {pista:#x}"),
        "voltas": voltas,
        "eu": eu,
        "jogadores": jogadores,
    }


def main():
    hz = 30.0
    if "--hz" in sys.argv:
        hz = float(sys.argv[sys.argv.index("--hz") + 1])
    uma = "--uma-vez" in sys.argv
    mem = None
    while True:
        try:
            if mem is None or not mem.viva():
                if mem:
                    mem.fechar()
                mem = Memoria()
            e = ler_estado(mem)
        except SemJogo as erro:
            mem, e = None, {"estado": "sem_jogo", "motivo": str(erro)}
        except (OSError, ValueError, struct.error) as erro:
            e = {"estado": "fora", "erro": str(erro)}
        print(json.dumps(e, ensure_ascii=False), flush=True)
        if uma:
            break
        time.sleep(1 / hz)


if __name__ == "__main__":
    main()
