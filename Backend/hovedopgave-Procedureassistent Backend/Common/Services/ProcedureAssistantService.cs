using System.Text;
using Common.Authentication;
using Common.Models;
using Common.Providers;
using Microsoft.Extensions.Logging;

namespace Common.Services;

internal class ProcedureAssistantService
{
    private const string NotFoundAnswer = "Det ved jeg ikke. Jeg kan ikke finde svaret i virksomhedens procedurer.";
    private const string SourcesPrefix = "Kilder:";
    private const int MaxHistoryTurns = 6;

    // Demo-tilstand: dokumenter, som en medarbejder ikke har adgang til
    private static readonly string[] ManagerOnlyDocuments = { "Lederhåndbog" };

    private readonly ILogger _logger;
    private readonly OpenAIProvider _openAIProvider;
    private readonly SearchProvider _searchProvider;
    private readonly GraphProvider _graphProvider;

    public ProcedureAssistantService(ILogger logger)
    {
        _logger = logger;
        _openAIProvider = new OpenAIProvider();
        _searchProvider = new SearchProvider();
        _graphProvider = new GraphProvider();
    }

    // Besvarer et spørgsmål
    internal async Task<AskResponse> AskAsync(string question, List<ChatTurn>? history, string? userToken, string? viewAs)
    {
        List<ChatTurn> recentHistory = (history ?? new List<ChatTurn>())
            .Where(t => !string.IsNullOrWhiteSpace(t.Text))
            .TakeLast(MaxHistoryTurns)
            .ToList();

        string? previousQuestion = recentHistory.LastOrDefault(t => t.Role == "user")?.Text;
        string searchQuery = previousQuestion is null ? question : $"{previousQuestion} {question}";

        List<ProcedureDocument> chunks = await _searchProvider.SearchAsync(searchQuery);
        chunks = await RemoveDocumentsWithoutAccessAsync(chunks, userToken);
        // Demo-tilstand: viser, hvad en medarbejder uden adgang til lederdokumenter får. Kan kun fjerne dokumenter, aldrig give adgang
        if (string.Equals(viewAs, "medarbejder", StringComparison.OrdinalIgnoreCase))
        {
            chunks = RemoveManagerDocuments(chunks);
        }
        _logger.LogInformation("Søgningen fandt {Count} tekststykker fra: {Names}",
            chunks.Count, string.Join(", ", chunks.Select(c => c.Name).Distinct()));

        if (chunks.Count == 0)
        {
            return new AskResponse { Answer = NotFoundAnswer, Sources = new List<Source>() };
        }

        string documentText = string.Join("\n\n", chunks.Select(c =>
            $"Dokument: {c.Name}\n---\n{c.Text}\n---"));

        string systemPrompt =
            "Du er en procedureassistent for virksomheden. " +
            "Svar kun ud fra uddragene fra dokumenterne nedenfor, og brug aldrig din egen generelle viden. " +
            $"Hvis svaret ikke står i uddragene, så svar præcis: \"{NotFoundAnswer}\" " +
            "Svar kort og præcist, og svar altid på dansk. " +
            "Hvis flere dokumenter siger noget forskelligt om det samme, så brug det nyeste ud fra version og dato i dokumentnavnet, " +
            "og nævn kort, at der findes en ældre version. " +
            $"Når du har fundet svaret, så slut med en linje, der starter med \"{SourcesPrefix}\" " +
            "efterfulgt af navnene på de dokumenter, dit svar bygger på, adskilt med semikolon. " +
            "Skriv aldrig et dokument i kildelinjen, som du kun nævner som forældet.\n\n" +
            documentText;

        _logger.LogInformation("Sender spørgsmål til modellen med {Count} tidligere beskeder: {Question}",
            recentHistory.Count, question);

        var modelAnswer = await _openAIProvider.GetAnswerAsync(systemPrompt, recentHistory, question);
        string reply = modelAnswer.Text;

        _logger.LogInformation("Svar modtaget fra modellen {Model} ({InputTokens} input-tokens, {OutputTokens} output-tokens).",
            modelAnswer.Model, modelAnswer.InputTokens, modelAnswer.OutputTokens);

        (string answer, List<string> usedNames) = SplitSources(reply);
        _logger.LogInformation("Kildelinje fra modellen: {Names}", usedNames.Count > 0 ? string.Join("; ", usedNames) : "(ingen)");

        bool notFound = answer.StartsWith("Det ved jeg ikke");
        List<Source> sources = notFound
            ? new List<Source>()
            : chunks
                .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .Where(group => usedNames.Any(name => SameDocument(name, group.Key)))
                .Select(group => new Source
                {
                    Title = group.Key,
                    Url = group.Select(c => c.Url).FirstOrDefault(url => !string.IsNullOrEmpty(url))
                })
                .ToList();

        foreach (Source source in sources)
        {
            try
            {
                source.Url = await _graphProvider.GetWebUrlAsync(source.Title);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Kunne ikke finde link til {Title}", source.Title);
            }
        }

        return new AskResponse { Answer = answer, Sources = sources };
    }

    // Fjerner dokumenter uden adgang
    private async Task<List<ProcedureDocument>> RemoveDocumentsWithoutAccessAsync(List<ProcedureDocument> chunks, string? userToken)
    {
        if (userToken is null)
        {
            _logger.LogWarning("Intet brugertoken, så adgang bliver ikke tjekket (kun lokal udvikling).");
            return chunks;
        }

        string graphToken = await Authenticator.GetUserGraphTokenAsync(userToken);
        string[] names = chunks.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        bool[] access = await Task.WhenAll(names.Select(name => _graphProvider.UserHasAccessAsync(name, graphToken)));

        var allowed = new HashSet<string>(names.Where((name, i) => access[i]), StringComparer.OrdinalIgnoreCase);
        foreach (string name in names.Where(name => !allowed.Contains(name)))
        {
            _logger.LogInformation("Brugeren har ikke adgang til {Name}", name);
        }

        return chunks.Where(c => allowed.Contains(c.Name)).ToList();
    }

    // Demo: fjerner lederdokumenter
    private List<ProcedureDocument> RemoveManagerDocuments(List<ProcedureDocument> chunks)
    {
        foreach (string name in chunks.Select(c => c.Name).Distinct()
                     .Where(name => ManagerOnlyDocuments.Any(d => name.Normalize(NormalizationForm.FormC).Contains(d, StringComparison.OrdinalIgnoreCase))))
        {
            _logger.LogInformation("Demo: medarbejderen har ikke adgang til {Name}", name);
        }

        return chunks
            .Where(c => !ManagerOnlyDocuments.Any(d => c.Name.Normalize(NormalizationForm.FormC).Contains(d, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    // Adskiller svar og kilder
    // Sammenligner dokumentnavne uden .docx og uden forskel på store og små bogstaver
    private static bool SameDocument(string nameFromModel, string fileName)
    {
        static string Normalize(string name)
        {
            // Samme form for æ, ø og å (Unicode NFC), så navnene kan sammenlignes
            name = name.Trim().Normalize(NormalizationForm.FormC);
            // Fjerner .docx, også når modellen skriver noget efter, fx "Ferie og fravær.docx (Version 2.0)"
            return name.Replace(".docx", "", StringComparison.OrdinalIgnoreCase).Trim();
        }
        string model = Normalize(nameFromModel);
        string file = Normalize(fileName);
        return string.Equals(model, file, StringComparison.OrdinalIgnoreCase)
            || model.StartsWith(file + " (", StringComparison.OrdinalIgnoreCase);
    }

    private static (string Answer, List<string> Names) SplitSources(string reply)
    {
        List<string> lines = reply.Trim().Split('\n').ToList();

        // Tåler fed skrift (**Kilder:**) og ental (Kilde:), som nogle modeller skriver
        static string Clean(string line) => line.Replace("*", "").Trim();
        static bool IsSourceLine(string line) =>
            Clean(line).StartsWith(SourcesPrefix, StringComparison.OrdinalIgnoreCase) ||
            Clean(line).StartsWith("Kilde:", StringComparison.OrdinalIgnoreCase);

        int index = lines.FindLastIndex(IsSourceLine);

        if (index < 0)
        {
            return (reply.Trim(), new List<string>());
        }

        string sourceLine = Clean(lines[index]);
        List<string> names = sourceLine[(sourceLine.IndexOf(':') + 1)..]
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        string answer = string.Join('\n', lines.Take(index)).Trim();
        return (answer, names);
    }
}
