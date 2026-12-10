# Tela auxiliar — protótipo

Prova de conceito da "tela auxiliar" do Mobilepad: o celular mostra uma segunda tela que vem
do PC e devolve os toques. Vale para qualquer programa que desenhe a segunda tela numa janela
(emuladores de DS, 3DS, Wii U, Eden Duo); nada aqui conhece o jogo.

Só Linux com Hyprland, celular no cabo USB (ADB). Não faz parte do app nem do companion ainda.

## Como funciona

1. `pc/servidor.py` cria um monitor virtual no Hyprland (`mp-aux`, 1280x720) e uma tela de toque
   virtual (uinput) amarrada só a esse monitor.
2. `pc/captura` (C) copia cada quadro novo do monitor (ext-image-copy-capture-v1), codifica em
   H.264 com a libx264 no próprio processo e entrega as unidades de acesso ao servidor.
3. O servidor envia o vídeo ao celular por `adb reverse` (porta 47810) e recebe de volta os toques,
   que injeta no monitor virtual.
4. `android/` é um app mínimo (sem Gradle): decodifica com MediaCodec, mostra o vídeo e envia os
   toques. Um segundo decodificador lê o código de barras de cada quadro e o devolve ao PC.
5. `pc/padrao.py` é a janela de teste: código de barras com o relógio do PC, barra em movimento e
   os toques recebidos.

## Rodar

```sh
pc/compilar.sh              # capturador
android/montar.sh           # monta e instala o app de teste
pc/medir.sh                 # 22 s de medição, abre o app sozinho
python3 pc/servidor.py --segundos 300   # para experimentar com o dedo; depois abra o app
```

O servidor desfaz tudo ao sair (monitor, toque virtual, regra do adb).

## Resultado (09/12/2026, Galaxy S25 → Galaxy Book, cabo USB, 1280x720 a 60 qps)

Do desenho na janela do PC até o quadro decodificado no celular: **29 ms de mediana, 39 ms no P99**
(`pc/resultado-60hz.json`). Não inclui a exibição no painel do celular.

| Etapa | Mediana |
|---|---|
| Janela desenha → quadro capturado (compositor) | ~18 ms (por diferença) |
| Captura → H.264 pronto | 4,6 ms |
| Cabo (metade da ida e volta) | ~1 ms |
| Decodificação no celular | 5,3 ms |

Vídeo: ~1,9 Mbit/s. Toque: posição confere com erro menor que 1 px, dois dedos chegam separados.

## Emuladores de verdade (09/12/2026)

`python3 pc/servidor.py --segundos 300 --app "<comando do emulador>"` abre o programa em tela cheia no
monitor virtual. Emuladores em `~/Applications/emuladores/` (AppImages oficiais) com dois jogos caseiros.

| Emulador | Vídeo no celular | Toque |
|---|---|---|
| Azahar 2127.1 (3DS), Wayland nativo (`env QT_QPA_PLATFORM=wayland`) | sim, 59 qps | **funciona** (Cookie Clicker: botão de jogar e cliques contados) |
| melonDS 1.1 (DS), AppImage sem plugin Wayland, roda em XWayland | sim, 60 qps | **não entra** no emulador |

O toque chega a janelas XWayland em geral (a janela de teste em `GDK_BACKEND=x11` recebe), então a falha
é específica do melonDS/Qt em XWayland; causa não investigada. Testar um melonDS compilado com o Qt do
sistema (Wayland nativo) ou outro emulador de DS.

**Só a tela de toque no celular** (o objetivo): com o Azahar em janelas separadas (`layout_option=4` em
`~/.config/azahar-emu/qt-config.ini`), a janela "Secondary Window" vai para o monitor virtual e a de cima
fica no desktop:

```sh
python3 pc/servidor.py --segundos 300 --janela "Secondary" \
  --app 'env QT_QPA_PLATFORM=wayland ~/Applications/emuladores/azahar/azahar.AppImage "<jogo>"'
```

Testado com o Cookie Clicker: tela de baixo ocupa o celular, toque entra no jogo.

## O que se aprendeu

- Com o ffmpeg num cano entre captura e rede, o atraso era de 55 ms e depois 33 ms (ele segura
  um quadro). Codificar no próprio processo levou a etapa de 25 ms para 4,6 ms.
- Monitor virtual a 120 Hz não reduziu o atraso.
- Abrir a janela no monitor virtual leva o foco do teclado e o cursor para lá; o servidor os devolve.
- Cada toque na tela auxiliar dá o foco do teclado à janela tocada. O servidor lembra onde o foco estava
  quando o primeiro dedo desce e o devolve quando o último sobe. Devolver durante o toque cancela o toque.
- **Em aberto:** o cursor do mouse aparece no vídeo quando está sobre o monitor virtual.
- A janela de teste deixa marcas vermelhas presas depois de um arrasto (defeito só dela).

## Próximos passos

- Recorte de região, para emuladores sem janelas separadas.
- Resolver o toque no DS.
- Reduzir a espera do compositor (capturar a janela em vez do monitor; o Hyprland expõe
  `ext_foreign_toplevel_image_capture_source_manager_v1`).
- Levar para o companion (C#) e para o app: tela como elemento do editor de layout, canal de vídeo
  separado do canal de controle, reaproveitando AdbBridge, Uinput e o Lab.

## Dentro do app Mobilepad (09/12/2026)

A tela auxiliar é uma peça do layout do controle (`PadPart.SCREEN`), como o analógico ou o
direcional: aparece no editor, pode ser movida, redimensionada e escondida, e os controles em volta
são os do layout normal. Ela só existe num layout que a tenha; quem a põe é a predefinição
**Nintendo 3DS** (Controle → Layout dos botões) ou a chave **Menu → Ajustes rápidos → Tela
auxiliar**. Código: `ScreenPart` em `ui/ControllerScreen.kt`, geometria e predefinição em
`ui/LayoutPresets.kt`, cliente de vídeo e toque em `auxscreen/AuxScreen.kt`. O vídeo usa a porta
47810, separada do controle (47800), e o servidor anuncia o tamanho da imagem (mensagem `H`).

Para testar, com o companion do Linux aberto e o celular conectado por USB no app:

    python3 pc/servidor.py --segundos 600 --tamanho 960x720 --janela "Secondary" \
      --app 'env QT_QPA_PLATFORM=wayland ~/Applications/emuladores/azahar/azahar.AppImage "<jogo>"'

Verificado no S25 com o Azahar: 59 quadros/s, botões e analógico chegando ao controle virtual ao
mesmo tempo que os toques na tela, foco do teclado devolvido após cada toque. O servidor segura
cada toque por no mínimo 40 ms, porque um toque mais curto que um quadro do jogo passava sem ser lido.

Opções úteis do servidor:

- `--rede <ip ou mac>[,…]`: além do cabo, aceita o celular pelo Wi-Fi (só os endereços dados; o MAC
  resiste à troca de IP). Sem ela, o servidor escuta apenas em 127.0.0.1 (cabo, `adb reverse`).
- `--recorte-topo N`: o monitor virtual fica N linhas mais alto que `--tamanho` e essas linhas de
  cima não entram na imagem nem no toque. Serve para a barra de menu do programa (melonDS: 19).
- `--segundos N`: encerra sozinho depois de N segundos (testes).

Enquanto a imagem está parada o servidor manda uma mensagem `K` a cada 2 s; o app considera a
conexão perdida depois de 6 s de silêncio e volta a procurar o PC.

Lançadores prontos (chamados pelo ES-DE) em `~/Applications/emuladores/`: `mobilepad-3ds.sh`
(Azahar), `mobilepad-nds.sh` (melonDS), `mobilepad-switch.sh` (Eden Duo) e `mobilepad-wii.sh`
(Dolphin; no Mario Kart, com o painel de `labs/mkw-segunda-tela`).

No celular o app de desenvolvimento é o `io.github.pedropasinn.mobilepad.dev`, com o nome "Mobilepad".

A opacidade do editor não vale para a tela (é um SurfaceView). Em retrato a tela ocupa a faixa entre o MENU e a marca; não foi testada com vídeo.

## Bancada X11 sem Hyprland (10/12/2026)

Servidor X11 (`pc/servidor_x11.py`), mapeamento de recorte, escala e rotação (`pc/mapeamento.py`), janela
de alvos e simulador do celular: ver `NUVEM.md`.
