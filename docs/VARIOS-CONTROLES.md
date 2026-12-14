# Vários controles ao mesmo tempo

O que funciona melhor para jogar com dois ou mais celulares (e controles comuns) no mesmo PC.
Veio da noite de 13/12/2026: Mario Kart Wii com 4 jogadores, dois controles pelo Bluetooth e dois
celulares.

## Qual modo usar

| Modo | Com vários controles |
|---|---|
| **Cabo USB** (companion) | Recomendado. Um celular ficou a noite toda sem cair |
| Wi‑Fi (companion) | Funciona; a segunda tela do Mario Kart fica desligada com 2+ celulares para não disputar a rede |
| Bluetooth direto | Evite com outros controles Bluetooth no PC: todos dividem o mesmo rádio |

## No cabo

- Use um cabo **de dados** bom, ligado direto no PC (não num hub). Um conector com mau contato
  aparece no PC como `error -71` e derruba o celular.
- Ligue a **depuração USB** em cada celular e aceite o aviso "Permitir depuração USB". No Samsung:
  Configurações → Sobre o telefone → Informações de software → toque 7 vezes em "Número de
  compilação"; depois Configurações → Opções do desenvolvedor → Depuração USB.
- Não troque o modo USB do celular (transferir arquivos, MIDI, só carregar) durante o jogo: a conexão cai.
- Se o cabo piscar, o PC segura o controle do jogador por 60 s, parado. Ele não some do jogo.
- `mobilepad-companion --doctor` mostra os celulares que o PC vê pelo cabo, se cada um autorizou a
  depuração, os controles criados e a vaga de cada um.

## No Bluetooth

- **Desligue "Áudio" e "Chamadas"** do PC nas configurações de Bluetooth do celular. O áudio passa
  pelo mesmo enlace e faz os comandos chegarem atrasados e em rajadas. O app avisa quando isso acontece.
- Não deixe o mesmo celular conectado pelo Bluetooth **e** pelo cabo: ele comanda dois jogadores.

## Jogadores fixos

Cada celular tem uma vaga fixa no PC, e o controle dele tem o nome da vaga. No Dolphin, mapeie cada
jogador pelo nome: veja [dolphin/README.md](dolphin/README.md#vários-jogadores-no-linux).
