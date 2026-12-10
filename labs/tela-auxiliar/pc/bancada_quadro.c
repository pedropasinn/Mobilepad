// Bancada do caminho de vídeo sem compositor: lê quadros crus XRGB8888 (W×H) da entrada, faz o
// mesmo que captura.c depois da captura (recorte e rotação de quadro.h, sws_scale para I420,
// libx264 com os mesmos parâmetros) e escreve o H.264 (Annex B) na saída.
// Uso: bancada_quadro W H X,Y,LxA graus < quadros.raw > video.h264
// stderr: uma linha JSON com o tamanho de saída e os tempos por quadro, em microssegundos:
//   {"saida":[L,A],"recorte":[x,y,l,a],"rotacao":g,"us":[[recorte_rotacao,sws,x264],...]}
// Compilar: gcc -O2 -o bancada_quadro bancada_quadro.c $(pkg-config --cflags --libs x264 libswscale libavutil)
#define _GNU_SOURCE
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>
#include <stdint.h>
#include <x264.h>
#include <libswscale/swscale.h>
#include "quadro.h"

static double agora_us(void) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); return t.tv_sec * 1e6 + t.tv_nsec / 1e3; }
static int ler(void *p, size_t n) { size_t off = 0; while (off < n) { ssize_t k = read(0, (char *)p + off, n - off); if (k <= 0) return 0; off += k; } return 1; }

int main(int argc, char **argv) {
    if (argc < 5) { fprintf(stderr, "uso: bancada_quadro W H X,Y,LxA graus\n"); return 2; }
    unsigned W = atoi(argv[1]), H = atoi(argv[2]);
    quadro_recorte rec = { 0, 0, 0, 0 };
    if (sscanf(argv[3], "%u,%u,%ux%u", &rec.x, &rec.y, &rec.l, &rec.a) != 4) { fprintf(stderr, "recorte invalido\n"); return 2; }
    int rot = quadro_rotacao(atoi(argv[4]));
    if (rot < 0 || !quadro_ajustar(W, H, &rec)) { fprintf(stderr, "rotacao ou recorte invalido\n"); return 2; }
    unsigned LS, AS; quadro_saida(&rec, rot, &LS, &AS);
    uint8_t *q = malloc((size_t)W * H * 4), *girado = malloc((size_t)LS * AS * 4);
    x264_param_t par; x264_param_default_preset(&par, "ultrafast", "zerolatency");   // como captura.c
    par.i_csp = X264_CSP_I420; par.i_width = LS; par.i_height = AS; par.i_fps_num = 60; par.i_fps_den = 1;
    par.i_keyint_max = 120; par.b_repeat_headers = 1; par.b_annexb = 1;
    par.rc.i_rc_method = X264_RC_CRF; par.rc.f_rf_constant = 23; par.i_log_level = X264_LOG_WARNING;
    x264_param_apply_profile(&par, "baseline");
    x264_t *enc = x264_encoder_open(&par); x264_picture_t pic; x264_picture_alloc(&pic, X264_CSP_I420, LS, AS);
    struct SwsContext *sws = sws_getContext(LS, AS, AV_PIX_FMT_BGR0, LS, AS, AV_PIX_FMT_YUV420P, SWS_POINT, NULL, NULL, NULL);
    if (!enc || !sws || !q || !girado) { fprintf(stderr, "codificador nao abriu\n"); return 1; }
    fprintf(stderr, "{\"saida\":[%u,%u],\"recorte\":[%u,%u,%u,%u],\"rotacao\":%d,\"us\":[", LS, AS, rec.x, rec.y, rec.l, rec.a, rot);
    int64_t pts = 0;
    while (ler(q, (size_t)W * H * 4)) {
        double t0 = agora_us();
        const uint8_t *src[1]; int stride[1];
        if (rot) { quadro_recortar_girar(q, W * 4, &rec, rot, girado, LS * 4); src[0] = girado; stride[0] = (int)LS * 4; }
        else { src[0] = q + (size_t)rec.y * W * 4 + (size_t)rec.x * 4; stride[0] = (int)W * 4; }
        double t1 = agora_us();
        sws_scale(sws, src, stride, 0, AS, pic.img.plane, pic.img.i_stride);
        double t2 = agora_us();
        pic.i_pts = pts++;
        x264_nal_t *nal; int nn; x264_picture_t saida;
        int tam = x264_encoder_encode(enc, &nal, &nn, &pic, &saida);
        double t3 = agora_us();
        if (tam > 0 && fwrite(nal[0].p_payload, 1, tam, stdout) != (size_t)tam) return 1;
        fprintf(stderr, "%s[%.1f,%.1f,%.1f]", pts > 1 ? "," : "", t1 - t0, t2 - t1, t3 - t2);
    }
    while (x264_encoder_delayed_frames(enc) > 0) {
        x264_nal_t *nal; int nn; x264_picture_t saida;
        int tam = x264_encoder_encode(enc, &nal, &nn, NULL, &saida);
        if (tam > 0) fwrite(nal[0].p_payload, 1, tam, stdout);
    }
    fprintf(stderr, "]}\n");
    return 0;
}
