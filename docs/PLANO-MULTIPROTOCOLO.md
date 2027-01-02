# Plano de construção · do Bluetooth direto ao DS4

[Arquitetura e evidências](ARQUITETURA-MULTIPROTOCOLO.md) · [Ensaios no S25 e no Dell](../labs/PERFIS.md)

**Primeira decisão a tomar com dados.** O Dell reconhece o perfil que o S25 anuncia ou trata o telefone como um controle genérico? Registrar isso para cada modo antes de prometer suporte por modelo. A resposta decide se vale investir na rota direta ou na virtual para um jogo específico.

## Entregas em ordem de dependência

| Etapa | Trabalho | Como decidir se pode avançar |
|---|---|---|
| 0 · realizada no código | Centralizar os quatro modos em [BtProfile.kt](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/BtProfile.kt). Usar o mesmo catálogo na tela, na seleção e ao recuperar preferências. | Compilar e passar os [testes dos IDs, persistência, fábrica e transporte](../android/app/src/test/java/io/github/pedropasinn/mobilepad/bt/BtProfileTest.kt). O ensaio no aparelho é a etapa seguinte. |
| 1 · próxima | Executar a matriz Bluetooth no S25 e Dell. Validar reconhecimento e retorno por perfil. | Registrar o dispositivo, os recursos observados e o primeiro ponto de falha. Corrigir seleção do observador quando ambígua. |
| 2 · base para DS4 | Separar a sessão Bluetooth do ciclo da tela, preservar os parâmetros dos pedidos HID e encerrar os emissores na troca. | Alternar entre clássico e LE, reconectar um aparelho salvo e verificar que não há envios da sessão anterior. |
| 3 · experimento direto | Criar o perfil DS4 em Kotlin, restrito a testes até haver evidência. | Distinguir pareamento, gamepad funcional e reconhecimento específico como DS4. Confirmar cada recurso no destino. |
| 4 · alternativa para PC | Se o jogo requerer DS4 com movimento ou o caminho direto falhar, prototipar a saída virtual no Linux. | Confirmar com um jogo que identifique o tipo do controle e consuma os sensores. Manter a saída Xbox 360 como padrão. |
| 5 · expansão | Repetir por sistema, jogo e versão. Considerar Joy-Con, USB HID nativo ou adaptador conforme demanda comprovada. | Registrar a combinação exata aprovada, suas limitações e um caminho de retorno. |

O trabalho da etapa 4 pode começar a partir da etapa 1 se um jogo no Dell for prioritário. Não depende de o Android conseguir representar um DS4 diretamente.

## Etapa 2 · contratos da sessão

Hoje `MainActivity` escolhe o perfil, observa o jogador do Switch e coordena a rota. A proposta é extrair essas responsabilidades aos poucos, sem trocar a representação dos comandos.

| Componente proposto | Entrada | Saída e responsabilidades |
|---|---|---|
| `ProfileSession` | ID, aparelho salvo opcional, eventos do Android | Possui uma única instância ativa de `HidProfile`. Mantém estado, motivo de falha e geração da sessão. |
| `ReportRequest` | Tipo, ID, tamanho solicitado e deslocamento quando disponível | Distingue leitura de entrada e de configuração. O transporte mantém os parâmetros que hoje se perdem ao passar somente o ID. |
| `ProfileCapabilities` | Recursos declarados no perfil e fatos da sessão | Separa movimento previsto, solicitado pelo destino e observado no jogo. A UI não deve inferir suporte pela marca. |
| `InputRouter` | Estado de jogo, teclado, movimento e estado dos links | Escolhe uma saída principal para comandos. O painel e o Lab podem observar em paralelo. Bloqueia retorno atrasado de uma rota inativa. |

Sequência proposta para trocar de perfil enquanto o jogador segura um botão:

1. Bloquear novos comandos para a rota antiga. Se ainda estiver disponível, soltar botões, eixos e teclas. Parar vibração e limpar a amostra do sensor.
2. Invalidar callbacks antigos, cancelar as coletas, fechar filas e temporizadores e remover o registro Bluetooth anterior. Restaurar nome e classe quando aplicável.
3. Resolver o novo ID, criar o perfil e registrar apenas o transporte correto. Tratar falta de permissão, anúncio BLE indisponível e rejeição do registro separadamente.
4. Aguardar o destino e a inicialização do perfil. Iniciar em neutro e enviar o estado corrente válido. Persistir o aparelho com seu perfil após conexão efetiva.
5. Se falhar, devolver uma ação de recuperação. Não apagar pareamentos automaticamente. Oferecer reconectar, voltar ao genérico ou usar o Companion.

**Pontos concretos de revisão.** Em [BluetoothGamepad](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/BluetoothGamepad.kt), o callback clássico recebe tipo e tamanho, mas a interface `onGetReport` recebe apenas o ID. Em [PacedSender](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/PacedSender.kt), o laço espera indefinidamente. Verificar o encerramento e testar repetidas trocas de perfil. Em [SwitchProProfile](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/SwitchProProfile.kt), testar comandos truncados, comprimentos inválidos e parada do agendador. São tarefas futuras.

## Etapa 3 · primeiro DualShock 4 direto

A identidade persistida será `dualshock4`. Preservar `playstation` para os aparelhos DualSense já salvos. O destino inicial é um PC Linux. O protocolo e o transporte precisam ser reconhecidos juntos.

1. **Referência.** Usar um controle DS4 disponível para comparação ou vetores de teste com origem e licença registradas. Anotar transporte, nome, driver, botões físicos e recursos lidos pelo aplicativo. Não extrapolar de uma captura USB para Bluetooth.
2. **Prova mínima.** Avaliar o HID clássico do Android. Confirmar primeiro o que o Dell identifica e quais pedidos ele envia. Se o sistema só fornecer gamepad genérico, registrar compatibilidade parcial mesmo quando todos os botões funcionarem.
3. **Implementação.** Escrever `DualShock4Profile : HidProfile` e separar o empacotamento puro da sessão. Incluir relatórios de entrada, configuração e saída que tenham evidência. Testar centro, extremos, diagonais e soltar. Manter o transporte fora do codec.
4. **Recursos independentes.** Conferir vibração, luz, bateria, acelerômetro, giroscópio e dois contatos do touchpad individualmente. Só exibir os que passarem. Um gesto de touchpad não pode pressionar botões do layout por baixo.
5. **Integração.** Adicionar uma entrada a `BtProfile`, tratar os casos exaustivos da UI e do estado pronto, definir símbolos e disponibilidade de movimento, traduzir as etiquetas, testar o seletor em pé e deitado e atualizar a lista de IDs esperados. Cinco modos podem exigir uma segunda linha na tela.
6. **Decisão.** Se o host não expõe o dispositivo esperado, manter o experimento fora do seletor de produção e documentar o motivo. Não registrar um perfil vazio para simular suporte.

## Etapa 4 · alternativa no Companion Linux

```mermaid
flowchart TD
    S["Sessão do jogador"] --> P{"Perfil de saída por jogo"}
    P -->|Padrão| X["Xbox 360 via uinput"]
    P -->|Proposto| V["DS4 via UHID"]
    S -->|Prévia tipo 39| D["Painel"]
    F["Movimento de jogo negociado"] -.-> V
    V --> G["Jogo ou API de entrada"]
    X --> G
    G --> R["Retorno por sessão"]
    R --> S
```

- **Seleção.** Começar com a escolha no PC antes de criar o controle. Hoje `PhoneSession` chama `IPlatform.CreatePad(Slot)` antes de concluir a negociação. Uma seleção feita depois exige adiar a criação ou reconectar explicitamente. Não trocar o dispositivo no meio da partida sem aviso.
- **Compatibilidade.** Preservar `IVirtualPad.Update(ControllerState)`. Prototipar uma interface adicional para os recursos específicos e um criador Linux para UHID. Se o recurso estiver indisponível, mostrar a causa e oferecer Xbox 360. Manter Windows e clientes antigos no caminho atual.
- **Dados.** Negociar uma capacidade adicional para movimento de jogo antes de transmitir. Definir versão, frequência, sequência, relógio, escala dos eixos, validade e restauração do neutro. Especificar o formato em [PROTOCOL.md](PROTOCOL.md) e testar os dois extremos antes de atribuir um número de mensagem. O tipo 39 continua exclusivo da prévia.
- **Multiplayer.** Vincular a saída à sessão e ao lugar do jogador. Ao recuperar um controle reservado após queda, conferir se o perfil anterior ainda coincide. Não devolver um Xbox a quem pediu DS4. Nunca deixar as duas saídas enviando o mesmo comando.
- **Validação.** Testar com e sem a tradução do Steam Input, registrando como o jogo viu o dispositivo. Verificar acesso ao UHID, desligamento, reconexão e retorno de vibração. Se a meta for somente movimento em um emulador compatível, ensaiar primeiro o DSU já disponível.

## Decisões adiadas e limites do produto

| Alternativa | Quando investigar | O que continua em aberto |
|---|---|---|
| USB Gadget | Quando for necessário jogar por cabo sem ADB e sem Companion | Funções USB e permissões do modelo e do kernel. Verificar num telefone de laboratório. |
| Adaptador USB próprio | Quando o destino não puder executar o Companion e o celular não conseguir se apresentar diretamente | Custo, alimentação, atualização, latência e suporte efetivo em cada plataforma. |
| ROM ou serviço privilegiado | Somente com um bloqueio concreto e reproduzível do Android | Compatibilidade por aparelho, manutenção e recuperação. Fora do plano do S25 principal. |
| Remote Play | Quando a meta for jogar remotamente em um console | Trata-se de outra forma de acesso, com requisitos próprios. Ver [roadmap anterior](ROADMAP.md). |

Antes de uma distribuição ampla, separar o pareamento de rede do ID usado para reservar lugar. Um ID de jogador não deve autorizar por si só teclado ou abertura de programas. Prever aprovação local, permissões por aparelho e revogação.

Feito em janeiro de 2027: o teclado pela rede pede aprovação local por aparelho (`KeyboardAccess`). Ainda falta uma chave de pareamento separada do ID, que continua passando sem cifra no Wi‑Fi, a mesma aprovação para abrir programas e a revogação pela janela.

## O que a conversa de referência acrescentou

A proposta inicial considerou aplicar uma biblioteca comum, um receptor e um adaptador. Depois de examinar a estrutura Kotlin, a recomendação passou a aproveitar `HidProfile`. Esta revisão adota essa conclusão e antecipa a validação dos perfis Xbox e DualSense já implementados. Entre os projetos sugeridos para estudo estão ESPP, GP2040-CE, JoyCon Droid e phone-gamepad. Conferir a licença e o transporte de cada implementação antes de reutilizar material. Nenhuma dessas bibliotecas é dependência nova.
