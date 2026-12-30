using System.Text.Json.Nodes;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>O que o programa aprende com as correcoes, o que nao pode entrar no caderno de treino, e os textos dos termos. O celular tem os mesmos testes (LessonsTest, AprenderTest).</summary>
internal static class LearningTests
{
    private static Lesson Pair(string original, string translation, string? right = null, string from = "en") => new(original, translation, right, from, "pt-BR");

    public static void Run()
    {
        Test("correcao: a mesma fala com outra pontuacao, outra quebra de linha ou em maiusculas", () =>
        {
            var set = new TermSet(Array.Empty<Term>(), new[] { new Correction("The king is dead.", "O rei morreu.", "pt-BR"), new Correction("YOU DID IT", "Você conseguiu", "pt-BR") });
            Equal("O rei morreu.", set.Corrected("The king is dead.", "pt-BR"));
            Equal("O rei morreu.", set.Corrected("The king\nis dead!", "pt-BR"));
            Equal("O REI MORREU.", set.Corrected("THE KING IS DEAD", "pt-BR"), "no quadrinho, em maiusculas");
            Equal("Você conseguiu", set.Corrected("YOU DID IT", "pt-BR"), "no mesmo texto, do jeito que a pessoa escreveu");
            Equal(null, set.Corrected("YOU DID IT?!", "pt-BR"), "a pergunta e outra fala");
            Equal(null, set.Corrected("The king is dead.", "es"), "outra lingua");
            Assert(Corrected.Key("I can do it") != Corrected.Key("I can't do it"), "um T a mais muda tudo");
            Equal("…", Corrected.Key("…"), "sem letras vale o proprio texto");
        });

        Test("caderno: o que parece dado pessoal fica de fora", () =>
        {
            foreach (var text in new[] { "Write to ana.souza@mail.com today", "Follow @joao_silva for more", "Call me: (11) 98765-4321", "CPF 123.456.789-09", "4111 1111 1111 1111",
                "See https://example.com/a", "store.example.com has it", "Your verification code is ready", "Password: hunter", "Order 7GH2K9QX1 shipped" })
                Assert(Personal.Inside(text), text);
            foreach (var text in new[] { "I NEVER SAID THAT!", "Chapter 128", "It was 1984, or maybe 1985.", "She paid 25,000 won for it.", "At 10:30 we leave.", "The hunters' guild gave him 3 days.", "Mr. Smith.Jones went home." })
                Assert(!Personal.Inside(text), text);
        });

        InFolder("caderno: um trecho por linha, sem repetir, e a fala que ainda cresce entra uma vez so", path =>
        {
            var book = new TrainingNotebook(path);
            book.Note(new[] { Pair("Where have", "Onde tem"), Pair("I never said that.", "Eu nunca disse isso.") });
            Assert(!File.Exists(path), "o que acabou de aparecer espera a leitura seguinte");
            book.Note(new[] { Pair("Where have you been?", "Onde você esteve?"), Pair("I NEVER SAID THAT!", "EU NUNCA DISSE ISSO!") });
            book.Note(new[] { Pair("Write to ana@mail.com", "Escreva para ana@mail.com"), Pair("Já está em português.", "Já está em português.", from: "pt"), Pair("120 / 300", "120 / 300"), Pair("The \"guild\"\nis closed.", "A \"guilda\"\nfechou.") });
            book.Flush();
            Equal("The \"guild\"\nis closed.|Where have you been?|I never said that.", string.Join("|", book.All.Select(l => l.Original)));
            book.Correct(Pair("I NEVER SAID THAT!", "EU NUNCA DISSE ISSO!", "EU NÃO DISSE NADA DISSO!"));
            book.Correct(Pair("My card is 4111 1111 1111 1111", "x", "O cartão é 4111 1111 1111 1111"));
            var lines = File.ReadAllLines(path).Select(l => JsonNode.Parse(l)!.AsObject()).ToList();
            Equal(3, lines.Count);
            Equal("c de o para t", string.Join(" ", lines.SelectMany(l => l.Select(p => p.Key)).Distinct().Order()), "nada alem do que os termos dizem");
            Equal("EU NÃO DISSE NADA DISSO!", (string)lines.Single(l => l.ContainsKey("c"))["c"]!);
            Assert(File.ReadAllText(path).Contains("NÃO"), "quem abre o arquivo consegue ler");
            Equal(string.Join("|", book.All), string.Join("|", new TrainingNotebook(path).All), "aberto de novo diz o mesmo");
            book.Uncorrect("I never said that", "pt-BR");
            Equal(2, book.Count, "desfeita, a correcao sai do caderno");
            Assert(book.Clear() && !File.Exists(path) && book.Count == 0, "apagar nao deixa nada");
        });

        InFolder("caderno: tem limite, e o mais antigo sai", path =>
        {
            var book = new TrainingNotebook(path);
            for (int i = 0; i < 28; i++) book.Note(Enumerable.Range(i * 400, 400).Select(n => Pair($"The hunter number {n} came home", $"O caçador número {n} voltou para casa")));
            book.Flush();
            Equal(TrainingNotebook.Limit, book.Count);
            Equal($"The hunter number {28 * 400 - 1} came home", book.All[0].Original);
            Assert(File.ReadLines(path).Count() <= TrainingNotebook.Limit * 2, "o arquivo nao cresce para sempre");
        });

        Test("termos: os textos estao inteiros e dizem a versao que o programa pergunta", () =>
        {
            foreach (var which in Enum.GetValues<Legal.Document>())
            {
                var parts = Legal.Read(which);
                Equal(Legal.Kind.Title, parts[0].Kind);
                Assert(parts[1].Text.StartsWith($"Versão {Legal.Version},"), parts[1].Text);
                Assert(parts.Count(p => p.Kind == Legal.Kind.Heading) > 6, "titulos");
                Assert(parts.All(p => !p.Text.Contains("**") && !p.Text.StartsWith('#') && !p.Text.Contains('`') && !p.Text.Contains("](")), "nenhuma marca sobrou no texto");
                Assert(parts.Any(p => p.Text.Contains(Legal.Contact["https://".Length..])), "o contato");
            }
            var part = Legal.Parse("- **Baixar um idioma:** o pedido vai").Single();
            Equal("Item Baixar um idioma:| o pedido vai True False", $"{part.Kind} {string.Join("|", part.Runs.Select(r => r.Text))} {part.Runs[0].Bold} {part.Runs[1].Bold}");
        });
    }

    private static void InFolder(string name, Action<string> test) => Test(name, () =>
    {
        var folder = Directory.CreateTempSubdirectory("tt-caderno-").FullName;
        try { test(Path.Combine(folder, "dentro", TrainingNotebook.FileName)); }
        finally { Directory.Delete(folder, true); }
    });
}
