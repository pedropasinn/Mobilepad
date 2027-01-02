# Repaginada 2027-01

Ramo `claude/repaginada-2027-01`, a partir da `main` (0.4.3). Nada foi lançado: a versão continua 0.4.3.

## O problema da conexão aberta por horas

A 0.4.0 já desconectava 5 minutos depois de sair do app, mas a contagem ficava dentro do serviço da notificação. Quando o Wi‑Fi ou o cabo oscilava com o app em segundo plano, o serviço parava, a contagem ia junto, e o app continuava reconectando sozinho. Um teste no código da 0.4.3 reproduz isso com o Android simulado: sem oscilação, desconecta; com uma oscilação, continua conectado 6 horas depois.

Agora a contagem é do app inteiro, começa quando ele sai da tela e não recomeça se o link cair e voltar.

## O que mudou para quem usa

| | Antes (0.4.3) | Agora |
|---|---|---|
| Sair do app sem fechar | 5 min fixos, que se perdiam numa oscilação | 30 s, 1, 5, 15, 30 min ou 1 h, em Ajustes → Ao sair do app |
| Exportar e importar ajustes | Só no ramo `revisao/ui-e-ajustes` | Integrado. Importar não derruba a conexão; macros ou posições inválidas no arquivo são ignoradas |
| Ajustes com o celular deitado | Chaves por cima do texto | Duas fileiras, sem sobreposição; "Bluetooth do celular" ainda aparece cortado |
| Teclas do PC por macros, no Wi‑Fi | Qualquer aparelho da rede podia digitar no PC | Celular novo precisa de um clique em "Liberar teclado" na janela do companion. Quem já usou o cabo está liberado |
| Quem alcança o companion | Qualquer endereço, inclusive da internet se o PC tiver IP público | Só a rede local |

Telas: [Ajustes deitado](android/app/src/test/snapshots/images/io.github.pedropasinn.mobilepad.capturas_InicioCapturas_ajustes.png), [Ajustes em pé](android/app/src/test/snapshots/images/io.github.pedropasinn.mobilepad.capturas_InicioEmPeCapturas_ajustes.png), [Ao sair do app](android/app/src/test/snapshots/images/io.github.pedropasinn.mobilepad.capturas_InicioCapturas_ajustes_sair.png), [Liberar teclado no companion](docs/relatorios/repaginada-2027-01/companion-liberar-teclado.png).

## Segurança do companion

Corrigido:

- teclado do PC aberto a qualquer aparelho da rede, o que permitia abrir programas e digitar comandos;
- teclas, abertura de programas e despedida aceitas por UDP, em que o endereço de origem pode ser forjado;
- conexões que não se identificavam ficavam abertas para sempre, e não havia limite de conexões nem de controles guardados;
- a identificação completa do celular ia para o registro e para o `--doctor`, textos que as pessoas colam em relatos de erro. Agora só o fim aparece, e os arquivos com ela só podem ser lidos pelo próprio usuário (Linux);
- o nome de programa enviado pelo celular podia criar linhas falsas no registro.

Continua aberto:

- a conexão não tem senha nem cifra. Quem consegue escutar a rede pode copiar a identificação de um celular liberado;
- qualquer celular da rede pode abrir os programas de `launchers.json`. O README já registrava isso como escolha, e ela foi mantida.

Procurei chaves, senhas, e-mails, endereços Bluetooth e pastas pessoais no conteúdo de todo o histórico do git e não achei nenhum. O e-mail do Insper aparece como autor em 58 commits públicos.

## Testes

| Comando | Resultado |
|---|---|
| `./gradlew testDebugUnitTest` | 182 passaram, 0 falharam (160 na `main`) |
| `./gradlew assembleRelease` | Compilou (APK de teste, sem a chave de publicação) |
| `dotnet test pc-companion/Tests` | 118 passaram, 0 falharam (86 na `main`) |
| `dotnet build` do companion Linux e do Windows | 0 erros, 0 avisos |
| `tools/ensaio/run.sh` | 6 cenários passaram; 2 são só informativos |

Atraso dentro do companion (2.000 estados, três rodadas alternadas): mediana de 0,08 a 1,13 ms na `main` e de 0,08 a 0,12 ms neste ramo. A máquina estava carregada por outros trabalhos, então os números só mostram que não piorou.

A janela do companion para Linux foi aberta em 1507×718 e no tamanho mínimo, com celulares e controle virtual simulados. Antes do clique em "Liberar teclado" a tecla não passou; depois passou.

## O que não foi testado

- Nenhum celular, Bluetooth, cabo, Wi‑Fi real ou Switch. O tempo de desconexão foi testado com o Android simulado (Robolectric). Com a tela apagada, o Android pode atrasar o alarme.
- A janela do Windows: compila, mas o botão novo nunca foi visto nem clicado.
- O controle virtual do Linux (`uinput`), que não existe neste contêiner. Por isso o `smoke_test.py` não rodou.
- O iPhone e o módulo do Switch não mudaram.
- A revisão final foi feita por quem escreveu o código: não havia como chamar outro agente aqui. Vale uma revisão independente.

O roteiro para o aparelho está em [docs/TESTES-MANUAIS.md](docs/TESTES-MANUAIS.md), seções 3 e 5.

## Decisões do Pedro

1. O tempo inicial: ficou em 5 minutos.
2. O pedido de permissão para o teclado. No Linux, celulares já conhecidos continuam liberados. No Windows, cada celular que só usa Wi‑Fi vai pedir uma vez. `--keyboard all` volta ao comportamento antigo.
3. Se abrir programas pelo celular também deve pedir permissão.
4. Se vale criar um pareamento com chave e cifra, que muda o protocolo no Android, no iPhone e no companion.
5. Se quer trocar o e-mail dos próximos commits por um do GitHub que não mostre o seu.

O commit dos ajustes exportados subia a versão para 0.4.4. Voltei para 0.4.3, porque o pedido era não lançar.

As traduções novas em italiano, chinês e japonês não foram revisadas por falantes.

## Como publicar

1. No GitHub, rodar *Actions → Windows virtual controller* neste ramo e olhar as fotos da janela.
2. Fazer as seções 3 e 5 dos testes manuais no S25.
3. Juntar na `main`, subir a versão no Android e nos dois companions, trocar "Próxima versão" no `CHANGELOG.md` e rodar *Actions → Release*.
