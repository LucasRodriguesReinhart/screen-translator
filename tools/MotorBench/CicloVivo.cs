using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;

namespace MotorBench;

/// <summary>
/// O ciclo de verdade (LiveTranslator), com tela de mentira e tradutor de mentira, em varias
/// compilacoes do Core: do quadro a legenda e CPU parado e com fundo animado. Um processo novo
/// por medida, lados alternados no mesmo periodo.
/// </summary>
public static class CicloVivo
{
    // ------------------------------------------------------------ processo filho

    private sealed class Tradutor(int demoraMs) : ITranslationProvider
    {
        public string Name => "Mentira";
        public int MaxItems => 10;
        public int MaxChars => 1000;
        public async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
        {
            if (demoraMs > 0) await Task.Delay(demoraMs, ct);
            return texts.Select(t => new TranslationResult("pt:" + t, "en")).ToList();
        }
    }

    /// <summary>Regua fixa: o WPF nao entra na medida.</summary>
    private class Regua : ITextMeasurer
    {
        public (int Width, int Height) Measure(string text, float fontPx, int maxWidth, bool breakWords = false) => Measure(text, fontPx, maxWidth);

        /// <summary>A assinatura da 7.0: "virtual" para as compilacoes antigas a acharem ao carregar.</summary>
        public virtual (int Width, int Height) Measure(string text, float fontPx, int maxWidth)
        {
            int largura = Math.Max(1, (int)(text.Length * fontPx * 0.55f)), linhas = (largura + maxWidth - 1) / Math.Max(1, maxWidth);
            return (Math.Min(largura, maxWidth), (int)(linhas * fontPx * 1.35f));
        }
    }

    /// <summary>A tela: entrega cada quadro uma vez, como o DXGI, e avisa quem espera.</summary>
    private sealed class Tela(PixelBuffer primeiro)
    {
        private readonly object _trava = new();
        private PixelBuffer? _novo = primeiro;
        public void Mostrar(PixelBuffer quadro) { lock (_trava) { _novo = quadro; Monitor.PulseAll(_trava); } }
        public PixelBuffer? Pegar() { lock (_trava) { var q = _novo; _novo = null; return q; } }
        public bool Esperar(int ms) { lock (_trava) return _novo != null || Monitor.Wait(_trava, ms) && _novo != null; }
    }

    /// <summary>So existe no motor novo: fica fora do caminho das compilacoes antigas.</summary>
    private static class Espera
    {
        public static void Ligar(LiveTranslator ciclo, PropertyInfo propriedade, Tela tela)
        {
            Func<int, ScreenSignal> espera = ms => tela.Esperar(ms) ? ScreenSignal.Frame : ScreenSignal.Nothing;
            propriedade.SetValue(ciclo, espera);
        }
    }

    private sealed class Sessao : IDisposable
    {
        private readonly LiveTranslator _ciclo;
        public readonly Tela Tela;
        public volatile Snapshot? Ultimo;
        public event Action<Snapshot>? Publicou;

        public Sessao(OcrHost host, DiagnosticsService diag, PixelBuffer primeiro, string idioma, int intervalo, int demoraMs)
        {
            Tela = new Tela(primeiro);
            var dados = new Dictionary<Type, object?>
            {
                [typeof(AppSettings)] = Ajustes(idioma, intervalo), [typeof(OcrHost)] = host, [typeof(ITranslationProvider)] = new Tradutor(demoraMs),
                [typeof(LruCache<string, TranslationResult>)] = new LruCache<string, TranslationResult>(4000), [typeof(ITextMeasurer)] = new Regua(),
                [typeof(DiagnosticsService)] = diag, [typeof(Func<PixelBuffer?>)] = (Func<PixelBuffer?>)Tela.Pegar,
                [typeof(MonitorInfo)] = new MonitorInfo("BANCADA", new RectI(0, 0, primeiro.Width, primeiro.Height), true, 1.0),
            };
            // Os ultimos parametros mudam de uma versao para outra; o que falta fica no padrao.
            var construtor = typeof(LiveTranslator).GetConstructors().Single();
            _ciclo = (LiveTranslator)construtor.Invoke(construtor.GetParameters().Select(p => dados.GetValueOrDefault(p.ParameterType)).ToArray());
            if (typeof(LiveTranslator).GetProperty("FrameWait") is { } espera) Espera.Ligar(_ciclo, espera, Tela);
            _ciclo.Updated += s => { Ultimo = s; Publicou?.Invoke(s); };
            _ciclo.Start();
        }

        public void Aguardar(Func<Snapshot, bool> pronto, string oQue)
        {
            var relogio = Stopwatch.StartNew();
            while (Ultimo is not { } s || !pronto(s))
            {
                if (relogio.ElapsedMilliseconds > 60000) throw new TimeoutException("nao chegou: " + oQue);
                Thread.Sleep(5);
            }
        }

        public void Dispose() => _ciclo.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private static AppSettings Ajustes(string idioma, int intervalo) => new() { PauseOnSensitive = false, IntervalMs = intervalo, SourceLanguage = idioma };

    private static readonly string[] Lugares = { "north", "south", "garden", "kitchen", "cellar", "temple", "harbor", "forest", "tower", "market" };

    /// <summary>CPU do processo inteiro, em % de um nucleo.</summary>
    private static double Cpu(Action durante)
    {
        using var p = Process.GetCurrentProcess();
        var (antes, inicio) = (p.TotalProcessorTime, Stopwatch.GetTimestamp());
        durante();
        p.Refresh();
        return (p.TotalProcessorTime - antes) / Stopwatch.GetElapsedTime(inicio) * 100;
    }

    /// <summary>
    /// Fundo que nunca se repete, redesenhado em 30 quadros reaproveitados (um segundo): desenhar
    /// cada um do zero gastaria mais CPU do que o que se quer medir.
    /// </summary>
    private sealed class Fundo(PixelBuffer parado, int topo, int bolas = 6)
    {
        private readonly (PixelBuffer Quadro, int Passo)[] _anel = Enumerable.Range(0, 30).Select(_ => (parado.Crop(parado.Bounds), -1)).ToArray();
        private int _passo;

        public PixelBuffer Proximo()
        {
            int vez = _passo % _anel.Length;
            var (quadro, velho) = _anel[vez];
            if (velho >= 0) Bolas(quadro, velho, apagar: true);
            Bolas(quadro, _passo, apagar: false);
            _anel[vez].Passo = _passo++;
            return quadro;
        }

        /// <summary>Bola cheia, anel e meia-lua: desenhos que o leitor confunde com letras, cada um de um jeito.</summary>
        private static bool Pinta(int forma, double x, double y)
        {
            double raio = Math.Sqrt(x * x + y * y);
            return raio <= 30 && (forma == 0 || forma == 1 && raio >= 21 || forma == 2 && (x + 14) * (x + 14) + y * y > 625);
        }

        private void Bolas(PixelBuffer quadro, int passo, bool apagar)
        {
            int faixa = quadro.Width - 60;
            for (int i = 0; i < bolas; i++)
            {
                int x0 = (passo * 9 + i * (faixa / 6) + i / 6 * (faixa / 3)) % faixa, y0 = topo + i % 6 * 90;
                for (int y = 0; y < 60; y++)
                    for (int x = 0; x < 60; x++)
                    {
                        if (!apagar && !Pinta(i / 6, x - 29.5, y - 29.5)) continue;
                        int p = ((y0 + y) * quadro.Width + x0 + x) * 4;
                        if (apagar) Buffer.BlockCopy(parado.Data, p, quadro.Data, p, 4);
                        else (quadro.Data[p], quadro.Data[p + 1], quadro.Data[p + 2]) = (140, 90, 60);
                    }
            }
        }
    }

    // Pelo nome: o compilador grava o numero, e a ordem das etapas muda de uma versao para outra.
    private static readonly Stage Detectar = Enum.Parse<Stage>("Detect"), Reconhecer = Enum.Parse<Stage>("Recognize");

    public static void Lado(string resultado, string[] partes)
    {
        var saida = new List<string>();
        void Par(string chave, IEnumerable<double> v) => saida.Add(chave + "|" + string.Join(";", v.Select(x => x.ToString("F1", CultureInfo.InvariantCulture))));
        var diag = new DiagnosticsService(Path.Combine(Cfg.Saida, "log"));
        using var host = new OcrHost(Cfg.Modelos, diag);
        host.Preload(Ajustes("auto", 300), new MonitorInfo("BANCADA", new RectI(0, 0, 1280, 720), true, 1.0), CancellationToken.None);
        saida.Add("core|" + typeof(LiveTranslator).Assembly.Location);

        // Do quadro a legenda. Cada fala chega num ponto diferente do intervalo do ciclo.
        List<double> Falas(bool movendo, int demoraMs)
        {
            var quadros = Lugares.Select(l => Quadros.Fala($"Door to the {l} is open")).ToList();
            var fundos = movendo ? quadros.Select(q => new Fundo(q, 70)).ToList() : null;
            using var s = new Sessao(host, diag, Quadros.Fala(""), "auto", 300, demoraMs);
            s.Aguardar(x => x.Displayed >= 1 && x.Pending == 0, "primeira tela");
            Thread.Sleep(1500);
            var tempos = new List<double>();
            for (int i = 0; i < Lugares.Length; i++)
            {
                using var vista = new ManualResetEventSlim();
                long fim = 0;
                void Ver(Snapshot x)
                {
                    if (vista.IsSet || !x.Captions.Any(c => c.Text.Contains(Lugares[i]))) return;
                    fim = Stopwatch.GetTimestamp();
                    vista.Set();
                }
                s.Publicou += Ver;
                long inicio = Stopwatch.GetTimestamp();
                int espera = 700 + i * 37;
                if (fundos == null) s.Tela.Mostrar(quadros[i]);
                while (!vista.IsSet || Stopwatch.GetElapsedTime(inicio).TotalMilliseconds < espera)
                {
                    if (fundos != null) s.Tela.Mostrar(fundos[i].Proximo());
                    Thread.Sleep(fundos != null ? 33 : 5);
                    if (Stopwatch.GetElapsedTime(inicio).TotalSeconds > 20) throw new TimeoutException("fala nao apareceu: " + Lugares[i]);
                }
                s.Publicou -= Ver;
                tempos.Add(Stopwatch.GetElapsedTime(inicio, fim).TotalMilliseconds);
            }
            return tempos;
        }
        if (partes.Contains("fala"))
        {
            Par("fala_parada_ms", Falas(movendo: false, demoraMs: 0));
            Par("fala_movendo_ms", Falas(movendo: true, demoraMs: 250));
        }

        var largo = Quadros.Largo(-1);
        if (partes.Contains("parado"))
        {
            using var s = new Sessao(host, diag, largo, "auto", 300, 0);
            s.Aguardar(x => x.Displayed >= 3 && x.Pending == 0, "tela parada");
            // Leituras que ficaram para a calma e sessoes criadas em segundo plano nao contam.
            Thread.Sleep(12000);
            Par("cpu_parado", Enumerable.Range(0, 3).Select(_ => Cpu(() => Thread.Sleep(3000))));
        }
        foreach (var (parte, idioma, bolas) in new[] { ("animado", "auto", 6), ("animado", "en", 6), ("cheio", "auto", 18) })
            if (partes.Contains(parte))
            {
                var fundo = new Fundo(largo, 300, bolas);
                using var s = new Sessao(host, diag, largo, idioma, 300, 0);
                s.Aguardar(x => x.Displayed >= 3 && x.Pending == 0, "tela animada");
                void Animar(int ms) { for (var r = Stopwatch.StartNew(); r.ElapsedMilliseconds < ms;) { s.Tela.Mostrar(fundo.Proximo()); Thread.Sleep(33); } }
                // O comeco e a parte cara (os modelos extras ainda insistem); o resto e o dia a dia.
                Par($"cpu_{parte}_{idioma}_comeco", new[] { Cpu(() => Animar(6000)) });
                int leituras = diag.Counted(Detectar);
                var coleta = GC.GetTotalPauseDuration();
                Par($"cpu_{parte}_{idioma}", Enumerable.Range(0, 2).Select(_ => Cpu(() => Animar(6000))));
                Par($"leituras_por_s_{parte}_{idioma}", new[] { (diag.Counted(Detectar) - leituras) / 12.0 });
                Par($"leitura_media_ms_{parte}_{idioma}", new[] { diag.Stats(Detectar)!.P50 + diag.Stats(Reconhecer)!.P50 });
                Par($"coleta_ms_por_s_{parte}_{idioma}", new[] { (GC.GetTotalPauseDuration() - coleta).TotalMilliseconds / 12 });
            }
        Par("privada_mb", new[] { Util.PrivadaMb() });
        File.WriteAllLines(resultado, saida);
    }

    // ------------------------------------------------------------ processo pai

    /// <param name="outros">"rotulo=pasta" de cada compilacao a comparar com esta.</param>
    public static void Comparar(string[] outros, int rodadas, string partes)
    {
        using var rel = new Rel("ciclo-" + partes.Replace(',', '-'));
        var lados = new List<(string Rotulo, string Exe)>();
        foreach (var outro in outros)
        {
            var (rotulo, pasta) = (outro.Split('=')[0], outro.Split('=', 2)[1]);
            string copia = Path.Combine(Cfg.Saida, "lado-" + rotulo);
            Lados.Copiar(AppContext.BaseDirectory, copia);
            File.Copy(Path.Combine(pasta, "TelaTradutor.Core.dll"), Path.Combine(copia, "TelaTradutor.Core.dll"), true);
            lados.Add((rotulo, Path.Combine(copia, Path.GetFileName(Environment.ProcessPath!))));
        }
        lados.Add(("atual", Environment.ProcessPath!));

        rel.T($"Ciclo ao vivo: {rodadas} rodadas, um processo novo por medida, lados alternados");
        var valores = new Dictionary<(string Lado, string Chave), List<double[]>>();
        var chaves = new List<string>();
        for (int r = 0; r < rodadas; r++)
            foreach (var (rotulo, exe) in r % 2 == 0 ? lados : Enumerable.Reverse(lados))
            {
                string carga = $"CPU da maquina {CpuDaMaquina():F0}%; " + Util.Carga();
                string arquivo = Path.Combine(Cfg.Saida, $"ciclo-{rotulo}-{r}.txt");
                var info = new ProcessStartInfo(exe) { UseShellExecute = false };
                foreach (var a in new[] { "ciclo-lado", "--partes", partes, "--resultado", arquivo, "--modelos", Cfg.Modelos, "--saida", Cfg.Saida }) info.ArgumentList.Add(a);
                using var p = Process.Start(info)!;
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException($"o lado {rotulo} falhou (codigo {p.ExitCode})");
                rel.L($"- rodada {r + 1}, {rotulo}: antes de comecar, {carga}");
                foreach (var linha in File.ReadAllLines(arquivo).Select(l => l.Split('|')).Where(l => l[0] != "core"))
                {
                    if (!chaves.Contains(linha[0])) chaves.Add(linha[0]);
                    if (!valores.TryGetValue((rotulo, linha[0]), out var lista)) valores[(rotulo, linha[0])] = lista = new();
                    lista.Add(linha[1].Split(';').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray());
                }
            }
        rel.L();
        rel.L("Mediana e p95 de todas as amostras; entre parenteses, a mediana de cada rodada.");
        rel.L();
        rel.Tabela(new[] { "medida" }.Concat(lados.Select(l => l.Rotulo)).ToArray(), chaves.Select(c => new[] { c }.Concat(lados.Select(l =>
        {
            var lista = valores[(l.Rotulo, c)];
            var todas = Resumo.De(lista.SelectMany(v => v));
            return $"{todas.P50:F1} / {todas.P95:F1} ({string.Join("; ", lista.Select(v => Resumo.De(v).P50.ToString("F1")))})";
        })).ToArray()));
    }

    private static double CpuDaMaquina()
    {
        using var contador = new PerformanceCounter("Processor", "% Processor Time", "_Total");
        contador.NextValue();
        Thread.Sleep(1000);
        return contador.NextValue();
    }
}
