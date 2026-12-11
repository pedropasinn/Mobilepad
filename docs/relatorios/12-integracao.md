# 12 · Integração das duas versões da frente de conexão

Branch `integracao/12-conexao`, a partir de `main` em `6f2d834`.

## O que entrou

- **`nuvem/12-conexao`, inteira** (merge sem conflitos): watchdog de 1,2 s no PC, fim da sessão
  zumbi, pad estacionado por 15 s na queda sem despedida, heartbeat 35/36 e despedida 37, filtro de
  ordem e de duplicados no UDP, UDP em thread própria, prioridade da thread de entrada no Linux,
  limite de 10 s para o `adb`, posse de botões (`GamepadInput.hold`), `finally` nos controles de toque,
  `releaseAll` ao perder o foco e o estado mantido na reconexão.
- **De `nuvem/12-conexao-paralela`, só o que faltava na outra:**
  - o laço de teclado preso à sessão: uma sessão que caiu podia continuar lendo o canal de teclado e
    engolir a soltura de uma tecla, que ficava presa no PC; os leitores de TCP, UDP e heartbeat
    também passam a morrer com a sessão;
  - o contador de sequência módulo 65535, que não estoura para negativo depois de 2³¹ pacotes;
  - o `ReconnectTest`, que derruba o socket com A e uma tecla pressionados e confere a retomada.
- **Ficaram de fora, da paralela:** o receptor alternativo (commit `c9f4efc`, que usa o tipo 35 de
  outro jeito: as duas versões não podem coexistir) e o `releaseOnFocusLoss`, coberto pelo
  `releaseAll` da outra versão. O `ConnectionTests.cs` dela testa aquele receptor e não foi trazido;
  os mesmos cenários estão no ensaio (`tools/ensaio/run.sh`).

## Testes

| Conjunto | Resultado |
|---|---|
| Android (`testDebugUnitTest`) | 108 de 108 |
| Companion (`dotnet test pc-companion/Tests`) | 44 de 44 |
| Companion Linux e Windows (`dotnet build -c Release`) | compilam |

## Ensaio, antes e depois, na mesma máquina

Notebook Galaxy Book (Linux, Intel Core 7 150U, 12 threads de CPU), `tools/ensaio/run.sh`: o
"antes" é `main` com o ensaio copiado para dentro; o "depois" é esta branch. O caminho Wi‑Fi do
ensaio usa a placa de rede local, sem rádio. O companion rodou sem `CAP_SYS_NICE`, ou seja, sem a
prioridade elevada da thread de entrada.

### Estabilidade

| Cenário | Antes (`main`) | Depois |
|---|---|---|
| 3. UDP com reordenação, duplicação e perda | **falhou**: 97 inversões, 58 estados duplicados aplicados | passou: 0 e 0 |
| 5. Celular some sem fechar a conexão, segurando A + RT + tecla | **falhou**: entrada e tecla presas por mais de 5 s | passou: neutro em 1,3 s, tecla solta |
| 6. Queda e reconexão em 300 ms | o jogo ganha um segundo pad (2 criados), slot perdido | o mesmo pad, 1º estado 1,1–1,7 ms depois |
| 7. Reconexão com a sessão antiga meio aberta | **falhou**: pad antigo segue com A pressionado | passou |
| 4. Botão mantido 3 s com keep-alive | passou | passou |

### Atraso no receptor (escrita no socket até o pad virtual), 3 rodadas de cada

2000 estados a cada 4 ms. Em ms; cada célula lista as três rodadas.

| Caminho | Situação | Antes p99 | Depois p99 | Antes máx. | Depois máx. |
|---|---|---|---|---|---|
| USB/TCP | ocioso | 0,33 / 0,37 / 0,29 | 0,31 / 0,60 / 0,34 | 0,4 / 1,2 / 0,6 | 1,5 / 3,1 / 0,6 |
| USB/TCP | CPU saturada | 3,97 / 6,07 / 0,60 | 0,84 / 1,86 / 0,13 | 16,8 / 44,8 / 22,8 | 3,5 / 9,4 / 1,4 |
| Wi‑Fi/UDP | ocioso | 2,28 / 2,11 / 0,30 | 0,20 / 0,16 / 0,22 | 15,1 / 8,3 / 2,0 | 2,1 / 1,3 / 0,4 |
| Wi‑Fi/UDP | CPU saturada | 2,00 / 2,05 / 1,96 | 3,32 / 0,68 / 0,08 | 7,4 / 7,1 / 3,2 | 11,2 / 10,4 / 1,2 |

A mediana fica abaixo de 0,35 ms em todos os casos, antes e depois. O que mudou foi a cauda:
os picos de 17 a 45 ms no USB sob carga sumiram, e o Wi‑Fi ocioso deixou de ter caudas de 2 ms.
O Wi‑Fi sob carga variou muito entre rodadas e não dá para dizer que melhorou. Para comparação,
o atraso total medido do celular ao jogo é de ~5,6 ms pelo cabo: o receptor é uma fração pequena dele.

### Consumo (CPU do processo)

| Situação | Antes | Depois |
|---|---|---|
| conectado, parado | 5 ms/s | 7 ms/s |
| 250 estados/s | 154 ms/s | 185 ms/s |

O heartbeat e o watchdog custam ~2 ms de CPU por segundo em repouso. A diferença em uso está dentro
da variação entre rodadas que a outra sessão também viu.

## O que ainda precisa do celular e do PC de verdade

A lista de `docs/relatorios/12-conexao.md` §4 continua valendo: puxar o cabo segurando o gás,
desligar o Wi‑Fi no meio do jogo, girar o celular e trocar de layout segurando botões, notificação
no meio da partida e a latência ponta a ponta com o Lab.
