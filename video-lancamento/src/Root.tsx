import React from 'react';
import {Composition} from 'remotion';
import {Lancamento, DURACAO} from './Video';

export const Root: React.FC = () => (
  <Composition id="Lancamento" component={Lancamento} durationInFrames={DURACAO} fps={30} width={1920} height={1080} />
);
