#!/usr/bin/env bash
# Ensaio de conexão na nuvem: testes do receptor (inclui ConnectionTests), bench ocioso/carregado,
# testes JVM do emissor (inclui ReconnectTest) e APK debug.
# Requer .NET 8 SDK e Android SDK 36. Instalação usada (contêiner Linux):
#   curl -sSfL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0 --install-dir /root/tools/dotnet
#   commandlinetools-linux-11076708_latest.zip -> /root/tools/android-sdk/cmdline-tools/latest
#   sdkmanager "platforms;android-36" "build-tools;36.0.0" "platform-tools"
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
export PATH="${DOTNET_DIR:-/root/tools/dotnet}:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
export ANDROID_HOME="${ANDROID_HOME:-/root/tools/android-sdk}"
out="$root/tools/ensaio/resultados-paralela.txt"
{
  echo "# $(date -u +%FT%TZ) $(git -C "$root" rev-parse --short HEAD) $(nproc) vCPU"
  dotnet test "$root/pc-companion/Tests" 2>&1 | grep -E "Passed!|Failed!|^\s+Failed "
  dotnet build "$root/pc-companion/Bench" -c Release -v q >/dev/null
  dll="$root/pc-companion/Bench/bin/Release/net8.0/mobilepad-latency-bench.dll"
  for mode in "" "--load"; do for i in 1 2 3; do dotnet "$dll" --count 2000 $mode | tail -1 | sed "s/^/${mode:-idle} /"; done; done
} | tee "$out"
if [ "${SKIP_ANDROID:-0}" != 1 ]; then
  echo "sdk.dir=$ANDROID_HOME" > "$root/android/local.properties"
  (cd "$root/android" && bash ./gradlew --no-daemon -q testDebugUnitTest assembleDebug)
  echo "APK: $root/android/app/build/outputs/apk/debug/app-debug.apk" | tee -a "$out"
fi
