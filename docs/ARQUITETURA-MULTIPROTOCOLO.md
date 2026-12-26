# Mobilepad · um celular, vários tipos de controle

**Decisão de projeto · 25 de dezembro de 2026.** Para jogar sem instalar um receptor no computador, a primeira entrega é validar os quatro perfis Bluetooth do Android. O próximo perfil proposto é o DualShock 4 (DS4). Para jogos que precisam de movimento no Linux, há um segundo caminho, o controle virtual no Companion.

[Plano de construção](PLANO-MULTIPROTOCOLO.md) · [Roteiro de validação](../labs/PERFIS.md) · [Protocolo de rede](PROTOCOL.md) · [Vários jogadores](VARIOS-CONTROLES.md)

## O que estamos construindo

O jogador escolhe **onde jogar** e **qual controle o jogo deve reconhecer**. O app oferece as combinações que consegue emitir. A tela deve distinguir uma tentativa de pareamento, uma conexão ativa e um jogo que efetivamente recebeu os comandos.

Exemplo do botão inferior. O layout pode desenhar A, B ou ×. O toque entra uma vez no estado comum. O perfil traduz a posição para o relatório esperado pelo destino. A resposta do jogo pode acionar a vibração. Mudar o desenho, o formato do relatório e o dispositivo que o computador identifica são três operações distintas.

### Duas rotas para o mesmo jogo

```mermaid
flowchart LR
    I["Toque, controle físico e macros"] --> S["ControllerState"]
    M["Sensores"] --> T["Volante e sacudir"]
    T --> S
    S --> R{"Saída de jogo"}
    R -->|Direta| B["HidProfile no Android"]
    B --> C["Bluetooth clássico ou LE"]
    C --> H["Sistema do jogador"]
    R -->|Assistida| W["Wi-Fi ou USB com ADB"]
    W --> P["PhoneSession no Companion"]
    P --> X["Xbox 360 virtual"]
    X --> H
    H --> J["Jogo"]
    M -->|IMU quando suportada| B
    M -->|Prévia tipo 39| D["Indicadores no Companion Linux"]
    P -. proposta .-> V["DS4 virtual por UHID"]
    V -.-> H
```

**Leitura do desenho.** A saída direta termina no Bluetooth do aparelho de destino. Na assistida, o sistema operacional vê o dispositivo criado pelo Companion. A linha pontilhada depende de trabalho futuro. O painel de sensores termina no Companion. Um jogo pode receber movimento por outro caminho, como DSU em um emulador configurado para isso.

## Estado verificado

Base da revisão local `revisao/ui-e-ajustes`, commit `1e42cac` mais alterações locais. A referência local `origin/main` em `4fe825f` continha os perfis genérico e Switch. A análise anterior da versão pública sugeriu acrescentar Xbox e DualSense. Ambos estão presentes nesta revisão. A versão exibida, 0.3.0, sozinha não identifica a compilação.

| Rota ou perfil | Implementação atual | Limite da evidência |
|---|---|---|
| Genérico · `generic` | HID clássico com controle e teclado | Há resultados históricos no Lab. Repetir no conjunto atual de aparelhos. |
| Xbox · `xbox` | HID sobre Bluetooth LE, gatilhos e retorno de vibração | Falta validar o reconhecimento por sistema e jogo. Bluetooth LE não equivale a Xbox Wireless do console. |
| DualSense · `playstation` | Bluetooth LE, relatório curto e relatório completo após pedido de calibração | A identidade informada não garante que o sistema carregue o driver esperado. Conferir movimento e retorno no host. |
| Switch Pro · `switch` | HID clássico, subcomandos, calibração, número do jogador, movimento e vibração simplificada | No S25 com Android 17, o projeto não consegue ajustar a classe Bluetooth pelo método usado até Android 13. Separar teste no PC de teste no Switch. |
| Companion Linux | Wi-Fi ou ADB, controle Xbox 360 via `uinput`, grade, apelidos e prévia dos sensores | S25 e Dell confirmados por Wi-Fi. O controle virtual não possui giroscópio. |
| Cabo direto (Linux) | Modo acessório do Android (AOA), sem depuração USB: `AccessoryBridge.cs` ↔ `AccessoryLink.kt` levam a mesma conexão TCP | Confirmado no S25 em 26/12/2026; ida e volta p50 de 0,92 ms, contra 2,24 ms por ADB. |
| Companion Windows | Controle Xbox 360 via ViGEmBus | A grade dinâmica e a prévia descritas aqui são da janela Linux. |
| DualShock 4, Joy-Con, USB HID direto | Propostas | Sem implementação de produção nesta revisão. A experiência com AOA não cria um gamepad HID. |

Os quatro perfis do catálogo são **alternativas para um celular**. A grade de quatro jogadores recebe **quatro sessões independentes**. Para jogos no PC, o modo Xbox Bluetooth e o Xbox 360 virtual são rotas diferentes.

### O que os testes no Dell demonstraram

- No S25 com Android 17, o aplicativo conectado por Wi-Fi criou o controle Xbox 360 virtual no Dell. O movimento do analógico chegou ao dispositivo de entrada e os eixos voltaram ao centro.
- Depois da atualização dos sensores, o painel mostrou o volante centralizado, aceleração e rotação nos três eixos e o estado desligado. Virar e sacudir fisicamente, e observar o efeito dentro de um jogo, continuam pendentes.
- A grade foi exercitada com clientes simulados, inclusive com saída de jogadores, apelido e expiração dos dados. O ensaio com quatro celulares físicos ainda está aberto.
- O catálogo Kotlin desta revisão foi feito **depois** da instalação do APK de sensores. Rodar a bancada com o novo APK antes de promover os resultados para essa compilação.

## Como o código está dividido

Os caminhos Android abaixo partem de [mobilepad/](../android/app/src/main/java/io/github/pedropasinn/mobilepad/). O protocolo Bluetooth e o protocolo de rede têm contratos próprios.

| Responsabilidade | Código de referência | Contrato |
|---|---|---|
| Entrada | [GamepadInput](../android/app/src/main/java/io/github/pedropasinn/mobilepad/input/GamepadInput.kt), [ControllerState](../android/app/src/main/java/io/github/pedropasinn/mobilepad/protocol/ControllerState.kt) | Botões, quatro eixos de 16 bits e dois gatilhos de 0 a 255. Estado neutro explícito. |
| Seleção | [BtProfile](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/BtProfile.kt), [BluetoothPage](../android/app/src/main/java/io/github/pedropasinn/mobilepad/ui/BluetoothPage.kt) | Catálogo com ID persistido, transporte, ordem e fábrica. A UI fornece os textos, cores e ícones. |
| Perfil | [HidProfile](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/HidProfile.kt) | Recebe estado, teclado e movimento conforme o perfil. Interpreta pedidos e saídas do destino. Envia via HidLink. |
| Conexão | [BluetoothGamepad](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/BluetoothGamepad.kt), [BleHidServer](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/BleHidServer.kt) | Registro clássico por SDP ou serviço GATT em LE. A identidade anunciada deve corresponder ao perfil. |
| Ritmo | [PacedSender](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/PacedSender.kt), [StateQueue](../android/app/src/main/java/io/github/pedropasinn/mobilepad/protocol/StateQueue.kt) | Evitar fila de posições antigas preservando toques curtos. O Switch mantém seu envio periódico próprio. |
| Preferências | [SavedHosts](../android/app/src/main/java/io/github/pedropasinn/mobilepad/bt/SavedHosts.kt) | Um aparelho pode ter vários perfis. O par endereço e ID distingue as entradas. Preservar os IDs entre atualizações. |
| Movimento | [MotionController](../android/app/src/main/java/io/github/pedropasinn/mobilepad/motion/MotionController.kt), [MotionPreview](../android/app/src/main/java/io/github/pedropasinn/mobilepad/motion/MotionPreview.kt) | Volante gera eixo, sacudir gera botão. A leitura de acelerômetro e giroscópio segue um fluxo separado. |
| Rede | [WifiConnection](../android/app/src/main/java/io/github/pedropasinn/mobilepad/net/WifiConnection.kt), [PhoneSession](../pc-companion/Core/PhoneSession.cs) | Descoberta, negociação, estado, retorno e diagnóstico por sessão. |
| Controle virtual | [Platform](../pc-companion/Core/Platform.cs), [PlayerSlots](../pc-companion/Core/PlayerSlots.cs) | Um dispositivo por sessão, com lugar estável quando disponível. O jogo devolve vibração e indicador de jogador quando suportados. |
| Painel Linux | [PlayerGrid](../pc-companion/Linux/Gui/PlayerGrid.cs), [SensorStrip](../pc-companion/Linux/Gui/SensorStrip.cs) | Até quatro controles por página. O painel observa as leituras e não cria comandos. |

### Troca de perfil e reconexão

```mermaid
sequenceDiagram
    actor U as Jogador
    participant A as Android
    participant P as BtProfile
    participant B as BluetoothGamepad
    participant H as Destino
    U->>A: Escolher perfil ou aparelho salvo
    A->>P: Resolver ID
    alt Perfil diferente
        P-->>A: Nova instância HidProfile
        A->>B: Selecionar perfil
        B->>B: Parar e registrar novamente se ativo
    else Mesmo perfil
        A->>B: Reutilizar instância
    end
    B->>H: Anunciar e parear
    H-->>B: Pedir relatórios do perfil
    B->>H: Enviar comandos
    H-->>B: Retorno quando suportado
```

O perfil ativo pertence ao gerenciador Bluetooth. O catálogo não guarda links, filas ou estado de jogadores. O ID histórico `playstation` continua significando DualSense. Um DS4 precisa de outro ID. Um valor desconhecido seleciona o genérico. O Android ou o destino pode guardar o descritor antigo, portanto o roteiro registra se foi necessário parear de novo.

A [MainActivity](../android/app/src/main/java/io/github/pedropasinn/mobilepad/MainActivity.kt) ainda coordena a sessão. Quando o Companion assume o controle, o app envia neutro e solta teclas no Bluetooth. A conexão Bluetooth pode continuar aberta. Ao evoluir a troca de rota, conferir também a interrupção de movimento, a vibração e o primeiro estado após a retomada.

## Decisões para a próxima implementação

1. **Manter o Kotlin e o C# existentes.** Dar a cada perfil uma implementação isolada e compartilhar casos de teste entre linguagens. Considerar uma biblioteca comum somente se a duplicação dos codecs justificar a migração.
2. **Preservar o estado básico.** A mensagem de estado tipo 1 tem 12 bytes. Touchpad, bateria, indicador luminoso e amostras de movimento precisam de contratos opcionais. Não alterar o tamanho para clientes antigos.
3. **Separar prévia e controle.** No Linux, o tipo 39 é negociado no início da conexão. A prévia usa TCP, intervalo nominal de 40 ms em atividade e expira após 750 ms. Não usá-la como fonte de mira. O tipo 17 legado segue disponível para destinos compatíveis. Ver [formatos e unidades](PROTOCOL.md).
4. **Avaliar o DS4 direto primeiro.** Provar identificação e entrada no Dell antes de implementar recursos extras. Se apenas o modo genérico funcionar, registrar isso e seguir para a alternativa virtual quando ela atender ao jogo.
5. **Não exigir root, ROM ou adaptador no caminho principal.** O S25 precisa continuar utilizável como telefone. Pesquisa de USB Gadget fica para um aparelho de laboratório com suporte verificado. Um adaptador externo é outra opção de produto.
6. **Tratar consoles físicos separadamente.** Um perfil no PC não comprova aceitação pelo console. O Switch com Atmosphère usa [módulo próprio](../switch-sysmodule/README.md). Remote Play, quando disponível, é uma sessão remota. Nenhum desses testes comprova conexão nativa ao Xbox, PS4 ou PS5.

## Referências e limites

O [manual do GameSir G8 Plus](https://gamesir.com/pages/tutorial-how-to-connect-g8-plus) e as [perguntas frequentes da GameSir](https://gamesir.com/support/faq) motivam a escolha por perfil e conexão. A [descrição da Microsoft](https://www.xbox.com/en-US/accessories/controllers/xbox-wireless-controller) distingue Bluetooth e Xbox Wireless. A [Sony](https://blog.playstation.com/2020/08/03/playstation-5-answering-your-questions-on-compatible-ps4-peripherals-accessories/) explica os limites de controles anteriores em jogos de PS5.

O desenho acima descreve o Mobilepad. A comparação com a GameSir se baseia nos modos documentados publicamente. Não pressupõe acesso ao firmware da fabricante.
