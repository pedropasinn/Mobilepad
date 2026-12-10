#!/usr/bin/env python3
"""Protótipo da tela auxiliar do Mobilepad (lado do PC, Linux/Hyprland).

Cria um monitor virtual, captura-o, codifica em H.264 e envia ao celular pelo cabo
(adb reverse). Recebe de volta os toques (injetados por uinput nesse monitor) e o
eco do código de barras de cada quadro decodificado, com o qual mede o atraso.

Uso: servidor.py [--segundos N] [--saida resultado.json] [--diag]
"""
import argparse, collections, fcntl, json, os, select, signal, socket, struct, subprocess, sys, threading, time

AQUI = os.path.dirname(os.path.abspath(__file__))
MON, FPS, PORTA = 'mp-aux', 60, 47810
W, H = 1280, 720   # trocados por --tamanho

def sh(*a, **k): return subprocess.run(a, capture_output=True, text=True, **k)
def hypr_eval(lua): return sh('hyprctl', 'eval', lua).stdout.strip()

# ---------- toque virtual (uinput) ----------
class Toque:
    MAXV = 32767
    def __init__(self):
        self.fd = fd = os.open('/dev/uinput', os.O_WRONLY | os.O_NONBLOCK)
        for ev in (1, 3): fcntl.ioctl(fd, 0x40045564, ev)
        fcntl.ioctl(fd, 0x40045565, 0x14a); fcntl.ioctl(fd, 0x4004556e, 1)
        def absx(code, mn, mx, res=0):
            fcntl.ioctl(fd, 0x40045567, code)
            fcntl.ioctl(fd, 0x401c5504, struct.pack('HHiiiiii', code, 0, 0, mn, mx, 0, 0, res))
        for c in (0, 1, 0x35, 0x36): absx(c, 0, self.MAXV, 100)
        absx(0x2f, 0, 9); absx(0x39, 0, 65535)
        fcntl.ioctl(fd, 0x405c5503, struct.pack('HHHH80sI', 0x06, 0x4d50, 0x0001, 1, b'Mobilepad Touch', 0))
        fcntl.ioctl(fd, 0x5501)
        self.ativos, self.tid = {}, 0
    def ev(self, t, c, v): os.write(self.fd, struct.pack('qqHHi', 0, 0, t, c, v))
    def aplicar(self, pontos):
        """pontos: {id: (x, y)} com x, y de 0 a 1 — estado completo dos dedos."""
        for i in [i for i in self.ativos if i not in pontos]:
            self.ev(3, 0x2f, i); self.ev(3, 0x39, -1); del self.ativos[i]
        for i, (x, y) in pontos.items():
            if i > 9: continue
            self.ev(3, 0x2f, i)
            if i not in self.ativos:
                self.tid = (self.tid + 1) % 65535; self.ev(3, 0x39, self.tid)
            self.ev(3, 0x35, int(x * self.MAXV)); self.ev(3, 0x36, int(y * self.MAXV)); self.ativos[i] = (x, y)
        self.ev(1, 0x14a, 1 if self.ativos else 0); self.ev(0, 0, 0)
    def fechar(self):
        try: fcntl.ioctl(self.fd, 0x5502); os.close(self.fd)
        except OSError: pass

def janela_ativa():
    try: return json.loads(sh('hyprctl', 'activewindow', '-j').stdout or '{}').get('address')
    except ValueError: return None

def donos_da_porta(porta):
    """PIDs que escutam em porta TCP (ss -ltnp), sem este processo."""
    import re
    o = sh('ss', '-ltnpH', f'sport = :{porta}').stdout
    return {int(p) for p in re.findall(r'pid=(\d+)', o)} - {os.getpid()}

def e_servidor(pid):
    try: cmd = open(f'/proc/{pid}/cmdline', 'rb').read().split(b'\0')
    except OSError: return False
    return any(c.endswith(b'servidor.py') for c in cmd)

def liberar_porta(porta, espera=8.0):
    """Uma sessão anterior que não terminou ainda segura a porta (e o monitor virtual): pede que
    pare e, se não parar, encerra à força. Só mexe em outro servidor.py; devolve se a porta ficou livre."""
    antigos = {p for p in donos_da_porta(porta) if e_servidor(p)}
    for pid in antigos:
        print('sessão anterior ainda aberta (pid', pid, '): encerrando', flush=True)
        try: os.kill(pid, signal.SIGINT)
        except OSError: pass
    limite = time.monotonic() + espera
    while antigos and time.monotonic() < limite:
        antigos = {p for p in antigos if os.path.exists(f'/proc/{p}')}
        time.sleep(0.2)
    for pid in antigos:
        try: os.kill(pid, signal.SIGKILL)
        except OSError: pass
    if antigos:
        time.sleep(0.5); sh('hyprctl', 'output', 'remove', MON)
    outros = donos_da_porta(porta)
    if outros: print('porta', porta, 'ocupada por outro programa (pid', sorted(outros), ')', flush=True)
    return not outros

def janela_principal(info, tinha, aux, antes):
    """Entre as janelas que o programa abriu (as de info que não estavam em tinha), a principal:
    a que não foi para o monitor virtual (aux). Devolve (endereço ou None, pôr em tela cheia?):
    lançado da biblioteca de jogos (ES-DE), o jogo precisa cobri-la, senão ela fica por cima."""
    novas = sorted(e for e in info if e not in tinha and e != aux)
    if not novas: return None, False
    p = novas[0]
    return p, info.get(antes, {}).get('class') == 'es-de' and not info[p].get('fullscreen')

def pct(v, p):
    if not v: return None
    s = sorted(v); return round(s[min(len(s) - 1, int(len(s) * p / 100))], 2)
def resumo(v): return {'n': len(v), 'mediana': pct(v, 50), 'p90': pct(v, 90), 'p99': pct(v, 99), 'pior': round(max(v), 2) if v else None}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--segundos', type=float, default=0)
    ap.add_argument('--saida', default=''); ap.add_argument('--sem-janela', action='store_true'); ap.add_argument('--diag', action='store_true'); ap.add_argument('--hz', type=int, default=60)
    ap.add_argument('--janela', default='', help='expressão regular do título da janela que vai para o monitor virtual (padrão: a primeira que abrir)')
    ap.add_argument('--app', default='', help='programa a abrir em tela cheia no monitor virtual (em vez da janela de teste)')
    ap.add_argument('--rede', default='', help='aceitar o celular também pela rede: endereços IP e/ou MAC do celular, separados por vírgula; sem isto, só pelo cabo')
    ap.add_argument('--recorte-topo', type=int, default=0, help='linhas no alto do monitor virtual que ficam fora da imagem (ex.: a barra de menu do programa); o monitor fica essa altura maior que --tamanho')
    ap.add_argument('--tamanho', default='1280x720', help='tamanho do monitor virtual, por exemplo 960x720 para telas 4:3')
    a = ap.parse_args()
    global W, H
    W, H = (int(v) for v in a.tamanho.lower().split('x'))
    TOPO = max(0, a.recorte_topo); HM = H + TOPO   # altura do monitor virtual
    procs, toque, parar, aux_janela = [], None, threading.Event(), None
    captura = {'p': None}
    def pedir_parada(*_):
        parar.set()
        # com a imagem parada o laço de envio fica bloqueado na leitura da captura: matá-la o solta
        if captura['p']:
            try: captura['p'].kill()
            except OSError: pass
    for sinal in (signal.SIGTERM, signal.SIGINT, signal.SIGHUP): signal.signal(sinal, pedir_parada)
    jan = lambda: collections.deque(maxlen=3600)   # janela deslizante: sessão longa não acumula nem engasga
    med = {'total': jan(), 'ida_volta': jan(), 'decod': jan(), 'codif': jan(), 'bytes': 0, 'quadros': 0, 'toques': 0, 'foco_devolvido': 0, 'invalidos': 0, 'orfaos': 0, 't0': None}
    if not liberar_porta(PORTA): return 1
    try:
        # janela que tinha o foco: criar o monitor e abrir a janela de teste levam foco e cursor embora
        antes = json.loads(sh('hyprctl', 'activewindow', '-j').stdout or '{}').get('address')
        cur = sh('hyprctl', 'cursorpos').stdout.strip().replace(' ', '')
        # monitor virtual
        sh('hyprctl', 'output', 'create', 'headless', MON); time.sleep(0.5)
        print('monitor:', hypr_eval(f'hl.monitor({{ output = "{MON}", mode = "{W}x{HM}@{a.hz}", position = "4000x0", scale = 1 }})'), flush=True)
        time.sleep(0.8)
        mons = {m['name']: m for m in json.loads(sh('hyprctl', 'monitors', '-j').stdout)}
        if MON not in mons or (mons[MON]['width'], mons[MON]['height']) != (W, HM):
            print('monitor virtual não ficou em', W, H, ':', mons.get(MON, {}).get('width'), mons.get(MON, {}).get('height')); return 1
        # toque virtual amarrado ao monitor
        toque = Toque(); time.sleep(0.8)
        print('toque:', hypr_eval(f'hl.device({{ name = "mobilepad-touch", output = "{MON}" }})'), flush=True)
        if not a.sem_janela and not a.app:
            procs.append(subprocess.Popen([sys.executable, os.path.join(AQUI, 'padrao.py'), MON], stderr=open(os.path.join(AQUI, 'padrao.err'), 'w')))
            time.sleep(1.5)
        if a.app:
            import shlex
            import re
            clientes = lambda: {c['address']: c['title'] for c in json.loads(sh('hyprctl', 'clients', '-j').stdout)}
            tinha = set(clientes())
            procs.append(subprocess.Popen(shlex.split(a.app), stdout=open(os.path.join(AQUI, 'app.log'), 'w'), stderr=subprocess.STDOUT, start_new_session=True))
            nova, limite = None, time.monotonic() + 25
            while not nova and time.monotonic() < limite:
                time.sleep(0.4); atuais = clientes()
                d = [e for e, t in atuais.items() if e not in tinha and (not a.janela or re.search(a.janela, t))]
                if d: nova = sorted(d)[0]
            print('janelas novas:', {e: t for e, t in clientes().items() if e not in tinha}, flush=True)
            ws = [m['activeWorkspace']['id'] for m in json.loads(sh('hyprctl', 'monitors', '-j').stdout) if m['name'] == MON][0]
            if nova:
                hypr_eval(f"hl.dispatch(hl.dsp.window.move({{ workspace = '{ws}', window = 'address:{nova}', follow = false }}))"); time.sleep(0.4)
                hypr_eval(f"hl.dispatch(hl.dsp.window.fullscreen({{ window = 'address:{nova}' }}))"); time.sleep(0.4)
            print('programa no monitor virtual:', nova, 'workspace', ws, flush=True)
            aux_janela = nova
            # A janela principal do programa (a do jogo) fica com o foco. Devolver o foco a quem
            # lançou deixava a biblioteca de jogos, já escurecida, por cima do emulador.
            info = {c['address']: c for c in json.loads(sh('hyprctl', 'clients', '-j').stdout)}
            p, tela_cheia = janela_principal(info, tinha, nova, antes)
            if p:
                if tela_cheia:
                    hypr_eval(f"hl.dispatch(hl.dsp.window.fullscreen({{ window = 'address:{p}' }}))"); time.sleep(0.4)
                print('foco no programa:', p, hypr_eval(f'hl.dispatch(hl.dsp.focus({{ window = "address:{p}" }}))'), flush=True)
                antes = None
        if antes:
            print('foco de volta:', hypr_eval(f'hl.dispatch(hl.dsp.focus({{ window = "address:{antes}" }}))'), flush=True)
            x, y = cur.split(','); print('cursor de volta:', hypr_eval(f'hl.dispatch(hl.dsp.cursor.move({{ x = {x}, y = {y} }}))'), flush=True)
        if a.diag:  # só captura: lê o código de barras direto dos pixels capturados
            cap = subprocess.Popen([os.path.join(AQUI, 'captura'), MON], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL); procs.append(cap)
            fcntl.fcntl(cap.stdout.fileno(), 1031, 1 << 20)
            atrasos, inter, t_ant, fim_d = [], [], None, time.monotonic() + 6
            while time.monotonic() < fim_d:
                q = cap.stdout.read(W * H * 4); agora = time.monotonic()
                if len(q) < W * H * 4: break
                v = [q[(24 * W + k * 58 + 29) * 4 + 1] for k in range(22)]
                bits = 0
                for x in v: bits = (bits << 1) | (1 if x > 127 else 0)
                ms = (bits >> 5) & 0xFFFF
                atrasos.append(((int(agora * 1000) & 0xFFFF) - ms) & 0xFFFF)
                if t_ant: inter.append((agora - t_ant) * 1000)
                t_ant = agora
            print('DIAG desenho->capturado (ms):', resumo(atrasos), '| intervalo entre quadros (ms):', resumo(inter), flush=True)
            return 0
        rv = sh('adb', 'reverse', f'tcp:{PORTA}', f'tcp:{PORTA}')
        print('adb reverse:', 'ok' if rv.returncode == 0 else 'falhou (sem cabo?): ' + rv.stderr.strip(), flush=True)
        srv = socket.socket(); srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        itens = {x.strip().lower() for x in a.rede.split(',') if x.strip()}
        permitidos = {'127.0.0.1'} | {x for x in itens if x.count(':') != 5}
        macs = {x for x in itens if x.count(':') == 5}
        def e_conhecido(ip):
            """O endereço pertence a um aparelho conhecido? (o celular muda de IP no Wi-Fi, mas não de MAC nessa rede)"""
            o = sh('ip', 'neigh', 'show', ip).stdout.lower().split()
            return 'lladdr' in o and o[o.index('lladdr') + 1] in macs
        srv.bind(('0.0.0.0' if a.rede else '127.0.0.1', PORTA)); srv.listen(1); srv.settimeout(0.5)
        print('aguardando o celular na porta', PORTA, flush=True)
        fim = time.monotonic() + a.segundos if a.segundos else None
        while not parar.is_set() and not (fim and time.monotonic() > fim):
            try: cli, quem = srv.accept()
            except socket.timeout: continue
            if quem[0] not in permitidos and not (macs and e_conhecido(quem[0])):
                print('recusado (endereço fora da lista):', quem[0], flush=True); cli.close(); continue
            cli.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1); cli.settimeout(None)
            print('celular conectado', '(cabo)' if quem[0].startswith('127.') else '(rede, %s)' % quem[0], flush=True)
            cap = subprocess.Popen([os.path.join(AQUI, 'captura'), MON, '-x264', str(TOPO)], stdout=subprocess.PIPE, stderr=open(os.path.join(AQUI, 'captura.err'), 'w'))
            captura['p'] = cap
            enviados, foco = {}, {'de': antes}
            vivo = threading.Event(); vivo.set()
            trava = threading.Lock()   # vídeo e batimento escrevem no mesmo socket
            def batimento(cli=cli, vivo=vivo, trava=trava, cap=cap):
                # com a imagem parada nada trafega: o batimento deixa o celular perceber um PC que sumiu,
                # e a falha no envio deixa o PC perceber um celular que sumiu; também faz valer --segundos
                while vivo.is_set() and not parar.is_set():
                    time.sleep(2)
                    if fim and time.monotonic() > fim: cap.kill(); return
                    try:
                        with trava: cli.sendall(struct.pack('>IBI', 5, ord('K'), 0))
                    except OSError: cap.kill(); return
            def leitor(cli=cli, vivo=vivo, cap=cap, enviados=enviados, foco=foco):
                try:
                    f = cli.makefile('rb')
                    while True:
                        tipo = f.read(1)
                        if not tipo: break
                        agora = time.monotonic()
                        if tipo == b'A':
                            seq, = struct.unpack('>I', f.read(4))
                            t = enviados.pop(seq, None)
                            if t: med['ida_volta'].append((agora - t) * 1000)
                        elif tipo == b'E':
                            bits, dec = struct.unpack('>II', f.read(8))
                            ms = (bits >> 5) & 0xFFFF; soma = (bits >> 1) & 0xF
                            ok = (bits >> 21) & 1 == 1 and bits & 1 == 0 and soma == sum((ms >> s) & 0xF for s in (0, 4, 8, 12)) & 0xF
                            atraso = ((int(agora * 1000) & 0xFFFF) - ms) & 0xFFFF
                            if ok and atraso < 3000:
                                med['total'].append(atraso); med['decod'].append(dec / 1000)
                            else: med['invalidos'] += 1
                        elif tipo == b'T':
                            n = f.read(1)[0]; pts = {}
                            for _ in range(n):
                                i, x, y = struct.unpack('>BHH', f.read(5)); pts[i] = (x / 65535, (TOPO + y / 65535 * H) / HM)
                            # um toque dá o foco do teclado à janela tocada: lembra onde ele estava quando o
                            # primeiro dedo desce e devolve quando o último sobe (devolver antes cancela o toque)
                            if pts and not toque.ativos:
                                at = janela_ativa()
                                if at and at != aux_janela: foco['de'] = at
                            # um toque mais curto que um quadro do jogo pode passar sem ser lido: segura 40 ms
                            if pts and not toque.ativos: foco['desceu'] = time.monotonic()
                            if not pts and toque.ativos: time.sleep(max(0.0, 0.04 - (time.monotonic() - foco.get('desceu', 0))))
                            toque.aplicar(pts); med['toques'] += 1
                            if not pts and aux_janela and foco.get('de'):
                                time.sleep(0.03)
                                if janela_ativa() == aux_janela:
                                    hypr_eval(f'hl.dispatch(hl.dsp.focus({{ window = "address:{foco["de"]}" }}))'); med['foco_devolvido'] += 1
                except (OSError, struct.error, IndexError): pass
                vivo.clear()
                toque.aplicar({})   # nenhum dedo fica preso na tela
                cap.kill()          # solta o laço de envio mesmo com a imagem parada
            threading.Thread(target=leitor, daemon=True).start()
            cli.sendall(struct.pack('>IBI', 5, ord('H'), (W << 16) | H))   # tamanho da imagem
            threading.Thread(target=batimento, daemon=True).start()
            seq = 0; med['t0'] = time.monotonic(); ultimo = time.monotonic()
            try:
                while vivo.is_set() and not parar.is_set() and not (fim and time.monotonic() > fim):
                    cab = cap.stdout.read(12)
                    if len(cab) < 12: break
                    tam, t_cap = struct.unpack('>IQ', cab); au = cap.stdout.read(tam)
                    seq += 1; agora = time.monotonic(); enviados[seq] = agora
                    med['codif'].append((agora - t_cap / 1e9) * 1000)
                    with trava: cli.sendall(struct.pack('>IBI', len(au) + 5, ord('V'), seq) + au)
                    med['bytes'] += len(au); med['quadros'] += 1
                    if agora - ultimo > 2:
                        ultimo = agora; dt = ultimo - med['t0']
                        print(f"{dt:5.0f}s quadros={med['quadros']} ({med['quadros']/dt:.0f}/s) {med['bytes']*8/dt/1e6:.1f} Mbit/s  total med={pct(med['total'],50)} p99={pct(med['total'],99)} ms  codif={pct(med['codif'],50)} ida_volta={pct(med['ida_volta'],50)}  decod={pct(med['decod'],50)}  toques={med['toques']} invalidos={med['invalidos']}", flush=True)
            except OSError as e: print('conexão caiu:', e, flush=True)
            vivo.clear()
            try: cli.shutdown(socket.SHUT_RDWR)   # o close sozinho não fecha enquanto o leitor segura o arquivo
            except OSError: pass
            cli.close(); cap.kill(); cap.wait(); captura['p'] = None
            # o app fecha a conexão ao sair do controle ou trocar de layout: a sessão continua e espera a volta
            print('celular desconectado; aguardando de novo', flush=True)
    finally:
        dt = (time.monotonic() - med['t0']) if med['t0'] else 0
        r = {'hz': a.hz, 'resolucao': f'{W}x{H}', 'segundos': round(dt, 1), 'quadros': med['quadros'],
             'quadros_por_s': round(med['quadros'] / dt, 1) if dt else 0, 'mbit_s': round(med['bytes'] * 8 / dt / 1e6, 2) if dt else 0,
             'total_ms': resumo(med['total']), 'capturado_ate_codificado_ms': resumo(med['codif']), 'ida_volta_cabo_ms': resumo(med['ida_volta']), 'decodificacao_ms': resumo(med['decod']),
             'eventos_de_toque': med['toques'], 'foco_devolvido': med['foco_devolvido'], 'leituras_invalidas': med['invalidos'], 'pedacos_orfaos': med['orfaos']}
        print(json.dumps(r, ensure_ascii=False, indent=1), flush=True)
        if a.saida: json.dump(r, open(a.saida, 'w'), ensure_ascii=False, indent=1)
        for p in procs + [c for c in (captura['p'],) if c]:
            try:
                if p.pid == os.getpgid(p.pid): os.killpg(p.pid, signal.SIGKILL)
                else: p.kill()
            except OSError: pass
        if toque: toque.fechar()
        sh('adb', 'reverse', '--remove', f'tcp:{PORTA}')
        sh('hyprctl', 'output', 'remove', MON)
    return 0

if __name__ == '__main__': sys.exit(main())
