// Captura um monitor do compositor Wayland (ext-image-copy-capture-v1) e escreve
// quadros crus (XRGB8888, 4 bytes por pixel) em stdout, um por quadro novo.
// Uso: captura <monitor>          quadros crus em stdout (stderr: "tamanho WxH formato F")
//      captura <monitor> -t       idem, com o instante de cada quadro em stderr
//      captura <monitor> -x264    codifica em H.264 no próprio processo; stdout recebe
//                                 [u32 tamanho][u64 instante da captura, ns][unidade de acesso]
//      captura <monitor> -x264 N  idem, sem as N linhas de cima (forma antiga, ainda aceita)
//      captura <monitor> -x264 [-r X,Y,LxA] [-g 0|90|180|270]
//                                 idem, só o retângulo X,Y,LxA do monitor, girado no sentido
//                                 horário (quadro.h); stderr diz "saida LxA" já girado
#define _GNU_SOURCE
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>
#include <sys/mman.h>
#include <time.h>
#include <fcntl.h>
#include <stdint.h>
#include <x264.h>
#include <libswscale/swscale.h>
#include <wayland-client.h>
#include "capture-source.h"
#include "copy-capture.h"
#include "quadro.h"

static struct wl_shm *shm;
static struct ext_output_image_capture_source_manager_v1 *src_mgr;
static struct ext_image_copy_capture_manager_v1 *cap_mgr;
struct out { struct wl_output *o; char name[64]; struct out *next; };
static struct out *outs;
static uint32_t W, H, FMT; static int have_fmt, constraints_done, stopped;
static struct wl_buffer *buffer; static void *pixels; static size_t size;
static int frame_state; // 0 esperando, 1 pronto, 2 falhou

static void o_geometry(void *d, struct wl_output *o, int32_t x, int32_t y, int32_t pw, int32_t ph, int32_t sp, const char *mk, const char *md, int32_t tr) {}
static void o_mode(void *d, struct wl_output *o, uint32_t f, int32_t w, int32_t h, int32_t r) {}
static void o_done(void *d, struct wl_output *o) {}
static void o_scale(void *d, struct wl_output *o, int32_t s) {}
static void o_name(void *d, struct wl_output *o, const char *n) { snprintf(((struct out *)d)->name, 64, "%s", n); }
static void o_desc(void *d, struct wl_output *o, const char *n) {}
static const struct wl_output_listener out_l = { o_geometry, o_mode, o_done, o_scale, o_name, o_desc };

static void reg_global(void *d, struct wl_registry *r, uint32_t name, const char *iface, uint32_t ver) {
    if (!strcmp(iface, wl_shm_interface.name)) shm = wl_registry_bind(r, name, &wl_shm_interface, 1);
    else if (!strcmp(iface, wl_output_interface.name) && ver >= 4) {
        struct out *o = calloc(1, sizeof *o); o->o = wl_registry_bind(r, name, &wl_output_interface, 4);
        wl_output_add_listener(o->o, &out_l, o); o->next = outs; outs = o;
    } else if (!strcmp(iface, ext_output_image_capture_source_manager_v1_interface.name))
        src_mgr = wl_registry_bind(r, name, &ext_output_image_capture_source_manager_v1_interface, 1);
    else if (!strcmp(iface, ext_image_copy_capture_manager_v1_interface.name))
        cap_mgr = wl_registry_bind(r, name, &ext_image_copy_capture_manager_v1_interface, 1);
}
static void reg_remove(void *d, struct wl_registry *r, uint32_t name) {}
static const struct wl_registry_listener reg_l = { reg_global, reg_remove };

static void s_size(void *d, struct ext_image_copy_capture_session_v1 *s, uint32_t w, uint32_t h) { W = w; H = h; }
static void s_shm(void *d, struct ext_image_copy_capture_session_v1 *s, uint32_t f) {
    if (!have_fmt || f == WL_SHM_FORMAT_XRGB8888) { FMT = f; have_fmt = 1; }
}
static void s_dev(void *d, struct ext_image_copy_capture_session_v1 *s, struct wl_array *a) {}
static void s_dfmt(void *d, struct ext_image_copy_capture_session_v1 *s, uint32_t f, struct wl_array *m) {}
static void s_done(void *d, struct ext_image_copy_capture_session_v1 *s) { constraints_done = 1; }
static void s_stopped(void *d, struct ext_image_copy_capture_session_v1 *s) { stopped = 1; }
static const struct ext_image_copy_capture_session_v1_listener ses_l = { s_size, s_shm, s_dev, s_dfmt, s_done, s_stopped };

static void f_transform(void *d, struct ext_image_copy_capture_frame_v1 *f, uint32_t t) {}
static void f_damage(void *d, struct ext_image_copy_capture_frame_v1 *f, int32_t x, int32_t y, int32_t w, int32_t h) {}
static void f_time(void *d, struct ext_image_copy_capture_frame_v1 *f, uint32_t hi, uint32_t lo, uint32_t ns) {}
static void f_ready(void *d, struct ext_image_copy_capture_frame_v1 *f) { frame_state = 1; }
static void f_failed(void *d, struct ext_image_copy_capture_frame_v1 *f, uint32_t reason) { frame_state = 2; }
static const struct ext_image_copy_capture_frame_v1_listener frame_l = { f_transform, f_damage, f_time, f_ready, f_failed };

static void put_be(uint8_t *p, uint64_t v, int n) { for (int i = 0; i < n; i++) p[i] = v >> (8 * (n - 1 - i)); }
static int escrever(const void *p, size_t n) { size_t off = 0; while (off < n) { ssize_t k = write(1, (const char *)p + off, n - off); if (k <= 0) return 0; off += k; } return 1; }

int main(int argc, char **argv) {
    if (argc < 2) { fprintf(stderr, "uso: captura <monitor> [-x264 [linhas a recortar em cima] [-r X,Y,LxA] [-g graus]]\n"); return 2; }
    int codificar = argc > 2 && !strcmp(argv[2], "-x264");
    quadro_recorte rec = { 0, 0, 0, 0 }; int rot = 0; unsigned topo = 0;
    for (int i = 3; codificar && i < argc; i++) {
        if (!strcmp(argv[i], "-r") && i + 1 < argc) {
            if (sscanf(argv[++i], "%u,%u,%ux%u", &rec.x, &rec.y, &rec.l, &rec.a) != 4) { fprintf(stderr, "recorte invalido: %s\n", argv[i]); return 2; }
        } else if (!strcmp(argv[i], "-g") && i + 1 < argc) {
            rot = quadro_rotacao(atoi(argv[++i]));
            if (rot < 0) { fprintf(stderr, "rotacao invalida: %s\n", argv[i]); return 2; }
        } else if (i == 3 && argv[i][0] != '-') topo = (unsigned)atoi(argv[i]);
        else { fprintf(stderr, "argumento desconhecido: %s\n", argv[i]); return 2; }
    }
    struct wl_display *dpy = wl_display_connect(NULL);
    if (!dpy) { fprintf(stderr, "sem Wayland\n"); return 1; }
    struct wl_registry *reg = wl_display_get_registry(dpy);
    wl_registry_add_listener(reg, &reg_l, NULL);
    wl_display_roundtrip(dpy); wl_display_roundtrip(dpy);
    if (!shm || !src_mgr || !cap_mgr) { fprintf(stderr, "compositor sem ext-image-copy-capture (shm=%p src=%p cap=%p)\n", (void*)shm, (void*)src_mgr, (void*)cap_mgr); return 1; }
    struct out *o = outs; while (o && strcmp(o->name, argv[1])) o = o->next;
    if (!o) { fprintf(stderr, "monitor %s nao encontrado\n", argv[1]); return 1; }
    struct ext_image_capture_source_v1 *src = ext_output_image_capture_source_manager_v1_create_source(src_mgr, o->o);
    struct ext_image_copy_capture_session_v1 *ses = ext_image_copy_capture_manager_v1_create_session(cap_mgr, src, 0);
    ext_image_copy_capture_session_v1_add_listener(ses, &ses_l, NULL);
    while (!constraints_done && wl_display_dispatch(dpy) != -1) {}
    if (!have_fmt) { fprintf(stderr, "sem formato shm\n"); return 1; }
    size = (size_t)W * H * 4;
    int fd = memfd_create("captura", 0); if (ftruncate(fd, size) < 0) return 1;
    pixels = mmap(NULL, size, PROT_READ | PROT_WRITE, MAP_SHARED, fd, 0);
    struct wl_shm_pool *pool = wl_shm_create_pool(shm, fd, size);
    buffer = wl_shm_pool_create_buffer(pool, 0, W, H, W * 4, FMT);
    fprintf(stderr, "tamanho %ux%u formato %u\n", W, H, FMT); fflush(stderr);
    fcntl(1, 1031, 1 << 20); // F_SETPIPE_SZ: cano de 1 MiB
    // recorte: a forma antiga (N linhas de cima fora) vira o retângulo 0,N,W×(H−N)
    if (topo && !rec.l) { if (topo >= H) topo = 0; rec = (quadro_recorte){ 0, topo, W, H - topo }; }
    if (!quadro_ajustar(W, H, &rec)) { fprintf(stderr, "recorte vazio\n"); return 1; }
    unsigned LS, AS; quadro_saida(&rec, rot, &LS, &AS);
    // sem rotação o sws_scale lê direto do buffer da captura; com rotação, de um buffer intermediário
    uint8_t *girado = rot ? malloc((size_t)LS * AS * 4) : NULL;
    if (codificar) { fprintf(stderr, "saida %ux%u recorte %u,%u,%ux%u rotacao %d\n", LS, AS, rec.x, rec.y, rec.l, rec.a, rot); fflush(stderr); }
    x264_t *enc = NULL; x264_picture_t pic; struct SwsContext *sws = NULL; int64_t pts = 0;
    if (codificar) {
        x264_param_t par; x264_param_default_preset(&par, "ultrafast", "zerolatency");
        par.i_csp = X264_CSP_I420; par.i_width = LS; par.i_height = AS; par.i_fps_num = 60; par.i_fps_den = 1;
        par.i_keyint_max = 120; par.b_repeat_headers = 1; par.b_annexb = 1;
        par.rc.i_rc_method = X264_RC_CRF; par.rc.f_rf_constant = 23; par.i_log_level = X264_LOG_WARNING;
        x264_param_apply_profile(&par, "baseline");
        enc = x264_encoder_open(&par); x264_picture_alloc(&pic, X264_CSP_I420, LS, AS);
        sws = sws_getContext(LS, AS, AV_PIX_FMT_BGR0, LS, AS, AV_PIX_FMT_YUV420P, SWS_POINT, NULL, NULL, NULL);
        if (!enc || !sws) { fprintf(stderr, "codificador nao abriu\n"); return 1; }
    }
    while (!stopped) {
        struct ext_image_copy_capture_frame_v1 *fr = ext_image_copy_capture_session_v1_create_frame(ses);
        ext_image_copy_capture_frame_v1_add_listener(fr, &frame_l, NULL);
        ext_image_copy_capture_frame_v1_attach_buffer(fr, buffer);
        ext_image_copy_capture_frame_v1_damage_buffer(fr, 0, 0, W, H);
        ext_image_copy_capture_frame_v1_capture(fr);
        frame_state = 0;
        while (frame_state == 0 && !stopped) if (wl_display_dispatch(dpy) == -1) return 1;
        ext_image_copy_capture_frame_v1_destroy(fr);
        if (frame_state == 1 && codificar) {
            struct timespec ts; clock_gettime(CLOCK_MONOTONIC, &ts);
            const uint8_t *src[1]; int stride[1];
            if (rot) { quadro_recortar_girar(pixels, W * 4, &rec, rot, girado, LS * 4); src[0] = girado; stride[0] = (int)LS * 4; }
            else { src[0] = (const uint8_t *)pixels + (size_t)rec.y * W * 4 + (size_t)rec.x * 4; stride[0] = (int)W * 4; }
            sws_scale(sws, src, stride, 0, AS, pic.img.plane, pic.img.i_stride);
            pic.i_pts = pts++;
            x264_nal_t *nal; int nn; x264_picture_t saida;
            int tam = x264_encoder_encode(enc, &nal, &nn, &pic, &saida);
            if (tam > 0) {
                uint8_t cab[12]; put_be(cab, tam, 4); put_be(cab + 4, (uint64_t)ts.tv_sec * 1000000000ULL + ts.tv_nsec, 8);
                if (!escrever(cab, 12) || !escrever(nal[0].p_payload, tam)) return 0;
            }
        } else if (frame_state == 1) {
            if (argc > 2) { struct timespec ts; clock_gettime(CLOCK_MONOTONIC, &ts); fprintf(stderr, "q %lld\n", (long long)ts.tv_sec * 1000000000LL + ts.tv_nsec); }
            size_t off = 0;
            while (off < size) { ssize_t n = write(1, (char *)pixels + off, size - off); if (n <= 0) return 0; off += n; }
        } else if (frame_state == 2) { fprintf(stderr, "quadro falhou\n"); usleep(5000); }
    }
    return 0;
}
