#!/bin/bash
# Roda o servidor por 22 s, abre o app de teste no celular e mostra o resumo.
cd "$(dirname "$0")"
nohup python3 servidor.py --segundos 22 "$@" > servidor.log 2>&1 &
sleep 4.5; adb shell am start -n io.github.pedropasinn.mobilepad.telateste/.MainActivity >/dev/null 2>&1
wait
python3 - <<'PY'
import json
t = open('servidor.log').read()
i = t.rfind('\n{\n'); r, _ = json.JSONDecoder().raw_decode(t[i+1:])
print({k: ((v['mediana'], v['p99']) if isinstance(v, dict) else v) for k, v in r.items()
       if k in ('quadros_por_s', 'mbit_s', 'total_ms', 'capturado_ate_codificado_ms', 'decodificacao_ms', 'ida_volta_cabo_ms', 'pedacos_orfaos')})
PY
