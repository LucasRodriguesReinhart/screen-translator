using System.Globalization;
using System.Text;
using MotorBench;

// Bancada de velocidade do motor de leitura. Nao abre janelas nem captura a tela: tudo roda
// sobre imagens desenhadas em memoria e sobre as capturas de docs/evidencias.
//
// MotorBench <comando> [opcoes]
//   comparar --antes <pasta> [--rodadas 5] [--perfil accurate|fast] [--cpu] [--monitores 1280x720]
//       Duas compilacoes do Core lado a lado: carga do programa, OCR por passada em cada
//       sequencia de quadros e memoria no fim, com os lados alternados no mesmo periodo.
//       <pasta> e onde esta o TelaTradutor.Core.dll da outra compilacao (por exemplo
//       tests\TelaTradutor.Tests\bin\Release\net10.0-windows de outra copia do repositorio).
//   texto --antes <pasta> [--variantes accurate,fast,fast-cpu] [--so parte-do-nome]
//       O texto lido pelas duas compilacoes, linha por linha, em todas as imagens de teste.
//   ciclo --antes rotulo=pasta [--antes ...] [--rodadas 3] [--partes fala,parado,animado,cheio]
//       O ciclo ao vivo com tela e tradutor de mentira: do quadro a legenda e uso de CPU.
//   formato --modelo M --formatos a,b,c
//       Um formato de entrada na sessao comum x em sessao propria x em sessao de formato fixo.
//   copia --modelo M --formatos a,b,c
//       Copiar a saida do modelo x ler na memoria nativa.
//   memoria --sessoes "modelo:dyn|fix:formato[,formato];..." [--sessoes "..."]
//       Memoria que cada conjunto de sessoes segura (um processo por conjunto).
//   rotatividade --modelo M --passos fix:1x320,dyn:1x640,geral,...
//       Memoria do processo depois de cada passo: criar e descartar uma sessao de formato
//       fixo (fix) ou dinamica de um formato so (dyn), ou recriar a sessao geral.
// Formatos: no reconhecedor "lote x largura" (1x320); no detector "largura x altura" (1280x256).
// Opcoes gerais: --saida <pasta dos relatorios>, --modelos <pasta>, --evidencias <pasta>,
// --rapido (30% das repeticoes).
Console.OutputEncoding = new UTF8Encoding(false);
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string? Opcao(string nome) { int i = Array.IndexOf(args, nome); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
string[] Opcoes(string nome) => args.Select((a, i) => (a, i)).Where(x => x.a == nome && x.i + 1 < args.Length).Select(x => args[x.i + 1]).ToArray();
if (Opcao("--modelos") is { } modelos) Cfg.Modelos = modelos;
if (Opcao("--evidencias") is { } evidencias) Cfg.Evidencias = evidencias;
if (Opcao("--saida") is { } saida) Cfg.Saida = saida;
if (args.Contains("--rapido")) Cfg.Escala = 0.3;
string perfil = Opcao("--perfil") ?? "accurate";
bool cpu = args.Contains("--cpu");

switch (args.FirstOrDefault())
{
    case "comparar" when Opcao("--antes") is { } antes: Lados.Comparar(antes, int.Parse(Opcao("--rodadas") ?? "5"), perfil, cpu, Opcao("--monitores")?.Split(',')); break;
    case "texto" when Opcao("--antes") is { } antes: Texto.Comparar(antes, (Opcao("--variantes") ?? "accurate,fast,fast-cpu").Split(','), Opcao("--so")); break;
    case "ciclo": CicloVivo.Comparar(Opcoes("--antes"), int.Parse(Opcao("--rodadas") ?? "3"), Opcao("--partes") ?? "fala,parado,animado"); break;
    case "formato": Formatos.Rodar(Opcao("--modelo") ?? "PP-OCRv6_medium_rec", (Opcao("--formatos") ?? "8x160,1x320").Split(',')); break;
    case "copia": Formatos.Copia(Opcao("--modelo") ?? "PP-OCRv6_medium_rec", (Opcao("--formatos") ?? "1x320").Split(',')); break;
    case "memoria": Formatos.Memoria(Opcoes("--sessoes")); break;
    case "rotatividade": Formatos.Rotatividade(Opcao("--modelo") ?? "PP-OCRv6_medium_rec", (Opcao("--passos") ?? "fix:1x320,fix:1x640,fix:1x320,geral,geral").Split(',')); break;
    // Processos filhos dos comandos acima.
    case "lado": Lados.Lado(Opcao("--monitor")!, perfil, cpu, Opcao("--resultado")!); break;
    case "ciclo-lado": CicloVivo.Lado(Opcao("--resultado")!, Opcao("--partes")!.Split(',')); break;
    case "texto-lado": Texto.Lado(perfil, cpu, Opcao("--resultado")!, Opcao("--so")); break;
    case "sessoes": Formatos.Sessoes(args[1]); break;
    default: Console.WriteLine("uso: MotorBench <comparar|texto|ciclo|formato|copia|memoria|rotatividade> [opcoes] (ver o inicio de Program.cs)"); return 1;
}
return 0;
