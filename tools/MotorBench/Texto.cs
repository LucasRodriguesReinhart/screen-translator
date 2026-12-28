using System.Diagnostics;
using System.Globalization;
using OcrBench;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;

namespace MotorBench;

/// <summary>
/// O texto lido e o mesmo nas duas compilacoes do Core? Cada lado le todas as imagens de
/// teste (capturas de docs/evidencias, paginas sinteticas limpas e degradadas, quadros dos
/// cenarios) e todas as sequencias do ciclo, e grava linha por linha: caixa, confianca,
/// nota da deteccao e texto. O pai compara os dois arquivos.
/// </summary>
public static class Texto
{
    // ------------------------------------------------------------ processo filho

    public static void Lado(string perfil, bool cpu, string resultado, string? so)
    {
        var settings = new AppSettings
        {
            Profile = perfil == "fast" ? PerformanceProfile.Performance : PerformanceProfile.Automatic,
            Device = cpu ? ComputeDevice.Cpu : ComputeDevice.Auto,
        };
        var tela = new MonitorInfo("BANCADA", new RectI(0, 0, 1920, 1080), true, 1.0);
        using var host = new OcrHost(Cfg.Modelos, new DiagnosticsService(Path.Combine(Cfg.Saida, "log")));
        var (engine, opcoes) = host.Ready(settings, tela, CancellationToken.None);
        // Ao vivo os modelos das outras escritas sao consultados de tempos em tempos (depende
        // do relogio); aqui, sempre, para os dois lados lerem exatamente as mesmas linhas.
        opcoes = opcoes with { ThrottleExtras = false };

        using var saida = new StreamWriter(resultado, false, new System.Text.UTF8Encoding(false));
        void Gravar(string onde, IEnumerable<OcrLine> linhas)
        {
            foreach (var l in linhas)
                saida.WriteLine(string.Join("\t", onde, $"{l.Bounds.X},{l.Bounds.Y},{l.Bounds.W},{l.Bounds.H}",
                    l.Confidence.ToString("R", CultureInfo.InvariantCulture), l.DetectionScore.ToString("R", CultureInfo.InvariantCulture),
                    l.Script, l.Vertical ? "vertical" : "-", l.GridCell ? "casa" : "-", l.Text.Replace('\t', ' ').Replace('\n', ' ')));
        }

        // Duas voltas: na segunda o motor atual ja tem sessoes proprias para as larguras mais usadas.
        for (int volta = 1; volta <= 2; volta++)
        {
            foreach (var (nome, imagem) in Imagens().Where(i => so == null || i.Nome.Contains(so)))
            {
                engine.ClearCache();
                Gravar($"{volta}:{nome}", engine.Read(imagem, opcoes));
                Novo.Arrumar(engine, esperar: true);
            }
            foreach (var c in Quadros.Cenarios().Where(c => so == null || c.Nome.Contains(so)))
            {
                var ciclo = new CicloReplica(engine, opcoes, c.Area);
                int tique = 0;
                foreach (var quadro in c.Quadros)
                    if (ciclo.Passo(quadro).Mudou) Gravar($"{volta}:{c.Nome} #{++tique}", ciclo.Linhas);
            }
        }
    }

    private static IEnumerable<(string Nome, PixelBuffer Imagem)> Imagens()
    {
        foreach (var arquivo in Directory.GetFiles(Cfg.Evidencias, "*.png").OrderBy(f => f, StringComparer.Ordinal))
            yield return ("evidencias/" + Path.GetFileName(arquivo), Quadros.Arquivo(arquivo));
        // Imagens que ficam fora do git (so existem na maquina de desenvolvimento).
        // A pasta .tools fica ao lado da dos modelos: o lado "antes" roda de uma copia fora do repositorio.
        string ferramentas = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Cfg.Modelos))!, ".tools");
        foreach (var solta in new[] { Path.Combine("kana", "nome.png"), Path.Combine("imagens", "grade-japonesa.png") })
            if (File.Exists(Path.Combine(ferramentas, solta)))
                yield return (".tools/" + solta.Replace('\\', '/'), Quadros.Arquivo(Path.Combine(ferramentas, solta)));
        foreach (var p in TestPages.All()) yield return ("pagina/" + p.Name, p.Image);
        foreach (var p in HardPages.All()) yield return ("degradada/" + p.Name, p.Image);
        yield return ("tela cheia", Quadros.TelaCheia());
        for (int i = 0; i < Quadros.Legendas.Length; i++) yield return ($"jogo/{i}", Quadros.Jogo(i));
        for (int i = 0; i < Quadros.Falas.Length; i++) yield return ($"dialogo/{i}", Quadros.Dialogo("ユウタ", Quadros.Falas[i]));
        yield return ("largo", Quadros.Largo(0));
        yield return ("jogo de mentira", Quadros.JogoDeMentira(40, Quadros.Falas[0]));
    }

    // ------------------------------------------------------------ processo pai

    public static void Comparar(string pastaAntes, string[] variantes, string? so)
    {
        using var rel = new Rel("texto");
        string copia = Path.Combine(Cfg.Saida, "lado-antes");
        Lados.Copiar(AppContext.BaseDirectory, copia);
        File.Copy(Path.Combine(pastaAntes, "TelaTradutor.Core.dll"), Path.Combine(copia, "TelaTradutor.Core.dll"), true);

        rel.T("Texto lido: compilacao de antes x atual, linha por linha (caixa, confianca, nota da deteccao, texto)");
        rel.L("Cada lado le duas vezes todas as imagens de teste e todas as sequencias do ciclo; na segunda volta o motor atual ja usa as sessoes proprias.");
        rel.L();
        var resumo = new List<string[]>();
        var diferentes = new List<string>();
        foreach (var variante in variantes)
        {
            var p = variante.Split('-');
            var arquivos = new Dictionary<string, string>();
            foreach (var (lado, exe) in new[] { ("antes", Path.Combine(copia, Path.GetFileName(Environment.ProcessPath!))), ("depois", Environment.ProcessPath!) })
            {
                arquivos[lado] = Path.Combine(Cfg.Saida, $"texto-{variante}-{lado}.tsv");
                var info = new ProcessStartInfo(exe) { UseShellExecute = false };
                foreach (var a in new[] { "texto-lado", "--perfil", p[0], "--resultado", arquivos[lado], "--modelos", Cfg.Modelos, "--evidencias", Cfg.Evidencias, "--saida", Cfg.Saida })
                    info.ArgumentList.Add(a);
                if (so != null) { info.ArgumentList.Add("--so"); info.ArgumentList.Add(so); }
                if (p.Length > 1 && p[1] == "cpu") info.ArgumentList.Add("--cpu");
                using var filho = Process.Start(info)!;
                filho.WaitForExit();
                if (filho.ExitCode != 0) throw new InvalidOperationException($"o lado {lado} falhou (codigo {filho.ExitCode})");
            }
            var a0 = File.ReadAllLines(arquivos["antes"]).Select(l => l.Split('\t')).ToList();
            var d0 = File.ReadAllLines(arquivos["depois"]).Select(l => l.Split('\t')).ToList();
            int texto = 0, caixa = 0, outros = 0;
            double maiorConf = 0, maiorNota = 0;
            int confAcima = 0;
            for (int i = 0; i < Math.Min(a0.Count, d0.Count); i++)
            {
                var (a, d) = (a0[i], d0[i]);
                bool textoDifere = a[0] != d[0] || a[7] != d[7];
                if (textoDifere) texto++;
                if (a[1] != d[1]) caixa++;
                if (a[4] != d[4] || a[5] != d[5] || a[6] != d[6]) outros++;
                double dc = Math.Abs(double.Parse(a[2], CultureInfo.InvariantCulture) - double.Parse(d[2], CultureInfo.InvariantCulture));
                maiorConf = Math.Max(maiorConf, dc);
                if (dc > 0.0005) confAcima++;
                maiorNota = Math.Max(maiorNota, Math.Abs(double.Parse(a[3], CultureInfo.InvariantCulture) - double.Parse(d[3], CultureInfo.InvariantCulture)));
                if ((textoDifere || a[1] != d[1] || dc > 0.0005) && diferentes.Count < 40)
                    diferentes.Add($"- {variante}, {a[0]} [{a[1]}] {a[2]} \"{a[7]}\" -> {d[0]} [{d[1]}] {d[2]} \"{d[7]}\"");
            }
            resumo.Add(new[]
            {
                variante, a0.Select(l => l[0]).Distinct().Count().ToString(), a0.Count.ToString(), d0.Count.ToString(), texto.ToString(), caixa.ToString(), outros.ToString(),
                maiorConf.ToString("0.#######", CultureInfo.InvariantCulture), confAcima.ToString(), maiorNota.ToString("0.#######", CultureInfo.InvariantCulture),
            });
        }
        rel.Tabela(new[]
        {
            "perfil", "imagens e passos de sequencia", "linhas antes", "linhas depois", "texto diferente", "caixa diferente", "escrita/vertical/casa diferente",
            "maior diferenca de confianca", "confiancas com diferenca acima de 0,0005", "maior diferenca na nota da deteccao",
        }, resumo);
        if (diferentes.Count > 0)
        {
            rel.L("Linhas diferentes (ate 40):");
            rel.L();
            foreach (var d in diferentes) rel.L(d);
        }
        rel.L("Carga no fim: " + Util.Carga());
    }
}
