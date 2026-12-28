using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Texto so com ideogramas ("先生", "最高") nao diz se e japones ou chines, e com o idioma em
/// "automatico" o servico decide cada texto sozinho. No experimento com o Google ele errou o
/// idioma de 4 de 8 palavras japonesas so de kanji e traduziu as 4 errado ("先生" virou "senhores");
/// pedidas como japones, as 4 sairam certas e nenhum dos outros 37 textos enviados dos dois jeitos mudou.
/// Se a sessao vem mostrando hiragana, o jogo e japones, e esses textos sao pedidos como japones.
/// </summary>
public sealed class SessionLanguage
{
    /// <summary>
    /// Interruptor interno, ligado desde que o relatorio do experimento confirmou o ganho.
    /// Desligado, tudo volta a ser pedido em "automatico", como ate a 7.0. O idioma pedido faz
    /// parte da chave do cache, entao ligar ou desligar nao mistura as traducoes guardadas.
    /// </summary>
    public const bool Enabled = true;

    private const int Window = 48, Needed = 3;

    private readonly object _gate = new();
    private readonly Queue<(string Text, bool Japanese)> _recent = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private int _evidence;
    private bool _japanese;

    /// <summary>
    /// Duas letras de hiragana. Uma so nao basta, nem katakana: num jogo chines aparecem "の" de
    /// enfeite, "・" em nomes e ideogramas lidos como katakana parecido (力 e カ, 口 e ロ).
    /// </summary>
    private static bool ShowsJapanese(string text) => text.Count(c => c is >= '\u3041' and <= '\u3096') >= 2;

    /// <summary>Conta cada texto japones ou chines uma vez so, por mais ciclos que ele fique na tela.</summary>
    public void Observe(string text)
    {
        if (TextFilters.GuessLanguage(text) is not ("ja" or "zh")) return;
        lock (_gate)
        {
            if (!_seen.Add(text)) return;
            bool japanese = ShowsJapanese(text);
            _recent.Enqueue((text, japanese));
            if (japanese) _evidence++;
            if (_recent.Count > Window)
            {
                var old = _recent.Dequeue();
                _seen.Remove(old.Text);
                if (old.Japanese) _evidence--;
            }
            // Liga com tres textos; so desliga quando nenhum dos ultimos tem hiragana. Entre uma
            // coisa e outra fica como esta: uma lista longa de itens so de kanji nao faz a sessao
            // ir e voltar, o que daria duas traducoes para a mesma palavra.
            if (_evidence >= Needed) _japanese = true;
            else if (_evidence == 0) _japanese = false;
        }
    }

    /// <summary>"ja" para texto sem kana e com mais ideogramas que letras, numa sessao japonesa; senao null (o servico detecta).</summary>
    public string? SourceFor(string text)
    {
        if (TextFilters.GuessLanguage(text) != "zh") return null;
        lock (_gate) return _japanese ? "ja" : null;
    }
}
