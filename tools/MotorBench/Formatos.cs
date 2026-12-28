using System.Diagnostics;

namespace MotorBench;

/// <summary>
/// Custo de um formato de entrada no DirectML fora do motor: na sessao dinamica
/// compartilhada (como a versao 7.0 roda tudo), numa sessao dinamica so dele e numa sessao
/// de formato fixo; e quanta memoria cada conjunto de sessoes segura.
/// </summary>
public static class Formatos
{
    public static float[] Ruido(int n, int semente = 3)
    {
        var rnd = new Random(semente);
        var v = new float[n];
        for (int i = 0; i < v.Length; i++) v[i] = (float)(rnd.NextDouble() * 2 - 1);
        return v;
    }

    /// <summary>"2x320" no reconhecedor = 2 linhas de 320 px; "1280x256" no detector = largura x altura.</summary>
    public static int[] Forma(string modelo, string formato)
    {
        var p = formato.Split('x').Select(int.Parse).ToArray();
        return modelo.Contains("_rec") ? new[] { p[0], 3, 48, p[1] } : new[] { 1, 3, p[1], p[0] };
    }

    private static float[] Entrada(int[] forma) => Ruido(forma.Aggregate(1, (a, b) => a * b));

    /// <summary>formato --modelo M --formatos a,b,c : o primeiro da lista e o que a sessao comum roda antes de todos.</summary>
    public static void Rodar(string modelo, string[] formatos)
    {
        using var rel = new Rel("formato-" + modelo);
        rel.T($"{modelo} no DirectML: o mesmo formato na sessao comum, em sessao propria e em sessao de formato fixo");
        rel.L($"Sessao comum: uma sessao dinamica que roda os formatos na ordem da tabela (o primeiro e o do aquecimento). As tres rodam intercaladas, {Cfg.N(20)} vezes cada, depois de 2 descartadas. Entrada com ruido.");
        rel.L();
        rel.L("Carga no inicio: " + Util.Carga());
        rel.L();
        using var comum = new Sessao(modelo);
        var formas = formatos.Select(f => Forma(modelo, f)).ToArray();
        var entradas = formas.Select(Entrada).ToArray();
        for (int i = 0; i < formas.Length; i++)
            for (int k = 0; k < 2; k++) comum.RunCopiando(entradas[i], formas[i]);

        var linhas = new List<string[]>();
        for (int i = 0; i < formas.Length; i++)
        {
            var (forma, entrada) = (formas[i], entradas[i]);
            var m0 = (Util.PrivadaMb(), Util.VramMb().Dedicada);
            using var propria = new Sessao(modelo);
            double propria1 = Medir.Uma(() => propria.RunCopiando(entrada, forma));
            propria.RunCopiando(entrada, forma);
            var m1 = (Util.PrivadaMb(), Util.VramMb().Dedicada);
            using var fixa = new Sessao(modelo, fixa: forma);
            double fixa1 = Medir.Uma(() => fixa.RunCopiando(entrada, forma));
            fixa.RunCopiando(entrada, forma);
            var m2 = (Util.PrivadaMb(), Util.VramMb().Dedicada);
            var m = Medir.Intercalado(new Action[]
            {
                () => comum.RunCopiando(entrada, forma), () => propria.RunCopiando(entrada, forma), () => fixa.RunCopiando(entrada, forma),
            }, Cfg.N(20), 2);
            linhas.Add(new[]
            {
                formatos[i] + (i == 0 ? " (1o da comum)" : ""),
                m[0].Ms.P50P95, m[1].Ms.P50P95, m[2].Ms.P50P95 + (fixa.Fixa ? "" : " (NAO fixou)"),
                $"{propria.CriacaoMs:F0} + {propria1:F0}", $"{fixa.CriacaoMs:F0} + {fixa1:F0}",
                $"{m1.Item1 - m0.Item1:+0;-0} / {m1.Item2 - m0.Item2:+0;-0}", $"{m2.Item1 - m1.Item1:+0;-0} / {m2.Item2 - m1.Item2:+0;-0}",
            });
        }
        rel.Tabela(new[]
        {
            "formato", "comum p50 / p95 (ms)", "propria p50 / p95", "fixa p50 / p95", "propria: criar + 1a (ms)", "fixa: criar + 1a (ms)",
            "propria: MB privados / de video", "fixa: MB privados / de video",
        }, linhas);
        rel.L("Carga no fim: " + Util.Carga());
    }

    /// <summary>
    /// memoria --sessoes "modelo:dyn|fix:formato[,formato...];..." (uma composicao por --sessoes):
    /// cada composicao roda num processo proprio, cria as sessoes na ordem, roda cada formato
    /// 3 vezes e informa a memoria que o processo segura no fim.
    /// </summary>
    public static void Memoria(string[] composicoes)
    {
        using var rel = new Rel("memoria");
        rel.T("Memoria que cada conjunto de sessoes segura (um processo por linha)");
        rel.L("Carga no inicio: " + Util.Carga());
        rel.L();
        var linhas = new List<string[]>();
        foreach (var c in composicoes)
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardOutput = true };
            foreach (var a in new[] { "sessoes", c, "--modelos", Cfg.Modelos }) info.ArgumentList.Add(a);
            using var p = Process.Start(info)!;
            string saida = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit();
            linhas.Add(new[] { c.Replace(";", "; ") }.Concat(saida.Split('\n').Last().Split('|')).ToArray());
        }
        rel.Tabela(new[] { "sessoes", "MB privados", "MB de video dedicados", "MB de video compartilhados", "criar e rodar (ms)" }, linhas);
        rel.L("Carga no fim: " + Util.Carga());
    }

    /// <summary>Processo filho de <see cref="Memoria"/>.</summary>
    public static void Sessoes(string composicao)
    {
        var relogio = Stopwatch.StartNew();
        var vivas = new List<Sessao>();
        foreach (var item in composicao.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = item.Split(':');
            var formas = p[2].Split(',').Select(f => Forma(p[0], f)).ToArray();
            var s = new Sessao(p[0], fixa: p[1] == "fix" ? formas[0] : null);
            vivas.Add(s);
            foreach (var forma in formas)
            {
                var entrada = Entrada(forma);
                for (int k = 0; k < 3; k++) s.RunCopiando(entrada, forma);
            }
        }
        double ms = relogio.Elapsed.TotalMilliseconds;
        GC.Collect();
        Thread.Sleep(500);
        var (dedicada, compartilhada) = Util.VramMb();
        Console.WriteLine(Util.Inv($"{Util.PrivadaMb():F0}|{dedicada:F0}|{compartilhada:F0}|{ms:F0}"));
        GC.KeepAlive(vivas);
    }

    /// <summary>
    /// rotatividade --modelo M --passos fix:1x320,dyn:1x640,geral: a memoria que o processo
    /// segura depois de cada passo. "fix:F" e "dyn:F" criam, usam e descartam uma sessao de
    /// formato fixo ou dinamica so desse formato; "geral" recria a sessao geral (8x160). E o
    /// que custa trocar de sessao com o programa aberto.
    /// </summary>
    public static void Rotatividade(string modelo, string[] passos)
    {
        using var rel = new Rel("rotatividade-" + modelo);
        rel.T($"{modelo}: memoria do processo ao criar e descartar sessoes (GC antes de cada medida)");
        rel.L("Carga no inicio: " + Util.Carga());
        rel.L();
        var linhas = new List<string[]>();
        void Medir(string quando)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Thread.Sleep(400);
            var (dedicada, compartilhada) = Util.VramMb();
            linhas.Add(new[] { quando, Util.F(Util.PrivadaMb()), Util.F(dedicada), Util.F(compartilhada) });
        }
        void Usar(Sessao s, int[] forma)
        {
            var entrada = Entrada(forma);
            for (int k = 0; k < 3; k++) s.RunSemCopia(entrada, Array.ConvertAll(forma, d => (long)d), (dados, f) => { });
        }

        var lote = Forma(modelo, "8x160");
        var geral = new Sessao(modelo);
        Usar(geral, lote);
        Medir("sessao geral com 8x160");
        foreach (var passo in passos)
        {
            if (passo == "geral")
            {
                var nova = new Sessao(modelo);
                Usar(nova, lote);
                geral.Dispose();
                geral = nova;
            }
            else
            {
                var forma = Forma(modelo, passo.Split(':')[1]);
                using var propria = new Sessao(modelo, fixa: passo.StartsWith("fix") ? forma : null);
                Usar(propria, forma);
            }
            Medir(passo);
        }
        geral.Dispose();
        Medir("sem nenhuma sessao");
        rel.Tabela(new[] { "depois de", "MB privados", "MB de video dedicados", "MB de video compartilhados" }, linhas);
        rel.L("Carga no fim: " + Util.Carga());
    }

    /// <summary>
    /// copia --modelo M --formatos a,b : a chamada que copia a saida para um vetor novo x a que
    /// le a saida na memoria nativa, em sessoes de formato fixo; as duas percorrem a saida inteira.
    /// </summary>
    public static void Copia(string modelo, string[] formatos)
    {
        using var rel = new Rel("copia-" + modelo);
        rel.T($"{modelo}: copiar a saida x ler na memoria nativa (sessao de formato fixo, intercaladas, {Cfg.N(40)} vezes)");
        rel.L("Carga no inicio: " + Util.Carga());
        rel.L();
        bool rec = modelo.Contains("_rec");
        var linhas = new List<string[]>();
        foreach (var formato in formatos)
        {
            var forma = Forma(modelo, formato);
            var longa = forma.Select(v => (long)v).ToArray();
            var entrada = Entrada(forma);
            using var s = new Sessao(modelo, fixa: forma);
            double soma = 0;
            void Percorrer(ReadOnlySpan<float> dados, int classes)
            {
                if (!rec) { soma += System.Numerics.Tensors.TensorPrimitives.Sum(dados); return; }
                for (int i = 0; i + classes <= dados.Length; i += classes)
                    soma += System.Numerics.Tensors.TensorPrimitives.IndexOfMax(dados.Slice(i, classes));
            }
            double mb = 0;
            var m = Medir.Intercalado(new Action[]
            {
                () => { var (d, f) = s.RunCopiando(entrada, forma); mb = d.Length * 4 / 1048576.0; Percorrer(d, f[^1]); },
                () => s.RunSemCopia(entrada, longa, (d, f) => Percorrer(d, (int)f[^1])),
            }, Cfg.N(40), 3);
            linhas.Add(new[]
            {
                formato, mb.ToString("F1"), m[0].Ms.P50P95, m[1].Ms.P50P95, $"{m[1].Ms.P50 - m[0].Ms.P50:+0.00;-0.00}",
                $"{m[0].AlocMb:F1}", $"{m[1].AlocMb:F1}", $"{m[0].CpuMs:F1}", $"{m[1].CpuMs:F1}",
            });
            GC.KeepAlive(soma);
        }
        rel.Tabela(new[]
        {
            "formato", "saida MB", "copiando p50 / p95 (ms)", "sem copia p50 / p95", "diferenca p50", "copiando: MB alocados por chamada", "sem copia: MB",
            "copiando: CPU ms", "sem copia: CPU ms",
        }, linhas);
        rel.L("Carga no fim: " + Util.Carga());
    }
}
