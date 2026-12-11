# Ensaio do receptor Mobilepad

- Data: 2026-12-10 20:32:12
- Revisão/rótulo: `sem-git`
- Máquina: Ubuntu 24.04.5 LTS, .NET 8.0.34, 4 núcleos; Wi-Fi simulado via 192.0.2.2
- Duração total: 78.6 s

| # | Cenário | Resultado | Números |
|---|---|---|---|
| 1 | Latência USB (TCP) escrita -> pad.Update | **PASSOU** | ocioso: p50 0.104 p99 0.258 max 2.348 dp 0.085 jitter 0.154 ms \| carga: p50 0.035 p99 4.025 max 5.729 dp 1.394 jitter 3.99 ms |
| 2 | Latência Wi-Fi (UDP) escrita -> pad.Update | **PASSOU** | ocioso: p50 0.157 p99 0.286 max 0.46 dp 0.052 jitter 0.13 ms \| carga: p50 3.882 p99 4.029 max 8.005 dp 1.932 jitter 0.147 ms |
| 3 | Impairment UDP: reordenação, duplicação, perda | **FALHOU** | inversões 97, duplicações 58 contadores (+58 aplicações), estado final ok, não aplicados 26/500 (proxy perdeu 26) |
| 4 | Botão mantido 3 s com keep-alive | **PASSOU** | usb: 0 solturas espúrias, 14 keep-alives aplicados \| wifi: 0 solturas espúrias, 14 keep-alives aplicados |
| 5 | Perda silenciosa do link (meia-conexão) | **FALHOU** | usb: ENTRADA PRESA após 5 s (A+RT) + TECLA PRESA \| wifi: ENTRADA PRESA após 5 s (A+RT) + TECLA PRESA |
| 6 | Queda abrupta e reconexão em 300 ms | **INFO** | usb: CreatePad 2, Dispose 2, mesmo pad não, 1º Update 1.6 ms após reconectar, pad antigo solto antes: sim \| wifi: CreatePad 2, Dispose 2, mesmo pad não, 1º Update 1.5 ms após reconectar, pad antigo solto antes: sim |
| 7 | Sessão zumbi com o mesmo device id | **FALHOU** | ENTRADA PRESA: pad da sessão A segue com A pressionado e vivo 3 s depois da sessão B (CreatePad 2) |
| 8 | Consumo (proxy: CPU do processo) | **INFO** | repouso 5.0 ms CPU/s, uso 122.0 ms CPU/s (250 Hz efetivos) |

## Detalhes

### 1. Latência USB (TCP) escrita -> pad.Update — PASSOU (19.6 s)

ocioso: p50 0.104 p99 0.258 max 2.348 dp 0.085 jitter 0.154 ms | carga: p50 0.035 p99 4.025 max 5.729 dp 1.394 jitter 3.99 ms

```json
{
  "ocioso": {
    "amostras": 2000,
    "perdidos": 0,
    "media_ms": 0.114,
    "p50_ms": 0.104,
    "p90_ms": 0.154,
    "p99_ms": 0.258,
    "max_ms": 2.348,
    "desvio_padrao_ms": 0.085,
    "jitter_p99_menos_p50_ms": 0.154
  },
  "ocioso_heartbeats_do_pc": 0,
  "com_carga": {
    "amostras": 2000,
    "perdidos": 0,
    "media_ms": 0.628,
    "p50_ms": 0.035,
    "p90_ms": 3.869,
    "p99_ms": 4.025,
    "max_ms": 5.729,
    "desvio_padrao_ms": 1.394,
    "jitter_p99_menos_p50_ms": 3.99
  },
  "com_carga_heartbeats_do_pc": 0,
  "parametros": "2000 estados a cada 4 ms após 200 de aquecimento; carga = 4 threads girando"
}
```

### 2. Latência Wi-Fi (UDP) escrita -> pad.Update — PASSOU (20.4 s)

ocioso: p50 0.157 p99 0.286 max 0.46 dp 0.052 jitter 0.13 ms | carga: p50 3.882 p99 4.029 max 8.005 dp 1.932 jitter 0.147 ms

```json
{
  "ocioso": {
    "amostras": 2000,
    "perdidos": 0,
    "media_ms": 0.162,
    "p50_ms": 0.157,
    "p90_ms": 0.231,
    "p99_ms": 0.286,
    "max_ms": 0.46,
    "desvio_padrao_ms": 0.052,
    "jitter_p99_menos_p50_ms": 0.13
  },
  "ocioso_heartbeats_do_pc": 0,
  "com_carga": {
    "amostras": 2000,
    "perdidos": 0,
    "media_ms": 2.28,
    "p50_ms": 3.882,
    "p90_ms": 4.012,
    "p99_ms": 4.029,
    "max_ms": 8.005,
    "desvio_padrao_ms": 1.932,
    "jitter_p99_menos_p50_ms": 0.147
  },
  "com_carga_heartbeats_do_pc": 0,
  "parametros": "2000 estados a cada 4 ms após 200 de aquecimento; carga = 4 threads girando"
}
```

### 3. Impairment UDP: reordenação, duplicação, perda — FALHOU (3 s)

inversões 97, duplicações 58 contadores (+58 aplicações), estado final ok, não aplicados 26/500 (proxy perdeu 26)

```json
{
  "enviados": 500,
  "proxy": {
    "recebidos": 503,
    "encaminhados": 535,
    "perdidos": 26,
    "duplicados": 58,
    "pares_trocados": 90,
    "parametros": "troca 25% dos pares adjacentes, duplica 10%, perde 5%, semente 12"
  },
  "inversoes": 97,
  "contadores_duplicados": 58,
  "aplicacoes_extra": 58,
  "contadores_nunca_aplicados": 26,
  "aplicacoes_do_ultimo_estado_com_keepalive": 4,
  "ultimo_aplicado": 500,
  "estado_final_correto": true
}
```

### 4. Botão mantido 3 s com keep-alive — PASSOU (3.2 s)

usb: 0 solturas espúrias, 14 keep-alives aplicados | wifi: 0 solturas espúrias, 14 keep-alives aplicados

```json
{
  "usb": {
    "solturas_espurias": 0,
    "descartado_durante": false,
    "keepalives_aplicados": 14,
    "soltura_final_aplicada": true,
    "primeiro_A_ms_apos_inicio": 0.107
  },
  "wifi": {
    "solturas_espurias": 0,
    "descartado_durante": false,
    "keepalives_aplicados": 14,
    "soltura_final_aplicada": true,
    "primeiro_A_ms_apos_inicio": 0.467
  }
}
```

### 5. Perda silenciosa do link (meia-conexão) — FALHOU (5.6 s)

usb: ENTRADA PRESA após 5 s (A+RT) + TECLA PRESA | wifi: ENTRADA PRESA após 5 s (A+RT) + TECLA PRESA

```json
{
  "usb": {
    "voltou_a_neutro": false,
    "tempo_ate_neutro_ms": null,
    "pad_descartado": false,
    "tecla_ainda_pressionada": true,
    "pc_fechou_tcp": false,
    "tempo_ate_pc_fechar_ms": null,
    "heartbeats_do_pc": 0,
    "estado_atual_do_pad": "ControllerState { Buttons = 4096, LeftX = 100, LeftY = 0, RightX = 0, RightY = 0, LeftTrigger = 0, RightTrigger = 255 }"
  },
  "wifi": {
    "voltou_a_neutro": false,
    "tempo_ate_neutro_ms": null,
    "pad_descartado": false,
    "tecla_ainda_pressionada": true,
    "pc_fechou_tcp": false,
    "tempo_ate_pc_fechar_ms": null,
    "heartbeats_do_pc": 0,
    "estado_atual_do_pad": "ControllerState { Buttons = 4096, LeftX = 200, LeftY = 0, RightX = 0, RightY = 0, LeftTrigger = 0, RightTrigger = 255 }"
  }
}
```

### 6. Queda abrupta e reconexão em 300 ms — INFO (3 s)

usb: CreatePad 2, Dispose 2, mesmo pad não, 1º Update 1.6 ms após reconectar, pad antigo solto antes: sim | wifi: CreatePad 2, Dispose 2, mesmo pad não, 1º Update 1.5 ms após reconectar, pad antigo solto antes: sim

> informativo: não falha; slot de jogador preservado só quando o mesmo pad é reutilizado

```json
{
  "usb": {
    "reconectou": true,
    "create_pad": 2,
    "dispose": 2,
    "dispose_antes_da_reconexao": 1,
    "pad1_solto_ou_descartado_antes_da_reconexao": true,
    "mesmo_pad_slot_preservado": false,
    "reconexao_ate_hello_ms": 1.445,
    "reconexao_ate_primeiro_update_ms": 1.616
  },
  "wifi": {
    "reconectou": true,
    "create_pad": 2,
    "dispose": 2,
    "dispose_antes_da_reconexao": 1,
    "pad1_solto_ou_descartado_antes_da_reconexao": true,
    "mesmo_pad_slot_preservado": false,
    "reconexao_ate_hello_ms": 1.385,
    "reconexao_ate_primeiro_update_ms": 1.48
  }
}
```

### 7. Sessão zumbi com o mesmo device id — FALHOU (3.3 s)

ENTRADA PRESA: pad da sessão A segue com A pressionado e vivo 3 s depois da sessão B (CreatePad 2)

```json
{
  "transporte": "wifi",
  "pad_A_ainda_com_A": true,
  "pad_A_descartado": false,
  "pad_A_descartado_ms_apos_B": null,
  "mesmo_pad_para_A_e_B": false,
  "create_pad": 2,
  "pc_fechou_tcp_de_A": false
}
```

### 8. Consumo (proxy: CPU do processo) — INFO (20.5 s)

repouso 5.0 ms CPU/s, uso 122.0 ms CPU/s (250 Hz efetivos)

> proxy de consumo: tempo de CPU do processo inteiro, incluindo o telefone falso e o runtime; não há medidor de energia no container

```json
{
  "repouso_keepalive_5hz_ms_cpu_por_s": 5,
  "uso_250hz_ms_cpu_por_s": 121.982,
  "taxa_efetiva_hz": 249.762,
  "updates_aplicados": 2601,
  "nucleos": 4
}
```

## Critérios

- 1/2: PASSOU se nenhum estado se perde (latência e jitter são reportados, sem limiar).
- 3: FALHOU com qualquer INVERSÃO (contador menor que um já aplicado), DUPLICAÇÃO (mesmo contador aplicado 2×, exceto o último estado repetido pelo keep-alive) ou ESTADO FINAL diferente do último enviado.
- 4: FALHOU com qualquer Update sem A (ou Dispose) durante os 3 s mantidos.
- 5: FALHOU (ENTRADA PRESA) se o pad não recebe estado neutro nem Dispose em 5 s após o telefone silenciar, ou se a tecla continua pressionada.
- 6 e 8: informativos (INFO).
- 7: FALHOU se, 3 s após a sessão B (mesmo id), o pad da sessão A segue com A pressionado e não descartado.

## Limitações (exigem USB físico, tela do Galaxy S25 ou medição ponta a ponta)

- Mede só a parte do software no PC: escrita no socket do telefone falso -> IVirtualPad.Update. Não inclui toque/tela do Galaxy S25, rádio Wi-Fi, ADB/USB físico nem driver ViGEm/uinput.
- USB aqui é TCP em loopback (como o adb reverse entrega); USB físico com adb exige aparelho conectado.
- Wi-Fi aqui é UDP numa interface local do container, sem rádio: perdas/reordenações reais são simuladas pelo proxy do cenário 3.
- Latência ponta a ponta (toque -> jogo) exige medição com câmera/fotodiodo ou o laboratório (labs/), fora deste ensaio.
- Consumo: proxy por tempo de CPU do processo (inclui o telefone falso); sem medidor de energia no container.
- Com carga, as threads do telefone falso disputam os mesmos núcleos: os números são do pior caso do container, não do PC do jogador.
