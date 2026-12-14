# Mobilepad no Dolphin (controle de GameCube)

Perfis prontos para a porta 1 do GameCube. Copie os `.ini` para
`%APPDATA%\Dolphin Emulator\Config\Profiles\GCPad\` e carregue em
**Controles → Porta 1 → Configurar → Perfil**.

| Perfil | Quando usar | Dispositivo |
|---|---|---|
| **Mobilepad (USB e Wi-Fi)** | celular ligado ao companion (cabo ou Wi-Fi) | `XInput/0/Gamepad` (controle Xbox virtual do companion) |
| **Mobilepad Bluetooth** | celular pareado direto com o PC, modo "PC · Android · TV" | `SDL/0/Mobilepad` |

Os dois mantêm as posições do controle de GameCube: botão de baixo = A, esquerda = B, direita = X, cima = Y; RT = R (drift no Mario Kart), LT/LB = L (item), RB = Z.

## Bluetooth: ensinar o SDL a reconhecer o Mobilepad

O Windows mostra o Mobilepad do Bluetooth como um joystick genérico. Para o SDL (e o Dolphin) tratá-lo como gamepad, crie a variável de usuário (uma vez só, e reabra o Dolphin):

```
setx SDL_GAMECONTROLLERCONFIG "0300c2a1750000000001000000000000,Mobilepad,a:b0,b:b1,x:b3,y:b4,leftshoulder:b6,rightshoulder:b7,back:b10,start:b11,guide:b12,leftstick:b13,rightstick:b14,dpup:h0.1,dpright:h0.2,dpdown:h0.4,dpleft:h0.8,leftx:a0,lefty:a1,rightx:a2,righty:a3,lefttrigger:a4,righttrigger:a5,platform:Windows,"
```

O perfil Bluetooth funciona com ou sem essa variável: cada função aceita o nome de gamepad (`Button S`…) ou o número cru (`Button 0`…).

## Latência medida (S25 → notebook)

USB ~6 ms (P99 11 ms); Bluetooth ~11 ms (P99 ~31 ms). Detalhes em `labs/AUDITORIA.md`.

## Vários jogadores no Linux

O companion dá a cada celular uma **vaga fixa** e nomeia o controle pela vaga: o primeiro é
`Microsoft X-Box 360 pad` e os outros, `Microsoft X-Box 360 pad 2`, `… 3`. O mesmo celular volta
sempre para a mesma vaga, mesmo depois de reconectar ou de reiniciar o PC (`~/.config/mobilepad/slots.json`;
`mobilepad-companion --doctor` mostra as vagas).

No Dolphin, mapeie cada jogador pelo **nome**, sempre com índice 0:

| Jogador | Dispositivo |
|---|---|
| celular da vaga 1 | `evdev/0/Microsoft X-Box 360 pad` |
| celular da vaga 2 | `evdev/0/Microsoft X-Box 360 pad 2` |

Não use `evdev/1/Microsoft X-Box 360 pad`: antes das vagas, os dois celulares tinham o mesmo nome e
o Dolphin os separava pela ordem de chegada, então uma reconexão trocava os jogadores.

**GameCube ou Wiimote, nunca os dois.** Se o mesmo controle estiver ligado a uma porta de GameCube
**e** a um Wiimote, cada aperto vale para dois controles no jogo (parece "entrada em dobro"). Para um
jogo que usa o controle de GameCube, como o Mario Kart Wii, crie
`~/.local/share/dolphin-emu/GameSettings/<3 primeiras letras do ID>.ini` (o ID aparece nas
propriedades do jogo; o do Mario Kart Wii começa com `RMC`):

```ini
[Controls]
PadType0 = 6
PadType1 = 6
PadType2 = 6
PadType3 = 6
WiimoteSource0 = 0
WiimoteSource1 = 0
WiimoteSource2 = 0
WiimoteSource3 = 0
```

**Modo Bluetooth.** No Bluetooth o nome do controle é o do celular (por exemplo `S25 de Pedro`), e não
`Microsoft X-Box 360 pad`: um perfil feito para o cabo não serve no Bluetooth. A ordem dos botões
segue o descritor HID do app: A=0, B=1, X=3, Y=4, L1=6, R1=7, L2=8, R2=9, Select=10, Start=11,
Home=12, L3=13, R3=14; eixos 0/1 analógico esquerdo, 2/3 direito, 4 = RT, 5 = LT. Feche o Dolphin
antes de editar os `.ini`: ele regrava os arquivos ao sair.
