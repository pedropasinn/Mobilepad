# Como configurar o Mobilepad

O Mobilepad tem duas metades. O **app** fica no celular. Para ligar por **cabo USB** ou **Wi‑Fi**, o
computador também precisa de um programa pequeno, o **companion**: é ele que cria o controle que os
jogos enxergam. Só o **Bluetooth** funciona sem instalar nada do outro lado.

Tudo é baixado da página de [Releases](https://github.com/pedropasinn/Mobilepad/releases).

## O que instalar em cada caso

| Onde você quer jogar | No celular | No outro aparelho | Conexão |
|---|---|---|---|
| PC com Windows | app Mobilepad | **companion** (e o driver ViGEmBus) | cabo USB ou Wi‑Fi |
| PC com Linux | app Mobilepad | **companion** (e uma regra udev) | cabo USB ou Wi‑Fi |
| Qualquer PC, sem instalar nada | app Mobilepad | nada | Bluetooth |
| Mac | app Mobilepad | nada | Bluetooth (jogos SDL e Steam) |
| Celular, tablet ou TV Android | app Mobilepad | nada | Bluetooth |
| Nintendo Switch com Atmosphère | app Mobilepad | **sysmodule** | Wi‑Fi |
| Nintendo Switch original | app Mobilepad e Shizuku | nada | Bluetooth |

No PC, o **cabo** é a ligação mais rápida e estável; o **Wi‑Fi** é a mesma coisa sem fio; o
**Bluetooth** é para quando não dá ou não se quer instalar o companion.

## 1. No celular

Baixe `Mobilepad-<versão>.apk` (Android 9 ou mais novo) e instale. Na primeira abertura o app mostra
este mesmo guia; depois ele fica em **Como configurar**, na tela inicial.

## 2. No computador (cabo ou Wi‑Fi)

### Windows

1. Instale o driver [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) e o
   [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0).
2. Abra `MobilepadCompanion.exe`. Quando o Firewall do Windows perguntar, permita em redes privadas.
3. Para usar o cabo, o companion precisa do `adb`
   ([platform-tools do Android](https://developer.android.com/tools/releases/platform-tools)) no
   `PATH`, em `C:\platform-tools` ou ao lado do `.exe`.

### Linux

1. Extraia o pacote do seu processador (`linux-x64` ou `linux-arm64`) e libere a criação de
   controles virtuais, uma vez só:
   ```sh
   sudo modprobe uinput
   sudo cp 70-mobilepad-uinput.rules /etc/udev/rules.d/
   sudo udevadm control --reload && sudo udevadm trigger
   sudo usermod -aG input $USER   # depois saia da sessão e entre de novo
   ```
2. Rode `./mobilepad-companion`. Para o cabo, é preciso ter o `adb` no `PATH`.
3. Se houver firewall, libere TCP 47800 e UDP 47801–47805.

## 3. Conectar

- **Cabo USB no Linux:** plugue o cabo com o companion aberto e toque em **OK** quando o celular
  perguntar se abre o Mobilepad. Não precisa de depuração USB.
- **Cabo USB no Windows:** ative a *Depuração USB* no celular e aceite o aviso "Permitir depuração
  USB". Na Apresentação do app, **Usar o cabo** abre cada tela certa do celular.
- **Wi‑Fi:** celular e computador na mesma rede. No app, toque em **Procurar**, ou em **Ler QR** e
  aponte para o código que o companion mostra.
- **Bluetooth (sem companion):** no app, escolha *PC · Android · TV*, toque em *Ligar Bluetooth* e
  depois em *Tornar visível*. No outro aparelho, adicione um dispositivo Bluetooth e escolha o
  celular. Das próximas vezes ele reconecta sozinho.

Com o companion, os jogos enxergam um controle de Xbox 360 com fio, com vibração.

## Nintendo Switch

- **Com Atmosphère:** copie a pasta `atmosphere` de `Mobilepad-Switch-<versão>.zip` para a raiz do
  cartão SD e inicie o *Mobilepad* pelo ovl-sysmodules (menu Tesla). Com o Switch na mesma rede
  Wi‑Fi, toque em **Procurar** no app e escolha *Nintendo Switch*.
- **Original:** a partir do sistema 12 do Switch, o projeto depende da classe Bluetooth de
  controle. Em aparelhos compatíveis até o Android 13, inicie o [Shizuku](https://shizuku.rikka.app/),
  toque em *Conceder* em *Ajustes → Shizuku* e pareie por Bluetooth. No Android 14 ou superior,
  o método de ajuste usado pelo app não está disponível. O caminho Wi-Fi acima requer Atmosphère.

Veja [quais perfis existem e o que já foi testado](ARQUITETURA-MULTIPROTOCOLO.md).

## Não funcionou?

- **O companion não vê o celular no cabo:** no Linux, instale de novo a regra udev, que mudou; no
  modo com depuração, confira se a depuração USB está ativa e se o aviso de
  permissão foi aceito; no Windows, se o `adb` está onde o companion procura.
- **"Procurar" não acha o computador:** os dois precisam estar na mesma rede; redes de convidados
  costumam isolar os aparelhos. Tente o QR code ou digite `IP:47800`.
- **O jogo não reage:** no Windows, falta o ViGEmBus; no Linux, a regra udev ou o grupo `input`
  (é preciso sair da sessão e entrar de novo).
- **Bluetooth pareado antes com outro app de controle:** remova o celular da lista do computador e
  pareie de novo.

Os detalhes de cada caminho estão no [README](../README.md#getting-started).

## Ao sair do app

Fechar o app desconecta na hora. Se você só sair dele ou bloquear a tela, a conexão dura mais o tempo
escolhido em *Ajustes → Ao sair do app*: de 30 segundos a 1 hora, 5 minutos no início.

## Macros que apertam teclas do PC

Na primeira vez que um celular tenta isso pelo Wi‑Fi, o companion mostra o botão *Liberar teclado*. Clique
nele se o celular for seu. Quem já ligou o celular pelo cabo não precisa fazer nada.
