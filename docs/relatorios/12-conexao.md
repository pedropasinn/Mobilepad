# 12 · Conexão, multitouch e latência: relatório

Branch `nuvem/12-conexao`, criada a partir de `main` em `7999ac4`. Não houve merge nem push em `main`.
Esta frente cuida de emissor (app), receptor (companion), protocolo e transporte. O contrato de estado
para a frente de interface (`nuvem/13-design`) está em [../ESTADO-CONEXAO.md](../ESTADO-CONEXAO.md).

## 1. Falhas encontradas e corrigidas, por impacto na partida

| # | Falha (antes) | Onde nasce | Correção | Como foi verificada |
|---|---|---|---|---|
| 1 | **Entrada presa em meia-conexão.** Se o Wi‑Fi caía ou o telefone sumia sem fechar o TCP, o pad ficava com o último estado (A + RT) **para sempre**, e as teclas de macro também. | receptor | Watchdog: depois de 1,2 s sem estado, o pad vai a neutro e as teclas são soltas. Depois de 10 s sem nenhuma mensagem, a sessão fecha. | Ensaio, cenário 5: antes FALHOU (preso por mais de 5 s); agora neutro em 1,1–1,3 s, com o teclado liberado. `LinkTests.SilentLink…` |
| 2 | **Sessão zumbi.** Na reconexão do mesmo telefone, a conexão velha meio-aberta continuava segurando o próprio pad (2 pads, um preso). | receptor | Um hello com o mesmo device id fecha a sessão antiga, e a nova herda o pad. | Cenário 7: antes FALHOU; agora PASSOU. `LinkTests.NewConnection…` |
| 3 | **Reconexão solta o acelerador.** O laço de envio recomeçava do NEUTRO e só mandava o estado mantido na próxima mudança. Com o "gás" travado, o carro parava depois de cada queda. | emissor | O primeiro pacote de um link novo é o estado atual. As teclas de macro mantidas são reenviadas. | `WifiConnectionTest.reconnectionStartsFromTheHeldState` |
| 4 | **Soltar um botão solta outro.** No preset de Mario Kart, o gás travado envia A; tocar e soltar o botão A de face zerava o bit e o gás caía. Vale também para dois botões personalizados com a mesma saída. | emissor | `GamepadInput.hold(owner, …)`: cada controle segura a própria saída. | `GamepadInputTest` (4 testes) |
| 5 | **Rotação ou troca de layout com o dedo no botão.** O composable some no meio do gesto, a corrotina é cancelada e o `onChange(false)` nunca chega: botão, stick ou D‑pad ficam presos. | emissor (camada de toque) | `finally` em `PadButton`, `Stick`, `DPad` e `FloatingStick`. O botão travado continua travado depois da rotação, com o anel aceso. | Compilação e revisão. **Precisa da tela do S25** (§4) |
| 6 | **Perda de foco.** O `onPause` soltava só o toque: o controle físico ligado ao telefone e os botões travados continuavam pressionados no PC. | emissor | `GamepadInput.releaseAll()` no `onPause` e ao desconectar; os anéis de trava apagam (`resets`). | `GamepadInputTest.focusLossReleasesEverything` |
| 7 | **PC sumido sem fechar o TCP.** O app ficava em "Conectado" para sempre e não reconectava. | emissor + protocolo | O companion manda heartbeat (tipo 35) a cada 500 ms e o app ecoa (tipo 36). Sem heartbeat por 2 s, o app reconecta. A UI ganha o RTT. | `WifiConnectionTest.silentHostIsReconnected` (reconectou em ~3,4 s) e `heartbeatIsEchoedAndReported` |
| 8 | **Inversão de ordem no UDP.** Estados reordenados eram aplicados: um estado antigo desfazia um aperto ou uma soltura mais nova. | receptor | Estados com sequência até 1024 atrás da última aplicada são descartados, e repetições exatas também. | Cenário 3: antes 97 inversões e 58 duplicações; agora 0 e 0, com estado final correto |
| 9 | **A queda tira o controle do jogo.** Cada queda desplugava o pad virtual e o jogo pausava com "controle desconectado"; a volta pegava outro slot de jogador. | receptor | Queda sem despedida: o pad fica neutro e plugado por 15 s, e o mesmo telefone o retoma com o mesmo slot e o mesmo LED. Desconexão pelo usuário manda despedida (tipo 37) e o pad sai na hora. | Cenário 6: antes 2 pads e slot perdido; agora o mesmo pad, com o 1º Update 1,8 ms após reconectar. `LinkTests.DropWithoutGoodbye…` e `Goodbye…` |
| 10 | **Companion não inicia sem IPv6** (kernel com `ipv6.disable=1`, alguns containers): `NullReferenceException` no `Bind`. | receptor | Cai para IPv4 quando o IPv6 não está disponível. | Ensaio e testes rodam neste container, que não tem IPv6 |
| 11 | **`adb` travado congela o USB.** Sem limite de tempo, um `adb` pendurado (cabo ruim) parava o laço que refaz o `adb reverse`. | transporte USB | Limite de 10 s, com kill da árvore de processos. | Revisão; precisa de **USB físico** para a prova real |
| 12 | **Linux sob carga.** O .NET ignora `ThreadPriority` no Linux; a thread de entrada esperava um quantum (~4 ms). O UDP rodava no thread pool. | receptor (Linux) | `setpriority` nice −10 por thread (requer root ou `CAP_SYS_NICE`); UDP em thread própria. | Bancada (§2): sob carga, mediana UDP de 3,88 → 0,006 ms |

Compatibilidade: telefones e PCs antigos ignoram os tipos 35–37. Com um companion antigo ou com o
sysmodule do Switch, o app se comporta como antes, sem timeout de heartbeat. O watchdog do PC só
vale para telefones Mobilepad: o app Remote Gamepad original mantém o comportamento antigo.

## 2. Medições (software, nesta nuvem)

**Ambiente:** VM Firecracker com 4 vCPUs, Linux 6.18, .NET 8.0.428. "USB" aqui é TCP em loopback e
"Wi‑Fi" é UDP local, sem rádio. São atrasos **observáveis no software do receptor** (escrita no
socket → `pad.Update`), não ponta a ponta.

### 2.1 Atraso (ocioso) e variação sob carga, medidos separadamente

Ensaio, 2000 estados a cada 4 ms (`tools/ensaio/historico/`):

| Caminho | Situação | p50 | p99 | máx | desvio-padrão | jitter (p99−p50) |
|---|---|---|---|---|---|---|
| USB/TCP | ocioso, antes | 0,104 | 0,258 | 2,35 | 0,085 | 0,154 ms |
| USB/TCP | ocioso, depois | 0,088 | 0,245 | 1,49 | 0,064 | 0,157 ms |
| USB/TCP | carga, antes | 0,035 | 4,03 | 5,73 | 1,39 | 3,99 ms |
| USB/TCP | carga, depois | 0,048 | 3,94 | 7,23 | 1,17 | 3,89 ms |
| Wi‑Fi/UDP | ocioso, antes | 0,157 | 0,286 | 0,46 | 0,052 | 0,13 ms |
| Wi‑Fi/UDP | ocioso, depois | 0,044 | 0,13 | 1,56 | 0,044 | 0,086 ms |
| Wi‑Fi/UDP | **carga, antes** | **3,88** | 4,03 | 8,0 | 1,93 | — |
| Wi‑Fi/UDP | **carga, depois** | **0,006** | 0,06 | 4,0 | 0,18 | 0,054 ms |

Bancada antiga (`pc-companion/Bench`, caminho TCP, 2000 estados), carga externa de 4 processos em nice 0:

| Thread de entrada | p50 | p90 | p99 | máx |
|---|---|---|---|---|
| sem ajuste (como antes) | 3,67 | 4,01 | 8,01 | 14,1 ms |
| nice −10 (depois) | 0,02–0,04 | 0,05–3,95 | 4,0 | 5,4–8,7 ms |
| sem ajuste, carga em nice 19 (controle) | 0,035 | 1,1 | 4,03 | 11,8 ms |

Leitura: em repouso, o receptor custa menos de 0,3 ms no p99. Sob carga em todos os núcleos, o que
pesa é o escalonador. Com a thread elevada, a mediana volta a ~0,03 ms; a cauda (p99 ~4 ms) continua
dominada pelos vCPUs da VM e **precisa ser medida em PC real**.

Emissor (JVM, loopback, `WifiConnectionTest`): `send()` → bytes no PC com p50 0,19 ms, p99 0,65 ms e
máximo 2,1 ms (300 estados). No telefone real esse número inclui o escalonador do Android e não foi medido aqui.

### 2.2 Consumo

Não há medidor de energia na VM (sem RAPL nem bateria). O proxy é o tempo de CPU do processo,
contando o telefone falso, com granularidade de ±1 ms/s:

| Situação | CPU |
|---|---|
| conectado, só keep-alive (5 Hz), antes | ~5 ms/s |
| conectado, só keep-alive, depois (inclui heartbeat 2 Hz + watchdog 10 Hz) | ~8 ms/s |
| uso a 250 estados/s, antes / depois | ~122 / 105–132 ms/s (variação entre rodadas) |

O heartbeat e o watchdog custam cerca de 3 ms de CPU por segundo em repouso, menos de 0,1 % de um
núcleo. O consumo de bateria do telefone, em repouso e jogando, **precisa do Galaxy S25** (§4).

### 2.3 Histórico (outro método e outro hardware, só referência)

O README traz a medição Galaxy S25 → notebook Windows, ponta a ponta (comando do app → jogo lê),
com 2000 apertos: USB mediana 5,6 ms / P99 51 ms e Bluetooth 9,0 ms / P99 27,5 ms. A etapa
"companion → pad" medida ali foi 0,13 ms, coerente com os 0,09–0,16 ms medidos aqui em repouso. Os
números não se comparam diretamente: o hardware, o sistema e o ponto de medição são outros.

## 3. Ensaio reproduzível na nuvem

```bash
# testes do receptor (44) e do emissor (96)
dotnet test pc-companion/Tests
cd android && ./gradlew testDebugUnitTest && cd ..
# ensaio: entradas presas, inversão, duplicação, reconexão, latência ociosa e com carga, CPU
tools/ensaio/run.sh --strict              # DOTNET=/caminho/dotnet se não estiver no PATH
# bancada antiga de latência
dotnet run -c Release --project pc-companion/Bench -- --count 2000 [--load] [--nagle]
```

Resultados versionados: `tools/ensaio/historico/baseline-7999ac4/` (antes; rodado com o fallback IPv4
numa cópia temporária, pois o baseline não inicia sem IPv6) e `tools/ensaio/historico/corrigido/`.
Novas rodadas vão para `tools/ensaio/resultados/`, que não é versionado.

Sem dispositivo, o ensaio não cobre: adb e USB físico, rádio Wi‑Fi, Bluetooth HID, a tela de toque
real e o Switch.

## 4. O que precisa de USB físico, da tela do S25 ou de medição ponta a ponta

| Item | Por quê |
|---|---|
| Puxar o cabo segurando o gás e plugar de novo em até 15 s: o jogo não pausa e o gás volta sozinho | Cadeia completa adb reverse + reconexão + estacionamento do pad |
| `adb` travado (cabo ruim): a ponte volta depois de 10 s | Precisa de `adb` real |
| Desligar o Wi‑Fi do telefone em jogo: o controle fica neutro em ~1,2 s; religar: reconecta sozinho | Rádio real; o tempo de reassociação depende do roteador |
| Girar o aparelho e trocar ⇄ de layout segurando botão, stick e D‑pad | Gestos de Compose cancelados; só a tela mostra |
| Multitouch real: 5 dedos, gás travado + A de face + stick | Ordem de eventos do digitalizador do S25 |
| Puxar a cortina de notificação ou atender chamada no meio da partida | `onPause` real; também controle físico ligado ao telefone |
| Latência ponta a ponta antes e depois (Mobilepad Lab, 2000 apertos, USB e Wi‑Fi) | Confirmar que heartbeat e eco não pioram a cauda do USB |
| Bateria: 10 min em repouso conectado e 10 min jogando, antes e depois | Não há medidor na nuvem |
| Linux real: `setcap cap_sys_nice+ep mobilepad-companion` e jogo pesado | A cauda sob carga é artefato de VM ou não? |
| Windows: smoke do `.exe` com ViGEm | Só a compilação cruzada foi verificada |

## 5. Binários (validados nesta sessão)

Foram gerados a partir do commit deste relatório. Os testes passaram antes (Android 96/96,
companion 44/44, ensaio 8/8 sem falha). O APK de release está **assinado com a chave de debug**, porque o
keystore não está no ambiente. O build do Windows é cruzado (`EnableWindowsTargeting`) e não foi executado.

| Arquivo | SHA-256 |
|---|---|
| `mobilepad-teste-debug.apk` (`io.github.pedropasinn.mobilepad.dev`, 0.2.1) | `adab12ce67141b5b4196a80dd0878e96f65d83a5077f15174c54af73ee65e9cd` |
| `mobilepad-teste-release-assinatura-debug.apk` | `127cf49e12e7872acf57e10bc5a132e60b5b322754e46a624b842a6f7b650c50` |
| `MobilepadCompanion.exe` (win-x64) | `80c3677f1329513b6ca71f78d28f5134c1cdf3f679fa82f4acb9dff2a7459c23` |
| `mobilepad-companion-linux-x64.tar.gz` | `eadb1c96b829656252137976a22fffbdac17a54d13aebd493f09cb4b2f22049e` |
| `mobilepad-companion-linux-arm64.tar.gz` | `ed5746f347d18a6b5a4a9eb3e5dd83a997642c08ee66a7cf632b325a53aab790` |

**Onde estão:** só no container desta sessão, que é temporário. **Não** foram para o repositório:
ele é **público** e os arquivos somam ~160 MB. Guardar os binários de forma persistente exige
decisão sua. As opções são uma Release no GitHub (publicação), um PR para o CI gerar artefatos, ou
um destino privado que você indicar. Para reproduzir sem decidir nada: `./gradlew assembleDebug` e
`dotnet publish` (comandos em `.github/workflows/build.yml`).

Dependências: Android SDK 36 e build-tools 36 baixados de dl.google.com; .NET 8 de
builds.dotnet.microsoft.com. O Maven Central respondeu 429 (limite de requisições) na primeira
tentativa e passou depois de novas tentativas. O sysmodule do Switch não foi compilado: precisa do
container devkitpro/devkita64, que não está aqui.

## 6. Prioridade das expansões restantes

Ordem baseada no que o ensaio e a leitura do código mostraram:

1. **Validar no S25 + PC os itens de §4** (cabo, Wi‑Fi off/on, rotação, notificação), antes de qualquer
   release. É o único jeito de fechar 3, 5, 6, 9 e 11.
2. **Sysmodule do Switch com as mesmas regras.** Hoje ele segura o último estado por até 10 s
   (entrada presa num kart por 10 s), aplica UDP sem conferir a ordem e não tem heartbeat. Portar o
   watchdog de 1,2 s, o filtro de sequência e o heartbeat 35/36.
3. **Indicador de link na UI** (frente 13) com `LinkHealth`: "reconectando (n)", RTT e aviso de
   `hostStalled`. Hoje uma queda só aparece como toast.
4. **Linux: documentar `setcap cap_sys_nice`** no guia e na regra udev, e medir em PC real.
   Considerar SCHED_FIFO via rtkit.
5. **Bluetooth HID:** aplicar a mesma disciplina de queda. Na reconexão BT, reenviar o estado
   atual; hoje o relatório BT parte do último enviado.
6. **Teclado de macro durante "parado":** depois de um `Stalled` sem reconexão, as teclas soltas pelo
   PC não voltam enquanto a macro não mudar. Solução simples: o app reenviar o estado de teclado
   quando ver `hostStalled` passar de `true` para `false`.
7. **Botão travado e rotação no meio do aperto:** se a rotação acontece nos primeiros 0,25 s de um
   botão com trava, o anel pode acender sem a trava ter sido feita (é só visual; um toque corrige).
   Resolver na frente 13 movendo o estado `latched` para `GamepadInput`.
8. **Métrica de RTT na janela do companion** (`PhoneSession.RttMs`, `Stalled`, `ParkedPads`).

## 7. Checkpoint

- **Branch:** `nuvem/12-conexao` (o commit está na mensagem desta entrega).
- **Como abrir:** `git fetch origin nuvem/12-conexao && git checkout nuvem/12-conexao`; o contrato está
  em `docs/ESTADO-CONEXAO.md` e este relatório em `docs/relatorios/12-conexao.md`.
- **Verificado:** testes Android 96/96 e companion 44/44; ensaio 8/8 sem falha; builds de APK (debug
  e release), Linux x64/arm64 e Windows x64.
- **Falta:** os itens de §4 (hardware) e a decisão sobre onde guardar os binários.
- **Retomar por:** §6 item 2 (sysmodule do Switch) ou a validação no S25 de §4.
