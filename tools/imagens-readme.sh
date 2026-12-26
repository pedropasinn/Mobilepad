#!/bin/sh
# Refaz as telas do app em docs/images a partir do código (ReadmeCapturas.kt). Precisa do JDK 17+ e do ImageMagick.
set -e
cd "$(dirname "$0")/.."
(cd android && sh gradlew -Pcapturas :app:recordPaparazziDebug --tests '*ReadmeCapturas*' --console=plain -q)
for f in android/app/src/test/snapshots/images/*ReadmeCapturas_*.png; do
  nome=$(basename "$f" .png | sed 's/.*ReadmeCapturas_//; s/_/-/g')
  magick "$f" -resize 1560x -strip -define png:compression-level=9 "docs/images/$nome.png"
  rm "$f"
done
