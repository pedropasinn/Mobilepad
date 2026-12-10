# Checkpoint — branch `nuvem/13-design` (10/12/2026)

Partiu de `main` em 7999ac4. Nada foi para `main`; sem merge. A camada de transporte (conexão,
protocolo, sockets) não foi alterada: é da frente `nuvem/12-conexao`.

## O que há na branch

| Commit | O quê |
|---|---|
| 982bc93 | Predefinição **De olho no monitor** (`LayoutPreset.MONITOR`) e painel de reconexão que vibra (`ui/ConnectionBanner.kt`) |
| 4021bdb | Comparação das duas propostas: métricas (`DesignMetricsTest`), capturas renderizadas (`DesignScreenshots`, Robolectric + Roborazzi), [README.md](README.md) |
| bf6f2e8…1c1ec79 | Segunda tela: recorte retangular e rotação (`quadro.h`, `captura.c`, `mapa.py`, `servidor.py`), janela de alvos (`alvos.py`), bancada com OCR (`bancada.py`), `AuxTouchMap` no app, README da tela auxiliar |

## Como abrir

- Comparação e capturas: [docs/design/README.md](README.md).
- Segunda tela, pré-requisitos e comandos para o PC: [labs/tela-auxiliar/README.md](../../labs/tela-auxiliar/README.md), seções "De onde vem a segunda superfície", "Recorte e rotação", "Janela de teste com alvos", "Bancada na nuvem" e "Pré-requisitos para experimentar no PC".
- APK de depuração: `cd android && ./gradlew assembleDebug` (sai em `app/build/outputs/apk/debug/app-debug.apk`).

## Verificado na nuvem

- `./gradlew testDebugUnitTest assembleDebug`: 103 testes, 0 falhas; APK de depuração gerado.
  O novo layout passa nos testes existentes de encaixe (8 tamanhos de tela, retrato e paisagem, telas maiores que a estimada).
- `python3.12 -m unittest teste_mapa`: 13 testes, ok (inclui `quadro.h` compilado e conferido pixel a pixel).
- Bancada da segunda tela: toque devolvido a no máximo 1,07 px do alvo em 11 combinações de recorte, rotação e escala (detalhes em `labs/tela-auxiliar/pc/resultado-bancada.json`).

## O que falta (precisa do seu PC e do S25)

1. Instalar o APK desta branch no S25 e jogar com a predefinição **De olho no monitor**; derrubar e religar o companion para sentir a vibração e ver o painel.
2. Conferir a densidade do aparelho: `adb shell wm density` (o modelo supõe 450).
3. Segunda tela no Hyprland: `python3 labs/tela-auxiliar/pc/servidor.py --segundos 300 --teste alvos` e depois com `--recorte 640,360,640x360 --rotacao 90`; tocar nos alvos no celular e conferir `alvos.log`.
4. Recorte só da tela de baixo do melonDS (não verificado; o toque no melonDS em XWayland já falhava antes).

**Retomar por:** item 3 (segunda tela com a janela de alvos no PC), depois o item 1.
