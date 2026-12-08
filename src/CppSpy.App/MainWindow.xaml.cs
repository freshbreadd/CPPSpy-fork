using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Diagnostics;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using CppSpy.App.Controls;
using CppSpy.App.Dialogs;
using CppSpy.App.Services;
using CppSpy.Core;
using CppSpy.Core.Analysis;
using CppSpy.Core.Il2Cpp;
using Microsoft.Win32;

namespace CppSpy.App;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings = AppSettings.Load();
    private Workspace? _ws;
    private int _loadGeneration;
    private GridLength _xrefWidth = new(340);
    private bool _devShotDone;
    private readonly DispatcherTimer _glassTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private const double PictureBlurRadius = 3;
    private const string RepoUrl = "https://github.com/bloforge/cppspy";
    private readonly List<UIElement> _hiddenForFirstRun = new();

    public MainWindow()
    {
        Glass.Initialize();
        InitializeComponent();
        WallpaperVideo.MediaEnded += (_, _) =>
        {
            WallpaperVideo.Position = TimeSpan.Zero;
            WallpaperVideo.Play();
        };
        WallpaperVideo.MediaOpened += (_, _) => Glass.Capture(Backdrop, this);
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 32,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
        });
        SourceInitialized += (_, _) => MaximizedBounds.Attach(this);
        StateChanged += (_, _) =>
        {
            UpdateMaximizeGlyph();
            if (WallpaperVideo.Visibility != Visibility.Visible) return;
            if (WindowState == WindowState.Minimized) WallpaperVideo.Pause();
            else WallpaperVideo.Play();
        };
        _glassTimer.Tick += (_, _) =>
        {
            _glassTimer.Stop();
            Glass.Capture(Backdrop, this);
        };
        SizeChanged += (_, _) =>
        {
            _glassTimer.Stop();
            _glassTimer.Start();
        };
        Width = Math.Clamp(_settings.WindowWidth, MinWidth, SystemParameters.WorkArea.Width);
        Height = Math.Clamp(_settings.WindowHeight, MinHeight, SystemParameters.WorkArea.Height);
        if (_settings.WindowMaximized) WindowState = WindowState.Maximized;
        SidebarColumn.Width = new GridLength(Math.Clamp(_settings.SidebarWidth, 220, 700));
        _xrefWidth = new GridLength(Math.Clamp(_settings.XRefWidth, 220, 700));
        XRefColumn.Width = _xrefWidth;

        RegisterCommands();
        Sidebar.NodeActivated += ActivateNode;
        Sidebar.ExportScriptsRequested += async nodes => await ExportSelectedScriptsAsync(nodes);
        Sidebar.FindUsagesRequested += async node => await FindUsagesAsync(node);
        Sidebar.HierarchyRequested += async node => await ShowTypeHierarchyAsync(HierarchyRoot(node.Tag));
        Sidebar.FindAssetsRequested += async node => await FindAssetsForTypeAsync(node.Tag);
        Sidebar.HookRequested += async (node, action) => await HookAsync(node, action);
        Sidebar.RemoveHookRequested += RemoveHook;
        Sidebar.ToggleHookRequested += ToggleHook;
        Sidebar.RevertPatchRequested += RevertSelectedPatch;
        XRefs.Navigate += addr => NavigateTo(addr);
        Welcome.OpenRequested += async () => await OpenBinaryDialogAsync();
        Welcome.OpenProjectRequested += async () => await OpenProjectDialogAsync();
        Welcome.RecentRequested += async path => await OpenPathAsync(path);
        ConsolePane.Attach(null);
        UpdateProjectStatus();
        RefreshRecentMenu();
        Welcome.SetRecent(_settings.Recent);
        ApplyThemeSetting(_settings.Theme);
        BuildBackgroundMenu();
        ApplyBackground();
        if (_settings.FirstRunDone) FirstRun.Visibility = Visibility.Collapsed;
        else ShowFirstRunPage();
        FirstRun.ThemePicked += themeName =>
        {
            _settings.BackgroundTheme = themeName;
            _settings.Wallpaper = null;
            ApplyBackground();
        };
        FirstRun.PictureRequested += () => OnChooseWallpaper(this, new RoutedEventArgs());
        FirstRun.StarRequested += OpenRepo;
        FirstRun.Saved += rating =>
        {
            _settings.Rating = rating;
            FinishFirstRun();
        };
        FirstRun.Skipped += FinishFirstRun;
        if (!_settings.ShowXRefs) { XRefMenu.IsChecked = false; ApplyXRefVisibility(); }
        Loaded += async (_, _) =>
        {
            ThemeBus.Update();
            bool justUpdated = UpdateChecker.RemoveLeftover();
            OldCopies.CleanExtractionCacheInBackground();
            if (justUpdated) _ = RemoveOldCopiesAfterUpdateAsync();
            _ = CheckForUpdatesOnStartAsync();
            StartWatchingAnnouncements();
            var args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && File.Exists(args[1])) await OpenPathAsync(args[1]);
            if (args.Length > 2 && File.Exists(args[2]) && _ws is not null) await AttachMetadataFromAsync(args[2]);
            await DevScreenshotIfRequestedAsync();
        };
        ContentRendered += (_, _) =>
        {
            ThemeBus.Update();
            UpdateMaximizeGlyph();
            Glass.Capture(Backdrop, this);
        };
    }

    private bool HasImage => _ws is not null;

    private void RegisterCommands()
    {
        void Bind(ICommand cmd, Action run, Func<bool>? can = null)
        {
            CommandBindings.Add(new CommandBinding(cmd, (_, _) => run(), (_, e) => e.CanExecute = can?.Invoke() ?? true));
        }

        Bind(ApplicationCommands.Open, async () => await OpenBinaryDialogAsync());
        Bind(AppCommands.OpenProject, async () => await OpenProjectDialogAsync());
        Bind(ApplicationCommands.Save, () => SaveProject(), () => HasImage);
        Bind(ApplicationCommands.SaveAs, () => SaveProjectAs(), () => HasImage);
        Bind(AppCommands.CloseTab, CloseCurrentTab, () => Tabs.Items.Count > 0);
        Bind(AppCommands.ExportPatched, () => ExportPatched(), () => HasImage);

        Bind(AppCommands.Jump, Jump, () => HasImage);
        Bind(AppCommands.GoToAnything, GoToAnything, () => HasImage);
        Bind(AppCommands.CommandPalette, ShowCommandPalette);
        Bind(AppCommands.Search, ShowSearch, () => HasImage);
        Bind(AppCommands.Back, () => GoBack(), () => _history.CanGoBack);
        Bind(AppCommands.Forward, () => GoForward(), () => _history.CanGoForward);
        Bind(AppCommands.FocusNavigator, () => Sidebar.FocusFilter());
        Bind(AppCommands.Undo, UndoEdit, CanUndoEdit);
        Bind(AppCommands.Redo, RedoEdit, CanRedoEdit);

        Bind(AppCommands.Cfg, () => { if (CurrentFunctionDocument() is { } d) d.ShowView("graph"); }, () => CurrentFunctionDocument() is not null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.ExportDot, () => ExportDot(), () => CurrentFunction() is not null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.CallGraph, async () => await ShowCallGraphAsync(), () => CurrentFunction() is not null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.ExportCallGraph, async () => await ExportCallGraphAsync(), () => CurrentFunction() is not null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.Symbols, OpenSymbols, () => HasImage);

        Bind(AppCommands.LoadMetadata, async () => await LoadMetadataDialogAsync(), () => HasImage);
        Bind(AppCommands.SaveRepairedMetadata, SaveRepairedMetadata, () => _ws?.Il2Cpp is { } program && _ws.MetadataRecovery is { Recovered: true });
        Bind(AppCommands.ExportPatchedMetadata, ExportPatchedMetadata, () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.DeobfuscateMetadata, async () => await DeobfuscateMetadataAsync(), () => _ws is not null);
        Bind(AppCommands.ApplyDeobfuscationMap, async () => await ApplyDeobfuscationMapAsync(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ShowScripts, () => Sidebar.SelectTab(SidebarTab.Scripts), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportAllScripts, async () => await ExportAllScriptsAsync(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportUnityScripts, async () => await ExportUnityScriptsAsync(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ScanAntiCheat, async () => await ScanAntiCheatAsync(), () => _ws?.Il2Cpp is not null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.IndexFieldAccesses, async () => await IndexFieldAccessesAsync(), () => _ws?.Il2Cpp is not null && _irDumpCancel is null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.FindInDecompiledCode, ShowCodeSearch, () => _ws?.Il2Cpp is not null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.BrowseUnityAssets, async () => await BrowseUnityAssetsAsync(), () => _ws is not null);
        Bind(AppCommands.ShowManifest, async () => await ShowManifestAsync(), () => _ws?.ArchivePath is not null);
        Bind(AppCommands.ExportManifest, async () => await ExportManifestAsync(), () => _ws?.ArchivePath is not null);
        Bind(AppCommands.ShowManifestSummary, async () => await ShowManifestSummaryAsync(), () => _ws?.ArchivePath is not null);
        Bind(AppCommands.MatchBuild, async () => await MatchBuildAsync(), () => _ws?.Il2Cpp is not null && _irDumpCancel is null);
        Bind(AppCommands.CompareBuilds, async () => await CompareBuildsAsync(), () => _ws?.Il2Cpp is not null && _irDumpCancel is null);
        Bind(AppCommands.TypeHierarchy, async () => await ShowTypeHierarchyAsync(CurrentHierarchyRoot()), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportHeader, async () => await ExportTextAsync("il2cpp.h", "il2cpp.h", "C header (*.h)|*.h", headerSource => HeaderExporter.Write(headerSource.Il2Cpp!, headerSource.Decompiler!.Environment.Model)), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportBuildReport, () => ExportBuildReport(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportSecretsReport, async () => await ExportSecretsReportAsync(), () => _ws is not null);
        Bind(AppCommands.ExportMethodDump, () => ExportMethodDump(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportStringLiterals, async () => await ExportTextAsync("string-literals.csv", "string literals", "CSV (*.csv)|*.csv|All files (*.*)|*.*", source => CppSpy.Core.Analysis.StringLiteralCsv.Build(source.Il2Cpp!, source.EnsureUsages()!)), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportIrDump, async () => await ExportIrDumpAsync(), () => _ws?.Il2Cpp is not null && _irDumpCancel is null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.ExportPseudoC, async () => await ExportPseudoCAsync(), () => _ws is not null && _irDumpCancel is null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.ExportDump, async () => await ExportDumpAsync(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportDumpWithCallers, async () => await ExportDumpWithCallersAsync(), () => _ws?.Il2Cpp is not null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.ExportDiffableDump, async () => await ExportDiffableDumpAsync(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportDummyDlls, async () => await ExportDummyDllsAsync(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportNormalDlls, async () => await ExportNormalDllsAsync(), () => _ws?.Il2Cpp is not null && _irDumpCancel is null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.ExportScript, () => ExportText("script.json", "Il2CppDumper script.json", "JSON (*.json)|*.json", workspace => Il2CppExporter.ScriptJson(workspace.Image)), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportIda, async () => await ExportTextAsync("il2cpp_names_ida.py", "IDA script", "Python (*.py)|*.py", exportWorkspace => Il2CppExporter.IdaScript(exportWorkspace.Image, exportWorkspace.Decompiler?.Environment.Model)), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportGhidra, async () => await ExportTextAsync("il2cpp_names_ghidra.py", "Ghidra script", "Python (*.py)|*.py", exportSource => Il2CppExporter.GhidraScript(exportSource.Image, exportSource.Decompiler?.Environment.Model)), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportRizin, async () => await ExportTextAsync("il2cpp_names_rizin.r2", "rizin script", "rizin script (*.r2)|*.r2|All files (*.*)|*.*", exportSource => RadareScriptExporter.Build(exportSource.Image)), () => _ws?.Il2Cpp is not null);

        Bind(AppCommands.Console, () => ToggleConsole());
        Bind(AppCommands.RunScript, async () => await RunScriptAsync(), () => HasImage);
        Bind(AppCommands.RevertPatches, RevertPatches, () => _ws?.Image.Patches.Count > 0 || _ws?.HookCount > 0);
        Bind(AppCommands.ShowFunctions, () => Sidebar.SelectTab(SidebarTab.Functions), () => HasImage);
        Bind(AppCommands.ShowTypes, () => Sidebar.SelectTab(SidebarTab.Types), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ShowStrings, () => Sidebar.SelectTab(SidebarTab.Strings), () => HasImage);
        Bind(AppCommands.ShowBinary, () => Sidebar.SelectTab(SidebarTab.Binary), () => HasImage);
        Bind(AppCommands.ShowHooks, () => Sidebar.SelectTab(SidebarTab.Hooks), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.HookReturn, () => HookSelected(HookAction.Return), () => CanHookSelected(HookAction.Return) && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.HookCustom, () => HookSelected(HookAction.Custom), () => CanHookSelected(HookAction.Custom) && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.HookEdit, () => HookSelected(HookAction.Edit), () => CanHookSelected(HookAction.Edit) && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.HookLock, () => HookSelected(HookAction.Lock), () => CanHookSelected(HookAction.Lock) && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.HookDisable, () => HookSelected(HookAction.Disable), () => CanHookSelected(HookAction.Disable) && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.HookReplace, () => HookSelected(HookAction.Replace), () => CanHookSelected(HookAction.Replace) && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.HookBlockCalls, () => HookSelected(HookAction.BlockCalls), () => CanHookSelected(HookAction.BlockCalls) && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.HookCallbacks, () => HookSelected(HookAction.Callbacks), () => CanHookSelected(HookAction.Callbacks) && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.RemoveSelectedHook, RemoveSelectedHook, CanRemoveSelectedHook);
        Bind(AppCommands.HookByName, () => _ = HookMethodsByNameAsync(), () => _ws?.Il2Cpp is not null && _ws?.Image.IsArm64 == true);
        Bind(AppCommands.ToggleSelectedHook, () => { if (Sidebar.SelectedNode is { } node) ToggleHook(node); }, CanRemoveSelectedHook);
        Bind(AppCommands.SaveHooks, SaveHooks, () => _ws?.HookCount > 0);
        Bind(AppCommands.LoadHooks, () => _ = LoadHooksAsync(), () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.CheckHooks, CheckHookFile, () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportHookedFiles, ExportHookedFiles, () => _ws?.Il2Cpp is not null);
        Bind(AppCommands.ExportFridaScript, ExportFridaScript, () => _ws?.HookCount > 0);
        Bind(AppCommands.CheckForUpdates, async () => await CheckForUpdatesNowAsync(), () => CanCheckForUpdates);
        Bind(AppCommands.RemoveOldCopies, OfferToRemoveOldCopies);
        Bind(AppCommands.Announcements, async () => await ShowAnnouncementsNowAsync(), () => true);
    }

    private async Task OpenBinaryDialogAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open arm64-v8a library or Android package",
            Filter = "Libraries and packages (*.so;*.apk;*.aab;*.xapk;*.apks;*.apkm)|*.so;*.apk;*.aab;*.xapk;*.apks;*.apkm|CPPSpy projects (*.cppspy)|*.cppspy|All files (*.*)|*.*",
            InitialDirectory = _settings.LastFolder is { } lastFolder && Directory.Exists(lastFolder) ? lastFolder : null,
        };
        if (dialog.ShowDialog(this) == true) await OpenPathAsync(dialog.FileName);
    }

    private async Task OpenProjectDialogAsync()
    {
        var dialog = new OpenFileDialog { Title = "Open CPPSpy project", Filter = "CPPSpy projects (*.cppspy)|*.cppspy|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) == true) await OpenPathAsync(dialog.FileName);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;

        var metadata = files.FirstOrDefault(f => f.EndsWith(".dat", StringComparison.OrdinalIgnoreCase));
        var library = files.FirstOrDefault(f => !f.EndsWith(".dat", StringComparison.OrdinalIgnoreCase));
        if (library is not null) await OpenPathAsync(library);
        if (metadata is not null && _ws is not null) await AttachMetadataFromAsync(metadata);
    }

    private WorkspacePrompts Prompts => new(
        LocateBinary: message =>
        {
            if (MessageBox.Show(this, message, "Binary not found", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                return null;
            var dialog = new OpenFileDialog { Title = "Locate the file", Filter = "Libraries and packages (*.so;*.apk;*.aab)|*.so;*.apk;*.aab|All files (*.*)|*.*" };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        },
        ConfirmMismatch: message =>
            MessageBox.Show(this, message, "Project mismatch", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes,
        ChooseEntry: entries =>
        {
            var choiceDialog = new ListChoiceDialog("Choose a library", "this package contains several native libraries; pick the one to analyse:", entries) { Owner = this };
            return choiceDialog.ShowDialog() == true ? choiceDialog.Selected : null;
        });

    private async Task OpenPathAsync(string path)
    {
        if (!ConfirmCloseWorkspace()) return;
        int generation = ++_loadGeneration;
        var progress = new Progress<string>(status => { if (generation == _loadGeneration) StatusState.Text = status; });
        SetBusy(true, $"opening {Path.GetFileName(path)}");
        try
        {
            var result = await Workspace.OpenAsync(path, Prompts, default, progress);
            if (generation != _loadGeneration)
            {
                if (result.IsOk) result.Value!.Dispose();
                return;
            }
            if (!result.IsOk)
            {
                MessageBox.Show(this, result.Error, "Cannot open file", MessageBoxButton.OK, MessageBoxImage.Warning);
                SetBusy(false, "ready");
                return;
            }
            bool repairEmbeddedMetadata = result.Value!.NeedsMetadata && result.Value.MetadataBytes is not null;
            ShowWorkspace(result.Value!);
            _settings.AddRecent(path);
            _settings.Save();
            RefreshRecentMenu();
            Welcome.SetRecent(_settings.Recent);

            if (repairEmbeddedMetadata && _ws is { } archiveWorkspace)
            {
                await AttachMetadataFromAsync(archiveWorkspace.MetadataPath ?? "embedded global-metadata.dat");
                return;
            }

            var image = _ws!.Image;
            SetBusy(false, $"loaded: {image.Functions.Count:N0} functions, {image.Strings.Count:N0} strings, {image.XRefs.Count:N0} cross-references; building search index");
            if (_ws.NeedsMetadata)
                MessageBox.Show(this, _ws.MetadataProblem(), "No IL2CPP metadata", MessageBoxButton.OK, MessageBoxImage.Warning);
            if (generation != _loadGeneration) return;
            await _ws.BuildSearchIndexAsync();
            if (generation == _loadGeneration) StatusState.Text = _ws.NeedsMetadata ? "ready (no metadata, so no names or C# view)" : "ready";
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.ToString(), "Unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
            SetBusy(false, $"failed to open {Path.GetFileName(path)}");
        }
    }

    private void SetBusy(bool busy, string state)
    {
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        StatusState.Text = state;
    }

    private void ShowWorkspace(Workspace workspace)
    {
        _search?.Close();
        _search = null;
        _ws?.Dispose();
        _ws = workspace;
        workspace.Project.Changed += UpdateProjectStatus;

        var savedTabs = workspace.SavedTabs;
        _restoringTabs = true;
        CloseAllTabs();
        _history.Clear();

        var image = workspace.Image;
        string name = Path.GetFileName(image.Path.Split("!/")[^1]);
        Title = $"CPPSpy - {name}";
        StatusFile.Text = name;
        StatusArch.Text = image.Arch;
        StatusAddr.Text = "";
        XRefs.Clear();
        ConsolePane.Attach(workspace);
        UpdateProjectStatus();
        UpdateIl2CppStatus();
        Sidebar.Attach(workspace);
        MetaBanner.Visibility = workspace.NeedsMetadata ? Visibility.Visible : Visibility.Collapsed;
        if (workspace.MetadataRecovery is { Recovered: true } && Environment.GetEnvironmentVariable("CPPSPY_SHOT") is null)
            Dispatcher.BeginInvoke(ShowRecoveryNotice, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        RestoreOpenTabs(savedTabs);
        _restoringTabs = false;
        ThemeBus.Update();
    }

    private void OnDismissBanner(object sender, RoutedEventArgs e)
    {
        MetaBanner.Visibility = Visibility.Collapsed;
    }

    private void UpdateIl2CppStatus()
    {
        if (_ws?.Il2Cpp is { } program) StatusIl2Cpp.Text = $"IL2CPP v{program.Meta.Version} · {program.Types.Length:N0} types" + (_ws.MetadataRecovery is { Recovered: true } ? " · repaired" : "");
        else StatusIl2Cpp.Text = _ws?.NeedsMetadata == true ? "IL2CPP: no metadata" : "";
    }

    private void UpdateProjectStatus()
    {
        if (_ws is null) { StatusProject.Text = "no project"; return; }
        string name = _ws.Project.FilePath is { } filePath ? Path.GetFileName(filePath) : "unsaved project";
        int patches = _ws.Image.Patches.Count;
        StatusProject.Text = name + (_ws.HasUnsavedChanges ? " *" : "") + (patches > 0 ? $"  |  {patches} patch(es)" : "");
    }

    private void RefreshRecentMenu()
    {
        RecentMenu.Items.Clear();
        foreach (var path in _settings.Recent.Take(10))
        {
            var item = new MenuItem { Header = PathDisplay.Mask(path).Replace("_", "__") };
            item.Click += async (_, _) =>
            {
                if (!File.Exists(path))
                {
                    MessageBox.Show(this, $"{PathDisplay.Mask(path)} is missing", "Open recent");
                    return;
                }
                await OpenPathAsync(path);
            };
            RecentMenu.Items.Add(item);
        }
        RecentMenu.IsEnabled = RecentMenu.Items.Count > 0;
    }

    private bool SaveProject() => _ws is not null && (_ws.Project.FilePath is not null || SaveProjectAs());

    private bool SaveProjectAs()
    {
        if (_ws is null) return false;
        string source = _ws.ArchivePath ?? _ws.Image.Path;
        string path = source.Split("!/")[0];
        var dialog = new SaveFileDialog
        {
            Title = "Save CPPSpy project",
            Filter = "CPPSpy projects (*.cppspy)|*.cppspy",
            FileName = Path.GetFileName(path) + ".cppspy",
            InitialDirectory = Path.GetDirectoryName(path),
        };
        if (dialog.ShowDialog(this) != true) return false;
        var result = _ws.SaveProjectAs(dialog.FileName);
        if (!result.IsOk)
        {
            MessageBox.Show(this, result.Error, "Cannot save project", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        PersistTabs();
        UpdateProjectStatus();
        StatusState.Text = "project saved";
        return true;
    }

    private bool ConfirmCloseWorkspace()
    {
        if (_devShotDone || _ws is not { HasUnsavedChanges: true }) return true;
        var answer = MessageBox.Show(this, "the project has comments, renames or patches that are not saved;\nsave the project first?",
            "Unsaved project", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer switch
        {
            MessageBoxResult.Yes => SaveProjectAs(),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!ConfirmCloseWorkspace()) { e.Cancel = true; return; }
        _settings.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { _settings.WindowWidth = Width; _settings.WindowHeight = Height; }
        if (SidebarColumn.Width.Value > 0) _settings.SidebarWidth = SidebarColumn.Width.Value;
        _settings.ShowXRefs = XRefMenu.IsChecked;
        if (XRefMenu.IsChecked && XRefColumn.Width.Value > 0) _settings.XRefWidth = XRefColumn.Width.Value;
        _settings.Save();
        _ws?.Dispose();
    }

    private void ExportBuildReport()
    {
        if (_ws?.Il2Cpp is not { } program) return;
        var dialog = new SaveFileDialog
        {
            Title = "Export build report",
            Filter = "Markdown (*.md)|*.md|All files (*.*)|*.*",
            FileName = "build-report.md",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, CppSpy.Core.Analysis.BuildReport.Create(program, Path.GetFileName(_ws.Image.Path)));
            StatusState.Text = $"build report saved to {PathDisplay.Mask(dialog.FileName)}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusState.Text = $"failed to write {PathDisplay.Mask(dialog.FileName)}: {exception.Message}";
        }
    }

    private void ExportMethodDump()
    {
        if (_ws?.Il2Cpp is not { } program) return;
        var dialog = new SaveFileDialog
        {
            Title = "Export method dump",
            Filter = "Text (*.txt)|*.txt|All files (*.*)|*.*",
            FileName = "method-dump.txt",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, MethodDump.Create(program, _ws.Image.XRefs), new System.Text.UTF8Encoding(false));
            StatusState.Text = $"method dump saved to {PathDisplay.Mask(dialog.FileName)}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusState.Text = $"failed to write {PathDisplay.Mask(dialog.FileName)}: {exception.Message}";
        }
    }

    private void ExportPatched()
    {
        if (_ws is null) return;
        if (_ws.Image.Patches.Count == 0 &&
            MessageBox.Show(this, "No patches have been applied. Export an unmodified copy anyway?", "Export", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        string source = _ws.Image.Path.Split("!/")[^1];
        var dialog = new SaveFileDialog
        {
            Title = "Export patched shared object",
            Filter = "Shared objects (*.so)|*.so|All files (*.*)|*.*",
            FileName = Path.GetFileNameWithoutExtension(source) + ".patched" + Path.GetExtension(source),
        };
        if (dialog.ShowDialog(this) != true) return;
        var result = _ws.ExportPatched(dialog.FileName);
        StatusState.Text = result.IsOk ? $"Exported {Path.GetFileName(dialog.FileName)} ({_ws.Image.Patches.Count} patch(es))" : result.Error!;
    }

    private void OnExit(object sender, RoutedEventArgs e) => Close();

    private void OnToggleXRefs(object sender, RoutedEventArgs e) => ApplyXRefVisibility();

    private void ApplyXRefVisibility()
    {
        bool show = XRefMenu.IsChecked;
        if (!show && XRefColumn.Width.Value > 0) _xrefWidth = XRefColumn.Width;
        XRefColumn.Width = show ? _xrefWidth : new GridLength(0);
        XRefSplitter.Visibility = XRefs.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnTheme(object sender, RoutedEventArgs e)
    {
        string mode = sender == ThemeLight ? "Light" : sender == ThemeDark ? "Dark" : "System";
        _settings.Theme = mode;
        ApplyThemeSetting(mode);
    }

    private void ApplyThemeSetting(string mode)
    {
        ThemeSystem.IsChecked = mode == "System";
        ThemeLight.IsChecked = mode == "Light";
        ThemeDark.IsChecked = mode == "Dark";
        Application.Current.ThemeMode = mode == "Light" ? ThemeMode.Light : mode == "Dark" ? ThemeMode.Dark : ThemeMode.System;

        Dispatcher.BeginInvoke(() => ThemeBus.Update(), DispatcherPriority.ContextIdle);
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseWindow(object sender, RoutedEventArgs e) => Close();

    private void UpdateMaximizeGlyph() =>
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";

    private void BuildBackgroundMenu()
    {
        foreach (var group in PremadeThemes.All.GroupBy(theme => theme.Group))
        {
            var groupItem = new MenuItem { Header = group.Key };
            foreach (var theme in group)
            {
                var item = new MenuItem { Header = theme.Name, Tag = theme.Name, IsCheckable = true };
                item.Click += OnBackgroundTheme;
                groupItem.Items.Add(item);
            }
            BackgroundMenu.Items.Add(groupItem);
        }
    }

    private void OnBackgroundTheme(object sender, RoutedEventArgs e)
    {
        _settings.BackgroundTheme = (string)((MenuItem)sender).Tag;
        _settings.Wallpaper = null;
        _settings.Save();
        ApplyBackground();
    }

    private void ApplyBackground()
    {
        var theme = PremadeThemes.Find(_settings.BackgroundTheme);
        Backdrop.Background = Brushes.Black;
        Stars.Tint = theme.StarColor;
        foreach (var item in BackgroundMenu.Items.OfType<MenuItem>().SelectMany(group => group.Items.OfType<MenuItem>()))
            item.IsChecked = (string)item.Tag == theme.Name;
        if (_settings.Wallpaper is not { } custom || !ApplyWallpaper(custom))
        {
            _settings.Wallpaper = null;
            ApplyWallpaper(theme.Source);
        }
    }

    private bool ApplyWallpaper(string path)
    {
        if (Path.GetExtension(path).Equals(".mp4", StringComparison.OrdinalIgnoreCase))
        {
            if (path.StartsWith("pack://", StringComparison.OrdinalIgnoreCase))
            {
                var cached = VideoCache.Extract(path);
                if (cached is null) return false;
                path = cached;
            }
            WallpaperImage.Visibility = Visibility.Collapsed;
            WallpaperVideo.Source = new Uri(path, UriKind.Absolute);
            WallpaperVideo.Opacity = WallpaperOpacity;
            WallpaperVideo.Visibility = Visibility.Visible;
            WallpaperVideo.Play();
            return true;
        }
        try
        {
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.UriSource = new Uri(path, UriKind.Absolute);
            picture.EndInit();
            ShowPicture(picture);
            return true;
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or UnauthorizedAccessException or UriFormatException)
        {
            return false;
        }
    }

    private void ShowPicture(BitmapSource picture)
    {
        if (picture.IsDownloading)
        {
            picture.DownloadCompleted += (_, _) => ShowPicture(picture);
            picture.DownloadFailed += (_, _) => StatusState.Text = "could not open that picture";
            return;
        }
        WallpaperVideo.Stop();
        WallpaperVideo.Source = null;
        WallpaperVideo.Visibility = Visibility.Collapsed;
        WallpaperImage.Source = _settings.WallpaperBlur ? Blurred(picture) : picture;
        WallpaperImage.Opacity = WallpaperOpacity;
        WallpaperImage.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => Glass.Capture(Backdrop, this), DispatcherPriority.Loaded);
    }

    private double WallpaperOpacity => Math.Clamp(_settings.WallpaperIntensity, 0, 100) / 100.0;

    private static BitmapSource Blurred(BitmapSource picture)
    {
        int width = picture.PixelWidth;
        int height = picture.PixelHeight;
        var blurred = new System.Windows.Shapes.Rectangle
        {
            Width = width,
            Height = height,
            Fill = new ImageBrush(picture),
            Effect = new BlurEffect { Radius = PictureBlurRadius },
        };
        blurred.Measure(new Size(width, height));
        blurred.Arrange(new Rect(0, 0, width, height));
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(blurred);
        target.Freeze();
        return target;
    }

    private void FinishFirstRun()
    {
        _settings.FirstRunDone = true;
        _settings.Save();
        foreach (var child in _hiddenForFirstRun) child.Visibility = Visibility.Visible;
        _hiddenForFirstRun.Clear();
        FirstRun.Visibility = Visibility.Collapsed;
    }

    private void ShowFirstRunPage()
    {
        var panel = Backdrop.Children.OfType<DockPanel>().Single();
        _hiddenForFirstRun.AddRange(panel.Children.Cast<UIElement>()
            .Where(child => child != TitleBar && child.Visibility == Visibility.Visible));
        foreach (var child in _hiddenForFirstRun) child.Visibility = Visibility.Collapsed;
        FirstRun.Visibility = Visibility.Visible;
    }

    private static void OpenRepo() => Process.Start(new ProcessStartInfo(RepoUrl) { UseShellExecute = true });

    private void OnChooseWallpaper(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a Wallpaper",
            Filter = "Pictures and videos|*.jpg;*.jpeg;*.png;*.bmp;*.mp4|Pictures|*.jpg;*.jpeg;*.png;*.bmp|Videos|*.mp4|All files|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;
        if (!ApplyWallpaper(dialog.FileName))
        {
            StatusState.Text = $"failed to open {Path.GetFileName(dialog.FileName)}";
            return;
        }
        _settings.Wallpaper = dialog.FileName;
        _settings.Save();
    }

    private void OnRemoveWallpaper(object sender, RoutedEventArgs e)
    {
        _settings.Wallpaper = null;
        _settings.Save();
        ApplyBackground();
    }

    private void OnWallpaperOptions(object sender, RoutedEventArgs e)
    {
        if (WallpaperOptionsDialog.Ask(this, _settings.WallpaperBlur, _settings.WallpaperIntensity) is not { } options) return;
        _settings.WallpaperBlur = options.Blur;
        _settings.WallpaperIntensity = options.Intensity;
        _settings.Save();
        ApplyBackground();
    }

    private void ToggleConsole()
    {
        bool show = ConsoleRow.Height.Value == 0;
        ConsoleRow.Height = show ? new GridLength(230) : new GridLength(0);
        ConsoleSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) ConsolePane.FocusInput();
    }

    private async Task RunScriptAsync()
    {
        if (_ws is null) return;
        var dialog = new OpenFileDialog { Title = "Run C# script", Filter = "C# scripts (*.csx;*.cs)|*.csx;*.cs|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        string code;
        try { code = await File.ReadAllTextAsync(dialog.FileName); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, exception.Message, "Cannot read script", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (ConsoleRow.Height.Value == 0) ToggleConsole();
        await ConsolePane.RunAsync(code);
    }

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1 && _history.CanGoBack) { GoBack(); e.Handled = true; }
        else if (e.ChangedButton == MouseButton.XButton2 && _history.CanGoForward) { GoForward(); e.Handled = true; }
    }

    private void OnShortcuts(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this,
            "Navigation\n  Ctrl+P  Go to anything      Ctrl+Shift+P  Command palette\n  Ctrl+G  Jump to address     Ctrl+L  Filter sidebar\n  Alt+Left / Alt+Right  Back / Forward\n  Alt+1..4  Functions / Types / Strings / Binary\n\n" +
            "Code\n  Ctrl+click  Follow a reference      F12  Go to definition\n  Ctrl+F  Find in the current view    Ctrl+wheel  Zoom\n\n" +
            "Assembly view\n  F2  Rename function     ;  Comment     Ctrl+B  Bookmark     X  Cross-references\n  Enter  Follow call/branch   Ctrl+P (in a row: use the menu)  Patch\n\n" +
            "Windows\n  Ctrl+O  Open     Ctrl+Shift+O  Open project     Ctrl+S  Save project     Ctrl+W  Close tab\n  Ctrl+`  Console     Ctrl+Shift+M  Load metadata",
            "Keyboard shortcuts");

    private void OnAbout(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this, "CPPSpy 0.3.1\nReverse-engineering workbench for arm64-v8a Android libraries, with Unity IL2CPP support.\n" +
                              "Offline, open-source, no telemetry.\n\nBuilt by Vlsion (TMHModsLmao).", "About CPPSpy");
}
