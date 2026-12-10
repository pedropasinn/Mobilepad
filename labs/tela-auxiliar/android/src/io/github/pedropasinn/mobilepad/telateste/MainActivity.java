package io.github.pedropasinn.mobilepad.telateste;

import android.app.Activity;
import android.graphics.Color;
import android.media.Image;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.os.Bundle;
import android.os.Process;
import android.view.InputDevice;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.Surface;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.WindowManager;
import android.widget.FrameLayout;
import android.widget.TextView;

import java.io.DataInputStream;
import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.nio.ByteBuffer;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.LinkedBlockingQueue;

/** Protótipo da tela auxiliar: mostra o vídeo H.264 que vem do PC pelo cabo e devolve os toques. */
public class MainActivity extends Activity implements SurfaceHolder.Callback {
    static final int W = 1280, H = 720, PORTA = 47810, CELL_W = 58, CELL_H = 48, CELULAS = 22;
    final LinkedBlockingQueue<byte[]> saida = new LinkedBlockingQueue<>();
    final ConcurrentHashMap<Long, Long> enfileirado = new ConcurrentHashMap<>();
    volatile boolean rodando;
    TextView status;
    SurfaceView tela;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        setShowWhenLocked(true); setTurnScreenOn(true);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        FrameLayout raiz = new FrameLayout(this); raiz.setBackgroundColor(Color.BLACK);
        tela = new SurfaceView(this);
        raiz.addView(tela, new FrameLayout.LayoutParams(1, 1, Gravity.CENTER));
        status = new TextView(this); status.setTextColor(Color.WHITE); status.setTextSize(12);
        status.setText("aguardando o PC…");
        raiz.addView(status, new FrameLayout.LayoutParams(-2, -2, Gravity.BOTTOM | Gravity.START));
        setContentView(raiz);
        raiz.addOnLayoutChangeListener((v, l, t, r, bo, ol, ot, or, ob) -> {
            int w = r - l, h = bo - t, vw = w, vh = w * H / W;      // 16:9 dentro da tela
            if (vh > h) { vh = h; vw = h * W / H; }
            FrameLayout.LayoutParams p = (FrameLayout.LayoutParams) tela.getLayoutParams();
            if (p.width != vw || p.height != vh) { p.width = vw; p.height = vh; tela.setLayoutParams(p); }
        });
        tela.getHolder().addCallback(this);
        tela.setOnTouchListener((v, e) -> { toque(e, v.getWidth(), v.getHeight()); return true; });
    }

    void toque(MotionEvent e, int w, int h) {
        int acao = e.getActionMasked(), fora = -1;
        // mesmo ajuste do controle do Mobilepad: toques sem espera pelo próximo quadro
        if (acao == MotionEvent.ACTION_DOWN) tela.requestUnbufferedDispatch(InputDevice.SOURCE_CLASS_POINTER);
        if (acao == MotionEvent.ACTION_POINTER_UP) fora = e.getActionIndex();
        boolean fim = acao == MotionEvent.ACTION_UP || acao == MotionEvent.ACTION_CANCEL;
        int n = fim ? 0 : e.getPointerCount() - (fora >= 0 ? 1 : 0);
        ByteBuffer m = ByteBuffer.allocate(2 + n * 5);
        m.put((byte) 'T').put((byte) n);
        if (!fim) for (int i = 0; i < e.getPointerCount(); i++) {
            if (i == fora) continue;
            int x = Math.max(0, Math.min(65535, (int) (e.getX(i) / w * 65535)));
            int y = Math.max(0, Math.min(65535, (int) (e.getY(i) / h * 65535)));
            m.put((byte) e.getPointerId(i)).putShort((short) x).putShort((short) y);
        }
        saida.offer(m.array());
    }

    @Override public void surfaceCreated(SurfaceHolder h) {
        if (rodando) return;
        rodando = true;
        final Surface s = h.getSurface();
        new Thread(() -> rede(s), "rede").start();
    }
    @Override public void surfaceChanged(SurfaceHolder h, int f, int w, int hh) {}
    @Override public void surfaceDestroyed(SurfaceHolder h) { rodando = false; finish(); }

    void dizer(String t) { runOnUiThread(() -> status.setText(t)); }

    MediaCodec criar(Surface s) throws Exception {
        MediaFormat f = MediaFormat.createVideoFormat("video/avc", W, H);
        f.setInteger(MediaFormat.KEY_LOW_LATENCY, 1);
        f.setInteger(MediaFormat.KEY_PRIORITY, 0);
        if (s == null) f.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420Flexible);
        MediaCodec c = MediaCodec.createDecoderByType("video/avc");
        c.configure(f, s, null, 0); c.start();
        return c;
    }

    void rede(Surface surface) {
        try { Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY); } catch (Exception ignored) {}
        while (rodando) {
            Socket sk = new Socket();
            MediaCodec exibe = null, mede = null;
            try {
                sk.setTcpNoDelay(true);
                sk.connect(new InetSocketAddress("127.0.0.1", PORTA), 1000);
                final OutputStream out = sk.getOutputStream();
                saida.clear();
                Thread escritor = new Thread(() -> {
                    try { while (true) { out.write(saida.take()); out.flush(); } } catch (Exception ignored) {}
                }, "escritor");
                escritor.start();
                exibe = criar(surface); mede = criar(null);
                final MediaCodec fe = exibe, fm = mede;
                final long[] cont = new long[2];
                Thread te = new Thread(() -> drenar(fe, true, cont), "exibe"), tm = new Thread(() -> drenar(fm, false, cont), "mede");
                te.start(); tm.start();
                dizer("conectado");
                DataInputStream in = new DataInputStream(sk.getInputStream());
                long ultimo = System.nanoTime(), n = 0;
                while (rodando) {
                    int len = in.readInt(); int tipo = in.readUnsignedByte();
                    int seq = in.readInt(); byte[] au = new byte[len - 5]; in.readFully(au);
                    saida.offer(ByteBuffer.allocate(5).put((byte) 'A').putInt(seq).array());
                    if (tipo != 'V') continue;
                    enfileirado.put((long) seq, System.nanoTime());
                    alimentar(exibe, au, seq); alimentar(mede, au, seq);
                    n++;
                    long agora = System.nanoTime();
                    if (agora - ultimo > 1_000_000_000L) {
                        dizer(n + " quadros/s · exibidos " + cont[0] + " · medidos " + cont[1]);
                        n = 0; ultimo = agora;
                    }
                }
                escritor.interrupt();
            } catch (Exception e) {
                dizer("sem conexão com o PC (" + e.getClass().getSimpleName() + "), tentando de novo…");
                try { Thread.sleep(700); } catch (InterruptedException ignored) {}
            } finally {
                try { sk.close(); } catch (Exception ignored) {}
                try { if (exibe != null) { exibe.stop(); exibe.release(); } } catch (Exception ignored) {}
                try { if (mede != null) { mede.stop(); mede.release(); } } catch (Exception ignored) {}
            }
        }
    }

    void alimentar(MediaCodec c, byte[] au, int seq) {
        int i = c.dequeueInputBuffer(20000);
        if (i < 0) return;                       // decodificador ocupado: descarta este quadro
        ByteBuffer b = c.getInputBuffer(i); b.clear(); b.put(au);
        c.queueInputBuffer(i, 0, au.length, seq, 0);
    }

    void drenar(MediaCodec c, boolean exibir, long[] cont) {
        MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
        try { Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY); } catch (Exception ignored) {}
        try {
            while (rodando) {
                int i = c.dequeueOutputBuffer(info, 20000);
                if (i < 0) continue;
                if (exibir) { c.releaseOutputBuffer(i, true); cont[0]++; continue; }
                long agora = System.nanoTime();
                Long t = enfileirado.remove(info.presentationTimeUs);
                int decodUs = t == null ? 0 : (int) ((agora - t) / 1000);
                Image img = c.getOutputImage(i);
                if (img != null) {
                    Image.Plane y = img.getPlanes()[0];
                    ByteBuffer yb = y.getBuffer(); int passo = y.getRowStride();
                    int cx = img.getCropRect().left, cy = img.getCropRect().top;
                    int[] v = new int[CELULAS];
                    for (int k = 0; k < CELULAS; k++)
                        v[k] = yb.get((cy + CELL_H / 2) * passo + cx + k * CELL_W + CELL_W / 2) & 0xFF;
                    int limiar = (v[0] + v[CELULAS - 1]) / 2, bits = 0;
                    for (int k = 0; k < CELULAS; k++) bits = (bits << 1) | (v[k] > limiar ? 1 : 0);
                    img.close();
                    saida.offer(ByteBuffer.allocate(9).put((byte) 'E').putInt(bits).putInt(decodUs).array());
                    cont[1]++;
                }
                c.releaseOutputBuffer(i, false);
            }
        } catch (Exception ignored) {}
    }

    @Override protected void onDestroy() { rodando = false; super.onDestroy(); }
}
