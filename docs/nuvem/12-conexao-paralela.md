# Rodada paralela da revisão de conexão (branch `nuvem/12-conexao-paralela`)

Base: `main` @ `7999ac4`. Esta branch existe porque **duas execuções da mesma tarefa agendada
dispararam no mesmo minuto** (2026-12-10 ~20:10 UTC). A outra sessão
(`session_01Y8X9Ps4T1QE24ucnkfcPiY`) é dona de `nuvem/12-conexao` e estava ativa quando esta
percebeu a colisão. Para não sobrescrever nem criar dois protocolos incompatíveis, esta rodada:

- **não** empurrou nada em `nuvem/12-conexao` nem em `main`;
- guarda aqui o receptor que fez em paralelo (commit `c9f4efc`) só como **alternativa/referência**:
  o desenho da outra sessão (heartbeat PC→celular tipo 35, eco 36, despedida 37, pad estacionado
  15 s) é mais completo e deve prevalecer; os dois usam o tipo 35 de forma **diferente** — não
  misture;
- concentra o valor novo no **emissor** (commit seguinte, só arquivos `android/`), com consertos que
  independem do protocolo e podem ser aplicados por `cherry-pick` sobre `nuvem/12-conexao`.

## Consertos no emissor (Android) — aplicáveis sobre qualquer receptor

| # | Falha (interrompe a partida?) | Origem | Conserto |
|---|---|---|---|
| E1 | **Botão/analógico/D-pad preso** quando o controle sai da tela enquanto pressionado: layout trocado pelo PC (tipo 34), troca corrida ⇄ menus, rotação com layout retrato diferente. O gesto do Compose é cancelado e o `callback(false)` nunca rodava. | `ui/Controls.kt`, `ui/FloatingStick.kt` | `try/finally` solta o botão, centraliza o analógico e zera o D-pad também no cancelamento |
| E2 | **Botão do controle físico preso** ao perder o foco (o key-up vai para outro app) | `MainActivity.onPause` | `GamepadInput.releaseOnFocusLoss()` zera toque **e** físico |
| E3 | **Tecla presa no PC após reconexão**: o laço de teclado da sessão morta continuava lendo o canal compartilhado e perdia o relatório (ex.: a soltura) no socket fechado | `net/WifiConnection.kt` | leitores e escritor de teclado ligados a um `Job` da sessão, cancelado ao fim; fila antiga descartada e o último relatório reenviado |
| E4 | **Entrada mantida some na reconexão**: a nova sessão começava enviando NEUTRO até a próxima mudança | `net/WifiConnection.kt` | `sendLoop` começa com o último estado entregue a `send()` |
| E5 | Contador de sequência viraria negativo após 2³¹ pacotes | `net/WifiConnection.kt` | contador módulo 65535 |

Ensaio: `android/app/src/test/.../net/ReconnectTest.kt` (JVM, loopback; 87/87 testes do app passam; derruba o socket com A e
uma tecla pressionados e verifica a retomada). E1/E2 dependem de toque real; o roteiro manual está abaixo.

## Receptor alternativo (commit `c9f4efc`) — achados que confirmam os da outra sessão

Ensaio `pc-companion/Tests/ConnectionTests.cs` contra o código original (com camada mínima só
para compilar) × corrigido: **5 falhas → 0** em 11 cenários.

| Cenário | Original |
|---|---|
| Estado UDP atrasado reaplicado após a soltura (A "volta") | falha |
| 2.000 estados embaralhados/duplicados: inversão de ordem no pad | falha |
| Celular some da rede segurando A + RT + Shift+a: pad/teclas presos indefinidamente | falha |
| Mesma ID reconecta: sessão fantasma, pad antigo não removido | falha |
| Heartbeat | falha (inexistente) |
| TCP em ordem sem perda, keep-alive não solta, 2 celulares = 2 pads, app original (sequência constante) | passa |

Também: o companion **não iniciava** em máquina com IPv6 desligado (`NullReferenceException` no
bind dual-stack) — encontrado ao rodar o bench neste contêiner.

## Medições (software, neste contêiner)

Método: `pc-companion/Bench` (escrita no socket → `pad.Update`, USB/TCP em loopback, pad falso,
2.000 estados a cada 4 ms, 3 execuções). Contêiner Linux, 4 vCPU, sem prioridade de tempo real.
**Não comparável** com a tabela de `labs/AUDITORIA.md` (S25 → notebook, ponta a ponta,
6,2 ms USB): aquela é histórico de outro método/hardware.

| Revisão | Carga | p50 | p90 | p99 | máx |
|---|---|---|---|---|---|
| 7999ac4 (+ correção IPv4 só para rodar) | ociosa | 0,21–0,22 ms | 0,29–0,31 | 0,73–1,36 | 3,6–9,6 |
| 7999ac4 | CPU saturada (1 thread girando por núcleo) | 0,05–0,09 ms | 3,6–4,0 | 4,07–4,10 | 5,9–8,1 |
| 5d375ed (esta branch) | ociosa | 0,21–0,24 ms | 0,29–0,32 | 0,63–1,13 | 5,0–6,3 |
| 5d375ed | CPU saturada | 0,04–0,06 ms | 3,6–3,9 | 4,03–4,08 | 5,8–8,0 |

Os consertos não mudam o atraso. Uma primeira medição "antes" (p99 ~10 ms sob carga) foi
descartada: rodou junto com a compilação do Gradle. Saída bruta: `tools/ensaio/resultados-paralela.txt`.

Leitura: atraso do receptor é desprezível ocioso; **sob carga a variação salta para ~4 ms (um quantum do escalonador)** —
no Linux `ThreadPriority.Highest` não tem efeito sem privilégio; no Windows o comportamento pode ser
outro. Consumo (CPU/bateria) em repouso × uso: **não medível aqui** (sem celular, sem medidor).

## O que exige hardware

- USB físico (`adb reverse`), Wi-Fi real com perda/reordenação, Bluetooth: tudo acima foi loopback.
- Tela do Galaxy S25: E1 (layout trocado pelo PC com o dedo no botão), multitoque com 4+ dedos,
  rotação com layout retrato ≠ paisagem, puxar a cortina de notificações segurando um botão.
- Ponta a ponta (vidro → jogo): Lab do companion Windows (`labs/README.md`, testes *Confiabilidade* e *Reconexão*).

### Roteiro manual curto (S25)

1. Conectar por USB; segurar A; pelo PC escrever `MARIO_KART` em `layout-request`. Esperado: A solto no testador do companion.
2. Segurar RT e girar o aparelho com layout retrato diferente. Esperado: RT solto.
3. Controle físico pareado ao celular: segurar B e apertar Home. Esperado: B solto no PC.
4. Macro de teclado segurando uma tecla; desligar/religar o companion; soltar. Esperado: tecla solta no PC.

## Como reproduzir na nuvem

```bash
bash tools/ensaio/rodar.sh   # .NET 8 + Android SDK 36 em /root/tools (ver script)
```

## Prioridade das expansões restantes (pelo observado)

1. Unificar com `nuvem/12-conexao`: cherry-pick do commit do emissor; descartar o receptor desta branch.
2. Emissor consumir o heartbeat da outra sessão para detectar PC morto no Wi-Fi (hoje o celular fica "Conectado" indefinidamente se o PC some sem FIN — UDP não falha).
3. Rodar os testes *Confiabilidade* e *Reconexão* do Lab no S25 (USB e Wi-Fi) para validar E1–E4 ponta a ponta.
4. Variação sob carga no Windows (MMCSS/prioridade) — é onde está a cauda.
5. Medição de consumo em repouso × uso (Battery Historian/`dumpsys batterystats` no S25).
