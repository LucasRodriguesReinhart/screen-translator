namespace TelaTradutor.App;

public sealed record LangOption(string Code, string Name)
{
    public override string ToString() => Name;

    /// <summary>Nome curto, para o estado no pe ("japonês para português"): sem o pais entre parenteses.</summary>
    public string Short => Name.Split(" (")[0];

    /// <summary>O nome curto de um codigo ("pt" vale "pt-BR"); de um que o programa nao conhece, o proprio codigo.</summary>
    public static string NameOf(string code) => (Targets.FirstOrDefault(t => t.Code == code) ?? Targets.FirstOrDefault(t => t.Code.Split('-')[0] == code.Split('-')[0]))?.Short ?? code;

    public static readonly LangOption[] Targets =
    {
        new("pt-BR", "Português (Brasil)"), new("en", "Inglês"), new("es", "Espanhol"), new("ja", "Japonês"),
        new("zh-CN", "Chinês simplificado"), new("zh-TW", "Chinês tradicional"), new("ko", "Coreano"),
        new("fr", "Francês"), new("de", "Alemão"), new("ru", "Russo"), new("ar", "Árabe"), new("it", "Italiano"),
        new("nl", "Holandês"), new("pl", "Polonês"), new("tr", "Turco"), new("uk", "Ucraniano"),
        new("vi", "Vietnamita"), new("id", "Indonésio"), new("hi", "Híndi"),
    };

    /// <summary>As linguas de jogo mais lidas vem antes das outras na lista de origem.</summary>
    private static readonly string[] First = { "ja", "en", "zh-CN", "zh-TW", "ko" };

    /// <summary>Idiomas que os modelos de OCR conseguem ler (híndi não está incluído).</summary>
    public static readonly LangOption[] Sources = Targets
        .Where(t => t.Code != "hi")
        .Select(t => t.Code == "pt-BR" ? new LangOption("pt", "Português") : t)
        .OrderBy(t => Array.IndexOf(First, t.Code) is var at and >= 0 ? at : First.Length)
        .Prepend(new LangOption("auto", "Detectar idioma"))
        .ToArray();
}
