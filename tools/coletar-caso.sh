#!/bin/bash
# Junta, com a mesma marca de tempo, o que é preciso para analisar uma sessão com vários controles.
# Uso: tools/coletar-caso.sh inicio   (antes de jogar: começa btmon e logcat de cada celular)
#      tools/coletar-caso.sh fim      (depois: para tudo e copia companion, sistema e dispositivos)
# Saída em _private/coleta-<data>/ (fora do git: tem nomes, MACs e números de série).
set -u
R="$(cd "$(dirname "$0")/.." && pwd)"
D="$R/_private/coleta-$(date +%Y-%m-%d)"
mkdir -p "$D"
case "${1:-}" in
  inicio)
    date '+%Y-%m-%d %H:%M:%S' > "$D/inicio.txt"
    cat /proc/bus/input/devices > "$D/dispositivos-inicio.txt"
    "$HOME/.local/share/mobilepad/mobilepad-companion" --doctor > "$D/doctor-inicio.txt" 2>&1
    for S in $(adb devices | awk 'NR>1 && $2=="device" {print $1}'); do
      adb -s "$S" logcat -c
      nohup adb -s "$S" logcat -v threadtime > "$D/logcat-$S.txt" 2>&1 &
      echo $! >> "$D/pids"
      adb -s "$S" shell dumpsys package io.github.pedropasinn.mobilepad.dev | grep -m1 versionName > "$D/versao-app-$S.txt"
    done
    if command -v btmon >/dev/null; then
      echo "btmon precisa de administrador: rode em outro terminal  sudo btmon -w $D/btmon.snoop"
    fi
    echo "Coletando em $D" ;;
  fim)
    [ -f "$D/pids" ] && { while read -r p; do kill "$p" 2>/dev/null; done < "$D/pids"; rm -f "$D/pids"; }
    cat /proc/bus/input/devices > "$D/dispositivos-fim.txt"
    "$HOME/.local/share/mobilepad/mobilepad-companion" --doctor > "$D/doctor-fim.txt" 2>&1
    cp "$HOME/.local/state/mobilepad/companion.log" "$D/" 2>/dev/null
    journalctl --since "$(cat "$D/inicio.txt" 2>/dev/null || echo '-2h')" -o short-iso > "$D/sistema.txt" 2>/dev/null
    cp "$HOME/.local/share/dolphin-emu/Logs/dolphin.log" "$D/" 2>/dev/null
    echo "Pronto: $D" ;;
  *) sed -n '2,5p' "$0"; exit 1 ;;
esac
