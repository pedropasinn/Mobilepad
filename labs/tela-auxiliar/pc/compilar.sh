#!/bin/bash
# Compila o capturador (precisa de wayland, wayland-protocols, x264 e ffmpeg/libswscale).
cd "$(dirname "$0")"; P=/usr/share/wayland-protocols/staging
for x in ext-image-capture-source:capture-source ext-image-copy-capture:copy-capture ext-foreign-toplevel-list:foreign-toplevel; do
  wayland-scanner client-header $P/${x%%:*}/${x%%:*}-v1.xml ${x##*:}.h; wayland-scanner private-code $P/${x%%:*}/${x%%:*}-v1.xml ${x##*:}.c
done
gcc -O2 -o captura captura.c capture-source.c copy-capture.c foreign-toplevel.c $(pkg-config --cflags --libs wayland-client x264 libswscale libavutil)
