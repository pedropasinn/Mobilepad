# Segunda tela do Mario Kart Wii

Painel desenhado por nós (mapa da pista com os karts, classificação, volta, item), com dados
lidos ao vivo da memória do jogo no Dolphin, enviado ao celular pelo canal de segunda tela do
Mobilepad (`labs/tela-auxiliar`).

- `leitor.py`: acha o Dolphin, abre a RAM emulada e devolve o estado da corrida.
- `painel.py`: janela GTK 4 + cairo, título `Mobilepad MKW Painel`.

Só usa o que já vem no sistema (Python, PyGObject/GTK 4, pycairo). A fonte pedida é Figtree; se
não estiver instalada, o fontconfig usa a sans padrão.

## Como rodar

Pelo ES-DE não é preciso fazer nada: `~/Applications/emuladores/mobilepad-wii.sh`, quando o jogo é
o Mario Kart, aplica no celular o layout `MARIO_KART_SCREEN`, sobe `servidor.py` com o painel no
monitor virtual e só então abre o Dolphin. Ao fechar o jogo, a sessão é encerrada.

À mão, com o jogo já aberto:

    python3 painel.py                       # janela no próprio notebook
    python3 painel.py --png quadro.png      # um quadro do estado atual, sem janela
    python3 leitor.py --hz 30               # estado em JSON, uma linha por leitura
    python3 leitor.py --uma-vez

Só o painel no celular (sem passar pelo lançador):

    cd ../tela-auxiliar/pc
    python3 servidor.py --rede "$(cat ~/.config/mobilepad-celular-ip)" --tamanho 1152x864 \
      --janela "Mobilepad MKW Painel" --app "python3 $PWD/../../mkw-segunda-tela/painel.py"

## De onde vêm os dados

O Dolphin (2609, Linux) mantém a RAM emulada no arquivo `/dev/shm/dolphin-emu.<pid>`, que ele apaga
logo depois de criar mas continua aberto: o leitor o abre por `/proc/<pid>/fd/N`, só para leitura
(não usa ptrace; funciona com `ptrace_scope = 1` sem ser pai do Dolphin). MEM1 (`0x80000000`) fica
no deslocamento 0 e MEM2 (`0x90000000`) no deslocamento `0x2040000`. Tudo big-endian. O leitor
confere `RMCP01` no início. Uma leitura completa (12 karts) leva menos de 1 ms.

### Verificado com o jogo em corrida (PAL, RMCP01; VS 100cc em Luigi Circuit e Mushroom Gorge)

| Dado | Endereço |
| --- | --- |
| Configuração da corrida | `[0x809BD728]` + `0x20` (cenário em curso) |
| Número de karts | cenário + `0x4` (u8) |
| Veículo, personagem, tipo (0 humano, 1 CPU) do kart i | cenário + `0x8` + i·`0xF0` + `0x8` / `0xC` / `0x10` (u32) |
| Pista | cenário + `0xB48` (u32) |
| Total de voltas | cenário + `0xB6D` (u8) |
| Estado da corrida | `[0x809BD730]` + `0x28` (u32): 0 apresentação, 1 contagem, 2 correndo, 4 encerrada |
| Quadros desde o início da contagem | `[0x809BD730]` + `0x20` (u32); o cronômetro é (quadros − 240) / 59,94 |
| Dados de corrida do kart i | `[[0x809BD730] + 0xC] + 4·i` → ponteiro |
| Ponto de controle atual | + `0xA` (u16) |
| Progresso (volta + fração) | + `0xC` (float) |
| Colocação | + `0x20` (u8) |
| Volta atual | + `0x24` (u16): 0 antes de cruzar a largada, 1…N, N+1 ao terminar |
| Terminou | + `0x38` (u32), bit `0x2` |
| Posição do kart i | `[0x809C18F8] + 0x20` → `[+4·i]` → `[+0x0]` → `[+0x8]` → `[+0x90]` → `[+0x4]` → + `0x68` (3 floats: x, y, z) |
| Direção | mesma estrutura, + `0xF0` (quaternion x, y, z, w); frente = rotação de (0, 0, 1) |
| Item do kart i | `[[0x809C3618] + 0x14]` + i·`0x248` + `0x8C` (u32, id) e + `0x90` (u32, quantidade) |
| KMP da pista | `[[[0x809BD6E8] + 0x4] + 0x0]` → arquivo `RKMD` cru; seções `CKPT`/`CKPH` (pontos de controle) e `ENPT`/`ENPH` (rota dos CPUs) |

Como foi conferido: pista, total de voltas, colocação, volta, cronômetro e posição dos karts
batem com o que o jogo mostra (HUD e minimapa); a volta e o bit de "terminou" foram acompanhados
nos 11 CPUs ao longo de uma corrida inteira; a posição do jogador avança quando se acelera e a
seta de direção dos karts acompanha o traçado. O mapa usa x para a direita e z para baixo, a mesma orientação do minimapa do jogo.

### Lido, mas ainda não conferido por completo

- **Item do jogador**: a leitura foi vista funcionando nos CPUs (id `0x14` sem item; ids 0 a 5, 9
  e `0x10` aparecendo e sumindo, com quantidade 1 nos simples e 3 nos triplos); o jogador usa a
  mesma tabela, mas não cheguei a pegar um item com ele. A tabela de nomes dos itens em
  `leitor.py` é a ordem conhecida dos itens do jogo; os nomes não foram conferidos um a um
  contra a tela.
- **Volta do jogador**: conferida nos CPUs; com o jogador só foi visto o valor 0 (antes da
  largada, mostrado como volta 1).
- **Qual kart é o do jogador**: cenário + `0xB64` (u8). Leu 0, que é o certo para um jogador; não
  foi testado com tela dividida nem online.
- **Estado 3** (o jogador terminou e os demais ainda correm): tratado como "terminou"; só o 4
  foi visto.
- Modo espelho (o mapa não é invertido), batalha, contrarrelógio e outras regiões do jogo
  (NTSC-U/J/K têm outros endereços) não foram testados.

## Painel

Pensado para 1152x864 (4:3, que é a forma da área de tela do app); adapta-se a outros tamanhos.
O mapa mostra a área dos pontos de controle (cinza claro), a rota dos CPUs com as bifurcações
(traço mais escuro), a linha de chegada e os karts com a colocação e a direção; o do jogador é o
azul. Se o KMP não puder ser lido, o mapa cai para o rastro acumulado das posições.
