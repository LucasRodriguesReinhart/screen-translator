using System.Diagnostics;
using System.Globalization;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;

namespace MotorBench;

/// <summary>
/// Duas compilacoes do Core lado a lado. Cada medida roda num processo novo (carga, primeira
/// leitura, sequencias, memoria em tres pontos), alternando antes, depois, depois, antes...
/// no mesmo periodo, com a carga da maquina anotada antes de cada processo. O lado "antes" e
/// uma copia desta bancada com o TelaTradutor.Core.dll da outra compilacao no lugar.
/// </summary>
public static class Lados
{
    private const string Antes = "antes", Depois = "depois";

    // ------------------------------------------------------------ processo filho

    /// <summary>
    /// Tempo de tela calma antes de medir a memoria "em calma": o motor novo so devolve a
    /// reserva dos lotes grandes depois de um tempo sem eles (ShapePlan.TrimAfterMs).
    /// </summary>
    private const int CalmaMs = ShapePlan.TrimAfterMs + 600;

    /// <summary>
    /// Um monitor: carga como ao abrir o programa e cada sequencia desse monitor duas vezes.
    /// A memoria e medida na carga, depois da primeira sequencia e de um tempo de calma, e
    /// no fim, logo depois das sequencias de tela cheia.
    /// </summary>
    public static void Lado(string monitor, string perfil, bool cpu, string resultado)
    {
        var saida = new List<string>();
        void Par(string chave, FormattableString valor) => saida.Add(chave + "|" + FormattableString.Invariant(valor));
        string Lista(IEnumerable<double> v) => string.Join(";", v.Select(x => x.ToString("F2", CultureInfo.InvariantCulture)));

        var cenarios = Quadros.Cenarios().Where(c => $"{c.Monitor.W}x{c.Monitor.H}" == monitor).ToList();
        var settings = new AppSettings
        {
            Profile = perfil == "fast" ? PerformanceProfile.Performance : PerformanceProfile.Automatic,
            Device = cpu ? ComputeDevice.Cpu : ComputeDevice.Auto,
        };
        var tela = new MonitorInfo("BANCADA", cenarios[0].Monitor, true, 1.0);
        using var host = new OcrHost(Cfg.Modelos, new DiagnosticsService(Path.Combine(Cfg.Saida, "log")));

        long inicio = Stopwatch.GetTimestamp();
        host.Preload(settings, tela, CancellationToken.None);
        Par("carga_ms", $"{Stopwatch.GetElapsedTime(inicio).TotalMilliseconds:F0}");
        var (engine, options) = host.Ready(settings, tela, CancellationToken.None);
        var core = typeof(OcrEngine).Assembly;
        Par("core", $"{core.Location} ({File.GetLastWriteTime(core.Location):yyyy-MM-dd HH:mm:ss}, {core.ManifestModule.ModuleVersionId})");
        Par("gpu", $"{engine.UsingGpu}");
        // As tres medidas de memoria "com coleta" sao feitas do mesmo jeito nos dois lados.
        (double Privada, double Dedicada, double Compartilhada) Memoria()
        {
            // A coleta comum deixa reservados centenas de MB ja vazios, um tanto diferente a cada
            // execucao; a agressiva os devolve, e sobra o que o motor segura de verdade.
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            Thread.Sleep(600);
            var (dedicada, compartilhada) = Util.VramMb();
            return (Util.PrivadaMb(), dedicada, compartilhada);
        }
        var naCarga = Memoria();
        Par("privada_carga_mb", $"{naCarga.Privada:F0}");
        Par("vram_carga_mb", $"{naCarga.Dedicada:F0}");
        Par("vram_comp_carga_mb", $"{naCarga.Compartilhada:F0}");

        double picoPrivada = 0, picoVram = 0;
        void Sequencia((string Nome, RectI Monitor, RectI Area, List<PixelBuffer> Quadros) c, int passada)
        {
            var ciclo = new CicloReplica(engine, options, c.Area);
            var antes = Novo.Trabalho(engine);
            var tiques = new List<Tique>();
            foreach (var quadro in c.Quadros)
                if (ciclo.Passo(quadro) is { Mudou: true } t) tiques.Add(t);
            var fim = Novo.Trabalho(engine);
            var (det, rec) = antes is { } a && fim is { } b
                ? ($"{b.DetLentas - a.DetLentas}/{b.Det - a.Det}", $"{b.RecLentas - a.RecLentas}/{b.Rec - a.Rec}") : ("-", "-");
            // O primeiro tique e a leitura da tela toda; os outros sao as mudancas.
            var resto = tiques.Skip(1).ToList();
            saida.Add(string.Join("|", "seq", c.Nome, passada, tiques[0].Ocr.ToString("F1", CultureInfo.InvariantCulture),
                Lista(resto.Select(t => t.Ocr)), Lista(resto.Select(t => t.Detectar)), Lista(resto.Select(t => t.Reconhecer + t.Grade)), det, rec,
                Novo.Sessoes(engine)));
            picoPrivada = Math.Max(picoPrivada, Util.PrivadaMb());
            picoVram = Math.Max(picoVram, Util.VramMb().Dedicada);
        }

        foreach (var c in cenarios)
        {
            for (int passada = 1; passada <= 2; passada++) Sequencia(c, passada);
            if (c != cenarios[0]) continue;
            // Depois da primeira sequencia (a da fala digitada) e de um tempo de calma, as
            // sessoes proprias ja existem e a sessao geral ja devolveu a reserva.
            Thread.Sleep(Novo.Trabalho(engine) == null ? 600 : CalmaMs);
            Novo.Arrumar(engine, esperar: true);
            var cheio = Memoria();
            Par("privada_cheio_mb", $"{cheio.Privada:F0}");
            Par("vram_cheio_mb", $"{cheio.Dedicada:F0}");
            Par("sessoes_cheio", $"{Novo.Sessoes(engine)}");
        }
        Par("privada_pico_mb", $"{picoPrivada:F0}");
        Par("vram_pico_mb", $"{picoVram:F0}");

        // No fim, sem esperar a calma: e o estado logo depois das leituras de tela cheia.
        Novo.Arrumar(engine, esperar: true);
        var noFim = Memoria();
        Par("privada_mb", $"{noFim.Privada:F0}");
        Par("vram_mb", $"{noFim.Dedicada:F0}");
        Par("vram_comp_mb", $"{noFim.Compartilhada:F0}");
        Par("sessoes", $"{Novo.Sessoes(engine)}");

        // Com a tela calma a reserva dos lotes grandes e devolvida; com a traducao desligada, quase tudo.
        Thread.Sleep(Novo.Trabalho(engine) == null ? 600 : CalmaMs);
        Novo.Arrumar(engine, esperar: true);
        var calmo = Memoria();
        Par("privada_calmo_mb", $"{calmo.Privada:F0}");
        Par("vram_calmo_mb", $"{calmo.Dedicada:F0}");
        Novo.Desligar(engine);
        var desligado = Memoria();
        Par("privada_desligado_mb", $"{desligado.Privada:F0}");
        Par("vram_desligado_mb", $"{desligado.Dedicada:F0}");
        File.WriteAllLines(resultado, saida);
    }

    // ------------------------------------------------------------ processo pai

    private sealed record Rodada(string Lado, int Numero, string Carga, Dictionary<string, string> Pares, List<string[]> Sequencias);

    public static void Comparar(string pastaAntes, int rodadas, string perfil, bool cpu, string[]? so)
    {
        using var rel = new Rel($"comparar-{perfil}{(cpu ? "-cpu" : "")}");
        string copia = Path.Combine(Cfg.Saida, "lado-antes");
        Copiar(AppContext.BaseDirectory, copia);
        File.Copy(Path.Combine(pastaAntes, "TelaTradutor.Core.dll"), Path.Combine(copia, "TelaTradutor.Core.dll"), true);
        var exe = new Dictionary<string, string>
        {
            [Antes] = Path.Combine(copia, Path.GetFileName(Environment.ProcessPath!)),
            [Depois] = Environment.ProcessPath!,
        };

        rel.T($"Antes x depois, perfil {perfil}{(cpu ? " na CPU" : "")}: {rodadas} rodadas por monitor, um processo novo por medida, lados alternados");
        var monitores = Quadros.Cenarios().Select(c => $"{c.Monitor.W}x{c.Monitor.H}").Distinct().Where(m => so == null || so.Contains(m)).ToList();
        var todas = new Dictionary<string, List<Rodada>>();
        foreach (var monitor in monitores)
        {
            var lista = todas[monitor] = new List<Rodada>();
            for (int r = 0; r < rodadas; r++)
                foreach (var lado in r % 2 == 0 ? new[] { Antes, Depois } : new[] { Depois, Antes })
                {
                    string carga = Util.Carga();
                    string arquivo = Path.Combine(Cfg.Saida, $"lado-{lado}-{monitor}-{r}.txt");
                    var info = new ProcessStartInfo(exe[lado]) { UseShellExecute = false };
                    foreach (var a in new[] { "lado", "--monitor", monitor, "--perfil", perfil, "--resultado", arquivo, "--modelos", Cfg.Modelos, "--saida", Cfg.Saida })
                        info.ArgumentList.Add(a);
                    if (cpu) info.ArgumentList.Add("--cpu");
                    using var p = Process.Start(info)!;
                    p.WaitForExit();
                    if (p.ExitCode != 0) throw new InvalidOperationException($"o lado {lado} falhou (codigo {p.ExitCode})");
                    var linhas = File.ReadAllLines(arquivo).Select(l => l.Split('|')).ToList();
                    lista.Add(new Rodada(lado, r, carga, linhas.Where(l => l[0] != "seq").ToDictionary(l => l[0], l => l[1]),
                        linhas.Where(l => l[0] == "seq").ToList()));
                    Console.WriteLine($"  {monitor} rodada {r + 1} {lado}: ok");
                }
        }

        foreach (var lado in new[] { Antes, Depois })
            rel.L($"- {lado}: {todas[monitores[0]].First(x => x.Lado == lado).Pares["core"]}; placa de video: {todas[monitores[0]].First(x => x.Lado == lado).Pares["gpu"]}");
        rel.L();

        foreach (var monitor in monitores)
        {
            var lista = todas[monitor];
            double[] Valores(string lado, string chave) => lista.Where(x => x.Lado == lado).Select(x => double.Parse(x.Pares[chave], CultureInfo.InvariantCulture)).ToArray();
            string Faixa(double[] v) => v.Length == 0 ? "-" : $"{Util.F(Resumo.De(v).P50)} ({Util.F(v.Min())} a {Util.F(v.Max())})";

            rel.T($"Monitor {monitor}: carga do programa e memoria (mediana das rodadas, menor a maior)");
            rel.Tabela(new[] { "medida", "antes", "depois" }, new[]
            {
                ("carga ao abrir (ms)", "carga_ms"),
                ("memoria privada depois da carga, sem a reserva vazia do coletor (MB)", "privada_carga_mb"), ("memoria de video dedicada depois da carga (MB)", "vram_carga_mb"),
                ("memoria de video compartilhada depois da carga (MB)", "vram_comp_carga_mb"),
                ($"memoria privada depois da fala digitada e de {CalmaMs / 1000.0:F1} s de calma (sessoes proprias criadas, reserva devolvida), sem a reserva vazia do coletor (MB)", "privada_cheio_mb"),
                ("memoria de video dedicada nesse ponto (MB)", "vram_cheio_mb"),
                ("memoria privada: maior valor logo depois de cada sequencia, sem coleta (MB)", "privada_pico_mb"),
                ("memoria de video dedicada: maior valor logo depois de cada sequencia (MB)", "vram_pico_mb"),
                ("memoria privada no fim, logo depois das sequencias de tela cheia, sem a reserva vazia do coletor (MB)", "privada_mb"),
                ("memoria de video dedicada no fim (MB)", "vram_mb"), ("memoria de video compartilhada no fim (MB)", "vram_comp_mb"),
                ($"memoria privada no fim e mais {CalmaMs / 1000.0:F1} s de calma (MB)", "privada_calmo_mb"), ("memoria de video dedicada nesse ponto (MB)", "vram_calmo_mb"),
                ($"memoria privada com a traducao desligada ha mais de {OcrHost.RestAfterMs / 60_000} minutos (MB)", "privada_desligado_mb"),
                ("memoria de video dedicada nesse ponto (MB)", "vram_desligado_mb"),
            }.Select(m => new[] { m.Item1, Faixa(Valores(Antes, m.Item2)), Faixa(Valores(Depois, m.Item2)) }));
            rel.L($"Depois, formatos sem recompilar depois da primeira sequencia (lote x largura x altura): {string.Join(" | ", lista.Where(x => x.Lado == Depois).Select(x => x.Pares["sessoes_cheio"]).Distinct())}");
            rel.L($"Depois, formatos sem recompilar no fim: {string.Join(" | ", lista.Where(x => x.Lado == Depois).Select(x => x.Pares["sessoes"]).Distinct())}");
            rel.L();

            // Colunas de uma linha "seq": 1 nome, 2 passada, 3 primeiro tique, 4 OCR, 5 deteccao, 6 leitura,
            // 7 e 8 execucoes lentas/todas do detector e do reconhecedor, 9 sessoes no fim.
            double[] Juntar(string lado, string nome, string passada, int coluna) => lista.Where(x => x.Lado == lado)
                .SelectMany(x => Numeros(x.Sequencias.First(s => s[1] == nome && s[2] == passada)[coluna])).ToArray();
            double[] Medianas(string lado, string nome, string passada) => lista.Where(x => x.Lado == lado)
                .Select(x => Resumo.De(Numeros(x.Sequencias.First(s => s[1] == nome && s[2] == passada)[4])).P50).ToArray();

            // Soma, nas rodadas do lado novo, das execucoes fora do caminho rapido sobre o total.
            string Lentas(string nome, string passada, int coluna)
            {
                var pares = lista.Where(x => x.Lado == Depois).Select(x => x.Sequencias.First(s => s[1] == nome && s[2] == passada)[coluna].Split('/')).ToList();
                return pares.Any(p => p.Length != 2) ? "-" : $"{pares.Sum(p => int.Parse(p[0]))} de {pares.Sum(p => int.Parse(p[1]))}";
            }

            foreach (string passada in new[] { "1", "2" })
            {
                rel.T($"Monitor {monitor}: OCR por passada (detectar + reconhecer + grade, ms), "
                    + (passada == "1" ? "primeira vez que a cena aparece" : "a mesma cena de novo (sessoes ja arrumadas)"));
                var linhas = new List<string[]>();
                foreach (var nome in lista[0].Sequencias.Where(s => s[2] == passada).Select(s => s[1]).Distinct())
                {
                    var a = Resumo.De(Juntar(Antes, nome, passada, 4));
                    var d = Resumo.De(Juntar(Depois, nome, passada, 4));
                    var ma = Medianas(Antes, nome, passada);
                    var md = Medianas(Depois, nome, passada);
                    var ultima = lista.Last(x => x.Lado == Depois).Sequencias.First(s => s[1] == nome && s[2] == passada);
                    linhas.Add(new[]
                    {
                        nome, a.N.ToString(), a.P50P95, d.P50P95, $"{Util.F(ma.Min())} a {Util.F(ma.Max())}", $"{Util.F(md.Min())} a {Util.F(md.Max())}",
                        $"{Util.F(Resumo.De(Juntar(Antes, nome, passada, 5)).P50)} -> {Util.F(Resumo.De(Juntar(Depois, nome, passada, 5)).P50)}",
                        $"{Util.F(Resumo.De(Juntar(Antes, nome, passada, 6)).P50)} -> {Util.F(Resumo.De(Juntar(Depois, nome, passada, 6)).P50)}",
                        $"{Juntar(Antes, nome, passada, 4).Count(v => v >= 300)} -> {Juntar(Depois, nome, passada, 4).Count(v => v >= 300)}",
                        $"{Util.F(Resumo.De(Juntar(Antes, nome, passada, 3)).P50)} -> {Util.F(Resumo.De(Juntar(Depois, nome, passada, 3)).P50)}",
                        Lentas(nome, passada, 7), Lentas(nome, passada, 8), ultima[9],
                    });
                }
                rel.Tabela(new[]
                {
                    "sequencia", "passadas medidas (por lado)", "antes p50 / p95", "depois p50 / p95", "antes: p50 de cada rodada", "depois: p50 de cada rodada",
                    "deteccao p50", "leitura p50", "passadas de 300 ms ou mais", "leitura da tela toda p50",
                    "depois: deteccoes fora do caminho rapido (soma das rodadas)", "depois: lotes do reconhecedor fora do caminho rapido", "depois: formatos sem recompilar no fim da ultima rodada",
                }, linhas);
            }

            rel.L("Carga da maquina antes de cada processo:");
            rel.L();
            foreach (var x in lista) rel.L($"- rodada {x.Numero + 1}, {x.Lado}: {x.Carga}");
            rel.L();
        }
    }

    private static double[] Numeros(string lista) =>
        lista.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();

    public static void Copiar(string origem, string destino)
    {
        foreach (var arquivo in Directory.EnumerateFiles(origem, "*", SearchOption.AllDirectories))
        {
            if (arquivo.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(arquivo).StartsWith("DirectML.Debug", StringComparison.OrdinalIgnoreCase)) continue;
            var alvo = Path.Combine(destino, Path.GetRelativePath(origem, arquivo));
            Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
            File.Copy(arquivo, alvo, true);
        }
    }
}
