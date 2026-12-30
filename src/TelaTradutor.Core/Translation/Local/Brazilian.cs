using System.Globalization;
using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Os modelos aprenderam com o portugues dos dois lados do Atlantico, e a resposta mistura "voce fez" com "fizeste". Para
/// quem escolheu o do Brasil, as formas de Portugal perdem pontos na hora de escolher a palavra, e o que ainda passar e
/// trocado pela forma daqui.
/// </summary>
internal sealed partial class Brazilian : Accent
{
    public static readonly Brazilian Instance = new();

    public override string Subject => "você";

    /// <summary>Quanto a palavra perde: o bastante para "voce" ganhar de "tu", sem inventar outra frase.</summary>
    private const float Loss = 4f;

    /// <summary>Formas de "tu" e palavras de Portugal que o vocabulario tem inteiras.</summary>
    private static readonly HashSet<string> Avoided = new(StringComparer.OrdinalIgnoreCase)
    {
        "tu", "ti", "teu", "tua", "teus", "tuas", "contigo", "és", "tens", "estás", "podes", "queres", "vais", "sabes", "fazes", "deves", "vês", "dizes", "achas",
        "precisas", "gostas", "pensas", "consegues", "foste", "fizeste", "disseste", "viste", "tiveste", "estiveste", "eras", "tinhas", "estavas",
        "vós", "vosso", "vossa", "vossos", "vossas", "convosco", "connosco",
        "facto", "factos", "equipa", "equipas", "telemóvel", "telemóveis", "autocarro", "comboio", "comboios", "ecrã", "ecrãs", "ficheiro", "ficheiros", "utilizador", "utilizadores",
        "registo", "registos", "registar", "rapariga", "raparigas", "miúdo", "miúdos", "miúda", "controlo", "planear", "partilhar", "partilha", "contacto", "contactos",
        "acção", "actual", "projecto", "direcção", "óptimo", "eléctrico",
    };

    public override float Cost(string piece) => piece.Length < 2 || piece[0] != '\u2581' ? 0
        : Avoided.Contains(piece[1..]) ? Loss
        // "te" tambem se usa aqui ("eu te amo"), mas puxa o resto da frase para o "tu" ("nao te preocupes").
        : piece.Equals("\u2581te", StringComparison.OrdinalIgnoreCase) ? Loss / 2 : 0;

    /// <summary>"comeste", "traiste", "contaste": o passado do "tu".</summary>
    [GeneratedRegex(@"^\p{L}{2,}(?:a|e|i|í)stes?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Past();

    /// <summary>As outras palavras que acabam assim.</summary>
    private static readonly HashSet<string> NotPast = new(StringComparer.OrdinalIgnoreCase)
    {
        "deste", "neste", "leste", "oeste", "nordeste", "sudeste", "noroeste", "sudoeste", "faroeste", "teste", "peste", "veste", "agreste", "celeste", "budapeste", "triste", "existe", "coexiste",
        "insiste", "consiste", "resiste", "persiste", "desiste", "assiste", "subsiste", "reveste", "contraste", "desgaste", "haste", "traste", "campestre", "alpiste", "chiste", "riste", "despiste",
        "preste", "empreste", "conteste", "proteste", "ateste", "manifeste", "gaste", "afaste", "arraste", "baste", "desgaste", "deteste", "infeste", "moleste", "liste", "aliste", "conquiste", "reste",
        "destes", "nestes", "testes", "pestes", "vestes", "celestes", "tristes", "contrastes", "desgastes", "hastes", "trastes", "prestes", "registe", "visite", "agrestes", "cipreste", "ciprestes",
    };

    /// <summary>Outros tempos do "tu", das palavras mais usadas: a terminacao sozinha tambem e de plural ("precisas", "eras").</summary>
    private static readonly HashSet<string> Present = new(StringComparer.OrdinalIgnoreCase)
    {
        "és", "estás", "tens", "podes", "queres", "vais", "sabes", "fazes", "deves", "vês", "dizes", "achas", "gostas", "pensas", "consegues", "lembras", "acreditas", "entendes", "percebes", "conheces",
        "vens", "dás", "ouves", "falas", "andas", "ficas", "chamas-te", "chegas", "vives", "moras", "olhas", "sentes", "esperas", "tentas", "morres", "comes", "bebes", "lês", "escreves", "trazes", "pões",
        "devias", "podias", "querias", "sabias", "tinhas", "estavas", "farias", "serias", "irias", "terias", "estarias", "gostarias", "deverias", "poderias", "ias",
        "serás", "terás", "irás", "farás", "poderás", "verás", "estarás", "dirás", "saberás", "morrerás", "deverás", "conseguirás",
        "fores", "tiveres", "quiseres", "puderes", "fizeres", "estiveres", "vieres", "disseres", "souberes", "vires", "sejas", "estejas", "tenhas", "possas", "queiras", "saibas", "faças", "vás", "digas", "deixes", "preocupes",
    };

    private static string Letters(string word)
    {
        int start = 0, end = word.Length;
        while (start < end && !char.IsLetter(word[start])) start++;
        while (end > start && !char.IsLetter(word[end - 1])) end--;
        return word[start..end];
    }

    public override Fault Judge(string word, string before)
    {
        word = Letters(word);
        before = Letters(before);
        int hyphen = word.IndexOf('-');
        var verb = hyphen > 0 ? word[..hyphen] : word;
        // Depois de "me" ou "te" so vem verbo: "nunca me derrotas", "o livro que me deste".
        if (before.Equals("me", StringComparison.OrdinalIgnoreCase) || before.Equals("te", StringComparison.OrdinalIgnoreCase))
        {
            if (verb.Length > 3 && (verb.EndsWith("as", StringComparison.OrdinalIgnoreCase) || verb.EndsWith("es", StringComparison.OrdinalIgnoreCase) || verb.EndsWith("este", StringComparison.OrdinalIgnoreCase))) return Fault.Person;
        }
        return Present.Contains(verb) || Past().IsMatch(verb) && !NotPast.Contains(verb) ? Fault.Person : Fault.None;
    }

    private static readonly HashSet<string> Between = new(StringComparer.OrdinalIgnoreCase)
    {
        "já", "não", "nunca", "ainda", "sempre", "também", "só", "me", "te", "se", "nos", "o", "a", "os", "as", "lhe", "lhes", "lo", "la", "mal", "quase", "realmente", "nem",
    };

    public override bool ComesAfterSubject(string word) => Between.Contains(Letters(word));

    private static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["connosco"] = "conosco", ["facto"] = "fato", ["factos"] = "fatos", ["equipa"] = "equipe", ["equipas"] = "equipes",
        ["telemóvel"] = "celular", ["telemóveis"] = "celulares", ["autocarro"] = "ônibus", ["autocarros"] = "ônibus", ["comboio"] = "trem", ["comboios"] = "trens",
        ["ecrã"] = "tela", ["ecrãs"] = "telas", ["ficheiro"] = "arquivo", ["ficheiros"] = "arquivos", ["utilizador"] = "usuário", ["utilizadores"] = "usuários",
        ["registo"] = "registro", ["registos"] = "registros", ["registar"] = "registrar", ["registado"] = "registrado", ["registada"] = "registrada",
        ["rapariga"] = "garota", ["raparigas"] = "garotas", ["miúdo"] = "garoto", ["miúdos"] = "garotos", ["miúda"] = "garota", ["miúdas"] = "garotas",
        ["controlo"] = "controle", ["controlos"] = "controles", ["planear"] = "planejar", ["planeado"] = "planejado", ["planeada"] = "planejada", ["planeamento"] = "planejamento",
        ["partilhar"] = "compartilhar", ["partilhe"] = "compartilhe", ["partilhado"] = "compartilhado", ["partilhada"] = "compartilhada",
        ["contacto"] = "contato", ["contactos"] = "contatos", ["contactar"] = "contatar", ["contacte"] = "contate",
        ["descarregar"] = "baixar", ["pequeno-almoço"] = "café da manhã", ["frigorífico"] = "geladeira", ["autoclismo"] = "descarga", ["chávena"] = "xícara",
        ["desporto"] = "esporte", ["desportos"] = "esportes", ["desportivo"] = "esportivo", ["desportiva"] = "esportiva", ["ténis"] = "tênis", ["bebé"] = "bebê", ["bebés"] = "bebês",
        ["dezasseis"] = "dezesseis", ["dezassete"] = "dezessete", ["dezanove"] = "dezenove", ["catorze"] = "quatorze", ["quilómetro"] = "quilômetro", ["quilómetros"] = "quilômetros",
        ["quotidiano"] = "cotidiano", ["electrónico"] = "eletrônico", ["acção"] = "ação", ["acções"] = "ações", ["actual"] = "atual", ["projecto"] = "projeto", ["direcção"] = "direção",
        ["óptimo"] = "ótimo", ["óptima"] = "ótima", ["eléctrico"] = "elétrico", ["subtil"] = "sutil", ["húmido"] = "úmido", ["maquilhagem"] = "maquiagem", ["camião"] = "caminhão",
        ["camiões"] = "caminhões", ["gelado de"] = "sorvete de", ["casa de banho"] = "banheiro", ["portagem"] = "pedágio", ["ementa"] = "cardápio", ["gajo"] = "cara", ["gajos"] = "caras",
        ["prémio"] = "prêmio", ["prémios"] = "prêmios", ["fenómeno"] = "fenômeno", ["fenómenos"] = "fenômenos", ["abdómen"] = "abdômen", ["matrimónio"] = "matrimônio", ["património"] = "patrimônio",
        ["demónio"] = "demônio", ["demónios"] = "demônios", ["polícia judiciária"] = "polícia federal", ["bónus"] = "bônus", ["sénior"] = "sênior", ["júnior"] = "júnior",
        ["cala-te"] = "cale a boca", ["lembra-te"] = "lembre-se", ["senta-te"] = "sente-se", ["levanta-te"] = "levante-se", ["acalma-te"] = "acalme-se", ["despacha-te"] = "ande logo",
        ["apressa-te"] = "apresse-se", ["prepara-te"] = "prepare-se", ["mexe-te"] = "mexa-se", ["diverte-te"] = "divirta-se", ["afasta-te"] = "afaste-se", ["rende-te"] = "renda-se", ["cuida-te"] = "cuide-se",
        ["estás"] = "está", ["fizeste"] = "você fez", ["foste"] = "você foi", ["disseste"] = "você disse", ["tiveste"] = "você teve", ["estiveste"] = "você esteve", ["és"] = "você é",
        ["tens"] = "você tem", ["podes"] = "você pode", ["queres"] = "você quer", ["vais"] = "você vai", ["sabes"] = "você sabe", ["fazes"] = "você faz",
    };

    /// <summary>"-ónico", "-émico"...: antes de m e n o Brasil fecha a vogal.</summary>
    [GeneratedRegex(@"(?<=\p{L})(ó|é)(?=(?:mi|ni)(?:c[oa]s?|cas?mente|o|a|os|as)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Open();

    /// <summary>"esta a fazer" -> "esta fazendo". So depois de "estar": "comecou a fazer" e igual nos dois lugares.</summary>
    [GeneratedRegex(@"\b(estou|está|estás|estamos|estão|estava|estavam|estávamos|esteve|estiveram|estive|estar|estaria|estariam|estará|estarão|esteja|estejam|estivesse|estivessem|estiver|estiverem)( não| ainda| sempre| só| já| apenas| agora| também)? a ([\p{L}]+)(ar|er|ir|or|ôr)(-se|-me|-lo|-la|-los|-las|-lhe|-nos)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Doing();

    /// <summary>"vou-te mostrar" -> "vou te mostrar": o pronome fica junto do segundo verbo.</summary>
    [GeneratedRegex(@"\b(vou|vai|vamos|vão|ia|iam|quero|quer|queremos|querem|queria|queriam|posso|pode|podemos|podem|podia|podiam|poderia|poderiam|devo|deve|devemos|devem|devia|deveria|deveriam|tento|tentou|tentei|estou|está|estamos|estão|estava|estavam|venho|veio|vim)-(me|te|se|lhe|lhes|nos)(?= \p{L}+(?:ar|er|ir|or|ôr|ndo)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Helped();

    /// <summary>
    /// "o meu pai deu-me" -> "o meu pai me deu". No comeco da frase o portugues escrito mantem ("Chama-me"), menos com "te":
    /// "Amo-te", "Procurei-te".
    /// </summary>
    [GeneratedRegex(@"(?<=(?<before>[\p{L}]+) )(?<verb>[\p{L}]{2,})-(?<who>me|te|se|lhe|lhes|nos)\b|(?<![\p{L}\-])(?<verb>[\p{L}]+(?:o|i|u|am|em|ia|ava|amos|emos|imos))-(?<who>te)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex After();

    /// <summary>Depois destas a frase recomeca, e o pronome fica onde esta.</summary>
    private static readonly HashSet<string> Restart = new(StringComparer.OrdinalIgnoreCase) { "e", "ou", "mas", "então", "depois", "agora", "hoje", "portanto", "assim", "por", "favor" };

    private static readonly Dictionary<string, string> Phrases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["save"] = "Salvar", ["save game"] = "Salvar jogo", ["load"] = "Carregar", ["load game"] = "Carregar jogo", ["new game"] = "Novo jogo", ["continue"] = "Continuar", ["resume"] = "Continuar",
        ["start"] = "Começar", ["start game"] = "Começar o jogo", ["restart"] = "Recomeçar", ["retry"] = "Tentar de novo", ["try again"] = "Tentar de novo", ["quit"] = "Sair", ["exit"] = "Sair", ["quit game"] = "Sair do jogo",
        ["no entry"] = "Entrada proibida", ["no smoking"] = "Proibido fumar", ["keep out"] = "Não entre", ["danger"] = "Perigo", ["warning"] = "Aviso", ["caution"] = "Cuidado", ["watch out"] = "Cuidado", ["look out"] = "Cuidado",
        ["closed"] = "Fechado", ["sold out"] = "Esgotado", ["for sale"] = "À venda", ["do not disturb"] = "Não perturbe", ["prologue"] = "Prólogo", ["epilogue"] = "Epílogo", ["introduction"] = "Introdução",
        ["oh my god"] = "Meu Deus", ["leave me alone"] = "Me deixe em paz", ["hurry up"] = "Depressa", ["of course"] = "Claro", ["no way"] = "De jeito nenhum",
        ["back"] = "Voltar", ["next"] = "Próximo", ["previous"] = "Anterior", ["skip"] = "Pular", ["close"] = "Fechar", ["cancel"] = "Cancelar", ["confirm"] = "Confirmar", ["yes"] = "Sim", ["no"] = "Não", ["ok"] = "OK",
        ["settings"] = "Configurações", ["options"] = "Opções", ["help"] = "Ajuda", ["about"] = "Sobre", ["home"] = "Início", ["search"] = "Buscar", ["share"] = "Compartilhar", ["delete"] = "Excluir", ["edit"] = "Editar", ["send"] = "Enviar",
        ["sign in"] = "Entrar", ["log in"] = "Entrar", ["login"] = "Entrar", ["sign up"] = "Criar conta", ["log out"] = "Sair", ["sign out"] = "Sair", ["download"] = "Baixar", ["read more"] = "Leia mais", ["learn more"] = "Saiba mais", ["loading"] = "Carregando",
        ["level up"] = "Subiu de nível", ["game over"] = "Fim de jogo", ["you died"] = "Você morreu", ["you win"] = "Você venceu", ["you lose"] = "Você perdeu", ["victory"] = "Vitória", ["defeat"] = "Derrota", ["paused"] = "Pausado", ["pause"] = "Pausa",
        ["inventory"] = "Inventário", ["equipment"] = "Equipamento", ["equip"] = "Equipar", ["quest"] = "Missão", ["quests"] = "Missões", ["skills"] = "Habilidades", ["items"] = "Itens", ["map"] = "Mapa", ["use"] = "Usar", ["attack"] = "Atacar", ["defend"] = "Defender",
        ["buy"] = "Comprar", ["sell"] = "Vender", ["shop"] = "Loja", ["do you want to save"] = "Deseja salvar", ["would you like to save"] = "Deseja salvar", ["save progress"] = "Salvar progresso", ["press start"] = "Aperte Start",
        ["press any key"] = "Aperte qualquer tecla", ["press any key to continue"] = "Aperte qualquer tecla para continuar", ["press any button"] = "Aperte qualquer botão",
        ["the end"] = "Fim", ["to be continued"] = "Continua", ["chapter"] = "Capítulo", ["contents"] = "Sumário", ["table of contents"] = "Sumário", ["foreword"] = "Prefácio", ["acknowledgments"] = "Agradecimentos", ["next chapter"] = "Próximo capítulo", ["previous chapter"] = "Capítulo anterior",
        ["shut up"] = "Cale a boca", ["thank you"] = "Obrigado", ["thanks"] = "Obrigado", ["sorry"] = "Desculpe", ["hello"] = "Olá", ["hi"] = "Oi", ["goodbye"] = "Adeus", ["bye"] = "Tchau", ["good morning"] = "Bom dia", ["good night"] = "Boa noite", ["wait"] = "Espere", ["stop"] = "Pare", ["run"] = "Corra", ["damn it"] = "Droga", ["damn"] = "Droga",
    };

    public override string? Phrase(string english)
    {
        int end = english.Length;
        while (end > 0 && !char.IsLetterOrDigit(english[end - 1])) end--;
        return Phrases.TryGetValue(english[..end].Trim(), out var phrase) ? phrase + english[end..] : null;
    }

    private static readonly Regex Known = new(@"(?<![\p{L}-])(?:" + string.Join('|', Words.Keys.OrderByDescending(w => w.Length).Select(Regex.Escape)) + @")(?![\p{L}-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>"Porque nao me ligou?" -> "Por que": aqui a pergunta se escreve separado.</summary>
    [GeneratedRegex(@"(?<=^|[.!?…]\s+|[""“‘(¿-]\s*|\b(?:e|mas|então),?\s+)(P|p)orque\b(?=[^.!?…]*\?)|(?<=^|[.!?…]\s+|[""“‘(-]\s*)PORQUE\b(?=[^.!?…]*\?)", RegexOptions.CultureInvariant)]
    private static partial Regex Why();

    /// <summary>"letter" que nao fala de escrita e a do correio, e o tradutor as vezes escolhe a do alfabeto ("Onde esta a letra?").</summary>
    [GeneratedRegex(@"\bletters?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Mail();

    /// <summary>Com uma destas na frase, vale a escolha do tradutor.</summary>
    [GeneratedRegex(@"\b(?:alphabet|capitals?|uppercase|lowercase|small|block|big|huge|tall|first|last|initials?|spell\w*|words?|lyrics?|fonts?|print\w*|typ(?:e|ed|es|ing)|characters?|vowels?|consonants?|handwriting|numbers?|digits?|passwords?|codes?|names?|symbols?|carved|engraved|gold|golden|neon|signs?)\b|(?-i:etters? [""“'‘]?[A-HJ-Z]\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Writing();

    [GeneratedRegex(@"\bletra(s?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Letra();

    public override string Fix(string text, string english = "")
    {
        if (Mail().IsMatch(english) && !Writing().IsMatch(english)) text = Letra().Replace(text, m => Cased(m.Value, "carta" + m.Groups[1].Value.ToLowerInvariant()));
        text = Why().Replace(text, m => m.Value == "PORQUE" ? "POR QUE" : m.Value[0] + "or que");
        text = Known.Replace(text, m => Cased(m.Value, Words[m.Value]));
        text = Open().Replace(text, m => m.Value switch { "ó" => "ô", "é" => "ê", "Ó" => "Ô", _ => "Ê" });
        text = Doing().Replace(text, m =>
        {
            var (verb, end) = (m.Groups[3].Value, m.Groups[4].Value.ToLowerInvariant());
            var gerund = end[0] switch { 'a' => "ando", 'e' => "endo", 'i' => "indo", _ => "ondo" };
            var pronoun = m.Groups[5].Value;
            // "a ve-lo" ja perdeu o r e nao casa; "a chamar-se" vira "se chamando".
            var before = pronoun is "-se" or "-me" or "-lhe" or "-nos" ? pronoun[1..] + " " : "";
            return m.Groups[1].Value + m.Groups[2].Value + " " + before + verb + (char.IsUpper(verb[^1]) ? gerund.ToUpperInvariant() : gerund) + (before.Length > 0 ? "" : pronoun);
        });
        text = Helped().Replace(text, "$1 $2");
        return After().Replace(text, m =>
        {
            if (Restart.Contains(m.Groups["before"].Value)) return m.Value;
            var (verb, who) = (m.Groups["verb"].Value, m.Groups["who"].Value);
            bool title = char.IsUpper(verb[0]) && !(verb.Length > 1 && char.IsUpper(verb[1]));
            return title ? char.ToUpper(who[0], CultureInfo.InvariantCulture) + who[1..] + " " + char.ToLower(verb[0], CultureInfo.InvariantCulture) + verb[1..] : who + " " + verb;
        });
    }

    private static string Cased(string old, string text) =>
        old.Length > 1 && old.All(c => !char.IsLower(c)) ? text.ToUpper(CultureInfo.InvariantCulture)
        : char.IsUpper(old[0]) ? char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..] : text;
}
