# Controle de olho no monitor — duas propostas e a escolha

Cenário: jogar no PC com o Galaxy S25 deitado (paisagem) nas mãos, olhando para o monitor. O
celular é tocado sem ser olhado; o estado da conexão precisa chegar ao jogador sem que ele tire os
olhos da tela do PC.

As duas propostas usam só o que o app já tem: as peças do layout (`PadPart`), as predefinições
(`LayoutPreset`, montadas sobre `PadGeometry`) e o estado que a tela do controle já recebe
(`StatusKind`, `Link` e o texto de estado). Nada muda no protocolo nem na conexão.

| | Proposta A · **Polegares** (escolhida) | Proposta B · **Faixa** |
|---|---|---|
| Botões | Predefinição nova **De olho no monitor** (`LayoutPreset.MONITOR`): ombros empilhados nos cantos de cima, analógico e A/B/X/Y maiores no arco dos polegares, direcional e analógico direito logo para dentro, L3/R3 ao lado dos gatilhos | Predefinição **Compacto** existente: tudo 20% menor, puxado para os cantos de baixo |
| Estado da conexão | Anel do HOME (já existia) + **painel no centro e vibração** quando a conexão cai, e de novo quando volta (`ConnectionBanner`) | Pílula de estado sempre visível no alto (`StatusPill`) |

## Capturas (renderizadas pelo próprio app, 2340 × 1080 px)

Feitas pelo Compose de verdade no Robolectric, no tamanho do S25 (832 × 384 dp, densidade 2,8125),
em português. Para refazer: `cd android && ./gradlew testDebugUnitTest --tests '*DesignScreenshots*'`
(saem em `android/app/build/design/`).

| Estado | A · Polegares | B · Faixa |
|---|---|---|
| Em uso (Wi-Fi conectado) | ![](capturas/A-polegares-uso.png) | ![](capturas/B-faixa-uso.png) |
| Reconectando | ![](capturas/A-polegares-reconexao.png) | ![](capturas/B-faixa-reconexao.png) |
| Desistiu de reconectar | ![](capturas/A-polegares-conexao-perdida.png) | — |

Referência, layout padrão atual: [capturas/atual-padrao-uso.png](capturas/atual-padrao-uso.png).

## Critérios medidos

Calculados da geometria real das predefinições por `DesignMetricsTest` (resultado completo em
[metricas.json](metricas.json)). Modelo: 1 dp ≈ 0,172 mm no S25 (2340 × 1080, 6,2"); pivô de
cada polegar no canto inferior do seu lado, faixa confortável de 25 a 65 mm; tela de 802 × 384 dp
(já descontado o furo da câmera; em 832 dp os números são iguais ou melhores).

| Critério | A · Polegares | B · Faixa | Atual |
|---|---|---|---|
| Alcance dos polegares: controles na faixa confortável | **10/10** (pior: L3/R3 a 64,9 mm) | 8/10 (L3/R3 colados ao canto, < 25 mm) | 6/10 |
| Área de toque: botão A/B/X/Y | **11,2 mm** | 7,4 mm | 9,2 mm |
| Área de toque: menor alvo (braço do direcional) | **7,4 mm** | 5,9 mm | 7,4 mm |
| Multitoque: menor folga entre peças usadas juntas | **2,7 mm** (analógico–direcional) | 0,5 mm | 0,7 mm |
| Contraste do aviso, pior skin (WCAG AA pede 4,5:1) | **16,5:1** texto, 9,4:1 ícone | 1,0:1 texto, 1,1:1 ponto (skins claras) | — |
| Aviso perceptível sem olhar | **vibração** na queda e na volta | nenhum | nenhum |
| Espaço útil: maior retângulo livre abaixo do HOME | 15,1% da tela | **17,3%** | 10,6% |
| Espaço útil: maior área 4:3 livre (segunda tela) | 10,0% | **16,0%** | 5,6% |

## Escolha: A

- Olhando o monitor, o polegar acha o controle pela posição: A põe os dez controles dentro da faixa
  confortável e deixa os alvos principais maiores (A/B/X/Y de 11 mm, acima dos ~9 mm recomendados).
- B ganha espaço no centro, mas encolhe os botões abaixo de 9 mm e cola peças a 0,5 mm umas das
  outras: com dois dedos se mexendo sem olhar, o dedo escorrega para o vizinho.
- Estado: uma faixa sempre ligada só funciona se o jogador olhar para o celular, e a pílula de
  vidro some nas skins claras (1:1). A vibração chega sem olhar; o painel em placa escura lê 16:1
  sobre qualquer skin e não recebe toques, então os controles embaixo continuam funcionando.
- O espaço do centro, onde B é melhor, importa quando há segunda tela; para isso já existem as
  predefinições com tela (3DS, Switch, Mario Kart com painel), que encolhem os lados.

## Como experimentar no celular

1. Instale o APK de depuração desta branch (`cd android && ./gradlew installDebug`).
2. Controle → Layout dos botões → **De olho no monitor**. (Ou por ADB:
   `adb shell am start --activity-single-top -n io.github.pedropasinn.mobilepad.dev/io.github.pedropasinn.mobilepad.MainActivity --ez usb true --ez pad true --es preset MONITOR`.)
3. Com o jogo rodando, feche o companion ou tire o cabo: o celular vibra e mostra *Reconectando…*;
   abra o companion de novo: vibra outra vez e mostra *Conectado de novo* por 1,5 s.

O painel vale para qualquer layout, não só para o novo. A vibração usa o retorno tátil do sistema
(segue o ajuste "vibração ao tocar" do aparelho).

## Não verificado

- Nada disso foi tocado num S25 real nesta rodada: as medidas vêm da geometria e as capturas do
  Robolectric. Confirme a densidade com `adb shell wm density` (o modelo supõe 450 dpi; com 420 dpi
  a tela tem 891 × 411 dp e as predefinições se recalculam para ela).
- Alcance do polegar é um modelo (pivô no canto, 25–65 mm), não medida com mãos de verdade.
