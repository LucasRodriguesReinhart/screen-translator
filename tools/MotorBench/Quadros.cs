using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using OcrBench;
using TelaTradutor.Core;

namespace MotorBench;

/// <summary>
/// Imagens de teste: as capturas de docs/evidencias e os quadros sinteticos dos cenarios
/// --offline (os mesmos desenhos de tests/TelaTradutor.Tests/Offline.cs, que sao privados
/// la). Tudo e desenhado em memoria; nenhuma janela e aberta.
/// </summary>
public static class Quadros
{
    public static PixelBuffer Arquivo(string caminho)
    {
        using var bmp = new Bitmap(caminho);
        return TestPages.ToBuffer(bmp);
    }

    /// <summary>Tela cheia 1920x1080 com quatro paginas de teste (igual ao SpeedBench do OcrBench).</summary>
    public static PixelBuffer TelaCheia()
    {
        var paginas = TestPages.All();
        var tela = new PixelBuffer(1920, 1080);
        Array.Fill(tela.Data, (byte)255);
        Util.Colar(paginas[0].Image, tela, 0, 0);
        Util.Colar(paginas[3].Image, tela, 960, 0);
        Util.Colar(paginas[1].Image, tela, 0, 540);
        Util.Colar(paginas[2].Image, tela, 960, 540);
        return tela;
    }

    private static PixelBuffer Desenhar(int w, int h, Action<Graphics> pintar)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            pintar(g);
        }
        return TestPages.ToBuffer(bmp);
    }

    private static void Texto(Graphics g, string texto, float px, Color cor, int x, int y, string fonte = "Segoe UI")
    {
        using var f = new Font(fonte, px, GraphicsUnit.Pixel);
        using var b = new SolidBrush(cor);
        g.DrawString(texto, f, b, x, y);
    }

    public static readonly string[] Legendas =
    {
        "I will never give up on my dream.", "The train leaves at seven o'clock tonight.",
        "Where did you hide the ancient map?", "We should wait for the storm to pass.",
    };

    /// <summary>Cenario "legenda" do --offline: 1280x720, 5 textos fixos + legenda que troca.</summary>
    public static PixelBuffer Jogo(int legenda) => Desenhar(1280, 720, g =>
    {
        g.Clear(Color.FromArgb(18, 24, 38));
        Texto(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
        Texto(g, "体力がなくなりました", 26, Color.OrangeRed, 900, 30, "Yu Gothic UI");
        Texto(g, "HP 120 / 300", 20, Color.White, 30, 590);
        Texto(g, "Press E to open the door", 20, Color.White, 980, 590);
        Texto(g, "Menu  Save  Load  Options", 18, Color.Silver, 30, 660);
        Texto(g, Legendas[legenda % Legendas.Length], 30, Color.White, 330, 600);
    });

    public static readonly string[] Falas =
    {
        "昨日の夜、あの森で不思議な光を見たんだ。君も一緒に行ってみないか？",
        "もちろん行くよ。でも危ないから、先生には内緒にしておこう。",
        "わかった。じゃあ明日の朝、駅の前で待っているね。",
    };

    /// <summary>Cenario "digitado" do --offline: caixa de dialogo de RPG, 24 letras por linha.</summary>
    public static PixelBuffer Dialogo(string nome, string texto, int w = 1280, int h = 720) => Desenhar(w, h, g =>
    {
        g.Clear(Color.FromArgb(36, 44, 64));
        using var caixa = new SolidBrush(Color.FromArgb(14, 16, 30));
        g.FillRectangle(caixa, 40, h - 220, w - 80, 190);
        Texto(g, nome, 26, Color.Gold, 70, h - 205, "Yu Gothic UI");
        for (int i = 0; i * 24 < texto.Length; i++)
            Texto(g, texto.Substring(i * 24, Math.Min(24, texto.Length - i * 24)), 34, Color.White, 70, h - 160 + i * 52, "Yu Gothic UI");
    });

    /// <summary>Uma fala na parte de baixo e um texto fixo no alto, 1280x720.</summary>
    public static PixelBuffer Fala(string fala) => Desenhar(1280, 720, g =>
    {
        g.Clear(Color.FromArgb(18, 24, 38));
        Texto(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
        Texto(g, fala, 30, Color.White, 330, 600);
    });

    /// <summary>Cenarios "parado" e "animado" do --offline: 1920x1080, 3 textos fixos e 6 circulos que andam.</summary>
    public static PixelBuffer Largo(int deslocamento) => Desenhar(1920, 1080, g =>
    {
        g.Clear(Color.FromArgb(18, 24, 38));
        using var b = new SolidBrush(Color.FromArgb(60, 90, 140));
        if (deslocamento >= 0)
            for (int i = 0; i < 6; i++) g.FillEllipse(b, (deslocamento * 9 + i * 330) % 1900, 300 + i * 70, 60, 60);
        Texto(g, "Quest: find the lost sword", 28, Color.Gold, 40, 40);
        Texto(g, "Press E to open the door", 26, Color.White, 1400, 900);
        Texto(g, Legendas[0], 34, Color.White, 500, 940);
    });

    /// <summary>
    /// Jogo de mentira em 1920x1080 parecido com tests/FakeGame.cs: fundo com vaga-lumes
    /// que se mexem em toda a tela, 3 textos de menu e a caixa de dialogo digitada embaixo.
    /// </summary>
    public static PixelBuffer JogoDeMentira(int tique, string fala)
    {
        const int w = 1920, h = 1080;
        return Desenhar(w, h, g =>
        {
            g.Clear(Color.FromArgb(0x2B, 0x3A, 0x55));
            using var luz = new SolidBrush(Color.FromArgb(150, 0xF3, 0xE2, 0x9A));
            for (int i = 0; i < 14; i++)
                g.FillEllipse(luz, (i * 131 + tique * (1 + i % 3)) % w, 170 + i * 53 % 200 + (float)(12 * Math.Sin(tique / 9.0 + i)), 8, 8);
            Texto(g, "アイテム", 26, Color.White, 60, 50, "Yu Gothic UI");
            Texto(g, "装備を変更する", 26, Color.White, 60, 110, "Yu Gothic UI");
            Texto(g, "セーブする", 26, Color.White, w - 220, 50, "Yu Gothic UI");
            using var caixa = new SolidBrush(Color.FromArgb(0x17, 0x1F, 0x33));
            g.FillRectangle(caixa, 40, h - 210, w - 80, 170);
            Texto(g, fala, 32, Color.White, 70, h - 182, "Yu Gothic UI");
        });
    }

    /// <summary>Uma pagina de teste sobre fundo branco de 1280x720.</summary>
    private static PixelBuffer EmJanela(PixelBuffer pagina)
    {
        var quadro = new PixelBuffer(1280, 720);
        Array.Fill(quadro.Data, (byte)255);
        Util.Colar(pagina, quadro, 0, 0);
        return quadro;
    }

    /// <summary>
    /// Sequencias de quadros como as que o ciclo ao vivo ve. Um quadro repetido e uma pausa
    /// (a tela parada por alguns segundos, com o jogador lendo). Monitor e o tamanho com que
    /// o programa aquece; quando a area e menor, e uma janela num monitor maior.
    /// </summary>
    public static IEnumerable<(string Nome, RectI Monitor, RectI Area, List<PixelBuffer> Quadros)> Cenarios()
    {
        var hd = new RectI(0, 0, 1280, 720);
        var fullHd = new RectI(0, 0, 1920, 1080);

        // Uma letra por quadro no jogo; o ciclo real ve uma a cada 2 ou 3.
        var digitado = new List<PixelBuffer> { Dialogo("ユウタ", "") };
        foreach (var fala in Falas)
        {
            for (int n = 2; n <= fala.Length; n += 2) digitado.Add(Dialogo("ユウタ", fala[..n]));
            digitado.Add(digitado[^1]);
        }
        yield return ("fala digitada 1280x720", hd, hd, digitado);

        var legenda = new List<PixelBuffer>();
        foreach (var quadro in Enumerable.Range(0, 13).Select(Jogo)) { legenda.Add(quadro); legenda.Add(quadro); }
        yield return ("legenda trocando 1280x720", hd, hd, legenda);

        var paginas = TestPages.All().Select(p => EmJanela(p.Image)).ToList();
        var trocas = new List<PixelBuffer>();
        foreach (var quadro in Enumerable.Range(0, 16).Select(i => paginas[i % paginas.Count])) { trocas.Add(quadro); trocas.Add(quadro); }
        yield return ("troca de paginas 1280x720", hd, hd, trocas);

        yield return ("fala digitada em janela 1280x720, monitor 1920x1080", fullHd, hd, digitado);

        yield return ("fundo animado 1920x1080", fullHd, fullHd, Enumerable.Range(0, 60).Select(Largo).ToList());

        var jogo = new List<PixelBuffer>();
        int tique = 0;
        foreach (var fala in Falas.Take(2))
        {
            for (int n = 0; n <= fala.Length; n += 2) jogo.Add(JogoDeMentira(tique += 2, fala[..n]));
            // Fala parada, fundo andando.
            for (int k = 0; k < 6; k++) jogo.Add(JogoDeMentira(tique += 2, fala));
        }
        yield return ("jogo de mentira 1920x1080", fullHd, fullHd, jogo);
    }
}
