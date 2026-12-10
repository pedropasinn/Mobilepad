import React from 'react';
import {AbsoluteFill, Audio, Img, Sequence, Series, interpolate, staticFile, useCurrentFrame} from 'remotion';
import {COR, Cartao, Celular, Cena, Ficha, Fundo, Rotulo, Sobe, Texto, Titulo, useEntra} from './ui';

const D = {abertura: 120, controle: 180, conexoes: 210, latencia: 210, layouts: 240, skins: 240, editor: 300, tela: 300, corrida: 180, jogos: 180, recursos: 240, lab: 150, fim: 150};
export const DURACAO = Object.values(D).reduce((a, b) => a + b, 0);

const centro: React.CSSProperties = {display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', textAlign: 'center'};
const preso = {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'} as const;

// ───────────────────────── 1. Abertura
const Abertura: React.FC = () => {
  const e = useEntra(6, 70);
  return (
    <Cena duracao={D.abertura}>
      <AbsoluteFill style={{...centro, gap: 30}}>
        <Img src={staticFile('docs/icon.png')} style={{width: 220, height: 220, borderRadius: 52, transform: `scale(${0.6 + e * 0.4})`, opacity: e, boxShadow: '0 30px 90px rgba(139,92,246,0.55)'}} />
        <Sobe atraso={16}><Titulo tamanho={150}>Mobilepad</Titulo></Sobe>
        <Sobe atraso={30}><Texto tamanho={50} style={{color: COR.texto}}>Seu celular vira o controle.</Texto></Sobe>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 2. O controle
const Controle: React.FC = () => {
  const e = useEntra(10, 60);
  const onde = ['Windows', 'Linux', 'macOS', 'Android e TV', 'Nintendo Switch'];
  return (
    <Cena duracao={D.controle}>
      <AbsoluteFill style={{...centro, justifyContent: 'flex-start', paddingTop: 70, gap: 14}}>
        <Sobe><Rotulo>Um controle completo no bolso</Rotulo></Sobe>
        <Sobe atraso={8}><Titulo>Baixa latência. Nada para comprar.</Titulo></Sobe>
      </AbsoluteFill>
      <AbsoluteFill style={{...centro, paddingTop: 150}}>
        <Celular tela="telas/layout-default.png" largura={1240} style={{transform: `translateY(${(1 - e) * 120}px) scale(${0.92 + e * 0.08})`, opacity: e}} />
      </AbsoluteFill>
      <AbsoluteFill style={{...centro, justifyContent: 'flex-end', paddingBottom: 56}}>
        <div style={{display: 'flex', gap: 18}}>
          {onde.map((o, i) => <Sobe key={o} atraso={50 + i * 7}><Ficha>{o}</Ficha></Sobe>)}
        </div>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 3. Três formas de conectar
const Conexoes: React.FC = () => {
  const itens = [
    {nome: 'USB', cor: COR.laranja, linha: 'O cabo mais rápido', det: 'O PC enxerga um controle de Xbox 360. O companion cuida de tudo.'},
    {nome: 'Wi‑Fi', cor: COR.verde, linha: 'Sem fio pela rede de casa', det: 'Procura o PC sozinho, ou conecta por QR code. Também no Switch com Atmosphère.'},
    {nome: 'Bluetooth', cor: COR.azul, linha: 'Sem instalar nada', det: 'Controle e teclado reconhecidos direto por PC, Android, TV e Switch.'},
  ];
  return (
    <Cena duracao={D.conexoes}>
      <AbsoluteFill style={{padding: '90px 110px', display: 'flex', flexDirection: 'column', gap: 50}}>
        <div>
          <Sobe><Rotulo>Conexão</Rotulo></Sobe>
          <Sobe atraso={8}><Titulo>Três formas de conectar</Titulo></Sobe>
        </div>
        <div style={{display: 'flex', gap: 36, flex: 1}}>
          {itens.map((it, i) => (
            <Sobe key={it.nome} atraso={26 + i * 14} style={{flex: 1, display: 'flex'}}>
              <Cartao style={{flex: 1, display: 'flex', flexDirection: 'column', gap: 26, padding: 56}}>
                <div style={{width: 110, height: 110, borderRadius: 30, background: `linear-gradient(160deg, ${it.cor}, ${it.cor}88)`, boxShadow: `0 18px 50px ${it.cor}55`}} />
                <Titulo tamanho={76}>{it.nome}</Titulo>
                <Texto tamanho={42} style={{color: it.cor, fontWeight: 800}}>{it.linha}</Texto>
                <Texto tamanho={36}>{it.det}</Texto>
              </Cartao>
            </Sobe>
          ))}
        </div>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 4. Latência medida
const Latencia: React.FC = () => {
  const f = useCurrentFrame();
  const barras = [
    {nome: 'Um quadro a 60 fps', ms: 16.7, cor: '#5b5670'},
    {nome: 'Bluetooth', ms: 9.0, cor: COR.azul},
    {nome: 'Cabo USB', ms: 5.6, cor: COR.violeta},
  ];
  return (
    <Cena duracao={D.latencia}>
      <AbsoluteFill style={{padding: '90px 110px', display: 'flex', flexDirection: 'column', gap: 44}}>
        <div>
          <Sobe><Rotulo>Medido, não prometido</Rotulo></Sobe>
          <Sobe atraso={8}><Titulo>Do toque ao jogo em milissegundos</Titulo></Sobe>
        </div>
        <div style={{display: 'flex', flexDirection: 'column', gap: 34, marginTop: 10}}>
          {barras.map((b, i) => {
            const p = interpolate(f, [30 + i * 14, 80 + i * 14], [0, 1], preso);
            const ease = 1 - Math.pow(1 - p, 3);
            return (
              <div key={b.nome} style={{display: 'flex', alignItems: 'center', gap: 30}}>
                <div style={{width: 400, fontSize: 38, fontWeight: 800, textAlign: 'right'}}>{b.nome}</div>
                <div style={{flex: 1, height: 84, borderRadius: 22, background: COR.vidro, overflow: 'hidden'}}>
                  <div style={{width: `${(b.ms / 16.7) * 100 * ease}%`, height: '100%', borderRadius: 22, background: b.cor}} />
                </div>
                <div style={{width: 240, fontSize: 62, fontWeight: 900, color: i === 0 ? COR.suave : COR.texto}}>
                  {(b.ms * ease).toFixed(1).replace('.', ',')}<span style={{fontSize: 34}}> ms</span>
                </div>
              </div>
            );
          })}
        </div>
        <Sobe atraso={110}>
          <Texto tamanho={34}>Mediana de 2.000 toques por conexão, do comando no app até o jogo ler. <span style={{color: COR.verde, fontWeight: 900}}>Nenhum toque perdido.</span></Texto>
        </Sobe>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 5. Layouts
const Layouts: React.FC = () => {
  const f = useCurrentFrame();
  const telas = [
    ['telas/layout-default.png', 'Padrão'], ['telas/layout-retro.png', 'Retrô'], ['telas/layout-racing.png', 'Corrida'],
    ['telas/layout-mario-kart.png', 'Mario Kart'], ['telas/layout-lefty.png', 'Canhoto'],
  ];
  const cada = 40, i0 = Math.min(telas.length - 1, Math.floor(Math.max(0, f - 25) / cada));
  return (
    <Cena duracao={D.layouts}>
      <AbsoluteFill style={{padding: '80px 110px', display: 'flex', flexDirection: 'row', gap: 70, alignItems: 'center'}}>
        <div style={{width: 640, display: 'flex', flexDirection: 'column', gap: 26}}>
          <Sobe><Rotulo>Presets</Rotulo></Sobe>
          <Sobe atraso={8}><Titulo tamanho={78}>Um layout para cada jogo</Titulo></Sobe>
          <Sobe atraso={20}><Texto>Presets prontos para cada tipo de jogo. Dois layouts sempre à mão: troque de um para o outro no meio da partida.</Texto></Sobe>
          <div style={{display: 'flex', flexWrap: 'wrap', gap: 14, marginTop: 10}}>
            {telas.map(([, nome], i) => (
              <Sobe key={nome} atraso={30 + i * 5}><Ficha cor={i === i0 ? COR.violeta : undefined}>{nome}</Ficha></Sobe>
            ))}
          </div>
        </div>
        <div style={{flex: 1, position: 'relative', height: 470}}>
          {telas.map(([src], i) => {
            const t = f - 20 - i * cada;
            const o = i === telas.length - 1 ? interpolate(t, [0, 10], [0, 1], preso) : interpolate(t, [0, 10, cada, cada + 10], [0, 1, 1, 0], preso);
            const visivel = i === 0 ? interpolate(f, [0, 20, 20 + cada, 30 + cada], [1, 1, 1, 0], preso) : o;
            return <div key={src} style={{position: 'absolute', inset: 0, opacity: visivel, transform: `translateX(${(1 - visivel) * 40}px)`}}><Celular tela={src} largura={980} /></div>;
          })}
        </div>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── Uma imagem de "jogo" genérica, animada (para dentro da segunda tela)
const JogoFalso: React.FC<{w: number; h: number; toque?: boolean}> = ({w, h, toque}) => {
  const f = useCurrentFrame();
  const x = ((f * 5) % (w + 200)) - 100;
  const pulo = Math.abs(Math.sin(f / 9)) * h * 0.16;
  const onda = toque ? ((f - 150) % 45) / 45 : -1;
  return (
    <div style={{width: w, height: h, position: 'relative', overflow: 'hidden', background: 'linear-gradient(#5cc8ff, #b8ecff 60%, #e9fbff)'}}>
      <div style={{position: 'absolute', right: w * 0.1, top: h * 0.09, width: h * 0.16, height: h * 0.16, borderRadius: '50%', background: '#ffe680', boxShadow: '0 0 80px #fff3b0'}} />
      <svg width={w} height={h} style={{position: 'absolute', left: 0, top: 0}}>
        <path d={`M0 ${h * 0.72} Q ${w * 0.25} ${h * 0.5} ${w * 0.5} ${h * 0.7} T ${w} ${h * 0.62} V ${h} H 0 Z`} fill="#7fd96b" />
        <path d={`M0 ${h * 0.84} Q ${w * 0.3} ${h * 0.72} ${w * 0.6} ${h * 0.84} T ${w} ${h * 0.8} V ${h} H 0 Z`} fill="#4fb84a" />
        {[0.2, 0.38, 0.56, 0.74].map((p, i) => (
          <circle key={i} cx={w * p} cy={h * 0.42 + Math.sin(f / 12 + i) * 10} r={h * 0.035} fill="#ffcf33" stroke="#c98a00" strokeWidth={5} />
        ))}
      </svg>
      <div style={{position: 'absolute', left: x, top: h * 0.72 - pulo - h * 0.1, width: h * 0.12, height: h * 0.12, borderRadius: '32%', background: '#8b5cf6', boxShadow: '0 10px 0 rgba(0,0,0,0.15)'}} />
      {onda >= 0 && f >= 150 ? (
        <div style={{position: 'absolute', left: w * 0.56 - 90, top: h * 0.42 - 90, width: 180, height: 180, borderRadius: '50%', border: '10px solid #fff',
          transform: `scale(${0.3 + onda * 1.2})`, opacity: 1 - onda}} />
      ) : null}
    </div>
  );
};

// ───────────────────────── 6. Segunda tela
const SegundaTela: React.FC = () => {
  const e = useEntra(14, 60);
  return (
    <Cena duracao={D.tela}>
      <AbsoluteFill style={{...centro, justifyContent: 'flex-start', paddingTop: 60, gap: 12}}>
        <Sobe><Rotulo cor={COR.verde}>Novidade</Rotulo></Sobe>
        <Sobe atraso={8}><Titulo>A tela do PC dentro do controle</Titulo></Sobe>
        <Sobe atraso={18}><Texto tamanho={38}>A tela de cima fica no monitor. A de baixo vai para a sua mão, com toque.</Texto></Sobe>
      </AbsoluteFill>
      <AbsoluteFill style={{...centro, paddingTop: 210}}>
        <div style={{display: 'flex', alignItems: 'center', gap: 60, opacity: e, transform: `translateY(${(1 - e) * 80}px)`}}>
          {/* O monitor do PC, com a "tela de cima" */}
          <div style={{display: 'flex', flexDirection: 'column', alignItems: 'center'}}>
            <div style={{padding: 12, background: '#050507', borderRadius: 22, boxShadow: '0 0 0 2px rgba(255,255,255,0.10)'}}>
              <div style={{borderRadius: 12, overflow: 'hidden'}}><JogoFalso w={420} h={250} /></div>
            </div>
            <div style={{width: 70, height: 34, background: '#16141f'}} />
            <div style={{width: 210, height: 12, borderRadius: 6, background: '#16141f'}} />
            <Texto tamanho={28} style={{marginTop: 14}}>Monitor</Texto>
          </div>
          <Celular tela="telas/tela-3ds.png" largura={1180}>
            <div style={{position: 'absolute', left: 466, top: 12}}><JogoFalso w={1408} h={1056} toque /></div>
          </Celular>
        </div>
      </AbsoluteFill>
      <AbsoluteFill style={{...centro, justifyContent: 'flex-end', paddingBottom: 46}}>
        <div style={{display: 'flex', gap: 18}}>
          {['Nintendo DS', '3DS', 'Switch', 'Wii', '59 quadros por segundo', 'Cabo ou Wi‑Fi'].map((o, i) => <Sobe key={o} atraso={70 + i * 7}><Ficha cor={i > 3 ? COR.verde : undefined}>{o}</Ficha></Sobe>)}
        </div>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 7. Painel de corrida
const pista = (t: number, w: number, h: number): [number, number] => {
  const a = t * Math.PI * 2;
  return [w / 2 + Math.cos(a) * w * 0.36 + Math.cos(a * 2) * w * 0.07, h / 2 + Math.sin(a) * h * 0.3 + Math.sin(a * 3) * h * 0.09];
};
const PainelCorrida: React.FC<{w: number; h: number}> = ({w, h}) => {
  const f = useCurrentFrame();
  const mw = w * 0.66, pontos = Array.from({length: 121}, (_, i) => pista(i / 120, mw, h).join(',')).join(' ');
  const cores = [COR.violeta, '#f87171', '#fbbf24', '#34d399', '#60a5fa', '#f472b6'];
  const nomes = ['Você', 'Leo', 'Bia', 'Rui', 'Ana', 'Téo'];
  const ordem = [1, 0, 2, 3, 4, 5].map((i, pos) => (f > 95 && pos < 2 ? [0, 1][pos] : i));
  return (
    <div style={{width: w, height: h, background: '#0f0e17', display: 'flex', fontFamily: 'Nunito, sans-serif', color: '#fff'}}>
      <svg width={mw} height={h}>
        <polyline points={pontos} fill="none" stroke="#2c2940" strokeWidth={70} strokeLinejoin="round" />
        <polyline points={pontos} fill="none" stroke="#4a4666" strokeWidth={6} strokeDasharray="22 22" />
        {cores.map((c, i) => {
          const [x, y] = pista((f / (300 - i * 4) + 0.06 * (5 - i) + (i === 0 ? 0.02 : 0)) % 1, mw, h);
          return <circle key={i} cx={x} cy={y} r={i === 0 ? 30 : 22} fill={c} stroke="#fff" strokeWidth={i === 0 ? 8 : 4} />;
        })}
      </svg>
      <div style={{flex: 1, padding: '40px 36px', display: 'flex', flexDirection: 'column', gap: 16}}>
        <div style={{fontSize: 44, fontWeight: 900, color: COR.suave}}>VOLTA <span style={{color: '#fff', fontSize: 76}}>2</span>/3</div>
        {ordem.map((i, pos) => (
          <div key={pos} style={{display: 'flex', alignItems: 'center', gap: 18, fontSize: 44, fontWeight: 800, padding: '10px 18px', borderRadius: 18, background: i === 0 ? 'rgba(139,92,246,0.35)' : 'rgba(255,255,255,0.05)'}}>
            <span style={{width: 60, color: COR.suave}}>{pos + 1}º</span>
            <span style={{width: 30, height: 30, borderRadius: '50%', background: cores[i]}} />
            <span>{nomes[i]}</span>
          </div>
        ))}
      </div>
    </div>
  );
};
const Corrida: React.FC = () => {
  const e = useEntra(12, 60);
  return (
    <Cena duracao={D.corrida}>
      <AbsoluteFill style={{padding: '70px 100px', display: 'flex', flexDirection: 'row', gap: 60, alignItems: 'center'}}>
        <div style={{width: 560, display: 'flex', flexDirection: 'column', gap: 24}}>
          <Sobe><Rotulo cor={COR.laranja}>Mario Kart Wii</Rotulo></Sobe>
          <Sobe atraso={8}><Titulo tamanho={74}>A corrida ao vivo na sua mão</Titulo></Sobe>
          <Sobe atraso={20}><Texto>Mapa da pista com os karts, classificação, volta e item, lidos do jogo em tempo real no Dolphin.</Texto></Sobe>
          <Sobe atraso={32}><Texto tamanho={30}>Acelerador com trava, drift, item e empinar em botões com ícone.</Texto></Sobe>
        </div>
        <div style={{opacity: e, transform: `translateX(${(1 - e) * 80}px)`}}>
          <Celular tela="telas/tela-mario-kart.png" largura={1130}>
            <div style={{position: 'absolute', left: 478, top: 86}}><PainelCorrida w={1211} h={908} /></div>
          </Celular>
        </div>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 8. Jogos pelo celular
const Jogos: React.FC = () => {
  const e = useEntra(12, 60);
  const f = useCurrentFrame();
  const toque = interpolate(f, [95, 105, 125], [0, 1, 0], preso);
  return (
    <Cena duracao={D.jogos}>
      <AbsoluteFill style={{padding: '70px 100px', display: 'flex', flexDirection: 'row', gap: 60, alignItems: 'center'}}>
        <div style={{opacity: e, transform: `translateX(${(e - 1) * 80}px)`}}>
          <Celular tela="telas/menu-no-pc.png" largura={1130}>
            {/* O endereço da rede local não vai para o vídeo: no lugar, o texto que o app mostra no cabo. */}
            <div style={{position: 'absolute', left: 348, top: 98, width: 528, height: 74, background: '#211f2c', display: 'flex', alignItems: 'center', fontSize: 37, fontWeight: 800, letterSpacing: 1.5, color: '#b7b3c8'}}>Conectado: USB (Linux)</div>
            <div style={{position: 'absolute', left: 890, top: 272, width: 1358, height: 116, borderRadius: 58, border: `8px solid ${COR.violetaClaro}`, opacity: toque, transform: `scale(${1 + toque * 0.02})`}} />
          </Celular>
        </div>
        <div style={{flex: 1, display: 'flex', flexDirection: 'column', gap: 24}}>
          <Sobe><Rotulo cor={COR.verde}>Novidade</Rotulo></Sobe>
          <Sobe atraso={8}><Titulo tamanho={74}>Plugou, escolheu, jogou</Titulo></Sobe>
          <Sobe atraso={20}><Texto>O menu do controle lista o que o PC oferece: a biblioteca de jogos e cada jogo. Um toque abre no computador e já troca o layout.</Texto></Sobe>
          <Sobe atraso={34}><Texto tamanho={30}>O celular só escolhe da lista que você definiu no PC.</Texto></Sobe>
        </div>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 9. Mais recursos
const Recursos: React.FC = () => {
  const itens = [
    ['docs/macros.png', 'Macros e rodas radiais', 'Combos gravados no controle, sequências, teclas do PC e turbo.'],
    ['docs/motion.png', 'Movimento', 'Giroscópio como sensor do console, ou volante por inclinação.'],
    ['docs/profiles.png', 'Perfis por jogo', 'Skin, layouts, remapeamento, macros e movimento juntos.'],
  ];
  const mais = ['Remapeamento de botões', 'Vibração do jogo', 'Controle físico acoplado', 'Nomes Xbox, PlayStation ou Nintendo', 'Tema OLED', '6 idiomas'];
  return (
    <Cena duracao={D.recursos}>
      <AbsoluteFill style={{padding: '60px 90px', display: 'flex', flexDirection: 'column', gap: 30}}>
        <div>
          <Sobe><Rotulo>E tem mais</Rotulo></Sobe>
          <Sobe atraso={8}><Titulo tamanho={72}>Tudo o que um controle sério precisa</Titulo></Sobe>
        </div>
        <div style={{display: 'flex', gap: 26}}>
          {itens.map(([img, nome, det], i) => (
            <Sobe key={nome} atraso={24 + i * 10} style={{flex: 1, display: 'flex'}}>
              <Cartao style={{flex: 1, padding: 18, display: 'flex', flexDirection: 'column', gap: 14}}>
                <Img src={staticFile(img)} style={{width: '100%', borderRadius: 20, display: 'block'}} />
                <div style={{fontSize: 40, fontWeight: 900, padding: '0 8px'}}>{nome}</div>
                <Texto tamanho={30} style={{padding: '0 8px 8px'}}>{det}</Texto>
              </Cartao>
            </Sobe>
          ))}
        </div>
        <div style={{display: 'flex', flexWrap: 'wrap', gap: 16, justifyContent: 'center'}}>
          {mais.map((m, i) => <Sobe key={m} atraso={90 + i * 7}><Ficha>{m}</Ficha></Sobe>)}
        </div>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 10. Lab
const Lab: React.FC = () => {
  const e = useEntra(12, 60);
  return (
    <Cena duracao={D.lab}>
      <AbsoluteFill style={{padding: '70px 100px', display: 'flex', flexDirection: 'row', gap: 60, alignItems: 'center'}}>
        <div style={{width: 640, display: 'flex', flexDirection: 'column', gap: 24}}>
          <Sobe><Rotulo>Mobilepad Lab</Rotulo></Sobe>
          <Sobe atraso={8}><Titulo tamanho={74}>Um laboratório dentro do app</Titulo></Sobe>
          <Sobe atraso={20}><Texto>Latência etapa por etapa, vários botões, analógico, vazão, confiabilidade e reconexão. Os números deste vídeo saíram daqui.</Texto></Sobe>
        </div>
        <Img src={staticFile('docs/lab.png')} style={{width: 1000, borderRadius: 28, opacity: e, transform: `translateX(${(1 - e) * 80}px)`, boxShadow: '0 40px 120px rgba(0,0,0,0.55), 0 0 0 2px rgba(255,255,255,0.10)'}} />
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── 11. Encerramento
const Fim: React.FC = () => (
  <Cena duracao={D.fim}>
    <AbsoluteFill style={{...centro, gap: 26}}>
      <Sobe><Img src={staticFile('docs/icon.png')} style={{width: 170, height: 170, borderRadius: 40, boxShadow: '0 30px 90px rgba(139,92,246,0.55)'}} /></Sobe>
      <Sobe atraso={10}><Titulo tamanho={130}>Mobilepad</Titulo></Sobe>
      <Sobe atraso={22}><Texto tamanho={46} style={{color: COR.texto}}>Gratuito e de código aberto.</Texto></Sobe>
      <Sobe atraso={36}><Ficha cor={COR.violeta}>github.com/pedropasinn/Mobilepad</Ficha></Sobe>
    </AbsoluteFill>
  </Cena>
);

// ───────────────────────── Skins
const SKINS: [string, string][] = [
  ['telas/layout-default.png', 'Fumê'], ['telas/skin-violeta.png', 'Violeta'], ['telas/skin-rosa.png', 'Rosa'], ['telas/skin-creme.png', 'Creme'],
  ['telas/skin-oceano.png', 'Oceano'], ['telas/skin-por-do-sol.png', 'Pôr do sol'], ['telas/skin-ouro.png', 'Ouro'], ['telas/skin-menta.png', 'Menta'],
  ['telas/skin-gelo.png', 'Gelo'], ['telas/skin-grafite.png', 'Grafite'], ['telas/skin-neon.png', 'Neon'],
];
const SKIN_INICIO = 24, SKIN_CADA = 18;
const Skins: React.FC = () => {
  const f = useCurrentFrame();
  const e = useEntra(8, 60);
  const atual = Math.min(SKINS.length - 1, Math.max(0, Math.floor((f - SKIN_INICIO) / SKIN_CADA)));
  return (
    <Cena duracao={D.skins}>
      <AbsoluteFill style={{...centro, justifyContent: 'flex-start', paddingTop: 54, gap: 10}}>
        <Sobe><Rotulo>Skins</Rotulo></Sobe>
        <Sobe atraso={8}><Titulo tamanho={76}>Treze visuais prontos. Ou importe o seu.</Titulo></Sobe>
      </AbsoluteFill>
      <AbsoluteFill style={{...centro, paddingTop: 60}}>
        <div style={{position: 'relative', width: 1180, height: 545, opacity: e, transform: `scale(${0.94 + e * 0.06})`}}>
          {SKINS.map(([src], i) => {
            const t = f - SKIN_INICIO - i * SKIN_CADA;
            const o = i === 0 ? 1 : interpolate(t, [0, 6], [0, 1], preso);
            return <div key={src} style={{position: 'absolute', inset: 0, opacity: o}}><Celular tela={src} largura={1180} /></div>;
          })}
        </div>
      </AbsoluteFill>
      <AbsoluteFill style={{...centro, justifyContent: 'flex-end', paddingBottom: 40, gap: 18}}>
        <div style={{display: 'flex', gap: 12}}>
          {SKINS.map(([src, nome], i) => (
            <Sobe key={nome} atraso={14 + i * 3} dy={20}>
              <div style={{padding: 5, borderRadius: 18, background: i === atual ? COR.violeta : 'transparent', transform: `scale(${i === atual ? 1.08 : 1})`}}>
                <Img src={staticFile(src)} style={{width: 138, borderRadius: 13, display: 'block'}} />
              </div>
            </Sobe>
          ))}
        </div>
        <Texto tamanho={36} style={{color: COR.texto, fontWeight: 800}}>{SKINS[atual][1]} <span style={{color: COR.suave, fontWeight: 600}}>· cores por botão · skins do Delta (.deltaskin)</span></Texto>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── Editor de layout
const PASSOS: [string, string, string][] = [
  ['telas/editor-1.png', 'Toque numa peça', 'Cada botão, direcional e analógico é uma peça solta.'],
  ['telas/editor-2.png', 'Arraste para onde quiser', 'Paisagem e retrato são salvos separados.'],
  ['telas/editor-3.png', 'Mude tamanho e opacidade', 'Ou esconda o que o jogo não usa.'],
  ['telas/editor-4.png', 'Crie botões próprios', 'Nome ou ícone, o que ele aperta e trava ao segurar.'],
];
const PASSO_INICIO = 20, PASSO_CADA = 66;
const Editor: React.FC = () => {
  const f = useCurrentFrame();
  const e = useEntra(12, 60);
  const atual = Math.min(PASSOS.length - 1, Math.max(0, Math.floor((f - PASSO_INICIO) / PASSO_CADA)));
  return (
    <Cena duracao={D.editor}>
      <AbsoluteFill style={{padding: '60px 90px', display: 'flex', flexDirection: 'row', gap: 56, alignItems: 'center'}}>
        <div style={{position: 'relative', width: 1120, height: 517, flexShrink: 0, opacity: e, transform: `translateX(${(e - 1) * 80}px)`}}>
          {PASSOS.map(([src], i) => {
            const o = i === 0 ? 1 : interpolate(f - PASSO_INICIO - i * PASSO_CADA, [0, 10], [0, 1], preso);
            return <div key={src} style={{position: 'absolute', inset: 0, opacity: o}}><Celular tela={src} largura={1120} /></div>;
          })}
        </div>
        <div style={{flex: 1, display: 'flex', flexDirection: 'column', gap: 18}}>
          <Sobe><Rotulo>Editor de layout</Rotulo></Sobe>
          <Sobe atraso={8}><Titulo tamanho={66}>O controle do seu jeito</Titulo></Sobe>
          <div style={{display: 'flex', flexDirection: 'column', gap: 14, marginTop: 14}}>
            {PASSOS.map(([, nome, det], i) => {
              const on = i === atual;
              return (
                <Sobe key={nome} atraso={18 + i * 6}>
                  <div style={{display: 'flex', gap: 20, alignItems: 'center', padding: '16px 22px', borderRadius: 26, background: on ? 'rgba(139,92,246,0.28)' : COR.vidro, border: `2px solid ${on ? COR.violeta : COR.borda}`, opacity: i <= atual ? 1 : 0.55}}>
                    <div style={{width: 56, height: 56, borderRadius: '50%', background: on ? COR.violeta : 'rgba(255,255,255,0.10)', display: 'flex', alignItems: 'center', justifyContent: 'center', fontSize: 30, fontWeight: 900, flexShrink: 0}}>{i + 1}</div>
                    <div>
                      <div style={{fontSize: 34, fontWeight: 900}}>{nome}</div>
                      <Texto tamanho={25}>{det}</Texto>
                    </div>
                  </div>
                </Sobe>
              );
            })}
          </div>
        </div>
      </AbsoluteFill>
    </Cena>
  );
};

// ───────────────────────── Som
const Som: React.FC<{em: number; arquivo: string; volume?: number; tom?: number}> = ({em, arquivo, volume = 0.5, tom = 1}) => (
  <Sequence from={Math.max(0, Math.round(em))} layout="none"><Audio src={staticFile(`audio/${arquivo}.wav`)} volume={volume} playbackRate={tom} /></Sequence>
);
const ORDEM = Object.keys(D) as (keyof typeof D)[];
const INICIO = Object.fromEntries(ORDEM.map((k, i) => [k, ORDEM.slice(0, i).reduce((a, x) => a + D[x], 0)])) as Record<keyof typeof D, number>;
const Sons: React.FC = () => {
  const s: React.ReactNode[] = [];
  const poe = (em: number, arquivo: string, volume?: number, tom?: number) => s.push(<Som key={s.length} em={em} arquivo={arquivo} volume={volume} tom={tom} />);
  const serie = (cena: keyof typeof D, atraso: number, passo: number, n: number, arquivo = 'pop', volume = 0.35) => {
    for (let i = 0; i < n; i++) poe(INICIO[cena] + atraso + i * passo, arquivo, volume, 1 + i * 0.06);
  };
  ORDEM.slice(1).forEach((k) => poe(INICIO[k] - 9, 'passagem', 0.3));
  poe(4, 'marca', 0.55);
  serie('controle', 50, 7, 5);
  serie('conexoes', 26, 14, 3, 'cartao', 0.5);
  poe(INICIO.latencia + 30, 'sobe', 0.3); poe(INICIO.latencia + 112, 'confirma', 0.4);
  serie('layouts', 30, 40, 4, 'troca', 0.4);
  for (let i = 1; i < SKINS.length; i++) poe(INICIO.skins + SKIN_INICIO + i * SKIN_CADA, 'troca', 0.3, 0.9 + (i % 4) * 0.08);
  for (let i = 0; i < PASSOS.length; i++) poe(INICIO.editor + PASSO_INICIO + i * PASSO_CADA, i === 3 ? 'pop' : 'toque', 0.5);
  poe(INICIO.editor + PASSO_INICIO + 2 * PASSO_CADA + 3, 'sobe', 0.18, 2.2);
  serie('tela', 70, 7, 6);
  [150, 195, 240].forEach((t) => poe(INICIO.tela + t, 'toque', 0.55));
  poe(INICIO.corrida + 95, 'confirma', 0.45);
  poe(INICIO.jogos + 95, 'toque', 0.6); poe(INICIO.jogos + 104, 'confirma', 0.45, 1.12);
  serie('recursos', 24, 10, 3, 'cartao', 0.5); serie('recursos', 90, 7, 6);
  poe(INICIO.fim + 6, 'marca', 0.6);
  return <>{s}</>;
};

export const Lancamento: React.FC = () => (
  <AbsoluteFill style={{background: COR.fundo}}>
    <Fundo />
    <Audio src={staticFile('audio/trilha.wav')} volume={0.5} />
    <Sons />
    <Series>
      <Series.Sequence durationInFrames={D.abertura}><Abertura /></Series.Sequence>
      <Series.Sequence durationInFrames={D.controle}><Controle /></Series.Sequence>
      <Series.Sequence durationInFrames={D.conexoes}><Conexoes /></Series.Sequence>
      <Series.Sequence durationInFrames={D.latencia}><Latencia /></Series.Sequence>
      <Series.Sequence durationInFrames={D.layouts}><Layouts /></Series.Sequence>
      <Series.Sequence durationInFrames={D.skins}><Skins /></Series.Sequence>
      <Series.Sequence durationInFrames={D.editor}><Editor /></Series.Sequence>
      <Series.Sequence durationInFrames={D.tela}><SegundaTela /></Series.Sequence>
      <Series.Sequence durationInFrames={D.corrida}><Corrida /></Series.Sequence>
      <Series.Sequence durationInFrames={D.jogos}><Jogos /></Series.Sequence>
      <Series.Sequence durationInFrames={D.recursos}><Recursos /></Series.Sequence>
      <Series.Sequence durationInFrames={D.lab}><Lab /></Series.Sequence>
      <Series.Sequence durationInFrames={D.fim}><Fim /></Series.Sequence>
    </Series>
  </AbsoluteFill>
);
