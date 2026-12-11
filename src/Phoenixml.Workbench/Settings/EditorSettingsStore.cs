using System.Text.Json;
using Phoenixml.Platform.Hosting;

namespace Phoenixml.Workbench.Settings;

/// <summary>
/// Loads and saves <see cref="EditorSettings"/> to the platform settings file.
/// In-memory mutations fire <see cref="Changed"/> so menus can refresh.
/// Save runs in the background; failures are swallowed so they never crash the editor.
/// </summary>
public sealed class EditorSettingsStore
{
    private const int RecentFilesCap = 10;

    private readonly string _settingsPath;
    private EditorSettings _settings = new();
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    /// <summary>
    /// Initialises the store using the default platform settings path for
    /// <c>Phoenixml.Editor</c>.
    /// </summary>
    public EditorSettingsStore()
        : this(new SettingsService("Phoenixml.Editor").AppSettingsPath) { }

    /// <summary>
    /// Initialises the store using an explicit settings file path.
    /// Intended for unit tests that need an isolated, temporary path.
    /// </summary>
    /// <param name="settingsPath">Absolute path to the settings JSON file.</param>
    internal EditorSettingsStore(string settingsPath)
    {
        ArgumentNullException.ThrowIfNull(settingsPath);
        _settingsPath = settingsPath;
    }

    /// <summary>Gets the current in-memory settings snapshot.</summary>
    public EditorSettings Settings => _settings;

#pragma warning disable CA1003
    /// <summary>
    /// Raised after <see cref="LoadAsync"/> completes and after each
    /// <see cref="RecordRecentFile"/> call so subscribers (e.g. menus) can refresh.
    /// </summary>
    public event Action? Changed;
#pragma warning restore CA1003

    /// <summary>
    /// Loads settings from disk. Tolerates a missing file (starts fresh) or a corrupt
    /// file (starts fresh). Always raises <see cref="Changed"/> on completion.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    public async Task LoadAsync(CancellationToken ct)
    {
        try
        {
            var loaded = await SettingsService.LoadAsync(
                    _settingsPath,
                    WorkbenchJsonContext.Default.EditorSettings,
                    ct)
                .ConfigureAwait(false);
            if (loaded is not null)
                _settings = loaded;
        }
        catch (IOException) { /* missing or locked — start fresh */ }
        catch (JsonException) { /* corrupt JSON — start fresh */ }

        Changed?.Invoke();
    }

    /// <summary>
    /// Adds <paramref name="path"/> to the front of <see cref="EditorSettings.RecentFiles"/>,
    /// deduplicating and capping at 10. Raises <see cref="Changed"/> and starts a
    /// fire-and-forget background save.
    /// </summary>
    /// <param name="path">Absolute file path to record.</param>
    public void RecordRecentFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var list = _settings.RecentFiles;
        list.Remove(path);          // dedupe: remove existing occurrence anywhere in the list
        list.Insert(0, path);       // most-recent-first
        while (list.Count > RecentFilesCap)
            list.RemoveAt(list.Count - 1);

        Changed?.Invoke();
        _ = SaveAsync();            // fire-and-forget
    }

    /// <summary>
    /// Updates the persisted file-explorer column width. Sub-pixel changes (less than
    /// 1 dip) are ignored to avoid spurious saves on every drag tick.
    /// Raises <see cref="Changed"/> and starts a fire-and-forget background save.
    /// </summary>
    /// <param name="width">New column width in device-independent pixels.</param>
    public void UpdateExplorerWidth(double width)
    {
        if (Math.Abs(width - _settings.ExplorerWidth) < 1) return;

        _settings = new EditorSettings
        {
            RecentFiles = _settings.RecentFiles,
            PerDocumentSchema = _settings.PerDocumentSchema,
            PerDocumentBreakpoints = _settings.PerDocumentBreakpoints,
            ExplorerWidth = width,
            ColorizeNodes = _settings.ColorizeNodes,
            TreeFontSize = _settings.TreeFontSize,
        };
        Changed?.Invoke();
        _ = SaveAsync();            // fire-and-forget
    }

    /// <summary>
    /// Records a per-document XSD schema override, keyed by the document's absolute file path.
    /// When called with the same <paramref name="documentPath"/> and <paramref name="xsdPath"/>
    /// pair that is already persisted, the call is a no-op (no <see cref="Changed"/> event
    /// is raised and no background save is started).
    /// </summary>
    /// <remarks>
    /// Uses the same copy-on-write pattern as <see cref="UpdateExplorerWidth"/> because
    /// <see cref="EditorSettings"/> uses <c>init</c>-only properties.
    /// </remarks>
    /// <param name="documentPath">Absolute path of the XML document whose schema is being set.</param>
    /// <param name="xsdPath">Absolute path of the XSD file to use for validation.</param>
    public void SetPerDocumentSchema(string documentPath, string xsdPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(documentPath);
        ArgumentException.ThrowIfNullOrEmpty(xsdPath);

        var current = _settings.PerDocumentSchema;
        if (current.TryGetValue(documentPath, out var existing)
            && string.Equals(existing, xsdPath, StringComparison.Ordinal))
            return;  // dedupe — no change

        var fresh = new Dictionary<string, string>(current, StringComparer.Ordinal)
        {
            [documentPath] = xsdPath,
        };

        _settings = new EditorSettings
        {
            RecentFiles = _settings.RecentFiles,
            PerDocumentSchema = fresh,
            PerDocumentBreakpoints = _settings.PerDocumentBreakpoints,
            ExplorerWidth = _settings.ExplorerWidth,
            ColorizeNodes = _settings.ColorizeNodes,
            TreeFontSize = _settings.TreeFontSize,
        };
        Changed?.Invoke();
        _ = SaveAsync();  // fire-and-forget; SemaphoreSlim from earlier serializes saves
    }

    /// <summary>
    /// Updates the tree appearance options. A font size outside 0 or 8-32 is clamped
    /// (0 means the theme default). No-op when nothing changes.
    /// </summary>
    /// <param name="colorizeNodes">Whether node labels are coloured by kind.</param>
    /// <param name="treeFontSize">Font size in points, or 0 for the theme default.</param>
    public void SetAppearance(bool colorizeNodes, double treeFontSize)
    {
        var size = treeFontSize <= 0 ? 0 : Math.Clamp(treeFontSize, 8, 32);
        if (colorizeNodes == _settings.ColorizeNodes && Math.Abs(size - _settings.TreeFontSize) < 0.01)
            return;

        _settings = new EditorSettings
        {
            RecentFiles = _settings.RecentFiles,
            PerDocumentSchema = _settings.PerDocumentSchema,
            PerDocumentBreakpoints = _settings.PerDocumentBreakpoints,
            ExplorerWidth = _settings.ExplorerWidth,
            ColorizeNodes = colorizeNodes,
            TreeFontSize = size,
        };
        Changed?.Invoke();
        _ = SaveAsync();
    }

    /// <summary>Persists the one-based breakpoint lines for one absolute source path.</summary>
    public void SetPerDocumentBreakpoints(string documentPath, IReadOnlyCollection<int> lines)
    {
        ArgumentException.ThrowIfNullOrEmpty(documentPath);
        ArgumentNullException.ThrowIfNull(lines);
        if (!Path.IsPathFullyQualified(documentPath)) return;
        var normalized = lines.Where(line => line > 0).Distinct().Order().ToArray();
        var current = _settings.PerDocumentBreakpoints;
        if (current.TryGetValue(documentPath, out var existing)
            && existing.Order().SequenceEqual(normalized))
            return;

        var fresh = current.ToDictionary(
            pair => pair.Key,
            pair => pair.Value,
            StringComparer.Ordinal);
        if (normalized.Length == 0) fresh.Remove(documentPath);
        else fresh[documentPath] = [.. normalized];
        _settings = new EditorSettings
        {
            RecentFiles = _settings.RecentFiles,
            PerDocumentSchema = _settings.PerDocumentSchema,
            PerDocumentBreakpoints = fresh,
            ExplorerWidth = _settings.ExplorerWidth,
            ColorizeNodes = _settings.ColorizeNodes,
            TreeFontSize = _settings.TreeFontSize,
        };
        Changed?.Invoke();
        _ = SaveAsync();
    }

    /// <summary>
    /// Persists the current settings to disk. Can be awaited directly in tests.
    /// </summary>
    internal async Task SaveAsync()
    {
        // Serialize concurrent saves so a fire-and-forget call from UpdateExplorerWidth
        // (or RecordRecentFile) doesn't collide with another in-flight save on the
        // same .tmp file. Without this, two writes can race on the temporary file and
        // File.Move can silently lose the loser's content.
        await _saveLock.WaitAsync().ConfigureAwait(false);
        try
        {
            // Ensure the directory exists (relevant when using an injected test path).
            var dir = Path.GetDirectoryName(_settingsPath);
            if (dir is not null)
                Directory.CreateDirectory(dir);

            await SettingsService.SaveAsync(
                    _settingsPath,
                    _settings,
                    WorkbenchJsonContext.Default.EditorSettings,
                    CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        finally
        {
            _saveLock.Release();
        }
    }
}
