# Changelog

## Próxima versão

- App: Exportar e Importar os ajustes do controle (arranjos, predefinições editadas, perfis de jogo, macros, movimento e aparência), para levar a outro celular. Fica em Controle, junto dos arranjos. Importar não derruba a conexão, e um arquivo com defeito não estraga os ajustes do celular.
- App: em Ajustes → Ao sair do app, você escolhe quanto tempo a conexão dura depois de sair: de 30 segundos a 1 hora (5 minutos no início).
- App: a conexão já não fica aberta por horas quando o Wi‑Fi ou o cabo oscila com o app em segundo plano. A oscilação cancelava a contagem dos 5 minutos.
- App: Ajustes, com o celular deitado, em duas fileiras; as chaves não cobrem mais o texto.
- Companion: um celular novo no Wi‑Fi só aperta teclas do PC (macros) depois de um clique em "Liberar teclado" na janela. Quem já usou o cabo não precisa. `--keyboard ask|usb|all` muda a regra.
- Companion: só atende a rede local, mesmo que o PC tenha endereço público; fecha conexões que não se identificam e limita quantas aceita.
- Companion: o registro e o `--doctor` mostram só o fim da identificação do celular.

## 0.4.3 – 2026-12-30

- Lab (Windows): a mesma tela do Linux, com o celular pronto ou não, teste completo, Resumo, Detalhes e Histórico. As duas agora usam o mesmo código.
- Lab (Windows): o segundo de dois cliques rápidos não se perde mais.
- Companion (Windows): botão desligado fica legível.
- Lab: a dica para o Bluetooth com atraso agora sugere fechar programas que ficam procurando aparelhos, como a troca automática de fones; e as dicas aparecem inteiras, sem corte.
- O app do celular não muda nesta versão, fora o número.

## 0.4.2 – 2026-12-30

- Lab (Linux) refeito: diz o que falta até o celular estar pronto, roda o teste completo com um botão e responde primeiro se a conexão está boa para jogar. Os gráficos e números continuam em Detalhes; o Histórico mostra a evolução e compara duas execuções.
- Lab: diferença que cabe na margem da medição aparece como "igual", e não como melhora ou piora.
- Lab (Linux): volta a reconhecer o controle Bluetooth nos sistemas em que ele aparece como aparelho virtual (uhid); antes o teste por Bluetooth não começava.
- Lab: com os dois Mobilepads instalados, testa o que está em uso, em vez de abrir sempre o de desenvolvimento por cima.
- Lab: a dica para o Wi‑Fi com picos agora sugere ligar o PC ao roteador por cabo, em vez de só repetir "use 5 GHz".
- README com o teste completo de hoje no S25: cabo, Wi‑Fi e Bluetooth no Linux.
- O app do celular e o companion do Windows não mudam nesta versão, fora o número e as correções do Lab que os dois companions compartilham.

## 0.4.1 – 2026-12-26

- Um toque muito curto não se perde mais quando o app está ocupado: em 400 toques de poucos milissegundos no S25, chegaram os 400.
- Companion (Linux): em telas com escala diferente de 100%, o controle ao vivo aparecia gigante e cortado.
- Companion (Windows): testado a cada mudança num Windows 11, com um controle virtual de verdade; mensagem clara quando falta o driver do controle de Xbox.
- README com as telas atuais e as medições no Linux; `tools/teste-celulares.py` testa quatro celulares simulados.

## 0.4.0 – 2026-12-26

- O app avisa quando há versão nova, baixa, confere e abre a instalação. Olha as releases do GitHub só com o app aberto, no máximo a cada 12 horas; em Ajustes → Sobre dá para procurar na hora.
- Cabo sem depuração USB no Linux: ligue o celular, toque em OK e o Mobilepad abre já conectado. Exige reinstalar a regra udev. No Windows a depuração continua necessária.
- A Apresentação ganhou "Usar o cabo": marca sozinha cada etapa feita e abre a tela certa do celular.
- Fechar o app agora desconecta na hora; sair sem fechar desconecta depois de 5 minutos. Antes o celular continuava conectado por horas.
- Conectado por cabo, Wi‑Fi ou Bluetooth, a notificação tem um botão vermelho Desconectar. O app pede a permissão de notificação na primeira conexão.
- Ajustes tem a chave "Bluetooth do celular" (o Android pede confirmação). Ligar por ela não transforma mais o celular em controle.
- Desconectar pelo app encerra também o modo Bluetooth, que antes continuava ativo.
- Bluetooth: o celular pode ser também um controle de Xbox ou um DualSense (Bluetooth LE), além do universal e do Pro Controller. Vale para PC, celular e TV; os consoles Xbox e PlayStation não aceitam o celular direto.
- Bluetooth: o app liga e desliga o Bluetooth do celular, com a confirmação do Android, e guarda os aparelhos usados com o tipo de controle de cada um: um toque reconecta, também pela página Jogar.
- Switch por Bluetooth: os canais abrem assim que o pareamento é aceito, sem depender do Shizuku. No Android 14 ou mais novo o app avisa que o Switch com sistema 12 em diante recusa o celular e indica o Wi‑Fi (Atmosphère).
- Um toque muito curto não se perde mais quando o rádio ou o cabo está ocupado.
- Lab: relógio mais preciso, testes novos (toque curto, aperto depois de parado, queda sem aviso), veredito por conexão e bateria com um botão (`--battery usb|wifi|bt` no Linux).

- App: a primeira página é "Jogar": acha sozinha o cabo e os computadores do Wi‑Fi e conecta com um toque. O menu do controle ganhou Início (sem desconectar), troca de layout e o atraso em ms.
- Controle redesenhado, com o mesmo visual: botões com relevo e encaixe, letras legíveis em todas as skins, e um anel fino de luz em volta do que está apertado.
- Menu do controle refeito como tela de pausa: Continuar em destaque e páginas próprias para jogos, layouts e macros.
- App: páginas com nova disposição, no mesmo estilo. Jogar é um bloco grande com o seu controle e, ao lado, os computadores ou os jogos do PC. Controle, Movimento e Ajustes são blocos, cada um com página própria; o que é só ligar e desligar fica no próprio bloco. Os blocos cabem na tela sem rolar, deitado e em pé.
- Guia inicial refeito no app e no companion, uma tela por vez: o app procura o computador e termina conectado, e liga o Bluetooth ali mesmo; o companion percebe o celular e mostra o controle ao vivo. Portas, adb e permissões ficaram em "Não conectou?".
- O polegar pode escorregar entre A, B, X e Y e apertar dois juntos; um botão só solta quando o dedo levanta.
- Companion (Linux): controle ao vivo com forma de controle de verdade, quatro lugares de jogador com atraso, menu em dock, página de jogos com um clique para abrir ou adicionar, e escolha de idioma. Gasta menos processador com o celular conectado.
- Companion em português do Brasil (Linux e Windows).
- Protocol: message 38 carries the computer's name to the phone.

- A segunda tela do PC só existe nos layouts feitos para ela (Mario Kart com tela, 3DS, Switch), onde ocupa o maior espaço livre; nos outros ela fica desligada e some do menu, em vez de cobrir os controles.
- Conectado ao companion (cabo ou Wi‑Fi), o celular para de mandar comandos também pelo Bluetooth: o mesmo PC via dois controles mexendo juntos.
- `tools/celular-falso.py`: um segundo controle simulado (teclado ou demonstração) para testar vários jogadores sem outro celular.

- Several phones at once: each phone keeps a fixed player slot on the PC (Linux), across reconnects
  and restarts. The first one's controller keeps its usual name; the others are named after their
  slot ("Microsoft X-Box 360 pad 2"), so emulators map each phone by name and a reconnect no longer
  swaps players.
- The PC keeps a dropped phone's controller for 60 s (was 15), neutral: a loose cable no longer makes
  the player vanish from the game. `--reconnect-hold <seconds>` changes it.
- Companion log: dated lines, saved to a file (`~/.local/state/mobilepad/companion.log`), and each
  disconnect says why.
- `mobilepad-companion --doctor`: phones on the cable and whether each allowed USB debugging,
  controllers, Bluetooth gamepads and player slots.
- Bluetooth: the report rate follows the radio (slower while it is busy, back when it calms down); the
  phone waits a moment before connecting so it does not race the computer; the app warns when the
  computer also gets the phone's audio, which delays the controls.
- Cable: when the computer does not see the phone, the app says so (USB debugging, the prompt, the
  companion) instead of showing 127.0.0.1; the first reconnects come at 250 ms and 500 ms.

## 0.3.0 – 2026-12-11

- Connection: a phone that vanishes mid-game (dead battery, Wi-Fi gone, cable pulled) no longer leaves
  buttons held on the PC: the controller goes neutral within about a second and a half. The PC and the
  phone now check on each other twice a second, so the app also notices a PC that went away and
  reconnects by itself.
- Connection: after a drop the game keeps the same controller for 15 seconds, so a quick reconnect
  does not pause it or add a second player; reconnecting closes the old half-open session.
- Wi-Fi: states that arrive out of order are dropped instead of undoing a newer press or release.
- A macro key released during a drop no longer stays held on the PC.
- Companion log: the disconnect line follows the language (it was Italian everywhere).
- New "Monitor" preset for playing while looking at the PC screen: main controls on each thumb's arc, shoulders side by side and larger, L3/R3 large in the bottom corners.
- The phone vibrates when the connection drops and once more when it is back; nothing covers the controls.
- iOS: computers connected to before are listed on the connection screen, one tap to reconnect.
- HOME is the menu button: a tap opens the menu, holding it presses Guide on the PC. A lit ring around it shows the connection: orange by cable, teal over Wi-Fi, blue over Bluetooth; pulsing while connecting, red when it dropped. Connected, the house itself lights up in that colour too. The separate Menu button and connection icon are gone.
- The recenter shortcut shows only when it does something: with tilt steering on, or with the motion sensor on while connected to a Switch (the PC ignores motion).
- Layout editor: with nothing picked, its toolbar opens over whichever of the top and bottom edges has fewer controls under it.
- Layout preset: Mario Kart 8 Deluxe (Switch emulators): steering stick, locking accelerator, drift,
  item, rear view, brake and pause. Its MENUS button switches to the Nintendo Switch layout: a preset
  the PC asks for can bring the layout its MENUS button goes to.
- The layout picker tells presets apart by their extra buttons too.
- Layout editor: a hidden part leaves the screen instead of staying as a faint ghost; the + button
  lists the hidden parts to put back, next to "Add a button".
- A layout the PC asked for keeps what the user changed in it: asking again for the preset in use
  changes nothing, asking for the other layout switches to it, and an edited preset comes back as it
  was left (before, every request rebuilt the preset and the edits were lost). Picking the preset by
  hand in the app gives a fresh copy.

## 0.2.1 – 2026-12-10

- Wi-Fi: the app remembers the computers it has connected to and lists them on the Wi-Fi entry, so
  connecting again is one tap; when a remembered computer changed address, a search finds it by name.
  The address field keeps the last address that worked, not the last one tried.
- Companion: a second copy no longer starts on a random port (its QR code then pointed to a port
  that firewalls block); it says the companion is already running and where it listens.

## 0.2.0 – 2026-12-10

- Setup guide: the app explains on first launch that a cable or Wi-Fi connection needs the companion
  on the computer and that only Bluetooth needs nothing there, asks where you want to play (Windows,
  Linux, Mac, Android/TV, Switch) and lists the steps; it stays under *How to set up* on the home
  screen and in Settings. The companion windows (Windows, Linux) have the same entry and show the
  guide on their first run; `mobilepad-companion --guide` prints it. The iOS app has it too.
- README: "what to install where" table; `docs/COMO-CONFIGURAR.md` in Portuguese.
- iOS: Portuguese (Brazil); UI tests in the simulator against a mock companion (`ios/tests`).
- Start games from the phone: the controller menu lists what the PC offers (`launchers.json`).
- Launch video in `docs/video`, source in `video-lancamento/`.
- Second screen (experimental): a screen of the PC shown inside the controller, with touch sent
  back, over USB or Wi-Fi. PC side in `labs/tela-auxiliar` (Linux/Hyprland).
- Layout presets: Nintendo 3DS, Nintendo Switch and Mario Kart with the race panel.
- Companion: controller states over Wi-Fi arrive on fixed UDP ports 47802–47805 (one per phone)
  instead of a random port, so a firewall rule can let them through.
- Mario Kart layouts: button names follow the app language.
- With MENU hidden (3DS and Switch layouts) HOME shows the connection state as a small dot.
- Second screen: the waiting message says where it is looking (USB or the PC's address); the layout
  editor no longer offers an opacity that did nothing for it; the menu switch lost its "(test)".
- Second screen, PC side: `--recorte-topo N` leaves the top N rows of the virtual monitor out of the
  picture (a program's menu bar), touch included; keep-alive every 2 s; `--rede` accepts a MAC.
- `MainActivity` is `singleTop`: an intent sent to the open app reaches it instead of being dropped
  or stacking a second copy.
- Start games from the phone: the in-game menu lists the programs the PC companion offers
  (`launchers.json`: a game library, single games) and starts one with a tap.
- The PC can choose the phone's layout over the connection (`layout-request`), cable or Wi-Fi.
- Removed: amiibo (emuiibo) support and the Extras page.

## 0.1.0 – 2026-12-03

First version of Mobilepad: an Android phone as a game controller for PC (Windows, Linux, macOS),
Android devices and Nintendo Switch, over Wi‑Fi, USB or Bluetooth.

### Android app
- Menus with frosted glass panels, a dock, colour icon tiles, a top bar with status, clock and battery,
  and the rounded Nunito font.
- Controller drawn as a handheld shell with moulded buttons, a one-piece D-pad and recessed sticks;
  skins Violet, Rose and Graphite (pure black, for OLED).
- One MENU button for every secondary function: vibration, tilt steering, motion sensor
  and axes, recenter, amiibo and leave.
- Delta skins: import `.deltaskin` files in *Settings → Controller skin* (PDF/PNG artwork, D-pads,
  analog thumbsticks, several fingers at once).
- Macros and radial wheels, motion sensor and DSU server, amiibo through emuiibo.
- Languages: English, Português (Brasil), Italiano, 简体中文, 繁體中文, 日本語.
- Pages: Connect · Controller (skins, button remapping, macros and wheels, orientation) · Motion · Extras
  (amiibo) · Settings. Each page is a list with the selected entry's detail beside it (landscape) or
  unfolding in place (portrait), so nothing sits hidden below the fold; areas that do scroll fade at
  the edge. Landscape uses a side rail; the menus follow the phone's rotation, the chosen orientation
  applies to the controller.
- Delta skins are adapted instead of shown whole: their colours and button artwork dress the Mobilepad
  layout (no game-screen area). Every skin, built-in or imported, has a live miniature, and an import
  opens a preview before use.
- Button remapping (any button to any other, or off; one-tap A/B · X/Y swap) for on-screen and physical
  controllers.
- In-game menu as a pause screen: actions on one side, quick settings and a reference of every macro
  and wheel on the other (a wheel can be opened from there).
- Radial wheels: vector icons instead of emoji (old configurations convert automatically), solid
  colours over any skin, and wheels opened from the touchscreen stay open until a slice is tapped.
- Macros and wheels page in two columns with wheel miniatures.
- Button layout editor: on the controller itself, drag any part, change its size and opacity or hide it;
  landscape and portrait are saved apart. Opened from *Controller → Button layout* or the in-game menu.
- The screen saver (black layer, panel off through Shizuku, Volume and Back+Start shortcuts) is gone:
  Shizuku now only serves the Switch over Bluetooth.

### Windows companion
- Virtual Xbox 360 controller through ViGEmBus, QR code to connect, USB through ADB; dark painted UI.

### Credits
- Nunito font by The Nunito Project Authors, SIL Open Font License 1.1 (`docs/licenses/Nunito-OFL.txt`).
