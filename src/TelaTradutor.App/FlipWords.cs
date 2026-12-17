using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// Palavras soltas ao redor do botao. Quando a onda laranja passa por cima, cada uma
/// vira para o idioma de destino; ao desligar, voltam ao original.
/// </summary>
public sealed class FlipWords : Canvas
{
    // agua, livro, gato, noite, oi, amigo
    private static readonly Dictionary<string, string[]> Words = new()
    {
        ["pt"] = new[] { "água", "livro", "gato", "noite", "oi", "amigo" },
        ["en"] = new[] { "water", "book", "cat", "night", "hello", "friend" },
        ["es"] = new[] { "agua", "libro", "gato", "noche", "hola", "amigo" },
        ["fr"] = new[] { "eau", "livre", "chat", "nuit", "salut", "ami" },
        ["de"] = new[] { "Wasser", "Buch", "Katze", "Nacht", "hallo", "Freund" },
        ["it"] = new[] { "acqua", "libro", "gatto", "notte", "ciao", "amico" },
        ["ja"] = new[] { "水", "本", "猫", "夜", "やあ", "友" },
        ["zh"] = new[] { "水", "书", "猫", "夜", "你好", "朋友" },
        ["ko"] = new[] { "물", "책", "고양이", "밤", "안녕", "친구" },
        ["ru"] = new[] { "вода", "книга", "кот", "ночь", "привет", "друг" },
        ["uk"] = new[] { "вода", "книга", "кіт", "ніч", "привіт", "друг" },
        ["ar"] = new[] { "ماء", "كتاب", "قطة", "ليل", "مرحبا", "صديق" },
        ["nl"] = new[] { "water", "boek", "kat", "nacht", "hoi", "vriend" },
        ["pl"] = new[] { "woda", "książka", "kot", "noc", "cześć", "kolega" },
        ["tr"] = new[] { "su", "kitap", "kedi", "gece", "selam", "dost" },
        ["vi"] = new[] { "nước", "sách", "mèo", "đêm", "chào", "bạn" },
        ["id"] = new[] { "air", "buku", "kucing", "malam", "halo", "teman" },
        ["hi"] = new[] { "पानी", "किताब", "बिल्ली", "रात", "नमस्ते", "दोस्त" },
    };
    // Idioma em que cada palavra aparece antes de traduzir, com reserva caso seja o destino.
    private static readonly (string First, string Second)[] Origin =
    {
        ("ja", "en"), ("ru", "en"), ("ja", "en"), ("en", "ja"), ("ko", "en"), ("de", "fr"),
    };
    // Centro de cada palavra em relacao ao centro do botao, e tamanho da letra.
    private static readonly (double X, double Y, double Size)[] Places =
    {
        (-150, -72, 25), (-146, 62, 16), (148, -84, 24), (152, 6, 17), (140, 82, 18), (-158, -4, 15),
    };

    private readonly TextBlock[] _blocks = new TextBlock[Places.Length];
    private readonly ScaleTransform[] _flip = new ScaleTransform[Places.Length];
    private readonly TranslateTransform[] _drift = new TranslateTransform[Places.Length];
    private readonly bool[] _turned = new bool[Places.Length];
    private string _target = "pt";
    private bool _translated;

    public FlipWords()
    {
        IsHitTestVisible = false;
        for (int i = 0; i < Places.Length; i++)
        {
            _flip[i] = new ScaleTransform();
            _drift[i] = new TranslateTransform();
            _blocks[i] = new TextBlock
            {
                Width = 110, TextAlignment = TextAlignment.Center, FontSize = Places[i].Size, FontWeight = FontWeights.SemiBold,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new TransformGroup { Children = { _flip[i], _drift[i] } },
            };
            TextOptions.SetTextFormattingMode(_blocks[i], TextFormattingMode.Ideal);
            SetLeft(_blocks[i], Places[i].X - 55);
            SetTop(_blocks[i], Places[i].Y - Places[i].Size * 0.7);
            Children.Add(_blocks[i]);
        }
        SetTarget("pt-BR");
    }

    /// <summary>Cor unica das palavras (a janela a anima junto com o palco).</summary>
    public Brush Ink { set { foreach (var block in _blocks) block.Foreground = value; } }

    public void SetTarget(string language)
    {
        var code = language.Split('-')[0];
        _target = Words.ContainsKey(code) ? code : "en";
        for (int i = 0; i < _blocks.Length; i++) _blocks[i].Text = TextOf(i, _turned[i]);
    }

    private string TextOf(int i, bool translated)
    {
        var translation = Words[_target][i];
        if (translated) return translation;
        var (first, second) = Origin[i];
        return Words[first][i] != translation ? Words[first][i] : Words[second][i];
    }

    /// <param name="wave">Milissegundos que a onda leva para chegar a uma distancia do centro.</param>
    public void Turn(bool translated, Func<double, double> wave)
    {
        if (translated == _translated) return;
        _translated = translated;
        for (int i = 0; i < _blocks.Length; i++)
        {
            int n = i;
            double delay = wave(Math.Sqrt(Places[i].X * Places[i].X + Places[i].Y * Places[i].Y));
            Motion.To(_flip[n], ScaleTransform.ScaleYProperty, 0, 110, Motion.Leave, delay, done: () =>
            {
                _turned[n] = _translated;
                _blocks[n].Text = TextOf(n, _translated);
                Motion.To(_flip[n], ScaleTransform.ScaleYProperty, 1, 340, Motion.Pop, 0, 0);
            });
        }
    }

    /// <summary>Flutuacao lenta, so enquanto a janela esta em uso.</summary>
    public bool Lively
    {
        set
        {
            for (int i = 0; i < _drift.Length; i++)
                if (value && Motion.Enabled) Motion.Loop(_drift[i], TranslateTransform.YProperty, -3, 3, 2600 + i * 310, delay: -i * 700);
                else Motion.To(_drift[i], TranslateTransform.YProperty, 0, 500);
        }
    }
}
