# Contrato de estado de conexão (emissor ↔ interface)

Para a frente de interface (branch `nuvem/13-design`) consumir sem ler o código de transporte.
Origem: branch `nuvem/12-conexao`. Tudo aqui é **somente leitura** para a UI, salvo o que está em
"O que a UI chama". Protocolo de fio completo: [PROTOCOL.md](PROTOCOL.md).

## 1. Telefone (app Android)

### 1.1 `WifiConnection.status: StateFlow<ConnectionStatus>` (USB e Wi‑Fi)

| Estado | Campos | Significado | Sugestão de UI |
|---|---|---|---|
| `Idle` | — | Nenhum link pedido (ou o usuário desconectou). | Anel apagado. |
| `Connecting` | `target`, `attempt`, `lastError` | `attempt == 0`: primeira tentativa. `attempt ≥ 1`: o link **estava de pé e caiu**; o app está reconectando sozinho (1 s nas 10 primeiras, depois 3 s). `lastError` diz por que caiu / por que a última tentativa falhou. | `attempt == 0`: "Conectando…". `attempt ≥ 1`: "Reconectando (n)…" sem tirar o usuário da tela do controle. |
| `Connected` | `target`, `pcOs`, `host` | Hello concluído; estados fluindo. `target == "USB"` → cabo (adb reverse). `pcOs` termina em `", Mobilepad"` quando o PC tem o companion com extensões; `", TCP"` quando os estados vão pelo TCP. | Anel aceso na cor do link. |
| `Failed` | `reason` | A **primeira** tentativa falhou (o loop parou), **ou** um link de pé acabou de cair. No segundo caso o estado dura só até o loop publicar `Connecting(attempt ≥ 1)` (~imediato). | Erro só se continuar em `Failed`; se vier `Connecting(attempt≥1)` logo depois, trate como "reconectando". |

Compatibilidade: `Connecting` ganhou `attempt` e `lastError` com valores padrão; `when` exaustivos
existentes continuam compilando. Nenhum subtipo novo foi adicionado.

Transições:

```
Idle ─connect()→ Connecting(0) ─hello ok→ Connected ─queda→ Failed(reason) → Connecting(1, reason) → … → Connected
                       └─falhou em todos os hosts→ Failed(reason)   (para; não tenta de novo)
qualquer estado ─disconnect()→ Idle      (manda "despedida" ao PC se ele for Mobilepad)
```

"Queda" = o PC fechou o TCP, o envio falhou, **ou** (novo) o companion vinha mandando heartbeat e
ficou 2 s em silêncio (`WifiConnection.HEARTBEAT_TIMEOUT_MS`). Antes, um PC que sumia sem fechar o
TCP (Wi‑Fi caiu, notebook dormiu) deixava o app em `Connected` para sempre.

### 1.2 `WifiConnection.health: StateFlow<LinkHealth>` (novo)

| Campo | Tipo | Significado |
|---|---|---|
| `heartbeat` | Boolean | O host manda heartbeat (companion desta branch em diante). Só com `true` os campos abaixo valem e a queda silenciosa é detectada. Switch sysmodule e companions antigos: `false`. |
| `rttMs` | Float? | Ida e volta do canal de controle medida pelo PC (eco do heartbeat), em ms. Atualiza a cada 0,5 s. |
| `hostStalled` | Boolean | O PC ficou ≥ 1,2 s sem receber estado e **pôs o pad em neutro**. Se aparecer com `Connected`, o caminho telefone→PC está perdendo pacotes (UDP bloqueado, Wi‑Fi saturado). |
| `lastHostMessageAt` | Long | `System.nanoTime()/1e6` da última mensagem do PC (0 = nenhuma). Idade = agora − isso. |
| `reconnects` | Int | Quantas quedas desde o último `connect()`. |

Sugestão: indicador de qualidade com `rttMs` (verde < 10 ms, amarelo < 40 ms, vermelho acima ou
`hostStalled`). Não exibir nada quando `heartbeat == false`.

### 1.3 Entrada (`GamepadInput`)

| Membro | Uso pela UI |
|---|---|
| `hold(owner, mask, leftTrigger, rightTrigger, down)` | Controles com saída própria e duradoura (botões personalizados, travas). Cada `owner` segura sua saída: soltar outro controle com a mesma saída não a solta. `CustomOut.press(input, down, owner)` já usa isto com `owner = id do botão`. |
| `isHeld(owner)` | Um botão travado continua travado depois de uma rotação: ao recompor, comece com o anel aceso se `isHeld(id)`. Já feito em `CustomButtonsLayer`. |
| `resets: StateFlow<Int>` | Incrementa a cada `releaseAll()` (app saiu do primeiro plano, desconectar). Quem guarda aparência de "pressionado" (anel de trava) deve limpar quando mudar. Já feito em `CustomButtonsLayer`. |
| `touch { }` | Continua valendo para botões de face, sticks e D‑pad (último que escreve vence). |

Regras que a UI deve manter ao criar controles novos:

1. **Todo gesto que chama `onChange(true)` precisa chamar `onChange(false)` num `finally`.** Um
   composable removido no meio do gesto (rotação, troca ⇄ de layout, editor) é cancelado e, sem o
   `finally`, o botão fica preso no PC. `PadButton`, `Stick`, `DPad` e `FloatingStick` já fazem isso.
2. Saídas duradouras (travas, toggles) usam `hold(owner, …)`, nunca `touch { with(mask, true) }`.

## 2. PC (companion)

`CompanionServer`:

| Membro | Significado |
|---|---|
| `Sessions` | Telefones conectados agora. |
| `ParkedPads` | Pads de telefones que caíram **sem despedida**, mantidos neutros por `ReconnectHoldSeconds` (60 s, `--reconnect-hold`) para o mesmo telefone voltar no mesmo slot de jogador. |
| `SessionsChanged` | Disparado também quando um pad é estacionado, retomado ou removido, e quando uma sessão entra/sai de "parado". Pode vir de thread de timer. |

`PhoneSession` (por telefone): `Stalled` (pad posto em neutro por falta de estado),
`RttMs` (ms, `null` até o primeiro eco), `Resumed` (pegou o pad de uma conexão anterior),
`StaleDropped` (estados UDP descartados por chegarem fora de ordem), além dos já existentes
`IsUsb`, `PlayerIndex`, `LastInput`, `State`.

Sugestão para a janela do companion: "Telefone X — USB · 0,8 ms" / "Wi‑Fi · 6 ms" / "sem sinal
(controle em neutro)" quando `Stalled`; "aguardando reconexão (até 60 s)" para cada pad estacionado.

## 3. Tempos (constantes)

| Constante | Valor | Onde |
|---|---|---|
| Keep‑alive de estado do telefone | 200 ms | `WifiConnection.KEEPALIVE_MS` |
| Heartbeat do PC | 500 ms | `Protocol.HeartbeatMs` |
| Telefone considera o PC perdido | 2 000 ms sem heartbeat (só se já recebeu um) | `WifiConnection.HEARTBEAT_TIMEOUT_MS` |
| PC põe o pad em neutro | 1 200 ms sem estado (só telefones Mobilepad) | `PhoneSession.StallMs` |
| PC fecha a sessão | 10 s sem nenhuma mensagem (só Mobilepad) | `PhoneSession.DeadMs` |
| PC guarda o pad para reconexão | 60 s (`--reconnect-hold`) | `CompanionServer.ReconnectHoldSeconds` |
| Reconexão do telefone | 1 s × 10, depois 3 s | `RECONNECT_FAST_MS` / `RECONNECT_SLOW_MS` |
