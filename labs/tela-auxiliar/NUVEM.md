# Tela auxiliar — bancada X11 na nuvem (10/12/2026)

Bancada para testar a tela auxiliar sem Hyprland e sem celular: um servidor X11 que fala o mesmo
protocolo da porta 47810 (o app atual não muda) e um simulador do celular. O foco é o mapeamento
entre a imagem mostrada no celular e a origem no PC: recorte, escala e rotação.

Tudo aqui rodou num contêiner de nuvem (Xeon 2,1 GHz, 4 núcleos, Xvfb 21.1.12, PyAV 19.0.2 com
FFmpeg 9.0.2, python-xlib 0.33). Os números saíram de `pc/bancada_nuvem.sh` e estão em
`pc/resultado-nuvem.json`.

## Arquivos

| Arquivo | O que é |
|---|---|
| `pc/mapeamento.py` | Origem (`saida`, `janela`, `regiao`) e transformação imagem ↔ origem, pura |
| `pc/test_mapeamento.py` | Testes: ida e volta, cantos, as quatro rotações, redução e ampliação, equivalência com `--recorte-topo` |
| `pc/alvos.py` | Janela de teste X11: 19 alvos em posições fixas, código de barras do relógio (formato de `padrao.py`), registro dos cliques em JSONL |
| `pc/servidor_x11.py` | Servidor X11: x11grab → giro/escala → libx264 → porta 47810; toques por XTest |
| `pc/celular_sim.py` | Simulador do celular: decodifica, lê o código de barras, devolve `A`/`E`/`T`, toca os alvos e confere |
| `pc/bancada_nuvem.sh` | Sobe Xvfb, alvos, servidor e simulador, roda a matriz e grava o resultado |
| `capturas/` | Quadros decodificados pelo simulador (480 px) e a tela do Xvfb |

## Origem da segunda superfície

No servidor do Hyprland a origem é sempre uma **saída**: um monitor virtual inteiro, com o programa
em tela cheia nele (opcionalmente sem as N linhas de cima, `--recorte-topo`). No X11 as três formas
funcionam:

- `saida`: um monitor RandR inteiro (`--modo saida [--monitor NOME]`);
- `janela`: a janela cujo título casa com `--janela`, pela geometria dela na tela;
- `regiao`: `--regiao x,y,w,h` relativo à janela (com `--janela`) ou ao monitor.

A geometria é lida a cada conexão do celular. A captura é da tela, não do conteúdo da janela: a janela
precisa estar visível e descoberta.

Convenção: a imagem enviada é o recorte girado no sentido **horário** (`--rotacao`) e depois escalado
(`--escala` ou `--tamanho`). O toque chega como fração da imagem girada e volta ao pixel da origem
por `Origem.u16_para_pixel`.

## Resultado (10/12/2026, Xvfb 1920x1080, loopback, 60 qps pedidos, 8 s por caso)

Janela de alvos 1280x720 em (100,60). A região é `120,40,960,600` dentro da janela. Cada alvo
visível é tocado no centro: o simulador mira o centro do pixel da imagem que contém o alvo, como um
dedo que só vê a imagem.

| Caso | Imagem | Alvo certo | Erro máx. (px) | Cinza confere | Desenho → decodificado, med/p90/p99 (ms) | Toque → clique, med/p99 (ms) | qps | Mbit/s |
|---|---|---|---|---|---|---|---|---|
| saida r0 (escala 2/3) | 1280x720 | 19/19 | 1,41 | 19/19 | 20/21/23 | 0,46/3,02 | 60,2 | 0,48 |
| saida r90 | 720x1280 | 19/19 | 1,41 | 19/19 | 15/22/29 | 0,79/3,45 | 60,5 | 0,50 |
| saida r180 | 1280x720 | 19/19 | 1,41 | 19/19 | 18/19/24 | 0,51/1,89 | 60,4 | 0,50 |
| saida r270 | 720x1280 | 19/19 | 1,41 | 19/19 | 20/25/31 | 0,56/17,0 | 60,3 | 0,52 |
| janela r0 (escala 1) | 1280x720 | 19/19 | 0 | 19/19 | 9/14/29 | 0,44/4,18 | 60,6 | 0,37 |
| janela r0, reconexão | 1280x720 | 19/19 | 0 | 19/19 | 17/19/25 | 0,70/1,18 | 61,1 | 0,42 |
| janela r90 | 720x1280 | 19/19 | 0 | 19/19 | 22/28/37 | 0,46/1,43 | 60,5 | 0,44 |
| janela r180 | 1280x720 | 19/19 | 0 | 19/19 | 6/11/27 | 0,47/0,95 | 60,5 | 0,42 |
| janela r270 | 720x1280 | 19/19 | 0 | 19/19 | 10/11/16 | 0,52/1,66 | 60,5 | 0,42 |
| janela r0, escala 0,5 | 640x360 | 19/19 | 1,41 | 18/19 | 16/18/21 | 0,52/0,96 | 60,5 | 0,30 |
| janela r90, escala 0,5 | 360x640 | 19/19 | 1,41 | 18/19 | 15/17/20 | 0,56/0,99 | 60,5 | 0,23 |
| regiao r0 (escala 1,25) | 1200x750 | 9/9 | 0 | 9/9 | 7/8/14 | 0,46/0,71 | 60,5 | 0,33 |
| regiao r90 | 750x1200 | 9/9 | 0 | 9/9 | 16/17/21 | 0,46/0,72 | 60,5 | 0,55 |
| regiao r180 | 1200x750 | 9/9 | 0 | 9/9 | 17/18/22 | 0,63/1,13 | 60,6 | 0,31 |
| regiao r270 | 750x1200 | 9/9 | 0 | 9/9 | 10/11/13 | 0,37/0,77 | 60,6 | 0,41 |
| regiao do monitor (escala 0,8) | 880x528 | 12/12 | 0 | 12/12 | 15/16/17 | 0,49/0,87 | 60,3 | 0,31 |

- **Toque:** 257 de 257 toques no alvo certo. O erro é zero com escala 1 ou maior. Com a imagem
  reduzida, o erro máximo é de 1 px em x e 1 px em y (1,41 px), dentro do meio pixel da imagem que o
  dedo consegue distinguir.
- **Imagem:** o simulador lê o cinza de cada alvo no ponto em que o mapeamento diz que ele está, e lê
  o código de barras pelas posições levadas à imagem. Uma rotação ou escala errada na imagem
  embaralharia os bits. Foram 0 leituras inválidas em ~7 500 quadros. A única diferença acima da
  tolerância (±5 níveis) foi o alvo pequeno do canto inferior direito na escala 0,5: 234 lido contra
  240 esperado. O toque nesse alvo acertou. Numa execução anterior do mesmo caso a leitura passou.
- **Atraso desenho → quadro decodificado:** de 6 a 22 ms de mediana, conforme o caso, e de 13 a
  37 ms no p99. Dentro de um caso a variação é pequena e entre casos ela é grande. A causa provável
  (não medida à parte) é a fase entre os dois relógios de 60 Hz, o do desenho da janela de alvos e o
  do x11grab, que fica fixa durante cada execução. Captura → H.264 pronto: de 1,9 a 7,4 ms de
  mediana e até 18 ms no p99 (girar 1920x1080 custa mais). Decodificação no simulador: de 0,25 a
  0,7 ms (CPU de servidor, não vale para o celular). Ida e volta `V`→`A` em loopback: 0,16 a 0,19 ms.
  A medida do servidor (pelo eco `E`) bate com a do simulador.
- **Toque enviado → clique registrado na janela:** mediana de 0,4 a 0,8 ms e p99 abaixo de 5 ms,
  exceto um pico de 17 ms. Vai do socket ao XTest, ao servidor X e ao laço da janela.
- **Banda:** de 0,2 a 0,55 Mbit/s, porque só o código de barras muda. Esse número não representa um
  jogo.
- **Dois dedos ao mesmo tempo:** em todos os casos chega **um** clique, o do primeiro dedo. O segundo
  dedo é ignorado (`dedos_ignorados` = 1), mesmo depois que o primeiro sobe: ele só volta a valer
  depois que todos os dedos sobem. Sem essa regra, o dedo que sobrava virava um clique fantasma ao
  soltar o primeiro (visto na primeira execução).
- **Reconexão:** o mesmo servidor aceitou o simulador de novo depois da desconexão, com a origem
  relida, a imagem certa e 19 de 19 toques certos.

Capturas: `capturas/saida-r0.png`, `janela-r0.png`, `janela-r0-reconexao.png`, `janela-r90.png`,
`regiao-r0-e1.25.png`, `regiao-r270-e1.25.png` (o último quadro decodificado de cada caso, com as
cruzes vermelhas dos cliques) e `tela-do-pc-xvfb.png` (a tela do Xvfb no fim).

## O que é medido e o que não é

Foram **medidos aqui** a correção do mapeamento (toque e imagem), a latência do lado do PC em Xvfb,
o tempo do toque até o clique, os quadros por segundo, a banda e o comportamento com dois dedos.

**Não foram medidos aqui:**

- Compositor real: o Xvfb não compõe nem espera vsync. No Hyprland, a etapa janela → quadro
  capturado foi de ~18 ms (README). Num X11 com compositor, a captura da tela vê o que o compositor
  já desenhou.
- Cabo e Wi-Fi: aqui é loopback. A ida e volta no cabo USB foi de ~2 ms (README).
- Decodificação e exibição no celular: o MediaCodec do S25 levou 5,3 ms (README).
- Nenhum jogo ou emulador rodou aqui. As verificações com programas reais são as anteriores, no
  Hyprland (README).

## Pré-requisitos para rodar o servidor X11 no seu PC (Linux, sessão X11)

1. Sessão **X11** (Xorg). Numa sessão Wayland, o x11grab e o XTest só alcançam o XWayland, e isso
   não foi testado.
2. Python 3.9 ou mais novo e `pip install python-xlib av` (no simulador, também `numpy Pillow`).
   O PyAV traz o próprio FFmpeg com x11grab e libx264.
3. No celular, o app Mobilepad atual, com um layout que tenha a tela auxiliar (predefinição Nintendo
   3DS ou Menu → Ajustes rápidos → Tela auxiliar). O app não muda.
4. Ligação:
   - pelo cabo: `adb reverse tcp:47810 tcp:47810`. O `servidor.py` faz isso sozinho e o
     `servidor_x11.py`, não.
   - pelo Wi-Fi: `--ouvir 0.0.0.0`. Esta bancada não tem a lista de endereços permitidos do
     `--rede`, então use só em rede de confiança.
5. Exemplos:

   ```sh
   cd labs/tela-auxiliar/pc
   python3 servidor_x11.py --modo janela --janela 'título da janela'
   python3 servidor_x11.py --modo regiao --janela 'título' --regiao 0,19,960,720 --tamanho 960x720
   python3 servidor_x11.py --modo saida --monitor HDMI-1 --escala 0.5 --rotacao 90
   ```

6. Para reproduzir a bancada: `pc/bancada_nuvem.sh [segundos por caso]` (precisa de `Xvfb`). Para os
   testes: `cd pc && python3 -m unittest`.

Limitações do servidor X11:

- Um ponteiro só (XTest), sem multitoque.
- O ponteiro do mouse do PC vai para o ponto tocado e fica lá.
- Não devolve o foco do teclado depois do toque. Isso não foi testado com gerenciador de janelas.
- Captura a 60 qps mesmo com a imagem parada, porque o x11grab não sabe o que mudou.
- O cursor não entra na imagem (`draw_mouse=0`).

## O que muda no Hyprland

- O toque vai por **uinput multitoque**: uma tela de toque virtual amarrada ao monitor virtual. Cada
  dedo chega separado e em fração da saída. Lá, `--recorte-topo` é exatamente
  `Origem('regiao', 0, TOPO, W, H).fracao_em(x, y, (0, 0, W, H+TOPO))`, e isso está provado no teste
  `test_equivale_ao_recorte_topo_do_servidor`.
- O `servidor.py` **não foi alterado**. Uma opção `--regiao x,y,w,h` só para o toque deixaria imagem e
  toque desencontrados, porque o recorte da imagem é feito em `captura.c` e hoje só corta linhas de
  cima. Para generalizar, falta (nada disso foi feito nem verificado no Hyprland):
  1. em `captura.c`, receber x, y, w, h e o tamanho de saída: começar a cópia em
     `pixels + (y*W + x)*4` com a largura de linha W*4 e criar o `sws_getContext` de w×h para o
     tamanho da imagem. Rotação exigiria um passo a mais, porque o swscale não gira;
  2. em `servidor.py`, trocar a conta do toque por `Origem(...).fracao_em(...)` sobre o monitor virtual
     e anunciar no `H` o tamanho da imagem, não o do recorte.
- Capturar só a janela (`ext_foreign_toplevel_image_capture_source_manager_v1`) continua sendo o
  caminho para a origem `janela` no Hyprland sem o monitor virtual. Isso não foi tentado.
