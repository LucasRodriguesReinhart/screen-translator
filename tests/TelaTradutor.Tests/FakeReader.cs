using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Reading;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Tests;

/// <summary>Uma voz que nao faz barulho: diz o que recebeu e acaba quando o teste manda.</summary>
internal sealed class FakeVoice(params string[] languages) : IVoice
{
    public List<string> Said { get; } = new();
    public string? Language { get; private set; }
    public bool Busy { get; set; }
    public bool Choose(string language)
    {
        if (!languages.Contains(language)) return false;
        Language = language;
        return true;
    }

    public void Say(string text) { Said.Add(text); Busy = true; }
    public void Stop() => Busy = false;
    public void Dispose() { }
}

/// <summary>O resto do programa visto pelo Leitor, de mentira: traduz por uma tabela, com "PT " na frente do que nao esta nela.</summary>
internal sealed class FakeReader
{
    /// <summary>O comeco de "Alice's Adventures in Wonderland" (dominio publico), com uma traducao feita para os testes.</summary>
    public static readonly (string Original, string Translation)[] Alice =
    [
        ("CHAPTER I.", "CAPÍTULO I."),
        ("Down the Rabbit-Hole", "Pela toca do Coelho"),
        ("Alice was beginning to get very tired of sitting by her sister on the bank, and of having nothing to do: once or twice she had peeped into the book her sister was reading, but it had no pictures or conversations in it, “and what is the use of a book,” thought Alice “without pictures or conversations?”",
            "Alice começava a ficar muito cansada de estar sentada ao lado da irmã na beira do rio, sem ter nada para fazer: uma ou duas vezes tinha espiado o livro que a irmã lia, mas ele não tinha figuras nem conversas, “e de que serve um livro”, pensou Alice, “sem figuras nem conversas?”"),
        ("So she was considering in her own mind (as well as she could, for the hot day made her feel very sleepy and stupid), whether the pleasure of making a daisy-chain would be worth the trouble of getting up and picking the daisies, when suddenly a White Rabbit with pink eyes ran close by her.",
            "Então ela pensava consigo mesma (tão bem quanto podia, porque o dia quente a deixava sonolenta e lerda) se o prazer de fazer uma coroa de margaridas valia o trabalho de se levantar para colhê-las, quando de repente um Coelho Branco de olhos cor-de-rosa passou correndo bem perto dela."),
        ("There was nothing so very remarkable in that; nor did Alice think it so very much out of the way to hear the Rabbit say to itself, “Oh dear! Oh dear! I shall be late!”",
            "Não havia nada de tão extraordinário nisso; nem Alice achou tão fora do comum ouvir o Coelho dizer para si mesmo: “Ai, ai! Ai, ai! Vou chegar atrasado!”"),
        ("In another moment down went Alice after it, never once considering how in the world she was to get out again.",
            "No instante seguinte, lá se foi Alice atrás dele, sem pensar nem uma vez em como faria para sair de novo."),
        ("* * *", ""),
        ("The rabbit-hole went straight on like a tunnel for some way, and then dipped suddenly down, so suddenly that Alice had not a moment to think about stopping herself before she found herself falling down a very deep well.",
            "A toca seguia reta como um túnel por um trecho e depois descia de repente, tão de repente que Alice não teve um momento para pensar em parar antes de se ver caindo num poço muito fundo."),
    ];

    /// <summary>O livro acima, repetido em capitulos: grande o bastante para rolar e ter o que listar.</summary>
    public static string Text(int chapters = 12) => string.Join("\n\n", Enumerable.Range(1, chapters).SelectMany(c =>
        Alice.Select((line, i) => i == 0 ? $"CHAPTER {Roman[c - 1]}." : i == 1 && c > 1 ? $"Another door, number {c}" : line.Original)));

    private static readonly string[] Roman = ["I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV"];

    public List<string> Asked { get; } = new();
    public string Language { get; set; } = "en";
    public Exception? Fails { get; set; }
    /// <summary>Segura as respostas ate o teste soltar.</summary>
    public TaskCompletionSource? Holds { get; set; }
    public PackProgress? Coming { get; set; }
    public List<OcrLine> Page { get; set; } = new();
    public FakeVoice Voice { get; set; } = new("pt-BR", "en");
    public int Rests { get; private set; }

    public ReaderTools Tools => new(async (texts, source, target, ct) =>
    {
        if (Holds != null) await Holds.Task.WaitAsync(ct);
        if (Fails is { } problem) throw problem;
        Asked.AddRange(texts);
        return texts.Select(Translate).ToList();
    }, (_, _) => Language, (_, _) => Task.FromResult(Page), () => Coming, () => Rests++, () => Voice);

    private static string Translate(string text) => Alice.FirstOrDefault(line => line.Original == text).Translation is { } known ? known
        : text.StartsWith("CHAPTER ", StringComparison.Ordinal) ? "CAPÍTULO " + text[8..] : text.StartsWith("Another door, number ", StringComparison.Ordinal) ? "Outra porta, a de número " + text[21..] : "PT " + text;
}
