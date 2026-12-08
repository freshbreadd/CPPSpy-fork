using System.Text;
using CppSpy.Core.Decompiler;

namespace CppSpy.Core.Il2Cpp;

public sealed record ScriptExportResult(int Count, IReadOnlyList<string> Errors);

public static class ScriptExporter
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static Result<ScriptExportResult> ExportScripts(Il2CppProgram program, MethodDecompiler decompiler, IReadOnlyList<int> typeDefs, string destFolder,
        bool includeBodies, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (typeDefs.Count == 0) return Result<ScriptExportResult>.Fail("no scripts to export");
        string csharpFolder = Path.Combine(destFolder, "c#");
        string cppFolder = Path.Combine(destFolder, "cpp");
        try
        {
            Directory.CreateDirectory(csharpFolder);
            Directory.CreateDirectory(cppFolder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Result<ScriptExportResult>.Fail($"failed to create {destFolder}: {exception.Message}");
        }

        CodeTextIndex.PrepareNames(program);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        int exported = 0;
        var baseNames = typeDefs.Select(typeDef => UniqueName(used, FileNameFor(program, typeDef))).ToList();
        OrderedParallel.Run(typeDefs.Count, () =>
            {
                var workerDecompiler = decompiler.Separate();
                workerDecompiler.Renames = decompiler.Renames;
                var options = new CSharpOptions
                {
                    Annotations = true,
                    ShowAccessorMethods = true,
                    BodyWriter = includeBodies ? (method, builder, writer) => workerDecompiler.WriteBody(method, builder, writer) : null,
                };
                return (CSharp: new CSharpWriter(program, options), Cpp: new CppWriter(program, workerDecompiler), Decompiler: workerDecompiler);
            }, (writers, i) =>
            {
                int typeDef = typeDefs[i];
                string baseName = baseNames[i];
                writers.Decompiler.BeginDocument(TimeSpan.FromMinutes(10), maxBytes: 256 * 1024, ct);
                try
                {
                    var csharpSource = writers.CSharp.WriteType(typeDef);
                    File.WriteAllText(Path.Combine(csharpFolder, baseName + ".cs"), csharpSource.Text, Utf8NoBom);

                    var cppSource = writers.Cpp.WriteType(typeDef, includeBodies);
                    File.WriteAllText(Path.Combine(cppFolder, baseName + ".cpp"), cppSource.Text, Utf8NoBom);
                    return null;
                }
                catch (Exception caughtException) when (caughtException is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException
                                               or NullReferenceException or IOException or UnauthorizedAccessException)
                {
                    return $"{program.TypeName(typeDef, full: true)}: {caughtException.Message}";
                }
                finally { writers.Decompiler.EndDocument(); }
            }, (int i, string? error) =>
            {
                if (error is null) exported++;
                else errors.Add(error);
                if ((i + 1) % 25 == 0) progress?.Report($"Exporting scripts... {i + 1:N0} / {typeDefs.Count:N0}");
            }, ct);
        return Result<ScriptExportResult>.Ok(new ScriptExportResult(exported, errors));
    }

    private static string FileNameFor(Il2CppProgram program, int typeDef)
    {
        string name = TypeTable.StripArity(program.Names.Type(typeDef));
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length == 0 ? "_" : name;
    }

    private static string UniqueName(HashSet<string> used, string name)
    {
        if (used.Add(name)) return name;
        for (int i = 2; ; i++)
            if (used.Add($"{name}_{i}")) return $"{name}_{i}";
    }
}
