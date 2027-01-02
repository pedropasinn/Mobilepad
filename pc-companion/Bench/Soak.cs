using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Mobilepad.Companion.Ensaio;

// =====================================================================================================
// Ensaio (bancada de soak + latência) do receptor.
//
//   dotnet run -c Release --project pc-companion/Bench -- --soak [--out DIR] [--strict] [--rotulo TEXTO]
//
// Roda o CompanionServer REAL in-process (porta livre, sem descoberta) com uma plataforma falsa que
// registra cada CreatePad, cada Update (com timestamp Stopwatch), cada Dispose e cada Apply/ReleaseAll
// do teclado; e "telefones falsos" que falam o protocolo pelos sockets reais:
//   - USB   : TCP para 127.0.0.1 (o receptor trata qualquer peer loopback como USB, estados no TCP);
//   - Wi-Fi : hello em TCP para o IPv4 de uma interface não-loopback + estados por UDP na porta
//             devolvida pela resposta do hello.
// Cada estado leva em LeftX um contador crescente, que identifica qual estado foi aplicado ao pad.
//
// Só usa a superfície pública estável do Core (IPlatform, IVirtualPad, IKeyboardOutput, ControllerState,
// CompanionServer(platform, port, discovery)), e define as próprias constantes de protocolo, para rodar
// contra qualquer versão do receptor e mostrar o comportamento antes/depois de uma correção.
//
// Extensões toleradas (não exigidas): tipo 35 do PC (heartbeat: u32 ms, u16 rtt 0,1 ms, u8 flags) é
// respondido com tipo 36 levando o mesmo u32; outros tipos desconhecidos são ignorados; ao encerrar de
// propósito o telefone manda tipo 37 (sem payload) antes de fechar — nunca nos cenários de queda abrupta
// ou meia-conexão.
// =====================================================================================================

internal static class Wire
{
    public const byte TypeHello = 0;
    public const byte TypeState = 1;
    public const byte TypeKeyboard = 16;
    public const byte TypeHeartbeat = 35;
    public const byte TypeHeartbeatAck = 36;
    public const byte TypeBye = 37;
    public const ushort ButtonA = 0x1000;
    public static readonly byte[] Magic = "MBP"u8.ToArray();

    /// <summary>Telefone -> PC: u16 tamanho | major 1 | minor 9 | u16 sequência | tipo | payload.</summary>
    public static byte[] Frame(byte type, ushort seq, ReadOnlySpan<byte> payload)
    {
        var p = new byte[7 + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(p, (ushort)p.Length);
        p[2] = 1;
        p[3] = 9;
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(4), seq);
        p[6] = type;
        payload.CopyTo(p.AsSpan(7));
        return p;
    }

    public static byte[] State(ushort buttons, int counter, byte lt = 0, byte rt = 0)
    {
        var p = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(p, buttons);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(2), (short)counter);
        p[10] = lt;
        p[11] = rt;
        return p;
    }

    public static bool IsNeutral(ControllerState s) => s == default;
}

internal static class T
{
    public static long Now => Stopwatch.GetTimestamp();
    public static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    public static long Ticks(double ms) => (long)(ms * Stopwatch.Frequency / 1000);
}

// ------------------------------------------------------------------------------------------------
// Plataforma falsa que registra tudo
// ------------------------------------------------------------------------------------------------

internal readonly record struct PadEvent(long T, ControllerState S);

internal sealed class SoakPlatform : IPlatform
{
    public byte OsCode => 1; // Windows: o caminho que o app usa com o ViGEm
    public readonly object Gate = new();
    public readonly List<SoakPad> Pads = new();
    public readonly List<SoakKeyboard> Keyboards = new();
    public int Creates, Disposes;
    /// <summary>Primeiro instante em que cada contador (LeftX como u16) foi aplicado; 0 = nunca.</summary>
    public readonly long[] FirstApplied = new long[65536];
    /// <summary>Quantas vezes cada contador foi aplicado.</summary>
    public readonly int[] AppliedCount = new int[65536];

    public IVirtualPad CreatePad()
    {
        lock (Gate)
        {
            var pad = new SoakPad(this, Pads.Count, T.Now);
            Pads.Add(pad);
            Creates++;
            return pad;
        }
    }

    public IKeyboardOutput CreateKeyboard()
    {
        lock (Gate)
        {
            var k = new SoakKeyboard(this);
            Keyboards.Add(k);
            return k;
        }
    }

    internal void OnUpdate(SoakPad pad, ControllerState s, long t)
    {
        lock (Gate)
        {
            pad.Log.Add(new PadEvent(t, s));
            ushort c = (ushort)s.LeftX;
            if (c != 0)
            {
                AppliedCount[c]++;
                if (FirstApplied[c] == 0) Volatile.Write(ref FirstApplied[c], t);
            }
        }
    }

    public long Applied(int counter) => Volatile.Read(ref FirstApplied[(ushort)counter]);

    /// <summary>O pad que recebeu este contador (identifica a sessão sem depender da ordem de criação).</summary>
    public SoakPad? PadWithCounter(int counter)
    {
        lock (Gate) return Pads.FirstOrDefault(p => p.Log.Any(e => e.S.LeftX == (short)counter));
    }

    public bool WaitApplied(int counter, int timeoutMs)
    {
        long deadline = T.Now + T.Ticks(timeoutMs);
        while (Applied(counter) == 0)
        {
            if (T.Now > deadline) return false;
            Thread.Sleep(1);
        }
        return true;
    }

    /// <summary>Alguma tecla (uso HID) ainda pressionada em algum teclado.</summary>
    public bool KeyHeld(byte usage)
    {
        lock (Gate) return Keyboards.Any(k => k.Pressed.Contains(usage));
    }
}

internal sealed class SoakPad : IVirtualPad
{
    private readonly SoakPlatform _platform;
    public readonly int Index;
    public readonly long CreatedAt;
    public readonly List<PadEvent> Log = new();
    public long DisposedAt;

    public SoakPad(SoakPlatform platform, int index, long createdAt)
    {
        _platform = platform;
        Index = index;
        CreatedAt = createdAt;
    }

    public event Action<byte, byte, byte>? Feedback { add { } remove { } }

    public void Update(ControllerState state)
    {
        long t = T.Now; // antes de qualquer registro: é o instante que a latência mede
        _platform.OnUpdate(this, state, t);
    }

    public void Dispose()
    {
        lock (_platform.Gate)
        {
            if (DisposedAt != 0) return;
            DisposedAt = T.Now;
            _platform.Disposes++;
        }
    }

    public bool Disposed { get { lock (_platform.Gate) return DisposedAt != 0; } }

    public ControllerState Current { get { lock (_platform.Gate) return Log.Count > 0 ? Log[^1].S : default; } }

    public List<PadEvent> Snapshot() { lock (_platform.Gate) return Log.ToList(); }
}

internal sealed class SoakKeyboard : IKeyboardOutput
{
    private readonly SoakPlatform _platform;
    public readonly HashSet<byte> Pressed = new();
    public int Applies, ReleaseAlls;

    public SoakKeyboard(SoakPlatform platform) => _platform = platform;

    public void Apply(ReadOnlySpan<byte> payload)
    {
        lock (_platform.Gate)
        {
            Applies++;
            Pressed.Clear();
            if (payload.Length < 2) return;
            int n = Math.Min(payload[1], payload.Length - 2);
            for (int i = 0; i < n; i++) Pressed.Add(payload[2 + i]);
        }
    }

    public void ReleaseAll()
    {
        lock (_platform.Gate)
        {
            ReleaseAlls++;
            Pressed.Clear();
        }
    }
}

// ------------------------------------------------------------------------------------------------
// Telefone falso
// ------------------------------------------------------------------------------------------------

internal sealed class FakePhone : IDisposable
{
    private readonly IPAddress _target;
    private readonly int _port;
    private readonly ulong _id;
    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private UdpClient? _udp;
    private IPEndPoint? _udpDest;
    private readonly object _write = new();
    private ushort _seq = 1;
    private byte[]? _last;
    private Thread? _keepAlive;
    private readonly ManualResetEventSlim _stopKeepAlive = new();
    private readonly ManualResetEventSlim _hello = new();
    private byte[] _helloPayload = [];
    private bool _closed;

    public ushort UdpPort { get; private set; }
    public bool ReplyMbp { get; private set; }
    public bool ViaUdp => UdpPort != 0;
    /// <summary>Para tudo: estados, keep-alive e respostas de heartbeat (meia-conexão).</summary>
    public volatile bool Silent;
    public int Heartbeats, HeartbeatAcks, Unknown;
    public long PcClosedAt;
    /// <summary>Destino UDP alternativo (proxy de impairment).</summary>
    public IPEndPoint? UdpOverride;

    public FakePhone(IPAddress target, int port, ulong id)
    {
        _target = target;
        _port = port;
        _id = id;
    }

    public bool Connect(int timeoutMs = 3000)
    {
        _tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
        if (!_tcp.ConnectAsync(_target, _port).Wait(timeoutMs)) return false;
        _stream = _tcp.GetStream();
        new Thread(ReadLoop) { IsBackground = true, Name = "telefone falso: leitura" }.Start();
        var hello = new byte[12];
        BinaryPrimitives.WriteUInt64BigEndian(hello, _id);
        Wire.Magic.CopyTo(hello, 8);
        hello[11] = 1;
        if (!SendTcp(Wire.TypeHello, hello)) return false;
        if (!_hello.Wait(timeoutMs) || _helloPayload.Length < 3) return false;
        UdpPort = BinaryPrimitives.ReadUInt16LittleEndian(_helloPayload);
        ReplyMbp = _helloPayload.Length >= 6 && _helloPayload.AsSpan(3, 3).SequenceEqual(Wire.Magic);
        if (UdpPort != 0)
        {
            var local = ((IPEndPoint)_tcp.Client.LocalEndPoint!).Address;
            if (local.IsIPv4MappedToIPv6) local = local.MapToIPv4();
            _udp = new UdpClient(new IPEndPoint(local, 0));
            _udpDest = new IPEndPoint(_target, UdpPort);
        }
        return true;
    }

    private void ReadLoop()
    {
        try
        {
            var len = new byte[2];
            while (true)
            {
                _stream!.ReadExactly(len);
                int n = BinaryPrimitives.ReadUInt16LittleEndian(len);
                if (n < 5) throw new IOException("quadro inválido");
                var rest = new byte[n - 2];
                _stream.ReadExactly(rest);
                byte type = rest[2];
                var payload = rest.AsSpan(3);
                switch (type)
                {
                    case Wire.TypeHello:
                        _helloPayload = payload.ToArray();
                        _hello.Set();
                        break;
                    case Wire.TypeHeartbeat:
                        Interlocked.Increment(ref Heartbeats);
                        if (!Silent && payload.Length >= 4)
                        {
                            SendTcp(Wire.TypeHeartbeatAck, payload[..4].ToArray());
                            Interlocked.Increment(ref HeartbeatAcks);
                        }
                        break;
                    case 2: case 31: case 33: case 34: break; // conhecidos, sem interesse aqui
                    default: Interlocked.Increment(ref Unknown); break;
                }
            }
        }
        catch (Exception)
        {
            Interlocked.CompareExchange(ref PcClosedAt, T.Now, 0);
        }
    }

    public bool SendTcp(byte type, byte[] payload)
    {
        try
        {
            lock (_write)
            {
                var f = Wire.Frame(type, _seq, payload);
                _seq = (ushort)((_seq + 1) % 65535);
                _stream!.Write(f);
            }
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>Manda um estado (UDP no Wi-Fi, TCP no USB) e o guarda para o keep-alive.</summary>
    public bool SendState(byte[] state)
    {
        _last = state;
        if (Silent) return false;
        if (_udp is null) return SendTcp(Wire.TypeState, state);
        try
        {
            lock (_write)
            {
                var f = Wire.Frame(Wire.TypeState, _seq, state);
                _seq = (ushort)((_seq + 1) % 65535);
                _udp.Send(f, f.Length, UdpOverride ?? _udpDest);
            }
            return true;
        }
        catch (Exception) { return false; }
    }

    public bool SendKeyboard(byte modifiers, params byte[] usages)
    {
        var p = new byte[2 + usages.Length];
        p[0] = modifiers;
        p[1] = (byte)usages.Length;
        usages.CopyTo(p, 2);
        return SendTcp(Wire.TypeKeyboard, p);
    }

    /// <summary>Como o app: repete o último estado a cada 200 ms.</summary>
    public void StartKeepAlive(int intervalMs = 200)
    {
        if (_keepAlive is not null) return;
        _stopKeepAlive.Reset();
        _keepAlive = new Thread(() =>
        {
            while (!_stopKeepAlive.Wait(intervalMs))
                if (!Silent && _last is { } s) SendState(s);
        }) { IsBackground = true, Name = "telefone falso: keep-alive" };
        _keepAlive.Start();
    }

    public void StopKeepAlive()
    {
        _stopKeepAlive.Set();
        _keepAlive?.Join(1000);
        _keepAlive = null;
    }

    /// <summary>Meia-conexão: para de mandar tudo, mas o TCP continua aberto.</summary>
    public void GoSilent()
    {
        Silent = true;
        StopKeepAlive();
    }

    /// <summary>Encerramento de propósito: tipo 37 e fechamento ordenado.</summary>
    public void CloseGraceful()
    {
        if (_closed) return;
        StopKeepAlive();
        Silent = false;
        SendTcp(Wire.TypeBye, []);
        try { _tcp?.Client.Shutdown(SocketShutdown.Send); } catch (Exception) { }
        Release();
    }

    /// <summary>Queda abrupta: RST, sem tipo 37.</summary>
    public void Abort()
    {
        if (_closed) return;
        Silent = true;
        StopKeepAlive();
        try
        {
            _tcp!.Client.LingerState = new LingerOption(true, 0);
            _tcp.Client.Close();
        }
        catch (Exception) { }
        Release();
    }

    private void Release()
    {
        _closed = true;
        try { _tcp?.Dispose(); } catch (Exception) { }
        try { _udp?.Dispose(); } catch (Exception) { }
    }

    public void Dispose()
    {
        // Limpeza no fim de um cenário: sem tipo 37 se o cenário deixou a conexão meia-aberta/derrubada.
        if (Silent) Abort(); else CloseGraceful();
    }
}

// ------------------------------------------------------------------------------------------------
// Proxy UDP com reordenação, duplicação e perda
// ------------------------------------------------------------------------------------------------

internal sealed class UdpImpairProxy : IDisposable
{
    private readonly UdpClient _sock;
    private readonly IPEndPoint _dest;
    private readonly Random _rng;
    private readonly double _swap, _dup, _loss;
    private volatile bool _stop;
    private readonly Thread _thread;
    public int Received, Forwarded, Dropped, Duplicated, Swapped;
    public IPEndPoint Endpoint => (IPEndPoint)_sock.Client.LocalEndPoint!;

    public UdpImpairProxy(IPAddress bind, IPEndPoint dest, int seed, double swap, double dup, double loss)
    {
        _sock = new UdpClient(new IPEndPoint(bind, 0));
        _sock.Client.ReceiveTimeout = 30;
        _dest = dest;
        _rng = new Random(seed);
        _swap = swap; _dup = dup; _loss = loss;
        _thread = new Thread(Loop) { IsBackground = true, Name = "proxy UDP" };
        _thread.Start();
    }

    private void Send(byte[] p, int copies)
    {
        for (int i = 0; i < copies; i++)
        {
            try { _sock.Send(p, p.Length, _dest); Forwarded++; } catch (Exception) { }
        }
    }

    private void Loop()
    {
        byte[]? held = null;
        int heldCopies = 0;
        var from = new IPEndPoint(IPAddress.Any, 0);
        while (!_stop)
        {
            byte[] p;
            try { p = _sock.Receive(ref from); }
            catch (SocketException)
            {
                // Nada chegou em 30 ms: solta o datagrama retido (não o prende para sempre).
                if (held is not null) { Send(held, heldCopies); held = null; }
                continue;
            }
            catch (ObjectDisposedException) { return; }
            Received++;
            if (_rng.NextDouble() < _loss) { Dropped++; continue; }
            int copies = 1;
            if (_rng.NextDouble() < _dup) { copies = 2; Duplicated++; }
            if (held is not null)
            {
                // Troca de par adjacente: o mais novo sai antes do retido.
                Send(p, copies);
                Send(held, heldCopies);
                held = null;
                Swapped++;
            }
            else if (_rng.NextDouble() < _swap)
            {
                held = p;
                heldCopies = copies;
            }
            else Send(p, copies);
        }
    }

    public void Dispose()
    {
        _stop = true;
        _sock.Dispose();
        _thread.Join(500);
    }
}

// ------------------------------------------------------------------------------------------------
// Resultado e estatística
// ------------------------------------------------------------------------------------------------

internal sealed class ScenarioResult
{
    public string Id { get; set; } = "";
    public string Nome { get; set; } = "";
    /// <summary>PASSOU, FALHOU, N/A ou INFO (informativo, nunca falha).</summary>
    public string Resultado { get; set; } = "N/A";
    public string Resumo { get; set; } = "";
    public double DuracaoS { get; set; }
    public Dictionary<string, object?> Metricas { get; set; } = new();
    public List<string> Notas { get; set; } = new();
}

internal static class Stats
{
    public static Dictionary<string, object?> Of(List<double> xs, int lost)
    {
        var d = new Dictionary<string, object?> { ["amostras"] = xs.Count, ["perdidos"] = lost };
        if (xs.Count == 0) return d;
        var s = xs.OrderBy(x => x).ToList();
        double P(double q) => s[Math.Min(s.Count - 1, (int)(q * s.Count))];
        double mean = s.Average();
        double sd = Math.Sqrt(s.Sum(x => (x - mean) * (x - mean)) / s.Count);
        d["media_ms"] = R(mean);
        d["p50_ms"] = R(P(0.50));
        d["p90_ms"] = R(P(0.90));
        d["p99_ms"] = R(P(0.99));
        d["max_ms"] = R(s[^1]);
        d["desvio_padrao_ms"] = R(sd);
        d["jitter_p99_menos_p50_ms"] = R(P(0.99) - P(0.50));
        return d;
    }

    public static double R(double x) => Math.Round(x, 3);
}

// ------------------------------------------------------------------------------------------------
// Ensaio
// ------------------------------------------------------------------------------------------------

internal static class Soak
{
    private static IPAddress? _wifi;
    private const ulong DeviceId = 0x0123456789ABCDEF;

    public static int Run(string[] args)
    {
        string outDir = ArgS(args, "--out") ?? Directory.GetCurrentDirectory();
        bool strict = args.Contains("--strict");
        string rotulo = ArgS(args, "--rotulo") ?? "";
        Directory.CreateDirectory(outDir);
        var total = Stopwatch.StartNew();
        _wifi = FindWifiAddress();

        Console.WriteLine($"Ensaio do receptor Mobilepad — {DateTime.Now:yyyy-MM-dd HH:mm:ss}  {rotulo}");
        Console.WriteLine($"Caminho Wi-Fi via {(_wifi?.ToString() ?? "(nenhuma interface IPv4 não-loopback: cenários UDP não executáveis)")}");

        // --cenarios 1,3,5 roda só esses (os outros saem como N/A "não selecionado").
        var only = ArgS(args, "--cenarios")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        ScenarioResult RunScenario(string id, string nome, int timeoutS, Func<CancellationToken, ScenarioResult> body) =>
            only is null || only.Contains(id)
                ? RunOne(id, nome, timeoutS, body)
                : new ScenarioResult { Id = id, Nome = nome, Resultado = "N/A", Resumo = "não selecionado (--cenarios)" };
        var results = new List<ScenarioResult>
        {
            RunScenario("1", "Latência USB (TCP) escrita -> pad.Update", 40, ct => Latency(ct, wifi: false)),
            RunScenario("2", "Latência Wi-Fi (UDP) escrita -> pad.Update", 40, ct => Latency(ct, wifi: true)),
            RunScenario("3", "Impairment UDP: reordenação, duplicação, perda", 15, Impairment),
            RunScenario("4", "Botão mantido 3 s com keep-alive", 10, HeldButton),
            RunScenario("5", "Perda silenciosa do link (meia-conexão)", 12, HalfOpen),
            RunScenario("6", "Queda abrupta e reconexão em 300 ms", 15, Reconnect),
            RunScenario("7", "Sessão zumbi com o mesmo device id", 10, Zombie),
            RunScenario("8", "Consumo (proxy: CPU do processo)", 30, Consumption),
        };
        total.Stop();

        PrintTable(results);
        Console.WriteLine($"Duração total: {total.Elapsed.TotalSeconds:F1} s");
        WriteJson(Path.Combine(outDir, "ensaio.json"), results, rotulo, total.Elapsed.TotalSeconds);
        File.WriteAllText(Path.Combine(outDir, "ensaio.md"), Markdown(results, rotulo, total.Elapsed.TotalSeconds));
        Console.WriteLine($"Gravado: {Path.Combine(outDir, "ensaio.json")} e ensaio.md");
        return strict && results.Any(r => r.Resultado == "FALHOU") ? 1 : 0;
    }

    private static ScenarioResult RunOne(string id, string nome, int timeoutS, Func<CancellationToken, ScenarioResult> body)
    {
        Console.Write($"[{id}] {nome} ... ");
        var sw = Stopwatch.StartNew();
        using var cts = new CancellationTokenSource();
        var task = Task.Factory.StartNew(() => body(cts.Token), TaskCreationOptions.LongRunning);
        ScenarioResult r;
        try
        {
            if (task.Wait(TimeSpan.FromSeconds(timeoutS))) r = task.Result;
            else
            {
                cts.Cancel();
                r = new ScenarioResult { Resultado = "FALHOU", Resumo = $"tempo esgotado ({timeoutS} s)" };
            }
        }
        catch (AggregateException e)
        {
            var inner = e.InnerException;
            bool serverStart = inner?.StackTrace?.Contains("CompanionServer..ctor") == true;
            r = new ScenarioResult
            {
                Resultado = serverStart ? "N/A" : "FALHOU",
                Resumo = serverStart
                    ? $"não executável: CompanionServer não iniciou neste ambiente ({inner!.GetType().Name}: {inner.Message}; ex.: Bind só IPv6 dual-stack sem IPv6)"
                    : $"exceção no ensaio: {inner?.GetType().Name}: {inner?.Message}",
            };
        }
        r.Id = id;
        r.Nome = nome;
        r.DuracaoS = Math.Round(sw.Elapsed.TotalSeconds, 1);
        Console.WriteLine($"{r.Resultado} ({r.DuracaoS} s)");
        return r;
    }

    // ---- 1/2: latência ----------------------------------------------------------------------

    private static ScenarioResult Latency(CancellationToken ct, bool wifi)
    {
        var r = new ScenarioResult();
        if (wifi && _wifi is null) return NotRunnable(r, "sem interface IPv4 não-loopback no ambiente");
        const int count = 2000, warmup = 200;
        const double intervalMs = 4;
        var parts = new List<string>();
        int lostTotal = 0;
        foreach (bool load in new[] { false, true })
        {
            using var stop = new CancellationTokenSource();
            var spinners = new List<Thread>();
            if (load)
                for (int i = 0; i < Environment.ProcessorCount; i++)
                {
                    var th = new Thread(() => Burn(stop.Token)) { IsBackground = true, Name = "carga" };
                    th.Start();
                    spinners.Add(th);
                }
            try
            {
                var pf = new SoakPlatform();
                using var server = new CompanionServer(pf, preferredPort: 0, discovery: false, keyboard: new KeyboardAccess(KeyboardAccess.Mode.All));
                using var phone = new FakePhone(wifi ? _wifi! : IPAddress.Loopback, server.Port, DeviceId);
                Dbg($"latência {(wifi ? "wifi" : "usb")} carga={load}: conectando");
                if (!phone.Connect()) return Fail(r, "hello sem resposta");
                Dbg("conectado");
                if (wifi && !phone.ViaUdp) return Fail(r, "receptor não devolveu porta UDP para peer não-loopback");
                if (!wifi && phone.ViaUdp) r.Notas.Add("receptor devolveu porta UDP para peer loopback (esperado 0)");
                var lat = new List<double>(count);
                int lost = 0;
                long interval = T.Ticks(intervalMs);
                // Limite por sub-rodada: se o receptor atrasa/perde demais, para e reporta o parcial.
                long runDeadline = T.Now + T.Ticks(16_000);
                bool truncated = false;
                long lastIt = T.Now, maxGap = 0; int maxGapAt = 0;
                for (int i = 1; i <= warmup + count && !ct.IsCancellationRequested; i++)
                {
                    if (T.Now > runDeadline) { truncated = true; break; }
                    long it0 = T.Now;
                    if (it0 - lastIt > maxGap) { maxGap = it0 - lastIt; maxGapAt = i; }
                    lastIt = it0;
                    long next = T.Now + interval;
                    long sent = T.Now;
                    phone.SendState(Wire.State((ushort)((i & 1) != 0 ? Wire.ButtonA : 0), i));
                    long deadline = sent + T.Ticks(250); // além disso conta como perdido
                    long applied;
                    while ((applied = pf.Applied(i)) == 0 && T.Now < deadline) Spin();
                    if (i > warmup)
                    {
                        if (applied == 0) lost++;
                        else lat.Add(T.Ms(applied - sent));
                    }
                    while (T.Now < next) Spin();
                }
                Dbg($"medido n={lat.Count} perdidos={lost} maior intervalo entre iterações {T.Ms(maxGap):F0} ms na {maxGapAt}");
                var st = Stats.Of(lat, lost);
                string key = load ? "com_carga" : "ocioso";
                if (truncated)
                {
                    st["interrompido_apos_16s"] = true;
                    // Não é falha por si: só limita o tempo do ensaio quando cada estado demora > 4 ms.
                    r.Notas.Add($"{key}: sub-rodada interrompida em 16 s ({lat.Count} medidos, {lost} perdidos): cada estado levou mais que o intervalo");
                }
                r.Metricas[key] = st;
                lostTotal += lost;
                if (lat.Count > 0)
                    parts.Add($"{(load ? "carga" : "ocioso")}{(truncated ? $" (parcial, n={lat.Count})" : "")}: p50 {st["p50_ms"]} p99 {st["p99_ms"]} max {st["max_ms"]} dp {st["desvio_padrao_ms"]} jitter {st["jitter_p99_menos_p50_ms"]} ms");
                r.Metricas[key + "_heartbeats_do_pc"] = phone.Heartbeats;
                phone.CloseGraceful();
                Dbg("telefone fechado");
                server.Dispose();
                Dbg("servidor descartado");
            }
            finally { stop.Cancel(); }
        }
        r.Metricas["parametros"] = $"{count} estados a cada {intervalMs} ms após {warmup} de aquecimento; carga = {Environment.ProcessorCount} threads girando";
        r.Resultado = lostTotal == 0 ? "PASSOU" : "FALHOU";
        r.Resumo = string.Join(" | ", parts) + (lostTotal > 0 ? $" | {lostTotal} estados perdidos" : "");
        return r;
    }

    // ---- 3: impairment UDP --------------------------------------------------------------------

    private static ScenarioResult Impairment(CancellationToken ct)
    {
        var r = new ScenarioResult();
        if (_wifi is null) return NotRunnable(r, "sem interface IPv4 não-loopback no ambiente");
        const int n = 500;
        var pf = new SoakPlatform();
        using var server = new CompanionServer(pf, preferredPort: 0, discovery: false, keyboard: new KeyboardAccess(KeyboardAccess.Mode.All));
        using var phone = new FakePhone(_wifi, server.Port, DeviceId);
        if (!phone.Connect() || !phone.ViaUdp) return Fail(r, "hello sem resposta ou sem porta UDP");
        using var proxy = new UdpImpairProxy(_wifi, new IPEndPoint(_wifi, phone.UdpPort), seed: 12, swap: 0.25, dup: 0.10, loss: 0.05);
        phone.UdpOverride = proxy.Endpoint;
        for (int c = 1; c <= n && !ct.IsCancellationRequested; c++)
        {
            phone.SendState(Wire.State((ushort)(c % 3 == 0 ? Wire.ButtonA : 0), c));
            Thread.Sleep(4);
        }
        // Como o app: keep-alive do último estado a cada 200 ms.
        phone.StartKeepAlive();
        Thread.Sleep(800);
        phone.StopKeepAlive();
        Thread.Sleep(100);

        var pad = pf.PadWithCounter(n) ?? pf.Pads.FirstOrDefault();
        var log = pad?.Snapshot() ?? new List<PadEvent>();
        int inversions = 0, maxSeen = 0, dupCounters = 0, extraApplies = 0, finalApplies = 0;
        foreach (var e in log)
        {
            int c = (ushort)e.S.LeftX;
            if (c == 0) continue;
            if (c < maxSeen) inversions++;
            maxSeen = Math.Max(maxSeen, c);
        }
        for (int c = 1; c < n; c++)
        {
            int k = pf.AppliedCount[c];
            if (k > 1) { dupCounters++; extraApplies += k - 1; }
        }
        finalApplies = pf.AppliedCount[n];
        int missing = Enumerable.Range(1, n).Count(c => pf.AppliedCount[c] == 0);
        int last = log.Count > 0 ? (ushort)log[^1].S.LeftX : 0;
        bool finalOk = last == n;

        r.Metricas["enviados"] = n;
        r.Metricas["proxy"] = new Dictionary<string, object?>
        {
            ["recebidos"] = proxy.Received, ["encaminhados"] = proxy.Forwarded, ["perdidos"] = proxy.Dropped,
            ["duplicados"] = proxy.Duplicated, ["pares_trocados"] = proxy.Swapped,
            ["parametros"] = "troca 25% dos pares adjacentes, duplica 10%, perde 5%, semente 12",
        };
        r.Metricas["inversoes"] = inversions;
        r.Metricas["contadores_duplicados"] = dupCounters;
        r.Metricas["aplicacoes_extra"] = extraApplies;
        r.Metricas["contadores_nunca_aplicados"] = missing;
        r.Metricas["aplicacoes_do_ultimo_estado_com_keepalive"] = finalApplies;
        r.Metricas["ultimo_aplicado"] = last;
        r.Metricas["estado_final_correto"] = finalOk;
        bool fail = inversions > 0 || dupCounters > 0 || !finalOk;
        r.Resultado = fail ? "FALHOU" : "PASSOU";
        r.Resumo = $"inversões {inversions}, duplicações {dupCounters} contadores (+{extraApplies} aplicações), " +
                   $"estado final {(finalOk ? "ok" : $"ERRADO ({last} ≠ {n})")}, não aplicados {missing}/{n} (proxy perdeu {proxy.Dropped})";
        if (proxy.Swapped == 0 || proxy.Duplicated == 0) r.Notas.Add("o proxy não gerou trocas/duplicações: resultado pouco informativo");
        return r;
    }

    // ---- 4: botão mantido --------------------------------------------------------------------

    private static ScenarioResult HeldButton(CancellationToken ct)
    {
        var r = new ScenarioResult();
        var pf = new SoakPlatform();
        using var server = new CompanionServer(pf, preferredPort: 0, discovery: false, keyboard: new KeyboardAccess(KeyboardAccess.Mode.All));
        var runs = new List<(string name, FakePhone phone, int counter)>
        {
            ("usb", new FakePhone(IPAddress.Loopback, server.Port, DeviceId), 100),
        };
        if (_wifi is not null) runs.Add(("wifi", new FakePhone(_wifi, server.Port, DeviceId + 1), 200));
        else r.Notas.Add("Wi-Fi não executável (sem interface não-loopback)");
        foreach (var (name, phone, _) in runs)
            if (!phone.Connect()) return Fail(r, $"{name}: hello sem resposta");

        long start = T.Now;
        foreach (var (_, phone, c) in runs) { phone.SendState(Wire.State(Wire.ButtonA, c)); phone.StartKeepAlive(); }
        Thread.Sleep(3000);
        long releaseAt = T.Now;
        foreach (var (_, phone, c) in runs) { phone.StopKeepAlive(); phone.SendState(Wire.State(0, c + 1)); }
        Thread.Sleep(200);

        int spuriousTotal = 0;
        var parts = new List<string>();
        foreach (var (name, phone, c) in runs)
        {
            var pad = pf.PadWithCounter(c);
            if (pad is null) { spuriousTotal++; parts.Add($"{name}: A nunca aplicado"); continue; }
            var log = pad.Snapshot();
            long firstA = log.First(e => e.S.LeftX == c).T;
            int spurious = log.Count(e => e.T > firstA && e.T < releaseAt && (e.S.Buttons & Wire.ButtonA) == 0);
            bool disposedDuring = pad.DisposedAt != 0 && pad.DisposedAt < releaseAt;
            int keepAlives = log.Count(e => e.T > firstA && e.T < releaseAt && e.S.LeftX == c);
            bool released = log.Any(e => e.T >= releaseAt && (e.S.Buttons & Wire.ButtonA) == 0);
            spuriousTotal += spurious + (disposedDuring ? 1 : 0);
            r.Metricas[name] = new Dictionary<string, object?>
            {
                ["solturas_espurias"] = spurious, ["descartado_durante"] = disposedDuring,
                ["keepalives_aplicados"] = keepAlives, ["soltura_final_aplicada"] = released,
                ["primeiro_A_ms_apos_inicio"] = Stats.R(T.Ms(firstA - start)),
            };
            parts.Add($"{name}: {spurious} solturas espúrias, {keepAlives} keep-alives aplicados{(released ? "" : ", soltura final NÃO aplicada")}");
            if (!released) spuriousTotal++;
            phone.CloseGraceful();
        }
        r.Resultado = spuriousTotal == 0 ? "PASSOU" : "FALHOU";
        r.Resumo = string.Join(" | ", parts);
        return r;
    }

    // ---- 5: meia-conexão ---------------------------------------------------------------------

    private static ScenarioResult HalfOpen(CancellationToken ct)
    {
        var r = new ScenarioResult();
        var pf = new SoakPlatform();
        using var server = new CompanionServer(pf, preferredPort: 0, discovery: false, keyboard: new KeyboardAccess(KeyboardAccess.Mode.All));
        var runs = new List<(string name, FakePhone phone, int counter, byte key)>
        {
            ("usb", new FakePhone(IPAddress.Loopback, server.Port, DeviceId), 100, 0x04),
        };
        if (_wifi is not null) runs.Add(("wifi", new FakePhone(_wifi, server.Port, DeviceId + 1), 200, 0x05));
        else r.Notas.Add("Wi-Fi não executável (sem interface não-loopback)");
        foreach (var (name, phone, _, _) in runs)
            if (!phone.Connect()) return Fail(r, $"{name}: hello sem resposta");

        foreach (var (_, phone, c, key) in runs)
        {
            phone.SendKeyboard(0, key);
            phone.SendState(Wire.State(Wire.ButtonA, c, rt: 255));
            phone.StartKeepAlive();
        }
        Thread.Sleep(600);
        foreach (var (_, phone, c, _) in runs)
            if (!pf.WaitApplied(c, 1000)) return Fail(r, "estado inicial não aplicado");
        long silentAt = T.Now;
        foreach (var run in runs) run.phone.GoSilent();

        const int limitMs = 5000;
        var neutralAt = new Dictionary<string, long>();
        long deadline = silentAt + T.Ticks(limitMs);
        while (T.Now < deadline && neutralAt.Count < runs.Count && !ct.IsCancellationRequested)
        {
            foreach (var (name, _, c, _) in runs)
            {
                if (neutralAt.ContainsKey(name)) continue;
                var pad = pf.PadWithCounter(c)!;
                var log = pad.Snapshot();
                long t = log.Where(e => e.T > silentAt && Wire.IsNeutral(e.S)).Select(e => e.T).DefaultIfEmpty(0).First();
                long d = pad.DisposedAt;
                long first = new[] { t, d > silentAt ? d : 0 }.Where(x => x != 0).DefaultIfEmpty(0).Min();
                if (first != 0) neutralAt[name] = first;
            }
            Thread.Sleep(5);
        }

        int stuck = 0;
        var parts = new List<string>();
        foreach (var (name, phone, c, key) in runs)
        {
            bool ok = neutralAt.TryGetValue(name, out long at);
            bool keyHeld = pf.KeyHeld(key);
            var pad = pf.PadWithCounter(c)!;
            r.Metricas[name] = new Dictionary<string, object?>
            {
                ["voltou_a_neutro"] = ok,
                ["tempo_ate_neutro_ms"] = ok ? Stats.R(T.Ms(at - silentAt)) : null,
                ["pad_descartado"] = pad.Disposed,
                ["tecla_ainda_pressionada"] = keyHeld,
                ["pc_fechou_tcp"] = phone.PcClosedAt != 0,
                ["tempo_ate_pc_fechar_ms"] = phone.PcClosedAt != 0 ? Stats.R(T.Ms(phone.PcClosedAt - silentAt)) : null,
                ["heartbeats_do_pc"] = phone.Heartbeats,
                ["estado_atual_do_pad"] = pad.Current.ToString(),
            };
            if (!ok || keyHeld) stuck++;
            parts.Add(ok
                ? $"{name}: neutro em {T.Ms(at - silentAt):F0} ms{(keyHeld ? ", TECLA PRESA" : ", teclado liberado")}"
                : $"{name}: ENTRADA PRESA após {limitMs / 1000} s (A+RT){(keyHeld ? " + TECLA PRESA" : "")}");
            phone.Abort(); // continua sem tipo 37: é uma queda
        }
        r.Resultado = stuck == 0 ? "PASSOU" : "FALHOU";
        r.Resumo = string.Join(" | ", parts);
        return r;
    }

    // ---- 6: queda abrupta e reconexão ---------------------------------------------------------

    private static ScenarioResult Reconnect(CancellationToken ct)
    {
        var r = new ScenarioResult { Resultado = "INFO" };
        var parts = new List<string>();
        var transports = new List<(string name, IPAddress addr)> { ("usb", IPAddress.Loopback) };
        if (_wifi is not null) transports.Add(("wifi", _wifi));
        else r.Notas.Add("Wi-Fi não executável (sem interface não-loopback)");
        foreach (var (name, addr) in transports)
        {
            var pf = new SoakPlatform();
            using var server = new CompanionServer(pf, preferredPort: 0, discovery: false, keyboard: new KeyboardAccess(KeyboardAccess.Mode.All));
            var first = new FakePhone(addr, server.Port, DeviceId);
            if (!first.Connect()) return Fail(r, $"{name}: hello sem resposta");
            first.SendState(Wire.State(Wire.ButtonA, 100));
            first.StartKeepAlive();
            Thread.Sleep(500);
            var pad1 = pf.PadWithCounter(100);
            long dropAt = T.Now;
            first.Abort();
            Thread.Sleep(300);
            int disposesBeforeReconnect = pf.Disposes;
            bool pad1ReleasedBefore = pad1 is not null && (pad1.DisposedAt != 0 ||
                pad1.Snapshot().Any(e => e.T > dropAt && (e.S.Buttons & Wire.ButtonA) == 0));

            long reconnectAt = T.Now;
            using var second = new FakePhone(addr, server.Port, DeviceId);
            bool connected = second.Connect();
            long helloAt = T.Now;
            second.SendState(Wire.State(Wire.ButtonA, 200));
            second.StartKeepAlive();
            bool applied = pf.WaitApplied(200, 2000);
            long appliedAt = pf.Applied(200);
            Thread.Sleep(400);
            var pad2 = pf.PadWithCounter(200);
            second.CloseGraceful();
            Thread.Sleep(300);

            var m = new Dictionary<string, object?>
            {
                ["reconectou"] = connected && applied,
                ["create_pad"] = pf.Creates,
                ["dispose"] = pf.Disposes,
                ["dispose_antes_da_reconexao"] = disposesBeforeReconnect,
                ["pad1_solto_ou_descartado_antes_da_reconexao"] = pad1ReleasedBefore,
                ["mesmo_pad_slot_preservado"] = pad1 is not null && ReferenceEquals(pad1, pad2),
                ["reconexao_ate_hello_ms"] = Stats.R(T.Ms(helloAt - reconnectAt)),
                ["reconexao_ate_primeiro_update_ms"] = applied ? Stats.R(T.Ms(appliedAt - reconnectAt)) : null,
            };
            r.Metricas[name] = m;
            parts.Add($"{name}: CreatePad {pf.Creates}, Dispose {pf.Disposes}, mesmo pad {(ReferenceEquals(pad1, pad2) ? "sim" : "não")}, " +
                      $"1º Update {(applied ? $"{T.Ms(appliedAt - reconnectAt):F1} ms" : "nunca")} após reconectar, pad antigo solto antes: {(pad1ReleasedBefore ? "sim" : "não")}");
        }
        r.Resumo = string.Join(" | ", parts);
        r.Notas.Add("informativo: não falha; slot de jogador preservado só quando o mesmo pad é reutilizado");
        return r;
    }

    // ---- 7: sessão zumbi ---------------------------------------------------------------------

    private static ScenarioResult Zombie(CancellationToken ct)
    {
        var r = new ScenarioResult();
        string transport = _wifi is not null ? "wifi" : "usb";
        var addr = _wifi ?? IPAddress.Loopback;
        if (_wifi is null) r.Notas.Add("Wi-Fi não executável: zumbi exercitado via USB/TCP");
        var pf = new SoakPlatform();
        using var server = new CompanionServer(pf, preferredPort: 0, discovery: false, keyboard: new KeyboardAccess(KeyboardAccess.Mode.All));
        using var a = new FakePhone(addr, server.Port, DeviceId);
        if (!a.Connect()) return Fail(r, "sessão A: hello sem resposta");
        a.SendState(Wire.State(Wire.ButtonA, 100));
        a.StartKeepAlive();
        if (!pf.WaitApplied(100, 1000)) return Fail(r, "sessão A: estado não aplicado");
        Thread.Sleep(300);
        a.GoSilent(); // meia-aberta: TCP vivo, nada chegando
        var padA = pf.PadWithCounter(100)!;

        using var b = new FakePhone(addr, server.Port, DeviceId);
        long bAt = T.Now;
        if (!b.Connect()) return Fail(r, "sessão B: hello sem resposta");
        b.SendState(Wire.State(0, 200));
        b.StartKeepAlive();
        Thread.Sleep(3000);
        var padB = pf.PadWithCounter(200);
        bool stillHeld = (padA.Current.Buttons & Wire.ButtonA) != 0 && !padA.Disposed;
        r.Metricas["transporte"] = transport;
        r.Metricas["pad_A_ainda_com_A"] = (padA.Current.Buttons & Wire.ButtonA) != 0;
        r.Metricas["pad_A_descartado"] = padA.Disposed;
        r.Metricas["pad_A_descartado_ms_apos_B"] = padA.DisposedAt != 0 ? Stats.R(T.Ms(padA.DisposedAt - bAt)) : null;
        r.Metricas["mesmo_pad_para_A_e_B"] = ReferenceEquals(padA, padB);
        r.Metricas["create_pad"] = pf.Creates;
        r.Metricas["pc_fechou_tcp_de_A"] = a.PcClosedAt != 0;
        r.Resultado = stillHeld ? "FALHOU" : "PASSOU";
        r.Resumo = stillHeld
            ? $"ENTRADA PRESA: pad da sessão A segue com A pressionado e vivo 3 s depois da sessão B (CreatePad {pf.Creates})"
            : $"pad da sessão A {(padA.Disposed ? "descartado" : "solto")}; mesmo pad para B: {(ReferenceEquals(padA, padB) ? "sim" : "não")}";
        b.CloseGraceful();
        a.Abort();
        return r;
    }

    // ---- 8: consumo --------------------------------------------------------------------------

    private static ScenarioResult Consumption(CancellationToken ct)
    {
        var r = new ScenarioResult { Resultado = "INFO" };
        var pf = new SoakPlatform();
        using var server = new CompanionServer(pf, preferredPort: 0, discovery: false, keyboard: new KeyboardAccess(KeyboardAccess.Mode.All));
        using var phone = new FakePhone(IPAddress.Loopback, server.Port, DeviceId);
        if (!phone.Connect()) return Fail(r, "hello sem resposta");
        phone.SendState(Wire.State(0, 1));
        phone.StartKeepAlive();
        Thread.Sleep(500);

        static (double cpu, double wall) Measure(Action body)
        {
            using var p0 = Process.GetCurrentProcess();
            var c0 = p0.TotalProcessorTime;
            var sw = Stopwatch.StartNew();
            body();
            sw.Stop();
            using var p1 = Process.GetCurrentProcess();
            return ((p1.TotalProcessorTime - c0).TotalMilliseconds, sw.Elapsed.TotalSeconds);
        }

        var idle = Measure(() => Thread.Sleep(10_000));
        int sent = 0;
        int counter = 2;
        var active = Measure(() =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(4));
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 10 && !ct.IsCancellationRequested)
            {
                timer.WaitForNextTickAsync().AsTask().Wait();
                phone.SendState(Wire.State((ushort)((counter & 1) != 0 ? Wire.ButtonA : 0), counter));
                counter = counter >= 30000 ? 2 : counter + 1;
                sent++;
            }
        });
        double idleRate = idle.cpu / idle.wall, activeRate = active.cpu / active.wall;
        r.Metricas["repouso_keepalive_5hz_ms_cpu_por_s"] = Stats.R(idleRate);
        r.Metricas["uso_250hz_ms_cpu_por_s"] = Stats.R(activeRate);
        r.Metricas["taxa_efetiva_hz"] = Stats.R(sent / active.wall);
        r.Metricas["updates_aplicados"] = pf.Pads.Sum(p => p.Snapshot().Count);
        r.Metricas["nucleos"] = Environment.ProcessorCount;
        r.Resumo = $"repouso {idleRate:F1} ms CPU/s, uso {activeRate:F1} ms CPU/s ({sent / active.wall:F0} Hz efetivos)";
        r.Notas.Add("proxy de consumo: tempo de CPU do processo inteiro, incluindo o telefone falso e o runtime; não há medidor de energia no container");
        return r;
    }

    // ---- utilidades --------------------------------------------------------------------------

    /// <summary>
    /// Carga de CPU sem Thread.SpinWait: um laço aritmético sem chamadas é interrompível pelo GC em
    /// qualquer ponto, enquanto laços de SpinWait atrasam a suspensão do GC em segundos com todos os
    /// núcleos ocupados (observado aqui: pausas de 17–30 s), o que mediria o ensaio, não o receptor.
    /// </summary>
    private static void Burn(CancellationToken stop)
    {
        ulong x = 1;
        while (!stop.IsCancellationRequested)
            for (int k = 0; k < 100_000; k++) x = x * 6364136223846793005UL + 1442695040888963407UL;
        GC.KeepAlive(x);
    }

    /// <summary>Espera ativa curta, interrompível pelo GC (ver <see cref="Burn"/>).</summary>
    private static void Spin()
    {
        ulong x = 1;
        for (int k = 0; k < 200; k++) x = x * 6364136223846793005UL + 1;
        GC.KeepAlive(x);
    }

    private static readonly bool Debug = Environment.GetEnvironmentVariable("ENSAIO_DEBUG") == "1";
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static void Dbg(string m) { if (Debug) Console.Error.WriteLine($"  [{Clock.Elapsed.TotalSeconds,6:F1}s] {m}"); }

    private static ScenarioResult NotRunnable(ScenarioResult r, string why)
    {
        r.Resultado = "N/A";
        r.Resumo = "não executável: " + why;
        return r;
    }

    private static ScenarioResult Fail(ScenarioResult r, string why)
    {
        r.Resultado = "FALHOU";
        r.Resumo = why;
        return r;
    }

    /// <summary>Primeiro IPv4 de uma interface ativa não-loopback (o receptor trata loopback como USB).</summary>
    private static IPAddress? FindWifiAddress()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus is OperationalStatus.Up or OperationalStatus.Unknown &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
        }
        catch (NetworkInformationException) { return null; }
    }

    private static string? ArgS(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static void PrintTable(List<ScenarioResult> results)
    {
        Console.WriteLine();
        Console.WriteLine($"{"#",-2} {"Cenário",-48} {"Resultado",-9} Números");
        Console.WriteLine(new string('-', 120));
        foreach (var r in results)
            Console.WriteLine($"{r.Id,-2} {Trunc(r.Nome, 48),-48} {r.Resultado,-9} {r.Resumo}");
        Console.WriteLine();
    }

    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    private static readonly string[] Limitacoes =
    [
        "Mede só a parte do software no PC: escrita no socket do telefone falso -> IVirtualPad.Update. Não inclui toque/tela do Galaxy S25, rádio Wi-Fi, ADB/USB físico nem driver ViGEm/uinput.",
        "USB aqui é TCP em loopback (como o adb reverse entrega); USB físico com adb exige aparelho conectado.",
        "Wi-Fi aqui é UDP numa interface local do container, sem rádio: perdas/reordenações reais são simuladas pelo proxy do cenário 3.",
        "Latência ponta a ponta (toque -> jogo) exige medição com câmera/fotodiodo ou o laboratório (labs/), fora deste ensaio.",
        "Consumo: proxy por tempo de CPU do processo (inclui o telefone falso); sem medidor de energia no container.",
        "Com carga, as threads do telefone falso disputam os mesmos núcleos: os números são do pior caso do container, não do PC do jogador.",
    ];

    private static void WriteJson(string path, List<ScenarioResult> results, string rotulo, double totalS)
    {
        var doc = new Dictionary<string, object?>
        {
            ["ensaio"] = "mobilepad-receptor",
            ["data"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ssK"),
            ["rotulo"] = rotulo,
            ["maquina"] = Machine(),
            ["duracao_total_s"] = Math.Round(totalS, 1),
            ["cenarios"] = results,
            ["limitacoes"] = Limitacoes,
        };
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(doc, opts));
    }

    private static Dictionary<string, object?> Machine() => new()
    {
        ["so"] = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
        ["dotnet"] = Environment.Version.ToString(),
        ["nucleos"] = Environment.ProcessorCount,
        ["endereco_wifi_simulado"] = _wifi?.ToString(),
    };

    private static string Markdown(List<ScenarioResult> results, string rotulo, double totalS)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Ensaio do receptor Mobilepad");
        sb.AppendLine();
        var m = Machine();
        sb.AppendLine($"- Data: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        if (rotulo.Length > 0) sb.AppendLine($"- Revisão/rótulo: `{rotulo}`");
        sb.AppendLine($"- Máquina: {m["so"]}, .NET {m["dotnet"]}, {m["nucleos"]} núcleos; Wi-Fi simulado via {m["endereco_wifi_simulado"] ?? "(indisponível)"}");
        sb.AppendLine($"- Duração total: {totalS:F1} s");
        sb.AppendLine();
        sb.AppendLine("| # | Cenário | Resultado | Números |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var r in results)
            sb.AppendLine($"| {r.Id} | {r.Nome} | **{r.Resultado}** | {r.Resumo.Replace("|", "\\|")} |");
        sb.AppendLine();
        sb.AppendLine("## Detalhes");
        var opts = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        foreach (var r in results)
        {
            sb.AppendLine();
            sb.AppendLine($"### {r.Id}. {r.Nome} — {r.Resultado} ({r.DuracaoS} s)");
            sb.AppendLine();
            sb.AppendLine(r.Resumo);
            foreach (var n in r.Notas) sb.AppendLine($"\n> {n}");
            if (r.Metricas.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("```json");
                sb.AppendLine(JsonSerializer.Serialize(r.Metricas, opts));
                sb.AppendLine("```");
            }
        }
        sb.AppendLine();
        sb.AppendLine("## Critérios");
        sb.AppendLine();
        sb.AppendLine("- 1/2: PASSOU se nenhum estado se perde (latência e jitter são reportados, sem limiar).");
        sb.AppendLine("- 3: FALHOU com qualquer INVERSÃO (contador menor que um já aplicado), DUPLICAÇÃO (mesmo contador aplicado 2×, exceto o último estado repetido pelo keep-alive) ou ESTADO FINAL diferente do último enviado.");
        sb.AppendLine("- 4: FALHOU com qualquer Update sem A (ou Dispose) durante os 3 s mantidos.");
        sb.AppendLine("- 5: FALHOU (ENTRADA PRESA) se o pad não recebe estado neutro nem Dispose em 5 s após o telefone silenciar, ou se a tecla continua pressionada.");
        sb.AppendLine("- 6 e 8: informativos (INFO).");
        sb.AppendLine("- 7: FALHOU se, 3 s após a sessão B (mesmo id), o pad da sessão A segue com A pressionado e não descartado.");
        sb.AppendLine();
        sb.AppendLine("## Limitações (exigem USB físico, tela do Galaxy S25 ou medição ponta a ponta)");
        sb.AppendLine();
        foreach (var l in Limitacoes) sb.AppendLine($"- {l}");
        return sb.ToString();
    }
}
