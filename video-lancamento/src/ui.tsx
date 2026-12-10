import React from 'react';
import {AbsoluteFill, Img, continueRender, delayRender, interpolate, spring, staticFile, useCurrentFrame, useVideoConfig} from 'remotion';

// A fonte do próprio app (Nunito variável), carregada antes do primeiro quadro.
const espera = delayRender('fonte');
const fonte = new FontFace('Nunito', `url(${staticFile('nunito.ttf')})`, {weight: '200 1000'});
fonte.load().then((f) => { (document.fonts as any).add(f); continueRender(espera); }).catch(() => continueRender(espera));

export const COR = {
  fundo: '#0d0b16', violeta: '#8b5cf6', violetaClaro: '#c8b1ff', verde: '#34d399', laranja: '#fb923c',
  azul: '#60a5fa', rosa: '#fb7185', texto: '#f4f1ff', suave: '#a8a2c0', vidro: 'rgba(255,255,255,0.06)', borda: 'rgba(255,255,255,0.12)',
};
export const FAMILIA = 'Nunito, sans-serif';

/** 0→1 com mola, a partir de `atraso` quadros dentro da cena. */
export const useEntra = (atraso = 0, rigidez = 90) => {
  const f = useCurrentFrame();
  const {fps} = useVideoConfig();
  return spring({frame: f - atraso, fps, config: {damping: 200, stiffness: rigidez}});
};

/** Aparece subindo. */
export const Sobe: React.FC<{atraso?: number; dy?: number; style?: React.CSSProperties; children: React.ReactNode}> = ({atraso = 0, dy = 40, style, children}) => {
  const e = useEntra(atraso);
  return <div style={{opacity: e, transform: `translateY(${(1 - e) * dy}px)`, ...style}}>{children}</div>;
};

/** Fundo do app: roxo profundo com duas luzes que se movem devagar. */
export const Fundo: React.FC = () => {
  const f = useCurrentFrame();
  const a = f / 240;
  return (
    <AbsoluteFill style={{background: 'linear-gradient(160deg, #1b1236 0%, #0d0b16 55%, #08111a 100%)'}}>
      <div style={{position: 'absolute', width: 1100, height: 1100, borderRadius: '50%', left: -300 + Math.sin(a) * 80, top: -420 + Math.cos(a) * 60,
        background: 'radial-gradient(circle, rgba(139,92,246,0.34), rgba(139,92,246,0) 65%)'}} />
      <div style={{position: 'absolute', width: 1000, height: 1000, borderRadius: '50%', right: -260 + Math.cos(a * 0.8) * 90, bottom: -480 + Math.sin(a * 0.8) * 70,
        background: 'radial-gradient(circle, rgba(45,212,191,0.20), rgba(45,212,191,0) 65%)'}} />
    </AbsoluteFill>
  );
};

/** Uma cena: entra e sai com um fade curto. */
export const Cena: React.FC<{duracao: number; children: React.ReactNode}> = ({duracao, children}) => {
  const f = useCurrentFrame();
  const o = interpolate(f, [0, 12, duracao - 12, duracao], [0, 1, 1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
  return <AbsoluteFill style={{opacity: o, fontFamily: FAMILIA, color: COR.texto}}>{children}</AbsoluteFill>;
};

export const Titulo: React.FC<{children: React.ReactNode; tamanho?: number; style?: React.CSSProperties}> = ({children, tamanho = 84, style}) => (
  <div style={{fontSize: tamanho, fontWeight: 900, lineHeight: 1.05, letterSpacing: -1.5, ...style}}>{children}</div>
);
export const Texto: React.FC<{children: React.ReactNode; tamanho?: number; style?: React.CSSProperties}> = ({children, tamanho = 36, style}) => (
  <div style={{fontSize: tamanho, fontWeight: 600, lineHeight: 1.3, color: COR.suave, ...style}}>{children}</div>
);
export const Rotulo: React.FC<{children: React.ReactNode; cor?: string}> = ({children, cor = COR.violetaClaro}) => (
  <div style={{fontSize: 26, fontWeight: 900, letterSpacing: 6, textTransform: 'uppercase', color: cor}}>{children}</div>
);
export const Ficha: React.FC<{children: React.ReactNode; cor?: string}> = ({children, cor}) => (
  <div style={{padding: '12px 26px', borderRadius: 999, background: COR.vidro, border: `2px solid ${cor ?? COR.borda}`, fontSize: 30, fontWeight: 800, color: COR.texto, whiteSpace: 'nowrap'}}>{children}</div>
);
export const Cartao: React.FC<{children: React.ReactNode; style?: React.CSSProperties}> = ({children, style}) => (
  <div style={{background: COR.vidro, border: `2px solid ${COR.borda}`, borderRadius: 36, padding: 36, ...style}}>{children}</div>
);

/**
 * Um celular deitado mostrando uma captura do app (2340 × 1080). Os filhos são desenhados por
 * cima, nas coordenadas da própria captura.
 */
export const Celular: React.FC<{tela: string; largura: number; style?: React.CSSProperties; children?: React.ReactNode}> = ({tela, largura, style, children}) => {
  const moldura = largura * 0.012;
  const w = largura - moldura * 2, h = (w * 1080) / 2340;
  return (
    <div style={{width: largura, padding: moldura, borderRadius: largura * 0.045, background: '#050507', boxSizing: 'border-box',
      boxShadow: '0 40px 120px rgba(0,0,0,0.55), 0 0 0 2px rgba(255,255,255,0.10)', ...style}}>
      <div style={{width: w, height: h, borderRadius: largura * 0.034, overflow: 'hidden', position: 'relative'}}>
        <Img src={staticFile(tela)} style={{width: w, height: h, display: 'block'}} />
        {children ? (
          <div style={{position: 'absolute', left: 0, top: 0, width: 2340, height: 1080, transform: `scale(${w / 2340})`, transformOrigin: '0 0'}}>{children}</div>
        ) : null}
      </div>
    </div>
  );
};
