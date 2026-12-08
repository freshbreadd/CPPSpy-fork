using System.IO;
using System.Windows;
using System.Windows.Controls;
using CppSpy.App.Controls;
using CppSpy.App.Services;
using CppSpy.Core;
using CppSpy.Core.Decompiler;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.App.Documents;

public partial class ScriptDocument : UserControl, IDocumentView
{
    private readonly Workspace _ws;
    private readonly CodeView _cs = new() { Syntax = "C#" };
    private readonly CodeView _cpp = new() { Syntax = "C++" };
    private int _generation;
    private bool _loaded;
    private bool _loading;
    private int? _pendingMethod;

    public ScriptDocument(Workspace workspace, int typeDef)
    {
        InitializeComponent();
        _ws = workspace;
        TypeDef = typeDef;
        foreach (var view in new[] { _cs, _cpp })
        {
            view.TooltipProvider = r => RefInfo.Describe(_ws, r);
            view.RefActivated += r => RefActivated?.Invoke(r);
            view.VariableRenameRequested += (r, names) => VariableRenameRequested?.Invoke(r, names);
            view.CodeFontSize = 13;
        }
        _loaded = true;
        Rebuild();
        _ = LoadAsync();
    }

    public int TypeDef { get; }
    public string Key => $"script:{TypeDef}";
    public string Title => ScriptName + ".cs";

    private string ScriptName => TypeTable.StripArity(_ws.Il2Cpp!.Names.Type(TypeDef));

    public event Action<CodeRef>? RefActivated;
    public event Action<CodeRef, IReadOnlyList<string>>? VariableRenameRequested;

    public double CodeFontSize
    {
        get => _cs.CodeFontSize;
        set { _cs.CodeFontSize = value; _cpp.CodeFontSize = value; }
    }

    public void RefreshContent() => _ = LoadAsync();

    public void ScrollToMethod(int methodIndex)
    {
        if (_cs.Document?.MethodAnchors.TryGetValue(methodIndex, out int csAnchor) == true) _cs.ScrollToOffset(csAnchor);
        if (_cpp.Document?.MethodAnchors.TryGetValue(methodIndex, out int cppAnchor) == true) _cpp.ScrollToOffset(cppAnchor);
        if (_cs.Document is null) _pendingMethod = methodIndex;
    }

    private void OnViewToggled(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;

        if (CsBtn.IsChecked != true && CppBtn.IsChecked != true)
        {
            _loaded = false;
            ((System.Windows.Controls.Primitives.ToggleButton)sender).IsChecked = true;
            _loaded = true;
        }
        Rebuild();
    }

    private void Rebuild()
    {
        var panes = new List<(string, UIElement)>();
        if (CsBtn.IsChecked == true) panes.Add(("C# (recovered)", _cs));
        if (CppBtn.IsChecked == true) panes.Add(("C++ (IL2CPP style)", _cpp));
        foreach (var (_, el) in panes) Detach(el);
        Host.Stacked = StackBtn.IsChecked == true;
        Host.SetPanes(panes);
    }

    private static void Detach(UIElement element)
    {
        var parent = System.Windows.Media.VisualTreeHelper.GetParent(element);
        if (parent is Panel panel) panel.Children.Remove(element);
        else if (parent is Decorator decorator) decorator.Child = null;
        else if (parent is ContentControl contentControl) contentControl.Content = null;
    }

    private async Task LoadAsync()
    {
        if (_ws.Il2Cpp is not { } program || _ws.Decompiler is not { } decompiler) return;
        int generation = ++_generation;
        _cs.ShowMessage($"Decompiling {Title}...");
        _cpp.ShowMessage($"Decompiling {Title}...");
        Info.Text = "decompiling...";
        var options = _ws.CSharpOptions;
        var started = DateTime.UtcNow;
        try
        {
            var (csDoc, cppDoc) = await Task.Run(() =>
            {
                var localDecompiler = decompiler.Separate();
                localDecompiler.Renames = decompiler.Renames;
                var writer = new CSharpWriter(program, new CSharpOptions
                {
                    Annotations = options.Annotations,
                    ShowAccessorMethods = true,
                    BodyWriter = options.BodyWriter is null
                        ? null
                        : (method, builder, sourceWriter) => localDecompiler.WriteBody(method, builder, sourceWriter),
                });
                localDecompiler.BeginDocument(TimeSpan.FromSeconds(60), maxBytes: 96 * 1024);
                try
                {
                    var cs = writer.WriteType(TypeDef);
                    var cpp = new CppWriter(program, localDecompiler).WriteType(TypeDef);
                    return (cs, cpp);
                }
                finally { localDecompiler.EndDocument(); }
            });
            if (generation != _generation) return;
            _cs.SetDocument(csDoc);
            _cpp.SetDocument(cppDoc);
            FillOutline(program, csDoc);
            var type = program.Types[TypeDef];
            string image = type.ImageIndex >= 0 ? program.Images[type.ImageIndex].ShortName : "";
            Info.Text = $"{program.TypeName(TypeDef, full: true)} · {image} · {(DateTime.UtcNow - started).TotalSeconds:0.0}s";
            if (_pendingMethod is { } method) { _pendingMethod = null; ScrollToMethod(method); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException)
        {
            if (generation != _generation) return;
            _cs.ShowMessage($"failed to decompile {Title}: {exception.Message}");
            _cpp.ShowMessage($"failed to decompile {Title}: {exception.Message}");
            Info.Text = $"failed to decompile {Title}";
        }
    }

    private sealed record OutlineItem(string Label, int MethodIndex)
    {
        public override string ToString() => Label;
    }

    private void FillOutline(Il2CppProgram program, SourceDoc doc)
    {
        _loading = true;
        Outline.Items.Clear();
        Outline.Items.Add(new OutlineItem("Jump to...", -1));
        foreach (var (methodIndex, _) in doc.MethodAnchors.OrderBy(kv => kv.Value))
        {
            var method = program.Methods[methodIndex];
            Outline.Items.Add(new OutlineItem(program.Index.MethodSignature(method, withReturn: false), methodIndex));
        }
        Outline.SelectedIndex = 0;
        _loading = false;
    }

    private void OnOutlineChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Outline.SelectedItem is not OutlineItem { MethodIndex: >= 0 } item) return;
        ScrollToMethod(item.MethodIndex);
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        var parts = new List<(string Title, string Text)>();
        if (CsBtn.IsChecked == true) parts.Add(("C# (recovered)", _cs.Text));
        if (CppBtn.IsChecked == true) parts.Add(("C++ (IL2CPP)", _cpp.Text));
        if (parts.Count == 0)
        {
            MessageBox.Show(Window.GetWindow(this), "switch on C# or C++ first", "Nothing to export", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        bool cppOnly = parts.Count == 1 && parts[0].Title.StartsWith("C++", StringComparison.Ordinal);
        string ext = cppOnly ? "cpp" : "cs";
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export decompiled source",
            Filter = cppOnly ? "C++ source (*.cpp)|*.cpp|All files (*.*)|*.*" : "C# source (*.cs)|*.cs|All files (*.*)|*.*",
            FileName = $"{SanitizeFileName(ScriptName)}.{ext}",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            string text = parts.Count == 1 ? parts[0].Text : string.Join("\n\n", parts.Select(p => $"// ---- {p.Title} ----\n{p.Text}"));
            File.WriteAllText(dialog.FileName, text, new System.Text.UTF8Encoding(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Window.GetWindow(this), exception.Message, "Cannot write file", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string SanitizeFileName(string name)
    {
        foreach (char character in Path.GetInvalidFileNameChars()) name = name.Replace(character, '_');
        return name;
    }
}
