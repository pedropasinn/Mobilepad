# Ensaio do receptor Mobilepad

- Data: 2026-12-10 20:35:41
- Revisão/rótulo: `fbf6d14`
- Máquina: Ubuntu 24.04.5 LTS, .NET 8.0.34, 4 núcleos; Wi-Fi simulado via 192.0.2.2
- Duração total: 71.6 s

| # | Cenário | Resultado | Números |
|---|---|---|---|
| 1 | Latência USB (TCP) escrita -> pad.Update | **PASSOU** | ocioso: p50 0.088 p99 0.245 max 1.487 dp 0.064 jitter 0.157 ms \| carga: p50 0.048 p99 3.941 max 7.228 dp 1.166 jitter 3.892 ms |
| 2 | Latência Wi-Fi (UDP) escrita -> pad.Update | **PASSOU** | ocioso: p50 0.044 p99 0.13 max 1.556 dp 0.044 jitter 0.086 ms \| carga: p50 0.006 p99 0.06 max 4.004 dp 0.178 jitter 0.054 ms |
| 3 | Impairment UDP: reordenação, duplicação, perda | **PASSOU** | inversões 0, duplicações 0 contadores (+0 aplicações), estado final ok, não aplicados 116/500 (proxy perdeu 26) |
| 4 | Botão mantido 3 s com keep-alive | **PASSOU** | usb: 0 solturas espúrias, 14 keep-alives aplicados \| wifi: 0 solturas espúrias, 14 keep-alives aplicados |
| 5 | Perda silenciosa do link (meia-conexão) | **PASSOU** | usb: neutro em 1098 ms, teclado liberado \| wifi: neutro em 1296 ms, teclado liberado |
| 6 | Queda abrupta e reconexão em 300 ms | **INFO** | usb: CreatePad 1, Dispose 1, mesmo pad sim, 1º Update 1.8 ms após reconectar, pad antigo solto antes: sim \| wifi: CreatePad 1, Dispose 1, mesmo pad sim, 1º Update 1.8 ms após reconectar, pad antigo solto antes: sim |
| 7 | Sessão zumbi com o mesmo device id | **PASSOU** | pad da sessão A solto; mesmo pad para B: sim |
| 8 | Consumo (proxy: CPU do processo) | **INFO** | repouso 8.0 ms CPU/s, uso 132.0 ms CPU/s (250 Hz efetivos) |

## Detalhes

### 1. Latência USB (TCP) escrita -> pad.Update — PASSOU (18.1 s)

ocioso: p50 0.088 p99 0.245 max 1.487 dp 0.064 jitter 0.157 ms | carga: p50 0.048 p99 3.941 max 7.228 dp 1.166 jitter 3.892 ms

```json
{
  "ocioso": {
    "amostras": 2000,
    "perdidos": 0,
    "media_ms": 0.106,
    "p50_ms": 0.088,
    "p90_ms": 0.176,
    "p99_ms": 0.245,
    "max_ms": 1.487,
    "desvio_padrao_ms": 0.064,
    "jitter_p99_menos_p50_ms": 0.157
  },
  "ocioso_heartbeats_do_pc": 17,
  "com_carga": {
    "amostras": 2000,
    "perdidos": 0,
    "media_ms": 0.465,
    "p50_ms": 0.048,
    "p90_ms": 3.268,
    "p99_ms": 3.941,
    "max_ms": 7.228,
    "desvio_padrao_ms": 1.166,
    "jitter_p99_menos_p50_ms": 3.892
  },
  "com_carga_heartbeats_do_pc": 18,
  "parametros": "2000 estados a cada 4 ms após 200 de aquecimento; carga = 4 threads girando"
}
```

### 2. Latência Wi-Fi (UDP) escrita -> pad.Update — PASSOU (18.6 s)

ocioso: p50 0.044 p99 0.13 max 1.556 dp 0.044 jitter 0.086 ms | carga: p50 0.006 p99 0.06 max 4.004 dp 0.178 jitter 0.054 ms

```json
{
  "ocioso": {
    "amostras": 2000,
    "perdidos": 0,
    "media_ms": 0.055,
    "p50_ms": 0.044,
    "p90_ms": 0.091,
    "p99_ms": 0.13,
    "max_ms": 1.556,
    "desvio_padrao_ms": 0.044,
    "jitter_p99_menos_p50_ms": 0.086
  },
  "ocioso_heartbeats_do_pc": 17,
  "com_carga": {
    "amostras": 2000,
    "perdidos": 0,
    "media_ms": 0.019,
    "p50_ms": 0.006,
    "p90_ms": 0.024,
    "p99_ms": 0.06,
    "max_ms": 4.004,
    "desvio_padrao_ms": 0.178,
    "jitter_p99_menos_p50_ms": 0.054
  },
  "com_carga_heartbeats_do_pc": 19,
  "parametros": "2000 estados a cada 4 ms após 200 de aquecimento; carga = 4 threads girando"
}
```

### 3. Impairment UDP: reordenação, duplicação, perda — PASSOU (3 s)

inversões 0, duplicações 0 contadores (+0 aplicações), estado final ok, não aplicados 116/500 (proxy perdeu 26)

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
  "inversoes": 0,
  "contadores_duplicados": 0,
  "aplicacoes_extra": 0,
  "contadores_nunca_aplicados": 116,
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
    "primeiro_A_ms_apos_inicio": 0.118
  },
  "wifi": {
    "solturas_espurias": 0,
    "descartado_durante": false,
    "keepalives_aplicados": 14,
    "soltura_final_aplicada": true,
    "primeiro_A_ms_apos_inicio": 0.434
  }
}
```

### 5. Perda silenciosa do link (meia-conexão) — PASSOU (1.9 s)

usb: neutro em 1098 ms, teclado liberado | wifi: neutro em 1296 ms, teclado liberado

```json
{
  "usb": {
    "voltou_a_neutro": true,
    "tempo_ate_neutro_ms": 1098.204,
    "pad_descartado": false,
    "tecla_ainda_pressionada": false,
    "pc_fechou_tcp": false,
    "tempo_ate_pc_fechar_ms": null,
    "heartbeats_do_pc": 3,
    "estado_atual_do_pad": "ControllerState { Buttons = 0, LeftX = 0, LeftY = 0, RightX = 0, RightY = 0, LeftTrigger = 0, RightTrigger = 0 }"
  },
  "wifi": {
    "voltou_a_neutro": true,
    "tempo_ate_neutro_ms": 1295.565,
    "pad_descartado": false,
    "tecla_ainda_pressionada": false,
    "pc_fechou_tcp": false,
    "tempo_ate_pc_fechar_ms": null,
    "heartbeats_do_pc": 3,
    "estado_atual_do_pad": "ControllerState { Buttons = 0, LeftX = 0, LeftY = 0, RightX = 0, RightY = 0, LeftTrigger = 0, RightTrigger = 0 }"
  }
}
```

### 6. Queda abrupta e reconexão em 300 ms — INFO (3 s)

usb: CreatePad 1, Dispose 1, mesmo pad sim, 1º Update 1.8 ms após reconectar, pad antigo solto antes: sim | wifi: CreatePad 1, Dispose 1, mesmo pad sim, 1º Update 1.8 ms após reconectar, pad antigo solto antes: sim

> informativo: não falha; slot de jogador preservado só quando o mesmo pad é reutilizado

```json
{
  "usb": {
    "reconectou": true,
    "create_pad": 1,
    "dispose": 1,
    "dispose_antes_da_reconexao": 0,
    "pad1_solto_ou_descartado_antes_da_reconexao": true,
    "mesmo_pad_slot_preservado": true,
    "reconexao_ate_hello_ms": 1.68,
    "reconexao_ate_primeiro_update_ms": 1.764
  },
  "wifi": {
    "reconectou": true,
    "create_pad": 1,
    "dispose": 1,
    "dispose_antes_da_reconexao": 0,
    "pad1_solto_ou_descartado_antes_da_reconexao": true,
    "mesmo_pad_slot_preservado": true,
    "reconexao_ate_hello_ms": 1.682,
    "reconexao_ate_primeiro_update_ms": 1.826
  }
}
```

### 7. Sessão zumbi com o mesmo device id — PASSOU (3.3 s)

pad da sessão A solto; mesmo pad para B: sim

```json
{
  "transporte": "wifi",
  "pad_A_ainda_com_A": false,
  "pad_A_descartado": false,
  "pad_A_descartado_ms_apos_B": null,
  "mesmo_pad_para_A_e_B": true,
  "create_pad": 1,
  "pc_fechou_tcp_de_A": true
}
```

### 8. Consumo (proxy: CPU do processo) — INFO (20.5 s)

repouso 8.0 ms CPU/s, uso 132.0 ms CPU/s (250 Hz efetivos)

> proxy de consumo: tempo de CPU do processo inteiro, incluindo o telefone falso e o runtime; não há medidor de energia no container

```json
{
  "repouso_keepalive_5hz_ms_cpu_por_s": 8,
  "uso_250hz_ms_cpu_por_s": 131.956,
  "taxa_efetiva_hz": 249.917,
  "updates_aplicados": 2603,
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
