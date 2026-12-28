using System.Diagnostics;
using System.Globalization;
using System.Text;
using TelaTradutor.Core;

namespace MotorBench;

/// <summary>Pastas usadas pela bancada.</summary>
public static class Cfg
{
    public static string Modelos = Acima("models");
    public static string Evidencias = Acima(Path.Combine("docs", "evidencias"));
    /// <summary>Pasta dos relatorios (um .md por comando).</summary>
    public static string Saida = Path.Combine(Path.GetTempPath(), "MotorBench");
    /// <summary>Multiplicador de repeticoes (--rapido usa 0.3).</summary>
    public static double Escala = 1.0;

    public static int N(int n) => Math.Max(3, (int)Math.Round(n * Escala));

    /// <summary>Primeira pasta com esse nome subindo a partir do executavel (os modelos ficam fora do git).</summary>
    public static string Acima(string nome)
    {
        for (var pasta = new DirectoryInfo(AppContext.BaseDirectory); pasta != null; pasta = pasta.Parent)
        {
            var candidata = Path.Combine(pasta.FullName, nome);
            if (Directory.Exists(candidata)) return candidata;
        }
        return nome;
    }
}

/// <summary>Resumo de uma serie de tempos em milissegundos.</summary>
public sealed record Resumo(int N, double Media, double P50, double P95, double Min, double Max)
{
    public static Resumo De(IEnumerable<double> amostras)
    {
        var s = amostras.OrderBy(v => v).ToArray();
        if (s.Length == 0) return new Resumo(0, 0, 0, 0, 0, 0);
        return new Resumo(s.Length, s.Average(), Pct(s, 0.5), Pct(s, 0.95), s[0], s[^1]);
    }

    /// <summary>Mesmo criterio do Diagnostics.Percentile do aplicativo (posto mais proximo).</summary>
    public static double Pct(double[] ordenado, double p)
    {
        if (ordenado.Length == 0) return 0;
        int i = (int)Math.Ceiling(p * ordenado.Length) - 1;
        return ordenado[Math.Clamp(i, 0, ordenado.Length - 1)];
    }

    public string P50P95 => $"{F(P50)} / {F(P95)}";
    public static string F(double v) => v >= 100 ? v.ToString("F0", CultureInfo.InvariantCulture)
        : v >= 10 ? v.ToString("F1", CultureInfo.InvariantCulture) : v.ToString("F2", CultureInfo.InvariantCulture);
}

/// <summary>Tempo de parede, CPU do processo e memoria gerenciada por chamada.</summary>
public sealed record Medida(Resumo Ms, double CpuMs, double AlocMb, int Gen2, double[] Amostras)
{
    public string Linha => $"{Resumo.F(Ms.P50)} | {Resumo.F(Ms.P95)} | {Resumo.F(CpuMs)} | {AlocMb:F1}";
}

public static class Medir
{
    /// <summary>
    /// Descarta <paramref name="aquece"/> execucoes e mede <paramref name="n"/>. A CPU e a do
    /// processo inteiro (todas as threads, inclusive as do ONNX Runtime e do driver).
    /// </summary>
    public static Medida Tempo(Action acao, int n, int aquece = 3)
    {
        for (int i = 0; i < aquece; i++) acao();
        var tempos = new double[n];
        long aloc0 = GC.GetTotalAllocatedBytes(false);
        int g0 = GC.CollectionCount(2);
        var cpu0 = Environment.CpuUsage.TotalTime;
        for (int i = 0; i < n; i++)
        {
            long t = Stopwatch.GetTimestamp();
            acao();
            tempos[i] = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        }
        var cpu = (Environment.CpuUsage.TotalTime - cpu0).TotalMilliseconds / n;
        double aloc = (GC.GetTotalAllocatedBytes(false) - aloc0) / 1048576.0 / n;
        return new Medida(Resumo.De(tempos), cpu, aloc, GC.CollectionCount(2) - g0, tempos);
    }

    public static double Uma(Action acao)
    {
        long t = Stopwatch.GetTimestamp();
        acao();
        return Stopwatch.GetElapsedTime(t).TotalMilliseconds;
    }

    /// <summary>Mede varias alternativas intercaladas (A B C A B C ...) para o ruido da maquina cair igual em todas.</summary>
    public static Medida[] Intercalado(IReadOnlyList<Action> acoes, int n, int aquece = 3)
    {
        foreach (var a in acoes) for (int i = 0; i < aquece; i++) a();
        var tempos = acoes.Select(_ => new double[n]).ToArray();
        var cpu = new double[acoes.Count];
        var aloc = new double[acoes.Count];
        for (int i = 0; i < n; i++)
            for (int k = 0; k < acoes.Count; k++)
            {
                long a0 = GC.GetTotalAllocatedBytes(false);
                var c0 = Environment.CpuUsage.TotalTime;
                long t = Stopwatch.GetTimestamp();
                acoes[k]();
                tempos[k][i] = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                cpu[k] += (Environment.CpuUsage.TotalTime - c0).TotalMilliseconds;
                aloc[k] += (GC.GetTotalAllocatedBytes(false) - a0) / 1048576.0;
            }
        return acoes.Select((_, k) => new Medida(Resumo.De(tempos[k]), cpu[k] / n, aloc[k] / n, 0, tempos[k])).ToArray();
    }
}

/// <summary>Relatorio em Markdown: vai para o console e, linha a linha, para &lt;saida&gt;/&lt;nome&gt;.md.</summary>
public sealed class Rel : IDisposable
{
    private readonly StreamWriter _arquivo;

    public Rel(string nome)
    {
        Directory.CreateDirectory(Cfg.Saida);
        _arquivo = new StreamWriter(Path.Combine(Cfg.Saida, nome + ".md"), false, new UTF8Encoding(false)) { AutoFlush = true };
        L($"<!-- gerado por MotorBench {nome} em {DateTime.Now:yyyy-MM-dd HH:mm:ss} -->");
    }

    public void L(string linha = "")
    {
        _arquivo.WriteLine(linha);
        Console.WriteLine(linha);
    }

    public void T(string titulo) { L(); L("### " + titulo); L(); }

    public void Tabela(string[] cabecalho, IEnumerable<string[]> linhas)
    {
        L("| " + string.Join(" | ", cabecalho) + " |");
        L("|" + string.Concat(cabecalho.Select(_ => "---|")));
        foreach (var l in linhas) L("| " + string.Join(" | ", l) + " |");
        L();
    }

    public void Dispose() => _arquivo.Dispose();
}

public static class Util
{
    public static string F(double v) => Resumo.F(v);
    public static string Inv(FormattableString s) => FormattableString.Invariant(s);

    /// <summary>Memoria privada do processo em MB (inclui o que o DirectML reserva na RAM).</summary>
    public static double PrivadaMb()
    {
        using var p = Process.GetCurrentProcess();
        return p.PrivateMemorySize64 / 1048576.0;
    }

    /// <summary>
    /// Memoria de video deste processo em MB (dedicada, compartilhada), lida dos contadores
    /// "GPU Process Memory" do Windows; (-1, -1) se os contadores nao existirem.
    /// </summary>
    public static (double Dedicada, double Compartilhada) VramMb()
    {
        try
        {
            string marca = $"pid_{Environment.ProcessId}_";
            var dados = new PerformanceCounterCategory("GPU Process Memory").ReadCategory();
            double Soma(string contador)
            {
                double total = 0;
                if (!dados.Contains(contador)) return -1;
                foreach (System.Collections.DictionaryEntry e in dados[contador])
                    if (((string)e.Key).Contains(marca, StringComparison.OrdinalIgnoreCase)) total += ((InstanceData)e.Value!).RawValue;
                return total / 1048576.0;
            }
            return (Soma("Dedicated Usage"), Soma("Shared Usage"));
        }
        catch (Exception) { return (-1, -1); }
    }

    /// <summary>Memoria de video dedicada em uso na maquina toda (todas as placas), em MB.</summary>
    public static double VramTotalMb()
    {
        try
        {
            var dados = new PerformanceCounterCategory("GPU Adapter Memory").ReadCategory();
            double total = 0;
            foreach (System.Collections.DictionaryEntry e in dados["Dedicated Usage"]) total += ((InstanceData)e.Value!).RawValue;
            return total / 1048576.0;
        }
        catch (Exception) { return -1; }
    }

    /// <summary>Uso da GPU (motores 3D e de computacao) por OUTROS processos, em %, amostrado em ~0,5 s.</summary>
    public static double GpuDosOutrosPct()
    {
        try
        {
            var cat = new PerformanceCounterCategory("GPU Engine");
            var a = cat.ReadCategory();
            Thread.Sleep(500);
            var b = cat.ReadCategory();
            string marca = $"pid_{Environment.ProcessId}_";
            double total = 0;
            foreach (System.Collections.DictionaryEntry e in b["Utilization Percentage"])
            {
                string nome = (string)e.Key;
                if (nome.Contains(marca, StringComparison.OrdinalIgnoreCase)) continue;
                if (!nome.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase) && !nome.Contains("engtype_Compute", StringComparison.OrdinalIgnoreCase)) continue;
                if (!a["Utilization Percentage"].Contains(nome)) continue;
                var s0 = a["Utilization Percentage"][nome].Sample; var s1 = ((InstanceData)e.Value!).Sample;
                total += CounterSample.Calculate(s0, s1);
            }
            return total;
        }
        catch (Exception) { return -1; }
    }

    /// <summary>Uma linha com a carga da maquina no momento (para datar cada medida).</summary>
    public static string Carga()
    {
        var (ded, comp) = VramMb();
        return Inv($"GPU usada por outros processos {GpuDosOutrosPct():F0}%; memoria de video dedicada em uso na maquina {VramTotalMb():F0} MB (este processo {ded:F0} MB + {comp:F0} MB compartilhada); memoria privada do processo {PrivadaMb():F0} MB");
    }

    public static void Colar(PixelBuffer origem, PixelBuffer destino, int x, int y)
    {
        int w = Math.Min(origem.Width, destino.Width - x), h = Math.Min(origem.Height, destino.Height - y);
        for (int linha = 0; linha < h; linha++)
            Buffer.BlockCopy(origem.Data, linha * origem.Width * 4, destino.Data, ((y + linha) * destino.Width + x) * 4, w * 4);
    }
}
