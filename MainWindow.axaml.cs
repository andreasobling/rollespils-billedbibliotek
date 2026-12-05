using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace RollespilsBilledbibliotek;

public sealed partial class MainWindow : Window
{
    private readonly LibraryStorage _storage = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private Preferences _preferences = new();
    private Dictionary<string, Annotation> _annotations = [];
    private Catalog? _catalog;
    private Entry? _selected;
    private Bitmap? _preview;
    private CancellationTokenSource? _previewRequest;
    private CancellationTokenSource? _scanRequest;
    private bool _loadingEditor;
    private bool _updatingResults;
    private bool _dirty;
    private string? _preferencesError;

    public MainWindow()
    {
        InitializeComponent();

        Opened += async (_, _) => await LoadInitialLibrary();
        Closing += (_, args) =>
        {
            args.Cancel = !SaveAnnotations();
            if (args.Cancel)
                return;
            _scanRequest?.Cancel();
            _previewRequest?.Cancel();
            Preview.Source = null;
            _preview?.Dispose();
            _searchTimer.Stop();
        };

        _saveTimer.Tick += (_, _) => SaveAnnotations();
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            RefreshResults();
        };
        SearchBox.TextChanged += (_, _) => QueueSearch();
        SearchBox.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter)
                return;

            _searchTimer.Stop();
            RefreshResults();
            if (Results.Items.FirstOrDefault() is Entry first)
            {
                Results.SelectedItem = first;
                Results.ScrollIntoView(first);
                Results.Focus();
            }
            args.Handled = true;
        };
        KindPicker.SelectionChanged += (_, _) => RefreshResults();
        FolderTree.SelectionChanged += (_, _) => RefreshResults(selectFolder: true);
        Results.SelectionChanged += (_, _) =>
        {
            if (!_updatingResults)
                Select(Results.SelectedItem as Entry);
        };
        ThemePicker.SelectionChanged += (_, _) => SetTheme();
        FolderButton.Click += async (_, _) => await ChooseFolder();
        ScanButton.Click += async (_, _) =>
        {
            if ((_catalog?.Root.FullPath ?? _preferences.Root) is { } path)
                await Scan(path);
            else
                await ChooseFolder();
        };
        ViewButton.Click += async (_, _) => await ShowLarge();
        Preview.DoubleTapped += async (_, _) => await ShowLarge();
        Results.DoubleTapped += async (_, _) => await ShowLarge();
        OpenButton.Click += (_, _) => OpenOriginal();
        TagsBox.PropertyChanged += EditorTextChanged;
        NotesBox.PropertyChanged += EditorTextChanged;
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.F && args.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                args.Handled = true;
            }
            else if (args.Key == Key.S && args.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                SaveAnnotations();
                args.Handled = true;
            }
        };
        PreviewMessage.Text = "Vælg et billede for at se det her.";
    }

    private async Task LoadInitialLibrary()
    {
        try
        {
            _preferences = _storage.ReadPreferences();
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _preferencesError = "Indstillingerne kunne ikke læses. " + ex.Message;
        }

        int theme = Math.Clamp(_preferences.Theme, 0, 2);
        Appearance.Apply(theme);
        ThemePicker.SelectedIndex = theme;

        if (_preferences.Root is { } savedRoot)
            await Scan(savedRoot);
        else if (Directory.Exists(LibraryStorage.DefaultRoot))
            await Scan(LibraryStorage.DefaultRoot);
        else
            SetStatus("Vælg den mappe, der indeholder dine rollespilsbilleder.");
    }

    private async Task ChooseFolder()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Vælg bibliotekets rodmappe",
                AllowMultiple = false
            });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path)
                await Scan(path);
        }
        catch (Exception ex)
        {
            SetStatus("Mappevælgeren kunne ikke åbnes. " + ex.Message);
        }
    }

    private async Task Scan(string path)
    {
        if (_scanRequest is not null || !SaveAnnotations())
            return;

        using var scan = new CancellationTokenSource();
        _scanRequest = scan;
        FolderButton.IsEnabled = false;
        ScanButton.IsEnabled = false;
        Editor.IsEnabled = false;
        SetStatus("Scanner biblioteket…");

        try
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var scanned = await Task.Run(() => Catalog.Scan(root, scan.Token), scan.Token);
            scan.Token.ThrowIfCancellationRequested();
            bool sameRoot = string.Equals(_catalog?.Root.FullPath, root,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            var annotations = sameRoot ? _annotations : _storage.ReadAnnotations(root);
            string? oldScope = sameRoot ? (FolderTree.SelectedItem as Entry)?.Key : null;
            string? oldSelection = sameRoot ? _selected?.Key : null;

            _catalog = scanned;
            _annotations = annotations;
            _updatingResults = true;
            FolderTree.ItemsSource = new[] { scanned.Root };
            FolderTree.SelectedItem = oldScope is null ? scanned.Root :
                scanned.Entries.FirstOrDefault(entry => entry.IsFolder && entry.Key == oldScope) ?? scanned.Root;
            _updatingResults = false;
            EnsureRootExpanded(scanned.Root);
            RootLabel.Text = root;
            ToolTip.SetTip(RootLabel, root);
            RefreshResults(preferredKey: oldSelection);
            SetStatus(scanned.Skipped > 0
                ? $"{scanned.Skipped} mapper kunne ikke læses."
                : "Noter og tags gemmes automatisk.");
            if (_preferences.Root != root)
            {
                _preferences = _preferences with { Root = root };
                SavePreferences();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (IsStorageError(ex) || ex is ArgumentException or NotSupportedException)
        {
            SetStatus("Biblioteket kunne ikke åbnes. " + ex.Message);
        }
        finally
        {
            _scanRequest = null;
            FolderButton.IsEnabled = true;
            ScanButton.IsEnabled = true;
            Editor.IsEnabled = _selected is not null;
        }
    }

    private void EnsureRootExpanded(Entry root)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(_catalog?.Root, root) && FolderTree.ContainerFromIndex(0) is TreeViewItem item)
                item.IsExpanded = true;
        }, DispatcherPriority.Loaded);
    }

    private void QueueSearch()
    {
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private void RefreshResults(bool selectFolder = false, string? preferredKey = null)
    {
        if (_catalog is null || _updatingResults)
            return;

        var scope = FolderTree.SelectedItem as Entry ?? _catalog.Root;
        var matches = _catalog.Search(scope, SearchBox.Text ?? "", KindPicker.SelectedIndex, _annotations);
        string? key = preferredKey ?? (selectFolder ? scope.Key : _selected?.Key);
        Entry? selection = matches.Find(entry => entry.Key == key);
        if (selection is null && selectFolder && string.IsNullOrWhiteSpace(SearchBox.Text))
            selection = scope;

        _updatingResults = true;
        Results.ItemsSource = matches;
        NoResults.IsVisible = matches.Count == 0;
        Results.SelectedItem = matches.Contains(selection!) ? selection : null;
        _updatingResults = false;
        Select(selection);
        int images = matches.Count(entry => !entry.IsFolder);
        CountLabel.Text = $"{images:N0} billeder · {matches.Count - images:N0} mapper";
    }

    private void Select(Entry? entry)
    {
        if (ReferenceEquals(_selected, entry))
            return;

        _selected = entry;
        _loadingEditor = true;
        Annotation? annotation = entry is not null && _annotations.TryGetValue(entry.Key, out var saved) ? saved : null;
        EntryTitle.Text = entry?.Name ?? "Vælg et billede eller en mappe";
        EntryPath.Text = entry?.DisplayPath ?? "";
        ToolTip.SetTip(EntryPath, entry?.FullPath);
        TagsBox.Text = annotation?.Tags ?? "";
        NotesBox.Text = annotation?.Notes ?? "";
        OpenButton.Content = entry?.IsFolder == true ? "Åbn mappe" : "Åbn original";
        Editor.IsEnabled = entry is not null && _scanRequest is null;
        _loadingEditor = false;
        LoadPreview(entry);
    }

    private async void LoadPreview(Entry? entry)
    {
        _previewRequest?.Cancel();
        Preview.Source = null;
        _preview?.Dispose();
        _preview = null;
        ViewButton.IsEnabled = false;
        PreviewMessage.IsVisible = true;
        PreviewMessage.Text = entry switch
        {
            null => "Vælg et billede for at se det her.",
            { IsFolder: true } => "Mappe · tilføj tags og noter nedenfor.",
            _ => "Indlæser billede…"
        };
        if (entry is not { IsFolder: false })
            return;

        using var request = new CancellationTokenSource();
        _previewRequest = request;
        try
        {
            var bitmap = await ImagePreview.LoadAsync(entry.FullPath, 1400, false, request.Token);
            if (request.IsCancellationRequested)
            {
                bitmap.Dispose();
                return;
            }

            _preview = bitmap;
            Preview.Source = bitmap;
            PreviewMessage.IsVisible = false;
            ViewButton.IsEnabled = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (IsStorageError(ex) || ex is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            if (!request.IsCancellationRequested)
                PreviewMessage.Text = "Billedet kunne ikke vises. Prøv at åbne originalen.";
        }
        finally
        {
            if (_previewRequest == request)
                _previewRequest = null;
        }
    }

    private async Task ShowLarge()
    {
        if (_selected is not { IsFolder: false } entry || _preview is null)
            return;

        using var request = new CancellationTokenSource();
        var image = new Image { Stretch = Stretch.Uniform, Source = _preview };
        var viewer = new Window
        {
            Title = entry.Name,
            WindowState = WindowState.Maximized,
            Background = Brushes.Black,
            Content = image
        };
        Bitmap? large = null;
        viewer.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
                viewer.Close();
        };
        viewer.Closed += (_, _) =>
        {
            request.Cancel();
            image.Source = null;
            large?.Dispose();
        };
        var dialog = viewer.ShowDialog(this);
        try
        {
            large = await ImagePreview.LoadAsync(entry.FullPath, 3600, false, request.Token);
            if (request.IsCancellationRequested)
                large.Dispose();
            else
                image.Source = large;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (IsStorageError(ex) || ex is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            SetStatus("Den store visning kunne ikke indlæses. " + ex.Message);
        }
        await dialog;
    }

    private void EditorTextChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextBox.TextProperty)
            UpdateAnnotation();
    }

    private void UpdateAnnotation()
    {
        if (_loadingEditor || _selected is not { } entry)
            return;

        string tags = string.Join(", ", (TagsBox.Text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase));
        string notes = NotesBox.Text ?? "";
        Annotation? edited = tags.Length > 0 || !string.IsNullOrWhiteSpace(notes) ? new(tags, notes) : null;
        _annotations.TryGetValue(entry.Key, out var previous);
        if (previous == edited)
            return;

        if (edited is null)
            _annotations.Remove(entry.Key);
        else
            _annotations[entry.Key] = edited;

        _dirty = true;
        SetStatus("Gemmer ændringer…");
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private bool SaveAnnotations()
    {
        _saveTimer.Stop();
        if (!_dirty || _catalog is null)
            return true;

        try
        {
            _storage.SaveAnnotations(_catalog.Root.FullPath, _annotations);
            _dirty = false;
            SetStatus("Noter og tags er gemt.");
            return true;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            SetStatus("Ændringerne kunne ikke gemmes. Tryk Ctrl+S for at prøve igen. " + ex.Message);
            return false;
        }
    }

    private void SetTheme()
    {
        int theme = ThemePicker.SelectedIndex;
        if (theme < 0 || theme == _preferences.Theme)
            return;

        Appearance.Apply(theme);
        _preferences = _preferences with { Theme = theme };
        SavePreferences();
    }

    private void SavePreferences()
    {
        if (_preferencesError is not null)
            return;

        try { _storage.SavePreferences(_preferences); }
        catch (Exception ex) when (IsStorageError(ex))
        {
            SetStatus("Indstillingerne kunne ikke gemmes. " + ex.Message);
        }
    }

    private void SetStatus(string message) => Status.Text =
        _preferencesError is null ? message : message + " " + _preferencesError;

    private void OpenOriginal()
    {
        if (_selected is not { } entry)
            return;

        try
        {
            Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            SetStatus("Originalen kunne ikke åbnes. " + ex.Message);
        }
    }

    private static bool IsStorageError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException;
}
