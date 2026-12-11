#!/bin/bash
# Bancada sem Hyprland e sem celular: Xvfb + janela de alvos + servidor_x11.py + celular_sim.py.
# Roda a matriz modo × rotação × escala, grava pc/resultado-nuvem.json e capturas em ../capturas/.
# Precisa de: Xvfb, python3 com python-xlib, av (PyAV) e Pillow.   Uso: pc/bancada_nuvem.sh [segundos por caso]
set -u
cd "$(dirname "$0")"
SEG=${1:-8}; DISP=:77; TMP=$(mktemp -d); CAP=../capturas; mkdir -p "$CAP"
export DISPLAY=$DISP
Xvfb $DISP -screen 0 1920x1080x24 -nolisten tcp >"$TMP/xvfb.log" 2>&1 & XVFB=$!
trap 'kill $ALVOS $XVFB 2>/dev/null; rm -rf "$TMP"' EXIT
sleep 1
python3 alvos.py --pos 100,60 --tamanho 1280x720 --json "$TMP/alvos.json" --log "$TMP/toques.jsonl" >"$TMP/alvos.log" 2>&1 & ALVOS=$!
sleep 1

# nome | opções do servidor | captura (vazio = não guardar)
CASOS=(
  "saida-r0|--modo saida --escala 0.6667|saida-r0"
  "saida-r90|--modo saida --rotacao 90 --escala 0.6667|"
  "saida-r180|--modo saida --rotacao 180 --escala 0.6667|"
  "saida-r270|--modo saida --rotacao 270 --escala 0.6667|"
  "janela-r0|--modo janela --janela mobilepad-alvos|janela-r0"
  "janela-r90|--modo janela --janela mobilepad-alvos --rotacao 90|janela-r90"
  "janela-r180|--modo janela --janela mobilepad-alvos --rotacao 180|"
  "janela-r270|--modo janela --janela mobilepad-alvos --rotacao 270|"
  "janela-r0-e0.5|--modo janela --janela mobilepad-alvos --escala 0.5|"
  "janela-r90-e0.5|--modo janela --janela mobilepad-alvos --rotacao 90 --escala 0.5|"
  "regiao-r0-e1.25|--modo regiao --janela mobilepad-alvos --regiao 120,40,960,600 --escala 1.25|regiao-r0-e1.25"
  "regiao-r90-e1.25|--modo regiao --janela mobilepad-alvos --regiao 120,40,960,600 --rotacao 90 --escala 1.25|"
  "regiao-r180-e1.25|--modo regiao --janela mobilepad-alvos --regiao 120,40,960,600 --rotacao 180 --escala 1.25|"
  "regiao-r270-e1.25|--modo regiao --janela mobilepad-alvos --regiao 120,40,960,600 --rotacao 270 --escala 1.25|regiao-r270-e1.25"
  "regiao-da-saida-r0-e0.8|--modo regiao --regiao 180,80,1100,660 --escala 0.8|"
)
for c in "${CASOS[@]}"; do
  IFS='|' read -r nome opcoes png <<<"$c"
  python3 servidor_x11.py $opcoes --origem-json "$TMP/origem.json" --saida "$TMP/srv-$nome.json" >"$TMP/srv-$nome.log" 2>&1 & SRV=$!
  sleep 0.8
  python3 celular_sim.py --caso "$nome" --alvos "$TMP/alvos.json" --log "$TMP/toques.jsonl" --origem "$TMP/origem.json" \
    --segundos "$SEG" --saida "$TMP/sim-$nome.json" ${png:+--png "$CAP/$png.png"} >/dev/null 2>"$TMP/sim-$nome.err" \
    || { echo "FALHOU: $nome"; cat "$TMP/sim-$nome.err"; }
  if [ "$nome" = janela-r0 ]; then   # reconexão: o mesmo servidor aceita o celular de novo
    sleep 0.5
    python3 celular_sim.py --caso janela-r0-reconexao --alvos "$TMP/alvos.json" --log "$TMP/toques.jsonl" --origem "$TMP/origem.json" \
      --segundos 4 --saida "$TMP/sim-janela-r0-reconexao.json" --png "$CAP/janela-r0-reconexao.png" >/dev/null 2>"$TMP/sim-reconexao.err" || echo "FALHOU: reconexão"
  fi
  kill -TERM $SRV; wait $SRV
  echo "caso $nome: ok"
done
ffmpeg -hide_banner -loglevel error -y -f x11grab -draw_mouse 0 -video_size 1920x1080 -i $DISP -frames:v 1 "$TMP/tela.png" \
  && python3 -c "from PIL import Image; im=Image.open('$TMP/tela.png'); im.thumbnail((960,960)); im.save('$CAP/tela-do-pc-xvfb.png', optimize=True)"

python3 - "$TMP" <<'PY'
import glob, json, os, platform, subprocess, sys, time, av, Xlib
tmp = sys.argv[1]; casos = []
for f in sorted(glob.glob(f'{tmp}/sim-*.json'), key=os.path.getmtime):
    r = json.load(open(f)); nome = r['caso']
    r['toques'].pop('lista', None)
    srv = f'{tmp}/srv-{nome}.json'
    if os.path.exists(srv):
        s = json.load(open(srv))
        r['servidor'] = {k: s[k] for k in ('quadros_por_s', 'mbit_s', 'total_ms', 'capturado_ate_codificado_ms', 'ida_volta_ms', 'leituras_invalidas', 'eventos_de_toque', 'dedos_ignorados')}
    casos.append(r)
cpu = next((l.split(':', 1)[1].strip() for l in open('/proc/cpuinfo') if l.startswith('model name')), '?')
xvfb = subprocess.run(['dpkg-query', '-W', '-f=${Version}', 'xvfb'], capture_output=True, text=True).stdout or '?'
out = {'data': time.strftime('%Y-%m-%d %H:%M UTC', time.gmtime()),
       'ambiente': {'cpu': cpu, 'nucleos': os.cpu_count(), 'python': platform.python_version(), 'pyav': av.__version__,
                    'ffmpeg_do_pyav': str(getattr(av, 'ffmpeg_version_info', '?')),
                    'python_xlib': Xlib.__version_string__, 'xvfb': xvfb,
                    'tela': '1920x1080x24 (Xvfb)', 'transporte': 'TCP loopback 127.0.0.1:47810'},
       'janela_de_alvos': json.load(open(f'{tmp}/alvos.json')), 'casos': casos}
json.dump(out, open('resultado-nuvem.json', 'w'), ensure_ascii=False, indent=1)
print('| caso | img | alvos certos | erro px máx | imagem confere | desenho→decod. med/p90/p99 ms | toque→clique med/p99 ms | qps | Mbit/s | 2 dedos: cliques |')
print('|---|---|---|---|---|---|---|---|---|---|')
for r in casos:
    t, d, o = r['toques'], r['desenho_ate_decodificado_ms'], r['origem']
    print(f"| {r['caso']} | {o['img_w']}x{o['img_h']} | {t['alvo_certo']}/{t['enviados']} | {t['erro_px_max']} | {r['imagem']['cinza_confere']}/{r['imagem']['alvos_visiveis']} | "
          f"{d['mediana']}/{d['p90']}/{d['p99']} | {t['toque_ate_clique_ms']['mediana']}/{t['toque_ate_clique_ms']['p99']} | {r['quadros_por_s']} | {r['mbit_s']} | "
          f"{r.get('dois_dedos', {}).get('cliques_registrados')} |")
PY
