// Recorte e rotação de um quadro XRGB8888 (4 bytes por pixel), antes da conversão para YUV.
// Só C padrão, sem Wayland: usado pelo capturador (captura.c) e pela bancada (bancada_quadro.c).
//
// Convenções (as mesmas de mapa.py, que faz o caminho inverso para o toque):
//  - o recorte (x, y, l, a) é um retângulo em pixels do quadro de origem W×H; fica preso dentro
//    do quadro e largura/altura são arredondadas para baixo até um número par (x264 em 4:2:0);
//  - a rotação é em graus no sentido horário (0, 90, 180, 270) e se aplica depois do recorte:
//    com 90 ou 270 a imagem de saída tem largura a e altura l.
#ifndef MOBILEPAD_QUADRO_H
#define MOBILEPAD_QUADRO_H
#include <stdint.h>
#include <string.h>

typedef struct { unsigned x, y, l, a; } quadro_recorte;

// Prende o recorte ao quadro W×H e arredonda l e a para par. Recorte vazio (l ou a = 0) vira o
// quadro inteiro. Devolve 0 se não sobrar imagem (quadro menor que 2×2).
static inline int quadro_ajustar(unsigned W, unsigned H, quadro_recorte *r) {
    if (r->l == 0 || r->a == 0) { r->x = 0; r->y = 0; r->l = W; r->a = H; }
    if (r->x >= W) r->x = 0;
    if (r->y >= H) r->y = 0;
    if (r->l > W - r->x) r->l = W - r->x;
    if (r->a > H - r->y) r->a = H - r->y;
    r->l &= ~1u; r->a &= ~1u;
    return r->l >= 2 && r->a >= 2;
}

// Normaliza a rotação para 0, 90, 180 ou 270 (−1 se não for múltiplo de 90).
static inline int quadro_rotacao(int graus) {
    int g = ((graus % 360) + 360) % 360;
    return g % 90 ? -1 : g;
}

// Tamanho da imagem de saída para um recorte já ajustado.
static inline void quadro_saida(const quadro_recorte *r, int rot, unsigned *ls, unsigned *as) {
    if (rot == 90 || rot == 270) { *ls = r->a; *as = r->l; } else { *ls = r->l; *as = r->a; }
}

// Copia o recorte r (já ajustado) de src (W×H, passo sp bytes por linha) para dst (passo dp),
// girado rot graus no sentido horário. Pixel de saída (u, v) vem de, no recorte de l×a:
//   0: (u, v)   90: (v, a−1−u)   180: (l−1−u, a−1−v)   270: (l−1−v, u)
static inline void quadro_recortar_girar(const uint8_t *src, unsigned sp, const quadro_recorte *r, int rot,
                                         uint8_t *dst, unsigned dp) {
    const unsigned l = r->l, a = r->a;
    const uint8_t *base = src + (size_t)r->y * sp + (size_t)r->x * 4;
    if (rot == 0) {
        for (unsigned v = 0; v < a; v++) memcpy(dst + (size_t)v * dp, base + (size_t)v * sp, (size_t)l * 4);
        return;
    }
    if (rot == 180) {
        for (unsigned v = 0; v < a; v++) {
            const uint32_t *s = (const uint32_t *)(base + (size_t)(a - 1 - v) * sp);
            uint32_t *d = (uint32_t *)(dst + (size_t)v * dp);
            for (unsigned u = 0; u < l; u++) d[u] = s[l - 1 - u];
        }
        return;
    }
    // 90 e 270: em blocos, para a leitura em coluna não estourar o cache
    const unsigned B = 32, LS = a, AS = l;   // saída: LS×AS
    for (unsigned v0 = 0; v0 < AS; v0 += B)
        for (unsigned u0 = 0; u0 < LS; u0 += B) {
            unsigned v1 = v0 + B < AS ? v0 + B : AS, u1 = u0 + B < LS ? u0 + B : LS;
            for (unsigned v = v0; v < v1; v++) {
                uint32_t *d = (uint32_t *)(dst + (size_t)v * dp);
                if (rot == 90) {   // linha v da saída = coluna v do recorte, de baixo para cima
                    const uint8_t *col = base + (size_t)v * 4;
                    for (unsigned u = u0; u < u1; u++) d[u] = *(const uint32_t *)(col + (size_t)(a - 1 - u) * sp);
                } else {           // 270: linha v da saída = coluna l−1−v do recorte, de cima para baixo
                    const uint8_t *col = base + (size_t)(l - 1 - v) * 4;
                    for (unsigned u = u0; u < u1; u++) d[u] = *(const uint32_t *)(col + (size_t)u * sp);
                }
            }
        }
}
#endif
