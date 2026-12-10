# O que o app de iPhone tem em relação ao Android

O app de iPhone (`ios/`) é bem mais simples que o Android: conecta pelo Wi‑Fi a um companion ou ao
Switch e mostra um controle fixo. Esta tabela registra o que existe em cada um.

| Recurso | Android | iPhone | Observação |
|---|---|---|---|
| Wi‑Fi: busca, QR, endereço digitado | sim | sim | |
| Computadores lembrados (um toque para reconectar) | sim | sim | Portado em dezembro de 2026; os testes rodam no CI |
| Reencontrar um computador que mudou de endereço | sim | não | O Android busca o computador pelo nome quando o endereço antigo não responde |
| Cabo USB | sim | não | O iOS não oferece ao app o túnel do `adb` |
| Bluetooth como controle (sem nada no PC) | sim | não | O iOS não deixa um app se apresentar como controle Bluetooth |
| Vibração e número do jogador | sim | sim | |
| Controle físico ligado ao aparelho | sim | sim | |
| Editor de layout, presets (Mario Kart Wii, Mario Kart 8 etc.) | sim | não | O iPhone tem um único layout fixo; portar exige construir o sistema de layout do zero |
| Peças ocultas fora da tela e lista para adicionar | sim | não | Depende do editor de layout |
| Presets pedidos pelo PC preservam as edições | sim | não | Depende dos presets |
| Casinha (HOME) como botão de menu, com anel da conexão | sim | não | O iPhone não tem menu durante o jogo: o botão *Desconectar* fica sempre na tela, e a casinha envia Home direto |
| Macros e rodas | sim | não | |
| Sensor de movimento e volante por inclinação | sim | não | |
| Skins e perfis de jogo | sim | não | |
| Iniciar jogos do PC pelo celular | sim | não | |
| Segunda tela (DS, 3DS, painel do Mario Kart Wii) | sim | não | Experimental também no Android |
