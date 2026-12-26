# Bancada de perfis · S25 e Dell

[Arquitetura](../docs/ARQUITETURA-MULTIPROTOCOLO.md) · [Plano de construção](../docs/PLANO-MULTIPROTOCOLO.md) · [Contrato do Lab](SPEC.md)

**Objetivo.** Descobrir qual dispositivo o jogo realmente recebe em cada rota. A primeira campanha é Android → Linux. Registrar Windows, macOS, TV e consoles em linhas próprias, sem herdar a conclusão do Linux.

## Registro inicial de 25 de dezembro de 2026

| Verificação | Evidência | Resultado |
|---|---|---|
| Catálogo local de perfis | APK de desenvolvimento da revisão com catálogo, SHA-256 iniciado por `4321f06d2e9d` | Compilação concluída. 151 testes Android passaram, 22 no pacote Bluetooth. Ainda sem ensaio físico dessa compilação. |
| Wi-Fi real, antes do novo catálogo | S25 com Android 17 e Companion Linux no Dell | Um controle virtual como jogador 1. Comando no analógico e retorno ao centro observados no Linux. |
| Prévia real, antes do novo catálogo | APK de sensores `7e55e5055108` e Companion `d21eab75d68a` | Volante a 0%, três eixos de aceleração e rotação, sensores desligados. Falta virar e sacudir. |
| Quatro sessões | Clientes simulados no Companion Linux | Grade e leituras independentes. Falta repetir com quatro pessoas. |
| Bluetooth direto com o novo catálogo | Genérico, Xbox, DualSense, Switch Pro | Pendente nos quatro modos. |
| DualShock 4 direto ou virtual | Proposta | Aguardando implementação. |

Os prefixos identificam os binários desta bancada. Uma nova compilação pode gerar outro hash. Não usar apenas o rótulo 0.3.0 para comparar resultados.

## Preparação

1. Anotar versão do Android, modelo do aparelho, versão do sistema do computador, jogo e estado do Steam Input. Registrar o APK, o commit e se há mudanças locais.
2. Para testar **Bluetooth direto**, desconectar o app da sessão Wi-Fi ou USB do Companion. Manter a conexão ADB se o Lab precisar dela. O app pausa o envio Bluetooth quando o Companion recebe os comandos.
3. Usar um controle por vez na primeira rodada. Conferir qual dispositivo de entrada apareceu e qual desaparece ao desconectar. O [observador Linux](../pc-companion/Linux/Lab/EvdevObserver.cs) prefere o nome Mobilepad e pode escolher outro joystick. Ele usa um mapeamento HID comum. Se os eixos ou botões não coincidirem, verificar os eventos físicos antes de declarar perdas.
4. No Lab automatizado, o computador que executa a bateria precisa enxergar o celular pelo ADB. Um cabo no Galaxy Book e uma sessão Wi-Fi no Dell permitem uso normal, mas não dão ADB ao Dell.

No computador de teste, registrar o ambiente antes e depois de conectar. Usar apenas o dispositivo de jogo identificado. Remover endereços pessoais antes de publicar relatórios.

```sh
git rev-parse --short HEAD
git status --short
sha256sum android/app/build/outputs/apk/debug/app-debug.apk
adb devices -l
uname -r
grep -E '^(I:|N:|H:)' /proc/bus/input/devices
mobilepad-companion --doctor
```

O diagnóstico do Companion lista seus controles virtuais. A ausência de controle virtual é normal quando o jogo usa Bluetooth direto.

## Rodada por perfil

| ID | Escolha no app | Comprovação adicional |
|---|---|---|
| `generic` | Genérico | Direcional, gatilhos, combinação de botões e teclado em uma caixa de texto vazia. |
| `xbox` | Xbox | Separar os dois gatilhos, conferir o mapeamento no jogo e testar retorno de vibração. |
| `playstation` | DualSense | Verificar se o destino pede calibração e passa ao relatório completo. Conferir movimento e vibração separadamente. |
| `switch` | Switch Pro | Testar no PC o mapeamento das posições, inicialização e indicador de jogador quando disponível. Não concluir nada sobre um Switch físico a partir do PC. |
| `dualshock4` | Futuro DS4 | Quando implementado, separar suporte genérico de suporte nativo no jogo. Testar touchpad, sensores e retorno individualmente. |

Em cada linha, executar na ordem:

1. **Descoberta.** Selecionar o modo, conferir o anúncio, parear e registrar nome, transporte, driver e tipo reconhecido pelo sistema.
2. **Entrada.** Pressionar e soltar cada botão. Fazer círculos com os dois analógicos, pressionar os dois gatilhos juntos e voltar ao centro. No Linux, o eixo Y invertido pode ter centro em −1.
3. **Jogo.** Conferir uma ação real, inclusive um toque curto e dois botões simultâneos. Repetir com a tradução do Steam Input desligada e ligada quando aplicável. Informar se a tradução foi necessária.
4. **Retorno.** Acionar vibração pelo jogo, confirmar no celular e conferir que para ao desconectar. Se o jogo não permitir testar, registrar como pendente.
5. **Retomada.** Reconectar três vezes pelo aparelho salvo. Alternar clássico → LE → clássico. Verificar ID correto, ausência de teclas presas, controle duplicado ou necessidade de novo pareamento.
6. **Perfil desconhecido.** Em dados descartáveis de teste, conferir se um ID ausente do catálogo seleciona o genérico tanto na tela quanto ao reconectar.
7. **Caminho misto.** Com Bluetooth ativo, conectar o Companion. Conferir um único comando por toque. Encerrar a sessão de rede e testar a retomada do Bluetooth.

### Movimento no Companion

- **Volante.** Centralizar. Inclinar para ambos os lados, voltar ao centro e conferir a barra com sinal, o eixo virtual e a reação no jogo.
- **Sacudir.** Ativar a função e escolher o botão. Apertar o mesmo botão na tela sem mover o telefone. O painel não deve indicar uma sacudida. Depois sacudir e conferir o indicador, a pressão e a soltura.
- **Movimento.** Ativar o sensor completo, girar um eixo por vez e observar as leituras. Desligar o sensor e conferir o aviso. Com a sessão aberta, interromper apenas a prévia em um cliente de teste e conferir que os valores somem após 750 ms. A leitura no painel não confirma movimento no jogo.
- **Quatro jogadores.** Identificar os quatro cartões, movimentar dois ao mesmo tempo e provocar uma queda involuntária de um jogador. Verificar neutro, retorno ao mesmo lugar dentro dos 60 s padrão e continuidade dos demais. O botão Desconectar encerra a sessão de propósito e dispensa a reserva.

## Automação e evidência

Testes locais, a partir da raiz do projeto, com os requisitos de [CONTRIBUTING.md](../CONTRIBUTING.md):

```sh
(cd android && bash gradlew :app:testDebugUnitTest :app:assembleDebug)
dotnet test pc-companion/Tests -c Release
```

Para a bateria Linux, fechar a instância anterior do Companion fora de uma partida. Iniciar **uma** das linhas por vez e estabelecer a conexão escolhida em até 30 s. No Bluetooth o Companion atua como observador. Verificar se saíram linhas de resultados. Uma segunda instância pode apenas exibir o endereço do servidor já aberto.

```sh
mobilepad-companion --battery bt
mobilepad-companion --battery wifi
mobilepad-companion --battery usb
```

Guardar contagem, perdas, P50, P95, P99 e incerteza junto dos dados brutos. A bateria curta serve para regressão. Para estudar a cauda da distribuição, aumentar as amostras e repetir em condições comparáveis. O teste de queda sem aviso não roda automaticamente no Bluetooth. A medição não inclui o tempo entre o dedo tocar o vidro e o sensor registrar o toque, nem a renderização do jogo.

## Como registrar o veredito

Copiar [a ficha CSV](perfil-modelo.csv) para o diretório da execução. Uma linha por combinação de binário, perfil, transporte, sistema e jogo. Para cada recurso, usar `passou`, `falhou`, `pendente` ou `nao_aplicavel`. Quando falhar, anotar a primeira etapa e o caminho relativo da evidência. Um resultado parcial deve dizer o que funciona, por exemplo, “botões e eixos funcionaram via Steam Input, giroscópio pendente”.
