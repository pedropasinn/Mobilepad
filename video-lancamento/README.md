# Launch video

The Mobilepad launch video (90 s, 1920×1080, Portuguese), made with [Remotion](https://www.remotion.dev).
The rendered file is in [`docs/video/`](../docs/video/mobilepad-lancamento.mp4).

- `src/Video.tsx`: the scenes, their texts and durations, and where each sound plays.
- `public/telas/`: screenshots taken from the app on a phone (layouts, skins, layout editor, menu).
- `audio/gerar.py`: synthesises the soundtrack and the sound effects from scratch (no samples),
  into `public/audio/`.

The game pictures inside the "second screen" scenes are drawn by the video itself; no game footage
is used.

```sh
npm install
python3 -m venv audio/.venv && audio/.venv/bin/pip install -r audio/requirements.txt
audio/.venv/bin/python audio/gerar.py   # soundtrack and effects
npm run studio                          # preview and edit
npm run render                          # out/mobilepad-lancamento.mp4
```
