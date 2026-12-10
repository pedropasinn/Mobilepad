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

- Conferir no PC, com o S25, o recorte e a rotação (ver "Recorte e rotação" abaixo): até aqui só a
  bancada da nuvem os exercitou.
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
- `--recorte X,Y,LxA`: só esse retângulo do monitor virtual (coordenadas do monitor de `--tamanho`)
  vai ao celular; o toque volta para dentro dele. Não se combina com `--recorte-topo`.
- `--rotacao 0|90|180|270`: gira a imagem enviada no sentido horário; o toque volta desgirado.
- `--teste alvos`: sem `--app`, abre a janela de alvos (`alvos.py`) em vez da de atraso (`padrao.py`).
- `--segundos N`: encerra sozinho depois de N segundos (testes).

Enquanto a imagem está parada o servidor manda uma mensagem `K` a cada 2 s; o app considera a
conexão perdida depois de 6 s de silêncio e volta a procurar o PC.

Lançadores prontos (chamados pelo ES-DE) em `~/Applications/emuladores/`: `mobilepad-3ds.sh`
(Azahar), `mobilepad-nds.sh` (melonDS), `mobilepad-switch.sh` (Eden Duo) e `mobilepad-wii.sh`
(Dolphin; no Mario Kart, com o painel de `labs/mkw-segunda-tela`).

No celular o app de desenvolvimento é o `io.github.pedropasinn.mobilepad.dev`, com o nome "Mobilepad".

A opacidade do editor não vale para a tela (é um SurfaceView). Em retrato a tela ocupa a faixa entre o MENU e a marca; não foi testada com vídeo.

## De onde vem a segunda superfície

O servidor sempre captura um **monitor virtual** (`mp-aux`, saída headless do Hyprland) e põe nele a
janela que interessa em tela cheia. O que muda de uma origem para outra é o que fica dentro dele:

| Como a origem expõe a segunda tela | O que fazer | Origem | Situação |
|---|---|---|---|
| **Janela própria** | `--janela "<título>"`: só essa janela vai ao monitor virtual | Azahar 2127.1 com `layout_option=4` ("Secondary Window") | registrado em 09/12/2026: vídeo e toque |
| | | Painel do Mario Kart Wii (`labs/mkw-segunda-tela`, janela nossa) | registrado em 09/12/2026 (README daquele lab) |
| | | `alvos.py` e `padrao.py` (janelas de teste) | `alvos.py`: desenho e mapeamento conferidos na bancada da nuvem; a janela GTK não rodou lá |
| **Região de uma janela única** (as duas telas desenhadas juntas) | a janela toda no monitor virtual e `--recorte X,Y,LxA` na tela que interessa (ou `--recorte-topo N` só para tirar a barra de menu) | melonDS 1.1 (AppImage, XWayland) | registrado em 09/12/2026 com `--recorte-topo 19`: vídeo sim, toque não entra no emulador. O recorte só da tela de baixo **não foi verificado** |
| **Saída específica** (o programa escolhe um monitor para a segunda tela) | o próprio `mp-aux` é essa saída: aponte o programa para ele | nenhuma origem verificada | — |

Eden Duo e Dolphin têm lançadores (`~/Applications/emuladores/`), mas como cada um expõe a segunda
tela não foi verificado nesta rodada. Capturar uma janela direto (sem o monitor virtual, pelo
`ext_foreign_toplevel_image_capture_source_manager_v1`) continua em aberto.

Para achar o retângulo de uma região, com a janela já no monitor virtual: `grim -o mp-aux tela.png`
e medir na imagem (ou abrir `alvos.py` no lugar do programa: os rótulos dão as coordenadas do monitor).

## Recorte e rotação

`pc/quadro.h` (C, sem Wayland) recorta o retângulo do quadro XRGB8888 e gira 0/90/180/270 graus no
sentido horário antes da conversão para YUV. O retângulo fica preso ao monitor e largura e altura
são arredondadas para baixo até par (x264 em 4:2:0). Sem rotação não há cópia: o `sws_scale` lê
direto do buffer da captura. `captura <monitor> -x264 [-r X,Y,LxA] [-g graus]`; a forma antiga
`captura <monitor> -x264 N` continua valendo.

`pc/mapa.py` é o caminho inverso, em funções puras: tamanho da imagem enviada e toque (fração da
imagem mostrada no celular) → fração do monitor virtual para o uinput. A mensagem `H` anuncia o
tamanho já recortado e girado; o fio não mudou. `pc/teste_mapa.py` (13 testes) compila `quadro.h`
e confere, pixel a pixel, que cada pixel de saída vem do pixel que `mapa.py` aponta (3 recortes ×
4 rotações num quadro 97×61), além de ida e volta, cantos e a equivalência com o `--recorte-topo`
antigo.

No app, `AuxTouchMap` (`auxscreen/AuxTouchMap.kt`, testes em `AuxTouchMapTest`) converte a posição
do dedo na view em fração da imagem, com a imagem inteira e centrada na view. Hoje a view já tem a
proporção da imagem, então as faixas pretas são no máximo um pixel de arredondamento. Se a view
tiver outra proporção, um dedo que **pousa** numa faixa não vai ao PC; um dedo que pousou na imagem
e **escorrega** para a faixa fica preso à borda.

Exemplos (os números dependem de como o programa desenha; confira com `grim` ou `alvos.py`):

    # só a metade de baixo de um monitor 640x960 em que o programa desenha as duas telas empilhadas
    python3 pc/servidor.py --tamanho 640x960 --recorte 0,480,640x480 --app '<programa>'
    # imagem em pé (720x1280) mostrada deitada no celular
    python3 pc/servidor.py --tamanho 720x1280 --rotacao 90 --app '<programa>'

## Janela de teste com alvos

`pc/alvos.py` desenha uma grade de alvos (cerca de 256×180 px por célula) com o nome e a posição de
cada um no rótulo, centrado no ponto exato ("B3 640,270"). Os cantos são diferentes entre si
(quadrado, círculo, triângulo, nada) e há um "F" no alto à esquerda: rotação ou espelhamento aparecem
logo. Cada toque recebido mostra, ao lado do dedo, o alvo mais próximo e o erro em pixels, e vai
para `pc/alvos.log` (uma linha JSON por toque); o rodapé mostra a mediana e o pior erro. Clique de
mouse também conta. Sem GTK: `python3 alvos.py --png quadro.png 1280x720`.

## Bancada na nuvem (10/12/2026)

`pc/bancada.py` exercita o caminho inteiro **sem compositor e sem celular**:

1. `alvos.py` desenha os quadros do monitor (pycairo, XRGB8888);
2. `bancada_quadro` (C: `quadro.h` + libswscale + libx264 com os parâmetros de `captura.c`) recorta,
   gira e codifica, medindo cada etapa;
3. o ffmpeg decodifica o último quadro e o escala ao tamanho em que o celular o mostraria: a imagem
   inteira dentro da área da peça (padrão 500×384 dp, a 2,8125 px/dp do Galaxy S25);
4. o tesseract procura os rótulos nas quatro orientações (a bancada não usa a rotação que conhece);
5. o centro de cada rótulo lido vira um toque, que passa pelos 16 bits da mensagem `T` e por
   `mapa.toque_para_monitor`, e é comparado com a posição conhecida do alvo.

```sh
python3 bancada.py [--quadros 120] [--densidade 2.8125] [--so rot]   # pycairo, PIL, ffmpeg, tesseract
```

Resultado em `pc/resultado-bancada.json`; imagens "do celular" em `pc/bancada/` (não versionadas).
Medido na nuvem (4 vCPU Xeon 2,3 GHz, compartilhada), 120 quadros por linha, os 5 primeiros
descartados. "Controle" é o erro se o servidor ignorasse recorte e rotação: mostra que a bancada
pega um mapeamento errado.

| Combinação | Monitor | Recorte | Rotação | Imagem → no celular (px) | Alvos lidos | Erro mediana / pior (px do monitor) | Controle (px) | Recorte+rotação (ms) | Quadro inteiro, mediana / p90 (ms) |
|---|---|---|---|---|---|---|---|---|---|
| inteiro | 1280x720 | 0,0,1280x720 | 0° | 1280x720 → 1406x791 | 20/20 | 0,29 / 0,72 | 0 | 0,00 | 3,8 / 7,4 |
| inteiro, área 300×230 dp | 1280x720 | 0,0,1280x720 | 0° | 1280x720 → 844x475 | 19/20 | 0,58 / 1,07 | 1 | 0,00 | 4,4 / 7,9 |
| monitor 4:3 | 960x720 | 0,0,960x720 | 0° | 960x720 → 1406x1055 | 16/16 | 0,52 / 0,57 | 1 | 0,00 | 3,2 / 5,9 |
| quadrante | 1280x720 | 640,360,640x360 | 0° | 640x360 → 1406x791 | 4/4 | 0,55 / 0,55 | 393 | 0,00 | 1,2 / 3,8 |
| recorte ímpar (639x361 pedido) | 1280x720 | 101,51,638x360 | 0° | 638x360 → 1406x793 | 4/4 | 0,53 / 0,60 | 442 | 0,00 | 1,3 / 4,2 |
| `--recorte-topo 19` | 1280x739 | 0,19,1280x720 | 0° | 1280x720 → 1406x791 | 20/20 | 0,32 / 0,88 | 12 | 0,00 | 4,4 / 9,0 |
| 90° | 1280x720 | 0,0,1280x720 | 90° | 720x1280 → 608x1080 | 20/20 | 0,58 / 0,83 | 551 | 1,67 | 6,0 / 9,8 |
| 180° | 1280x720 | 0,0,1280x720 | 180° | 1280x720 → 1406x791 | 20/20 | 0,30 / 0,74 | 744 | 0,62 | 4,3 / 6,4 |
| 270° | 1280x720 | 0,0,1280x720 | 270° | 720x1280 → 608x1080 | 20/20 | 0,60 / 0,85 | 551 | 1,07 | 4,6 / 5,4 |
| metade direita, 90° | 1280x720 | 640,0,640x720 | 90° | 720x640 → 1215x1080 | 8/8 | 0,36 / 0,59 | 487 | 0,66 | 2,7 / 3,3 |
| metade de baixo, 270°, área 300×230 dp | 1280x720 | 0,360,640x360 | 270° | 360x640 → 364x647 | 4/4 | 0,30 / 0,60 | 670 | 0,16 | 1,2 / 2,6 |

Leitura: o toque no centro de cada rótulo lido chega a menos de 1,1 px do alvo em todas as
combinações. Esse erro é do OCR e da escala, não do mapeamento, que os testes dão como exato. Girar
1280x720 custa 0,6 a 1,7 ms por quadro aqui (90° e 270° leem em coluna; feito em blocos de 32×32).
O alvo não lido na área pequena (19/20) é falha do OCR com o texto a ~13 px de altura. Os tempos
são de uma máquina compartilhada, sem a captura do compositor e sem rede; servem para comparar
combinações, não substituem a medição no PC (4,6 ms de captura a H.264 em 09/12/2026).

## Pré-requisitos para experimentar no PC

- **Compositor**: Hyprland com `hyprctl output create headless` e `hyprctl eval` (o servidor já
  depende dos dois) e com o protocolo `ext-image-copy-capture-v1`; confira com
  `wayland-info | grep -E 'ext_image_copy_capture|ext_output_image_capture_source'`.
- **Pacotes** (Arch / Ubuntu):
  - compilar a captura: `gcc pkgconf wayland wayland-protocols x264 ffmpeg` /
    `gcc pkg-config libwayland-dev wayland-protocols libx264-dev libswscale-dev libavutil-dev`;
  - servidor e janelas de teste: `python python-gobject gtk4 python-cairo` /
    `python3 python3-gi python3-gi-cairo gir1.2-gtk-4.0 python3-cairo`;
  - celular: `android-tools` / `adb`;
  - só para a bancada: `tesseract tesseract-data-eng python-pillow ffmpeg` /
    `tesseract-ocr python3-pil ffmpeg`.
- **uinput**: o servidor escreve em `/dev/uinput`. `sudo modprobe uinput` e uma regra udev
  (`/etc/udev/rules.d/60-uinput.rules`: `KERNEL=="uinput", GROUP="input", MODE="0660"`), com o seu
  usuário no grupo `input` (`sudo usermod -aG input $USER`, depois sair e entrar).
- **Celular**: depuração USB ligada, `adb devices` mostrando o aparelho, o app Mobilepad
  (`io.github.pedropasinn.mobilepad.dev`, deste ramo, por causa do `AuxTouchMap`) com o companion
  conectado e um layout com a tela (predefinição **Nintendo 3DS** ou **Menu → Ajustes rápidos →
  Tela auxiliar**).

Comandos, de `labs/tela-auxiliar/pc`:

```sh
./compilar.sh
python3 -m unittest teste_mapa
# alvos no monitor inteiro: toque nos alvos no celular e veja o erro na janela e em alvos.log
python3 servidor.py --segundos 300 --teste alvos
# o mesmo com recorte (quadrante de baixo à direita) e rotação de 90°
python3 servidor.py --segundos 300 --teste alvos --recorte 640,360,640x360 --rotacao 90
tail -n 5 alvos.log
```

O que conferir: os rótulos visíveis no celular são os do recorte (no exemplo, C4, C5, D4 e D5
inteiros, deitados; C3 e D3 aparecem cortados na borda), sem recorte as marcas dos cantos aparecem onde a rotação manda (90°: o círculo do alto à
direita vai para baixo à direita), e o erro de cada toque (na janela e no log) fica em poucos pixels.
