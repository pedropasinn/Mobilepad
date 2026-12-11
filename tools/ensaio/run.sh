#!/usr/bin/env bash
# Ensaio reproduzível do receptor Mobilepad (soak + latência), sem telefone, ADB ou ViGEm.
# Não instala nada: só chama o dotnet (8.x). Use DOTNET=/caminho/dotnet se não estiver no PATH.
#
#   tools/ensaio/run.sh [--strict] [--cenarios 1,3,5]
#
# Grava ensaio.json, ensaio.md, saida.txt e build.log em tools/ensaio/resultados/<data-hora>/
# (ou em $OUT). Código de saída: o do ensaio (com --strict, 1 se algum cenário FALHOU; 2 se não compilou).
set -euo pipefail

ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
DOTNET=${DOTNET:-dotnet}
STAMP=$(date -u +%Y%m%d-%H%M%SZ)
OUT=${OUT:-$ROOT/tools/ensaio/resultados/$STAMP}
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

mkdir -p "$OUT"
REV=$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || echo "sem-git")
if [ -n "$(git -C "$ROOT" status --porcelain -- pc-companion/Core 2>/dev/null || true)" ]; then REV="$REV+Core-modificado"; fi

echo "Compilando pc-companion/Bench (Release)... log em $OUT/build.log"
if ! "$DOTNET" build -c Release "$ROOT/pc-companion/Bench" -nologo > "$OUT/build.log" 2>&1; then
  tail -20 "$OUT/build.log"
  echo "Falha na compilação: veja $OUT/build.log" >&2
  exit 2
fi

set +e
"$DOTNET" run -c Release --no-build --project "$ROOT/pc-companion/Bench" -- \
  --soak --out "$OUT" --rotulo "$REV" "$@" 2>&1 | tee "$OUT/saida.txt"
code=${PIPESTATUS[0]}
set -e
echo "Resultados em $OUT"
exit "$code"
