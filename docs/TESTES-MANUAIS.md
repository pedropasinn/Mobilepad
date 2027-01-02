# Roteiros de teste manual

Para comparar os perfis Bluetooth no Android, validar sensores e registrar resultados por jogo, use a [bancada de perfis](../labs/PERFIS.md).

Passo a passo para o que só se confere com o aparelho na mão. Cada passo traz o resultado
esperado; anote o que for diferente (com foto da tela, se der) e a versão testada.

## 1. iPhone ou iPad

O app de iPhone ainda não rodou num aparelho de verdade: só no simulador do CI.

**O que é preciso:** um iPhone/iPad com iOS 16 ou mais novo, uma conta Apple (a gratuita serve)
e um computador com o companion na mesma rede Wi‑Fi.

### 1.1 Instalar

Escolha um caminho:

- **Pelo `.ipa` da versão publicada:** instale o SideStore ou o AltStore no aparelho (cada um
  explica como no próprio site) e abra nele o `Mobilepad-<versão>.ipa`. Ele assina com a sua conta
  Apple; com conta gratuita a assinatura vale 7 dias e precisa ser renovada.
- **Num Mac com Xcode 15 ou mais novo:** `brew install xcodegen`, depois `cd ios && xcodegen generate`
  e `open Mobilepad.xcodeproj`. Em *Signing & Capabilities* escolha a sua conta em *Team*, ligue o
  aparelho no cabo e aperte Run.

| Passo | Esperado |
|---|---|
| Abrir o app pela primeira vez | Aparece o guia de configuração por cima da tela de conexão |
| Fechar o guia pelo botão de concluir | Fica a tela de conexão, com o botão do guia no alto |
| Primeira busca ou conexão | O iOS pede permissão de **rede local**. Aceite |

Se a permissão de rede local foi negada, nada é encontrado e a conexão falha. Ela se reativa em
*Ajustes › Privacidade e Segurança › Rede Local › Mobilepad*.

### 1.2 Conectar

| Passo | Esperado |
|---|---|
| Tocar em *Procurar na rede* | Em até uns 2 s aparece o computador com o nome dele |
| Tocar no computador | Abre o controle. O companion mostra o aparelho conectado |
| Desconectar e voltar à tela de conexão | O computador aparece na lista **antes de procurar** (lembrado) |
| Tocar nele de novo | Conecta direto, sem buscar |
| Apontar a **Câmera** do iPhone para o QR do companion | Surge a sugestão de abrir no Mobilepad; tocando, ele conecta |
| Digitar `IP:47800` e tocar em *Conectar* | Conecta |
| Desligar o companion e tocar no computador lembrado | Aparece uma mensagem de erro, sem travar |

### 1.3 Jogar

Num jogo ou num testador de controle no PC (por exemplo, o painel de controles do Steam):

| Passo | Esperado |
|---|---|
| Cada botão, gatilho, direcional e os dois analógicos | Cada um aparece no PC; o analógico vai até o fim nos 4 lados |
| Dois botões ao mesmo tempo | Os dois aparecem juntos |
| Um jogo com vibração | O iPhone vibra junto |
| Controle físico (Bluetooth) ligado ao iPhone | A tela de conexão mostra o nome dele; os botões dele chegam ao PC |
| Atraso | Tocar e olhar o PC: não deve dar para perceber atraso. Se der, anote se é no Wi‑Fi 2,4 ou 5 GHz |
| Bloquear a tela e voltar | O app volta conectado ou mostra que caiu, sem fechar sozinho |

## 2. Mac (celular Android como controle Bluetooth)

No Mac não há companion: o celular Android aparece como um controle Bluetooth comum.

| Passo | Esperado |
|---|---|
| No Mobilepad (Android): *Conectar › Bluetooth*, deixar visível | O celular entra em modo de pareamento |
| No Mac: *Ajustes do Sistema › Bluetooth*, parear com o nome do celular | Pareia e fica *Conectado* |
| Abrir um jogo da Steam ou um testador de controle baseado em SDL | O controle aparece como gamepad genérico; todos os botões e analógicos respondem |
| Um jogo que só aceita controles da Apple (Game Controller) | Anote se ele enxerga ou não: é o ponto em aberto |
| Teclas de PC de uma macro | Viram teclas de verdade no Mac |
| Desligar o Bluetooth do celular e religar | O Mac reconecta sem parear de novo |

## 3. Windows (companion)

O companion de Windows compila no CI, mas nunca foi executado.

**Antes:** instale o driver ViGEmBus e o .NET 8 Desktop Runtime (links no README). Para o cabo USB,
o `adb` precisa estar no `PATH` ou em `C:\platform-tools`.

| Passo | Esperado |
|---|---|
| Abrir `MobilepadCompanion-<versão>.exe` | Abre a janela com o QR code e o endereço `IP:47800` |
| Primeira abertura | O Firewall do Windows pergunta: permita em **redes privadas** |
| Abrir o `.exe` de novo com ele já aberto | Aparece um aviso de que já está rodando, com a porta, e **não** abre uma segunda cópia |
| Botão do guia de configuração na janela | Abre o guia com as instruções e o QR |
| No celular: ler o QR | Conecta; o Windows ganha um controle de Xbox 360 (*Configurar controladores USB para jogos*) |
| No celular: *Conectar via USB*, com depuração USB ligada | Conecta pelo cabo |
| Um jogo com vibração | O celular vibra |
| Dois celulares ao mesmo tempo | Cada um vira um controle, com número de jogador próprio |
| Fechar a janela | O controle virtual some do Windows |

Se o Windows SmartScreen bloquear o `.exe` (não é assinado), use *Mais informações › Executar assim
mesmo* e anote isso.

Teclado pela rede (com um celular que nunca usou o cabo neste PC):

| Passo | Esperado |
|---|---|
| Conectar pelo Wi‑Fi e usar uma macro com tecla do PC | A tecla não sai. Aparece o botão *Liberar teclado* no cartão dos dispositivos, sem cobrir o texto |
| Clicar no botão e repetir a macro | O botão some e a tecla sai |
| Fechar e abrir o companion, repetir a macro | A tecla sai sem perguntar |

## 4. Quatro controles no Dolphin (Linux)

**O que é preciso:** dois celulares com o app desta versão, dois controles Bluetooth (PS4, GameSir),
o companion desta versão e o Mario Kart Wii com `GameSettings/RMC.ini` (só GameCube). Antes de
começar, rode `tools/coletar-caso.sh inicio` e, no fim, `tools/coletar-caso.sh fim`.

| Passo | Esperado |
|---|---|
| Ligar os dois celulares no cabo e rodar `mobilepad-companion --doctor` | Os dois aparecem como "ok", com vagas 1 e 2 e controles `Microsoft X-Box 360 pad` e `… pad 2` |
| Abrir o Mario Kart Wii pelo ES-DE | O Dolphin abre só depois dos dois controles; a segunda tela não sobe |
| Jogar uma corrida com os quatro | Cada controle move um só jogador, sem toques repetidos |
| Puxar o cabo do celular 2 por 5 s e religar | O jogador 4 para e volta; não some do jogo nem troca com o 3 |
| Puxar o cabo do celular 2 por 30 s e religar | Igual: o PC segura o controle por 60 s |
| Fechar e reabrir o app do celular 1 | Volta como jogador 3 |
| Repetir com os celulares no Bluetooth, com "Áudio" do PC ligado | O app avisa para desligar o áudio |
| Desligar o áudio e repetir | Conecta uma vez só por celular; sem rajadas |

## 5. Desconexão ao sair (Android)

Os testes automáticos simulam o Android; a economia de bateria de cada fabricante só se vê no aparelho.
Em *Ajustes → Ao sair do app*, escolha 1 min. Repita no cabo, no Wi‑Fi e no Bluetooth.

| Passo | Esperado |
|---|---|
| Conectar, ir para a tela inicial e voltar em 30 s | Continua conectado |
| Conectar, ir para a tela inicial e esperar 1 min | O companion registra que o celular encerrou a conexão; a notificação some |
| Conectar, bloquear a tela e esperar 10 min sem tocar | Desconectado. Anote o atraso: com a tela apagada o Android pode adiar o alarme |
| Conectar por Wi‑Fi, sair do app, desligar o roteador por 10 s e religar | Desconecta 1 min depois de sair, não mais tarde |
| Abrir o leitor de QR e ficar 2 min nele | Não desconecta |
| Jogar 10 min sem sair | Não desconecta |
| Exportar os ajustes, mudar a skin e importar o arquivo, conectado | A skin volta e a conexão continua |
