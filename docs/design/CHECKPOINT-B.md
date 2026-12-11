# Checkpoint — branch `nuvem/13-design-b` (10/12/2026)

Partiu de `main` em 7999ac4. Esta branch foi criada porque, ao publicar, `nuvem/13-design` já tinha
commits de **outra sessão** fazendo a mesma tarefa em paralelo (session_01Y8X9PpSQXVDHUdSkSifhzc,
commits 982bc93…fc618a2). Nada foi sobrescrito; as duas linhas de trabalho ficam separadas para você escolher.

## O que há aqui

- `LayoutPreset.MONITOR` (proposta B): controles principais no arco de cada polegar, ombros e
  L3/R3 maiores, sem a marca. Passa nos testes de encaixe existentes.
- `ErgonomiaTest`: compara A (layout padrão) e B no S25 (891×411 dp) — alcance, área de toque,
  folga entre controles, maior área livre. Resultado em `android/app/build/ergonomia.json`:
  L3/R3 7,3 → 9,1 mm; ombros 7,9 → 9,1 mm; menor folga 0,6 → 1,6 mm; área livre 15,1 → 16,9 %.
- Capturas do controle atual (Paparazzi, JVM) em `android/app/src/test/snapshots/images/`:
  conectado, reconectando, falhou. Mostram que hoje a reconexão é só um anel cinza de 2,5 dp.
  Gerar: `cd android && ./gradlew -Pcapturas :app:recordPaparazziDebug --tests '*capturas*'`.
- Segunda tela, bancada X11 na nuvem: `labs/tela-auxiliar/NUVEM.md` (257/257 toques no alvo certo,
  saída/janela/região × 4 rotações × escalas; erro máx. 1,41 px com imagem reduzida, 0 px com escala ≥ 1).

## Não feito nesta branch

Véu/aviso de reconexão e vibração, capturas da proposta escolhida, canvas do Claude Design preenchido
e `--regiao` no servidor do Hyprland. Parado de propósito para não duplicar a outra sessão.

**Retomar por:** decidir qual branch segue; se for esta, implementar o aviso de reconexão (MenuBlock/HomeRing).
