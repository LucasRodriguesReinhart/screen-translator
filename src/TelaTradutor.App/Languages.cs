namespace TelaTradutor.App;

public sealed record LangOption(string Code, string Name)
{
    public override string ToString() => Name;

    public static readonly LangOption[] Targets =
    {
        new("pt-BR", "Português (Brasil)"), new("en", "Inglês"), new("es", "Espanhol"), new("ja", "Japonês"),
        new("zh-CN", "Chinês simplificado"), new("zh-TW", "Chinês tradicional"), new("ko", "Coreano"),
        new("fr", "Francês"), new("de", "Alemão"), new("ru", "Russo"), new("ar", "Árabe"), new("it", "Italiano"),
        new("nl", "Holandês"), new("pl", "Polonês"), new("tr", "Turco"), new("uk", "Ucraniano"),
        new("vi", "Vietnamita"), new("id", "Indonésio"), new("hi", "Híndi"),
    };

    /// <summary>Idiomas que os modelos de OCR conseguem ler (híndi não está incluído).</summary>
    public static readonly LangOption[] Sources = Targets
        .Where(t => t.Code != "hi")
        .Select(t => t.Code == "pt-BR" ? new LangOption("pt", "Português") : t)
        .Prepend(new LangOption("auto", "Detectar automaticamente"))
        .ToArray();
}
